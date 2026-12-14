using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Kontrole
{
    // Kalendar meseca jednog radnika (Osoblje → Turnus radnika): 7 kolona pon–ned, redovi su nedelje. Ćelija dana crta smenu istim
    // crtežom kao gantogram na Turnusima (PlanTurnusaPanel.NacrtajCeliju: boje tipa, odsustvo, zahtev, otkazano, potvrđeno, ručno),
    // uz datum, tekst smene, oznaku danas i blago posivljene prošle dane. Tooltip je isti tekst kao na Turnusima. Samo prikaz i izbor dana.
    internal sealed class KalendarTurnusa : Control
    {
        private static readonly string[] NaziviDana = { "pon", "uto", "sre", "čet", "pet", "sub", "ned" };
        private static readonly CultureInfo Srpski = CultureInfo.GetCultureInfo("sr-Latn-RS");
        private static readonly Color BojaDanas = ColorTranslator.FromHtml("#2F6FD0");
        private static readonly Color BojaVikenda = ColorTranslator.FromHtml("#F1ECE8");
        private static readonly Color BojaIzabranog = Color.FromArgb(232, 241, 251);
        private static readonly Color BojaProslog = Color.FromArgb(120, 236, 236, 236);

        private DateTime mesec = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        private DateTime danas = DateTime.Today;
        private Dictionary<DateTime, CelijaPlana> dani = new Dictionary<DateTime, CelijaPlana>();
        private DateTime? izabran;
        private readonly ToolTip opis = new ToolTip { InitialDelay = 300, ReshowDelay = 100, AutoPopDelay = 30000 };
        private string poslednjiOpis;
        private Font podebljan, mali;

        // Klik ili strelice: izabran dan (forma označava red u tabeli).
        internal event Action<DateTime> DanIzabran;
        internal event Action<DateTime> DvoklikDana;
        internal string PraznaPoruka;

        internal DateTime? Izabran { get { return izabran; } }
        internal DateTime Mesec { get { return mesec; } }

        internal KalendarTurnusa()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Color.White;
            Font = Theme.Tekstualni(8.5f);
        }

        private Font Podebljan { get { return podebljan ?? (podebljan = new Font(Font, FontStyle.Bold)); } }
        private Font Mali { get { return mali ?? (mali = Theme.Tekstualni(7.5f)); } }
        private static int VisinaZaglavlja { get { return Theme.Dp(22); } }

        internal void Postavi(DateTime prviUMesecu, DateTime danasnji, Dictionary<DateTime, CelijaPlana> celije)
        {
            DateTime m = new DateTime(prviUMesecu.Year, prviUMesecu.Month, 1);
            if (izabran.HasValue && (izabran.Value < m || izabran.Value >= m.AddMonths(1))) izabran = null;
            mesec = m;
            danas = danasnji.Date;
            dani = celije ?? new Dictionary<DateTime, CelijaPlana>();
            poslednjiOpis = null;
            Invalidate();
        }

        // Izbor iz koda (klik na red tabele) – bez događaja.
        internal void Izaberi(DateTime? dan)
        {
            DateTime? d = dan.HasValue && dan.Value.Date >= mesec && dan.Value.Date < mesec.AddMonths(1) ? dan.Value.Date : (DateTime?)null;
            if (d == izabran) return;
            izabran = d;
            Invalidate();
        }

        // Prvi dan prikaza (ponedeljak pre ili na 1. u mesecu) i broj nedelja.
        private DateTime PrviPrikaza { get { return mesec.AddDays(-(((int)mesec.DayOfWeek + 6) % 7)); } }
        private int BrojNedelja { get { return (int)Math.Ceiling(((mesec.AddMonths(1) - PrviPrikaza).Days) / 7.0); } }

        private Rectangle Celija(Rectangle oblast, int indeks)
        {
            int nedelja = indeks / 7, kolona = indeks % 7;
            int w = oblast.Width / 7, h = (oblast.Height - VisinaZaglavlja) / Math.Max(1, BrojNedelja);
            return new Rectangle(oblast.X + kolona * w, oblast.Y + VisinaZaglavlja + nedelja * h, w, h);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Nacrtaj(e.Graphics, ClientRectangle);
        }

        // Crtanje u zadatu oblast (ekran ili slika za štampu).
        internal void Nacrtaj(Graphics g, Rectangle oblast)
        {
            g.FillRectangle(Brushes.White, oblast);
            using (var linija = new Pen(Theme.Linija))
            {
                int w = oblast.Width / 7;
                for (int k = 0; k < 7; k++)
                {
                    var r = new Rectangle(oblast.X + k * w, oblast.Y, w, VisinaZaglavlja);
                    if (k >= 5) using (var b = new SolidBrush(BojaVikenda)) g.FillRectangle(b, r);
                    TextRenderer.DrawText(g, NaziviDana[k], Podebljan, r, Theme.Tekst, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                }
                g.DrawLine(linija, oblast.X, oblast.Y + VisinaZaglavlja - 1, oblast.Right, oblast.Y + VisinaZaglavlja - 1);
                DateTime prvi = PrviPrikaza;
                int n = BrojNedelja * 7;
                for (int i = 0; i < n; i++)
                    CrtajDan(g, prvi.AddDays(i), Celija(oblast, i), linija);
                if (dani.Count == 0 && !string.IsNullOrEmpty(PraznaPoruka))
                {
                    var r = new Rectangle(oblast.X, oblast.Y + VisinaZaglavlja, oblast.Width, Theme.Dp(28));
                    using (var b = new SolidBrush(Color.FromArgb(230, Color.White))) g.FillRectangle(b, r);
                    TextRenderer.DrawText(g, PraznaPoruka, Podebljan, r, Theme.TekstSporedni, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                }
            }
        }

        private void CrtajDan(Graphics g, DateTime d, Rectangle r, Pen linija)
        {
            bool uMesecu = d >= mesec && d < mesec.AddMonths(1);
            bool vikend = d.DayOfWeek == DayOfWeek.Saturday || d.DayOfWeek == DayOfWeek.Sunday;
            if (uMesecu && izabran == d) using (var b = new SolidBrush(BojaIzabranog)) g.FillRectangle(b, r);
            else if (vikend) using (var b = new SolidBrush(BojaVikenda)) g.FillRectangle(b, r);
            g.DrawRectangle(linija, r.X, r.Y, r.Width - 1, r.Height - 1);
            if (!uMesecu)
            {
                TextRenderer.DrawText(g, d.Day + "." + d.Month + ".", Mali, new Rectangle(r.X + Theme.Dp(4), r.Y + Theme.Dp(2), r.Width - Theme.Dp(8), Theme.Dp(14)),
                    Color.Silver, TextFormatFlags.NoPrefix);
                return;
            }
            bool jeDanas = d == danas;
            int vrh = Theme.Dp(17), dno = Theme.Dp(15);
            TextRenderer.DrawText(g, d.Day.ToString(CultureInfo.InvariantCulture), jeDanas ? Podebljan : Font,
                new Rectangle(r.X + Theme.Dp(4), r.Y + Theme.Dp(1), Theme.Dp(40), vrh), jeDanas ? BojaDanas : Theme.Tekst, TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter);
            if (jeDanas)
                TextRenderer.DrawText(g, "danas", Mali, new Rectangle(r.Right - Theme.Dp(44), r.Y + Theme.Dp(1), Theme.Dp(40), vrh), BojaDanas,
                    TextFormatFlags.NoPrefix | TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            CelijaPlana c;
            if (dani.TryGetValue(d, out c))
            {
                var blok = new Rectangle(r.X + Theme.Dp(3), r.Y + vrh, r.Width - Theme.Dp(6), Math.Max(Theme.Dp(12), r.Height - vrh - dno));
                PlanTurnusaPanel.NacrtajCeliju(g, c, blok, 255, Podebljan, Podebljan, Mali, Theme.Dp(1));
                string tekst = c.Odsustvo != null && c.Status != TurnusPlan.Otkazano ? TurnusPlan.NazivOdsustva(c.Odsustvo) ?? c.Odsustvo
                             : c.BezVarijante ? "dan ili noć" : TekstSmene(c);
                if (c.Status == TurnusPlan.Otkazano) tekst = "otkazano · " + tekst;
                TextRenderer.DrawText(g, tekst, Mali, new Rectangle(r.X + Theme.Dp(3), r.Bottom - dno, r.Width - Theme.Dp(6), dno - Theme.Dp(1)),
                    c.Status == TurnusPlan.Otkazano ? ColorTranslator.FromHtml("#D0302F") : Theme.TekstSporedni,
                    TextFormatFlags.NoPrefix | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
            else
                TextRenderer.DrawText(g, "bez plana", Mali, new Rectangle(r.X, r.Y + vrh, r.Width, r.Height - vrh), Color.Silver,
                    TextFormatFlags.NoPrefix | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            // Prošli dani blago posivljeni, danas plav okvir, izabran tačkast okvir.
            if (d < danas) using (var b = new SolidBrush(BojaProslog)) g.FillRectangle(b, r);
            if (jeDanas) using (var p = new Pen(BojaDanas, Theme.Dp(2))) g.DrawRectangle(p, Rectangle.Inflate(r, -Theme.Dp(1), -Theme.Dp(1)));
            if (izabran == d) using (var p = new Pen(Theme.Tekst, 1) { DashStyle = DashStyle.Dot }) g.DrawRectangle(p, Rectangle.Inflate(r, -Theme.Dp(3), -Theme.Dp(3)));
        }

        // „D 07–19“ bez slova tipa (slovo je već u ćeliji): „07–19“; slobodan / kod kuće – naziv.
        private static string TekstSmene(CelijaPlana c)
        {
            string t = c.Tekst ?? "";
            if (t.Length > 2 && t[1] == ' ' && (t[0] == 'D' || t[0] == 'N')) t = t.Substring(2);
            int z = t.IndexOf(" (", StringComparison.Ordinal);
            return z > 0 ? t.Substring(0, z) : t;
        }

        private DateTime? DanNa(Point p)
        {
            if (p.Y < VisinaZaglavlja) return null;
            int n = BrojNedelja * 7;
            for (int i = 0; i < n; i++)
                if (Celija(ClientRectangle, i).Contains(p))
                {
                    DateTime d = PrviPrikaza.AddDays(i);
                    return d >= mesec && d < mesec.AddMonths(1) ? d : (DateTime?)null;
                }
            return null;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            DateTime? d = DanNa(e.Location);
            if (!d.HasValue) return;
            izabran = d;
            Invalidate();
            if (DanIzabran != null) DanIzabran(d.Value);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            DateTime? d = DanNa(e.Location);
            if (d.HasValue && DvoklikDana != null) DvoklikDana(d.Value);
        }

        protected override bool IsInputKey(Keys k)
        {
            Keys b = k & Keys.KeyCode;
            return b == Keys.Left || b == Keys.Right || b == Keys.Up || b == Keys.Down || base.IsInputKey(k);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            int korak = e.KeyCode == Keys.Left ? -1 : e.KeyCode == Keys.Right ? 1 : e.KeyCode == Keys.Up ? -7 : e.KeyCode == Keys.Down ? 7 : 0;
            if (korak == 0) return;
            DateTime d = (izabran ?? (danas >= mesec && danas < mesec.AddMonths(1) ? danas : mesec)).AddDays(korak);
            if (d < mesec || d >= mesec.AddMonths(1)) return;
            izabran = d;
            Invalidate();
            if (DanIzabran != null) DanIzabran(d);
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            DateTime? d = DanNa(e.Location);
            string t = null;
            CelijaPlana c;
            if (d.HasValue)
                t = dani.TryGetValue(d.Value, out c) ? PlanTurnusaPanel.OpisCelije(d.Value, c, false)
                                                     : d.Value.ToString("dddd dd.MM.yyyy.", Srpski) + "\nNema plana.";
            if (t == poslednjiOpis) return;
            poslednjiOpis = t;
            opis.SetToolTip(this, t ?? "");
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            poslednjiOpis = null;
            opis.SetToolTip(this, "");
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { opis.Dispose(); podebljan?.Dispose(); }   // Mali je deljen (Theme keš)
            base.Dispose(disposing);
        }
    }
}
