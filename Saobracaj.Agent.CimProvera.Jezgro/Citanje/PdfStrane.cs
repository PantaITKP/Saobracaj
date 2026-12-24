using System;
using System.Collections.Generic;
using System.Linq;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace Saobracaj.Agent.CimProvera.Citanje
{
    /// <summary>
    /// Strane PDF-a: tekst iz PDF-a (PdfPig, kao TelegramiImport) i, kada je strana sken (velika slika preko strane),
    /// OCR te slike. Ako strana ima i tekst i sken (npr. odštampani nazivi rubrika kao tekst, a podaci kao slika),
    /// koriste se obe vrste reči.
    /// </summary>
    internal static class PdfStrane
    {
        /// <param name="izWorda">PDF nastao pretvaranjem Word dokumenta: obrazac je slika (OCR samo za natpise/sidra), a podaci su
        /// tekstualni okviri – reči tekstualnog sloja su uvek podaci, grupisane u blokove (jedan okvir = jedan blok).</param>
        public static List<Strana> Procitaj(byte[] pdf, Ocr ocr, int maxStrana = 60, bool uvekOcr = false, Func<IEnumerable<Rec>, int> brojSidara = null, Func<List<Rec>, bool> trebaSlika = null,
            bool izWorda = false)
        {
            List<Strana> rez;
            try { rez = ProcitajTekst(pdf, ocr, maxStrana, uvekOcr, brojSidara, izWorda); }
            finally { if (ocr?.Pred != null) { if (ocr.SledeciPdf != null) ocr.Pred.Zavrsi(); else ocr.KrajMaila(); } }   // v3.8.1 (N64) – u obradi maila pomoćna nit nastavlja sa sledećim prilozima
            // Slika strane (linije okvira, kućice, prazne rubrike) samo za strane koje liče na tovarni list (Word: uvek).
            foreach (var s in rez)
                if (izWorda || trebaSlika != null && trebaSlika(s.Reci))
                    try { s.PostaviRaster(Raster.IzSlike(PdfCrtac.StranaUPng(pdf, s.Broj, 150))); }
                    catch (Exception ex) { Oom(ex); s.Napomena += (s.Napomena.Length > 0 ? "; " : "") + "slika strane nije iscrtana (" + ex.Message + ")"; }
            return rez;
        }

        /// <summary>
        /// Vrednosti polja PDF obrasca (AcroForm) na strani kao reči na položaju polja: tekst po redovima od vrha polja,
        /// označeno polje za krstić kao „X“. Font „AcroForm“ (veličina ≥ 7) – podatak, nikad natpis rubrike.
        /// </summary>
        internal static List<Rec> PoljaObrasca(PdfDocument doc, int strana, double w, double h)
        {
            var rez = new List<Rec>();
            UglyToad.PdfPig.AcroForms.AcroForm form;
            try { if (!doc.TryGetForm(out form) || form == null) return rez; } catch { return rez; }
            IEnumerable<UglyToad.PdfPig.AcroForms.Fields.AcroFieldBase> Svi(IEnumerable<UglyToad.PdfPig.AcroForms.Fields.AcroFieldBase> polja)
            {
                foreach (var f in polja)
                    // v3.6.0 (A9, R-L601, UID 3735): ista kućica na više strana (CheckBox1 na 5 primeraka) je „skup kućica“ – stanje daje /AS widgeta strane
                    if (f is UglyToad.PdfPig.AcroForms.Fields.AcroCheckboxesField) yield return f;
                    else if (f is UglyToad.PdfPig.AcroForms.Fields.AcroNonTerminalField nt) { foreach (var x in Svi(nt.Children)) yield return x; }
                    else yield return f;
            }
            // vrednosti polja po imenu (polje bez strane/položaja: položaj daje widget anotacija na strani)
            var vrednosti = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var f in Svi(form.Fields))
            {
                var ime = f.Information?.PartialName;
                if (string.IsNullOrEmpty(ime) || vrednosti.ContainsKey(ime)) continue;
                if (f is UglyToad.PdfPig.AcroForms.Fields.AcroTextField tf) vrednosti[ime] = tf.Value ?? "";
                else if (f is UglyToad.PdfPig.AcroForms.Fields.AcroCheckboxField cb) vrednosti[ime] = cb.IsChecked ? "\u0001X" : "";
                else if (f is UglyToad.PdfPig.AcroForms.Fields.AcroCheckboxesField) vrednosti[ime] = "\u0001";   // samo /AS widgeta (bez /AS – nije označeno)
                else if (f is UglyToad.PdfPig.AcroForms.Fields.AcroComboBoxField cf) vrednosti[ime] = string.Join(" ", cf.SelectedOptions?.Select(o => o.ToString()) ?? new string[0]);
            }
            string Tekst(UglyToad.PdfPig.Tokens.DictionaryToken d, string kljuc) =>
                d != null && d.TryGet(UglyToad.PdfPig.Tokens.NameToken.Create(kljuc), out var t) ? (t as UglyToad.PdfPig.Tokens.StringToken)?.Data ?? (t as UglyToad.PdfPig.Tokens.HexToken)?.Data ?? (t as UglyToad.PdfPig.Tokens.NameToken)?.Data : null;
            UglyToad.PdfPig.Tokens.DictionaryToken Roditelj(UglyToad.PdfPig.Tokens.DictionaryToken d)
            {
                if (d == null || !d.TryGet(UglyToad.PdfPig.Tokens.NameToken.Parent, out var p)) return null;
                if (p is UglyToad.PdfPig.Tokens.DictionaryToken pd) return pd;
                if (p is UglyToad.PdfPig.Tokens.IndirectReferenceToken r) try { return doc.Structure.GetObject(r.Data)?.Data as UglyToad.PdfPig.Tokens.DictionaryToken; } catch { }
                return null;
            }
            var stranaPdf = doc.GetPage(strana);
            IEnumerable<UglyToad.PdfPig.Annotations.Annotation> anotacije;
            try { anotacije = stranaPdf.ExperimentalAccess.GetAnnotations().Where(a => a.Type == UglyToad.PdfPig.Annotations.AnnotationType.Widget).ToList(); } catch { return rez; }
            foreach (var an in anotacije)
            {
                var d = an.AnnotationDictionary;
                var ime = Tekst(d, "T") ?? Tekst(Roditelj(d), "T");
                if (ime == null || !vrednosti.TryGetValue(ime, out var vrednost)) continue;
                var b = an.Rectangle;
                double x0 = Math.Min(b.Left, b.Right), x1 = Math.Max(b.Left, b.Right), gore = Math.Max(b.Top, b.Bottom), dole = Math.Min(b.Top, b.Bottom);
                if (vrednost.StartsWith("\u0001") || vrednost.Length == 0 && Tekst(d, "AS") is string st && st != "Off")
                {
                    // polje za krstić: stanje widgeta (/AS) ili vrednost polja
                    var stanje = Tekst(d, "AS");
                    if (stanje != null && stanje != "Off" || stanje == null && vrednost.StartsWith("\u0001X"))
                        rez.Add(new Rec { T = "X", X0 = x0 / w, X1 = x1 / w, Y0 = 1 - gore / h, Y1 = 1 - dole / h, Pouzdanost = 0.99, Velicina = 8, Font = "AcroForm" });
                    continue;
                }
                if (string.IsNullOrWhiteSpace(vrednost)) continue;
                ReciUPravougaoniku(vrednost, x0, x1, gore, dole, w, h, rez);
            }
            return rez;
        }

        /// <summary>Tekst polja/anotacije kao reči u pravougaoniku (redovi od vrha), font „AcroForm“ (podatak, nikad natpis rubrike).</summary>
        private static void ReciUPravougaoniku(string vrednost, double x0, double x1, double gore, double dole, double w, double h, List<Rec> rez, string font = "AcroForm")
        {
            var redovi = vrednost.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            var visinaReda = Math.Min((gore - dole) / Math.Max(1, redovi.Length), 11.0);
            var vel = Math.Max(7, visinaReda * 0.8);
            for (int i = 0; i < redovi.Length; i++)
            {
                double y1 = gore - i * visinaReda, y0 = y1 - visinaReda;
                var sirinaZnaka = Math.Min(vel * 0.55, (x1 - x0 - 2) / Math.Max(1, redovi[i].Length));
                foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(redovi[i], @"\S+"))
                {
                    double a = x0 + 2 + m.Index * sirinaZnaka, z = a + m.Length * sirinaZnaka;
                    rez.Add(new Rec { T = m.Value, X0 = a / w, X1 = Math.Min(z, x1) / w, Y0 = 1 - y1 / h, Y1 = 1 - y0 / h, Pouzdanost = 0.99, Velicina = vel, Font = font });
                }
            }
        }

        /// <summary>
        /// v2.8.4 (4.1): tekst upisan Acrobat-ovom „pisaćom mašinom“ (anotacija FreeText, npr. r58a „Kombinovani Prevoz / UIC: 3212“ u
        /// „CIM SAD-HER.PDF“) nije u tekstu strane – čita se iz /Contents anotacije, na položaju anotacije, kao podatak.
        /// </summary>
        internal static List<Rec> FreeTextAnotacije(Page stranaPdf, double w, double h)
        {
            var rez = new List<Rec>();
            List<UglyToad.PdfPig.Annotations.Annotation> anotacije;
            try { anotacije = stranaPdf.ExperimentalAccess.GetAnnotations().Where(a => a.Type == UglyToad.PdfPig.Annotations.AnnotationType.FreeText).ToList(); } catch { return rez; }
            foreach (var an in anotacije)
            {
                var sadrzaj = an.Content;
                if (string.IsNullOrWhiteSpace(sadrzaj)) continue;
                // samo vidljive anotacije koje se štampaju: Print (4) postavljen, bez Invisible (1), Hidden (2) i NoView (32)
                var f = (int)an.Flags;
                if ((f & 4) == 0 || (f & (1 | 2 | 32)) != 0) continue;
                // anotacija bez površine (pravougaonik nulte širine ili visine) se ne vidi
                if (Math.Abs(an.Rectangle.Width) < 2 || Math.Abs(an.Rectangle.Height) < 2) continue;
                // nevidljiv tekst (bela boja: „/Helv 12 Tf 1 g“ – okviri obrasca iz šablona) nije upis
                var da = an.AnnotationDictionary != null && an.AnnotationDictionary.TryGet(UglyToad.PdfPig.Tokens.NameToken.Create("DA"), out var daTok) ? (daTok as UglyToad.PdfPig.Tokens.StringToken)?.Data ?? "" : "";
                if (System.Text.RegularExpressions.Regex.IsMatch(da, @"(?<![\d.])1(?:\.0+)?\s+g\b|(?<![\d.])1(?:\.0+)?\s+1(?:\.0+)?\s+1(?:\.0+)?\s+rg\b")) continue;
                var b = an.Rectangle;
                double x0 = Math.Min(b.Left, b.Right), x1 = Math.Max(b.Left, b.Right), gore = Math.Max(b.Top, b.Bottom), dole = Math.Min(b.Top, b.Bottom);
                if (x0 < 0 || x1 > w + 1 || dole < 0 || gore > h + 1) continue;
                // v3.2.5 (E1): FreeText nije polje obrasca – posebna oznaka fonta („AcroFormFT“), i dalje podatak (Rec.JePodatak)
                ReciUPravougaoniku(sadrzaj, x0, x1, gore, dole, w, h, rez, Rec.FontFreeText);
            }
            return rez;
        }

        /// <summary>
        /// v3.2.5 (E1): reči iz keša strana koje su tekst FreeText anotacije (isti tekst na istom mestu) dobijaju font <see cref="Rec.FontFreeText"/> – keš pre 3.2.5
        /// ih je čuvao kao „AcroForm“, pa bi ih pravilo „u rubrici sa poljem obrasca važi samo polje“ pogrešno smatralo poljem.
        /// </summary>
        internal static void OznaciFreeText(byte[] pdf, List<Strana> strane)
        {
            try
            {
                using (var doc = PdfDocument.Open(pdf, new ParsingOptions { UseLenientParsing = true, SkipMissingFonts = true }))
                    foreach (var s in strane)
                    {
                        if (s.Broj < 1 || s.Broj > doc.NumberOfPages || !s.Reci.Any(w => w.Font == "AcroForm")) continue;
                        var page = doc.GetPage(s.Broj);
                        var ft = FreeTextAnotacije(page, page.Width, page.Height);
                        if (ft.Count == 0) continue;
                        foreach (var w in s.Reci.Where(w => w.Font == "AcroForm"))
                            if (ft.Any(r => r.T == w.T && Math.Abs(r.Cx - w.Cx) < 0.02 && Math.Abs(r.Cy - w.Cy) < 0.01)) w.Font = Rec.FontFreeText;
                    }
            }
            catch { /* PDF se ne otvara – reči ostaju kako su u kešu */ }
        }

        /// <summary>v3.3.0 (D4): najviše strana čiji se tekst čita (klasifikacija svih strana); OCR samo do maxStrana.</summary>
        internal const int MaxStranaTeksta = 400;

        /// <summary>
        /// v3.3.0 (D1): strana ima vidljiv tekst PDF-a (ne nevidljivi sloj skenera – režim iscrtavanja 3) sa bar 30 reči od kojih većina ima slova ili cifre.
        /// </summary>
        internal static bool VidljivTekst(Page page, List<Rec> reci)
        {
            if (reci == null || reci.Count(r => r.Font != "AcroForm") < 30) return false;
            try
            {
                var slova = page.Letters;
                if (slova.Count == 0) return false;
                var nevidljivih = slova.Count(l => (int)l.RenderingMode == 3 /* Neither – nevidljiv tekst skenera */);
                if (nevidljivih * 2 > slova.Count) return false;
            }
            catch { return false; }
            return reci.Count(r => System.Text.RegularExpressions.Regex.IsMatch(r.T ?? "", @"[\p{L}\d]{2}")) * 2 > reci.Count;
        }

        /// <summary>v3.3.0 (D1): tekst strane liči na tovarni list ili spisak (natpisi CIM/CUV, „Frachtbrief“, „Wagenliste“, r62…) – vredi OCR natpisa obrasca.</summary>
        private static bool LiciNaObrazac(List<Rec> reci)
        {
            var t = " " + Saobracaj.Common.Text.TekstUtil.Kljuc(string.Join(" ", reci.Select(r => r.T))) + " ";
            return System.Text.RegularExpressions.Regex.IsMatch(t, @" (cim|cuv|frachtbrief|frachtzahler|wagenliste|lettre de voiture|consignment note|tovarni list|list przewozowy|wykaz wagon\w*|przesylki|wagenbrief|sendungs\w*) ");
        }

        /// <summary>
        /// v3.3.4 (I1, UID 1766 – 26 strana, preko 12 min bez prekida): rok obrade maila (početak + ograničenje, 20 min). Proverava se pre svake strane
        /// koja ide na OCR i pre svakog poziva API-ja; posle roka strana se ne čita (napomena), a prilog se ne pamti u kešu (nepotpun).
        /// [ThreadStatic] – svaki radnik ima svoj mail.
        /// </summary>
        [ThreadStatic] public static DateTime? Rok;
        /// <summary>v3.3.4 (I1): ograničenje u minutima (za tekst napomene).</summary>
        [ThreadStatic] public static double RokMinuta;
        /// <summary>v3.3.4 (I1): broj strana koje posle roka nisu pročitane (od poslednjeg Resetuj).</summary>
        [ThreadStatic] public static int NeprocitanoPosleRoka;
        /// <summary>v3.3.4 (I1): zapis napretka u log („prilog X: strana 12/26“).</summary>
        [ThreadStatic] public static Action<string> Napredak;
        public static bool RokIstekao => Rok.HasValue && DateTime.Now > Rok.Value;

        /// <summary>
        /// v3.6.0 (A10, UID 3941 / 4025 – sken „2103_001.pdf“ od 32 strane ponavlja CIM listove i spiskove koji su u istom mailu već stigli kao tekst PDF-a):
        /// listovi i kola pročitani iz tekstualnih priloga istog maila (tekst PDF-a, Excel, Word). Strana skena (5+ strana, od druge) koja je po brzom čitanju
        /// (110 dpi) kopija poznatog lista – ista r62 i ista ukupna masa r25, ili spisak čija su sva kola (najmanje 3) već pročitana – ne ide na puni OCR ni API.
        /// [ThreadStatic] – postavlja obrada maila pre svakog priloga.
        /// </summary>
        [ThreadStatic] public static PoznatiListovi Poznato;
        /// <summary>v3.6.0 (A10): broj strana preskočenih kao kopija (od poslednjeg PocniPrilog) – takav prilog se ne pamti u kešu (zavisi od maila).</summary>
        [ThreadStatic] public static int KopijaBezOcr;

        /// <summary>v3.6.0 (A10): opis zašto je strana (brzo pročitana) kopija poznatog lista iz teksta, ili null.</summary>
        internal static string KopijaPoznatog(List<Rec> brzo, PoznatiListovi poz) => KopijaPoznatog(brzo, poz, null, out _);

        /// <summary>
        /// v3.6.0 (A10): strana je kopija poznatog lista iz teksta: (1) nastavak kopije (spisak, dodatni list) – posle strane koja je kopija lista, sa istim brojem
        /// otpravljanja r62; (2) spisak čija su sva kola (najmanje 3) već pročitana; (3) prva strana lista – ista r62 i ista ukupna masa r25. broj = r62 lista (za nastavak).
        /// </summary>
        internal static string KopijaPoznatog(List<Rec> brzo, PoznatiListovi poz, string nastavakBroja, out string broj)
        {
            broj = null;
            if (poz == null || brzo == null || brzo.Count == 0) return null;
            var t = string.Join(" ", brzo.Select(r => r.T));
            if (!string.IsNullOrEmpty(nastavakBroja) && CifreUTekstu(t, nastavakBroja, @"[ \-/.]?"))
            {
                broj = nastavakBroja;
                return "nastavak kopije lista r62 " + nastavakBroja + " iz tekstualnog priloga istog maila";
            }
            // preklapajući kandidati (svaki početak broja): masa ispred broja kola („22,5 33 55 …“) ne „pojede“ prve cifre kola
            // (ispravan kandidat koji se preklapa sa poznatim brojem kola je deo tog broja i susedne mase, ne druga kola)
            var kandidati = System.Text.RegularExpressions.Regex.Matches(t, @"(?<![\d+/])(?=((?:\d[ \-]?){11}\d)(?!\d))").Cast<System.Text.RegularExpressions.Match>()
                .Select(m => (od: m.Groups[1].Index, @do: m.Groups[1].Index + m.Groups[1].Length, broj: System.Text.RegularExpressions.Regex.Replace(m.Groups[1].Value, @"\D", "")))
                .Where(x => Baza.BrojKolaUic.KontrolnaIspravna(x.broj)).ToList();
            var poznata = kandidati.Where(x => poz.Kola.Contains(x.broj)).ToList();
            var nepoznata = kandidati.Where(x => !poz.Kola.Contains(x.broj) && !poznata.Any(y => x.od < y.@do && y.od < x.@do)).Select(x => x.broj).Distinct().Count();
            var brojPoznatih = poznata.Select(x => x.broj).Distinct().Count();
            // code-review 3.6.0: strana koja liči na obrazac tovarnog lista (CIM/CUV sa kolima u r18/r21) nije kopija spiska – list sa skena se čita
            if (brojPoznatih >= 3 && nepoznata == 0 && !LiciNaObrazacLista(t))
                return "kopija spiska iz tekstualnog priloga istog maila (" + brojPoznatih + " kola, sva već pročitana)";
            foreach (var (b62, masa) in poz.Listovi)
            {
                if (b62.Length < 5 || masa.Length < 4) continue;
                if (CifreUTekstu(t, b62, @"[ \-/.]?") && CifreUTekstu(t, masa, @"[ .,']?"))
                {
                    broj = b62;
                    return "kopija lista iz tekstualnog priloga istog maila (r62 " + b62 + ", masa " + masa + " kg)";
                }
            }
            // v3.7.0 (A6, 3941 – kopije listova iz 3919): list ranijeg maila – ista r62 i bar 2 njegova kola na strani, bez kola koja nisu tog lista
            foreach (var (b62, masaR, kola) in poz.Ranije)
            {
                var naStrani = kandidati.Select(x => x.broj).Where(kola.Contains).Distinct().Count();
                var tuda = kandidati.Where(x => !kola.Contains(x.broj) && !kandidati.Any(y => kola.Contains(y.broj) && x.od < y.@do && y.od < x.@do)).Select(x => x.broj).Distinct().Count();
                if (naStrani >= 2 && tuda == 0 && CifreUTekstu(t, b62, @"[ \-/.]?") && CifreUTekstu(t, masaR, @"[ .,']?"))
                {
                    broj = b62;
                    return "kopija lista iz ranijeg maila (r62 " + b62 + ", masa " + masaR + " kg, " + naStrani + " kola tog lista) – v3.7.0 A6";
                }
            }
            return null;
        }

        /// <summary>code-review 3.6.0 (A10): natpisi obrasca tovarnog lista (CIM/CUV/SMGS/domaći) – takva strana nije „kopija spiska“ po samim brojevima kola.</summary>
        internal static bool LiciNaObrazacLista(string t) =>
            System.Text.RegularExpressions.Regex.IsMatch(t ?? "", @"(?i)frachtbrief|lettre de voiture|consignment note|tovarni list|teretni list|fuvarlev|n[aá]kladn[ií] list|list przewozowy|scrisoare de tr|lettera di vettura|(?<![\p{L}])CUV(?![\p{L}])|wagenbrief|товарителница|tovorni list");

        private static bool CifreUTekstu(string t, string cifre, string razmak) =>
            System.Text.RegularExpressions.Regex.IsMatch(t, @"(?<!\d)" + string.Join(razmak, cifre.Select(c => c.ToString())) + @"(?!\d)");

        /// <summary>v3.3.6 (A2, UID 1973 i 2250): posle stvarnog nestanka memorije (OutOfMemoryException uz veliku zauzetost procesa, ili drugi
        /// OutOfMemory u istom prilogu) OCR ostalih strana tog priloga se ne radi – one bi i tako dale „Parameter is not valid“, a proces x86 može da padne.
        /// Prilog ide na ručnu proveru (INTERNO sa brojem nepročitanih strana), ostali prilozi maila se čitaju normalno.</summary>
        [ThreadStatic] public static bool MemorijaPrekinuta;
        [ThreadStatic] public static int NeprocitanoZbogMemorije;
        [ThreadStatic] private static int oomUPrilogu;
        /// <summary>Granica zauzetosti procesa (privatni bajtovi) iznad koje se prvi OutOfMemory smatra stvarnim nestankom memorije (podesivo).</summary>
        public static long OomGranicaBajtova = 900L * 1024 * 1024;

        /// <summary>v3.3.6 (A2): početak priloga – brojači memorije se vraćaju, memorija se oslobađa.</summary>
        public static void PocniPrilog()
        {
            MemorijaPrekinuta = false; oomUPrilogu = 0; KopijaBezOcr = 0;
            Oslobodi();
        }

        /// <summary>v3.3.6 (A2): oslobađanje slika strana (GDI+/Pdfium bitmape čekaju finalizer) – posle svake OCR strane i svakog priloga.</summary>
        public static void Oslobodi()
        {
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        }

        /// <summary>v3.3.6 (A2): beleži izuzetak OCR-a; OutOfMemory (i GDI „Out of memory“) uz veliku zauzetost ili drugi put u prilogu → prekid priloga.</summary>
        public static void Oom(Exception ex)
        {
            var jeOom = false;
            for (var e = ex; e != null; e = e.InnerException) if (e is OutOfMemoryException || e is InsufficientMemoryException) jeOom = true;
            if (!jeOom) return;
            oomUPrilogu++;
            long privatni = 0;
            try { privatni = System.Diagnostics.Process.GetCurrentProcess().PrivateMemorySize64; } catch { }
            if (oomUPrilogu >= 2 || privatni >= OomGranicaBajtova) MemorijaPrekinuta = true;
            try { Oslobodi(); } catch { }
        }

        /// <summary>v3.8.1 (N64, odluka A1): broj radnika OCR-a za strane jednog priloga (ključ OcrRadnika): 2 = glavni tok + pomoćna nit, 1 = redom kao do 3.8.0.</summary>
        public static int OcrRadnika = 2;
        /// <summary>v3.8.1 (N64): iznad ove zauzetosti procesa (x86) strane se ne čitaju unapred.</summary>
        public static long PredOcrGranicaBajtova = 1500L * 1024 * 1024;   // x86 LAA ima ~4 GB; uz API slike proces drži 1,0–1,3 GB (4552), a pred svaki OCR strane glavnog toka Oslobodi() vraća na ~0,75 GB
        /// <summary>v3.8.1 (A1): sken veći od ovoliko tačaka (4000 × 5000) se pre OCR-a svodi na 200 dpi.</summary>
        internal const long VelikaSlikaTacaka = 20_000_000;
        internal const int DpiVelikeSlike = 200;

        /// <summary>
        /// v3.8.1 (A1, UID 4466 „13+3.pdf“ str. 7: 4120×5905 px ~5 min): sken strane preko 20 Mpx se pre OCR-a svodi na 200 dpi. Koordinate reči su relativne, pa se
        /// ne menjaju. Slika do granice, do 200 dpi ili koja ne može da se dekodira ostaje kakva jeste.
        /// </summary>
        internal static byte[] SvediVeliku(byte[] slika, long sirina, long visina, ref int dpi)
        {
            if (sirina * visina <= VelikaSlikaTacaka || dpi <= DpiVelikeSlike) return slika;
            try
            {
                var k = DpiVelikeSlike / (double)dpi;
                using (var ulaz = System.Drawing.Image.FromStream(new System.IO.MemoryStream(slika)))
                using (var mala = new System.Drawing.Bitmap((int)Math.Round(ulaz.Width * k), (int)Math.Round(ulaz.Height * k), System.Drawing.Imaging.PixelFormat.Format24bppRgb))
                using (var g = System.Drawing.Graphics.FromImage(mala))
                using (var ms = new System.IO.MemoryStream())
                {
                    g.Clear(System.Drawing.Color.White);
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.DrawImage(ulaz, 0, 0, mala.Width, mala.Height);
                    mala.SetResolution(DpiVelikeSlike, DpiVelikeSlike);
                    mala.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                    dpi = DpiVelikeSlike;
                    return ms.ToArray();
                }
            }
            catch (Exception ex) { Oom(ex); return slika; }
        }

        private static int DpiSlike(IPdfImage slika) => (int)Math.Round(slika.WidthInSamples / Math.Max(slika.Bounds.Width / 72.0, 0.1));

        /// <summary>
        /// v3.8.1 (N64): slike strane koje će glavni tok verovatno tražiti (brzo čitanje 110 dpi, pa pun OCR kada strana liči na list, spisak, CIT 7 ili najavu, ili
        /// je uz list na prvoj strani). Pogrešna procena samo troši vreme – odluku donosi glavni tok u <see cref="ProcitajTekst"/>.
        /// </summary>
        private static void StranaUnapred(PredOcr p, int broj, PredOcr.Citanje ocr, byte[] pdf, PdfDocument doc, int ukupno, string id)
        {
            var page = doc.GetPage(broj);
            var slika = VelikaSlika(page, page.Width, page.Height);
            // strana sa slojem teksta: vidljiv tekst PDF-a – odlučuje glavni tok; nevidljiv sloj skenera – glavni tok čita prvu stranu i strane skena sa listom punim OCR-om
            // (4466 „13+3.pdf“ str. 1: 4120×5905 tačaka, 73 s), ostale samo razvrstava po sloju (v3.8.0 B4)
            var reciStrane = page.GetWords().Where(x => !string.IsNullOrWhiteSpace(x.Text)).ToList();
            if (slika == null && reciStrane.Count > 0) return;   // v3.8.2 (B11): bez velike slike se čita samo strana bez teksta (trake, slojevi)
            var slojSkenera = reciStrane.Count >= 20;
            if (slojSkenera && (VidljivTekst(page, reciStrane.Select(x => new Rec { T = x.Text.Trim() }).ToList()) || broj > 1 && ukupno >= 5 && p.PrvaJeList(id) != true)) return;
            if (ukupno >= 5 && broj >= 2 && !slojSkenera)
            {
                var brzo = p.Uradi(PdfCrtac.StranaUPng(pdf, broj, 110), 110, ocr);
                if (brzo == null) return;
                if (!LiciNaListIliSpisak(brzo, null) && !LiciNaCit7IliNajavu(brzo) && brzo.Count >= 30 && (LiciNaCarinskuIliT1(brzo) || p.PrvaJeList(id) != true)) return;
            }
            if (slika != null && !Slojevita(page, slika) && SlikaBajtovi(slika, out var bajtovi))
            {
                var dpi = DpiSlike(slika);
                var ocrSlika = SvediVeliku(bajtovi, slika.WidthInSamples, slika.HeightInSamples, ref dpi);
                // format koji Tesseract ne učitava (CCITT, JBIG2 – 4552 EUR.1) baca izuzetak: kao i glavni tok, strana se tada iscrtava
                List<Rec> reci = null;
                try { reci = p.Uradi(ocrSlika, dpi, ocr); } catch { }
                if (broj == 1 && reci?.Count > 0) p.PostaviPrvaJeList(id, LiciNaListIliSpisak(reci, null) || LiciNaCit7IliNajavu(reci) || LiciNaCarinskuIliT1(reci));
                if (reci?.Count > 0) return;
            }
            var iscrtana = p.Uradi(PdfCrtac.StranaUPng(pdf, broj), 300, ocr);
            if (broj == 1 && iscrtana?.Count > 0) p.PostaviPrvaJeList(id, LiciNaListIliSpisak(iscrtana, null) || LiciNaCit7IliNajavu(iscrtana) || LiciNaCarinskuIliT1(iscrtana));
        }

        /// <summary>v3.8.1 (N64): ima memorije za drugu OCR mašinu (x86 proces).</summary>
        internal static bool SmeUnapred { get { try { using (var pr = System.Diagnostics.Process.GetCurrentProcess()) return pr.PrivateMemorySize64 <= PredOcrGranicaBajtova; } catch { return true; } } }

        /// <summary>v3.8.1 (N64): čitanje strana unapred za sken sa bar 3 strane; null = redom (1 radnik, Word, uvekOcr).</summary>
        private static PredOcr PokreniPred(byte[] pdf, PdfDocument doc, Ocr ocr, int maxStrana, string id)
        {
            var ukupno = doc.NumberOfPages;
            var poslednja = Math.Min(ukupno, maxStrana);
            var sledeci = ocr.SledeciPdf;
            if (OcrRadnika < 2 || (poslednja < 3 && !(sledeci?.Invoke().Count > 0))) return null;
            var rok = Rok;   // [ThreadStatic] – pomoćna nit ima kopiju
            bool Stani()
            {
                return rok.HasValue && DateTime.Now > rok.Value;
            }
            return new PredOcr(poslednja, (p, s, c) => StranaUnapred(p, s, c, pdf, doc, ukupno, id), ocr.PrepoznajUnapred, () =>
            {
                var svoj = PdfDocument.Open(pdf, new ParsingOptions { UseLenientParsing = true, SkipMissingFonts = true });
                return ((p, s, c) => StranaUnapred(p, s, c, pdf, svoj, ukupno, id), ocr.Pomocni().PrepoznajUnapred, svoj);
            }, Stani, () => !SmeUnapred, id, sledeci == null ? (Func<ICollection<string>, PredOcr.Prilog>)null : poznati =>
            {
                foreach (var (k, b) in ocr.SledeciPdf?.Invoke() ?? new List<(string, byte[])>())
                {
                    if (poznati.Contains(k)) continue;
                    try
                    {
                        var d = PdfDocument.Open(b, new ParsingOptions { UseLenientParsing = true, SkipMissingFonts = true });
                        var n = d.NumberOfPages;
                        return new PredOcr.Prilog { Id = k, Poslednja = Math.Min(n, maxStrana), Resurs = d, Rad = (p, s, c) => StranaUnapred(p, s, c, b, d, n, k) };
                    }
                    catch { return new PredOcr.Prilog { Id = k, Poslednja = 0, Rad = (p, s, c) => { } }; }
                }
                return null;
            }).Pokreni();
        }

        private static List<Strana> ProcitajTekst(byte[] pdf, Ocr ocr, int maxStrana, bool uvekOcr, Func<IEnumerable<Rec>, int> brojSidara, bool izWorda = false)
        {
            var rez = new List<Strana>();
            // v2.9.1 (5.5): blaži režim – PDF bez ugrađenog fonta („Could not find the font with name /Helvetica“) se čita, strana bez teksta ide na OCR
            using (var doc = PdfDocument.Open(pdf, new ParsingOptions { UseLenientParsing = true, SkipMissingFonts = true }))
            {
                string BezDvostrukihSlova(string t, IReadOnlyList<UglyToad.PdfPig.Content.Letter> slova)
                {
                    // „Podebljano“ ispisom istog slova dvaput na (skoro) istom mestu: „KKaazziinn…“ → „Kazin…“
                    if (slova.Count != t.Length || t.Length < 6 || t.Length % 2 != 0) return t;
                    for (int i = 0; i < t.Length; i += 2)
                        if (t[i] != t[i + 1] || Math.Abs(slova[i].GlyphRectangle.Left - slova[i + 1].GlyphRectangle.Left) > slova[i].GlyphRectangle.Width * 0.5 + 0.5) return t;
                    return new string(t.Where((c, i) => i % 2 == 0).ToArray());
                }
                // v3.3.2 (H1, UID 1703 EXA COMPLETA – 19 str. izvozne deklaracije, 391 s): posle carinskih strana zaredom, sledeća strana se prvo čita brzo
                // (110 dpi); puni OCR samo kada liči na tovarni list ili spisak kola
                var carinskihZaredom = 0;
                // v3.8.0 (B4, R-L646 – 4466 „13+3.pdf“: ~40 turskih T1 strana punim OCR-om): T1/carinska strana koju brzo čitanje ne prepozna kao carinsku
                // ide na pun OCR najviše MaxT1PunOcr puta po prilogu (tarifni broj daje A6 preko API-ja); ostale T1 strane – brzo čitanje
                var t1Punih = 0;
                // v3.6.0 (A10): r62 lista čija je prethodna strana kopija lista iz teksta (spisak / dodatni list posle nje su nastavak kopije)
                string kopijaBroja = null;
                // v3.3.0 (D4, UID 1647 – 120 strana, pročitano 60): tekst PDF-a se čita sa svih strana (jeftino, do 400); OCR (skup) samo do maxStrana –
                // strana bez teksta posle toga se ne čita (u napomeni strane i logu)
                var ukupnoStrana = doc.NumberOfPages;
                string idPriloga = null;   // v3.8.1 (N64)
                foreach (var page in doc.GetPages().Take(Math.Max(maxStrana, MaxStranaTeksta)))
                {
                    var s = new Strana { Broj = page.Number };
                    double w = page.Width, h = page.Height;
                    var posleGranice = page.Number > maxStrana;
                    foreach (var wd in page.GetWords())
                    {
                        var t = wd.Text?.Trim();
                        if (string.IsNullOrEmpty(t)) continue;
                        var b = wd.BoundingBox;
                        var vel = wd.Letters.Count > 0 ? wd.Letters.Average(l => l.PointSize) : 0;
                        if (wd.Letters.Any(l => (l.FontName ?? "").IndexOf("Wingdings", StringComparison.OrdinalIgnoreCase) >= 0)) continue; // oznake polja
                        // uspravno odštampani natpisi obrasca (npr. uz r19) se preskaču – osim oznake „© 200x CIT“ (sidro univerzalnog šablona)
                        if (wd.TextOrientation != TextOrientation.Horizontal && !System.Text.RegularExpressions.Regex.IsMatch(t, @"CIT")) continue;
                        var font = wd.Letters.Count > 0 ? (wd.Letters[0].FontName ?? "") : "";
                        var plus = font.IndexOf('+');
                        if (plus >= 0 && plus < font.Length - 1) font = font.Substring(plus + 1); // podskup fonta "AAAAAD+Arial" → "Arial"
                        t = BezDvostrukihSlova(t, wd.Letters);
                        s.Reci.Add(new Rec { T = t, X0 = b.Left / w, X1 = b.Right / w, Y0 = 1 - b.Top / h, Y1 = 1 - b.Bottom / h, Pouzdanost = 0.98, Velicina = vel, Font = izWorda ? Rec.FontWord : font });
                    }
                    if (izWorda)
                    {
                        OznaciBlokove(s.Reci, w, h);
                        s.Izvor = s.Reci.Count > 0 ? IzvorTeksta.Tekst : IzvorTeksta.Nema;
                        var slikaObrasca = VelikaSlika(page, w, h);
                        if (slikaObrasca != null && ocr != null)
                        {
                            // natpisi obrasca su samo na slici: OCR za sidra/natpise; reč na mestu podatka se ne dodaje (podatak je tekstualni sloj)
                            var natpisi = OcrSlike(pdf, page.Number, slikaObrasca, ocr, w, h, out var napW);
                            var podaci = s.Reci.ToList();
                            bool PrekrivaPodatak(Rec r) => podaci.Any(x => r.Cx >= x.X0 - 0.004 && r.Cx <= x.X1 + 0.004 && r.Cy >= x.Y0 - 0.003 && r.Cy <= x.Y1 + 0.003);
                            var dodato = natpisi.Where(r => !PrekrivaPodatak(r)).ToList();
                            s.Reci.AddRange(dodato);
                            s.Napomena = "Word pretvoren u PDF: podaci iz tekstualnog sloja (" + podaci.Count + " reči, " + podaci.Select(x => x.Blok).Distinct().Count() + " blokova), natpisi obrasca OCR-om slike (" + dodato.Count + " reči)" + (napW.Length > 0 ? ", " + napW : "");
                        }
                        rez.Add(s);
                        continue;
                    }
                    // Popunjen PDF obrazac (AcroForm): podaci su vrednosti polja, ne tekst strane (npr. CIT obrazac popunjen u Acrobatu).
                    s.Reci.AddRange(PoljaObrasca(doc, page.Number, w, h));
                    // v2.8.4 (4.1): FreeText anotacije („pisaća mašina“ u Acrobat-u) – podaci kojih nema u tekstu strane
                    var ft = FreeTextAnotacije(page, w, h);
                    s.Reci.AddRange(ft.Where(r => !s.Reci.Any(x => x.T == r.T && Math.Abs(x.Cx - r.Cx) < 0.02 && Math.Abs(x.Cy - r.Cy) < 0.01)));
                    s.Izvor = s.Reci.Count > 0 ? IzvorTeksta.Tekst : IzvorTeksta.Nema;

                    // Pokvaren tekst (font bez ispravne mape znakova): strana se iscrtava i čita OCR-om.
                    if (ocr != null && (uvekOcr || PdfCrtac.TekstPokvaren(s.Reci)))
                    {
                        try
                        {
                            var png = PdfCrtac.StranaUPng(pdf, page.Number);
                            var ocrReci = ocr.Prepoznaj(png, out var nap0, 300);
                            if (ocrReci.Count > 0)
                            {
                                s.Ugao = ocr.PoslednjiUgao; PdfCrtac.ZapamtiUgao(pdf, page.Number, s.Ugao);
                                s.Reci = ocrReci;
                                s.Izvor = IzvorTeksta.Ocr;
                                s.Napomena = "tekst PDF-a je pokvaren (kodiranje fonta) – strana pročitana OCR-om" + (nap0.Length > 0 ? ", " + nap0 : "");
                                rez.Add(s);
                                continue;
                            }
                        }
                        catch (Exception ex) { Oom(ex); s.Napomena = "tekst PDF-a je pokvaren, a iscrtavanje strane nije uspelo (" + ex.Message + ")"; }
                    }

                    var slika = VelikaSlika(page, w, h);
                    // v3.8.2 (B11, N77 – UID 4992: strana od 38 traka slike, bez teksta): strana bez teksta je sken i kada nijedna slika ne pokriva pola strane
                    var sken = slika != null || s.Reci.Count == 0;
                    // v3.3.0 (D1, UID 1647 str. 1: tekst CIM-a u PDF-u, a išla je na OCR – r1/r4 „nečitljivi“): vidljiv tekst PDF-a (ne nevidljivi sloj skenera)
                    // ima prednost nad OCR-om – OCR samo dopunjuje natpise obrasca na mestima bez teksta; strana sa tekstom koja ne liči na obrazac se ne OCR-uje
                    var vidljiv = VidljivTekst(page, s.Reci);
                    if (sken && vidljiv && brojSidara != null && brojSidara(s.Reci) < 3 && !LiciNaObrazac(s.Reci)) sken = false;
                    if (sken && posleGranice)
                    {
                        if (s.Reci.Count == 0) s.Napomena = "strana posle " + maxStrana + ". bez teksta – nije pročitana OCR-om (fakture/MRN se ne čitaju dalje od prepoznavanja)";
                        sken = false;
                    }
                    // v3.3.4 (I1): posle roka obrade maila strana se ne čita OCR-om
                    if (sken && ocr != null && RokIstekao)
                    {
                        s.Napomena = "obrada prekinuta posle " + RokMinuta.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " min – strana nije pročitana (ručna provera)";
                        NeprocitanoPosleRoka++;
                        rez.Add(s);
                        continue;
                    }
                    // v3.3.6 (A2): posle nestanka memorije ostale strane priloga se ne čitaju OCR-om (ručna provera)
                    if (sken && ocr != null && MemorijaPrekinuta)
                    {
                        s.Napomena = "nije pročitana – nestalo memorije u ovom prilogu (OutOfMemory), OCR priloga prekinut (ručna provera)";
                        NeprocitanoZbogMemorije++;
                        rez.Add(s);
                        continue;
                    }
                    // v3.6.0 (A10): sken sa nevidljivim slojem teksta (skener sa OCR-om, 2103_001.pdf) – kopija poznatog lista se prepoznaje po tom sloju, bez OCR-a
                    if (sken && ocr != null && Poznato != null && !uvekOcr && ukupnoStrana >= 5 && page.Number >= 2 && s.Reci.Count >= 20
                        && KopijaPoznatog(s.Reci, Poznato, kopijaBroja, out var brojSloja) is string kopijaSloja)
                    {
                        kopijaBroja = brojSloja;
                        s.Izvor = IzvorTeksta.Ocr; s.KopijaIzTeksta = true;
                        s.Napomena = kopijaSloja + " – po sloju teksta skena, bez OCR-a i API-ja (v3.6.0 A10)";
                        KopijaBezOcr++;
                        carinskihZaredom = 0;
                        rez.Add(s);
                        continue;
                    }
                    // v3.8.0 (B4, M10 – UID 4466 „13+3.pdf“ str. 7: EUR.1 4120×5905 px sa slojem teksta skenera, pun OCR ~4 min): A3 i za stranu sa slojem
                    // teksta – u skenu čija prva strana nije tovarni list, spisak, CIT 7 ni najava, strana čiji sloj teksta (≥ 30 reči) ne liči na list, spisak,
                    // CIT 7, najavu ni carinsku/T1 se razvrstava po tom sloju, bez OCR-a (odluka 2.12.: ostale strane samo razvrstati)
                    if (sken && ocr != null && !uvekOcr && ukupnoStrana >= 5 && page.Number >= 2 && s.Reci.Count >= 30)
                    {
                        var prva0 = rez.FirstOrDefault(x => x.Broj == 1);
                        if (prva0 != null && prva0.Reci.Count > 0 && !LiciNaListIliSpisak(prva0.Reci, brojSidara) && !LiciNaCit7IliNajavu(prva0.Reci) && !LiciNaCarinskuIliT1(prva0.Reci)
                            // R-L646: i carinska/T1 strana sa slojem teksta skenera (EUR.1 str. 7, 4120×5905 px) – sloj već nosi tekst (MRN, tarifa); tarifu potvrđuje A6
                            && !LiciNaListIliSpisak(s.Reci, brojSidara) && !LiciNaCit7IliNajavu(s.Reci))
                        {
                            s.Izvor = IzvorTeksta.Ocr;
                            s.Napomena = "prateća strana (prilog bez tovarnog lista na prvoj strani) – razvrstana po sloju teksta skena, bez OCR-a (v3.8.0 B4)";
                            kopijaBroja = null;
                            carinskihZaredom = 0;
                            rez.Add(s);
                            continue;
                        }
                    }
                    // v3.8.1 (N64): od prve strane skena ostale strane čita i pomoćna nit; strana koju ona već čita se sačeka (za to vreme glavni tok čita sledeću)
                    if (sken && ocr != null && !uvekOcr)
                    {
                        idPriloga = idPriloga ?? Prilozi.Prilog.Sha256(pdf);
                        if (ocr.Pred == null && (page.Number < Math.Min(ukupnoStrana, maxStrana) - 1 || ocr.SledeciPdf != null)) ocr.Pred = PokreniPred(pdf, doc, ocr, maxStrana, idPriloga);
                        if (ocr.Pred != null)
                        {
                            if (ocr.Pred.TekuciId != idPriloga) ocr.Pred.Nastavi(idPriloga, Math.Min(ukupnoStrana, maxStrana), (p, x, c) => StranaUnapred(p, x, c, pdf, doc, ukupnoStrana, idPriloga));
                            if (rez.FirstOrDefault(x => x.Broj == 1) is Strana p1)
                                ocr.Pred.PostaviPrvaJeList(idPriloga, p1.Reci.Count == 0 || LiciNaListIliSpisak(p1.Reci, brojSidara) || LiciNaCit7IliNajavu(p1.Reci) || LiciNaCarinskuIliT1(p1.Reci));
                            ocr.Pred.NaStrani(page.Number);
                        }
                    }
                    if (sken && ocr != null) { Oslobodi(); Napredak?.Invoke("strana " + page.Number + "/" + ukupnoStrana + " (OCR)"); }
                    // v3.3.4 (C4, UID 1766 str. 1–10 i 21–26, UID 1772 str. 7–37, UID 1784 str. 1–4, 8): u skenu sa 5+ strana svaka strana posle prve se prvo čita
                    // brzo (110 dpi); carinska i prateća strana (deklaracija, T1, MRN/LRN, EUR.1, faktura, dobavnica, specifikacija, zapisnik) ostaje samo
                    // zapisana – puni OCR samo za tovarni list, spisak kola, CIT 7 i najavu
                    if (sken && ocr != null && (carinskihZaredom >= 2 || (ukupnoStrana >= 5 && page.Number >= 2)) && !uvekOcr && s.Reci.Count < 20)
                    {
                        List<Rec> brzo = null;
                        try { brzo = ocr.Prepoznaj(PdfCrtac.StranaUPng(pdf, page.Number, 110), out _, 110); } catch (Exception ex) { Oom(ex); brzo = null; }
                        // v3.6.0 (A10): kopija lista / spiska koji je u istom mailu već pročitan iz teksta – bez punog OCR-a i bez API-ja
                        if (KopijaPoznatog(brzo, Poznato, kopijaBroja, out var brojBrzo) is string kopija)
                        {
                            kopijaBroja = brojBrzo;
                            s.Reci = brzo; s.Izvor = IzvorTeksta.Ocr; s.Ugao = ocr.PoslednjiUgao; s.KopijaIzTeksta = true;
                            s.Napomena = kopija + " – brzo čitanje 110 dpi, bez punog OCR-a i API-ja (v3.6.0 A10)";
                            PdfCrtac.ZapamtiUgao(pdf, page.Number, s.Ugao);
                            KopijaBezOcr++;
                            carinskihZaredom = 0;
                            rez.Add(s);
                            continue;
                        }
                        var t1Preko = brzo != null && t1Punih >= MaxT1PunOcr && !LiciNaCit7IliNajavu(brzo) && LiciNaCarinskuIliT1(brzo);
                        if (brzo != null && brzo.Count > 0 && !LiciNaListIliSpisak(brzo, brojSidara) && (carinskihZaredom >= 2 || LiciNaCarinsku(brzo) || t1Preko))
                        {
                            s.Reci = brzo; s.Izvor = IzvorTeksta.Ocr; s.Ugao = ocr.PoslednjiUgao;
                            s.Napomena = t1Preko && !LiciNaCarinsku(brzo) && carinskihZaredom < 2
                                ? "T1/carinska strana posle " + MaxT1PunOcr + " pune – brzo čitanje 110 dpi, bez punog OCR-a (v3.8.0 B4)"
                                : "carinska/prateća strana – brzo čitanje 110 dpi, bez punog OCR-a (v3.3.4 C4)";
                            kopijaBroja = null;
                            PdfCrtac.ZapamtiUgao(pdf, page.Number, s.Ugao);
                            if (LiciNaCarinsku(brzo)) carinskihZaredom++; else carinskihZaredom = 0;
                            rez.Add(s);
                            continue;
                        }
                        // v3.7.0 (A3, R-L622 – UID 4245: pet skenova faktura/sertifikata, 72 str. punim OCR-om = 20 min, 6454.pdf prekinut): u skenu čija prva strana
                        // nije tovarni list, spisak, CIT 7 ni najava, prateća strana (faktura, sertifikat, ostalo) se samo razvrstava brzim čitanjem (odluka 2.12.)
                        var prva = rez.FirstOrDefault(x => x.Broj == 1);
                        if (brzo != null && brzo.Count >= 30 && ukupnoStrana >= 5 && prva != null && prva.Reci.Count > 0
                            && !LiciNaListIliSpisak(prva.Reci, brojSidara) && !LiciNaCit7IliNajavu(prva.Reci) && !LiciNaCarinskuIliT1(prva.Reci)
                            && !LiciNaListIliSpisak(brzo, brojSidara) && !LiciNaCit7IliNajavu(brzo) && !LiciNaCarinskuIliT1(brzo))
                        {
                            s.Reci = brzo; s.Izvor = IzvorTeksta.Ocr; s.Ugao = ocr.PoslednjiUgao;
                            s.Napomena = "prateća strana (prilog bez tovarnog lista na prvoj strani) – brzo čitanje 110 dpi, bez punog OCR-a (v3.7.0 A3)";
                            kopijaBroja = null;
                            PdfCrtac.ZapamtiUgao(pdf, page.Number, s.Ugao);
                            carinskihZaredom = 0;
                            rez.Add(s);
                            continue;
                        }
                        if (brzo != null && LiciNaCarinskuIliT1(brzo) && !LiciNaListIliSpisak(brzo, brojSidara) && !LiciNaCit7IliNajavu(brzo)) t1Punih++;
                    }
                    if (sken && ocr != null)
                    {
                        List<Rec> ocrReci = null;
                        string nap = "";
                        // 1) slika skena direktno (JPEG/PNG)
                        // v3.8.2 (B11): strana sa više slojeva ili traka (MRC, 4975) se iscrtava cela – pojedinačna slika nema ceo tekst
                        if (slika != null && !Slojevita(page, slika) && SlikaBajtovi(slika, out var bajtovi))
                        {
                            var dpi = DpiSlike(slika);
                            try
                            {
                                // v3.8.1 (A1): sken preko 20 Mpx se čita na 200 dpi
                                ocrReci = ocr.Prepoznaj(SvediVeliku(bajtovi, slika.WidthInSamples, slika.HeightInSamples, ref dpi), out nap, dpi);
                                // v2.8.4 (2): OCR čita sirovu sliku, a PDFium iscrtava stranu okrenutu za /Rotate strane – ugao za iscrtavanje je
                                // ugao sirove slike minus /Rotate (skener čuva položenu sliku i /Rotate 90, pa je iscrtana strana već uspravna)
                                var rotStrane = ((page.Rotation.Value % 360) + 360) % 360;
                                s.Ugao = ((ocr.PoslednjiUgao - rotStrane) % 360 + 360) % 360;
                                var bb = slika.Bounds;
                                // Koordinate OCR-a su u odnosu na sliku → u odnosu na stranu. Okrenut sken (v2.8.4): slika pokriva stranu, pa su
                                // koordinate u odnosu na okrenutu sliku isto što i u odnosu na okrenutu stranu.
                                if (ocr.PoslednjiUgao == 0 && rotStrane == 0)
                                    foreach (var r in ocrReci)
                                    {
                                        r.X0 = (bb.Left + r.X0 * bb.Width) / w; r.X1 = (bb.Left + r.X1 * bb.Width) / w;
                                        r.Y0 = 1 - (bb.Top - r.Y0 * bb.Height) / h; r.Y1 = 1 - (bb.Top - r.Y1 * bb.Height) / h;
                                    }
                            }
                            catch (Exception ex) { Oom(ex); ocrReci = null; nap = "sken nije pročitan direktno (" + ex.Message + ")"; }
                        }
                        // 2) format slike koji Tesseract ne učitava (JBIG2, CCITT, JPEG2000…): strana se iscrtava PDFium-om
                        if (ocrReci == null || ocrReci.Count == 0)
                        {
                            try
                            {
                                ocrReci = ocr.Prepoznaj(PdfCrtac.StranaUPng(pdf, page.Number), out var nap2, 300);
                                s.Ugao = ocr.PoslednjiUgao;
                                nap = "sken pročitan posle iscrtavanja strane" + (nap2.Length > 0 ? ", " + nap2 : "");
                            }
                            catch (Exception ex) { Oom(ex); ocrReci = new List<Rec>(); nap = (nap.Length > 0 ? nap + "; " : "") + "iscrtavanje skena nije uspelo (" + ex.Message + ")"; }
                        }
                        s.Napomena = ocrReci.Count == 0 && s.Reci.Count == 0 && nap.Length == 0 ? "strana bez teksta (OCR iscrtane strane prazan)" : nap;
                        PdfCrtac.ZapamtiUgao(pdf, page.Number, s.Ugao);
                        if (ocrReci.Count > 0)
                        {
                            // Sken sa "nevidljivim" tekstom koji je napravio skener (često loš): ako naš OCR prepozna više naziva
                            // rubrika CIM obrasca, koristi se samo naš OCR; inače se tekst iz PDF-a dopunjuje OCR rečima.
                            // Okrenut sken (v2.8.4): tekst skenera je u koordinatama neokrenute strane – koristi se samo OCR.
                            if (vidljiv && s.Reci.Count > 0)
                            {
                                // tekst PDF-a ostaje; OCR samo gde nema teksta (natpisi obrasca sa slike)
                                var dodato = 0;
                                if (s.Ugao == 0 && page.Rotation.Value % 360 == 0)
                                    foreach (var r in ocrReci)
                                        if (!s.Reci.Any(x => Math.Abs(x.Cx - r.Cx) < 0.015 && Math.Abs(x.Cy - r.Cy) < 0.008)) { s.Reci.Add(r); dodato++; }
                                s.Napomena += (s.Napomena.Length > 0 ? "; " : "") + "tekst PDF-a ima prednost (OCR dopunio " + dodato + " reči natpisa)";
                                s.Ugao = 0;
                                rez.Add(s);
                                continue;
                            }
                            if (s.Ugao != 0 || page.Rotation.Value % 360 != 0) { s.Reci = ocrReci; }
                            else if (s.Reci.Count > 0 && brojSidara != null && brojSidara(ocrReci) > brojSidara(s.Reci))
                            {
                                s.Reci = ocrReci;
                                s.Napomena += (s.Napomena.Length > 0 ? "; " : "") + "tekst skenera zamenjen OCR-om";
                            }
                            else
                                foreach (var r in ocrReci)
                                    if (!s.Reci.Any(x => Math.Abs(x.Cx - r.Cx) < 0.01 && Math.Abs(x.Cy - r.Cy) < 0.006))
                                        s.Reci.Add(r);
                            s.Izvor = IzvorTeksta.Ocr;
                        }
                    }
                    // v3.6.0 (A10): posle punog OCR-a – prva strana lista koji je u mailu već pročitan iz teksta (ista r62 i masa r25): zapisuje se kao kopija
                    // (bez API-ja i pravila), a nastavak tog lista se ne čita punim OCR-om
                    kopijaBroja = null;
                    // code-review 3.6.0: samo u skenu sa 5+ strana i posle prve – kratak sken (overeni konačni list uz tekstualnu radnu verziju) se čita ceo (pečat r58a)
                    if (s.Izvor == IzvorTeksta.Ocr && Poznato != null && !uvekOcr && ukupnoStrana >= 5 && page.Number >= 2 && KopijaPoznatog(s.Reci, Poznato, null, out var brojPunog) is string kopijaPunog && brojPunog != null)
                    {
                        s.KopijaIzTeksta = true; kopijaBroja = brojPunog;
                        s.Napomena += (s.Napomena.Length > 0 ? "; " : "") + kopijaPunog + " – posle OCR-a, bez API-ja (v3.6.0 A10)";
                        KopijaBezOcr++;
                        carinskihZaredom = 0;
                        rez.Add(s);
                        continue;
                    }
                    // v3.3.2 (H1): niz carinskih strana (deklaracija, EUR.1, T1, faktura) bez obrasca lista i bez brojeva kola
                    if (s.Izvor == IzvorTeksta.Ocr) { if (LiciNaCarinsku(s.Reci) && !LiciNaListIliSpisak(s.Reci, brojSidara)) carinskihZaredom++; else carinskihZaredom = 0; }
                    rez.Add(s);
                }
            }
            return rez;
        }

        private static readonly System.Text.RegularExpressions.Regex CarinskeReci = new System.Text.RegularExpressions.Regex(
            @"(?i)\b(dichiarazione|esportazione|dogana|customs|declaration|d[eé]claration|zoll|carin\w*|deklarac\w*|eori|exporter|esportatore|movement certificate|accompanying document|documento di accompagnamento|tariff|nomenclatur\w*|consignor|destinatario|valuta|invoice|fattura|faktura|ra[cč]un|rechnung|proforma|dobavnic\w*|dostavnic\w*|lieferschein|delivery note|packing list|specifikacij\w*|specification|zapisnik|protokol|lrn|mrn|eur\.?\s?1|tranzit\w*|transit|izvoz\w*|ausfuhr\w*|versand\w*|gümrük|beyanname|fatura|irsaliye|tovorni list za|carinarnica)\b|\b\d{2}[A-Z]{2}[A-Z0-9]{14}\b",
            System.Text.RegularExpressions.RegexOptions.Compiled);

        /// <summary>v3.3.2 (H1): strana liči na carinski dokument (bar tri carinske reči / MRN).</summary>
        internal static bool LiciNaCarinsku(List<Rec> reci) => CarinskeReci.Matches(string.Join(" ", reci.Select(r => r.T))).Count >= 3;

        /// <summary>v3.8.0 (B4, R-L646): najviše toliko T1/carinskih strana po prilogu ide na pun OCR kada ih brzo čitanje ne prepozna kao carinske.</summary>
        internal const int MaxT1PunOcr = 2;

        /// <summary>v3.7.0 (A3, test Holcim_opet: T1 str. 5 nosi NHM 262190): carinski dokument (EX/VDD, T1/T2, MRN, EUR.1) – A3 ga ne preskače (pravilo C4 3.3.4 važi kao ranije).</summary>
        internal static bool LiciNaCarinskuIliT1(List<Rec> reci) => LiciNaCarinsku(reci)
            || System.Text.RegularExpressions.Regex.IsMatch(string.Join(" ", reci.Select(r => r.T)), @"(?i)\b(mrn|t1|t2|tad|ead|vdd|eur\.?\s?1|deklaracij\w*|declaration|zollanmeldung|carin\w*|customs|zoll\w*|tranzit\w*|transit)\b");

        /// <summary>v3.7.0 (A3): strana liči na CIT 7 (naknadni nalog) ili najavu voza – čita se punim OCR-om.</summary>
        internal static bool LiciNaCit7IliNajavu(List<Rec> reci) =>
            System.Text.RegularExpressions.Regex.IsMatch(string.Join(" ", reci.Select(r => r.T)),
                @"(?i)\b(cit\s*7|nachtr[äa]gliche|naknadn\w*\s+nalog|subsequent\s+order|najav\w*|avis\w*|announcement|ank[üu]ndigung|zg[łl]oszeni\w*|vagon\w*|wagon\w*|waggon\w*|wagen\w*|wag[oó]n\w*|cim|cuv|smgs|frachtbrief|consignment|lettre\s+de\s+voiture|tovarni|teretnic\w*)\b");

        /// <summary>v3.3.2 (H1): strana liči na tovarni list (natpisi rubrika, obrazac) ili spisak kola (bar dva broja kola sa ispravnom kontrolnom cifrom).</summary>
        internal static bool LiciNaListIliSpisak(List<Rec> reci, Func<IEnumerable<Rec>, int> brojSidara)
        {
            if ((brojSidara?.Invoke(reci) ?? 0) >= 3 || LiciNaObrazac(reci)) return true;
            var t = string.Join(" ", reci.Select(r => r.T));
            if (System.Text.RegularExpressions.Regex.IsMatch(t, @"(?i)\b(cim|cuv|frachtbrief|lettera di vettura|wagenbrief|tovarni list|spisak kola|wagenliste|wagon list|teretnica)\b")) return true;
            return System.Text.RegularExpressions.Regex.Matches(t, @"(?<!\d)(?:\d[ \-]?){11}\d(?!\d)").Cast<System.Text.RegularExpressions.Match>()
                .Count(m => Baza.BrojKolaUic.KontrolnaIspravna(System.Text.RegularExpressions.Regex.Replace(m.Value, @"\D", ""))) >= 2;
        }

        /// <summary>
        /// OCR slike obrasca (Word → PDF): slika manje rezolucije (EMF iz Word-a je često ~120 dpi) se uvećava na ~300 dpi pre OCR-a,
        /// jer su natpisi obrasca sitni (5–6 pt). Koordinate su u odnosu na stranu. Ako slika ne može da se pročita direktno, OCR
        /// iscrtane strane.
        /// </summary>
        private static List<Rec> OcrSlike(byte[] pdf, int brojStrane, IPdfImage slika, Ocr ocr, double w, double h, out string nap)
        {
            nap = "";
            try
            {
                if (SlikaBajtovi(slika, out var bajtovi))
                {
                    var bb = slika.Bounds;
                    var dpi = slika.WidthInSamples / Math.Max(bb.Width / 72.0, 0.1);
                    if (dpi < 220)
                        using (var ulaz = System.Drawing.Image.FromStream(new System.IO.MemoryStream(bajtovi)))
                        {
                            var k = 300.0 / dpi;
                            using (var veca = new System.Drawing.Bitmap((int)(ulaz.Width * k), (int)(ulaz.Height * k)))
                            using (var g = System.Drawing.Graphics.FromImage(veca))
                            using (var ms = new System.IO.MemoryStream())
                            {
                                g.Clear(System.Drawing.Color.White);
                                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                                g.DrawImage(ulaz, 0, 0, veca.Width, veca.Height);
                                veca.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                                bajtovi = ms.ToArray();
                                dpi = 300;
                            }
                        }
                    var reci = ocr.Prepoznaj(bajtovi, out nap, (int)Math.Round(dpi));
                    foreach (var r in reci)
                    {
                        r.X0 = (bb.Left + r.X0 * bb.Width) / w; r.X1 = (bb.Left + r.X1 * bb.Width) / w;
                        r.Y0 = 1 - (bb.Top - r.Y0 * bb.Height) / h; r.Y1 = 1 - (bb.Top - r.Y1 * bb.Height) / h;
                    }
                    if (reci.Count > 0) return reci;
                }
                var sve = ocr.Prepoznaj(PdfCrtac.StranaUPng(pdf, brojStrane), out nap, 300);
                nap = "OCR iscrtane strane" + (nap.Length > 0 ? ", " + nap : "");
                return sve;
            }
            catch (Exception ex) { Oom(ex); nap = "OCR slike obrasca nije uspeo (" + ex.Message + ")"; return new List<Rec>(); }
        }

        /// <summary>
        /// Blokovi teksta (Word okviri): reči istog reda bez većeg razmaka (≤ 6 mm) čine segment; segmenti jedan ispod drugog
        /// (razmak manji od visine reda, levi kraj do 4 mm ili preklapanje po širini) čine blok. Rubrika bloka se određuje po
        /// većem delu teksta (CimSablon.Rasporedi), ne po početku reda.
        /// </summary>
        internal static void OznaciBlokove(List<Rec> reci, double sirinaPt, double visinaPt)
        {
            if (reci.Count == 0) return;
            double mmX = 72 / 25.4 / sirinaPt;   // 1 mm u normalizovanim koordinatama (širina)
            // 1) redovi: reči čiji se centri po visini razlikuju manje od 60 % visine reda (reč malo iznad reda ostaje u redu)
            var redovi = new List<List<Rec>>();
            foreach (var r in reci.OrderBy(x => x.Cy))
            {
                var red = redovi.LastOrDefault();
                if (red != null && Math.Abs(red.Average(x => x.Cy) - r.Cy) < Math.Max(r.Visina, red.Max(x => x.Visina)) * 0.6) red.Add(r);
                else redovi.Add(new List<Rec> { r });
            }
            // 2) segmenti: u redu, po širini, razmak do 6 mm
            var segmenti = new List<List<Rec>>();
            foreach (var red in redovi)
            {
                List<Rec> seg = null;
                foreach (var r in red.OrderBy(x => x.X0))
                {
                    if (seg == null || r.X0 - seg.Max(x => x.X1) > 6 * mmX) segmenti.Add(seg = new List<Rec>());
                    seg.Add(r);
                }
            }
            // 2) blokovi: segmenti jedan ispod drugog, poravnati levo ili preklopljeni po širini (union-find)
            var roditelj = Enumerable.Range(0, segmenti.Count).ToArray();
            int Koren(int i) { while (roditelj[i] != i) i = roditelj[i] = roditelj[roditelj[i]]; return i; }
            var okv = segmenti.Select(sg => (x0: sg.Min(x => x.X0), x1: sg.Max(x => x.X1), y0: sg.Min(x => x.Y0), y1: sg.Max(x => x.Y1), v: sg.Max(x => x.Visina))).ToList();
            for (int i = 0; i < segmenti.Count; i++)
                for (int j = 0; j < segmenti.Count; j++)
                {
                    if (i == j || okv[j].y0 < okv[i].y0) continue;
                    var razmak = okv[j].y0 - okv[i].y1;
                    if (razmak < -0.5 * okv[i].v || razmak > Math.Max(okv[i].v, okv[j].v) * 1.0) continue;
                    var preklop = Math.Min(okv[i].x1, okv[j].x1) - Math.Max(okv[i].x0, okv[j].x0);
                    var uza = Math.Min(okv[i].x1 - okv[i].x0, okv[j].x1 - okv[j].x0);
                    if (Math.Abs(okv[i].x0 - okv[j].x0) <= 4 * mmX || preklop > 0.5 * uza) roditelj[Koren(j)] = Koren(i);
                }
            var brojevi = new Dictionary<int, int>();
            for (int i = 0; i < segmenti.Count; i++)
            {
                var k = Koren(i);
                if (!brojevi.TryGetValue(k, out var b)) brojevi[k] = b = brojevi.Count + 1;
                foreach (var r in segmenti[i]) r.Blok = b;
            }
        }

        /// <summary>Slika koja pokriva bar polovinu strane (sken); null ako je nema.</summary>
        private static IPdfImage VelikaSlika(Page page, double w, double h)
        {
            try
            {
                return page.GetImages()
                    .Where(i => i.Bounds.Width * i.Bounds.Height >= 0.5 * w * h && i.WidthInSamples >= 600)
                    .OrderByDescending(i => i.Bounds.Width * i.Bounds.Height).FirstOrDefault();
            }
            catch { return null; }
        }

        /// <summary>v3.8.2 (B11): ostale slike strane pokrivaju bar 5 % strane – sken u slojevima (MRC: pozadina + maske sa tekstom); tekst je tek na iscrtanoj strani.</summary>
        private static bool Slojevita(Page page, IPdfImage velika)
        {
            try
            {
                return page.GetImages().Where(i => !ReferenceEquals(i, velika) && !i.Bounds.Equals(velika.Bounds)).Sum(i => i.Bounds.Width * i.Bounds.Height) >= 0.05 * page.Width * page.Height
                    || page.GetImages().Count(i => i.Bounds.Equals(velika.Bounds)) > 1;
            }
            catch { return true; }
        }

        private static bool SlikaBajtovi(IPdfImage img, out byte[] bajtovi)
        {
            bajtovi = null;
            try
            {
                var filter = img.ImageDictionary.Data.TryGetValue("Filter", out var f) ? f.ToString() : "";
                if (filter.Contains("DCTDecode")) { bajtovi = img.RawBytes.ToArray(); return true; }   // JPEG
                if (img.TryGetPng(out var png)) { bajtovi = png; return true; }
            }
            catch { }
            return false;
        }
    }
}
