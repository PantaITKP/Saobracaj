using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using Saobracaj.Planiranje.Kontrole;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Tema;
using Saobracaj.Tema.Controls;

namespace Saobracaj.Planiranje.Forme
{
    public partial class frmOPTurnusi
    {
        private void PrimeniNoviIzgled()
        {
            var izgled = new IzgledForme(this, "Transport / Šifarnici planiranja", "Turnusi", null);

            // Stari generator smena (obrazac + OP_OsobljeTurnus) ostaje u kodu, ali se ne prikazuje: smene pravi tab Generisanje (plan po stanici).
            poljaGen.Datum("Od", "Od")
                .Datum("Do", "Do")
                .Dugmad(EkranOP.Dugme("Generiši smene", (s, e) => { var _ = Generisi(); }));

            // ---------- 1. Zaglavlje: šifarnik pravila (dve liste jedna pored druge) ----------
            PripremiTabeluMeseca();
            PripremiTabeluDana();
            var kartMesec = new KarticaPolja("Pravila na nivou meseca (grupe)");
            var kartDan = new KarticaPolja("Pravila na nivou dana (stavke)");
            Control[] dMesec =
            {
                EkranOP.Dugme("Novo", (s, e) => NovoPraviloMeseca()),
                EkranOP.Dugme("Sačuvaj", (s, e) => SacuvajPravilaMeseca()),
                EkranOP.Dugme("Deaktiviraj", (s, e) => DeaktivirajPravilo(tabMesec, mesec, 'M'))
            };
            Control[] dDan =
            {
                EkranOP.Dugme("Novo", (s, e) => NovoPraviloDana()),
                EkranOP.Dugme("Sačuvaj", (s, e) => SacuvajPravilaDana()),
                EkranOP.Dugme("Deaktiviraj", (s, e) => DeaktivirajPravilo(tabDan, dan, 'D'))
            };
            PripremiTabeluOgranicenja();
            var kartOgrSifarnik = new KarticaPolja("Ograničenja");
            Control[] dOgr =
            {
                EkranOP.Dugme("Novo", (s, e) => NovoOgranicenje()),
                EkranOP.Dugme("Sačuvaj", (s, e) => SacuvajOgranicenja()),
                EkranOP.Dugme("Deaktiviraj", (s, e) => DeaktivirajPravilo(tabOgr, ogr, 'O'))
            };
            dugmadPravila.AddRange(dMesec);
            dugmadPravila.AddRange(dDan);
            dugmadOgranicenja.AddRange(dOgr);
            kartMesec.Dugmad(dMesec);
            kartMesec.Tekst(new Label { Text = "Najmanje smena u broju dana (radnik može imati i više). Naziv se predlaže iz brojeva." });
            kartDan.Dugmad(dDan);
            kartDan.Tekst(new Label { Text = "Dnevna i noćna: početak i trajanje obavezni. Slobodan i kod kuće zauzimaju cele dane. „Smena“ = broji se za mesečno pravilo. " +
                                             "Dan ili noć: umesto vremena dve varijante (sačuvana dnevna i noćna pravila) i podrazumevana." });
            kartOgrSifarnik.Dugmad(dOgr);
            kartOgrSifarnik.Tekst(new Label { Text = "MS najviše smena u danima (klizni prozor), OP odmor posle maksimuma (uz MS), MO najmanji odmor između smena, MD najviše sati rada u 24 h." });
            var podelaDanOgr = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical };
            podelaDanOgr.Panel1.Controls.Add(Okvir(kartDan, tabDan));
            podelaDanOgr.Panel2.Controls.Add(Okvir(kartOgrSifarnik, tabOgr));
            var podelaPravila = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical };
            podelaPravila.Panel1.Controls.Add(Okvir(kartMesec, tabMesec));
            podelaPravila.Panel2.Controls.Add(podelaDanOgr);

            // ---------- 2. Sredina: lista turnusa levo, editor desno ----------
            var kartLista = new KarticaPolja("Turnusi");
            kartLista.Dugmad(
                EkranOP.Dugme("Novo", (s, e) => Novo()),
                EkranOP.Dugme("Sačuvaj", (s, e) => Sacuvaj()),
                EkranOP.Dugme("Deaktiviraj", (s, e) => Deaktiviraj()),
                EkranOP.Dugme("Osveži", (s, e) => { if (!ImaNesacuvano() || EkranOP.Potvrdi(this, "Odbaciti nesačuvane izmene?")) { izmenjeno = false; var _ = Osvezi(); } }));
            // „Uvoz iz Excela“ (UvozIzExcela, DijalogUvozTurnusa) ostaje u kodu, bez dugmeta na formi.
            kartLista.Tekst(new Label { Text = "Turnus se ne briše; neaktivan se ne nudi za nove dodele." });
            tabela.SelectionChanged += (s, e) => IzborPromenjen();
            tabela.DataBindingComplete += (s, e) =>
            {
                foreach (DataGridViewColumn c in tabela.Columns)
                    if (!KoloneListe.Contains(c.Name)) c.Visible = false;
                if (tabela.Columns.Contains("Grupa")) tabela.Columns["Grupa"].HeaderText = "Grupa (mesečno pravilo)";
            };
            Control levo = Okvir(kartLista, tabela);

            polja.Tekst("Naziv", "Naziv", siroko: true)
                .Tekst("Opis", "Opis", siroko: true, visina: Theme.Dp(44))
                .Izbor("MesecPraviloID", "Grupa (mesečno pravilo)", siroko: true)
                .Cekiranja("Aktivan", "Aktivan")
                .Podrazumevano("Aktivan", true);
            ((TextBox)polja.Polje("Opis")).ScrollBars = ScrollBars.Vertical;
            ((TextBox)polja.Polje("Opis")).MaxLength = 500;
            ((TextBox)polja.Polje("Naziv")).MaxLength = 100;

            var kartOgr = new KarticaPolja("Ograničenja koja važe");
            kartOgr.Sadrzaj(lstOgr, Theme.Dp(84));
            kartOgr.Tekst(new Label { Text = "Čekirana ograničenja se proveravaju ispod stavki za sve kombinacije smena po izboru; upozorenje ne zabranjuje čuvanje." });
            lstOgr.ItemCheck += (s, e) => OgranicenjeCekirano(e);

            PripremiTabeluStavki();
            var kartStavke = new KarticaPolja("Stavke turnusa (redom; ponavljaju se u krug)");
            kartStavke.Sadrzaj(tabStavke, Theme.Dp(200));
            kartStavke.Dugmad(
                EkranOP.Dugme("Dodaj", (s, e) => DodajStavku()),
                EkranOP.Dugme("Ukloni", (s, e) => UkloniStavku()),
                EkranOP.Dugme("Gore", (s, e) => PomeriStavku(-1)),
                EkranOP.Dugme("Dole", (s, e) => PomeriStavku(1)));
            kartStavke.Sadrzaj(lblProvera, Theme.Dp(150));
            kartStavke.Tekst(new Label { Text = "Svaka stavka zauzima svoj broj dana, redom. Dnevna i noćna počinju u svoje vreme prvog dana (noćna se završava sutradan). " +
                                               "Smena se broji jednom, prvog dana stavke; dan ili noć je jedna smena (* u vremenu = podrazumevana varijanta)." });

            var desno = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Pozadina };
            var kartice = new List<KarticaPolja> { polja.Kartica, NapraviKarticuVrste(), kartOgr, kartStavke };
            foreach (KarticaPolja k in kartice) desno.Controls.Add(k);
            Action rasporedi = () =>
            {
                int w = desno.ClientSize.Width - Theme.Dp(4);
                if (w <= 0) return;
                int y = desno.AutoScrollPosition.Y;
                foreach (KarticaPolja k in kartice)
                {
                    int h = k.Rasporedi(w);
                    k.SetBounds(0, y, w, h);
                    y += h + Theme.Dp(6);
                }
                desno.AutoScrollMinSize = new Size(0, y - desno.AutoScrollPosition.Y);
            };
            desno.Resize += (s, e) => rasporedi();
            var podelaTurnus = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, FixedPanel = FixedPanel.Panel1 };
            podelaTurnus.Panel1.Controls.Add(levo);
            podelaTurnus.Panel2.Controls.Add(desno);

            // ---------- 3. Dole: dijagram (samo primer, ništa se ne čuva) ----------
            var kartDijagram = new KarticaPolja("Dijagram – primer za narednih 7 ili 30 dana");
            cmbDana.Items.AddRange(new object[] { "7 dana", "30 dana" });
            Saobracaj.Lokalizacija.Prevodilac.Lista(cmbDana);
            cmbDana.SelectedIndex = 0;
            cmbDana.SelectedIndexChanged += (s, e) => Preracunaj();
            kartDijagram.Polje(new Label { Text = "Dana" }, cmbDana);
            cmbOsoba.Items.AddRange(new object[] { "3", "4" });
            cmbOsoba.SelectedIndex = 1;
            cmbOsoba.SelectedIndexChanged += (s, e) => Preracunaj();
            kartDijagram.Polje(new Label { Text = "Broj osoba" }, cmbOsoba);
            kartDijagram.Polje(new Label { Text = "Period" }, lblPeriod, true);
            chkDruga.CheckedChanged += (s, e) => Preracunaj();
            kartDijagram.Polje(new Label { Text = "Dan ili noć" }, chkDruga);
            kartDijagram.Tekst(new Label { Text = "Izmišljene osobe, svaka sledeća počinje dan kasnije. Osvežava se odmah pri izmeni stavki, bez čuvanja; ništa se ne upisuje u bazu. " +
                                                  "Smena po izboru je šrafirana sa isprekidanim okvirom (oznaka D/N), u podrazumevanoj varijanti; tooltip prikazuje obe." });
            var legenda = new Legenda { Dock = DockStyle.Bottom, Height = Theme.Dp(22) };
            prikaz.Dock = DockStyle.Fill;
            var dole = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Pozadina };
            kartDijagram.Dock = DockStyle.Top;
            dole.Controls.Add(prikaz);
            dole.Controls.Add(legenda);
            dole.Controls.Add(kartDijagram);
            dole.Resize += (s, e) => { if (dole.ClientSize.Width > 0) kartDijagram.Height = kartDijagram.Rasporedi(dole.ClientSize.Width); };

            // Tri dela odozgo nadole, granice se pomeraju mišem.
            var unutra = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal };
            unutra.Panel1.Controls.Add(podelaTurnus);
            unutra.Panel2.Controls.Add(dole);
            var spolja = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal };
            spolja.Panel1.Controls.Add(podelaPravila);
            spolja.Panel2.Controls.Add(unutra);
            Shown += (s, e) =>
            {
                if (spolja.Height > Theme.Dp(600)) spolja.SplitterDistance = Theme.Dp(230);
                if (unutra.Height > Theme.Dp(400)) unutra.SplitterDistance = Math.Max(Theme.Dp(200), unutra.Height - Theme.Dp(280));
                if (podelaTurnus.Width > Theme.Dp(600)) podelaTurnus.SplitterDistance = Theme.Dp(340);
                if (podelaPravila.Width > Theme.Dp(600)) podelaPravila.SplitterDistance = podelaPravila.Width * 27 / 100;
                if (podelaDanOgr.Width > Theme.Dp(500)) podelaDanOgr.SplitterDistance = podelaDanOgr.Width * 58 / 100;
                rasporedi();
            };

            // Promene u editoru: odmah se preračunavaju provera i dijagram (bez čuvanja).
            EventHandler izmena = (s, e) => Izmena();
            foreach (string k in new[] { "Naziv", "Opis" }) polja.Polje(k).TextChanged += izmena;
            ((ComboBox)polja.Polje("MesecPraviloID")).SelectedIndexChanged += izmena;
            ((CheckBox)polja.Polje("Aktivan")).CheckedChanged += izmena;

            FormClosing += (s, e) =>
            {
                if (ImaNesacuvano() && !EkranOP.Potvrdi(this, "Imate nesačuvane izmene (turnus ili pravila). Zatvoriti formu bez čuvanja?")) e.Cancel = true;
            };
            Load += (s, e) => { var _ = Osvezi(); };
            ObavestenjePlana.Promenjen += PlanPromenjenOdlukom;   // 023: odluka o zahtevu otvorenom iz plana
            FormClosed += (s, e) => ObavestenjePlana.Promenjen -= PlanPromenjenOdlukom;

            // Tri taba: Pravila (sve gore), Generisanje (plan po matičnoj stanici) i Pregled (prošli meseci).
            var tabovi = tabPlana;
            var sPravila = new TabPage("Pravila");
            var sGen = stranaGenerisanje;
            var sPregled = stranaPregled;
            sPravila.Controls.Add(spolja);
            sGen.Controls.Add(NapraviTabGenerisanje());
            sPregled.Controls.Add(NapraviTabPregled());
            stranaParovi.Controls.Add(NapraviTabParovi());
            tabovi.TabPages.AddRange(new[] { sPravila, sGen, sPregled, stranaParovi });
            ThemeApplier.TabeviNovogIzgleda(tabovi);
            tabovi.Selected += (s, e) =>
            {
                if (e.TabPage == sGen) { var _ = OtvorenGenerisanje(); }
                if (e.TabPage == sPregled) { var _ = OtvorenPregled(); }
                if (e.TabPage == stranaParovi) { var _ = OtvoreniParovi(); }
            };
            // Automatska dopuna plana (samo nedostajući dani) pri otvaranju forme, tiho.
            Shown += (s, e) => { var _ = DopuniPlanTiho(); };
            izgled.Zavrsi(tabovi, 1400, 960);
        }

        // Kartica gore, tabela ispod; visina kartice prati širinu.
        private static Control Okvir(KarticaPolja kartica, Control tabela)
        {
            var p = new Panel { Dock = DockStyle.Fill };
            tabela.Dock = DockStyle.Fill;
            kartica.Dock = DockStyle.Top;
            p.Controls.Add(tabela);
            p.Controls.Add(kartica);
            p.Resize += (s, e) => { if (p.ClientSize.Width > 0) kartica.Height = kartica.Rasporedi(p.ClientSize.Width); };
            return p;
        }

        private sealed class StavkaTipa
        {
            public string Kod { get; set; }
            public string Naziv { get; set; }
        }

        private static readonly Color BojaNeaktivno = ColorTranslator.FromHtml("#9A9A9A");

        // Zajedničko za tabele za unos (pravila, stavke): bez dodavanja redova mišem, izbor ćelije, srpski naslovi.
        private static void StilUnosa(DataGridView g)
        {
            g.AutoGenerateColumns = false;
            g.AllowUserToAddRows = false;
            g.AllowUserToDeleteRows = false;
            g.RowHeadersVisible = false;
            g.MultiSelect = false;
            g.SelectionMode = DataGridViewSelectionMode.CellSelect;
            ThemeApplier.StilTabele(g);
            // Combo i čekiranje odmah ulaze u izvor podataka (izmena se vidi bez napuštanja ćelije).
            g.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (g.IsCurrentCellDirty && !(g.CurrentCell is DataGridViewTextBoxCell)) g.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            g.DataError += (s, e) => { e.ThrowException = false; };
        }

        private static DataGridViewTextBoxColumn Kol(string ime, string naslov, int sirina, bool samoCitanje = false, string format = null)
        {
            var c = new DataGridViewTextBoxColumn { Name = ime, DataPropertyName = ime, HeaderText = naslov, Width = sirina, ReadOnly = samoCitanje, SortMode = DataGridViewColumnSortMode.NotSortable };
            if (format != null) { c.DefaultCellStyle.Format = format; c.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight; }
            return c;
        }

        private static DataGridViewCheckBoxColumn Cek(string ime, string naslov, bool samoCitanje = false)
        {
            return new DataGridViewCheckBoxColumn { Name = ime, DataPropertyName = ime, HeaderText = naslov, Width = 60, ReadOnly = samoCitanje, SortMode = DataGridViewColumnSortMode.NotSortable };
        }

        // Neaktivno pravilo: sivo slovo.
        private static void SivoNeaktivno(DataGridView g)
        {
            g.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0) return;
                var r = (g.Rows[e.RowIndex].DataBoundItem as System.Data.DataRowView)?.Row;
                if (r != null && r.RowState != System.Data.DataRowState.Deleted && !r.IsNull("Aktivan") && !Convert.ToBoolean(r["Aktivan"]))
                    e.CellStyle.ForeColor = e.CellStyle.SelectionForeColor = BojaNeaktivno;
            };
        }

        private void PripremiTabeluMeseca()
        {
            var g = tabMesec;
            StilUnosa(g);
            g.Columns.Add(Kol("Naziv", "Naziv", 190));
            g.Columns.Add(Kol("BrojDana", "Broj dana", 75, format: "0"));
            g.Columns.Add(Kol("BrojSmena", "Najmanje smena", 105, format: "0"));
            DataGridViewTextBoxColumn opis = Kol("Opis", "Opis", 150);
            opis.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            opis.MaxInputLength = 500;
            g.Columns.Add(opis);
            g.Columns.Add(Cek("Aktivan", "Aktivan", true));
            ((DataGridViewTextBoxColumn)g.Columns["Naziv"]).MaxInputLength = 100;
            g.CellParsing += (s, e) => ParsirajCeoBroj(g, e, "BrojDana", "BrojSmena");
            g.CellValueChanged += (s, e) => { if (e.RowIndex >= 0) PraviloMesecaPromenjeno(e.RowIndex, g.Columns[e.ColumnIndex].Name); };
            SivoNeaktivno(g);
            g.DataSource = mesec;
        }

        private void PripremiTabeluDana()
        {
            var g = tabDan;
            StilUnosa(g);
            g.Columns.Add(Kol("Naziv", "Naziv", 160));
            g.Columns.Add(new DataGridViewComboBoxColumn
            {
                Name = "Tip", DataPropertyName = "Tip", HeaderText = "Tip", Width = 110, FlatStyle = FlatStyle.Flat,
                DisplayMember = "Naziv", ValueMember = "Kod", SortMode = DataGridViewColumnSortMode.NotSortable,
                DataSource = TurnusStavke.Tipovi.Select(t => new StavkaTipa { Kod = t.ToString(), Naziv = TurnusStavke.NazivTipa(t) }).ToList()
            });
            g.Columns.Add(Kol("Pocetak", "Početak", 70));
            g.Columns.Add(Kol("TrajanjeH", "Trajanje (h)", 85, format: "0.##"));
            g.Columns.Add(kolVarA);
            g.Columns.Add(kolVarB);
            g.Columns.Add(kolPodr);
            g.Columns.Add(Kol("BrojDana", "Dana", 55, format: "0"));
            g.Columns.Add(Cek("Smena", "Smena"));
            DataGridViewTextBoxColumn opis = Kol("Opis", "Opis", 120);
            opis.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            opis.MaxInputLength = 500;
            g.Columns.Add(opis);
            g.Columns.Add(Cek("Aktivan", "Aktivan", true));
            ((DataGridViewTextBoxColumn)g.Columns["Naziv"]).MaxInputLength = 100;
            g.CellParsing += (s, e) =>
            {
                string kolona = g.Columns[e.ColumnIndex].Name;
                if (kolona == "Pocetak") ParsirajVreme(g, e);
                else if (kolona == "TrajanjeH") ParsirajSate(g, e);
                else ParsirajCeoBroj(g, e, "BrojDana");
            };
            // Slobodan i kod kuće nemaju vreme; dan ili noć umesto vremena ima varijante (jedan dan, uvek smena); varijante ima samo dan ili noć.
            g.CellBeginEdit += (s, e) =>
            {
                var r = (g.Rows[e.RowIndex].DataBoundItem as System.Data.DataRowView)?.Row;
                if (r != null && !CelijaPravilaDanaVazi(TipReda(r), g.Columns[e.ColumnIndex].Name)) e.Cancel = true;
            };
            // Ćelija koja za tip ne važi: siva pozadina.
            g.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0) return;
                var r = (g.Rows[e.RowIndex].DataBoundItem as System.Data.DataRowView)?.Row;
                if (r != null && r.RowState != System.Data.DataRowState.Deleted && !CelijaPravilaDanaVazi(TipReda(r), g.Columns[e.ColumnIndex].Name))
                    e.CellStyle.BackColor = BojaNevazece;
            };
            g.CellValueChanged += (s, e) => { if (e.RowIndex >= 0) PraviloDanaPromenjeno(e.RowIndex, g.Columns[e.ColumnIndex].Name); };
            g.CellPainting += (s, e) => KvadratTipa(g, e, "Tip");
            SivoNeaktivno(g);
            g.DataSource = dan;
        }

        private static readonly Color BojaNevazece = ColorTranslator.FromHtml("#EFEFEF");

        private static bool CelijaPravilaDanaVazi(char tip, string kolona)
        {
            switch (kolona)
            {
                case "Pocetak":
                case "TrajanjeH": return tip != 'S' && tip != 'K' && tip != 'I' && tip != TurnusStavke.OdmorIzNocne;
                case "BrojDana":
                case "Smena": return tip != 'I' && tip != TurnusStavke.OdmorIzNocne;
                case "VarijantaAID":
                case "VarijantaBID":
                case "Podrazumevana": return tip == 'I';
                default: return true;
            }
        }

        private static bool CelijaOgranicenjaVazi(string tip, string kolona)
        {
            switch (kolona)
            {
                case "BrojSmena":
                case "BrojDana": return tip == "MS";
                case "Sati": return tip != "MS";
                default: return true;
            }
        }

        private void PripremiTabeluOgranicenja()
        {
            var g = tabOgr;
            StilUnosa(g);
            g.Columns.Add(Kol("Naziv", "Naziv", 170));
            g.Columns.Add(new DataGridViewComboBoxColumn
            {
                Name = "Tip", DataPropertyName = "Tip", HeaderText = "Tip", Width = 70, FlatStyle = FlatStyle.Flat,
                DisplayMember = "Naziv", ValueMember = "Kod", SortMode = DataGridViewColumnSortMode.NotSortable,
                DataSource = TurnusStavke.TipoviOgranicenja.Select(t => new StavkaTipa { Kod = t, Naziv = t }).ToList(),
                ToolTipText = string.Join("\n", TurnusStavke.TipoviOgranicenja.Select(t => t + " = " + TurnusStavke.NazivTipaOgranicenja(t)).ToArray())
            });
            g.Columns.Add(Kol("BrojSmena", "Smena", 55, format: "0"));
            g.Columns.Add(Kol("BrojDana", "Dana", 50, format: "0"));
            g.Columns.Add(Kol("Sati", "Sati", 50, format: "0.##"));
            DataGridViewTextBoxColumn opis = Kol("Opis", "Opis", 100);
            opis.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            opis.MaxInputLength = 500;
            g.Columns.Add(opis);
            g.Columns.Add(Cek("Aktivan", "Aktivan", true));
            ((DataGridViewTextBoxColumn)g.Columns["Naziv"]).MaxInputLength = 100;
            g.CellParsing += (s, e) =>
            {
                if (g.Columns[e.ColumnIndex].Name == "Sati") ParsirajSate(g, e);
                else ParsirajCeoBroj(g, e, "BrojSmena", "BrojDana");
            };
            Func<int, string> tipReda = red =>
            {
                var r = (g.Rows[red].DataBoundItem as System.Data.DataRowView)?.Row;
                return r == null || r.RowState == System.Data.DataRowState.Deleted || r.IsNull("Tip") ? "" : Convert.ToString(r["Tip"]).Trim();
            };
            g.CellBeginEdit += (s, e) => { if (!CelijaOgranicenjaVazi(tipReda(e.RowIndex), g.Columns[e.ColumnIndex].Name)) e.Cancel = true; };
            g.CellFormatting += (s, e) =>
            {
                if (e.RowIndex >= 0 && !CelijaOgranicenjaVazi(tipReda(e.RowIndex), g.Columns[e.ColumnIndex].Name)) e.CellStyle.BackColor = BojaNevazece;
            };
            g.CellToolTipTextNeeded += (s, e) =>
            {
                if (e.RowIndex >= 0 && e.ColumnIndex >= 0 && g.Columns[e.ColumnIndex].Name == "Tip") e.ToolTipText = TurnusStavke.NazivTipaOgranicenja(tipReda(e.RowIndex));
            };
            g.CellValueChanged += (s, e) => { if (e.RowIndex >= 0) OgranicenjePromenjeno(e.RowIndex, g.Columns[e.ColumnIndex].Name); };
            SivoNeaktivno(g);
            g.DataSource = ogr;
        }

        private void PripremiTabeluStavki()
        {
            var g = tabStavke;
            StilUnosa(g);
            g.Columns.Add(Kol("RB", "RB", 40, true));
            g.Columns.Add(kolPravilo);
            g.Columns.Add(Kol("Tip", "Tip", 90, true));
            g.Columns.Add(Kol("Vreme", "Vreme", 150, true));
            g.Columns.Add(Kol("Dana", "Broj dana", 70, true, "0"));
            g.Columns.Add(Kol("DaniCiklusa", "Dan ciklusa", 85, true));
            g.Columns.Add(Kol("Smena", "Smena", 60, true));
            // OP_065: „jednom u periodu“ (K podrazumevano čekirano pri izboru pravila, može da se promeni).
            var jednom = new DataGridViewCheckBoxColumn
            {
                Name = "Jednom", DataPropertyName = "Jednom", HeaderText = "Jednom u periodu", Width = 90, SortMode = DataGridViewColumnSortMode.NotSortable,
                ToolTipText = "Stavka se u periodu (broj dana grupe) javlja samo jednom, u prvom prolazu; ostale stavke se ponavljaju do kraja perioda.",
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill
            };
            g.Columns.Add(jednom);
            g.CurrentCellDirtyStateChanged += (s, e) => { if (g.CurrentCell is DataGridViewCheckBoxCell) g.CommitEdit(DataGridViewDataErrorContexts.Commit); };
            g.CellValueChanged += (s, e) =>
            {
                if (e.RowIndex < 0) return;
                if (g.Columns[e.ColumnIndex] == kolPravilo) { PraviloStavkePromenjeno(e.RowIndex); Izmena(); }
                else if (g.Columns[e.ColumnIndex] == jednom) Izmena();
            };
            g.CellPainting += (s, e) => KvadratTipa(g, e, "Tip");
            g.DataSource = stavke;
        }

        // „7“, „07“, „7:30“, „0730“, „7.30“ → „07:30“; prazno = bez vremena.
        private void ParsirajVreme(DataGridView g, DataGridViewCellParsingEventArgs e)
        {
            string t = Convert.ToString(e.Value).Trim().Replace('.', ':').Replace(',', ':');
            TimeSpan v;
            int sat;
            if (t.Length == 0) e.Value = DBNull.Value;
            else if (!t.Contains(":") && t.Length <= 2 && int.TryParse(t, out sat) && sat >= 0 && sat < 24) e.Value = sat.ToString("00") + ":00";
            else if (!t.Contains(":") && t.Length == 4 && TimeSpan.TryParseExact(t, "hhmm", CultureInfo.InvariantCulture, out v)) e.Value = v.ToString(@"hh\:mm");
            else if (TimeSpan.TryParseExact(t, @"h\:mm", CultureInfo.InvariantCulture, out v) && v < TimeSpan.FromDays(1)) e.Value = v.ToString(@"hh\:mm");
            else
            {
                e.Value = g[e.ColumnIndex, e.RowIndex].Value ?? DBNull.Value;
                BeginInvoke((Action)(() => EkranOP.Poruka(this, "Početak unesite kao vreme, npr. 07:00 ili 19:00.")));
            }
            e.ParsingApplied = true;
        }

        // Trajanje: „12“, „7,5“ ili „7.5“.
        private void ParsirajSate(DataGridView g, DataGridViewCellParsingEventArgs e)
        {
            string t = Convert.ToString(e.Value).Trim().Replace(" ", "").Replace(',', '.');
            decimal v;
            if (t.Length == 0) e.Value = DBNull.Value;
            else if (decimal.TryParse(t, NumberStyles.Number, CultureInfo.InvariantCulture, out v)) e.Value = v;
            else
            {
                e.Value = g[e.ColumnIndex, e.RowIndex].Value ?? DBNull.Value;
                BeginInvoke((Action)(() => EkranOP.Poruka(this, "Trajanje unesite u satima, npr. 12 ili 7,5.")));
            }
            e.ParsingApplied = true;
        }

        private void ParsirajCeoBroj(DataGridView g, DataGridViewCellParsingEventArgs e, params string[] kolone)
        {
            if (!kolone.Contains(g.Columns[e.ColumnIndex].Name)) return;
            string t = Convert.ToString(e.Value).Trim();
            int v;
            if (t.Length == 0) e.Value = DBNull.Value;
            else if (int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) e.Value = v;
            else
            {
                e.Value = g[e.ColumnIndex, e.RowIndex].Value ?? DBNull.Value;
                BeginInvoke((Action)(() => EkranOP.Poruka(this, "Unesite ceo broj.")));
            }
            e.ParsingApplied = true;
        }

        // Tip: mali kvadrat u boji dijagrama ispred naziva (lakše se povezuju tabela i dijagram).
        private static void KvadratTipa(DataGridView g, DataGridViewCellPaintingEventArgs e, string kolona)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0 || g.Columns[e.ColumnIndex].Name != kolona) return;
            string naziv = Convert.ToString(e.FormattedValue);
            char tip = ' ';
            foreach (char t in TurnusStavke.Tipovi)
                if (TurnusStavke.NazivTipa(t) == naziv) tip = t;
            if (tip == ' ') return;
            e.Paint(e.ClipBounds, DataGridViewPaintParts.All & ~DataGridViewPaintParts.ContentForeground);
            int k = Theme.Dp(12);
            var kvadrat = new Rectangle(e.CellBounds.Left + Theme.Dp(5), e.CellBounds.Top + (e.CellBounds.Height - k) / 2, k, k);
            PrikazTurnusa.NacrtajKvadrat(e.Graphics, kvadrat, tip, Theme.LinijaHover);
            bool izabrana = (e.State & DataGridViewElementStates.Selected) != 0;
            var tekst = new Rectangle(kvadrat.Right + Theme.Dp(5), e.CellBounds.Top, Math.Max(0, e.CellBounds.Width - k - Theme.Dp(30)), e.CellBounds.Height);
            TextRenderer.DrawText(e.Graphics, Saobracaj.Lokalizacija.Jezik.T(naziv), e.CellStyle.Font, tekst,
                izabrana ? e.CellStyle.SelectionForeColor : e.CellStyle.ForeColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            e.Handled = true;
        }

        // Legenda boja ispod dijagrama: dnevna, noćna, slobodan, kod kuće, ostalo.
        private sealed class Legenda : Control
        {
            internal Legenda()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
                BackColor = Color.White;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.Clear(BackColor);
                int x = 4;
                foreach (char t in TurnusStavke.Tipovi)
                {
                    // Smena po izboru: šrafirano, isprekidan okvir (na dijagramu u boji izabrane varijante).
                    string naziv = Saobracaj.Lokalizacija.Jezik.T(t == 'I' ? "Smena po izboru (D/N)" : TurnusStavke.NazivTipa(t));
                    PrikazTurnusa.NacrtajKvadrat(e.Graphics, new Rectangle(x, 5, 14, 12), t, Theme.LinijaHover);
                    TextRenderer.DrawText(e.Graphics, naziv, Font, new Point(x + 18, 3), ForeColor);
                    x += 18 + TextRenderer.MeasureText(naziv, Font).Width + 14;
                }
            }
        }
    }
}
