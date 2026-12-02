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

namespace Saobracaj.Planiranje.Forme
{
    // JOBS, desni klik „Izaberi rutu“: po pravcu alternativne rute kao na Google mapama (isti račun kao na ekranu Mreža i stanice),
    // od najkraće do najduže. Trase su iz reda vožnje koji koristi DispMain (TraseRepo.IzRedaVoznje).
    // Za svaku rutu se vidi spisak trasa, a deo rute bez trase je crven, uz poruku da za njega treba tražiti trasu.
    // Izabrana ruta se pamti na tasku pravca (TaskPravila.IzRute: stanice, pruge i trase rute); JOBS sa dva pravca bira dve rute.
    internal sealed class frmOPIzborRute : BaseForm
    {
        private const decimal RazlikaRuteKm = 20m;
        private const int NajviseRuta = 5;
        private static readonly Color BojaBezTrase = ColorTranslator.FromHtml("#C62828");
        private static readonly Color BojaTrase = ColorTranslator.FromHtml("#2F6B4F");

        private sealed class Pravac
        {
            internal int Broj;
            internal int PosaoID;
            internal string Relacija = "";
            internal DateTime? Prijem;
            internal decimal Bruto;
            // Razlog zbog kog se ruta ne može izabrati (nema ETD, task nije otvoren); null = može.
            internal string Napomena;
            internal List<KombinacijaTrasa> Rute = new List<KombinacijaTrasa>();
            internal Dictionary<int, string> Nazivi = new Dictionary<int, string>();
            internal List<TaskOP> Taskovi = new List<TaskOP>();
            internal int? Izbor;
            internal bool MozeIzbor { get { return Napomena == null && Rute.Count > 0; } }
        }

        private readonly int jobId;
        private readonly KontrolaMape mapa = new KontrolaMape { Dock = DockStyle.Fill };
        private readonly DataGridView tabRute = EkranOP.NovaTabela("RB", "BezKm");
        private readonly RichTextBox txtTrase = new RichTextBox { ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = Color.White, DetectUrls = false };
        private readonly Label lblPravac = new Label();
        private readonly Label lblIzbor = new Label();
        private readonly RadioButton rbPravac1 = new RadioButton { Text = "Pravac 1" };
        private readonly RadioButton rbPravac2 = new RadioButton { Text = "Pravac 2" };
        private readonly Button btnNapravi = new Button { Text = "Napravi taskove iz izabranih ruta" };
        private List<Pravac> pravci = new List<Pravac>();
        private Pravac tekuci;
        private bool punjenje;

        // Poruke o napravljenim taskovima, za ekran JOBS.
        internal List<string> Poruke { get; } = new List<string>();

        internal frmOPIzborRute(int jobId)
        {
            this.jobId = jobId;
            Text = "Izbor rute · posao " + jobId;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            PrimeniIzgled();
        }

        // ---------- Izgled ----------

        private static FlowLayoutPanel Traka(params Control[] stavke)
        {
            var t = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Padding = new Padding(0, Theme.Dp(2), 0, Theme.Dp(2)) };
            foreach (Control c in stavke)
            {
                if (c is Button)
                {
                    var b = (Button)c;
                    ThemeApplier.StilDugmeta(b, b == stavke[0] && b.Text.StartsWith("Napravi"));
                    b.Height = Theme.Dp(30);
                    b.Width = TextRenderer.MeasureText(b.Text, Theme.Tekstualni(9f, true)).Width + Theme.Dp(24);
                    b.Margin = new Padding(0, Theme.Dp(2), Theme.Dp(6), Theme.Dp(2));
                }
                else if (c is RadioButton)
                {
                    c.AutoSize = true;
                    c.Font = Theme.Tekstualni(9.5f, true);
                    c.ForeColor = Theme.Tekst;
                    c.Margin = new Padding(0, Theme.Dp(6), Theme.Dp(18), 0);
                }
                t.Controls.Add(c);
            }
            return t;
        }

        private static Label Naslov(string tekst)
        {
            return new Label { Text = tekst, Dock = DockStyle.Top, Height = Theme.Dp(24), Font = Theme.Tekstualni(10f, true), ForeColor = Theme.Tekst };
        }

        private void PrimeniIzgled()
        {
            var izgled = new IzgledForme(this, "Transport / Planiranje / JOBS", "Izbor rute · posao " + jobId, null);

            lblPravac.Dock = DockStyle.Top;
            lblPravac.Height = Theme.Dp(44);
            lblPravac.Font = Theme.Tekstualni(9f);
            lblPravac.ForeColor = Theme.TekstSporedni;
            lblPravac.Text = "Računam rute...";

            tabRute.SelectionChanged += (s, e) => RutaIzTabele();
            tabRute.DataBindingComplete += (s, e) =>
            {
                tabRute.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
                OznaciIzbor();
            };
            tabRute.CellFormatting += BojaRute;
            txtTrase.Font = Theme.Tekstualni(9.5f);

            var rute = new Panel { Dock = DockStyle.Fill, Padding = new Padding(Theme.Dp(8), Theme.Dp(4), Theme.Dp(8), Theme.Dp(4)) };
            tabRute.Dock = DockStyle.Fill;
            rute.Controls.Add(tabRute);
            rute.Controls.Add(Naslov("Rute (od najkraće do najduže)"));
            var trase = new Panel { Dock = DockStyle.Fill, Padding = new Padding(Theme.Dp(8), Theme.Dp(4), Theme.Dp(8), Theme.Dp(4)), BackColor = Color.White };
            txtTrase.Dock = DockStyle.Fill;
            trase.Controls.Add(txtTrase);
            trase.Controls.Add(Naslov("Trase izabrane rute"));
            var levoPodela = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterWidth = Theme.Dp(6), BackColor = Theme.Pozadina2 };
            levoPodela.Panel1.BackColor = Color.White;
            levoPodela.Panel2.BackColor = Color.White;
            levoPodela.Panel1.Controls.Add(rute);
            levoPodela.Panel2.Controls.Add(trase);

            lblIzbor.Dock = DockStyle.Top;
            lblIzbor.AutoSize = false;
            lblIzbor.Height = Theme.Dp(44);
            lblIzbor.Font = Theme.Tekstualni(9f, true);
            lblIzbor.ForeColor = Theme.Tekst;
            lblIzbor.Padding = new Padding(Theme.Dp(8), Theme.Dp(4), Theme.Dp(8), 0);
            btnNapravi.Click += (s, e) => { var _ = Napravi(); };
            FlowLayoutPanel dugmad = Traka(btnNapravi, EkranOP.Dugme("Otkaži", (s, e) => Close()));
            dugmad.Dock = DockStyle.Bottom;
            dugmad.Padding = new Padding(Theme.Dp(8), Theme.Dp(4), Theme.Dp(8), Theme.Dp(6));
            var dno = new Panel { Dock = DockStyle.Bottom, Height = Theme.Dp(96), BackColor = Theme.Pozadina };
            dno.Controls.Add(lblIzbor);
            dno.Controls.Add(dugmad);

            FlowLayoutPanel trakaPravca = Traka(rbPravac1, rbPravac2);
            trakaPravca.Padding = new Padding(Theme.Dp(8), Theme.Dp(4), Theme.Dp(8), 0);
            rbPravac1.CheckedChanged += (s, e) => { if (rbPravac1.Checked && !punjenje) IzaberiPravac(pravci.FirstOrDefault(p => p.Broj == 1)); };
            rbPravac2.CheckedChanged += (s, e) => { if (rbPravac2.Checked && !punjenje) IzaberiPravac(pravci.FirstOrDefault(p => p.Broj == 2)); };
            lblPravac.Padding = new Padding(Theme.Dp(8), Theme.Dp(2), Theme.Dp(8), 0);

            var levo = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };
            levo.Controls.Add(levoPodela);
            levo.Controls.Add(lblPravac);
            levo.Controls.Add(trakaPravca);
            levo.Controls.Add(dno);

            var podela = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, SplitterWidth = Theme.Dp(6), BackColor = Theme.Pozadina2 };
            podela.Panel1.Controls.Add(levo);
            podela.Panel2.Controls.Add(mapa);
            mapa.RutaIzabrana += RutaSaMape;

            Load += (s, e) => { var _ = Ucitaj(); };
            Shown += (s, e) =>
            {
                try
                {
                    podela.SplitterDistance = (int)(podela.Width * 0.44);
                    levoPodela.SplitterDistance = (int)(levoPodela.Height * 0.5);
                }
                catch (InvalidOperationException) { }
            };
            izgled.Zavrsi(podela, 1500, 900);
            // Ceo prostor ispod naslova: levo izbor, desno mapa.
            izgled.PrikaziDelove(false, true, 0);
        }

        // ---------- Učitavanje ----------

        private async Task Ucitaj()
        {
            int id = jobId;
            await EkranOP.Ucitaj(this, () => new { Stanice = StaniceRepo.Sve(false), Veze = StaniceRepo.Veze(), Pravci = PripremiPravce(id) }, d =>
            {
                pravci = d.Pravci;
                IskljuciSlojeveMape();
                mapa.Prikazi(d.Stanice, d.Veze);
                Pravac p1 = pravci.FirstOrDefault(p => p.Broj == 1), p2 = pravci.FirstOrDefault(p => p.Broj == 2);
                punjenje = true;
                try
                {
                    rbPravac1.Visible = p1 != null;
                    rbPravac2.Visible = p2 != null;
                    if (p1 != null) rbPravac1.Text = "Pravac 1: " + (p1.Relacija.Length > 0 ? p1.Relacija : "?");
                    if (p2 != null) rbPravac2.Text = "Pravac 2: " + (p2.Relacija.Length > 0 ? p2.Relacija : "?");
                }
                finally { punjenje = false; }
                Pravac prvi = pravci.FirstOrDefault(p => p.MozeIzbor) ?? p1;
                if (prvi == null) { lblPravac.Text = "Posao nema pravaca."; OsveziIzbor(); return; }
                if (prvi.Broj == 2) rbPravac2.Checked = true; else rbPravac1.Checked = true;
                if (tekuci == null) IzaberiPravac(prvi);
            });
            if (!IsDisposed && !mapa.Ucitana) mapa.PrikaziUcitavanje(false);
        }

        // Za izbor rute je dovoljna mreža; telegrami (zatvori) ostaju, da se vidi koja deonica je zatvorena.
        private void IskljuciSlojeveMape()
        {
            var iskljuci = new HashSet<string> { "Lokomotive", "Vozila", "Stanje na mreži", "Najave" };
            foreach (CheckBox c in SveKontrole(mapa).OfType<CheckBox>())
                if (iskljuci.Contains(c.Text)) c.Checked = false;
        }

        private static IEnumerable<Control> SveKontrole(Control roditelj)
        {
            foreach (Control c in roditelj.Controls)
            {
                yield return c;
                foreach (Control d in SveKontrole(c)) yield return d;
            }
        }

        // Van UI niti: pravci posla, njihovi taskovi i rute.
        private static List<Pravac> PripremiPravce(int jobId)
        {
            DataRow job = JobsRepo.Jedan(jobId);
            if (job == null) throw new InvalidOperationException("Posao " + jobId + " više ne postoji.");
            List<TaskOP> taskovi = TaskRepo.ZaNajavu(jobId, false);
            var konteksti = new Dictionary<DateTime, PlanKontekst>();
            var traseNaDan = new Dictionary<DateTime, List<TrasaZaRutu>>();
            var lista = new List<Pravac>();
            foreach (DataRow red in JobsRepo.Pravci(jobId).Rows)
            {
                var p = new Pravac { Broj = Convert.ToInt32(red["RBDeonice"]), PosaoID = Convert.ToInt32(red["ID"]) };
                lista.Add(p);
                p.Taskovi = taskovi.Where(t => t.Najave.Any(n => n.PosaoID == p.PosaoID)).ToList();
                PosaoPlan posao = PlanRepo.Posao(p.PosaoID);
                if (posao != null)
                {
                    p.Relacija = posao.Relacija;
                    p.Prijem = posao.Prijem;
                }
                if (posao == null) { p.Napomena = "Pravac nema ETD, pa se ruta ne može izračunati. Unesite ETD na JOBS-u."; continue; }
                if (!posao.PrijemID.HasValue || !posao.PredajaID.HasValue || posao.PrijemID == posao.PredajaID)
                {
                    p.Napomena = "Stanice pravca nisu povezane sa mrežom planiranja, pa ruta ne može da se izračuna.";
                    continue;
                }
                PlanKontekst k;
                if (!konteksti.TryGetValue(posao.Prijem.Date, out k)) konteksti[posao.Prijem.Date] = k = PlanRepo.Ucitaj(posao.Prijem.Date, posao.Prijem.Date.AddDays(7));
                List<TrasaZaRutu> trase;
                if (!traseNaDan.TryGetValue(posao.Prijem.Date, out trase))
                {
                    traseNaDan[posao.Prijem.Date] = trase = TraseRepo.IzRedaVoznje(posao.Prijem.Date);
                    if (!trase.Any(t => t.ID < 0)) throw new InvalidOperationException("Planer prvo treba da uveze red vožnje (isti red vožnje koristi DispMain).");
                }
                RezultatPosla r = PlanRacun.Izracunaj(k, posao);
                p.Bruto = r.Bruto;
                p.Nazivi = new Dictionary<int, string>(k.NaziviStanica);
                p.Rute = Rute(k, r, trase);
                TaskOP zakljucan = p.Taskovi.FirstOrDefault(t => !t.Otvoren);
                if (zakljucan != null)
                    p.Napomena = "Task " + zakljucan.ID + " je " + StatusTaska.Naziv(zakljucan.Status).ToLowerInvariant() + ": ruta se menja samo dok je task otvoren.";
                else if (p.Rute.Count == 0)
                    p.Napomena = "Između stanica pravca nema pruge.";
            }
            return lista;
        }

        // Alternativne rute kao na ekranu Mreža i stanice, sa najboljom kombinacijom trasa za svaku; lanac trasa preko mreže je ruta više.
        // Ista putanja se nudi jednom (bolja kombinacija trasa), a redosled je po km.
        private static List<KombinacijaTrasa> Rute(PlanKontekst k, RezultatPosla r, List<TrasaZaRutu> trase)
        {
            PosaoPlan p = r.Posao;
            var z = new ZahtevRute { OdID = p.PrijemID.Value, DoID = p.PredajaID.Value, DuzinaM = p.DuzinaM, Datum = p.Prijem.Date, BrojAlternativa = 3 };
            RuteSaZastojima rez = Rutiranje.IzracunajSaZastojima(k, z);
            Rutiranje.ZadrziRazlicite(k, rez, z, RazlikaRuteKm, NajviseRuta);
            List<KombinacijaTrasa> sve = KombinacijeTrasa.SaZastojima(k, rez, z, trase, r.Bruto > 0 ? r.Bruto : (decimal?)null);
            var poPutu = new List<KombinacijaTrasa>();
            var vidjeno = new HashSet<string>();
            foreach (KombinacijaTrasa x in sve)
                if (vidjeno.Add(string.Join(",", x.Ruta.Deonice.Select(d => d.VezaID)))) poPutu.Add(x);
            return poPutu.OrderBy(x => x.Ruta.Km).ThenBy(x => x.KmBezTrase).ToList();
        }

        // ---------- Prikaz ----------

        private void IzaberiPravac(Pravac p)
        {
            if (p == null) return;
            bool drugi = tekuci != p;
            tekuci = p;
            var t = new DataTable();
            t.Columns.Add("RB", typeof(int));
            t.Columns.Add("BezKm", typeof(decimal));
            foreach (string k in new[] { "Ruta", "Km", "Razlika km", "Trase", "Bez trase km", "Elektrifikacija", "Zastoji" }) t.Columns.Add(k);
            for (int i = 0; i < p.Rute.Count; i++)
            {
                KombinacijaTrasa x = p.Rute[i];
                int bez = x.Delovi.Count(d => d.Trasa == null);
                t.Rows.Add(i, x.KmBezTrase, NazivRute(x, i), x.Ruta.Km.ToString("N1"), i == 0 ? "" : (x.Ruta.Km - p.Rute[0].Ruta.Km).ToString("+#,0.0;-#,0.0"),
                    bez == 0 ? "sve trase (" + x.BrojTrasa + ")" : "TRAŽITI TRASU: " + bez + (bez == 1 ? " deo" : " dela") + (x.BrojTrasa > 0 ? " · trasa " + x.BrojTrasa : ""),
                    x.KmBezTrase.ToString("N1"), EkranOP.Elektrifikacija(x.Ruta), x.Ruta.Zastoji.Count == 0 ? "nema" : string.Join("; ", x.Ruta.Zastoji.Select(z => z.Tekst)));
            }
            punjenje = true;
            try { tabRute.DataSource = t; }
            finally { punjenje = false; }
            OznaciIzbor();

            var opis = new List<string>();
            opis.Add("Pravac " + p.Broj + (p.Relacija.Length > 0 ? ": " + p.Relacija : "") + (p.Prijem.HasValue ? " · ETD " + p.Prijem.Value.ToString("dd.MM.yyyy HH:mm") : "")
                + (p.Bruto > 0 ? " · bruto " + p.Bruto.ToString("#,##0.#") + " t" : "") + " · ruta: " + p.Rute.Count);
            if (p.Napomena != null) opis.Add(p.Napomena);
            else if (p.Taskovi.Count > 0) opis.Add("Pravac ima task " + string.Join(", ", p.Taskovi.Select(x => x.ID)) + ": izbor nove rute ga stornira i pravi nov task.");
            else opis.Add("Kliknite rutu u tabeli ili na mapi.");
            lblPravac.Text = string.Join(Environment.NewLine, opis);
            lblPravac.ForeColor = p.Napomena != null ? BojaBezTrase : Theme.TekstSporedni;
            PrikaziRutu(drugi);
        }

        private static string NazivRute(KombinacijaTrasa x, int i)
        {
            return "Ruta " + (i + 1) + (x.RutaRB.HasValue ? "" : " (lanac trasa)");
        }

        private void OznaciIzbor()
        {
            if (punjenje || tekuci == null) return;
            punjenje = true;
            try
            {
                tabRute.ClearSelection();
                if (!tekuci.Izbor.HasValue) return;
                foreach (DataGridViewRow red in tabRute.Rows)
                {
                    var v = red.DataBoundItem as DataRowView;
                    if (v == null || Convert.ToInt32(v["RB"]) != tekuci.Izbor.Value) continue;
                    red.Selected = true;
                    tabRute.CurrentCell = red.Cells.Cast<DataGridViewCell>().FirstOrDefault(c => c.Visible);
                    break;
                }
            }
            finally { punjenje = false; }
        }

        private void RutaIzTabele()
        {
            if (punjenje || tekuci == null || tabRute.SelectedRows.Count != 1) return;
            var v = tabRute.SelectedRows[0].DataBoundItem as DataRowView;
            if (v == null) return;
            Izaberi(Convert.ToInt32(v["RB"]));
        }

        // Klik na rutu na mapi: indeks je redni broj u listi ruta pravca (isti kao RB u tabeli).
        private void RutaSaMape(int indeks)
        {
            if (tekuci == null || indeks < 0 || indeks >= tekuci.Rute.Count) return;
            Izaberi(indeks);
        }

        private void Izaberi(int indeks)
        {
            if (!tekuci.MozeIzbor)
            {
                EkranOP.Poruka(this, tekuci.Napomena ?? "Za ovaj pravac nema rute.");
                OznaciIzbor();
                return;
            }
            tekuci.Izbor = indeks;
            OznaciIzbor();
            PrikaziRutu(false);
        }

        private void PrikaziRutu(bool zumiraj)
        {
            PrikaziTrase();
            CrtajNaMapi(zumiraj);
            OsveziIzbor();
        }

        // Spisak trasa izabrane rute; deo bez trase je crven, sa porukom da za njega treba tražiti trasu.
        private void PrikaziTrase()
        {
            txtTrase.Clear();
            Pravac p = tekuci;
            if (p == null) return;
            if (!p.Izbor.HasValue)
            {
                Red(p.Rute.Count == 0 ? (p.Napomena ?? "Nema rute.") : "Izaberite rutu u tabeli ili klikom na mapi.", Theme.TekstSporedni, false);
                return;
            }
            int i = p.Izbor.Value;
            KombinacijaTrasa x = p.Rute[i];
            Red(NazivRute(x, i) + " · " + x.Ruta.Km.ToString("N1") + " km" + (i > 0 ? " (" + (x.Ruta.Km - p.Rute[0].Ruta.Km).ToString("+#,0.0;-#,0.0") + " km od najkraće)" : " (najkraća)")
                + " · elektrifikacija: " + EkranOP.Elektrifikacija(x.Ruta), Theme.Tekst, true);
            Red("", Theme.Tekst, false);
            int rb = 0;
            foreach (DeoKombinacije d in x.Delovi)
            {
                rb++;
                string tekst = EkranOP.TekstDela(d, x.Ruta, p.Nazivi, false);
                if (d.Trasa != null) Red(rb + ". Trasa " + tekst + " · " + d.Km.ToString("N1") + " km", BojaTrase, false);
                else Red(rb + ". " + tekst + "  →  TRAŽITI TRASU za ovaj deo", BojaBezTrase, true);
            }
            int bez = x.Delovi.Count(d => d.Trasa == null);
            Red("", Theme.Tekst, false);
            if (bez == 0) Red("Za celu rutu postoje trase (" + x.BrojTrasa + ").", BojaTrase, true);
            else Red("Bez trase: " + bez + (bez == 1 ? " deo" : " dela") + ", ukupno " + x.KmBezTrase.ToString("N1") + " km. Za te delove zatražite trasu; na mapi su označeni sa „!“.", BojaBezTrase, true);
            if (x.NajmanjaMasa.HasValue || x.NajmanjaDuzina.HasValue)
                Red("Trase dozvoljavaju najviše " + (x.NajmanjaMasa.HasValue ? x.NajmanjaMasa.Value.ToString("#,##0.#") + " t" : "–")
                    + (x.NajmanjaDuzina.HasValue ? " i " + x.NajmanjaDuzina.Value.ToString("#,##0.#") + " m" : "") + ".", Theme.TekstSporedni, false);
            if (x.Ruta.Zastoji.Count > 0)
            {
                Red("", Theme.Tekst, false);
                Red("Zastoji (samo obaveštenje):", Theme.Tekst, true);
                foreach (ZastojRute z in x.Ruta.Zastoji) Red("• " + z.Tekst, Theme.TekstSporedni, false);
            }
            txtTrase.SelectionStart = 0;
            txtTrase.ScrollToCaret();
        }

        private void Red(string tekst, Color boja, bool podebljano)
        {
            txtTrase.SelectionStart = txtTrase.TextLength;
            txtTrase.SelectionLength = 0;
            txtTrase.SelectionColor = boja;
            txtTrase.SelectionFont = Theme.Tekstualni(9.5f, podebljano);
            txtTrase.AppendText(tekst + Environment.NewLine);
        }

        private void BojaRute(object sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0) return;
            string kolona = tabRute.Columns[e.ColumnIndex].Name;
            if (kolona != "Trase" && kolona != "Bez trase km") return;
            var v = tabRute.Rows[e.RowIndex].DataBoundItem as DataRowView;
            if (v == null) return;
            bool bez = Convert.ToDecimal(v["BezKm"]) > 0;
            e.CellStyle.ForeColor = bez ? BojaBezTrase : BojaTrase;
            e.CellStyle.SelectionForeColor = e.CellStyle.ForeColor;
            e.CellStyle.Font = Theme.Tekstualni(9f, true);
        }

        // Sve rute pravca sivoplavo, izabrana zeleno; krajevi pravca i delovi bez trase su označeni na stanicama.
        private void CrtajNaMapi(bool zumiraj)
        {
            Pravac p = tekuci;
            if (p == null || p.Rute.Count == 0)
            {
                NaMapi(() => mapa.CrtajAlternative(null, -1, false));
                NaMapi(() => mapa.CrtajRute(null, null, false));
                NaMapi(() => mapa.OznaciTacke(new List<Tuple<int, string, string>>()));
                return;
            }
            var alternative = p.Rute.Select((x, i) =>
            {
                decimal bez = x.KmBezTrase;
                string natpis = NazivRute(x, i) + " · " + x.Ruta.Km.ToString("N0") + " km" + (bez > 0 ? " · bez trase " + bez.ToString("N0") + " km" : " · sve trase");
                string opis = NazivRute(x, i) + ": " + x.Ruta.Km.ToString("N1") + " km, trasa " + x.BrojTrasa + (bez > 0 ? ", bez trase " + bez.ToString("N1") + " km" : "") + ". Klik bira rutu.";
                return Tuple.Create(natpis, opis, x.Ruta.Deonice.Select(d => d.VezaID).ToList());
            }).ToList();
            if (!p.Izbor.HasValue) NaMapi(() => mapa.CrtajRute(null, null, false));
            NaMapi(() => mapa.CrtajAlternative(alternative, p.Izbor ?? -1, zumiraj));

            KombinacijaTrasa prva = p.Rute[0];
            var tacke = new List<Tuple<int, string, string>>
            {
                Tuple.Create(prva.Ruta.Deonice[0].OdID, "Od", "#9B2030"),
                Tuple.Create(prva.Ruta.Deonice[prva.Ruta.Deonice.Count - 1].DoID, "Do", "#9B2030")
            };
            if (p.Izbor.HasValue)
                foreach (DeoKombinacije d in p.Rute[p.Izbor.Value].Delovi.Where(d => d.Trasa == null))
                {
                    tacke.Add(Tuple.Create(d.OdID, "!", "#C62828"));
                    tacke.Add(Tuple.Create(d.DoID, "!", "#C62828"));
                }
            NaMapi(() => mapa.OznaciTacke(tacke));
        }

        // Dok se stranica mape učitava, mapa baca InvalidCastException; crtež je zapamćen i ponavlja se kad se stranica učita.
        private static void NaMapi(Action crtanje)
        {
            try { crtanje(); }
            catch (InvalidCastException) { }
        }

        private void OsveziIzbor()
        {
            var redovi = new List<string>();
            foreach (Pravac p in pravci.OrderBy(x => x.Broj))
            {
                string stanje;
                if (p.Izbor.HasValue)
                {
                    KombinacijaTrasa x = p.Rute[p.Izbor.Value];
                    stanje = NazivRute(x, p.Izbor.Value) + " · " + x.Ruta.Km.ToString("N1") + " km" + (x.KmBezTrase > 0 ? " · bez trase " + x.KmBezTrase.ToString("N1") + " km" : " · sve trase");
                }
                else if (p.Napomena != null) stanje = p.Taskovi.Count > 0 ? "ostaje task " + string.Join(", ", p.Taskovi.Select(t => t.ID)) : "ne bira se";
                else if (p.Taskovi.Count > 0) stanje = "ostaje task " + string.Join(", ", p.Taskovi.Select(t => t.ID));
                else stanje = "ruta nije izabrana";
                redovi.Add("Pravac " + p.Broj + ": " + stanje);
            }
            lblIzbor.Text = string.Join(Environment.NewLine, redovi);
            btnNapravi.Enabled = pravci.Any(p => p.Izbor.HasValue);
        }

        // ---------- Pravljenje taskova ----------

        private string OpisRute(Pravac p, int i)
        {
            KombinacijaTrasa x = p.Rute[i];
            return NazivRute(x, i) + " (" + x.Ruta.Km.ToString("N1") + " km): " + string.Join(" → ", x.Delovi.Select(d => EkranOP.TekstDela(d, x.Ruta, p.Nazivi, true)));
        }

        // Pravac 2 kreće kad se završi task prvog pravca (kao ranije pri čuvanju JOBS-a). Svaki pravac je posebna transakcija.
        private async Task Napravi()
        {
            List<Pravac> bez = pravci.Where(p => p.MozeIzbor && !p.Izbor.HasValue && p.Taskovi.Count == 0).ToList();
            if (bez.Count > 0)
            {
                EkranOP.Poruka(this, "Izaberite rutu za " + string.Join(" i ", bez.Select(p => "pravac " + p.Broj)) + (pravci.Count > 1 ? ": posao sa dva pravca ima rutu za svaki pravac." : "."));
                IzaberiPravac(bez[0]);
                if (bez[0].Broj == 2) rbPravac2.Checked = true; else rbPravac1.Checked = true;
                return;
            }
            List<Pravac> izabrani = pravci.Where(p => p.Izbor.HasValue).ToList();
            if (izabrani.Count == 0) return;
            List<Pravac> storno = izabrani.Where(p => p.Taskovi.Count > 0).ToList();
            if (storno.Count > 0 && !EkranOP.Potvrdi(this, string.Join(Environment.NewLine, storno.Select(p => "Pravac " + p.Broj + ": task " + string.Join(", ", p.Taskovi.Select(t => t.ID)) + " biće storniran."))
                + Environment.NewLine + Environment.NewLine + "Napraviti nove taskove iz izabranih ruta?")) return;
            List<Pravac> lista = pravci.OrderBy(p => p.Broj).ToList();
            var izbor = lista.ToDictionary(p => p.Broj, p => p.Izbor.HasValue ? new { Komb = p.Rute[p.Izbor.Value], Opis = OpisRute(p, p.Izbor.Value) } : null);
            int id = jobId;
            btnNapravi.Enabled = false;
            await EkranOP.Ucitaj(this, () =>
            {
                var poruke = new List<string>();
                TaskOP prethodni = null;
                foreach (Pravac p in lista)
                {
                    var iz = izbor[p.Broj];
                    if (iz == null)
                    {
                        prethodni = p.Taskovi.OrderByDescending(t => t.Do ?? DateTime.MinValue).FirstOrDefault();
                        continue;
                    }
                    try
                    {
                        if (p.Broj > 1 && prethodni != null && prethodni.Do.HasValue) JobsRepo.PomeriPrijem(p.PosaoID, prethodni.Do.Value);
                        PosaoPlan posao = PlanRepo.Posao(p.PosaoID);
                        if (posao == null) throw new InvalidOperationException("pravac nema ETD.");
                        PlanKontekst k = PlanRepo.Ucitaj(posao.Prijem.Date, posao.Prijem.Date.AddDays(7));
                        RezultatPosla r = PlanRacun.Izracunaj(k, posao);
                        TaskOP novi = TaskPravila.IzRute(r, iz.Komb, iz.Opis);
                        int taskId = TaskRepo.Kreiraj(novi, p.Taskovi.Count > 0);
                        // Nov task nasleđuje „Aktivan za planiranje“ od taska koji zamenjuje.
                        if (p.Taskovi.Any(t => !t.AktivanPlan))
                        {
                            TaskOP upisan = TaskRepo.Jedan(taskId);
                            if (upisan != null) TaskRepo.PostaviAktivan(upisan, false);
                        }
                        JobsRepo.Zapisi(id, "RUTA","Pravac " + p.Broj + ": " + iz.Opis + " → task " + taskId + ".");
                        poruke.Add("Pravac " + p.Broj + ": task " + taskId + ", " + iz.Opis
                            + (iz.Komb.KmBezTrase > 0 ? Environment.NewLine + "   Bez trase " + iz.Komb.KmBezTrase.ToString("N1") + " km: zatražite trasu." : ""));
                        prethodni = TaskRepo.Jedan(taskId) ?? novi;
                    }
                    catch (Exception ex)
                    {
                        poruke.Add("Pravac " + p.Broj + ": task nije napravljen (" + ex.Message + ")");
                        prethodni = null;
                    }
                }
                return poruke;
            }, poruke =>
            {
                Poruke.AddRange(poruke);
                DialogResult = DialogResult.OK;
                Close();
            });
            if (!IsDisposed) btnNapravi.Enabled = pravci.Any(p => p.Izbor.HasValue);
        }
    }
}
