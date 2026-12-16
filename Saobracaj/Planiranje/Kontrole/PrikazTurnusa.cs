using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Kontrole
{
    // Jedan red dijagrama turnusa: izmišljena osoba („Osoba 1“ …) sa stavkama turnusa postavljenim u vreme.
    internal sealed class RedGantograma
    {
        internal string Naziv;
        internal string Desno;                                  // radni sati u periodu („48 h“)
        internal List<IntervalTurnusa> Intervali = new List<IntervalTurnusa>();
    }

    // Dijagram turnusa: vodoravna vremenska osa (datumi sa danom u nedelji, ispod sati), red = osoba.
    // Stil kao gantogram osoblja/taskova (GanttPanel): fontovi, boje i zaglavlje iz Theme. Crta se sama, bez spoljnih biblioteka;
    // intervale računa TurnusStavke, kontrola samo crta. Samo prikaz – ništa se ne čuva.
    internal sealed class PrikazTurnusa : Control
    {
        internal static readonly Color BojaD = ColorTranslator.FromHtml("#FFD966");     // dnevna – žuta
        internal static readonly Color BojaN = ColorTranslator.FromHtml("#1F3A68");     // noćna – tamnoplava
        internal static readonly Color BojaS = ColorTranslator.FromHtml("#A9D18E");     // slobodan – zelena
        internal static readonly Color BojaK = ColorTranslator.FromHtml("#BDD7EE");     // kod kuće – svetloplava
        internal static readonly Color BojaO = ColorTranslator.FromHtml("#BFBFBF");     // ostalo – siva
        internal static readonly Color BojaR = ColorTranslator.FromHtml("#F4B183");     // odmor iz noćne (OP_077) – svetlo narandžasta
        private static readonly Color BojaVikenda = ColorTranslator.FromHtml("#F4F1EE");
        private static readonly Color BojaSesti = ColorTranslator.FromHtml("#ECE7E5");
        private static readonly string[] Dani = { "ned", "pon", "uto", "sre", "čet", "pet", "sub" };

        private DateTime prviDan = DateTime.Today;
        private int brojDana = 7;
        private List<RedGantograma> redovi = new List<RedGantograma>();
        private int pomakY;
        private readonly VScrollBar klizac = new VScrollBar { Dock = DockStyle.Right, Visible = false };
        private readonly ToolTip opis = new ToolTip { InitialDelay = 300, ReshowDelay = 100 };
        private string poslednjiOpis;
        private Font podebljan;

        internal PrikazTurnusa()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Color.White;
            Font = Theme.Tekstualni(8.5f);
            Controls.Add(klizac);
            klizac.ValueChanged += (s, e) => { pomakY = klizac.Value; Invalidate(); };
        }

        private int SirinaNaziva { get { return Math.Min(Theme.Dp(240), Math.Max(Theme.Dp(120), ClientSize.Width / 4)); } }
        private int SirinaDesno { get { return Theme.Dp(64); } }
        private static int VisinaDatuma { get { return Theme.Dp(20); } }
        private static int VisinaZaglavlja { get { return Theme.Dp(38); } }
        private static int VisinaReda { get { return Theme.Dp(26); } }
        private Font Podebljan { get { return podebljan ?? (podebljan = new Font(Font, FontStyle.Bold)); } }

        internal void Postavi(DateTime prvi, int dana, IEnumerable<RedGantograma> lista)
        {
            prviDan = prvi.Date;
            brojDana = Math.Max(1, dana);
            redovi = lista == null ? new List<RedGantograma>() : lista.ToList();
            PodesiKlizac();
            Invalidate();
        }

        // Kvadrat boje tipa (tabele i legenda); smena po izboru (I): pola dnevna, pola noćna, šrafirano, isprekidan okvir.
        internal static void NacrtajKvadrat(Graphics g, Rectangle r, char tip, Color okvir)
        {
            if (tip != 'I')
            {
                using (var b = new SolidBrush(Boja(tip))) g.FillRectangle(b, r);
                using (var o = new Pen(okvir)) g.DrawRectangle(o, r);
                return;
            }
            using (var d = new SolidBrush(BojaD)) g.FillRectangle(d, r.Left, r.Top, r.Width / 2, r.Height);
            using (var n = new SolidBrush(BojaN)) g.FillRectangle(n, r.Left + r.Width / 2, r.Top, r.Width - r.Width / 2, r.Height);
            Srafiraj(g, r, BojaN);
            using (var o = new Pen(Theme.Tekst) { DashStyle = DashStyle.Dash }) g.DrawRectangle(o, r);
        }

        // Šrafura preko bloka smene po izboru (kontrast prema podlozi).
        private static void Srafiraj(Graphics g, RectangleF r, Color podloga)
        {
            Color linija = podloga.GetBrightness() < 0.45f ? Color.FromArgb(110, Color.White) : Color.FromArgb(90, Theme.Tekst);
            using (var h = new HatchBrush(HatchStyle.WideUpwardDiagonal, linija, Color.Transparent)) g.FillRectangle(h, r);
        }

        internal static Color Boja(char tip)
        {
            switch (tip)
            {
                case 'D': return BojaD;
                case 'N': return BojaN;
                case 'S': return BojaS;
                case 'K': return BojaK;
                case TurnusStavke.OdmorIzNocne: return BojaR;
                default: return BojaO;
            }
        }

        private static Color BojaTeksta(Color podloga)
        {
            return podloga.GetBrightness() < 0.45f ? Color.White : Theme.Tekst;
        }

        private void PodesiKlizac()
        {
            int sadrzaj = redovi.Count * VisinaReda;
            int vidljivo = Math.Max(1, ClientSize.Height - VisinaZaglavlja);
            if (sadrzaj <= vidljivo)
            {
                klizac.Visible = false;
                pomakY = 0;
                klizac.Value = 0;
                return;
            }
            klizac.Minimum = 0;
            klizac.LargeChange = vidljivo;
            klizac.SmallChange = VisinaReda;
            klizac.Maximum = sadrzaj - 1;
            int najvise = sadrzaj - vidljivo;
            if (pomakY > najvise) pomakY = najvise;
            klizac.Value = pomakY;
            klizac.Visible = true;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            PodesiKlizac();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (!klizac.Visible) { base.OnMouseWheel(e); return; }
            int najvise = klizac.Maximum - klizac.LargeChange + 1;
            klizac.Value = Math.Max(0, Math.Min(najvise, klizac.Value - Math.Sign(e.Delta) * VisinaReda * 2));
        }

        // Površina vremenske ose (desno od naziva, bez klizača).
        private Rectangle Osa()
        {
            int sirina = ClientSize.Width - (klizac.Visible ? klizac.Width : 0) - SirinaNaziva - Theme.Dp(2);
            return new Rectangle(SirinaNaziva, VisinaZaglavlja, Math.Max(1, sirina), Math.Max(1, ClientSize.Height - VisinaZaglavlja));
        }

        private float X(DateTime t, Rectangle osa)
        {
            double sati = (t - prviDan).TotalHours;
            sati = Math.Max(0, Math.Min(brojDana * 24.0, sati));
            return osa.Left + (float)(sati / (brojDana * 24.0) * osa.Width);
        }

        private DateTime Vreme(int x, Rectangle osa)
        {
            return prviDan.AddHours((x - osa.Left) / (double)osa.Width * brojDana * 24.0);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            Rectangle osa = Osa();
            float poSatu = osa.Width / (brojDana * 24f);
            DateTime kraj = prviDan.AddDays(brojDana);

            // Vikend: blago osenčeni dani, preko cele visine (i u zaglavlju).
            using (var vikend = new SolidBrush(BojaVikenda))
                for (int d = 0; d < brojDana; d++)
                {
                    DateTime dan = prviDan.AddDays(d);
                    if (dan.DayOfWeek != DayOfWeek.Saturday && dan.DayOfWeek != DayOfWeek.Sunday) continue;
                    float x1 = X(dan, osa), x2 = X(dan.AddDays(1), osa);
                    g.FillRectangle(vikend, x1, VisinaDatuma, x2 - x1, ClientSize.Height);
                }

            // Tanke linije na svakih 6 h (ispod blokova), ako ima mesta.
            if (poSatu * 6 >= Theme.Dp(5))
                using (var tanka = new Pen(BojaSesti))
                    for (int h = 6; h < brojDana * 24; h += 6)
                    {
                        if (h % 24 == 0) continue;
                        float x = osa.Left + h * poSatu;
                        g.DrawLine(tanka, x, VisinaDatuma, x, ClientSize.Height);
                    }

            // Redovi (ispod zakucanog zaglavlja).
            g.SetClip(new Rectangle(0, VisinaZaglavlja, ClientSize.Width, Math.Max(1, ClientSize.Height - VisinaZaglavlja)));
            int y = VisinaZaglavlja - pomakY;
            using (var linija = new Pen(Theme.Linija))
                foreach (RedGantograma r in redovi)
                {
                    if (y + VisinaReda >= VisinaZaglavlja && y <= ClientSize.Height)
                        NacrtajRed(g, r, y, osa, kraj, linija);
                    y += VisinaReda;
                }
            g.ResetClip();

            // Ponoć: deblja linija preko blokova (granica dana se vidi i kroz noćnu smenu).
            using (var ponoc = new Pen(Color.FromArgb(150, Theme.LinijaHover), Theme.Dp(2)))
                for (int d = 1; d < brojDana; d++)
                {
                    float x = X(prviDan.AddDays(d), osa);
                    g.DrawLine(ponoc, x, 0, x, ClientSize.Height);
                }

            NacrtajZaglavlje(g, osa, poSatu);
        }

        private void NacrtajRed(Graphics g, RedGantograma r, int y, Rectangle osa, DateTime kraj, Pen linija)
        {
            g.DrawLine(linija, 0, y + VisinaReda - 1, osa.Right, y + VisinaReda - 1);

            // Levo: naziv reda i (desno u koloni) radni sati.
            var naziv = new Rectangle(Theme.Dp(6), y, SirinaNaziva - SirinaDesno - Theme.Dp(8), VisinaReda);
            TextRenderer.DrawText(g, r.Naziv, Font, naziv, Theme.Tekst,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            if (!string.IsNullOrEmpty(r.Desno))
                TextRenderer.DrawText(g, r.Desno, Font, new Rectangle(SirinaNaziva - SirinaDesno - Theme.Dp(4), y, SirinaDesno, VisinaReda),
                    Theme.TekstSporedni, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

            int vrh = y + Theme.Dp(4), visina = VisinaReda - Theme.Dp(8);
            // Celi dani (slobodan, kod kuće) ispod, radne stavke preko njih.
            foreach (IntervalTurnusa i in r.Intervali.OrderBy(x => x.CeoDan ? 0 : 1))
            {
                if (i.Do <= prviDan || i.Od >= kraj) continue;
                float x1 = X(i.Od, osa), x2 = X(i.Do, osa);
                var blok = new RectangleF(x1 + 0.5f, vrh, Math.Max(1, x2 - x1 - 1), visina);
                Color boja = Boja(i.Tip);
                using (var b = new SolidBrush(boja)) g.FillRectangle(b, blok);
                // Smena po izboru: šrafirano, isprekidan okvir, oznaka „D/N“.
                if (i.Izbor)
                {
                    Srafiraj(g, blok, boja);
                    using (var o = new Pen(BojaTeksta(boja)) { DashStyle = DashStyle.Dash })
                        g.DrawRectangle(o, blok.X, blok.Y, Math.Max(1, blok.Width - 1), blok.Height - 1);
                }
                // U bloku vreme (07–19); ceo dan: tip („Slobodan“, „Kod kuće“).
                string tekst = i.CeoDan ? TurnusStavke.NazivTipa(i.Tip) : Sat(i.Od) + "–" + Sat(i.Do);
                // Uzak blok: kratka oznaka (odmor iz noćne = „ON“).
                if (i.CeoDan && !i.Izbor && blok.Width < TextRenderer.MeasureText(tekst, Font).Width + Theme.Dp(2)) tekst = TurnusStavke.Oznaka(i.Tip);
                if (i.Izbor && TextRenderer.MeasureText("D/N " + tekst, Font).Width + Theme.Dp(2) <= blok.Width) tekst = "D/N " + tekst;
                else if (i.Izbor) tekst = "D/N";
                if (blok.Width >= TextRenderer.MeasureText(tekst, Font).Width + Theme.Dp(2))
                    TextRenderer.DrawText(g, tekst, Font, Rectangle.Round(blok), BojaTeksta(boja),
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            }
        }

        private void NacrtajZaglavlje(Graphics g, Rectangle osa, float poSatu)
        {
            using (var pozadina = new SolidBrush(Theme.ZaglavljeTabele)) g.FillRectangle(pozadina, 0, 0, ClientSize.Width, VisinaZaglavlja);
            using (var vikend = new SolidBrush(Theme.Mesaj(Theme.ZaglavljeTabele, BojaVikenda, 1.0)))
            using (var danas = new SolidBrush(Theme.RozeNaBordo))
            using (var linija = new Pen(Theme.Linija))
            {
                TextRenderer.DrawText(g, Saobracaj.Lokalizacija.Jezik.T("Osoba"), Podebljan, new Rectangle(Theme.Dp(6), 0, SirinaNaziva, VisinaZaglavlja), Theme.TekstSporedni,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, Saobracaj.Lokalizacija.Jezik.T("Radni h"), Font, new Rectangle(SirinaNaziva - SirinaDesno - Theme.Dp(4), 0, SirinaDesno, VisinaZaglavlja), Theme.TekstSporedni,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter);

                float sirinaDana = poSatu * 24;
                for (int d = 0; d < brojDana; d++)
                {
                    DateTime dan = prviDan.AddDays(d);
                    var celija = new RectangleF(osa.Left + d * sirinaDana, 0, sirinaDana, VisinaDatuma);
                    if (dan == DateTime.Today) g.FillRectangle(danas, celija);
                    else if (dan.DayOfWeek == DayOfWeek.Saturday || dan.DayOfWeek == DayOfWeek.Sunday) g.FillRectangle(vikend, celija);
                    string tekst = Dani[(int)dan.DayOfWeek] + " " + dan.ToString("dd.MM.");
                    foreach (string t in new[] { tekst, dan.ToString("dd.MM."), dan.ToString("dd") })
                        if (TextRenderer.MeasureText(t, Podebljan).Width + Theme.Dp(2) <= sirinaDana) { tekst = t; break; }
                        else tekst = null;
                    if (tekst != null)
                        TextRenderer.DrawText(g, tekst, Podebljan, Rectangle.Round(celija), Theme.Tekst,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                }

                // Sati 00, 06, 12, 18 – samo kada ima mesta (kod 28 dana se vide samo datumi).
                int korak = poSatu * 6 >= TextRenderer.MeasureText("00", Font).Width + Theme.Dp(4) ? 6
                          : poSatu * 12 >= TextRenderer.MeasureText("00", Font).Width + Theme.Dp(4) ? 12 : 0;
                if (korak > 0)
                    for (int h = 0; h < brojDana * 24; h += korak)
                    {
                        float x = osa.Left + h * poSatu;
                        g.DrawLine(linija, x, VisinaZaglavlja - Theme.Dp(4), x, VisinaZaglavlja);
                        TextRenderer.DrawText(g, (h % 24).ToString("00"), Font, new Point((int)x + Theme.Dp(2), VisinaDatuma + Theme.Dp(1)), Theme.TekstSporedni,
                            TextFormatFlags.NoPadding);
                    }

                g.DrawLine(linija, 0, VisinaDatuma, ClientSize.Width, VisinaDatuma);
                g.DrawLine(linija, 0, VisinaZaglavlja, ClientSize.Width, VisinaZaglavlja);
                g.DrawLine(linija, SirinaNaziva - 1, 0, SirinaNaziva - 1, ClientSize.Height);
                using (var ponoc = new Pen(Theme.LinijaHover))
                    for (int d = 1; d < brojDana; d++)
                    {
                        float x = osa.Left + d * sirinaDana;
                        g.DrawLine(ponoc, x, 0, x, VisinaZaglavlja);
                    }
                g.DrawRectangle(linija, 0, 0, ClientSize.Width - 1 - (klizac.Visible ? klizac.Width : 0), ClientSize.Height - 1);
            }
        }

        private static string Sat(DateTime t)
        {
            return t.Minute == 0 ? t.ToString("HH") : t.ToString("HH:mm");
        }

        private static string Trenutak(DateTime t)
        {
            return Dani[(int)t.DayOfWeek] + " " + t.ToString("dd.MM. HH:mm");
        }

        private RedGantograma RedNa(int y)
        {
            if (y < VisinaZaglavlja) return null;
            int i = (y - VisinaZaglavlja + pomakY) / VisinaReda;
            return i >= 0 && i < redovi.Count ? redovi[i] : null;
        }

        // Opis pod mišem: stavka, tip, od–do sa datumom i trajanje.
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Rectangle osa = Osa();
            RedGantograma r = RedNa(e.Y);
            string tekst = null;
            if (r != null && e.X < SirinaNaziva)
                tekst = r.Naziv + (string.IsNullOrEmpty(r.Desno) ? "" : "\nRadni sati u periodu: " + r.Desno);
            else if (r != null && e.X >= osa.Left && e.X <= osa.Right)
            {
                DateTime t = Vreme(e.X, osa);
                // Radna stavka ima prednost nad celim danom ispod nje.
                IntervalTurnusa i = r.Intervali.Where(x => x.Od <= t && t < x.Do).OrderBy(x => x.CeoDan ? 1 : 0).FirstOrDefault();
                if (i != null)
                    tekst = r.Naziv + "\n" + i.RB + ". " + i.Naziv + " (" + TurnusStavke.NazivTipa(i.Izbor ? 'I' : i.Tip) + "): " + Trenutak(i.Od) + " – " + Trenutak(i.Do) +
                            (i.CeoDan ? "" : "\nTrajanje: " + TurnusStavke.Sati((decimal)(i.Do - i.Od).TotalHours) + " h") +
                            (i.Izbor ? "\nSmena po izboru, prikazana varijanta " + i.Varijanta + ".\n" + (i.Opis ?? "").Replace(" / ", "\n") : "");
            }
            if (tekst == poslednjiOpis) return;
            poslednjiOpis = tekst;
            opis.SetToolTip(this, tekst);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            poslednjiOpis = null;
            opis.SetToolTip(this, null);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { opis.Dispose(); podebljan?.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
