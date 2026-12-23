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
            foreach (var c in NtFakture.Citaci) if (c.Prepoznaje(k)) { citac = c; return NtVrsta.Faktura; }
            if (k.Contains("speditionsauftrag") || k.Contains("packingslip") || k.Contains("lieferschein")) return NtVrsta.Otpremnica;
            var gore = NtTekst.Kljuc(string.Join(" ", s.Linije.Take(15).Select(l => l.Tekst)));
            if (NtFakture.Opsta.Prepoznaje(gore) && !k.Contains("cmr")) { citac = NtFakture.Opsta; return NtVrsta.Faktura; }
            return null;
        }

        private static bool PrvaStrana(string k) => Regex.IsMatch(k, @"page:?1of\d|seite:?1(/|von)\d|strana:?1(/|od)\d|1/\d+$");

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
            var id = Regex.Match(naslov ?? "", @"(?:Zahtev za NT|Zadu[žz]enje)\s+ID\s*(\d{3,6})", RegexOptions.IgnoreCase);
            if (id.Success) d.IDNajave = int.Parse(id.Groups[1].Value);
            return d;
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
