using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace Saobracaj.Agent.CimProvera.Citanje
{
    /// <summary>
    /// Rečnik naziva rubrika (sablon\cim_sablon.json) i raspoređivanje reči po rubrikama: za stranu se bira obrazac
    /// (sablon\obrasci\*.json) sa najviše saglasnih sidara, strana se poravna na njega, pa svaka reč ide u rubriku u
    /// kojoj joj je CENTAR. Odštampani nazivi rubrika se ne računaju kao podatak. Ako obrazac nije prepoznat ili
    /// poravnanje nije pouzdano, rubrike se ne dodeljuju (ručna provera).
    /// </summary>
    internal sealed class CimSablon
    {
        public string Verzija { get; private set; }
        public string Hes { get; private set; }
        private readonly Dictionary<string, (double x, double y)> sidra = new Dictionary<string, (double, double)>();
        private readonly HashSet<string> recnik = new HashSet<string>();
        public ObrasciSkup Obrasci { get; private set; } = new ObrasciSkup();

        public static CimSablon Ucitaj(string putanja, string obrasciFolder = null, PragoviPoravnanja prag = null)
        {
            var tekst = File.ReadAllText(putanja, Encoding.UTF8);
            var j = JObject.Parse(tekst);
            var s = new CimSablon { Verzija = (string)j["verzija"] ?? "?" };
            foreach (var a in (JArray)j["sidra"])
                s.sidra[(string)a[0]] = ((double)a[1], (double)a[2]);
            foreach (var r in (JArray)j["recnik"])
                if (((string)r).Length >= 2) s.recnik.Add((string)r);
            var hes = new StringBuilder(tekst);
            if (obrasciFolder != null)
            {
                s.Obrasci = ObrasciSkup.Ucitaj(obrasciFolder, prag);
                if (Directory.Exists(obrasciFolder))
                    foreach (var f in Directory.GetFiles(obrasciFolder, "*.json").OrderBy(x => x, StringComparer.OrdinalIgnoreCase)) hes.Append(File.ReadAllText(f, Encoding.UTF8));
                if (prag != null) hes.Append(Newtonsoft.Json.JsonConvert.SerializeObject(prag));
            }
            s.Hes = Prilozi.Prilog.Sha256(Encoding.UTF8.GetBytes(hes.ToString())).Substring(0, 12);
            return s;
        }

        /// <summary>Mala slova, bez dijakritika, samo slova i cifre (latinica i ćirilica).</summary>
        internal static string Norm(string s)
        {
            var d = Saobracaj.Common.Text.TekstUtil.Normalizuj((s ?? "").ToLowerInvariant(), NormalizationForm.FormD);
            var sb = new StringBuilder();
            foreach (var c in d)
                if ((c >= '0' && c <= '9') || (c >= 'a' && c <= 'z') || (c >= 'а' && c <= 'я') || "ђјљњћџ".IndexOf(c) >= 0) sb.Append(c);
            return sb.ToString();
        }

        /// <summary>Broj reči koje su nazivi rubrika CIM/CUV obrasca (za prepoznavanje strane kao tovarnog lista).</summary>
        public int BrojSidara(IEnumerable<Rec> reci) => reci.Select(r => Norm(r.T)).Where(n => n.Length >= 5 && (sidra.ContainsKey(n) || Obrasci.Sabloni.Any(o => o.Sidra.ContainsKey(n)))).Distinct().Count();

        public sealed class Rezultat
        {
            public Dictionary<string, List<Rec>> Rubrike = new Dictionary<string, List<Rec>>();
            /// <summary>Word: tekst okvira koji se ne vidi na strani (pokriven) – ne čita se kao podatak.</summary>
            public List<Rec> SkriveniPodaci = new List<Rec>();
            public ObrazacSablon Obrazac;
            public Poravnanje Poravnanje;
            /// <summary>Svi probani obrasci (za dijagnostiku), od najboljeg.</summary>
            public List<Poravnanje> Probe = new List<Poravnanje>();
            /// <summary>Svaka reč strane: rubrika kojoj je dodeljena (null = van rubrika) i da li je odštampani naziv.</summary>
            public List<(Rec rec, string rubrika, bool naziv)> Dodela = new List<(Rec, string, bool)>();
            public Raster Raster;
            public bool Poravnato => Poravnanje?.Pouzdano == true;
            public int Sidara => Poravnanje?.Ukupno ?? 0;
            public List<Rec> Rubrika(string id) => Rubrike.TryGetValue(id, out var l) ? l : new List<Rec>();

            /// <summary>Pravougaonik iz šablona preslikan na stranu (obuhvatni pravougaonik), ili null.</summary>
            public double[] NaStrani(double[] r)
            {
                if (r == null || Poravnanje == null) return null;
                var t = new[] { Poravnanje.NaStranu(r[0], r[1]), Poravnanje.NaStranu(r[2], r[1]), Poravnanje.NaStranu(r[2], r[3]), Poravnanje.NaStranu(r[0], r[3]) };
                return new[] { t.Min(p => p.x), t.Min(p => p.y), t.Max(p => p.x), t.Max(p => p.y) };
            }

            /// <summary>
            /// Mastilo u rubrici koje nije odštampani obrazac (linije okvira, nazivi rubrika, brojevi u krugu): udeo površine.
            /// null ako strana nema sliku ili rubrika nije u šablonu.
            /// </summary>
            public double? Mastilo(string id)
            {
                if (Obrazac == null || !Obrazac.Rubrike.TryGetValue(id, out var r0)) return null;
                // gornji levi ugao rubrike (odštampan broj rubrike u krugu, i kada krug nije prepoznat) se ne računa
                var ugao = NaStrani(new[] { r0[0], r0[1], r0[0] + 0.035, r0[1] + 0.022 });
                return Osnova(MastiloU(r0, ugao), id);
            }

            /// <summary>
            /// v3.3.3 (F1): udeo plavog/ljubičastog mastila (otisak pečata) u rubrici iz šablona – i malo preko ivica (pečat često prelazi okvir); null bez podatka o boji.
            /// </summary>
            public double? BojaU(string id)
            {
                if (Raster == null || Obrazac == null || !Obrazac.Rubrike.TryGetValue(id, out var r0)) return null;
                var r = NaStrani(r0);
                return r == null ? null : Raster.UdeoBoje(r[0] - 0.01, r[1] - 0.01, r[2] + 0.01, r[3] + 0.01);
            }

            /// <summary>Mastilo podataka u kućicama iz šablona (npr. "16" = mesec–dan–čas); null ako kućica nema u šablonu.</summary>
            public double? MastiloKucica(string id) =>
                Obrazac != null && Obrazac.Kucice.TryGetValue(id, out var r0) ? Osnova(MastiloU(r0), "#" + id) : null;

            /// <summary>Umanjeno za mastilo prazne rubrike izmereno na uzorku obrasca (odštampani natpisi koje OCR ne čita).</summary>
            private double? Osnova(double? m, string kljuc) =>
                m is double v && Obrazac.PraznoMastilo.TryGetValue(kljuc, out var o) ? Math.Max(0, v - o) : m;

            /// <summary>Mastilo koje nije odštampani obrazac (linije, crtice, nazivi rubrika, krugovi) u pravougaoniku šablona.</summary>
            public double? MastiloU(double[] sablonski, double[] iskljuciNaStrani = null, IEnumerable<double[]> iskljuciJos = null)
            {
                if (Raster == null || sablonski == null) return null;
                var r = NaStrani(sablonski);
                const double ivica = 0.003;
                var iskljuci = Dodela.Where(d => d.naziv).Select(d => new[] { d.rec.X0 - 0.002, d.rec.Y0 - 0.002, d.rec.X1 + 0.002, d.rec.Y1 + 0.002 })
                    .Concat(Raster.Krugovi().Select(k => new[] { k.X0 - 0.002, k.Y0 - 0.002, k.X1 + 0.002, k.Y1 + 0.002 }))
                    .Concat(iskljuciNaStrani == null ? Enumerable.Empty<double[]>() : new[] { iskljuciNaStrani })
                    .Concat(iskljuciJos ?? Enumerable.Empty<double[]>());
                return Raster.MastiloPodataka(r[0] + ivica, r[1] + ivica, r[2] - ivica, r[3] - ivica, iskljuci);
            }

            /// <summary>
            /// v3.0.1 (2.2): udeo mastila podataka rubrike koji pokrivaju pročitane reči (0–1). Mnogo mastila van pročitanih reči = OCR je
            /// ispustio deo upisa („malo prepoznatih reči“). null bez slike/šablona ili kada rubrika skoro nema mastila.
            /// </summary>
            public double? PokrivenostReci(string id)
            {
                if (Raster == null || Obrazac == null || !Obrazac.Rubrike.TryGetValue(id, out var r0)) return null;
                var ugao = NaStrani(new[] { r0[0], r0[1], r0[0] + 0.035, r0[1] + 0.022 });
                var ukupno = Osnova(MastiloU(r0, ugao), id);
                if (!(ukupno is double u) || u < 0.004) return null;
                // reč pokriva svoj pravougaonik uz malu ivicu (delovi slova iznad/ispod linije)
                var reci = Rubrika(id).Select(w => new[] { w.X0 - 0.003, w.Y0 - 0.004, w.X1 + 0.003, w.Y1 + 0.004 }).ToList();
                var ostatak = Osnova(MastiloU(r0, ugao, reci), id) ?? 0;
                return Math.Max(0, Math.Min(1, 1 - ostatak / u));
            }

            /// <summary>v3.0.4 (5): broj okvira otiska pod uglom / okruglih u rubrici (pečat); 0 bez slike ili rubrike.</summary>
            public int OkviriOtiska(string id)
            {
                if (Raster == null || Obrazac == null || !Obrazac.Rubrike.TryGetValue(id, out var r0)) return 0;
                var r = NaStrani(r0);
                return Raster.OkviriOtiska(r[0], r[1], r[2], r[3]);
            }

            public double[] KucicaNaStrani(string id) => Obrazac != null && Obrazac.Kucice.TryGetValue(id, out var r0) ? NaStrani(r0) : null;

            /// <summary>Stanje polja za označavanje iz šablona: oznaceno / prazno / nesigurno; null ako polja nema u šablonu ili nema slike.</summary>
            /// <remarks>
            /// v3.0.2: kućica se prepoznaje sa SLIKE i za tekstualni PDF (X je često nacrtan vektorom, nije znak teksta): nacrtan kvadratić
            /// najbliži mestu iz šablona (i sa X-om unutra), gustina i dijagonale X-a u njemu; „X“ iz teksta je dodatni znak.
            /// </remarks>
            public string Polje(string id, double pragOznake = 0.15, double pragPraznog = 0.05)
            {
                if (IzWorda) return PoljeIzX(id);
                if (!(Gustina(id) is double g)) return null;
                var x = PoljeIzX(id) == StanjePolja.Oznaceno || ImaX(id);
                // pun X ima gustinu 0,4–0,65; između praga i 0,30 (tanak X ili ivica iskošene kućice) – samo uz dijagonale X-a ili X u tekstu
                if (g >= Math.Max(pragOznake, 0.30) || x) return StanjePolja.Oznaceno;
                if (g > pragPraznog) return StanjePolja.Nesigurno;
                return id != "30cim" && id != "30cuv" || PouzdanoPrazno(id) ? StanjePolja.Prazno : StanjePolja.Nesigurno;   // v3.0.3: samo kućice r30
            }

            /// <summary>
            /// v3.0.3 (R30 – nema dokaza, nema tvrdnje): prazna kućica je pouzdano prazna samo kada je ceo kvadratić na strani (sken sa
            /// odsečenim vrhom – „ex docs.pdf“, UID 236/263) i kada je nacrtan kvadratić pronađen (v3.6.0 A9: prazna šira okolina više nije dovoljna –
            /// pogrešno poravnat šablon na skenu, UID 1766).
            /// </summary>
            internal bool PouzdanoPrazno(string id)
            {
                if (Raster == null) return true;
                var r = KvadratNaStrani(id);
                if (r[0] < 0.004 || r[1] < 0.004 || r[2] > 0.996 || r[3] > 0.996) return false;
                // v3.6.0 (A9, R-L601, UID 1766 str. 19 – sken poravnat po drugom šablonu, pomak ~5 % visine): prazna okolina mesta iz šablona nije dokaz
                // prazne kućice – kućica je pouzdano prazna samo kada je njen nacrtan kvadratić pronađen (inače „nesigurno“, bez R30)
                return nadjenKvadrat.Contains(id);
            }

            /// <summary>
            /// v2.8.4 (4.5): tanak, jasan „X“ u kvadratiću (RE: CIM r30, gustina 0,12 – ispod praga 0,15): mastilo duž OBE dijagonale
            /// (bar 70 % tačaka svake) i u sredini. Kosa crta, kvačica ili šum ne ispunjavaju obe dijagonale.
            /// </summary>
            public bool ImaX(string poljeId)
            {
                if (Raster == null || Obrazac == null || !Obrazac.Polja.ContainsKey(poljeId)) return false;
                var r = KvadratNaStrani(poljeId);
                double w = r[2] - r[0], h = r[3] - r[1];
                double sw = w * 0.76, sh = h * 0.76, dx = w * 0.09, dy = h * 0.09;
                // poravnanje šablona na skenu može biti pomereno za deo kvadratića – X se traži i u bliskoj okolini (do ±40 % veličine)
                for (double ox = -0.4; ox <= 0.401; ox += 0.2)
                    for (double oy = -0.4; oy <= 0.401; oy += 0.2)
                    {
                        double x0 = r[0] + w * (0.12 + ox), y0 = r[1] + h * (0.12 + oy);
                        bool Mastilo(double fx, double fy) { double cx = x0 + fx * sw, cy = y0 + fy * sh; return Raster.Gustina(cx - dx, cy - dy, cx + dx, cy + dy, false) > 0.05; }
                        int n = 0, d1 = 0, d2 = 0;
                        for (double t = 0.1; t <= 0.901; t += 0.1) { n++; if (Mastilo(t, t)) d1++; if (Mastilo(t, 1 - t)) d2++; }
                        // X nema mastila na sredinama stranica (tekst ili mrlja ima)
                        var strane = new[] { Mastilo(0.5, 0.05), Mastilo(0.5, 0.95), Mastilo(0.05, 0.5), Mastilo(0.95, 0.5) }.Count(x => x);
                        if (Mastilo(0.5, 0.5) && d1 >= n * 0.7 && d2 >= n * 0.7 && strane <= 1) return true;
                    }
                return false;
            }

            /// <summary>Strana iz Word dokumenta (podaci su tekstualni okviri, „X“ je zaseban okvir preko kvadratića).</summary>
            public bool IzWorda;
            private Dictionary<string, string> poljaIzX;

            /// <summary>
            /// Word: polje je označeno ako je u njemu centar „X“ iz tekstualnog sloja (okvir sa X preko kvadratića). Svaki X označava
            /// samo najbliži kvadratić; tolerancija pola veličine kvadratića (okvir u Word-u nije precizno poravnat sa obrascem).
            /// </summary>
            private string PoljeIzX(string id)
            {
                if (Obrazac == null || !Obrazac.Polja.ContainsKey(id)) return null;
                if (poljaIzX == null)
                {
                    poljaIzX = new Dictionary<string, string>();
                    var kutije = Obrazac.Polja.Keys.ToDictionary(k => k, KvadratNaStrani);
                    foreach (var x in Dodela.Select(d => d.rec).Where(w => w.JePodatak && Regex.IsMatch((w.T ?? "").Trim(), @"^[xX×✕✗]$")))
                    {
                        var naj = kutije.Select(kv =>
                        {
                            var b = kv.Value; double sw = b[2] - b[0], sh = b[3] - b[1];
                            var unutra = x.Cx >= b[0] - sw * 0.5 && x.Cx <= b[2] + sw * 0.5 && x.Cy >= b[1] - sh * 0.5 && x.Cy <= b[3] + sh * 0.5;
                            return (id: kv.Key, unutra, d: Math.Abs(x.Cx - (b[0] + b[2]) / 2) + Math.Abs(x.Cy - (b[1] + b[3]) / 2));
                        }).Where(t => t.unutra).OrderBy(t => t.d).FirstOrDefault();
                        if (naj.id != null) poljaIzX[naj.id] = StanjePolja.Oznaceno;
                    }
                }
                return poljaIzX.TryGetValue(id, out var s) ? s : StanjePolja.Prazno;
            }

            private List<Oblik> kvadratici;
            private readonly Dictionary<string, double[]> kvadratPolja = new Dictionary<string, double[]>();
            private readonly HashSet<string> nadjenKvadrat = new HashSet<string>();

            /// <summary>
            /// Kvadratić polja na strani: nacrtan kvadratić (i sa X-om unutra) slične veličine najbliži mestu iz šablona – do ±0,035
            /// vodoravno i ±0,015 uspravno (v3.0.2: za SVE obrasce – obrasci Unicom Tranzit / TCDD imaju kućice CIM/CUV pomerene u odnosu
            /// na šablon CIT); bez nacrtanog kvadratića – mesto iz šablona.
            /// </summary>
            internal double[] KvadratNaStrani(string poljeId)
            {
                if (kvadratPolja.TryGetValue(poljeId, out var gotov)) return gotov;
                var r = NaStrani(Obrazac.Polja[poljeId]);
                if (Raster != null)
                {
                    kvadratici = kvadratici ?? Raster.Kvadratici(true);
                    double cx = (r[0] + r[2]) / 2, cy = (r[1] + r[3]) / 2, sw = r[2] - r[0], sh = r[3] - r[1];
                    // v3.0.3 (UID 114, treći primerak CIM WAGON 020-1: šablon pomeren ~0,02 nadole; Unicom CUV kućica ~0,037 udesno) – širi prozor
                    // samo za kućice CIM/CUV (r30); ostale kućice (r22 izjave, r20, r52, r58b) su blizu jedna drugoj i zadržavaju uži prozor
                    var r30 = poljeId == "30cim" || poljeId == "30cuv";
                    var dy = Obrazac.Univerzalni ? (r30 ? 0.012 : 0.008) : (r30 ? 0.025 : 0.015);
                    var dx = Obrazac.Univerzalni ? (r30 ? 0.04 : 0.035) : (r30 ? 0.045 : 0.035);
                    // kvadratić pripada samo polju čije je mesto iz šablona njemu najbliže (iskošen sken: „yes“ kućica r22 nije r23)
                    double D(Oblik o, double[] t) => Math.Abs(o.Cx - (t[0] + t[2]) / 2) + Math.Abs(o.Cy - (t[1] + t[3]) / 2);
                    var ostala = Obrazac.Polja.Where(kv => kv.Key != poljeId).Select(kv => NaStrani(kv.Value)).ToList();
                    var k = kvadratici.Where(o => Math.Abs(o.Cx - cx) < dx && Math.Abs(o.Cy - cy) < dy
                                                  && (o.X1 - o.X0) > sw * 0.6 && (o.X1 - o.X0) < sw * 1.8 && (o.Y1 - o.Y0) > sh * 0.6 && (o.Y1 - o.Y0) < sh * 1.8
                                                  && ostala.All(t => D(o, t) >= D(o, r)))
                                      .OrderBy(o => Math.Abs(o.Cx - cx) + Math.Abs(o.Cy - cy)).FirstOrDefault();
                    if (Environment.GetEnvironmentVariable("CIMPROVERA_DBG") == "1")
                        Console.Error.WriteLine("[dbg polje] " + poljeId + " šablon " + string.Join(",", r.Select(x => x.ToString("0.000"))) + " → " + (k == null ? "nema kvadratića" : k.X0.ToString("0.000") + "," + k.Y0.ToString("0.000") + "," + k.X1.ToString("0.000") + "," + k.Y1.ToString("0.000"))
                            + "; kandidata u blizini: " + kvadratici.Count(o => Math.Abs(o.Cx - cx) < 0.06 && Math.Abs(o.Cy - cy) < 0.03)
                            + string.Concat(kvadratici.Where(o => Math.Abs(o.Cx - cx) < 0.06 && Math.Abs(o.Cy - cy) < 0.03).Select(o => " [" + o.X0.ToString("0.000") + "," + o.Y0.ToString("0.000") + "," + o.X1.ToString("0.000") + "," + o.Y1.ToString("0.000")
                                + " vel " + ((o.X1 - o.X0) / sw).ToString("0.00") + "x" + ((o.Y1 - o.Y0) / sh).ToString("0.00") + (ostala.All(t => D(o, t) >= D(o, r)) ? "" : " bliže drugom polju") + "]")));
                    if (k != null) { r = new[] { k.X0, k.Y0, k.X1, k.Y1 }; nadjenKvadrat.Add(poljeId); }
                }
                return kvadratPolja[poljeId] = r;
            }

            /// <summary>Gustina mastila u unutrašnjosti kvadratića (bez ivica okvira).</summary>
            public double? Gustina(string poljeId)
            {
                if (Raster == null || Obrazac == null || !Obrazac.Polja.ContainsKey(poljeId)) return null;
                var r = KvadratNaStrani(poljeId);
                double dw = (r[2] - r[0]) * 0.22, dh = (r[3] - r[1]) * 0.22;
                return Raster.Gustina(r[0] + dw, r[1] + dh, r[2] - dw, r[3] - dh, false);
            }
        }

        public Rezultat Rasporedi(IEnumerable<Rec> reci, Raster raster = null)
        {
            var lista = reci.ToList();
            var rez = new Rezultat { Raster = raster };
            // Word → PDF: tekst okvira koji se ne vidi (pokriven drugim okvirom sa belom pozadinom ili slikom) nije podatak –
            // ni Word ga ne prikazuje. Vidljivost = mastilo na mestu reči na iscrtanoj strani.
            if (raster != null && lista.Any(r => r.Font == Rec.FontWord))
            {
                // bez linija okvira obrasca (ivica kvadratića ispod „X“ nije znak da se X vidi); unutrašnjih 70 % okvira reči
                double Vidljivo(Rec r) { double dx = (r.X1 - r.X0) * 0.15, dy = (r.Y1 - r.Y0) * 0.15; return raster.Gustina(r.X0 + dx, r.Y0 + dy, r.X1 - dx, r.Y1 - dy, true); }
                // vidljiv tekst: ≥ 0,25 (CUV_exGK33); pokriven „X“ u r20: 0,027 (ostaci natpisa ispod)
                var skriveno = lista.Where(r => r.Font == Rec.FontWord && Vidljivo(r) < 0.08).ToList();
                if (Environment.GetEnvironmentVariable("CIMPROVERA_VIDLJIVOST") == "1")
                    foreach (var r in lista.Where(x => x.Font == Rec.FontWord && x.T.Length <= 2)) Console.WriteLine("vidljivost " + r + " = " + Vidljivo(r).ToString("0.000"));
                foreach (var r in skriveno) lista.Remove(r);
                rez.SkriveniPodaci = skriveno;
            }
            var potpisi = PotpisiNaziva(lista);
            if (Obrasci.Sabloni.Count == 0) return rez;

            // Sidra za poravnanje: samo odštampani nazivi (ne podaci koji slučajno liče na naziv).
            var nazivi = lista.Where(r => JeNaziv(r, potpisi)).ToList();
            rez.Probe = Obrasci.Probaj(nazivi.Count >= 5 ? nazivi : lista, raster, lista);
            if (Environment.GetEnvironmentVariable("CIMPROVERA_DBG") == "1")
                foreach (var pr in rez.Probe) Console.WriteLine("  proba " + pr.Obrazac + ": pouzdano=" + pr.Pouzdano + " ukupno=" + pr.Ukupno + " tekst=" + pr.Tekst + "/" + pr.TekstKandidata + " odst=" + pr.Odstupanje.ToString("0.0000") + " " + pr.Razlog);
            var naj = rez.Probe.FirstOrDefault();
            // v3.0 (2.9.3 tačka 2): poravnanje za svaku stranu posebno; okviri rubrika ne smeju da izađu van strane – inače ponovo,
            // sa sledećim pouzdanim obrascem čiji su okviri na strani (ako ga nema, PRIMER stavlja oznake uz ivicu + INTERNO)
            if (naj != null && naj.Pouzdano && Obrasci.IzvanStrane(naj) > ObrasciSkup.DozvoljenPrepust)
            {
                var prepust = Obrasci.IzvanStrane(naj);
                var bolje = rez.Probe.FirstOrDefault(p => p != naj && p.Pouzdano && Obrasci.IzvanStrane(p) <= ObrasciSkup.DozvoljenPrepust);
                if (bolje != null)
                {
                    bolje.Razlog = (bolje.Razlog + "; ponovljeno poravnanje – " + naj.Obrazac + " izlazi " + (prepust * 100).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " % van strane").Trim(' ', ';');
                    rez.Probe.Remove(bolje); rez.Probe.Insert(0, bolje);
                    naj = bolje;
                }
                else naj.Razlog = (naj.Razlog + "; okviri izlaze " + (prepust * 100).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " % van strane").Trim(' ', ';');
            }
            if (naj == null || !naj.Pouzdano)
            {
                rez.Poravnanje = naj;
                rez.Obrazac = naj == null ? null : Obrasci.Po(naj.Obrazac);
                foreach (var r in lista) rez.Dodela.Add((r, null, JeNaziv(r, potpisi)));
                return rez;
            }
            rez.Poravnanje = naj;
            rez.Obrazac = Obrasci.Po(naj.Obrazac);
            var obrazac = rez.Obrazac;

            // Reč na mestu sidra šablona ili u krugu broja rubrike je deo odštampanog obrasca.
            var naMestuSidra = new HashSet<Rec>(naj.Parovi.Where(p => p.Vrsta == "tekst").SelectMany(p => lista.Where(r => r.T == p.Oznaka && Math.Abs(r.Cx - p.Px) < 1e-9 && Math.Abs(r.Cy - p.Py) < 1e-9)));
            var krugovi = raster?.Krugovi() ?? new List<Oblik>();
            // Sken: odštampani natpisi su sitniji od upisanih podataka (OCR ih često pogrešno pročita, pa nisu u rečniku).
            var skalaY = Math.Abs(naj.Y[1]);
            bool SitanNatpis(Rec r) => obrazac.VisinaNatpisa > 0 && r.Velicina == 0 && string.IsNullOrEmpty(r.Font)
                && (r.Y1 - r.Y0) * skalaY < obrazac.VisinaNatpisa && Regex.IsMatch(r.T, @"[A-ZА-ЯĐŠČĆŽbdfhkltđćčšžбдфђћ]") && !Regex.IsMatch(r.T, @"^\d[\d\s.,\-/]*$");
            // Broj rubrike u krugu: cela reč je u krugu, a krug je bar 1,5 puta viši od reči (cifra "0" iz podatka nije krug broja).
            bool UKrugu(Rec r) => Regex.IsMatch(r.T, @"^[\(\[|{]?\d{1,2}[ab]?[\)\]}|]?\W*$") && krugovi.Any(k =>
                r.X0 >= k.X0 - 0.003 && r.X1 <= k.X1 + 0.003 && r.Y0 >= k.Y0 - 0.003 && r.Y1 <= k.Y1 + 0.003 && (k.Y1 - k.Y0) >= (r.Y1 - r.Y0) * 1.5);

            // Sken: natpis rubrike koji OCR pročita sa greškom ("Vertraghéner" = "Vertraglicher") – reč na mestu sidra šablona,
            // približno ista (do 35 % slova različito).
            var sidraLista = obrazac.Sidra.Select(kv => (n: kv.Key, x: kv.Value.x, y: kv.Value.y)).ToList();
            bool PribliznoNatpis(Rec r)
            {
                if (r.Velicina > 0 || !string.IsNullOrEmpty(r.Font)) return false;
                var n = Norm(r.T);
                if (n.Length < 4 || Regex.IsMatch(n, @"\d")) return false;
                var (tx, ty) = naj.USablon(r.Cx, r.Cy);
                var dozvoljeno = Math.Max(1, (int)(n.Length * 0.35));
                return sidraLista.Any(s => Math.Abs(s.y - ty) < 0.012 && Math.Abs(s.x - tx) < 0.06 && Math.Abs(s.n.Length - n.Length) <= dozvoljeno
                                           && Saobracaj.Common.Text.TekstUtil.Rastojanje(s.n, n) <= dozvoljeno);
            }
            var pribliznoNatpisi = new HashSet<Rec>(lista.Where(PribliznoNatpis));

            // 0) blokovi teksta (Word okviri): ceo blok ide u rubriku u kojoj je veći deo njegovog teksta (površina reči), ne po
            //    početku reda – npr. tekst r13 koji prelazi u r14 ostaje u r13
            var rubrikaBloka = lista.Where(r => r.Blok > 0).GroupBy(r => r.Blok).ToDictionary(g => g.Key, g => g
                .Select(r => { var (bx, by) = naj.USablon(r.Cx, r.Cy); return (id: obrazac.RubrikaZa(bx, by), a: Math.Max(1e-6, (r.X1 - r.X0) * (r.Y1 - r.Y0))); })
                .Where(x => x.id != null).GroupBy(x => x.id).OrderByDescending(x => x.Sum(y => y.a)).Select(x => x.Key).FirstOrDefault());

            // Word → PDF: podaci su samo reči tekstualnog sloja (okviri); sve reči OCR-a slike obrasca su natpisi (nikad podatak)
            rez.IzWorda = lista.Any(r => r.Font == Rec.FontWord);

            // 1) svaka reč → rubrika po centru (koordinate šablona)
            var poRubrici = new Dictionary<string, List<(Rec r, Rec t, VrstaReci v)>>();
            foreach (var r in lista)
            {
                // r9 (OCR): sitno odštampani nazivi priloženih dokumenata („Invoice“, „Certificate of goods“ – GIPS) su podatak, ne natpis
                var (sx, sy) = naj.USablon(r.Cx, r.Cy);
                var sitan = SitanNatpis(r) && !(obrazac.RubrikaZa(sx, sy) == "9" && !R9Natpisi.Contains(Norm(r.T)) && Norm(r.T).Length >= 3);
                var vrsta = naMestuSidra.Contains(r) || UKrugu(r) || sitan || pribliznoNatpisi.Contains(r) ? VrstaReci.Naziv : Vrsta(r, potpisi);
                if (r.JePodatak) vrsta = VrstaReci.Podatak;
                else if (rez.IzWorda) vrsta = VrstaReci.Naziv;
                var (tx, ty) = naj.USablon(r.Cx, r.Cy);
                var id = r.Blok > 0 && rubrikaBloka.TryGetValue(r.Blok, out var rb) && rb != null ? rb : obrazac.RubrikaZa(tx, ty);
                if (vrsta == VrstaReci.Naziv || id == null) { rez.Dodela.Add((r, id, vrsta == VrstaReci.Naziv)); continue; }
                var (x0, y0) = naj.USablon(r.X0, r.Y0); var (x1, y1) = naj.USablon(r.X1, r.Y1);
                if (!poRubrici.TryGetValue(id, out var l)) poRubrici[id] = l = new List<(Rec, Rec, VrstaReci)>();
                l.Add((r, new Rec { T = r.T, X0 = x0, Y0 = y0, X1 = x1, Y1 = y1, Velicina = r.Velicina, Font = r.Font }, vrsta));
            }
            PrelivanjeR57(obrazac, naj, poRubrici, rez, potpisi);
            // red natpisa: reči na istom redu sa približnim natpisima (npr. "(e) Ugovor gri Vertraghéner Betarcerer-") bez cifara → natpis
            var naziviPoRedu = rez.Dodela.Where(d => d.naziv && pribliznoNatpisi.Contains(d.rec)).Select(d => d.rec).ToList();
            foreach (var kv in poRubrici)
            {
                var izbaciti = kv.Value.Where(x => x.v != VrstaReci.Podatak && !Regex.IsMatch(x.r.T, @"\d") && naziviPoRedu.Count(n => Math.Abs(n.Cy - x.r.Cy) < Math.Max(0.004, x.r.Visina * 0.6) && Math.Abs(n.Cx - x.r.Cx) < 0.12) >= 2).ToList();
                foreach (var x in izbaciti) { kv.Value.Remove(x); rez.Dodela.Add((x.r, kv.Key, true)); }
            }

            // 2) u svakoj rubrici: segmenti reda u fontu naziva koji su naziv rubrike (pri vrhu ili iz rečnika) se izbacuju
            foreach (var kv in poRubrici.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                var id = kv.Key; var b = obrazac.Rubrike[id];
                var mapa = kv.Value.ToDictionary(x => x.t, x => x);
                foreach (var linija in Raspored.Linije(kv.Value.Select(x => x.t)))
                {
                    var segmenti = new List<List<Rec>>();
                    Rec preth = null;
                    foreach (var w in linija.Reci)
                    {
                        if (preth == null || w.X0 - preth.X1 > Math.Max(preth.Visina, 0.006) * 1.6) segmenti.Add(new List<Rec>());
                        segmenti[segmenti.Count - 1].Add(w);
                        preth = w;
                    }
                    foreach (var seg in segmenti)
                    {
                        var izbaci = new HashSet<Rec>(seg.Where(w => KratakNatpis.Contains(Norm(w.T)) && mapa[w].v == VrstaReci.Kandidat));
                        var duge = seg.Where(w => Norm(w.T).Length >= 3 && !Regex.IsMatch(Norm(w.T), @"^\d+$")).ToList();
                        var sveIzRecnika = duge.Count > 0 && duge.All(w => recnik.Contains(Norm(w.T))) && seg.All(w => duge.Contains(w) || !Regex.IsMatch(w.T, @"\d"));
                        // v2.8: vrednost polja obrasca / Word okvira nikad nije natpis („Kelebia“ u r10/r20 – cuv za 1 vagon); u r9 su
                        // nazivi dokumenata („Invoice“, „Certificate of goods“, „Wagon list“) podatak – natpis je samo „Prilozi/Beilagen/Annexes“
                        bool MozeNatpis(Rec w) => mapa[w].v != VrstaReci.Podatak && (id != "9" || w.Velicina > 0 || R9Natpisi.Contains(Norm(w.T)) || KratakNatpis.Contains(Norm(w.T)));   // tekst PDF-a: font natpisa je pouzdan
                        if (sveIzRecnika) foreach (var w in seg.Where(MozeNatpis)) izbaci.Add(w);
                        else if (seg.Any(w => mapa[w].v == VrstaReci.Kandidat))
                        {
                            var kDuge = duge.Where(w => mapa[w].v == VrstaReci.Kandidat).ToList();
                            var udeo = kDuge.Count == 0 ? 0 : kDuge.Count(w => recnik.Contains(Norm(w.T))) / (double)kDuge.Count;
                            // Cifre (kućice r12, r17, r62…) nisu naziv rubrike i kada su istim fontom kao brojevi rubrika.
                            var samoCifre = seg.Any(w => Regex.IsMatch(w.T, @"\d")) && seg.All(w => Regex.IsMatch(w.T, @"^[\d\s,.\-/]+$"));
                            var naVrhu = !samoCifre && seg[0].Cy - b[1] < 0.022 && seg.All(w => mapa[w].v == VrstaReci.Kandidat);
                            if (udeo >= 0.5 || naVrhu) foreach (var w in seg.Where(w => mapa[w].v == VrstaReci.Kandidat && MozeNatpis(w))) izbaci.Add(w);
                        }
                        foreach (var w in seg)
                        {
                            // Broj rubrike odštampan u gornjem levom uglu nije podatak.
                            var broj = ReferenceEquals(w, seg[0]) && w.T.Trim('(', ')') == Regex.Match(id, @"^\d+[ab]?").Value && w.X0 - b[0] < 0.03 && w.Cy - b[1] < 0.015;
                            var original = mapa[w].r;
                            if (izbaci.Contains(w) || broj) { rez.Dodela.Add((original, id, true)); continue; }
                            rez.Dodela.Add((original, id, false));
                            if (!rez.Rubrike.TryGetValue(id, out var l)) rez.Rubrike[id] = l = new List<Rec>();
                            l.Add(original);
                        }
                    }
                }
            }
            // v3.2.5 (E1, CUV 26VISU005.pdf – obrazac sa poljima i dugmadima „Pulisci / Stampa / Esporta“): kada rubrika ima vrednost iz polja PDF obrasca
            // (AcroForm), vrednost je samo izabrana vrednost polja – tekst strane koji je u toj rubrici ostao posle izbacivanja natpisa (stavke padajuće liste
            // „RAILLOG …“, „SŽ - Tovor …“, „MIR …“, koje prekrivaju polja i ne vide se na strani) nije podatak; natpisi ostaju natpisi
            // Samo r57 (prevoznici): u ostalim rubrikama ostaci natpisa („o“ iz „VAT no.“) utiču na pravila (R1) – CIM SAD-HER 79, regresija „Primeri“.
            foreach (var kv in rez.Rubrike.Where(k => k.Key == "57").ToList())
                if (kv.Value.Any(x => x.Font == "AcroForm"))
                {
                    var tekstStrane = kv.Value.Where(x => !x.JePodatak).ToList();
                    if (tekstStrane.Count == 0) continue;
                    if (Environment.GetEnvironmentVariable("CIMPROVERA_DBG") == "1")
                        Console.Error.WriteLine("[dbg E1] r" + kv.Key + " izbačeno: " + string.Join(" ", tekstStrane.Select(x => x.T)));
                    foreach (var x in tekstStrane)
                    {
                        kv.Value.Remove(x);
                        var k = rez.Dodela.FindIndex(d => ReferenceEquals(d.rec, x));
                        if (k >= 0) rez.Dodela[k] = (x, kv.Key, true);
                    }
                }
            return rez;
        }

        /// <summary>
        /// v2.9.2 (2): redovi r57 (prevoznik / deonica) koji na skenu prelaze donju liniju rubrike („CIM - overen“: „5059 Fortrack
        /// Rail Kft“, „3212 Kombinovani Prevoz“ i „Subotica br. – Bor Teretna“ ispod linije, u r59/r60/r62 ili između rubrika)
        /// pripadaju r57. Uzimaju se samo segmenti u pojasu od dva reda odmah ispod r57, poravnati sa početkom kolone prevoznika ili
        /// deonice u r57, i samo kada bar jedan segment počinje šifrom prevoznika (4 cifre) ili sadrži oznaku stanice („br.“, „gr.“).
        /// </summary>
        private void PrelivanjeR57(ObrazacSablon obrazac, Poravnanje naj, Dictionary<string, List<(Rec r, Rec t, VrstaReci v)>> poRubrici, Rezultat rez, HashSet<string> potpisi)
        {
            if (!obrazac.Rubrike.TryGetValue("57", out var b) || !poRubrici.TryGetValue("57", out var l57) || l57.Count == 0) return;
            var linije57 = Raspored.Linije(l57.Where(x => x.v != VrstaReci.Naziv).Select(x => x.t)).Where(l => Regex.IsMatch(l.Tekst, @"^\s*\d{4}\s+\p{L}")).ToList();
            if (linije57.Count == 0) return;
            var visina = linije57.SelectMany(l => l.Reci).Average(w => w.Visina);
            // početci kolona u r57: prva reč reda (šifra prevoznika) i prva reč posle širokog razmaka (deonica)
            var poceci = new List<double>();
            foreach (var l in linije57)
            {
                poceci.Add(l.Reci[0].X0);
                for (int i = 1; i < l.Reci.Count; i++) if (l.Reci[i].X0 - l.Reci[i - 1].X1 > Math.Max(visina, 0.006) * 1.6) poceci.Add(l.Reci[i].X0);
            }
            var kandidati = new List<(Rec r, Rec t, string izId)>();
            // samo iz rubrika ispod r57 u kojima prevoznik ne upisuje ništa pre prevoza (59–61) i reči van rubrika – nikad iz r58a/r58b
            // (ugovorni prevoznik, pečat), r62 ni r29
            foreach (var kv in poRubrici.Where(k => k.Key == "59" || k.Key == "60" || k.Key == "61"))
                foreach (var x in kv.Value.Where(x => x.v != VrstaReci.Naziv)) kandidati.Add((x.r, x.t, kv.Key));
            foreach (var d in rez.Dodela.Where(d => d.rubrika == null && !d.naziv))
            {
                var (x0, y0) = naj.USablon(d.rec.X0, d.rec.Y0); var (x1, y1) = naj.USablon(d.rec.X1, d.rec.Y1);
                kandidati.Add((d.rec, new Rec { T = d.rec.T, X0 = x0, Y0 = y0, X1 = x1, Y1 = y1, Velicina = d.rec.Velicina, Font = d.rec.Font }, null));
            }
            var pojas = Math.Max(0.012, visina * 2.6);
            // reči van rubrika (između linija r57 i ispod nje) i reči susednih rubrika samo ispod donje linije r57
            var ispod = kandidati.Where(x => (x.izId == null ? x.t.Cy > b[1] : x.t.Cy > b[3]) && x.t.Cy < b[3] + pojas && x.t.X0 >= b[0] - 0.005 && x.t.X1 <= b[2] + 0.01).ToList();
            if (ispod.Count == 0) return;
            var mapa = ispod.ToDictionary(x => x.t, x => x);
            var preuzeti = new List<(Rec r, Rec t, string izId)>();
            bool imaPrevoznika = false;
            foreach (var l in Raspored.Linije(ispod.Select(x => x.t)))
            {
                var segmenti = new List<List<Rec>>();
                Rec preth = null;
                foreach (var w in l.Reci)
                {
                    if (preth == null || w.X0 - preth.X1 > Math.Max(visina, 0.006) * 1.6) segmenti.Add(new List<Rec>());
                    segmenti[segmenti.Count - 1].Add(w);
                    preth = w;
                }
                // red koji počinje šifrom prevoznika u koloni prevoznika ide ceo („5059 Fortrack   Kft   Szob br. – Kelebia br.“)
                var prvi = string.Join(" ", segmenti[0].Select(w => w.T));
                if (poceci.Any(p => Math.Abs(p - segmenti[0][0].X0) < 0.02) && Regex.IsMatch(prvi, @"^\s*\d{4}\s+\p{L}{2,}"))
                {
                    imaPrevoznika = true;
                    preuzeti.AddRange(l.Reci.Select(w => mapa[w]));
                    continue;
                }
                foreach (var seg in segmenti)
                {
                    if (!poceci.Any(p => Math.Abs(p - seg[0].X0) < 0.02)) continue;
                    var tekst = string.Join(" ", seg.Select(w => w.T));
                    if (!Regex.IsMatch(tekst, @"\p{L}{2,}")) continue;
                    if (Regex.IsMatch(tekst, @"^\s*\d{4}\s+\p{L}")) imaPrevoznika = true;
                    else if (!Regex.IsMatch(tekst, @"(?i)(?<!\p{L})(br|gr|gr\.st|granica|grenze|border)\.?(?!\p{L})|\p{L}{3,}\s*[-–]\s*\p{L}{3,}")) continue;
                    preuzeti.AddRange(seg.Select(w => mapa[w]));
                }
            }
            if (!imaPrevoznika) return;
            foreach (var x in preuzeti)
            {
                if (x.izId != null) poRubrici[x.izId].RemoveAll(y => ReferenceEquals(y.r, x.r));
                else rez.Dodela.RemoveAll(d => ReferenceEquals(d.rec, x.r));
                l57.Add((x.r, x.t, VrstaReci.Podatak));
            }
        }

        /// <summary>
        /// Potpisi fonta (font + veličina) kojima su odštampani nazivi rubrika: potpis kod kog su bar petina reči (i bar 5)
        /// iz rečnika naziva, ili font kojim su odštampani samo brojevi rubrika. Podaci su upisani drugim fontom ili veličinom.
        /// </summary>
        internal HashSet<string> PotpisiNaziva(List<Rec> reci)
        {
            var rez = new HashSet<string>();
            var kandidati = new List<(string potpis, double udeo)>();
            foreach (var g in reci.Where(r => r.Velicina > 0 && !r.JePodatak).GroupBy(r => r.Potpis))
            {
                var sve = g.ToList();
                if (sve.Count >= 10 && sve.Count(r => Regex.IsMatch(r.T, @"^\d{1,2}[ab]?\)?$")) >= sve.Count * 0.8) { rez.Add(g.Key); continue; }
                var duge = sve.Where(r => Norm(r.T).Length >= 3 && !Regex.IsMatch(Norm(r.T), @"^\d+$")).ToList();
                if (duge.Count < 5) continue;
                var uRecniku = duge.Count(r => recnik.Contains(Norm(r.T)));
                if (uRecniku >= 5 && uRecniku >= duge.Count * 0.2) kandidati.Add((g.Key, (double)uRecniku / duge.Count));
            }
            // Višejezični rečnik: i podaci ponekad sadrže reči iz rečnika (Számla, fuvarlevél…). Font naziva ima daleko najveći udeo
            // reči iz rečnika – font sa manje od polovine tog udela je font podataka.
            var najbolji = kandidati.Select(x => x.udeo).DefaultIfEmpty(0).Max();
            foreach (var (potpis, udeo) in kandidati) if (udeo >= najbolji * 0.5) rez.Add(potpis);
            return rez;
        }

        /// <summary>
        /// Tekst ćelije tabelarnog obrasca (Excel/Word) je natpis obrasca: sve reči od 3+ slova su u rečniku natpisa, ili tekst
        /// ima samo kratke reči bez cifara (npr. „ja“, „E mail“).
        /// </summary>
        internal bool JeNatpisCelije(string tekst)
        {
            var t = tekst ?? "";
            if (Regex.IsMatch(t.Trim(), @"^[xX×]$")) return false;
            var duge = Regex.Matches(t, @"\p{L}{3,}").Cast<Match>().Select(m => Norm(m.Value)).Where(x => x.Length >= 3).ToList();
            if (duge.Count == 0) return !Regex.IsMatch(t, @"\d") && Regex.IsMatch(t, @"\p{L}");
            return duge.All(recnik.Contains);
        }

        /// <summary>Odštampani naziv rubrike (za sidra): u fontu naziva i iz rečnika, ili (OCR) iz rečnika.</summary>
        internal bool JeNaziv(Rec r, HashSet<string> potpisi)
        {
            var v = Vrsta(r, potpisi);
            return v == VrstaReci.Naziv || (v == VrstaReci.Kandidat && (recnik.Contains(Norm(r.T)) || Norm(r.T).Length >= 4));
        }

        /// <summary>Kratki odštampani natpisi u rubrikama (skraćenice obrasca), ne podaci.</summary>
        /// <summary>Natpisi rubrike 9 (u r9 su ostale reči iz rečnika nazivi priloženih dokumenata, tj. podatak).</summary>
        private static readonly HashSet<string> R9Natpisi = new HashSet<string> { "annexes", "annexe", "annex", "beilagen", "beilage", "prilozi", "prilog", "prilozeni", "attachments", "attached", "enclosures", "pieces", "jointes", "mellekletek", "melleklet", "allegati", "anexe", "anexa", "prilohy", "priloha", "zalaczniki", "priloge", "прилози", "прилог" };

        private static readonly HashSet<string> KratakNatpis = new HashSet<string> { "бр", "br", "nr", "tel", "fax", "faks", "ja", "да", "da", "od", "do", "bis", "von" };

        private enum VrstaReci { Podatak, Naziv, Kandidat }

        /// <summary>Da li je reč odštampani naziv rubrike, podatak, ili kandidat (font naziva – odluka po segmentu reda).</summary>
        private VrstaReci Vrsta(Rec r, HashSet<string> potpisiNaziva)
        {
            if (r.JePodatak) return VrstaReci.Podatak; // vrednost polja PDF obrasca / tekst Word okvira je uvek podatak
            if (r.Velicina > 0)
            {
                if (potpisiNaziva.Contains(r.Potpis)) return VrstaReci.Kandidat;
                if (potpisiNaziva.Count > 0) return VrstaReci.Podatak;
                return r.Velicina < 5.5 ? VrstaReci.Naziv : VrstaReci.Podatak;
            }
            // OCR: font nije poznat → rečnik naziva rubrika (reči od 3+ znaka, da se ne izbace podaci kao "KP", "RS").
            if (Regex.IsMatch(r.T, @"^[\(\[|{]?\d{1,2}[ab]?[\)\]}|]\W*$")) return VrstaReci.Naziv;   // odštampan broj rubrike "(57)", "62)"
            var n = Norm(r.T);
            if (n.Length < 3 || Regex.IsMatch(n, @"^\d+$")) return VrstaReci.Podatak;
            return recnik.Contains(n) || SlicnoNazivu(n) ? VrstaReci.Naziv : VrstaReci.Podatak;
        }

        private Dictionary<string, List<string>> recnikPoPocetku;

        /// <summary>OCR greška u nazivu rubrike ("Vrijdenost" → "vrijednost"): 1 slovo za reči do 7 znakova, 2 za duže.</summary>
        private bool SlicnoNazivu(string n)
        {
            if (n.Length < 5) return false;
            if (recnikPoPocetku == null)
                recnikPoPocetku = recnik.Where(x => x.Length >= 5).GroupBy(x => x.Substring(0, 1)).ToDictionary(g => g.Key, g => g.ToList());
            if (!recnikPoPocetku.TryGetValue(n.Substring(0, 1), out var kandidati)) return false;
            var dozvoljeno = n.Length >= 8 ? 2 : 1;
            return kandidati.Any(k => Math.Abs(k.Length - n.Length) <= dozvoljeno && Saobracaj.Common.Text.TekstUtil.Rastojanje(k, n) <= dozvoljeno);
        }
    }

    internal static class StanjePolja
    {
        public const string Oznaceno = "oznaceno";
        public const string Prazno = "prazno";
        public const string Nesigurno = "nesigurno";
    }
}
