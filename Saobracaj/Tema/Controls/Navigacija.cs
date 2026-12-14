using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Saobracaj.Tema.Controls
{
    // Kvadratno dugme sa ikonom u traci glavnog menija (Nazad, Napred, Meni, ostale otvorene forme).
    public class NavDugme : Control
    {
        private readonly Ikona ikona;
        private bool pod;

        public NavDugme(Ikona ikona, string opis)
        {
            this.ikona = ikona;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.PushButton;
            AccessibleName = opis;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); pod = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); pod = false; Invalidate(); }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            pod = false;
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            if (pod && Enabled)
                using (var c = new SolidBrush(Color.FromArgb(36, Color.White)))
                    g.FillRectangle(c, ClientRectangle);
            float d = Theme.Dp(18);
            Ikone.Crtaj(g, ikona, new RectangleF((Width - d) / 2, (Height - d) / 2, d, d), Enabled ? Color.White : Color.FromArgb(80, Color.White), 2f);
        }
    }

    // Jezičak otvorene forme u traci: klik je prikazuje, „x“ ili srednji taster miša je zatvara.
    public class TabForme : Control
    {
        private bool pod, podX, aktivna;

        public Form Forma { get; }
        public event EventHandler Izabrana;
        public event EventHandler Zatvori;

        public bool Aktivna
        {
            get { return aktivna; }
            set { aktivna = value; Invalidate(); }
        }

        public TabForme(Form forma, string naziv)
        {
            Forma = forma;
            Text = naziv;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.PageTab;
            AccessibleName = naziv;
        }

        private static Font Slova(bool aktivna) => Theme.Tekstualni(9.5f, aktivna);

        private Rectangle ZonaX => new Rectangle(Width - Theme.Dp(28), (Height - Theme.Dp(20)) / 2, Theme.Dp(20), Theme.Dp(20));

        public int ZeljenaSirina()
        {
            int tekst = TextRenderer.MeasureText(Text ?? "", Slova(true), Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;
            return Math.Min(Theme.Dp(200), tekst + Theme.Dp(46));
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); pod = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); pod = false; podX = false; Invalidate(); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool x = ZonaX.Contains(e.Location);
            if (x == podX) return;
            podX = x;
            Invalidate();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button == MouseButtons.Middle || (e.Button == MouseButtons.Left && ZonaX.Contains(e.Location)))
                Zatvori?.Invoke(this, EventArgs.Empty);
            else if (e.Button == MouseButtons.Left)
                Izabrana?.Invoke(this, EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            int alfa = aktivna ? 46 : pod ? 26 : 12;
            using (var c = new SolidBrush(Color.FromArgb(alfa, Color.White)))
                g.FillRectangle(c, ClientRectangle);
            if (aktivna)
                using (var c = new SolidBrush(Color.White))
                    g.FillRectangle(c, 0, Height - Theme.Dp(2), Width, Theme.Dp(2));

            Color boja = aktivna || pod ? Color.White : Theme.RozeNaBordo;
            var red = new Rectangle(Theme.Dp(12), 0, ZonaX.X - Theme.Dp(16), Height);
            TextRenderer.DrawText(g, Text, Slova(aktivna), red, boja, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

            Rectangle x = ZonaX;
            if (podX)
                using (var c = new SolidBrush(Color.FromArgb(44, Color.White)))
                    g.FillRectangle(c, x);
            float d = Theme.Dp(12);
            Ikone.Crtaj(g, Ikona.Zatvori, new RectangleF(x.X + (x.Width - d) / 2, x.Y + (x.Height - d) / 2, d, d), podX ? Color.White : boja, 2f);
        }
    }

    // Gornji desni ugao: prijavljeni korisnik i sat sa datumom.
    public class KorisnikSat : Control
    {
        private static readonly string[] Dani = { "ned", "pon", "uto", "sre", "čet", "pet", "sub" };
        private readonly string korisnik;
        private readonly Timer sat = new Timer { Interval = 5000 };
        private string prikazano = "";

        public KorisnikSat(string korisnik)
        {
            this.korisnik = (korisnik ?? "").Trim();
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            AccessibleRole = AccessibleRole.StaticText;
            // Precrtava se samo kad se promeni minut.
            sat.Tick += (s, e) => { if (DateTime.Now.ToString("HH:mm") != prikazano) Invalidate(); };
            sat.Start();
        }

        private static int KolonaSata => Theme.Dp(84);

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            DateTime sada = DateTime.Now;
            prikazano = sada.ToString("HH:mm");
            AccessibleName = korisnik + ", " + prikazano;

            int d = Theme.Dp(32);
            var krug = new Rectangle(0, (Height - d) / 2, d, d);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var c = new SolidBrush(Theme.Akcent))
                g.FillEllipse(c, krug);
            using (var p = new Pen(Color.FromArgb(90, Color.White)))
                g.DrawEllipse(p, krug);
            g.SmoothingMode = SmoothingMode.Default;
            string slovo = korisnik.Length > 0 ? korisnik.Substring(0, 1).ToUpper() : "?";
            TextRenderer.DrawText(g, slovo, Theme.Naslovni(10.5f), krug, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

            const TextFormatFlags levo = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.Bottom;
            int x = krug.Right + Theme.Dp(10);
            int sredina = Height / 2;
            int sirinaImena = Width - x - KolonaSata - Theme.Dp(12);
            TextRenderer.DrawText(g, korisnik, Theme.Tekstualni(9.5f, true), new Rectangle(x, 0, sirinaImena, sredina), Color.White, levo);
            TextRenderer.DrawText(g, Lokalizacija.Jezik.T("Prijavljen"), Theme.Tekstualni(7.5f), new Rectangle(x, sredina + Theme.Dp(2), sirinaImena, sredina), Theme.RozeNaBordo, levo & ~TextFormatFlags.Bottom);

            int linija = Width - KolonaSata - Theme.Dp(6);
            using (var p = new Pen(Color.FromArgb(52, Color.White)))
                g.DrawLine(p, linija, Theme.Dp(4), linija, Height - Theme.Dp(4));

            const TextFormatFlags desno = TextFormatFlags.Right | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
            var kolona = new Rectangle(Width - KolonaSata, 0, KolonaSata, sredina);
            TextRenderer.DrawText(g, prikazano, Theme.Naslovni(12.5f), kolona, Color.White, desno | TextFormatFlags.Bottom);
            string datum = Lokalizacija.Jezik.T(Dani[(int)sada.DayOfWeek]) + " " + sada.ToString("dd.MM.yyyy");
            TextRenderer.DrawText(g, datum, Theme.Tekstualni(7.5f), new Rectangle(kolona.X - Theme.Dp(10), sredina + Theme.Dp(2), KolonaSata + Theme.Dp(10), sredina), Theme.RozeNaBordo, desno);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) sat.Dispose();
            base.Dispose(disposing);
        }
    }
}
