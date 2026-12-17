using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Saobracaj.KpKlijent;
using Saobracaj.Tema;

namespace Saobracaj.KpServer
{
    // Ikonice čet i zvonce u bočnom meniju (dorada mobile 007). Žuti kružić #f2c200 sa crvenim brojem #791a28;
    // kad je broj 0 kružić se ne prikazuje (dizajn sistem kPrevozKP). Kad server nije dostupan, ikonice su sive.
    // Dve znacke se dodaju direktno u roditelja (bočni meni), da bi prozirna pozadina crtala njegov gradijent.
    public sealed class KpIkonice : IDisposable
    {
        private readonly KpZnacka cet;
        private readonly KpZnacka zvonce;
        private readonly ToolTip opis = new ToolTip();

        public KpIkonice(Control roditelj)
        {
            cet = new KpZnacka(Ikona.Cet, "Čet") { Parent = roditelj };
            zvonce = new KpZnacka(Ikona.Zvono, "Obaveštenja") { Parent = roditelj };
            cet.Click += (s, e) => KpUgradjeniProzor.Otvori(KpVrstaProzora.Cet, null, roditelj.FindForm());
            zvonce.Click += (s, e) => KpUgradjeniProzor.Otvori(KpVrstaProzora.Obavestenja, null, roditelj.FindForm());
            KpSesija.Instanca.Promenjeno += Osvezi;
            Osvezi(null, EventArgs.Empty);
        }

        public static int Velicina { get { return Theme.Dp(36); } }
        public static int Razmak { get { return Theme.Dp(4); } }

        // Uspravno: jedna ispod druge (skupljen bočni meni); inače jedna pored druge.
        public void Postavi(Point gore_levo, bool uspravno)
        {
            int d = Velicina;
            cet.SetBounds(gore_levo.X, gore_levo.Y, d, d);
            if (uspravno) zvonce.SetBounds(gore_levo.X, gore_levo.Y + d + Razmak, d, d);
            else zvonce.SetBounds(gore_levo.X + d + Razmak, gore_levo.Y, d, d);
            cet.BringToFront();
            zvonce.BringToFront();
        }

        public void Dispose()
        {
            KpSesija.Instanca.Promenjeno -= Osvezi;
            opis.Dispose();
        }

        private void Osvezi(object sender, EventArgs e)
        {
            KpSesija s = KpSesija.Instanca;
            bool povezano = s.Stanje == KpStanje.Povezano;
            cet.Postavi(povezano, s.ChatNeprocitano);
            zvonce.Postavi(povezano, s.ObavestenjaNeprocitano);
            string stanje = povezano ? "" : "\r\n" + (string.IsNullOrEmpty(s.OpisStanja) ? "Server nije dostupan" : s.OpisStanja);
            opis.SetToolTip(cet, "Čet" + (povezano && s.ChatNeprocitano > 0 ? " – nepročitanih: " + s.ChatNeprocitano : "") + stanje);
            opis.SetToolTip(zvonce, "Obaveštenja" + (povezano && s.ObavestenjaNeprocitano > 0 ? " – nepotvrđenih: " + s.ObavestenjaNeprocitano : "") + stanje);
        }
    }

    internal sealed class KpZnacka : Control
    {
        internal static readonly Color Zuta = ColorTranslator.FromHtml("#f2c200");
        internal static readonly Color Crvena = ColorTranslator.FromHtml("#791a28");

        private readonly Ikona ikona;
        private bool povezano;
        private int broj;
        private bool pod;

        public KpZnacka(Ikona ikona, string naziv)
        {
            this.ikona = ikona;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleRole = AccessibleRole.PushButton;
            AccessibleName = naziv;
            // UI Automation (čitač ekrana, testovi) čita naziv iz Text; ikonica ga ne crta.
            Text = naziv;
        }

        public void Postavi(bool povezanoSada, int brojSada)
        {
            if (povezano == povezanoSada && broj == brojSada) return;
            povezano = povezanoSada;
            broj = brojSada;
            AccessibleDescription = povezano ? (broj > 0 ? broj.ToString() : "") : "Server nije dostupan";
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); pod = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); pod = false; Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) OnClick(EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (pod)
                using (var c = new SolidBrush(Color.FromArgb(24, Color.White)))
                    g.FillEllipse(c, 0, 0, Width - 1, Height - 1);
            if (Focused)
                using (var p = new Pen(Color.White) { DashStyle = DashStyle.Dot })
                    g.DrawEllipse(p, 0, 0, Width - 1, Height - 1);

            Color boja = !povezano ? Color.FromArgb(150, 160, 160, 160) : pod ? Color.White : Theme.RozeNaBordo;
            float d = Theme.Dp(22);
            Ikone.Crtaj(g, ikona, new RectangleF((Width - d) / 2f, (Height - d) / 2f, d, d), boja, 1.8f);

            if (!povezano || broj <= 0) return;
            string tekst = broj > 99 ? "99+" : broj.ToString();
            using (Font f = new Font("Segoe UI", 7f, FontStyle.Bold))
            {
                Size t = TextRenderer.MeasureText(g, tekst, f, Size.Empty, TextFormatFlags.NoPadding);
                int h = Theme.Dp(16);
                int w = Math.Max(h, t.Width + Theme.Dp(6));
                var krug = new Rectangle(Width - w, 0, w, h);
                using (var c = new SolidBrush(Zuta))
                using (var put = Zaobljen(krug, h / 2))
                    g.FillPath(c, put);
                TextRenderer.DrawText(g, tekst, f, krug, Crvena, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }

        private static GraphicsPath Zaobljen(Rectangle r, int poluprecnik)
        {
            int d = poluprecnik * 2;
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 90, 180);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 180);
            p.CloseFigure();
            return p;
        }
    }
}
