using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Common.NT;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace Saobracaj.Agent.CimProvera.NT
{
    /// <summary>NT1: strana PDF-a za čitanje NT dokumenata – reči sa položajem (PdfPig), linije po položaju, OCR kada strana nema teksta.</summary>
    internal sealed class NtStrana
    {
        public int Broj;
        public List<Rec> Reci = new List<Rec>();
        public List<Linija> Linije = new List<Linija>();
        public bool Ocr;
        public double Pouzdanost = 0.98;
        public string Napomena = "";
        private string tekst, kljuc;
        /// <summary>Tekst po linijama (reči jedne linije razdvojene razmakom; široki razmak = 3 razmaka).</summary>
        public string Tekst => tekst ?? (tekst = string.Join("\n", Linije.Select(l => l.Tekst)));
        /// <summary>Tekst bez razmaka, bez kvačica, mala slova – za prepoznavanje (i PDF-ovi sa „slepljenim“ rečima: „InvoiceNo.“).</summary>
        public string Kljuc => kljuc ?? (kljuc = NtTekst.Kljuc(Tekst));
        public string[] Redovi => Linije.Select(l => l.Tekst).ToArray();
    }

    /// <summary>NT1: čitanje strana PDF-a. Svoj OCR keš (NT ima svoju oznaku verzije i svoj keš – PROMPT_NT1 E.3a).</summary>
    internal static class NtPdf
    {
        /// <summary>Oznaka verzije čitača NT (keš NT-a; VerzijaCitaca agenta se zbog NT-a ne menja).</summary>
        public const string VerzijaCitacaNt = "NT1.0";

        private sealed class ProcitanaStrana { public List<Rec> Reci; public bool Brzo; public string Napomena; }

        /// <summary>v3.8.3 (B5, UID 5135 – NT kontrola 5 min 51 s): strane skena koje je glavni tok već pročitao OCR-om, po hešu PDF-a, do kraja maila.</summary>
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Dictionary<int, ProcitanaStrana>> procitane =
            new System.Collections.Concurrent.ConcurrentDictionary<string, Dictionary<int, ProcitanaStrana>>(StringComparer.Ordinal);

        /// <summary>v3.8.3 (B5): glavni tok predaje pročitane strane PDF priloga (samo reči).</summary>
        internal static void Zapamti(byte[] pdf, IEnumerable<Strana> strane)
        {
            var d = strane.Where(s => s.Izvor == IzvorTeksta.Ocr && s.Reci.Count >= 8 && !s.KopijaIzTeksta)
                .GroupBy(s => s.Broj).ToDictionary(g => g.Key, g => new ProcitanaStrana { Reci = g.First().Reci, Brzo = (g.First().Napomena ?? "").Contains("bez punog OCR-a"), Napomena = g.First().Napomena });
            if (d.Count > 0) procitane[Prilozi.Prilog.Sha256(pdf)] = d;
        }

        internal static void ObrisiProcitane() => procitane.Clear();

        /// <summary>
        /// v3.8.3 (B5): strana iz glavnog toka. Puno čitanje se preuzima; brzo (110 dpi) samo kada po njemu strana nije NT, TCD, EX, faktura ni ladeliste –
        /// takva strana NT kontroli ne daje podatke, a ona koja ih daje čita se u punoj rezoluciji.
        /// </summary>
        private static bool Preuzmi(NtStrana s, Dictionary<int, ProcitanaStrana> izToka)
        {
            if (izToka == null || !izToka.TryGetValue(s.Broj, out var p)) return false;
            var proba = new NtStrana { Broj = s.Broj, Reci = p.Reci, Linije = Raspored.Linije(p.Reci) };
            if (p.Brzo)
            {
                if (p.Reci.Count < 30) return false;
                var vrsta = NtCitac.VrstaStrane(proba, out _);
                if (vrsta != NtVrsta.CMR && vrsta != NtVrsta.Otpremnica && vrsta != NtVrsta.T1) return false;
            }
            s.Reci = p.Reci; s.Ocr = true; s.Pouzdanost = p.Reci.Average(r => r.Pouzdanost);
            s.Napomena = "OCR (iz čitanja priloga" + (p.Brzo ? ", brzo" : "") + ")";
            return true;
        }

        /// <param name="maxOcrStrana">najviše strana koje idu na OCR po fajlu (strane bez teksta posle toga ostaju prazne, uz napomenu)</param>
        public static List<NtStrana> Strane(byte[] pdf, Ocr ocr, int maxOcrStrana = 12, int maxStrana = 600)
        {
            var rez = new List<NtStrana>();
            int ocrStrana = 0;
            Dictionary<int, ProcitanaStrana> izToka = null;
            if (procitane.Count > 0) procitane.TryGetValue(Prilozi.Prilog.Sha256(pdf), out izToka);
            using (var doc = PdfDocument.Open(pdf, new ParsingOptions { UseLenientParsing = true, SkipMissingFonts = true }))
            {
                foreach (var page in doc.GetPages().Take(maxStrana))
                {
                    var s = new NtStrana { Broj = page.Number };
                    double w = page.Width, h = page.Height;
                    try
                    {
                        foreach (var wd in page.GetWords())
                        {
                            var t = wd.Text?.Trim();
                            if (string.IsNullOrEmpty(t)) continue;
                            if (wd.TextOrientation != TextOrientation.Horizontal) continue;
                            t = BezDvostrukihSlova(t, wd.Letters);
                            var b = wd.BoundingBox;
                            s.Reci.Add(new Rec { T = t, X0 = b.Left / w, X1 = b.Right / w, Y0 = 1 - b.Top / h, Y1 = 1 - b.Bottom / h, Pouzdanost = 0.98, Velicina = wd.Letters.Count > 0 ? wd.Letters.Average(l => l.PointSize) : 0 });
                        }
                    }
                    catch (Exception ex) { s.Napomena = "tekst strane nije pročitan (" + ex.Message + ")"; }
                    if (s.Reci.Count < 8 && ocr != null && !Preuzmi(s, izToka))
                    {
                        if (ocrStrana < maxOcrStrana)
                        {
                            ocrStrana++;
                            try
                            {
                                var png = PdfCrtac.StranaUPng(pdf, page.Number, 300);
                                var reci = ocr.Prepoznaj(png, out var nap);
                                if (reci != null && reci.Count > 0)
                                {
                                    s.Reci = reci; s.Ocr = true;
                                    s.Pouzdanost = reci.Average(r => r.Pouzdanost);
                                    s.Napomena = "OCR" + (string.IsNullOrEmpty(nap) ? "" : " (" + nap + ")");
                                }
                            }
                            catch (Exception ex) { s.Napomena = "OCR nije uspeo (" + ex.Message + ")"; }
                        }
                        else s.Napomena = "strana bez teksta nije pročitana (više od " + maxOcrStrana + " strana za OCR)";
                    }
                    s.Linije = Raspored.Linije(s.Reci);
                    rez.Add(s);
                }
            }
            return rez;
        }

        private static string BezDvostrukihSlova(string t, IReadOnlyList<Letter> slova)
        {
            // „Podebljano“ ispisom istog slova dvaput: „1133..665566,,33558“ → „13.656,358“ (OBO „Dispatch weight“)
            // („1122..667744,,00770“ – poslednji znak ponekad nije udvostručen): znak koji ponavlja prethodni i čiji se otisak preklapa sa njim se izbacuje
            if (slova.Count != t.Length || t.Length < 3) return t;
            var sb = new System.Text.StringBuilder(t.Length);
            int izbaceno = 0;
            for (int i = 0; i < t.Length; i++)
            {
                if (i > 0 && t[i] == t[i - 1] && Math.Abs(slova[i].GlyphRectangle.Left - slova[i - 1].GlyphRectangle.Left) <= slova[i - 1].GlyphRectangle.Width * 0.5 + 0.5
                    && (sb.Length == 0 || izbaceno < i)) { izbaceno++; continue; }
                sb.Append(t[i]);
            }
            return izbaceno * 2 >= t.Length - 1 ? sb.ToString() : t;   // samo kada je udvostručena (skoro) cela reč
        }
    }

    /// <summary>NT1: tekst, brojevi, datumi, MRN, tovarne jedinice i zemlje.</summary>
    internal static class NtTekst
    {
        public static string BezKvacica(string s)
        {
            var n = (s ?? "").Replace("đ", "dj").Replace("Đ", "Dj").Replace("ß", "ss").Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(n.Length);
            foreach (var c in n) if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
            return sb.ToString().Normalize(NormalizationForm.FormC);
        }
        public static string Kljuc(string s) => Regex.Replace(BezKvacica(s).ToLowerInvariant(), @"\s+", "");

        /// <summary>
        /// Broj iz teksta („13.656,358“, „13656,358“, „9448,120000“, „4884.000“, „1.500,000KG“, „3625“). Ako su i tačka i zarez prisutni, poslednji je decimalni.
        /// Samo tačka: grupe po 3 cifre (1.500 / 1.397.150) = hiljade, osim kada <paramref name="tackaDecimalna"/>; inače decimalna (4884.000).
        /// </summary>
        public static decimal? Broj(string s, bool tackaDecimalna = false)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            var m = Regex.Match(s, @"-?\d[\d.,' ]*\d|\d");
            if (!m.Success) return null;
            var t = m.Value.Replace("'", "").Replace(" ", "");
            int iT = t.LastIndexOf('.'), iZ = t.LastIndexOf(',');
            string cela, dec = "";
            if (iT >= 0 && iZ >= 0)
            {
                var d = Math.Max(iT, iZ);
                cela = t.Substring(0, d).Replace(".", "").Replace(",", ""); dec = t.Substring(d + 1);
            }
            else if (iZ >= 0)
            {
                if (t.Count(c => c == ',') > 1) { cela = t.Replace(",", ""); }
                else { cela = t.Substring(0, iZ); dec = t.Substring(iZ + 1); }
            }
            else if (iT >= 0)
            {
                var grupe = Regex.IsMatch(t, @"^-?\d{1,3}(\.\d{3})+$");
                if (grupe && !tackaDecimalna) cela = t.Replace(".", "");
                else if (t.Count(c => c == '.') > 1) cela = t.Replace(".", "");
                else { cela = t.Substring(0, iT); dec = t.Substring(iT + 1); }
            }
            else cela = t;
            decimal v;
            return decimal.TryParse(cela + (dec.Length > 0 ? "." + dec : ""), NumberStyles.Number, CultureInfo.InvariantCulture, out v) ? v : (decimal?)null;
        }

        public static DateTime? Datum(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            var m = Regex.Match(s, @"\b(\d{1,2})[./](\d{1,2})[./](\d{4})\b");
            if (m.Success && int.Parse(m.Groups[2].Value) <= 12) { try { return new DateTime(int.Parse(m.Groups[3].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[1].Value)); } catch { } }
            m = Regex.Match(s, @"\b(\d{4})-(\d{2})-(\d{2})\b");
            if (m.Success) { try { return new DateTime(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value)); } catch { } }
            m = Regex.Match(s, @"\b(20\d{2})(\d{2})(\d{2})\b");
            if (m.Success) { try { return new DateTime(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value)); } catch { } }
            return null;
        }

        // ---------- MRN (NT pravila, odeljak 10) ----------
        public static readonly Regex MrnRegex = new Regex(@"\b(\d{2}[A-Z]{2}[A-Z0-9]{13}\d)\b", RegexOptions.Compiled);
        public static readonly Regex MrnSlobodno = new Regex(@"(?<![A-Z0-9])(\d{2}[A-Z]{2}[A-Z0-9]{14})(?![A-Z0-9])", RegexOptions.Compiled);

        private static int VrednostZnaka(char c)
        {
            if (char.IsDigit(c)) return c - '0';
            if (c == 'A') return 10;
            if (c >= 'B' && c <= 'K') return 12 + (c - 'B');
            if (c >= 'L' && c <= 'U') return 23 + (c - 'L');
            if (c >= 'V' && c <= 'Z') return 34 + (c - 'V');
            return -1000;
        }

        public static bool MrnIspravan(string mrn)
        {
            if (mrn == null || mrn.Length != 18 || !char.IsDigit(mrn[17])) return false;
            long zbir = 0;
            for (int i = 0; i < 17; i++) { var v = VrednostZnaka(mrn[i]); if (v < 0) return false; zbir += v * (1L << i); }
            var k = (int)(zbir % 11); if (k == 10) k = 0;
            return k == mrn[17] - '0';
        }

        /// <summary>MRN koji ne prolazi: pokušaj zamene (8↔B, 0↔O, 1↔I, 5↔S) – samo ako tačno jedna kombinacija prolazi.</summary>
        public static string MrnIspravi(string mrn, out bool ispravljen)
        {
            ispravljen = false;
            if (string.IsNullOrEmpty(mrn) || mrn.Length != 18) return mrn;
            if (MrnIspravan(mrn)) return mrn;
            var zamene = new Dictionary<char, char> { ['8'] = 'B', ['B'] = '8', ['0'] = 'O', ['O'] = '0', ['1'] = 'I', ['I'] = '1', ['5'] = 'S', ['S'] = '5' };
            var poz = Enumerable.Range(0, 18).Where(i => zamene.ContainsKey(mrn[i]) && !(i < 2) && !(i == 17)).ToList();
            if (poz.Count > 10) return mrn;
            var nadjeni = new HashSet<string>();
            for (int maska = 1; maska < (1 << poz.Count); maska++)
            {
                var c = mrn.ToCharArray();
                for (int j = 0; j < poz.Count; j++) if ((maska & (1 << j)) != 0) c[poz[j]] = zamene[c[poz[j]]];
                var k = new string(c);
                if (char.IsLetter(k[2]) && char.IsLetter(k[3]) && MrnIspravan(k)) nadjeni.Add(k);
            }
            if (nadjeni.Count == 1) { ispravljen = true; return nadjeni.First(); }
            return mrn;
        }

        // ---------- tovarna jedinica (ISO 6346) ----------
        public static readonly Regex JedinicaRegex = new Regex(@"\b([A-Z]{4})\s?-?\s?(\d{6})\s?-?\s?(\d)\b", RegexOptions.Compiled);

        public static bool Iso6346(string j)
        {
            j = new string((j ?? "").Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
            if (j.Length != 11) return false;
            int zbir = 0;
            for (int i = 0; i < 10; i++)
            {
                int v;
                var c = j[i];
                if (char.IsDigit(c)) v = c - '0';
                else v = IsoSlovo(c);
                zbir += v * (1 << i);
            }
            var k = zbir % 11 % 10;
            return k == j[10] - '0';
        }
        private static int IsoSlovo(char c)
        {
            // A=10, B=12 … (preskaču se 11, 22, 33)
            int v = 10;
            for (char x = 'A'; x < c; x++) { v++; if (v % 11 == 0) v++; }
            return v;
        }

        /// <summary>Prva ispravna tovarna jedinica u tekstu (bez razmaka/crtice): „LKWA 903892-1“ → „LKWA9038921“.</summary>
        public static string Jedinica(string s)
        {
            foreach (Match m in JedinicaRegex.Matches((s ?? "").ToUpperInvariant()))
            {
                var j = m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value;
                if (Iso6346(j)) return j;
            }
            return null;
        }

        /// <summary>v3.8.2 (BN2): broj u obliku tovarne jedinice koji ne prolazi kontrolnu cifru; null kada u tekstu ima ispravne jedinice ili takvog broja nema.</summary>
        public static string JedinicaNeispravna(string s)
        {
            if (Jedinica(s) != null) return null;
            var m = JedinicaRegex.Match((s ?? "").ToUpperInvariant());
            return m.Success ? m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value : null;
        }

        /// <summary>Šifra carinske ispostave: 2 slova + 6 znakova (RS: 6 cifara).</summary>
        public static readonly Regex IspostavaRegex = new Regex(@"\b([A-Z]{2})\s?(\d{6})\b", RegexOptions.Compiled);

        // ---------- zemlje (reči → ISO) ----------
        private static readonly Dictionary<string, string> Zemlje = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["volksrepublik china"] = "CN", ["china"] = "CN", ["vr china"] = "CN", ["people's republic of china"] = "CN", ["kina"] = "CN",
            ["deutschland"] = "DE", ["germany"] = "DE", ["nemacka"] = "DE", ["bundesrepublik deutschland"] = "DE",
            ["polen"] = "PL", ["poland"] = "PL", ["tunesien"] = "TN", ["tunisia"] = "TN", ["italien"] = "IT", ["italy"] = "IT",
            ["indien"] = "IN", ["india"] = "IN", ["turkei"] = "TR", ["tuerkei"] = "TR", ["turkey"] = "TR", ["taiwan"] = "TW",
            ["japan"] = "JP", ["korea, republik"] = "KR", ["sudkorea"] = "KR", ["republik korea"] = "KR", ["korea"] = "KR", ["south korea"] = "KR",
            ["frankreich"] = "FR", ["france"] = "FR", ["spanien"] = "ES", ["spain"] = "ES", ["tschechische republik"] = "CZ", ["tschechien"] = "CZ", ["czech republic"] = "CZ",
            ["slowakei"] = "SK", ["slovakia"] = "SK", ["ungarn"] = "HU", ["hungary"] = "HU", ["rumanien"] = "RO", ["romania"] = "RO",
            ["bulgarien"] = "BG", ["bulgaria"] = "BG", ["osterreich"] = "AT", ["austria"] = "AT", ["niederlande"] = "NL", ["netherlands"] = "NL",
            ["belgien"] = "BE", ["belgium"] = "BE", ["vereinigte staaten"] = "US", ["usa"] = "US", ["united states"] = "US",
            ["vereinigtes konigreich"] = "GB", ["grossbritannien"] = "GB", ["united kingdom"] = "GB", ["schweiz"] = "CH", ["switzerland"] = "CH",
            ["portugal"] = "PT", ["slowenien"] = "SI", ["slovenia"] = "SI", ["kroatien"] = "HR", ["croatia"] = "HR", ["serbien"] = "RS", ["serbia"] = "RS",
            ["mexiko"] = "MX", ["mexico"] = "MX", ["brasilien"] = "BR", ["brazil"] = "BR", ["vietnam"] = "VN", ["thailand"] = "TH", ["malaysia"] = "MY",
            ["indonesien"] = "ID", ["indonesia"] = "ID", ["marokko"] = "MA", ["morocco"] = "MA", ["litauen"] = "LT", ["lithuania"] = "LT", ["lettland"] = "LV",
            ["estland"] = "EE", ["danemark"] = "DK", ["denmark"] = "DK", ["schweden"] = "SE", ["sweden"] = "SE", ["finnland"] = "FI", ["finland"] = "FI",
            ["norwegen"] = "NO", ["norway"] = "NO", ["griechenland"] = "GR", ["greece"] = "GR", ["irland"] = "IE", ["ireland"] = "IE", ["luxemburg"] = "LU",
            ["israel"] = "IL", ["sudafrika"] = "ZA", ["south africa"] = "ZA", ["agypten"] = "EG", ["egypt"] = "EG", ["philippinen"] = "PH",
            ["bosnien und herzegowina"] = "BA", ["bosnien-herzegowina"] = "BA", ["nordmazedonien"] = "MK", ["mazedonien"] = "MK", ["ukraine"] = "UA",
            ["kanada"] = "CA", ["canada"] = "CA", ["sri lanka"] = "LK", ["pakistan"] = "PK", ["bangladesch"] = "BD", ["bangladesh"] = "BD",
            ["hongkong"] = "HK", ["hong kong"] = "HK", ["singapur"] = "SG", ["singapore"] = "SG", ["argentinien"] = "AR", ["australien"] = "AU",
            ["neuseeland"] = "NZ", ["weissrussland"] = "BY", ["belarus"] = "BY", ["moldau"] = "MD", ["albanien"] = "AL", ["montenegro"] = "ME",
            ["europaische union"] = "EU", ["european union"] = "EU", ["eu"] = "EU", ["ce"] = "EU", ["zypern"] = "CY", ["malta"] = "MT",
            ["kambodscha"] = "KH", ["cambodia"] = "KH", ["vereinigte arabische emirate"] = "AE", ["saudi-arabien"] = "SA", ["katar"] = "QA",
        };

        /// <summary>Zemlja porekla rečima ili šifrom → ISO; „.“ ili prazno → „“; nepoznato → null.</summary>
        public static string ZemljaIso(string s)
        {
            var t = BezKvacica((s ?? "").Trim()).Trim('.', ',', ';', ' ').ToLowerInvariant();
            if (t.Length == 0) return "";
            t = Regex.Replace(t, @"\s+", " ");
            string iso;
            if (Zemlje.TryGetValue(t, out iso)) return iso;
            if (t.Length == 2 && t.All(char.IsLetter)) return t.ToUpperInvariant();
            return null;
        }
    }
}
