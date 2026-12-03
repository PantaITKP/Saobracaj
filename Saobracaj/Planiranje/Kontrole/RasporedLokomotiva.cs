using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using Braincase.GanttChart;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Kontrole
{
    // Raspored lokomotiva na kontroli Braincase.GanttChart (github.com/jakesee/ganttchart, MIT, projekat GanttChart u rešenju).
    // Lokomotiva je grupa sa zbirnom trakom, a svaka njena traka (task, posao, servis) je poseban red ispod nje.
    // Ulaz je isti kao za GanttPanel. Samo prikaz: ugrađene komande biblioteke (pomeranje, deljenje, brisanje traka) su isključene.
    // Nazive lokomotiva ispisuje NaziviLokomotiva levo od gantograma, poravnate sa redovima; u gantogramu red lokomotive nema natpis.
    internal sealed class RasporedLokomotiva : Chart
    {
        private sealed class Stavka : Task
        {
            internal GanttRed Red;
            // Prazno za red lokomotive.
            internal GanttTraka Traka;
        }

        private static readonly string[] Dani = { "ned", "pon", "uto", "sre", "čet", "pet", "sub" };
        private static readonly string[] Meseci = { "januar", "februar", "mart", "april", "maj", "jun", "jul", "avgust", "septembar", "oktobar", "novembar", "decembar" };
        private static readonly Color Zuta = ColorTranslator.FromHtml("#E0A800");
        private static readonly Color Servis = ColorTranslator.FromHtml("#8A8078");
        private static readonly Color Dostupna = ColorTranslator.FromHtml("#DCEFE2");

        private readonly List<IDisposable> resursi = new List<IDisposable>();
        private readonly TaskFormat posao, potisak, zauzetost, nacrt, dostupnost, lokomotiva, slobodna;
        private readonly Pen konflikt;

        private readonly SolidBrush podlogaNatpisa = new SolidBrush(Color.FromArgb(225, Theme.Pozadina2));
        private readonly StringFormat jedanRed = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter, LineAlignment = StringAlignment.Center };

        private readonly List<Stavka> lokomotive = new List<Stavka>();
        private readonly List<Stavka> trakeStavke = new List<Stavka>();
        // Skupljene lokomotive ostaju skupljene posle osvežavanja.
        private readonly HashSet<int?> skupljene = new HashSet<int?>();
        private ProjectManager projekat;
        private DateTime od = DateTime.Today, doVreme = DateTime.Today.AddDays(7);
        // Leva ivica vidljivog dela (piksel sveta) sa poslednjeg crtanja; biblioteka je ne izlaže.
        private float vidljivoX;
        // Gornja ivica vidljivog dela i redovi lokomotiva sa poslednjeg crtanja, za levi panel sa nazivima.
        internal float VidljivoY { get; private set; }
        internal List<RedNaziva> Nazivi { get; } = new List<RedNaziva>();

        internal event Action<GanttTraka> DvoklikTraka;
        // Posle svakog crtanja gantograma (pomeranje, skupljanje, novi podaci).
        internal event Action Nacrtano;

        internal RasporedLokomotiva()
        {
            AutoScaleMode = AutoScaleMode.None;
            Font = Theme.Tekstualni(8.5f);
            HeaderOneHeight = Theme.Dp(24);
            HeaderTwoHeight = Theme.Dp(20);
            BarHeight = Theme.Dp(18);
            BarSpacing = Theme.Dp(24);
            MajorWidth = Theme.Dp(160);
            AllowTaskDragDrop = false;
            ShowRelations = false;
            ShowSlack = false;

            Brush providna = Cetka(Color.Transparent);
            Pen bezOkvira = Olovka(Color.Transparent);
            Brush tekst = Cetka(Theme.Tekst);
            Pen okvir = Olovka(Theme.Linija);
            Pen isprekidan = Olovka(Theme.Akcent, 1.5f);
            isprekidan.DashStyle = DashStyle.Dash;
            konflikt = Olovka(Zuta, 3f);
            var srafura = new HatchBrush(HatchStyle.WideUpwardDiagonal, Servis, Theme.Pozadina2);
            resursi.Add(srafura);
            Func<Brush, Pen, Brush, TaskFormat> f = (pozadina, ivica, slova) => new TaskFormat { BackFill = pozadina, Border = ivica, Color = slova, ForeFill = providna, SlackFill = providna };
            // Natpis je u traci (NatpisiTrake), pa na tamnim trakama piše belo.
            Brush belo = Cetka(Color.White);
            posao = f(Cetka(Theme.Akcent), okvir, belo);
            potisak = f(Cetka(Theme.Tamna), okvir, belo);
            zauzetost = f(srafura, okvir, Cetka(Theme.TekstSporedni));
            nacrt = f(Cetka(Theme.ObaveznoPodloga), isprekidan, Cetka(Theme.Primarna));
            dostupnost = f(Cetka(Dostupna), okvir, tekst);
            // Zbirnu traku (šipka sa uglovima) crta biblioteka; pozadina i okvir ostaju providni, osim žutog okvira preklapanja.
            lokomotiva = f(providna, bezOkvira, tekst);
            slobodna = f(providna, bezOkvira, Cetka(Theme.TekstSporedni));
            TaskFormat = posao;
            CriticalTaskFormat = posao;
            HeaderFormat = new HeaderFormat { Color = Cetka(Theme.TekstSporedni), Border = okvir, GradientLight = Theme.ZaglavljeTabele, GradientDark = Theme.ZaglavljeTabele };

            PaintTask += (s, e) => Oblikuj(e);
            PaintTimeline += (s, e) => Oznake(e);
            PaintOverlay += (s, e) => ZapamtiRedove(e);
        }

        private SolidBrush Cetka(Color c)
        {
            var b = new SolidBrush(c);
            resursi.Add(b);
            return b;
        }

        private Pen Olovka(Color c, float debljina = 1f)
        {
            var p = new Pen(c, debljina);
            resursi.Add(p);
            return p;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                resursi.ForEach(r => r.Dispose());
                podlogaNatpisa.Dispose();
                jedanRed.Dispose();
            }
            base.Dispose(disposing);
        }

        internal void Prikazi(DateTime pocetak, DateTime kraj, bool satno, IEnumerable<GanttRed> redovi, IEnumerable<GanttTraka> trake)
        {
            // Posle osvežavanja ili promene razmere prikaz ostaje na istom vremenu, ako je ono u novom periodu.
            DateTime levo = projekat != null ? od + GetSpan(vidljivoX) : pocetak;
            od = pocetak;
            doVreme = kraj;
            TimeResolution = satno ? TimeResolution.Hour : TimeResolution.Day;
            PodesiSirinu();
            TimeSpan period = doVreme - od;
            var p = new ProjectManager { Start = od, Now = DateTime.Now - od };
            List<GanttTraka> uPeriodu = trake.Where(t => t.Do > od && t.Od < doVreme).ToList();
            lokomotive.Clear();
            trakeStavke.Clear();
            ClearToolTips();
            foreach (GanttRed r in redovi)
            {
                string naziv = r.Naslov + (string.IsNullOrEmpty(r.Podnaslov) ? "" : " · " + r.Podnaslov);
                // Prazan naziv: biblioteka ne piše natpis uz red lokomotive, naziv je u levom panelu.
                var lok = new Stavka { Red = r, Name = string.Empty };
                p.Add(lok);
                lokomotive.Add(lok);
                List<GanttTraka> svoje = uPeriodu.Where(t => t.RedKljuc == r.Kljuc).OrderBy(t => t.Od).ToList();
                // Lokomotiva bez traka je običan red; biblioteka joj daje najmanje trajanje (30 min) na početku perioda.
                if (svoje.Count == 0) { p.SetEnd(lok, TimeSpan.Zero); continue; }
                foreach (GanttTraka t in svoje)
                {
                    // Natpis trake piše NatpisiTrake u samoj traci, pa biblioteka ne piše ništa desno od nje.
                    var s = new Stavka { Red = r, Traka = t, Name = string.Empty };
                    p.Add(s);
                    trakeStavke.Add(s);
                    p.Group(lok, s);
                    // Biblioteka ne crta pre početka projekta, pa se traka seče na period; prava vremena su u opisu.
                    p.SetStart(s, t.Od > od ? t.Od - od : TimeSpan.Zero);
                    p.SetEnd(s, t.Do < doVreme ? t.Do - od : period);
                    SetToolTip(s, r.Naslov + " · " + (t.Opis ?? t.Tekst));
                }
                int preklapanja = svoje.Count(t => t.Konflikt);
                SetToolTip(lok, naziv + "\nTraka u periodu: " + svoje.Count + (preklapanja > 0 ? "\nU preklapanju: " + preklapanja : "") + "\nDvoklik skuplja ili širi lokomotivu.");
                if (skupljene.Contains(r.Kljuc)) p.SetCollapse(lok, true);
            }
            projekat = p;
            Init(p);
            ScrollTo(levo > od && levo < doVreme ? levo : od);
            Invalidate();
        }

        // Period staje u širinu kad može; uži od najmanje kolone (sat ili dan) se pomera klizačem.
        private void PodesiSirinu()
        {
            bool satno = TimeResolution == TimeResolution.Hour;
            double jedinica = satno ? (doVreme - od).TotalHours : (doVreme - od).TotalDays;
            // Malo mesta desno za natpis uske trake na kraju perioda (natpisi su inače u trakama).
            int raspolozivo = ClientSize.Width - SystemInformation.VerticalScrollBarWidth - Theme.Dp(80);
            MinorWidth = Math.Max(Theme.Dp(satno ? 16 : 64), (int)(raspolozivo / Math.Max(1, jedinica)));
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            PodesiSirinu();
        }

        private void Oblikuj(TaskPaintEventArgs e)
        {
            var s = e.Task as Stavka;
            if (s == null) return;
            if (s.Traka == null)
            {
                bool grupa = projekat.IsGroup(s);
                TaskFormat l = grupa ? lokomotiva : slobodna;
                if (grupa && projekat.DirectMembersOf(s).OfType<Stavka>().Any(x => x.Traka.Konflikt)) l.Border = konflikt;
                e.Format = l;
                e.Font = Theme.Tekstualni(9f, true);
                return;
            }
            TaskFormat f = Format(s.Traka);
            if (s.Traka.Konflikt) f.Border = konflikt;
            e.Format = f;
        }

        private TaskFormat Format(GanttTraka t)
        {
            switch (t.Vrsta)
            {
                case VrstaTrake.DvostrukaVuca: return potisak;
                case VrstaTrake.Zauzetost: return zauzetost;
                case VrstaTrake.Nacrt:
                case VrstaTrake.BezLokomotive: return nacrt;
                case VrstaTrake.Dostupnost: return dostupnost;
                default: return posao;
            }
        }

        // Natpis trake (task, posao, servis...) u samoj traci, od leve ivice njenog vidljivog dela.
        // Široka traka uža od natpisa ga skraćuje (…); kratka traka u koju natpis ne staje ima ga desno od sebe, kao ranije.
        private void NatpisiTrake(Graphics g)
        {
            float zaglavlje = HeaderOneHeight + HeaderTwoHeight;
            float desno = vidljivoX + ClientSize.Width - SystemInformation.VerticalScrollBarWidth;
            float razmak = Theme.Dp(4), siroka = Theme.Dp(120);
            foreach (Stavka s in trakeStavke)
            {
                int red;
                if (!TryGetRow(s, out red)) continue;
                // Isto kao Chart._GenerateModels (celobrojno deljenje), da se natpis poklopi sa trakom.
                float y = red * BarSpacing + zaglavlje + (BarSpacing - BarHeight) / 2;
                if (y < VidljivoY + zaglavlje || y > VidljivoY + ClientSize.Height) continue;
                float x = GetSpan(s.Start), kraj = x + GetSpan(s.Duration);
                float levo = Math.Max(x, vidljivoX), vidljivo = Math.Min(kraj, desno) - levo;
                if (kraj < vidljivoX) continue;
                TaskFormat f = Format(s.Traka);
                string tekst = s.Traka.Tekst ?? "";
                SizeF v = g.MeasureString(tekst, Font, PointF.Empty, jedanRed);
                if (vidljivo >= v.Width + 2 * razmak || vidljivo >= siroka)
                {
                    var r = new RectangleF(levo + razmak, y, Math.Min(v.Width + 1, vidljivo - 2 * razmak), BarHeight);
                    // Šrafura (servis, namenska) je preživa za tekst, pa natpis dobija svetlu podlogu.
                    if (s.Traka.Vrsta == VrstaTrake.Zauzetost) g.FillRectangle(podlogaNatpisa, r.X - 2, y + 2, r.Width + 4, BarHeight - 4);
                    g.DrawString(tekst, Font, f.Color, r, jedanRed);
                }
                else if (kraj + razmak < desno)
                    g.DrawString(tekst, Font, s.Traka.Vrsta == VrstaTrake.Posao || s.Traka.Vrsta == VrstaTrake.DvostrukaVuca ? zauzetost.Color : f.Color,
                        new RectangleF(kraj + razmak, y, desno - kraj - razmak, BarHeight), jedanRed);
            }
        }

        // Oznake ose na srpskom: po satima čas i datum na ponoć, po danima dan i mesec.
        private void Oznake(TimelinePaintEventArgs e)
        {
            DateTime t = e.DateTime;
            bool prva = t == e.DateTimePrev;
            LabelFormat minor = e.Minor, major = e.Major;
            if (TimeResolution == TimeResolution.Hour)
            {
                minor.Text = t.Hour.ToString();
                major.Text = t.Hour == 0 || (prva && t.Hour <= 18) ? Dani[(int)t.DayOfWeek] + " " + t.ToString("dd.MM.yyyy") : "";
            }
            else
            {
                minor.Text = Dani[(int)t.DayOfWeek] + " " + t.ToString("dd.MM.");
                major.Text = t.Day == 1 || (prva && t.Day <= DateTime.DaysInMonth(t.Year, t.Month) - 2) ? Meseci[t.Month - 1] + " " + t.Year : "";
            }
            e.Minor = minor;
            e.Major = major;
        }

        // Pamti pomeraj i redove lokomotiva iz ovog crtanja, da levi panel nacrta nazive u istoj visini.
        private void ZapamtiRedove(ChartPaintEventArgs e)
        {
            using (Matrix m = e.Graphics.Transform) { vidljivoX = -m.OffsetX; VidljivoY = -m.OffsetY; }
            NatpisiTrake(e.Graphics);
            Nazivi.Clear();
            foreach (Stavka lok in lokomotive)
            {
                int red;
                if (!TryGetRow(lok, out red)) continue;
                bool grupa = projekat.IsGroup(lok);
                Nazivi.Add(new RedNaziva
                {
                    Red = lok.Red, Indeks = red, Grupa = grupa, Skupljena = lok.IsCollapsed,
                    Konflikt = grupa && projekat.DirectMembersOf(lok).OfType<Stavka>().Any(x => x.Traka.Konflikt)
                });
            }
            Nacrtano?.Invoke();
        }

        // Točkić nad levim panelom pomera redove gantograma.
        internal void Tockic(MouseEventArgs e) { OnMouseWheel(e); }

        // Klik na naziv u levom panelu skuplja ili širi lokomotivu, kao dvoklik na njen red.
        internal void Prebaci(GanttRed r)
        {
            Stavka lok = lokomotive.FirstOrDefault(x => x.Red == r);
            if (lok == null || !projekat.IsGroup(lok)) return;
            projekat.SetCollapse(lok, !lok.IsCollapsed);
            if (lok.IsCollapsed) skupljene.Add(r.Kljuc);
            else skupljene.Remove(r.Kljuc);
            Invalidate();
        }

        // Klik u biblioteci bira traku, a srednji taster sa Shift/Alt dodaje ili briše traku; ovde se ništa od toga ne radi.
        protected override void OnTaskMouseClick(TaskMouseEventArgs e)
        {
        }

        protected override void OnTaskMouseDoubleClick(TaskMouseEventArgs e)
        {
            var s = e.Task as Stavka;
            if (s == null || e.Button != MouseButtons.Left) return;
            if (s.Traka != null)
            {
                DvoklikTraka?.Invoke(s.Traka);
                return;
            }
            Prebaci(s.Red);
        }
    }

    internal sealed class RedNaziva
    {
        internal GanttRed Red;
        // Red u gantogramu (0 = prvi ispod zaglavlja).
        internal int Indeks;
        internal bool Grupa, Skupljena, Konflikt;
    }

    // Levi panel uz RasporedLokomotiva: broj, serija i vuča svake lokomotive u visini njenog reda, van vidljivog dela gantograma.
    // Prati vertikalno pomeranje gantograma; točkić nad panelom pomera gantogram, klik na lokomotivu sa trakama je skuplja ili širi.
    internal sealed class NaziviLokomotiva : Control
    {
        private static readonly Color Zuta = ColorTranslator.FromHtml("#E0A800");
        private const TextFormatFlags Jedan = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;

        private readonly RasporedLokomotiva raspored;
        private readonly ToolTip savet = new ToolTip();
        private RedNaziva podMisem;

        internal NaziviLokomotiva(RasporedLokomotiva r)
        {
            raspored = r;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Width = Theme.Dp(240);
            BackColor = Theme.Pozadina;
            r.Nacrtano += Invalidate;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                raspored.Nacrtano -= Invalidate;
                savet.Dispose();
            }
            base.Dispose(disposing);
        }

        private int Zaglavlje => raspored.HeaderOneHeight + raspored.HeaderTwoHeight;

        private float Y(RedNaziva n) { return n.Indeks * raspored.BarSpacing + Zaglavlje - raspored.VidljivoY; }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            int zaglavlje = Zaglavlje, sirina = ClientSize.Width, h = raspored.BarSpacing;
            Font naslov = Theme.Tekstualni(9f, true), podnaslov = Theme.Tekstualni(8.5f);
            using (var linija = new Pen(Theme.Linija))
            using (var pozadinaZaglavlja = new SolidBrush(Theme.ZaglavljeTabele))
            using (var zuta = new SolidBrush(Zuta))
            {
                g.SetClip(new Rectangle(0, zaglavlje, sirina, Math.Max(0, ClientSize.Height - zaglavlje)));
                foreach (RedNaziva n in raspored.Nazivi)
                {
                    int y = (int)Y(n);
                    if (y + h < zaglavlje || y > ClientSize.Height) continue;
                    g.DrawLine(linija, 0, y, sirina, y);
                    if (n.Konflikt) g.FillRectangle(zuta, 0, y + 1, Theme.Dp(3), h - 1);
                    if (n.Grupa) TextRenderer.DrawText(g, n.Skupljena ? "▸" : "▾", naslov, new Rectangle(Theme.Dp(6), y, Theme.Dp(14), h), Theme.TekstSporedni, Jedan);
                    var r = new Rectangle(Theme.Dp(22), y, sirina - Theme.Dp(26), h);
                    TextRenderer.DrawText(g, n.Red.Naslov, naslov, r, n.Grupa ? Theme.Tekst : Theme.TekstSporedni, Jedan);
                    int w = TextRenderer.MeasureText(g, n.Red.Naslov, naslov, r.Size, Jedan).Width + Theme.Dp(6);
                    if (!string.IsNullOrEmpty(n.Red.Podnaslov) && w < r.Width)
                        TextRenderer.DrawText(g, n.Red.Podnaslov, podnaslov, new Rectangle(r.X + w, y, r.Width - w, h), Theme.TekstSporedni, Jedan);
                }
                g.ResetClip();
                g.FillRectangle(pozadinaZaglavlja, 0, 0, sirina, zaglavlje);
                g.DrawLine(linija, 0, zaglavlje - 1, sirina, zaglavlje - 1);
                TextRenderer.DrawText(g, "Lokomotiva", naslov, new Rectangle(Theme.Dp(8), 0, sirina - Theme.Dp(8), zaglavlje), Theme.TekstSporedni, Jedan);
                g.DrawLine(linija, sirina - 1, 0, sirina - 1, ClientSize.Height);
            }
        }

        private RedNaziva Na(int y)
        {
            if (y < Zaglavlje) return null;
            return raspored.Nazivi.FirstOrDefault(n => y >= Y(n) && y < Y(n) + raspored.BarSpacing);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            RedNaziva n = Na(e.Y);
            Cursor = n != null && n.Grupa ? Cursors.Hand : Cursors.Default;
            if (n == podMisem) return;
            podMisem = n;
            savet.SetToolTip(this, n == null ? null : n.Red.Naslov + (string.IsNullOrEmpty(n.Red.Podnaslov) ? "" : " · " + n.Red.Podnaslov)
                + (n.Grupa ? "\nKlik skuplja ili širi lokomotivu." : "\nBez traka u periodu."));
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            RedNaziva n = Na(e.Y);
            if (n != null && n.Grupa && e.Button == MouseButtons.Left) raspored.Prebaci(n.Red);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            raspored.Tockic(e);
        }
    }
}
