using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Forme
{
    public partial class frmOPTaskovi
    {
        private static readonly Color BojaStorno = ColorTranslator.FromHtml("#9AA0A6");
        private static readonly Color BojaUpozorenje = ColorTranslator.FromHtml("#8E1B2A");
        private static readonly Color BojaLansiran = ColorTranslator.FromHtml("#2A5878");
        private static readonly Color BojaZavrsen = ColorTranslator.FromHtml("#2F6B4F");
        private const string KolonaAktivan = "Aktivan za planiranje";

        // Naslov odeljka, pa trake i natpisi odozgo, a poslednja kontrola (tabela) popunjava ostatak.
        private static Control Odeljak(string naslov, params Control[] sadrzaj)
        {
            var p = new Panel { Dock = DockStyle.Fill, Padding = new Padding(Theme.Dp(6), Theme.Dp(2), Theme.Dp(6), Theme.Dp(4)) };
            for (int i = sadrzaj.Length - 1; i >= 0; i--)
            {
                if (i == sadrzaj.Length - 1) sadrzaj[i].Dock = DockStyle.Fill;
                else if (sadrzaj[i].Dock == DockStyle.None) sadrzaj[i].Dock = DockStyle.Top;
                p.Controls.Add(sadrzaj[i]);
            }
            p.Controls.Add(new Label { Text = naslov, Dock = DockStyle.Top, Height = Theme.Dp(22), Font = Theme.Tekstualni(10f, true), ForeColor = Theme.Tekst });
            return p;
        }

        private static Label Natpis(Label l, int visina)
        {
            l.Dock = DockStyle.Top;
            l.Height = Theme.Dp(visina);
            l.ForeColor = Theme.TekstSporedni;
            l.Font = Theme.Tekstualni(9f);
            return l;
        }

        // Uska traka u jednom redu (prelazi u novi red samo kad nema mesta): polja, čekiranja, tekst i dugmad.
        private static FlowLayoutPanel Traka(params Control[] stavke)
        {
            var t = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Padding = new Padding(0, Theme.Dp(2), 0, Theme.Dp(2)) };
            foreach (Control c in stavke)
            {
                var b = c as Button;
                if (b != null)
                {
                    ThemeApplier.StilDugmeta(b, false);
                    b.Height = Theme.Dp(28);
                    b.Width = TextRenderer.MeasureText(b.Text, Theme.Tekstualni(9f, true)).Width + Theme.Dp(22);
                    b.Margin = new Padding(0, Theme.Dp(2), Theme.Dp(6), Theme.Dp(2));
                }
                else if (c is CheckBox)
                {
                    ThemeApplier.StilCheckBoxa((CheckBox)c);
                    c.AutoSize = true;
                    c.Margin = new Padding(Theme.Dp(10), Theme.Dp(7), Theme.Dp(4), 0);
                }
                else if (c is Label)
                {
                    c.AutoSize = true;
                    c.ForeColor = Theme.TekstSporedni;
                    c.Font = Theme.Tekstualni(9f);
                    c.Margin = new Padding(Theme.Dp(4), Theme.Dp(8), Theme.Dp(4), 0);
                }
                else
                {
                    c.Font = Theme.Tekstualni(9.5f);
                    c.Margin = new Padding(0, Theme.Dp(4), Theme.Dp(6), 0);
                }
                t.Controls.Add(c);
            }
            return t;
        }

        private static Label Oznaka(string tekst)
        {
            return new Label { Text = tekst, Font = Theme.Tekstualni(9f, true) };
        }

        // Podela zadržava odnos pri promeni veličine prozora, a korisnik može da pomeri granicu.
        private static SplitContainer Podela(Orientation smer, Control prvi, Control drugi, double udeo)
        {
            var s = new SplitContainer { Dock = DockStyle.Fill, Orientation = smer, SplitterWidth = Theme.Dp(6), BackColor = Theme.Pozadina2 };
            prvi.Dock = DockStyle.Fill;
            drugi.Dock = DockStyle.Fill;
            s.Panel1.BackColor = Theme.Pozadina;
            s.Panel2.BackColor = Theme.Pozadina;
            s.Panel1.Controls.Add(prvi);
            s.Panel2.Controls.Add(drugi);
            double odnos = udeo;
            bool postavljam = false;
            Func<int> ukupno = () => smer == Orientation.Vertical ? s.Width : s.Height;
            s.SizeChanged += (o, e) =>
            {
                int u = ukupno();
                if (u < Theme.Dp(120)) return;
                postavljam = true;
                try { s.SplitterDistance = Math.Max(Theme.Dp(40), Math.Min(u - Theme.Dp(40), (int)(u * odnos))); }
                catch (InvalidOperationException) { }
                postavljam = false;
            };
            s.SplitterMoved += (o, e) =>
            {
                int u = ukupno();
                if (!postavljam && u > 0) odnos = (double)s.SplitterDistance / u;
            };
            return s;
        }

        private void PrimeniNoviIzgled()
        {
            var izgled = new IzgledForme(this, "Transport / Planiranje", "Taskovi", null);
            izgled.Mreza.MaxKolona = 1;

            dtOd.Width = Theme.Dp(110);
            dtDo.Width = Theme.Dp(110);
            // Redosled stavki prati FilterTaskova.
            cboFilter.Items.AddRange(new object[] { "Svi", "Otvoreni", "Otvoreni danas", "Kasne" });
            cboFilter.SelectedIndex = 0;
            cboFilter.Width = Theme.Dp(130);
            cboStatus.Items.Add("Svi statusi");
            foreach (string st in StatusiPretrage) cboStatus.Items.Add(StatusTaska.Naziv(st));
            cboStatus.SelectedIndex = 0;
            cboStatus.Width = Theme.Dp(120);
            FlowLayoutPanel zaglavlje = Traka(Oznaka("Od"), dtOd, Oznaka("Do"), dtDo,
                EkranOP.Dugme("Osveži", (s, e) => { var _ = Osvezi(); }),
                chkStorno, Oznaka("Prikaz"), cboFilter, Oznaka("Status"), cboStatus, lblStanje,
                EkranOP.Dugme("Gantogram lokomotiva", (s, e) => OtvoriGantogram(frmOPGanttTaskova.Vrsta.Lokomotive)),
                EkranOP.Dugme("Lokomotive za planiranje", (s, e) => OtvoriLokomotive()),
                EkranOP.Dugme("Gantogram osoblja", (s, e) => OtvoriGantogram(frmOPGanttTaskova.Vrsta.Osoblje)));
            zaglavlje.Padding = new Padding(Theme.Dp(8), Theme.Dp(4), Theme.Dp(8), Theme.Dp(4));
            cboFilter.SelectedIndexChanged += (s, e) => { if (taskovi != null) PrikaziTaskove(); };
            // Stornirani se čitaju iz baze samo uz „Prikaži stornirane“, pa ga izbor tog statusa uključuje.
            cboStatus.SelectedIndexChanged += (s, e) =>
            {
                if (IzabranStatus == StatusTaska.Storniran && !chkStorno.Checked) chkStorno.Checked = true;
                else if (taskovi != null) PrikaziTaskove();
            };
            chkStorno.CheckedChanged += (s, e) => { var _ = OsveziTaskove(); };

            EkranOP.StilKombinacija(tabRute);
            // Ponuda trasa je samo pregled; ruta se bira na tasku (dugme Izaberi rutu).
            lblRute.Dock = DockStyle.None;
            FlowLayoutPanel trakaRuta = Traka(lblRute);

            tabTaskovi.MultiSelect = true;
            tabTaskovi.SelectionChanged += (s, e) => PrikaziDetaljeTaska();
            tabTaskovi.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0 && !EkranOP.UcitavaSe(this)) { var _ = Vremena(); } };
            tabTaskovi.CellFormatting += BojaTaska;
            tabTaskovi.DataBindingComplete += (s, e) =>
            {
                tabTaskovi.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells;
                if (tabTaskovi.Columns.Contains("Ruta")) tabTaskovi.Columns["Ruta"].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
                if (tabTaskovi.Columns.Contains(KolonaAktivan))
                    tabTaskovi.Columns[KolonaAktivan].ToolTipText = "Klik menja: neaktivan task ne ulazi u gantograme i Ponudu osoblja, ne lansira se i ne dobija lokomotive ni osoblje.";
            };
            // Klik na čekiranje „Aktivan za planiranje“ menja polje na tasku.
            tabTaskovi.CellContentClick += (s, e) =>
            {
                if (e.RowIndex < 0 || tabTaskovi.Columns[e.ColumnIndex].Name != KolonaAktivan || EkranOP.UcitavaSe(this)) return;
                int id = Convert.ToInt32(tabTaskovi.Rows[e.RowIndex].Cells["Task"].Value);
                TaskOP t = taskovi.FirstOrDefault(x => x.ID == id);
                if (t == null) return;
                izaberiPosle = id;
                var _ = EkranOP.PromeniAktivanTask(this, t, () => { var __ = OsveziTaskove(); });
            };

            FlowLayoutPanel akcije = Traka(
                EkranOP.Dugme("Prikaži rutu", (s, e) => PrikaziRutu()),
                EkranOP.Dugme("Predloži split", (s, e) => { var _ = PredloziSplit(); }),
                EkranOP.Dugme("Spoji izabrane", (s, e) => { var _ = Spoji(); }),
                EkranOP.Dugme("Vremena", (s, e) => { var _ = Vremena(); }),
                EkranOP.Dugme("Lansiraj", (s, e) => { var _ = Lansiraj(); }),
                EkranOP.Dugme("Završi", (s, e) => { var _ = Zavrsi(); }),
                EkranOP.Dugme("Vrati u otvoren", (s, e) => { var _ = VratiUOtvoren(); }),
                EkranOP.Dugme("Storniraj", (s, e) => { var _ = Storniraj(); }));
            FlowLayoutPanel lok = Traka(
                EkranOP.Dugme("+ Vučna", (s, e) => { var _ = DodajLokomotivu(TaskLokomotiva.Vucna); }),
                EkranOP.Dugme("+ Potisak", (s, e) => { var _ = DodajLokomotivu(TaskLokomotiva.Potisak); }),
                EkranOP.Dugme("Kao vučna", (s, e) => { var _ = PostaviVucnu(); }),
                EkranOP.Dugme("Ukloni", (s, e) => { var _ = UkloniLokomotivu(); }));
            FlowLayoutPanel osoblje = Traka(
                EkranOP.Dugme("+ Radno mesto", (s, e) => { var _ = DodajMesto(); }),
                EkranOP.Dugme("Popuni radna mesta", (s, e) => { var _ = PopuniMesta(); }),
                EkranOP.Dugme("Izmeni", (s, e) => { var _ = IzmeniMesto(); }),
                EkranOP.Dugme("Ukloni", (s, e) => { var _ = UkloniMesto(); }),
                EkranOP.Dugme("Odaberi osoblje", (s, e) => OdaberiOsoblje()));
            tabOsoblje.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0 && !EkranOP.UcitavaSe(this)) { var _ = IzmeniMesto(); } };
            trakeAkcija.AddRange(new Control[] { akcije, lok, osoblje });
            PopuniSirinu(tabLokomotive);
            PopuniSirinu(tabOsoblje);
            // Stanice imaju i podatke pruge po deonici, pa kolone prate sadržaj, a tabela se pomera vodoravno.
            tabStanice.DataBindingComplete += (s, e) => tabStanice.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.AllCells;
            PopuniSirinu(tabTrase);
            tabTrase.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0) return;
                string kolona = tabTrase.Columns[e.ColumnIndex].Name;
                string v = Convert.ToString(e.Value);
                if ((kolona == "Bruto taska" || kolona == "Dužina taska") && v.StartsWith("PREKO")) e.CellStyle.ForeColor = BojaUpozorenje;
                else if (kolona == "Trasa" && v == "bez trase") e.CellStyle.ForeColor = BojaUpozorenje;
            };

            // Gore ponuda trasa za posao izabranog taska (preko cele širine), a ispod taskovi i detalji izabranog taska.
            Control trase = Odeljak("Ponuda trasa", trakaRuta, tabRute);
            Control listaTaskova = Odeljak("Taskovi", akcije, tabTaskovi);
            Natpis(lblTask, 34);
            lblTask.AutoEllipsis = true;
            lblTask.Padding = new Padding(Theme.Dp(6), Theme.Dp(4), Theme.Dp(6), 0);
            // Desno su delovi izabranog taska jedan ispod drugog, svaki po izboru korisnika; natpis izabranog taska je iznad svih.
            panelLokomotiva = Odeljak("Lokomotive taska", lok, tabLokomotive);
            panelOsoblja = Odeljak("Osoblje taska (radna mesta)", osoblje, tabOsoblje);
            delovi = new[]
            {
                Tuple.Create(chkPrikazLokomotiva, panelLokomotiva, 1f),
                Tuple.Create(chkPrikazOsoblja, panelOsoblja, 1f),
                Tuple.Create(chkPrikazRute, Odeljak("Ruta taska", okvirMape), 2f),
                Tuple.Create(chkPrikazTrasaTaska, Odeljak("Trase taska", tabTrase), 1f),
                Tuple.Create(chkPrikazStanica, Odeljak("Stanice rute taska", tabStanice), 1.4f)
            };
            // Delovi ostaju u svojim redovima (skriven ima visinu 0): mapa (WebBrowser) bi pri premeštanju izgubila učitanu stranicu.
            panelDelova = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = delovi.Length };
            panelDelova.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (int i = 0; i < delovi.Length; i++)
            {
                panelDelova.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));
                delovi[i].Item2.Margin = Padding.Empty;
                panelDelova.Controls.Add(delovi[i].Item2, 0, i);
            }
            var desno = new Panel { Dock = DockStyle.Fill };
            desno.Controls.Add(panelDelova);
            desno.Controls.Add(lblTask);
            SplitContainer dole = Podela(Orientation.Vertical, listaTaskova, desno, 0.62);
            SplitContainer sadrzaj = Podela(Orientation.Horizontal, trase, dole, 0.35);

            FlowLayoutPanel prikaz = Traka(Oznaka("Prikaži:"), chkPrikazTrasa, chkPrikazTaskova, chkPrikazLokomotiva, chkPrikazOsoblja, chkPrikazRute, chkPrikazTrasaTaska, chkPrikazStanica);
            prikaz.Padding = new Padding(Theme.Dp(8), 0, Theme.Dp(8), Theme.Dp(4));
            foreach (CheckBox c in new[] { chkPrikazTrasa, chkPrikazTaskova, chkPrikazLokomotiva, chkPrikazOsoblja, chkPrikazRute, chkPrikazTrasaTaska, chkPrikazStanica })
            {
                // Na početku su samo taskovi; ponuda trasa i delovi izabranog taska se uključuju po potrebi.
                c.Checked = c == chkPrikazTaskova;
                CheckBox ovaj = c;
                c.CheckedChanged += (s, e) =>
                {
                    PrikaziDelove(ovaj, sadrzaj, dole);
                    if (ovaj == chkPrikazTrasa && ovaj.Checked) { posaoRuta = null; PrikaziRuteTaska(); }
                    if (ovaj == chkPrikazRute && ovaj.Checked) { var _ = PripremiMapu(); }
                };
            }
            PrikaziDelove(chkPrikazTaskova, sadrzaj, dole);

            var okvir = new Panel();
            okvir.Controls.Add(sadrzaj);
            okvir.Controls.Add(prikaz);
            okvir.Controls.Add(zaglavlje);

            Load += (s, e) => { var _ = PrvoOsvezavanje(); };
            izgled.Zavrsi(okvir, 1500, 900);
        }

        private readonly CheckBox chkPrikazTrasa = new CheckBox { Text = "Ponuda trasa" };
        private readonly CheckBox chkPrikazTaskova = new CheckBox { Text = "Taskovi" };
        private readonly CheckBox chkPrikazLokomotiva = new CheckBox { Text = "Lokomotive" };
        private readonly CheckBox chkPrikazOsoblja = new CheckBox { Text = "Osoblje" };
        private readonly CheckBox chkPrikazRute = new CheckBox { Text = "Ruta" };
        private readonly CheckBox chkPrikazTrasaTaska = new CheckBox { Text = "Trase" };
        private readonly CheckBox chkPrikazStanica = new CheckBox { Text = "Stanice na ruti" };
        private Control panelLokomotiva, panelOsoblja;
        // Delovi desno: čekiranje, panel i udeo visine kad je uključen.
        private Tuple<CheckBox, Control, float>[] delovi;
        private TableLayoutPanel panelDelova;

        // Sakriva i vraća delove ekrana; prostor sakrivenog dela preuzimaju ostali. Jedan deo uvek ostaje vidljiv.
        // Desni deo vidi se kad je uključen bar jedan deo izabranog taska (lokomotive, osoblje, ruta, trase, stanice).
        private void PrikaziDelove(CheckBox promenjen, SplitContainer sadrzaj, SplitContainer dole)
        {
            bool trase = chkPrikazTrasa.Checked, taskovi = chkPrikazTaskova.Checked;
            bool lok = delovi.Any(x => x.Item1.Checked);
            if (!trase && !taskovi && !lok)
            {
                promenjen.Checked = true;
                return;
            }
            panelDelova.SuspendLayout();
            for (int i = 0; i < delovi.Length; i++)
            {
                bool vidi = delovi[i].Item1.Checked;
                delovi[i].Item2.Visible = vidi;
                panelDelova.RowStyles[i] = vidi ? new RowStyle(SizeType.Percent, delovi[i].Item3 * 100) : new RowStyle(SizeType.Absolute, 0);
            }
            panelDelova.ResumeLayout(true);
            // SplitContainer ne dozvoljava da oba dela budu skrivena, zato se prvo otvara ono što ostaje.
            dole.Panel1Collapsed = false;
            dole.Panel2Collapsed = false;
            sadrzaj.Panel1Collapsed = false;
            sadrzaj.Panel2Collapsed = false;
            if (!taskovi && lok) dole.Panel1Collapsed = true;
            if (taskovi && !lok) dole.Panel2Collapsed = true;
            if (!trase) sadrzaj.Panel1Collapsed = true;
            if (!taskovi && !lok) sadrzaj.Panel2Collapsed = true;
        }

        private static void PopuniSirinu(DataGridView g)
        {
            g.DataBindingComplete += (s, e) => g.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        }

        // Storniran je siv, lansiran plav, završen zelen, a upozorenje o vremenu crveno.
        private void BojaTaska(object sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || !tabTaskovi.Columns.Contains("Status")) return;
            DataGridViewRow r = tabTaskovi.Rows[e.RowIndex];
            string status = Convert.ToString(r.Cells["Status"].Value);
            string kolona = tabTaskovi.Columns[e.ColumnIndex].Name;
            // Task koji nije aktivan za planiranje je siv, kao storniran.
            object aktivan = tabTaskovi.Columns.Contains(KolonaAktivan) ? r.Cells[KolonaAktivan].Value : null;
            if (aktivan is bool && !(bool)aktivan) { e.CellStyle.ForeColor = BojaStorno; e.CellStyle.BackColor = Theme.Pozadina; }
            if (status == StatusTaska.Naziv(StatusTaska.Storniran)) { e.CellStyle.ForeColor = BojaStorno; e.CellStyle.Font = Theme.Tekstualni(9f, false); }
            else if (kolona == "Upozorenje" && Convert.ToString(e.Value).Length > 0) e.CellStyle.ForeColor = BojaUpozorenje;
            else if (kolona == "Status" && status == StatusTaska.Naziv(StatusTaska.Lansiran)) e.CellStyle.ForeColor = BojaLansiran;
            else if (kolona == "Status" && status == StatusTaska.Naziv(StatusTaska.Zavrsen)) e.CellStyle.ForeColor = BojaZavrsen;
            if (kolona == "Redosled" || kolona == "Task") e.CellStyle.Font = Theme.Tekstualni(9f, true);
        }
    }
}
