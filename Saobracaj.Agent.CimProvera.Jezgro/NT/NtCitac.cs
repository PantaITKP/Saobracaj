using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Common.NT;

namespace Saobracaj.Agent.CimProvera.NT
{
    /// <summary>
    /// NT1: čitanje dokumenata za kontrolu NT-a. Vrsta se određuje po sadržaju strane (ne po imenu fajla); jedan PDF može imati više
    /// dokumenata (OBO: CMR, EX, faktura, otpremnica). Ništa ne menja postojeće čitanje agenta (VerzijaCitaca ostaje ista).
    /// </summary>
    internal static class NtCitac
    {
        internal static void Nacin(NtDokument d, List<NtStrana> strane)
        {
            if (strane.Any(s => s.Ocr))
            {
                d.Nacin = "OCR";
                d.Pouzdanost = strane.Where(s => s.Ocr).Average(s => s.Pouzdanost);
                d.Napomena += (d.Napomena.Length > 0 ? "; " : "") + "pročitano OCR-om (str. " + string.Join(", ", strane.Where(s => s.Ocr).Select(s => s.Broj)) + ")";
            }
        }

        public static string Hash(byte[] b) { using (var sha = SHA256.Create()) return string.Concat(sha.ComputeHash(b).Select(x => x.ToString("x2"))); }

        /// <summary>Vrsta strane po sadržaju; za fakturu i čitač izgleda.</summary>
        internal static string VrstaStrane(NtStrana s, out IFakturaCitac citac)
        {
            citac = null;
            var k = s.Kljuc;
            if (k.Length < 20) return null;
            if (k.Contains("dod.sif") || k.Contains("ukup.br.naim") || k.Contains("spisaknaimenovanja") || k.Contains("nosilactranzitnogpostupka") || k.Contains("tranzitniprate")) return NtVrsta.NT;
            if ((k.Contains("specifikacija") && k.Contains("procenjeni")) || Regex.IsMatch(k, @"specifikacijauzprocenjeni")) return NtVrsta.TCD;
            if (k.Contains("ladeliste") && (k.Contains("ladelistennummer") || k.Contains("lieferung/mrn") || k.Contains("sendung"))) return NtVrsta.Ladeliste;
            // tranzitni prateći dokument polazne zemlje (poljski TAD „TRANZYTOWY DOKUMENT TOWARZYSZĄCY“, UID 1691; engleski / nemački) nije EX – ima iste šifre [18 04] [18 01]
            // šifra [13 07] (nosilac tranzitnog postupka) postoji samo na tranzitnim ispravama (NL T1 UID 3313, PL TAD UID 1691), nikad na EX
            if (k.Contains("tranzytowydokument") || k.Contains("transitaccompanyingdocument") || k.Contains("versandbegleitdokument")
                || k.Contains("holderofthetransitprocedure") || k.Contains("transitlistofitems") || k.Contains("[1307]") || k.Contains("(1307)")) return NtVrsta.T1;
            var kod = k.Replace('(', '[').Replace('{', '[');
            var kodova = new[] { "[1804]", "[1607]", "[1603]", "[1208]", "[1809]", "[1103]", "[1701]", "[1702]", "[1101]", "[1805]", "[1801]" }.Count(x => kod.Contains(x));
            if (kodova >= 3 || k.Contains("ausfuhrbegleitdokument") || k.Contains("tnemukodtielgebrhufsua") || k.Contains("exportaccompanyingdocument") || k.Contains("listederpositionen")) return NtVrsta.EX;
            if (k.Contains("cmr") && (k.Contains("frachtbrief") || k.Contains("consignmentnote") || k.Contains("lettredevoiture") || k.Contains("medunarodnitovarni"))) return NtVrsta.CMR;
            // v3.8.2 (BN3, tačka 26): „Packing list no.: 81076918“ (Novelis) je otpremnica – nikad nastavak ni strana fakture
            if (Regex.IsMatch(k, @"packinglistno")) return NtVrsta.Otpremnica;
            foreach (var c in NtFakture.Citaci) if (c.Prepoznaje(k)) { citac = c; return NtVrsta.Faktura; }
            if (k.Contains("speditionsauftrag") || k.Contains("packingslip") || k.Contains("lieferschein")) return NtVrsta.Otpremnica;
            var gore = NtTekst.Kljuc(string.Join(" ", s.Linije.Take(15).Select(l => l.Tekst)));
            if (NtFakture.Opsta.Prepoznaje(gore) && !k.Contains("cmr")) { citac = NtFakture.Opsta; return NtVrsta.Faktura; }
            return null;
        }

        private static bool PrvaStrana(string k) => Regex.IsMatch(k, @"page:?1of\d|seite:?1(/|von)\d|strana:?1(/|od)\d|1/\d+$");

        private static readonly Regex StranaRx = new Regex(@"(?i)\b(?:page|seite|strana|pagina|blatt|bladzijde)\s*:?\s*(\d{1,3})\s*(?:/|of|von|od|di|van)\s*(\d{1,3})\b", RegexOptions.Compiled);
        private static readonly Regex BrojStraneRx = new Regex(@"(?i)\b(?:invoice|rechnung|faktura|factuur|fattura)\s+(?:no\.?\s*)?(\d{6,12})\b", RegexOptions.Compiled);
        private static readonly Regex BilsteinRx = new Regex(@"(?m)\b(\d{6,12})\s*/\s*\d{2}\.\d{2}\.\d{4}\s+(\d{1,3})\s*/\s*(\d{1,3})\s*$", RegexOptions.Compiled);

        /// <summary>v3.8.2 (BN4, tačke 13 i 21): broj fakture i oznaka strane („Page 2 / 3“, „Seite: 1 / 26“, Bilstein „12677031 / 27.11.2026 2/26“); 0 = nema.</summary>
        internal static void OznakaStrane(string tekst, out string broj, out int n, out int od)
        {
            broj = null; n = od = 0;
            var b = BilsteinRx.Match(tekst ?? "");
            if (b.Success) { broj = b.Groups[1].Value; n = int.Parse(b.Groups[2].Value); od = int.Parse(b.Groups[3].Value); return; }
            var s = StranaRx.Match(tekst ?? "");
            if (s.Success) { n = int.Parse(s.Groups[1].Value); od = int.Parse(s.Groups[2].Value); }
            var f = BrojStraneRx.Match(tekst ?? "");
            if (f.Success) broj = f.Groups[1].Value;
        }

        /// <summary>Strana <paramref name="b"/> je sledeća strana iste fakture kao <paramref name="a"/>: „n / m“ pa „n+1 / m“ i brojevi fakture koji nisu različiti.</summary>
        internal static bool SledecaStranaFakture(string a, string b)
        {
            OznakaStrane(a, out var ba, out var na, out var ma); OznakaStrane(b, out var bb, out var nb, out var mb);
            return na > 0 && nb == na + 1 && ma == mb && nb <= mb && (ba == null || bb == null || ba == bb);
        }

        /// <summary>Svi dokumenti iz jednog PDF-a.</summary>
        public static List<NtDokument> CitajPdf(string ime, byte[] pdf, Ocr ocr, Action<string> log = null)
        {
            var rez = new List<NtDokument>();
            List<NtStrana> strane;
            try { strane = NtPdf.Strane(pdf, ocr); }
            catch (Exception ex) { log?.Invoke("NT: " + ime + " nije pročitan: " + ex.Message); return rez; }
            var hash = Hash(pdf);
            string vrsta = null; IFakturaCitac citac = null; string mrn = null; string tcd = null;
            var tekuce = new List<NtStrana>();
            Action zatvori = () =>
            {
                if (vrsta == null || tekuce.Count == 0) return;
                NtDokument d = null;
                try
                {
                    if (vrsta == NtVrsta.EX) d = CitacEx.Citaj(tekuce);
                    else if (vrsta == NtVrsta.NT) d = CitacNt.Citaj(tekuce);
                    else if (vrsta == NtVrsta.TCD) d = CitacTcd.Citaj(tekuce);
                    else if (vrsta == NtVrsta.Ladeliste) d = CitacLadeliste.Citaj(tekuce);
                    else if (vrsta == NtVrsta.CMR || vrsta == NtVrsta.Otpremnica) d = CitacPrateci.Citaj(tekuce, vrsta);
                    else if (vrsta == NtVrsta.T1)
                    {
                        // samo evidencija (MRN tranzita polazne zemlje); ne poredi se
                        d = new NtDokument { Vrsta = NtVrsta.T1, Izgled = "OPSTA", StranaOd = tekuce[0].Broj, StranaDo = tekuce[tekuce.Count - 1].Broj };
                        Nacin(d, tekuce);
                        var mt = NtTekst.MrnSlobodno.Match(string.Join("\n", tekuce.Select(x => x.Tekst)).ToUpperInvariant());
                        if (mt.Success) d.MRN = mt.Groups[1].Value;
                    }
                    else if (vrsta == NtVrsta.Faktura) d = (citac ?? NtFakture.Opsta).Citaj(tekuce);
                }
                catch (Exception ex) { log?.Invoke("NT: " + ime + " str. " + tekuce[0].Broj + " (" + vrsta + ") nije pročitan: " + ex.Message); }
                if (d != null)
                {
                    d.ImeFajla = ime; d.HashFajla = hash;
                    foreach (var s in tekuce.Where(x => !string.IsNullOrEmpty(x.Napomena) && !x.Ocr)) d.Napomena += (d.Napomena.Length > 0 ? "; " : "") + "str. " + s.Broj + ": " + s.Napomena;
                    rez.Add(d);
                }
                tekuce = new List<NtStrana>();
            };
            foreach (var s in strane)
            {
                IFakturaCitac c;
                // nastavak fakture istog izgleda (strana 2/3 Siemens-a, poslednja strana sa ukupnim) – pre razvrstavanja, osim prve strane nove fakture
                if (vrsta == NtVrsta.Faktura && citac != null && citac != NtFakture.Opsta && citac.Nastavak(s.Kljuc) && !PrvaStrana(s.Kljuc)) { tekuce.Add(s); continue; }
                var v = VrstaStrane(s, out c);
                // v3.8.2 (BN4): strane iste fakture se spajaju po broju i oznaci strane; prva strana bez stavki (Bilstein 1/26) prelazi u čitač strana sa stavkama
                if (vrsta == NtVrsta.Faktura && (v == NtVrsta.Faktura || v == null) && tekuce.Count > 0 && SledecaStranaFakture(tekuce[tekuce.Count - 1].Tekst, s.Tekst))
                {
                    if (c != null && c != NtFakture.Opsta && (citac == null || citac == NtFakture.Opsta)) citac = c;
                    tekuce.Add(s); continue;
                }
                if (Environment.GetEnvironmentVariable("CIMPROVERA_NT_DBG") == "1")
                    log?.Invoke("DBG " + ime + " str. " + s.Broj + " → " + (v ?? "-") + " | " + (s.Kljuc.Length > 400 ? s.Kljuc.Substring(0, 400) : s.Kljuc));
                if (v == null)
                {
                    // strana bez prepoznatog sadržaja: nastavak tekućeg dokumenta (npr. poslednja strana fakture), inače se preskače
                    if (vrsta != null) tekuce.Add(s);
                    continue;
                }
                // strana stavki tranzitne isprave (šifre [18 04] / [18 01] bez [13 07]) je nastavak T1, ne nov EX (PL TAD UID 1691 str. 2)
                if (vrsta == NtVrsta.T1 && v == NtVrsta.EX && !s.Kljuc.Contains("ausfuhrbegleitdokument") && !s.Kljuc.Contains("exportaccompanyingdocument")) v = NtVrsta.T1;
                bool nov = v != vrsta;
                if (!nov && v == NtVrsta.EX)
                {
                    var m = NtTekst.MrnSlobodno.Match(s.Tekst.ToUpperInvariant());
                    if (m.Success && mrn != null && m.Groups[1].Value != mrn) nov = true;
                }
                if (!nov && v == NtVrsta.NT && (s.Kljuc.Contains("dod.sif") || s.Kljuc.Contains("vrstadeklaracije"))) nov = true;
                if (!nov && v == NtVrsta.TCD) { var m = Regex.Match(s.Tekst, @"TCD\s?\d{8}"); if (m.Success && tcd != null && m.Value != tcd) nov = true; }
                if (!nov && v == NtVrsta.Faktura && (c != citac || (c != null && !c.Nastavak(s.Kljuc)) || PrvaStrana(s.Kljuc))) nov = true;
                if (nov)
                {
                    zatvori();
                    vrsta = v; citac = c; tekuce.Add(s);
                    mrn = v == NtVrsta.EX ? NtTekst.MrnSlobodno.Match(s.Tekst.ToUpperInvariant()) is Match mm && mm.Success ? mm.Groups[1].Value : null : null;
                    tcd = v == NtVrsta.TCD ? Regex.Match(s.Tekst, @"TCD\s?\d{8}").Value : null;
                }
                else tekuce.Add(s);
            }
            zatvori();
            return rez;
        }

        /// <summary>
        /// v3.8.4 (C6, UID 5222 „Zahtev za NT ID 1865 HROM7656 - LKWA9076562“ prosleđuje „0246/612/0197/001 - HROM7656 - LKWA9076562 - IMPORT“): pozicija iz citiranog
        /// naslova, samo kada ceo tekst navodi jednu jedinu poziciju i kada je u istom redu jedinica ovog maila.
        /// </summary>
        internal static string PozicijaIzCitata(string jedinica, string tekst)
        {
            if (string.IsNullOrEmpty(jedinica)) return null;
            var p = NtPosiljke.Pozicije(tekst);
            if (p.Count != 1) return null;
            return Regex.Matches(tekst ?? "", @"(?im)^[ \t>*]*(?:Subject|Betreff|Predmet|Naslov)\*?\s*:[^\r\n]*(?:\r?\n[ \t]*[^\r\n:]+$)?").Cast<Match>()
                .Any(m => m.Value.Contains(p.First()) && NtTekst.Jedinica(m.Value) == jedinica) ? p.First() : null;
        }

        /// <summary>Podaci iz naslova i teksta maila (B5): pozicija, tablica, jedinica, oznaka voza, odredišna ispostava, ID najave.</summary>
        public static NtDokument CitajMail(string naslov, string tekst, string posiljalac, DateTime? primljeno)
        {
            var d = new NtDokument { Vrsta = NtVrsta.Mail, Izgled = "MAIL", NaslovMaila = naslov, Primljeno = primljeno, Posiljalac = posiljalac };
            var sve = (naslov ?? "") + "\n" + (tekst ?? "");
            var gore = sve.ToUpperInvariant();
            // jedinica i pozicija samo iz naslova ili teksta pre citata, i samo kada je tamo jedna (UID 2378 „RE: Folder HER-SAD 89“: jedinica iz citirane
            // prepiske je vezala fakturu drugog vozila za pošiljku ABEU5805048)
            var vrh = NtPosiljke.PreCitata(tekst);
            d.Pozicija = NtPolja.Regex1(naslov ?? "", @"\b(\d{4}/\d{3}/\d{4}/\d{3})\b") ?? (NtPosiljke.Pozicije(vrh).Count == 1 ? NtPolja.Regex1(vrh, @"\b(\d{4}/\d{3}/\d{4}/\d{3})\b") : null);
            d.Jedinica = NtTekst.Jedinica(naslov ?? "") ?? (NtPosiljke.Jedinice(vrh).Count <= 1 ? NtTekst.Jedinica(vrh) : null);
            d.Pozicija = d.Pozicija ?? PozicijaIzCitata(d.Jedinica, tekst);
            // tablica: deo naslova koji nije pozicija ni jedinica („HROM3892“, „QAKJ652“)
            foreach (Match m in Regex.Matches((naslov ?? "").ToUpperInvariant(), @"\b([A-Z]{2,5}\s?\d{2,5}[A-Z]{0,3})\b"))
            {
                var x = m.Groups[1].Value.Replace(" ", "");
                if (d.Jedinica != null && (d.Jedinica.StartsWith(x) || x.StartsWith(d.Jedinica.Substring(0, 4)))) continue;
                if (Regex.IsMatch(x, @"^(ID|NT|RE|FW|FWD|AW|WG|TCD|SAD|HER)\d")) continue;
                d.Tablica = x; break;
            }
            // oznaka voza: ispravka („Correction HER-SAD 92“) ima prednost
            var ispr = Regex.Match(gore, @"CORRECT\w*\W{0,20}((?:HER-SAD|SAD-HER)\s?\d{1,3})\b");
            var voz = ispr.Success ? ispr : Regex.Match(gore, @"\b((?:HER-SAD|SAD-HER)\s?\d{1,3})\b");
            if (voz.Success) d.OznakaVoza = Regex.Replace(voz.Groups[1].Value, @"(HER-SAD|SAD-HER)\s?", "$1 ");
            var isp = Regex.Match(gore, @"\bNT\s+(?:FOR|ZA|TO)\s+(?:CUSTOMS\s+)?(RS\s?\d{6})\b");
            if (isp.Success) { d.OdredisnaIspostava = isp.Groups[1].Value.Replace(" ", ""); d.Ispostave[d.OdredisnaIspostava] = ""; }
            foreach (Match m in Regex.Matches(gore, @"(?:EU EXIT|SERBIAN ENTRY|ENTRY)\W{0,5}([A-Z]{2})\s?(\d{6})\b"))
                d.Ispostave[m.Groups[1].Value + m.Groups[2].Value] = "";
            d.Napomena = ZamenaFaktura(NtPosiljke.PreCitata(tekst)) ?? "";
            // v3.8.3 (B16): poništena isprava ili otkačena kola – jedinica iz nove rečenice, a bez nje iz ranijih rečenica iste niti
            var sv = StatusVozila(tekst);
            if (sv.stanje != null)
            {
                if (d.Jedinica == null) d.Jedinica = sv.jedinica;
                d.Napomena = NtPoredjenje.OznakaStatusa + sv.stanje + " – " + sv.recenica + "¦" + d.Napomena;
            }
            var id = Regex.Match(naslov ?? "", @"(?:Zahtev za NT|Zadu[žz]enje)\s+ID\s*(\d{3,6})", RegexOptions.IgnoreCase);
            if (id.Success) d.IDNajave = int.Parse(id.Groups[1].Value);
            return d;
        }

        private static readonly Regex RecPonisteno = new Regex(@"\bcancell?ed\b|\binvalidated\b|\bponi[sš]ten\w*|\bstornira\w*", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RecIsprava = new Regex(@"\b(document\w*|ex|export\w*|declaration|nt|deklaracij\w*|dokument\w*|isprav\w*)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RecOtkaceno = new Regex(@"\buncoupled\b|\bshunt(ed)?\s+out\b|\b(removed|removal\s+of\s+the\s+(wagon|trailer|vehicle))\b.{0,40}\btrain\b|\bwithout\s+the\s+(wagon|trailer|vehicle)\b|\botka[cč]en\w*|\bisklju[cč]en\w*\s+iz\s+voza", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        // uslov, pitanje, predlog ili negacija nije činjenica („if the vehicle should be removed from the queue“)
        private static readonly Regex RecUslov = new Regex(@"\?|\b(if|should|would|whether|could|please|not|nije|nisu|ako|da\s+li|treba|molimo?)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>
        /// v3.8.3 (B16, N103 – nit „Folder HER-SAD 96“, UID 5235–5257): PONISTENO („export documentation … cancelled status“) ili OTKACENO („uncoupled“, „shunt out“,
        /// „removed from the train“) iz novog dela maila. Jedinica: jedina u novom delu, inače jedina u ranijim rečenicama niti istog značenja; bez nje null. Čista funkcija.
        /// </summary>
        internal static (string stanje, string recenica, string jedinica) StatusVozila(string tekst)
        {
            var nov = NtPosiljke.PreCitata(tekst);
            string Stanje(string r) => RecOtkaceno.IsMatch(r) && !RecUslov.IsMatch(r) ? "OTKACENO" : RecPonisteno.IsMatch(r) && RecIsprava.IsMatch(r) && !RecUslov.IsMatch(r) ? "PONISTENO" : null;
            List<string> Recenice(string t) => Regex.Split((t ?? "").Replace("\r", ""), @"(?<=[.!?…])\s+|\n").Select(x => x.Trim()).Where(x => x.Length > 5 && x.Length < 400).ToList();
            var moje = Recenice(nov).Select(r => (s: Stanje(r), r)).Where(x => x.s != null).ToList();
            if (moje.Count == 0) return (null, null, null);
            var glavna = moje.FirstOrDefault(x => x.s == "OTKACENO"); if (glavna.s == null) glavna = moje[0];
            var j = NtPosiljke.Jedinice(nov);
            if (j.Count == 0)
                foreach (var r in Recenice(tekst)) if (Stanje(r.TrimStart('>', ' ')) != null) j.UnionWith(NtPosiljke.Jedinice(r));
            return (glavna.s, Regex.Replace(glavna.r, @"\s+", " ").Replace("¦", " "), j.Count == 1 ? j.First() : null);
        }

        /// <summary>
        /// v3.8.2 (BN5, tačka 19): mail koji zamenjuje fakturu – „These should be the right invoices“, „ispravne dokumente“, „koristiti fakturu … (SI26SI0221) a onu …
        /// (SI26B01511) skloniti“. Vraća oznaku za Napomenu dokumenta MAIL („zamena faktura“ + izričito povučeni brojevi) ili null. Samo nov deo teksta.
        /// </summary>
        internal static string ZamenaFaktura(string nov)
        {
            var t = Regex.Replace(nov ?? "", @"\s+", " ");
            var povucene = Regex.Matches(t, @"\b(?=[A-Z0-9/\-]*\d)([A-Z0-9][A-Z0-9/\-]{5,20})\b\s*\)?\s*(?:treba\s+)?(?:skloniti|ne\s+koristiti|zanemariti|povu[cć]i)\b").Cast<Match>().Select(m => m.Groups[1].Value).Distinct().ToList();
            var opsta = Regex.IsMatch(t, @"(?i)\b(right|correct|corrected|revised|updated)\s+(invoices?|documents?)\b|\b(ispravn|ta[cč]n|prav)\w{1,3}\s+(faktur|dokument)\w*|\brichtigen?\s+rechnung|\breplace\w*\s+(the\s+)?invoice");
            if (povucene.Count == 0 && !opsta) return null;
            return NtPoredjenje.OznakaZamene + (povucene.Count > 0 ? ": " + string.Join(", ", povucene) : "");
        }

        /// <summary>Mail je za kontrolu NT-a: LKW Walter, „Zahtev za NT“, NT/TAD u prilogu, „IMPORT“ pozicija.</summary>
        public static bool MailZaNt(string naslov, string posiljalac, IEnumerable<string> imenaPriloga)
        {
            if ((posiljalac ?? "").IndexOf("lkw-walter", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            var n = naslov ?? "";
            if (Regex.IsMatch(n, @"Zahtev za NT|Zadu[žz]enje\s+ID|Izrada NT|\b\d{4}/\d{3}/\d{4}/\d{3}\b|\bNT\s*-\s*HROM|issue NT", RegexOptions.IgnoreCase)) return true;
            return (imenaPriloga ?? Enumerable.Empty<string>()).Any(i => Regex.IsMatch(i ?? "", @"^(TAD_|TCDProc|NT\s*-)", RegexOptions.IgnoreCase));
        }
    }
}
