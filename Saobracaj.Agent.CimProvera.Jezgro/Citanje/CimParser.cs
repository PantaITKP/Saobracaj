using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Saobracaj.Agent.CimProvera.Model;

namespace Saobracaj.Agent.CimProvera.Citanje
{
    /// <summary>
    /// Iz reči raspoređenih po rubrikama (CimSablon) pravi CimList: tekst rubrike, status (prazno/popunjeno), pouzdanost
    /// (prosek OCR pouzdanosti reči; tekst iz PDF-a 0.98) i delove koje proveravaju pravila (datumi, šifre, MRN…).
    /// Parser ne ocenjuje greške – to radi rules engine.
    /// </summary>
    internal static class CimParser
    {
        private static readonly HashSet<string> IsoZemlje = new HashSet<string>
        {
            "AT","BE","BG","HR","CY","CZ","DK","EE","FI","FR","DE","GR","EL","HU","IE","IT","LV","LT","LU","MT","NL","PL","PT","RO","SK","SI","ES","SE",
            "RS","BA","ME","MK","AL","XK","TR","UA","MD","CH","NO","GB","RU","BY","GE","AM","AZ","KZ","CN","IR","MA","DZ","TN",
        };
        private static readonly Regex Datum = new Regex(@"\b(?<d>[0-3]?\d)\s?[./-]\s?(?<m>[01]?\d)\s?[./-]\s?(?<g>(?:20)?\d{2})\b", RegexOptions.Compiled);
        private static readonly Regex DatumIso = new Regex(@"\b(?<g>20\d{2})-(?<m>[01]\d)-(?<d>[0-3]\d)\b", RegexOptions.Compiled);
        private static readonly Regex DatumGmd = new Regex(@"\b(?<g>20\d{2})\s?[./]\s?(?<m>[01]?\d)\s?[./]\s?(?<d>[0-3]?\d)\b", RegexOptions.Compiled);
        private static readonly Regex MrnRx = new Regex(@"(?<p>\b(?:EXS|ENS|TS|E|T)\s*-?\s*MRN|\bMRN)?[\s:.\-]*\b(?<n>\d{2}[A-Z]{2}[A-Z0-9]{14})\b", RegexOptions.Compiled);
        private static readonly Regex UtiRx = new Regex(@"\b[A-Z]{3}[UJZ]\s?-?\d{6}\s?-?\d\b", RegexOptions.Compiled);
        private static readonly Regex KolaRx = new Regex(@"(?<!\d)(\d[\d \-]{10,17}\d)(?!\d)", RegexOptions.Compiled);
        private static readonly Regex XRx = new Regex(@"^[\[\(|]?[xXхХ×✗✘]{1,2}[\]\)|.,;]?$", RegexOptions.Compiled);

        // ------------------------------------------------------------------------------------------- osnovno

        private static string Tekst(List<Rec> reci) => string.Join("\n", Raspored.Linije(reci).Select(l => l.Tekst)).Trim();

        /// <summary>Reči koje su samo šum OCR-a (pojedinačni znaci, crte, okviri).</summary>
        private static List<Rec> Ocisti(List<Rec> reci) =>
            reci.Where(r => Regex.IsMatch(r.T, @"[\p{L}\p{N}]") && !(r.T.Length == 1 && !char.IsLetterOrDigit(r.T[0]))).ToList();

        /// <summary>Red koji je samo oznaka obrasca/šablona bez vrednosti: „Tara: …“, „Netto: ...“, „+- - -“, „-“.</summary>
        private static readonly Regex OznakaRed = new Regex(@"^\s*(?:(?:tara|tare|netto|neto|bruto|brutto|gross|net|masa|tel|fax|e-?mail)\s*[:.]?\s*)*[\s.…\-–+_/:|]*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>Red OCR šuma: niska pouzdanost ili same jedno-dvoslovne „reči“ bez cifara („jj“, „ater“…).</summary>
        private static bool JeSum(Linija l)
        {
            if (l.Reci.Any(w => w.Velicina > 0 || !string.IsNullOrEmpty(w.Font))) return false; // tekst iz PDF-a nije šum
            if (l.Reci.Average(w => w.Pouzdanost) < 0.55) return true;
            // bar 60 % reči su smeće: 1–2 slova bez cifara, isto slovo ponovljeno ("jjjjjjjj"), ili slova bez samoglasnika
            var smece = l.Reci.Count(w => JeSmece(w.T));
            return smece >= Math.Max(1, l.Reci.Count * 0.6);
        }

        private static bool JeSmece(string t)
        {
            if (XRx.IsMatch(t) || Regex.IsMatch(t, @"\d")) return false;
            var n = CimSablon.Norm(t);
            if (n.Length <= 2) return !(Regex.IsMatch(t.Trim('.', ',', ':'), @"^[A-Z]{2}$") && (IsoZemlje.Contains(t.Trim('.', ',', ':')) || Zemlje.Skracenice.ContainsKey(t.Trim('.', ',', ':')) || t.StartsWith("KP")));
            if (Regex.IsMatch(n, @"(.)\1{2,}")) return true;
            return n.Length >= 4 && !Regex.IsMatch(n, @"[aeiouyаеиоу]");
        }

        /// <summary>Kratke prave reči (predlozi, veznici) koje se ne brišu kao šum kada se red zadržava.</summary>
        private static readonly HashSet<string> KratkeReci = new HashSet<string> { "o", "i", "a", "u", "uz", "za", "na", "od", "do", "of", "de", "und", "et" };

        /// <summary>Nazivi pratećih dokumenata (r9): red sa takvom reči nije šum ni kada je OCR nesiguran – brišu se samo smeće-reči u njemu.</summary>
        private static readonly Regex DokumentRec = new Regex(@"faktur|invoice|rechnung|izve[sš]ta|report|radio|certifi|uverenj|spisak|wagon|deklarac|declarat|annex|prilog|dozvol|permit|otpad|waste|specifik|analiz|atest|potvrd|sertifik|packing", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static T Pop<T>(T rub, List<Rec> reci, Regex zadrziRed = null) where T : Rubrika
        {
            var smeca = reci.Count(r => Ocr.Smece(r.T));
            var sve = reci.Where(r => !Regex.IsMatch(r.T, @"^[|_=~]+$") && !Ocr.Smece(r.T)).ToList();
            bool imaOznaka = false, imaSuma = smeca > 0 && sve.Count == 0;
            int sumLinija = 0;
            var zadrzane = new List<Linija>();
            foreach (var l in Raspored.Linije(sve))
            {
                if (OznakaRed.IsMatch(l.Tekst)) { if (Regex.IsMatch(l.Tekst, @"\p{L}{3,}|\.{2,}|…|\+-")) imaOznaka = true; continue; }
                if (JeSum(l))
                {
                    if (zadrziRed != null && l.Reci.Any(w => w.T.Length >= 5 && w.Pouzdanost >= 0.45 && zadrziRed.IsMatch(w.T)))
                    {
                        var ost = l.Reci.Where(w => !JeSmece(w.T) || KratkeReci.Contains(CimSablon.Norm(w.T))).ToList();
                        if (ost.Count > 0) { zadrzane.AddRange(Raspored.Linije(ost)); continue; }
                    }
                    imaSuma = true; sumLinija++; continue;
                }
                zadrzane.Add(l);
            }
            // Sken na kome je većina redova šum (npr. tekst prekriven pečatom): ostatak nije pouzdan – nečitljivo.
            if (zadrzane.Count > 0 && sumLinija >= 2 * zadrzane.Count && sumLinija >= 3)
            {
                rub.Status = StatusRubrike.Necitljivo; rub.Tekst = string.Join("\n", zadrzane.Select(l => l.Tekst)).Trim(); rub.Pouzdanost = 0.3;
                return rub;
            }
            var znacajne = Ocisti(zadrzane.SelectMany(l => l.Reci).ToList()).Where(r => r.T.Length >= 2 || char.IsDigit(r.T[0]) || XRx.IsMatch(r.T)).ToList();
            if (znacajne.Count == 0)
            {
                if (imaOznaka) { rub.Status = StatusRubrike.Oznake; rub.Tekst = Tekst(sve); rub.Pouzdanost = 1; }
                else if (imaSuma) { rub.Status = StatusRubrike.Necitljivo; rub.Tekst = ""; rub.Pouzdanost = 0.3; }
                else { rub.Status = StatusRubrike.Prazno; rub.Tekst = ""; rub.Pouzdanost = 1; }
                return rub;
            }
            rub.Status = StatusRubrike.Popunjeno;
            rub.Tekst = string.Join("\n", zadrzane.Select(l => l.Tekst)).Trim();
            rub.Pouzdanost = Math.Round(znacajne.Average(r => r.Pouzdanost), 2);
            return rub;
        }

        private static string Cifre(string s) => Regex.Replace(s ?? "", @"\D", "");

        /// <summary>Rubrika čiji je podatak broj (šifra stanice, NHM, masa, iznos, identifikacija): bez ijedne cifre se smatra praznom (ostatak naziva rubrike ili šum OCR-a).</summary>
        private static T PopBroj<T>(T rub, List<Rec> reci) where T : Rubrika
        {
            Pop(rub, reci);
            if (rub.Popunjena && !Regex.IsMatch(rub.Tekst ?? "", @"\d")) { rub.Status = StatusRubrike.Prazno; rub.Tekst = ""; rub.Pouzdanost = 1; }
            return rub;
        }

        /// <summary>Cifre upisane po kućicama ili razdvojene zarezom/tačkom ("1,0 2 3 1,0", "1,6,2032") se spajaju u grupe.</summary>
        internal static string SpojiKucice(string t)
        {
            if (string.IsNullOrEmpty(t)) return t ?? "";
            t = Regex.Replace(t, @"(?<=\d)[,.](?=\d(?!\d{2}))", "");          // 1,0 → 10 ; 1,6,2032 → 162032 ; 1.650.585 ostaje
            t = Regex.Replace(t, @"(?<![\d])(\d)(?:\s(\d)){3,7}(?![\d])", m => Regex.Replace(m.Value, @"\s", ""));
            return t;
        }
        private static bool ImaX(List<Rec> reci) => reci.Any(r => XRx.IsMatch(r.T));

        internal static string NadjiDatum(string t, out int poz, out int duz)
        {
            poz = -1; duz = 0;
            var m = DatumIso.Match(t ?? "");
            if (m.Success) { poz = m.Index; duz = m.Length; return m.Value; }
            // v2.8.4 (4.4): godina-mesec-dan sa tačkama („2026.10.26“, Lukavac r29)
            m = DatumGmd.Match(t ?? "");
            if (m.Success)
            {
                int gg = int.Parse(m.Groups["g"].Value), mm = int.Parse(m.Groups["m"].Value), dd = int.Parse(m.Groups["d"].Value);
                if (mm >= 1 && mm <= 12 && dd >= 1 && dd <= 31) { poz = m.Index; duz = m.Length; return gg.ToString("0000") + "-" + mm.ToString("00") + "-" + dd.ToString("00"); }
            }
            m = Datum.Match(t ?? "");
            if (!m.Success) return "";
            int d = int.Parse(m.Groups["d"].Value), mes = int.Parse(m.Groups["m"].Value), g = int.Parse(m.Groups["g"].Value);
            if (g < 100) g += 2000;
            if (mes < 1 || mes > 12 || d < 1 || d > 31) return "";
            poz = m.Index; duz = m.Length;
            return g.ToString("0000") + "-" + mes.ToString("00") + "-" + d.ToString("00");
        }

        // ------------------------------------------------------------------------------------------- CIM list

        /// <summary>Pragovi mastila (App.config): prazna rubrika, označeno / prazno polje.</summary>
        internal sealed class Pragovi
        {
            public double Mastilo = 0.004, Oznaka = 0.15, PraznoPolje = 0.05;
        }

        private static readonly HashSet<string> Sifre7 = new HashSet<string> { "1", "2", "3", "4", "5", "6", "7", "8", "9", "10", "11", "12", "13", "14", "15", "16", "24", "26", "42" };
        private static readonly HashSet<string> Sifre13 = new HashSet<string> { "1", "2", "3", "4", "5" };

        /// <summary>Naslov odeljka dodatnog lista: „Rovat 7 / Feld 7:“, „Rubrika 13:“, „Box 7“…</summary>
        private static readonly Regex OdeljakDodatnog = new Regex(@"^\s*(?:rovat|feld|rubrika|рубрика|box|case|kästchen)\s*(\d{1,2})\b[^:]*:?", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex KrajOdeljka = new Regex(@"^\s*(?:Nr\.\s|\d{1,3}\.\)\s*\d{2}\s?\d{2}|Összesítés|Summen|Wagen\s+Bezeichnung)|Kocsiszám|Wagennummer", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>
        /// Dodatni list (Pótlap / Zusatzblatt): tekst odeljaka „Rovat 7 / Feld 7“ i „Rovat 13 / Feld 13“ se dodaje rubrikama 7 i 13
        /// prednje strane. Odeljak bez šifre na početku je nastavak poslednje stavke sa prednje strane. Vraća brojeve spojenih rubrika.
        /// </summary>
        internal static List<string> DopuniIzDodatnogLista(CimList c, Strana s)
        {
            var odeljci = new Dictionary<string, List<Rec>>();
            List<Rec> tekuci = null;
            foreach (var l in Raspored.Linije(s.Reci))
            {
                var m = OdeljakDodatnog.Match(l.Tekst);
                if (m.Success)
                {
                    var broj = m.Groups[1].Value;
                    if (!odeljci.TryGetValue(broj, out tekuci)) odeljci[broj] = tekuci = new List<Rec>();
                    // reči naslova („Rovat 7 / Feld 7:“) se preskaču, ostatak reda je sadržaj
                    var kraj = l.Reci.FindIndex(w => w.T.EndsWith(":"));
                    tekuci.AddRange(l.Reci.Skip(kraj >= 0 && kraj < 6 ? kraj + 1 : 4));
                    continue;
                }
                // kraj odeljka: zaglavlje ili red tabele kola („Nr. Kocsiszám…“, „1.) 37 80 …“), zbir
                if (KrajOdeljka.IsMatch(l.Tekst)) { tekuci = null; continue; }
                tekuci?.AddRange(l.Reci);
            }
            var spojene = new List<string>();
            void Spoji(ListaRubrika cilj, ListaRubrika dod, string broj)
            {
                if (dod == null || !dod.Popunjena || dod.Stavke.Count == 0) return;
                var stavke = dod.Stavke.ToList();
                if (stavke[0].Sifra == "" && cilj.Stavke.Count > 0) { cilj.Stavke[cilj.Stavke.Count - 1].Tekst += " " + stavke[0].Tekst; stavke.RemoveAt(0); }
                cilj.Stavke.AddRange(stavke);
                cilj.Tekst = ((cilj.Tekst ?? "") + "\n" + dod.Tekst).Trim();
                if (!cilj.Popunjena) { cilj.Status = StatusRubrike.Popunjeno; cilj.Pouzdanost = dod.Pouzdanost; }
                spojene.Add(broj);
            }
            if (odeljci.TryGetValue("7", out var r7)) Spoji(c.R7, Lista(r7, "7", Sifre7), "7");
            if (odeljci.TryGetValue("13", out var r13)) Spoji(c.R13, Lista(r13, "13", Sifre13), "13");
            return spojene;
        }

        /// <summary>
        /// Podaci iz tekstualnog sloja (Excel/Word tabela, Word okviri pretvoreni u PDF) su pouzdani: nema „nečitljivih“ rubrika.
        /// Rubrika sa tekstom je popunjena, bez teksta prazna (mastilo iz susedne rubrike nije nečitljiv upis).
        /// </summary>
        internal static void BezNecitljivih(CimList cim)
        {
            foreach (var p in typeof(CimList).GetProperties().Where(x => typeof(Rubrika).IsAssignableFrom(x.PropertyType)))
                if (p.GetValue(cim) is Rubrika r && r.Status == StatusRubrike.Necitljivo)
                {
                    r.Status = string.IsNullOrWhiteSpace(r.Tekst) ? StatusRubrike.Prazno : StatusRubrike.Popunjeno;
                    r.Pouzdanost = 1;
                }
            if (cim.R16.KuciceStanje == StatusRubrike.Necitljivo) cim.R16.KuciceStanje = StatusRubrike.Prazno;
        }

        public static CimList Napravi(CimSablon.Rezultat r, Strana strana, Pragovi prag = null)
        {
            prag = prag ?? new Pragovi();
            var c = new CimList { RedniBroj = 1 };
            foreach (var id in r.Rubrike.Keys) c.ReciRubrika[id] = r.Rubrika(id).ToList();
            // v2.8.2: štampani natpisi po rubrikama (npr. redovi „T= / N= / G=“ u r25) – PDF primer upisuje vrednosti u redove obrasca
            foreach (var gr in r.Dodela.Where(d => d.naziv && d.rubrika != null).GroupBy(d => d.rubrika)) c.NatpisiRubrika[gr.Key] = gr.Select(d => d.rec).ToList();
            var sve = strana.Tekst;
            var n = sve.ToLowerInvariant();

            c.R1 = StranaRub(r.Rubrika("1"));
            c.R4 = StranaRub(r.Rubrika("4"));
            c.R7 = Lista(r.Rubrika("7"), "7", Sifre7);
            c.R8 = Pop(new TekstRubrika(), r.Rubrika("8"));
            c.R9 = Prilozi(r.Rubrika("9"));
            c.R10 = Isporuka(r.Rubrika("10"), r.Rubrika("12"));
            c.R12 = PopBroj(new TekstRubrika(), r.Rubrika("12"));
            c.R13 = Lista(r.Rubrika("13"), "13", Sifre13);
            c.R14 = Pop(new TekstRubrika(), r.Rubrika("14"));
            c.R15 = Pop(new TekstRubrika(), r.Rubrika("15"));
            c.R16 = Preuzimanje(r.Rubrika("16"), r.Rubrika("17"));
            c.R18 = Kola(r.Rubrika("18"));
            c.R19 = Pop(new TekstRubrika(), r.Rubrika("19"));
            c.R20 = Pop(new TekstRubrika(), r.Rubrika("20"));
            c.R21 = Roba(r.Rubrika("21"));
            c.R22 = Oznaka(r.Rubrika("22"));
            c.R23 = Oznaka(r.Rubrika("23"));
            c.R24 = Nhm(r.Rubrika("24"));
            c.R25 = Mase(r.Rubrika("25"));
            if (c.R25.Status == StatusRubrike.Popunjeno && !Regex.IsMatch(c.R25.Tekst ?? "", @"\d")) c.R25 = new Masa();
            c.R26 = IznosRub(r.Rubrika("26"));
            c.R27 = IznosRub(r.Rubrika("27"));
            c.R28 = IznosRub(r.Rubrika("28"));
            c.R29 = MestoDatumRub(r.Rubrika("29"));
            c.R49 = PopBroj(new TekstRubrika(), r.Rubrika("49"));
            c.R50 = Pop(new TekstRubrika(), r.Rubrika("50"));
            c.R57 = Prevoznici(r.Rubrika("57"));
            c.R58a = Ugovorni(r.Rubrika("58a"));
            c.R62 = Identifikacija(r.Rubrika("62"));
            if (r.IzWorda) R62PoKucicama(c.R62, r);
            DonjiRedR62IzR29(c);
            c.R99 = Pop(new TekstRubrika(), r.Rubrika("99"));

            // Polja za označavanje: gustina mastila u kvadratiću iz šablona (oznaceno / prazno / nesigurno), ne OCR.
            string Polje(string id) => r.Polje(id, prag.Oznaka, prag.PraznoPolje);
            string pCim = Polje("30cim"), pCuv = Polje("30cuv");
            bool cim, cuv; string st30;
            if (pCim != null || pCuv != null)
            {
                cim = pCim == StanjePolja.Oznaceno; cuv = pCuv == StanjePolja.Oznaceno;
                st30 = cim || cuv ? StatusRubrike.Popunjeno : pCim == StanjePolja.Nesigurno || pCuv == StanjePolja.Nesigurno ? StatusRubrike.Necitljivo : StatusRubrike.Prazno;
            }
            else
            {
                cim = ImaX(r.Rubrika("30cim")); cuv = ImaX(r.Rubrika("30cuv"));
                st30 = cim || cuv ? StatusRubrike.Popunjeno : StatusRubrike.Prazno;
            }
            // v3.3.4 (registar R-E154, voz 256F sa pečatom: „Frachtbrief CIM   x   Wagenbrief CUV“ – X pročitan OCR-om odmah uz natpis, a gustina mastila u
            // kućici nije prešla prag): X uz natpis tačno jedne vrste dokumenta je oznaka te vrste
            if (!cim && !cuv && strana.Izvor == IzvorTeksta.Ocr)
            {
                var redovi30 = string.Join("\n", Raspored.Linije(strana.Reci).Select(l => l.Tekst));
                var xCim = Regex.IsMatch(redovi30, @"(?i)(?:frachtbrief|consignment note|lettre de voiture|tovarni list|товарни\s?лист)\s*CIM\s+[xX×](?=\s|$)");
                var xCuv = Regex.IsMatch(redovi30, @"(?i)(?:wagenbrief|wagon note|lettre wagon|kolski list|колски\s?лист)\s*CUV\s+[xX×](?=\s|$)");
                if (xCim != xCuv) { cim = xCim; cuv = xCuv; st30 = StatusRubrike.Popunjeno; }
            }
            c.R30 = new OznakaDokumenta { Cim = cim, Cuv = cuv, Status = st30, Tekst = (cim ? "CIM X " : "") + (cuv ? "CUV X" : ""), Pouzdanost = st30 == StatusRubrike.Necitljivo ? 0.4 : 0.95 };
            c.Obrazac = cuv && !cim ? "CUV" : "CIM";
            c.R22 = OznakaPolja(Polje("22")) ?? c.R22;
            c.R23 = OznakaPolja(Polje("23")) ?? c.R23;
            c.R20Franko = Polje("20franko") ?? "";
            c.R20Incoterms = Polje("20inco") ?? "";
            c.R52Polje = Polje("52") ?? "";
            c.R58bPolje = Polje("58b") ?? "";
            if (c.R20Franko == StanjePolja.Oznaceno && !Regex.IsMatch(c.R20.Tekst ?? "", @"franko|franco|prevozn|fracht", RegexOptions.IgnoreCase))
            {
                c.R20.Tekst = ("Franko prevoznina (X) " + (c.R20.Tekst ?? "")).Trim();
                if (!c.R20.Popunjena) { c.R20.Status = StatusRubrike.Popunjeno; c.R20.Pouzdanost = 0.95; }
            }

            // Kućice mesec–dan–čas (r16): bez pročitanog datuma – prazne (greška) ili sa mastilom (nečitljivo).
            if (c.R16.Datum.Length == 0 && r.MastiloKucica("16") is double mk)
                c.R16.KuciceStanje = mk > prag.Mastilo ? StatusRubrike.Necitljivo : StatusRubrike.Prazno;

            // Rubrika bez pročitanog teksta, a sa mastilom koje nije odštampani obrazac (rukopis, pečat, bled sken): nečitljiva, ne prazna.
            foreach (var prop in typeof(CimList).GetProperties().Where(x => typeof(Rubrika).IsAssignableFrom(x.PropertyType) && Regex.IsMatch(x.Name, @"^R\d+[ab]?$")))
            {
                var id = prop.Name.Substring(1);
                if (id == "30" || id == "22" || id == "23") continue;
                var rub = (Rubrika)prop.GetValue(c);
                if (rub == null) continue;
                var mast = r.Mastilo(id);
                if (rub.Status == StatusRubrike.Prazno && mast is double m && m > prag.Mastilo) { rub.Status = StatusRubrike.Necitljivo; rub.Pouzdanost = 0.3; }
                // Samo šum OCR-a (ostaci natpisa), a bez mastila podataka: prazno, ne nečitljivo.
                else if (rub.Status == StatusRubrike.Necitljivo && string.IsNullOrEmpty(rub.Tekst) && mast is double m2 && m2 <= prag.Mastilo) { rub.Status = StatusRubrike.Prazno; rub.Pouzdanost = 1; }
                // v3.0.1 (2.2): sken – koliki deo mastila rubrike pokrivaju pročitane reči (mera čitljivosti polja)
                if (strana.Izvor == IzvorTeksta.Ocr && rub.Status == StatusRubrike.Popunjeno && r.PokrivenostReci(id) is double pok) rub.Pokrivenost = Math.Round(pok, 3);
            }
            // v3.0.1 (1.1): mastilo u r58a (pečat/potpis ugovornog prevoznika) – za odluku da li je list overen
            // v3.3.4 (registar R-E290/R-E298, Coal 20 HU-RCH: kucani „N: 1,706,479 kg / T: 719,060 kg / B: 2,425,539 kg“ van okvira r25 šablona → r25
            // „nečitljiva“): nečitljiva r25 se dopunjuje označenim masama sa strane, samo kada su sve tri pročitane pouzdano i važi bruto = neto + tara
            if (c.R25.Status == StatusRubrike.Necitljivo && MaseSaStrane(strana) is Masa ms) c.R25 = ms;
            c.MastiloR58a = strana.Izvor == IzvorTeksta.Ocr && r.Mastilo("58a") is double m58 ? Math.Round(m58, 4) : -1;
            // v3.0.4: pečat prevoznika – tri stanja i znak odluke (tekst KP pečata, otisak, datum otiska; kucani tekst nije pečat)
            if (strana.Izvor == IzvorTeksta.Ocr && c.MastiloR58a >= 0)
            {
                int okviri = 0; try { okviri = r.OkviriOtiska("58a"); } catch { }
                // v3.3.3 (F1): boja strane – plavi/ljubičasti otisak u r58a
                c.BojaR58a = r.BojaU("58a") is double b58 ? Math.Round(b58, 4) : -1;
                // v3.3.4 (F5): otisak van okvira r58a se NE traži – u donjem desnom delu lista su žig stanice prijema (r61) i carinski žig (Lukavac02 bi
                // dobio lažnu overu), a bled sivoplavi pečat KP iz UID 1784 ni tako nije prepoznat. Bez pečata nalazi ostaju upozorenja (bezbedna strana).
                var (ps, pz) = Pecat58a(r.Rubrika("58a"), c.MastiloR58a, c.R62, okviri, c.BojaR58a);
                c.PecatPrevoznika = ps; c.PecatZnak = pz;
            }

            c.ElektronskiIspis = Regex.IsMatch(n, @"ispis elektronskog|ausdruck des elektronischen|print-?out of the electronic|impression de la lettre de voiture electronique");
            c.NapomenaIspisa = c.ElektronskiIspis;
            c.PomorskaDeonica = Regex.IsMatch(n, @"\bimdg\b|pomorsk|seaport|by sea|vessel|\bship\b|seehafen");
            var p = strana.SrednjaPouzdanost;
            c.KvalitetSkena = strana.Izvor != IzvorTeksta.Ocr ? "dobar" : p < 0.6 ? "los" : p < 0.75 ? "srednji" : "dobar";
            return c;
        }

        /// <summary>
        /// v3.3.4 (registar R-E290/R-E298): označene mase sa cele strane („N: … kg“, „T: … kg“, „B: … kg“ / Netto, Tara, Brutto) – tačno po jedna vrednost
        /// svake vrste, svaka reč pouzdana (≥ 0,80) i bruto = neto + tara (± 0,1 %). Inače null (r25 ostaje nečitljiva).
        /// </summary>
        internal static Masa MaseSaStrane(Strana strana)
        {
            if (strana?.Reci == null || strana.Reci.Count == 0) return null;
            var nadjene = new Dictionary<string, List<(string red, double kg, double p)>> { ["n"] = new List<(string, double, double)>(), ["t"] = new List<(string, double, double)>(), ["b"] = new List<(string, double, double)>() };
            var rx = new Regex(@"(?i)(?<![\p{L}])(?<o>N|Neto|Netto|T|Tara|Tare|B|Bruto|Brutto)\s*[:=]\s*(?<v>\d{1,3}(?:[.,]\d{3})+|\d{4,7})\s*kg\b");
            foreach (var l in Raspored.Linije(strana.Reci))
                foreach (Match m in rx.Matches(l.Tekst ?? ""))
                {
                    var o = m.Groups["o"].Value.Substring(0, 1).ToLowerInvariant();
                    var kg = Baza.PosaoIzDokumenata.Kg(m.Groups["v"].Value + " kg");
                    if (!kg.HasValue) continue;
                    var cifre = Regex.Replace(m.Groups["v"].Value, @"\D", "");
                    var reci = l.Reci.Where(w => Regex.Replace(w.T ?? "", @"\D", "").Length > 0 && cifre.Contains(Regex.Replace(w.T, @"\D", ""))).ToList();
                    var p = reci.Count > 0 ? reci.Min(w => w.Pouzdanost) : 0;
                    nadjene[o].Add((o.ToUpperInvariant() + ": " + m.Groups["v"].Value + " kg", kg.Value, p));
                }
            if (nadjene.Values.Any(x => x.Select(y => y.kg).Distinct().Count() != 1)) return null;
            var n = nadjene["n"][0]; var t = nadjene["t"][0]; var b = nadjene["b"][0];
            var pMin = new[] { n.p, t.p, b.p }.Min();
            if (pMin < 0.80 || Math.Abs(n.kg + t.kg - b.kg) > 0.001 * b.kg) return null;
            return new Masa { Status = StatusRubrike.Popunjeno, Tekst = n.red + "\n" + t.red + "\n" + b.red, Pouzdanost = Math.Round(pMin, 2) };
        }

        /// <summary>v3.3.5 (nacrt t. 7): red je natpis polja obrasca („(nazwa, adres, podpis)“, „(Name, Anschrift, Unterschrift)“), ne upis.</summary>
        internal static bool NatpisPoljaStrane(string l) =>
            Regex.IsMatch(l ?? "", @"(?i)^\s*\(?\s*(?:nazwa|name|nom|naziv|név|nev|denumire|adres\p{L}*|anschrift|unterschrift|podpis|signature)\b[\s,;.()/—–-]*(?:(?:nazwa|name|nom|adres\p{L}*|anschrift|unterschrift|podpis|signature)\b[\s,;.()/—–-]*)*\)?\s*$");

        private static Model.Strana StranaRub(List<Rec> reci)
        {
            var s = Pop(new Model.Strana(), reci);
            if (!s.Popunjena) return s;
            var linije = s.Tekst.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
            var t = s.Tekst;
            s.Email = Regex.Match(t, @"[\w.\-+]+@[\w\-]+\.[\w.\-]+").Value;
            s.Telefon = Regex.Match(t, @"(?:\+|00)\d[\d \-/().]{6,}\d|\b0\d{1,3}[ /\-]?\d{3}[ \-]?\d{3,4}\b").Value.Trim();
            var pdv = Regex.Match(t, @"(?:VAT|PDV|PIB|DIČ|DIC|USt|TVA|MWSt|ИБ|ПИБ)[\w\s.\-]{0,12}?[:\s]+([A-Z]{0,2}\s?\d[\d ]{6,13})", RegexOptions.IgnoreCase);
            if (!pdv.Success) pdv = Regex.Match(t, @"\b((?:CZ|SK|HU|EL|GR|BG|RO|HR|SI|AT|DE|IT|PL|RS)\d{8,12})\b");
            s.Pdv = pdv.Success ? pdv.Groups[1].Value.Trim() : "";
            // Šifra zemlje: dva velika slova kao posebna reč (npr. "CZ 110 00 Praha", "HU-2601", "RS"), iz liste ISO 3166.
            // (PDV/PIB broj "RS101938497" nije šifra zemlje: šifra mora biti odvojena od cifara razmakom ili crticom)
            foreach (Match m in Regex.Matches(t, @"(?<![A-Za-z0-9])([A-Z]{2})(?=[\s\-]+\d|\s*$|\s*\n|,)"))
                if (IsoZemlje.Contains(m.Groups[1].Value)) { s.SifraZemlje = m.Groups[1].Value == "EL" ? "GR" : m.Groups[1].Value; break; }
            // v3.0.1: zemlja u bilo kom obliku (naziv na jezicima suseda, ćirilica, skraćenica „SRB“, pokvaren naziv „Srbijja“) – kako je upisana
            s.NazivZemlje = Zemlje.Nadji(t);
            var bezKontakta = linije.Where(l => !Regex.IsMatch(l, @"@|(?:\+|00)\d{5}|\b(tel|fax|e-?mail|vat|pdv|pib|dič|ust|tva)\b", RegexOptions.IgnoreCase)).ToList();
            // v3.3.5 (nacrt t. 7, UID 1805 PKP tekst-PDF: „(nazwa, adres…“ / „(Name, Anschrift…“): red sa natpisom polja nije naziv; oznaka jezika
            // natpisa („PL “, „DE “) ispred naziva se skida
            var imaNatpis = bezKontakta.Any(NatpisPoljaStrane);
            bezKontakta = bezKontakta.Where(l => !NatpisPoljaStrane(l)).ToList();
            if (imaNatpis && string.IsNullOrEmpty(s.SifraZemlje) && bezKontakta.Count > 0 && Regex.Match(bezKontakta[0], @"^([A-Z]{2})\s+(?=\p{Lu}{2,})") is Match mz && mz.Success && IsoZemlje.Contains(mz.Groups[1].Value))
                s.SifraZemlje = mz.Groups[1].Value;
            if (imaNatpis) bezKontakta = bezKontakta.Select(l => Regex.Replace(l, @"^(?:PL|DE|EN|FR|IT|HU|CZ|SK)\s+(?=\p{Lu}{2,})", "")).ToList();
            s.Naziv = bezKontakta.FirstOrDefault() ?? "";
            s.Adresa = string.Join(", ", bezKontakta.Skip(1));
            // Potpis (grafika) lokalno ne može pouzdano da se utvrdi; ne prijavljuje se kao nedostatak.
            s.Potpis = true;
            return s;
        }

        /// <summary>
        /// Stavke sa šifrom (r7 / r13), red po red: "1: tekst", "16. tekst", "7.16 tekst", više stavki u redu odvojenih sa ";".
        /// Red bez šifre se pripaja prethodnoj stavci. Redovi bez šifre i bez cifara pre prve stavke su ostatak naziva rubrike (OCR) i ne računaju se.
        /// </summary>
        private static ListaRubrika Lista(List<Rec> reci, string rubrika, HashSet<string> sifre)
        {
            var r = Pop(new ListaRubrika(), reci);
            if (!r.Popunjena) return r;
            var pocetak = new Regex(@"^(?:" + rubrika + @"\.)?(\d{1,2})(?:\s*[:.)\-'’`]\s*|\s+|$)(.*)$");
            var bezSifre = new List<string>();
            var tekst = r.Tekst;
            // r13: stavke „2.“, „3.“ usred reda („…Idomeni, 2.“ / „8 Tervezett irányvonat 3. RCH…“) počinju novi red
            if (rubrika == "13") tekst = Regex.Replace(tekst, @"[ \t]+(?=(?:13\.)?[1-5]\.(?:\s|$))", "\n");
            foreach (var red in tekst.Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0))
                foreach (var d in Regex.Split(red, @"\s*;\s*|\s+(?=(?:" + rubrika + @"\.)\d{1,2}\b)").Select(x => x.Trim()).Where(x => x.Length > 0))
                {
                    var m = pocetak.Match(d);
                    if (m.Success && sifre.Contains(m.Groups[1].Value))
                        r.Stavke.Add(new SifraTekst { Sifra = m.Groups[1].Value, Tekst = m.Groups[2].Value.Trim() });
                    else if (r.Stavke.Count > 0)
                        r.Stavke[r.Stavke.Count - 1].Tekst += "; " + d;
                    else
                        bezSifre.Add(d);
                }
            // Tekst pre prve šifre: ako je to stvarni podatak (ima cifre ili nema nijedne stavke sa šifrom), to je stavka bez šifre (G5).
            var podatak = bezSifre.Where(d => Regex.IsMatch(d, @"\d") || r.Stavke.Count == 0 && Regex.IsMatch(d, @"\p{L}{4,}")).ToList();
            if (podatak.Count > 0 && (r.Stavke.Count == 0 || podatak.Any(d => Regex.IsMatch(d, @"\d"))))
                r.Stavke.Insert(0, new SifraTekst { Sifra = "", Tekst = string.Join("; ", podatak) });
            return r;
        }

        private static ListaRubrika Prilozi(List<Rec> reci)
        {
            var r = Pop(new ListaRubrika(), reci, DokumentRec);
            if (!r.Popunjena) return r;
            foreach (var d in Regex.Split(r.Tekst, @"\s*[;\n]\s*").Select(x => x.Trim()).Where(x => x.Length > 1))
            {
                var m = Regex.Match(d, @"^(\d{3})\b[\s:.\-]*(.*)$");
                r.Stavke.Add(m.Success ? new SifraTekst { Sifra = m.Groups[1].Value, Tekst = m.Groups[2].Value.Trim() } : new SifraTekst { Sifra = "", Tekst = d });
            }
            return r;
        }

        private static string Zemlja(string t)
        {
            var naziv = Zemlje.Nadji(t);
            if (naziv.Length > 0) return naziv;
            var m = Regex.Match(t ?? "", @"(?<![A-Za-z])(RS|HU|RO|BG|GR|HR|SI|MK|ME|BA|TR|CZ|SK|AT|DE|IT|PL)(?![A-Za-z])");
            return m.Success ? m.Value : "";
        }

        /// <summary>Mesto isporuke; zemlja i šifra stanice se traže i u susednoj kućici 12 (često prelaze granicu).</summary>
        private static MestoIsporuke Isporuka(List<Rec> reci, List<Rec> r12)
        {
            var r = Pop(new MestoIsporuke(), reci);
            if (!r.Popunjena) return r;
            var sa12 = r.Tekst + "\n" + Tekst(r12);
            var kucice = Regex.Replace(sa12, @"(?<!\d)(\d)(?:\s(\d)){5,7}(?!\d)", m => Regex.Replace(m.Value, @"\s", ""));
            r.SifraStanice = Regex.Match(kucice, @"(?<!\d)\d{2}\s?\d{4,6}(?!\d)").Value;
            r.Zemlja = Zemlja(sa12);
            if (r.Zemlja.Length == 0 && Regex.IsMatch(r.SifraStanice, @"^\d{2}")) r.Zemlja = r.SifraStanice.Substring(0, 2);
            r.Stanica = Regex.Replace(r.Tekst, @"\d{4,}|\b(" + Regex.Escape(r.Zemlja) + @")\b", " ", RegexOptions.IgnoreCase).Trim(' ', ',', '-', '\n');
            r.Stanica = Regex.Replace(r.Stanica, @"\s+", " ");
            return r;
        }

        private static Preuzimanje Preuzimanje(List<Rec> reci, List<Rec> r17 = null)
        {
            var r = Pop(new Preuzimanje(), reci);
            if (!r.Popunjena) return r;
            // Kućice mesec–dan–čas su uz desnu ivicu rubrike 16 i često padnu u susednu kućicu 17 – traže se i tamo.
            var sa17 = r.Tekst + (r17 == null || r17.Count == 0 ? "" : "\n" + Tekst(r17));
            // Cifre upisane po kućicama ("1 0 2 8 1 2", "1,0 2 3 1,0") se spajaju.
            var t = SpojiKucice(sa17);
            // Šifra stanice (r17, npr. "72 23306-4") se uzima pre traženja datuma (posle se iz teksta uklanja da ne liči na datum).
            var sifraStanice = Regex.Match(t, @"(?<!\d)\d{2}\s?\d{5}-\d(?!\d)").Value;
            r.Datum = NadjiDatum(t, out var poz, out var duz);
            var bezDatuma = poz >= 0 ? t.Remove(poz, duz) : t;
            var cas = Regex.Match(bezDatuma, @"\b([01]?\d|2[0-4])[:.h]([0-5]\d)\b");
            if (cas.Success) r.Cas = cas.Value;
            if (r.Datum.Length == 0)
            {
                // Polja mesec – dan – čas: "10 28 12" ili "102812" (šifra stanice iz 17, npr. "72 16203-2", se ne uzima)
                bezDatuma = Regex.Replace(bezDatuma, @"\b\d{2}\s?\d{5}-?\d\b", " ");
                var m = Regex.Match(bezDatuma, @"(?<!\d)([01]?\d)\s+([0-3]?\d)\s+([0-2]?\d)(?!\d)");
                if (!m.Success) m = Regex.Match(bezDatuma, @"(?<!\d)([01]\d)([0-3]\d)([0-2]\d)(?!\d)");
                if (m.Success)
                {
                    int mes = int.Parse(m.Groups[1].Value), dan = int.Parse(m.Groups[2].Value), sat = int.Parse(m.Groups[3].Value);
                    if (mes >= 1 && mes <= 12 && dan >= 1 && dan <= 31 && sat <= 24)
                    {
                        r.Datum = "0000-" + mes.ToString("00") + "-" + dan.ToString("00");
                        if (r.Cas.Length == 0) r.Cas = sat.ToString("00");
                        bezDatuma = bezDatuma.Remove(m.Index, m.Length);
                    }
                }
            }
            r.SifraStanice = sifraStanice.Length > 0 ? sifraStanice : Regex.Match(bezDatuma, @"(?<!\d)\d{2}\s?\d{4,6}(?!\d)").Value;
            r.Zemlja = Zemlja(bezDatuma);
            r.Mesto = Regex.Replace(Regex.Replace(bezDatuma, @"[\d:.,\-]+", " "), @"\s+", " ").Trim();
            return r;
        }

        private static ListaRubrika Kola(List<Rec> reci)
        {
            var r = Pop(new ListaRubrika(), reci);
            if (!r.Popunjena) return r;
            var nadjeno = false;
            foreach (Match m in KolaRx.Matches(r.Tekst))
                if (Cifre(m.Value).Length >= 8) { r.Stavke.Add(new SifraTekst { Tekst = m.Value.Trim() }); nadjeno = true; }
            var ostatak = KolaRx.Replace(r.Tekst, " ").Trim();
            if (!nadjeno || Regex.IsMatch(ostatak, @"\p{L}{3,}")) r.Stavke.Add(new SifraTekst { Tekst = Regex.Replace(ostatak, @"\s+", " ") });
            return r;
        }

        private static NaznacenjeRobe Roba(List<Rec> reci)
        {
            var r = Pop(new NaznacenjeRobe(), reci);
            if (!r.Popunjena) return r;
            var t = r.Tekst;
            var gornja = t.ToUpperInvariant();
            r.UnBrojevi = Regex.Matches(gornja, @"\bUN\s?-?(\d{4})\b").Cast<Match>().Select(m => m.Groups[1].Value).Distinct().ToList();
            foreach (Match m in MrnRx.Matches(gornja))
            {
                var pref = Regex.Replace(m.Groups["p"].Value, @"[\s\-]+", " ").Trim();
                r.Mrn.Add(new Mrn { Prefiks = pref, Broj = m.Groups["n"].Value });
            }
            r.Arc = Regex.Matches(gornja, @"\bARC[\s:.\-]*(\d{2}[A-Z]{2}[A-Z0-9]{16,17})\b").Cast<Match>().Select(m => m.Groups[1].Value).ToList();
            r.Uti = UtiRx.Matches(gornja).Cast<Match>().Select(m => new Uti { Broj = Regex.Replace(m.Value, @"[\s\-]", "") }).ToList();
            // „224112 - 224118“ (opseg plombi, crtica sa razmacima) nije broj kola; kontrolna cifra se piše „147-9“ ili „147 9“.
            r.BrojeviKola = KolaRx.Matches(t).Cast<Match>().Where(m => !Regex.IsMatch(m.Value, @"\s-|-\s|-\d{2}") && !Regex.IsMatch(m.Value.Trim(), @"^\d{6}\s+\d{6}$")).Select(m => Cifre(m.Value)).Where(x => x.Length == 12).Distinct().ToList();
            r.Ewc = Regex.Matches(gornja, @"\b(?:EWC|EAK|KATALO\w* OTPADA)[\s:.\-]*(\d{2}\s?\d{2}\s?\d{2}\*?)").Cast<Match>().Select(m => m.Groups[1].Value).ToList();
            r.Izvoz = Regex.IsMatch(gornja, @"\b(IZVOZ|EXPORT|ИЗВОЗ|AUSFUHR)\b");
            r.ImdgIzjava = Regex.IsMatch(gornja, @"\bIMDG\b|MARINE POLLUTANT|POMORSKO ZAGA");
            r.CuvNapomena = Regex.IsMatch(gornja, @"\bCUV\b") && Regex.IsMatch(gornja, @"SNAG|WIRKUNG|EFFECT|VALEUR|KOLSK|WAGENBRIEF|WAGON NOTE");
            r.Plombe = Regex.IsMatch(gornja, @"PLOMB|\bSEAL|VERSCHL|ПЛОМБ");
            var sablon = Regex.Match(t, @"X{4,}|x{4,}|naziv robe|upisati|enter (the )?goods|beispiel|primer:|lorem ipsum|\.\.\.\.\.", RegexOptions.IgnoreCase);
            if (sablon.Success) { r.ZaostaliTekstSablona = true; r.ZaostaliTekst = sablon.Value; }
            var opis = MrnRx.Replace(gornja, " ");
            r.OpisRobe = Regex.IsMatch(opis, @"\p{L}{3,}") ? t.Split('\n')[0].Trim() : "";
            return r;
        }

        private static TekstRubrika Oznaka(List<Rec> reci)
        {
            // Kućica je označena samo ako je u njoj X; ostali tekst u tom delu obrasca je šum ili prelazak susedne rubrike.
            var r = Pop(new TekstRubrika(), reci);
            if (r.Popunjena && ImaX(reci)) r.Tekst = "X";
            else { r.Status = StatusRubrike.Prazno; r.Tekst = ""; r.Pouzdanost = 1; }
            return r;
        }

        /// <summary>Polje za označavanje → rubrika: oznaceno = "X", prazno, nesigurno = nečitljivo; null ako polja nema u šablonu.</summary>
        private static TekstRubrika OznakaPolja(string stanje)
        {
            if (stanje == null) return null;
            if (stanje == StanjePolja.Oznaceno) return new TekstRubrika { Status = StatusRubrike.Popunjeno, Tekst = "X", Pouzdanost = 0.95 };
            if (stanje == StanjePolja.Prazno) return new TekstRubrika { Status = StatusRubrike.Prazno, Tekst = "", Pouzdanost = 0.95 };
            return new TekstRubrika { Status = StatusRubrike.Necitljivo, Tekst = "", Pouzdanost = 0.4 };
        }

        private static ListaRubrika Nhm(List<Rec> reci)
        {
            var r = PopBroj(new ListaRubrika(), reci);
            if (!r.Popunjena) return r;
            r.Tekst = SpojiKucice(r.Tekst);   // "2 6 2 0" → "2620"
            foreach (Match m in Regex.Matches(r.Tekst, @"(?<![\d.,])\d{2}(?:[ .]?\d{2}){1,3}(?![\d.,])"))
                r.Stavke.Add(new SifraTekst { Sifra = Regex.Replace(m.Value, @"[ .]", "") });
            if (r.Stavke.Count == 0) r.Stavke.Add(new SifraTekst { Sifra = Regex.Replace(r.Tekst, @"\s", "") });
            return r;
        }

        /// <summary>v3.2: r25 iz teksta (API): svaki red je jedna reč preko širine rubrike, raščlanjeno istim pravilom kao OCR.</summary>
        internal static Masa MasaIzTeksta(string tekst, double pouzdanost)
        {
            var redovi = (tekst ?? "").Replace("\r", "").Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
            var reci = redovi.Select((r, i) => new Rec { T = r, X0 = 0.1, X1 = 0.9, Y0 = 0.1 + i * 0.02, Y1 = 0.11 + i * 0.02, Pouzdanost = Math.Round(pouzdanost, 2), Font = "API" }).ToList();
            return Mase(reci);
        }

        private static Masa Mase(List<Rec> reci)
        {
            var r = Pop(new Masa(), reci);
            if (!r.Popunjena) return r;
            // 55.970 / 55 970 (hiljade), 55970, 55970.0 / 55970,50 (decimale)
            var brojevi = Regex.Matches(r.Tekst, @"(?<![\d.,])\d{1,3}(?:[.,\s]\d{3})+(?![\d])|(?<![\d.,])\d{3,7}[.,]\d{1,2}(?![\d])|(?<![\d.,])\d{3,7}(?![\d.,])").Cast<Match>().Select(m => m.Value.Trim()).ToList();
            foreach (var l in r.Tekst.Split('\n').Where(l => Regex.IsMatch(l, @"tara|tare|eigen", RegexOptions.IgnoreCase)))
            {
                var b = Regex.Match(l, @"\d[\d.,\s]{2,}\d").Value;
                if (b.Length > 0) { r.Tara = b.Trim(); brojevi.Remove(r.Tara); }
            }
            if (brojevi.Count == 0) return r;
            var vrednosti = brojevi.Select(b => (b, v: double.TryParse(Regex.Replace(Regex.Replace(b, @"[.,]\d{1,2}$", ""), @"[.,\s]", ""), out var x) ? x : 0)).ToList();
            var iMax = vrednosti.Select((x, i) => (x.v, i)).OrderByDescending(x => x.v).First().i;
            r.Ukupno = vrednosti[iMax].b;
            if (vrednosti.Count <= 4)
                r.Pojedinacne = vrednosti.Count == 1 ? new List<string> { r.Ukupno } : vrednosti.Where((x, i) => i != iMax).Select(x => x.b).ToList();
            // v3.8.2 (B11, UID 4992): „Netto: 1 871540 kg“ – odvojena prva cifra se spaja samo kada je tako neto = bruto − tara
            double Kg(string x) => double.TryParse(Regex.Replace(Regex.Replace(x ?? "", @"[.,]\d{1,2}$", ""), @"[.,\s]", ""), out var kg) ? kg : 0;
            foreach (Match m in Regex.Matches(r.Tekst, @"(?<![\d.,])(\d{1,2})[ \u00A0](\d{6})(?![\d.,])"))
                if (Kg(r.Tara) > 0 && Kg(m.Groups[1].Value + m.Groups[2].Value) == Kg(r.Ukupno) - Kg(r.Tara) && r.Pojedinacne?.Remove(m.Groups[2].Value) == true)
                    r.Pojedinacne.Insert(0, m.Groups[1].Value + m.Groups[2].Value);
            return r;
        }

        private static Iznos IznosRub(List<Rec> reci)
        {
            var r = PopBroj(new Iznos(), reci);
            if (!r.Popunjena) return r;
            var m = Regex.Match(r.Tekst, @"(\d[\d.,\s]*)\s*([A-Z]{3})\b|\b([A-Z]{3})\s*(\d[\d.,\s]*)");
            if (m.Success) { r.Vrednost = (m.Groups[1].Value + m.Groups[4].Value).Trim(); r.Valuta = m.Groups[2].Value + m.Groups[3].Value; }
            else r.Vrednost = Regex.Match(r.Tekst, @"\d[\d.,]*").Value;
            return r;
        }

        /// <summary>
        /// v3.1 (3.0.6 tačka 3.3, UID 026 – PSP Cargo, r29 „3414, 092542“): donji red r62 (šifra preduzeća i broj otpravljanja) pao je u okvir r29.
        /// Kada r29 sadrži SAMO „4 cifre + 5–6 cifara (+ kontrolna)“, a r62 nema preduzeće ili broj, to je deo r62 – prenosi se u r62, a r29 je prazna
        /// (mesto i datum nisu pročitani; R29 se tada ne prijavljuje kao „pogrešno upisano“, nego kao nepročitano/prazno po pravilu).
        /// </summary>
        internal static void DonjiRedR62IzR29(CimList c)
        {
            var t = (c.R29?.Tekst ?? "").Trim();
            var m = Regex.Match(t, @"^\D{0,3}(?<p>\d{4})\s*[,;/]?\s+(?<b>\d{5,6}(?:\s?-\s?\d)?)\D{0,3}$");
            if (!m.Success || c.R62 == null) return;
            if (!string.IsNullOrWhiteSpace(c.R62.Preduzece) && !string.IsNullOrWhiteSpace(c.R62.Broj)) return;
            if (string.IsNullOrWhiteSpace(c.R62.Preduzece)) c.R62.Preduzece = m.Groups["p"].Value;
            if (string.IsNullOrWhiteSpace(c.R62.Broj)) c.R62.Broj = Regex.Replace(m.Groups["b"].Value, @"\s", "");
            c.R62.Tekst = ((c.R62.Tekst ?? "") + "\n" + t).Trim();
            if (c.R62.Status == StatusRubrike.Prazno) c.R62.Status = StatusRubrike.Popunjeno;
            var pouzd = c.R29.Pouzdanost;
            c.R29 = new MestoDatum { Status = StatusRubrike.Necitljivo, Pouzdanost = Math.Min(pouzd, 0.5), Tekst = "" };
        }

        private static MestoDatum MestoDatumRub(List<Rec> reci)
        {
            var r = Pop(new MestoDatum(), reci);
            if (!r.Popunjena) return r;
            r.Datum = NadjiDatum(r.Tekst, out var poz, out var duz);
            var bez = poz >= 0 ? r.Tekst.Remove(poz, duz) : r.Tekst;
            r.Mesto = Regex.Replace(Regex.Replace(bez, @"\b\d+\b|[,;:]", " "), @"\s+", " ").Trim();
            return r;
        }

        private static PrevozniciRubrika Prevoznici(List<Rec> reci)
        {
            var r = Pop(new PrevozniciRubrika(), reci);
            if (!r.Popunjena) return r;
            var siroceDeonice = new List<string>();
            foreach (var l0 in r.Tekst.Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0))
            {
                // Oznaka zemlje/mreže ispred prevoznika ("SRB:", "HR", "SI:", "FS:", "IŽS:") nije naziv prevoznika.
                var l = Regex.Replace(l0, @"^(?:SRB|RS|HR|SI|SLO|FS|IT|IŽS|IZS|ŽS|ZS|SŽ|HU|BG|RO|MK|BIH|BA|AT|DE|ME|CH)\s*:?(?=\s{1,}\d{4}(?!\d))\s*", "");
                // Kolone rubrike 57 (široki razmak): "šifra naziv" | deonica | status (1/2)
                var celije = l.Split(new[] { "   " }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
                if (celije.Count >= 2)
                {
                    var mc = Regex.Match(celije[0], @"^(?<pre>[^\d]*?)\s*(?<![\d/])(?<s>\d{4})(?![\d/])\s*[-–:,]?\s*(?<n>.*)$");
                    if (mc.Success)
                    {
                        var st = celije.Count >= 3 && Regex.IsMatch(celije.Last(), @"^[12]$") ? celije.Last() : "";
                        var deon = string.Join(" ", celije.Skip(1).Take(celije.Count - 1 - (st.Length > 0 ? 1 : 0)));
                        var m2 = Regex.Match(deon, @"^(.*?)\s+([12])$");
                        if (st.Length == 0 && m2.Success && Regex.IsMatch(m2.Groups[1].Value, @"\p{L}")) { deon = m2.Groups[1].Value; st = m2.Groups[2].Value; }
                        var naz = mc.Groups["n"].Value.Trim(' ', '-', '–', ',');
                        if (naz.Length == 0) naz = mc.Groups["pre"].Value.Trim(' ', '-', '–', ',');
                        // naziv u posebnoj koloni (polja obrasca): „2179 | SZ - 2178 HZ CARGO | BUSCA“ – kratak naziv velikim slovima
                        if (naz.Length == 0 && celije.Count >= 2 && Regex.IsMatch(celije[1], @"^\p{Lu}{2,}[\p{Lu}\d\s\-–./]{0,40}$") && !Regex.IsMatch(celije[1], @"\d{2}\s?\d{4,6}"))
                        {
                            naz = celije[1].Trim(' ', '-', '–', ',');
                            deon = string.Join(" ", celije.Skip(2).Take(Math.Max(0, celije.Count - 2 - (st.Length > 0 ? 1 : 0))));
                        }
                        r.Prevoznici.Add(new Prevoznik { Sifra = mc.Groups["s"].Value, Naziv = naz, Deonica = deon.Trim(' ', '-', '–'), StatusPrevoznika = st });
                        continue;
                    }
                }
                var m = Regex.Match(l, @"^(?<pre>[^\d]*?)\s*(?<![\d/])(?<s>\d{4})(?![\d/])\s*[-–:]?\s*(?<n>.*?)\s*(?<d>\d{2}\s?\d{4,6}(?:-\d)?\s*[-–].*?)?(?<st>[12])?$");
                if (!m.Success)
                {
                    // Red samo sa deonicom (kolona "Relacija" pomerena za red): "72/16550 6 72/0501 Ruma - Šid gr."
                    if (Regex.IsMatch(l, @"\d{2}\s*/\s*\d{4}.*[-–].*\p{L}{3,}")) siroceDeonice.Add(l.Trim(' ', '-', '–', '='));
                    continue;
                }
                var deonica = m.Groups["d"].Value.Trim(' ', '-', '–');
                var status = m.Groups["st"].Value;
                if (deonica.Length == 0) { status = ""; }
                var pre = m.Groups["pre"].Value.Trim(' ', '-', '–', ',');
                var naziv = m.Groups["n"].Value.Trim(' ', '-', '–');
                // Naziv ispred šifre ("KP 3212 Surčin 72 16203-2 - …"): tekst posle šifre je početak deonice (stanica), ne naziv.
                if (Regex.IsMatch(pre, @"\p{L}{2,}"))
                {
                    if (naziv.Length > 0) deonica = (naziv + " " + deonica).Trim();
                    naziv = pre;
                }
                r.Prevoznici.Add(new Prevoznik { Sifra = m.Groups["s"].Value, Naziv = naziv, Deonica = deonica, StatusPrevoznika = status });
            }
            // deonice bez prevoznika u istom redu idu prevoznicima koji nemaju deonicu (redom)
            foreach (var p in r.Prevoznici.Where(x => string.IsNullOrWhiteSpace(x.Deonica)))
            {
                if (siroceDeonice.Count == 0) break;
                p.Deonica = siroceDeonice[0]; siroceDeonice.RemoveAt(0);
            }
            return r;
        }

        private static UgovorniPrevoznik Ugovorni(List<Rec> reci)
        {
            var r = Pop(new UgovorniPrevoznik(), reci);
            if (!r.Popunjena) return r;
            var linije = r.Tekst.Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
            if (linije.Count == 0) return r;
            var m = Regex.Match(linije[0], @"^(\d{4})\b\s*[-–:]?\s*(.*)$");
            if (m.Success) { r.Sifra = m.Groups[1].Value; r.Naziv = m.Groups[2].Value.Trim(); }
            else r.Naziv = linije[0];
            if (r.Naziv.Length == 0 && linije.Count > 1) { r.Naziv = linije[1]; linije.RemoveAt(1); }
            r.Adresa = string.Join(", ", linije.Skip(1).Where(l => !l.Equals(r.Naziv, StringComparison.OrdinalIgnoreCase)));
            r.Potpis = true; // potpis (grafika) lokalno ne može pouzdano da se utvrdi
            return r;
        }

        /// <summary>
        /// Word → PDF: delovi r62 po kućicama šablona (62.1 zemlja, 62.2 stanica, 62.3 preduzeće, 62.4 broj otpravljanja) – svaka
        /// reč ide u najbližu kućicu, pa prazna kućica ostaje prazna (npr. „Exp. №“ bez broja, a „5063“ je preduzeće, ne broj).
        /// </summary>
        private static void R62PoKucicama(Identifikacija id, CimSablon.Rezultat r)
        {
            var kucice = new[] { "62.1", "62.2", "62.3", "62.4" }.Select(k => (k, o: r.KucicaNaStrani(k))).Where(x => x.o != null).ToList();
            var reci = r.Rubrika("62").Where(w => Regex.IsMatch(w.T, @"\d")).ToList();
            if (kucice.Count < 4 || reci.Count == 0) return;
            var delovi = kucice.ToDictionary(x => x.k, x => "");
            foreach (var w in reci.OrderBy(w => w.X0))
            {
                var naj = kucice.OrderBy(x => Math.Abs(w.Cx - (x.o[0] + x.o[2]) / 2) / 2 + Math.Abs(w.Cy - (x.o[1] + x.o[3]) / 2)).First();
                delovi[naj.k] += (delovi[naj.k].Length > 0 ? " " : "") + w.T.Trim();
            }
            string D(string k) => Regex.Replace(delovi[k], @"\s+", " ").Trim();
            if (delovi.Values.Count(v => v.Length > 0) < 2) return;
            id.Zemlja = Regex.Replace(D("62.1"), @"\s", ""); id.Stanica = Regex.Replace(D("62.2"), @"\s", ""); id.Preduzece = Regex.Replace(D("62.3"), @"\s", ""); id.Broj = D("62.4");
        }

        internal static Identifikacija Identifikacija(List<Rec> reci)
        {
            // Odštampan broj rubrike "(62)" / "62)" nije podatak; cifre razdvojene zarezima ("1,6,2032") se spajaju.
            var ciste = reci.Where(w => !Regex.IsMatch(w.T, @"^[\(\[|]?62[\)\]|]")).Select(w => new Rec
            {
                T = SpojiKucice(w.T), X0 = w.X0, X1 = w.X1, Y0 = w.Y0, Y1 = w.Y1, Pouzdanost = w.Pouzdanost, Velicina = w.Velicina, Font = w.Font,
            }).ToList();
            var r = PopBroj(new Identifikacija(), ciste);
            if (!r.Popunjena) return r;
            var ocr = ciste.All(w => string.IsNullOrEmpty(w.Font));
            PopuniR62(r, Raspored.Linije(Ocisti(ciste)), ocr);
            // v2.8.1: na skenu – broj (2+ cifre, bez slova) niske pouzdanosti; OCR šum od slova i cifara („jj2“; „6350.1“ je u redu)
            r.NepouzdanoCitanje = ocr && ciste.Any(w => Regex.IsMatch(w.T, @"\d.*\d") && !Regex.IsMatch(w.T, @"\p{L}") && w.Pouzdanost < 0.55);
            // v2.8.4: pouzdanost samih cifara (HOLCIM: 72 162032 3212 146100 sa 0,93–0,96 uz šum „+ gs“; YU DIN rukom: 0,69–0,75)
            r.PouzdanostCifara = ocr ? ciste.Where(w => Regex.IsMatch(w.T, @"\d.*\d") && !Regex.IsMatch(w.T, @"\p{L}")).Select(w => w.Pouzdanost).DefaultIfEmpty(1).Min() : 1;
            r.OcrSum = ocr && ciste.Any(w => Regex.IsMatch(w.T, @"\p{L}\p{L}?\d|\d\p{L}"));
            // v3.0 (e): pouzdanost svakog dela r62 (reči čije cifre čine deo) – deo ispod praga za r62 je nesiguran (ANALIZA.md, nije ključ)
            if (ocr)
                foreach (var (ime, vrednost) in new[] { ("zemlja", r.Zemlja), ("stanica", r.Stanica), ("preduzeće", r.Preduzece), ("broj otpravljanja", r.Broj) })
                {
                    var cif = Regex.Replace(vrednost ?? "", @"\D", "");
                    if (cif.Length == 0) continue;
                    var p = ciste.Where(w => { var wc = Regex.Replace(w.T ?? "", @"\D", ""); return wc.Length >= 2 && (wc.Contains(cif) || cif.Contains(wc)); }).Select(w => w.Pouzdanost).DefaultIfEmpty(1).Min();
                    if (p < Pravila.Motor.PragR62) r.NesigurniDelovi[ime] = Math.Round(p, 2);
                }
            return r;
        }

        /// <summary>
        /// Delovi r62 (zemlja, stanica, preduzeće, broj) iz redova: grupe cifara razdvojene širokim razmakom; cifre upisane
        /// po kućicama ("7 2 / 1 6 3 5 0 1") se spajaju.
        /// </summary>
        internal static void PopuniR62(Identifikacija r, List<Linija> linije, bool ocr = false)
        {
            var grupe = new List<string>();
            foreach (var l in linije)
                foreach (var c0 in l.Celije)
                {
                    // OCR ivice kućica čita kao zarez/tačku između cifara ("1,6,2032")
                    var c = ocr ? Regex.Replace(c0, @"(?<=\d)[,.](?=\d)", "") : c0;
                    // cifre po kućicama, i sa kontrolnom cifrom: „1 2 7 4 0 -7“ → „12740-7“
                    var spojeno = Regex.IsMatch(c, @"^(\d\s+)+\d(\s*-\s*\d)?$") ? Regex.Replace(c, @"\s", "") : c;
                    foreach (Match m in Regex.Matches(spojeno, @"\d+(?:-\d)?")) grupe.Add(m.Value);
                }
            grupe = grupe.Where(g => g.Length >= 2).ToList();
            // v2.8: delovi po OBLIKU, ne po redosledu: zemlja = 2 cifre, stanica = 5–7 cifara (i „16350-1“), preduzeće = 4 cifre,
            // broj otpravljanja = 5–7 cifara posle preduzeća („12345-6“). Grupe od 3 cifre su OCR šum („(62)“ → „162“).
            // „72 240036“ → zemlja + stanica (preduzeće i broj prazni); „3212“ sam → preduzeće; „72 163501 3212“ → bez broja.
            string zemlja = "", stanica = "", preduzece = "", broj = "";
            foreach (var g in grupe)
            {
                var cif = Regex.Replace(g, @"\D", "");
                if (zemlja == "" && stanica == "" && preduzece == "" && cif.Length == 8 && !g.Contains("-")) { zemlja = cif.Substring(0, 2); stanica = cif.Substring(2); continue; }
                if (zemlja == "" && stanica == "" && preduzece == "" && cif.Length == 2) { zemlja = cif; continue; }
                // UIC šifra preduzeća ima 4 cifre; OCR levu ivicu kućice čita kao "1" ("13212" → "3212")
                if (ocr && preduzece == "" && stanica != "" && cif.Length == 5 && cif[0] == '1' && broj == "" && grupe.Count >= 4) { preduzece = cif.Substring(1); continue; }
                if (stanica == "" && preduzece == "" && cif.Length >= 5 && cif.Length <= 7) { stanica = g; continue; }
                if (preduzece == "" && broj == "" && cif.Length == 4 && !g.Contains("-")) { preduzece = cif; continue; }
                if (broj == "" && stanica != "" && cif.Length >= 5 && cif.Length <= 7) { broj = g; continue; }
            }
            r.Zemlja = zemlja; r.Stanica = stanica; r.Preduzece = preduzece; r.Broj = broj;
        }

        /// <summary>
        /// v3.0.4 (merilo pečata, odluka korisnika 19.11.): pečat ugovornog prevoznika u r58a sa skena. „da“ – tekst KP pečata (bar dva od:
        /// Kombinovani, Prokuplje, Jug Bogdanova, UIC, PZ 009), otisak (mastilo ≥ 0,02 i nečitljiv/nagnut tekst – bar dve nisko pouzdane
        /// reči sa ≥ 6 slova) ili datum otiska uz mastilo ≥ 0,015; „ne“ – r58a bez mastila (≤ 0,0075) ili samo kucan tekst (pouzdane reči,
        /// najviše jedna nečitljiva, bez datuma i teksta pečata – „3212 KP“, „0022, UZ“); inače „nesigurno“. Broj otpravljanja u r62 i datum
        /// u r29 nisu dokaz pečata.
        /// </summary>
        /// <summary>v3.3.3 (F1): najmanji udeo plavog/ljubičastog mastila u r58a koji je otisak pečata (0,4 % površine rubrike sa okolinom).</summary>
        internal const double PragBojePecata = 0.004;

        /// <summary>
        /// v3.3.3 (F2): tekst iz r58a koji je otisak pečata prevozioca – ćirilični natpis železnice/stanice („ЖРС / ЗВОРНИК НОВИ 6“), naziv prevozioca sa pravnom formom
        /// ili rečju železničkog prevoza („Cargo Trans Vagon S.A.“, „INRAIL“, „Rail Cargo“), ili železnica + stanica + broj. „3212 KP“ (kucana šifra) nije pečat.
        /// </summary>
        internal static bool TekstPecataApi(string t)
        {
            t = (t ?? "").Trim();
            if (t.Length < 4) return false;
            if (Regex.IsMatch(t, @"^[\d\s\-/.,:]*(KP|K\.P\.)?[\d\s\-/.,:]*$", RegexOptions.IgnoreCase)) return false;
            if (Regex.IsMatch(t, @"\p{IsCyrillic}{3,}")) return true;
            if (Regex.IsMatch(t, @"(?i)(?<!\p{L})(inrail|cargo|rail|vagon|wagon|bahn|kolej|zeleznic\p{L}*|železnic\p{L}*|žrs|zrs|žs|hž|sž|cfr|máv|mav|öbb|obb|db)(?!\p{L})")
                && Regex.IsMatch(t, @"(?i)(?<!\p{L})(s\.\s?a\.?|sa|d\.?o\.?o\.?|gmbh|ag|kft|srl|s\.r\.l\.?)(?!\p{L})|(?<!\d)\d{1,3}(?!\d)|inrail")) return true;
            return false;
        }

        internal static (string stanje, string znak) Pecat58a(IList<Rec> reci, double mastilo, Identifikacija r62 = null, int okviriOtiska = 0, double boja = -1)
        {
            var m = mastilo.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);
            // v3.3.3 (F1, UID 1726 „ЖРС ЗВОРНИК НОВИ 6“, 1700 „Cargo Trans Vagon S.A.“, 1703 INRAIL): plavi ili ljubičasti otisak u r58a je pečat – boja strane,
            // ne samo crno-beli raster (bled otisak u boji ostaje ispod praga mastila)
            if (boja >= PragBojePecata) return ("da", "otisak u boji (plavi/ljubičasti) u r58a – udeo " + boja.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture));
            // v3.3.3 (F2): tekst pečata koji je API pročitao u r58a (reči „API“ posle zamene) – ćirilica ili naziv prevozioca sa pravnom formom, uz trag mastila
            var api = string.Join(" ", reci.Where(w => w.Font == "API").Select(w => w.T ?? "")).Trim();
            if (TekstPecataApi(api) && (mastilo < 0 || mastilo >= 0.005)) return ("da", "tekst pečata pročitan preko API-ja („" + api + "“)");
            // v3.0.4b (6, 72): strana pretamna – ništa se ne može zaključiti
            if (mastilo >= 0.5) return ("nesigurno", "strana pretamna (mastilo " + m + ")");
            // v3.0.4b (2, UID 62): elektronska overa – kod u r58a sa delovima r62 i datumom („54-547893-50089-2154-20261108“)
            var delovi62 = new[] { r62?.Zemlja, r62?.Stanica, r62?.Preduzece, Regex.Replace(r62?.Broj ?? "", @"\D", "") }
                .Select(x => Regex.Replace(x ?? "", @"\D", "")).Where(x => x.Length >= 2).ToList();
            foreach (var w in reci)
            {
                var t = w.T ?? "";
                var grupe = Regex.Matches(t, @"\d+").Cast<Match>().Select(x => x.Value).ToList();
                if (grupe.Count < 3 || !Regex.IsMatch(t, @"^\d+([-/]\d+){2,}$")) continue;
                var datum8 = grupe.Any(g => Regex.IsMatch(g, @"^20\d{2}(0[1-9]|1[0-2])(0[1-9]|[12]\d|3[01])$"));
                var iz62 = grupe.Count(g => delovi62.Any(d => d == g || (d.Length >= 5 && g.Length >= 5 && (d.StartsWith(g) || g.StartsWith(d)))));
                if (datum8 && iz62 >= 2) return ("da", "elektronska overa (kod „" + t + "“ sa delovima r62 i datumom)");
            }
            var tekst = string.Join(" ", reci.Select(w => w.T ?? "")).ToLowerInvariant();
            var kp = new[] { ("Kombinovani", @"kombinov|kjmbin"), ("Prokuplje", @"prokup"), ("Jug Bogdanova", @"bogdanov"), ("UIC", @"(?<![a-z])uic(?![a-z])"), ("PZ 009", @"(?<![a-z])pz\s*0?09") }
                .Where(t => Regex.IsMatch(tekst, t.Item2)).Select(t => t.Item1).ToList();
            var datum = Regex.IsMatch(tekst, @"(?<!\d)\d{1,2}\s*\.\s*\d{1,2}\s*[. ]\s*(20)?\d{2}(?!\d)") || Regex.IsMatch(tekst, @"(?<!\d)\d{1,2}\s+\d{1,2}\s+20\d{2}(?!\d)");
            int Slova(Rec w) => Regex.Replace(w.T ?? "", @"\W", "").Length;
            var nisko = reci.Where(w => w.Pouzdanost < 0.6 && Slova(w) >= 2).ToList();
            var niskoSlova = nisko.Sum(Slova);
            // v3.0.4: kratki fragmenti (1–2 slova, bez oznake rubrike „a)“) – OCR iz zakrivljenog teksta pečata (UID 39: „j r j j j“)
            // v3.0.4b (1, UID 62): pravne forme („a.s.“, „d.o.o.“, „s.r.o.“, „Sp. z o.o.“, „S.A.“, „Kft.“, „GmbH“) i skraćenice velikim
            // slovima („ČD“, „CD“, „KP“) nisu fragmenti pečata
            bool PravnaForma(Rec w) => Regex.IsMatch((w.T ?? "").Trim(',', ';', '.', ' '), @"^(a\.?s|d\.?o\.?o|s\.?r\.?o|sp|z|o\.?o|s\.?a|kft|zrt|gmbh|ag|srl|ltd|bv|nv|spa|as|doo|sro)$", RegexOptions.IgnoreCase);
            bool Skracenica(Rec w) { var s = Regex.Replace(w.T ?? "", @"[^\p{L}]", ""); return s.Length >= 2 && s == s.ToUpperInvariant() && s != s.ToLowerInvariant(); }
            var fragmenti = reci.Where(w => Slova(w) >= 1 && Slova(w) <= 2 && !Regex.IsMatch(w.T ?? "", @"^\(?[a-z]\)$|^\d{1,2}$", RegexOptions.IgnoreCase) && !PravnaForma(w) && !Skracenica(w)).ToList();
            var pouzdane = reci.Where(w => w.Pouzdanost >= 0.6 && Slova(w) >= 2).ToList();
            if (kp.Count >= 2) return ("da", "tekst KP pečata (" + string.Join(", ", kp) + ")" + (datum ? " + datum" : ""));
            if (mastilo >= 0.02 && nisko.Count >= 2 && niskoSlova >= 6) return ("da", "otisak: mastilo " + m + " + nečitljiv/nagnut tekst (" + nisko.Count + " reči)");
            if (mastilo >= 0.02 && fragmenti.Count >= 4) return ("da", "otisak: mastilo " + m + " + fragmenti zakrivljenog teksta (" + fragmenti.Count + ": „" + string.Join(" ", fragmenti.Select(w => w.T)) + "“)");
            if (datum && mastilo >= 0.015) return ("da", "datum otiska u r58a + mastilo " + m);
            // v3.0.4b (5): okvir otiska pod uglom ili okrugao (nije uspravan pravougaonik obrasca)
            if (okviriOtiska > 0 && mastilo >= 0.015) return ("da", "okvir otiska pod uglom (" + okviriOtiska + ") + mastilo " + m);
            // v3.0.4b (3, UID 230): potpis / rukopis prevoznika – mastilo bez kucanog teksta, nečitljiv rukopis (OCR šum), uz vreme ili datum
            // kada ih OCR pročita; rukom pisan datum se često ne pročita, pa je dovoljno mastilo ≥ 0,035 i bar tri reči/fragmenta rukopisa
            var vreme = Regex.IsMatch(tekst, @"(?<!\d)([01]?\d|2[0-3])[:.]\d{2}(?!\d)");
            if (mastilo >= 0.035 && nisko.Count + fragmenti.Count >= 3 && pouzdane.Count <= 2)
                return ("da", "potpis/rukopis: mastilo " + m + " + " + (nisko.Count + fragmenti.Count) + " nečitljive reči rukopisa" + (datum || vreme ? " + datum/vreme" : ""));
            if (mastilo <= 0.0075) return ("ne", "r58a bez mastila (" + m + ")");
            // v3.0.4b (4, UID 146): bez ijednog znaka otiska, potpisa ili koda overe (kucani naziv prevoznika, i kada ga OCR ne pročita) – nema
            if (nisko.Count <= 1 && fragmenti.Count <= 1 && mastilo < 0.035)
                return ("ne", "bez otiska, potpisa i koda overe" + (pouzdane.Count > 0 ? " (kucano „" + string.Join(" ", pouzdane.Select(w => w.T)).Trim() + "“)" : ""));
            if (nisko.Count <= 1 && pouzdane.Count > 0 && fragmenti.Count <= 2)
                return ("ne", "samo kucan tekst u r58a („" + string.Join(" ", pouzdane.Select(w => w.T)).Trim() + "“), bez otiska i datuma");
            return ("nesigurno", "mastilo " + m + ", " + nisko.Count + " nečitljivih reči – nije jasno da li je pečat");
        }
    }
}
