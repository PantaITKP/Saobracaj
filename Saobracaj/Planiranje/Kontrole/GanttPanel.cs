using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Kontrole
{
    // Period: svetla pozadinska traka preko celog reda (npr. premeštaj u stanicu); Ukinuta: isprekidan okvir bez boje
    // (smena iz turnusa u periodu odsustva); Oznaka: samo tekst (npr. pokrivenost dana).
    internal enum VrstaTrake { Posao, DvostrukaVuca, Zauzetost, BezLokomotive, Nacrt, Dostupnost, Period, Ukinuta, Oznaka }

    internal sealed class GanttRed
    {
        internal int? Kljuc;
        internal string Naslov;
        internal string Podnaslov;
        // Podnaslov po delovima (tekst, crveno) umesto Podnaslov, npr. oznaka MŠ-A-Z-I-Š sa crvenim slovom koje fali.
        internal List<KeyValuePair<string, bool>> PodnaslovDelovi;
        // Vrednosti dodatnih kolona levo od gantograma (GanttPanel.Kolone), istim redom.
        internal string[] Vrednosti;
        // Red bez imena i pomeranja (npr. pokrivenost grupe): naslov sporednom bojom, pozadina zaglavlja.
        internal bool Zbirni;
        internal int Traka;
    }

    // Dodatna kolona levo od gantograma (posle kolone naslova reda); sakrivena se ne crta.
    internal sealed class GanttKolona
    {
        internal string Naslov;
        internal int Sirina;
        internal bool Vidljiva = true;
    }

    internal sealed class GanttTraka
    {
        internal int? RedKljuc;
        internal DateTime Od;
        internal DateTime Do;
        internal string Tekst;
        internal VrstaTrake Vrsta;
        internal bool Konflikt;
        internal int? PosaoID;
        // Dvoklik bez prevlačenja (npr. task na gantogramu Taskova); PosaoID uključuje i prevlačenje.
        internal int? ZapisID;
        // Opis na prelazu mišem.
        internal string Opis;
        // Boja šrafure trake Zauzetost (npr. bolovanje, godišnji odmor); prazno = siva. Kod BezLokomotive boja okvira.
        internal Color? Boja;
        // Uređivanje (GanttPanel.UrediSmene): traka se pomera mišem (vreme i red) i razvlači za ivicu;
        // Izvor je mala oznaka u traci (T turnus, R ručno).
        internal bool Pomerljiva;
        internal bool Razvlacljiva;
        internal string Izvor;
        internal int Traka;
        internal Rectangle Okvir;
    }

    // Crtanje na OnPaint: red je lokomotiva, a trake se ređaju u trake reda kad se preklapaju.
    internal sealed class GanttPanel : Panel
    {
        private static readonly Color Zuta = ColorTranslator.FromHtml("#E0A800");
        private static readonly Color Servis = ColorTranslator.FromHtml("#8A8078");
        private static readonly Color Dostupna = ColorTranslator.FromHtml("#DCEFE2");

        private readonly List<GanttRed> redovi = new List<GanttRed>();
        private readonly List<GanttTraka> trake = new List<GanttTraka>();
        private DateTime od = DateTime.Today, doVreme = DateTime.Today.AddDays(7);
        private bool poSatima;
        private GanttTraka vucena;
        private Point pritisak;
        private Point poslednja;
        private bool prevlacenje;
        private readonly ToolTip opis = new ToolTip { InitialDelay = 300, AutoPopDelay = 15000 };
        private GanttTraka podMisem;

        internal event Action<GanttTraka> DvoklikTraka;
        internal event Action<GanttTraka, int> PrevucenaTraka;
        internal event Action<GanttTraka, Point> DesniKlikTraka;

        // ---------- Uređivanje (gantogram osoblja); dok je UrediSmene = false, ništa od ovoga ne radi ----------
        // Kontrola ništa ne upisuje: javlja događaje, a forma upisuje i ponovo prikazuje.
        private bool urediSmene;
        internal bool UrediSmene
        {
            get { return urediSmene; }
            set
            {
                urediSmene = value;
                // Tastatura (strelice, Delete) traži da panel može da dobije fokus.
                SetStyle(ControlStyles.Selectable, value);
                TabStop = value;
            }
        }
        // Pomerena ili razvučena traka: novi red (null = isti), novo vreme i da li je Ctrl pri puštanju (kopija).
        internal event Action<GanttTraka, int?, DateTime, DateTime, bool> IzmenjenaTraka;
        // Prevlačenje po praznom delu reda ili dvoklik na prazno (dnevna 07–19 tog dana).
        internal event Action<int, DateTime, DateTime> NovaTraka;
        internal event Action<IList<GanttTraka>> ObrisaneTrake;
        internal event Action<int, DateTime, Point> DesniKlikPrazno;
        // Klik bez vučenja na traku koja se ne pomera (npr. „Nepopunjeno radno mesto“).
        internal event Action<GanttTraka> KlikTraka;
        // Provera tokom vučenja (tekst ide u opis ispod vremena); null = bez napomene.
        internal Func<GanttTraka, int?, DateTime, DateTime, string> ProveraVucenja;
        // Naziv reda za opis tokom vučenja na drugi red.
        internal Func<int, string> NazivReda;

        private enum Hvat { Nema, Pomeranje, LevaIvica, DesnaIvica, Nova }
        private Hvat hvat;
        private DateTime hvatOd, hvatDo, senkaOd, senkaDo;
        private int? hvatRed, senkaRed;
        private readonly HashSet<GanttTraka> izabrane = new HashSet<GanttTraka>();
        private readonly ToolTip opisVucenja = new ToolTip();

        private int Ivica => Theme.Dp(6);

        internal IList<GanttTraka> Izabrane => izabrane.ToList();

        private int VisinaTrake => Theme.Dp(20);
        private int RazmakTrake => Theme.Dp(2);
        private int SirinaImena => Theme.Dp(170);
        private int SirinaNaslova => SirinaImena + Kolone.Where(k => k.Vidljiva).Sum(k => k.Sirina);

        // Dodatne kolone levo (GanttRed.Vrednosti) i naslov kolone imena; bez naslova zaglavlje levo ostaje prazno.
        internal readonly List<GanttKolona> Kolone = new List<GanttKolona>();
        internal string NaslovImena { get; set; }
        // Stanje filtera i sortiranja zaglavlja levo (-1 = kolona imena, inače indeks u Kolone); samo za prikaz oznake.
        internal Func<int, bool> Filtrirana;
        internal int SortKolona = -2;
        internal bool SortOpadajuce;
        // Klik na zaglavlje kolone levo: kolona (-1 = ime), taster i tačka ekrana ispod zaglavlja kolone.
        internal event Action<int, MouseButtons, Point> KlikZaglavlja;
        private int VisinaZaglavlja => Theme.Dp(52);
        private int VrhNaslovaKolone => (VisinaZaglavlja - Theme.Dp(18)) / 2;

        internal GanttPanel()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            AutoScroll = true;
            BackColor = Color.White;
            Font = Theme.Tekstualni(8.5f);
            // Zaglavlje je zakucano na vrhu, pa pomeranje mora da precrta sve; inače se kopija zaglavlja pomeri sa slikom.
            Scroll += (s, e) => Invalidate();
            MouseWheel += (s, e) => Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { opis.Dispose(); opisVucenja.Dispose(); podebljan?.Dispose(); }
            base.Dispose(disposing);
        }

        internal void Prikazi(DateTime pocetak, DateTime kraj, bool satno, IEnumerable<GanttRed> noviRedovi, IEnumerable<GanttTraka> noveTrake)
        {
            od = pocetak;
            doVreme = kraj;
            poSatima = satno;
            redovi.Clear();
            redovi.AddRange(noviRedovi);
            trake.Clear();
            trake.AddRange(noveTrake.Where(t => t.Do > od && t.Od < doVreme));
            // Izbor preživljava novi prikaz po istom redu i vremenu (posle upisa forma pravi nove trake).
            List<GanttTraka> bile = izabrane.ToList();
            izabrane.Clear();
            foreach (GanttTraka b in bile)
            {
                GanttTraka ista = trake.FirstOrDefault(t => t.RedKljuc == b.RedKljuc && t.Od == b.Od && t.Do == b.Do && t.Vrsta == b.Vrsta);
                if (ista != null) izabrane.Add(ista);
            }
            RasporediTrake();
            PodesiVisinu();
            Invalidate();
        }

        private void RasporediTrake()
        {
            foreach (GanttRed red in redovi)
            {
                var krajevi = new List<DateTime>();
                // Pozadinski period ne zauzima traku reda; crta se preko celog reda, ispod ostalih.
                foreach (GanttTraka t in trake.Where(x => x.RedKljuc == red.Kljuc && x.Vrsta == VrstaTrake.Period)) t.Traka = 0;
                foreach (GanttTraka t in trake.Where(x => x.RedKljuc == red.Kljuc && x.Vrsta != VrstaTrake.Period).OrderBy(x => x.Od))
                {
                    int i = krajevi.FindIndex(k => k <= t.Od);
                    if (i < 0) { krajevi.Add(t.Do); i = krajevi.Count - 1; }
                    else krajevi[i] = t.Do;
                    t.Traka = i;
                }
                red.Traka = Math.Max(1, krajevi.Count);
            }
        }

        private int VisinaReda(GanttRed r)
        {
            int h = r.Traka * (VisinaTrake + RazmakTrake) + Theme.Dp(10);
            // Podnaslov je ispod naslova, pa red mora biti dovoljno visok za oba (kao red u gantogramu Pepela).
            return string.IsNullOrEmpty(r.Podnaslov) && r.PodnaslovDelovi == null ? Math.Max(h, Theme.Dp(30)) : Math.Max(h, Theme.Dp(44));
        }

        // Trake reda su vertikalno na sredini reda.
        private int PomakTraka(GanttRed r)
        {
            return (VisinaReda(r) - r.Traka * (VisinaTrake + RazmakTrake) + RazmakTrake) / 2;
        }

        private void PodesiVisinu()
        {
            AutoScrollMinSize = new Size(0, VisinaZaglavlja + redovi.Sum(VisinaReda));
        }

        private float X(DateTime t, int sirina)
        {
            double ukupno = (doVreme - od).TotalMinutes;
            double deo = (t - od).TotalMinutes / ukupno;
            return SirinaNaslova + (float)(Math.Max(0, Math.Min(1, deo)) * sirina);
        }

        // Izgled kao gantogram Pepela (PepeoGanttChart): dani sa satima u zaglavlju, vikend, naizmenični redovi, mreža iza traka.
        private static readonly Color Plava = Color.FromArgb(65, 126, 180);
        private static readonly Color PlavaTamna = Color.FromArgb(38, 62, 92);
        private static readonly Color NacrtPodloga = Color.FromArgb(232, 241, 251);
        private static readonly Color Vikend = Color.FromArgb(249, 239, 239);
        private static readonly Color Naizmenicno = Color.FromArgb(250, 250, 251);
        private static readonly Color PozadinaZaglavlja = Color.FromArgb(246, 247, 249);
        private static readonly Color LinijaZaglavlja = Color.FromArgb(218, 222, 228);
        private static readonly Color LinijaDana = Color.FromArgb(197, 202, 209);
        private static readonly Color LinijaSata = Color.FromArgb(235, 237, 240);
        private static readonly Color LinijaReda = Color.FromArgb(225, 228, 232);
        private static readonly Color Sada = Color.FromArgb(194, 42, 48);
        private static readonly Color Naslov = Color.FromArgb(35, 38, 42);

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.None;
            int sirina = Math.Max(1, ClientSize.Width - SirinaNaslova);
            int pomak = AutoScrollPosition.Y;
            int y = VisinaZaglavlja + pomak;
            NacrtajPozadinu(g, sirina, pomak);

            using (var sporedni = new SolidBrush(Theme.TekstSporedni))
            using (var tekst = new SolidBrush(Naslov))
            {
                Font naslov = Theme.Tekstualni(9f, true);
                foreach (GanttRed r in redovi)
                {
                    int h = VisinaReda(r);
                    bool dvaReda = r.PodnaslovDelovi != null || !string.IsNullOrEmpty(r.Podnaslov);
                    int vrh = y + (dvaReda ? Math.Max(Theme.Dp(3), (h - Theme.Dp(38)) / 2) : (h - Theme.Dp(18)) / 2);
                    g.DrawString(r.Naslov, naslov, r.Zbirni ? sporedni : tekst, new RectangleF(Theme.Dp(10), vrh + Theme.Dp(1), SirinaImena - Theme.Dp(14), Theme.Dp(18)));
                    if (r.PodnaslovDelovi != null) NacrtajDelove(g, r.PodnaslovDelovi, Theme.Dp(10), vrh + Theme.Dp(20), sporedni);
                    else if (!string.IsNullOrEmpty(r.Podnaslov))
                        g.DrawString(r.Podnaslov, Font, sporedni, new RectangleF(Theme.Dp(10), vrh + Theme.Dp(20), SirinaImena - Theme.Dp(14), Theme.Dp(16)));
                    int x = SirinaImena;
                    for (int i = 0; i < Kolone.Count; i++)
                    {
                        if (!Kolone[i].Vidljiva) continue;
                        string v = r.Vrednosti != null && i < r.Vrednosti.Length ? r.Vrednosti[i] : null;
                        if (!string.IsNullOrEmpty(v))
                            g.DrawString(v, Font, tekst, new RectangleF(x + Theme.Dp(6), vrh + Theme.Dp(2), Kolone[i].Sirina - Theme.Dp(10), h - (vrh - y) - Theme.Dp(2)));
                        x += Kolone[i].Sirina;
                    }
                    // Pozadinski periodi prvi, da ostale trake budu iznad njih.
                    foreach (GanttTraka t in trake.Where(tr => tr.RedKljuc == r.Kljuc).OrderBy(tr => tr.Vrsta == VrstaTrake.Period ? 0 : 1))
                        NacrtajTraku(g, t, y, sirina, h, PomakTraka(r));
                    y += h;
                }
                NacrtajZaglavlje(g, sporedni, naslov, sirina);
            }

            if (prevlacenje && vucena != null)
                using (var okvir = new Pen(Theme.Primarna, 2) { DashStyle = DashStyle.Dash })
                    g.DrawRectangle(okvir, poslednja.X - vucena.Okvir.Width / 2, poslednja.Y - VisinaTrake / 2, vucena.Okvir.Width, VisinaTrake);
            if (UrediSmene && hvat != Hvat.Nema && prevlacenje) NacrtajSenku(g, sirina);
        }

        // Senka nove pozicije trake tokom vučenja.
        private void NacrtajSenku(Graphics g, int sirina)
        {
            int? yReda = VrhReda(senkaRed);
            if (!yReda.HasValue) return;
            float x1 = X(senkaOd, sirina), x2 = X(senkaDo, sirina);
            var r = new RectangleF(x1, yReda.Value, Math.Max(Theme.Dp(4), x2 - x1), VisinaTrake);
            using (var b = new SolidBrush(Color.FromArgb(90, Theme.Primarna)))
            using (var okvir = new Pen(Theme.Primarna, 1.5f) { DashStyle = DashStyle.Dash })
            {
                g.FillRectangle(b, r);
                g.DrawRectangle(okvir, r.X, r.Y, r.Width, r.Height);
            }
        }

        // Vrh prve trake reda (senka vučenja).
        private int? VrhReda(int? kljuc)
        {
            int y = VisinaZaglavlja + AutoScrollPosition.Y;
            foreach (GanttRed r in redovi)
            {
                if (r.Kljuc == kljuc && !r.Zbirni) return y + PomakTraka(r);
                y += VisinaReda(r);
            }
            return null;
        }

        private void NacrtajDelove(Graphics g, List<KeyValuePair<string, bool>> delovi, float x, float y, Brush sporedni)
        {
            using (var crveno = new SolidBrush(Color.FromArgb(0xC6, 0x28, 0x28)))
            using (var f = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap })
                foreach (KeyValuePair<string, bool> d in delovi)
                {
                    if (string.IsNullOrEmpty(d.Key)) continue;
                    if (x > SirinaImena - Theme.Dp(4)) break;
                    Font slova = d.Value ? Podebljan : Font;
                    g.DrawString(d.Key, slova, d.Value ? crveno : sporedni, x, y, f);
                    x += g.MeasureString(d.Key, slova, PointF.Empty, f).Width;
                }
        }

        private Font podebljan;
        private Font Podebljan => podebljan ?? (podebljan = new Font(Font, FontStyle.Bold));

        // Razmak oznaka i linija sati, da se oznake ne preklapaju (po danima obično 6 h, kao u Pepelu); 24 = bez sati.
        private int KorakSati(int sirina)
        {
            double poSatu = sirina / Math.Max(1, (doVreme - od).TotalHours);
            foreach (int k in new[] { 1, 2, 3, 6, 12 })
                if (k * poSatu >= Theme.Dp(36)) return k;
            return 24;
        }

        // Pozadina ispod traka: naizmenični redovi, zbirni redovi, vikend, linije dana i sati, sadašnje vreme.
        private void NacrtajPozadinu(Graphics g, int sirina, int pomak)
        {
            int y = VisinaZaglavlja + pomak, i = 0;
            using (var naizmenicno = new SolidBrush(Naizmenicno))
            using (var zbirni = new SolidBrush(Theme.ZaglavljeTabele))
            using (var red = new Pen(LinijaReda))
                foreach (GanttRed r in redovi)
                {
                    int h = VisinaReda(r);
                    if (r.Zbirni) g.FillRectangle(zbirni, 0, y, ClientSize.Width, h);
                    else if (i % 2 == 1) g.FillRectangle(naizmenicno, 0, y, ClientSize.Width, h);
                    g.DrawLine(red, 0, y + h - 1, ClientSize.Width, y + h - 1);
                    y += h;
                    i++;
                }
            int vrh = VisinaZaglavlja, dno = Math.Min(y, ClientSize.Height);
            if (dno <= vrh) return;
            GraphicsState st = g.Save();
            g.SetClip(new Rectangle(SirinaNaslova, vrh, sirina, dno - vrh), CombineMode.Intersect);
            int korak = KorakSati(sirina);
            using (var vikend = new SolidBrush(Color.FromArgb(120, Vikend)))
            using (var dan = new Pen(LinijaDana))
            using (var sat = new Pen(LinijaSata))
                for (DateTime d = od.Date; d < doVreme; d = d.AddDays(1))
                {
                    float x = X(d, sirina), x2 = X(d.AddDays(1), sirina);
                    if (d.DayOfWeek == DayOfWeek.Saturday || d.DayOfWeek == DayOfWeek.Sunday) g.FillRectangle(vikend, x, vrh, x2 - x, dno - vrh);
                    for (int h = korak; h < 24; h += korak)
                    {
                        float hx = X(d.AddHours(h), sirina);
                        g.DrawLine(sat, hx, vrh, hx, dno);
                    }
                    g.DrawLine(dan, x, vrh, x, dno);
                }
            if (DateTime.Now > od && DateTime.Now < doVreme)
                using (var p = new Pen(Color.FromArgb(170, Sada), 1.5f) { DashStyle = DashStyle.Dash })
                {
                    float x = X(DateTime.Now, sirina);
                    g.DrawLine(p, x, vrh, x, dno);
                }
            g.Restore(st);
        }

        // Zaglavlje: kolone levo (sortiranje i filter) i vremenska osa – dan gore, sati ispod; vikend obojen.
        private void NacrtajZaglavlje(Graphics g, Brush sporedni, Font naslov, int sirina)
        {
            using (var pozadina = new SolidBrush(PozadinaZaglavlja))
            using (var vikend = new SolidBrush(Vikend))
            using (var linija = new Pen(LinijaZaglavlja))
            using (var levo = new Pen(LinijaReda))
            using (var dan = new SolidBrush(Color.FromArgb(55, 58, 63)))
            using (var sat = new SolidBrush(Color.Gray))
            using (var centar = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                g.FillRectangle(pozadina, 0, 0, ClientSize.Width, VisinaZaglavlja);
                int polovina = VisinaZaglavlja / 2, korak = KorakSati(sirina);
                for (DateTime d = od.Date; d < doVreme; d = d.AddDays(1))
                {
                    float x = Math.Max(SirinaNaslova, X(d, sirina)), x2 = X(d.AddDays(1), sirina);
                    if (x2 - x < 1) continue;
                    if (d.DayOfWeek == DayOfWeek.Saturday || d.DayOfWeek == DayOfWeek.Sunday) g.FillRectangle(vikend, x, 0, x2 - x, VisinaZaglavlja);
                    g.DrawLine(linija, x2, 0, x2, VisinaZaglavlja);
                    string s = x2 - x >= Theme.Dp(70) ? Skraceno(d) + " " + d.ToString("dd.MM.") : x2 - x >= Theme.Dp(26) ? d.ToString("dd.") : "";
                    // Po danima bez sati natpis dana je na sredini visine.
                    var r = korak < 24 ? new RectangleF(x, Theme.Dp(4), x2 - x, polovina - Theme.Dp(4)) : new RectangleF(x, 0, x2 - x, VisinaZaglavlja);
                    g.DrawString(s, naslov, dan, r, centar);
                    for (int h = korak; h < 24; h += korak)
                    {
                        float hx = X(d.AddHours(h), sirina);
                        g.DrawString(h.ToString("00") + (korak < 3 ? "" : ":00"), Font, sat, new RectangleF(hx - Theme.Dp(23), polovina, Theme.Dp(46), polovina - Theme.Dp(2)), centar);
                    }
                }
                if (DateTime.Now > od && DateTime.Now < doVreme)
                    using (var p = new Pen(Sada, 2f))
                    {
                        float x = X(DateTime.Now, sirina);
                        g.DrawLine(p, x, VisinaZaglavlja - Theme.Dp(8), x, VisinaZaglavlja);
                    }
                g.DrawLine(linija, 0, VisinaZaglavlja - 1, ClientSize.Width, VisinaZaglavlja - 1);
                if (!string.IsNullOrEmpty(NaslovImena)) NacrtajZaglavljeKolone(g, -1, NaslovImena, 0, SirinaImena, naslov, sporedni);
                int xk = SirinaImena;
                for (int i = 0; i < Kolone.Count; i++)
                {
                    if (!Kolone[i].Vidljiva) continue;
                    g.DrawLine(levo, xk, 0, xk, ClientSize.Height);
                    NacrtajZaglavljeKolone(g, i, Kolone[i].Naslov, xk, Kolone[i].Sirina, naslov, sporedni);
                    xk += Kolone[i].Sirina;
                }
                g.DrawLine(linija, SirinaNaslova, 0, SirinaNaslova, ClientSize.Height);
            }
        }

        // Zaglavlje kolone levo: naslov, strelica sortiranja i oznaka filtera (▼ je istaknut kad je kolona filtrirana).
        private void NacrtajZaglavljeKolone(Graphics g, int kolona, string tekst, int x, int sirina, Font naslov, Brush sporedni)
        {
            tekst = Saobracaj.Lokalizacija.Jezik.T(tekst);
            if (KlikZaglavlja == null)
            {
                g.DrawString(tekst, naslov, sporedni, x + Theme.Dp(6), VrhNaslovaKolone);
                return;
            }
            bool filtrirana = Filtrirana != null && Filtrirana(kolona);
            string sort = SortKolona == kolona ? (SortOpadajuce ? " ↓" : " ↑") : "";
            using (var istaknut = new SolidBrush(Theme.Primarna))
            using (var f = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                int strelica = Theme.Dp(16);
                g.DrawString(tekst + sort, naslov, filtrirana || sort.Length > 0 ? istaknut : sporedni,
                    new RectangleF(x + Theme.Dp(6), VrhNaslovaKolone, Math.Max(0, sirina - strelica - Theme.Dp(8)), Theme.Dp(18)), f);
                g.DrawString(filtrirana ? "▼" : "▾", naslov, filtrirana ? istaknut : sporedni, x + sirina - strelica, VrhNaslovaKolone);
            }
        }

        // Kolona levo na x u zaglavlju: -1 = ime, indeks u Kolone, ili null (nije kolona levo).
        private int? KolonaNa(int x)
        {
            if (x < SirinaImena) return -1;
            int xk = SirinaImena;
            for (int i = 0; i < Kolone.Count; i++)
            {
                if (!Kolone[i].Vidljiva) continue;
                if (x < xk + Kolone[i].Sirina) return i;
                xk += Kolone[i].Sirina;
            }
            return null;
        }

        private int LevoKolone(int kolona)
        {
            if (kolona < 0) return 0;
            int xk = SirinaImena;
            for (int i = 0; i < kolona; i++) if (Kolone[i].Vidljiva) xk += Kolone[i].Sirina;
            return xk;
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (KlikZaglavlja == null || e.Y >= VisinaZaglavlja) return;
            int? k = KolonaNa(e.X);
            if (k.HasValue) KlikZaglavlja(k.Value, e.Button, PointToScreen(new Point(LevoKolone(k.Value), VisinaZaglavlja)));
        }

        private static string Skraceno(DateTime t)
        {
            string[] dani = { "ned", "pon", "uto", "sre", "čet", "pet", "sub" };
            return dani[(int)t.DayOfWeek];
        }

        private void NacrtajTraku(Graphics g, GanttTraka t, int yReda, int sirina, int visinaReda, int pomakTraka)
        {
            float x1 = X(t.Od, sirina), x2 = X(t.Do, sirina);
            int y = yReda + pomakTraka + t.Traka * (VisinaTrake + RazmakTrake);
            var r = new Rectangle((int)x1, y, Math.Max(Theme.Dp(4), (int)(x2 - x1)), VisinaTrake);
            // Pozadinski period zauzima ceo red; natpis je pri dnu, ispod traka.
            if (t.Vrsta == VrstaTrake.Period) r = new Rectangle((int)x1, yReda + 1, Math.Max(Theme.Dp(4), (int)(x2 - x1)), visinaReda - 1);
            t.Okvir = r;
            Color tekst = Color.White;
            switch (t.Vrsta)
            {
                case VrstaTrake.Period:
                    using (var b = new SolidBrush(Color.FromArgb(70, t.Boja ?? Color.SteelBlue))) g.FillRectangle(b, r);
                    using (var okvir = new Pen(Color.FromArgb(140, t.Boja ?? Color.SteelBlue))) g.DrawRectangle(okvir, r.X, r.Y, r.Width - 1, r.Height - 1);
                    using (var b = new SolidBrush(t.Boja ?? Color.SteelBlue))
                    using (var f = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, LineAlignment = StringAlignment.Far, FormatFlags = StringFormatFlags.NoWrap })
                        g.DrawString(t.Tekst, Font, b, new RectangleF(r.X + Theme.Dp(4), r.Y, Math.Max(0, r.Width - Theme.Dp(6)), r.Height - Theme.Dp(1)), f);
                    if (izabrane.Contains(t))
                        using (var okvir = new Pen(Theme.Primarna, 2)) g.DrawRectangle(okvir, r);
                    return;
                case VrstaTrake.Ukinuta:
                    using (var okvir = new Pen(Theme.TekstSporedni, 1.5f) { DashStyle = DashStyle.Dash }) g.DrawRectangle(okvir, r);
                    tekst = Theme.TekstSporedni;
                    break;
                case VrstaTrake.Oznaka:
                    tekst = Theme.TekstSporedni;
                    break;
                case VrstaTrake.Zauzetost:
                    using (var srafura = new HatchBrush(HatchStyle.WideUpwardDiagonal, t.Boja ?? Servis, Color.FromArgb(242, 240, 237)))
                        g.FillRectangle(srafura, r);
                    using (var okvir = new Pen(Color.FromArgb(160, t.Boja ?? Servis))) g.DrawRectangle(okvir, r.X, r.Y, r.Width - 1, r.Height - 1);
                    tekst = Theme.Tekst;
                    break;
                case VrstaTrake.BezLokomotive:
                case VrstaTrake.Nacrt:
                    using (var b = new SolidBrush(t.Boja.HasValue ? Theme.ObaveznoPodloga : NacrtPodloga)) g.FillRectangle(b, r);
                    using (var okvir = new Pen(t.Boja ?? Plava, 1.5f) { DashStyle = DashStyle.Dash }) g.DrawRectangle(okvir, r.X, r.Y, r.Width - 1, r.Height - 1);
                    tekst = t.Boja ?? PlavaTamna;
                    break;
                case VrstaTrake.Dostupnost:
                    using (var b = new SolidBrush(Dostupna)) g.FillRectangle(b, r);
                    using (var okvir = new Pen(Color.FromArgb(150, 196, 166))) g.DrawRectangle(okvir, r.X, r.Y, r.Width - 1, r.Height - 1);
                    tekst = Theme.Tekst;
                    break;
                case VrstaTrake.DvostrukaVuca:
                    using (var b = new SolidBrush(PlavaTamna)) g.FillRectangle(b, r);
                    break;
                default:
                    // Boja obične trake samo kad je zadata (npr. rezi vožnja na gantogramu taskova JOBS-a).
                    using (var b = new SolidBrush(t.Boja ?? Plava)) g.FillRectangle(b, r);
                    break;
            }
            if (t.Konflikt)
                using (var okvir = new Pen(Zuta, 2)) g.DrawRectangle(okvir, r.X - 1, r.Y - 1, r.Width + 1, r.Height + 1);
            if (izabrane.Contains(t))
                using (var okvir = new Pen(Theme.Primarna, 2)) g.DrawRectangle(okvir, r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2);
            // Oznaka izvora (T turnus, R ručno) u desnom uglu; tekst trake se skraćuje da je ne prekrije.
            int izvor = 0;
            if (!string.IsNullOrEmpty(t.Izvor) && r.Width > Theme.Dp(90) && !(t.Tekst ?? "").EndsWith(" " + t.Izvor))
            {
                izvor = Theme.Dp(12);
                using (var b = new SolidBrush(Color.FromArgb(150, t.Izvor == "R" ? Theme.Primarna : Theme.TekstSporedni)))
                using (var f = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    var oznaka = new Rectangle(r.Right - izvor - Theme.Dp(1), r.Y + Theme.Dp(3), izvor, r.Height - Theme.Dp(6));
                    g.FillRectangle(b, oznaka);
                    g.DrawString(t.Izvor, Font, Brushes.White, oznaka, f);
                }
            }
            // Uska traka ostaje bez natpisa (širina 0 bi u GDI+ značila natpis bez granice); natpis je u opisu na prelazu mišem.
            float sirinaNatpisa = r.Width - Theme.Dp(6) - izvor;
            if (sirinaNatpisa < Theme.Dp(12)) return;
            using (var b = new SolidBrush(tekst))
            using (var f = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                g.DrawString(t.Tekst, Font, b, new RectangleF(r.X + Theme.Dp(4), r.Y, sirinaNatpisa, r.Height), f);
        }

        // Pozadinski period ima najmanju prednost: traka iznad njega se hvata prva.
        private GanttTraka TrakaNa(Point p)
        {
            return trake.LastOrDefault(t => t.Okvir.Contains(p) && t.Vrsta != VrstaTrake.Period) ?? trake.LastOrDefault(t => t.Okvir.Contains(p));
        }

        // Prazan rezultat kad je tačka na naslovu ili ispod poslednjeg reda; drugi izlaz razlikuje red „Bez lokomotive“.
        private bool RedNa(Point p, out int? kljuc)
        {
            kljuc = null;
            int y = VisinaZaglavlja + AutoScrollPosition.Y;
            foreach (GanttRed r in redovi)
            {
                int h = VisinaReda(r);
                if (p.Y >= y && p.Y < y + h) { kljuc = r.Kljuc; return true; }
                y += h;
            }
            return false;
        }

        // Red u koji se može upisati (uređivanje): ima ključ i nije zbirni (pokrivenost, „Nepopunjena radna mesta“).
        private int? RedZaUpis(Point p)
        {
            if (p.Y < VisinaZaglavlja || p.X < SirinaNaslova) return null;
            int y = VisinaZaglavlja + AutoScrollPosition.Y;
            foreach (GanttRed r in redovi)
            {
                int h = VisinaReda(r);
                if (p.Y >= y && p.Y < y + h) return r.Zbirni ? null : r.Kljuc;
                y += h;
            }
            return null;
        }

        // Vreme na x (obrnuto od X).
        private DateTime Vreme(int x)
        {
            int sirina = Math.Max(1, ClientSize.Width - SirinaNaslova);
            double deo = Math.Max(0, Math.Min(1, (x - SirinaNaslova) / (double)sirina));
            return od.AddMinutes(deo * (doVreme - od).TotalMinutes);
        }

        // Korak lepljenja: 15 min po satima, 1 h po danima; Alt bez lepljenja; Shift ceo dan (periodi stanice).
        private TimeSpan Korak
        {
            get
            {
                if ((ModifierKeys & Keys.Shift) != 0) return TimeSpan.FromDays(1);
                if ((ModifierKeys & Keys.Alt) != 0) return TimeSpan.FromMinutes(1);
                return poSatima ? TimeSpan.FromMinutes(15) : TimeSpan.FromHours(1);
            }
        }

        private static DateTime Zalepi(DateTime t, TimeSpan korak)
        {
            long k = korak.Ticks;
            long dan = t.Date.Ticks;
            return new DateTime(dan + (long)Math.Round((t.Ticks - dan) / (double)k) * k);
        }

        private void UrediPritisak(MouseEventArgs e)
        {
            Focus();
            pritisak = e.Location;
            prevlacenje = false;
            hvat = Hvat.Nema;
            if (e.Button != MouseButtons.Left || e.Y < VisinaZaglavlja || e.X < SirinaNaslova) return;
            GanttTraka t = TrakaNa(e.Location);
            bool ctrl = (ModifierKeys & Keys.Control) != 0;
            if (t != null && t.Pomerljiva)
            {
                if (!ctrl && !izabrane.Contains(t)) { izabrane.Clear(); izabrane.Add(t); Invalidate(); }
                vucena = t;
                hvatOd = t.Od;
                hvatDo = t.Do;
                hvatRed = t.RedKljuc;
                bool leva = t.Razvlacljiva && Math.Abs(e.X - t.Okvir.Left) <= Ivica;
                bool desna = t.Razvlacljiva && Math.Abs(e.X - t.Okvir.Right) <= Ivica;
                hvat = leva ? Hvat.LevaIvica : desna ? Hvat.DesnaIvica : Hvat.Pomeranje;
                return;
            }
            vucena = null;
            if (t != null) return;   // traka koja se ne pomera (odsustvo, zadatak): klik se obrađuje pri puštanju
            int? red = RedZaUpis(e.Location);
            if (!ctrl && izabrane.Count > 0) { izabrane.Clear(); Invalidate(); }
            // Bez slušaoca NovaTraka (gantogram taskova JOBS-a) prazan red se ne razvlači u novu traku.
            if (!red.HasValue || NovaTraka == null) return;
            hvat = Hvat.Nova;
            hvatRed = red;
            hvatOd = hvatDo = Zalepi(Vreme(e.X), Korak);
        }

        private void UrediVucenje(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.None)
            {
                GanttTraka t = TrakaNa(e.Location);
                bool ivica = t != null && t.Pomerljiva && t.Razvlacljiva && (Math.Abs(e.X - t.Okvir.Left) <= Ivica || Math.Abs(e.X - t.Okvir.Right) <= Ivica);
                Cursor = ivica ? Cursors.SizeWE : t != null && t.Pomerljiva ? Cursors.SizeAll
                    : KlikZaglavlja != null && e.Y < VisinaZaglavlja && e.X < SirinaNaslova ? Cursors.Hand : Cursors.Default;
                if (t != podMisem) { podMisem = t; opis.SetToolTip(this, t == null ? null : t.Opis ?? t.Tekst); }
                return;
            }
            if (hvat == Hvat.Nema || e.Button != MouseButtons.Left) return;
            if (!prevlacenje && Math.Abs(e.X - pritisak.X) + Math.Abs(e.Y - pritisak.Y) < Theme.Dp(6)) return;
            prevlacenje = true;
            TimeSpan korak = Korak;
            TimeSpan pomak = Vreme(e.X) - Vreme(pritisak.X);
            senkaRed = hvatRed;
            switch (hvat)
            {
                case Hvat.Pomeranje:
                    senkaOd = Zalepi(hvatOd + pomak, korak);
                    senkaDo = senkaOd + (hvatDo - hvatOd);
                    senkaRed = RedZaUpis(e.Location) ?? hvatRed;
                    break;
                case Hvat.LevaIvica:
                    senkaDo = hvatDo;
                    senkaOd = Zalepi(hvatOd + pomak, korak);
                    if (senkaOd > senkaDo - korak) senkaOd = senkaDo - korak;
                    break;
                case Hvat.DesnaIvica:
                    senkaOd = hvatOd;
                    senkaDo = Zalepi(hvatDo + pomak, korak);
                    if (senkaDo < senkaOd + korak) senkaDo = senkaOd + korak;
                    break;
                case Hvat.Nova:
                    DateTime sada = Zalepi(Vreme(e.X), korak);
                    senkaOd = sada < hvatOd ? sada : hvatOd;
                    senkaDo = sada < hvatOd ? hvatOd : sada;
                    break;
            }
            string tekst = senkaOd.ToString("dd.MM. HH:mm") + " – " + senkaDo.ToString("dd.MM. HH:mm") + " (" + Sati(senkaDo - senkaOd) + " h)";
            if (senkaRed.HasValue && senkaRed != hvatRed && NazivReda != null) tekst += "\n→ " + NazivReda(senkaRed.Value);
            if (hvat == Hvat.Pomeranje && (ModifierKeys & Keys.Control) != 0) tekst += "\nCtrl: kopija";
            string provera = ProveraVucenja?.Invoke(hvat == Hvat.Nova ? null : vucena, senkaRed, senkaOd, senkaDo);
            if (!string.IsNullOrEmpty(provera)) tekst += "\n" + provera;
            opisVucenja.Show(tekst, this, e.X + Theme.Dp(16), e.Y + Theme.Dp(16));
            Invalidate();
        }

        private static string Sati(TimeSpan t)
        {
            return t.TotalHours.ToString(t.TotalHours % 1 == 0 ? "0" : "0.##");
        }

        private void UrediPustanje(MouseEventArgs e)
        {
            Hvat h = hvat;
            GanttTraka t = vucena;
            bool bilo = prevlacenje;
            hvat = Hvat.Nema;
            vucena = null;
            prevlacenje = false;
            opisVucenja.Hide(this);
            Invalidate();
            if (e.Button == MouseButtons.Right)
            {
                GanttTraka desna = TrakaNa(e.Location);
                if (desna != null)
                {
                    if (!izabrane.Contains(desna)) { izabrane.Clear(); if (desna.Pomerljiva) izabrane.Add(desna); Invalidate(); }
                    DesniKlikTraka?.Invoke(desna, e.Location);
                    return;
                }
                int? red = RedZaUpis(e.Location);
                if (red.HasValue) DesniKlikPrazno?.Invoke(red.Value, Vreme(e.X), PointToScreen(e.Location));
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            bool ctrl = (ModifierKeys & Keys.Control) != 0;
            if (!bilo)
            {
                GanttTraka klik = TrakaNa(e.Location);
                if (klik != null && klik.Pomerljiva && ctrl)
                {
                    if (!izabrane.Remove(klik)) izabrane.Add(klik);
                    Invalidate();
                }
                else if (klik != null && !klik.Pomerljiva) KlikTraka?.Invoke(klik);
                return;
            }
            switch (h)
            {
                case Hvat.Pomeranje:
                    if (t == null || (senkaOd == t.Od && senkaRed == t.RedKljuc)) return;
                    IzmenjenaTraka?.Invoke(t, senkaRed != t.RedKljuc ? senkaRed : null, senkaOd, senkaDo, ctrl);
                    break;
                case Hvat.LevaIvica:
                case Hvat.DesnaIvica:
                    if (t == null || (senkaOd == t.Od && senkaDo == t.Do)) return;
                    IzmenjenaTraka?.Invoke(t, null, senkaOd, senkaDo, false);
                    break;
                case Hvat.Nova:
                    if (hvatRed.HasValue && senkaDo > senkaOd) NovaTraka?.Invoke(hvatRed.Value, senkaOd, senkaDo);
                    break;
            }
        }

        // Strelice levo-desno pomeraju izabrane trake za korak lepljenja; Delete ih ukida.
        protected override bool IsInputKey(Keys keyData)
        {
            if (UrediSmene && (keyData == Keys.Left || keyData == Keys.Right)) return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (!UrediSmene || izabrane.Count == 0) return;
            if (e.KeyCode == Keys.Delete)
            {
                e.Handled = true;
                ObrisaneTrake?.Invoke(izabrane.ToList());
            }
            else if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right)
            {
                e.Handled = true;
                TimeSpan korak = (e.Modifiers & Keys.Shift) != 0 ? TimeSpan.FromDays(1) : poSatima ? TimeSpan.FromMinutes(15) : TimeSpan.FromHours(1);
                if (e.KeyCode == Keys.Left) korak = -korak;
                foreach (GanttTraka t in izabrane.Where(x => x.Pomerljiva).ToList())
                    IzmenjenaTraka?.Invoke(t, null, t.Od + korak, t.Do + korak, false);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (UrediSmene) { UrediPritisak(e); return; }
            Focus();
            GanttTraka t = TrakaNa(e.Location);
            vucena = t != null && t.PosaoID.HasValue && t.Vrsta != VrstaTrake.Nacrt ? t : null;
            pritisak = e.Location;
            prevlacenje = false;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (UrediSmene) { UrediVucenje(e); return; }
            if (e.Button == MouseButtons.None)
            {
                if (KlikZaglavlja != null)
                    Cursor = e.Y < VisinaZaglavlja && e.X < SirinaNaslova ? Cursors.Hand : Cursors.Default;
                GanttTraka t = TrakaNa(e.Location);
                if (t != podMisem) { podMisem = t; opis.SetToolTip(this, t == null ? null : t.Opis ?? t.Tekst); }
            }
            if (vucena == null || e.Button != MouseButtons.Left) return;
            if (!prevlacenje && Math.Abs(e.X - pritisak.X) + Math.Abs(e.Y - pritisak.Y) < Theme.Dp(6)) return;
            prevlacenje = true;
            poslednja = e.Location;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (UrediSmene) { UrediPustanje(e); return; }
            if (e.Button == MouseButtons.Right)
            {
                GanttTraka desna = TrakaNa(e.Location);
                if (desna != null && desna.PosaoID.HasValue) DesniKlikTraka?.Invoke(desna, e.Location);
                return;
            }
            GanttTraka t = vucena;
            bool bilo = prevlacenje;
            vucena = null;
            prevlacenje = false;
            if (!bilo || t == null) return;
            Invalidate();
            int? kljuc;
            if (RedNa(e.Location, out kljuc) && kljuc.HasValue && kljuc != t.RedKljuc)
                PrevucenaTraka?.Invoke(t, kljuc.Value);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            GanttTraka t = TrakaNa(e.Location);
            if (t != null && (t.PosaoID.HasValue || t.ZapisID.HasValue)) DvoklikTraka?.Invoke(t);
            // Dvoklik na prazan deo reda: nova dnevna 07–19 tog dana.
            if (UrediSmene && t == null && e.Button == MouseButtons.Left)
            {
                int? red = RedZaUpis(e.Location);
                DateTime dan = Vreme(e.X).Date;
                if (red.HasValue) NovaTraka?.Invoke(red.Value, dan.AddHours(7), dan.AddHours(19));
            }
        }
    }
}
