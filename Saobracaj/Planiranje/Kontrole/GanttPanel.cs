using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Kontrole
{
    internal enum VrstaTrake { Posao, DvostrukaVuca, Zauzetost, BezLokomotive, Nacrt, Dostupnost }

    internal sealed class GanttRed
    {
        internal int? Kljuc;
        internal string Naslov;
        internal string Podnaslov;
        // Vrednosti dodatnih kolona levo od gantograma (GanttPanel.Kolone), istim redom.
        internal string[] Vrednosti;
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
        // Boja šrafure trake Zauzetost (npr. bolovanje, godišnji odmor); prazno = siva.
        internal Color? Boja;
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
        private int VisinaZaglavlja => Theme.Dp(30);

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
            if (disposing) opis.Dispose();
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
            RasporediTrake();
            PodesiVisinu();
            Invalidate();
        }

        private void RasporediTrake()
        {
            foreach (GanttRed red in redovi)
            {
                var krajevi = new List<DateTime>();
                foreach (GanttTraka t in trake.Where(x => x.RedKljuc == red.Kljuc).OrderBy(x => x.Od))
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
            int h = r.Traka * (VisinaTrake + RazmakTrake) + Theme.Dp(6);
            // Podnaslov je ispod naslova, pa red mora biti dovoljno visok za oba.
            return string.IsNullOrEmpty(r.Podnaslov) ? h : Math.Max(h, Theme.Dp(40));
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

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int sirina = Math.Max(1, ClientSize.Width - SirinaNaslova);
            int pomak = AutoScrollPosition.Y;
            int y = VisinaZaglavlja + pomak;

            using (var linija = new Pen(Theme.Linija))
            using (var sporedni = new SolidBrush(Theme.TekstSporedni))
            using (var tekst = new SolidBrush(Theme.Tekst))
            {
                Font naslov = Theme.Tekstualni(9f, true);
                foreach (GanttRed r in redovi)
                {
                    int h = VisinaReda(r);
                    g.DrawLine(linija, 0, y + h, ClientSize.Width, y + h);
                    g.DrawString(r.Naslov, naslov, tekst, new RectangleF(Theme.Dp(8), y + Theme.Dp(4), SirinaImena - Theme.Dp(12), h - Theme.Dp(4)));
                    if (!string.IsNullOrEmpty(r.Podnaslov))
                        g.DrawString(r.Podnaslov, Font, sporedni, new RectangleF(Theme.Dp(8), y + Theme.Dp(22), SirinaImena - Theme.Dp(12), Theme.Dp(16)));
                    int x = SirinaImena;
                    for (int i = 0; i < Kolone.Count; i++)
                    {
                        if (!Kolone[i].Vidljiva) continue;
                        string v = r.Vrednosti != null && i < r.Vrednosti.Length ? r.Vrednosti[i] : null;
                        if (!string.IsNullOrEmpty(v))
                            g.DrawString(v, Font, tekst, new RectangleF(x + Theme.Dp(6), y + Theme.Dp(6), Kolone[i].Sirina - Theme.Dp(10), h - Theme.Dp(6)));
                        x += Kolone[i].Sirina;
                    }
                    foreach (GanttTraka t in trake.Where(tr => tr.RedKljuc == r.Kljuc))
                        NacrtajTraku(g, t, y, sirina);
                    y += h;
                }
                NacrtajMrezu(g, linija, sporedni, naslov, sirina, pomak);
            }

            if (prevlacenje && vucena != null)
                using (var okvir = new Pen(Theme.Primarna, 2) { DashStyle = DashStyle.Dash })
                    g.DrawRectangle(okvir, poslednja.X - vucena.Okvir.Width / 2, poslednja.Y - VisinaTrake / 2, vucena.Okvir.Width, VisinaTrake);
        }

        private void NacrtajMrezu(Graphics g, Pen linija, Brush sporedni, Font naslov, int sirina, int pomak)
        {
            using (var pozadina = new SolidBrush(Theme.ZaglavljeTabele))
                g.FillRectangle(pozadina, 0, 0, ClientSize.Width, VisinaZaglavlja);
            g.DrawLine(linija, 0, VisinaZaglavlja, ClientSize.Width, VisinaZaglavlja);
            g.DrawLine(linija, SirinaNaslova, 0, SirinaNaslova, ClientSize.Height);
            if (!string.IsNullOrEmpty(NaslovImena)) NacrtajZaglavljeKolone(g, -1, NaslovImena, 0, SirinaImena, naslov, sporedni);
            int xk = SirinaImena;
            for (int i = 0; i < Kolone.Count; i++)
            {
                if (!Kolone[i].Vidljiva) continue;
                g.DrawLine(linija, xk, 0, xk, ClientSize.Height);
                NacrtajZaglavljeKolone(g, i, Kolone[i].Naslov, xk, Kolone[i].Sirina, naslov, sporedni);
                xk += Kolone[i].Sirina;
            }
            TimeSpan korak = poSatima ? TimeSpan.FromHours(3) : TimeSpan.FromDays(1);
            for (DateTime t = od; t < doVreme; t += korak)
            {
                float x = X(t, sirina);
                g.DrawLine(linija, x, poSatima && t.Hour != 0 ? VisinaZaglavlja - Theme.Dp(6) : 0, x, ClientSize.Height);
                string s = poSatima ? t.ToString(t.Hour == 0 ? "dd.MM." : "HH:mm") : Skraceno(t) + " " + t.ToString("dd.MM.");
                g.DrawString(s, naslov, sporedni, x + Theme.Dp(3), Theme.Dp(7));
            }
        }

        // Zaglavlje kolone levo: naslov, strelica sortiranja i oznaka filtera (▼ je istaknut kad je kolona filtrirana).
        private void NacrtajZaglavljeKolone(Graphics g, int kolona, string tekst, int x, int sirina, Font naslov, Brush sporedni)
        {
            if (KlikZaglavlja == null)
            {
                g.DrawString(tekst, naslov, sporedni, x + Theme.Dp(6), Theme.Dp(7));
                return;
            }
            bool filtrirana = Filtrirana != null && Filtrirana(kolona);
            string sort = SortKolona == kolona ? (SortOpadajuce ? " ↓" : " ↑") : "";
            using (var istaknut = new SolidBrush(Theme.Primarna))
            using (var f = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                int strelica = Theme.Dp(16);
                g.DrawString(tekst + sort, naslov, filtrirana || sort.Length > 0 ? istaknut : sporedni,
                    new RectangleF(x + Theme.Dp(6), Theme.Dp(7), Math.Max(0, sirina - strelica - Theme.Dp(8)), Theme.Dp(18)), f);
                g.DrawString(filtrirana ? "▼" : "▾", naslov, filtrirana ? istaknut : sporedni, x + sirina - strelica, Theme.Dp(7));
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

        private void NacrtajTraku(Graphics g, GanttTraka t, int yReda, int sirina)
        {
            float x1 = X(t.Od, sirina), x2 = X(t.Do, sirina);
            int y = yReda + Theme.Dp(5) + t.Traka * (VisinaTrake + RazmakTrake);
            var r = new Rectangle((int)x1, y, Math.Max(Theme.Dp(4), (int)(x2 - x1)), VisinaTrake);
            t.Okvir = r;
            Color tekst = Color.White;
            switch (t.Vrsta)
            {
                case VrstaTrake.Zauzetost:
                    using (var srafura = new HatchBrush(HatchStyle.WideUpwardDiagonal, t.Boja ?? Servis,Theme.Pozadina2))
                        g.FillRectangle(srafura, r);
                    tekst = Theme.Tekst;
                    break;
                case VrstaTrake.BezLokomotive:
                case VrstaTrake.Nacrt:
                    using (var b = new SolidBrush(Theme.ObaveznoPodloga)) g.FillRectangle(b, r);
                    using (var okvir = new Pen(Theme.Akcent, 1.5f) { DashStyle = DashStyle.Dash }) g.DrawRectangle(okvir, r);
                    tekst = Theme.Primarna;
                    break;
                case VrstaTrake.Dostupnost:
                    using (var b = new SolidBrush(Dostupna)) g.FillRectangle(b, r);
                    tekst = Theme.Tekst;
                    break;
                case VrstaTrake.DvostrukaVuca:
                    using (var b = new SolidBrush(Theme.Tamna)) g.FillRectangle(b, r);
                    break;
                default:
                    using (var b = new SolidBrush(Theme.Akcent)) g.FillRectangle(b, r);
                    break;
            }
            if (t.Konflikt)
                using (var okvir = new Pen(Zuta, 3)) g.DrawRectangle(okvir, r);
            using (var b = new SolidBrush(tekst))
            using (var f = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                g.DrawString(t.Tekst, Font, b, new RectangleF(r.X + Theme.Dp(4), r.Y, Math.Max(0, r.Width - Theme.Dp(6)), r.Height), f);
        }

        private GanttTraka TrakaNa(Point p)
        {
            return trake.LastOrDefault(t => t.Okvir.Contains(p));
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

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            GanttTraka t = TrakaNa(e.Location);
            vucena = t != null && t.PosaoID.HasValue && t.Vrsta != VrstaTrake.Nacrt ? t : null;
            pritisak = e.Location;
            prevlacenje = false;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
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
        }
    }
}
