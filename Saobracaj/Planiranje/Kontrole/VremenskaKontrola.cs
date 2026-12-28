using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using Saobracaj.Planiranje.TmpPlan;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Kontrole
{
    // Šta je izabrano u grafičkom prikazu: lokomotiva, čovek ili automobil.
    internal enum VrstaIzbora { Nista, Lokomotiva, Covek, Auto }

    internal struct IzborGrafike : IEquatable<IzborGrafike>
    {
        internal VrstaIzbora Vrsta;
        internal int ID;
        internal IzborGrafike(VrstaIzbora vrsta, int id) { Vrsta = vrsta; ID = id; }
        internal bool Nista { get { return Vrsta == VrstaIzbora.Nista; } }
        public bool Equals(IzborGrafike o) { return Vrsta == o.Vrsta && ID == o.ID; }
        public override bool Equals(object o) { return o is IzborGrafike && Equals((IzborGrafike)o); }
        public override int GetHashCode() { return ((int)Vrsta * 397) ^ ID; }
    }

    // Deo crteža na koji se može kliknuti.
    internal sealed class PogodakGrafike
    {
        internal RectangleF Mesto;
        internal PointF[] Linija;           // umesto pravougaonika
        internal IzborGrafike Izbor;
        internal int? ZadatakRB, LokomotivaID;
        internal string Opis;

        internal bool Sadrzi(PointF t, float blizu)
        {
            if (Linija == null) return Mesto.Contains(t);
            for (int i = 1; i < Linija.Length; i++) if (Udaljenost(t, Linija[i - 1], Linija[i]) <= blizu) return true;
            return false;
        }

        private static double Udaljenost(PointF t, PointF a, PointF b)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y, d = dx * dx + dy * dy, u = d <= 0 ? 0 : Math.Max(0, Math.Min(1, ((t.X - a.X) * dx + (t.Y - a.Y) * dy) / d));
            double x = a.X + u * dx - t.X, y = a.Y + u * dy - t.Y;
            return Math.Sqrt(x * x + y * y);
        }
    }

    // Boje grafičkog prikaza. Crvena je samo za stvarne probleme, žuta za upozorenja.
    internal static class BojeGrafike
    {
        internal static readonly Color Voz = ColorTranslator.FromHtml("#1F5FA8"), Rezi = ColorTranslator.FromHtml("#B26A00"), Stoji = ColorTranslator.FromHtml("#8A8185"), Manevra = ColorTranslator.FromHtml("#51408F"),
            Auto = ColorTranslator.FromHtml("#00796B"), Problem = ColorTranslator.FromHtml("#D7261E"), Paznja = ColorTranslator.FromHtml("#E0A800"), PaznjaPodloga = ColorTranslator.FromHtml("#FFE9A8"),
            Putnik = ColorTranslator.FromHtml("#8FB4DC"), Zatvor = ColorTranslator.FromHtml("#111111"), Kolosek = ColorTranslator.FromHtml("#E08A00");
        internal static string Html(Color c) { return ColorTranslator.ToHtml(Color.FromArgb(c.R, c.G, c.B)); }
    }

    // Površina na koju se crta: ista za ekran i za štampu. Mere su u pikselima ekrana, a štampa ih samo uveća.
    internal sealed class PlatnoGrafike : IDisposable
    {
        internal readonly Graphics G;
        internal readonly Rectangle Polje;          // bez zaglavlja levo i ose gore
        internal readonly float Pomak;              // koliko je sadržaj pomeren naviše
        internal readonly double PxH;
        internal readonly List<PogodakGrafike> Pogoci = new List<PogodakGrafike>();
        internal readonly Font Obican, Mali, Debeo;
        internal static readonly StringFormat Levo = Format(StringAlignment.Near), Sredina = Format(StringAlignment.Center);
        private readonly DateTime od;

        internal PlatnoGrafike(Graphics g, Rectangle polje, DateTime od, double pxH, float pomak, bool stampa)
        {
            G = g;
            Polje = polje;
            this.od = od;
            PxH = pxH;
            Pomak = pomak;
            FontFamily f = Theme.Tekstualni(9f).FontFamily;
            Obican = new Font(f, Theme.Dp(12), FontStyle.Regular, GraphicsUnit.Pixel);
            Mali = new Font(f, Theme.Dp(11), FontStyle.Regular, GraphicsUnit.Pixel);
            Debeo = new Font(f, Theme.Dp(12), FontStyle.Bold, GraphicsUnit.Pixel);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = stampa ? System.Drawing.Text.TextRenderingHint.AntiAlias : System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        }

        private static StringFormat Format(StringAlignment a)
        {
            return new StringFormat(StringFormat.GenericTypographic) { Alignment = a, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        }

        internal float X(DateTime t) { return Polje.Left + (float)((t - od).TotalHours * PxH); }
        internal float Y(float mesto) { return Polje.Top + mesto - Pomak; }
        internal bool Vidi(float x1, float x2) { return x2 >= Polje.Left && x1 <= Polje.Right; }
        internal float Sirina(string t, Font f) { return G.MeasureString(t, f, int.MaxValue, StringFormat.GenericTypographic).Width; }

        // Tekst u traci: ako cela traka nije na ekranu, piše u vidljivom delu, a kad ne staje ni početak, ne piše se.
        internal void Tekst(string t, Font f, Color boja, RectangleF r, bool sredina = false, bool samoCeo = false)
        {
            float l = Math.Max(r.Left, Polje.Left), d = Math.Min(r.Right, Polje.Right);
            if (string.IsNullOrEmpty(t) || d - l < Theme.Dp(14) || samoCeo && Sirina(t, f) > d - l) return;
            using (var b = new SolidBrush(boja)) G.DrawString(t, f, b, new RectangleF(l, r.Top, d - l, r.Height), sredina ? Sredina : Levo);
        }

        public void Dispose() { Obican.Dispose(); Mali.Dispose(); Debeo.Dispose(); }
    }

    // Zajednička osnova trake plana i grafikona pruge: osa vremena sa oznakama problema, pomeranje, zum i uspravna linija izabranog vremena.
    // Crtež je u bitmapi, a linija ide preko nje, pa pomeranje vremena ne crta ništa ponovo.
    internal abstract class VremenskaKontrola : Control
    {
        private readonly HScrollBar vodoravno = new HScrollBar { Dock = DockStyle.Bottom, Visible = false };
        private readonly VScrollBar uspravno = new VScrollBar { Dock = DockStyle.Right, Visible = false };
        private readonly ToolTip savet = new ToolTip { InitialDelay = 250, ReshowDelay = 50, AutoPopDelay = 30000 };
        private Bitmap slika;
        private List<PogodakGrafike> pogoci = new List<PogodakGrafike>();
        private readonly List<KeyValuePair<RectangleF, OznakaPlana[]>> mesta = new List<KeyValuePair<RectangleF, OznakaPlana[]>>();
        private double pxH;                 // 0 = ceo period u širinu
        private bool vucem;
        private string prikazanSavet;

        internal DateTime Od { get; private set; }
        internal DateTime Do { get; private set; }
        internal DateTime Vreme { get; private set; }
        internal List<OznakaPlana> Oznake = new List<OznakaPlana>();
        internal IzborGrafike Izbor;
        internal event Action<DateTime> VremeIzabrano;
        internal event Action<IzborGrafike> Izabrano;
        internal event Action<PogodakGrafike> Dvoklik;
        internal event Action<OznakaPlana> OznakaIzabrana;

        protected VremenskaKontrola()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Color.White;
            Controls.Add(uspravno);
            Controls.Add(vodoravno);
            vodoravno.ValueChanged += (s, e) => Ponovo();
            uspravno.ValueChanged += (s, e) => Ponovo();
        }

        protected abstract int VisinaSadrzaja { get; }
        protected abstract int SirinaZaglavlja { get; }
        // Sadržaj, pa zaglavlje levo; zaglavlje se crta preko dela sadržaja koji izlazi iz polja.
        protected abstract void CrtajSadrzaj(PlatnoGrafike p);
        protected abstract void CrtajZaglavlje(PlatnoGrafike p);
        protected virtual string Prazno { get { return null; } }

        protected static int VisinaOse { get { return Theme.Dp(40); } }
        private int SirinaPolja { get { return Math.Max(10, Width - SirinaZaglavlja - SystemInformation.VerticalScrollBarWidth); } }
        private int VisinaPolja { get { return Math.Max(10, Height - VisinaOse - (vodoravno.Visible ? vodoravno.Height : 0)); } }
        private double Sati { get { return Math.Max(1, (Do - Od).TotalHours); } }
        private double Sada { get { return pxH > 0 ? pxH : SirinaPolja / Sati; } }
        private DateTime Levo { get { return Od.AddHours(vodoravno.Visible ? vodoravno.Value / Sada : 0); } }

        internal void PostaviVremena(DateTime od, DateTime doV)
        {
            if (Od != od || Do != doV) pxH = 0;
            Od = od;
            Do = doV;
        }

        internal void Ponovo()
        {
            if (slika != null) { slika.Dispose(); slika = null; }
            Invalidate();
        }

        // Pomeranje linije: osvežava se samo uska traka oko starog i novog mesta.
        internal void PostaviVreme(DateTime t, bool prati)
        {
            float staro = LinijaX;
            Vreme = t;
            if (prati && vodoravno.Visible)
            {
                double x = (t - Od).TotalHours * Sada;
                if (x < vodoravno.Value || x > vodoravno.Value + SirinaPolja * 0.92) { Pomeri((int)(x - SirinaPolja * 0.15)); return; }
            }
            foreach (float x in new[] { staro, LinijaX }) Invalidate(new Rectangle((int)x - Theme.Dp(30), 0, Theme.Dp(60), Height));
        }

        private float LinijaX { get { return SirinaZaglavlja + (float)((Vreme - Levo).TotalHours * Sada); } }

        private void Pomeri(int vrednost)
        {
            int v = Math.Max(0, Math.Min(Math.Max(0, vodoravno.Maximum - vodoravno.LargeChange + 1), vrednost));
            if (vodoravno.Value != v) vodoravno.Value = v; else Invalidate();
        }

        // Uspravno do datog mesta, kad je red van ekrana.
        protected void Dovedi(int vrh, int visina)
        {
            if (!uspravno.Visible || vrh >= uspravno.Value && vrh + visina <= uspravno.Value + VisinaPolja) return;
            uspravno.Value = Math.Max(0, Math.Min(Math.Max(0, uspravno.Maximum - uspravno.LargeChange + 1), vrh - VisinaPolja / 3));
        }

        private void PodesiKlizace()
        {
            int sirina = (int)Math.Round(Sada * Sati), v = VisinaSadrzaja;
            bool h = pxH > 0 && sirina > SirinaPolja + 1;
            if (vodoravno.Visible != h) { if (!h) vodoravno.Value = 0; vodoravno.Visible = h; }
            if (h) { vodoravno.Maximum = Math.Max(0, sirina); vodoravno.LargeChange = Math.Max(1, SirinaPolja); vodoravno.SmallChange = Theme.Dp(40); if (vodoravno.Value > sirina - SirinaPolja) vodoravno.Value = Math.Max(0, sirina - SirinaPolja); }
            bool u = v > VisinaPolja;
            if (uspravno.Visible != u) { if (!u) uspravno.Value = 0; uspravno.Visible = u; }
            if (u) { uspravno.Maximum = v; uspravno.LargeChange = VisinaPolja; uspravno.SmallChange = Theme.Dp(30); if (uspravno.Value > v - VisinaPolja) uspravno.Value = Math.Max(0, v - VisinaPolja); }
        }

        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); if (slika != null) { slika.Dispose(); slika = null; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < Theme.Dp(80) || Height < Theme.Dp(60)) return;
            string prazno = Prazno;
            if (prazno != null || Do <= Od)
            {
                e.Graphics.Clear(Color.White);
                TextRenderer.DrawText(e.Graphics, prazno ?? "Plan nije učitan.", Theme.Tekstualni(10f), ClientRectangle, Theme.TekstSporedni, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
                return;
            }
            if (slika == null)
            {
                PodesiKlizace();
                if (slika != null) { slika.Dispose(); slika = null; }
                slika = new Bitmap(Width, Height);
                using (Graphics g = Graphics.FromImage(slika))
                {
                    var polje = new Rectangle(SirinaZaglavlja, VisinaOse, SirinaPolja, VisinaPolja);
                    pogoci = Nacrtaj(g, new Rectangle(0, 0, Width, Height), polje, Levo, Sada, uspravno.Visible ? uspravno.Value : 0, mesta);
                }
            }
            e.Graphics.DrawImageUnscaled(slika, 0, 0);
            float x = LinijaX;
            if (x < SirinaZaglavlja - 1 || x > SirinaZaglavlja + SirinaPolja + 1) return;
            using (var olovka = new Pen(Theme.Akcent, Theme.Dp(2))) e.Graphics.DrawLine(olovka, x, Theme.Dp(17), x, VisinaOse + VisinaPolja);
            var o = new RectangleF(x - Theme.Dp(21), 0, Theme.Dp(42), Theme.Dp(18));
            using (var b = new SolidBrush(Theme.Akcent)) e.Graphics.FillRectangle(b, o);
            TextRenderer.DrawText(e.Graphics, Vreme.ToString("HH:mm"), Theme.Tekstualni(8.5f, true), Rectangle.Round(o), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        private List<PogodakGrafike> Nacrtaj(Graphics g, Rectangle sve, Rectangle polje, DateTime od, double px, float pomak, List<KeyValuePair<RectangleF, OznakaPlana[]>> oznake)
        {
            using (var p = new PlatnoGrafike(g, polje, od, px, pomak, oznake == null))
            {
                using (var b = new SolidBrush(Color.White)) g.FillRectangle(b, sve);
                Region bilo = g.Clip;
                g.SetClip(polje, CombineMode.Intersect);
                CrtajMrezu(p);
                CrtajSadrzaj(p);
                g.Clip = bilo;
                g.SetClip(new Rectangle(sve.Left, polje.Top, polje.Left - sve.Left, polje.Height), CombineMode.Intersect);
                CrtajZaglavlje(p);
                g.Clip = bilo;
                CrtajOsu(p, sve, oznake);
                return p.Pogoci;
            }
        }

        private static int Korak(double px) { return px >= Theme.Dp(44) ? 1 : px >= Theme.Dp(22) ? 2 : px >= Theme.Dp(15) ? 3 : 6; }

        private void CrtajMrezu(PlatnoGrafike p)
        {
            using (var tanka = new Pen(Theme.Pozadina)) using (var dan = new Pen(Theme.LinijaHover, Theme.Dp(1)))
                for (DateTime t = Od.Date; t <= Do; t = t.AddHours(1))
                {
                    if (t < Od || t.Hour != 0 && p.PxH < Theme.Dp(8)) continue;
                    p.G.DrawLine(t.Hour == 0 ? dan : tanka, p.X(t), p.Polje.Top, p.X(t), p.Polje.Bottom);
                }
        }

        private void CrtajOsu(PlatnoGrafike p, Rectangle sve, List<KeyValuePair<RectangleF, OznakaPlana[]>> oznake)
        {
            Graphics g = p.G;
            using (var b = new SolidBrush(Theme.ZaglavljeTabele)) g.FillRectangle(b, sve.Left, sve.Top, sve.Width, VisinaOse);
            using (var o = new Pen(Theme.Linija)) g.DrawLine(o, sve.Left, sve.Top + VisinaOse, sve.Right, sve.Top + VisinaOse);
            int korak = Korak(p.PxH);
            for (DateTime t = Od.Date; t <= Do; t = t.AddHours(1))
            {
                float x = p.X(t);
                if (t < Od || t.Hour % korak != 0 || x < p.Polje.Left - 1 || x > p.Polje.Right) continue;
                bool dan = t.Hour == 0;
                using (var b = new SolidBrush(dan ? Theme.Tekst : Theme.TekstSporedni)) g.DrawString(dan ? t.ToString("dd.MM.") : t.ToString("HH"), dan ? p.Debeo : p.Mali, b, new RectangleF(x - Theme.Dp(24), sve.Top + Theme.Dp(1), Theme.Dp(48), Theme.Dp(16)), PlatnoGrafike.Sredina);
            }
            // Oznake koje bi se preklopile su jedna, sa brojem.
            oznake?.Clear();
            float r = Theme.Dp(8), vrh = sve.Top + Theme.Dp(20);
            var grupa = new List<OznakaPlana>();
            float mesto = 0;
            Action nacrtaj = () =>
            {
                if (grupa.Count == 0) return;
                bool crvena = grupa.Any(q => q.Crvena);
                int koliko = grupa.Count(q => q.Crvena == crvena);
                float s = koliko > 1 ? Theme.Dp(20) : r * 2;
                var m = new RectangleF(mesto - s / 2, vrh, s, r * 2);
                using (var b = new SolidBrush(crvena ? BojeGrafike.Problem : BojeGrafike.Paznja))
                {
                    if (crvena) g.FillEllipse(b, m);
                    else g.FillPolygon(b, new[] { new PointF(mesto, m.Top - 1), new PointF(m.Right + 1, m.Bottom), new PointF(m.Left - 1, m.Bottom) });
                }
                using (var b = new SolidBrush(crvena ? Color.White : Theme.Tekst)) g.DrawString(koliko > 1 ? koliko.ToString() : "!", p.Mali, b, new RectangleF(m.Left, m.Top + (crvena ? 0 : Theme.Dp(2)), m.Width, m.Height), PlatnoGrafike.Sredina);
                oznake?.Add(new KeyValuePair<RectangleF, OznakaPlana[]>(m, grupa.ToArray()));
                grupa.Clear();
            };
            foreach (OznakaPlana q in Oznake)
            {
                float x = Math.Max(p.Polje.Left + r, Math.Min(p.Polje.Right - r, p.X(q.Vreme)));
                if (p.X(q.Vreme) < p.Polje.Left - 1 && q.Vreme >= Od || p.X(q.Vreme) > p.Polje.Right + 1) continue;
                if (grupa.Count > 0 && x - mesto > Theme.Dp(21)) nacrtaj();
                if (grupa.Count == 0) mesto = x;
                grupa.Add(q);
            }
            nacrtaj();
        }

        // ---------- miš ----------

        private DateTime VremeNa(int x)
        {
            DateTime t = Levo.AddHours((x - SirinaZaglavlja) / Sada);
            return t < Od ? Od : t > Do ? Do : t;
        }

        private PogodakGrafike Pogodi(Point t)
        {
            // Poslednje nacrtano je gore.
            if (t.Y < VisinaOse) return null;
            for (int i = pogoci.Count - 1; i >= 0; i--) if (pogoci[i].Sadrzi(t, Theme.Dp(5))) return pogoci[i];
            return null;
        }

        private OznakaPlana[] OznakaNa(Point t) { return mesta.Where(m => m.Key.Contains(t)).Select(m => m.Value).LastOrDefault(); }

        private bool NaLiniji(int x) { return Math.Abs(x - LinijaX) <= Theme.Dp(4); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.Button != MouseButtons.Left || e.X < SirinaZaglavlja && e.Y < VisinaOse || Do <= Od) return;
            OznakaPlana[] o = OznakaNa(e.Location);
            if (o != null) { OznakaIzabrana?.Invoke(o.FirstOrDefault(q => q.Crvena) ?? o[0]); return; }
            if (e.X >= SirinaZaglavlja && (e.Y < VisinaOse || NaLiniji(e.X))) { vucem = true; Capture = true; VremeIzabrano?.Invoke(VremeNa(e.X)); return; }
            PogodakGrafike p = Pogodi(e.Location);
            if (p != null && !p.Izbor.Nista) Izabrano?.Invoke(p.Izbor);
            else if (p == null && e.X >= SirinaZaglavlja) VremeIzabrano?.Invoke(VremeNa(e.X));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (vucem) { VremeIzabrano?.Invoke(VremeNa(e.X)); return; }
            OznakaPlana[] o = OznakaNa(e.Location);
            PogodakGrafike p = o != null ? null : Pogodi(e.Location);
            Cursor = o != null || p != null && !p.Izbor.Nista ? Cursors.Hand : e.X >= SirinaZaglavlja && (e.Y < VisinaOse || NaLiniji(e.X)) ? Cursors.SizeWE : Cursors.Default;
            string t = o != null ? string.Join("\n", o.Take(12).Select(q => q.Vreme.ToString("HH:mm") + "  " + q.Tekst)) + (o.Length > 12 ? "\n… još " + (o.Length - 12) : "") : p == null ? null : p.Opis;
            if (t == prikazanSavet) return;
            prikazanSavet = t;
            savet.SetToolTip(this, t == null ? null : Forme.frmTmpJobsPlan.Prelomi(t, 110));
        }

        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); vucem = false; }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            vucem = false;
            PogodakGrafike p = Pogodi(e.Location);
            if (p != null && p.ZadatakRB.HasValue) Dvoklik?.Invoke(p);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if ((ModifierKeys & Keys.Control) != 0) { Zumiraj(e.Delta > 0 ? 1.25 : 0.8, e.X); return; }
            if ((ModifierKeys & Keys.Shift) != 0) { if (vodoravno.Visible) Pomeri(vodoravno.Value - e.Delta); return; }
            if (uspravno.Visible) uspravno.Value = Math.Max(0, Math.Min(Math.Max(0, uspravno.Maximum - uspravno.LargeChange + 1), uspravno.Value - e.Delta * Theme.Dp(60) / 120));
        }

        // Vreme pod mišem ostaje na istom mestu.
        internal void Zumiraj(double puta, int? x = null)
        {
            if (Do <= Od) return;
            int m = Math.Max(0, (x ?? (int)LinijaX) - SirinaZaglavlja);
            DateTime t = Levo.AddHours(m / Sada);
            double ceo = SirinaPolja / Sati, novo = Math.Min(Theme.Dp(400), Sada * puta);
            pxH = novo <= ceo * 1.02 ? 0 : novo;
            PodesiKlizace();
            if (vodoravno.Visible) Pomeri((int)((t - Od).TotalHours * Sada) - m);
            Ponovo();
        }

        internal void CeoPeriod() { pxH = 0; Ponovo(); }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); prikazanSavet = null; }

        protected override void Dispose(bool da)
        {
            if (da) { if (slika != null) slika.Dispose(); slika = null; savet.Dispose(); }
            base.Dispose(da);
        }

        // ---------- štampa ----------

        // Ceo period u širinu, onoliko strana koliko treba redova; mesto preloma daje kontrola (da red ne bude presečen).
        internal List<int> Prelomi(int visina)
        {
            var l = new List<int> { 0 };
            int korak = Math.Max(1, visina - VisinaOse), ukupno = VisinaSadrzaja;
            while (ukupno - l[l.Count - 1] > korak)
            {
                int m = Prelom(l[l.Count - 1], l[l.Count - 1] + korak);
                l.Add(m > l[l.Count - 1] ? m : l[l.Count - 1] + korak);
            }
            return l;
        }

        protected virtual int Prelom(int od, int najvise) { return najvise; }

        internal void NacrtajStranu(Graphics g, Rectangle r, List<int> strane, int i)
        {
            int visina = r.Height - VisinaOse;
            if (i + 1 < strane.Count) visina = Math.Min(visina, strane[i + 1] - strane[i]);
            else if (VisinaSadrzaja > 0) visina = Math.Min(visina, VisinaSadrzaja - strane[i]);
            var polje = new Rectangle(r.Left + SirinaZaglavlja, r.Top + VisinaOse, r.Width - SirinaZaglavlja, visina);
            Nacrtaj(g, r, polje, Od, polje.Width / Sati, strane[i], null);
        }
    }
}
