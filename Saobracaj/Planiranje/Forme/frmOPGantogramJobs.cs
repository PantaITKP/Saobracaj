using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Planiranje.Kontrole;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Tema;
using ContextMenuStrip = Saobracaj.Lokalizacija.PrevedeniMeni;

namespace Saobracaj.Planiranje.Forme
{
    // JOBS, dugme i desni klik „Gantogram taskova“: taskovi otvorenog JOBS-a i nezatvoreni taskovi ostalih JOBS-ova perioda, grupisani
    // po JOBS-u (filter „JOBS ▾“), u JOBS-u po pravcu i redosledu; rezi vožnja red iznad svog taska. Vremena po pravilu vremena (8.16):
    // ETA = (ATD, a bez njega ETD) + trajanje + kašnjenje u vožnji; sledeći otvoren task pravca bez ATD-a polazi kad prethodni stigne.
    // Prevučen otvoren task (bez ATD-a) dobija novi ETD, a niz pravca se preračunava (TaskRepo.SacuvajVremena).
    // Kašnjenje se unosi dugmetom ili desnim klikom (TaskRepo.UpisiKasnjenje, OP_070); šrafura na kraju trake je kašnjenje u vožnji.
    internal sealed class frmOPGantogramJobs : BaseForm
    {
        private static readonly Color BojaKasnjenja = ColorTranslator.FromHtml("#C62828");

        private readonly int jobId;
        private readonly GanttPanel gantt = new GanttPanel { Dock = DockStyle.Fill, UrediSmene = true, NaslovImena = "Task" };
        private readonly DataGridView tabKasnjenja = EkranOP.NovaTabela();
        private readonly CheckBox chkSati = new CheckBox { Text = "Po satima" };
        private readonly CheckBox chkPotvrda = new CheckBox { Text = "Potvrda pre upisa", Checked = true };
        private readonly Label lblStanje = new Label();
        private readonly Label lblKasnjenja = new Label { Text = "Uneta kašnjenja" };
        // Taskovi otvorenog JOBS-a (svi statusi) i nezatvoreni taskovi (otvoren, lansiran) ostalih JOBS-ova perioda,
        // poređani po JOBS-u (otvoreni prvi, ostali po prvom polasku), pa po pravcu i redosledu dela. Svaki se pomera i dobija kašnjenje.
        private List<TaskOP> taskovi = new List<TaskOP>();
        // Rezi vožnje: samo prikaz, red iznad taska zbog koga se vozi (prate svoj task, pravilo 8.17).
        private List<TaskOP> rezi = new List<TaskOP>();
        // Filter: JOBS-ovi koji se ne prikazuju.
        private readonly HashSet<int> skriveniJobs = new HashSet<int>();
        private readonly Button btnJobs = new Button { Text = "JOBS: svi ▾" };
        // Pravac (RBDeonice posla) i deo svog JOBS-a za svaki task.
        private readonly Dictionary<int, TaskNajavaDeo> deoTaska = new Dictionary<int, TaskNajavaDeo>();
        private Dictionary<int, int> pravacPosla = new Dictionary<int, int>();
        private Dictionary<int, string> nazivi;
        private int? izabranTask;
        private bool satiPostavljeni;
        // Pomeranja iz istog događaja tastature (strelice za više izabranih traka) upisuju se zajedno.
        private readonly Dictionary<int, DateTime> pomeranja = new Dictionary<int, DateTime>();

        internal bool Izmenjeno { get; private set; }

        internal frmOPGantogramJobs(int jobId)
        {
            this.jobId = jobId;
            Text = "Gantogram taskova · JOBS " + jobId;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            PrimeniIzgled();
        }

        private static FlowLayoutPanel Traka(params Control[] stavke)
        {
            var t = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Padding = new Padding(Theme.Dp(8), Theme.Dp(6), Theme.Dp(8), Theme.Dp(4)) };
            foreach (Control c in stavke)
            {
                var b = c as Button;
                if (b != null)
                {
                    ThemeApplier.StilDugmeta(b, b == stavke.OfType<Button>().First());
                    b.Height = Theme.Dp(30);
                    b.Width = TextRenderer.MeasureText(b.Text, Theme.Tekstualni(9f, true)).Width + Theme.Dp(24);
                    b.Margin = new Padding(0, Theme.Dp(2), Theme.Dp(6), Theme.Dp(2));
                }
                else if (c is Label)
                {
                    c.AutoSize = true;
                    c.Font = Theme.Tekstualni(9f, true);
                    c.ForeColor = Theme.TekstSporedni;
                    c.Margin = new Padding(Theme.Dp(6), Theme.Dp(9), Theme.Dp(6), 0);
                }
                else
                {
                    c.Font = Theme.Tekstualni(9.5f);
                    c.Margin = new Padding(0, Theme.Dp(8), Theme.Dp(10), 0);
                    var k = c as CheckBox;
                    if (k != null) k.AutoSize = true;
                }
                t.Controls.Add(c);
            }
            return t;
        }

        private void PrimeniIzgled()
        {
            var izgled = new IzgledForme(this, "Transport / Planiranje / JOBS", "Gantogram taskova · JOBS " + jobId, null);

            FlowLayoutPanel traka = Traka(
                EkranOP.Dugme("Kašnjenje…", (s, e) => { var _ = UnesiKasnjenje(IzabranTask()); }),
                EkranOP.Dugme("Vremena…", (s, e) => { var _ = Vremena(IzabranTask()); }),
                EkranOP.Dugme("Osveži", (s, e) => { var _ = Ucitaj(); }),
                EkranOP.Dugme("Zatvori", (s, e) => Close()),
                btnJobs, chkSati, chkPotvrda, lblStanje);
            chkSati.CheckedChanged += (s, e) => { if (satiPostavljeni) PrikaziGantogram(); };
            btnJobs.Click += (s, e) => FilterJobs();

            gantt.Kolone.Add(new GanttKolona { Naslov = "Status", Sirina = Theme.Dp(78) });
            gantt.Kolone.Add(new GanttKolona { Naslov = "ETD", Sirina = Theme.Dp(118) });
            gantt.Kolone.Add(new GanttKolona { Naslov = "ETA", Sirina = Theme.Dp(118) });
            gantt.Kolone.Add(new GanttKolona { Naslov = "Kašnj. · čeka", Sirina = Theme.Dp(104) });
            gantt.IzmenjenaTraka += (t, red, od, doV, kopija) => ZakaziPomeranje(t, od);
            gantt.ProveraVucenja = ProveraVucenja;
            // Izbor pomerljive trake je već postavljen pri pritisku; klik na traku koja se ne pomera javlja se posle ovoga.
            gantt.MouseUp += (s, e) => { GanttTraka z = gantt.Izabrane.FirstOrDefault(); if (z != null) izabranTask = z.ZapisID; };
            gantt.KlikTraka += t => izabranTask = t.ZapisID;
            gantt.DvoklikTraka += t => { izabranTask = t.ZapisID; var _ = Vremena(TaskPo(t.ZapisID)); };
            gantt.DesniKlikTraka += (t, p) => MeniTaska(TaskPo(t.ZapisID), p);

            var legenda = new Label
            {
                Dock = DockStyle.Bottom, Height = Theme.Dp(72), Padding = new Padding(Theme.Dp(10), Theme.Dp(3), Theme.Dp(10), 0),
                Font = Theme.Tekstualni(8.5f), ForeColor = Theme.TekstSporedni,
                Text = "Plavo: otvoren · tamnoplavo: lansiran · zeleno: završen · narandžasto: rezi vožnja (red iznad taska zbog koga se vozi) · isprekidano: nije aktivan za planiranje · šrafura: kašnjenje u vožnji · žut okvir: polazi pre dolaska prethodnog dela. "
                       + "Taskovi su po JOBS-u: otvoreni JOBS prvi (svi taskovi), pa nezatvoreni taskovi ostalih JOBS-ova perioda; „JOBS ▾“ bira koji se vide.\n" +
                       "Svaki otvoren task (bez ATD) se prevlači za novi ETD; dvoklik: vremena, desni klik ili „Kašnjenje…“: kašnjenje. Strelice ←/→ pomeraju izabrane za 15 min (Shift: dan, Alt pri vučenju: minut). Sledeći taskovi pravca polaze kad prethodni stigne, uz zapamćeno čekanje; ETD postavljen posle dolaska prethodnog pamti se kao čekanje."
            };

            lblKasnjenja.Dock = DockStyle.Top;
            lblKasnjenja.Height = Theme.Dp(22);
            lblKasnjenja.Padding = new Padding(Theme.Dp(6), Theme.Dp(4), 0, 0);
            lblKasnjenja.Font = Theme.Tekstualni(9f, true);
            lblKasnjenja.ForeColor = Theme.TekstSporedni;
            tabKasnjenja.Dock = DockStyle.Fill;
            tabKasnjenja.DataBindingComplete += (s, e) =>
            {
                tabKasnjenja.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells;
                foreach (string k in new[] { "ETD posle", "ETA posle", "Uneto" })
                    if (tabKasnjenja.Columns.Contains(k)) tabKasnjenja.Columns[k].DefaultCellStyle.Format = "dd.MM. HH:mm";
                if (tabKasnjenja.Columns.Contains("Razlog")) tabKasnjenja.Columns["Razlog"].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            };

            var podela = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterWidth = Theme.Dp(6), BackColor = Theme.Pozadina2 };
            podela.Panel1.BackColor = Color.White;
            podela.Panel2.BackColor = Color.White;
            podela.Panel1.Controls.Add(gantt);
            podela.Panel1.Controls.Add(legenda);
            podela.Panel2.Controls.Add(tabKasnjenja);
            podela.Panel2.Controls.Add(lblKasnjenja);
            podela.SizeChanged += (s, e) => { if (podela.Height > Theme.Dp(300)) podela.SplitterDistance = podela.Height - Theme.Dp(190); };

            var okvir = new Panel { BackColor = Color.White };
            okvir.Controls.Add(podela);
            okvir.Controls.Add(traka);

            Load += (s, e) => { var _ = Ucitaj(); };
            izgled.Zavrsi(okvir, 1500, 820);
            izgled.PrikaziDelove(false, true, 0);
        }

        // ---------- Čitanje i prikaz ----------

        private async Task Ucitaj()
        {
            int id = jobId;
            bool saNazivima = nazivi == null;
            await EkranOP.Ucitaj(this, () =>
            {
                List<TaskOP> svoji = TaskRepo.ZaNajavu(id, false).Where(t => !t.Rezija).ToList();
                // Ostali taskovi perioda ovog JOBS-a (sa danom pre i posle); rezi vožnje dolaze uz task zbog koga se voze.
                Tuple<DateTime, DateTime> p = PeriodZa(svoji.Where(t => t.Najave.Any(n => n.NajavaID == id)));
                var ids = new HashSet<int>(svoji.Select(t => t.ID));
                List<TaskOP> drugi = TaskRepo.ZaPeriod(p.Item1.Date.AddDays(-1), p.Item2.Date.AddDays(1), false)
                    .Where(t => !ids.Contains(t.ID) && (t.Status == StatusTaska.Otvoren || t.Status == StatusTaska.Lansiran)).ToList();
                List<int> poslovi = svoji.Concat(drugi).SelectMany(t => t.Najave).Where(n => n.PosaoID.HasValue).Select(n => n.PosaoID.Value).ToList();
                return new
                {
                    Svoji = svoji,
                    Drugi = drugi,
                    Pravci = JobsRepo.PravciPoslova(poslovi),
                    Nazivi = saNazivima ? JobsRepo.NaziviStanica() : null,
                    Kasnjenja = TaskRepo.KasnjenjaZaJobs(id)
                };
            }, d =>
            {
                if (d.Nazivi != null) nazivi = d.Nazivi;
                pravacPosla = d.Pravci;
                deoTaska.Clear();
                foreach (TaskOP t in d.Svoji)
                {
                    TaskNajavaDeo n = t.Najave.FirstOrDefault(x => x.NajavaID == id);
                    if (n != null) deoTaska[t.ID] = n;
                }
                foreach (TaskOP t in d.Drugi.Where(x => !x.Rezija && x.Najave.Count > 0)) deoTaska[t.ID] = t.Najave[0];
                rezi = d.Drugi.Where(x => x.Rezija).ToList();
                // Po JOBS-u: otvoreni JOBS prvi, ostali po prvom polasku; u JOBS-u po pravcu i redosledu dela.
                List<TaskOP> lista = d.Svoji.Concat(d.Drugi).Where(t => !t.Rezija && deoTaska.ContainsKey(t.ID)).ToList();
                Dictionary<int, DateTime> prvi = lista.GroupBy(Job).ToDictionary(g => g.Key, g => g.Min(t => t.Od ?? DateTime.MaxValue));
                taskovi = lista.OrderBy(t => Job(t) == id ? 0 : 1).ThenBy(t => prvi[Job(t)]).ThenBy(Job)
                    .ThenBy(Pravac).ThenBy(t => deoTaska[t.ID].KmOd).ThenBy(t => deoTaska[t.ID].RBDela).ThenBy(t => t.ID).ToList();
                skriveniJobs.RemoveWhere(j => !taskovi.Any(t => Job(t) == j));
                if (!satiPostavljeni)
                {
                    // Po satima kad taskovi staju u nekoliko dana; korisnik posle bira sam.
                    Tuple<DateTime, DateTime> p = Period();
                    chkSati.Checked = (p.Item2 - p.Item1).TotalDays <= 5;
                    satiPostavljeni = true;
                }
                PrikaziGantogram();
                tabKasnjenja.DataSource = d.Kasnjenja;
                lblKasnjenja.Text = d.Kasnjenja == null ? "Uneta kašnjenja · na bazi nije puštena skripta OP_070_TaskKasnjenje.sql (unos kašnjenja nije moguć)"
                    : "Uneta kašnjenja (JOBS " + jobId + ") · " + d.Kasnjenja.Rows.Count;
            });
        }

        // JOBS taska (deo svog JOBS-a; za task više najava prvi).
        private int Job(TaskOP t)
        {
            TaskNajavaDeo n;
            return deoTaska.TryGetValue(t.ID, out n) ? n.NajavaID : 0;
        }

        private int Pravac(TaskOP t)
        {
            TaskNajavaDeo n;
            int p;
            return deoTaska.TryGetValue(t.ID, out n) && n.PosaoID.HasValue && pravacPosla.TryGetValue(n.PosaoID.Value, out p) ? p : 9;
        }

        // Taskovi JOBS-ova koji nisu sakriveni filterom, redom kao na gantogramu.
        private List<TaskOP> Vidljivi()
        {
            return taskovi.Where(t => !skriveniJobs.Contains(Job(t))).ToList();
        }

        private List<TaskOP> ReziVidljivih(List<TaskOP> vidljivi)
        {
            var ids = new HashSet<int>(vidljivi.Select(t => t.ID));
            return rezi.Where(r => r.RezijaZaTaskID.HasValue && ids.Contains(r.RezijaZaTaskID.Value)).ToList();
        }

        private string Naziv(int stanica)
        {
            string n;
            return nazivi != null && nazivi.TryGetValue(stanica, out n) ? n : stanica.ToString();
        }

        private static string Vreme(DateTime? v)
        {
            return v.HasValue ? v.Value.ToString("dd.MM. HH:mm") : "–";
        }

        // Od sata pre prvog polaska do tri sata posle poslednjeg dolaska vidljivih taskova (i njihovih rezi vožnji); bez vremena danas i sutra.
        private Tuple<DateTime, DateTime> Period()
        {
            List<TaskOP> v = Vidljivi();
            return PeriodZa(v.Concat(ReziVidljivih(v)));
        }

        private static Tuple<DateTime, DateTime> PeriodZa(IEnumerable<TaskOP> lista)
        {
            List<TaskOP> sa = lista.Where(t => t.Od.HasValue).ToList();
            if (sa.Count == 0) return Tuple.Create(DateTime.Today, DateTime.Today.AddDays(2));
            DateTime od = sa.Min(t => t.Od.Value).AddHours(-1);
            DateTime doV = sa.Max(t => t.Do ?? t.Od.Value).AddHours(3);
            od = new DateTime(od.Year, od.Month, od.Day, od.Hour - od.Hour % 3, 0, 0);
            doV = new DateTime(doV.Year, doV.Month, doV.Day, doV.Hour, 0, 0).AddHours(1);
            if (doV - od < TimeSpan.FromHours(12)) doV = od.AddHours(12);
            return Tuple.Create(od, doV);
        }

        private void PrikaziGantogram()
        {
            Tuple<DateTime, DateTime> period = Period();
            bool satno = chkSati.Checked;
            DateTime od = satno ? period.Item1 : period.Item1.Date;
            DateTime doV = satno ? period.Item2 : period.Item2.Date.AddDays(1);
            var redovi = new List<GanttRed>();
            var trake = new List<GanttTraka>();
            List<TaskOP> vidljivi = Vidljivi();
            foreach (IGrouping<int, TaskOP> g in vidljivi.GroupBy(Job))
            {
                // Zaglavlje JOBS-a: relacija od prvog do poslednjeg dela i broj taskova.
                List<TaskOP> svoji = g.ToList();
                redovi.Add(new GanttRed
                {
                    Kljuc = null, Zbirni = true,
                    Naslov = "JOBS " + g.Key + (g.Key == jobId ? " (otvoren)" : "") + " · " + Naziv(svoji[0].OdID) + " – " + Naziv(svoji[svoji.Count - 1].DoID) + " · taskova: " + svoji.Count
                });
                foreach (TaskOP t in svoji)
                {
                    // Rezi vožnja lokomotive za ovaj task ide red iznad njega.
                    foreach (TaskOP r in rezi.Where(x => x.RezijaZaTaskID == t.ID).OrderBy(x => x.Od ?? DateTime.MaxValue))
                        DodajRezi(r, t, redovi, trake);
                    DodajTask(t, redovi, trake);
                }
            }
            gantt.Prikazi(od, doV, satno, redovi, trake);
            int jobs = taskovi.Select(Job).Distinct().Count(), vidljivihJobs = vidljivi.Select(Job).Distinct().Count();
            btnJobs.Text = "JOBS: " + (skriveniJobs.Count == 0 ? "svi (" + jobs + ")" : vidljivihJobs + " od " + jobs) + " ▾";
            btnJobs.Width = TextRenderer.MeasureText(btnJobs.Text, Theme.Tekstualni(9f, true)).Width + Theme.Dp(24);
            int kasne = vidljivi.Count(t => t.KasnjenjeMin > 0);
            int upoz = trake.Count(t => t.Konflikt);
            int reziVid = ReziVidljivih(vidljivi).Count;
            lblStanje.Text = "Taskova: " + vidljivi.Count + (reziVid > 0 ? " · rezi: " + reziVid : "") + (kasne > 0 ? " · kasni: " + kasne : "") + (upoz > 0 ? " · upozorenja: " + upoz : "")
                + (vidljivi.Any(t => !t.Od.HasValue) ? " · bez ETD: " + vidljivi.Count(t => !t.Od.HasValue) : "");
        }

        private string[] Vrednosti(TaskOP t)
        {
            return new[]
            {
                StatusTaska.Naziv(t.Status) + (t.AktivanPlan ? "" : " (neakt.)"),
                t.ATD.HasValue ? "ATD " + t.ATD.Value.ToString("dd.MM. HH:mm") : Vreme(t.ETD),
                t.ATA.HasValue ? "ATA " + t.ATA.Value.ToString("dd.MM. HH:mm") : Vreme(t.ETA),
                (t.KasnjenjeMin > 0 ? "+" + t.KasnjenjeMin + " min" : "") + (t.CekanjeMin > 0 ? (t.KasnjenjeMin > 0 ? " · " : "") + "čeka " + t.CekanjeMin : "")
            };
        }

        // Task bilo kog JOBS-a: pomera se (otvoren bez ATD-a), dvoklik vremena, desni klik kašnjenje.
        private void DodajTask(TaskOP t, List<GanttRed> redovi, List<GanttTraka> trake)
        {
            TaskNajavaDeo n = deoTaska[t.ID];
            redovi.Add(new GanttRed
            {
                Kljuc = t.ID,
                Naslov = "Task " + t.ID + " · P" + Pravac(t) + " · " + TaskPravila.Redosled(n.DeoRute, n.DelovaBruto, n.RBDela),
                Podnaslov = Naziv(t.OdID) + " – " + Naziv(t.DoID),
                Vrednosti = Vrednosti(t)
            });
            if (!t.Od.HasValue) return;
            DateTime kraj = t.Do ?? t.Od.Value.AddMinutes(TrajanjeUkupno(t));
            string upozorenje = TaskPravila.UpozorenjeVremena(t, taskovi);
            trake.Add(new GanttTraka
            {
                RedKljuc = t.ID,
                ZapisID = t.ID,
                Od = t.Od.Value,
                Do = kraj,
                Vrsta = !t.AktivanPlan ? VrstaTrake.Nacrt : t.Status == StatusTaska.Lansiran ? VrstaTrake.DvostrukaVuca
                    : t.Status == StatusTaska.Zavrsen ? VrstaTrake.Dostupnost : VrstaTrake.Posao,
                Boja = t.AktivanPlan ? (Color?)null : Theme.TekstSporedni,
                Konflikt = upozorenje != null,
                Pomerljiva = t.Otvoren && !t.ATD.HasValue,
                Tekst = (t.ATD.HasValue ? "ATD " : "ETD ") + t.Od.Value.ToString("HH:mm") + " → " + (t.ATA.HasValue ? "ATA " : "ETA ") + kraj.ToString("HH:mm")
                    + (t.KasnjenjeMin > 0 ? " (+" + t.KasnjenjeMin + ")" : "") + (t.Lokomotive.Count > 0 ? " · " + TaskRepo.OpisLokomotiva(t.Lokomotive) : ""),
                Opis = "JOBS " + Job(t) + "\n" + OpisTaska(t, kraj, upozorenje)
            });
            // Kašnjenje u vožnji: kraj trake, ispod nje (preklapanje ga spušta u drugu traku reda).
            if (t.KasnjenjeMin > 0 && !t.ATA.HasValue)
                trake.Add(new GanttTraka
                {
                    RedKljuc = t.ID,
                    ZapisID = t.ID,
                    Od = kraj.AddMinutes(-t.KasnjenjeMin),
                    Do = kraj,
                    Vrsta = VrstaTrake.Zauzetost,
                    Boja = BojaKasnjenja,
                    Tekst = "+" + t.KasnjenjeMin + " min",
                    Opis = "Task " + t.ID + ": kašnjenje u vožnji " + t.KasnjenjeMin + " min (ETA " + kraj.ToString("dd.MM. HH:mm") + ")."
                });
        }

        // Rezi vožnja: samo prikaz; prati polazak svog taska (pravilo 8.17), pa se pomera preko njega.
        private void DodajRezi(TaskOP t, TaskOP zbog, List<GanttRed> redovi, List<GanttTraka> trake)
        {
            redovi.Add(new GanttRed
            {
                Kljuc = t.ID,
                Naslov = "Task " + t.ID + " · Rezi vožnja za task " + zbog.ID,
                Podnaslov = Naziv(t.OdID) + " – " + Naziv(t.DoID),
                Vrednosti = Vrednosti(t)
            });
            if (!t.Od.HasValue) return;
            DateTime kraj = t.Do ?? t.Od.Value.AddMinutes(TrajanjeUkupno(t));
            trake.Add(new GanttTraka
            {
                RedKljuc = t.ID,
                Od = t.Od.Value,
                Do = kraj,
                Vrsta = t.AktivanPlan ? VrstaTrake.Posao : VrstaTrake.Nacrt,
                Boja = t.AktivanPlan ? RasporedLokomotiva.ReziVoznja : Theme.TekstSporedni,
                Tekst = "Rezi · " + (t.ATD.HasValue ? "ATD " : "ETD ") + t.Od.Value.ToString("HH:mm") + " → " + (t.ATA.HasValue ? "ATA " : "ETA ") + kraj.ToString("HH:mm")
                    + (t.Lokomotive.Count > 0 ? " · " + TaskRepo.OpisLokomotiva(t.Lokomotive) : ""),
                Opis = "Rezi vožnja: lokomotiva bez tereta do polazne stanice taska " + zbog.ID + "\n"
                    + OpisTaska(t, kraj, null).Replace("Prevucite za novi ETD; dvoklik: vremena; desni klik: kašnjenje.", "Pomera se sa taskom " + zbog.ID + ".")
                        .Replace("Dvoklik: vremena; desni klik: kašnjenje.", "Pomera se sa taskom " + zbog.ID + ".")
            });
        }

        // Filter JOBS-ova: meni sa čekiranjem (ostaje otvoren dok se biraju JOBS-ovi), „Svi“ i „Samo otvoreni“.
        private void FilterJobs()
        {
            var meni = new ContextMenuStrip();
            bool zadrzi = false;
            meni.Items.Add("Svi JOBS-ovi", null, (s, e) => { skriveniJobs.Clear(); PrikaziGantogram(); });
            meni.Items.Add("Samo JOBS " + jobId, null, (s, e) =>
            {
                skriveniJobs.Clear();
                foreach (int j in taskovi.Select(Job).Distinct().Where(j => j != jobId)) skriveniJobs.Add(j);
                PrikaziGantogram();
            });
            meni.Items.Add(new ToolStripSeparator());
            foreach (IGrouping<int, TaskOP> g in taskovi.GroupBy(Job))
            {
                List<TaskOP> svoji = g.ToList();
                int j = g.Key;
                var stavka = new ToolStripMenuItem("JOBS " + j + " · " + Naziv(svoji[0].OdID) + " – " + Naziv(svoji[svoji.Count - 1].DoID) + " · taskova: " + svoji.Count
                    + (svoji.Any(t => t.Od.HasValue) ? " · od " + svoji.Where(t => t.Od.HasValue).Min(t => t.Od.Value).ToString("dd.MM. HH:mm") : ""))
                {
                    Checked = !skriveniJobs.Contains(j), CheckOnClick = true, Tag = j
                };
                stavka.CheckedChanged += (s, e) =>
                {
                    if (stavka.Checked) skriveniJobs.Remove(j); else skriveniJobs.Add(j);
                    PrikaziGantogram();
                };
                meni.Items.Add(stavka);
            }
            meni.ItemClicked += (s, e) => zadrzi = e.ClickedItem.Tag is int;
            meni.Closing += (s, e) => { if (e.CloseReason == ToolStripDropDownCloseReason.ItemClicked && zadrzi) e.Cancel = true; };
            meni.Closed += (s, e) => BeginInvoke((Action)meni.Dispose);
            meni.Show(btnJobs, new Point(0, btnJobs.Height));
        }

        private string OpisTaska(TaskOP t, DateTime kraj, string upozorenje)
        {
            var s = new List<string>
            {
                "Task " + t.ID + " · " + StatusTaska.Naziv(t.Status) + " · " + Naziv(t.OdID) + " – " + Naziv(t.DoID) + " · " + t.Km.ToString("#,##0.0") + " km",
                "ETD " + Vreme(t.ETD) + " · ATD " + Vreme(t.ATD) + " · ETA " + Vreme(t.ETA) + " · ATA " + Vreme(t.ATA),
                "Trajanje " + TaskPravila.TekstTrajanja(t.TrajanjeMin) + (t.KasnjenjeMin > 0 ? " + kašnjenje " + t.KasnjenjeMin + " min" : "") + " · kraj " + kraj.ToString("dd.MM. HH:mm")
                    + (t.CekanjeMin > 0 ? " · čeka " + t.CekanjeMin + " min posle dolaska prethodnog" : "")
            };
            if (t.Lokomotive.Count > 0) s.Add("Lokomotive: " + TaskRepo.OpisLokomotiva(t.Lokomotive));
            if (upozorenje != null) s.Add(upozorenje);
            s.Add(t.Otvoren && !t.ATD.HasValue ? "Prevucite za novi ETD; dvoklik: vremena; desni klik: kašnjenje." : "Dvoklik: vremena; desni klik: kašnjenje.");
            return string.Join("\n", s);
        }

        private TaskOP TaskPo(int? id)
        {
            return id.HasValue ? taskovi.FirstOrDefault(t => t.ID == id.Value) : null;
        }

        // Poslednji task na koji je kliknuto (izbor trake, klik na traku koja se ne pomera, dvoklik ili desni klik).
        private TaskOP IzabranTask()
        {
            return TaskPo(izabranTask);
        }

        // Bez čitanja baze (poziva se tokom vučenja): trajanje upisano na tasku + kašnjenje u vožnji.
        private static int TrajanjeUkupno(TaskOP t)
        {
            return (t.TrajanjeMin ?? 0) + t.KasnjenjeMin;
        }

        // Prethodni task istog JOBS-a i pravca (redosled gantograma).
        private TaskOP Prethodni(TaskOP t)
        {
            int i = taskovi.IndexOf(t);
            return i > 0 && IstiNiz(taskovi[i - 1], t) ? taskovi[i - 1] : null;
        }

        private bool IstiNiz(TaskOP a, TaskOP b)
        {
            return Job(a) == Job(b) && Pravac(a) == Pravac(b);
        }

        private string ProveraVucenja(GanttTraka traka, int? red, DateTime od, DateTime doV)
        {
            TaskOP t = traka == null ? null : TaskPo(traka.ZapisID);
            if (t == null) return null;
            var s = new List<string> { "ETA " + od.AddMinutes(TrajanjeUkupno(t)).ToString("dd.MM. HH:mm") };
            TaskOP pre = Prethodni(t);
            DateTime? dolazak = pre == null ? null : pre.ATA ?? pre.ETA;
            if (dolazak.HasValue && od < dolazak.Value) s.Add("Polazi pre dolaska taska " + pre.ID + " (" + dolazak.Value.ToString("dd.MM. HH:mm") + ")");
            else if (dolazak.HasValue && od > dolazak.Value) s.Add("Čeka " + TaskPravila.Cekanje(od, dolazak) + " min posle dolaska taska " + pre.ID + " (pamti se)");
            int sledecih = taskovi.Skip(taskovi.IndexOf(t) + 1).TakeWhile(x => IstiNiz(x, t)).Count(x => x.Otvoren && !x.ATD.HasValue);
            if (sledecih > 0) s.Add("Pomera se i " + sledecih + " sledećih taskova pravca");
            return string.Join("\n", s);
        }

        // ---------- Pomeranje ETD-a ----------

        private void ZakaziPomeranje(GanttTraka traka, DateTime od)
        {
            TaskOP t = TaskPo(traka.ZapisID);
            if (t == null || EkranOP.UcitavaSe(this)) return;
            bool prvo = pomeranja.Count == 0;
            pomeranja[t.ID] = new DateTime(od.Year, od.Month, od.Day, od.Hour, od.Minute, 0);
            if (prvo) BeginInvoke((Action)(() => { var _ = Pomeri(); }));
        }

        private async Task Pomeri()
        {
            var lista = pomeranja.Select(p => new { T = TaskPo(p.Key), Etd = p.Value }).Where(p => p.T != null && p.T.ETD != p.Etd).ToList();
            pomeranja.Clear();
            if (lista.Count == 0) return;
            string tekst = string.Join("\n", lista.Select(p => "Task " + p.T.ID + ": ETD " + Vreme(p.T.ETD) + " → " + Vreme(p.Etd)
                + ", ETA " + p.Etd.AddMinutes(TrajanjeUkupno(p.T)).ToString("dd.MM. HH:mm")));
            if (chkPotvrda.Checked && !EkranOP.Potvrdi(this, tekst + "\n\nSledeći otvoreni taskovi pravca (bez ATD-a) polaze kad prethodni stigne, uz svoje čekanje; kasniji ETD od dolaska prethodnog pamti se kao čekanje. Upisati?"))
            {
                PrikaziGantogram();
                return;
            }
            // Svaki task se čita iznova: upis prethodnog u istom nizu menja i njegova vremena i RowVer.
            var ids = lista.OrderBy(p => taskovi.IndexOf(p.T)).Select(p => Tuple.Create(p.T.ID, p.Etd)).ToList();
            await Upisi(() =>
            {
                foreach (Tuple<int, DateTime> p in ids)
                {
                    TaskOP sveze = TaskRepo.Jedan(p.Item1);
                    if (sveze == null || !sveze.Otvoren || sveze.ATD.HasValue)
                        throw new InvalidOperationException("Task " + p.Item1 + " više nije otvoren bez ATD-a. Osvežite gantogram.");
                    TaskRepo.SacuvajVremena(sveze, p.Item2, sveze.ATD, sveze.ATA);
                }
            });
        }

        // Posle upisa se gantogram čita ponovo, pa se javlja koja radna mesta više ne prate vremena taskova (korisnik bira šta se pomera).
        private async Task Upisi(Action radnja)
        {
            bool uspeh = false;
            List<TaskOP> pre = taskovi;
            await EkranOP.Ucitaj(this, () => { radnja(); return true; }, _ => uspeh = true);
            if (uspeh) Izmenjeno = true;
            await Ucitaj();
            if (uspeh && !IsDisposed && await DijalogRadnaMesta.Ponudi(this, pre, taskovi)) await Ucitaj();
        }

        // ---------- Vremena i kašnjenje ----------

        private void MeniTaska(TaskOP t, Point p)
        {
            if (t == null) return;
            izabranTask = t.ID;
            var meni = new ContextMenuStrip();
            meni.Items.Add("Kašnjenje… (task " + t.ID + ")", null, (a, b) => { var _ = UnesiKasnjenje(t); });
            meni.Items.Add("Vremena (ETD / ATD / ATA)…", null, (a, b) => { var _ = Vremena(t); });
            meni.Closed += (a, b) => BeginInvoke((Action)meni.Dispose);
            meni.Show(gantt, p);
        }

        private static DateTimePicker DatumPrazno(MaliDijalog dlg, string natpis, DateTime? vrednost)
        {
            DateTimePicker d = dlg.Datum(natpis, vrednost ?? DateTime.Now, true);
            d.ShowCheckBox = true;
            d.Checked = vrednost.HasValue;
            return d;
        }

        private static DateTime? Vrednost(DateTimePicker d)
        {
            if (!d.Checked) return null;
            DateTime v = d.Value;
            return new DateTime(v.Year, v.Month, v.Day, v.Hour, v.Minute, 0);
        }

        // Isto kao „Vremena“ na ekranu Taskovi: ETA se ne unosi, računa se po pravilu.
        private async Task Vremena(TaskOP t)
        {
            if (t == null) { EkranOP.Poruka(this, "Izaberite task na gantogramu (klik na traku)."); return; }
            if (t.Status == StatusTaska.Storniran) { EkranOP.Poruka(this, "Storniran task se ne menja."); return; }
            DateTime? vEtd, vAtd, vAta;
            using (var dlg = new MaliDijalog("Vremena · task " + t.ID + " · ETA = ATD (ili ETD) + " + TaskPravila.TekstTrajanja(t.TrajanjeMin)
                + (t.KasnjenjeMin > 0 ? " + " + t.KasnjenjeMin + " min kašnjenja" : "")))
            {
                DateTimePicker etd = DatumPrazno(dlg, "ETD (planirani polazak)", t.ETD), atd = DatumPrazno(dlg, "ATD (stvarni polazak)", t.ATD),
                    ata = DatumPrazno(dlg, "ATA (stvarni dolazak, prenosi se u ETD sledećeg taska)", t.ATA);
                if (!dlg.Prikazi(this)) return;
                vEtd = Vrednost(etd);
                vAtd = Vrednost(atd);
                vAta = Vrednost(ata);
            }
            await Upisi(() => TaskRepo.SacuvajVremena(t, vEtd, vAtd, vAta));
        }

        private const string TekstPolazak = "Kasni polazak (pomera ETD)", TekstVoznja = "Kašnjenje u vožnji (pomera ETA)";

        private async Task UnesiKasnjenje(TaskOP pocetni)
        {
            // Svi otvoreni i lansirani taskovi prikazanih JOBS-ova.
            List<TaskOP> moguci = Vidljivi().Where(t => t.Status == StatusTaska.Otvoren || t.Status == StatusTaska.Lansiran).ToList();
            if (moguci.Count == 0) { EkranOP.Poruka(this, "Na gantogramu nema otvorenog ni lansiranog taska."); return; }
            if (pocetni == null || !moguci.Contains(pocetni)) pocetni = moguci.FirstOrDefault(t => t.Status == StatusTaska.Lansiran) ?? moguci[0];
            TaskOP task;
            string vrsta, razlog;
            int minuta;
            int? stanica;
            using (var dlg = new MaliDijalog("Kašnjenje taska"))
            {
                ComboBox cboTask = dlg.Izbor("Task", moguci.Select(t => "JOBS " + Job(t) + " · Task " + t.ID + " · " + Naziv(t.OdID) + " – " + Naziv(t.DoID) + " · " + StatusTaska.Naziv(t.Status)).ToArray());
                ComboBox cboVrsta = dlg.Izbor("Vrsta", TekstPolazak, TekstVoznja);
                TextBox txtMinuta = dlg.Tekst("Minuta (+ kasni, − ispravlja raniji unos)");
                ComboBox cboStanica = dlg.Izbor("Stanica (nije obavezno)");
                TextBox txtRazlog = dlg.Tekst("Razlog");
                txtRazlog.MaxLength = 200;
                Label lblPosle = dlg.Natpis("");
                lblPosle.ForeColor = Theme.TekstSporedni;
                var stanice = new List<int?>();
                Action posle = () =>
                {
                    TaskOP t = moguci[Math.Max(0, cboTask.SelectedIndex)];
                    int m;
                    if (!int.TryParse(txtMinuta.Text.Trim().Replace('−', '-'), out m) || m == 0) { lblPosle.Text = "Sada: ETD " + Vreme(t.ETD) + ", ETA " + Vreme(t.ETA) + "."; return; }
                    bool polazak = cboVrsta.SelectedIndex == 0;
                    DateTime? etd = polazak && t.ETD.HasValue ? t.ETD.Value.AddMinutes(m) : t.ETD;
                    DateTime? eta = TaskPravila.RacunajEta(etd, t.ATD, (t.TrajanjeMin ?? 0) + t.KasnjenjeMin + (polazak ? 0 : m), t.ETA);
                    lblPosle.Text = "Posle: ETD " + Vreme(etd) + ", ETA " + Vreme(eta) + "; sledeći taskovi pravca polaze kad ovaj stigne.";
                };
                cboTask.SelectedIndexChanged += (s, e) =>
                {
                    TaskOP t = moguci[cboTask.SelectedIndex];
                    // Kasni polazak samo dok task nije krenuo.
                    cboVrsta.SelectedIndex = t.Otvoren && !t.ATD.HasValue ? 0 : 1;
                    cboStanica.Items.Clear();
                    stanice.Clear();
                    cboStanica.Items.Add("");
                    stanice.Add(null);
                    foreach (TaskStanica st in t.Stanice.GroupBy(x => x.StanicaID).Select(g => g.First()))
                    {
                        cboStanica.Items.Add(Naziv(st.StanicaID));
                        stanice.Add(st.StanicaID);
                    }
                    cboStanica.SelectedIndex = 0;
                    posle();
                };
                cboVrsta.SelectedIndexChanged += (s, e) => posle();
                txtMinuta.TextChanged += (s, e) => posle();
                cboTask.SelectedIndex = moguci.IndexOf(pocetni);
                if (!dlg.Prikazi(this)) return;
                task = moguci[cboTask.SelectedIndex];
                vrsta = cboVrsta.SelectedIndex == 0 ? TaskRepo.KasnjenjePolazak : TaskRepo.KasnjenjeVoznja;
                if (!int.TryParse(txtMinuta.Text.Trim().Replace('−', '-'), out minuta) || minuta == 0)
                {
                    EkranOP.Poruka(this, "Upišite broj minuta (ceo broj različit od 0).");
                    return;
                }
                stanica = cboStanica.SelectedIndex >= 0 && cboStanica.SelectedIndex < stanice.Count ? stanice[cboStanica.SelectedIndex] : null;
                razlog = txtRazlog.Text;
            }
            int id = task.ID;
            izabranTask = id;
            await Upisi(() =>
            {
                TaskOP sveze = TaskRepo.Jedan(id);
                if (sveze == null) throw new InvalidOperationException("Task " + id + " više ne postoji.");
                TaskRepo.UpisiKasnjenje(sveze, vrsta, minuta, stanica, razlog);
            });
        }
    }
}
