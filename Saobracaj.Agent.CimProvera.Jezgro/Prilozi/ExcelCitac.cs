using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExcelDataReader;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Agent.CimProvera.Pravila;
using Saobracaj.Common.Text;

namespace Saobracaj.Agent.CimProvera.Prilozi
{
    /// <summary>
    /// Excel (spisak kola CIT 23, tabela MRN) se čita direktno iz fajla: brojevi kola (12 cifara), UTI (ISO 6346), MRN,
    /// RID kolona, identifikacija pošiljke i oznaka KP. Interni obrasci KP (K-200, KOL-65, teretnica) i najave se
    /// prepoznaju po imenu fajla. Ista analiza redova (<see cref="AnalizaRedova"/>) koristi se i za spisak kola iz PDF-a/OCR-a.
    /// </summary>
    internal static class ExcelCitac
    {
        static ExcelCitac()
        {
            System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        }

        private static readonly string[] InterniKljucevi = { "k200", "k-200", "kol65", "kol-65", "teretnica", "propratnica" };

        /// <summary>Vrsta po imenu fajla (interni obrasci KP, najava) ili null.</summary>
        /// <summary>
        /// v3.3.8 (W1, UID 2885 / 2912 „CIM instrukci… Smederevo- Eperjeske KP.xlsx“): instrukcija / nalog KP-u za ispostavljanje tovarnog lista nije tovarni list –
        /// ne proverava se po rubrikama, ništa ne ide pošiljaocu, ne otvara posao bez kola (INTERNO). Višejezično, po imenu fajla ili naslovu.
        /// </summary>
        internal static bool InstrukcijaZaCim(string tekst)
        {
            var t = " " + TekstUtil.Kljuc(tekst ?? "") + " ";
            return Regex.IsMatch(t, @"(?<!\p{L})(?:(?:cim|cuv)\s*-?\s*(?:instrukc|instukc|intrukc|istrukc|instrukt|utasitas)\p{L}*|(?:instrukc|instukc|intrukc|istrukc)\p{L}*\s+(?:za\s+)?(?:cim|cuv|ispostavlj\p{L}*|izdavanj\p{L}*)|(?:cim|cuv)\s+instructions?|instructions?\s+(?:for\s+)?(?:the\s+)?(?:cim|cuv|consignment\s+note)|versandauftrag|frachtbriefdaten|frachtbrief\s*-?\s*(?:auftrag|anweisung)|cim\s*-?\s*(?:auftrag|anweisung)|uputstv\p{L}*\s+za\s+(?:cim|ispostavlj\p{L}*)|upute?\s+za\s+cim|instrukcje\s+(?:do\s+)?(?:listu\s+przewozowego\s+)?cim|pokyny\s+(?:k|pro)\s+cim)(?!\p{L})");
        }

        internal static string TipPoImenu(string naziv)
        {
            // v3.3.8 (W1): instrukcija za CIM po imenu fajla – uputstvo (pre najave: „Instrukcije … najava“ je i dalje instrukcija)
            if (InstrukcijaZaCim(Path.GetFileNameWithoutExtension(naziv ?? ""))) return TipDokumenta.Uputstvo;
            var ime = TekstUtil.Kljuc(Path.GetFileNameWithoutExtension(naziv ?? "")).Replace(" ", "");
            if (InterniKljucevi.Any(k => ime.Contains(k.Replace("-", "")))) return TipDokumenta.Interni;
            var putanja = TekstUtil.Kljuc(naziv ?? "");
            if (new[] { "najava", "наява", "announcement", "avizo", "avis " }.Any(k => putanja.Contains(k))) return TipDokumenta.Najava;
            return null;
        }

        public static List<Dokument> Procitaj(Prilog p, PraviloKp kp)
        {
            var tip = TipPoImenu(p.Naziv);
            List<string[]> redovi = null;
            try { redovi = VidljiviRedovi(p.Sadrzaj).Select(SpojeniBrojKola).ToList(); } catch when (tip != null) { }
            // v3.8.4 (A2, UID 5318 „4794.xlsx“): zahtev / odgovor za OM broj po sadržaju – pre svih drugih pravila, bez obzira na ime fajla
            if (redovi != null && ObrazacOmCitac.Procitaj(redovi) is ObrazacOm om)
                return new List<Dokument> { new Dokument { Tip = TipDokumenta.ZahtevOm, Strane = { 1 }, Opis = om.Opis(), Fajl = p.Naziv, Izvor = "excel", Om = om } };
            // v3.3.11 (A5, UID 2278 / 3263 / 3326 „Novi Sad - Herne plan week 50 UPD 3.xlsx“): nedeljni plan šatla je najava više vozova (ranije „ostalo“)
            if (redovi != null && tip != TipDokumenta.Uputstvo && NedeljniPlanCitac.Procitaj(redovi) is PlanNedelje plan)
                return new List<Dokument> { new Dokument { Tip = TipDokumenta.Najava, Strane = { 1 }, Opis = plan.Opis, Fajl = p.Naziv, Izvor = "excel", Plan = plan } };
            // v3.3.2 (E2, UID 1698 „Copy of LOGRAIL KP.xlsx“: „NAJAVA VLAKA / train announcement“): najava voza po sadržaju
            if (redovi != null && tip == null && NajavaPoSadrzaju(redovi))
                return new List<Dokument> { new Dokument { Tip = TipDokumenta.Najava, Strane = { 1 }, Opis = "najava voza (po sadržaju: " + NajavaOpis(redovi) + ")", Fajl = p.Naziv, Izvor = "excel",
                    TekstNajave = TekstNajave(redovi) } };
            // v3.3.2 (A, C1, E1): K-200 / KOL-65 / teretnica sa kolima su spisak kola (sadržaj ima prednost nad imenom fajla); interni obrazac je samo bez kola
            if (tip == TipDokumenta.Interni && redovi != null)
            {
                var a = AnalizaRedova(redovi, kp, p.Naziv, "excel", "Excel");
                var sp = a.FirstOrDefault(x => x.Tip == TipDokumenta.SpisakKola);
                if (sp != null)
                {
                    sp.Spisak[0].InterniObrazacKp = true;
                    sp.Opis = "spisak kola (" + (Regex.IsMatch(TekstUtil.Kljuc(p.Naziv ?? ""), @"kol ?-?65") ? "KOL-65" : Regex.IsMatch(TekstUtil.Kljuc(p.Naziv ?? ""), @"k ?-?200") ? "K-200" : "teretnica") + ", Excel, " + sp.Spisak[0].Kola.Count + " kola)";
                    return a;
                }
            }
            if (tip == TipDokumenta.Uputstvo)
                return new List<Dokument> { new Dokument { Tip = tip, Strane = { 1 }, Opis = OpisInstrukcije, Fajl = p.Naziv, Izvor = "excel" } };
            if (tip != null)
                return new List<Dokument> { new Dokument { Tip = tip, Strane = { 1 }, Opis = tip == TipDokumenta.Interni ? "interni obrazac KP (po imenu fajla)" : "najava (po imenu fajla)", Fajl = p.Naziv, Izvor = "excel",
                    // registar R-L217 (UID 1732 HŽ „Kopija Nova najava KP.xlsx“): i najava prepoznata po imenu nosi tekst (događaj predaje, dužina voza)
                    TekstNajave = tip == TipDokumenta.Najava && redovi != null ? TekstNajave(redovi) : "" } };
            return AnalizaRedova(redovi, kp, p.Naziv, "excel", "Excel");
        }

        /// <summary>v3.3.8 (W1): opis dokumenta instrukcije za CIM (UpisUBazu ga prepoznaje za INTERNO).</summary>
        internal const string OpisInstrukcije = "instrukcija za CIM (nalog za ispostavljanje tovarnog lista – nije tovarni list)";

        /// <summary>v3.3.2 (E2): tekst najave – redovi „natpis | vrednost“ (prvih 80 redova).</summary>
        private static string TekstNajave(List<string[]> redovi) =>
            string.Join("\n", redovi.Take(80).Select(r => string.Join(" | ", r.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()))).Where(x => x.Length > 0));

        /// <summary>v3.3.2 (E2): najava voza partnera po sadržaju („NAJAVA VLAKA“, „train announcement“, „Zugankündigung“…), bez brojeva kola u tabeli.</summary>
        internal static bool NajavaPoSadrzaju(List<string[]> redovi)
        {
            var t = TekstUtil.Kljuc(string.Join(" ", redovi.Take(40).SelectMany(r => r)));
            return Regex.IsMatch(t, @"\b(najava vlaka|najava voza|train announcement|announcement of (the )?train|zugankundigung|avizare tren)\b");
        }

        private static string NajavaOpis(List<string[]> redovi)
        {
            var t = string.Join(" | ", redovi.Take(40).Select(r => string.Join(" ", r.Where(c => !string.IsNullOrWhiteSpace(c)))).Where(x => x.Length > 0));
            return t.Length > 200 ? t.Substring(0, 200) + "…" : t;
        }

        /// <summary>v3.8.4 (C8): posle ovoliko praznih redova zaredom list je završen (Excel zna da „produži“ list do reda 1.048.576).</summary>
        internal const int MaxPraznihRedova = 2000;

        /// <summary>
        /// v3.1 (3.0.6 tačka 4.2, UID 040 „CIT23 NHM 1001 Carpinis (public) - Busca.xlsm“: skriveni listovi „DB“ (1 962 kola) i „Foglio1“ (1 647 kola)
        /// dali su „1823 prazna kola“; UID 013 – 31 umesto 27 kola): čitaju se samo VIDLJIVI listovi i vidljivi redovi. Ako bi svi redovi lista bili
        /// „skriveni“ (format bez visine reda), filter po redu se ne primenjuje.
        /// </summary>
        internal static List<string[]> VidljiviRedovi(byte[] sadrzaj)
        {
            var listovi = new List<List<string[]>>();
            using (var reader = ExcelReaderFactory.CreateReader(new MemoryStream(sadrzaj)))
                do
                {
                    var stanje = (reader.VisibleState ?? "visible").ToLowerInvariant();
                    var list = new List<(string[] red, bool skriven)>();
                    var praznih = 0;
                    while (reader.Read())
                    {
                        if (stanje != "visible") break;
                        // v3.2.5 (E3 tačka 1, UID 1111 „Trains program KP“: opseg A1:XFD4811 – 16 384 kolone × 4 800 redova formatiranih praznih ćelija,
                        // 12,5 min): red se čita samo do poslednje ćelije sa vrednošću; prazne ćelije posle nje se ne prave (bez gubitka podataka)
                        var n = reader.FieldCount;
                        string[] celije = null;
                        var poslednja = -1;
                        for (int i = 0; i < n; i++)
                        {
                            var v = reader.GetValue(i);
                            if (v == null || v is DBNull) continue;
                            var s = FormatCelije.Tekst(reader, i, v);
                            if (s.Length == 0) continue;
                            if (celije == null) celije = new string[Math.Min(n, 256)];
                            if (i >= celije.Length) Array.Resize(ref celije, Math.Min(n, Math.Max(i + 1, celije.Length * 2)));
                            celije[i] = s; poslednja = i;
                        }
                        // v3.8.4 (C8, UID 5307 / 5318 – obrazac za OM broj sa zalutalom ćelijom u redu 1.048.576: 3 min po mailu)
                        praznih = poslednja < 0 ? praznih + 1 : 0;
                        if (praznih > MaxPraznihRedova) break;
                        var red = new string[poslednja + 1];
                        for (int i = 0; i <= poslednja; i++) red[i] = celije[i] ?? "";
                        bool skriven;
                        try { skriven = reader.RowHeight <= 0; } catch { skriven = false; }
                        list.Add((red, skriven));
                    }
                    var filtriraj = list.Any(x => !x.skriven);
                    listovi.Add(list.Where(x => !filtriraj || !x.skriven).Select(x => x.red).ToList());
                } while (reader.NextResult());
            return IzaberiListove(listovi).SelectMany(x => x).ToList();
        }

        /// <summary>
        /// v3.3.13 (B1, UID 3645 „CIT 23.xls“ → posao 2231: 64 kola = list „CIT 23“ (34 kola, Ukupno 719,06) + pomoćni list bez ijednog natpisa
        /// (30 drugih kola, samo broj i tara)): kada bar jedan list ima zaglavlje spiska (CIT 23 / Spisak kola / Wagenliste…) i kola, list koji nema
        /// nijedan natpis (samo brojevi) se ne čita – nije deo spiska. Listovi sa natpisima se čitaju kao i ranije (svi).
        /// </summary>
        internal static List<List<string[]>> IzaberiListove(List<List<string[]>> listovi)
        {
            if (listovi.Count < 2) return listovi;
            bool ImaKola(List<string[]> l) => l.Any(r => r.Any(c => Regex.IsMatch(c ?? "", @"^\s*\d{2}\s?\d{2}\s?\d{4}\s?\d{3}\s?-?\s?\d\s*$")));
            bool ImaNatpis(List<string[]> l) => l.Any(r => r.Any(c => Regex.IsMatch(c ?? "", @"\p{L}{3,}")));
            bool ImaZaglavljeSpiska(List<string[]> l)
            {
                var t = TekstUtil.Kljuc(string.Join(" ", l.Take(40).SelectMany(r => r)));
                return SpisakKljucevi.Any(k => t.Contains(TekstUtil.Kljuc(k)));
            }
            if (!listovi.Any(l => ImaKola(l) && ImaZaglavljeSpiska(l))) return listovi;
            return listovi.Where(l => !(ImaKola(l) && !ImaNatpis(l))).ToList();
        }

        /// <summary>
        /// Broj kola upisan u pet susednih ćelija (UIC: 2 | 2 | 4 | 3 | 1, npr. „37 | 84 | 4956 | 011 | 9“, HSL Wagenliste):
        /// spojeni 12-cifreni broj se dodaje kao nova ćelija reda.
        /// </summary>
        internal static string[] SpojeniBrojKola(string[] red)
        {
            var dodati = new List<string>();
            for (int i = 0; i + 4 < red.Length; i++)
                if (Regex.IsMatch(red[i], @"^\d{2}$") && Regex.IsMatch(red[i + 1], @"^\d{2}$") && Regex.IsMatch(red[i + 2], @"^\d{4}$") && Regex.IsMatch(red[i + 3], @"^\d{3}$") && Regex.IsMatch(red[i + 4], @"^\d$"))
                { dodati.Add(red[i] + red[i + 1] + red[i + 2] + red[i + 3] + red[i + 4]); i += 4; }
            return dodati.Count == 0 ? red : red.Concat(dodati).ToArray();
        }

        private static readonly Regex MrnRx = new Regex(@"\b\d{2}[A-Z]{2}[A-Z0-9]{14}\b", RegexOptions.Compiled);
        private static readonly Regex UtiRx = new Regex(@"\b[A-Z]{3}[UJZ]\s?-?\d{6}\s?-?\d\b", RegexOptions.Compiled);
        private static readonly Regex R62Rx = new Regex(@"\b(\d{2})\s*[-/ ]\s*(\d{5,7})\s*[-/ ]\s*(\d{4})\s*[-/ ]\s*(\d{5}\s*-?\s*\d)\b", RegexOptions.Compiled);
        internal static readonly string[] SpisakKljucevi =
            { "cit 23", "cit23", "cit-23", "spisak kola", "wagon list", "list of wagons", "wagenliste", "liste des wagons", "vagon listesi", "списак кола", "vykaz vozu" };

        /// <summary>
        /// Na spisku je upisana masa kola: kolona/natpis mase (bruto, neto, tara, masa, Gewicht, weight, poids, tömeg, kg) i bar jedan
        /// red sa brojem mase (3–6 cifara, ili sa decimalama/„t“/„kg“).
        /// </summary>
        /// <summary>
        /// v2.8.2: zbir masa sa spiska kola po kolonama „Tara“ / „Neto (Masa inc.)“ / „Bruto“ – samo vrste sa brojem kola.
        /// Vrednosti ispod 200 su u tonama (preračunavaju se u kg). null kada kolone nema ili u njoj nema nijednog broja.
        /// </summary>
        internal static (double? tara, double? neto, double? bruto) MaseKolona(List<string[]> redovi, Func<string, string> brojKola)
        {
            // red zaglavlja: bar dve kolone mase, ili kolona mase uz kolonu broja kola (rum. „Tara“ sama u zaglavlju lista znači „zemlja“)
            int kT = -1, kN = -1, kB = -1;
            foreach (var r in redovi)
            {
                int t0 = -1, n0 = -1, b0 = -1; var kola = false;
                for (int i = 0; i < r.Length; i++)
                {
                    var c = TekstUtil.Kljuc(r[i] ?? "");
                    if (t0 < 0 && Regex.IsMatch(c, @"^(tara|tare|tara vg|tara kola|eigengewicht)\b")) t0 = i;
                    else if (n0 < 0 && Regex.IsMatch(c, @"^(neto|netto|net|masa inc|masa incarcaturii|masa robe|weight of goods|ladegewicht)\b")) n0 = i;
                    else if (b0 < 0 && Regex.IsMatch(c, @"^(bruto|brutto|gross|masa bruta|bruttogewicht)\b")) b0 = i;
                    if (Regex.IsMatch(c, @"\b(vagon|vagona|wagon|wagen|kola|nr vagon|wagon no|wagen nr)\b")) kola = true;
                }
                var broj = (t0 >= 0 ? 1 : 0) + (n0 >= 0 ? 1 : 0) + (b0 >= 0 ? 1 : 0);
                if (broj >= 2 || (broj == 1 && kola)) { kT = t0; kN = n0; kB = b0; break; }
            }
            double? Zbir(int k)
            {
                if (k < 0) return null;
                double s = 0; int n = 0; double max = 0;
                foreach (var r in redovi.Where(x => x.Any(c => brojKola(c) != null)))
                {
                    if (k >= r.Length) continue;
                    var t = Regex.Replace(r[k] ?? "", @"\s", "").Replace(",", ".");
                    if (!double.TryParse(t, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) || v <= 0) continue;
                    s += v; n++; max = Math.Max(max, v);
                }
                if (n == 0) return null;
                return max < 200 ? Math.Round(s * 1000) : Math.Round(s);
            }
            return (Zbir(kT), Zbir(kN), Zbir(kB));
        }

        internal static bool MasaNaSpisku(IEnumerable<string> redovi)
        {
            var lista = redovi.Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
            var natpis = lista.Any(r => Regex.IsMatch(r, @"(?<!\p{L})(bruto|brutto|gross|neto|netto|net|tara|tare|masa|mase|težina|tezina|gewicht|weight|poids|t[öo]meg|kg)(?!\p{L})", RegexOptions.IgnoreCase));
            var broj = lista.Count(r => Regex.IsMatch(r, @"(?<![\d.,])\d{1,3}(?:[.,]\d{1,3})\s*(?:t|kg)?(?![\d.,])|(?<![\d.,])\d{4,6}\s*kg\b|(?<![\d.,/-])\d{4,5}(?![\d.,/-])", RegexOptions.IgnoreCase));
            return natpis && broj >= 1;
        }

        /// <summary>Spisak kola i/ili tabela MRN iz redova tabele (ćelije). Izvor: "excel" ili "tekst"/"ocr".</summary>
        internal static List<Dokument> AnalizaRedova(List<string[]> redovi, PraviloKp kp, string fajl, string izvor, string opisIzvora, double pouzdanost = 0.9)
        {
            var rez = new List<Dokument>();
            var spisak = new SpisakKola();
            var carinski = new CarinskiPodaci();
            bool kljucSpiska = false;
            var sviTekstovi = new List<string>();
            int ridKolona = -1;
            // v3.2.4 (A1/A3, ID 1650 CIT 23 .xlsm: kolona „NHM-ova sifra / NHM Code“ sa šiframa od 4 cifre „1001“): kolona NHM po zaglavlju
            int nhmKolona = -1;
            // v3.3.2 (C1, K-200 / KOL-65: kolona „Dokument“ 250110 je broj otpravljanja, ne NHM; „COD“ 100300 je NHM)
            int dokKolona = -1, codKolona = -1;
            // v2.9.0: red (ćelije) u kome su kola prvi put navedena – vrednosti po kolima za teretnicu
            var redKola = new Dictionary<string, string[]>();
            // v3.0.2 (HSL HER-SAD 80): broj kola koji se ponavlja u mnogo redova (kolona „poslednja kola“ / Zugschluss u svakom redu) nije broj
            // kola tog reda – red pripada svojim kolima
            var redovaPoBroju = redovi.SelectMany(r => r.Select(BrojKola).Where(x => x != null).Distinct()).GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());

            foreach (var celije in redovi)
            {
                var red = string.Join(" | ", celije.Where(c => c.Length > 0));
                if (red.Length == 0) continue;
                sviTekstovi.Add(red);
                var redKljuc = TekstUtil.Kljuc(red);
                if (SpisakKljucevi.Any(k => redKljuc.Contains(TekstUtil.Kljuc(k)))) kljucSpiska = true;

                for (int i = 0; i < celije.Length; i++)
                    if (ridKolona < 0 && Regex.IsMatch(celije[i], @"^\s*RID\b", RegexOptions.IgnoreCase)) ridKolona = i;
                for (int i = 0; i < celije.Length; i++)
                    if (nhmKolona < 0 && (celije[i] ?? "").Length <= 60 && Regex.IsMatch(celije[i] ?? "", @"(?i)\bNHM\b") && !Regex.IsMatch(celije[i] ?? "", @"\d{4}")) nhmKolona = i;
                if (!celije.Any(c => BrojKola(c) != null))
                    for (int i = 0; i < celije.Length; i++)
                    {
                        var hk = TekstUtil.Kljuc(celije[i] ?? "").Trim();
                        if (dokKolona < 0 && Regex.IsMatch(hk, @"^(dokument|document)\b|^(dok|broj dokumenta|br\.? dok\w*)$")) dokKolona = i;   // v3.3.13 (B4, K200 „Dokument Neto“)
                        if (codKolona < 0 && Regex.IsMatch(hk, @"^(cod|kod|code|nhm kod|sifra robe)$")) codKolona = i;
                    }

                var kola = celije.Select(BrojKola).Where(x => x != null).Distinct().ToList();
                if (kola.Count > 1 && kola.Any(x => redovaPoBroju[x] <= 3)) kola = kola.Where(x => redovaPoBroju[x] <= 3).ToList();
                var uti = UtiRx.Matches(red).Cast<Match>().Select(m => Regex.Replace(m.Value, @"[\s-]", "")).Distinct().ToList();
                var mrn = MrnRx.Matches(red.ToUpperInvariant()).Cast<Match>().Select(m => m.Value).Distinct().ToList();
                // v2.9.1: NHM tovarne jedinice (red prikolice/kontejnera, i u redu kola)
                if ((uti.Count > 0 || celije.Any(c => Regex.IsMatch((c ?? "").Trim(), @"^[A-Z]{4}\s?\d{6,7}$"))) && celije.FirstOrDefault(c => Regex.IsMatch(c ?? "", @"^\d{6}$") && !c.StartsWith("0") && BrojKola(c) == null) is string nhmJ) spisak.NhmJedinica.Add(nhmJ);

                foreach (var m in mrn)
                {
                    if (!carinski.Mrn.Contains(m)) carinski.Mrn.Add(m);
                    var uz = uti.FirstOrDefault() ?? kola.FirstOrDefault();
                    if (uz != null) carinski.MrnPoUti.Add(new Mrn { Broj = m, Uz = uz });
                }
                foreach (var k in kola)
                {
                    // v3.0.1 (HSL Wagenliste HER-SAD 81: red zaglavlja „1_2 | 3_4 | … | 35 80 4956 491 - 9“ pre reda prvih kola): ista kola u više
                    // redova – vrednosti po kolima iz reda sa više brojčanih ćelija (pravi red kola), ne iz zaglavlja („bez tare 1 kola“)
                    if (spisak.Kola.Any(x => x.Broj == k))
                    {
                        int Brojeva(string[] r) => r.Count(c => Regex.IsMatch((c ?? "").Trim(), @"^\d+([.,]\d+)?$"));
                        // samo red zaglavlja (najviše dve brojčane ćelije, HSL: „427“, „12“) se zamenjuje – više redova istih kola (jedinica po redu,
                        // drugi listovi radne sveske sa nulama, SAD-HER 80) ostaju kao ranije
                        if (redKola.TryGetValue(k, out var stari) && Brojeva(stari) <= 2 && Brojeva(celije) >= Brojeva(stari) + 3) redKola[k] = celije;
                        continue;
                    }
                    var stavka = new KolaNaSpisku { Broj = k, Uti = uti, Mrn = mrn };
                    if (ridKolona >= 0 && ridKolona < celije.Length)
                        stavka.Rid = Regex.IsMatch(celije[ridKolona], @"^(x|х|da|yes|ja|oui)$", RegexOptions.IgnoreCase);
                    // v3.3.11 (F9, GG060/GG061 – VRNP 1274 na 3616/3966/2248/2249): spisak sa izričitom kolonom „NHM“ – „Kod“ je šifra stanice (127407), a ni
                    // prvi šestocifreni broj reda nije NHM; NHM samo iz kolone NHM (ili oznake „NHM …“ u ćeliji)
                    var nhm = nhmKolona >= 0 ? null : codKolona >= 0 && codKolona < celije.Length && Regex.IsMatch((celije[codKolona] ?? "").Trim(), @"^\d{4}(\d{2}){0,2}$") && !celije[codKolona].Trim().StartsWith("0") ? celije[codKolona].Trim()
                        : celije.Where((c, ci) => ci != dokKolona).FirstOrDefault(c => Regex.IsMatch(c, @"^\d{6}$") && !c.StartsWith("0") && BrojKola(c) == null);
                    // "Fly ashes, NHM 2620" / "NHM: 2620 00": šifra uz oznaku NHM (i kada nema 6 cifara – proverava X29)
                    if (nhm == null)
                        nhm = celije.Select(c => Regex.Match(c, @"\b(?:NHM|HS|NHM-?code)\b\W{0,3}(\d{2}(?:[ .]?\d{2}){1,3})(?![\d.,])", RegexOptions.IgnoreCase))
                            .Where(m => m.Success).Select(m => Regex.Replace(m.Groups[1].Value, @"[ .]", "")).FirstOrDefault();
                    if (nhm == null && nhmKolona >= 0 && nhmKolona < celije.Length && Regex.IsMatch((celije[nhmKolona] ?? "").Trim(), @"^\d{4}(\d{2}){0,2}$") && !celije[nhmKolona].Trim().StartsWith("0"))
                        nhm = celije[nhmKolona].Trim();
                    if (nhm != null) { stavka.Nhm = nhm; stavka.Prazna = nhm.StartsWith("9921") || nhm.StartsWith("9922"); }
                    // v2.8.1: kola označena kao prazna u svojoj vrsti („Empty“, „Leer“, „prazna“, rum. „gol“)
                    // v3.0: „EMPTY“ u redu sa tovarnim jedinicama (kontejner/prikolica) opisuje praznu jedinicu, ne kola – kola su natovarena
                    // (intermodal SAD-HER 80: kola 3580 4992 301-6 sa dva prazna kontejnera)
                    var imaJedinice = uti.Count > 0 || celije.Any(c => Regex.IsMatch((c ?? "").Trim(), @"^[A-Z]{4}\s?\d{6,7}$"));
                    if (!imaJedinice && celije.Any(c => Regex.IsMatch(c.Trim(), @"^(empty|leer|leere?|prazn[ao]?|gol|goale|vide|[üu]res|pra)$", RegexOptions.IgnoreCase))) stavka.Prazna = true;
                    // v3.3.2 (C1): K-200 / KOL-65 „tov/pra“ – TOV = natovarena kola
                    if (celije.Any(c => Regex.IsMatch((c ?? "").Trim(), @"^tov$", RegexOptions.IgnoreCase))) stavka.Natovarena = true;
                    spisak.Kola.Add(stavka);
                    redKola[k] = celije;
                }
            }
            if (spisak.Kola.Any(k => k.Rid)) spisak.RidOznaka = true;
            try { PodaciPoKolima(redovi, spisak, redKola); ZaglavljeSpiska(redovi, spisak, opisIzvora); }
            catch { /* v2.9.0: podaci za teretnicu su dodatak – greška ne sme da promeni proveru */ }
            PraznaPoZaglavlju(redovi, spisak);

            var sve = string.Join("\n", sviTekstovi);
            spisak.UnBrojevi = Regex.Matches(sve.ToUpperInvariant(), @"\bUN\s?-?(\d{4})\b").Cast<Match>().Select(m => m.Groups[1].Value).Distinct().ToList();
            var r62 = R62Rx.Match(sve);
            if (r62.Success)
                spisak.R62 = new Identifikacija
                {
                    Status = StatusRubrike.Popunjeno, Tekst = r62.Value, Pouzdanost = pouzdanost,
                    Zemlja = r62.Groups[1].Value, Stanica = r62.Groups[2].Value, Preduzece = r62.Groups[3].Value,
                    Broj = Regex.Replace(r62.Groups[4].Value, @"\s", ""),
                };
            spisak.KpNaveden = sviTekstovi.Any(kp.JeKp);
            spisak.MasaUpisana = MasaNaSpisku(sviTekstovi);
            // v2.8.2: zbir masa po kolonama (za upis prave vrednosti u r25 PDF primera)
            var (tara, neto, bruto) = MaseKolona(redovi, BrojKola);
            spisak.TaraKg = tara; spisak.NetoKg = neto; spisak.BrutoKg = bruto;

            if (spisak.Kola.Count > 0 && (kljucSpiska || spisak.Kola.Count >= 2))
                rez.Add(new Dokument { Tip = TipDokumenta.SpisakKola, Strane = { 1 }, Opis = "spisak kola (" + opisIzvora + ", " + spisak.Kola.Count + " kola)", Spisak = { spisak }, Fajl = fajl, Izvor = izvor });
            if (carinski.Mrn.Count > 0)
                rez.Add(new Dokument { Tip = TipDokumenta.TabelaMrn, Strane = { 1 }, Opis = "tabela MRN (" + opisIzvora + ", " + carinski.Mrn.Count + " MRN)", Carinski = { carinski }, Fajl = fajl, Izvor = izvor });
            // v2.8.3: spisak tovarnih jedinica bez kola („Pos. | T2 | SV“, „1;LKWA 0509677“) – oznake UTI (4 slova + 6–7 cifara)
            var jedinica = sviTekstovi.SelectMany(t => Regex.Matches(t ?? "", @"(?<![A-Z])[A-Z]{4}\s?\d{6,7}(?!\d)").Cast<Match>().Select(m => Regex.Replace(m.Value, @"\s", ""))).Distinct().Count();
            if (rez.Count == 0 && jedinica >= 3)
                rez.Add(new Dokument { Tip = TipDokumenta.SpisakJedinica, Strane = { 1 }, Opis = "spisak tovarnih jedinica (" + opisIzvora + ", " + jedinica + " jedinica)", Fajl = fajl, Izvor = izvor });
            if (rez.Count == 0)
                rez.Add(new Dokument { Tip = TipDokumenta.Ostalo, Strane = { 1 }, Opis = opisIzvora + " bez spiska kola i MRN", Fajl = fajl, Izvor = izvor });
            return rez;
        }

        /// <summary>
        /// v3.0 (0a.2): spisak praznih kola po zaglavlju – „empty wagons“ / „leere Wagen“ / „prazna kola“ ili šifra 9921/9922 u redu
        /// zaglavlja (Zmajevo – Kelebia: „Ware | empty wagons | 9922“), kola bez sopstvenog NHM-a i bez mase robe → prazna kola, NHM 9922.
        /// </summary>
        internal static void PraznaPoZaglavlju(List<string[]> redovi, SpisakKola spisak)
        {
            if (spisak.Kola.Count == 0 || spisak.Kola.Any(k => k.Nhm.Length > 0)) return;
            var celije = redovi.Where(r => !r.Any(c => BrojKola(c) != null)).SelectMany(r => r).Select(c => (c ?? "").Trim()).ToList();
            // v3.2.4 (A1, ID 1650: „… weighing of the empty wagons is not permitted“ u uputstvu na listu „Parametri“): oznaka praznih kola je natpis
            // (kratka ćelija), ne reč u rečenici uputstva
            var recima = celije.Where(c => c.Length <= 40).FirstOrDefault(c => Regex.IsMatch(c, @"(?i)\b(empty wagons?|leere wagen|leerwagen|prazn[ai] (kola|vagoni)|vagoane goale|[üu]res kocsik?)\b"));
            var sifrom = celije.FirstOrDefault(c => Regex.IsMatch(c, @"^992[12](00)?$"));
            // samo šifra 9922 u zaglavlju: kola bez mase robe; izričito „empty wagons“: kola su prazna i kada je OCR kolonu tare pročitao kao neto
            if (recima == null && (sifrom == null || spisak.Kola.Any(k => (k.NetoKg ?? 0) > 0))) return;
            var oznaka = sifrom ?? recima;
            foreach (var k in spisak.Kola)
            {
                k.Prazna = true;
                if ((k.NetoKg ?? 0) > 0 && (k.TaraKg == null || Math.Abs(k.NetoKg.Value - (k.BrutoKg ?? k.NetoKg.Value)) < 1))
                {
                    if (k.TaraKg == null) k.TaraKg = k.NetoKg;
                    k.NetoKg = 0;
                }
            }
            if (spisak.NhmZaglavlje.Length == 0) spisak.NhmZaglavlje = Regex.IsMatch(oznaka ?? "", "^9921") ? "992100" : "992200";
        }

        // ------------------------------------------------------------------------------------------- v2.9.0: podaci po kolima

        // v2.9.1 (5.1, 5.2): kolone kola imaju prednost nad kolonama tovarnih jedinica („Tara vagona“ pre „Tara“ prikolice, „Wg.Ladung“
        // pre „Netto“, „Ukupna težina“ pre „Brutto“); CER „Súly (t) – Saját / Rakomány / Elegy“, PSP „Tara vg. / Masa inc. / Masa brută“
        private static readonly (string polje, Regex rx)[] PrednostKola =
        {
            ("tara", new Regex(@"^(tara vagona|tara vg|tara kola|eigengewicht|sajat|v ?\.? ?dara|vagon dara|wagen ?tare|wagen ?tara|wagon ?tare|wagon ?tara)\b", RegexOptions.Compiled)),
            ("neto", new Regex(@"^(wg ?\.? ?ladung|ladung|gewicht der ladung|rakomany|masa inc|ware ?gewicht|warengewicht|masa marfii)\b", RegexOptions.Compiled)),
            ("bruto", new Regex(@"^(ukupna tezina|gesamt ?-? ?gewicht|gesamt|elegy|masa bruta)\b", RegexOptions.Compiled)),
        };

        private static readonly (string polje, Regex rx)[] KoloneKola =
        {
            ("rb", new Regex(@"^(rbr|rb|r br|redni broj|red br|no|nr|pos|lfd nr|lfn|br|sira|#)\.?$", RegexOptions.Compiled)),
            ("tara", new Regex(@"^(tara|tare|dara|tara vg|tara kola|tara vagona|eigengewicht|sajat)\b", RegexOptions.Compiled)),
            ("neto", new Regex(@"^(neto|netto|nett|net|masa inc|masa incarcaturii|masa robe|masa tereta|weight of goods|goods weight|ladegewicht|wg ?\.? ?ladung|ladung|gewicht der ladung|rakomany)\b", RegexOptions.Compiled)),
            ("bruto", new Regex(@"^(bruto|brutto|br ?\.? ?gew|btto|gross|masa bruta|bruttogewicht|ukupna masa|ukupna tezina|gesamt|elegy|brut|toplam)\b", RegexOptions.Compiled)),
            ("osovine", new Regex(@"^(bros|br os|br\. os|broj osovina|osovin\w*|axles?|achsen?|achsz\w*|nb essieux|os|nr osii|tsz|tengely\w*)\b", RegexOptions.Compiled)),
            ("duzina", new Regex(@"^(duzina|duz|length|lup|lange|laenge|luep|lange uber puffer|lungime|hossz)\b", RegexOptions.Compiled)),
            ("serija", new Regex(@"^(serija|series|gattung|type|tip|vrsta kola|kategorija|wagon type|typ)\b", RegexOptions.Compiled)),
            ("napomena", new Regex(@"^(napomena|primedba|remarks?|bemerkung\w*|note|notes)\b", RegexOptions.Compiled)),
            ("kemler", new Regex(@"^(kemler|un broj|un nr|un no|un)\b", RegexOptions.Compiled)),
            // v3.3.2 (C1, KOL-65 „Težina“: kod PRA tara, kod TOV bruto po kolima)
            ("tezina", new Regex(@"^(tezina|masa|weight|gewicht)$", RegexOptions.Compiled)),
        };

        /// <summary>
        /// v3.3.7 (K23, 3699 UID 2619 „CIT23 008NISBAR26.xlsx“): spisak „red kola + redovi kontejnera ispod“ sa kolonama Wagon tare, Container tare i Goods weight.
        /// Za svaka kola: tara = Wagon tare; neto = zbir Goods weight + zbir Container tare svih kontejnera na tim kolima (red kola i redovi ispod do sledećih kola);
        /// bruto = tara + neto. Red zbira („Ukupno“) za neto dobija i taru kontejnera (kao r25: 1.309.300 = 1.209.300 + 100.000).
        /// </summary>
        internal static void KontejneriIspodKola(List<string[]> redovi, SpisakKola spisak, Dictionary<string, string[]> redKola, Dictionary<string, int> kol, int iZaglavlja,
                                                 Func<string, double?> broj, double fN)
        {
            if (iZaglavlja < 0 || !kol.TryGetValue("neto", out var iN)) return;
            var hdr = redovi[iZaglavlja];
            var iCt = Enumerable.Range(0, hdr.Length).FirstOrDefault(i => Regex.IsMatch(TekstUtil.Kljuc(hdr[i] ?? "").Trim(), @"^(container ?tare|container ?tara|tara kontejnera|tara tj|tara jedinice)\b"));
            if (iCt <= 0 && !(hdr.Length > 0 && Regex.IsMatch(TekstUtil.Kljuc(hdr[0] ?? "").Trim(), @"^(container ?tare|container ?tara|tara kontejnera)\b"))) return;
            if (!Regex.IsMatch(TekstUtil.Kljuc(hdr[iN] ?? "").Trim(), @"^(goods weight|weight of goods|masa robe)\b")) return;
            var indeks = new Dictionary<string[], int>();
            for (int i = 0; i < redovi.Count; i++) if (!indeks.ContainsKey(redovi[i])) indeks[redovi[i]] = i;
            var poKolima = new List<(KolaNaSpisku k, int red)>();
            foreach (var x in spisak.Kola) if (redKola.TryGetValue(x.Broj, out var r) && indeks.TryGetValue(r, out var ri)) poKolima.Add((x, ri));
            if (poKolima.Count == 0) return;
            var pocetak = new HashSet<int>(poKolima.Select(p => p.red));
            double ukupnoCt = 0;
            foreach (var (k, ri) in poKolima)
            {
                double roba = 0, ct = 0; int jedinica = 0;
                for (int j = ri; j < redovi.Count && (j == ri || !pocetak.Contains(j)); j++)
                {
                    var r = redovi[j];
                    if (j > ri && r.Any(c => BrojKola(c) != null)) break;
                    var g = iN < r.Length ? broj(r[iN]) : null; var t = iCt < r.Length ? broj(r[iCt]) : null;
                    if (!g.HasValue && !t.HasValue) { if (j > ri) break; continue; }
                    if (j > ri && r.Take(Math.Min(r.Length, iCt)).Any(c => Regex.IsMatch(TekstUtil.Kljuc(c ?? ""), @"^(ukupno|total|suma|summe|insgesamt)"))) break;
                    roba += (g ?? 0) * fN; ct += t ?? 0; jedinica++;
                }
                if (jedinica == 0) continue;
                k.NetoKg = Math.Round(roba + ct, 2);
                ukupnoCt += ct;
                if (k.TaraKg.HasValue) k.BrutoKg = Math.Round(k.TaraKg.Value + k.NetoKg.Value, 2);
            }
            // red zbira ispod poslednjih kola (bez broja kola): roba + tara kontejnera = zbir neta po kolima (± 0,5 %) – neto „Ukupno“ (red zbira kolone robe
            // je ranije odbačen kao neverovatan jer se poredi samo sa redovima kola)
            var zbirNeto = spisak.Kola.Sum(x => x.NetoKg ?? 0);
            var posle = poKolima.Max(p => p.red);
            spisak.UkupnoNetoKg = null;
            for (int j = redovi.Count - 1; j > posle && zbirNeto > 0; j--)
            {
                var r = redovi[j];
                if (r.Any(c => BrojKola(c) != null)) break;
                var g = iN < r.Length ? broj(r[iN]) : null; var t = iCt < r.Length ? broj(r[iCt]) : null;
                if (g.HasValue && t.HasValue && Math.Abs(g.Value * fN + t.Value - zbirNeto) <= 0.005 * zbirNeto) { spisak.UkupnoNetoKg = Math.Round(g.Value * fN + t.Value); break; }
            }
        }

        /// <summary>
        /// v2.9.0: vrednosti po kolima iz kolona spiska (red zaglavlja: bar dve prepoznate kolone): tara/neto/bruto (kg; kolona sa
        /// vrednostima ispod 200 je u tonama), broj osovina, dužina (m; vrednosti preko 1000 su u mm, 100–1000 u cm), serija, napomena,
        /// Kemler/UN i redni broj. Kolona koje nema ostaje null.
        /// </summary>
        internal static void PodaciPoKolima(List<string[]> redovi, SpisakKola spisak, Dictionary<string, string[]> redKola)
        {
            if (spisak.Kola.Count == 0) return;
            Dictionary<string, int> kol = null;
            int iZaglavlja = -1;
            Dictionary<string, int> Kolone(string[] r)
            {
                var k = new Dictionary<string, int>();
                for (int i = 0; i < r.Length; i++)
                {
                    var c = TekstUtil.Kljuc(r[i] ?? "").Trim();
                    if (c.Length == 0 || c.Length > 40) continue;
                    foreach (var (polje, rx) in PrednostKola)
                        if (!k.ContainsKey(polje) && rx.IsMatch(c)) k[polje] = i;
                }
                for (int i = 0; i < r.Length; i++)
                {
                    var c = TekstUtil.Kljuc(r[i] ?? "").Trim();
                    if (c.Length == 0 || c.Length > 40) continue;
                    foreach (var (polje, rx) in KoloneKola)
                        if (!k.ContainsKey(polje) && !k.ContainsValue(i) && rx.IsMatch(c)) { k[polje] = i; break; }
                }
                return k;
            }
            for (int ri = 0; ri < redovi.Count; ri++)
            {
                var r = redovi[ri];
                if (r.Any(c => BrojKola(c) != null)) continue;
                var k = Kolone(r);
                if (k.Count < 2) continue;
                // zaglavlje u dva reda (CER: „Súly (t)“ → „Saját | Rakomány | Elegy“): drugi red dopunjuje kolone koje nedostaju
                for (int dj = 1; dj <= 2 && ri + dj < redovi.Count && !redovi[ri + dj].Any(c => BrojKola(c) != null); dj++)
                    foreach (var kv in Kolone(redovi[ri + dj]))
                        if (!k.ContainsKey(kv.Key) || (PrednostKola.Any(x => x.polje == kv.Key && x.rx.IsMatch(TekstUtil.Kljuc(redovi[ri + dj][kv.Value] ?? "").Trim())) && !PrednostKola.Any(x => x.polje == kv.Key && x.rx.IsMatch(TekstUtil.Kljuc(r[k[kv.Key]] ?? "").Trim()))))
                            k[kv.Key] = kv.Value;
                kol = k; iZaglavlja = ri;
                break;
            }
            // v3.0.2 (odluka korisnika 19.11., 3.7): intermodalni spisak – neto iz kolone KOLA (Wg.Ladung / Gewicht der Ladung = masa tovarnih
            // jedinica sa robom, tako da važi Bruto = Neto + Tara kola). „Tara“ i „Brutto“ bez oznake kola su kolone tovarne jedinice (UTI) – ne
            // upisuju se kao tara/bruto kola; „Netto“ jedinice (čista roba) ide samo u napomenu (NetoRobeKg).
            if (kol != null && iZaglavlja >= 0 && kol.TryGetValue("neto", out var ni0))
            {
                string H(int i) => string.Join(" ", Enumerable.Range(iZaglavlja, 3).Where(x => x < redovi.Count).Select(x => i < redovi[x].Length ? redovi[x][i] ?? "" : ""));
                bool Kola(string polje, int i) => PrednostKola.Any(x => x.polje == polje && x.rx.IsMatch(TekstUtil.Kljuc(H(i)).Trim()));
                if (Kola("neto", ni0))
                {
                    if (kol.TryGetValue("tara", out var ti0) && !Kola("tara", ti0)) { kol.Remove("tara"); spisak.TaraJedinicaIzostavljena = true; }
                    if (kol.TryGetValue("bruto", out var bi0) && !Kola("bruto", bi0)) kol.Remove("bruto");
                    var hdr = redovi[iZaglavlja];
                    var ri0 = Enumerable.Range(0, hdr.Length).FirstOrDefault(i => i != ni0 && Regex.IsMatch(TekstUtil.Kljuc(hdr[i] ?? "").Trim(), @"^(netto|neto|net)\b"));
                    if (ri0 > 0 || (hdr.Length > 0 && ri0 == 0 && Regex.IsMatch(TekstUtil.Kljuc(hdr[0] ?? "").Trim(), @"^(netto|neto|net)\b")))
                    {
                        var vrednosti = redovi.Skip(iZaglavlja + 1).Where(r => ri0 < r.Length).Select(r => double.TryParse(Regex.Replace((r[ri0] ?? "").Trim(), @"\s", "").Replace(",", "."), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) && v > 0 ? v : 0).Where(v => v > 0).ToList();
                        if (vrednosti.Count > 0) spisak.NetoRobeKg = vrednosti.Max() < 200 ? vrednosti.Sum() * 1000 : vrednosti.Sum();
                    }
                }
            }
            // CIT 23 (Prilog 4 GLV-TC, „Spisak kola – Wagenliste“): red sa brojevima kolona 1–9 – kolona 6 = neto, 7 = tara, 8 = bruto, 3 = osovine
            var cit23 = redovi.Any(r => r.Any(c => Regex.IsMatch(TekstUtil.Kljuc(c ?? ""), @"spisak kola\s*-?\s*wagenliste|wagenliste|glv\s*-?\s*tc|cit\s*-?\s*23|prilog\s*-?\s*anlage\s*4")));
            foreach (var r in cit23 ? redovi : new List<string[]>())
            {
                var brojevi = new Dictionary<int, int>();
                for (int i = 0; i < r.Length; i++) if (Regex.IsMatch((r[i] ?? "").Trim(), @"^[1-9]$")) { var b = int.Parse(r[i].Trim()); if (!brojevi.ContainsKey(b)) brojevi[b] = i; }
                if (!(brojevi.Count >= 7 && Enumerable.Range(1, 8).All(brojevi.ContainsKey) && Enumerable.Range(1, 7).All(b => brojevi[b] < brojevi[b + 1]))) continue;
                kol = kol ?? new Dictionary<string, int>();
                kol["neto"] = brojevi[6]; kol["tara"] = brojevi[7]; kol["bruto"] = brojevi[8]; kol["osovine"] = brojevi[3]; kol["rb"] = brojevi[1];
                break;
            }
            if (kol == null && !cit23) return;
            kol = kol ?? new Dictionary<string, int>();
            double? Broj(string s)
            {
                var t = Regex.Replace(s ?? "", @"\s", "");
                // „79 747“, „79.747“ (hiljade) i „79,747“ / „79.75“ (decimale): tačka/zarez sa tačno tri cifre posle je razdvajanje hiljada
                if (Regex.IsMatch(t, @"^\d{1,3}([.,]\d{3})+$") && !Regex.IsMatch(t, @"^\d{1,2}[.,]\d{3}$")) t = Regex.Replace(t, @"[.,]", "");
                t = t.Replace(",", ".");
                return double.TryParse(t, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) && v > 0 ? v : (double?)null;
            }
            string Celija(string broj, string polje) => kol.TryGetValue(polje, out var i) && redKola.TryGetValue(broj, out var r) && i < r.Length ? (r[i] ?? "").Trim() : null;
            double? MaxKolone(string polje) => spisak.Kola.Select(x => Broj(Celija(x.Broj, polje))).Where(v => v.HasValue).Select(v => v.Value).DefaultIfEmpty(0).Max();
            double Faktor(string polje) => MaxKolone(polje) is double m && m > 0 && m < 200 ? 1000 : 1;
            var fT = Faktor("tara"); var fN = Faktor("neto"); var fB = Faktor("bruto");
            // v3.3.2 (C1): KOL-65 – red „Ukupno“ po koloni „Težina“
            if (!kol.ContainsKey("tara") && !kol.ContainsKey("neto") && !kol.ContainsKey("bruto") && kol.TryGetValue("tezina", out var tzk))
            { if (spisak.Kola.All(k => k.Prazna)) kol["tara"] = tzk; else if (spisak.Kola.All(k => k.Natovarena)) kol["bruto"] = tzk; fT = Faktor("tara"); fB = Faktor("bruto"); }
            if (Environment.GetEnvironmentVariable("CIMPROVERA_DBG") == "1")
            {
                Console.Error.WriteLine("[dbg spisak] kolone: " + string.Join(", ", kol.Select(x => x.Key + "=" + x.Value)) + "; faktori t/n/b " + fT + "/" + fN + "/" + fB);
                foreach (var r in redovi) Console.Error.WriteLine("[dbg red] " + string.Join(" | ", r.Select((c, i) => i + ":" + c)));
            }
            // v2.9.1: red „Ukupno / Insgesamt / zbir“ – posle prvih kola, bez broja kola, sa masom koja je zbir (bar 3× veća od mase jednih kola)
            int iPrvih = redovi.FindIndex(x => x.Any(c => BrojKola(c) != null));
            if (iPrvih >= 0)
                for (int ri = redovi.Count - 1; ri > iPrvih; ri--)
                {
                    var r = redovi[ri];
                    if (r.Any(c => BrojKola(c) != null)) break;
                    double? U(string polje, double f0) => kol.TryGetValue(polje, out var i) && i < r.Length && Broj(r[i]) is double v ? v * f0 : (double?)null;
                    double? MaxKola(string polje, double f0) => spisak.Kola.Select(x => Broj(Celija(x.Broj, polje))).Where(v => v.HasValue).Select(v => v.Value * f0).DefaultIfEmpty(0).Max();
                    double? Jed(double? u, string polje, double f0)
                    {
                        // zbir kola u istoj jedinici; od tri tumačenja (×1, ÷1000, ×1000) uzima se ono najbliže zbiru stavki
                        var zbir = spisak.Kola.Select(x => Broj(Celija(x.Broj, polje))).Where(v => v.HasValue).Sum(v => v.Value * f0);
                        if (!u.HasValue || zbir <= 0) return u;
                        return new[] { u.Value, u.Value / 1000, u.Value * 1000 }.OrderBy(x => Math.Abs(x - zbir)).First();
                    }
                    double? Verovatan(double? u, string polje, double f0)
                    {
                        var zbir = spisak.Kola.Select(x => Broj(Celija(x.Broj, polje))).Where(v => v.HasValue).Sum(v => v.Value * f0);
                        return u.HasValue && zbir > 0 && (u < 0.5 * zbir || u > 2 * zbir) ? null : u;
                    }
                    var ut = Verovatan(Jed(U("tara", fT), "tara", fT), "tara", fT); var un = Verovatan(Jed(U("neto", fN), "neto", fN), "neto", fN); var ub = Verovatan(Jed(U("bruto", fB), "bruto", fB), "bruto", fB);
                    bool Zbir(double? u, string polje, double f0) => u.HasValue && u >= 1.5 * (MaxKola(polje, f0) ?? 0) && (MaxKola(polje, f0) ?? 0) > 0 && spisak.Kola.Count >= 2;
                    var oznacen = r.Any(c => Regex.IsMatch(TekstUtil.Kljuc(c ?? ""), @"^(ukupno|insgesamt|total|zbir|summe|osszesen|totaluri?)\b"));
                    if (!(oznacen || Zbir(ut, "tara", fT) || Zbir(un, "neto", fN) || Zbir(ub, "bruto", fB))) continue;
                    // v3.3.11 (V10, UID 3049 „Prahovo br.2.pdf“: TOTAL WEIGHT 1 089 300 | 474 700 | 1 564 000, kola bez masa jer je red kola kraći od zaglavlja):
                    // kada nijedna kolona masa nema vrednosti po kolima, a red zbira ima više brojeva nego što je dodeljeno kolonama, kolone su pomerene – zbir
                    // se ne dodeljuje (474 700 = tara upisana kao bruto)
                    var bezMasaKola = (MaxKola("tara", fT) ?? 0) == 0 && (MaxKola("neto", fN) ?? 0) == 0 && (MaxKola("bruto", fB) ?? 0) == 0;
                    var brojevaURedu = r.Count(c => Broj(c) is double vb && vb >= 100);
                    if (oznacen && bezMasaKola && brojevaURedu > new[] { ut, un, ub }.Count(x => x.HasValue)) break;
                    if (Zbir(ut, "tara", fT) || (oznacen && ut > 0)) spisak.UkupnoTaraKg = Math.Round(ut.Value);
                    if (Zbir(un, "neto", fN) || (oznacen && un > 0)) spisak.UkupnoNetoKg = Math.Round(un.Value);
                    if (Zbir(ub, "bruto", fB) || (oznacen && ub > 0)) spisak.UkupnoBrutoKg = Math.Round(ub.Value);
                    break;
                }
            var maxD = MaxKolone("duzina") ?? 0;
            var fD = maxD >= 1000 ? 0.001 : maxD >= 100 ? 0.01 : 1;
            foreach (var x in spisak.Kola)
            {
                if (Broj(Celija(x.Broj, "tara")) is double t) x.TaraKg = Math.Round(t * fT, 2);
                if (Broj(Celija(x.Broj, "neto")) is double n) x.NetoKg = Math.Round(n * fN, 2);
                if (Broj(Celija(x.Broj, "bruto")) is double b) x.BrutoKg = Math.Round(b * fB, 2);
                if (Broj(Celija(x.Broj, "osovine")) is double o && o >= 2 && o <= 16 && Math.Abs(o - Math.Round(o)) < 0.01) x.Osovine = (int)Math.Round(o);
                if (Broj(Celija(x.Broj, "duzina")) is double d && d * fD >= 5 && d * fD <= 50) { x.DuzinaM = Math.Round(d * fD, 2); x.DuzinaIzvor = "spisak"; }
                var s = Celija(x.Broj, "serija");
                if (!string.IsNullOrEmpty(s) && Regex.IsMatch(s, @"^\p{Lu}\p{Ll}{0,12}$")) x.Serija = s;
                var nap = Celija(x.Broj, "napomena");
                if (!string.IsNullOrEmpty(nap)) x.Napomena = nap.Length > 100 ? nap.Substring(0, 100) : nap;
                var ke = Celija(x.Broj, "kemler");
                if (!string.IsNullOrEmpty(ke) && Regex.IsMatch(ke, @"^\d{2,3}X?\s*/\s*\d{4}$|^\d{4}$")) x.KemlerUn = Regex.Replace(ke, @"\s", "");
                // v3.3.6 (P): kolona Kemler/UN je RID kontekst – „33 UN 1203“, „X423/2257“, „UN 1830“
                else if (!string.IsNullOrEmpty(ke) && Pravila.RidPrepoznavac.Prepoznaj(ke, true).FirstOrDefault() is var rn && rn != null) x.KemlerUn = rn.KemlerUn;
                if (Broj(Celija(x.Broj, "rb")) is double rb && rb >= 1 && rb < 1000 && Math.Abs(rb - Math.Round(rb)) < 0.01) x.Rb = (int)rb;
                // v3.3.2 (C1): KOL-65 „Težina“ – prazna kola (PRA): tara; natovarena (TOV): bruto
                if (!kol.ContainsKey("tara") && !kol.ContainsKey("neto") && !kol.ContainsKey("bruto") && Broj(Celija(x.Broj, "tezina")) is double tz)
                {
                    var f0 = MaxKolone("tezina") is double mz && mz > 0 && mz < 200 ? 1000 : 1;
                    if (x.Prazna) { x.TaraKg = Math.Round(tz * f0, 2); x.NetoKg = 0; x.BrutoKg = x.TaraKg; }
                    else if (x.Natovarena) x.BrutoKg = Math.Round(tz * f0, 2);
                }
            }
            KontejneriIspodKola(redovi, spisak, redKola, kol, iZaglavlja, Broj, fN);
            // v3.8.4 (K13, posao 7284 – GG047.xlsx: „Br. Gew.“ 76.700 i „Nett. Gew.“ 55.640, kolone tara nema): tara kola = bruto − neto; ne za kontejnere (razlika sadrži i jedinicu)
            if (!kol.ContainsKey("tara") && kol.ContainsKey("bruto") && kol.ContainsKey("neto"))
                foreach (var x in spisak.Kola.Where(x => !x.Prazna && !x.TaraKg.HasValue && x.NetoKg > 0 && x.BrutoKg - x.NetoKg is double rt && rt >= 8000 && rt <= 35000))
                    if (!(redKola.TryGetValue(x.Broj, out var rk) && rk.Any(c => UtiRx.IsMatch(c ?? "")))) x.TaraKg = Math.Round(x.BrutoKg.Value - x.NetoKg.Value, 2);
            // provera smisla (OCR skena pomera kolone): tara kola 8–40 t, neto 0 ili 1–100 t, bruto ≥ tara; kolona koja za većinu
            // kola nema smisla se odbacuje (bolje bez mase nego pogrešna masa)
            bool Vecina(Func<KolaNaSpisku, double?> v, Func<double, bool> ok) { var l = spisak.Kola.Select(v).Where(x => x.HasValue).Select(x => x.Value).ToList(); return l.Count == 0 || l.Count(ok) >= 0.8 * l.Count; }
            if (cit23) PoSablonuCit23(redovi, spisak, redKola);
            if (!Vecina(k => k.TaraKg, t => t >= 8000 && t <= 40000)) foreach (var k in spisak.Kola) k.TaraKg = null;
            if (!Vecina(k => k.NetoKg, n => n == 0 || n >= 1000 && n <= 100000)) foreach (var k in spisak.Kola) k.NetoKg = null;
            if (!Vecina(k => k.BrutoKg, b => b >= 8000 && b <= 140000)) foreach (var k in spisak.Kola) k.BrutoKg = null;
            if (spisak.Kola.Any(k => k.TaraKg.HasValue && k.BrutoKg.HasValue) && !Vecina(k => k.TaraKg.HasValue && k.BrutoKg.HasValue ? k.BrutoKg - k.TaraKg : (double?)null, r => r >= -1))
                foreach (var k in spisak.Kola) { k.TaraKg = null; k.NetoKg = null; k.BrutoKg = null; }
        }

        /// <summary>
        /// v2.9.1 (5.1, 5.2): CIT 23 (Prilog 4 GLV-TC) po šablonu – kolone 6 (neto), 7 (tara) i 8 (bruto) su tri uzastopna broja u redu kola
        /// za koje važi neto + tara = bruto (± 1 %). Tako se čita i kada OCR pomeri kolone (Šabac GIPS.pdf str. 7: prvih 9 redova bez rednog
        /// broja). Primenjuje se samo kada daje dosledan rezultat za bar 80 % kola; isto za red „Ukupno – Insgesamt“.
        /// </summary>
        private static void PoSablonuCit23(List<string[]> redovi, SpisakKola spisak, Dictionary<string, string[]> redKola)
        {
            (double n, double t, double b)? Trojka(string[] r, int od)
            {
                (double n, double t, double b)? nadjeno = null;
                var v = r.Skip(od).Select(c => Regex.IsMatch((c ?? "").Trim(), @"^\d{1,3}(?:[.,]\d{3})+$|^\d{1,3}[.,]\d{1,3}$|^\d{4,7}$") ? Baza.PosaoIzDokumenata.Kg((c ?? "").Trim()) : null).ToList();
                for (int i = 0; i + 2 < v.Count; i++)
                    if (v[i] is double a && v[i + 1] is double t && v[i + 2] is double b && a > 0 && t >= 5000 && t <= 45000 && Math.Abs(a + t - b) <= 0.01 * b && b <= 140000)
                        nadjeno = (a, t, b);   // poslednja dosledna trojka u redu
                return nadjeno;
            }
            var po = new Dictionary<string, (double n, double t, double b)>();
            foreach (var k in spisak.Kola)
                if (redKola.TryGetValue(k.Broj, out var r))
                {
                    var iw = Array.FindIndex(r, c => BrojKola(c) == k.Broj);
                    if (Trojka(r, iw + 1) is var tr && tr != null) po[k.Broj] = tr.Value;
                }
            if (spisak.Kola.Count == 0 || po.Count < 0.8 * spisak.Kola.Count) return;
            foreach (var k in spisak.Kola)
                if (po.TryGetValue(k.Broj, out var tr)) { k.NetoKg = tr.n; k.TaraKg = tr.t; k.BrutoKg = tr.b; }
                else { k.NetoKg = null; k.TaraKg = null; k.BrutoKg = null; k.Napomena = (k.Napomena + " mase nisu pročitane – ručna provera").Trim(); }
            // red „Ukupno – Insgesamt“
            foreach (var r in redovi)
                if (r.Any(c => Regex.IsMatch(TekstUtil.Kljuc(c ?? ""), @"^(ukupno|insgesamt)\b")))
                {
                    var v = r.Select(c => Regex.IsMatch((c ?? "").Trim(), @"^\d{1,3}(?:[.,]\d{3})+$|^\d{4,8}$") ? Baza.PosaoIzDokumenata.Kg((c ?? "").Trim()) : null).ToList();
                    for (int i = 0; i + 2 < v.Count; i++)
                        if (v[i] is double a && v[i + 1] is double t && v[i + 2] is double b && Math.Abs(a + t - b) <= 0.01 * b)
                        { spisak.UkupnoNetoKg = a; spisak.UkupnoTaraKg = t; spisak.UkupnoBrutoKg = b; }
                }
        }

        private static readonly Regex BrojVozaRx = new Regex(@"(?<![\p{L}])(?:train|voz|vlak|zug|tren|vonat)\s*(?:nr|no|br|broj|number|nummer|n°)?\s*[.:]?\s*(\d{3,6})\s*[A-Z]?(?!\d)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>v2.9.0: broj voza iz teksta („Train nr. 256“, „CIT23 za voz 256 …“, „Train no: 256F“); prazno ako ga nema.</summary>
        internal static string BrojVoza(string tekst)
        {
            var m = BrojVozaRx.Match(tekst ?? "");
            return m.Success ? m.Groups[1].Value : "";
        }

        /// <summary>
        /// v3.0.2 (5.5): broj voza iz Reference posla – i bez natpisa, jer se referenca od 3.0.2 upisuje bez „Train no.“ („256F“ → 256).
        /// </summary>
        internal static string BrojVozaIzReference(string referenca)
        {
            var b = BrojVoza(referenca);
            if (b.Length > 0) return b;
            var m = Regex.Match(referenca ?? "", @"^\s*(\d{3,6})\s*[A-Za-z]?\s*$");
            return m.Success ? m.Groups[1].Value : "";
        }

        /// <summary>v2.9.0: zaglavlje spiska – broj voza, otpravna i uputna stanica, NHM (redovi „Otpravna stanica | …“).</summary>
        internal static void ZaglavljeSpiska(List<string[]> redovi, SpisakKola spisak, string opisIzvora)
        {
            // v2.9.1: natpis u jednom redu, vrednost ispod (ista kolona): „Vonat hossza m“ → 479.6, „Érkezési állomás“ → „55071126 - Kelebia oh.“,
            // „Prevozni put - Leitungweg“ → „Subotica br./Kelebia gr.“, „Itinerariu“ → „Agigea Nord - Stamora M - Vreoci“
            for (int ri = 0; ri < redovi.Count; ri++)
            {
                var r = redovi[ri];
                for (int i = 0; i < r.Length; i++)
                {
                    var n = TekstUtil.Kljuc(r[i] ?? "").Trim();
                    // prevoznik naveden na spisku („CER Hungary Zrt. UIC: 3085 …“)
                    if (Regex.IsMatch(r[i] ?? "", @"(?i)\p{L}{3,}.*\bUIC\s*:?\s*\d{4}\b") && !spisak.Prevoznici.Contains(r[i].Trim())) spisak.Prevoznici.Add(r[i].Trim());
                    if (n.Length == 0 || n.Length > 60) continue;
                    string Ispod()
                    {
                        // ista kolona u sledeća dva reda, ili prva popunjena ćelija desno u istom redu („Itinerariu“)
                        for (int dj = 1; dj <= 2 && ri + dj < redovi.Count; dj++)
                        {
                            var x = redovi[ri + dj];
                            for (int k = i; k < x.Length && k <= i + 3; k++) if (!string.IsNullOrWhiteSpace(x[k])) return x[k].Trim();
                            for (int k = i - 1; k >= 0 && k >= i - 6; k--) if (!string.IsNullOrWhiteSpace(x[k]) && (k + 1 >= x.Length || string.IsNullOrWhiteSpace(x[k + 1]))) return x[k].Trim();
                        }
                        return "";
                    }
                    double? T(string s) { var t = Regex.Replace(s ?? "", @"[^\d.,]", "").Replace(",", "."); return double.TryParse(t, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) && v > 0 ? v : (double?)null; }
                    if (spisak.DuzinaVozaM == null && Regex.IsMatch(n, @"^(vonat hossza|duzina voza|zuglange|zuglaenge|train length|lungime tren)")) { if (T(Ispod()) is double d && d >= 20 && d <= 1500) spisak.DuzinaVozaM = d; }
                    else if (spisak.UkupnoBrutoKg == null && Regex.IsMatch(n, @"^(elegytomeg|bruto voza|zuggewicht|train weight)")) { if (T(Ispod()) is double b) spisak.UkupnoBrutoKg = Math.Round(b < 5000 ? b * 1000 : b); }
                    else if (spisak.UkupnoNetoKg == null && Regex.IsMatch(n, @"^(rakomany tomege|neto voza|ladungsgewicht)")) { if (T(Ispod()) is double b) spisak.UkupnoNetoKg = Math.Round(b < 5000 ? b * 1000 : b); }
                    else if (spisak.PrelazniPut.Length == 0 && Regex.IsMatch(n, @"^(erkezesi allomas|prelazni put|prevozni put|leitungs?weg|itinerariu|granicni prelaz|border crossing|grenzubergang)")) spisak.PrelazniPut = Ispod();
                    else if (spisak.NhmZaglavlje.Length == 0 && Regex.IsMatch(n, @"^(szallitando aru)")) { var d = Regex.Match(Ispod(), @"^\s*(\d{4,8})").Groups[1].Value; if (d.Length >= 4) spisak.NhmZaglavlje = d; }
                    else if (spisak.OtpravnaTekst.Length == 0 && Regex.IsMatch(n, @"^(feladasi allomas|statia de expediere)")) spisak.OtpravnaTekst = Ispod();
                    else if (spisak.UputnaTekst.Length == 0 && Regex.IsMatch(n, @"^(rendeltetesi allomas|statia de destinatie)")) spisak.UputnaTekst = Ispod();
                }
            }
            if (spisak.PrelazniPut.Length == 0)
                foreach (var r in redovi.Where(x => !x.Any(c => BrojKola(c) != null)))
                    foreach (var c in r)
                        if (spisak.PrelazniPut.Length == 0 && Regex.IsMatch(c ?? "", @"(?i)\p{L}{3,}\s+(?:br|gr)\.?\s*/\s*\p{L}{3,}.*\b(?:gr|br)\.?"))
                            spisak.PrelazniPut = c.Trim();
            foreach (var r in redovi)
            {
                var c = r.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).ToList();
                if (c.Count == 0 || c.Any(x => BrojKola(x) != null)) continue;
                var red = string.Join(" ", c);
                if (spisak.BrojVoza.Length == 0) spisak.BrojVoza = BrojVoza(red);
                var oznaka = TekstUtil.Kljuc(c[0]);
                var vrednost = c.Count > 1 ? string.Join(" ", c.Skip(1)) : Regex.Replace(c[0], @"^[^:]*:\s*", "");
                // v3.0 (0a.3): NHM spiska u jednoj ćeliji – „24. NHM KODU 392390000000“ (ID 1654, IBC): šifra robe ove grupe, ne posla
                if (spisak.NhmZaglavlje.Length == 0 && c.Count <= 2
                    && Regex.Match(red, @"\bNHM(?:[\s\-]*(?:KODU|KODE|KOD|CODE|ŠIFRA|SIFRA|NR\.?|NO\.?))?\s*[:.]?\s*(\d[\d .]{2,16}\d)", RegexOptions.IgnoreCase) is Match mh && mh.Success)
                {
                    var d = Regex.Replace(mh.Groups[1].Value, @"\D", "");
                    if (d.Length >= 4 && d.Length <= 12) spisak.NhmZaglavlje = d.Length > 6 ? d.Substring(0, 6) : d;
                }
                if (vrednost.Length == 0 || vrednost == c[0] && !c[0].Contains(":")) continue;
                if (spisak.OtpravnaTekst.Length == 0 && Regex.IsMatch(oznaka, @"^(otpravna stanica|otpravna|station of departure|departure station|dispatching station|versandbahnhof|gare expeditrice)")) spisak.OtpravnaTekst = vrednost;
                else if (spisak.UputnaTekst.Length == 0 && Regex.IsMatch(oznaka, @"^(uputna stanica|uputna|destination station|station of destination|bestimmungsbahnhof|gare destinataire)")) spisak.UputnaTekst = vrednost;
                else if (spisak.NhmZaglavlje.Length == 0 && Regex.IsMatch(oznaka, @"^(nhm|nhm code|nhm kod|nhm sifra)$"))
                {
                    var d = Regex.Replace(vrednost, @"\D", "");
                    if (d.Length >= 4 && d.Length <= 8) spisak.NhmZaglavlje = d.Length > 6 ? d.Substring(0, 6) : d;
                }
            }
        }

        /// <summary>12-cifreni broj kola iz ćelije ("31 78 6656 001-5", "317866560015"); null ako ćelija nije broj kola.</summary>
        internal static string BrojKola(string celija)
        {
            // redni broj reda ispred broja kola: „1.) 37 80 7846 137 3“, „12) 31 78 …“
            celija = Regex.Replace(celija ?? "", @"^\s*\d{1,3}\s*(?:\.\)|\)|\.)\s+(?=\d{2}\s?\d{2})", "");
            if (string.IsNullOrEmpty(celija) || !Regex.IsMatch(celija, @"^[\d\s\-\.]+$")) return null;
            // v3.3.13 (B2, UID 3539 voz 300: plombe „162783-162785“ dale lažno kolo 16278316278-5 sa kontrolnom cifrom): opseg plombi i sa crticom ili kosom crtom
            if (Regex.IsMatch(celija.Trim(), @"^\d{6}\s*[-\u2013/]\s*\d{6}$")) return null;
            if (Regex.IsMatch(celija.Trim(), @"^\d{6}\s+\d{6}$")) return null; // opseg plombi „209012 209014“ (crtica u drugom redu PDF-a)
            // v3.3.4 (registar R-E293, posao 1030 Rimski Šančevi – Rovigo: kolona plombi „007965-75-68-69“ dala 4 lažna kola, 31 umesto 27): niz plombi
            // „broj-nastavak-nastavak…“ (6 cifara pa grupe od 2) nije broj kola
            if (Regex.IsMatch(celija.Trim(), @"^\d{5,7}(?:\s*-\s*\d{1,2}){2,}$")) return null;
            var cifre = Regex.Replace(celija, @"\D", "");
            return cifre.Length == 12 ? cifre : null;
        }
    }
}
