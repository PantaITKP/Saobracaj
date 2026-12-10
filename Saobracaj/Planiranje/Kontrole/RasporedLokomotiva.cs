using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Kontrole
{
    // Raspored lokomotiva, crtan kao gantogram Pepela (PepeoGanttChart): red po lokomotivi sa nazivom levo (ne pomera se vodoravno),
    // dani kao kolone sa satima 00/06/12/18, vikend obojen, naizmenični redovi, izabran red istaknut, legenda ispod redova.
    // Trake lokomotive koje se preklapaju idu jedna ispod druge u istom redu. Ulaz je isti kao za GanttPanel. Samo prikaz.
    internal sealed class RasporedLokomotiva : UserControl
    {
        private static readonly Color Planirano = Color.FromArgb(65, 126, 180);
        private static readonly Color Potisak = Color.FromArgb(38, 62, 92);
        // Rezi vožnja (REZI task, pravilo 8.17): lokomotiva bez tereta ide do polazne stanice taska.
        internal static readonly Color ReziVoznja = ColorTranslator.FromHtml("#D9822B");
        private static readonly Color Servis = ColorTranslator.FromHtml("#8A8078");
        private static readonly Color Dostupna = ColorTranslator.FromHtml("#DCEFE2");
        private static readonly Color NacrtPodloga = Color.FromArgb(232, 241, 251);
        private static readonly Color Zuta = ColorTranslator.FromHtml("#E0A800");
        private static readonly Color Vikend = Color.FromArgb(249, 239, 239);
        private static readonly Color Izabran = Color.FromArgb(232, 241, 251);
        private static readonly Color Naizmenicno = Color.FromArgb(250, 250, 251);
        private static readonly Color Zaglavlje = Color.FromArgb(246, 247, 249);
        private static readonly Color LinijaDana = Color.FromArgb(197, 202, 209);
        private static readonly Color LinijaSata = Color.FromArgb(235, 237, 240);
        private static readonly Color LinijaReda = Color.FromArgb(225, 228, 232);
        private static readonly Color Sada = Color.FromArgb(194, 42, 48);
        private static readonly string[] Dani = { "ned", "pon", "uto", "sre", "čet", "pet", "sub" };

        private sealed class RedPrikaza
        {
            internal GanttRed Izvor;
            internal readonly List<GanttTraka> Trake = new List<GanttTraka>();
            internal readonly List<int> Staza = new List<int>();
            internal int BrojStaza;
            internal int Y;
            internal int Visina;
            internal int Preklapanja;
        }

        private sealed class Pogodak
        {
            internal Rectangle Okvir;
            internal GanttTraka Traka;
            internal RedPrikaza Red;
        }

        private readonly List<RedPrikaza> redovi = new List<RedPrikaza>();
        private readonly List<Pogodak> pogoci = new List<Pogodak>();
        private readonly ToolTip savet = new ToolTip { InitialDelay = 300, AutoPopDelay = 15000 };
        private DateTime od = DateTime.Today, doVreme = DateTime.Today.AddDays(7);
        private bool satno;
        private int sirinaDana;
        private RedPrikaza izabran;
        private object podMisem;

        private readonly int levo = Theme.Dp(240);
        private readonly int visinaZaglavlja = Theme.Dp(52);
        // Traka ima natpis u dva reda (task, JOBS, RB i stanice; bruto, kola, NHM i RID).
        private readonly int visinaReda = Theme.Dp(48);
        private readonly int visinaTrake = Theme.Dp(32);
        private readonly int razmakStaza = Theme.Dp(4);
        private readonly int visinaDna = Theme.Dp(36);

        internal event Action<GanttTraka> DvoklikTraka;

        internal RasporedLokomotiva()
        {
            AutoScaleMode = AutoScaleMode.None;
            AutoScroll = true;
            BackColor = Color.White;
            Font = Theme.Tekstualni(8.5f);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            UpdateStyles();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) savet.Dispose();
            base.Dispose(disposing);
        }

        private double PoSatu => sirinaDana / 24.0;
        private int SirinaOse => (int)Math.Round((doVreme - od).TotalDays * sirinaDana);
        private int VisinaRedova => redovi.Count == 0 ? 0 : redovi[redovi.Count - 1].Y + redovi[redovi.Count - 1].Visina;

        internal void Prikazi(DateTime pocetak, DateTime kraj, bool poSatima, IEnumerable<GanttRed> ulazRedovi, IEnumerable<GanttTraka> ulazTrake)
        {
            // Posle osvežavanja ili promene razmere prikaz ostaje na istom vremenu, ako je ono u novom periodu.
            DateTime? levoVreme = sirinaDana > 0 && redovi.Count > 0 ? od.AddHours(-AutoScrollPosition.X / PoSatu) : (DateTime?)null;
            int gore = -AutoScrollPosition.Y;
            int? izabranKljuc = izabran?.Izvor.Kljuc;

            od = pocetak;
            doVreme = kraj > pocetak ? kraj : pocetak.AddDays(1);
            satno = poSatima;
            List<GanttTraka> uPeriodu = ulazTrake.Where(t => t.Do > od && t.Od < doVreme).ToList();
            redovi.Clear();
            izabran = null;
            int y = 0;
            foreach (GanttRed r in ulazRedovi)
            {
                var red = new RedPrikaza { Izvor = r };
                red.Trake.AddRange(uPeriodu.Where(t => t.RedKljuc == r.Kljuc).OrderBy(t => t.Od).ThenBy(t => t.Do));
                // Traka ide u prvu stazu u kojoj se ne preklapa sa prethodnom.
                var krajStaze = new List<DateTime>();
                foreach (GanttTraka t in red.Trake)
                {
                    int s = krajStaze.FindIndex(k => k <= t.Od);
                    if (s < 0) { s = krajStaze.Count; krajStaze.Add(t.Do); }
                    else krajStaze[s] = t.Do;
                    red.Staza.Add(s);
                }
                red.BrojStaza = Math.Max(1, krajStaze.Count);
                red.Preklapanja = red.Trake.Count(t => t.Konflikt);
                red.Visina = Math.Max(visinaReda, red.BrojStaza * (visinaTrake + razmakStaza) + Theme.Dp(12));
                red.Y = y;
                y += red.Visina;
                redovi.Add(red);
                if (izabranKljuc.HasValue && r.Kljuc == izabranKljuc) izabran = red;
            }
            PodesiVelicinu();
            int x = levoVreme.HasValue && levoVreme.Value > od && levoVreme.Value < doVreme ? (int)Math.Round((levoVreme.Value - od).TotalHours * PoSatu) : 0;
            AutoScrollPosition = new Point(x, gore);
            podMisem = null;
            savet.Hide(this);
            Invalidate();
        }

        // Period staje u širinu kad može; inače dan je najmanje 110 px (po danima) ili 24 × 16 px (po satima) i pomera se klizačem.
        private void PodesiVelicinu()
        {
            double dana = Math.Max(1, (doVreme - od).TotalDays);
            int raspolozivo = ClientSize.Width - levo - SystemInformation.VerticalScrollBarWidth - Theme.Dp(4);
            int najmanje = satno ? 24 * Theme.Dp(16) : Theme.Dp(110);
            sirinaDana = Math.Max(najmanje, (int)(raspolozivo / dana));
            AutoScrollMinSize = new Size(levo + SirinaOse + Theme.Dp(4), visinaZaglavlja + VisinaRedova + visinaDna);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (sirinaDana == 0) return;
            DateTime levoVreme = od.AddHours(-AutoScrollPosition.X / PoSatu);
            int gore = -AutoScrollPosition.Y;
            PodesiVelicinu();
            AutoScrollPosition = new Point((int)Math.Round((levoVreme - od).TotalHours * PoSatu), gore);
            Invalidate();
        }

        // Kod sopstvenog crtanja WinForms ne osveži ceo prikaz pri pomeranju, pa se crta sve (natpisi ostaju na mestu).
        protected override void OnScroll(ScrollEventArgs se)
        {
            base.OnScroll(se);
            Invalidate();
            Update();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            // Shift + točkić pomera vremensku osu.
            if ((ModifierKeys & Keys.Shift) == Keys.Shift && HorizontalScroll.Visible)
            {
                int x = Math.Max(0, -AutoScrollPosition.X - Math.Sign(e.Delta) * sirinaDana / 2);
                AutoScrollPosition = new Point(x, -AutoScrollPosition.Y);
            }
            else base.OnMouseWheel(e);
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
        }

        private int X(DateTime t, int sx)
        {
            return levo + (int)Math.Round((t - od).TotalHours * PoSatu) + sx;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            pogoci.Clear();
            if (redovi.Count == 0)
            {
                TextRenderer.DrawText(g, "Nema lokomotiva za prikaz.", Font, new Rectangle(Theme.Dp(16), Theme.Dp(16), Theme.Dp(400), Theme.Dp(30)), Color.DimGray, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                return;
            }
            int sx = AutoScrollPosition.X, sy = AutoScrollPosition.Y;
            Pozadina(g, sx, sy);
            Redovi(g, sx, sy);
            Nazivi(g, sy);
            OsaVremena(g, sx);
            Legenda(g, sy);
        }

        private void Pozadina(Graphics g, int sx, int sy)
        {
            int vrh = visinaZaglavlja + sy, visina = VisinaRedova;
            GraphicsState st = g.Save();
            g.SetClip(new Rectangle(levo, visinaZaglavlja, Math.Max(0, ClientSize.Width - levo), Math.Max(0, ClientSize.Height - visinaZaglavlja)), CombineMode.Intersect);
            using (var vikend = new SolidBrush(Color.FromArgb(120, Vikend)))
            using (var naizmenicno = new SolidBrush(Naizmenicno))
            using (var izabranRed = new SolidBrush(Izabran))
            using (var dan = new Pen(LinijaDana))
            using (var sat = new Pen(LinijaSata))
            using (var red = new Pen(LinijaReda))
            {
                for (int i = 0; i < redovi.Count; i++)
                {
                    RedPrikaza r = redovi[i];
                    var pravougaonik = new Rectangle(levo, vrh + r.Y, SirinaOse + sx + Theme.Dp(4), r.Visina);
                    if (r == izabran) g.FillRectangle(izabranRed, pravougaonik);
                    else if (i % 2 == 1) g.FillRectangle(naizmenicno, pravougaonik);
                }
                int korak = KorakSati();
                for (DateTime d = od.Date; d < doVreme; d = d.AddDays(1))
                {
                    int x = X(d, sx), x2 = X(d.AddDays(1), sx);
                    if (x2 < levo || x > ClientSize.Width) continue;
                    if (d.DayOfWeek == DayOfWeek.Saturday || d.DayOfWeek == DayOfWeek.Sunday)
                        g.FillRectangle(vikend, x, vrh, x2 - x, visina);
                    for (int h = korak; h < 24; h += korak)
                    {
                        int hx = X(d.AddHours(h), sx);
                        g.DrawLine(sat, hx, vrh, hx, vrh + visina);
                    }
                    g.DrawLine(dan, x, vrh, x, vrh + visina);
                }
                g.DrawLine(dan, X(doVreme, sx), vrh, X(doVreme, sx), vrh + visina);
                foreach (RedPrikaza r in redovi)
                    g.DrawLine(red, levo, vrh + r.Y + r.Visina - 1, X(doVreme, sx), vrh + r.Y + r.Visina - 1);
            }
            g.Restore(st);
        }

        // Razmak linija i oznaka sati (iste), da se oznake ne preklapaju: po danima 6 h kao u Pepelu, po satima gušće.
        private int KorakSati()
        {
            double poSatu = PoSatu;
            int najmanje = Theme.Dp(36);
            foreach (int k in new[] { 1, 2, 3, 6, 12 })
                if (k * poSatu >= najmanje) return k;
            return 24;
        }

        private void Redovi(Graphics g, int sx, int sy)
        {
            GraphicsState st = g.Save();
            g.SetClip(new Rectangle(levo, visinaZaglavlja, Math.Max(0, ClientSize.Width - levo), Math.Max(0, ClientSize.Height - visinaZaglavlja)), CombineMode.Intersect);
            int vrh = visinaZaglavlja + sy;
            foreach (RedPrikaza r in redovi)
            {
                int y = vrh + r.Y;
                if (y + r.Visina < visinaZaglavlja || y > ClientSize.Height) continue;
                int stazeVisina = r.BrojStaza * (visinaTrake + razmakStaza) - razmakStaza;
                int prva = y + (r.Visina - stazeVisina) / 2;
                for (int i = 0; i < r.Trake.Count; i++)
                {
                    GanttTraka t = r.Trake[i];
                    int x1 = X(t.Od < od ? od : t.Od, sx), x2 = X(t.Do > doVreme ? doVreme : t.Do, sx);
                    var okvir = new Rectangle(x1, prva + r.Staza[i] * (visinaTrake + razmakStaza), Math.Max(Theme.Dp(3), x2 - x1), visinaTrake);
                    Traka(g, t, okvir, r == izabran);
                    pogoci.Add(new Pogodak { Okvir = okvir, Traka = t, Red = r });
                }
            }
            // Sadašnje vreme.
            if (DateTime.Now > od && DateTime.Now < doVreme)
            {
                int x = X(DateTime.Now, sx);
                using (var p = new Pen(Color.FromArgb(170, Sada), 1.5f) { DashStyle = DashStyle.Dash })
                    g.DrawLine(p, x, vrh, x, vrh + VisinaRedova);
            }
            g.Restore(st);
        }

        private void Traka(Graphics g, GanttTraka t, Rectangle r, bool izabranRed)
        {
            Color tekst = Color.White;
            switch (t.Vrsta)
            {
                case VrstaTrake.DvostrukaVuca:
                    using (var b = new SolidBrush(Potisak)) g.FillRectangle(b, r);
                    break;
                case VrstaTrake.Zauzetost:
                    using (var b = new HatchBrush(HatchStyle.WideUpwardDiagonal, t.Boja ?? Servis, Color.FromArgb(242, 240, 237))) g.FillRectangle(b, r);
                    using (var p = new Pen(Color.FromArgb(160, t.Boja ?? Servis))) g.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1);
                    tekst = Theme.Tekst;
                    break;
                case VrstaTrake.Nacrt:
                case VrstaTrake.BezLokomotive:
                    using (var b = new SolidBrush(NacrtPodloga)) g.FillRectangle(b, r);
                    using (var p = new Pen(t.Boja ?? Planirano, 1.5f) { DashStyle = DashStyle.Dash }) g.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1);
                    tekst = Potisak;
                    break;
                case VrstaTrake.Dostupnost:
                    using (var b = new SolidBrush(Dostupna)) g.FillRectangle(b, r);
                    tekst = Theme.Tekst;
                    break;
                default:
                    using (var b = new SolidBrush(t.Boja ?? Planirano)) g.FillRectangle(b, r);
                    break;
            }
            if (t.Konflikt)
                using (var p = new Pen(Zuta, 2f)) g.DrawRectangle(p, r.X - 1, r.Y - 1, r.Width + 1, r.Height + 1);
            else if (izabranRed)
                using (var p = new Pen(Color.FromArgb(35, 38, 42)) { DashStyle = DashStyle.Dot }) g.DrawRectangle(p, r.X - 2, r.Y - 2, r.Width + 3, r.Height + 3);

            // Natpis u traci, od leve ivice njenog vidljivog dela; uska traka ostaje bez natpisa (vidi se na prelazu mišem).
            int levoVidljivo = Math.Max(r.X, levo), sirina = Math.Min(r.Right, ClientSize.Width) - levoVidljivo;
            if (sirina < Theme.Dp(28) || string.IsNullOrEmpty(t.Tekst)) return;
            var natpis = new Rectangle(levoVidljivo + Theme.Dp(4), r.Y, sirina - Theme.Dp(8), r.Height);
            // Tekst sa „\n“ ide u dva reda (gornja i donja polovina trake).
            string[] redovi = t.Tekst.Split('\n');
            if (t.Vrsta == VrstaTrake.Zauzetost)
            {
                int w = redovi.Max(x => TextRenderer.MeasureText(g, x, Font, natpis.Size, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width);
                using (var b = new SolidBrush(Color.FromArgb(225, 255, 255, 255)))
                    g.FillRectangle(b, natpis.X - 2, r.Y + 2, Math.Min(w, natpis.Width) + 4, r.Height - 4);
            }
            const TextFormatFlags oblik = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
            if (redovi.Length < 2)
            {
                TextRenderer.DrawText(g, t.Tekst, Font, natpis, tekst, oblik);
                return;
            }
            int pola = natpis.Height / 2;
            TextRenderer.DrawText(g, redovi[0], Font, new Rectangle(natpis.X, natpis.Y + Theme.Dp(1), natpis.Width, pola), tekst, oblik);
            TextRenderer.DrawText(g, redovi[1], Font, new Rectangle(natpis.X, natpis.Y + pola - Theme.Dp(1), natpis.Width, natpis.Height - pola), tekst, oblik);
        }

        // Nazivi lokomotiva levo ne pomeraju se vodoravno.
        private void Nazivi(Graphics g, int sy)
        {
            Font naslov = Theme.Tekstualni(9f, true), detalj = Theme.Tekstualni(7.5f);
            const TextFormatFlags jedan = TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            GraphicsState st = g.Save();
            g.SetClip(new Rectangle(0, visinaZaglavlja, levo, Math.Max(0, ClientSize.Height - visinaZaglavlja)), CombineMode.Intersect);
            using (var belo = new SolidBrush(Color.White))
            using (var naizmenicno = new SolidBrush(Naizmenicno))
            using (var izabranRed = new SolidBrush(Izabran))
            using (var zuta = new SolidBrush(Zuta))
            using (var linija = new Pen(LinijaReda))
            {
                for (int i = 0; i < redovi.Count; i++)
                {
                    RedPrikaza r = redovi[i];
                    int y = visinaZaglavlja + r.Y + sy;
                    if (y + r.Visina < visinaZaglavlja || y > ClientSize.Height) continue;
                    var p = new Rectangle(0, y, levo, r.Visina);
                    g.FillRectangle(r == izabran ? izabranRed : i % 2 == 1 ? naizmenicno : belo, p);
                    if (r.Preklapanja > 0) g.FillRectangle(zuta, 0, y, Theme.Dp(3), r.Visina - 1);
                    int sredina = y + (r.Visina - Theme.Dp(38)) / 2;
                    TextRenderer.DrawText(g, r.Izvor.Naslov ?? "", naslov, new Rectangle(Theme.Dp(10), sredina + Theme.Dp(3), levo - Theme.Dp(18), Theme.Dp(19)),
                        r.Trake.Count > 0 ? Color.FromArgb(35, 38, 42) : Color.Gray, jedan);
                    string opis = (string.IsNullOrEmpty(r.Izvor.Podnaslov) ? "" : r.Izvor.Podnaslov + "  |  ")
                        + (r.Trake.Count == 0 ? "slobodna u periodu" : "traka: " + r.Trake.Count + (r.Preklapanja > 0 ? " · preklapanja: " + r.Preklapanja : ""));
                    TextRenderer.DrawText(g, opis, detalj, new Rectangle(Theme.Dp(10), sredina + Theme.Dp(22), levo - Theme.Dp(18), Theme.Dp(16)),
                        r.Preklapanja > 0 ? Color.FromArgb(150, 105, 0) : Color.DimGray, jedan);
                    g.DrawLine(linija, 0, y + r.Visina - 1, levo, y + r.Visina - 1);
                }
                g.DrawLine(linija, levo - 1, visinaZaglavlja, levo - 1, ClientSize.Height);
            }
            g.Restore(st);
        }

        // Vremenska osa se pomera samo vodoravno; levo zaglavlje stoji.
        private void OsaVremena(Graphics g, int sx)
        {
            Font podebljan = Theme.Tekstualni(8.5f, true);
            GraphicsState st = g.Save();
            g.SetClip(new Rectangle(levo, 0, Math.Max(0, ClientSize.Width - levo), visinaZaglavlja), CombineMode.Intersect);
            using (var zaglavlje = new SolidBrush(Zaglavlje))
            using (var vikend = new SolidBrush(Vikend))
            using (var linija = new Pen(Color.FromArgb(218, 222, 228)))
            {
                g.FillRectangle(zaglavlje, levo, 0, ClientSize.Width - levo, visinaZaglavlja);
                int korak = KorakSati(), polovina = visinaZaglavlja / 2;
                for (DateTime d = od.Date; d < doVreme; d = d.AddDays(1))
                {
                    int x = X(d, sx), x2 = X(d.AddDays(1), sx);
                    if (x2 < levo || x > ClientSize.Width) continue;
                    var dan = new Rectangle(x, 0, x2 - x, visinaZaglavlja);
                    if (d.DayOfWeek == DayOfWeek.Saturday || d.DayOfWeek == DayOfWeek.Sunday) g.FillRectangle(vikend, dan);
                    g.DrawRectangle(linija, dan.X, dan.Y, dan.Width, dan.Height - 1);
                    // Naziv dana ostaje vidljiv dok se dan pomera ulevo.
                    int tx = Math.Max(x, levo), tw = x2 - tx;
                    if (tw > Theme.Dp(30))
                        TextRenderer.DrawText(g, Dani[(int)d.DayOfWeek] + " " + d.ToString("dd.MM."), podebljan, new Rectangle(tx + 2, Theme.Dp(4), tw - 4, polovina - Theme.Dp(4)),
                            Color.FromArgb(55, 58, 63), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                    // Ponoć je granica dana, pa bez oznake.
                    for (int h = korak; h < 24; h += korak)
                    {
                        int hx = X(d.AddHours(h), sx);
                        TextRenderer.DrawText(g, h.ToString("00") + (korak < 3 ? "" : ":00"), Font, new Rectangle(hx - Theme.Dp(23), polovina, Theme.Dp(46), polovina - Theme.Dp(2)),
                            Color.Gray, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                    }
                }
                if (DateTime.Now > od && DateTime.Now < doVreme)
                    using (var p = new Pen(Sada, 2f))
                    {
                        int x = X(DateTime.Now, sx);
                        g.DrawLine(p, x, visinaZaglavlja - Theme.Dp(8), x, visinaZaglavlja);
                    }
                g.DrawLine(linija, levo, visinaZaglavlja - 1, ClientSize.Width, visinaZaglavlja - 1);
            }
            g.Restore(st);

            using (var zaglavlje = new SolidBrush(Zaglavlje))
            using (var linija = new Pen(Color.FromArgb(218, 222, 228)))
            {
                var ugao = new Rectangle(0, 0, levo, visinaZaglavlja);
                g.FillRectangle(zaglavlje, ugao);
                g.DrawRectangle(linija, 0, 0, levo - 1, visinaZaglavlja - 1);
                TextRenderer.DrawText(g, "Lokomotiva", podebljan, new Rectangle(Theme.Dp(12), 0, levo - Theme.Dp(20), visinaZaglavlja),
                    Color.FromArgb(45, 48, 54), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }

        private void Legenda(Graphics g, int sy)
        {
            int y = visinaZaglavlja + VisinaRedova + Theme.Dp(10) + sy;
            if (y > ClientSize.Height) return;
            int x = Theme.Dp(12);
            x = Stavka(g, x, y, "Task (vučna)", r => { using (var b = new SolidBrush(Planirano)) g.FillRectangle(b, r); });
            x = Stavka(g, x, y, "Task (potisak)", r => { using (var b = new SolidBrush(Potisak)) g.FillRectangle(b, r); });
            x = Stavka(g, x, y, "Rezi vožnja", r => { using (var b = new SolidBrush(ReziVoznja)) g.FillRectangle(b, r); });
            x = Stavka(g, x, y, "Posao bez taska", r =>
            {
                using (var b = new SolidBrush(NacrtPodloga)) g.FillRectangle(b, r);
                using (var p = new Pen(Planirano) { DashStyle = DashStyle.Dash }) g.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1);
            });
            x = Stavka(g, x, y, "Servis / namenska", r => { using (var b = new HatchBrush(HatchStyle.WideUpwardDiagonal, Servis, Color.White)) g.FillRectangle(b, r); });
            x = Stavka(g, x, y, "Preklapanje", r =>
            {
                using (var b = new SolidBrush(Planirano)) g.FillRectangle(b, r);
                using (var p = new Pen(Zuta, 2f)) g.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1);
            });
            Stavka(g, x, y, "Sada", r => { using (var p = new Pen(Sada, 2f)) g.DrawLine(p, r.X + r.Width / 2, r.Y - 2, r.X + r.Width / 2, r.Bottom + 2); });
        }

        private int Stavka(Graphics g, int x, int y, string tekst, Action<Rectangle> znak)
        {
            znak(new Rectangle(x, y + Theme.Dp(4), Theme.Dp(18), Theme.Dp(10)));
            int w = TextRenderer.MeasureText(g, tekst, Font).Width;
            TextRenderer.DrawText(g, tekst, Font, new Rectangle(x + Theme.Dp(24), y, w + Theme.Dp(4), Theme.Dp(18)), Color.DimGray, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            return x + Theme.Dp(24) + w + Theme.Dp(18);
        }

        private RedPrikaza RedNa(int clientY)
        {
            if (clientY < visinaZaglavlja) return null;
            int y = clientY - visinaZaglavlja - AutoScrollPosition.Y;
            return redovi.FirstOrDefault(r => y >= r.Y && y < r.Y + r.Visina);
        }

        private Pogodak TrakaNa(Point p)
        {
            if (p.X < levo || p.Y < visinaZaglavlja) return null;
            for (int i = pogoci.Count - 1; i >= 0; i--)
            {
                Rectangle r = pogoci[i].Okvir;
                r.Inflate(Theme.Dp(2), Theme.Dp(2));
                if (r.Contains(p)) return pogoci[i];
            }
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Pogodak t = TrakaNa(e.Location);
            RedPrikaza r = t == null && e.X < levo ? RedNa(e.Y) : null;
            object novo = (object)t?.Traka ?? r;
            Cursor = t != null && t.Traka.ZapisID.HasValue ? Cursors.Hand : Cursors.Default;
            if (novo == podMisem) return;
            podMisem = novo;
            if (novo == null) { savet.Hide(this); return; }
            string tekst;
            if (t != null)
            {
                GanttTraka x = t.Traka;
                tekst = t.Red.Izvor.Naslov + " · " + (x.Opis ?? x.Tekst) + Environment.NewLine
                    + x.Od.ToString("dd.MM.yyyy HH:mm") + " – " + x.Do.ToString("dd.MM.yyyy HH:mm") + "  (" + Trajanje(x.Do - x.Od) + ")"
                    + (x.Konflikt ? Environment.NewLine + "Preklapa se sa drugom trakom." : "")
                    + (x.ZapisID.HasValue ? Environment.NewLine + "Dvoklik bira task na ekranu Taskovi." : "");
            }
            else
                tekst = r.Izvor.Naslov + (string.IsNullOrEmpty(r.Izvor.Podnaslov) ? "" : " · " + r.Izvor.Podnaslov) + Environment.NewLine
                    + (r.Trake.Count == 0 ? "Bez traka u periodu." : "Traka u periodu: " + r.Trake.Count + (r.Preklapanja > 0 ? Environment.NewLine + "U preklapanju: " + r.Preklapanja : ""));
            savet.Show(tekst, this, e.X + Theme.Dp(14), e.Y + Theme.Dp(18), 15000);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            podMisem = null;
            savet.Hide(this);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            Pogodak t = TrakaNa(e.Location);
            RedPrikaza r = t?.Red ?? RedNa(e.Y);
            if (r == null || r == izabran) return;
            izabran = r;
            Invalidate();
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            Pogodak t = TrakaNa(e.Location);
            if (t != null && e.Button == MouseButtons.Left) DvoklikTraka?.Invoke(t.Traka);
        }

        private static string Trajanje(TimeSpan ts)
        {
            if (ts < TimeSpan.Zero) ts = TimeSpan.Zero;
            return ts.TotalDays >= 1 ? (int)ts.TotalDays + "d " + ts.Hours.ToString("00") + ":" + ts.Minutes.ToString("00")
                : ((int)ts.TotalHours).ToString("00") + ":" + ts.Minutes.ToString("00");
        }
    }
}
