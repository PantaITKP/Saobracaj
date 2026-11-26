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
        private readonly SolidBrush pozadinaNatpisa = new SolidBrush(Color.FromArgb(235, Color.White));
        private readonly Pen okvirNatpisa = new Pen(Theme.Linija);
        private readonly SolidBrush tekstNatpisa = new SolidBrush(Theme.Tekst);

        private readonly List<Stavka> lokomotive = new List<Stavka>();
        // Skupljene lokomotive ostaju skupljene posle osvežavanja.
        private readonly HashSet<int?> skupljene = new HashSet<int?>();
        private ProjectManager projekat;
        private DateTime od = DateTime.Today, doVreme = DateTime.Today.AddDays(7);
        // Leva ivica vidljivog dela (piksel sveta) sa poslednjeg crtanja; biblioteka je ne izlaže.
        private float vidljivoX;

        internal event Action<GanttTraka> DvoklikTraka;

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
            posao = f(Cetka(Theme.Akcent), okvir, tekst);
            potisak = f(Cetka(Theme.Tamna), okvir, tekst);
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
            PaintOverlay += (s, e) => NatpisiLokomotiva(e);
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
                pozadinaNatpisa.Dispose();
                okvirNatpisa.Dispose();
                tekstNatpisa.Dispose();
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
            ClearToolTips();
            foreach (GanttRed r in redovi)
            {
                var lok = new Stavka { Red = r, Name = r.Naslov + (string.IsNullOrEmpty(r.Podnaslov) ? "" : " · " + r.Podnaslov) };
                p.Add(lok);
                lokomotive.Add(lok);
                List<GanttTraka> svoje = uPeriodu.Where(t => t.RedKljuc == r.Kljuc).OrderBy(t => t.Od).ToList();
                // Lokomotiva bez traka je običan red; biblioteka joj daje najmanje trajanje (30 min) na početku perioda.
                if (svoje.Count == 0) { p.SetEnd(lok, TimeSpan.Zero); continue; }
                foreach (GanttTraka t in svoje)
                {
                    var s = new Stavka { Red = r, Traka = t, Name = t.Tekst };
                    p.Add(s);
                    p.Group(lok, s);
                    // Biblioteka ne crta pre početka projekta, pa se traka seče na period; prava vremena su u opisu.
                    p.SetStart(s, t.Od > od ? t.Od - od : TimeSpan.Zero);
                    p.SetEnd(s, t.Do < doVreme ? t.Do - od : period);
                    SetToolTip(s, r.Naslov + " · " + (t.Opis ?? t.Tekst));
                }
                int preklapanja = svoje.Count(t => t.Konflikt);
                SetToolTip(lok, lok.Name + "\nTraka u periodu: " + svoje.Count + (preklapanja > 0 ? "\nU preklapanju: " + preklapanja : "") + "\nDvoklik skuplja ili širi lokomotivu.");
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
            int raspolozivo = ClientSize.Width - SystemInformation.VerticalScrollBarWidth - Theme.Dp(220);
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
            TaskFormat f;
            switch (s.Traka.Vrsta)
            {
                case VrstaTrake.DvostrukaVuca: f = potisak; break;
                case VrstaTrake.Zauzetost: f = zauzetost; break;
                case VrstaTrake.Nacrt:
                case VrstaTrake.BezLokomotive: f = nacrt; break;
                case VrstaTrake.Dostupnost: f = dostupnost; break;
                default: f = posao; break;
            }
            if (s.Traka.Konflikt) f.Border = konflikt;
            e.Format = f;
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

        // Biblioteka piše naziv desno od trake. Kad je taj naziv van vidljivog dela, broj lokomotive se ispiše uz levu ivicu.
        private void NatpisiLokomotiva(ChartPaintEventArgs e)
        {
            Graphics g = e.Graphics;
            float vx, vy;
            using (Matrix m = g.Transform) { vx = -m.OffsetX; vy = -m.OffsetY; }
            vidljivoX = vx;
            float vidljivo = ClientSize.Width - SystemInformation.VerticalScrollBarWidth;
            float zaglavlje = HeaderOneHeight + HeaderTwoHeight;
            Font f = Theme.Tekstualni(9f, true);
            foreach (Stavka lok in lokomotive)
            {
                int red;
                if (!TryGetRow(lok, out red)) continue;
                // Isto kao Chart._GenerateModels (celobrojno deljenje), da se natpis poklopi sa trakom.
                float y = red * BarSpacing + zaglavlje + (BarSpacing - BarHeight) / 2;
                if (y < vy + zaglavlje || y > vy + ClientSize.Height) continue;
                // Razmak natpisa od trake kao u Chart._DrawTasks.
                float naziv = GetSpan(lok.End) + Math.Min(MinorWidth / 2f, BarHeight / 2f) + 3f;
                if (naziv >= vx && naziv < vx + vidljivo - Theme.Dp(80)) continue;
                SizeF v = g.MeasureString(lok.Red.Naslov, f);
                var r = new RectangleF(vx + Theme.Dp(4), y, v.Width + Theme.Dp(8), BarHeight);
                g.FillRectangle(pozadinaNatpisa, r);
                g.DrawRectangle(okvirNatpisa, r.X, r.Y, r.Width, r.Height);
                g.DrawString(lok.Red.Naslov, f, tekstNatpisa, r.X + Theme.Dp(4), r.Y + (r.Height - v.Height) / 2f);
            }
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
            if (!projekat.IsGroup(s)) return;
            projekat.SetCollapse(s, !s.IsCollapsed);
            if (s.IsCollapsed) skupljene.Add(s.Red.Kljuc);
            else skupljene.Remove(s.Red.Kljuc);
            Invalidate();
        }
    }
}
