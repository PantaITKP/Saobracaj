using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.TmpPlan;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Forme
{
    // Raspored forme tmpJOBS: traka, stanje, pa tabovi. Izgled je kao JOBS (ista tema, tabele i dugmad).
    public partial class frmTmpJobsPlan
    {
        private readonly ComboBox cboVerzija = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly NumericUpDown numDana = new NumericUpDown { Minimum = 1, Maximum = 120, Value = 15 };
        private readonly ComboBox cboPeriod = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown };
        private readonly TextBox txtTrazi = new TextBox();
        private readonly Label lblStanje = new Label { Text = "", AutoEllipsis = true };
        private readonly ProgressBar trakaNapretka = new ProgressBar { Visible = false };
        private readonly CheckBox chkLevo = new CheckBox { Text = "Lokomotive i posao", Checked = true };
        private readonly CheckBox chkVremena = new CheckBox { Text = "Prikaži vremena" };
        private readonly CheckBox chkOsoblje = new CheckBox { Text = "Osoblje u tekstu", Checked = true };
        private readonly TabControl tabovi = new TabControl { Dock = DockStyle.Fill };
        private readonly TabPage stranaPlan = new TabPage("Plan"), stranaProblemi = new TabPage("Problemi");
        private readonly DataGridView tabLok = SlobodnaTabela(), tabPoslovi = SlobodnaTabela(), tabProblemi = EkranOP.NovaTabela("RB", "Job", "Lok", "Red");
        private readonly PregledTekstaPlana tekstPlana = new PregledTekstaPlana { Dock = DockStyle.Fill };
        private readonly Label lblProblemi = new Label { Dock = DockStyle.Top };
        private readonly ToolTip savet = new ToolTip { AutoPopDelay = 20000 };
        private Button btnNapravi, btnPreracunaj, btnPonisti, btnPotvrdi, btnPrekini, btnZakljucaj, btnIzostavi;
        private Button[] dugmadIzmena;
        private SplitContainer podelaLevo, podelaDesno, podelaLok, podelaPoslovi;
        private readonly TekstSaMestima original = new TekstSaMestima { ReadOnly = true };
        private readonly Label lblOriginal = new Label { AutoEllipsis = true };
        private UredjivacReda[] karticePosla, karticeNajave;
        private Button btnOtvoriCim;
        private ToolStripItem stavkaOtvoriCim;
        private readonly Label lblZbir = new Label { AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
        private Panel panelKartica;
        private ContextMenuStrip meniTaska, meniLok;

        // Tabela koju forma puni red po red (redovi su izvedeni iz plana, bez izvora podataka).
        internal static DataGridView SlobodnaTabela()
        {
            var g = new DataGridView
            {
                AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false, ReadOnly = true, SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false,
                RowHeadersVisible = false, AutoGenerateColumns = false, Dock = DockStyle.Fill, ShowCellToolTips = true
            };
            ThemeApplier.StilTabele(g);
            g.RowTemplate.Height = Theme.Dp(25);
            typeof(DataGridView).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(g, true, null);
            return g;
        }

        internal static void Kolona(DataGridView g, string ime, string naslov, int sirina, bool puni = false)
        {
            var k = new DataGridViewTextBoxColumn { Name = ime, HeaderText = naslov, SortMode = DataGridViewColumnSortMode.NotSortable, Width = Theme.Dp(sirina), MinimumWidth = Theme.Dp(24) };
            if (puni) { k.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill; k.MinimumWidth = Theme.Dp(sirina); }
            g.Columns.Add(k);
        }

        internal static FlowLayoutPanel Traka(params Control[] stavke)
        {
            var t = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Padding = new Padding(Theme.Dp(6), Theme.Dp(3), Theme.Dp(6), Theme.Dp(3)) };
            foreach (Control c in stavke)
            {
                var b = c as Button;
                if (b != null)
                {
                    ThemeApplier.StilDugmeta(b, Equals(b.Tag, "glavno"));
                    b.Height = Theme.Dp(28);
                    b.Width = TextRenderer.MeasureText(b.Text, Theme.Tekstualni(9f, true)).Width + Theme.Dp(20);
                    b.Margin = new Padding(0, Theme.Dp(2), Theme.Dp(5), Theme.Dp(2));
                }
                else if (c is CheckBox)
                {
                    ThemeApplier.StilCheckBoxa((CheckBox)c);
                    c.AutoSize = true;
                    c.Margin = new Padding(Theme.Dp(4), Theme.Dp(6), Theme.Dp(8), 0);
                }
                else if (c is Label)
                {
                    c.AutoSize = true;
                    c.ForeColor = Theme.TekstSporedni;
                    c.Font = Theme.Tekstualni(9f);
                    c.Margin = new Padding(Theme.Dp(6), Theme.Dp(8), Theme.Dp(4), 0);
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

        internal static Control Odeljak(string naslov, Control vrh, Control sadrzaj)
        {
            var p = new Panel { Dock = DockStyle.Fill, Padding = new Padding(Theme.Dp(6), Theme.Dp(4), Theme.Dp(6), Theme.Dp(4)), BackColor = Color.White };
            sadrzaj.Dock = DockStyle.Fill;
            p.Controls.Add(sadrzaj);
            if (vrh != null) { vrh.Dock = DockStyle.Top; p.Controls.Add(vrh); }
            p.Controls.Add(new Label { Text = naslov, Dock = DockStyle.Top, Height = Theme.Dp(22), Font = Theme.Tekstualni(10f, true), ForeColor = Theme.Tekst });
            return p;
        }

        internal static Button Dugme(string tekst, Action klik, bool glavno = false)
        {
            Button b = EkranOP.Dugme(tekst, (s, e) => klik());
            if (glavno) b.Tag = "glavno";
            return b;
        }

        internal static SplitContainer Podela(Orientation o)
        {
            var p = new SplitContainer { Dock = DockStyle.Fill, Orientation = o, SplitterWidth = Theme.Dp(6), BackColor = Theme.Pozadina2 };
            p.Panel1.BackColor = p.Panel2.BackColor = Color.White;
            return p;
        }

        internal static void Postavi(SplitContainer s, int mesto)
        {
            int ukupno = s.Orientation == Orientation.Vertical ? s.Width : s.Height;
            if (ukupno > s.Panel1MinSize + s.Panel2MinSize + s.SplitterWidth) s.SplitterDistance = Math.Max(s.Panel1MinSize, Math.Min(ukupno - s.Panel2MinSize - s.SplitterWidth, mesto));
        }

        private void PrimeniNoviIzgled()
        {
            var izgled = new IzgledForme(this, "Transport / Planiranje", "tmpJOBS", null);

            btnNapravi = Dugme("Napravi plan", () => { var _ = izvor == IzvorPlana.Operatika ? ZalepiPlan() : NapraviPlan(); }, true);
            btnPreracunaj = Dugme("Preračunaj", () => { var _ = Preracunaj(); });
            btnPonisti = Dugme("Poništi izmenu", () => { var _ = PonistiIzmenu(); });
            btnPotvrdi = Dugme("Potvrdi plan", () => { var _ = Potvrdi(); });
            btnUporedi = Dugme("Uporedi sa planom operatike", () => { var _ = Uporedi(); });
            btnPrekini = Dugme("Prekini", () => { prekid = true; lblStanje.Text = "Prekidanje…"; });
            cboVerzija.Width = Theme.Dp(220);
            numDana.Width = Theme.Dp(52);
            txtTrazi.Width = Theme.Dp(130);
            cboPeriod.Width = Theme.Dp(66);
            cboPeriod.Items.AddRange(new object[] { "6 h", "12 h", "24 h" });
            cboPeriod.Text = "24 h";
            savet.SetToolTip(btnPreracunaj, "Isti taskovi, sveži podaci: vremena, osoblje i provere ponovo.");
            savet.SetToolTip(btnUporedi, "Iste najave i iste lokomotive kao u tekstu operatike: kako ih je rasporedio čovek, a kako bi ih rasporedio program.");
            savet.SetToolTip(txtTrazi, "ID posla, stanica, serija kola ili lokomotiva");
            FlowLayoutPanel traka = Traka(btnNapravi, btnPreracunaj, btnPonisti, cboVerzija, btnPotvrdi, Dugme("Kopiraj tekst", KopirajTekst), Dugme("Štampa / PDF", Stampaj), Dugme("Grafički prikaz", OtvoriGrafickiPrikaz), btnUporedi,
                new Label { Text = "Poslovi, dana unazad" }, numDana, new Label { Text = "Planiraj za" }, cboPeriod, new Label { Text = "Traži" }, txtTrazi);

            var stanje = new Panel { Dock = DockStyle.Top, Height = Theme.Dp(30), Padding = new Padding(Theme.Dp(8), Theme.Dp(2), Theme.Dp(8), Theme.Dp(2)) };
            lblStanje.Dock = DockStyle.Fill;
            lblStanje.TextAlign = ContentAlignment.MiddleLeft;
            lblStanje.Font = Theme.Tekstualni(9.5f);
            lblStanje.ForeColor = Theme.Tekst;
            trakaNapretka.Dock = DockStyle.Right;
            trakaNapretka.Width = Theme.Dp(220);
            ThemeApplier.StilDugmeta(btnPrekini, false);
            btnPrekini.Dock = DockStyle.Right;
            btnPrekini.Width = Theme.Dp(80);
            btnPrekini.Visible = false;
            stanje.Controls.Add(lblStanje);
            stanje.Controls.Add(trakaNapretka);
            stanje.Controls.Add(btnPrekini);

            NapraviTabPlan();
            NapraviTabProblemi();
            NapraviTaboveGrafike();
            NapraviTabPrevoz();
            tabovi.TabPages.AddRange(new[] { stranaPlan, stranaPrevoz, stranaMapa, stranaGantLok, stranaGantOsoblje, stranaGantAuto, stranaProblemi });
            foreach (TabPage t in tabovi.TabPages) t.BackColor = Color.White;
            ThemeApplier.TabeviNovogIzgleda(tabovi);

            numDana.ValueChanged += (s, e) => lblStanje.Text = "Nov period poslova važi od sledećeg „Napravi plan“.";
            cboVerzija.SelectionChangeCommitted += (s, e) => BeginInvoke(new Action(() => { var _ = PrikaziVerziju(); }));
            var kasni = new Timer { Interval = 300 };
            kasni.Tick += (s, e) => { kasni.Stop(); PrikaziTekst(); PrikaziPoslove(); };
            txtTrazi.TextChanged += (s, e) => { kasni.Stop(); kasni.Start(); };
            cboPeriod.TextChanged += (s, e) => { if (!punjenje) { kasniPeriod.Stop(); kasniPeriod.Start(); } };
            cboPeriod.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; PrimeniPeriod(); } };
            cboPeriod.SelectionChangeCommitted += (s, e) => BeginInvoke(new Action(PrimeniPeriod));
            cboPeriod.Leave += (s, e) => { if (kasniPeriod.Enabled) PrimeniPeriod(); if (!Period(cboPeriod.Text).HasValue) PostaviPeriod(periodH); };
            kasniPeriod.Tick += (s, e) => PrimeniPeriod();
            kasniLok.Tick += (s, e) => PrimeniPromeneLokomotiva();
            Disposed += (s, e) => { prekid = odbaci = true; kasni.Dispose(); kasniPeriod.Dispose(); kasniLok.Dispose(); telegramiSat.Dispose(); if (grafika != null && !grafika.IsDisposed) grafika.Close(); };

            var okvir = new Panel();
            okvir.Controls.Add(tabovi);
            NapraviTrakuTelegrama();
            okvir.Controls.Add(trakaTelegrama);
            okvir.Controls.Add(stanje);
            okvir.Controls.Add(traka);
            NapraviTrakuIzvora();
            okvir.Controls.Add(trakaIzvora);
            Load += (s, e) => { var _ = Otvori(); };
            izgled.Zavrsi(okvir, 1500, 900);
            izgled.PrikaziDelove(false, true, 0);
            OsveziDugmad();
        }

        // ---------- izvor plana ----------

        private readonly Panel trakaIzvora = new Panel { Dock = DockStyle.Top };
        private readonly Dictionary<string, Button> dugmadIzvora = new Dictionary<string, Button>();

        private void NapraviTrakuIzvora()
        {
            foreach (string i in IzvorPlana.Svi) { string x = i; dugmadIzvora[i] = Dugme(IzvorPlana.Naziv(i), () => { var _ = PromeniIzvor(x); }); }
            savet.SetToolTip(dugmadIzvora[IzvorPlana.Cim], "Poslovi agenta iz tmpJOBS.");
            savet.SetToolTip(dugmadIzvora[IzvorPlana.Najava], "Sve najave koje nisu krenule, bez prenosa u JOBS.");
            savet.SetToolTip(dugmadIzvora[IzvorPlana.Operatika], "Nalepljen tekst plana: lokomotive, vozovi i redosled iz teksta, a program dodaje osoblje, vremena i trase.");
            FlowLayoutPanel t = Traka(new Control[] { new Label { Text = "Izvor plana" } }.Concat(IzvorPlana.Svi.Select(i => (Control)dugmadIzvora[i])).ToArray());
            trakaIzvora.Height = Theme.Dp(38);
            t.Dock = DockStyle.Left;
            t.WrapContents = false;
            lblZbir.Dock = DockStyle.Fill;
            lblZbir.Font = Theme.Tekstualni(9f);
            lblZbir.ForeColor = Theme.TekstSporedni;
            trakaIzvora.Controls.Add(lblZbir);
            trakaIzvora.Controls.Add(t);
            PrikaziIzvor();
        }

        private void PrikaziIzvor()
        {
            foreach (KeyValuePair<string, Button> b in dugmadIzvora) ThemeApplier.StilDugmeta(b.Value, b.Key == izvor);
            // Forma Najava nema prikaz bez izmene, pa se najava ne otvara odavde: podaci su na karticama.
            btnOtvoriCim.Visible = stavkaOtvoriCim.Visible = izvor == IzvorPlana.Cim;
            btnUporedi.Visible = izvor != IzvorPlana.Cim;
            bool tekst = izvor == IzvorPlana.Operatika;
            btnNapravi.Text = tekst ? "Zalepi plan" : "Napravi plan";
            savet.SetToolTip(btnNapravi, tekst ? "Nalepiti tekst plana ili otvoriti poslednji, pregledati šta je program razumeo i napraviti novu verziju." : "Nova verzija plana iz trenutnih poslova; zaključani i ručni taskovi ostaju.");
            savet.SetToolTip(cboPeriod, tekst ? "Period je od početka plana do kraja poslednjeg zadatka iz teksta, najviše 48 h." : "Koliko sati se planira: izabrati ili upisati ceo broj od 1 do 48. Svaka izmena pravi novu verziju plana.");
            lblZbir.Text = "";
            RasporediKartice();
        }

        // ---------- telegrami posle pravljenja plana ----------

        // Provera na 5 minuta samo čita telegrame; plan se ne menja sam.
        private readonly Timer telegramiSat = new Timer { Interval = 5 * 60 * 1000 };
        private readonly Panel trakaTelegrama = new Panel { Dock = DockStyle.Top, Visible = false };
        private readonly Label lblTelegrami = new Label { Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
        private bool citamTelegrame;

        private void NapraviTrakuTelegrama()
        {
            trakaTelegrama.Height = Theme.Dp(34);
            trakaTelegrama.BackColor = ColorTranslator.FromHtml("#FFF3D6");
            trakaTelegrama.Padding = new Padding(Theme.Dp(8), Theme.Dp(3), Theme.Dp(8), Theme.Dp(3));
            lblTelegrami.Font = Theme.Tekstualni(9.5f, true);
            lblTelegrami.ForeColor = Theme.Tekst;
            var b = new Button { Text = "Napravi plan", Dock = DockStyle.Right, Width = Theme.Dp(130) };
            ThemeApplier.StilDugmeta(b, true);
            b.Click += (s, e) => ZatraziPlan();
            trakaTelegrama.Controls.Add(lblTelegrami);
            trakaTelegrama.Controls.Add(b);
            telegramiSat.Tick += (s, e) => { var _ = ProveriTelegrame(); };
            telegramiSat.Start();
        }

        private async Task ProveriTelegrame()
        {
            if (citamTelegrame || zauzeto || plan == null || ulaz == null || plan.Do <= DateTime.Now) return;
            PlanTmp p = plan;
            UlazPlana u = ulaz;
            citamTelegrame = true;
            try
            {
                List<TmpProvera.UticajTelegrama> l = await Task.Run(() => TmpProvera.Telegrami(p, u, TmpPlanUlazRepo.Telegrami(p.Od, p.Do.AddDays(1)), DateTime.Now));
                if (!IsDisposed && plan == p) PrikaziTelegrame(l);
            }
            catch (Exception ex) { if (!IsDisposed) savet.SetToolTip(lblStanje, "Telegrami nisu provereni: " + ex.Message); }   // sledeći pokušaj za 5 minuta
            finally { citamTelegrame = false; }
        }

        private void PrikaziTelegrame(List<TmpProvera.UticajTelegrama> l)
        {
            trakaTelegrama.Visible = l.Count > 0;
            if (l.Count == 0) return;
            Func<ZadatakPlana, string> voz = z => LokNaziv(z.Vucna) + " " + z.Polazak.ToString("dd.MM. HH:mm") + " " + Naziv(z.OdID) + " – " + Naziv(z.DoID) + (z.Poslovi.Count == 0 ? " (reži)" : " (ID " + string.Join(", ", z.Poslovi.Select(j => j.Broj).Distinct()) + ")");
            lblTelegrami.Text = string.Join("  ", l.Select(t => "Telegram " + t.Broj + (t.Povucen ? " više ne važi, a menjao je vozove: " : " utiče na vozove: ") + string.Join(", ", t.Zadaci.Select(voz)) + "."));
            savet.SetToolTip(lblTelegrami, lblTelegrami.Text.Replace("  ", "\n"));
        }

        // ---------- period „Planiraj za“ ----------

        // Ručni unos čeka kraj kucanja; Enter i izbor iz liste važe odmah.
        private readonly Timer kasniPeriod = new Timer { Interval = 1000 };
        private double periodH = 24;

        private double PeriodH { get { return periodH; } }

        private static double? Period(string tekst)
        {
            int h;
            return int.TryParse((tekst ?? "").Replace("h", "").Trim(), out h) && h >= UlazPlana.NajkraciPeriodH && h <= UlazPlana.NajduziPeriodH ? h : (double?)null;
        }

        // Prikaz perioda verzije ne pokreće račun; započet unos se ne prepisuje.
        private void PostaviPeriod(double h)
        {
            if (kasniPeriod.Enabled) return;
            periodH = h;
            bool bilo = punjenje;
            punjenje = true;
            cboPeriod.Text = h.ToString("0") + " h";
            punjenje = bilo;
        }

        private void PrimeniPeriod()
        {
            kasniPeriod.Stop();
            if (ulaz == null) return;
            double? h = Period(cboPeriod.Text);
            if (!h.HasValue) { lblStanje.Text = "Period je ceo broj sati, od 1 do 48."; return; }
            if (h.Value == periodH) return;
            PostaviPeriod(h.Value);
            ZatraziPlan();
        }

        private void NapraviTabPlan()
        {
            // Levo: lokomotive i podaci izabranog posla.
            Kolona(tabLok, "Lok", "Lokomotiva", 84);
            Kolona(tabLok, "Serija", "Serija", 54);
            Kolona(tabLok, "Vuca", "Vuča", 48);
            Kolona(tabLok, "Stanica", "Stanica", 80, true);
            Kolona(tabLok, "Izvor", "Izvor", 108);
            tabLok.Columns.Add(new DataGridViewCheckBoxColumn { Name = "UPlanu", HeaderText = "U planu", Width = Theme.Dp(58), SortMode = DataGridViewColumnSortMode.NotSortable });
            meniLok = new ContextMenuStrip();
            meniLok.Items.Add("Upiši trenutnu stanicu…", null, (s, e) => PostaviPoziciju());
            meniLok.Items.Add("Vrati na GPS", null, (s, e) => VratiNaGps());
            meniLok.Items.Add("Napomena na kraju pasusa…", null, (s, e) => NapomenaLokomotive());
            meniLok.Items.Add(new ToolStripSeparator());
            ToolStripItem uPlanu = meniLok.Items.Add("Isključi iz plana…", null, (s, e) => PromeniUPlanu(true));
            meniLok.Opening += (s, e) => { LokomotivaPlana l = ulaz == null ? null : ulaz.Lokomotive.FirstOrDefault(x => x.ID == izabranaLok); uPlanu.Text = l != null && l.Iskljucena ? "Vrati u plan" : "Isključi iz plana…"; };
            tabLok.ContextMenuStrip = meniLok;
            tabLok.CellClick += (s, e) => { if (e.RowIndex >= 0 && tabLok.Columns[e.ColumnIndex].Name == "UPlanu") { izabranaLok = (int)tabLok.Rows[e.RowIndex].Tag; BeginInvoke(new Action(() => PromeniUPlanu(false))); } };
            tabLok.CellMouseDown += IzaberiDesnim;
            tabLok.SelectionChanged += (s, e) => { if (!biranje && tabLok.CurrentRow != null && tabLok.CurrentRow.Tag != null) Izaberi(null, (int)tabLok.CurrentRow.Tag, null); };
            tabLok.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0 && tabLok.Columns[e.ColumnIndex].Name != "UPlanu") PostaviPoziciju(); };

            Func<string, UredjivacReda> kartica = n => new UredjivacReda(n);
            karticePosla = new[]
            {
                kartica("Opšti podaci").Prikaz("ID", "Šifra").Prikaz("Referenca", "Referenca").Prikaz("Platilac", "Platilac").Prikaz("Organizator", "Organizator").Prikaz("VrstaPosla", "Vrsta posla").Prikaz("Status", "Status").Prikaz("Stanje", "Stanje grupa 1 / 2").Prikaz("ETD", "ETD")
                    .Prikaz("Otpravna", "Otpravna").Prikaz("Uputna", "Uputna").Prikaz("PreuzimaOd", "Preuzima od").Prikaz("PredajeOperateru", "Predaje operateru").Prikaz("Stanica1", "Stanica 1").Prikaz("Stanica2", "Stanica 2").Prikaz("Stanica3", "Stanica 3"),
                KarticaPravca(1), KarticaPravca(2),
                kartica("Napomena").Tekst("Napomena", "Napomena", true, Theme.Dp(70))
            };
            karticeNajave = new[]
            {
                kartica("Najava").Prikaz("ID", "Broj").Prikaz("BrojNajave", "Broj najave").Prikaz("Status", "Status").Prikaz("Platilac", "Platilac").Prikaz("Posiljalac", "Pošiljalac").Prikaz("Primalac", "Primalac").Prikaz("Prevoznik", "Prevoznik").Prikaz("PrevoznikZa", "Prevoznik za")
                    .Prikaz("Otpravna", "Otpravna").Prikaz("OtpravnaGr", "Ulazna granica").Prikaz("Uputna", "Uputna").Prikaz("UputnaGr", "Izlazna granica").Prikaz("PredvidjenoPrimanje", "Predviđeno primanje").Prikaz("StvarnoPrimanje", "Stvarno primanje").Prikaz("PredvidjenaPredaja", "Predviđena predaja").Prikaz("PrevozniPut", "Prevozni put"),
                kartica("Podaci o robi").Prikaz("NHM", "NHM").Prikaz("SerijaVagona", "Serija kola").Prikaz("BrojKola", "Broj kola").Prikaz("Duzina", "Dužina (m)").Prikaz("Tezina", "Bruto (t)").Prikaz("NetoTezinaM", "Neto (t)").Prikaz("Tovareno", "Tovareno").Prikaz("RIDBroj", "RID broj").Prikaz("OnBroj", "ON broj"),
                kartica("Napomena").Tekst("Napomena", "Napomena", true, Theme.Dp(70))
            };
            foreach (TextBox nap in new[] { karticePosla[3], karticeNajave[2] }.Select(k => (TextBox)k.Polje("Napomena"))) { nap.ReadOnly = true; nap.ScrollBars = ScrollBars.Vertical; }
            panelKartica = new Panel { AutoScroll = true, BackColor = Theme.Pozadina };
            foreach (UredjivacReda k in karticePosla.Concat(karticeNajave)) { k.Kartica.MinSirinaKolone = Theme.Dp(120); panelKartica.Controls.Add(k.Kartica); }
            panelKartica.Resize += (s, e) => RasporediKartice();

            podelaLok = Podela(Orientation.Horizontal);
            podelaLok.Panel1.Controls.Add(Odeljak("Lokomotive", Traka(Dugme("Upiši stanicu…", PostaviPoziciju), Dugme("Vrati na GPS", VratiNaGps)), tabLok));
            podelaLok.Panel2.Controls.Add(Odeljak("Posao", Traka(btnOtvoriCim = Dugme("Otvori u CIM poslovima", OtvoriCim)), panelKartica));

            // Sredina: tekst plana.
            foreach (CheckBox c in new[] { chkVremena, chkOsoblje }) c.CheckedChanged += (s, e) => PrikaziTekst();
            chkLevo.CheckedChanged += (s, e) => podelaLevo.Panel1Collapsed = !chkLevo.Checked;
            tekstPlana.OpisZadatka = OpisZadatka;
            tekstPlana.Izabrano += (rb, lok) => Izaberi(rb, lok < 0 ? (int?)null : lok, null);
            tekstPlana.DesniKlik += (rb, lok, p) => meniTaska.Show(p);

            // Desno: poslovi sa taskovima.
            Kolona(tabPoslovi, "Znak", "", 30);
            Kolona(tabPoslovi, "ID", "ID", 66);
            Kolona(tabPoslovi, "Kola", "Kola", 84);
            Kolona(tabPoslovi, "Relacija", "Relacija", 120, true);
            Kolona(tabPoslovi, "Bruto", "Bruto t", 58);
            Kolona(tabPoslovi, "Vreme", "Vreme", 92);
            Kolona(tabPoslovi, "Stoji", "Stoji", 70);
            Kolona(tabPoslovi, "Stanje", "Stanje", 116);
            tabPoslovi.CellMouseDown += IzaberiDesnim;
            // Naslov grupe ide preko celog reda, jer u jednu kolonu ne staje.
            tabPoslovi.RowPostPaint += (s, e) =>
            {
                DataGridViewRow r = tabPoslovi.Rows[e.RowIndex];
                if (r.Tag != null) return;
                var ceo = new Rectangle(0, e.RowBounds.Top, tabPoslovi.DisplayRectangle.Width, e.RowBounds.Height - 1);
                using (var b = new SolidBrush(Theme.Pozadina2)) e.Graphics.FillRectangle(b, ceo);
                ceo.X = Theme.Dp(10);
                TextRenderer.DrawText(e.Graphics, Convert.ToString(r.Cells["Relacija"].Value), r.DefaultCellStyle.Font, ceo, Theme.Tekst, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };
            tabPoslovi.CellClick += (s, e) => { if (e.RowIndex >= 0 && e.ColumnIndex == 0) Razvij(tabPoslovi.Rows[e.RowIndex].Tag as RedPosla); };
            tabPoslovi.CellDoubleClick += (s, e) =>
            {
                RedPosla r = e.RowIndex < 0 ? null : tabPoslovi.Rows[e.RowIndex].Tag as RedPosla;
                if (r == null || e.ColumnIndex == 0) return;
                if (r.RB.HasValue) IzmeniTask(); else Razvij(r);
            };
            tabPoslovi.SelectionChanged += (s, e) =>
            {
                RedPosla r = biranje || tabPoslovi.CurrentRow == null ? null : tabPoslovi.CurrentRow.Tag as RedPosla;
                if (r != null) Izaberi(r.RB, r.Lok, r.Prevoz);
            };

            btnZakljucaj = Dugme("Zaključaj", ZakljucajTask);
            btnIzostavi = Dugme("Izostavi posao", IzostaviPosao);
            dugmadIzmena = new[] { Dugme("Dodaj task…", DodajTask), Dugme("Izmeni…", IzmeniTask), Dugme("Ukloni", UkloniTask), btnZakljucaj, btnIzostavi };
            meniTaska = new ContextMenuStrip();
            meniTaska.Items.Add("Izmeni task…", null, (s, e) => IzmeniTask());
            meniTaska.Items.Add("Ukloni task", null, (s, e) => UkloniTask());
            ToolStripItem zakljucaj = meniTaska.Items.Add("Zaključaj task", null, (s, e) => ZakljucajTask());
            meniTaska.Items.Add("Dodaj task…", null, (s, e) => DodajTask());
            meniTaska.Items.Add(new ToolStripSeparator());
            ToolStripItem izostavi = meniTaska.Items.Add("Izostavi posao iz plana", null, (s, e) => IzostaviPosao());
            stavkaOtvoriCim = meniTaska.Items.Add("Otvori u CIM poslovima", null, (s, e) => OtvoriCim());
            meniTaska.Items.Add(new ToolStripSeparator());
            meniTaska.Items.Add("Napomena lokomotive na kraju pasusa…", null, (s, e) => NapomenaLokomotive());
            meniTaska.Items.Add("Ispravi naziv stanice u tekstu…", null, (s, e) => IspraviGenitiv());
            meniTaska.Opening += (s, e) => { zakljucaj.Text = btnZakljucaj.Text + " task"; izostavi.Text = btnIzostavi.Text; };
            tabPoslovi.ContextMenuStrip = meniTaska;

            podelaDesno = Podela(Orientation.Vertical);
            podelaDesno.Panel1.Controls.Add(Odeljak("Predlog plana", Traka(chkLevo, chkVremena, chkOsoblje), tekstPlana));
            // Original teksta operatike stoji uz rezultat, iznad poslova; kod ostalih izvora ga nema.
            podelaPoslovi = Podela(Orientation.Horizontal);
            original.KlikNaZnak += IzOriginala;
            lblOriginal.Height = Theme.Dp(20);
            lblOriginal.ForeColor = Theme.TekstSporedni;
            podelaPoslovi.Panel1.Controls.Add(Odeljak("Nalepljen tekst", lblOriginal, original));
            podelaPoslovi.Panel2.Controls.Add(Odeljak("Poslovi", Traka(dugmadIzmena), tabPoslovi));
            podelaPoslovi.Panel1Collapsed = true;
            podelaDesno.Panel2.Controls.Add(podelaPoslovi);
            podelaLevo = Podela(Orientation.Vertical);
            podelaLevo.Panel1.Controls.Add(podelaLok);
            podelaLevo.Panel2.Controls.Add(podelaDesno);
            stranaPlan.Controls.Add(podelaLevo);

            // Levi deo se na užem ekranu (1366) otvara po potrebi, da tekst i poslovi ostanu čitljivi.
            int sirina = 0;
            stranaPlan.Resize += (s, e) =>
            {
                if (stranaPlan.Width == sirina || stranaPlan.Width < Theme.Dp(600)) return;
                bool prvi = sirina == 0;
                sirina = stranaPlan.Width;
                if (prvi && sirina < Theme.Dp(1450)) chkLevo.Checked = false;
                podelaLevo.Panel1Collapsed = !chkLevo.Checked;
                RasporediPodele();
            };
            podelaLevo.VisibleChanged += (s, e) => RasporediPodele();
            chkLevo.CheckedChanged += (s, e) => RasporediPodele();
        }

        private void RasporediPodele()
        {
            if (stranaPlan.Width < Theme.Dp(600)) return;
            Postavi(podelaLevo, Math.Min(Theme.Dp(466), stranaPlan.Width * 25 / 100));
            Postavi(podelaDesno, podelaDesno.Width - Math.Max(Theme.Dp(664), podelaDesno.Width * 45 / 100));
            Postavi(podelaLok, podelaLok.Height * 48 / 100);
            if (!podelaPoslovi.Panel1Collapsed) Postavi(podelaPoslovi, podelaPoslovi.Height * 45 / 100);
        }

        private static UredjivacReda KarticaPravca(int g)
        {
            return new UredjivacReda("Podaci o robi · pravac " + g).Prikaz("NHM" + g, "NHM").Prikaz("SerijaKola" + g, "Serija kola").Prikaz("BrojKola" + g, "Broj kola").Prikaz("Duzina" + g, "Dužina (m)").Prikaz("Bruto" + g, "Bruto (t)").Prikaz("Neto" + g, "Neto (t)")
                .Prikaz("RIDBroj" + g, "RID broj").Prikaz("OMBroj" + g, "OM broj").Prikaz("ETA" + g, "ETA").Prikaz("UtovarnoMesto" + g, "Utovarno mesto");
        }

        private void RasporediKartice()
        {
            int sirina = panelKartica.ClientSize.Width, y = panelKartica.AutoScrollPosition.Y;
            if (sirina < Theme.Dp(120)) return;
            foreach (UredjivacReda k in karticePosla.Concat(karticeNajave)) k.Kartica.Visible = Kartice.Contains(k);
            foreach (UredjivacReda k in Kartice)
            {
                int h = k.Kartica.Rasporedi(sirina);
                k.Kartica.SetBounds(0, y, sirina, h);
                y += h + Theme.Dp(6);
            }
        }

        // Desni klik prvo bira red, pa se meni odnosi na njega.
        private static void IzaberiDesnim(object s, DataGridViewCellMouseEventArgs e)
        {
            var g = (DataGridView)s;
            if (e.Button == MouseButtons.Right && e.RowIndex >= 0 && g.Rows[e.RowIndex].Tag != null) g.CurrentCell = g.Rows[e.RowIndex].Cells[Math.Max(1, e.ColumnIndex)];
        }

        private static readonly Color CrvenaProblema = ColorTranslator.FromHtml("#B3261E");

        private void NapraviTabProblemi()
        {
            lblProblemi.Height = Theme.Dp(24);
            lblProblemi.ForeColor = Theme.TekstSporedni;
            stranaProblemi.Controls.Add(Odeljak("Problemi: šta nije isplanirano ili traži pažnju (dvoklik vodi na mesto u planu)", lblProblemi, tabProblemi));
            tabProblemi.DataBindingComplete += (s, e) =>
            {
                tabProblemi.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
                foreach (var k in new[] { Tuple.Create("Vrsta", 130), Tuple.Create("Razlog", 190), Tuple.Create("Posao", 80), Tuple.Create("Relacija", 230), Tuple.Create("Lokomotiva", 90) })
                    if (tabProblemi.Columns.Contains(k.Item1)) tabProblemi.Columns[k.Item1].Width = Theme.Dp(k.Item2);
                if (!tabProblemi.Columns.Contains("Opis")) return;
                tabProblemi.Columns["Opis"].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
                tabProblemi.Columns["Opis"].DefaultCellStyle.WrapMode = DataGridViewTriState.True;
                tabProblemi.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.DisplayedCells;
            };
            tabProblemi.CellFormatting += (s, e) => { if (e.RowIndex >= 0 && tabProblemi.Columns[e.ColumnIndex].Name == "Vrsta" && (Equals(e.Value, "Upozorenje iz teksta") || Equals(e.Value, NazivProblema(VrstaProblema.Krsenje)))) { e.CellStyle.ForeColor = e.CellStyle.SelectionForeColor = CrvenaProblema; e.CellStyle.Font = Theme.Tekstualni(9f, true); } };
            tabProblemi.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) IdiNaProblem(EkranOP.Izabran(tabProblemi)); };
        }
    }
}
