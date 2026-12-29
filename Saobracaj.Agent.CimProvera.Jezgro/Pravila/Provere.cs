using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Saobracaj.Agent.CimProvera.Model;

namespace Saobracaj.Agent.CimProvera.Pravila
{
    /// <summary>
    /// Implementacija pravila po ID-u iz cim_validation_rules_*.json. Svaka metoda vraća pogotke (kada pravilo NIJE
    /// ispunjeno). Pravila iz JSON-a koja ovde nemaju metodu se ne izvršavaju i navode se u izlazu kao "nije implementirano".
    /// </summary>
    internal static class Provere
    {
        public static readonly Dictionary<string, Func<Kontekst, IEnumerable<Pogodak>>> Sve =
            new Dictionary<string, Func<Kontekst, IEnumerable<Pogodak>>>(StringComparer.OrdinalIgnoreCase)
            {
                // general_rules
                // v2.7 (interna odluka KP 2026-11-12): G2, G11, R13, R18, R21-WAGON, X10, X15, R57, R57-DEONICA i KP7 se ne proveravaju.
                ["G1"] = G1, ["G3"] = G3, ["G4"] = G4, ["G5"] = G5, ["G6"] = G6, ["G9"] = G9, ["G12"] = G12,
                // field_rules
                ["R1"] = R1, ["R1-VAT"] = R1Vat, ["R1-ISO"] = k => ZemljaRecima(k, k.C.R1, "1"), ["R4"] = R4, ["R4-VAT"] = R4Vat, ["R4-ISO"] = k => ZemljaRecima(k, k.C.R4, "4"),
                ["R7"] = R7, ["R9"] = R9, ["R10"] = R10,
                ["R12"] = R12, ["R14"] = R14, ["R16"] = R16, ["R18-SPISAK"] = R18Spisak, ["R20"] = R20,
                ["X30"] = X30,
                ["R20-INCO"] = R20Inco, ["R20-INCO-ZASTARELO"] = R20IncoZastarelo, ["R21-MRN99"] = R21Mrn99, ["R20-RUTA"] = R20Ruta, ["R21"] = R21, ["R22"] = R22, ["R23"] = R23,
                ["R24"] = R24, ["R24-NHM6"] = R24Nhm6, ["R25-MASA"] = R25Masa,
                ["R26"] = k => Iznos(k, k.C.R26, "26"), ["R27"] = k => Iznos(k, k.C.R27, "27"), ["R28"] = k => Iznos(k, k.C.R28, "28"),
                ["R29"] = R29, ["R30"] = R30, ["R58A"] = R58A, ["R62"] = R62, ["R62-OBLIK"] = R62Oblik, ["R49"] = R49, ["R50"] = R50,
                // r21_subrules
                ["R21-DESC"] = R21Desc, ["R21-UTI"] = R21Uti, ["R21-IMDG"] = R21Imdg,
                ["R21-MRN"] = R21Mrn, ["R21-EWC"] = R21Ewc, ["R21-CUV"] = R21Cuv,
                // cross_rules
                ["X1"] = X1, ["X2"] = X2, ["X3"] = X3, ["X4"] = X4, ["X5"] = X5, ["X6"] = X6, ["X7"] = X7, ["X8"] = X8,
                ["X9"] = X9, ["X11"] = X11, ["X12"] = X12, ["X13"] = X13, ["X14"] = X14,
                ["X16"] = X16, ["X17"] = X17, ["X19"] = X19, ["X20"] = X20, ["X21"] = X21, ["X22"] = X22, ["X23"] = X23,
                ["X24"] = X24, ["X25"] = X25, ["X26"] = X26, ["X27"] = X27, ["X28"] = X28, ["X29"] = X29, ["X29-NHM6"] = X29Nhm6,
                // company_rules
                ["KP7-PLATILAC"] = KP7Platilac, ["KP7-NIJE-PLATILAC"] = KP7NijePlatilac, ["KP7-NEJASNO"] = KP7Nejasno, ["KP7-INFO"] = KP7Info,
                ["KP57"] = KP57, ["KP2"] = KP2, ["KP3"] = KP3, ["KP5"] = KP5,   // KP6 obrisan u v2.8
                ["SDS-NEDOSTAJE"] = _ => Enumerable.Empty<Pogodak>(),   // v3.8.4 (B7): na nivou voza – SdsProvera
                ["KP7"] = KP7,   // v3.3.5 (B8): ponovo – KP mora biti naveden u r7
                // recommendations (stalni ID iz JSON-a; REC2 obrisan u v2.7)
                ["REC1"] = Rec1, ["REC7"] = Rec7, ["REC8"] = Rec8,   // REC3 i REC6 obrisani u v2.8, REC4 (r57 status/deonica) u v2.8.3
            };

        /// <summary>
        /// Pravila za rubrike prevoznika (49, 50, 58a, 62) – važe samo kada je pošiljalac interni ili je u r62 šifra 3212.
        /// Sva ostala pravila (i R57, KP7, KP57) važe za SVAKI CIM/CUV: na priprema@ stižu samo pošiljke u kojima KP učestvuje.
        /// </summary>
        // v2.8: R58A i R62 važe za svaki list (test 2026-11-13: GK30, CUV_257, CIM COAL 16); KP2 se proverava kada je r62 = 3212
        // v3.8.0 (C1): skupovi pravila se čitaju iz tabele pravila (pravila\tabela_pravila.csv) – jedan izvor (do 3.7.0: { "R49", "R50" })
        public static readonly HashSet<string> SamoKp = TabelaPravila.Skup(r => r.SamoKp);

        /// <summary>Pravila sa filled_by = carrier u JSON-u koja ipak važe uvek (ne zavise od režima KP). v3.8.0 (C1): iz tabele pravila.</summary>
        public static readonly HashSet<string> UvekVazi = TabelaPravila.Skup(r => r.UvekVazi);

        private static readonly string[] Incoterms = { "EXW", "FCA", "CPT", "CIP", "DAP", "DPU", "DDP", "DAF", "DDU" };
        internal static readonly HashSet<string> Eu = new HashSet<string>
        {
            "AT","BE","BG","HR","CY","CZ","DK","EE","FI","FR","DE","GR","HU","IE","IT","LV","LT","LU","MT","NL","PL","PT","RO","SK","SI","ES","SE"
        };

        // =========================================================================================== pomoćne

        private static Pogodak P(string rubrika, string kljuc = null) => new Pogodak(rubrika, kljuc);

        internal static string N(string s) => PraviloKp.Normalizuj(s);
        private static string Cifre(string s) => Regex.Replace(s ?? "", @"\D", "");
        private static bool Prazno(string s) => string.IsNullOrWhiteSpace(s);

        private static string Tekst(ListaRubrika r) =>
            string.Join(" ; ", new[] { r.Tekst }.Concat(r.Stavke.Select(s => s.Sifra + " " + s.Tekst)).Where(x => !Prazno(x)));

        private static bool R7Ima(Kontekst k, string sifra) => k.C.R7.Stavke.Any(s => Cifre(s.Sifra) == sifra);
        private static IEnumerable<SifraTekst> R7Stavke(Kontekst k, string sifra) => k.C.R7.Stavke.Where(s => Cifre(s.Sifra) == sifra);

        /// <summary>Datum YYYY-MM-DD (godina 0000 = nije upisana → uzima se godina iz drugog datuma ili referentnog).</summary>
        internal static DateTime? Datum(string s, int podrazumevanaGodina)
        {
            if (Prazno(s)) return null;
            var m = Regex.Match(s, @"^(\d{4})-(\d{1,2})-(\d{1,2})");
            if (!m.Success) return null;
            int g = int.Parse(m.Groups[1].Value), mes = int.Parse(m.Groups[2].Value), d = int.Parse(m.Groups[3].Value);
            if (g == 0) g = podrazumevanaGodina;
            try { return new DateTime(g, mes, d); } catch { return null; }
        }

        private static double? Broj(string s)
        {
            if (Prazno(s)) return null;
            var t = Regex.Replace(s, @"[^\d,\.]", "");
            if (t.Length == 0) return null;
            // 21.500 / 21,500 / 21500,5 → hiljade vs decimale
            if (Regex.IsMatch(t, @"^\d{1,3}([\.,]\d{3})+$")) t = Regex.Replace(t, @"[\.,]", "");
            else t = t.Replace(",", ".");
            return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : (double?)null;
        }

        // ---- prepoznavanje dokumenata u rubrici 9 / 7.10 ----
        private static readonly Dictionary<string, string[]> KljuceviR9 = new Dictionary<string, string[]>
        {
            [TipDokumenta.IzvoznaDeklaracija] = new[] { "izvoz", "export", "ausfuhr", "vdd", "ex", "ex1", "exa", "ecs", "e mrn", "eas", "830", "jci" },
            [TipDokumenta.TranzitnaDeklaracija] = new[] { "t1", "t2", "t2l", "tranzit", "transit", "ncts", "tad", "versand", "t mrn", "ts mrn", "820", "821" },
            [TipDokumenta.DrugaCarinska] = new[] { "carinsk", "customs", "zoll", "jci", "ens", "deklarac", "declaration", "mrn" },
            // v3.0: „wagonlist“ (bez razmaka, Zmajevo UID 660/763) i slovački „výkaz vozňov“ (FORTRACK UID 380/577) u r9
            [TipDokumenta.SpisakKola] = new[] { "spisak kola", "spisku kola", "wagon list", "wagonlist", "list of wagons", "wagenliste", "liste des wagons", "cit 23", "cit23", "vagon listesi", "kocsijegyz", "vykaz voz" },
            [TipDokumenta.DodatniList] = new[] { "dodatni list", "dodatnih list", "dodatni listovi", "additional sheet", "zusatzblatt", "erganzungsblatt", "erganzungsblaett", "ergaenzungsbl", "potlap", "feuille complementaire" },
            [TipDokumenta.Eur1] = new[] { "eur 1", "eur1", "movement certificate" },
            [TipDokumenta.UverenjeOPoreklu] = new[] { "porekl", "origin", "ursprung", "861" },
            [TipDokumenta.Sertifikat] = new[] { "sertifikat", "certifikat", "certificate", "zertifikat", "fito", "phyto", "veterin", "analiz", "kontrol" },
            [TipDokumenta.Faktura] = new[] { "faktur", "invoice", "rechnung", "facture", "380" },
            [TipDokumenta.AnnexVii] = new[] { "annex vi", "prilog vii", "anhang vii", "kretanju otpada", "movement of waste" },
            [TipDokumenta.IzvestajRadioloski] = new[] { "radiolog", "radiometr", "radio", "radioaktiv" },
            [TipDokumenta.DozvolaOtpad] = new[] { "dozvol", "permit", "genehmigung", "resenje" },
        };

        internal static bool Pominje(string tekst, string tip)
        {
            if (!KljuceviR9.TryGetValue(tip, out var kljucevi)) return false;
            var t = " " + N(tekst) + " ";
            return kljucevi.Any(x =>
            {
                var kx = N(x);
                // kratke oznake (ex, t1, tad…) samo kao cela reč; duže i kao početak reči
                return kx.Length <= 4 ? t.Contains(" " + kx + " ") : t.Contains(" " + kx);
            });
        }

        /// <summary>
        /// v3.1 (3.0.6 tačka 3.1, UID 016/025/026/031/035/045): spisak kola u r9 i sa OCR greškom – „Wagon list“ pročitan kao „list“ / „gon list“ /
        /// „1. list“, „Wagenliste“, „výkaz“, „spisak“, „CIT 23“. „Dodatni list“ i „tovarni list“ nisu spisak.
        /// </summary>
        internal static bool SpisakOcr(string normalizovan)
        {
            var t = " " + (normalizovan ?? "").Trim() + " ";
            if (Regex.IsMatch(t, @" (spisa?k\w*|spisku|vykaz\w*|wagenl\w*|wagonl\w*|vagonl\w*|cit ?-?23) ")) return true;
            // „list“ kao posebna reč (ili „liste“/„lista“), osim „dodatni / tovarni / additional / zusatz / prateci list“
            foreach (Match m in Regex.Matches(t, @"(?<pre>\S+) (?:list|liste|lista|listu) "))
                if (!Regex.IsMatch(m.Groups["pre"].Value, @"^(dodatn\w*|tovarn\w*|additional|zusatz\w*|prateci|accompanying|vagonski|kolski|packing)$")) return true;
            return Regex.IsMatch(t, @"^ (list|liste|lista) ");
        }

        /// <summary>
        /// v3.1 (3.0.6 tačka 2.3, UID 021 – PKP Cargo Werbkowice → Buzău preko SK i HU): pošiljka je KP pošiljka kada prevozni put (r13, r57, r50, r62,
        /// r16/r10/r12/r17, spisak kola) ima Srbiju u bilo kom obliku: UIC 72, oznaka SRB/RS, KP/3212/Kombinovani prevoz, naziv Srbije ili srpskog
        /// graničnog prelaza. Bez toga: „nije KP pošiljka“ – bez KP pravila, bez posla i bez događaja.
        /// </summary>
        internal static bool KpPosiljka(CimList c, IEnumerable<Dokument> dokumenti = null)
        {
            if (c == null) return true;
            if (Cifre(c.R62?.Zemlja) == "72") return true;
            foreach (var sif in new[] { c.R16?.SifraStanice, c.R10?.SifraStanice, c.R12?.Tekst, Motor.RubrikaLista(c, "17")?.Tekst })
                if (Regex.IsMatch(Regex.Replace(sif ?? "", @"\s", ""), @"^72\d{5}")) return true;
            var tekst = string.Join("\n", new[] { Tekst(c.R13), Tekst(c.R7), c.R57?.Tekst, c.R50?.Tekst, c.R58a?.Tekst, c.R62?.Tekst, c.R16?.Tekst, c.R10?.Tekst, c.R12?.Tekst, c.R15?.Tekst, c.R18?.Tekst, c.R21?.Tekst }
                .Where(x => !Prazno(x)));
            if (dokumenti != null)
                tekst += "\n" + string.Join("\n", dokumenti.Where(d => d.Tip == TipDokumenta.SpisakKola).SelectMany(d => d.Spisak).Select(s => (s.PrelazniPut ?? "") + " " + string.Join(" ", s.Prevoznici ?? new List<string>())));
            return SrbijaUTekstu(tekst);
        }

        /// <summary>v3.1: Srbija u tekstu prevoznog puta – UIC 72 uz šifru stanice, SRB/RS kao oznaka mreže, KP / 3212 / Kombinovani prevoz, Srbija, srpski prelazi.</summary>
        internal static bool SrbijaUTekstu(string tekst)
        {
            var t = tekst ?? "";
            if (Regex.IsMatch(t, @"(?<![\d])3212(?!\d)|(?<![\p{L}])KP(?![\p{L}])|Kombinovan|Комбинован", RegexOptions.IgnoreCase)) return true;
            if (Regex.IsMatch(t, @"(?<![\p{L}])(SRB|RS|ŽS|ZS|IŽS|IZS|SK\s?IŽS)(?![\p{L}])")) return true;
            if (Regex.IsMatch(t, @"(?<![\d])72\s?[/\-]?\s?\d{5}(?![\d])")) return true;
            var n = " " + N(t) + " ";
            return Regex.IsMatch(n, @" (srbij\w*|serbi\w*|szerbi\w*|sırbistan|sirbistan|srbsk\w*|subotica|kelebi\w*|sid|tovarnik|dimitrovgrad|vrsac|stamora\w*|presevo|tabanovc\w*|bogojevo|erdut|brasina|zvornik|prijepolje|bijelo polje|vrbnica|horgos|szabadka|beograd|novi sad|nis|pancevo|ruma|sombor|smederevo|prahovo|vreoci|zrenjanin|kraljevo|cacak|valjevo|sabac|lazarevac|ostruznica|kikinda|senta|kragujevac|jagodina|pozarevac|bor|zajecar|uzice|kosjeric|lapovo|krusevac|leskovac|vranje|subotica gr) ");
        }

        /// <summary>v3.1 (3.0.6 tačka 3.1): r18/r21 upućuje na spisak („vidi spisak kola“, „see list“, „siehe Wagenliste“, „see wagon list“, „CIT 23“).</summary>
        internal static bool UpucujeNaSpisak(string tekst)
        {
            var t = " " + N(tekst) + " ";
            return Regex.IsMatch(t, @" (vidi|videti|see|siehe|voir|vedi|lasd|according to|prema|po|wg|wedlug|podle|conform|gemass) (prilozen\w* |attached |beigefugt\w* |enclosed )?(spisa?k\w*|list\w*|wagenl\w*|wagonl\w*|wagon list|cit ?23|vykaz\w*|wykaz\w*) ")
                   || Regex.IsMatch(t, @" (spisak kola|wagon list|wagenliste|list of wagons|cit ?23|wykaz wagon\w*|vykaz voz\w*) ");
        }

        /// <summary>UN/EDIFACT 1001 šifra stavke r9 → vrsta dokumenta (stavka sa šifrom je samo taj dokument: „916 … Frachtbr. CIT 23“ je dodatni list).</summary>
        private static readonly Dictionary<string, string> TipPoSifri = new Dictionary<string, string>
        {
            ["271"] = TipDokumenta.SpisakKola, ["830"] = TipDokumenta.IzvoznaDeklaracija, ["820"] = TipDokumenta.TranzitnaDeklaracija,
            ["821"] = TipDokumenta.TranzitnaDeklaracija, ["822"] = TipDokumenta.TranzitnaDeklaracija, ["380"] = TipDokumenta.Faktura,
            ["865"] = TipDokumenta.Eur1, ["861"] = TipDokumenta.UverenjeOPoreklu, ["916"] = TipDokumenta.DodatniList,
        };

        private static bool R9Pominje(Kontekst k, string tip)
        {
            var stavke = k.C.R9.Stavke;
            if (stavke.Count == 0 || !stavke.Any(s => TipPoSifri.ContainsKey(s.Sifra ?? ""))) return Pominje(Tekst(k.C.R9), tip);
            var bezSifre = new List<string>();
            foreach (var s in stavke)
            {
                if (TipPoSifri.TryGetValue(s.Sifra ?? "", out var t)) { if (t == tip) return true; }
                else bezSifre.Add(s.Tekst);
            }
            return Pominje(string.Join(" ", bezSifre), tip);
        }

        private static bool R710Pominje(Kontekst k, string tip) => R7Stavke(k, "10").Any(s => Pominje(s.Tekst, tip) || (tip != TipDokumenta.SpisakKola && !Prazno(s.Tekst) && Pominje(s.Tekst, TipDokumenta.DrugaCarinska)));

        internal static string NazivTipa(string tip, bool en)
        {
            switch (tip)
            {
                case TipDokumenta.IzvoznaDeklaracija: return en ? "export declaration (EX/VDD)" : "izvozna deklaracija (EX/VDD)";
                case TipDokumenta.TranzitnaDeklaracija: return en ? "transit declaration (T1/T2)" : "tranzitna deklaracija (T1/T2)";
                case TipDokumenta.DrugaCarinska: return en ? "customs document" : "carinski dokument";
                case TipDokumenta.Eur1: return "EUR.1";
                case TipDokumenta.UverenjeOPoreklu: return en ? "certificate of origin" : "uverenje o poreklu";
                case TipDokumenta.Sertifikat: return en ? "certificate" : "sertifikat";
                case TipDokumenta.Faktura: return en ? "invoice" : "faktura";
                case TipDokumenta.SpisakKola: return en ? "wagon list (CIT 23)" : "spisak kola (CIT 23)";
                case TipDokumenta.DodatniList: return en ? "additional sheet" : "dodatni list";
                case TipDokumenta.AnnexVii: return en ? "waste movement document (Annex VII)" : "dokument o kretanju otpada (Annex VII)";
                case TipDokumenta.IzvestajRadioloski: return en ? "radiological report" : "izveštaj o radiološkoj kontroli";
                case TipDokumenta.DozvolaOtpad: return en ? "waste export permit" : "dozvola za izvoz otpada";
                default: return tip;
            }
        }

        /// <summary>Fajl i strane (kada je u jednom PDF-u više dokumenata, npr. "HOLCIM (4).PDF str. 8").</summary>
        private static string Fajlovi(IEnumerable<Dokument> d) =>
            string.Join(", ", d.GroupBy(x => System.IO.Path.GetFileName((x.Fajl ?? "").Split('/').Last()))
                .Select(g => g.Key + (g.SelectMany(x => x.Strane).Any(s => s > 1) || g.Count() > 1
                    ? " str. " + string.Join(", ", g.SelectMany(x => x.Strane).Distinct().OrderBy(s => s)) : "")));

        // ---- kola / UTI ----
        private static List<string> KolaR18(Kontekst k) =>
            k.C.R18.Stavke.Select(s => Cifre(s.Sifra + s.Tekst)).Concat(new[] { Cifre(k.C.R18.Tekst) })
                .Where(x => x.Length == 12).Distinct().ToList();

        private static int BrojKolaUkupno(Kontekst k) =>
            Math.Max(Math.Max(KolaR18(k).Count, BrojKolaUR21(k)), k.Spiskovi.Select(s => s.s.Kola.Select(x => Cifre(x.Broj)).Distinct().Count()).DefaultIfEmpty(0).Max());

        /// <summary>Broj kola naveden rečima u r21: „Nr. 30 empty private wagons“, „30 kola“, „(6 Kocsi)“, „6 Wg“, „31 carri“. 0 ako ga nema.</summary>
        internal static int BrojKolaUR21(Kontekst k) => BrojKolaUTekstu(k.C.R21.Tekst);

        /// <summary>v3.8.3 (B8, R-L691): broj kola iz izričitog polja („Počet vagónů: 29“, „Ilość wagonów:21“ i OCR „llošć wagonéw:21“, „lose wagonow:21“); 0 ako polja nema.</summary>
        internal static int BrojKolaIzPolja(string t)
        {
            // v3.8.3 (B8, N86 – UID 3882 r21 „… OP 226 056 / Počet vagónů/Rechnumg des waggons: 29“ → 56 kola, a voz ima 29): izričito polje „broj kola: N“ ima
            // prednost nad brojem ispred reči, a broj sa vodećom nulom („056“) je deo šifre
            var polje = Regex.Match(t ?? "", @"(?:po[čc]et\s+vag[óo]n\p{L}*|rech\p{L}*\s+des\s+wag+ons?|anzahl\s+(?:der\s+)?wag+[eo]ns?|number\s+of\s+wag+ons|broj\s+(?:kola|vagona)|ilo\p{L}{1,3}\s+wagon[óo]w|\bwagon[óoéeô]w(?=\s*[:;]))[^\d\n]{0,40}?(\d{1,3})(?![\d.,]|[ \-]\d{2}[ \-]\d{3,4})", RegexOptions.IgnoreCase);
            return polje.Success && int.TryParse(polje.Groups[1].Value, out var np) && np > 0 && np < 200 ? np : 0;
        }

        /// <summary>v3.8.5 (B9, N157 – 10966 r21 „22"P" Leere kesselwagen“): oznaka privatnih kola „P“ pod navodnicima između broja i reči se preskače.</summary>
        internal static string BezOznakePrivatnih(string t) => Regex.Replace(t ?? "", "(?<=\\d)\\s*[\"“”„«']\\s?P\\s?[\"“”»']\\s*", " ");

        internal static int BrojKolaUTekstu(string t)
        {
            t = BezOznakePrivatnih(t);
            if (BrojKolaIzPolja(t) is int np && np > 0) return np;
            // v3.3.6 (K1, UID 2105 / posao 3477: r18 „CIT-23 wagon list“ → BrojKola 23, a voz ima 18 kola): broj iz oznake obrasca (CIT 23, CIM 23, K-200, KOL-65) nije broj kola
            // v3.3.7 (K26, UID 2652 r21 „24 / WAGON“): kosa crta između broja i reči kola je dozvoljena
            // v3.4.0 (A8, R-L447 – „reexport docs_12wagons.pdf“): broj zalepljen za reč (bez razmaka) i oblici wagonów / wagony / Waggons / vagónov / вагони
            var m = Regex.Match(t ?? "", @"(?<![\d.,/])(?<!\b(?:CIT|CIM|CUV|K|KOL|ЦИТ)\s?[-–.]?\s?)(?!0\d)(\d{1,3})\s*(?:/\s*)?(?:\p{L}+[\s\-]+){0,3}?(?:kola|vagona|vagon[aiey]?|vag[oó]nov|vag[oó]n[ůy]|wagon(?:s|y|ów|ow)?|waggons?|wgs?\.?|wagen|kocsi|carri|vozů|vozu|vagoane|вагона|вагони|кола)\b", RegexOptions.IgnoreCase);
            return m.Success && int.TryParse(m.Groups[1].Value, out var n) && n > 0 && n < 200 ? n : 0;
        }

        private static int BrojUti(Kontekst k) =>
            Math.Max(k.C.R21.Uti.Select(u => N(u.Broj)).Where(x => x.Length > 0).Distinct().Count(),
                k.Spiskovi.Select(s => s.s.Kola.SelectMany(x => x.Uti).Select(N).Distinct().Count()).DefaultIfEmpty(0).Max());

        private static bool ViseKolaIliTriUti(Kontekst k) => BrojKolaUkupno(k) > 1 || BrojUti(k) >= 3;

        private static bool R18PominjeSpisak(Kontekst k)
        {
            var t = Tekst(k.C.R18);
            return Pominje(t, TipDokumenta.SpisakKola) || Regex.IsMatch(N(t), @"\b(po spisku|prema spisku|vidi spisak|see (wagon )?list|siehe|selon liste|lt spisak|specifikacij\w*|wagon ?list)\b");
        }

        private static bool JeRid(Kontekst k) => N(k.C.R23.Tekst) == "x" || k.C.R21.UnBrojevi.Any(u => !Prazno(u));

        // =========================================================================================== general_rules

        private static IEnumerable<Pogodak> G1(Kontekst k)
        {
            var j = k.C.JeziciPopunjavanja.Select(x => x.ToLowerInvariant()).ToList();
            if (j.Count > 0 && !j.Any(x => x == "de" || x == "fr" || x == "en"))
                yield return P("–", "jezik").D("(" + string.Join(", ", j) + ")");
        }

        /// <summary>Rubrika 9 je prazna, a u mailu su prateći dokumenti: R9 ih navodi sve u jednoj stavci (G3/X9/X20/X22 se tada ne ponavljaju).</summary>
        private static bool R9PraznaObuhvata(Kontekst k) => !k.C.R9.Popunjena && R9Potrebni(k).Count > 0;

        // v3.3.4 (registar R-E277, 027 ex256): priloženost po listu – kada je u mailu više tovarnih listova, dokument drugog voza (spisak „… ex263 ….xlsx“) se ne
        // traži u r9 ovog lista
        private static List<Dokument> R9Potrebni(Kontekst k) =>
            k.Svi.Where(d => (TipDokumenta.JeCarinski(d.Tip) || d.Tip == TipDokumenta.SpisakKola || d.Tip == TipDokumenta.DodatniList) && !(k.ViseListova && k.DrugiVoz(d))).ToList();

        /// <summary>
        /// v3.3.8 (W6, UID 2889 / 4052 – r9 pročitana sa 0,3, spisak u istom PDF-u str. 3–7): spisak kola je priložen, a r9 sa skena nije pouzdano pročitana
        /// (&lt; 0,90, bez API potvrde; OCR ili nečitljiv tekst PDF-a – UID 2889) – nalaz „spisak nije naveden u r9“ nije dokazan (1.1.3, R-L278): ručna provera, ne G3/X9/X20.
        /// </summary>
        internal static bool R9NesigurnaUzSpisak(Kontekst k) =>
            k.Spiskovi.Count > 0 && !(k.C.ApiRubrike?.Contains("9") ?? false) && (!k.C.R9.Popunjena || k.C.R9.Pouzdanost < 0.90);

        private static IEnumerable<Pogodak> G3(Kontekst k)
        {
            if (!ViseKolaIliTriUti(k) || R9PraznaObuhvata(k)) yield break;
            if (R9NesigurnaUzSpisak(k) && !SpisakNavedenR9IliR18(k))
            {
                var i = P("9", "spisak-r9-nesigurno");
                i.Tezina = Tezina.Info; i.SamoInterno = true;
                i.Poruka = "r9 nije pouzdano pročitana (" + Math.Round(k.C.R9.Pouzdanost * 100) + " %), a spisak kola je priložen (" + Fajlovi(k.Spiskovi.Select(x => x.dok)) + ") – ručna provera da li je spisak naveden u r9 (G3/X9/X20 se ne prijavljuju pošiljaocu).";
                yield return i;
                yield break;
            }
            if (k.Spiskovi.Count > 0 && SpisakNavedenR9IliR18(k)) yield break;
            if (k.Spiskovi.Count == 0 && SpisakNaveden(k) == "18" && !k.C.R9.Popunjena)
            {
                // r9 prazna, a r18 upućuje na spisak („WAGON LIST“): spisak se navodi i u r9 (nepriloženost prijavljuje X26)
                yield return P("9", "spisak-r9").D((k.U.Engleski ? "Box 9 is empty, but box 18 says „" : "Rubrika 9 je prazna, a u rubrici 18 piše „") + (k.C.R18.Tekst ?? "").Replace("\n", " / ").Trim()
                    + (k.U.Engleski ? "“ – the wagon list must also be listed in box 9." : "“ – spisak kola se navodi i u rubrici 9."));
                yield break;
            }
            if (k.Spiskovi.Count == 0 && SpisakNaveden(k) != null) yield break; // naveden, a nije priložen: X26
            yield return P("9", "spisak-r9").D(k.Spiskovi.Count > 0
                ? (k.U.Engleski ? "The wagon list is attached (" : "Spisak kola je priložen (") + Fajlovi(k.Spiskovi.Select(s => s.dok)) + (k.U.Engleski ? "), but it is not listed in box 9." : "), ali nije naveden u rubrici 9.")
                : (k.U.Engleski ? "The wagon list is not attached." : "Spisak kola nije priložen."));
        }

        private static IEnumerable<Pogodak> G4(Kontekst k)
        {
            var dodatni = k.Tip(TipDokumenta.DodatniList).ToList();
            if (dodatni.Count == 0) yield break;
            if (!R9Pominje(k, TipDokumenta.DodatniList) || dodatni.SelectMany(d => d.DodatniList).Any(x => !x.BrojPosiljke || !x.DatumPreuzimanja))
                yield return P("9", "dodatni-list");
        }

        /// <summary>G5: rubrika 7 sa šifrom. Od v2.7 se ne odnosi na r13 i r57 (šifra i broj tačke nisu obavezni).</summary>
        private static IEnumerable<Pogodak> G5(Kontekst k)
        {
            if (k.C.R7.Stavke.Any(s => Prazno(s.Sifra) && !Prazno(s.Tekst))) yield return P("7", "sifra-7").S("field", "7");
        }

        private static IEnumerable<Pogodak> G6(Kontekst k)
        {
            if (k.C.R9.Stavke.Any(s => Prazno(s.Sifra) && !Prazno(s.Tekst))) yield return P("9", "r9-sifre");
        }

        private static IEnumerable<Pogodak> G9(Kontekst k)
        {
            if (k.C.ElektronskiIspis && !k.C.NapomenaIspisa) yield return P("–", "ispis");
        }

        /// <summary>G12: zaglavlje informativnog ispisa („Nem fuvarlevél / Kein Frachtbrief“) – dokument nije tovarni list.</summary>
        internal static bool JeInformativniIspis(PravilaSkup p, CimList c)
        {
            if (!p.PoId.TryGetValue("G12", out var def) || string.IsNullOrWhiteSpace(c?.Zaglavlje)) return false;
            var z = " " + Saobracaj.Common.Text.TekstUtil.Kljuc(c.Zaglavlje) + " ";
            var markeri = (def.Json["header_markers"] as Newtonsoft.Json.Linq.JArray)?.Select(x => (string)x) ?? Enumerable.Empty<string>();
            return markeri.Any(m => z.Contains(Saobracaj.Common.Text.TekstUtil.Kljuc(m)));
        }

        private static IEnumerable<Pogodak> G12(Kontekst k)
        {
            if (JeInformativniIspis(k.P, k.C)) yield return P("–", "g12");
        }

        // =========================================================================================== field_rules

        private static IEnumerable<Pogodak> StranaDelovi(Kontekst k, Strana s, string broj, bool potpis)
        {
            if (!s.Popunjena) { yield return P(broj, "r" + broj).D(k.U.Engleski ? "(box is empty)" : "(rubrika je prazna)"); yield break; }
            if (!k.Citljivo(s, broj)) yield break;
            var fali = new List<string>();
            if (Prazno(s.Naziv)) fali.Add(k.U.Engleski ? "name" : "naziv");
            // v2.8: adresa po sadržaju cele rubrike (i kada je u istom redu sa nazivom – CIM COAL 16: „…, Balkanska street 13,
            // 11000 Belgrade, Serbia“); greška „adresa“ samo kada nema ni ulice ni mesta, „mesto“ kada je upisana samo ulica (GK30)
            var ceo = Regex.Replace((s.Tekst ?? "") + " " + (s.Adresa ?? ""), @"\s+", " ");
            var imaMesto = Regex.IsMatch(ceo, @"(?<!\d)\d{4,6}(?!\d)\s*-?\s*\p{L}{3,}|\p{L}{3,}\s*,?\s*(?<!\d)\d{4,6}(?!\d)\s*(,|$)|(?<!\p{L})[A-Z]{1,2}-\d{4,5}\s+\p{L}{3,}")
                           || (!Prazno(s.Adresa) && !Regex.IsMatch(s.Adresa.Trim(), @"\p{L}{2,}\.?\s+\d{1,5}\s*[a-zA-Z]?$"));
            var imaUlicu = Regex.IsMatch(ceo, @"\p{L}{3,}\.?\s+\d{1,4}\s*[a-zA-Z]?(?!\d)|(?<!\p{L})(bb|b\.b\.)(?!\p{L})", RegexOptions.IgnoreCase);
            if (!imaMesto && !imaUlicu) fali.Add(k.U.Engleski ? "address" : "adresa");
            else if (!imaMesto) fali.Add(k.U.Engleski ? "postcode and place" : "poštanski broj i mesto");
            // Greška je samo kada zemlje nema; zemlja upisana rečima („Srbija“, „Italy“) je upozorenje R1-ISO / R4-ISO.
            // v2.8.2: zemlja se traži samo u redovima adrese – „Louis Dreyfus Company Hungary Kft.“ nije zemlja
            Pogodak proveriteZemlju = null;
            if (!Regex.IsMatch((s.SifraZemlje ?? "").Trim(), @"^[A-Za-z]{2,3}$") && !ZemljaUAdresi(s))
            {
                // v2.8.4: r4 sa nepoznatom reči na kraju adrese („36043 Camisano Vicenlino (VI), Hay“ – OCR pokvario „Italy“), a uputna
                // stanica je u inostranstvu (r10/r12) – napomena „proverite zemlju“, ne greška „nedostaje zemlja“
                var iso4 = broj == "4" ? ZemljaLista(k, "4") : null;
                var rec = broj == "4" ? NepoznataRecNaKrajuAdrese(s) : null;
                if (iso4 != null && iso4 != "RS" && rec != null)
                {
                    proveriteZemlju = P(broj, "r" + broj).D(k.U.Engleski
                        ? "Please check the country (according to box 10/12: " + iso4 + ") – at the end of the address is entered: „" + rec + "“."
                        : "Proverite zemlju (prema r10/r12: " + iso4 + ") – na kraju adrese upisano: „" + rec + "“.").Pr(iso4);
                    proveriteZemlju.Tezina = Tezina.Upozorenje;
                    proveriteZemlju.Poruka = k.U.Engleski ? "Please check the country (according to box 10/12: " + iso4 + ")." : "Proverite zemlju (prema r10/r12: " + iso4 + ").";
                }
                // v3.3.7 (K16, J12 / 1.1.5: UID 2605 „Saluzzo (CN) – Italy“, UID 2652 r1 „Serbia“ ispod štampanog „Potpis/Unterschrift“, „RAVENNA – ITALY“):
                // zemlja napisana rečima bilo gde u adresi ili rečima rubrike je UPOZORENJE; GREŠKA samo kada država uopšte nije navedena
                // v3.8.0 (C4, N11 – R-L463 i u ovoj putanji): oblik je već ISO 3166 („CZ“) – nema nalaza „upisano CZ – upisati CZ“, a zemlja nije „nedostaje“
                else if (ZemljaRecimaURubrici(k, s, broj) is string oblikIso && JeVecIso(oblikIso)) { }
                else if (ZemljaRecimaURubrici(k, s, broj) is string oblik)
                {
                    var iso = Zemlje.Iso(oblik);
                    proveriteZemlju = P(broj, "r" + broj + "-iso").D((k.U.Engleski ? "Country entered in words („" : "Zemlja upisana rečima („") + oblik + "“)"
                        + (iso != null ? (k.U.Engleski ? " – enter the country according to ISO 3166: " : " – zemlju upisati po ISO 3166: ") + iso + "." : "."));
                    if (iso != null) proveriteZemlju.Pr(iso);
                    proveriteZemlju.Tezina = Tezina.Upozorenje;
                    proveriteZemlju.Poruka = k.U.Engleski ? "Box " + broj + ": enter the country according to ISO 3166." : "Rubrika " + broj + ": zemlju upisati po ISO 3166.";
                }
                else fali.Add(k.U.Engleski ? "country (ISO 3166 code)" : "zemlja (ISO 3166 šifra)");
            }
            if (proveriteZemlju != null) yield return proveriteZemlju;
            if (potpis && !s.Potpis && !k.C.R62.Popunjena) fali.Add(k.U.Engleski ? "signature" : "potpis");
            if (fali.Count > 0)
            {
                var pg = P(broj, "r" + broj).D((k.U.Engleski ? "Missing: " : "Nedostaje: ") + string.Join(", ", fali) + ".");
                // v2.8: primer zemlje iz samog lista (r4: uputna stanica r10/r12; r1: r16/r17), ne fiksni „npr. HU“
                var iso = ZemljaLista(k, broj);
                var osnovni = k.P.PoId.TryGetValue("R" + broj, out var def) ? (string)def.Json[k.U.Engleski ? "primer_en" : "primer"] ?? (string)def.Json["primer"] : null;
                if (iso != null && osnovni != null && Regex.IsMatch(osnovni, @"\((npr|e\.g)\.\s*[A-Z]{2}\)"))
                    pg.Pr(Regex.Replace(osnovni, @"\((npr|e\.g)\.\s*[A-Z]{2}\)", m => "(" + m.Groups[1].Value + ". " + iso + ")"));
                yield return pg;
            }
        }

        /// <summary>
        /// v2.8.4: reč na kraju adrese, posle poštanskog broja i mesta i zareza („…, 36043 Camisano Vicenlino (VI), Hay“), koja nije
        /// naziv zemlje – verovatno pokvaren naziv zemlje; null ako je nema.
        /// </summary>
        internal static string NepoznataRecNaKrajuAdrese(Strana s)
        {
            var redovi = ((s?.Tekst ?? "") + "\n" + (s?.Adresa ?? "")).Split('\n').Select(x => x.Trim()).Where(x => Regex.IsMatch(x, @"\p{L}")).ToList();
            foreach (var red in redovi.AsEnumerable().Reverse())
            {
                var m = Regex.Match(red, @"(?<!\d)\d{4,6}(?!\d)[^,\n]*,\s*(?<rec>\p{L}{2,15})\s*\.?\s*$");
                if (!m.Success) continue;
                var rec = m.Groups["rec"].Value;
                return Zemlje.Iso(rec) != null || Regex.IsMatch(rec, @"^[A-Z]{2}$") ? null : rec;
            }
            return null;
        }

        /// <summary>UIC 920-14 šifra zemlje → ISO 3166 (za primer zemlje u r1/r4).</summary>
        internal static readonly Dictionary<string, string> UicIso = new Dictionary<string, string>
        {
            ["72"] = "RS", ["55"] = "HU", ["54"] = "CZ", ["56"] = "SK", ["53"] = "RO", ["52"] = "BG", ["78"] = "HR", ["79"] = "SI", ["80"] = "DE", ["81"] = "AT",
            ["83"] = "IT", ["51"] = "PL", ["44"] = "BA", ["50"] = "BA", ["62"] = "ME", ["65"] = "MK", ["73"] = "GR", ["75"] = "TR", ["87"] = "FR", ["88"] = "BE",
            ["84"] = "NL", ["85"] = "CH", ["86"] = "DK", ["74"] = "SE", ["70"] = "GB", ["71"] = "ES", ["94"] = "PT", ["25"] = "LV", ["24"] = "LT", ["26"] = "EE",
        };

        /// <summary>ISO šifra zemlje strane iz lista: r4 → uputna stanica (r10 zemlja, r12 UIC), r1 → otpravna stanica (r16, r17); null ako se ne zna.</summary>
        internal static string ZemljaLista(Kontekst k, string broj)
        {
            string IzNaziva(string n) => string.IsNullOrWhiteSpace(n) ? null : Zemlje.Iso(n) is string x ? x
                : Regex.IsMatch(n.Trim(), @"^\d{2}$") && UicIso.TryGetValue(n.Trim(), out var u) ? u : Regex.IsMatch(n.Trim(), @"^[A-Za-z]{2}$") ? n.Trim().ToUpperInvariant() : null;
            string IzSifre(string s) { var c = Regex.Replace(s ?? "", @"\D", ""); return c.Length >= 2 && UicIso.TryGetValue(c.Substring(0, 2), out var u) ? u : null; }
            return broj == "4" ? IzNaziva(k.C.R10.Zemlja) ?? IzSifre(k.C.R12.Tekst) ?? IzSifre(k.C.R10.SifraStanice)
                               : IzNaziva(k.C.R16.Zemlja) ?? IzSifre(k.C.R16.SifraStanice);
        }

        /// <summary>v3.0.1: zajednički rečnik naziva zemalja (<see cref="Zemlje.Nazivi"/>).</summary>
        internal static Dictionary<string, string> IsoPoNazivu => Zemlje.Nazivi;

        /// <summary>
        /// v2.8.2: naziv zemlje je u redovima ADRESE, a ne samo u nazivu firme („Louis Dreyfus Company Hungary Kft.“, „Elektroprivreda
        /// Srbije“). Iz teksta rubrike se izbacuje naziv (prvi deo upisa), pa se zemlja traži u ostatku.
        /// </summary>
        /// <summary>v3.3.7 (K16): oblik zemlje (naziv, ćirilica, skraćenica) u adresi rubrike ili u rečima okvira rubrike (i ispod štampanog natpisa); null ako ga nema.</summary>
        internal static string ZemljaRecimaURubrici(Kontekst k, Strana s, string broj)
        {
            var reci = k.C.ReciRubrika != null && k.C.ReciRubrika.TryGetValue(broj, out var rr) && rr != null ? string.Join(" ", rr.Select(w => w.T)) : "";
            // naziv firme nije zemlja („Louis Dreyfus Company Hungary Kft.“) – iz reči rubrike se izbacuje naziv
            var naziv = (s?.Naziv ?? "").Trim();
            if (naziv.Length > 0) { var i = reci.IndexOf(naziv, StringComparison.OrdinalIgnoreCase); if (i >= 0) reci = reci.Remove(i, naziv.Length); else reci = ""; }
            foreach (var t in new[] { AdresaBezNaziva(s), reci })
            {
                var z = Zemlje.Nadji(t);
                if (!string.IsNullOrEmpty(z) && Zemlje.Iso(z) != null) return z;
            }
            return null;
        }

        internal static bool ZemljaUAdresi(Strana s)
        {
            if (s == null || Prazno(s.NazivZemlje)) return false;
            // v3.0.1: skraćenica („SRB“, „SR“) samo velikim slovima – „Sr.“ u adresi nije zemlja
            var z = s.NazivZemlje.Trim();
            var skr = Zemlje.Skracenice.ContainsKey(z);
            return Regex.IsMatch(AdresaBezNaziva(s), @"(?<!\p{L})" + Regex.Escape(z) + @"(?!\p{L})", skr ? RegexOptions.None : RegexOptions.IgnoreCase);
        }

        /// <summary>Tekst rubrike bez naziva firme (prvi deo upisa) – redovi adrese, za zemlju (v2.8.2/2.8.3).</summary>
        internal static string AdresaBezNaziva(Strana s)
        {
            if (s == null) return "";
            var tekst = s.Tekst ?? "";
            string adresa;
            // naziv: parsirani naziv, a kada je on ceo upis (cifre, predugačak) – prvi deo do zareza ili novog reda
            var naziv = (s.Naziv ?? "").Trim();
            if (Prazno(naziv) || Regex.IsMatch(naziv, @"\d") || naziv.Length > 60) naziv = Regex.Split(tekst.Trim(), @"\s*[,\n]\s*")[0];
            // v2.8.4 (4.2): ceo upis u jednom redu („DP World Serbia Carinska 1 Novi Sad Serbia“) – naziv je samo deo do adrese
            // (ulica sa brojem ili poštanski broj); zemlja POSLE mesta/poštanskog broja je zemlja, a ne deo naziva
            var adr = Regex.Match(naziv, @"(?<=\s)\p{L}[\p{L}\-]{2,}\.?\s+\d{1,4}[a-zA-Z]?(?!\d)|(?<=\s)(?:[A-Z]{1,2}-)?\d{4,6}(?!\d)");
            if (adr.Success && adr.Index > 0) naziv = naziv.Substring(0, adr.Index).Trim();
            if (!Prazno(naziv) && tekst.IndexOf(naziv, StringComparison.OrdinalIgnoreCase) is int i && i >= 0)
                adresa = tekst.Remove(i, naziv.Length);
            else
            {
                var redovi = tekst.Split('\n');
                adresa = redovi.Length > 1 ? string.Join("\n", redovi.Skip(1)) : tekst;
            }
            adresa += "\n" + (s.Adresa ?? "");
            return adresa;
        }

        /// <summary>v3.8.0 (C4, N11): upisani oblik zemlje je već ISO 3166 šifra (dva slova, „CZ“, „cz.“) koja se poklapa sa šifrom zemlje.</summary>
        internal static bool JeVecIso(string oblik)
        {
            var o = (oblik ?? "").Trim().TrimEnd('.').Trim();
            var iso = Zemlje.Iso(o.ToUpperInvariant());
            return o.Length == 2 && iso != null && iso.Length == 2 && string.Equals(o, iso, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>R1-ISO / R4-ISO: zemlja upisana rečima umesto ISO 3166 šifre – upozorenje, sa predlogom iz istog upisa.</summary>
        private static IEnumerable<Pogodak> ZemljaRecima(Kontekst k, Strana s, string broj)
        {
            if (!s.Popunjena || !k.Citljivo(s, broj) || Regex.IsMatch((s.SifraZemlje ?? "").Trim(), @"^[A-Za-z]{2,3}$") || !ZemljaUAdresi(s)) yield break;
            var iso = Zemlje.Iso(s.NazivZemlje) ?? "";
            var skr = Zemlje.Skracenice.ContainsKey(s.NazivZemlje.Trim());
            var upisano = Regex.Match(s.Tekst ?? "", @"(?<!\p{L})" + Regex.Escape(s.NazivZemlje) + @"(?!\p{L})", skr ? RegexOptions.None : RegexOptions.IgnoreCase).Value;
            if (upisano.Length == 0) upisano = s.NazivZemlje;
            // v3.3.14 (D6, UID 3791 – R-L463): upisano je već ISO 3166 („CZ“) – nema napomene „upisano ‚CZ‘ – upisati CZ“
            if (iso.Length == 2 && string.Equals(upisano.Trim().TrimEnd('.'), iso, StringComparison.OrdinalIgnoreCase)) yield break;
            // predlog: ISO šifra sa nazivom zemlje („RS (Srbija)“) – adresa sa lista se ne prepisuje (OCR može biti nepouzdan)
            var naziv = !skr && upisano == upisano.ToUpperInvariant() ? CultureInfo.GetCultureInfo("sr-Latn-RS").TextInfo.ToTitleCase(upisano.ToLowerInvariant()) : upisano;
            string predlog = iso.Length > 0 ? (skr ? iso : iso + " (" + naziv + ")") : null;
            // v3.0.1 (odluka korisnika 18.11.): zemlja postoji u bilo kom obliku (naziv, ćirilica, „SRB“, „SR“) – samo upozorenje „zemlju upisati po ISO 3166: RS“
            yield return P(broj, "iso-" + broj).S("country", upisano)
                .D((k.U.Engleski ? "Country entered as „" : "Zemlja je upisana kao „") + upisano + "“" + (iso.Length > 0
                    ? (k.U.Engleski ? " – enter the country according to ISO 3166: " : " – zemlju upisati po ISO 3166: ") + iso + "."
                    : (k.U.Engleski ? " – enter the country according to ISO 3166." : " – zemlju upisati po ISO 3166.")))
                .Pr(predlog);
        }

        private static IEnumerable<Pogodak> R1(Kontekst k) => StranaDelovi(k, k.C.R1, "1", true);
        private static IEnumerable<Pogodak> R4(Kontekst k) => StranaDelovi(k, k.C.R4, "4", false);

        private static bool EuRazmena(Kontekst k) =>
            Eu.Contains((k.C.R1.SifraZemlje ?? "").ToUpperInvariant()) && Eu.Contains((k.C.R4.SifraZemlje ?? "").ToUpperInvariant());

        private static IEnumerable<Pogodak> R1Vat(Kontekst k)
        {
            if (EuRazmena(k) && Prazno(k.C.R1.Pdv)) yield return P("1", "pdv-1");
        }

        private static IEnumerable<Pogodak> R4Vat(Kontekst k)
        {
            if (EuRazmena(k) && Prazno(k.C.R4.Pdv)) yield return P("4", "pdv-4");
        }

        private static readonly HashSet<string> R7SamoZnacenje = new HashSet<string> { "1", "2", "6", "7", "8", "24" };

        private static IEnumerable<Pogodak> R7(Kontekst k)
        {
            if (!k.C.R7.Popunjena || !k.Citljivo(k.C.R7, "7")) yield break;
            foreach (var s in k.C.R7.Stavke)
            {
                var sifra = Cifre(s.Sifra);
                if (sifra.Length == 0) continue;
                var def = k.P.R7[sifra];
                if (def == null) continue;
                if (Prazno(s.Tekst))
                    yield return P("7", "r7-" + sifra).S("code", "7." + sifra).S("requires", (string)def["requires"] == "meaning_text" ? (string)def["text"] : (string)def["requires"]);
            }
        }

        private static IEnumerable<Pogodak> R9(Kontekst k)
        {
            if (k.C.R9.Popunjena) yield break;
            var potrebni = R9Potrebni(k);
            if (potrebni.Count > 0 || k.C.R21.Mrn.Count > 0 || k.C.R21.Arc.Count > 0)
                yield return P("9", "r9-prazno").D((k.U.Engleski ? "Box 9 is empty; enter: " : "Rubrika 9 je prazna; navesti: ")
                    + string.Join(", ", potrebni.GroupBy(d => d.Tip).Select(g => NazivTipa(g.Key, k.U.Engleski) + " (" + Fajlovi(g) + ")")) + ".")
                    .Pr(string.Join("; ", potrebni.Select(d => d.Tip).Distinct().Select(t => (SifraPriloga(t, k.U.Engleski) + " " + NazivTipa(t, k.U.Engleski)).Trim())));
        }

        /// <summary>UN/EDIFACT 1001 šifra priloga za predlog upisa u r9.</summary>
        internal static string SifraPriloga(string tip, bool en = false)
        {
            switch (tip)
            {
                case TipDokumenta.SpisakKola: return en ? "<code>" : "<šifra>";   // v2.8: šifra za spisak kola nije potvrđena (271 = packing list)
                case TipDokumenta.IzvoznaDeklaracija: return "830";
                case TipDokumenta.TranzitnaDeklaracija: return "820";
                case TipDokumenta.Faktura: return "380";
                case TipDokumenta.Eur1: return "865";
                case TipDokumenta.UverenjeOPoreklu: return "861";
                default: return "";
            }
        }

        private static IEnumerable<Pogodak> R10(Kontekst k)
        {
            var r = k.C.R10;
            if (!r.Popunjena) { yield return P("10", "r10"); yield break; }
            // v3.1 (3.0.6 tačka 3.4, UID 003 – „Lovosice“ u levom delu r10, OCR pročitao samo „Czech Republic“): na skenu, kada je pročitana samo
            // zemlja, a veći deo mastila rubrike nije pokriven pročitanim rečima (pokrivenost < 0,6), stanica verovatno postoji – nema dokaza za grešku,
            // samo INTERNO „r10: stanica nije pročitana – proveriti ručno“
            // (i obrnuto, UID 016: „SAN MARTINO DI LUPARI … (IT)ALY“ – zemlja odsečena)
            if (k.Ocr && Prazno(r.Stanica) != Prazno(r.Zemlja) && Motor.MeraRubrike(k.C, "10", true) is Citljivost.Mera m10 && m10.Pokrivenost >= 0 && m10.Pokrivenost < 0.6)
            {
                yield return new Pogodak("10", "r10-necitljivo")
                {
                    Tezina = Tezina.Info, SamoInterno = true,
                    Poruka = k.U.Engleski ? "Box 10: the " + (Prazno(r.Stanica) ? "station" : "country") + " was not read (part of the box is not recognized) – check manually."
                                           : "r10: " + (Prazno(r.Stanica) ? "stanica" : "zemlja") + " nije pročitana (deo rubrike nije prepoznat) – proveriti ručno.",
                }.D((k.U.Engleski ? "Read: " : "Pročitano: ") + (r.Tekst ?? "").Replace("\n", " / ") + " (" + m10.Opis() + ")");
                yield break;
            }
            if (k.Citljivo(r, "10") && (Prazno(r.Stanica) || Prazno(r.Zemlja))) yield return P("10", "r10");
        }

        private static IEnumerable<Pogodak> R12(Kontekst k)
        {
            if (!k.C.R12.Popunjena && Prazno(k.C.R10.SifraStanice)) yield return P("12", "r12");
        }

        /// <summary>R14 (upozorenje, v2.7): samo kada je r14 prazna – preporuka da se upiše broj ponude KP. Bilo kakav broj je dovoljan.</summary>
        private static IEnumerable<Pogodak> R14(Kontekst k)
        {
            var r = k.C.R14;
            if (r.Popunjena || r.Status == StatusRubrike.Necitljivo) yield break;
            // v2.9.2 (1): broj ponude KP je već naveden u r7 ili r13 („KP Ponuda 8957“) – preporuka nije potrebna
            if (PonudaKonteksta(k).Broj.HasValue) yield break;
            yield return P("14", "r14");
        }

        private static IEnumerable<Pogodak> R16(Kontekst k)
        {
            var r = k.C.R16;
            if (!r.Popunjena) { yield return P("16", "r16").D(k.U.Engleski ? "(box is empty)" : "(rubrika je prazna)"); yield break; }
            if (!k.Citljivo(r, "16")) yield break;
            var fali = new List<string>();
            if (Prazno(r.Mesto) && Prazno(r.SifraStanice)) fali.Add(k.U.Engleski ? "place/station" : "mesto/stanica");
            // Kućice mesec–dan–čas sa mastilom koje OCR ne može da pročita: upozorenje o čitljivosti; prazne kućice: greška.
            var kuciceNecitljive = Prazno(r.Datum) && r.KuciceStanje == StatusRubrike.Necitljivo;
            var vreme = new List<string>();
            if (kuciceNecitljive) k.Necitljive.Add("16");
            else
            {
                if (Prazno(r.Datum)) vreme.Add(k.U.Engleski ? "date" : "datum");
                if (Prazno(r.Cas)) vreme.Add(k.U.Engleski ? "time (hour)" : "vreme (čas)");
            }
            // v3.0.1 (odluka korisnika 18.11.): datum i vreme preuzimanja upisuje se pri preuzimanju. Dok list nema pečat ili potpis prevoznika
            // (radna verzija), nedostatak datuma i vremena je UPOZORENJE sa napomenom; sa pečatom/potpisom – greška; nesigurno – upozorenje + INTERNO.
            var overa = vreme.Count > 0 ? OveraPrevoznika(k) : Overa.Da;
            if (overa == Overa.Da) { fali.AddRange(vreme); vreme.Clear(); }
            if (fali.Count > 0) yield return P("16", "r16").D((k.U.Engleski ? "Missing: " : "Nedostaje: ") + string.Join(", ", fali) + ".");
            if (vreme.Count > 0)
            {
                var pg = P("16", "r16-vreme").D((k.U.Engleski ? "Missing: " : "Nedostaje: ") + string.Join(", ", vreme) + "."
                    + (k.U.Engleski ? " After validation (carrier's stamp) a missing date and time will be treated as an error." : " Posle overe (pečat prevoznika) nedostatak datuma i vremena smatraće se greškom."));
                pg.Tezina = Tezina.Upozorenje;
                yield return pg;
                if (overa == Overa.Nesigurno)
                {
                    var i = P("16", "r16-pecat");
                    i.Tezina = Tezina.Info; i.SamoInterno = true;
                    i.Poruka = (k.U.Engleski ? "r16: carrier's stamp not reliably recognised – missing date/time reported as a warning; check manually (" : "r16: pečat nije pouzdano prepoznat – nedostatak datuma i vremena prijavljen kao upozorenje; proveriti ručno (")
                               + OveraOpis(k) + ").";
                    yield return i;
                }
            }
        }

        internal enum Overa { Ne, Da, Nesigurno }

        /// <summary>v3.3.7 (K-PRAZNO, 1.1.3): prazna obavezna rubrika je GREŠKA sa pečatom ili bez (ranije: bez pečata upozorenje „posle overe“).</summary>
        internal static readonly bool PraznaUvekGreska = true;

        /// <summary>
        /// v3.0.1 (1.1): da li list ima pečat ili potpis prevoznika (overen pri preuzimanju).
        /// <list type="bullet">
        /// <item>ispis elektronskog tovarnog lista – overen (prevoznik ga je izdao);</item>
        /// <item>„draft / nacrt / radna verzija / Entwurf“ u nazivu fajla ili zaglavlju – nije overen;</item>
        /// <item>digitalni dokument (tekst PDF-a, Word, Excel) – nema pečata (radna verzija);</item>
        /// <item>sken: r58a bez mastila – nije overen; r58a sa prevoznikom (šifra/naziv) i mastilom pečata – overen; inače nesigurno.</item>
        /// </list>
        /// </summary>
        internal static Overa OveraPrevoznika(Kontekst k)
        {
            var c = k.C;
            if (c.ElektronskiIspis) return Overa.Da;
            var ime = System.IO.Path.GetFileName((k.Dok?.Fajl ?? "").Split('/').Last());
            if (Regex.IsMatch(ime + " " + (c.Zaglavlje ?? ""), @"(?i)(?<!\p{L})(draft|nacrt|radna verzija|entwurf|proforma|pro forma|predlog)(?!\p{L})")) return Overa.Ne;
            if (!k.Ocr) return Overa.Ne;
            // v3.0.4: merilo pečata iz čitača (tekst KP pečata / otisak / datum otiska; kucani tekst nije pečat)
            if (c.PecatPrevoznika == "da") return Overa.Da;
            if (c.PecatPrevoznika == "ne") return Overa.Ne;
            if (c.PecatPrevoznika == "nesigurno") return Overa.Nesigurno;
            var r = c.R58a;
            var mast = c.MastiloR58a;
            if (!r.Popunjena && mast >= 0 && mast <= PragMastilaPecata * 0.25) return Overa.Ne;
            if (r.Popunjena && ImaPrevoznika58a(k, r) && mast >= PragMastilaPecata) return Overa.Da;
            return Overa.Nesigurno;
        }

        /// <summary>v3.0.4 (6): stanje pečata i znak odluke – za ANALIZA.md (svaki list).</summary>
        internal static string OpisPecata(Kontekst k)
        {
            var c = k.C;
            var o = OveraPrevoznika(k);
            var st = o == Overa.Da ? "postoji" : o == Overa.Ne ? "nema" : "nesigurno";
            string znak;
            if (c.ElektronskiIspis) znak = "ispis elektronskog tovarnog lista";
            else if (Regex.IsMatch(System.IO.Path.GetFileName((k.Dok?.Fajl ?? "").Split('/').Last()) + " " + (c.Zaglavlje ?? ""), @"(?i)(?<!\p{L})(draft|nacrt|radna verzija|entwurf|proforma|pro forma|predlog)(?!\p{L})")) znak = "radna verzija (draft / nacrt u nazivu ili zaglavlju)";
            else if (!k.Ocr) znak = "digitalni dokument (tekst PDF-a, Word, Excel) – bez pečata";
            else if (c.PecatZnak.Length > 0) znak = c.PecatZnak;
            else znak = OveraOpis(k);
            return st + " – " + znak;
        }

        /// <summary>Mastilo u r58a (udeo površine) od kog se smatra da pored kucanog teksta postoji pečat/potpis.</summary>
        internal const double PragMastilaPecata = 0.03;

        private static string OveraOpis(Kontekst k) =>
            "r58a: " + (k.C.R58a.Popunjena ? "„" + Regex.Replace(k.C.R58a.Tekst ?? "", @"\s+", " ").Trim() + "“" : "prazna")
            + (k.C.MastiloR58a >= 0 ? ", mastilo " + k.C.MastiloR58a.ToString("0.000", CultureInfo.InvariantCulture) : "");

        /// <summary>R18-SPISAK (upozorenje, v2.7 – jedini nalaz za r18): r18 upućuje na spisak kola, a spisak nije priložen.</summary>
        private static IEnumerable<Pogodak> R18Spisak(Kontekst k)
        {
            if (k.SpiskoviSaDosijeom.Count > 0 || !R18PominjeSpisak(k)) yield break;   // v2.8.4: spisak iz dosijea pošiljke je priložen
            // v3.3.4 (registar R-L139, 2231/2403): kada i r9 navodi spisak, X26 i R18-SPISAK su isti problem („spisak nije priložen“) – isti ključ, pa se
            // prikazuje jedan nalaz, a drugi je „takođe“ uz njega
            yield return P("18", R9Pominje(k, TipDokumenta.SpisakKola) ? "spisak-nije-prilozen" : "r18-spisak").D((k.U.Engleski ? "Entered: „" : "Upisano: „") + Regex.Replace(k.C.R18.Tekst ?? "", @"\s+", " ").Trim() + "“.");
        }

        private static IEnumerable<Pogodak> R20(Kontekst k)
        {
            if (!k.C.R20.Popunjena) yield return P("20", "r20");
        }

        private static (string kod, string mesto)? Incoterm(Kontekst k)
        {
            // „D A F“ u kućicama obrasca → „DAF“
            var t = k.C.R20.Tekst ?? "";
            foreach (var kod in Incoterms) t = Regex.Replace(t, @"(?<![A-Za-z])" + kod[0] + @"\s" + kod[1] + @"\s" + kod[2] + @"(?![A-Za-z])", kod);
            foreach (var kod in Incoterms)
            {
                var m = Regex.Match(t, @"(?<![A-Za-z])" + kod + @"(?![A-Za-z])");
                if (!m.Success) continue;
                var mesto = t.Substring(m.Index + m.Length);
                mesto = Regex.Replace(mesto, @"\bINCOTERMS?\s*(20\d\d)?\b", "", RegexOptions.IgnoreCase);
                mesto = mesto.Trim(' ', ':', '-', '–', ',', '.', '(', ')', '"', '„', '“', '\n', '\r', '\t');
                // v3.0 (odluka korisnika 18.11., mail 782 „Franko prevoznina (X) x Dragoman / FCA“): mesto upisano u koloni „jusqu'à / bis“
                // (isti red sa „Franko“, ispred šifre) je mesto uz Incoterms – nema upozorenja da mesto nedostaje
                if (mesto.Length == 0) mesto = MestoIzKoloneBis(t.Substring(0, m.Index) + " " + t.Substring(m.Index + m.Length));
                return (kod, mesto);
            }
            return null;
        }

        /// <summary>
        /// v3.0: mesto iz kolone „jusqu'à / bis / do“ rubrike 20 – tekst rubrike bez natpisa polja (Franko, prevoznina, Frachtfrei, port payé,
        /// oznaka „X“, Incoterms). Reč od bar 3 slova je mesto („Dragoman“); inače prazno.
        /// </summary>
        internal static string MestoIzKoloneBis(string tekst)
        {
            var t = Regex.Replace(tekst ?? "", @"(?i)\b(franko\w*|franco\w*|frankatur\w*|nefranko|unfrei|prevoznin\w*|troškov\w*|troskov\w*|plaćanj\w*|placanj\w*|frachtfrei|fracht\w*|kostenfrei|port|pay[ée]|jusqu'?\s*[àa]|bis|do|incoterms?|20(10|20)|carriage|paid|free|delivered|to)\b", " ");
            t = Regex.Replace(t, @"\(\s*[xX]\s*\)|(?<!\p{L})[xX](?!\p{L})", " ");
            var reci = Regex.Matches(t, @"\p{L}[\p{L}\-\.]{2,}").Cast<Match>().Select(x => x.Value.Trim('.', '-')).Where(x => x.Length >= 3).ToList();
            return reci.Count == 0 ? "" : string.Join(" ", reci);
        }

        private static IEnumerable<Pogodak> R20Inco(Kontekst k)
        {
            if (!k.C.R20.Popunjena || !k.Citljivo(k.C.R20, "20")) yield break;
            var inc = Incoterm(k);
            if (inc != null && Prazno(inc.Value.mesto))
            {
                var pg = P("20", "r20-inco").S("code", inc.Value.kod);
                // v2.8: sken – mesto je često u koloni „jusqu'à / bis“ iste rubrike, koju OCR ne pročita: upozorenje, ne greška
                if (k.Ocr)
                {
                    pg.Tezina = Tezina.Upozorenje;
                    pg.Dodatak += k.U.Engleski ? " (Scan: the place may be in the column „jusqu'à / bis“ – check manually.)" : " (Sken: mesto može biti u koloni „jusqu'à / bis“ – proveriti ručno.)";
                }
                yield return pg;
            }
        }

        /// <summary>X30 (upozorenje): broj kola u r21 i broj u nazivu fajla („…_31 wgs.pdf“) se razlikuju.</summary>
        private static IEnumerable<Pogodak> X30(Kontekst k)
        {
            var r21 = BrojKolaUR21(k);
            var fajl = k.Dok?.Fajl ?? "";
            var m = Regex.Match(System.IO.Path.GetFileNameWithoutExtension(fajl), @"(?<!\d)(\d{1,3})\s*[_\- ]?\s*(?:wgs?|wagons?|wagen|kola|vagona|kocsi|carri)\b", RegexOptions.IgnoreCase);
            if (r21 == 0 || !m.Success || !int.TryParse(m.Groups[1].Value, out var uFajlu) || uFajlu == r21) yield break;
            var opis = Regex.Match(k.C.R21.Tekst ?? "", @"(?<![\d.,/])\d{1,3}\s*(?:\p{L}+\s+){0,3}?(?:kola|vagona|vagon[ai]?|wagons?|wgs?\.?|wagen|kocsi|carri|vagoane)\b", RegexOptions.IgnoreCase).Value;
            yield return P("21", "x30").S("r21", "„" + opis + "“").S("fajl", System.IO.Path.GetFileName(fajl)).S("broj", m.Value);
        }

        /// <summary>R20-INCO-ZASTARELO: DAF/DDU (nisu u Incoterms 2020) ili mesto samo brojčanom šifrom („711“) – upozorenje.</summary>
        private static IEnumerable<Pogodak> R20IncoZastarelo(Kontekst k)
        {
            if (!k.C.R20.Popunjena || !k.Citljivo(k.C.R20, "20")) yield break;
            var inc = Incoterm(k);
            if (inc == null) yield break;
            var (kod, mesto) = inc.Value;
            var problemi = new List<string>();
            if (kod == "DAF" || kod == "DDU")
                problemi.Add(k.U.Engleski ? kod + " is not an Incoterms 2020 code (obsolete)" : kod + " nije u važećim Incoterms 2020 (zastarela šifra)");
            var prvo = Regex.Match(mesto ?? "", @"^\S+").Value;
            if (Regex.IsMatch(prvo, @"^\d{2,6}$") && !Regex.IsMatch(mesto, @"\p{L}{3,}"))
                problemi.Add(k.U.Engleski ? "the place is given only as the code „" + prvo + "“" : "mesto je upisano samo kao šifra „" + prvo + "“");
            if (problemi.Count > 0)
                yield return P("20", "r20-inco-zastarelo").S("problem", string.Join(k.U.Engleski ? "; " : "; ", problemi)).S("code", kod);
        }

        /// <summary>R21-MRN99: MRN upisan samo u rubrici 99 (carinske napomene), a rubrika 21 nema MRN – upozorenje.</summary>
        private static IEnumerable<Pogodak> R21Mrn99(Kontekst k)
        {
            if (k.C.R21.Mrn.Count > 0) yield break;
            var r99 = (k.C.R99.Tekst ?? "").ToUpperInvariant();
            var m = Regex.Match(r99, @"(?:\b(T2L?|T1|TS?|E|EX)\s*[@:\-]?\s*)?(\d{2}[A-Z]{2}[A-Z0-9]{14})(?![A-Z0-9])");
            if (!m.Success || (k.C.R21.Tekst ?? "").ToUpperInvariant().Contains(m.Groups[2].Value)) yield break;
            var oznaka = m.Groups[1].Value;
            var pref = oznaka.StartsWith("E") ? "E MRN" : "T MRN";
            yield return P("21", "r21-mrn99").S("mrn", (oznaka.Length > 0 ? oznaka + " " : "") + m.Groups[2].Value)
                .D((k.U.Engleski ? "Box 99: „" : "Rubrika 99: „") + (k.C.R99.Tekst ?? "").Trim() + "“.")
                .Pr(pref + " " + m.Groups[2].Value + (k.U.Engleski ? " (in box 21)" : " (u rubrici 21)"));
        }

        private static readonly HashSet<string> NeznacajneReci = new HashSet<string>
            { "gr", "granica", "granice", "border", "grenze", "station", "stanica", "bahnhof", "rail", "railway", "terminal", "do", "to", "bis", "incoterms", "2010", "2020" };

        /// <summary>R20-RUTA: mesto uz Incoterms nije među stanicama prevoznog puta navedenim na listu (r16, r10, r13, r50, r57).</summary>
        private static IEnumerable<Pogodak> R20Ruta(Kontekst k)
        {
            if (!k.C.R20.Popunjena || !k.Citljivo(k.C.R20, "20")) yield break;
            var inc = Incoterm(k);
            if (inc == null) yield break;
            var reci = N(inc.Value.mesto).Split(' ').Where(r => r.Length >= 4 && !NeznacajneReci.Contains(r)).ToList();
            if (reci.Count == 0) yield break;
            var put = " " + N(string.Join(" ", new[]
            {
                k.C.R16.Mesto, k.C.R16.Tekst, k.C.R10.Stanica, k.C.R10.Tekst, Tekst(k.C.R13), k.C.R50.Tekst,
                string.Join(" ", k.C.R57.Prevoznici.Select(x => x.Deonica)), k.C.R57.Tekst, k.C.R4.Adresa, k.C.R1.Adresa,
            })) + " ";
            if (!reci.Any(r => put.Contains(" " + r)))
                yield return P("20", "r20-ruta").S("code", inc.Value.kod).S("place", inc.Value.mesto);
        }

        private static IEnumerable<Pogodak> R21(Kontekst k)
        {
            // v3.3.5 (nacrt t. 7, UID 1805 PKP: r18 „wg. wykazu wagonowego / siehe Wagenliste“, roba i NHM na spisku): r18/r21 upućuje na spisak, a priloženi
            // spisak ima robu ili NHM po kolima – naznačenje robe je na spisku, nema greške
            if (!k.C.R21.Popunjena && RobaNaSpisku(k)) yield break;
            // v3.3.6 (E1, R-L278): r18/r21 upućuje na spisak, a spisak sa robom nije pročitan – nalaz nije dokazan, samo INTERNO (nikad GREŠKA pošiljaocu)
            if (!k.C.R21.Popunjena && UpucujeNaNeprocitanSpisak(k)) { yield return SamoInterno(P("21", "r21"), k, "21"); yield break; }
            if (!k.C.R21.Popunjena) yield return P("21", "r21");
        }

        /// <summary>v3.3.6 (E1): r18 ili r21 upućuje na spisak kola, a nijedan priloženi spisak nema robu/NHM uz kola (nije pročitan ili ne postoji).</summary>
        internal static bool UpucujeNaNeprocitanSpisak(Kontekst k) =>
            // samo kada spisak NIJE pouzdano pročitan: nema spiska sa kolima iz Excela (ćelije). Spisak iz PDF-a (tekst ili OCR) bez NHM može
            // biti samo nepročitana kolona robe (UID 1805, PKP wykaz: 35 kola, NHM 0) → INTERNO; Excel spisak bez NHM ostaje GREŠKA R24
            // (HER-SAD 80/81, TabelarniTests)
            (UpucujeNaSpisak(k.C.R18?.Tekst) || UpucujeNaSpisak(k.C.R21?.Tekst)) && !RobaNaSpisku(k)
            && !k.Spiskovi.Any(x => x.s.Kola.Count > 0 && (string.Equals(x.dok?.Izvor, "excel", StringComparison.OrdinalIgnoreCase) || string.Equals(x.dok?.Izvor, "word", StringComparison.OrdinalIgnoreCase)));

        /// <summary>v3.3.6 (E1): nalaz čiji dokaz nije pouzdano pročitan ide samo INTERNO (ručna provera), nikad kao GREŠKA pošiljaocu.</summary>
        internal static Pogodak SamoInterno(Pogodak p, Kontekst k, string rubrika)
        {
            p.Tezina = Tezina.Info; p.SamoInterno = true;
            p.Poruka = (k.U.Engleski ? "Box " + rubrika + " refers to the wagon list, but the list (goods/NHM per wagon) was not read – manual check; not reported to the sender."
                                     : "r" + rubrika + " upućuje na spisak kola, a spisak (roba/NHM po kolima) nije pročitan – ručna provera; ne prijavljuje se pošiljaocu.");
            return p;
        }

        /// <summary>v3.3.5 (nacrt t. 7): r18 ili r21 upućuje na spisak kola, a priloženi spisak ima NHM (ili naziv robe) uz kola.</summary>
        internal static bool RobaNaSpisku(Kontekst k) =>
            (UpucujeNaSpisak(k.C.R18?.Tekst) || UpucujeNaSpisak(k.C.R21?.Tekst) || Pominje(k.C.R21?.Tekst, TipDokumenta.SpisakKola) || Pominje(k.C.R18?.Tekst, TipDokumenta.SpisakKola))
            && k.Spiskovi.Any(x => x.s.Kola.Count > 0 && (x.s.Kola.Count(kk => !Prazno(kk.Nhm)) * 2 >= x.s.Kola.Count || !Prazno(x.s.NhmZaglavlje)));

        private static IEnumerable<Pogodak> R23(Kontekst k)
        {
            var r = k.C.R23;
            if (r.Popunjena && k.Citljivo(r, "23") && N(r.Tekst) != "x") yield return P("23", "rid");
        }

        private static IEnumerable<Pogodak> R24(Kontekst k)
        {
            var r = k.C.R24;
            // Više kola: r21 upućuje na spisak kola, a NHM je uz svaka kola na priloženom spisku
            if (!r.Popunjena && Pominje(k.C.R21.Tekst, TipDokumenta.SpisakKola) && k.Spiskovi.Any(x => x.s.Kola.Count > 0 && x.s.Kola.All(kk => !Prazno(kk.Nhm)))) yield break;
            // v3.3.5 (nacrt t. 7, UID 1805): i kada na spisak upućuje r18 (r21 prazna)
            if (!r.Popunjena && RobaNaSpisku(k)) yield break;
            // v3.1 (odluka 1.6, UID 011 – CUV „povratak praznih ex Prahovo 4“): CUV praznih kola bez NHM u r24 – bez nalaza
            if (!r.Popunjena && (k.C.Obrazac == "CUV" || JeCuv(k))) yield break;
            // v3.3.6 (E1, R-L278): NHM na spisku koji nije pročitan – samo INTERNO
            if (!r.Popunjena && UpucujeNaNeprocitanSpisak(k)) { yield return SamoInterno(P("24", "r24"), k, "24"); yield break; }
            if (!r.Popunjena) { yield return P("24", "r24"); yield break; }
            if (!k.Citljivo(r, "24")) yield break;
            // v2.7: greška samo kada NHM ima manje od 4 cifre (4–5 cifara: preporuka R24-NHM6)
            foreach (var s in SifreR24(k).Where(s => Cifre(s).Length < 4))
                yield return P("24", "r24").D((k.U.Engleski ? "Entered: " : "Upisano: ") + s + " (" + Cifre(s).Length + (k.U.Engleski ? " digits)." : (Cifre(s).Length == 1 ? " cifra)." : " cifre).")))
                    .Pr(PredlogNhm(k, s));
        }

        private static List<string> SifreR24(Kontekst k)
        {
            var r = k.C.R24;
            var sifre = r.Stavke.Select(s => Regex.Replace(s.Sifra + s.Tekst, @"[\s\.]", "")).Where(x => x.Length > 0).ToList();
            if (sifre.Count == 0) sifre.Add(Regex.Replace(r.Tekst ?? "", @"[\s\.]", ""));
            return sifre.Where(x => x.Length > 0).ToList();
        }

        /// <summary>R24-NHM6 (preporuka): NHM u r24 ima 4 ili 5 cifara – poželjno 6 (sa šifrom iz pratećeg dokumenta ako postoji).</summary>
        private static IEnumerable<Pogodak> R24Nhm6(Kontekst k)
        {
            var r = k.C.R24;
            if (!r.Popunjena || !k.Citljivo(r, "24")) yield break;
            foreach (var s in SifreR24(k).Select(Cifre).Where(c => c.Length == 4 || c.Length == 5).Distinct())
            {
                var (sest, izvor) = Nhm6(k, s);
                yield return P("24", "r24-nhm6-" + s).S("izvor", izvor ?? "")
                    .D((k.U.Engleski ? "Entered: " : "Upisano: ") + s + " (" + s.Length + (k.U.Engleski ? " digits)." : " cifre)."))
                    .Pr(sest);
            }
        }

        /// <summary>
        /// NHM sa 6 cifara za upisanu šifru od 4–5 cifara: iz carinskog dokumenta (T1, JCI) ili sa spiska kola; za prazna kola
        /// (9921/9922) dopuna nulama. Izvor: „ (u T1: 262190)“.
        /// </summary>
        internal static (string sifra, string izvor) Nhm6(Kontekst k, string upisano)
        {
            var cif = Cifre(upisano);
            if (Regex.IsMatch(cif, "^992[12]")) return (cif.PadRight(6, '0'), null);   // prazna kola: 9922 → 992200
            string Oznaka(string tip)
            {
                switch (tip)
                {
                    case TipDokumenta.TranzitnaDeklaracija: return "T1";
                    case TipDokumenta.IzvoznaDeklaracija: return "JCI";
                    case TipDokumenta.SpisakKola: return k.U.Engleski ? "wagon list" : "spisku kola";
                    default: return k.U.Engleski ? "customs document" : "carinskom dokumentu";
                }
            }
            var tarife = k.Svi.Where(d => TipDokumenta.JeCarinski(d.Tip)).SelectMany(d => d.Carinski.SelectMany(c => c.Tarife.Select(t => (t: Cifre(t), d.Tip))))
                .Concat(k.Spiskovi.SelectMany(s => s.s.Kola.Select(x => (t: Cifre(x.Nhm), Tip: TipDokumenta.SpisakKola))))
                .Where(x => x.t.Length >= 6).ToList();
            // najduže poklapanje početka (NHM 2620 → tarifna oznaka 262190 u T1), najmanje 3 cifre
            IGrouping<string, (string t, string Tip)> nadjeno = null;
            for (var duz = cif.Length; duz >= 3 && nadjeno == null; duz--)
                nadjeno = tarife.Where(x => x.t.StartsWith(cif.Substring(0, duz), StringComparison.Ordinal)).GroupBy(x => x.t.Substring(0, 6)).OrderByDescending(g => g.Count()).FirstOrDefault();
            if (nadjeno != null)
                return (nadjeno.Key, " (" + (k.U.Engleski ? "in " : "u ") + Oznaka(nadjeno.OrderBy(x => x.Tip == TipDokumenta.SpisakKola ? 1 : 0).First().Tip) + ": " + nadjeno.Key + ")");
            if (Regex.IsMatch(cif, "^992[12]")) return (cif.PadRight(6, '0'), null);
            return (null, null);
        }

        /// <summary>Predlog NHM iz carinskog dokumenta u mailu: tarifna oznaka (prvih 6 cifara HS) koja počinje kao upisana šifra.</summary>
        private static string PredlogNhm(Kontekst k, string upisano)
        {
            var tarife = k.Svi.Where(d => TipDokumenta.JeCarinski(d.Tip)).SelectMany(d => d.Carinski.SelectMany(c => c.Tarife.Select(t => (t, d)))).ToList();
            var cif = Cifre(upisano);
            foreach (var duz in new[] { 4, 3, 2 })
            {
                if (cif.Length < duz) continue;
                var nadjeno = tarife.Where(x => x.t.StartsWith(cif.Substring(0, duz), StringComparison.Ordinal)).GroupBy(x => x.t).OrderByDescending(g => g.Count()).FirstOrDefault();
                if (nadjeno != null)
                    return nadjeno.Key + " (" + (k.U.Engleski ? "tariff code in: " : "tarifna oznaka u dokumentu: ") + NazivTipa(nadjeno.First().d.Tip, k.U.Engleski) + ", " + Fajlovi(nadjeno.Select(x => x.d).Distinct()) + ")";
            }
            return null;
        }

        /// <summary>
        /// Prazna kola (R25-MASA): NHM 9922 u r24 („9922“, „992200“, „99 22“), u r30 označen CUV (a ne CIM), ili u r21/r24 izričito
        /// „prazna kola / empty wagons / Leerwagen / üres kocsi / wagons vides / vagoni vuoti…“.
        /// </summary>
        internal static bool PraznaKola(Kontekst k)
        {
            var nhm = k.C.R24.Stavke.Select(s => Cifre(s.Sifra + s.Tekst)).Concat(new[] { Cifre(k.C.R24.Tekst) });
            if (nhm.Any(x => x.StartsWith("9922", StringComparison.Ordinal))) return true;
            if ((k.C.R30.Cuv && !k.C.R30.Cim) || k.C.Obrazac == "CUV") return true;
            var t = (k.C.R21.Tekst ?? "") + " " + (k.C.R24.Tekst ?? "");
            return Regex.IsMatch(t, @"(?<!\p{L})(prazn\p{L}* (kola|vagon\p{L}*)|empty (private )?wagons?|leerwagen\p{L}*|leere wagen|[üu]res kocsi\p{L}*|wagons? vides?|vagoni vuoti)(?!\p{L})", RegexOptions.IgnoreCase);
        }

        /// <summary>v3.3.7 (K30): tara praznih kola upisana u r18/r21 („Tara: 829.850 kg“, „TARA WEIGHT: 829.850“, „Tare 540 t“).</summary>
        internal static bool TaraURubrikama(string tekst) =>
            Regex.IsMatch(tekst ?? "", @"(?i)\b(?:tara|tare)(?:\s+weight)?\b\W{0,6}\d[\d.,\s]{1,12}");

        /// <summary>
        /// R25-MASA (v2.7.1, zamenjuje R25): masa je obavezna za tovarena kola (greška), za prazna kola poželjna (preporuka).
        /// Prazna r25 koja upućuje (r25/r21) na priloženi spisak kola sa upisanom masom nije greška. Nečitljiva r25 → CITLJIVOST.
        /// </summary>
        private static IEnumerable<Pogodak> R25Masa(Kontekst k)
        {
            var r = k.C.R25;
            if (r.Popunjena && !k.Citljivo(r, "25")) yield break;          // nečitljivo (OCR): upozorenje „Rubrika 25 nije čitljiva“, ne greška
            var prazna = !r.Popunjena || (Prazno(r.Ukupno) && r.Pojedinacne.Count == 0 && Prazno(r.Tara));
            if (!prazna) yield break;
            if (PraznaKola(k))
            {
                // v3.3.7 (K30, UID 2652 CUV praznih: r18 „Tara: 829.850 kg“, r21 „24 / WAGON … TARA WEIGHT: 829.850“): tara upisana u r18/r21 – nema preporuke
                if (TaraURubrikama((k.C.R18?.Tekst ?? "") + "\n" + (k.C.R21?.Tekst ?? ""))) yield break;
                var def = k.P.PoId["R25-MASA"].Json;
                yield return new Pogodak("25", "r25-masa") { Tezina = Tezina.Preporuka, Poruka = (string)def[k.U.Engleski ? "message_prazna_en" : "message_prazna"] }
                    .Pr((string)def[k.U.Engleski ? "primer_prazna_en" : "primer_prazna"]);
                yield break;
            }
            // masa na priloženom spisku kola, na koji upućuje r25 ili r21
            var upucuje = Pominje(r.Tekst, TipDokumenta.SpisakKola) || Pominje(k.C.R21.Tekst, TipDokumenta.SpisakKola)
                          || Regex.IsMatch(N((r.Tekst ?? "") + " " + (k.C.R21.Tekst ?? "")), @"\b(po spisku|prema spisku|vidi spisak|siehe|see (wagon )?list|lt spisak)\b");
            if (upucuje && k.Spiskovi.Any(s => s.s.MasaUpisana)) yield break;
            // v2.8 (CIM COAL 16): priložen spisak kola SA MASAMA, a r25 prazna – preporuka, ne greška, i bez upućivanja u r25/r21
            if (k.Spiskovi.Any(s => s.s.MasaUpisana))
            {
                yield return new Pogodak("25", "r25-masa-spisak") { Tezina = Tezina.Preporuka,
                    Poruka = k.U.Engleski ? "Box 25: the masses are on the attached wagon list – we recommend entering the total mass in box 25 as well (or a reference to the wagon list)."
                                          : "Rubrika 25: mase su na priloženom spisku kola – preporučujemo da ukupnu masu upišete i u rubriku 25 (ili uputite na spisak kola)." }
                    .Pr(k.U.Engleski ? "e.g. 1 082 918 kg, see wagon list" : "npr. 1 082 918 kg, vidi spisak kola");
                yield break;
            }
            // v2.8.1 (CIM COAL 16 + wagon list 16.xlsx): spisak je priložen, ali bez mase robe – konkretan opis umesto „spisak nije priložen“
            var spisakBezMase = k.Spiskovi.Count > 0
                ? (k.U.Engleski ? " The attached wagon list (" : " Priloženi spisak kola (") + Fajlovi(k.Spiskovi.Select(s => s.dok)) + (k.U.Engleski ? ") has no mass of the goods" : ") nema masu robe")
                  + (k.Spiskovi.All(s => s.s.Kola.Count > 0 && s.s.Kola.All(x => x.Prazna)) && !PraznaKola(k)
                      ? (k.U.Engleski ? " – all wagons on it are marked as empty (only the tare is entered), although box 21 describes goods." : " – sva kola su na njemu označena kao prazna (upisana je samo tara), a u rubrici 21 je roba.")
                      : ".")
                : "";
            // v2.8.2: u polje za masu je upisano nešto što nije broj (natpis, tačkice, tekst) – greška „masa nije upisana kao broj“
            // (i kada parser rubriku vodi kao praznu, a u njoj su samo oznake i tačkice: „T= ……… / N= ……… / G= ………“)
            var reci25 = k.C.ReciRubrika != null && k.C.ReciRubrika.TryGetValue("25", out var rr) ? string.Join("\n", Citanje.Raspored.Linije(rr).Select(l => l.Tekst)) : "";
            var tekst25 = !Prazno(r.Tekst) ? r.Tekst : reci25;
            if ((r.Popunjena || r.Status == StatusRubrike.Oznake || Regex.IsMatch(tekst25, @"[\p{L}.…]")) && !Prazno(tekst25) && !upucuje && !Regex.IsMatch(tekst25, @"\d{2,}"))
            {
                var upisano = Regex.Replace(Regex.Replace(tekst25, @"\s*\n\s*", " / "), @"\s+", " ").Trim();
                // v3.2.4 (G, Eurolog CIM 280 „Tara: … Netto: … Bruto: …“ pre utovara): bez pečata upozorenje, overen list greška
                foreach (var x in PoOveri(k, new Pogodak("25", "r25-masa")
                {
                    Poruka = k.U.Engleski ? "Box 25: the mass is not entered as a number." : "Rubrika 25: masa nije upisana kao broj.",
                }.D((k.U.Engleski ? "The mass is not entered as a number. Entered: „" : "Masa nije upisana kao broj. Upisano: „") + upisano + "“." + spisakBezMase), true))
                    yield return x;
                yield break;
            }
            foreach (var x in PoOveri(k, P("25", "r25-masa").D((r.Status == StatusRubrike.Oznake ? (k.U.Engleski ? "Only the form labels are entered, without values." : "Upisane su samo oznake, bez vrednosti.")
                : upucuje && k.Spiskovi.Count == 0 ? (k.U.Engleski ? "Box 25 refers to the wagon list, but no wagon list with masses is attached." : "Rubrika 25/21 upućuje na spisak kola, a spisak sa masom nije priložen.")
                : (k.U.Engleski ? "(box is empty)" : "(rubrika je prazna)")) + spisakBezMase), true, praznaRubrika: !upucuje && r.Status != StatusRubrike.Necitljivo))
                yield return x;
        }

        // iznos: 1–3 cifre sa grupama hiljada ili ceo broj bez vodeće nule, opciono decimale („,-“), opciono oznaka valute pre ili posle
        private const string ValutaOznaka = @"(?:[A-Za-z]{3}|€|\$|£|din\.?|kn)";
        private static readonly Regex IznosRegex = new Regex(
            @"^(?:" + ValutaOznaka + @"\s*)?(?:[1-9]\d{0,2}(?:[ .,'’]\d{3})+|[1-9]\d*|0)(?:[.,](?:\d{1,2}|-{1,2}))?(?:\s*" + ValutaOznaka + @")?$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        /// <summary>v3.0: tekst rubrike 26–28 liči na iznos („1.250,00 EUR“, „EUR 980“, „1200“) – ne na OCR šum („56: 0128“, „0128“, „78 nnarj“).</summary>
        internal static bool LiciNaIznos(string tekst)
        {
            var t = Regex.Replace(tekst ?? "", @"\s+", " ").Trim().Trim(';', ':', '.', ',').Trim();
            if (t.Length == 0 || t == "0") return false;
            if (!IznosRegex.IsMatch(t)) return false;
            // v3.0 (odluka 18.11., TCDD): iznos ima valutu, ili bar 3 cifre, ili decimale – dvocifren broj bez valute („77“, „78“ ↔ broj
            // rubrike 27/28 pročitan sa obrasca, „23“) nije iznos, nego najviše INTERNO „nečitljivo“
            var valuta = Regex.IsMatch(t, @"[A-Za-z€$£]");
            var decimale = Regex.IsMatch(t, @"\d[.,](\d{1,2}|-{1,2})(?!\d)");
            var cifara = t.Count(char.IsDigit);
            return valuta || decimale || cifara >= 3;
        }

        private static IEnumerable<Pogodak> Iznos(Kontekst k, Iznos r, string broj, bool napomena = false)
        {
            // Neobavezne rubrike (26–28): mastilo bez pročitanog teksta (sitni natpisi obrasca) nije razlog za upozorenje.
            if (!r.Popunjena || (r.Status == StatusRubrike.Necitljivo && Prazno(r.Tekst)) || !k.Citljivo(r, broj)) yield break;
            // v3.0 (odluka korisnika 18.11.): upozorenje za valutu samo kada je u rubrici pouzdano pročitan IZNOS (cifre, opciono decimale
            // i oznaka valute). OCR šum („56: 0128“, „6. 2% 81“, „78 nnarj“) ne pokreće pravilo – najviše INTERNO „r26 nečitljiva“.
            if (!LiciNaIznos(r.Tekst))
            {
                if (napomena) yield return new Pogodak(broj, "valuta-" + broj + "-necitljivo")
                {
                    Tezina = Tezina.Info, SamoInterno = true,
                    Poruka = k.U.Engleski ? "Box " + broj + " is not readable as an amount – check manually." : "r" + broj + " nečitljiva – proveriti ručno.",
                }.D((k.U.Engleski ? "Agent read: „" : "Agent je pročitao: „") + Regex.Replace(r.Tekst ?? "", @"\s+", " ").Trim() + "“ (" + (k.U.Engleski ? "not an amount" : "ne liči na iznos") + ").");
                yield break;
            }
            if (Prazno(r.Vrednost) || !k.P.Valute.Contains((r.Valuta ?? "").Trim().ToUpperInvariant()))
                yield return P(broj, "valuta-" + broj);
        }

        /// <summary>
        /// v3.0.2 (odluka korisnika 19.11., 1.3 – isto kao R16): nedostatak koji se popunjava pri overi (r29 mesto i datum, r62 broj otpravljanja /
        /// šifra preduzeća). Sa pečatom ili potpisom prevoznika – greška; bez pečata (radna verzija) – upozorenje uz napomenu „Posle overe
        /// (pečat prevoznika) nedostatak će se smatrati greškom.“; pečat nije pouzdano prepoznat – upozorenje + INTERNO.
        /// </summary>
        /// <remarks>
        /// v3.2.4 (G, odluka 26.11.): isto pravilo i za r29 datum u budućnosti, r25 masa nije upisana i X26 spisak naveden a nije priložen –
        /// <paramref name="ovo"/>: rečenica „Posle overe (pečat prevoznika) ovo će se smatrati greškom.“
        /// </remarks>
        private static IEnumerable<Pogodak> PoOveri(Kontekst k, Pogodak pg, bool ovo = false, bool praznaRubrika = false)
        {
            // v3.3.7 (K-PRAZNO, pravilo 1.1.3 – korisnik 8.12.: „Svaka prazna obavezna rubrika je po default-u greška, bez obzira da li je sa pečatom ili bez“):
            // stvarno prazna obavezna rubrika je GREŠKA i na radnoj verziji; pravilo radne i konačne verzije ostaje samo za oblik i sadržaj
            if (praznaRubrika && PraznaUvekGreska) { yield return pg; yield break; }
            var o = OveraPrevoznika(k);
            if (o == Overa.Da) { yield return pg; yield break; }
            pg.Tezina = Tezina.Upozorenje;
            pg.Dodatak = ((pg.Dodatak ?? "") + (ovo ? (k.U.Engleski ? " After validation (carrier's stamp) this will be treated as an error." : " Posle overe (pečat prevoznika) ovo će se smatrati greškom.")
                                                     : (k.U.Engleski ? " After validation (carrier's stamp) the missing data will be treated as an error." : " Posle overe (pečat prevoznika) nedostatak će se smatrati greškom."))).Trim();
            yield return pg;
            if (o == Overa.Nesigurno)
            {
                var i = P(pg.Rubrika, (pg.Kljuc ?? "r" + pg.Rubrika) + "-pecat");
                i.Tezina = Tezina.Info; i.SamoInterno = true;
                i.Poruka = (k.U.Engleski ? "r" + pg.Rubrika + ": carrier's stamp not reliably recognised – reported as a warning; check manually (" : "r" + pg.Rubrika + ": pečat nije pouzdano prepoznat – nedostatak prijavljen kao upozorenje; proveriti ručno (")
                           + OveraOpis(k) + ").";
                yield return i;
            }
        }

        private static IEnumerable<Pogodak> R29(Kontekst k)
        {
            var r = k.C.R29;
            if (!r.Popunjena) { foreach (var x in PoOveri(k, P("29", "r29").D(k.U.Engleski ? "(box is empty)" : "(rubrika je prazna)"), praznaRubrika: r.Status != StatusRubrike.Necitljivo)) yield return x; yield break; }
            if (!k.Citljivo(r, "29")) yield break;
            var fali = new List<string>();
            // mesto ima bar dva slova („.“ ili „13.11.2026.“ nije mesto – cuv za 1 vagon)
            if (Prazno(r.Mesto) || !Regex.IsMatch(r.Mesto, @"\p{L}{2}")) fali.Add(k.U.Engleski ? "place" : "mesto");
            if (Prazno(r.Datum)) fali.Add(k.U.Engleski ? "date of issue (year-month-day)" : "datum ispostavljanja (godina-mesec-dan)");
            if (fali.Count > 0)
                foreach (var x in PoOveri(k, P("29", "r29").D((k.U.Engleski ? "Entered: " : "Upisano: ") + Regex.Replace(r.Tekst ?? "", @"\s+", " ").Trim() + ". " + (k.U.Engleski ? "Missing: " : "Nedostaje: ") + string.Join(", ", fali) + ".")
                    .Pr(!Prazno(r.Mesto) && Prazno(r.Datum) && k.Citljivo(r, "29") ? r.Mesto.Trim() + (k.U.Engleski ? ", year-month-day" : ", godina-mesec-dan") : null)))
                    yield return x;
            // "mesto != naziv firme"
            if (!Prazno(r.Mesto) && (N(r.Mesto) == N(k.C.R1.Naziv) || k.P.Kp.JeKpNaziv(r.Mesto) || Regex.IsMatch(N(r.Mesto), @"\b(d o o|doo|a d|gmbh|ltd|s a|srl|kft|as)\b")))
                yield return P("29", "r29-mesto").D((k.U.Engleski ? "Instead of a place, a company name is entered: „" : "Umesto mesta upisan je naziv firme: „") + r.Mesto + "“.");
            // "datum nije u budućnosti" – isti problem kao X25 (prikazuje se jednom)
            var d = Datum(r.Datum, k.U.ReferentniDatum.Year);
            // v3.2.4 (G): radna verzija bez pečata – upozorenje (verovatno planirani datum otpreme), overen list – greška
            if (d.HasValue && d.Value.Date > k.U.ReferentniDatum.Date)
                foreach (var x in PoOveri(k, P("29", "r29-buducnost").S("date", d.Value.ToString("dd.MM.yyyy"))
                    .D((k.U.Engleski ? "The date " : "Datum ") + d.Value.ToString("dd.MM.yyyy") + (k.U.Engleski ? " is in the future." : " je u budućnosti.")), true))
                    yield return x;
            // "datum <= r16": priručnik (Prilog 2, rubr. 29) to ne propisuje → samo X14 (upozorenje), vidi odluku u istoriji pravila v2.1.
        }

        private static IEnumerable<Pogodak> R30(Kontekst k)
        {
            var r = k.C.R30;
            // v3.0.1 (2.1): CIT 18 (prateći list) nije CIM – R30 se ne primenjuje (UID 184)
            if (JeCit18(k)) yield break;
            // v3.0.1 (2.1): CUV („Wagenbrief CUV“ / X u polju CUV / prazna kola NHM 9922 / CUV u nazivu fajla) – polje CIM je s pravom prazno
            // (UID 66, 103, 237); X u polju CIM na CUV-u je samo upozorenje „proveriti“
            if (k.C.Obrazac == "CUV" || JeCuv(k))
            {
                // upozorenje samo uz izričit znak CUV-a (X u polju CUV, ime fajla, zaglavlje) – prazna kola (9921/9922) mogu ići i na CIM
                if (r.Cim && k.Citljivo(r, "30") && JeCuv(k, false))
                {
                    var pg = P("30", "r30-cuv").D(k.U.Engleski ? "(X in the CIM box, but the document is a CUV wagon note)" : "(X u polju CIM, a dokument je CUV)");
                    pg.Tezina = Tezina.Upozorenje;
                    pg.Poruka = k.U.Engleski ? "Box 30: marked as CIM, but the document is a CUV – please check." : "Rubrika 30: označen CIM, a dokument je CUV – proveriti.";
                    pg.Predlog = k.U.Engleski ? "X in the CUV box" : "X u polju CUV";
                    pg.SamoInterno = true;   // v3.0.2 (2.5): R30 samo INTERNO
                    yield return pg;
                }
                yield break;
            }
            if (!k.Citljivo(r, "30") || r.Cim) yield break;
            // v3.0.2 (2.5): X u kućici se sada prepoznaje sa slike (i u tekstualnom PDF-u – vektorski X); dok se to ne potvrdi na novim
            // primerima, R30 ide samo u INTERNO
            var p30 = P("30", "r30").D(k.U.Engleski ? "(the CIM box is empty)" : "(polje CIM nije označeno)");
            p30.SamoInterno = true;
            yield return p30;
        }

        /// <summary>
        /// v3.0.1 (2.1): dokument je CUV (kolski list za prazna kola): X u polju CUV, „CUV“ u nazivu fajla
        /// ili prazna kola – NHM 9922 u r24 / r21 („empty wagons“, „prazna kola“, „leer“).
        /// </summary>
        internal static bool JeCuv(Kontekst k, bool iPraznaKola = true)
        {
            var c = k.C;
            if (c.R30.Cuv && !c.R30.Cim) return true;
            var ime = System.IO.Path.GetFileName((k.Dok?.Fajl ?? "").Split('/').Last());
            if (Regex.IsMatch(ime, @"(?<![A-Za-z])CUV(?![A-Za-z])", RegexOptions.IgnoreCase)) return true;
            // zaglavlje „Wagenbrief CUV / kolski list“ je štampano na svakom obrascu CIM/CUV – nije dokaz vrste
            return iPraznaKola && PraznaKolaNhm9922(c);
        }

        /// <summary>Prazna kola: NHM 9922 (r24 ili r21) uz reči „prazna / empty / leer / üres / goale“ ili samo 9922 u r24.</summary>
        /// <summary>v3.0.3: znak praznih kola – NHM 9922, „prazna kola / empty / leer / üres“ u r18, r21 ili r24, ili tara bez neta u r25.</summary>
        internal static bool PraznaKolaZnak(CimList c)
        {
            if (PraznaKolaNhm9922(c)) return true;
            var t = string.Join(" ", c.R18?.Tekst, c.R21?.Tekst, c.R24?.Tekst);
            if (Regex.IsMatch(t, @"(?i)(?<!\p{L})(empty|prazn\w*|leer\w*|üres|ures|goale|vides?|празн\w*)(?!\p{L})")) return true;
            var r25 = c.R25?.Tekst ?? "";
            var imaTaru = Cifre(c.R25?.Tara).Length > 0 || Regex.IsMatch(r25, @"(?i)\bta(ra|re)\b\D{0,6}[1-9]");
            var imaNeto = Regex.IsMatch(r25, @"(?i)\b(ne[tl]+o|net|n)\b\s*[:.]?\s*[1-9]");
            return imaTaru && !imaNeto;
        }

        /// <summary>v3.3.7 (K27): NHM samo 9921/9922 i r21 (ili r18) kaže „EMPTY / prazna / leer …“ – grupa praznih kola (CUV) i kada je vrsta obrasca nesigurna.</summary>
        internal static bool PraznaKolaCuv(CimList c)
        {
            var nhm = c.R24.Stavke.Select(s => Cifre(s.Sifra + s.Tekst)).Concat(new[] { Cifre(c.R24.Tekst) }).Where(x => x.Length >= 4).ToList();
            var t = string.Join(" ", c.R21?.Tekst, c.R18?.Tekst);
            var prazna = Regex.IsMatch(t, @"(?i)(?<!\p{L})(empty|prazn\w*|leer\w*|üres|ures|goale|vides?|празн\w*)(?!\p{L})");
            var nhm992 = (nhm.Count > 0 && nhm.All(x => x.StartsWith("9921") || x.StartsWith("9922"))) || Regex.IsMatch(t, @"(?<!\d)992[12]");
            return prazna && nhm992;
        }

        internal static bool PraznaKolaNhm9922(CimList c)
        {
            var nhm = c.R24.Stavke.Select(s => Cifre(s.Sifra + s.Tekst)).Concat(new[] { Cifre(c.R24.Tekst) }).Where(x => x.Length >= 4).ToList();
            var r21 = c.R21.Tekst ?? "";
            var samo9922 = nhm.Count > 0 && nhm.All(x => x.StartsWith("9922"));
            var prazna = Regex.IsMatch(r21, @"(?i)\b(empty|prazn\w*|leer\w*|üres|ures|goale|vide[s]?|празн\w*)\b");
            return samo9922 || (prazna && Regex.IsMatch(r21, @"\b9922"));
        }

        /// <summary>
        /// v3.0.1 (2.1) / v3.0.2 (4): CIT 18 – prateći dokument za kola otkačena iz pošiljke (izdaje ga prevoznik), nije tovarni list CIM:
        /// „CIT 18“, „Accompanying document“, „Feuille d'accompagnement“, „Begleitschein“ u nazivu fajla ili zaglavlju.
        /// </summary>
        internal static bool JeCit18(Kontekst k) => JeCit18(k.Dok?.Fajl, k.C?.Zaglavlje);

        internal static bool JeCit18(string fajl, string zaglavlje)
        {
            var ime = System.IO.Path.GetFileName((fajl ?? "").Split('/').Last());
            return Regex.IsMatch(ime + " " + (zaglavlje ?? ""), @"(?i)(?<![A-Za-z])CIT\s*-?\s*18(?!\d)|begleitschein|prateći list|prateci list|accompanying\s+document|feuille\s+d.?accompagnement");
        }

        /// <summary>v3.0.2 (4): brojevi kola sa lista (r18/r21), za INTERNO napomenu CIT 18.</summary>
        internal static string BrojKolaLista(Kontekst k) => string.Join(", ", KolaR18(k).Select(x => x.Length == 12 ? x.Substring(0, 2) + " " + x.Substring(2, 2) + " " + x.Substring(4, 4) + " " + x.Substring(8, 3) + "-" + x.Substring(11) : x));

        /// <summary>v3.0.2 (2.2): pravila koja zavise od vrste dokumenta – ne prijavljuju se kada je vrsta (CIM/CUV) nesigurna.</summary>
        internal static readonly HashSet<string> ZavisiOdVrste = TabelaPravila.Skup(r => r.ZavisiOdVrste);   // v3.8.0 (C1): iz tabele pravila

        /// <summary>v3.0.2 (2.3): pravila samo za CIM – za CUV nema platioca ni KP u r13.</summary>
        // v3.3.3 (D1, Vt 0033 CUV „16. Plaćanje u RS KP : 3212“): KP kao platilac za Srbiju je greška i na CUV-u – KP7-NIJE-PLATILAC nije samo za CIM
        internal static readonly HashSet<string> SamoCim = TabelaPravila.Skup(r => r.SamoCim);   // v3.8.0 (C1): iz tabele pravila

        /// <summary>
        /// v3.0.2 (2.2): vrsta dokumenta (CIM / CUV) redom: X u kućici (sa slike), naziv obrasca (samo jedan naslov u zaglavlju), NHM 9922 i
        /// „empty wagons / prazna kola“ (CUV) ili NHM robe (CIM), naziv fajla. Vrsta je prvi znak koji postoji; nesigurna kada se neki drugi znak razlikuje.
        /// </summary>
        /// <summary>v3.0.3: grupe NHM (Kod4) iz tarife (planiranje.tmpNHM) – puni ih Sifarnici.Pripremi; null = tarifa nije učitana (šifra se ne proverava).</summary>
        internal static HashSet<string> NhmGrupe;

        internal static (string vrsta, bool nesigurna, string opis) VrstaDokumenta(Kontekst k)
        {
            var c = k.C;
            var znaci = new List<(string izvor, string vrsta)>();
            if (c.R30.Cim != c.R30.Cuv) znaci.Add(("X u kućici", c.R30.Cuv ? "CUV" : "CIM"));
            var z = c.Zaglavlje ?? "";
            // zajednički obrazac štampa oba naslova („Frachtbrief CIM / Wagenbrief CUV“, „Teretni list CIM / Vagonski list CUV“, mađ. „CIM
            // fuvarlevél / CUV üres kocsi kísérőlevél“) – naslov je znak samo kada naziv druge vrste nije nigde u zaglavlju (OCR: „Frachtbriet“)
            bool imaCim = Regex.IsMatch(z, @"(?<![A-Za-z])CIM(?![A-Za-z])"), imaCuv = Regex.IsMatch(z, @"(?<![A-Za-z])CUV(?![A-Za-z])");
            bool naslovCuv = !imaCim && Regex.IsMatch(z, @"(?i)wagenbrief\s+cuv|lettre\s+wagon\s+cuv|wagon\s+note|kolski\s+list|vagonski\s+list");
            bool naslovCim = !imaCuv && Regex.IsMatch(z, @"(?i)frachtbrief|lettre\s+de\s+voiture|consignment\s+note|tovarni\s+list|teretni\s+list|fuvarlev[eé]l");
            if (naslovCuv != naslovCim) znaci.Add(("naziv obrasca", naslovCuv ? "CUV" : "CIM"));
            var nhm = c.R24.Stavke.Select(s => Cifre(s.Sifra + s.Tekst)).Concat(new[] { Cifre(c.R24.Tekst) }).Where(x => x.Length >= 4).ToList();
            // v3.0.3 (UID 45: „942290“): šifra čije grupe nema u tarifi (tmpNHM) je OCR šum – nije znak vrste
            if (NhmGrupe != null) nhm = nhm.Where(x => x.StartsWith("99") || NhmGrupe.Contains(x.Substring(0, 4))).ToList();
            if (PraznaKolaNhm9922(c)) znaci.Add(("NHM 9922 / prazna kola", "CUV"));
            else if (nhm.Count > 0 && nhm.All(x => !x.StartsWith("99"))) znaci.Add(("NHM robe", "CIM"));
            var ime = System.IO.Path.GetFileName((k.Dok?.Fajl ?? "").Split('/').Last());
            bool imeCuv = Regex.IsMatch(ime, @"(?i)(?<![A-Za-z])CUV(?![A-Za-z])"), imeCim = Regex.IsMatch(ime, @"(?i)(?<![A-Za-z])CIM(?![A-Za-z])");
            if (imeCuv != imeCim) znaci.Add(("naziv fajla", imeCuv ? "CUV" : "CIM"));
            // v3.0.3 (odluka korisnika 19.11.): X u kućici CUV uz prazna kola (9922, „prazna kola / empty / leer“, tara bez neta) – CUV;
            // NHM robe u r24 je tada prethodni tovar, a „CIM“ u nazivu fajla opšti naziv – nisu suprotni znaci (Lukavac02 UID 45/75, ID 1661 UID 162)
            if (znaci.Count > 0 && znaci[0].izvor == "X u kućici" && znaci[0].vrsta == "CUV" && PraznaKolaZnak(c))
                znaci.RemoveAll(x => x.vrsta != "CUV");
            if (znaci.Count == 0) return (null, false, "");
            var vrsta = znaci[0].vrsta;
            var nesigurna = znaci.Any(x => x.vrsta != vrsta);
            return (vrsta, nesigurna, string.Join("; ", znaci.Select(x => x.izvor + ": " + x.vrsta)));
        }

        private static IEnumerable<Pogodak> R49(Kontekst k)
        {
            // kućice bez ijedne cifre (samo natpis / pregrade) = prazno
            var r = k.C.R49;
            if (!r.Popunjena || (r.Status == StatusRubrike.Necitljivo && !Regex.IsMatch(r.Tekst ?? "", @"\d"))) yield return P("49", "r49");
        }

        private static IEnumerable<Pogodak> R50(Kontekst k)
        {
            if (!k.C.R50.Popunjena) yield return P("50", "r50");
        }

        private static IEnumerable<Pogodak> R58A(Kontekst k)
        {
            var r = k.C.R58a;
            // r62 = 3212 (list izdao KP): r58a proverava KP2 (3212 ili KP) – isti problem se ne prijavljuje dvaput
            if (k.P.Kp.JeKpSifra(k.C.R62.Preduzece)) yield break;
            // r62 i r58a obe prazne na KP listu: prijavljuje se jednom, kao R62. v2.8.4 (odluka 2026-11-14): kod spoljnog
            // pošiljaoca je prazna r62 samo napomena, a r58a popunjava pošiljalac – prazna r58a je njegova greška (CUV_257)
            if (!r.Popunjena && !k.C.R62.Popunjena && k.Kp) yield break;
            // v3.0 (2.9.3 tačka 3): prazna r58a zavisi od izdavaoca lista (preduzeće u r62). KP (3212) → KP2 (greška, predlog 3212).
            // Drugi prevoznik → samo upozorenje, predlog = šifra i naziv izdavaoca iz r62 – nikad 3212. r62 nečitljiv/prazan → upozorenje „proveriti“.
            if (!r.Popunjena)
            {
                var izdavalac = IzdavalacR62(k);
                if (izdavalac == null)
                {
                    var pg0 = P("58a", "r58a-proveri").D(k.U.Engleski ? "(the company code in box 62 could not be read)" : "(šifra preduzeća u r62 nije pročitana)");
                    pg0.Tezina = Tezina.Upozorenje;
                    pg0.Poruka = k.U.Engleski ? "Box 58a is empty – check (the contractual carrier is the company that issued the consignment note, box 62)." : "Rubrika 58a je prazna – proveriti (ugovorni prevoznik je preduzeće koje je izdalo tovarni list, r62).";
                    pg0.Predlog = k.U.Engleski ? "code and name of the carrier from box 62" : "šifra i naziv prevoznika iz r62";
                    yield return pg0; yield break;
                }
                var naziv = NazivPrevoznika(k, izdavalac);
                var pg1 = P("58a", "r58a").D(k.U.Engleski ? "(box is empty)" : "(rubrika je prazna)");
                pg1.Tezina = Tezina.Upozorenje;
                pg1.Poruka = k.U.Engleski ? "Box 58a: enter the contractual carrier – the company that issued the consignment note (box 62: " + izdavalac + ")."
                                          : "Rubrika 58a: upisati ugovornog prevoznika – preduzeće koje je izdalo tovarni list (r62: " + izdavalac + ").";
                pg1.Predlog = (izdavalac + " " + (naziv ?? "")).Trim();
                yield return pg1; yield break;
            }
            if (!k.Citljivo(r, "58a")) yield break;
            // v2.7: dovoljna je šifra preduzeća (UIC) ili prepoznatljiv naziv prevoznika; naziv, adresa i potpis nisu obavezni.
            if (ImaPrevoznika58a(k, r)) yield break;
            var pg = P("58a", "r58a").D((k.U.Engleski ? "Entered: „" : "Upisano: „") + Regex.Replace(r.Tekst ?? "", @"\s+", " ").Trim()
                + (k.U.Engleski ? "“ – no company code (UIC) and no carrier name." : "“ – nema šifre preduzeća (UIC) ni naziva prevoznika."));
            if (PecatNecitljiv(k, r))
            {
                pg.Tezina = Tezina.Upozorenje;
                pg.Dodatak += k.U.Engleski ? " (OCR reading of the stamp is unreliable – check manually.)" : " (OCR čitanje pečata nije pouzdano – proveriti ručno.)";
            }
            yield return pg;
        }

        /// <summary>v3.0 (2.9.3 tačka 3): šifra preduzeća izdavaoca iz r62 (4 cifre, pouzdano pročitana) – null ako je r62 prazna ili nečitljiva.</summary>
        internal static string IzdavalacR62(Kontekst k)
        {
            var s = Cifre(k.C.R62.Preduzece);
            if (s.Length != 4 || !k.C.R62.Popunjena) return null;
            if (k.Ocr && k.C.R62.Pouzdanost < 0.6) return null;
            return s;
        }

        /// <summary>
        /// Naziv prevoznika sa date šifre iz samog dokumenta (r57, r13, r7: „3057 Bulmarket“, „BMRC 3057“, „Unicom Tranzit 3154“);
        /// KP iz pravila. Naziv se ne izmišlja – null kada ga dokument nema.
        /// </summary>
        internal static string NazivPrevoznika(Kontekst k, string sifra)
        {
            if (k.P.Kp.JeKpSifra(sifra)) return k.P.Kp.Naziv;
            string Ocisti(string x) => Regex.Replace(Regex.Replace(x ?? "", @"^\s*[A-ZŽŠČĆĐ]{2,4}\s*:\s*", ""), @"\b(UIC|CIT|code|šifra|sifra)\b|\d{4}", "", RegexOptions.IgnoreCase).Trim(' ', ',', '-', ':', '(', ')', ';', '/');
            // naziv: bar 3 slova u nizu, nije oznaka mreže („BDŽ:“, „SRB:“ – reč iza koje je dvotačka), nije KP ni reč „via/za/carrier“
            bool Dobar(string n) => Regex.IsMatch(n ?? "", @"\p{L}{3,}") && !k.P.Kp.JeKp(n)
                && !Regex.IsMatch(n, @"^(SRB|RS|BG|HU|RO|HR|BA|MK|IŽS|IZS|via|for|za|carrier|prevoznik)$", RegexOptions.IgnoreCase);
            var izR57 = Ocisti(k.C.R57.Prevoznici.FirstOrDefault(x => Cifre(x.Sifra) == sifra)?.Naziv);
            if (Dobar(izR57)) return izR57;
            foreach (var t in new[] { k.C.R57.Tekst, k.C.R13.Tekst, string.Join("\n", k.C.R13.Stavke.Select(x => x.Tekst)), k.C.R7.Tekst, string.Join("\n", k.C.R7.Stavke.Select(x => x.Tekst)) })
            {
                foreach (var red in (t ?? "").Split('\n'))
                {
                    // reči naziva odvojene jednim razmakom (tri razmaka = granica kolone, iza je deonica: „3057 B   Povelyanovo“)
                    var m = Regex.Match(red, @"(?<!\d)" + sifra + @"(?!\d) ?[-–]? ?(?<n>\p{L}[\p{L}\.&]*(?: \p{L}[\p{L}\.&]*){0,2})(?!\s*:)(?![\p{L}\.&])");
                    if (!m.Success) m = Regex.Match(red, @"(?<![\p{L}\.&])(?<n>\p{L}[\p{L}\.&]*(?: \p{L}[\p{L}\.&]*){0,2})(?!\s*:) ?(?:UIC ?)?[-–]? ?(?<!\d)" + sifra + @"(?!\d)");
                    var n = m.Success ? Ocisti(m.Groups["n"].Value) : "";
                    if (Dobar(n)) return n;
                }
            }
            return null;
        }

        /// <summary>r58a ima šifru preduzeća (UIC, 4 cifre) ili prepoznatljiv naziv prevoznika (KP u bilo kom obliku, ili reč od 4+ slova).</summary>
        private static bool ImaPrevoznika58a(Kontekst k, Rubrika r58)
        {
            var r = k.C.R58a;
            if (Regex.IsMatch(Cifre(r.Sifra), @"^\d{4}$")) return true;
            var t = k.P.Kp.OcrIspravka(r.Tekst ?? "");
            if (Regex.IsMatch(t, @"(?<![\d.,/\-])\d{4}(?![\d.,/\-])")) return true;
            if (k.P.Kp.PominjeNaziv(t)) return true;
            var reci = Regex.Matches(r.Naziv + " " + t, @"\p{L}{4,}").Cast<Match>().Select(m => m.Value.ToLowerInvariant())
                .Where(w => !new[] { "ugovorni", "prevoznik", "naziv", "adresa", "potpis", "carrier", "contractual", "name", "address", "signature", "frachtf" }.Any(w.StartsWith));
            return reci.Any();
        }

        private static IEnumerable<Pogodak> R62(Kontekst k)
        {
            var r = k.C.R62;
            // v3.3.5 (B7, odluka korisnika 2.12.): r62 je uvek GREŠKA – i na radnoj verziji bez pečata (pravilo pečata više ne važi za R62)
            // v3.3.14 (A2, UID 3784): KP je prvi prevoznik – r62 upisuje KP pri preuzimanju; na listu pre overe samo napomena (kao UID 3791)
            if (!r.Popunjena && k.KpPrvi)
            {
                yield return new Pogodak("62", "r62") { Tezina = Tezina.Upozorenje, SamoInterno = true,
                    Poruka = k.U.Engleski ? "Box 62 is empty – KP fills it in at acceptance (draft before stamping)." : "r62 je prazna – popunjava je KP pri preuzimanju (list pre overe); posle overe prazna r62 je greška." };
                yield break;
            }
            if (!r.Popunjena) { yield return P("62", "r62").D(k.U.Engleski ? "(box is empty)" : "(rubrika je prazna)"); yield break; }
            // v2.8.1: sken na kome cifre r62 nisu pouzdano pročitane – interna napomena „r62 nečitljiva – proveriti ručno“, ne greška
            var nepotpuna = Prazno(r.Zemlja) || Prazno(r.Stanica) || Prazno(r.Preduzece) || Prazno(r.Broj);
            if (k.Ocr && (r.NepouzdanoCitanje || ((r.Status == StatusRubrike.Necitljivo || r.Pouzdanost < k.U.Prag || r.OcrSum) && nepotpuna)))
            {
                var procitano = string.Join(" / ", new[] { r.Zemlja, r.Stanica, r.Preduzece, r.Broj }.Select(x => Prazno(x) ? "?" : x));
                yield return new Pogodak("62", "r62-necitljivo")
                {
                    Tezina = Tezina.Info, SamoInterno = true,
                    Poruka = k.U.Engleski ? "Box 62 is not readable on the scan – check manually." : "r62 nečitljiva – proveriti ručno.",
                }.D((k.U.Engleski ? "Agent read: " : "Agent je pročitao: ") + procitano + " („" + Motor.TekstRubrike(k.C, "62") + "“).");
                yield break;
            }
            // v3.1 (odluka korisnika 21.11., 1.1): rubrika ima vrednost – nedostatak ili pogrešan oblik je pravilo R62-OBLIK (upozorenje sa predlogom),
            // nikad greška „nedostaje“; R62 (greška posle overe) ostaje samo za stvarno praznu rubriku (gore)
            yield break;
        }

        /// <summary>
        /// v3.1 (1.1): R62-OBLIK (upozorenje) – r62 ima vrednost, ali neki deo nije pročitan (donji red r62 na skenu) ili nije u propisanom obliku
        /// („3212 161400“ → predlog „3212 16140-0“). Sken nepouzdanih cifara ostaje INTERNO „r62 nečitljiva“ (pravilo R62).
        /// </summary>
        /// <summary>v3.8.3 (B6): pouzdanost r62 sa skena ispod praga za nalaz pošiljaocu (0,80); 0 = nepoznata.</summary>
        internal static bool R62Nesigurna(double pouzdanost) => pouzdanost > 0 && pouzdanost < 0.80;

        private static IEnumerable<Pogodak> R62Oblik(Kontekst k)
        {
            var r = k.C.R62;
            if (!r.Popunjena) yield break;
            var nepotpuna = Prazno(r.Zemlja) || Prazno(r.Stanica) || Prazno(r.Preduzece) || Prazno(r.Broj);
            if (k.Ocr && (r.NepouzdanoCitanje || ((r.Status == StatusRubrike.Necitljivo || r.Pouzdanost < k.U.Prag || r.OcrSum) && nepotpuna))) yield break;
            if (!k.Citljivo(r, "62")) yield break;
            // v3.3.7 (K-PRAZNO, pravilo 1.1.3 – korisnik 8.12.: „72 3212 → ispravno, 72 2155 je greška“): šifra države u r62 mora biti država preduzeća
            // (prvi prevoznik u lancu ili pošiljalac, RICS); preduzeće van šifarnika ili nesigurno pročitane cifre sa skena → INTERNO, ne GREŠKA
            if (R62DrzavaPreduzeca(r.Zemlja, r.Preduzece) is var (drz, drzP, nepoznato) && (drzP != null || nepoznato))
            {
                var nesigurno = k.Ocr && r.Pouzdanost > 0 && r.Pouzdanost < 0.90;
                if (nepoznato || nesigurno)
                    yield return new Pogodak("62", "r62-drzava-interno")
                    {
                        Tezina = Tezina.Info, SamoInterno = true,
                        Poruka = nepoznato ? "r62: preduzeće " + Regex.Replace(r.Preduzece ?? "", @"\D", "") + " – šifra nije u RICS 2021 (odluka 14.12., O9) – državu (" + Regex.Replace(r.Zemlja ?? "", @"\D", "") + ") proveriti ručno."
                                           : "r62: država " + Regex.Replace(r.Zemlja ?? "", @"\D", "") + " ne odgovara preduzeću " + Regex.Replace(r.Preduzece ?? "", @"\D", "") + " (" + drzP + ") – cifre sa skena nisu sigurne, proveriti ručno.",
                    };
                else
                    yield return new Pogodak("62", "r62-drzava")
                    {
                        Tezina = Tezina.Greska,
                        Poruka = k.U.Engleski ? "Box 62: the country code does not match the company code." : "Rubrika 62: šifra države ne odgovara šifri preduzeća.",
                    }.D((k.U.Engleski ? "r62: country " : "r62: država ") + Regex.Replace(r.Zemlja ?? "", @"\D", "") + (k.U.Engleski ? " does not match company " : " ne odgovara preduzeću ")
                        + Regex.Replace(r.Preduzece ?? "", @"\D", "") + " (" + drzP + ").");
            }
            var fali = new List<string>();
            if (Prazno(r.Zemlja)) fali.Add(k.U.Engleski ? "country" : "zemlja");
            if (Prazno(r.Stanica)) fali.Add(k.U.Engleski ? "station" : "stanica");
            if (Prazno(r.Preduzece)) fali.Add(k.U.Engleski ? "company code" : "šifra preduzeća");
            var obrazac = (string)k.P.PoId["R62"].Json["pattern_broj_otpravljanja"] ?? @"^\d{5}-?\d$|^\d{6}$";
            if (Prazno(r.Broj)) fali.Add(k.U.Engleski ? "consignment number" : "broj otpravljanja");
            else if (!Regex.IsMatch(r.Broj, @"\p{L}") && (!Regex.IsMatch(Regex.Replace(r.Broj, @"\s", ""), obrazac)
                     // „161400“ bez crtice pred kontrolnom cifrom (samo tekst PDF-a/Excel/Word; OCR crticu često ne vidi)
                     || (!k.Ocr && Regex.IsMatch(Regex.Replace(r.Broj, @"\s", ""), @"^\d{6}$"))))
                fali.Add((k.U.Engleski ? "consignment number in the format 12345-6 (entered: " : "broj otpravljanja u obliku 12345-6 (upisano: ") + r.Broj + ")");
            if (fali.Count == 0) yield break;
            // v3.3.5 (B7, odluka 2.12.): nepotpuna r62 (nedostaje zemlja / stanica / šifra preduzeća / broj otpravljanja) je GREŠKA i bez pečata;
            // samo oblik broja (crtica pred kontrolnom cifrom) ostaje upozorenje sa predlogom. Nesiguran sken: INTERNO (gore) i E3 (Motor).
            var nepotpunaR62 = Prazno(r.Zemlja) || Prazno(r.Stanica) || Prazno(r.Preduzece) || Prazno(r.Broj);
            var pg = P("62", "r62").D((k.U.Engleski ? "Check the format; not read or not in the prescribed form: " : "Proveriti oblik; nije pročitano ili nije u propisanom obliku: ") + string.Join(", ", fali) + ".");
            if (PredlogR62(r) is string predlog) pg.Pr(predlog);
            if (nepotpunaR62) pg.Tezina = Tezina.Greska;
            // v3.8.3 (B6, N90 – „Sbizhub 22726111619050.pdf“ str. 6: OCR „2392“ 0,68, na originalu puna 72 / 240036 / 3212 / 161400): nesigurno pročitana r62 sa skena
            // nije osnova za grešku pošiljaocu – samo INTERNO
            if (nepotpunaR62 && k.Ocr && R62Nesigurna(r.Pouzdanost)) { pg.Tezina = Tezina.Info; pg.SamoInterno = true; }
            yield return pg;
        }

        /// <summary>
        /// v3.3.7 (1.1.3): (ISO država iz šifre države r62, ISO država preduzeća iz RICS – samo kada se RAZLIKUJE, inače null, preduzeće nije u šifarniku).
        /// Nepoznata šifra države ili nepotpuna r62 → (null, null, false) – bez nalaza (oblik proverava R62-OBLIK).
        /// </summary>
        internal static (string drzava, string drzavaPreduzeca, bool nepoznato) R62DrzavaPreduzeca(string zemlja, string preduzece)
        {
            var z = Regex.Replace(zemlja ?? "", @"\D", ""); var pr = Regex.Replace(preduzece ?? "", @"\D", "");
            if (z.Length != 2 || pr.Length != 4) return (null, null, false);
            var dz = RicsKodovi.DrzavaUic(z);
            if (dz == null) return (null, null, false);
            var dp = RicsKodovi.DrzavaPreduzeca(pr);
            if (dp == null) return (dz, null, true);
            return (dz, dp == dz ? null : dp, false);
        }

        /// <summary>
        /// v3.1 (1.1): predlog ispravnog oblika r62 iz upisanih delova – „72 240036 3212 161400“ → „72 240036 3212 16140-0“; deo koji nije pročitan je X šablon.
        /// </summary>
        internal static string PredlogR62(Identifikacija r)
        {
            string Broj(string b)
            {
                var d = Regex.Replace(b ?? "", @"\D", "");
                if (Regex.IsMatch(b ?? "", @"\p{L}")) return b.Trim();          // „HER-SAD79“ – ostaje kako je upisano
                return d.Length == 6 ? d.Substring(0, 5) + "-" + d.Substring(5) : d.Length == 5 ? d + "-X" : "XXXXX-X";
            }
            var delovi = new[]
            {
                Prazno(r.Zemlja) ? "XX" : Regex.Replace(r.Zemlja, @"\D", ""),
                Prazno(r.Stanica) ? "XXXXXX" : Regex.Replace(r.Stanica, @"\s", ""),
                Prazno(r.Preduzece) ? "XXXX" : Regex.Replace(r.Preduzece, @"\D", ""),
                Broj(r.Broj),
            };
            return string.Join(" ", delovi);
        }

        // =========================================================================================== r21_subrules

        /// <summary>r21 upućuje na spisak kola („Siehe Wagenliste“), a priloženi spisak ima UN brojeve – UN broj je na spisku.</summary>
        /// v3.0 (2.9.3 tačka 1): UN broj na bilo kom priloženom spisku (i po kolima, Kemler/UN) – RID podaci mogu biti u r21 ili na spisku.
        private static bool UnNaSpisku(Kontekst k) => k.Spiskovi.Any(x => x.s.UnBrojevi.Count > 0 || x.s.Kola.Any(kk => UnBroj(kk.KemlerUn) != null));

        /// <summary>UN broj iz teksta: „UN 1005“, „UN-Nr. 1005“, „UN No. 1005“, „ООН 1005“, „1005“ uz Kemler („268/1005“).</summary>
        internal static string UnBroj(string t)
        {
            if (string.IsNullOrWhiteSpace(t)) return null;
            var m = Regex.Match(t, @"(?:(?<![A-Za-z])UN|ООН|OON)\s*[-.]?\s*(?:Nr\.?|No\.?|number|broj|br\.?)?\s*[:.]?\s*(\d{4})(?!\d)", RegexOptions.IgnoreCase);
            if (m.Success) return m.Groups[1].Value;
            m = Regex.Match(t.Trim(), @"^\d{2,3}X?\s*/\s*(\d{4})$");
            return m.Success ? m.Groups[1].Value : null;
        }

        /// <summary>UN brojevi iz r21 (pročitani i u tekstu rubrike).</summary>
        private static List<string> UnUR21(Kontekst k) =>
            k.C.R21.UnBrojevi.Where(u => !Prazno(u)).Concat(Regex.Matches(k.C.R21.Tekst ?? "", @"(?:(?<![A-Za-z])UN|ООН)\s*[-.]?\s*(?:Nr\.?|No\.?)?\s*[:.]?\s*(\d{4})(?!\d)", RegexOptions.IgnoreCase).Cast<Match>().Select(m => m.Groups[1].Value))
                .Distinct().ToList();

        private static IEnumerable<Pogodak> R21Desc(Kontekst k)
        {
            var r = k.C.R21;
            if (!r.Popunjena || !k.Citljivo(r, "21")) yield break;
            if (Prazno(r.OpisRobe)) yield return P("21", "r21");
            if (r.ZaostaliTekstSablona)
                yield return P("21", "r21-sablon").D((k.U.Engleski ? "Leftover template text: „" : "Zaostali tekst šablona: „") + r.ZaostaliTekst + "“.");
            // v3.0 (2.9.3 tačka 1): X u r23, a UN broja nema ni u r21 ni na spisku → greška „nedostaju RID podaci“
            // v3.1 (3.0.6 tačka 3.7, UID 044 – koncentrat pirita): X u r23 pročitan sa SKENA, a u r21 nema nikakvog RID znaka (UN broj, „RID“, klasa,
            // Kemler) – kućica sa skena nije dovoljna za grešku: samo INTERNO „r23 označena, a nema RID podataka – proveriti“
            if (N(k.C.R23.Tekst) == "x" && UnUR21(k).Count == 0 && !UnNaSpisku(k) && k.Ocr
                && !Regex.IsMatch(k.C.R21.Tekst ?? "", @"(?i)(?<![A-Za-z])(RID|ADR|klas[ae]?\s*\d|class\s*\d|Kemler|\d{2,3}\s*/\s*\d{4})(?![A-Za-z])"))
            {
                yield return new Pogodak("21", "r21-un-sken")
                {
                    Tezina = Tezina.Info, SamoInterno = true,
                    Poruka = k.U.Engleski ? "Box 23 (RID) looks marked on the scan, but box 21 has no RID data – check manually whether the goods are dangerous."
                                          : "r23 (RID) izgleda označena na skenu, a u r21 nema RID podataka – proveriti ručno da li je roba opasna.",
                };
                yield break;
            }
            if (N(k.C.R23.Tekst) == "x" && UnUR21(k).Count == 0 && !UnNaSpisku(k))
            {
                var pg = P("21", "r21-un").D(k.U.Engleski ? "Box 23 (RID) is marked, but there is no UN number in box 21 or on the wagon list." : "Rubrika 23 (RID) je označena, a UN broja nema ni u rubrici 21 ni na spisku kola.");
                pg.Poruka = k.U.Engleski ? "Box 21: RID data are missing (UN number, name, class)." : "Rubrika 21: nedostaju RID podaci (UN broj, naziv, klasa).";
                pg.Predlog = k.U.Engleski ? "UN 1005 AMMONIA, ANHYDROUS, 2.3 (8), RID" : "UN 1005 AMONIJAK, BEZVODNI, 2.3 (8), RID";
                yield return pg;
            }
        }

        private static IEnumerable<Pogodak> R21Uti(Kontekst k)
        {
            var r = k.C.R21;
            if (!r.Popunjena || !k.Citljivo(r, "21")) yield break;
            if (r.Uti.Any(u => Prazno(u.Broj))) yield return P("21", "r21-uti");
            if (k.C.Obrazac == "CIM_KOMBINOVANI" && r.Uti.Any(u => Prazno(u.Tip) || Prazno(u.Duzina) || Prazno(u.Neto) || Prazno(u.Tara)))
                yield return P("21", "r21-uti").D(k.U.Engleski ? "(combined transport: UTI number, type, length, net mass, tare)" : "(kombinovani saobraćaj: broj, tip, dužina, neto masa i tara UTI)");
        }

        private static IEnumerable<Pogodak> R21Imdg(Kontekst k)
        {
            if (JeRid(k) && k.C.PomorskaDeonica && !k.C.R21.ImdgIzjava) yield return P("21", "imdg");
        }

        /// <summary>
        /// R21-MRN: priručnik (Prilog 2, rubr. 21) – MRN je obavezan kada je podneta izvozna (E MRN) ili tranzitna (T/TS MRN)
        /// deklaracija; uslov se smatra ispunjenim kada je ta deklaracija u mailu. MRN bez prefiksa je takođe greška.
        /// </summary>
        private static IEnumerable<Pogodak> R21Mrn(Kontekst k)
        {
            var r = k.C.R21;
            var prefiksi = r.Mrn.Select(m => N(m.Prefiks)).ToList();
            bool ImaPrefiks(params string[] p) => prefiksi.Any(x => p.Contains(x));
            // Jedna stavka za sve deklaracije bez MRN u r21, sa predlogom iz same deklaracije (MRN, rok, sigurnost → TS MRN).
            var fale = new List<(string prefiks, string tip, List<Dokument> docs)>();
            var izvozne = k.Tip(TipDokumenta.IzvoznaDeklaracija).ToList();
            var jci = izvozne.SelectMany(d => d.Carinski).FirstOrDefault(c => c.Mrn.Count == 0 && !Prazno(c.BrojDeklaracije));
            if (izvozne.Any() && !ImaPrefiks("e mrn", "exs mrn"))
            {
                // JCI bez MRN-a: u r21 treba broj izvozne deklaracije (npr. 42072/C1/23309/2026), ne T MRN
                if (jci != null) { if (!jci.BrojDeklaracije.Split('/').Where(x => x.Length == 5).All(d => Cifre(r.Tekst).Contains(d))) fale.Add(("JCI", TipDokumenta.IzvoznaDeklaracija, izvozne)); }
                else fale.Add(("E MRN", TipDokumenta.IzvoznaDeklaracija, izvozne));
            }
            if (k.Tip(TipDokumenta.TranzitnaDeklaracija).Any() && !ImaPrefiks("t mrn", "ts mrn"))
            {
                var t1 = k.Tip(TipDokumenta.TranzitnaDeklaracija).ToList();
                var sig = t1.SelectMany(d => d.Carinski).Select(c => c.Sigurnost).FirstOrDefault(x => !Prazno(x));
                fale.Add((sig != null && sig != "0" ? "TS MRN" : "T MRN", TipDokumenta.TranzitnaDeklaracija, t1));
            }
            if (fale.Count > 0)
            {
                var predlozi = new List<string>();
                string Sta(string pref) => pref == "JCI" ? (k.U.Engleski ? "the export declaration number (JCI)" : "broja izvozne deklaracije (JCI)") : (k.U.Engleski ? "an MRN with the prefix '" : "MRN sa prefiksom '") + pref + "'";
                foreach (var (pref, tip, docs) in fale)
                {
                    if (pref == "JCI") { predlozi.Add((k.U.Engleski ? "Export declaration (JCI) " : "Izvozna deklaracija (JCI) ") + jci.BrojDeklaracije + (Prazno(jci.Carinarnica) ? "" : ", " + jci.Carinarnica)); continue; }
                    var c = docs.SelectMany(d => d.Carinski).ToList();
                    var mrn = c.SelectMany(x => x.Mrn).FirstOrDefault();
                    var rok = c.Select(x => x.Rok).FirstOrDefault(x => !Prazno(x));
                    if (mrn != null) predlozi.Add(pref + " " + mrn + (pref != "E MRN" && rok != null ? (k.U.Engleski ? ", deadline " : ", rok ") + rok : ""));
                    else if (rok != null && pref != "E MRN") predlozi.Add(pref + " " + (k.U.Engleski ? "<MRN from " : "<MRN iz ") + NazivTipa(tip, k.U.Engleski) + ">" + (k.U.Engleski ? ", deadline " : ", rok ") + rok);
                }
                yield return P("21", "r21-mrn").S("prefix", string.Join(k.U.Engleski ? " and " : " i ", fale.Select(f => Sta(f.prefiks)))).S("doc", string.Join(k.U.Engleski ? " and " : " i ", fale.Select(f => NazivTipa(f.tip, k.U.Engleski))))
                    .D((k.U.Engleski ? "Missing: " : "Nedostaje: ") + string.Join("; ", fale.Select(f => (f.prefiks == "JCI" ? (k.U.Engleski ? "export declaration number (JCI " : "broj izvozne deklaracije (JCI ") + jci.BrojDeklaracije + ")" : f.prefiks) + " (" + NazivTipa(f.tip, k.U.Engleski) + ", " + Fajlovi(f.docs) + ")")) + ".")
                    .Pr(predlozi.Count > 0 ? string.Join(" / ", predlozi) : null);
            }
            var dozvoljeni = new HashSet<string>(k.P.MrnPrefiksi.Select(N));
            foreach (var m in r.Mrn.Where(m => !dozvoljeni.Contains(N(m.Prefiks))))
                yield return P("21", "r21-mrn-prefiks-" + m.Broj).S("prefix", "E MRN / T MRN / TS MRN / EXS MRN / ENS MRN").S("doc", "MRN " + m.Broj)
                    .D((k.U.Engleski ? "(MRN without prefix: " : "(MRN bez prefiksa: ") + (m.Prefiks + " " + m.Broj).Trim() + ")");
        }

        /// <summary>
        /// Roba je otpad: NHM iz liste otpada (JSON codelists.waste_nhm: 7204, 4707, 3915, 7602, 7404…), reči otpad/otpaci/ostaci/
        /// scrap/Abfall/rifiuti/waste u r21, Annex VII u r9, dozvola za otpad u mailu, ili šifra 7.26.
        /// </summary>
        internal static bool JeOtpad(Kontekst k, out string razlog)
        {
            razlog = "";
            var nhm = k.C.R24.Stavke.Select(s => Cifre(s.Sifra + s.Tekst)).Concat(new[] { Cifre(k.C.R24.Tekst) }).Where(x => x.Length >= 4).ToList();
            var lista = k.P.OtpadNhm.FirstOrDefault(o => nhm.Any(x => x.StartsWith(o, StringComparison.Ordinal)));
            if (lista != null) { razlog = "NHM " + lista; return true; }
            var r21 = N(k.C.R21.Tekst);
            var rec = Regex.Match(r21, @"\b(otpad\w*|otpaci|ostaci|scrap|abfall\w*|rifiuti|waste)\b").Value;
            if (rec.Length > 0) { razlog = "„" + rec + "“ u r21"; return true; }
            if (Regex.IsMatch(N(Tekst(k.C.R9)), @"\b(annex vi|prilog vii|kretanju otpada)")) { razlog = "Annex VII u r9"; return true; }
            if (k.Tip(TipDokumenta.DozvolaOtpad).Any()) { razlog = "dozvola za otpad u mailu"; return true; }
            if (R7Ima(k, "26")) { razlog = "šifra 7.26"; return true; }
            return false;
        }

        /// <summary>R21-EWC (i X6): otpad bez EWC šifre u r21; predlog: indeksni brojevi iz dozvole ministarstva u mailu.</summary>
        private static IEnumerable<Pogodak> R21Ewc(Kontekst k)
        {
            if (k.C.R21.Ewc.Count > 0 || !JeOtpad(k, out var razlog)) yield break;
            var dozvole = k.Tip(TipDokumenta.DozvolaOtpad).ToList();
            var ewc = dozvole.SelectMany(d => d.Carinski.SelectMany(c => c.Ewc)).Distinct().ToList();
            yield return P("21", "ewc").D((k.U.Engleski ? "The goods are waste (" : "Roba je otpad (") + razlog + (k.U.Engleski ? "), box 21 has no EWC code." : "), a u rubrici 21 nema EWC šifre."))
                .Pr(ewc.Count > 0 ? "EWC " + string.Join(" / ", ewc) + (k.U.Engleski ? " (index numbers in the permit, " : " (indeksni brojevi iz dozvole, ") + Fajlovi(dozvole) + ")" : null);
        }

        private static bool PraznaKolaNaSpisku(Kontekst k) =>
            k.Spiskovi.Any(s => s.s.Kola.Any(x => x.Prazna || Regex.IsMatch(Cifre(x.Nhm), "^992[12]")))
            && k.Spiskovi.Any(s => s.s.Kola.Any(x => !x.Prazna && !Regex.IsMatch(Cifre(x.Nhm), "^992[12]")));

        private static IEnumerable<Pogodak> R21Cuv(Kontekst k)
        {
            if (k.C.Obrazac != "CUV" && PraznaKolaNaSpisku(k) && !k.C.R21.CuvNapomena) yield return P("21", "cuv");
        }

        // =========================================================================================== cross_rules

        private static IEnumerable<Pogodak> X1(Kontekst k)
        {
            // v3.0 (2.9.3 tačka 1): UN broj u r21 ili na spisku, a u r23 nema X → greška „treba X u r23“
            if ((UnUR21(k).Count > 0 || UnNaSpisku(k)) && N(k.C.R23.Tekst) != "x" && (!k.C.R23.Popunjena || k.Citljivo(k.C.R23, "23")))
            {
                var pg = P("23", "rid");
                pg.Poruka = k.U.Engleski ? "Box 23: the goods are dangerous (UN number in box 21 or on the wagon list) – mark X in box 23." : "Rubrika 23: roba je opasna (UN broj u rubrici 21 ili na spisku kola) – treba X u r23.";
                yield return pg;
            }
        }

        private static IEnumerable<Pogodak> X2(Kontekst k)
        {
            if (N(k.C.R23.Tekst) != "x") yield break;
            // v3.0: „X bez UN broja“ prijavljuje R21 (r21-un, greška „nedostaju RID podaci“); ovde samo preporuka za šifru 7.5
            if (!R7Ima(k, "5")) yield return P("7", "r7-5");
        }

        private static IEnumerable<Pogodak> X3(Kontekst k)
        {
            if (!JeRid(k) || !k.C.PomorskaDeonica) yield break;
            if (!k.C.R21.ImdgIzjava) yield return P("21", "imdg");
            var r9 = N(Tekst(k.C.R9));
            if (!Regex.IsMatch(r9, @"\b(5 4 2|5 4 5|sertifikat o pakovanju|packing certificate|container packing|beladebescheinigung)\b")) yield return P("9", "imdg-r9");
        }

        private static IEnumerable<Pogodak> X4(Kontekst k)
        {
            var pref = k.C.R21.Mrn.Select(m => N(m.Prefiks)).ToList();
            if (pref.Contains("e mrn") && !R9Pominje(k, TipDokumenta.IzvoznaDeklaracija) && !R9Pominje(k, TipDokumenta.DrugaCarinska))
                yield return P("9", "r9-" + TipDokumenta.IzvoznaDeklaracija).S("mrn_type", "E MRN");
            if ((pref.Contains("t mrn") || pref.Contains("ts mrn")) && !R9Pominje(k, TipDokumenta.TranzitnaDeklaracija) && !R9Pominje(k, TipDokumenta.DrugaCarinska))
                yield return P("9", "r9-" + TipDokumenta.TranzitnaDeklaracija).S("mrn_type", pref.Contains("ts mrn") ? "TS MRN" : "T MRN");
            if (k.C.R21.Arc.Count > 0 && !Regex.IsMatch(N(Tekst(k.C.R9)), @"\b(e ad|ead|e sad|akciz\w*|excise|arc)\b"))
                yield return P("9", "r9-arc").S("mrn_type", "ARC");
        }

        private static IEnumerable<Pogodak> X5(Kontekst k)
        {
            if (k.C.R22.Popunjena && !R22SaSkenaNesigurna(k) && !R7Stavke(k, "11").Any(s => !Prazno(s.Tekst))) yield return P("7", "r7-11");
        }

        /// <summary>R22 (upozorenje, v2.7): označena naročita pošiljka – poseban red za r22 (šifra 7.11 je X5, rubrika 7).</summary>
        private static IEnumerable<Pogodak> R22(Kontekst k)
        {
            if (k.C.R22.Popunjena && !R22SaSkenaNesigurna(k)) yield return P("22", "r22");
        }

        /// <summary>
        /// v3.3.4 (registar R-E288, 044 ID 1593 004NISBAR26): kućica r22 („naročita pošiljka“) pročitana samo sa skena (OCR, API je nije potvrdio), a u r7
        /// nema šifre 11 sa brojem odobrenja – oznaka nije pouzdana: R22 i X5 se ne javljaju pošiljaocu, Motor daje samo INTERNO „proveriti ručno“.
        /// </summary>
        internal static bool R22SaSkenaNesigurna(Kontekst k) =>
            k.C.R22.Popunjena && k.Ocr && !(k.C.ApiRubrike?.Contains("22") ?? false) && !R7Stavke(k, "11").Any(s => !Prazno(s.Tekst));

        private static IEnumerable<Pogodak> X6(Kontekst k) => R21Ewc(k);

        private static IEnumerable<Pogodak> X7(Kontekst k)
        {
            if (R7Stavke(k, "3").Any(s => Prazno(s.Tekst))) yield return P("7", "r7-3");
        }

        private static IEnumerable<Pogodak> X8(Kontekst k)
        {
            if (R7Stavke(k, "42").Any(s => Prazno(s.Tekst))) yield return P("7", "r7-42");
        }

        private static IEnumerable<Pogodak> X9(Kontekst k)
        {
            if (!ViseKolaIliTriUti(k) || R9PraznaObuhvata(k) || R9NesigurnaUzSpisak(k)) yield break;   // v3.3.8 (W6)
            if (k.Spiskovi.Count == 0 && SpisakNaveden(k) != null) yield break; // X26
            if (k.Spiskovi.Count == 0 || !SpisakNavedenR9IliR18(k)) yield return P("9", "spisak-r9");
        }

        /// <summary>v3.1 (3.0.6 tačka 3.1): spisak kola naveden u r9 (i sa OCR greškom: „gon list“) ili r18/r21 upućuje na spisak („vidi spisak kola CIT 23“).</summary>
        private static bool SpisakNavedenR9IliR18(Kontekst k) =>
            R9Pominje(k, TipDokumenta.SpisakKola) || (k.C.R9.Popunjena && (SpisakOcr(N(Tekst(k.C.R9))) || UpucujeNaSpisak(k.C.R18?.Tekst) || UpucujeNaSpisak(k.C.R21?.Tekst)));

        private static IEnumerable<Pogodak> X11(Kontekst k)
        {
            if (k.C.Obrazac == "CUV" || !PraznaKolaNaSpisku(k)) yield break;
            if (!k.C.R30.Cim || !k.C.R21.CuvNapomena) yield return P("21", "cuv");
        }

        private static IEnumerable<Pogodak> X12(Kontekst k)
        {
            foreach (var (r, b) in new[] { (k.C.R26, "26"), (k.C.R27, "27"), (k.C.R28, "28") })
                foreach (var x in Iznos(k, r, b, napomena: true)) yield return x;   // INTERNO „nečitljiva“ samo jednom (X12), ne i iz R26–R28
        }

        private static IEnumerable<Pogodak> X13(Kontekst k)
        {
            var r = k.C.R25;
            if (!r.Popunjena || !k.Citljivo(r, "25")) yield break;
            var mase = r.Pojedinacne.Select(Broj).Where(x => x.HasValue).Select(x => x.Value).ToList();
            var ukupno = Broj(r.Ukupno);
            if (mase.Count < 2 || !ukupno.HasValue) yield break;
            var zbir = mase.Sum();
            var tara = Broj(r.Tara) ?? 0;
            if (Math.Abs(zbir - ukupno.Value) > 1 && Math.Abs(zbir + tara - ukupno.Value) > 1)
                yield return P("25", "x13").S("sum", zbir.ToString("0.##", CultureInfo.InvariantCulture)).S("total", ukupno.Value.ToString("0.##", CultureInfo.InvariantCulture));
        }

        private static IEnumerable<Pogodak> X14(Kontekst k)
        {
            var d29 = Datum(k.C.R29.Datum, k.U.ReferentniDatum.Year);
            if (!d29.HasValue) yield break;
            var d16 = Datum(k.C.R16.Datum, d29.Value.Year);
            if (d16.HasValue && d29.Value.Date > d16.Value.Date) yield return P("29", "x14");
        }

        private static IEnumerable<Pogodak> X16(Kontekst k)
        {
            if (EuRazmena(k) && (Prazno(k.C.R1.Pdv) || Prazno(k.C.R4.Pdv))) yield return P("1", "pdv-1");
        }

        private static IEnumerable<Pogodak> X17(Kontekst k)
        {
            var zastarele = k.P.ValuteZastarele;
            if (new[] { k.C.R26, k.C.R27, k.C.R28 }.Any(r => r.Popunjena && zastarele.Contains((r.Valuta ?? "").Trim().ToUpperInvariant())))
                yield return P("26", "hrk");
        }

        private static string R62Tekst(Identifikacija r) =>
            string.Join(" ", new[] { r.Zemlja, r.Stanica, r.Preduzece, r.Broj }.Where(x => !Prazno(x))).Trim() is var t && t.Length > 0 ? t : r.Tekst;

        private static IEnumerable<Pogodak> X19(Kontekst k)
        {
            if (k.Spiskovi.Count == 0) yield break;
            var c = k.C.R62;
            if (!c.Popunjena) yield break; // nema sa čim da se poredi (R62 prijavljuje prazno)
            // Više strana prepoznatih kao spisak: porede se one koje imaju identifikaciju pošiljke.
            var saIdentifikacijom = k.Spiskovi.Where(x => x.s.R62.Popunjena && !Prazno(x.s.R62.Stanica) && !Prazno(x.s.R62.Broj)).ToList();
            foreach (var (dok, s) in saIdentifikacijom.Count > 0 ? saIdentifikacijom : k.Spiskovi)
            {
                // v3.3.2 (E5): K-200 / KOL-65 su interni obrasci KP (tranzitna lista) – nemaju rubriku 62
                if (s.InterniObrazacKp || Regex.IsMatch(Saobracaj.Common.Text.TekstUtil.Kljuc(System.IO.Path.GetFileNameWithoutExtension(dok.Fajl ?? "")).Replace(" ", ""), @"^(k-?200|kol-?65)")) continue;
                var l = s.R62;
                // OCR spiska: identifikacija pročitana samo delimično (npr. "1 620 2") ne može pouzdano da se poredi.
                if (l.Popunjena && dok.Izvor == "ocr" && (Prazno(l.Zemlja) || Prazno(l.Stanica) || Prazno(l.Preduzece) || Prazno(l.Broj))) continue;
                // v3.3.2 (E5, UID 1698 „CIT 23 Ortisoara.pdf“: „62 / 44“ – oznake rubrika umesto 78 741025 3957 250110): identifikacija koja ne liči na r62
                // (zemlja 2 cifre, stanica bar 5, broj otpravljanja bar 5 cifara) nije pročitana – nema neslaganja
                if (l.Popunjena && (Cifre(l.Zemlja).Length != 2 || Cifre(l.Stanica).Length < 5 || Cifre(l.Broj).Length < 5)) continue;
                // v3.3.5 (C5, INDEKS 054/062/071 – Eurolog spisak „72 16503-5 2026 03200-3“): na mestu šifre preduzeća je GODINA – to je otpravna
                // stanica + godina + uputna stanica, a ne r62 (r62 = zemlja + stanica + šifra preduzeća 4 cifre + broj otpravljanja)
                if (l.Popunjena && JeGodinaUmestoPreduzeca(l.Preduzece, k.U.ReferentniDatum.Year)) continue;
                if (!l.Popunjena)
                {
                    // v2.8.4 (5): identifikacija nije upisana na spisku (COAL 16+, SKM) – to nije neslaganje; najviše napomena
                    // (greška X19 samo kada je identifikacija upisana i na spisku i u r62, a razlikuju se)
                    if (dok.Izvor != "excel") // Excel bez prepoznate identifikacije: možda je samo drugačiji raspored kolona
                    {
                        var pg = P("62", "x19-" + dok.Fajl).S("list_value", k.U.Engleski ? "not entered" : "nije upisana").S("cim_value", R62Tekst(c)).D("(" + dok.Fajl + ")");
                        pg.Tezina = Tezina.Upozorenje;
                        pg.Poruka = k.U.Engleski ? "The consignment identification (box 62) is not entered on the wagon list." : "Na spisku kola nije upisana identifikacija pošiljke (r62).";
                        yield return pg;
                    }
                    continue;
                }
                // OCR može da pročita jednu cifru pogrešno (npr. ivica kućice kao "1"): kod OCR-a se toleriše razlika od jedne cifre.
                var tolerancija = dok.Izvor == "ocr" || k.Dok.Izvor == "ocr" ? 1 : 0;
                bool Razlika(string a, string b) => !Prazno(a) && !Prazno(b) && Saobracaj.Common.Text.TekstUtil.Rastojanje(Cifre(a), Cifre(b)) > tolerancija;
                if (Razlika(l.Zemlja, c.Zemlja) || Razlika(l.Stanica, c.Stanica) || Razlika(l.Preduzece, c.Preduzece) || Razlika(l.Broj, c.Broj))
                    yield return P("62", "x19-" + dok.Fajl).S("list_value", R62Tekst(l)).S("cim_value", R62Tekst(c)).D("(" + dok.Fajl + ")");
            }
        }

        /// <summary>v3.3.5 (C5): „šifra preduzeća“ sa spiska je godina dokumenta (±1) – zapis nije r62.</summary>
        internal static bool JeGodinaUmestoPreduzeca(string preduzece, int godina)
        {
            var d = Cifre(preduzece);
            return d.Length == 4 && int.TryParse(d, out var g) && g >= 2000 && g <= 2099 && Math.Abs(g - godina) <= 1;
        }

        private static IEnumerable<Pogodak> X20(Kontekst k)
        {
            if (!ViseKolaIliTriUti(k) || R9NesigurnaUzSpisak(k)) yield break;   // v3.3.8 (W6)
            if (k.Spiskovi.Count == 0 && SpisakNaveden(k) != null) yield break; // X26
            if (!R9PraznaObuhvata(k) && (k.Spiskovi.Count == 0 || !SpisakNavedenR9IliR18(k))) yield return P("9", "spisak-r9");
        }

        private static IEnumerable<Pogodak> X21(Kontekst k)
        {
            // v3.0 (2.9.3 tačka 1): kolona RID na spisku je potrebna samo kada kola nose RAZLIČITU opasnu robu (prazna kolona RID kod
            // iste robe nije greška – amonijak 52 290239 3057 001784: UN 1005 u r21, svih 12 kola NHM 281410)
            if (k.Spiskovi.Count == 0 || N(k.C.R23.Tekst) != "x") yield break;
            var kola = k.Spiskovi.SelectMany(s => s.s.Kola).Where(x => !x.Prazna).ToList();
            var unR21 = UnUR21(k);
            // v3.3.4 (arhiva UID 732: GG055 – NHM 1274 i 9922, bez UN broja u r21 → lažna GREŠKA X21): NHM praznih kola (9921/9922) nije roba, a „različita
            // opasna roba“ traži bar jedan UN broj u r21
            var nhm = kola.Select(x => Cifre(x.Nhm)).Where(x => x.Length >= 4).Select(x => x.Substring(0, 4)).Where(x => !x.StartsWith("992", StringComparison.Ordinal)).Distinct().ToList();
            var razlicita = unR21.Count > 1 || (unR21.Count >= 1 && nhm.Count > 1 && unR21.Count != nhm.Count);
            // v3.8.5 (C2, N142 – 7284, UID 4025): gledaju se svi spiskovi voza – ista kola na drugom spisku imaju RID, ili „Wagenliste“ iz PDF-a nosi sve UN brojeve lista
            var poKolima = kola.Count > 0 && (kola.GroupBy(x => Cifre(x.Broj)).All(g => g.Any(x => x.Rid || UnBroj(x.KemlerUn) != null))
                                              || unR21.Count > 0 && unR21.All(u => k.Spiskovi.Any(s => Regex.IsMatch(s.s.RidTekst ?? "", @"(?<!\d)" + Cifre(u) + @"(?!\d)"))));
            if (razlicita && !poKolima)
            {
                var pg = P("23", "x21").D(k.U.Engleski ? "(UN numbers in box 21: " + string.Join(", ", unR21) + "; NHM on the list: " + string.Join(", ", nhm) + ")"
                                                       : "(UN brojevi u r21: " + string.Join(", ", unR21) + "; NHM na spisku: " + string.Join(", ", nhm) + ")");
                pg.Poruka = k.U.Engleski ? "The wagons carry different dangerous goods – the wagon list must contain the RID data for each wagon." : "Kola nose različitu opasnu robu – na spisku kola treba RID podaci po kolima.";
                pg.Predlog = k.U.Engleski ? "wagon list: UN number, name and class next to each wagon" : "spisak kola: UN broj, naziv i klasa uz svaka kola";
                yield return pg;
            }
        }

        /// <summary>X22: carinski dokument u mailu ili MRN u r21 → naveden u r9 ili r7 šifra 10 (Prilog 2: „Prateći dokument mora da se upiše u rubriku 9“).</summary>
        private static IEnumerable<Pogodak> X22(Kontekst k)
        {
            if (R9PraznaObuhvata(k)) yield break; // R9 navodi sve priložene dokumente
            foreach (var tip in new[] { TipDokumenta.IzvoznaDeklaracija, TipDokumenta.TranzitnaDeklaracija, TipDokumenta.DrugaCarinska })
            {
                var docs = k.TipSaDosijeom(tip).ToList();   // v2.8.4: carinski dokumenti iz celog dosijea
                if (docs.Count == 0) continue;
                if (R9Pominje(k, tip) || R710Pominje(k, tip)) continue;
                // v3.5.0 (R-L575, „Prahovo br.2.pdf“): r9 „MRN : 26SK526402637204B7“ navodi carinski dokument i bez reči „export“/„E MRN“
                // (prefiks MRN u r21 proverava R21-MRN, upozorenje)
                if (R9MrnBroj(Tekst(k.C.R9))) continue;
                if (tip == TipDokumenta.DrugaCarinska && (R9Pominje(k, TipDokumenta.IzvoznaDeklaracija) || R9Pominje(k, TipDokumenta.TranzitnaDeklaracija))) continue;
                yield return P("9", "r9-" + tip).S("doc", NazivTipa(tip, k.U.Engleski) + " – " + Fajlovi(docs));
            }
        }

        /// <summary>v3.5.0 (R-L575): r9 navodi MRN – natpis „MRN“ i broj oblika MRN (godina, država, 14 znakova, bar 6 cifara).</summary>
        internal static bool R9MrnBroj(string r9)
        {
            foreach (Match m in Regex.Matches((r9 ?? "").ToUpperInvariant(), @"\bMRN\b[^A-Z0-9]{0,6}(\d{2}[A-Z]{2}[A-Z0-9]{14})(?![A-Z0-9])"))
                if (m.Groups[1].Value.Count(char.IsDigit) >= 6) return true;
            return false;
        }

        private static IEnumerable<Pogodak> X23(Kontekst k)
        {
            var nisu = new List<string>();
            foreach (var tip in new[] { TipDokumenta.Eur1, TipDokumenta.UverenjeOPoreklu, TipDokumenta.Sertifikat, TipDokumenta.Faktura })
            {
                var docs = k.Tip(tip).ToList();
                if (docs.Count == 0 || R9Pominje(k, tip)) continue;
                nisu.Add(NazivTipa(tip, k.U.Engleski) + " (" + Fajlovi(docs) + ")");
            }
            if (nisu.Count > 0) yield return P("9", "r9-ostali").S("doc", string.Join(k.U.Engleski ? " and " : " i ", nisu));
        }

        /// <summary>Spisak kola naveden u r9 ili r18 (sinonimi: Wagon list, Wagenliste, Spisak kola, CIT 23, siehe Wagenliste, Vidi spisak kola…); null ako nije.</summary>
        private static string SpisakNaveden(Kontekst k)
        {
            if (R9Pominje(k, TipDokumenta.SpisakKola)) return "9";
            if (R18PominjeSpisak(k)) return "18";
            return null;
        }

        /// <summary>X26: spisak kola je naveden u r9, a nije priložen u mailu (za r18 od v2.7 važi R18-SPISAK, upozorenje).</summary>
        private static IEnumerable<Pogodak> X26(Kontekst k)
        {
            if (k.SpiskoviSaDosijeom.Count > 0 || !R9Pominje(k, TipDokumenta.SpisakKola)) yield break;   // v2.8.4: i iz dosijea
            var pomen = k.C.R9.Stavke.Select(s => (s.Sifra + " " + s.Tekst).Trim()).Concat(new[] { (k.C.R9.Tekst ?? "").Replace("\n", " / ") })
                .FirstOrDefault(x => Pominje(x, TipDokumenta.SpisakKola)) ?? "";
            // v3.2.4 (G): spisak često stiže posebnim mailom – bez pečata upozorenje, overen list greška
            foreach (var x in PoOveri(k, P("9", "spisak-nije-prilozen")
                .D((k.U.Engleski ? "Box 9: „" : "U rubrici 9 piše „") + pomen + (k.U.Engleski ? "“, but no wagon list is attached to the mail." : "“, a spisak kola nije priložen u mailu.")), true))
                yield return x;
        }

        /// <summary>X27: prilog naveden u r9 (faktura, EUR.1, sertifikat…), a nije u mailu – upozorenje.</summary>
        private static IEnumerable<Pogodak> X27(Kontekst k)
        {
            var nema = new List<string>();
            foreach (var tip in new[] { TipDokumenta.Faktura, TipDokumenta.Eur1, TipDokumenta.UverenjeOPoreklu, TipDokumenta.Sertifikat, TipDokumenta.IzvoznaDeklaracija, TipDokumenta.TranzitnaDeklaracija,
                                        TipDokumenta.IzvestajRadioloski, TipDokumenta.AnnexVii })
                if (R9Pominje(k, tip) && !k.TipSaDosijeom(tip).Any() && !(TipDokumenta.JeCarinski(tip) && k.SviSaDosijeom.Any(d => TipDokumenta.JeCarinski(d.Tip))))
                    nema.Add(NazivTipa(tip, k.U.Engleski));
            if (nema.Count > 0) yield return P("9", "r9-nije-u-mailu").S("doc", string.Join(", ", nema));
        }

        /// <summary>X28: uslov isporuke u fakturi/deklaraciji (npr. DAP Alesd) razlikuje se od plaćanja troškova u r20 (franko / Incoterms).</summary>
        private static IEnumerable<Pogodak> X28(Kontekst k)
        {
            var izvor = k.Svi.Where(d => !TipDokumenta.JeTovarniList(d.Tip) && !Prazno(d.Incoterms)).ToList();
            if (izvor.Count == 0) yield break;
            var inco = izvor.GroupBy(d => d.Incoterms.Split(' ')[0]).OrderByDescending(g => g.Count()).First();
            var kod = inco.Key;
            var r20 = (k.C.R20.Tekst ?? "").ToUpperInvariant();
            if (Regex.IsMatch(r20, @"(?<![A-Z])" + kod + @"(?![A-Z])")) yield break;
            var cim = k.C.R20Incoterms == "oznaceno" || Incoterm(k) != null ? (Incoterm(k)?.kod ?? "Incoterms") : k.C.R20Franko == "oznaceno" || Regex.IsMatch(r20, "FRANKO|FRANCO") ? (k.U.Engleski ? "carriage paid (franco)" : "franko prevoznina") : (k.U.Engleski ? "not entered" : "nije upisano");
            var docs = inco.ToList();
            var uslov = docs.Select(d => d.Incoterms).OrderByDescending(x => x.Length).First(); // sa mestom ("DAP Verona"), ne samo "DAP"
            yield return P("20", "x28").S("cim", cim).S("inco", uslov).S("doc", string.Join(", ", docs.Select(d => NazivTipa(d.Tip, k.U.Engleski)).Distinct()))
                .D("(" + string.Join(", ", docs.Select(d => NazivTipa(d.Tip, k.U.Engleski) + " " + Fajlovi(new[] { d }))) + ")").Pr(uslov);
        }

        /// <summary>X29 (greška): NHM na spisku kola ima manje od 4 cifre; X29-NHM6 (preporuka): 4–5 cifara (kao r24, v2.7).</summary>
        private static IEnumerable<Pogodak> X29(Kontekst k) => NhmSpisak(k, x => x.Length < 4, "x29-", false);

        private static IEnumerable<Pogodak> X29Nhm6(Kontekst k) => NhmSpisak(k, x => x.Length == 4 || x.Length == 5, "x29-nhm6-", true);

        private static IEnumerable<Pogodak> NhmSpisak(Kontekst k, Func<string, bool> los, string kljuc, bool sest)
        {
            foreach (var (dok, s) in k.Spiskovi)
            {
                var lose = s.Kola.Select(x => Cifre(x.Nhm)).Where(x => x.Length > 0 && los(x)).ToList();
                if (lose.Count == 0) continue;
                // v3.3.3 (B3, UID 1726 CIT 23: „upisano 3461 (4 cifre)“ – to su plombe): NHM sa 6 cifara u zaglavlju spiska važi za redove – X29-NHM6 se ne prijavljuje
                if (sest && Cifre(s.NhmZaglavlje).Length >= 6) continue;
                var g = lose.GroupBy(x => x).OrderByDescending(x => x.Count()).First();
                var opis = (k.U.Engleski ? "Wagon list (" : "Spisak kola (") + Fajlovi(new[] { dok }) + "): " + (k.U.Engleski ? "entered " : "upisano ") + g.Key + " (" + g.Key.Length
                           + (k.U.Engleski ? " digits) in " + lose.Count + " rows." : " cifre) u " + lose.Count + " " + (lose.Count % 10 == 1 && lose.Count % 100 != 11 ? "redu." : "redova."));
                var pg = P("CIT 23", kljuc + dok.Fajl).S("nhm", g.Key).D(opis);
                if (sest)
                {
                    var (sifra, izvor) = Nhm6(k, g.Key);
                    pg.S("izvor", izvor ?? "").Pr(sifra);
                    if (izvor != null) pg.Dodatak = pg.Dodatak.TrimEnd('.') + (k.U.Engleski ? "; 6 digits preferred" : "; poželjno 6 cifara") + izvor + ".";
                }
                else pg.Pr(PredlogNhm(k, g.Key));
                // v3.3.3 (B5): nalaz sa spiska koji nije pouzdano pročitan (sken, nepotpun) ne ide pošiljaocu – samo INTERNO
                if (s.Nepotpun || (dok.Izvor == "ocr" && s.Kola.Count > 0 && !(s.UkupnoNetoKg > 0 || s.UkupnoTaraKg > 0) && sest)) pg.SamoInterno = true;
                yield return pg;
            }
        }

        private static IEnumerable<Pogodak> X24(Kontekst k)
        {
            var uR21 = new HashSet<string>(k.C.R21.Mrn.Select(m => N(m.Broj).Replace(" ", "")));
            var naSpisku = new HashSet<string>(k.Spiskovi.SelectMany(s => s.s.Kola.SelectMany(x => x.Mrn)).Select(m => N(m).Replace(" ", "")));
            var parovi = k.Svi.Where(d => d.Tip == TipDokumenta.TabelaMrn).SelectMany(d => d.Carinski).SelectMany(c => c.MrnPoUti)
                .Where(m => !Prazno(m.Broj)).GroupBy(m => N(m.Broj).Replace(" ", "")).Select(g => g.First()).ToList();
            var nema = parovi.Where(m => !uR21.Contains(N(m.Broj).Replace(" ", "")) && !naSpisku.Contains(N(m.Broj).Replace(" ", ""))).ToList();
            if (nema.Count == 0) yield break;
            yield return P("21", "x24").S("mrn", string.Join(", ", nema.Select(m => m.Broj))).S("uti", string.Join(", ", nema.Select(m => Prazno(m.Uz) ? "?" : m.Uz)));
        }

        private static IEnumerable<Pogodak> X25(Kontekst k)
        {
            // v3.2.4 (G): R29 i X25 za isti datum su jedan nalaz – kada je R29 u pravilima, on ga prijavljuje (uz pravilo pečata)
            if (k.P.PoId.ContainsKey("R29")) yield break;
            var d = Datum(k.C.R29.Datum, k.U.ReferentniDatum.Year);
            if (d.HasValue && d.Value.Date > k.U.ReferentniDatum.Date) yield return P("29", "r29-buducnost").S("date", d.Value.ToString("dd.MM.yyyy"));
        }

        // =========================================================================================== company_rules

        private static bool KpUgovorni(Kontekst k) => k.P.Kp.JeKpSifra(k.C.R62.Preduzece) || k.P.Kp.JeKpSifra(k.C.R58a.Sifra);

        // ------------------------------------------------------------------ r7: platilac za deonicu kroz Srbiju (v2.7)

        /// <summary>Jedan zapis o platiocu u r7: „Frachtzahler RS ist …“, „Payer SRB/HR/SI/IT is …“, „16. Frachtzahler: …“.</summary>
        internal sealed class PlatilacR7
        {
            public string Zapis = "", Opseg = "", Naziv = "";
            /// <summary>Opseg pokriva Srbiju (SRB, RS, IŽS, ŽS, Srbija… ili deonica KP).</summary>
            public bool Srbija;
            /// <summary>Platilac za ceo put, bez deonica (pokriva i Srbiju).</summary>
            public bool CeoPut;
            /// <summary>Platilac je KP (KP, K prevoz, Kombinovani prevoz, КП, 3212).</summary>
            public bool Kp;
            public bool PokrivaSrbiju => Srbija || CeoPut;
        }

        internal sealed class AnalizaR7
        {
            public List<PlatilacR7> Platioci = new List<PlatilacR7>();
            /// <summary>Zapisi bez reči platilac/prevoznik sa KP uz oznaku srpske deonice („16. IŽS: KP 3212“).</summary>
            public List<string> Nejasni = new List<string>();
            public IEnumerable<PlatilacR7> ZaSrbiju => Platioci.Where(p => p.PokrivaSrbiju && p.Naziv.Length > 0);
        }

        // v2.8.4 (3): i „plaćanje / placanje / plaća / placa / Zahlung / payment / paid by“ („Plaćanje u RS za KP(3212): Panšped“)
        private static readonly Regex RecPlatioca = new Regex(@"(?<!\p{L})(?:freight\s*payer|payeur\s+du\s+fret|frachtzahler|platilac|platioc\p{L}*|payeur|payer|zahler|k[öo]lts[ée]gvisel[őöo]\p{L}*|pla[ćc]anje|pla[ćc]a|zahlung|payment|paid\s+by)(?!\p{L})", RegexOptions.IgnoreCase);
        private static readonly Regex RecPrevoznika = new Regex(@"(?<!\p{L})(?:prevoznik\p{L}*|bef[öo]e?rderer|carrier|transporteur|vettore|fuvaroz[óo]\p{L}*)(?!\p{L})", RegexOptions.IgnoreCase);
        private static readonly Regex Razdvajac = new Regex(@"\s*(?::|=|(?<!\p{L})(?:is|ist|je|est)(?!\p{L})|\s[–-]\s)\s*", RegexOptions.IgnoreCase);
        private static readonly HashSet<string> SrpskeOznake = new HashSet<string>
        {
            "srb", "rs", "srbija", "srbiji", "srbije", "srbiju", "serbia", "serbien", "serbie", "szerbia", "serbian", "serbischen", "serbische", "srpsku", "srpska", "srpskoj", "srpske",
            "izs", "zs", "infrastruktura", "zeleznice", "srbije",
        };
        private static readonly HashSet<string> ReciOpsega = new HashSet<string>
        {
            "za", "deonicu", "deonica", "deonici", "deonice", "ceo", "celu", "put", "relaciju", "relacija", "for", "fo", "the", "section", "sections", "whole", "route", "routes", "entire",
            "path", "part", "teil", "fuer", "fur", "auf", "die", "der", "den", "strecke", "ganze", "gesamte", "pour", "la", "le", "de", "du", "sur", "az", "a", "szakaszon", "szakasz",
            "on", "in", "i", "und", "and", "et", "kroz", "through", "durch",
            // v3.3.6 (K4, UID 2117 „Payer lines is …“, „payer for all sections“): ceo put
            "lines", "line", "all", "alle", "sve", "svim", "svih", "celom", "cijeli", "cijelu", "toate", "tutte", "osszes",
        };

        /// <summary>Pravni oblik firme na kraju naziva (posle njega naziv je završen).</summary>
        private static readonly Regex PravniOblik = new Regex(@"(?<!\p{L})(d\.?\s?o\.?\s?o\.?|gmbh|kft\.?|a\.\s?s\.?|s\.\s?r\.\s?o\.?|srl|s\.r\.l\.?|ltd\.?|ag|sa|s\.p\.a\.?|spa|bv|nv|a\.?d\.?|zrt\.?|sro|inc\.?)\s*$", RegexOptions.IgnoreCase);

        /// <summary>Reč za platioca koju analiza umeće posle šifre 16 (bez razmaka – razlikuje se od upisanog „Freight payer“).</summary>
        private const string UmetnutPlatilac = "FreightPayer";

        /// <summary>Oznaka novog reda u analizi r7 (kraj naziva platioca).</summary>
        private static readonly string NR = ((char)0x2029).ToString();

        /// <summary>OCR greške u reči „Frachtzahler“ („Frachjzahjler“, „Frachtzahier“): reč do 3 slova razlike → „Frachtzahler“.</summary>
        private static string IspraviRecPlatioca(string t)
        {
            t = Regex.Replace(t, @"(?<!\p{L})\p{L}{9,15}(?!\p{L})", m =>
                !RecPlatioca.IsMatch(m.Value) && m.Value.StartsWith("Fr", StringComparison.OrdinalIgnoreCase)
                && Saobracaj.Common.Text.TekstUtil.Rastojanje(m.Value.ToLowerInvariant(), "frachtzahler") <= 3 ? "Frachtzahler" : m.Value);
            return IspraviVeznike(t);
        }

        /// <summary>Reči za platioca kojima OCR često pokvari jedno slovo („Piatilac“, „Paver“, „Zahiung“) – tolerancija 1 slovo.</summary>
        private static readonly string[] ReciPlatiocaTolerancija = { "platilac", "payer", "zahler", "placanje", "zahlung", "payment" };

        /// <summary>
        /// v2.8.4 (3): OCR greške u veznicima i rečima za platioca u r7 – samo za te reči, tolerancija 1 slovo:
        /// „und“ ↔ „ud/urd/unv“, „ist“ ↔ „is/lst/1st“, „für“ ↔ „fur/fiir“; „Piatilac“ → „Platilac“, „Paver“ → „Payer“.
        /// (Ostale reči se ne menjaju: „list“, „in“, „it“ nisu „ist“.)
        /// </summary>
        internal static string IspraviVeznike(string t)
        {
            t = Regex.Replace(t ?? "", @"(?<![\p{L}\d])(?:ud|urd|unv|umd|uod|und)(?!\p{L})", "und", RegexOptions.IgnoreCase);
            t = Regex.Replace(t, @"(?<![\p{L}\d])(?:lst|1st|isl|ist)(?!\p{L})", "ist", RegexOptions.IgnoreCase);
            t = Regex.Replace(t, @"(?<![\p{L}\d])(?:fur|fiir|f[üu]r)(?!\p{L})", "für", RegexOptions.IgnoreCase);
            return Regex.Replace(t, @"(?<![\p{L}\d])\p{L}{4,9}(?!\p{L})", m =>
            {
                if (RecPlatioca.IsMatch(m.Value)) return m.Value;
                var k = PraviloKp.Normalizuj(m.Value);
                foreach (var r in ReciPlatiocaTolerancija)
                    if (Math.Abs(k.Length - r.Length) <= 1 && Saobracaj.Common.Text.TekstUtil.Rastojanje(k, r) == 1)
                        return char.IsUpper(m.Value[0]) ? char.ToUpperInvariant(r[0]) + r.Substring(1) : r;
                return m.Value;
            });
        }

        /// <summary>
        /// „Payer for HU: A; SRB: B“ (i „, SRB: B“): reč za platioca važi i za sledeće „oznaka deonice: naziv“ u istoj rečenici –
        /// ispred takve oznake se umeće reč „Payer“, pa se analizira kao poseban zapis.
        /// </summary>
        private static string NastavciPlatioca(string t, Func<string, bool> samoOpseg)
        {
            var sb = new System.Text.StringBuilder();
            int poz = 0;
            foreach (Match m in Regex.Matches(t, @"[;,]\s*(?<o>[\p{L}][\p{L}\-\s]{0,30}?)\s*(?=:)"))
            {
                var pre = t.Substring(0, m.Index);
                var poslednji = RecPlatioca.Matches(pre).Cast<Match>().LastOrDefault();
                if (poslednji == null || !samoOpseg(m.Groups["o"].Value) || RecPlatioca.IsMatch(m.Groups["o"].Value) || RecPrevoznika.IsMatch(m.Groups["o"].Value)) continue;
                // ista rečenica: između reči za platioca i oznake nema kraja rečenice („… doo. CIM 6: …“)
                if (Regex.IsMatch(t.Substring(poslednji.Index, m.Index - poslednji.Index), @"(?<=\p{L}{2}|\d|\))\.\s+(?=\p{Lu})")) continue;
                // v2.9.1: novi red je nov zapis („Payer on IZS: for KP Pansped doo⏎MÁV: H-KÁRPÁT 3404, RS: KP 3212“ – drugi red su prevoznici)
                if (t.Substring(poslednji.Index, m.Index - poslednji.Index).Contains(NR)) continue;
                sb.Append(t, poz, m.Index - poz).Append("; Payer ");
                poz = m.Groups["o"].Index;
            }
            sb.Append(t, poz, t.Length - poz);
            return sb.ToString();
        }

        /// <summary>Platioci iz teksta r7 (sa opsegom deonica) i nejasni zapisi KP uz oznaku srpske deonice.</summary>
        internal static AnalizaR7 AnalizirajR7(string tekst, PraviloKp kp)
        {
            var a = new AnalizaR7();
            // red koji se završava zarezom/tačkom-zarezom završava zapis („Payer for SZ is Ferest Rail,⏎CIM 6§6: …“)
            // novi red: oznaka NR (kraj naziva platioca), inače kao razmak („… und KP⏎ist EurologSystem“ je jedan zapis)
            var t = Regex.Replace(Regex.Replace(tekst ?? "", @"\s*[,;]\s*\r?\n\s*", "; "), @"\s*\r?\n\s*", " " + NR + " ");
            t = Regex.Replace(t, @"[ \t]{2,}", " ");
            // v3.1 (3.0.6 tačka 3.5, UID 013 „Platitelj u RS za KP 3212: Panšped doo“): hrvatski/bosanski „platitelj“, „platac“, češki/slovački
            // „plátce“, poljski „płatnik“ znače platioca – svode se na „platilac“ pre analize
            t = Regex.Replace(t, @"(?<!\p{L})(?:platitelj\p{L}*|platac|platca|pl[áa]tce|p[łl]atnik\p{L}*|platnik|pla[cč]nik\p{L}*)(?!\p{L})", "platilac", RegexOptions.IgnoreCase);
            // v3.3.4 (F4, UID 1772 „16 Plačnik prevoza na RS je SŽ TP po ponudbi KP št. RC 10/2026“): „platilac (prevoza) na/u RS je X“ = platilac za Srbiju;
            // „po ponudbi/ponudi KP …“ je broj ponude, ne deo naziva platioca
            t = Regex.Replace(t, @"(?i)\s+po\s+ponud\p{L}*\s+", "; ponuda ");
            t = Regex.Replace(t, @"(?<!\p{L})platilac\s+(?:prevoz\p{L}*\s+)?(?:na|u|in|for|za)\s+(?:RS|SRB|Srbiji|Srbija|Serbia|Serbien)\s+(?:je|is|ist|=)\s+", m => "platilac za SRB: ", RegexOptions.IgnoreCase);
            // „u RS / u SRB / in RS“ posle reči za platioca je deonica kroz Srbiju („Platitelj u RS za KP 3212: X“ → „platilac za SRB: X“)
            t = Regex.Replace(t, @"(?<!\p{L})platilac\s+(?:u|in|für|fur|for|za)\s+(RS|SRB|Srbiji|Srbija|Serbia|Serbien)\s+(?:za|for|für|fur)\s+KP\s*-?\s*" + Regex.Escape(kp.Uic) + @"\s*[:\-–]\s*",
                m => "platilac za SRB: ", RegexOptions.IgnoreCase);
            t = IspraviRecPlatioca(t);
            // v3.3.6 (E5a, UID 2070: „Frachtzahler für IŽS strecke ist Budamar South d.o.o. Belgrade, für MAV strecke ist BUDAMAR LOGISTICS, a.s., für ŽSR und ČD
            // strecke ist ČD Cargo“): „, für/for/za X strecke/section/deonicu …“ počinje zapis platioca sledeće deonice – naziv prethodnog se tu završava
            t = Regex.Replace(t, @"\s*[,;]\s*(?=(?:für|fuer|for|za|na|pour|per)\s+(?:die\s+|the\s+|la\s+)?[\p{L}\-]{2,12}(?:\s*(?:,|und|and|i|et|e)\s*[\p{L}\-]{2,12}){0,4}\s+(?:strecke\p{L}*|section\p{L}*|deonic\p{L}*|dionic\p{L}*|szakasz\p{L}*|tron[çc]on\p{L}*|tratt\p{L}*)(?!\p{L}))",
                "; Frachtzahler ", RegexOptions.IgnoreCase);
            // v3.2.1 (odluka 24.11., tačka 11 – UMIAS „Placanje u RS za Prevoznik na HR,SI,IT: INRAIL 3128“): plaćanje za prevoznike na navedenim
            // deonicama (HR, SI, IT) – ta firma plaća te deonice, ne deonicu KP
            t = Regex.Replace(t, @"(?i)(?<!\p{L})(?:platilac|pla[ćc]anje|placanje|payer|payment)\s+(?:u|in)\s+(?:RS|SRB)\s+(?:za|for)\s+\p{L}{3,15}\s+(?:na|on|in)\s+(?<z>(?:[A-Z]{2}\s*,\s*)*[A-Z]{2})\s*:",
                m => "Payer for " + Regex.Replace(m.Groups["z"].Value, @"\s+", "") + ":");
            // v2.8.4 (3): šifra 16 u r7 su po GLV-CIM „Ostale izjave“, ne platilac. Kao izjava o platiocu prihvata se samo oblik
            // 16 + niz prevoznika/deonica koji sadrži KP + „ist / is / = / je“ + naziv firme („7 16 KP, GPR, SŽ-TP is EurologSystem doo
            // Beograd“ – OCR izgubio „Frachtzahler auf“). „16. Ovlašćeno lice: …“ i samo „16“ nisu platilac.
            t = Regex.Replace(t, @"(?<![\d.,/])(?:7\s?[.,]?\s?)?16\s?[.)]?\s+(?!\s*(?:frachtzahler|freight|payer|payeur|platilac|platioc|zahler|zahlung|pla[ćc]|payment|paid)\b)(?=(?<deo>[^:;=" + NR + @"]{1,80}?)\s*(?:(?<!\p{L})(?:ist|is|je)(?!\p{L})|=)\s*(?<naziv>\p{L}[^;" + NR + @"]{2,}))",
                m => kp.PominjeNaziv(m.Groups["deo"].Value) || Regex.IsMatch(kp.OcrIspravka(m.Groups["deo"].Value), @"(?<!\d)" + kp.Uic + @"(?!\d)")
                    ? m.Value.TrimEnd() + " " + UmetnutPlatilac + " " : m.Value, RegexOptions.IgnoreCase);
            bool SamoOpseg0(string s) => Regex.Matches(s, @"\p{L}+").Count > 0 && Regex.Matches(s, @"[\p{L}\d]+").Cast<Match>().All(w =>
                ReciOpsega.Contains(PraviloKp.Normalizuj(w.Value)) || SrpskeOznake.Contains(PraviloKp.Normalizuj(w.Value)) || Regex.IsMatch(w.Value, @"^[A-ZŠĐČĆŽÁÉÖŐÜ]{2,5}$"));
            t = NastavciPlatioca(t, SamoOpseg0);
            var granice = RecPlatioca.Matches(t).Cast<Match>().Select(m => m.Index)
                .Concat(RecPrevoznika.Matches(t).Cast<Match>().Select(m => m.Index))
                .Concat(Regex.Matches(t, ";").Cast<Match>().Select(m => m.Index)).OrderBy(x => x).ToList();
            bool SamoOpseg(string s) => SamoOpseg0(s);
            // v2.8.3 (TCDD): „FREIGHT PAYER FOR BG EXPRESS 5665 AND KP3212 – CINKOTURK LOGISTIK“ – platilac za deonice navedenih
            // prevoznika, među kojima je KP (deonica kroz Srbiju) → naziv posle KP 3212 je platilac za Srbiju
            var tcdd = new List<(int od, int doo)>();
            // („FOR“ OCR često ispusti: „FREIGHT PAYER BG EXPRESS 5665 KP3212-CINKOTURKLOGISTIK“; „KP3212.“ umesto „KP3212 –“)
            foreach (Match m in Regex.Matches(t, @"(?<!\p{L})(?:freight\s*payer|payer)\s+(?:for\s+)?(?<deo>[^;" + NR + @"]*?)(?<!\p{L})KP\s*-?\s*" + Regex.Escape(kp.Uic)
                                                   + @"\s*[-–:.]\s*(?<naziv>[^;" + NR + @"]+)", RegexOptions.IgnoreCase))
            {
                var naziv = Regex.Replace(m.Groups["naziv"].Value, @"\s+", " ").Trim(' ', ',', ';', '.', '-', '–');
                // OCR spaja reči („CINKOTURKLOGISTIK“) – razmak ispred uobičajenog završetka naziva
                naziv = Regex.Replace(naziv, @"(?<=\p{L}{3})(LOGISTIK|LOGISTICS|LOJISTIK|LOGISTIC)(?!\p{L})", " $1");
                if (naziv.Length == 0) continue;
                var deo = Regex.Replace(m.Groups["deo"].Value, @"\s+", " ").Trim();
                deo = Regex.Replace(deo, @"(?<!\p{L})AND$", "", RegexOptions.IgnoreCase).Trim();
                a.Platioci.Add(new PlatilacR7
                {
                    Zapis = "Freight payer for " + (deo.Length > 0 ? deo + " and " : "") + "KP " + kp.Uic + " – " + naziv,
                    Opseg = (deo + " KP " + kp.Uic).Trim(), Naziv = naziv, Srbija = true,
                    Kp = kp.PominjeNaziv(naziv) || Regex.IsMatch(kp.OcrIspravka(naziv), @"(?<!\d)" + kp.Uic + @"(?!\d)"),
                });
                tcdd.Add((m.Index, m.Index + m.Length));
            }
            // v2.9.1 (5.3): „FREIGHT PAYER [FOR BG] EXPRESS IN⏎KP-CINKOTURK LOJISTIK“ – „KP-firma“ posle reči za platioca (bez šifre 3212):
            // firma plaća deonicu KP
            foreach (Match m in Regex.Matches(t, @"(?<!\p{L})(?:freight\s*payer|payer|frachtzahler|platilac)(?!\p{L})(?<deo>[^;]{0,80}?)(?<!\p{L})KP\s*[-–:]\s*(?<naziv>\p{L}[^;" + NR + @"]{2,})", RegexOptions.IgnoreCase))
            {
                if (tcdd.Any(x => m.Index >= x.od && m.Index < x.doo)) continue;
                var naziv = Regex.Replace(m.Groups["naziv"].Value, @"\s+", " ").Trim(' ', ',', ';', '.', '-', '–');
                naziv = Regex.Replace(naziv, @"(?<=\p{L}{3})(LOGISTIK|LOGISTICS|LOJISTIK|LOGISTIC)(?!\p{L})", " $1");
                if (naziv.Length < 3 || kp.JeKp(naziv) && Regex.Replace(kp.OcrIspravka(naziv), @"(?i)\bKP\b|" + kp.Uic + @"|[\s.,()\-]", "").Length <= 3) continue;
                a.Platioci.Add(new PlatilacR7 { Zapis = Regex.Replace(m.Value.Replace(NR, " "), @"\s+", " ").Trim(), Opseg = "KP", Naziv = naziv, Srbija = true, Kp = false });
                tcdd.Add((m.Index, m.Index + m.Length));
            }
            foreach (Match m in RecPlatioca.Matches(t))
            {
                if (tcdd.Any(x => m.Index >= x.od && m.Index < x.doo)) continue;
                var kraj = granice.FirstOrDefault(g => g > m.Index);
                if (kraj <= m.Index) kraj = t.Length;
                var zapis = t.Substring(m.Index, kraj - m.Index).Trim(' ', ';', ',');
                var klauza = t.Substring(m.Index + m.Length, kraj - m.Index - m.Length);
                var predznak = Regex.Match(t.Substring(0, m.Index), @"([A-Z]{2,4})_$").Groups[1].Value;   // „CH_Freightpayer:“
                var raz = Razdvajac.Match(klauza);
                // v2.8.4 (3): „paid by Panšped doo“ – naziv sledi odmah (bez „:“ / „ist“)
                var paidBy = Regex.IsMatch(m.Value, @"^paid", RegexOptions.IgnoreCase);
                if (!raz.Success && !paidBy) continue;
                var opseg = paidBy ? predznak.Trim() : (predznak + " " + klauza.Substring(0, raz.Index)).Trim();
                var ostatak = paidBy ? klauza : klauza.Substring(raz.Index + raz.Length);
                // „Frachtzahler fuer: SRB: VTG …“ – oznaka deonice posle prvog razdvajača
                for (Match x; (x = Regex.Match(ostatak, @"^\s*([^:;,]{1,30}?)\s*(?::|(?<!\p{L})(?:is|ist)(?!\p{L}))\s*", RegexOptions.IgnoreCase)).Success && SamoOpseg(x.Groups[1].Value);)
                {
                    opseg = (opseg + " " + x.Groups[1].Value).Trim();
                    ostatak = ostatak.Substring(x.Length);
                }
                // naziv se završava na kraju rečenice („EurologSystem doo Beograd. CIM 6: … KP/26“ – „KP/26“ nije deo naziva)
                // i na novom redu („Kopax Rail Services doo⏎- Import customs clearance“)
                var redovi = ostatak.Split(NR[0]).Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
                var prviRed = redovi.FirstOrDefault() ?? "";
                // naziv prelomljen u dva reda („VTG Rail⏎Logistics Austria Gmbh“): prvi red bez pravnog oblika firme, drugi počinje
                // rečju bez cifara i nema „:“ – nastavak naziva; inače novi red je novi zapis („doo⏎- Import …“, „doo⏎16. ES-5026“)
                // v2.8.4 (3): naziv je do kraja reda; sledeći red je nastavak samo kada ZAVRŠAVA naziv (pravni oblik na kraju, bez cifara):
                // „Panšped⏎Inrail 3128“ → „Panšped“, „Kopax Rail⏎Services doo“ → „Kopax Rail Services doo“
                for (int ri = 1; ri < redovi.Count && !PravniOblik.IsMatch(prviRed) && !prviRed.Contains(".")
                                 && Regex.IsMatch(redovi[ri], @"^\p{L}[\p{L}&]*(\s|$)") && !Regex.IsMatch(redovi[ri], @"\d") && !redovi[ri].Contains(":") && PravniOblik.IsMatch(redovi[ri]); ri++)
                    prviRed += " " + redovi[ri];
                // v3.2 (provera 24.11., 9.5 – „EurologSystem doo Beograd.CIM6: MIR/26 … KP/26“): kraj rečenice i bez razmaka ispred oznake „CIM6:“ /
                // „§6:“ – inače „KP/26“ iz nastavka čini da naziv platioca izgleda kao KP
                var naziv = Regex.Split(prviRed, @"(?<=\p{L}{2}|\d|\))\.\s+(?=\p{Lu})|(?<=\p{L}{2})\.(?=\p{Lu}{2,}\s?\d*\s?(?:§\s?\d+\s?)?:)|,\s*(?:[A-Z]{2,4})\s+(?:ist|is)\s|\s/\s")[0].Trim(' ', ',', ';', '.', ':', '-', '–');
                // v2.9.1: „for KP Panšped doo“, „KP-CINKOTURK LOJISTIK“, „KP: firma“, „za KP firma“, „für KP firma“ – firma plaća deonicu KP
                // v3.3.5 (C7, INDEKS 054 r7 „Dobova - in care of ENSIGNE doo“ → KP7-INFO „platilac … in care of ENSIGNE doo“): „in care of“, „on behalf of“,
                // „c/o“, „im Auftrag“ – firma koja radi u ime drugog nikad nije platilac
                if (Regex.IsMatch(naziv, @"(?i)^(?:-\s*)?(?:in\s+care\s+of|care\s+of|c\s*/\s*o|on\s+behalf\s+of|im\s+auftrag|u\s+ime|za\s+ra[čc]un)\b")) continue;
                var bezPrefiksa = SkiniPrefiksKp(naziv, kp);
                if (bezPrefiksa != naziv) { opseg = (opseg + " KP").Trim(); naziv = bezPrefiksa; }
                opseg = opseg.Replace(NR, " ").Trim();
                if (naziv.Length > 80) naziv = naziv.Substring(0, 77).TrimEnd() + "…";
                var sep = paidBy ? "" : raz.Value.Trim();
                zapis = Regex.Replace(m.Value + " " + opseg + (sep == ":" ? ": " : " " + sep + " ") + naziv, @"\s+", " ").Replace(" :", ":").Trim();
                var tokeni = PraviloKp.Normalizuj(opseg).Split(' ').Where(x => x.Length > 0).ToList();
                var p = new PlatilacR7
                {
                    Zapis = zapis, Opseg = opseg, Naziv = naziv,
                    Srbija = tokeni.Any(SrpskeOznake.Contains) || kp.PominjeNaziv(opseg),
                    CeoPut = tokeni.All(x => ReciOpsega.Contains(x) || Regex.IsMatch(x, @"^\d+$")),
                    Kp = naziv.Length > 0 && (kp.PominjeNaziv(naziv) || Regex.IsMatch(kp.OcrIspravka(naziv), @"(?<!\d)" + kp.Uic + @"(?!\d)")),
                };
                // „16. IŽS: KP 3212“ (šifra 16 bez reči za platioca, posle oznake deonice KP) – ostaje nejasno (KP7-NEJASNO), nije „KP je platilac“
                if (m.Value == UmetnutPlatilac && p.Kp) continue;
                if (m.Value == UmetnutPlatilac) p.Zapis = Regex.Replace(p.Zapis, "^" + UmetnutPlatilac + @"\s*", "16 ");
                a.Platioci.Add(p);
            }
            // „16. IŽS: KP 3212“ – bez reči platilac/prevoznik
            // v2.8.4 (3): i u zapisu sa rečju za platioca: „Platilac za prugu ZFBH/ZRS je Rail Cargo logistics-BH d.o.o. SRB: KP 3212; HU: …“ –
            // posle „SRB:“ je naveden prevoznik (KP), a ne platilac → nejasno ko plaća deonicu SRB (upozorenje, ne greška)
            foreach (var seg in Regex.Split(tekst ?? "", @"[;\n]").Select(x => x.Trim()).Where(x => x.Length > 0))
            {
                if (RecPrevoznika.IsMatch(seg)) continue;
                foreach (Match m in Regex.Matches(seg, @"(?<!\p{L})(?:SRB|RS|IŽS|IZS|ŽS|ZS|Srbija|Serbia|Serbien)\s*:\s*(?<v>.+?)(?=[,]?\s+(?:[A-Z]{2,4}|[A-ZŠĐČĆŽ][a-zšđčćž]+)\s*:|$)", RegexOptions.IgnoreCase))
                {
                    var v = m.Groups["v"].Value.Trim();
                    // samo KP (naziv ili 3212) bez drugog naziva: „SRB: KP 3212“, a ne „SRB: Panšped (KP 3212 prevoznik)“
                    if (!kp.JeKp(v) || Regex.Replace(kp.OcrIspravka(v), @"(?i)\bKP\b|kombinovani\s+prevoz|" + kp.Uic + @"|[\s.,()\-]", "").Length > 3) continue;
                    if (RecPlatioca.IsMatch(seg) && a.Platioci.Any(p => p.Kp && p.PokrivaSrbiju)) continue;   // „Frachtzahler SRB: KP“ – KP7-NIJE-PLATILAC
                    a.Nejasni.Add(seg);
                    break;
                }
            }
            // v2.9.2 (1): oznaka ponude nije deo naziva platioca („Panšped doo, offer nr 5856“ → „Panšped doo“)
            foreach (var p in a.Platioci)
            {
                // v3.3.5 (nacrt t. 6, UID 1806 „Lokomotiva d.o.o. KP 7492/25“): „KP <broj>/<god>“ iza naziva firme je broj ponude KP, ne KP kao platilac
                var bezPonudeKp = KpPonudaRx.Replace(p.Naziv ?? "", " ").Trim(' ', ',', ';', '-', '–', '.');
                if (bezPonudeKp != (p.Naziv ?? "").Trim() && Regex.IsMatch(bezPonudeKp, @"\p{L}{3}") && !kp.JeKp(bezPonudeKp))
                {
                    p.Naziv = bezPonudeKp;
                    p.Kp = kp.PominjeNaziv(bezPonudeKp) || Regex.IsMatch(kp.OcrIspravka(bezPonudeKp), @"(?<!\d)" + kp.Uic + @"(?!\d)");
                }
                var bez = PonudaRx.Replace(p.Naziv ?? "", " ");
                for (var pre = ""; pre != bez;) { pre = bez; bez = System.Text.RegularExpressions.Regex.Replace(bez, @"(?i)(?<!\p{L})(according|acc|to|po|prema|za)[\s.,;]*$", "").Trim(' ', ',', ';', '-', '–'); }
                bez = bez.Trim(' ', ',', ';', '-', '–');
                if (bez.Length >= 2 && bez != p.Naziv) p.Naziv = bez;
            }
            return a;
        }

        /// <summary>
        /// v2.9.1: prefiks „za deonicu KP“ ispred naziva platioca („for KP Panšped doo“, „za KP firma“, „für KP firma“, „KP-CINKOTURK
        /// LOJISTIK“, „KP: firma“) se skida – firma plaća deonicu KP, KP nije platilac. Bez naziva firme („KP 3212“, „KP UIC 3212, KP“)
        /// tekst ostaje (KP7-NIJE-PLATILAC ostaje).
        /// </summary>
        internal static string SkiniPrefiksKp(string naziv, PraviloKp kp)
        {
            // v3.3.5 (arhiva UID 732, API r7 „16:SRB:UIC 3212 VTG Railtrain“): „UIC 3212 <firma>“ – firma plaća deonicu KP (UIC šifra KP-a je oznaka deonice)
            var mu = Regex.Match(naziv ?? "", @"^\s*UIC\s*" + Regex.Escape(kp?.Uic ?? "3212") + @"\s*[:\-–]?\s+(?<f>\p{L}.+)$", RegexOptions.IgnoreCase);
            if (mu.Success)
            {
                var fu = mu.Groups["f"].Value.Trim(' ', ',', ';', '.', ':', '-', '–');
                if (Regex.IsMatch(fu, @"\p{L}{3,}") && !(kp != null && kp.JeKp(fu) && Regex.Replace(kp.OcrIspravka(fu), @"(?i)\bKP\b|kombinovani\s+prevoz|" + kp.Uic + @"|uic|[\s.,()\-]", "").Length <= 3)) return fu;
            }
            var m = Regex.Match(naziv ?? "", @"^\s*(?:(?<za>for|za|f[üu]e?r|pour|per)\s+)?(?:KP|K\.P\.|Kombinovani\s+prevoz)\s*(?:\(?\s*(?:UIC\s*)?" + Regex.Escape(kp?.Uic ?? "3212") + @"\s*\)?)?(?<sep>\s*[:\-–]\s*|\s+)(?<f>.+)$", RegexOptions.IgnoreCase);
            if (!m.Success) return naziv;
            if (!m.Groups["za"].Success && m.Groups["sep"].Value.Trim().Length == 0) return naziv;   // „KP Panšped“ bez „for/za“ i bez „:“/„-“ ostaje
            var f = m.Groups["f"].Value.Trim(' ', ',', ';', '.', ':', '-', '–');
            // ostatak mora biti firma: reč od bar 3 slova koja nije KP / UIC / šifra
            var reci = Regex.Matches(f, @"\p{L}{3,}").Cast<Match>().Select(x => x.Value).Where(x => !Regex.IsMatch(x, @"^(?i)(uic|kombinovani|prevoz)$")).ToList();
            if (reci.Count == 0 || (kp != null && kp.JeKp(f) && Regex.Replace(kp.OcrIspravka(f), @"(?i)\bKP\b|kombinovani\s+prevoz|" + kp.Uic + @"|uic|[\s.,()\-]", "").Length <= 3)) return naziv;
            return f;
        }

        private static AnalizaR7 R7Analiza(Kontekst k)
        {
            var r = k.C.R7;
            var t = !Prazno(r.Tekst) ? r.Tekst : string.Join("\n", r.Stavke.Select(s => (s.Sifra + " " + s.Tekst).Trim()));
            var a = AnalizirajR7(t, k.P.Kp);
            // v2.8.3: TCDD ponavlja platioca u r15 („… STREIGHT PAYER FOR BG EXPRESS 5665 KP 3212 – CINKOTURK LOGISTIK“) –
            // kada r7 nema platioca za Srbiju, uzima se iz r15
            var r15 = k.C.R15?.Tekst ?? "";
            if (!a.ZaSrbiju.Any() && r15.Length > 0 && RecPlatioca.IsMatch(Regex.Replace(r15, @"(?i)streight\s*payer", "freight payer")))
            {
                var b = AnalizirajR7(Regex.Replace(r15, @"(?i)streight\s*payer", "freight payer"), k.P.Kp);
                a.Platioci.AddRange(b.ZaSrbiju);
            }
            return a;
        }

        /// <summary>v3.3.7 (K-R278): zapis platioca („Frachtzahler …“, „payer …“, „płatnik …“) sa KP (UIC 3212 / KP) u rečima drugih rubrika lista – r7 nije razložena.</summary>
        internal static string ZapisPlatiocaVanR7(Kontekst k)
        {
            var uic = k.P.Kp.Uic ?? "3212";
            foreach (var kv in k.C.ReciRubrika ?? new Dictionary<string, List<Citanje.Rec>>())
            {
                if (kv.Key == "7" || kv.Value == null) continue;
                var t = string.Join(" ", kv.Value.Select(w => w.T));
                if (ZapisPlatioca(t, uic) is string z) return z;
            }
            return null;
        }

        /// <summary>v3.3.7 (K-R278): „Frachtzahler für HU+RS Strecken ist Firma … KP RS 3212“ – oznaka platioca, pa najviše 200 znakova do šifre KP.</summary>
        internal static string ZapisPlatioca(string tekst, string uic = "3212")
        {
            var m = Regex.Match(tekst ?? "", @"(?is)(frachtzahler|zahler|payer|p[łl]atnik|platilac|platitelj|pla[ćc]a)\b.{0,200}?(?<![\d])(" + Regex.Escape(uic) + @"(?!\d)|\bKP\b)");
            return m.Success ? Regex.Replace(m.Value, @"\s+", " ").Trim() : null;
        }

        /// <summary>KP7-PLATILAC (greška): u r7 nije naveden platilac za deonicu kroz Srbiju (ni platilac za ceo put).</summary>
        private static IEnumerable<Pogodak> KP7Platilac(Kontekst k)
        {
            var r = k.C.R7;
            if (r.Popunjena && !k.Citljivo(r, "7")) yield break;
            var a = R7Analiza(k);
            if (a.ZaSrbiju.Any() || a.Nejasni.Count > 0) yield break;
            // v2.9.2 (1): broj ponude KP određuje platioca deonice KP – nađena ponuda (ili baza nedostupna) → nema greške
            var pon = PonudaKonteksta(k);
            if (pon.Stanje == Baza.Ponude.Stanje.Nadjena || pon.Stanje == Baza.Ponude.Stanje.Nedostupna) yield break;
            var ostali = a.Platioci.Where(p => p.Naziv.Length > 0).Select(p => p.Zapis).ToList();
            // v3.0.1 (2.2, UID 62 FORTRACK: „… Logistics Hungaria Kft.; 3212, 8331.“ – OCR je izgubio „SRB: KP UIC 3212, KP Ponuda 8331“): na skenu
            // r7 sa šifrom KP (3212) bez pročitanog zapisa za Srbiju nije dokaz da platilac nije naveden – samo INTERNO, ručna provera
            // v3.3.6 (K4/E1, UID 2117 „Payer lines is Видатаг Logistic“): r7 sa skena pročitana sa < 90 % (a nije potvrđena preko API-ja) – nalaz nije dokazan
            var nesigurna = k.Ocr && r.Popunjena && r.Pouzdanost < 0.90 && !(k.C.ApiRubrike?.Contains("7") ?? false);
            if (nesigurna || (k.Ocr && r.Popunjena && Regex.IsMatch(Tekst(r), @"(?<!\d)" + Regex.Escape(k.P.Kp.Uic ?? "3212") + @"(?!\d)")))
            {
                var i = P("7", "kp7-platilac-nejasno");
                i.Tezina = Tezina.Info; i.SamoInterno = true;
                i.Poruka = (nesigurna
                               ? (k.U.Engleski ? "r7 read with " + Math.Round(r.Pouzdanost * 100) + " % confidence – manual check" : "r7 pročitana sa " + Math.Round(r.Pouzdanost * 100) + " % sigurnosti – ručna provera")
                                 + (ostali.Count > 0 ? (k.U.Engleski ? "; read: „" : "; pročitano: „") + string.Join("“; „", ostali) + "“" : "")
                               : (k.U.Engleski ? "r7 unreadable – manual check: box 7 contains the KP code " : "r7 nečitljiva – ručna provera: u r7 je šifra KP ") + (k.P.Kp.Uic ?? "3212"))
                           + (k.U.Engleski ? ", but the payer for the section through Serbia was not reliably read (KP7-PLATILAC is not reported to the sender)." : ", a platilac za deonicu kroz Srbiju nije pouzdano pročitan (KP7-PLATILAC se ne prijavljuje pošiljaocu).");
                yield return i;
                yield break;
            }
            // v3.3.7 (K-R278, UID 1805 – PKP tekst-PDF: „16 Frachtzahler für HU+RS Strecken ist Firma Rail&Sea … KP RS 3212“ van okvira r7): r7 prazna, a na listu
            // postoji zapis platioca sa KP – agent rubriku nije umeo da razloži; ručna provera (INTERNO), ne GREŠKA
            // (sken 1805: u okviru r7 je samo „e“ – tekst postoji, ali nije razložen; platilac „Rail&Sea“ je završio u r15)
            var reci7 = k.C.ReciRubrika != null && k.C.ReciRubrika.TryGetValue("7", out var rr7) && rr7 != null ? rr7.Where(w => Regex.IsMatch(w.T ?? "", @"[\p{L}\d]")).ToList() : new List<Citanje.Rec>();
            var zapis = !r.Popunjena ? ZapisPlatiocaVanR7(k) : null;
            if (!r.Popunjena && !(k.C.ApiRubrike?.Contains("7") ?? false) && (zapis != null || reci7.Count > 0))
            {
                var i = P("7", "kp7-r7-nerazlozena");
                i.Tezina = Tezina.Info; i.SamoInterno = true;
                i.Poruka = "r7 nije razložena (" + (zapis != null ? "rubrika prazna, a na listu je zapis platioca: „" + zapis + "“" : "u okviru r7 ima teksta („" + string.Join(" ", reci7.Select(w => w.T)) + "“), a nije pročitan")
                           + ") – ručna provera platioca za deonicu kroz Srbiju (KP7-PLATILAC se ne prijavljuje pošiljaocu).";
                yield return i;
                yield break;
            }
            // v3.3.14 (A2, UID 3784 / 3807): na KP listu pre overe (KP prvi prevoznik) nalaz je naš – info (INTERNO), isto kao na skenu istog lista
            if (k.KpPrvi)
            {
                var i = P("7", "kp7-platilac-nejasno");
                i.Tezina = Tezina.Info; i.SamoInterno = true;
                i.Poruka = (k.U.Engleski ? "KP draft before stamping: no payer for the section through Serbia in box 7" : "KP list pre overe: u r7 nije naveden platilac za deonicu kroz Srbiju")
                           + (ostali.Count > 0 ? " („" + string.Join("“; „", ostali) + "“)" : "") + (k.U.Engleski ? " – check before stamping." : " – proveriti pre overe.");
                yield return i;
                yield break;
            }
            yield return P("7", "kp7-platilac").D((!r.Popunjena ? (k.U.Engleski ? "(box is empty)" : "(rubrika je prazna)")
                : ostali.Count > 0 ? (k.U.Engleski ? "No payer is stated for the section through Serbia; entered only: „" : "Nije naveden platilac za deonicu kroz Srbiju; upisano je samo: „") + string.Join("“; „", ostali) + "“."
                : (k.U.Engleski ? "No payer for the section through Serbia is stated in box 7." : "U rubrici 7 nije naveden platilac za deonicu kroz Srbiju.")) + PonudaNijeNadjena(pon, k.U.Engleski));
        }

        /// <summary>KP7-NIJE-PLATILAC (greška): KP je naveden kao platilac za srpsku deonicu ili za ceo put.</summary>
        private static IEnumerable<Pogodak> KP7NijePlatilac(Kontekst k)
        {
            var r = k.C.R7;
            if (!r.Popunjena || !k.Citljivo(r, "7")) yield break;
            var kp = R7Analiza(k).ZaSrbiju.Where(p => p.Kp).ToList();
            if (kp.Count == 0) yield break;
            // v2.9.2 (1): „SRB: KP UIC 3212, KP Ponuda 8957“ – nađena ponuda određuje platioca (nema greške); baza nedostupna – interno
            var pon = PonudaKonteksta(k);
            if (pon.Stanje == Baza.Ponude.Stanje.Nadjena || pon.Stanje == Baza.Ponude.Stanje.Nedostupna) yield break;
            yield return P("7", "kp7-nije-platilac").D((k.U.Engleski ? "Kombinovani prevoz is stated as the payer for the section through Serbia: „" : "Kombinovani prevoz je naveden kao platilac za deonicu kroz Srbiju: „")
                + string.Join("“; „", kp.Select(p => p.Zapis))
                // v3.3.3 (D1, odluka korisnika 1.12.): tekst greške – platilac za deonicu kroz Srbiju ne može biti prevozilac KP; treba navesti platioca i šifru frankature
                + (k.U.Engleski ? "“. The payer for the section through Serbia cannot be the carrier KP (UIC 3212) – please state the payer of the carriage charges for that section (name and franking code)."
                                : "“. Platilac za deonicu kroz Srbiju ne može biti prevozilac KP (UIC 3212) – navedite platioca prevoznine za tu deonicu (naziv i šifru frankature).") + PonudaNijeNadjena(pon, k.U.Engleski));
        }

        /// <summary>KP7-NEJASNO (upozorenje): „16. IŽS: KP 3212“ – nije jasno da li je KP platilac ili prevoznik.</summary>
        private static IEnumerable<Pogodak> KP7Nejasno(Kontekst k)
        {
            var r = k.C.R7;
            if (!r.Popunjena || !k.Citljivo(r, "7")) yield break;
            var a = R7Analiza(k);
            var pon = PonudaKonteksta(k);
            if (pon.Stanje == Baza.Ponude.Stanje.Nadjena || pon.Stanje == Baza.Ponude.Stanje.Nedostupna) yield break;   // v2.9.2 (1)
            // v2.8.4 (3): „nije jasno ko plaća deonicu SRB – proverite“
            if (a.Nejasni.Count > 0 && !a.ZaSrbiju.Any()) yield return P("7", "kp7-nejasno").D((k.U.Engleski
                    ? "It is not clear who pays for the section through Serbia (SRB) – after „SRB:“ KP is stated (a carrier), not the payer: „"
                    : "Nije jasno ko plaća deonicu kroz Srbiju (SRB) – posle „SRB:“ je naveden KP (prevoznik), a ne platilac: „")
                + string.Join("“; „", a.Nejasni) + (k.U.Engleski ? "“. Please check." : "“. Proverite.") + PonudaNijeNadjena(pon, k.U.Engleski));
        }

        /// <summary>KP7-INFO (informacija): platilac za deonicu kroz Srbiju (nije KP).</summary>
        private static IEnumerable<Pogodak> KP7Info(Kontekst k)
        {
            var r = k.C.R7;
            var pon = PonudaKonteksta(k);
            var za0 = r.Popunjena && r.Status != StatusRubrike.Necitljivo ? R7Analiza(k).ZaSrbiju.ToList() : new List<PlatilacR7>();
            // v2.9.2 (1): broj ponude – samo interno (pošiljaocu ništa)
            if (pon.Stanje == Baza.Ponude.Stanje.Nedostupna)
            {
                var pg = P("7", "ponuda-baza");
                pg.Tezina = Tezina.Upozorenje; pg.SamoInterno = true;
                pg.Poruka = "Ponuda " + pon.Broj + " nije proverena – baza nedostupna (platilac za deonicu SRB nije proveren; ponavlja se u sledećem prolazu).";
                yield return pg;
            }
            else if (pon.Stanje == Baza.Ponude.Stanje.Nadjena)
            {
                var x = za0.Where(p => !p.Kp).Select(p => p.Naziv).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n));
                var pg = P("7", "ponuda");
                pg.SamoInterno = true;
                if (x != null && !IstiPartner(x, pon.Naziv))
                {
                    pg.Tezina = Tezina.Upozorenje;
                    pg.Poruka = "r7 navodi " + x + ", ponuda " + pon.Broj + " glasi na " + pon.Naziv + " (šifra " + pon.PartnerId + ") – za platioca deonice SRB upisuje se r7; proveriti (v3.3.6 J7).";
                }
                else pg.Poruka = "Platilac za deonicu SRB preko ponude " + pon.Broj + ": " + pon.Naziv + " (šifra " + pon.PartnerId + ").";
                yield return pg;
                yield break;
            }
            if (!r.Popunjena || !k.Citljivo(r, "7")) yield break;
            var za = za0;
            if (za.Count == 0 || za.Any(p => p.Kp)) yield break;
            var p0 = za.FirstOrDefault(p => p.Srbija) ?? za[0];
            // v3.3.10 (C4, #98, J2 7.12.): pošiljaocu se o platiocu SRB ne javlja ni kao informacija (GREŠKA samo kada je KP platilac) – samo INTERNO
            var info = P("7", "kp7-info").S("payer", p0.Naziv);
            info.SamoInterno = true;
            yield return info;
        }

        // ------------------------------------------------------------------ v2.9.2 (1): platilac deonice KP preko broja ponude

        /// <summary>Broj ponude KP pročitan iz r7, r13 ili r14 i rezultat provere u bazi (dbo.Ponudba).</summary>
        internal sealed class PonudaLista
        {
            /// <summary>Oznaka kako je upisana („8957“, „42-0003-26“); null = nema broja ponude.</summary>
            public string Oznaka;
            /// <summary>Ceo broj (1–6 cifara) – samo on se traži u tabeli ponuda.</summary>
            public int? Broj;
            public string Rubrika = "";
            public string Zapis = "";
            public Baza.Ponude.Stanje? Stanje;
            public int? PartnerId;
            public string Naziv = "";
        }

        /// <summary>„Ponuda 8957“, „Ponuda8957“, „Ponuda br. 8957“, „ponuda: 8957“, „KP Ponuda 8957“, „po ponudi 8926“, „prema ponudi …“, „Offer 8957“,
        /// „offer nr 5856“, „according offer nr …“, „acc. to offer no. …“, „Angebot (Nr.) 8957“, „Ajánlat 8957“.</summary>
        /// <summary>v3.3.5 (nacrt t. 6): „KP 7492/25“ – oznaka KP sa brojem ponude (broj/godina), bez UIC šifre 3212.</summary>
        internal static readonly Regex KpPonudaRx = new Regex(@"(?<!\p{L})KP\s*(?:br\.?|no\.?|nr\.?)?\s*(?!3212(?!\s*/))(\d{2,6})\s*/\s*(\d{2,4})(?![\d/])", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>v3.3.5 (nacrt t. 6): broj ponude iz „&lt;firma&gt; KP 7492/25“ ili „SRB: KP 7492/25“ → „7492/25“; null kada ga nema.</summary>
        internal static string KpPonudaIzaFirme(string t)
        {
            var m = KpPonudaRx.Match(t ?? "");
            return m.Success ? m.Groups[1].Value + "/" + m.Groups[2].Value : null;
        }

        internal static readonly Regex PonudaRx = new Regex(
            @"(?<![\p{L}])(?:ponud\p{L}*|offer|angebot\p{L}*|aj[aá]nlat\p{L}*)(?:\s+KP)?(?:\s*\(?\s*(?:br|no|nr|num|number|nummer|n°|#)\s*\.?\s*\)?)?\s*[:.#]?\s*(?<b>\d[\d\-/]*(?<=\d)(?:[A-Za-z]{1,3}(?![\p{L}]))?)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>v3.1 (3.0.6 tačka 3.6): „KP_9343“, „KP-9343“, „KP/9343“ – broj ponude uz oznaku KP sa donjom crtom, crticom ili kosom crtom.</summary>
        internal static readonly Regex PonudaKpRx = new Regex(@"(?<![\p{L}\d])KP\s?[_\-/]\s?(?<b>\d{3,6})(?!\d)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex OznakaSrbije = new Regex(@"(?<![\p{L}])(?:SRB|RS|KP|Srbij\p{L}*|Serbi\p{L}*)(?![\p{L}])|(?<!\d)3212(?!\d)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>Broj ponude iz teksta: kada ih ima više – najbliži oznaci SRB / KP / 3212.</summary>
        /// <summary>v3.3.6 (K9, UID 2205 „13.3 3212 KP - 2178 HŽC“): naziv/oznaka prevoznika – broj uz njega je UIC kod prevoznika, nikad broj ponude.</summary>
        internal static readonly Regex PrevoznikPosleRx = new Regex(
            @"^\s*[,;:/]?\s*(?:H[ŽZ]\s?C|H[ŽZ]\s?Cargo|H[ŽZ]PP|H[ŽZ]I|S[ŽZ](?:\s?Cargo)?|SBB|CFI|CFR|INR|InRail|Inrail|[ČC]D(?:\s?Cargo)?|M[AÁ]V|GySEV|[ŽZ]SSK|[ŽZ]SR|RCA|RCH|LTE|[ÖO]BB|DB|PKP|BD[ŽZ]|TCDD|TTK|[ŽZ]FBH|[ŽZ]RS|[ŽZ]CG|ZPCG|IŽS|IZS|[ŽZ]S|GPR|Grampet\p{L}*|Ferest\p{L}*|Rail\p{L}*|Cargo)(?![\p{L}])",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>v3.3.6 (K9): „KP-&lt;broj&gt;“ iz spiska prevoznika („3212 KP - 2178 HŽC“) nije broj ponude: ispred KP stoji UIC kod (4 cifre)
        /// ili iza broja sledi naziv drugog prevoznika.</summary>
        internal static bool KpCrticaJeSpisakPrevoznika(string tekst, Match m)
        {
            var pre = tekst.Substring(Math.Max(0, m.Index - 8), Math.Min(8, m.Index));
            if (Regex.IsMatch(pre, @"(?<!\d)\d{4}\s*[,;:/-]?\s*$")) return true;
            var posle = tekst.Substring(m.Index + m.Length, Math.Min(25, tekst.Length - m.Index - m.Length));
            return PrevoznikPosleRx.IsMatch(posle);
        }

        internal static (string oznaka, int? broj, string zapis) BrojPonude(string tekst) => BrojPonude(tekst, true);

        /// <param name="kpCrtica">v3.3.6 (K9): „KP-9343“ / „KP_9343“ se prihvata (r7); u r13 (13.3 – spisak prevoznika sa UIC kodovima) ne.</param>
        internal static (string oznaka, int? broj, string zapis) BrojPonude(string tekst, bool kpCrtica)
        {
            if (string.IsNullOrWhiteSpace(tekst)) return (null, null, "");
            var pogodci = PonudaRx.Matches(tekst).Cast<Match>().ToList();
            // v3.1 (3.0.6 tačka 3.6, UID 049 „Payer for Serbian stretch is Lokomotiva d.o.o. KP_9343“): „KP_9343“ / „KP-9343“ je broj ponude KP
            // (nikad UIC 3212 ni godina „KP 2026“)
            if (pogodci.Count == 0 && kpCrtica)
                pogodci = PonudaKpRx.Matches(tekst).Cast<Match>().Where(m => !Regex.IsMatch(m.Groups["b"].Value, @"^(3212|199\d|20[0-3]\d)$") && !KpCrticaJeSpisakPrevoznika(tekst, m)).ToList();
            if (pogodci.Count == 0) return (null, null, "");
            var oznake = OznakaSrbije.Matches(tekst).Cast<Match>().Select(m => m.Index).ToList();
            var m0 = pogodci.OrderBy(m => oznake.Count == 0 ? 0 : oznake.Min(o => Math.Abs(o - m.Index))).First();
            var o0 = m0.Groups["b"].Value.TrimEnd('-', '/');
            int? broj = Regex.IsMatch(o0, @"^\d{1,6}$") && int.TryParse(o0, out var b) && b > 0 ? b : (int?)null;
            return (o0, broj, Regex.Replace(m0.Value, @"\s+", " ").Trim());
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<CimList, PonudaLista> ponudeListova = new System.Runtime.CompilerServices.ConditionalWeakTable<CimList, PonudaLista>();

        /// <summary>Broj ponude lista (r7, pa r13, pa r14) i platilac iz baze – jednom po listu.</summary>
        internal static PonudaLista PonudaKonteksta(Kontekst k) => k.C == null ? new PonudaLista() : PonudaLista0(k.C);

        /// <summary>Broj ponude lista i platilac iz baze (keš po listu – provera i upis koriste isti rezultat).</summary>
        internal static PonudaLista PonudaLista0(CimList c) => ponudeListova.GetValue(c, x => PonudaZaList(x));

        internal static PonudaLista PonudaZaList(CimList c)
        {
            var p = new PonudaLista();
            var izvori = new[] { ("r7", c.R7 == null ? "" : Tekst(c.R7)), ("r13", c.R13 == null ? "" : Tekst(c.R13)), ("r14", c.R14?.Tekst ?? "") };
            foreach (var (rub, t) in izvori)
            {
                var (o, b, z) = BrojPonude(t, rub != "r13");
                if (o == null) continue;
                p.Oznaka = o; p.Broj = b; p.Rubrika = rub; p.Zapis = z;
                break;
            }
            if (p.Broj.HasValue)
            {
                var r = Baza.Ponude.Nadji(p.Broj.Value);
                p.Stanje = r.Stanje; p.PartnerId = r.PartnerId; p.Naziv = r.Naziv ?? "";
            }
            return p;
        }

        private static string PonudaNijeNadjena(PonudaLista p, bool en) => p.Stanje == Baza.Ponude.Stanje.NijeNadjena
            ? (en ? " Offer " + p.Broj + " was not found in the KP system." : " Ponuda " + p.Broj + " nije pronađena u sistemu KP.") : "";

        /// <summary>Isti partner po nazivu (bez pravne forme): „VTG Rail Logistics Austria GmbH“ = „VTG RAIL LOGISTICS AUSTRIA GMBH“.</summary>
        internal static bool IstiPartner(string a, string b)
        {
            var x = Baza.Slicnost.Osnovno(a ?? ""); var y = Baza.Slicnost.Osnovno(b ?? "");
            if (x.Length == 0 || y.Length == 0) return false;
            if (x == y || x.Contains(y) || y.Contains(x)) return true;
            var rx = x.Split(' ').Where(w => w.Length >= 3).ToList(); var ry = y.Split(' ').Where(w => w.Length >= 3).ToList();
            return rx.Count > 0 && ry.Count > 0 && rx.Intersect(ry).Count() >= Math.Min(rx.Count, ry.Count) * 0.6;
        }

        /// <summary>
        /// KP57 (v2.9.2, odluka korisnika 17.11.): KP u r57 u bilo kom obliku („3212“, „3212 KP“, „KP 3212“, „RS: 3212 KP“, „SRB: KP UIC
        /// 3212“, „3212 Kombinovani Prevoz“, „Kombinovani prevoz d.o.o.“). Naziv i UIC – ispravno; samo naziv – upozorenje „dopisati UIC
        /// 3212“; samo UIC – upozorenje „dopisati naziv“; ni naziv ni UIC – greška. Ako je KP ugovorni prevoznik u r58a, uslov je
        /// ispunjen. Važi za svaki CIM/CUV.
        /// </summary>
        /// <summary>
        /// v3.0.2 (3, samoprovera): rubrika (od r7, r13, r57, r58a, r62) u kojoj je KP naveden (uz OCR toleranciju), osim zadate; null ako nigde.
        /// </summary>
        internal static string KpUSusednoj(Kontekst k, string osim)
        {
            var c = k.C;
            var izvori = new (string rub, string tekst)[]
            {
                ("57", string.Join("\n", new[] { c.R57.Tekst ?? "" }.Concat(c.R57.Prevoznici.Select(x => (x.Sifra + " " + x.Naziv).Trim())))),
                ("58a", (c.R58a.Tekst ?? "") + "\n" + c.R58a.Sifra + " " + c.R58a.Naziv),
                ("13", Tekst(c.R13)), ("7", Tekst(c.R7)),
            };
            foreach (var (rub, tekst) in izvori)
                if (rub != osim && k.P.Kp.NavedenTolerantno(tekst)) return rub;
            if (osim != "62" && k.P.Kp.JeKpSifra(c.R62.Preduzece) && !c.R62.NepouzdanaZaOdluke) return "62";
            return null;
        }

        /// <summary>v3.0.2 (2.4): KP je prvi prevoznik (polazna stanica u Srbiji – r16) ili izdavalac lista (3212 u r62) – mesto mu je u r58a, ne u r57.</summary>
        internal static bool KpPrviIliIzdavalac(Kontekst k)
        {
            var c = k.C;
            if (k.P.Kp.JeKpSifra(c.R62.Preduzece) && !c.R62.NepouzdanaZaOdluke) return true;
            var zemlja16 = Cifre(c.R16.Zemlja);
            if (zemlja16 == "72" || Cifre(c.R16.SifraStanice).StartsWith("72") || Cifre(c.R62.Zemlja) == "72") return true;
            return SrpskaStanica.IsMatch(" " + PraviloKp.Normalizuj((c.R16.Mesto ?? "") + " " + (c.R16.Tekst ?? "")) + " ");
        }

        private static IEnumerable<Pogodak> KP57(Kontekst k)
        {
            var r = k.C.R57;
            if (r.Popunjena && !k.Citljivo(r, "57")) yield break;
            // v3.0.2 (2.4): KP kao prvi prevoznik ili izdavalac je ugovorni prevoznik (r58a) – nema KP57; nedostatak u r58a pokriva R58A/KP2
            if (KpPrviIliIzdavalac(k)) yield break;
            var (naziv, uic) = KpUR57(r, k.P.Kp);
            // v3.0.2 (3): „Kombinovi Prevoz“, „Kombinovani 212“ – naziv KP uz OCR/pravopisnu toleranciju
            if (!naziv && Regex.IsMatch(PraviloKp.Normalizuj(r.Tekst ?? ""), @"(?<![a-z])kombinov")) naziv = true;
            // v3.0.2 (3): „212 KP“, „Kombinovani 212“ – UIC šifra uz OCR toleranciju (jedna cifra) u redu sa KP
            if (naziv && !uic && k.P.Kp.UicUzKpTolerantno(r.Tekst ?? "")) uic = true;
            if (naziv && uic) yield break;
            // v3.0.2 (3): OCR tolerancija („Kombinovani 212“)
            if (!naziv && !uic && k.P.Kp.NavedenTolerantno(string.Join("\n", new[] { r.Tekst ?? "" }.Concat(r.Prevoznici.Select(x => (x.Sifra + " " + x.Naziv).Trim()))))) yield break;
            var en = k.U.Engleski;
            // v3.0 (odluka korisnika 18.11., mail 782): na skenu OCR pročita samo deo šifre uz KP („212 KP“), a r13 navodi 3212 – nije
            // upozorenje pošiljaocu („dopisati UIC 3212“), nego INTERNO „proveriti ručno“
            if (naziv && !uic && k.Ocr && r.Popunjena && DeoSifreUzKp(r.Tekst, k.P.Kp.Uic)
                && k.C.R13 != null && Regex.IsMatch(k.P.Kp.OcrIspravka(Tekst(k.C.R13)), @"(?<!\d)" + Regex.Escape(k.P.Kp.Uic) + @"(?!\d)"))
            {
                var pg = P("57", "kp57-sken");
                pg.Tezina = Tezina.Info; pg.SamoInterno = true;
                pg.Poruka = "r57: šifra KP delimično pročitana na skenu (pročitano: „" + Regex.Replace(r.Tekst ?? "", @"\s*\n\s*", " / ") + "“; u r13 je UIC " + k.P.Kp.Uic + ") – proveriti ručno.";
                yield return pg;
                yield break;
            }
            if (naziv || uic)
            {
                var pg = P("57", naziv ? "kp57-uic" : "kp57-naziv");
                pg.Tezina = Tezina.Upozorenje;
                pg.Poruka = naziv
                    ? (en ? "Box 57: Kombinovani prevoz is listed without the UIC code – please add UIC 3212." : "Rubrika 57: Kombinovani prevoz je naveden bez UIC šifre – dopisati UIC 3212.")
                    : (en ? "Box 57: only the code 3212 is listed for KP – please add the name (Kombinovani prevoz)." : "Rubrika 57: za KP je navedena samo šifra 3212 – dopisati naziv (Kombinovani prevoz).");
                yield return pg;
                yield break;
            }
            if (k.P.Kp.JeKpSifra(k.C.R58a.Sifra) || k.P.Kp.PominjeNaziv(k.C.R58a.Tekst)) yield break;
            // v2.9.2 (2): sken – srpska deonica u r57 sa ostatkom šifre KP („32   Ostružnica – Subotica br.“: OCR ne čita „3212 KP“) ili
            // KP sa 3212 u r13 – nije greška pošiljaocu, nego interna napomena za ručnu proveru
            var srb = SrpskaDeonicaR57(r);
            var deoSifre = srb != null && (r.Tekst ?? "").Split('\n').Any(red => red.Contains(srb.Split(new[] { "   " }, StringSplitOptions.None).Last().Trim()) && Regex.IsMatch(red, @"^\s*(32|321|212|3212?|3Z1Z)\b"));
            var r13Kp = k.C.R13 != null && k.P.Kp.PominjeNaziv(Tekst(k.C.R13)) && Regex.IsMatch(k.P.Kp.OcrIspravka(Tekst(k.C.R13)), @"(?<!\d)" + k.P.Kp.Uic + @"(?!\d)");
            if (k.Ocr && r.Popunjena && (deoSifre || (srb != null && r13Kp)))
            {
                var pg = P("57", "kp57-sken");
                pg.Tezina = Tezina.Info; pg.SamoInterno = true;
                pg.Poruka = "r57: KP nije pouzdano pročitan na skenu (pročitano: „" + Regex.Replace(r.Tekst ?? "", @"\s*\n\s*", " / ") + "“" + (srb != null ? "; srpska deonica „" + srb + "“" : "")
                            + (r13Kp ? "; KP sa UIC 3212 naveden u r13" : "") + ") – proveriti ručno.";
                yield return pg;
                yield break;
            }
            // v3.0.2 (3, samoprovera): KP naveden u r13 ili r7 (uz OCR toleranciju), a nije u r57 – upozorenje „navesti KP i u r57“, ne greška
            // v3.3.5 (B8): KP mora biti i u r57 – KP samo u r13/r7 je GREŠKA (radna verzija bez pečata – upozorenje)
            if (KpUSusednoj(k, "57") is string gde && gde != "58a" && gde != "62")
            {
                var pu = P("57", "kp57-drugde").D(en ? "KP is stated in box " + gde + ", but not among the carriers in box 57." : "KP je naveden u rubrici " + gde + ", a nije među prevoznicima u rubrici 57.");
                foreach (var x in PoOveri(k, pu, true)) yield return x;
                yield break;
            }
            // v3.8.1 (R-L662, UID „ID 1661“): r7 ili r13 nije pouzdano pročitana sa skena, pa se ne zna da li je KP naveden tamo – ista težina kao „KP u drugoj rubrici“
            if (r.Popunjena && (NesigurnaNaSkenu(k, k.C.R13, "13") || NesigurnaNaSkenu(k, k.C.R7, "7")))
            {
                foreach (var x in PoOveri(k, P("57", "kp57-drugde").D(en ? "KP is not listed among the carriers in box 57." : "U rubrici 57 KP nije naveden među prevoznicima."), true)) yield return x;
                yield break;
            }
            yield return P("57", "kp57").D(r.Popunjena ? (en ? "KP is not listed among the carriers in box 57." : "U rubrici 57 KP nije naveden među prevoznicima.") : (en ? "(box is empty)" : "(rubrika je prazna)"));
        }

        /// <summary>v3.8.1 (R-L662): rubrika skena ima tekst, ali nije pouzdano pročitana (nečitljiva ili OCR &lt; 0,80 bez API-ja).</summary>
        internal static bool NesigurnaNaSkenu(Kontekst k, Rubrika r, string id) =>
            k.Ocr && r != null && !k.C.ApiRubrike.Contains(id) && (r.Status == StatusRubrike.Necitljivo || r.Popunjena && r.Pouzdanost < 0.80);

        /// <summary>v3.0: uz „KP“ u r57 stoji deo UIC šifre (2–3 cifre koje su deo „3212“: „212 KP“, „KP 321“) – OCR nije pročitao celu šifru.</summary>
        internal static bool DeoSifreUzKp(string tekst, string uic)
        {
            foreach (Match m in Regex.Matches(tekst ?? "", @"(?<![\d])(\d{2,3})[\s,.;:]*KP\b|\bKP[\s,.;:]*(\d{2,3})(?!\d)"))
            {
                var c = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
                if (c.Length >= 2 && (uic ?? "").Contains(c)) return true;
            }
            return false;
        }

        /// <summary>v2.9.2 (2): da li r57 sadrži naziv KP (KP, Kombinovani prevoz…) i UIC šifru 3212 – bilo gde u rubrici, bilo kojim redom.</summary>
        /// <summary>
        /// v3.3.14 (A2, UID 3784 – nacrt CIM 26G750 Subotica → S. Ilario, r7/r57 „Transport in SRB: 3212 Kombinovani prevoz“): list pre overe
        /// (r62 bez preduzeća i broja) čije je mesto preuzimanja (r16) u Srbiji, a KP je naveden kao prevoznik (r57 ili r7). KP je tada prvi prevoznik
        /// i ispostavlja list (r62) pri preuzimanju – KP tovarni list, i pre overe.
        /// </summary>
        internal static bool KpPrviPrevoznik(CimList c, PraviloKp kp)
        {
            if (c == null || kp == null || c.R16 == null) return false;
            if (c.R62 != null && (!Prazno(c.R62.Preduzece) || !Prazno(c.R62.Broj))) return false;
            if (!PreuzimanjeUSrbiji(c.R16)) return false;
            var (n57, u57) = c.R57 != null ? KpUR57(c.R57, kp) : (false, false);
            if (n57 || u57) return true;
            var r7 = kp.OcrIspravka(c.R7?.Tekst ?? "");
            return Regex.IsMatch(r7, @"(?<![\d.,/\-])" + Regex.Escape(kp.Uic) + @"(?![\d.,/\-])") || kp.PominjeNaziv(r7);
        }

        /// <summary>
        /// v3.3.14 (A2): mesto preuzimanja (r16) je sigurno u Srbiji – zemlja 72 / RS / SRB / Srbija, šifra stanice 72xxxx, ili (bez zemlje i
        /// šifre) unutrašnja srpska stanica. Granične stanice suseda (Kelebia, Tovarnik, Erdut, Dimitrovgrad, Stamora, Tabanovce, Zvornik,
        /// Bijelo Polje) i opšta lista SrbijaUTekstu nisu dovoljne – tada KP nije prvi prevoznik.
        /// </summary>
        internal static bool PreuzimanjeUSrbiji(Preuzimanje r16)
        {
            if (r16 == null) return false;
            var zemlja = N(r16.Zemlja ?? "").Trim();
            var sifra = Regex.Replace(r16.SifraStanice ?? "", @"\D", "");
            if (zemlja.Length > 0)
                return Regex.IsMatch(zemlja, @"^(72|rs|srb|srbija|serbia|serbien|srbsko|szerbia)$");
            if (sifra.Length >= 5) return sifra.StartsWith("72");
            var mesto = " " + N(string.Join(" ", r16.Mesto, r16.Tekst)) + " ";
            if (Regex.IsMatch(mesto, @" (kelebi\w*|tovarnik|erdut|dimitrovgrad|stamora\w*|tabanovc\w*|zvornik|bijelo polje|vrbnica|dobova|curtici|jimbolia|vidin|kulata|gyekenyes|hegyeshalom) ")) return false;
            return Regex.IsMatch(mesto, @" (srbij\w*|serbi\w*|subotica|sid|vrsac|presevo|bogojevo|horgos|beograd|novi sad|nis|pancevo|ruma|sombor|smederevo|prahovo|vreoci|zrenjanin|kraljevo|cacak|valjevo|sabac|lazarevac|ostruznica|kikinda|senta|kragujevac|jagodina|pozarevac|bor|zajecar|uzice|kosjeric|lapovo|krusevac|leskovac|vranje|batajnica|futog|surcin|zmajevo|majdanpek|rimski sancevi|elemir) ");
        }

        internal static (bool naziv, bool uic) KpUR57(PrevozniciRubrika r, PraviloKp kp)
        {
            var tekst = kp.OcrIspravka(string.Join(Environment.NewLine, new[] { r.Tekst ?? "" }.Concat(r.Prevoznici.Select(x => (x.Sifra + " " + x.Naziv).Trim()))));
            var uic = r.Prevoznici.Any(x => kp.JeKpSifra(x.Sifra)) || Regex.IsMatch(tekst, @"(?<![\d.,/\-])" + Regex.Escape(kp.Uic) + @"(?![\d.,/\-])");
            var bezSifre = Regex.Replace(tekst, @"(?<!\d)" + Regex.Escape(kp.Uic) + @"(?!\d)", " ");
            var naziv = kp.PominjeNaziv(bezSifre);
            return (naziv, uic);
        }

        /// <summary>
        /// v2.9.2 (2): deonica KP u r57 – red sa srpskom stanicom („Subotica br. – Bor Teretna“); KP vozi samo unutar Srbije. null =
        /// u r57 nema srpske deonice.
        /// </summary>
        internal static string SrpskaDeonicaR57(PrevozniciRubrika r)
        {
            foreach (var red in r.Prevoznici.Select(x => x.Deonica).Concat((r.Tekst ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)))
                if (!string.IsNullOrWhiteSpace(red) && SrpskaStanica.IsMatch(PraviloKp.Normalizuj(red))) return red.Trim();
            return null;
        }

        /// <summary>Srpske stanice i granični prelazi koji se javljaju u deonicama (normalizovano, bez dijakritika).</summary>
        internal static readonly Regex SrpskaStanica = new Regex(@"(?<![a-z])(subotica|sid|dimitrovgrad|presevo|vrsac|kikinda|bogojevo|bor|prahovo|zajecar|nis|beograd|ruma|sabac|novi sad|pancevo|zmajevo|ostruznica|batajnica|vreoci|lazarevac|futog|smederevo|pozarevac|kraljevo|cacak|uzice|priboj|lapovo|jagodina|cuprija|paracin|vrbas|sombor|senta|zrenjanin|indjija|stara pazova|sremska mitrovica|mladenovac|valjevo|loznica|majdanpek|negotin|vrsac|prokuplje|leskovac|vranje|kragujevac|resnik|rakovica|topcider|zemun|krnjaca|surcin|pancevo varos|bukovacki salasi|novi beograd|srb|rs)(?![a-z])", RegexOptions.Compiled);

        private static IEnumerable<Pogodak> KP2(Kontekst k)
        {
            if (!k.P.Kp.JeKpSifra(k.C.R62.Preduzece)) yield break;
            var r = k.C.R58a;
            if (r.Popunjena && !k.Citljivo(r, "58a")) yield break; // nečitljivo → samo upozorenje CITLJIVOST
            // v2.7: dovoljno je 3212 ili bilo koji oblik naziva KP; adresa i potpis se ne traže
            if (!r.Popunjena || !(k.P.Kp.JeKpSifra(r.Sifra) || k.P.Kp.JeKp(r.Tekst) || k.P.Kp.JeKp(r.Naziv)))
            {
                var pg = P("58a", "r58a");
                if (r.Popunjena && PecatNecitljiv(k, r))
                {
                    pg.Tezina = Tezina.Upozorenje;
                    pg.Dodatak += k.U.Engleski ? " (OCR reading of the stamp is unreliable – check manually.)" : " (OCR čitanje pečata nije pouzdano – proveriti ručno.)";
                }
                yield return pg;
            }
        }

        /// <summary>Skenirani pečat r58a koji OCR ne čita (nema ni jedne reči od 4+ slova): nesigurno čitanje – upozorenje, ne greška.</summary>
        private static bool PecatNecitljiv(Kontekst k, Rubrika r) => k.Ocr && (Regex.Matches(r.Tekst ?? "", @"\p{L}{4,}").Count == 0
            // v2.9.2 (2): pečat preko r58 („UIC CODE KP 3212“, VOZ 16.11.2026) koji OCR čita kao „janjc, 7 p, / signa“ – nema šifre (4 cifre)
            // ni naziva prevoznika: čitanje nije pouzdano
            || (!Regex.IsMatch(r.Tekst ?? "", @"(?<!\d)\d{4}(?!\d)") && !Regex.IsMatch(r.Tekst ?? "", @"(?i)cargo|rail|prevoz|transport|bahn|vasut|vasút|zeleznic|železnic|uic|code")));

        /// <summary>
        /// KP3 (greška, v2.7): KP mora biti naveden u r13 kao prevoznik – bilo koji oblik (KP, K prevoz, Kombinovani prevoz, КП,
        /// UIC 3212, samo 3212), u bilo kom delu r13 (i sa dodatnog lista); deonica i broj tačke nisu potrebni.
        /// </summary>
        private static IEnumerable<Pogodak> KP3(Kontekst k)
        {
            var r = k.C.R13;
            if (r.Popunjena && !k.Citljivo(r, "13")) yield break;
            // v3.0.2 (3): KP naveden i uz OCR toleranciju („Kombinovani 212“)
            if (k.P.Kp.NavedenTolerantno(Tekst(r))) yield break;
            // v3.0.2 (odluka korisnika 19.11., 1.2) + samoprovera: KP naveden u r57, r58a ili r7, a nije u r13 – upozorenje, ne greška
            // v3.3.5 (B8, odluka korisnika 2.12.): KP mora biti naveden u r7, r13 i r57 – KP samo u drugoj rubrici više nije dovoljan (GREŠKA);
            // radna verzija bez pečata – upozorenje (pravilo pečata kao R16, J6)
            if (KpUSusednoj(k, "13") is string gde)
            {
                var pg = P("13", "kp-r13-drugde").D(k.U.Engleski ? "KP is stated in box " + gde + ", but not in box 13." : "KP je naveden u rubrici " + gde + ", a nije u rubrici 13.");
                pg.Poruka = k.U.Engleski ? "Box 13: please state KP in box 13 as well (point 3)." : "Rubrika 13: navesti KP i u rubrici 13 (tačka 3).";
                foreach (var x in PoOveri(k, pg, true)) yield return x;
                yield break;
            }
            foreach (var x in PoOveri(k, P("13", "kp-r13").D(r.Popunjena ? (k.U.Engleski ? "KP is not stated in box 13." : "U rubrici 13 KP nije naveden.") : (k.U.Engleski ? "(box is empty)" : "(rubrika je prazna)")), true))
                yield return x;
        }

        /// <summary>
        /// v3.3.5 (B8, odluka korisnika 2.12. – menja odluku 2.7 „r7 bez KP nije KP7“): KP mora biti naveden u r7 u bilo kom obliku (KP, Kombinovani prevoz,
        /// UIC 3212, „SRB: KP 3212“, „KP 7492/25“ iza naziva firme…), ali nikad kao platilac kroz Srbiju (to je KP7-NIJE-PLATILAC). Prazna r7 pokriva
        /// KP7-PLATILAC. Radna verzija bez pečata – upozorenje; sken bez API čitanja r7 – samo INTERNO (GREŠKA samo uz sigurno čitanje).
        /// </summary>
        private static IEnumerable<Pogodak> KP7(Kontekst k)
        {
            var r = k.C.R7;
            if (!r.Popunjena || !k.Citljivo(r, "7")) yield break;
            var t = Tekst(r);
            if (k.P.Kp.NavedenTolerantno(t) || k.P.Kp.PominjeNaziv(t) || Regex.IsMatch(k.P.Kp.OcrIspravka(t), @"(?<!\d)" + Regex.Escape(k.P.Kp.Uic ?? "3212") + @"(?!\d)")
                || Regex.IsMatch(t, @"(?<!\p{L})(?:KP|КП)(?!\p{L})")) yield break;
            if (k.Ocr && !k.C.ApiRubrike.Contains("7"))
            {
                var i = P("7", "kp7-r7-sken");
                i.Tezina = Tezina.Info; i.SamoInterno = true;
                i.Poruka = k.U.Engleski ? "r7: KP not found in the text read from the scan (not confirmed by API) – check manually." : "r7: KP nije nađen u tekstu pročitanom sa skena (API ga nije potvrdio) – proveriti ručno.";
                yield return i;
                yield break;
            }
            foreach (var x in PoOveri(k, P("7", "kp7-r7").D((k.U.Engleski ? "Entered: „" : "Upisano: „") + Regex.Replace(t, @"\s+", " ").Trim() + "“."), true))
                yield return x;
        }

        private static IEnumerable<Pogodak> KP5(Kontekst k)
        {
            var nazivi = new List<string>();
            foreach (var x in k.C.R57.Prevoznici.Where(x => k.P.Kp.JeKpSifra(x.Sifra) && !Prazno(x.Naziv) && !k.P.Kp.JeKpNaziv(x.Naziv))) nazivi.Add(x.Naziv);
            if (k.P.Kp.JeKpSifra(k.C.R58a.Sifra) && !Prazno(k.C.R58a.Naziv) && !k.P.Kp.JeKpNaziv(k.C.R58a.Naziv)) nazivi.Add(k.C.R58a.Naziv);
            foreach (var s in k.C.R13.Stavke.Concat(k.C.R7.Stavke).Where(s => !k.P.Kp.JeKpNaziv(s.Tekst)))
                foreach (Match m in Regex.Matches(s.Tekst ?? "", @"(?<!\d)" + k.P.Kp.Uic + @"(?!\d)\s*[-–:,]?\s*([A-Za-zÀ-žА-я][^,;\n\d]{2,40})"))
                    if (!k.P.Kp.JeKpNaziv(m.Groups[1].Value)) nazivi.Add(m.Groups[1].Value.Trim());
            foreach (var p in k.Spiskovi.SelectMany(s => s.s.Prevoznici))
                if (Regex.IsMatch(p, @"(?<!\d)" + k.P.Kp.Uic + @"(?!\d)") && !k.P.Kp.JeKpNaziv(p) && Regex.IsMatch(p, @"[A-Za-z]{3}"))
                    nazivi.Add(Regex.Replace(p, @"(?<!\d)" + k.P.Kp.Uic + @"(?!\d)", "").Trim(' ', '-', ',', ':'));
            // "SRB:", "HR:", "SI:", "FS:", "IŽS:", "ŽS:", "RS:" su oznake zemlje/mreže, ne naziv prevoznika
            string BezOznake(string n) => Regex.Replace(n ?? "", @"^\s*(?:SRB|RS|HR|SI|SLO|FS|IT|IŽS|IZS|ŽS|ZS|SŽ|HU|BG|RO|MK|BIH|BA|AT|DE|ME|CH)\s*:?\s*", "").Trim(' ', ',', ';', ':', '-');
            // naziv ima bar dva slova: „KP(3212)“ ostavlja samo „)“ iza šifre – to nije drugi naziv
            // v3.3.5 (C9, INDEKS 089 Bunge: „Transport in SRB“ i „Kombinovi Prevoz“ – dve stavke KP5 za isto): oznaka deonice („Transport in SRB:“,
            // „Carriage in RS“, „Prevoz u SRB“) nije naziv; OCR varijanta naziva KP („Kombinovi Prevoz“) je KP; jedan nalaz po rubrici
            var drugi = nazivi.Select(BezOznake).Select(x => Regex.Replace(x, @"(?i)^\s*(?:transport|carriage|traction|prevoz|prijevoz|section|deonica|dionica|strecke|beförderung)\s+(?:in|u|na|on|for|za|auf|im)\s+(?:SRB|RS|Serbia|Srbij\p{L}*|Serbien)\s*:?\s*", "").Trim(' ', ',', ';', ':', '-'))
                .Where(x => Regex.IsMatch(x, @"\p{L}{2}") && !k.P.Kp.JeKpNaziv(x) && !k.P.Kp.PominjeNaziv(x) && !OznakaDeonice(x) && !Regex.IsMatch(PraviloKp.Normalizuj(x), @"(?<![a-z])kombin\p{L}*\s+prevo"))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (drugi.Count > 0) yield return P("57", "kp5-" + N(drugi[0])).S("name", string.Join("“, „", drugi));
        }

        /// <summary>v3.3.5 (C9): tekst je samo oznaka deonice/zemlje („Transport in SRB“, „SRB“, „in RS“), a ne naziv firme.</summary>
        internal static bool OznakaDeonice(string x) =>
            Regex.IsMatch(x ?? "", @"(?i)^\s*(?:(?:transport|carriage|traction|prevoz|prijevoz|section|deonica|dionica|strecke)\s*)?(?:(?:in|u|na|on|for|za|auf|im)\s+)?(?:SRB|RS|Serbia|Srbij\p{L}*|Serbien)\s*:?\s*$");


        private static IEnumerable<Pogodak> KP6(Kontekst k)
        {
            if (k.Spiskovi.Count > 0 && !k.Spiskovi.Any(s => s.s.KpNaveden || s.s.Prevoznici.Any(k.P.Kp.JeKp))) yield return P("–", "kp6");
        }

        // =========================================================================================== recommendations

        private static IEnumerable<Pogodak> Rec1(Kontekst k) { if (!k.C.R8.Popunjena) yield return P("8", "rec1"); }

        private static IEnumerable<Pogodak> Rec3(Kontekst k)
        {
            var tekstovi = new List<string> { Tekst(k.C.R13), k.C.R57.Tekst, k.C.R58a.Tekst }.Concat(k.C.R57.Prevoznici.Select(x => x.Sifra + " " + x.Naziv));
            var kp = tekstovi.Where(k.P.Kp.JeKp).ToList();
            if (kp.Count > 0 && kp.Any(t => !(N(t).Contains("kombinovani prevoz") && t.Contains(k.P.Kp.Uic)))) yield return P("–", "rec3");
        }

        private static IEnumerable<Pogodak> Rec4(Kontekst k)
        {
            var kp = k.C.R57.Prevoznici.Where(x => k.P.Kp.JeKpSifra(x.Sifra) || k.P.Kp.JeKp(x.Naziv)).ToList();
            if (kp.Any(x => !Regex.IsMatch(x.Deonica ?? "", @"\d{4,}") || Prazno(x.StatusPrevoznika))) yield return P("57", "rec4");
        }

        private static IEnumerable<Pogodak> Rec6(Kontekst k)
        {
            if (k.Spiskovi.Count > 0 && k.Spiskovi.All(s => s.dok.Izvor != "excel")) yield return P("–", "rec6");
        }

        private static IEnumerable<Pogodak> Rec7(Kontekst k) { if (k.C.KvalitetSkena == "los") yield return P("–", "rec7"); }

        private static IEnumerable<Pogodak> Rec8(Kontekst k)
        {
            if ((Prazno(k.C.R1.Telefon) && Prazno(k.C.R1.Email)) || (Prazno(k.C.R4.Telefon) && Prazno(k.C.R4.Email))) yield return P("1", "rec8");
        }
    }
}
