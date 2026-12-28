using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Agent.CimProvera.Pravila;

namespace Saobracaj.Agent.CimProvera
{
    /// <summary>Podaci o mailu za povezivanje u dosije (bez sadržaja dokumenata).</summary>
    internal sealed class MailZaDosije
    {
        public string Oznaka = "";           // „UID 262“ ili ime slučaja u validate
        public string MessageId = "";
        public List<string> Prethodni = new List<string>();   // In-Reply-To + References
        public string Naslov = "";
        public string Posiljalac = "";
        public DateTime Vreme;
        /// <summary>v3.3.0 (A1): tekst maila (ID najave kao znak iz sadržaja).</summary>
        public string Telo = "";
    }

    /// <summary>
    /// v2.8.4 (8): dosije pošiljke – više mailova i dokumenata iste pošiljke (rok 7 dana). Veza: In-Reply-To/References, naslov bez
    /// RE:/FW:/Fwd:/Odg:/AW: (kratak opšti naslov „CIM“ samo uz još jedan znak), ključ lista (r62; pošiljalac + r8 + relacija), r8,
    /// brojevi kola (bar 3 ista), naslov koji pominje pošiljaoca lista iz dosijea. Čuva se u StanjeFolder\posiljke.json (reset briše).
    /// Bez sadržaja dokumenata: samo izvučeni podaci (vrsta, fajl, MRN, kola, ključevi, nalazi po rubrikama).
    /// </summary>
    internal sealed class Dosije
    {
        public const string Ime = "posiljke.json";
        public const int Dana = 7;

        public sealed class ListZapis
        {
            public string Kljuc { get; set; } = "";
            public string Otisak { get; set; } = "";
            public string Oznaka { get; set; } = "";
            public DateTime Vreme { get; set; }
            /// <summary>Digitalni list (tekst PDF-a, Excel, Word) – sken iste pošiljke je „skenirana i overena verzija“.</summary>
            public bool Digitalni { get; set; }
            /// <summary>Greške (bez napomena i internih nalaza) kao „pravilo|rubrika“.</summary>
            public List<string> Nalazi { get; set; } = new List<string>();
            // v3.3.0 (A2): podaci za „isti list“ kada r62 nije čitljiva – otpravna, uputna, pošiljalac, primalac, broj kola, kola, datum r29
            /// <summary>r62 kao cifre (zemlja+stanica+preduzeće+broj) kada je ceo broj pročitan; prazno inače.</summary>
            public string R62 { get; set; } = "";
            public string Posiljalac { get; set; } = "";
            public string Primalac { get; set; } = "";
            public string Otpravna { get; set; } = "";
            public string Uputna { get; set; } = "";
            public int BrojKola { get; set; }
            public List<string> Kola { get; set; } = new List<string>();
            public string Datum29 { get; set; } = "";
            /// <summary>v3.3.2 (D2): zemlja (UIC, 2 cifre) otpravne (r17) i uputne (r12) stanice – smer pošiljke za vezu po kolima.</summary>
            public string OtpravnaZemlja { get; set; } = "";
            public string UputnaZemlja { get; set; } = "";
        }

        public sealed class Posiljka
        {
            public string Id { get; set; } = Guid.NewGuid().ToString("N").Substring(0, 12);
            public DateTime Prvi { get; set; }
            public DateTime Poslednji { get; set; }
            public List<string> Mailovi { get; set; } = new List<string>();
            public List<string> MessageIds { get; set; } = new List<string>();
            public List<string> Naslovi { get; set; } = new List<string>();
            public List<string> Kljucevi { get; set; } = new List<string>();
            public List<string> R8 { get; set; } = new List<string>();
            public List<string> Posiljaoci { get; set; } = new List<string>();
            public List<string> Kola { get; set; } = new List<string>();
            /// <summary>Prateći dokumenti iz ranijih mailova (bez tovarnih listova) – priloženost na celom dosijeu.</summary>
            public List<Dokument> Dokumenti { get; set; } = new List<Dokument>();
            public List<ListZapis> Listovi { get; set; } = new List<ListZapis>();
            /// <summary>v3.3.0 (A1): brojevi vozova iz dokumenata i imena fajlova („ex144“, „141F“, „voz 279“ → 144, 141, 279).</summary>
            public List<string> Vozovi { get; set; } = new List<string>();
            /// <summary>v3.3.0 (A1): ID najave („ID 1727“) iz naslova i teksta maila.</summary>
            public List<string> IdNajave { get; set; } = new List<string>();
            /// <summary>v3.3.0 (A3): vreme svakog maila dosijea (oznaka → vreme) – dokumenti starijeg dana se vezuju samo po sadržaju.</summary>
            public Dictionary<string, DateTime> VremenaMailova { get; set; } = new Dictionary<string, DateTime>();
        }

        public List<Posiljka> Posiljke { get; set; } = new List<Posiljka>();
        [Newtonsoft.Json.JsonIgnore] private string putanja;

        public static Dosije Ucitaj(string folder)
        {
            var p = Path.Combine(folder ?? ".", Ime);
            Dosije d = null;
            try { if (File.Exists(p)) d = Json.Iz<Dosije>(File.ReadAllText(p, Encoding.UTF8)); } catch { d = null; }
            d = d ?? new Dosije();
            d.putanja = p;
            return d;
        }

        public void Sacuvaj()
        {
            Posiljke.RemoveAll(x => x.Poslednji < DateTime.Now.AddDays(-30));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(putanja)));
            var tmp = putanja + ".tmp";
            File.WriteAllText(tmp, Json.U(this), Encoding.UTF8);
            if (File.Exists(putanja)) File.Replace(tmp, putanja, null); else File.Move(tmp, putanja);
        }

        // ------------------------------------------------------------------------------------------- ključevi

        private static string N(string s) => Regex.Replace(PraviloKp.Normalizuj(s ?? ""), @"\s+", " ").Trim();

        /// <summary>v3.3.2 (D2): zemlja stanice iz šifre UIC („72 12420-6“ → „72“); prazno kada šifra nije pročitana.</summary>
        internal static string ZemljaStanice(string sifra)
        {
            var m = Regex.Match(sifra ?? "", @"(?<!\d)(\d{2})\s?\d{5}(?:\s?-?\s?\d)?(?!\d)");
            return m.Success ? m.Groups[1].Value : "";
        }

        private static bool IstoMesto(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            var x = a.Length > 30 ? a.Substring(0, 30) : a; var y = b.Length > 30 ? b.Substring(0, 30) : b;
            return x.Contains(y) || y.Contains(x) || Saobracaj.Common.Text.TekstUtil.Rastojanje(x, y) <= Math.Max(2, Math.Min(x.Length, y.Length) / 5);
        }

        /// <summary>
        /// v3.3.2 (D2, UID 1700 → dokumenti UID 1698 po „28 ista broja kola“): ista kola su znak iste pošiljke samo u istom smeru (iste otpravna i uputna).
        /// Izuzetak: dolazak i odlazak oko iste stanice u Srbiji (par 3.3.0 C – Vp 0040 + Vo 0065: uputna jednog = otpravna drugog, šifra 72).
        /// Tranzit istih kola u suprotnom smeru (prazno Savski Marof → Ortisoara, tovareno Ortisoara → Portogruaro) nije ista pošiljka. Bez listova – kao do sada.
        /// </summary>
        internal static bool KolaUIstomSmeru(IList<ListZapis> novi, IList<ListZapis> stari)
        {
            var n = novi.Where(x => x.Otpravna.Length > 0 && x.Uputna.Length > 0).ToList();
            var s = stari.Where(x => x.Otpravna.Length > 0 && x.Uputna.Length > 0).ToList();
            if (n.Count == 0 || s.Count == 0) return true;
            foreach (var a in n)
                foreach (var b in s)
                {
                    if (IstoMesto(a.Otpravna, b.Otpravna) && IstoMesto(a.Uputna, b.Uputna)) return true;
                    if (IstoMesto(a.Otpravna, b.Uputna) && (a.OtpravnaZemlja == "72" || b.UputnaZemlja == "72")) return true;
                    if (IstoMesto(a.Uputna, b.Otpravna) && (a.UputnaZemlja == "72" || b.OtpravnaZemlja == "72")) return true;
                }
            return false;
        }

        /// <summary>v3.3.2 (D2): zapisi listova mail-a (isti oblik kao u dosijeu) – za proveru smera.</summary>
        internal static List<ListZapis> ZapisiListova(IEnumerable<Dokument> docs) =>
            Listovi(docs).Select(c => new ListZapis
            {
                Otpravna = N(Motor.RubrikaLista(c, "16")?.Tekst), Uputna = N(Motor.RubrikaLista(c, "10")?.Tekst),
                OtpravnaZemlja = ZemljaStanice(Motor.RubrikaLista(c, "17")?.Tekst), UputnaZemlja = ZemljaStanice(Motor.RubrikaLista(c, "12")?.Tekst),
            }).ToList();

        /// <summary>Naslov bez „RE:/FW:/Fwd:/Odg:/AW:/SV:/TR:/WG:“ (i ponovljenih), normalizovan.</summary>
        internal static string Naslov(string s)
        {
            var t = (s ?? "").Trim();
            for (Match m; (m = Regex.Match(t, @"^\s*(?:re|fw|fwd|odg|aw|sv|tr|wg|antw)\s*(?:\[\d+\])?\s*:\s*", RegexOptions.IgnoreCase)).Success;) t = t.Substring(m.Length);
            return N(t);
        }

        /// <summary>
        /// Opšti naslov („CIM“, „Najava voza“, „Status najave“, „Dokumentacija“, „instrukcije“, „Slike“, „voy …“, prazan, samo „RE:“) – ista osoba ga šalje
        /// za različite vozove. v3.3.0 (A1): takav naslov nikad ne spaja dokumente; dosije se gradi samo po sadržaju.
        /// </summary>
        internal static bool OpstiNaslov(string n)
        {
            n = (n ?? "").Trim();
            return n.Length < 6
                   || Regex.IsMatch(n, @"^(cim|cuv|cim cuv|cim i cuv|documents?|dokumenta(cija)?|dokumenti|tovarni list|tovarni listovi|fw|re|scan\w*|slike|slika|photos?|pictures?)$")
                   || Regex.IsMatch(n, @"^(najava voza|najava|status najave|instrukcije|cim instrukcije|cuv instrukcije|instructions?|cim instructions?|train announcement|announcement|najava vlaka)$")
                   || Regex.IsMatch(n, @"^voy\b");
        }

        // ------------------------------------------------------------------------------------------- znaci iz sadržaja (v3.3.0, A1)

        /// <summary>
        /// Brojevi vozova iz teksta ili imena fajla: „ex144“, „ex 268“, „144E“, „141F“, „144.1.E-KP…“, „voz 279“, „train no. 141“, „CUV_144_1“ → 144, 268, 141, 279.
        /// Godine (19xx/20xx) i datumi se ne uzimaju.
        /// </summary>
        internal static HashSet<string> Vozovi(params string[] tekstovi)
        {
            var s = new HashSet<string>(StringComparer.Ordinal);
            foreach (var t0 in tekstovi.Where(x => !string.IsNullOrWhiteSpace(x)))
            {
                var t = Regex.Replace(t0, @"\d{1,2}[./]\d{1,2}[./]\d{2,4}", " ");   // datumi
                foreach (Match m in Regex.Matches(t, @"(?i)(?<![\p{L}\d])ex\s?(\d{3,4})(?!\d)")) s.Add(m.Groups[1].Value);
                foreach (Match m in Regex.Matches(t, @"(?i)(?<![\p{L}\d.])(\d{3})(?:\s?|[._]1[._]?)([EF])(?![\p{L}])")) s.Add(m.Groups[1].Value);
                foreach (Match m in Regex.Matches(t, @"(?i)(?<![\p{L}])(?:voz|voza|vlak|train|zug|vonat)\s*(?:br\.?|no\.?|nr\.?|broj|number)?\s*[:#]?\s*(\d{3,4})(?![\d.,/])")) s.Add(m.Groups[1].Value);
                foreach (Match m in Regex.Matches(t, @"(?i)(?<![\p{L}])(?:cim|cuv|cit\s?7)[\s_.]*(?:1[._])?(\d{3})(?!\d)")) s.Add(m.Groups[1].Value);
            }
            s.RemoveWhere(x => Regex.IsMatch(x, @"^(19|20)\d\d$") || x.TrimStart('0').Length < 2);
            return s;
        }

        /// <summary>ID najave („ID 1727“, „ID: 1737“, „Najava broj 261685“) iz naslova i teksta.</summary>
        internal static HashSet<string> IdNajave(params string[] tekstovi)
        {
            var s = new HashSet<string>(StringComparer.Ordinal);
            foreach (var t in tekstovi.Where(x => !string.IsNullOrWhiteSpace(x)))
            {
                foreach (Match m in Regex.Matches(t, @"(?<![\p{L}\d])ID\s*(?:broj\s*)?[:#.]?\s*(\d{3,6})(?!\d)")) s.Add(m.Groups[1].Value);
                foreach (Match m in Regex.Matches(t, @"(?i)najava\s+broj\s*[:#.]?\s*(\d{4,7})(?!\d)")) s.Add(m.Groups[1].Value);
            }
            return s;
        }

        private static IEnumerable<string> VozoviDokumenata(IEnumerable<Dokument> docs) =>
            docs.SelectMany(d => Vozovi(Path.GetFileName((d.Fajl ?? "").Split('/', '\\').Last())))
                .Concat(Listovi(docs).SelectMany(c => Vozovi(Motor.RubrikaLista(c, "8")?.Tekst, Motor.RubrikaLista(c, "15")?.Tekst)))
                .Distinct();

        /// <summary>Isti dan (lokalno vreme) – dosije ne ide preko dana bez znaka iz sadržaja (A3).</summary>
        private static bool IstiDan(DateTime a, DateTime b) => a.Date == b.Date;

        private static string R8(CimList c)
        {
            var t = N(Motor.RubrikaLista(c, "8")?.Tekst);
            return t.Length >= 4 && Regex.IsMatch(t, @"\d") ? t.Replace("train no ", "train no") : "";
        }

        /// <summary>Pošiljalac (r1 naziv): prve dve značajne reči („yu din commerce“).</summary>
        private static string Posiljalac(CimList c)
        {
            var reci = N(c.R1?.Naziv ?? "").Split(' ').Where(w => w.Length >= 2 && !Regex.IsMatch(w, @"^(d|o|doo|ad|gmbh|kft|srl|spa|sa|as|ltd)$")).Take(3).ToList();
            var t = string.Join(" ", reci);
            return t.Replace(" ", "").Length >= 6 ? t : "";
        }

        private static IEnumerable<string> Kola(IEnumerable<Dokument> docs) =>
            docs.SelectMany(d => d.Spisak.SelectMany(s => s.Kola.Select(k => Regex.Replace(k.Broj ?? "", @"\D", ""))))
                .Concat(docs.SelectMany(d => d.Cim).SelectMany(c => (c.R18?.Stavke ?? new List<SifraTekst>()).Select(x => Regex.Replace(x.Tekst ?? "", @"\D", ""))))
                .Where(k => k.Length == 12).Distinct();

        private static IEnumerable<CimList> Listovi(IEnumerable<Dokument> docs) =>
            docs.Where(d => TipDokumenta.JeTovarniList(d.Tip)).SelectMany(d => d.Cim).Where(c => string.IsNullOrEmpty(c.NeprepoznatObrazac));

        // ------------------------------------------------------------------------------------------- povezivanje

        /// <summary>Pošiljka (dosije) za mail i njegove dokumente – poslednja aktivna u roku od 7 dana; null ako je nova.</summary>
        public Posiljka Nadji(MailZaDosije mail, List<Dokument> docs, out string razlog)
        {
            razlog = null;
            var aktivne = Posiljke.Where(p => p.Poslednji >= mail.Vreme.AddDays(-Dana) && p.Prvi <= mail.Vreme.AddMinutes(1)).OrderByDescending(p => p.Poslednji).ToList();
            if (aktivne.Count == 0) return null;
            var naslov = Naslov(mail.Naslov);
            var listovi = Listovi(docs).ToList();
            var kljucevi = listovi.Select(Ponavljanja.KljucLista).Where(k => k != null).ToList();
            var r8 = listovi.Select(R8).Where(x => x.Length > 0).ToList();
            var kola = Kola(docs).ToList();
            // v3.3.0 (A1): znaci iz sadržaja – broj voza (dokument, ime fajla, naslov) i ID najave
            var vozovi = new HashSet<string>(VozoviDokumenata(docs).Concat(Vozovi(mail.Naslov)));
            var ids = IdNajave(mail.Naslov, mail.Telo);
            var zapisiMaila = ZapisiListova(docs);
            var opsti = OpstiNaslov(naslov);
            // jaki znaci (ključ/r62, kola, ID najave, r8 sa cifrom) svih dosijea imaju prednost nad slabijim (broj voza, nit, naslov) – dva prolaza
            foreach (var p in aktivne)
            {
                // v3.3.0 (A3): dosije ranijeg dana se vezuje samo po r62 / ključu lista, brojevima kola ili ID-u najave
                var istiDan = IstiDan(p.Poslednji, mail.Vreme);
                if (kljucevi.Any(k => p.Kljucevi.Contains(k))) { razlog = "isti tovarni list (" + kljucevi.First(k => p.Kljucevi.Contains(k)) + ")"; return p; }
                var zajednickaKola = kola.Count(k => p.Kola.Contains(k));
                // v3.3.2 (D2): ista kola samo u istom smeru (ili par dolazak/odlazak oko stanice u Srbiji)
                if (zajednickaKola >= 3 && KolaUIstomSmeru(zapisiMaila, p.Listovi)) { razlog = zajednickaKola + " ista broja kola"; return p; }
                var istiId = ids.FirstOrDefault(x => p.IdNajave.Contains(x));
                if (istiId != null) { razlog = "ID najave " + istiId; return p; }
                // različit broj voza je suprotan znak – nit i r8 tada ne spajaju (prepiska „Status najave“ nosi više vozova)
                // v3.3.2 (D2): suprotan smer (tranzit istih kola nazad) je suprotan znak kao drugi voz
                var drugiVoz = (vozovi.Count > 0 && p.Vozovi.Count > 0 && !vozovi.Overlaps(p.Vozovi)) || !KolaUIstomSmeru(zapisiMaila, p.Listovi);
                // v3.5.0 (D3.6, R-L427): r8 posle OCR zamena (O↔0, I↔1, S↔5, B↔8) – samo za poređenje, tekst ostaje sirov
                var istiR8 = r8.FirstOrDefault(x => (p.R8.Contains(x) || p.R8.Any(y => Baza.UpisUBazu.IstaReferencaOcr(x, y))) && Regex.IsMatch(x, @"\d"));
                if (istiR8 != null && !drugiVoz && istiDan) { razlog = "r8 „" + istiR8 + "“"; return p; }
            }
            foreach (var p in aktivne)
            {
                var istiDan = IstiDan(p.Poslednji, mail.Vreme);
                var suprotanSmer = !KolaUIstomSmeru(zapisiMaila, p.Listovi);
                var drugiVoz = (vozovi.Count > 0 && p.Vozovi.Count > 0 && !vozovi.Overlaps(p.Vozovi)) || suprotanSmer;
                var istiVoz = vozovi.Count > 0 && vozovi.Overlaps(p.Vozovi) && !suprotanSmer;
                if (istiVoz && istiDan) { razlog = "broj voza " + vozovi.First(x => p.Vozovi.Contains(x)); return p; }
                // nit (In-Reply-To/References): istog dana i bez suprotnog znaka; inače samo uz znak iz sadržaja (gore)
                if (mail.Prethodni.Any(x => p.MessageIds.Contains(x)) && istiDan && !drugiVoz) { razlog = "nit (In-Reply-To/References)"; return p; }
                // naslov sam nikad ne spaja – neopšti naslov je kandidat, spaja se tek uz znak iz sadržaja (ključ, kola, ID, voz – gore) ili isti pošiljalac lista istog dana
                if (!opsti && naslov.Length > 0 && p.Naslovi.Contains(naslov) && istiDan && !drugiVoz
                    && listovi.Select(Posiljalac).Any(x => x.Length > 0 && p.Posiljaoci.Contains(x))) { razlog = "naslov „" + naslov + "“ i isti pošiljalac lista"; return p; }
            }
            return null;
        }

        /// <summary>
        /// v3.3.0 (A1, A3): prateći dokumenti dosijea koji važe za ovaj mail. Dokument drugog voza (broj voza u imenu ili sadržaju ≠ vozovi maila) se nikad
        /// ne uzima; dokument ranijeg dana samo uz isti r62 ili ista kola (≥ 3 ili ≥ 50 % spiska); istog dana – i bez toga, ako nije drugog voza.
        /// </summary>
        public static List<Dokument> DokumentiZaMail(Posiljka p, MailZaDosije mail, List<Dokument> docs, out List<string> odbijeni)
        {
            odbijeni = new List<string>();
            var rez = new List<Dokument>();
            if (p == null) return rez;
            var vozovi = new HashSet<string>(VozoviDokumenata(docs).Concat(Vozovi(mail.Naslov)));
            var kola = new HashSet<string>(Kola(docs));
            var r62 = new HashSet<string>(Listovi(docs).Select(c => Regex.Replace((c.R62?.Zemlja ?? "") + (c.R62?.Stanica ?? "") + (c.R62?.Preduzece ?? "") + (c.R62?.Broj ?? ""), @"\D", "")).Where(x => x.Length >= 12));
            foreach (var d in DokumentiIzDosijea(p))
            {
                var vozDok = Vozovi(Path.GetFileName((d.Fajl ?? "").Split('/', '\\').Last()));
                var kolaDok = d.Spisak.SelectMany(s => s.Kola.Select(k => Regex.Replace(k.Broj ?? "", @"\D", ""))).Concat(d.Cit7?.BrojeviKola.Select(k => Regex.Replace(k ?? "", @"\D", "")) ?? Enumerable.Empty<string>())
                    .Where(k => k.Length == 12).Distinct().ToList();
                var r62Dok = d.Spisak.Select(s => Regex.Replace((s.R62?.Zemlja ?? "") + (s.R62?.Stanica ?? "") + (s.R62?.Preduzece ?? "") + (s.R62?.Broj ?? ""), @"\D", ""))
                    .Concat(d.Cit7 != null ? new[] { Regex.Replace(d.Cit7.Zemlja + d.Cit7.Stanica + d.Cit7.Preduzece + d.Cit7.Broj, @"\D", "") } : new string[0]).Where(x => x.Length >= 12).ToList();
                var istih = kolaDok.Count(kola.Contains);
                var poSadrzaju = r62Dok.Any(r62.Contains) || istih >= 3 || (kolaDok.Count > 0 && istih * 2 >= kolaDok.Count);
                var drugiVoz = vozDok.Count > 0 && vozovi.Count > 0 && !vozDok.Overlaps(vozovi);
                var vreme = p.VremenaMailova.TryGetValue(d.IzMaila ?? "", out var v) ? v : (DateTime?)null;
                var istiDan = vreme.HasValue && IstiDan(vreme.Value, mail.Vreme);
                if (poSadrzaju && !drugiVoz || istiDan && !drugiVoz && (kolaDok.Count == 0 || istih > 0 || kola.Count == 0)) rez.Add(d);
                else odbijeni.Add(d.Tip + " (" + d.Fajl + ", " + d.IzMaila + ": " + (drugiVoz ? "drugi voz " + string.Join("/", vozDok) : !istiDan ? "raniji dan bez istog r62 i kola" : "druga kola") + ")");
            }
            return rez;
        }

        /// <summary>Zapis maila u dosije (nova pošiljka ako p == null): nit, naslov, ključevi, r8, kola, prateći dokumenti i nalazi listova.</summary>
        public Posiljka Zapamti(Posiljka p, MailZaDosije mail, List<Dokument> docs, RezultatProvere r)
        {
            if (p == null) { p = new Posiljka { Prvi = mail.Vreme }; Posiljke.Add(p); }
            p.Poslednji = mail.Vreme > p.Poslednji ? mail.Vreme : p.Poslednji;
            if (!p.Mailovi.Contains(mail.Oznaka)) p.Mailovi.Add(mail.Oznaka);
            void Dodaj(List<string> l, IEnumerable<string> x) { foreach (var v in x.Where(v => !string.IsNullOrEmpty(v))) if (!l.Contains(v)) l.Add(v); }
            Dodaj(p.MessageIds, new[] { mail.MessageId });
            Dodaj(p.Naslovi, new[] { Naslov(mail.Naslov) });
            var listovi = Listovi(docs).ToList();
            Dodaj(p.Kljucevi, listovi.Select(Ponavljanja.KljucLista));
            Dodaj(p.R8, listovi.Select(R8));
            Dodaj(p.Posiljaoci, listovi.Select(Posiljalac));
            Dodaj(p.Kola, Kola(docs));
            // v3.3.0 (A1, A3): broj voza, ID najave i vreme maila
            Dodaj(p.Vozovi, VozoviDokumenata(docs).Concat(Vozovi(mail.Naslov)));
            Dodaj(p.IdNajave, IdNajave(mail.Naslov, mail.Telo));
            if (p.VremenaMailova == null) p.VremenaMailova = new Dictionary<string, DateTime>();
            p.VremenaMailova[mail.Oznaka] = mail.Vreme;
            foreach (var d in docs.Where(d => !TipDokumenta.JeTovarniList(d.Tip) && !d.IzDosijea && d.Tip != TipDokumenta.Ostalo))
                if (!p.Dokumenti.Any(x => x.Tip == d.Tip && x.Fajl == d.Fajl && x.Strane.SequenceEqual(d.Strane)))
                    p.Dokumenti.Add(new Dokument { Tip = d.Tip, Fajl = d.Fajl, Strane = d.Strane.ToList(), Opis = d.Opis, Carinski = d.Carinski, Spisak = d.Spisak, Izvor = d.Izvor, IzMaila = mail.Oznaka });
            if (r != null)
                foreach (var l in r.Listovi.Where(x => x.Cim != null && string.IsNullOrEmpty(x.Cim.NeprepoznatObrazac)))
                {
                    var k = Ponavljanja.KljucLista(l.Cim);
                    if (k == null) continue;
                    p.Listovi.Add(new ListZapis
                    {
                        Kljuc = k, Otisak = Ponavljanja.Otisak(l.Cim), Oznaka = mail.Oznaka, Vreme = mail.Vreme,
                        Digitalni = l.Dokument?.Izvor != "ocr",
                        // v2.8.4: samo greške – napomene (ISO šifra zemlje i sl.) ne ulaze u „ispravljeno / ostalo neispravljeno“
                        Nalazi = l.Nalazi.Where(n => n.Tezina == Tezina.Greska && !n.SamoInterno && n.Pravilo != SdsProvera.Pravilo).Select(n => n.Pravilo + "|" + n.Rubrika).Distinct().ToList(),
                        R62 = R62Cifre(l.Cim), Posiljalac = N(l.Cim.R1?.Naziv), Primalac = N(l.Cim.R4?.Naziv),
                        Otpravna = N(Motor.RubrikaLista(l.Cim, "16")?.Tekst), Uputna = N(Motor.RubrikaLista(l.Cim, "10")?.Tekst),
                        BrojKola = KolaLista(l.Cim).Count, Kola = KolaLista(l.Cim), Datum29 = l.Cim.R29?.Datum ?? "",
                        OtpravnaZemlja = ZemljaStanice(Motor.RubrikaLista(l.Cim, "17")?.Tekst), UputnaZemlja = ZemljaStanice(Motor.RubrikaLista(l.Cim, "12")?.Tekst),
                    });
                }
            return p;
        }

        /// <summary>Prateći dokumenti iz dosijea (ranijih mailova) kao dodatni dokumenti provere (priloženost na celom dosijeu).</summary>
        public static List<Dokument> DokumentiIzDosijea(Posiljka p) =>
            p?.Dokumenti.Select(d => new Dokument { Tip = d.Tip, Fajl = d.Fajl, Strane = d.Strane.ToList(), Opis = (d.Opis ?? "") + " (iz dosijea: " + d.IzMaila + ")", Carinski = d.Carinski, Spisak = d.Spisak, Izvor = d.Izvor, IzDosijea = true, IzMaila = d.IzMaila }).ToList()
            ?? new List<Dokument>();

        // ------------------------------------------------------------------------------------------- verzije

        /// <summary>Rubrike koje se proveravaju na skeniranoj i overenoj verziji već proverenog digitalnog lista: pečat (r58a), r62, r29.</summary>
        public static readonly HashSet<string> RubrikeOverene = new HashSet<string> { "58a", "62", "29" };

        /// <summary>
        /// Posle provere: (1) skenirana i overena verzija već proverenog digitalnog lista – ostaju samo nalazi za pečat (r58a), r62 i r29;
        /// (2) nova verzija istog lista (isti ključ, drugi sadržaj) – „Ovo je nova verzija tovarnog lista od &lt;datum&gt;. Ispravljeno: …
        /// Ostalo neispravljeno: …“. Uvod se upisuje u <see cref="RezultatProvere.UvodDosijea"/>.
        /// </summary>
        public static void Primeni(Posiljka p, RezultatProvere r, bool en)
        {
            if (p == null || r == null) return;
            var uvodi = new List<string>();
            int listova = 0, bezIspravki = 0;
            foreach (var l in r.Listovi.Where(x => x.Cim != null && string.IsNullOrEmpty(x.Cim.NeprepoznatObrazac)))
            {
                listova++;
                var k = Ponavljanja.KljucLista(l.Cim);
                var sken = l.Dokument?.Izvor == "ocr";
                var raniji = p.Listovi.Where(x => k != null && x.Kljuc == k).OrderByDescending(x => x.Vreme).FirstOrDefault();
                // skenirana i overena verzija: sken, u dosijeu proveren digitalni list (isti ključ, ili jedini digitalni list kada r62 skena nije pouzdana)
                // v3.3.0 (A2, UID 1647 Gdynia → Surčin proglašen overenom verzijom CUV-a ex130): samo kada se slaže r62; bez čitljive r62 – iste otpravna,
                // uputna, pošiljalac i primalac i bar jedno od: isti broj kola, ista kola, isti datum r29. Inače je to drugi list.
                var digitalni = sken ? (p.Listovi.Where(x => x.Digitalni && (x.Kljuc == k || ((k == null || !k.StartsWith("r62:")) && IstiListPoSadrzaju(x, l.Cim, out _)))).OrderByDescending(x => x.Vreme).FirstOrDefault()) : null;
                if (digitalni != null && (raniji == null || raniji.Digitalni))
                {
                    l.DosijeVeza = digitalni.Oznaka; l.OverenaVerzija = true;
                    l.Nalazi.RemoveAll(n => !n.SamoInterno && n.Rubrika != "–" && !RubrikeOverene.Contains(n.Rubrika) && n.Pravilo != "KP2");
                    uvodi.Add(en
                        ? "This is the scanned and stamped version of the consignment note already checked on " + digitalni.Vreme.ToString("dd.MM.yyyy") + " (" + digitalni.Oznaka + ", digital). Only what is new is checked: stamp (box 58a), box 62 and box 29."
                        : "Ovo je skenirana i overena verzija tovarnog lista koji je već proveren " + digitalni.Vreme.ToString("dd.MM.yyyy") + " (" + digitalni.Oznaka + ", digitalni). Proverava se samo ono što je novo: pečat (r58a), r62 i r29.");
                    continue;
                }
                if (raniji != null) l.DosijeVeza = raniji.Oznaka;
                if (raniji == null || raniji.Otisak == Ponavljanja.Otisak(l.Cim)) continue;
                var sada = l.Nalazi.Where(n => n.Tezina == Tezina.Greska && !n.SamoInterno).Select(n => n.Rubrika).Where(x => x != "–").Distinct().ToList();
                var pre = raniji.Nalazi.Select(x => x.Split('|').Last()).Where(x => x != "–").Distinct().ToList();
                var ispravljeno = pre.Where(x => !sada.Contains(x)).ToList();
                var ostalo = pre.Where(x => sada.Contains(x)).ToList();
                // v3.7.0 (N50): raniji izveštaj je imao greške, a nijedna nije ispravljena – isti list, drugi izveštaj pošiljaocu se ne šalje
                // code-review 3.7.0 (R-L626, otvoreno): nova greška koje ranije nije bilo se NE izuzima – 4442 je starija verzija lista (bez r57), pa je KP57
                // „nova“, a N50 kaže da isti list ne daje drugi izveštaj; odluka korisnika u IZVESTAJ_v3.7.0
                if (pre.Count > 0 && ispravljeno.Count == 0) bezIspravki++;
                string Lista(List<string> x) => x.Count == 0 ? (en ? "none" : "ništa") : string.Join(", ", Sortiraj(x).Select(y => "r" + y));
                uvodi.Add(en
                    ? "This is a new version of the consignment note of " + raniji.Vreme.ToString("dd.MM.yyyy") + ". Corrected: " + Lista(ispravljeno) + ". Still not corrected: " + Lista(ostalo) + "."
                    : "Ovo je nova verzija tovarnog lista od " + raniji.Vreme.ToString("dd.MM.yyyy") + ". Ispravljeno: " + Lista(ispravljeno) + ". Ostalo neispravljeno: " + Lista(ostalo) + ".");
            }
            if (uvodi.Count > 0) r.UvodDosijea = string.Join(Environment.NewLine, uvodi.Distinct());
            r.NovaVerzijaBezIspravki = listova > 0 && bezIspravki == listova;
        }

        /// <summary>r62 kao cifre kada je pročitana cela (zemlja 2, stanica ≥ 5, preduzeće 4, broj ≥ 5) i pouzdana; inače prazno.</summary>
        internal static string R62Cifre(CimList c)
        {
            var r = c?.R62;
            if (r == null || r.NepouzdanaZaOdluke) return "";
            string C(string s) => Regex.Replace(s ?? "", @"\D", "");
            return C(r.Zemlja).Length == 2 && C(r.Stanica).Length >= 5 && C(r.Preduzece).Length == 4 && C(r.Broj).Length >= 5 ? C(r.Zemlja) + C(r.Stanica) + C(r.Preduzece) + C(r.Broj) : "";
        }

        private static List<string> KolaLista(CimList c) =>
            (c?.R18?.Stavke ?? new List<SifraTekst>()).Select(x => Regex.Replace((x.Sifra ?? "") + (x.Tekst ?? ""), @"\D", "")).Where(x => x.Length == 12).Distinct().ToList();

        /// <summary>
        /// v3.3.0 (A2): da li je list <paramref name="c"/> isti tovarni list kao raniji zapis dosijea. Isti r62 → da; različit r62 → ne. Kada r62 nije
        /// čitljiva na jednom od njih: moraju se slagati otpravna, uputna, pošiljalac i primalac, i bar jedno od: broj kola, ista kola, datum r29.
        /// </summary>
        internal static bool IstiListPoSadrzaju(ListZapis x, CimList c, out string zasto)
        {
            zasto = "";
            if (x == null || c == null) { zasto = "nema podataka"; return false; }
            var r62 = R62Cifre(c);
            if (r62.Length > 0 && (x.R62 ?? "").Length > 0) { zasto = r62 == x.R62 ? "isti r62" : "različit r62"; return r62 == x.R62; }
            bool Isto(string a, string b) => !string.IsNullOrWhiteSpace(a) && !string.IsNullOrWhiteSpace(b) && (a == b || Cit7Provera.Slicno(a, b));
            var otp = N(Motor.RubrikaLista(c, "16")?.Tekst); var up = N(Motor.RubrikaLista(c, "10")?.Tekst);
            var pos = N(c.R1?.Naziv); var prim = N(c.R4?.Naziv);
            if (!(Isto(otp, x.Otpravna) && Isto(up, x.Uputna) && Isto(pos, x.Posiljalac) && Isto(prim, x.Primalac))) { zasto = "otpravna, uputna, pošiljalac ili primalac se ne slažu"; return false; }
            var kola = KolaLista(c);
            var bk = kola.Count;
            if (bk > 0 && x.BrojKola > 0 && bk == x.BrojKola) { zasto = "isti broj kola"; return true; }
            if (kola.Count > 0 && (x.Kola?.Count ?? 0) > 0 && kola.Intersect(x.Kola).Count() * 2 >= Math.Min(kola.Count, x.Kola.Count)) { zasto = "ista kola"; return true; }
            if (!string.IsNullOrEmpty(c.R29?.Datum) && c.R29.Datum == x.Datum29) { zasto = "isti datum r29"; return true; }
            zasto = "nema potvrde (broj kola, kola, datum r29)";
            return false;
        }

        private static IEnumerable<string> Sortiraj(IEnumerable<string> rubrike) =>
            rubrike.OrderBy(x => int.TryParse(Regex.Match(x, @"^\d+").Value, out var b) ? b : 999).ThenBy(x => x, StringComparer.Ordinal);
    }
}
