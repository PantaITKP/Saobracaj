using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Tesseract;

namespace Saobracaj.Agent.CimProvera.Citanje
{
    /// <summary>
    /// Lokalni OCR (Tesseract, besplatan, open source – Apache 2.0). Radi samo na serveru, bez interneta i bez ključeva.
    /// Jezici: tessdata\*.traineddata (eng, deu, fra, srp, srp_latn, ces, tur…). Orijentacija strane se prepoznaje (osd).
    /// </summary>
    internal sealed class Ocr : IDisposable
    {
        private readonly string tessdata;
        private readonly string jezici;
        private readonly List<string> dodatni;
        private readonly double minPouzdanostReci;
        private TesseractEngine engine;
        private readonly Dictionary<string, TesseractEngine> sDodatnim = new Dictionary<string, TesseractEngine>();
        private TesseractEngine osd;
        private readonly object sync = new object();

        public Ocr(string tessdata, string jezici, double minPouzdanostReci = 0.3, string dodatniJezici = "")
        {
            this.tessdata = tessdata; this.jezici = jezici; this.minPouzdanostReci = minPouzdanostReci;
            dodatni = (dodatniJezici ?? "").Split(new[] { '+', ',', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim())
                .Where(x => File.Exists(Path.Combine(tessdata, x + ".traineddata"))).ToList();
        }

        /// <summary>
        /// Jezici koji se dodaju u drugom čitanju strane kada tekst prvog čitanja pokazuje obrazac te zemlje (svi jezici
        /// odjednom kvare OCR: npr. "àîàîhnà…" umesto "Povelyanovo").
        /// </summary>
        private static readonly Dictionary<string, string[]> NagovestajJezika = new Dictionary<string, string[]>
        {
            // samo natpisi obrasca (ne imena zemalja iz adresa: "Italia" u adresi primaoca ne znači italijanski obrazac)
            ["hun"] = new[] { "fuvarlevel", "felado", "cimzett", "rendeltetesi" },
            ["ita"] = new[] { "lettera di vettura", "mittente", "destinatario", "stazione di destinazione" },
            ["ron"] = new[] { "scrisoare de trasura", "expeditor", "destinatar" },
            ["bul"] = new[] { "tovaritelnica", "izprastac", "izpraschach", "poluchatel" },
            ["slv"] = new[] { "tovorni list", "prejemnik", "postaja" },
            ["hrv"] = new[] { "kolodvor", "primatelj", "posiljatelj", "teretni list", "prijevozni" },
            // v3.6.0 (A12): češki/slovački i turski obrazac – deluje samo kada je jezik u OcrDodatniJezici (podešavanje servera menja korisnik)
            ["ces"] = new[] { "nakladni list", "nakladny list", "odesilatel", "odosielatel", "prijemce", "prijemca" },
            ["tur"] = new[] { "hamule senedi", "gonderen", "gonderici", "varis istasyonu" },
        };

        /// <summary>Reč-smeće OCR-a (npr. "àîàîààî", "jjjj"): većina znakova su akcentovana slova bez smisla ili isto slovo ponovljeno.</summary>
        internal static bool Smece(string t)
        {
            if (string.IsNullOrEmpty(t) || t.Length < 3) return false;
            int akc = t.Count(c => "àáâãäåèéêëìíîïòóôõöùúûüýÿ".IndexOf(char.ToLowerInvariant(c)) >= 0);
            return akc >= t.Length * 0.4 || System.Text.RegularExpressions.Regex.IsMatch(t, @"(.)\1{3,}");
        }

        /// <summary>Ocena čitanja: zbir pouzdanosti reči koje nisu smeće (smeće se računa negativno).</summary>
        private static double Ocena(List<Rec> r) => r.Sum(w => Smece(w.T) ? -w.Pouzdanost : w.Pouzdanost);

        private List<string> DodatniZa(List<Rec> reci)
        {
            if (dodatni.Count == 0 || reci.Count == 0) return new List<string>();
            var t = " " + Saobracaj.Common.Text.TekstUtil.Kljuc(string.Join(" ", reci.Select(r => r.T))) + " ";
            return dodatni.Where(j => NagovestajJezika.TryGetValue(j, out var k) && k.Any(x => t.Contains(" " + x))).ToList();
        }

        public static bool Dostupan(string tessdata, string jezici, out string razlog)
        {
            razlog = null;
            if (!Directory.Exists(tessdata)) { razlog = "nema foldera " + tessdata; return false; }
            foreach (var j in jezici.Split('+'))
                if (!File.Exists(Path.Combine(tessdata, j + ".traineddata"))) { razlog = "nema " + j + ".traineddata u " + tessdata; return false; }
            return true;
        }

        private TesseractEngine Engine() => engine ?? (engine = new TesseractEngine(tessdata, jezici, EngineMode.LstmOnly));

        /// <summary>OCR slike (JPEG/PNG/TIFF bajtovi). Koordinate reči su relativne (0–1) u odnosu na sliku posle ispravljanja orijentacije.</summary>
        private List<Rec> Prepoznaj0(byte[] slika, out string napomena, int dpi)
        {
            napomena = "";
            lock (sync)
            {
                using (var original = Pix.LoadFromMemory(slika))
                {
                    if (original.XRes <= 1) { original.XRes = Math.Max(150, Math.Min(dpi, 600)); original.YRes = original.XRes; }
                    List<Rec> prvo;
                    using (var page = Engine().Process(original, PageSegMode.SparseText))
                        prvo = Reci(page, original.Width, original.Height);
                    // Drugo čitanje sa jezikom zemlje obrasca (hun/ita/ron/bul/slv/hrv) – zadržava se bolje čitanje.
                    var jez = DodatniZa(prvo);
                    if (jez.Count > 0)
                    {
                        var kljuc = jezici + "+" + string.Join("+", jez);
                        if (!sDodatnim.TryGetValue(kljuc, out var e2)) sDodatnim[kljuc] = e2 = new TesseractEngine(tessdata, kljuc, EngineMode.LstmOnly);
                        List<Rec> sa;
                        using (var page = e2.Process(original, PageSegMode.SparseText))
                            sa = Reci(page, original.Width, original.Height);
                        if (Ocena(sa) > Ocena(prvo)) { prvo = sa; napomena = "OCR sa jezikom: " + string.Join(", ", jez); }
                    }
                    PoslednjiUgao = 0;
                    // v2.8.4 (2): orijentacija se proverava kada čitanje nije pouzdano (ispod 0,75) – položeni skenovi (3507×2480,
                    // sadržaj zarotiran za 90°) daju 0,63–0,69 i ranije nisu okretani (prag je bio 0,6).
                    var dobro = prvo.Count >= 40 && Prosek(prvo) >= 0.75;
                    if (!dobro)
                    {
                        var polozena = original.Width > original.Height * 1.15;
                        // 1) Tesseract OSD; 2) ako OSD nije siguran: proba 90° i 270° (položena slika ili vrlo loše čitanje)
                        var osd = Orijentacija(original);
                        var probe = new List<int>();
                        if (osd != 0) probe.Add(osd == 90 ? 270 : osd == 270 ? 90 : 180);
                        // v3.2 (odluka 24.11., 009 „CIM i CIT23 za overu“): naopako skenirana strana (180°) daje 0,71 – OSD nije siguran, pa se
                        // 180° uvek proba kada čitanje nije pouzdano; prihvata se samo uz jasno bolje čitanje (kao 90/270)
                        if (!probe.Contains(180)) probe.Add(180);
                        if (polozena || Prosek(prvo) < 0.6) foreach (var u in new[] { 90, 270 }) if (!probe.Contains(u)) probe.Add(u);
                        var najbolje = prvo; var najboljiUgao = 0;
                        List<Rec> Proba(int cw)
                        {
                            using (var pix = Okreni(original, cw))
                            using (var page = Engine().Process(pix, PageSegMode.SparseText)) return Reci(page, pix.Width, pix.Height);
                        }
                        var gotove = ProbeUParalelnom(slika, dpi, probe, Proba);
                        for (var i = 0; i < probe.Count; i++)
                        {
                            var r = gotove?[i] ?? Proba(probe[i]);
                            // okretanje se prihvata samo uz jasno bolje čitanje (bar 15 %)
                            if (Ocena(r) > Ocena(najbolje) * 1.15 && Prosek(r) > Prosek(najbolje)) { najbolje = r; najboljiUgao = probe[i]; }
                        }
                        if (najboljiUgao != 0)
                        {
                            napomena = (napomena.Length > 0 ? napomena + ", " : "") + "strana okrenuta za " + najboljiUgao + "° (pouzdanost " + Prosek(prvo).ToString("0.00") + " → " + Prosek(najbolje).ToString("0.00") + ")";
                            prvo = najbolje; PoslednjiUgao = najboljiUgao;
                        }
                    }
                    // v2.8.4 (2): crno-beli sken (1-bit, CCITT): sivi tonovi, uvećanje sa zaglađivanjem (blago zamućenje ivica) i ispravljanje
                    // nagiba pre OCR-a – zadržava se bolje čitanje
                    if (Prosek(prvo) < 0.8 && CrnoBela(slika))
                    {
                        var pre = Prosek(prvo);
                        using (var okrenut = Okreni(original, PoslednjiUgao))
                        using (var siva = okrenut.Depth == 1 ? okrenut.ConvertTo8(0) : okrenut.Depth == 32 ? okrenut.ConvertRGBToGray() : okrenut.Clone())
                        using (var veca = siva.Scale(1.5f, 1.5f))
                        using (var ravna = veca.Deskew())
                        {
                            ravna.XRes = (int)Math.Round(original.XRes * 1.5); ravna.YRes = ravna.XRes;
                            List<Rec> r;
                            using (var page = Engine().Process(ravna, PageSegMode.SparseText)) r = Reci(page, ravna.Width, ravna.Height);
                            if (Ocena(r) > Ocena(prvo) && Prosek(r) >= pre)
                            {
                                napomena = (napomena.Length > 0 ? napomena + ", " : "") + "crno-beli sken: sivi tonovi, uvećanje i ispravljanje nagiba (pouzdanost " + pre.ToString("0.00") + " → " + Prosek(r).ToString("0.00") + ")";
                                prvo = r;
                            }
                            else napomena = (napomena.Length > 0 ? napomena + ", " : "") + "crno-beli sken: obrada ne poboljšava čitanje (" + pre.ToString("0.00") + " → " + Prosek(r).ToString("0.00") + ")";
                        }
                    }
                    return prvo;
                }
            }
        }

        /// <summary>
        /// v3.4.0 (A10/N23, UID 3853: 5 min 8 s OCR-a 14 strana da bi se utvrdilo „isti list kao 3807“ – isti JPEG strana, a PDF ponovo sačuvan pod drugim
        /// imenom, pa keš priloga (heš celog fajla) nije pomogao): keš OCR-a po hešu slike (bajtovi koji idu u Tesseract), dpi-ju, jezicima, pragu reči i
        /// tessdata fajlovima. Keš samo ubrzava (R6): isti ulaz u isti OCR daje isti rezultat – reči, napomena i ugao se vraćaju kao pri čitanju.
        /// null = bez keša (podrazumevano).
        /// </summary>
        public string KesFolder { get; set; }

        /// <summary>v3.4.0 (A10/N23): broj slika pročitanih iz keša OCR-a u ovom procesu.</summary>
        public int KesPogodaka { get; private set; }

        // v3.4.0 (code-review): ključ uključuje i LokalniCitac.VerzijaTeksta – promena čitanja teksta strana ponavlja OCR i za slike iz ovog keša
        private const string VerzijaKesaOcr = "o1";
        private string podesavanjaKesa;

        private string PodesavanjaKesa()
        {
            if (podesavanjaKesa != null) return podesavanjaKesa;
            var tess = string.Join(",", jezici.Split('+').Concat(dodatni).Concat(new[] { "osd" }).Distinct().Select(j =>
            {
                var f = new FileInfo(Path.Combine(tessdata, j + ".traineddata"));
                return j + ":" + (f.Exists ? f.Length.ToString() : "-");
            }));
            var t = string.Join("|", VerzijaKesaOcr, LokalniCitac.VerzijaTeksta, jezici, string.Join("+", dodatni), minPouzdanostReci.ToString(System.Globalization.CultureInfo.InvariantCulture),
                typeof(TesseractEngine).Assembly.GetName().Version, tess);
            return podesavanjaKesa = Prilozi.Prilog.Sha256(System.Text.Encoding.UTF8.GetBytes(t)).Substring(0, 12);
        }

        /// <summary>v3.4.0 (A10/N23): fajl keša za sliku (null = keš isključen ili prazna slika).</summary>
        internal string FajlKesa(byte[] slika, int dpi)
        {
            if (string.IsNullOrEmpty(KesFolder) || slika == null || slika.Length == 0) return null;
            return Path.Combine(KesFolder, "ocr_" + Prilozi.Prilog.Sha256(slika).Substring(0, 32) + "_" + dpi + "_" + PodesavanjaKesa() + ".json");
        }

        private sealed class ZapisKesa { public List<Rec> Reci; public string Napomena; public int Ugao; public string Poreklo; }

        /// <summary>v3.5.0 (D3.3): mail i prilog koji se trenutno čitaju (po niti) – upisuje se u keš kao poreklo strane („isti kao UID …“).</summary>
        [ThreadStatic] public static string TrenutnaPoruka;
        [ThreadStatic] public static string TrenutniFajl;
        /// <summary>v3.5.0 (D3.3): poreklo strana pročitanih iz keša u ovoj niti od poslednjeg <see cref="UzmiIstiKao"/> (UID i fajl prvog čitanja).</summary>
        [ThreadStatic] private static List<string> istiKao;

        /// <summary>v3.5.0 (D3.3): poreklo strana koje su preuzete iz keša (drugi mail ili drugi prilog), pa se spisak prazni.</summary>
        internal static List<string> UzmiIstiKao() { var l = istiKao ?? new List<string>(); istiKao = null; return l; }

        private static string Poreklo() => ((TrenutnaPoruka ?? "") + " " + (TrenutniFajl ?? "")).Trim();

        private static void ZabeleziPoreklo(string poreklo)
        {
            if (string.IsNullOrEmpty(poreklo) || poreklo == Poreklo()) return;
            (istiKao ?? (istiKao = new List<string>())).Add(poreklo);
        }

        /// <summary>v3.5.0 (D3.3): broj strana pročitanih iz keša po normalizovanoj slici (isti sadržaj, drugi bajtovi slike).</summary>
        public int KesPogodakaNormalizovano { get; private set; }

        /// <summary>
        /// v3.5.0 (D3.3, A4.5): heš slike posle normalizacije – piksele (ne bajtove fajla) u sivoj skali, umanjene na 256 tačaka širine i 16 nivoa,
        /// uz tačne dimenzije slike (koordinate reči u kešu su u tačkama slike). Isti sken u drugom PDF-u (druga kompresija, metapodaci,
        /// drugi redosled strana) daje isti heš. null = slika se ne može dekodirati.
        /// </summary>
        internal static string NormalizovanHes(byte[] slika)
        {
            try
            {
                using (var ms = new MemoryStream(slika))
                using (var bmp = new System.Drawing.Bitmap(ms))
                {
                    int w = bmp.Width, h = bmp.Height;
                    if (w < 8 || h < 8) return null;
                    int nw = 256, nh = Math.Max(1, (int)Math.Round(256.0 * h / w));
                    using (var mala = new System.Drawing.Bitmap(nw, nh, System.Drawing.Imaging.PixelFormat.Format24bppRgb))
                    {
                        using (var g = System.Drawing.Graphics.FromImage(mala))
                        {
                            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                            g.DrawImage(bmp, 0, 0, nw, nh);
                        }
                        var podaci = mala.LockBits(new System.Drawing.Rectangle(0, 0, nw, nh), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
                        var bajtovi = new byte[podaci.Stride * nh];
                        System.Runtime.InteropServices.Marshal.Copy(podaci.Scan0, bajtovi, 0, bajtovi.Length);
                        mala.UnlockBits(podaci);
                        var siva = new byte[nw * nh + 16];
                        for (int y = 0; y < nh; y++)
                            for (int x = 0; x < nw; x++)
                            {
                                int i = y * podaci.Stride + x * 3;
                                siva[y * nw + x] = (byte)(((bajtovi[i] * 114 + bajtovi[i + 1] * 587 + bajtovi[i + 2] * 299) / 1000) >> 4);
                            }
                        var dim = BitConverter.GetBytes(w); Array.Copy(dim, 0, siva, nw * nh, 4);
                        dim = BitConverter.GetBytes(h); Array.Copy(dim, 0, siva, nw * nh + 4, 4);
                        return Prilozi.Prilog.Sha256(siva).Substring(0, 32) + "_" + w + "x" + h;
                    }
                }
            }
            catch { return null; }
        }

        /// <summary>v3.5.0 (D3.3): fajl keša po normalizovanoj slici (null = keš isključen ili slika se ne dekodira).</summary>
        internal string FajlKesaNormalizovano(byte[] slika, int dpi)
        {
            if (string.IsNullOrEmpty(KesFolder) || slika == null || slika.Length == 0) return null;
            var h = NormalizovanHes(slika);
            return h == null ? null : Path.Combine(KesFolder, "ocrn_" + h + "_" + dpi + "_" + PodesavanjaKesa() + ".json");
        }

        private static bool IzKesa(string fajl, out List<Rec> reci, out string napomena, out int ugao) => IzKesa(fajl, out reci, out napomena, out ugao, out _);

        private static bool IzKesa(string fajl, out List<Rec> reci, out string napomena, out int ugao, out string poreklo)
        {
            reci = null; napomena = ""; ugao = 0; poreklo = null;
            try
            {
                if (!File.Exists(fajl)) return false;
                var z = Newtonsoft.Json.JsonConvert.DeserializeObject<ZapisKesa>(File.ReadAllText(fajl, System.Text.Encoding.UTF8));
                if (z?.Reci == null) return false;
                reci = z.Reci; napomena = z.Napomena ?? ""; ugao = z.Ugao; poreklo = z.Poreklo;
                return true;
            }
            catch { return false; }
        }

        private static void UKes(string fajl, List<Rec> reci, string napomena, int ugao)
        {
            try
            {
                // upis pre nego što pozivalac promeni koordinate reči (pretvaranje u koordinate strane)
                var json = Newtonsoft.Json.JsonConvert.SerializeObject(new ZapisKesa { Reci = reci, Napomena = napomena ?? "", Ugao = ugao, Poreklo = Poreklo() });
                Directory.CreateDirectory(Path.GetDirectoryName(fajl));
                var tmp = fajl + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
                File.WriteAllText(tmp, json, new System.Text.UTF8Encoding(false));
                try { if (!File.Exists(fajl)) File.Move(tmp, fajl); }
                finally { if (File.Exists(tmp)) File.Delete(tmp); }
            }
            catch { }
        }

        /// <summary>Ugao (u smeru kazaljke, 0/90/180/270) za koji je okrenuta slika poslednjeg čitanja (<see cref="Prepoznaj"/>); koordinate reči su posle okretanja.</summary>
        public int PoslednjiUgao { get; private set; }

        /// <summary>Kopija slike okrenuta za cw stepeni u smeru kazaljke (0 = kopija).</summary>
        private static Pix Okreni(Pix p, int cw) => cw == 90 ? p.Rotate90(1) : cw == 270 ? p.Rotate90(-1) : cw == 180 ? Rot180(p) : p.Clone();

        private static Pix Rot180(Pix p) { using (var a = p.Rotate90(1)) return a.Rotate90(1); }

        /// <summary>
        /// Crno-beli sken: 1-bit slika (CCITT/JBIG2 posle iscrtavanja je 32-bit, ali samo crni i beli pikseli) – uzorak piksela,
        /// manje od 2 % sivih tonova.
        /// </summary>
        internal static bool CrnoBela(byte[] slika)
        {
            try
            {
                using (var ms = new MemoryStream(slika))
                using (var img = System.Drawing.Image.FromStream(ms, false, false))
                {
                    if (img.PixelFormat == System.Drawing.Imaging.PixelFormat.Format1bppIndexed) return true;
                    var b = img as System.Drawing.Bitmap;
                    if (b == null) return false;
                    // među pikselima koji nisu beli (mastilo i ivice slova): crno-beli sken nema sivih tonova, a sken u sivim tonovima ili
                    // tekst sa zaglađenim ivicama ima ih mnogo (ivica slova, papir)
                    int sivih = 0, mastila = 0;
                    var korak = Math.Max(1, (int)Math.Sqrt((double)b.Width * b.Height / 60000));
                    for (int y = 0; y < b.Height; y += korak)
                        for (int x = 0; x < b.Width; x += korak)
                        {
                            var c = b.GetPixel(x, y);
                            var g = (c.R + c.G + c.B) / 3;
                            if (g >= 215) continue;
                            mastila++;
                            if (g > 40) sivih++;
                        }
                    return mastila >= 50 && sivih < mastila * 0.05;
                }
            }
            catch { return false; }
        }

        /// <summary>Ugao (0, 90, 180, 270) za koji treba okrenuti sliku; 0 ako osd nije dostupan ili nije siguran.</summary>
        private int Orijentacija(Pix pix)
        {
            if (!File.Exists(Path.Combine(tessdata, "osd.traineddata"))) return 0;
            try
            {
                if (osd == null) osd = new TesseractEngine(tessdata, "osd", EngineMode.TesseractOnly);
                using (var page = osd.Process(pix, PageSegMode.OsdOnly))
                {
                    page.DetectBestOrientation(out int ugao, out float pouzdanost);
                    return pouzdanost > 2 ? ((ugao % 360) + 360) % 360 : 0;
                }
            }
            catch { return 0; }
        }

        private TesseractEngine cifre;

        /// <summary>
        /// Ciljani OCR cifara (broj rubrike u krugu, kućice datuma, NHM, r62): samo cifre i dozvoljeni znaci, jedan red.
        /// Vraća pročitan tekst i pouzdanost (0–1); prazno ako ništa nije pročitano.
        /// </summary>
        private (string tekst, double pouzdanost) Cifre0(byte[] slika, string dozvoljeno, bool jednaRec)
        {
            lock (sync)
            {
                if (cifre == null)
                {
                    cifre = new TesseractEngine(tessdata, "eng", EngineMode.LstmOnly);
                    cifre.SetVariable("classify_bln_numeric_mode", "1");
                }
                cifre.SetVariable("tessedit_char_whitelist", dozvoljeno);
                using (var pix = Pix.LoadFromMemory(slika))
                {
                    if (pix.XRes <= 1) { pix.XRes = 300; pix.YRes = 300; }
                    using (var page = cifre.Process(pix, jednaRec ? PageSegMode.SingleWord : PageSegMode.SingleLine))
                    {
                        var t = (page.GetText() ?? "").Trim();
                        // Prosečna pouzdanost strane je u ovom režimu često 0 – računa se po rečima.
                        var konf = new List<float>();
                        using (var it = page.GetIterator())
                        {
                            it.Begin();
                            do
                            {
                                var w = it.GetText(PageIteratorLevel.Word);
                                if (!string.IsNullOrWhiteSpace(w)) konf.Add(it.GetConfidence(PageIteratorLevel.Word));
                            } while (it.Next(PageIteratorLevel.Word));
                        }
                        var p = konf.Count > 0 ? konf.Average() / 100.0 : page.GetMeanConfidence();
                        return (System.Text.RegularExpressions.Regex.Replace(t, @"\s+", " "), p);
                    }
                }
            }
        }

        /// <summary>OCR isečka (npr. jedne rubrike) zadatim jezicima; koordinate reči relativne u odnosu na isečak.</summary>
        private List<Rec> PrepoznajJezicima0(byte[] slika, string jeziciIsecka, int dpi)
        {
            var dostupni = string.Join("+", (jeziciIsecka ?? "").Split('+').Where(j => File.Exists(Path.Combine(tessdata, j + ".traineddata"))));
            if (dostupni.Length == 0) dostupni = jezici;
            lock (sync)
            {
                if (!sDodatnim.TryGetValue(dostupni, out var e)) sDodatnim[dostupni] = e = new TesseractEngine(tessdata, dostupni, EngineMode.LstmOnly);
                using (var pix = Pix.LoadFromMemory(slika))
                {
                    if (pix.XRes <= 1) { pix.XRes = dpi; pix.YRes = dpi; }
                    using (var page = e.Process(pix, PageSegMode.SparseText)) return Reci(page, pix.Width, pix.Height);
                }
            }
        }

        /// <summary>
        /// v2.8.4 (3): OCR isečka kao jednog bloka redova (PageSegMode.SingleBlock) – za tekst rubrike u redovima (r7), kada SparseText
        /// izgubi reči („Panšped doo“ → „Panšped i“). Bez praga pouzdanosti reči (proveru radi pozivalac).
        /// </summary>
        private List<Rec> PrepoznajBlok0(byte[] slika, string jeziciIsecka, int dpi)
        {
            var dostupni = string.Join("+", (jeziciIsecka ?? "").Split('+').Where(j => File.Exists(Path.Combine(tessdata, j + ".traineddata"))));
            if (dostupni.Length == 0) dostupni = jezici;
            lock (sync)
            {
                if (!sDodatnim.TryGetValue(dostupni, out var e)) sDodatnim[dostupni] = e = new TesseractEngine(tessdata, dostupni, EngineMode.LstmOnly);
                using (var pix = Pix.LoadFromMemory(slika))
                {
                    if (pix.XRes <= 1) { pix.XRes = dpi; pix.YRes = dpi; }
                    using (var page = e.Process(pix, PageSegMode.SingleBlock))
                    {
                        var rez = new List<Rec>();
                        using (var it = page.GetIterator())
                        {
                            it.Begin();
                            do
                            {
                                if (!it.TryGetBoundingBox(PageIteratorLevel.Word, out var b)) continue;
                                var t = it.GetText(PageIteratorLevel.Word)?.Trim();
                                if (string.IsNullOrEmpty(t)) continue;
                                rez.Add(new Rec { T = t, X0 = b.X1 / (double)pix.Width, Y0 = b.Y1 / (double)pix.Height, X1 = b.X2 / (double)pix.Width, Y1 = b.Y2 / (double)pix.Height, Pouzdanost = it.GetConfidence(PageIteratorLevel.Word) / 100.0 });
                            } while (it.Next(PageIteratorLevel.Word));
                        }
                        return rez;
                    }
                }
            }
        }

        private TesseractEngine alfanum;

        /// <summary>Cela strana samo velikim latiničnim slovima i ciframa (MRN, šifre) – opšti OCR sa ćirilicom ih kvari.</summary>
        private string Alfanum0(byte[] slika)
        {
            lock (sync)
            {
                if (alfanum == null)
                {
                    alfanum = new TesseractEngine(tessdata, "eng", EngineMode.LstmOnly);
                    alfanum.SetVariable("tessedit_char_whitelist", "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789:-/.");
                }
                using (var pix = Pix.LoadFromMemory(slika))
                {
                    if (pix.XRes <= 1) { pix.XRes = 300; pix.YRes = 300; }
                    using (var page = alfanum.Process(pix, PageSegMode.SparseText)) return page.GetText() ?? "";
                }
            }
        }

        private static double Prosek(List<Rec> r) => r.Count == 0 ? 0 : r.Average(x => x.Pouzdanost);

        private List<Rec> Reci(Page page, int w, int h)
        {
            var rez = new List<Rec>();
            using (var it = page.GetIterator())
            {
                it.Begin();
                do
                {
                    if (!it.TryGetBoundingBox(PageIteratorLevel.Word, out var b)) continue;
                    var t = it.GetText(PageIteratorLevel.Word)?.Trim();
                    // OCR šum unutar reči ("·ЦАРИ·НСКА", "~·~") se uklanja
                    t = t == null ? null : System.Text.RegularExpressions.Regex.Replace(t, "[·~•¬]", "");
                    if (string.IsNullOrEmpty(t)) continue;
                    var c = it.GetConfidence(PageIteratorLevel.Word) / 100.0;
                    if (c < minPouzdanostReci) continue;
                    rez.Add(new Rec { T = t, X0 = b.X1 / (double)w, Y0 = b.Y1 / (double)h, X1 = b.X2 / (double)w, Y1 = b.Y2 / (double)h, Pouzdanost = c });
                } while (it.Next(PageIteratorLevel.Word));
            }
            return rez;
        }

        // v3.3.6 (A, UID 1973 – uzrok pada procesa): nativni Tesseract 5.2 pada sa AccessViolation u classify_word_and_language na strani 11 skena
        // CIM-KUMUR (reprodukovano na laptopu, privatna memorija 166 MB – nije memorija). .NET 4.x takvu grešku ne hvata pa proces nestaje.
        // Svaki poziv OCR-a hvata pad nativne biblioteke, odbacuje Tesseract mašine (prave se ponovo) i baca običnu grešku – strana ide
        // na drugi put (iscrtavanje PDFium-om / API) ili ostaje nepročitana, a ostale strane i prilozi se čitaju.
        /// <summary>v3.3.6 (A): broj padova nativnog OCR-a u ovom procesu.</summary>
        public int BrojPadova { get; private set; }

        private Exception Pad(Exception ex)
        {
            BrojPadova++;
            // v3.8.1 (R-L657, UID 4552 – agent stao zauvek): kod pada nativne biblioteke .NET 4 ne izvršava finally, pa lock (sync) ostaje zaključan. Dok je
            // sve radila jedna nit to se nije videlo (ista nit ponovo ulazi); nova pomoćna nit (PredOcr) bi čekala bravu niti koja više ne postoji.
            while (System.Threading.Monitor.IsEntered(sync)) System.Threading.Monitor.Exit(sync);
            // mašine posle pada nisu pouzdane – ne oslobađaju se (Dispose bi mogao ponovo da padne), samo se odbacuju
            engine = null; osd = null; cifre = null; alfanum = null; sDodatnim.Clear();
            return new OcrPadException("OCR (Tesseract) je pao na ovoj slici (" + ex.GetType().Name + ") – strana nije pročitana OCR-om", ex);
        }

        [System.Runtime.ExceptionServices.HandleProcessCorruptedStateExceptions, System.Security.SecurityCritical]
        public List<Rec> Prepoznaj(byte[] slika, out string napomena, int dpi = 300)
        {
            Exception pad; napomena = "";
            // v3.4.0 (A10/N23, UID 3853 posle 3807 – 26G750): isti sken u drugom PDF-u (drugo ime i drugi bajtovi fajla, iste slike strana) – keš po hešu slike
            var kes = FajlKesa(slika, dpi);
            if (kes != null && IzKesa(kes, out var izKesa, out var napKesa, out var ugaoKesa, out var porKesa)) { napomena = napKesa; PoslednjiUgao = ugaoKesa; KesPogodaka++; ZabeleziPoreklo(porKesa); return izKesa; }
            // v3.5.0 (D3.3, A4.5): ista strana sa drugim bajtovima slike (drugi PDF, druga kompresija) – keš po normalizovanoj slici (iste dimenzije)
            var kesN = kes == null ? null : FajlKesaNormalizovano(slika, dpi);
            if (kesN != null && IzKesa(kesN, out var izKesaN, out var napKesaN, out var ugaoKesaN, out var porKesaN))
            {
                napomena = napKesaN; PoslednjiUgao = ugaoKesaN; KesPogodaka++; KesPogodakaNormalizovano++; ZabeleziPoreklo(porKesaN);
                UKes(kes, izKesaN, napKesaN, ugaoKesaN);
                return izKesaN;
            }
            // v3.8.1 (N64): tačno ovu sliku je pomoćna nit već pročitala – isto što bi dao Prepoznaj0 (keš i poreklo upisuje glavni tok, kao do sada)
            if (Pred != null && Pred.Uzmi(slika, dpi, out var unapred, out var napU, out var ugaoU))
            {
                napomena = napU; PoslednjiUgao = ugaoU;
                if (kes != null) UKes(kes, unapred, napomena, PoslednjiUgao);
                if (kesN != null) UKes(kesN, unapred, napomena, PoslednjiUgao);
                return unapred;
            }
            try { var r = Prepoznaj0(slika, out napomena, dpi); if (kes != null) UKes(kes, r, napomena, PoslednjiUgao); if (kesN != null) UKes(kesN, r, napomena, PoslednjiUgao); return r; }
            catch (AccessViolationException ex) { pad = ex; }
            catch (System.Runtime.InteropServices.SEHException ex) { pad = ex; }
            throw Pad(pad);   // posle catch bloka: izuzetak bacen IZ catch-a pada procesa nasledjuje ozbiljnost (CSE) i obican catch ga ne hvata
        }
        [System.Runtime.ExceptionServices.HandleProcessCorruptedStateExceptions, System.Security.SecurityCritical]
        public (string tekst, double pouzdanost) Cifre(byte[] slika, string dozvoljeno = "0123456789", bool jednaRec = false)
        {
            Exception pad;
            try { return Cifre0(slika, dozvoljeno, jednaRec); }
            catch (AccessViolationException ex) { pad = ex; }
            catch (System.Runtime.InteropServices.SEHException ex) { pad = ex; }
            throw Pad(pad);   // posle catch bloka: izuzetak bacen IZ catch-a pada procesa nasledjuje ozbiljnost (CSE) i obican catch ga ne hvata
        }
        [System.Runtime.ExceptionServices.HandleProcessCorruptedStateExceptions, System.Security.SecurityCritical]
        public List<Rec> PrepoznajJezicima(byte[] slika, string jeziciIsecka, int dpi = 400)
        {
            Exception pad;
            try { return PrepoznajJezicima0(slika, jeziciIsecka, dpi); }
            catch (AccessViolationException ex) { pad = ex; }
            catch (System.Runtime.InteropServices.SEHException ex) { pad = ex; }
            throw Pad(pad);   // posle catch bloka: izuzetak bacen IZ catch-a pada procesa nasledjuje ozbiljnost (CSE) i obican catch ga ne hvata
        }
        [System.Runtime.ExceptionServices.HandleProcessCorruptedStateExceptions, System.Security.SecurityCritical]
        public List<Rec> PrepoznajBlok(byte[] slika, string jeziciIsecka, int dpi = 400)
        {
            Exception pad;
            try { return PrepoznajBlok0(slika, jeziciIsecka, dpi); }
            catch (AccessViolationException ex) { pad = ex; }
            catch (System.Runtime.InteropServices.SEHException ex) { pad = ex; }
            throw Pad(pad);   // posle catch bloka: izuzetak bacen IZ catch-a pada procesa nasledjuje ozbiljnost (CSE) i obican catch ga ne hvata
        }
        [System.Runtime.ExceptionServices.HandleProcessCorruptedStateExceptions, System.Security.SecurityCritical]
        public string Alfanum(byte[] slika)
        {
            Exception pad;
            try { return Alfanum0(slika); }
            catch (AccessViolationException ex) { pad = ex; }
            catch (System.Runtime.InteropServices.SEHException ex) { pad = ex; }
            throw Pad(pad);   // posle catch bloka: izuzetak bacen IZ catch-a pada procesa nasledjuje ozbiljnost (CSE) i obican catch ga ne hvata
        }

        /// <summary>v3.8.1 (N64): strane pročitane unapred za prilog koji se čita (null = čita se redom).</summary>
        internal PredOcr Pred;

        private Ocr pomocni;
        /// <summary>v3.8.1 (N64): druga mašina sa istim podešavanjima – samo za pomoćnu nit <see cref="PredOcr"/>; ostaje za sledeće priloge.</summary>
        internal Ocr Pomocni() => pomocni ?? (pomocni = new Ocr(tessdata, jezici, minPouzdanostReci, string.Join("+", dodatni)) { KesFolder = KesFolder, jePomocni = true });

        /// <summary>
        /// v3.8.1 (N64): čitanje unapred – isti račun kao <see cref="Prepoznaj"/>, ali bez brojača, porekla i upisa u keš (to radi glavni tok kada stranu uzme,
        /// istim redom kao do sada). Slika koja je već u kešu se ne čita ponovo; pad nativnog OCR-a = null (glavni tok čita sam).
        /// </summary>
        [System.Runtime.ExceptionServices.HandleProcessCorruptedStateExceptions, System.Security.SecurityCritical]
        internal List<Rec> PrepoznajUnapred(byte[] slika, int dpi, out string napomena, out int ugao)
        {
            napomena = ""; ugao = 0;
            var kes = FajlKesa(slika, dpi);
            if (kes != null && IzKesa(kes, out var izKesa, out napomena, out ugao)) return izKesa;
            var kesN = kes == null ? null : FajlKesaNormalizovano(slika, dpi);
            if (kesN != null && IzKesa(kesN, out var izKesaN, out napomena, out ugao)) return izKesaN;
            napomena = ""; ugao = 0;
            Exception pad;
            try { var r = Prepoznaj0(slika, out napomena, dpi); ugao = PoslednjiUgao; return r; }
            catch (AccessViolationException ex) { pad = ex; }
            catch (System.Runtime.InteropServices.SEHException ex) { pad = ex; }
            Pad(pad);
            return null;
        }

        private bool jePomocni;

        /// <summary>
        /// v3.8.1 (N64, M10 – UID 4552: tri EUR.1 od jedne strane po 33 s): probe okretanja (180/90/270°) jedne strane dele glavna i pomoćna mašina. Odluka se
        /// donosi posle, redom proba, kao i do sada. Samo kada pomoćna mašina ne čita unapred; null = redom, prazan član = probu radi glavni tok.
        /// </summary>
        private List<Rec>[] ProbeUParalelnom(byte[] slika, int dpi, List<int> probe, Func<int, List<Rec>> ovde)
        {
            if (jePomocni || Pred != null || PdfStrane.OcrRadnika < 2 || probe.Count < 2 || !PdfStrane.SmeUnapred) return null;
            var rez = new List<Rec>[probe.Count]; var p = Pomocni(); int levo = 0, desno = probe.Count; var brava = new object();
            int Uzmi(bool spreda) { lock (brava) return levo >= desno ? -1 : spreda ? levo++ : --desno; }
            var nit = new System.Threading.Thread(() =>
            {
                try { for (int i; (i = Uzmi(false)) >= 0;) rez[i] = p.ProbaOkretanja(slika, dpi, probe[i]); }
                catch { /* probu ponavlja glavni tok */ }
            }) { IsBackground = true, Name = "OcrProba" };
            nit.Start();
            try { for (int i; (i = Uzmi(true)) >= 0;) rez[i] = ovde(probe[i]); }
            finally { lock (brava) levo = desno; nit.Join(); }
            return rez;
        }

        [System.Runtime.ExceptionServices.HandleProcessCorruptedStateExceptions, System.Security.SecurityCritical]
        private List<Rec> ProbaOkretanja(byte[] slika, int dpi, int cw)
        {
            Exception pad;
            try { return ProbaOkretanja0(slika, dpi, cw); }
            catch (AccessViolationException ex) { pad = ex; }
            catch (System.Runtime.InteropServices.SEHException ex) { pad = ex; }
            Pad(pad);
            return null;
        }

        private List<Rec> ProbaOkretanja0(byte[] slika, int dpi, int cw)
        {
            lock (sync)
                using (var original = Pix.LoadFromMemory(slika))
                {
                    if (original.XRes <= 1) { original.XRes = Math.Max(150, Math.Min(dpi, 600)); original.YRes = original.XRes; }
                    using (var pix = Okreni(original, cw))
                    using (var page = Engine().Process(pix, PageSegMode.SparseText)) return Reci(page, pix.Width, pix.Height);
                }
        }

        public void Dispose()
        {
            pomocni?.Dispose();
            engine?.Dispose();
            osd?.Dispose();
            cifre?.Dispose();
            foreach (var e in sDodatnim.Values) e.Dispose();
            alfanum?.Dispose();
        }
    }
}

namespace Saobracaj.Agent.CimProvera.Citanje
{
    /// <summary>v3.3.6 (A): pad nativnog OCR-a (AccessViolation u Tesseract-u) pretvoren u običnu grešku jedne slike.</summary>
    internal sealed class OcrPadException : Exception
    {
        public OcrPadException(string poruka, Exception unutra) : base(poruka, unutra) { }
    }
}
