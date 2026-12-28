using System;
using System.Windows.Forms;
using Saobracaj.Tema;
using Saobracaj.Tema.Controls;

namespace Saobracaj.Planiranje.Forme
{
    public partial class frmTmpJobs
    {
        // Iste kartice i polja kao frmOPJobs.PrimeniNoviIzgled (isti redosled i nazivi); polja su zaključana.
        // v3.4.0 (P4): kartica „Relacija“ je ukinuta – stanice 1/2/3 (i ETD bez OP_931) su u „Opšti podaci“, a „Preuzima od operatera“,
        // „Predaje operateru“ i utovarno mesto po pravcu u karticama pravca 1 / 2. Kolone baze, učitavanje, snimanje i ručne izmene su isti
        // (sve ide po imenu kolone preko SvaPolja); polja kojih nema (baza bez OP_931/OP_932) Otkljucaj preskače.
        private static readonly string[] KoloneOpste = { "ID", "PlatilacID", "OrganizatorID", "TipPrevozaID", "OtpravnaID", "UputnaID",
            "Stanica1ID", "Stanica2ID", "Stanica3ID", "Status", "ETD", "Napomena" };

        // v3.3.14.1 (B3): OP_932 – utovarno mesto po pravcu
        private bool imaUm;
        // v3.3.1 (F1): i pošiljalac/primalac grupe (OP_928) – zaključavaju se i otključavaju dugmetom „Izmeni“ kao ostala polja
        // v3.3.6 (O): i napomena korisnika po pravcu (OP_929)
        private string[] KoloneRobe(int i)
        {
            // v3.4.0 (P4): i preuzima od (pravac 1) / predaje operateru (pravac 2) i utovarno mesto pravca
            var l = new System.Collections.Generic.List<string> { i == 1 ? "PreuzimaOdID" : "PredajeOperateruID",
                "UtovarnoMesto" + i + "ID", "UtovarnoMesto" + i + "Tekst", "NHM" + i, "Bruto" + i, "BrojKola" + i, "SerijaKola" + i, "Duzina" + i, "Neto" + i, "RIDBroj" + i, "OMBroj" + i };
            if (imaPartnere) { l.Add("PosiljalacID" + i); l.Add("PrimalacID" + i); }
            if (imaOp929) l.Add("NapomenaKorisnika" + i);
            if (imaEta) l.Add("ETA" + i);
            return l.ToArray();
        }

        // v3.3.7 (K2): OP_931 – ETA po pravcu (ETA1 / ETA2) umesto ETD na relaciji
        private bool imaEta;

        private static void Zakljucaj(UredjivacReda u, params string[] kolone) => Otkljucaj(u, false, kolone);

        // v3.2.3 (C2): ručni unos – polja se otključavaju dugmetom „Izmeni“ (ID ostaje zaključan)
        private static void Otkljucaj(UredjivacReda u, bool moze, params string[] kolone)
        {
            foreach (string k in kolone)
            {
                if (k == "ID") continue;
                Control c;
                try { c = u.Polje(k); } catch (System.Collections.Generic.KeyNotFoundException) { continue; }   // v3.3.7: ETD nije na formi kada postoje ETA1/ETA2
                var t = c as TextBox;
                if (t != null) { t.ReadOnly = !moze; continue; }
                c.Enabled = moze;
            }
        }

        private static FlowLayoutPanel Traka(params Control[] stavke)
        {
            var t = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Padding = new Padding(Theme.Dp(8), Theme.Dp(4), Theme.Dp(8), Theme.Dp(4)) };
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
                    c.Margin = new Padding(Theme.Dp(8), Theme.Dp(8), Theme.Dp(4), 0);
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

        private static void SiraLista(Control roditelj)
        {
            foreach (Control c in roditelj.Controls)
            {
                var k = c as ComboBox;
                if (k != null) k.DropDownWidth = Theme.Dp(380);
                else SiraLista(c);
            }
        }

        private static Control Odeljak(string naslov, Control vrh, Control sadrzaj)
        {
            var p = new Panel { Dock = DockStyle.Fill, Padding = new Padding(Theme.Dp(6), Theme.Dp(2), Theme.Dp(6), Theme.Dp(4)) };
            sadrzaj.Dock = DockStyle.Fill;
            p.Controls.Add(sadrzaj);
            if (vrh != null) { vrh.Dock = DockStyle.Top; p.Controls.Add(vrh); }
            p.Controls.Add(new Label { Text = naslov, Dock = DockStyle.Top, Height = Theme.Dp(22), Font = Theme.Tekstualni(10f, true), ForeColor = Theme.Tekst });
            return p;
        }

        private void PrimeniNoviIzgled()
        {
            var izgled = new IzgledForme(this, "Priprema / Porudžbine", "JOBS – agent CimProvera (test; ručni unos samo u privremene tabele)", null,
                () => prikazanPosao.HasValue ? "#" + prikazanPosao.Value : "");
            // v3.4.0 (P4): jedna kartica rasporeda – pravac 1 i pravac 2 (vodoravno) jedan ispod drugog, „Opšti podaci“ uspravno (v3.7.0: levo)
            izgled.Mreza.MaxKolona = 1;

            // v3.3.7 (K2): ETA po pravcu umesto ETD na relaciji (kolona ETD ostaje u bazi, forma je više ne prikazuje); bez OP_931 – ETD kao ranije
            try { imaEta = Saobracaj.Planiranje.Podaci.TmpCimRepo.ImaOp931(); } catch (Exception) { imaEta = false; }
            // v3.3.14.1 (B3): „X (u.m. Y)“ – stanica X, utovarno mesto Y po pravcu: izbor iz šifarnika stanica ili tekst (mesto koga nema u šifarniku)
            try { imaUm = Saobracaj.Planiranje.Podaci.TmpCimRepo.ImaOp932(); } catch (Exception) { imaUm = false; }

            // ista polja i nazivi kao forma JOBS; v3.4.0 (P4): i stanice 1/2/3 (i ETD bez OP_931) iz ukinute kartice „Relacija“
            poljaOpste.Prikaz("ID", "Šifra")
                .Prikaz("Referenca", "Referenca / broj voza")   // v3.8.2 (APP1): unosi se samo kod novog posla
                .Izbor("PlatilacID", "Platilac", true)
                .Izbor("OrganizatorID", "Organizator", true)
                .Izbor("TipPrevozaID", "Tip prevoza", true)
                .Izbor("OtpravnaID", "Otpravna")
                .Izbor("UputnaID", "Uputna")
                .Izbor("Stanica1ID", "Stanica preuzimanja (1)", true)
                .Izbor("Stanica2ID", "Stanica utovara/istovara (2)", true)
                .Izbor("Stanica3ID", "Stanica predaje (3)", true)
                .Izbor("Status", "Status JOBS");
            if (!imaEta) poljaOpste.Datum("ETD", "ETD", true, true);
            poljaOpste.Tekst("Napomena", "Napomena", true, Theme.Dp(40));

            // v3.4.0 (P4): po pravcu prvo operater (pravac 1: preuzima od, pravac 2: predaje), ETA pravca i utovarno mesto, pa roba
            poljaRoba1.Izbor("PreuzimaOdID", "Preuzima od operatera");
            poljaRoba2.Izbor("PredajeOperateruID", "Predaje operateru");
            poljaRoba1.Izbor("PredajeOperateruID", "Predaje operateru (tranzit)");   // v3.8.2 (B12): tranzit nema pravac 2 – njegov prevoznik je na pravcu 1
            if (imaEta)
            {
                poljaRoba1.Datum("ETA1", "ETA – dolazak", true, true);
                poljaRoba2.Datum("ETA2", "ETA – odlazak", true, true);
            }
            if (imaUm)
            {
                poljaRoba1.Izbor("UtovarnoMesto1ID", "Utovarno mesto (1)").Tekst("UtovarnoMesto1Tekst", "Utovarno mesto 1 – tekst");
                poljaRoba2.Izbor("UtovarnoMesto2ID", "Utovarno mesto (2)").Tekst("UtovarnoMesto2Tekst", "Utovarno mesto 2 – tekst");
            }
            // v3.3.1 (F1): pošiljalac i primalac grupe – izbor iz dbo.Partnerji (sa praznom vrednošću), kao Platilac; bez OP_928 polja nema
            if (imaPartnere)
            {
                poljaRoba1.Izbor("PosiljalacID1", "Pošiljalac 1").Izbor("PrimalacID1", "Primalac 1");
                poljaRoba2.Izbor("PosiljalacID2", "Pošiljalac 2").Izbor("PrimalacID2", "Primalac 2");
            }
            poljaRoba1.Izbor("NHM1", "NHM 1").Izbor("SerijaKola1", "Serija kola 1").BrojPrazno("BrojKola1", "Broj kola 1").BrojPrazno("Duzina1", "Dužina 1 (m)")
                .BrojPrazno("Bruto1", "Bruto 1 (t)").BrojPrazno("Neto1", "Neto težina 1 (t)").Tekst("RIDBroj1", "RID broj 1").Tekst("OMBroj1", "OM broj 1");
            poljaRoba2.Izbor("NHM2", "NHM 2").Izbor("SerijaKola2", "Serija kola 2").BrojPrazno("BrojKola2", "Broj kola 2").BrojPrazno("Duzina2", "Dužina 2 (m)")
                .BrojPrazno("Bruto2", "Bruto 2 (t)").BrojPrazno("Neto2", "Neto težina 2 (t)").Tekst("RIDBroj2", "RID broj 2").Tekst("OMBroj2", "OM broj 2");
            // v3.8.4 (B8): stanje bezbednosnih listova po pravcu („1 od 2“) – samo prikaz; bez OP_945 polja nema
            if (imaSds) { poljaRoba1.Prikaz("Sds1", "SDS (bezbednosni listovi) 1"); poljaRoba2.Prikaz("Sds2", "SDS (bezbednosni listovi) 2"); }
            // v3.3.6 (O): napomena korisnika po pravcu – ručni unos (agent je nikad ne piše); bez OP_929 polja nema
            if (imaOp929)
            {
                poljaRoba1.Tekst("NapomenaKorisnika1", "Napomena – dolazak (1)", true, Theme.Dp(40));
                poljaRoba2.Tekst("NapomenaKorisnika2", "Napomena – odlazak (2)", true, Theme.Dp(40));
            }
            Zakljucaj(poljaOpste, KoloneOpste);
            ((TextBox)poljaOpste.Polje("ID")).ReadOnly = true;
            Zakljucaj(poljaRoba1, KoloneRobe(1));
            Zakljucaj(poljaRoba1, "PredajeOperateruID");
            Zakljucaj(poljaRoba2, KoloneRobe(2));
            // v3.4.0 (P4): kartice pravca su vodoravne – do 4 kolone polja (najmanje 180 px po koloni, uže → manje kolona)
            poljaRoba1.Kartica.BrojKolona = poljaRoba2.Kartica.BrojKolona = 4;
            // uža kolona ne sme da seče naziv u padajućoj listi: lista je šira od polja
            foreach (UredjivacReda u in SvaPolja) SiraLista(u.Kartica);
            // v3.7.0 (APP, korisnik 21.12. 10:12): „Opšti podaci“ u levom delu, pravci 1 i 2 desno od njih
            izgled.Mreza.Dodaj(new KarticeLevoDesno(poljaRoba1.Kartica, poljaRoba2.Kartica, poljaOpste.Kartica) { UspravnaLevo = true });

            // filteri koje tmp tabela podržava (period upisa, tekst, izvor, prazna polja) i dugmad „Osveži“ i „Otvori teretnicu“
            dtOd.Value = DateTime.Today.AddDays(-7); dtDo.Value = DateTime.Today;
            dtOd.Width = dtDo.Width = Theme.Dp(110);
            txtTrazi.Width = Theme.Dp(220);
            cboIzvor.Items.AddRange(new object[] { "Svi izvori", "Agent", "Provera", "Alat" });
            cboIzvor.SelectedIndex = 1;
            cboIzvor.Width = Theme.Dp(110);
            FlowLayoutPanel traka = Traka(
                new Label { Text = "Upisano od" }, dtOd, new Label { Text = "do" }, dtDo,
                new Label { Text = "Traži" }, txtTrazi, new Label { Text = "Izvor" }, cboIzvor, chkPrazni, chkCeka,
                EkranOP.Dugme("Osveži", (s, e) => { var _ = Osvezi(); }),
                EkranOP.Dugme("Otvori teretnicu", (s, e) => OtvoriTeretnicu()),
                btnIzmeni, btnNovi, btnSacuvaj, btnOdustani,
                EkranOP.Dugme("Otvori dokument", (s, e) => OtvoriDokument()),
                btnPripojenPoslu, btnNajava, btnOtvoriNajavu, btnOtvoriTeretnicuNajave, btnUskladjena, lblNajava,
                lblStanje);
            btnNajava.Click += (s, e) => PrebaciUNajavu();
            btnOtvoriNajavu.Click += (s, e) => { if (prebacenaNajava.HasValue) OtvoriNajavu(prebacenaNajava.Value); };
            btnOtvoriTeretnicuNajave.Click += (s, e) => { if (prebacenaTeretnica.HasValue) OtvoriTeretnicuNajave(prebacenaTeretnica.Value); };
            btnIzmeni.Click += (s, e) => PocniIzmenu();
            btnUskladjena.Click += (s, e) => NajavaUskladjena();
            btnUskladjena.Visible = false;
            btnSacuvaj.Click += (s, e) => SacuvajIzmene();
            btnOdustani.Click += (s, e) => { novi = false; UrediMod(false); Prikazi(prikazanPosao); };
            btnNovi.Click += (s, e) => PocniNovi();
            btnSacuvaj.Visible = btnOdustani.Visible = false;
            txtTrazi.KeyDown += (s, e) => { if (e.KeyCode != Keys.Enter) return; e.SuppressKeyPress = true; var _ = Osvezi(); };
            chkPrazni.CheckedChanged += (s, e) => { var _ = Osvezi(); };
            chkCeka.CheckedChanged += (s, e) => { var _ = Osvezi(); };
            btnPripojenPoslu.Click += (s, e) => OtvoriPripojenPosao();
            cboIzvor.SelectedIndexChanged += (s, e) => { if (Visible) { var _ = Osvezi(); } };

            // v3.2.3 (C2): red sa ručno unetim poljima; ETD bez vrednosti je prazan i posle čekiranja dobija format
            lblRucno.Dock = DockStyle.Top;
            lblRucno.Height = Theme.Dp(20);
            lblRucno.ForeColor = System.Drawing.Color.FromArgb(0x1F, 0x4E, 0x99);
            lblRucno.Font = Theme.Tekstualni(9f, true);
            lblRucno.Padding = new Padding(Theme.Dp(8), 0, 0, 0);
            foreach (var (u0, k0) in new[] { (poljaOpste, "ETD"), (poljaRoba1, "ETA1"), (poljaRoba2, "ETA2") })
            {
                DateTimePicker dp = null;
                try { dp = u0.Polje(k0) as DateTimePicker; } catch (System.Collections.Generic.KeyNotFoundException) { }
                if (dp != null) dp.ValueChanged += (s, e) => FormatETD();
            }
            lblNepronadjeno.Dock = DockStyle.Top;
            lblNepronadjeno.Height = Theme.Dp(20);
            lblNepronadjeno.ForeColor = BojaNepronadjenog;
            lblNepronadjeno.Font = Theme.Tekstualni(9f, true);
            lblNepronadjeno.Padding = new Padding(Theme.Dp(8), 0, 0, 0);

            tabJobs.SelectionChanged += (s, e) => { IzabranPosao(); izgled.OsveziZaglavlje(); };
            tabJobs.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) OtvoriTeretnicu(); };
            tabJobs.CellFormatting += Oboji;
            tabJobs.DataBindingComplete += (s, e) =>
            {
                tabJobs.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
                if (tabJobs.Columns.Contains("ETD")) { tabJobs.Columns["ETD"].DefaultCellStyle.Format = "dd.MM.yyyy HH:mm"; tabJobs.Columns["ETD"].Visible = !imaEta; }
                foreach (var ce in new[] { "ETA 1", "ETA 2" }) if (tabJobs.Columns.Contains(ce)) tabJobs.Columns[ce].DefaultCellStyle.Format = "dd.MM.yyyy HH:mm";
                if (tabJobs.Columns.Contains("Kreirano")) tabJobs.Columns["Kreirano"].DefaultCellStyle.Format = "dd.MM.yyyy HH:mm";
                if (tabJobs.Columns.Contains("PripojenSifra")) tabJobs.Columns["PripojenSifra"].Visible = false;
            };
            foreach (DataGridView g in new[] { tabDokumenti, tabPoreklo, tabIstorija, tabAgent, tabSds })
            {
                g.Dock = DockStyle.Fill;
                var gg = g;
                gg.DataBindingComplete += (s, e) =>
                {
                    gg.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells;
                    foreach (DataGridViewColumn k in gg.Columns)
                        if (k.ValueType == typeof(DateTime)) k.DefaultCellStyle.Format = "dd.MM.yyyy HH:mm";
                };
            }
            // v3.2.3 (C3): dvoklik na dokument otvara fajl iz foldera posla
            tabDokumenti.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) OtvoriDokument(); };
            tabDokumenti.DataBindingComplete += (s, e) => { if (tabDokumenti.Columns.Contains("PutanjaFajla")) tabDokumenti.Columns["PutanjaFajla"].HeaderText = "Fajl u folderu posla"; };
            tabSds.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) OtvoriSds(); };
            tabSds.CellFormatting += (s, e) => { if (e.Value is string v && v == "NEDOSTAJE") { e.CellStyle.ForeColor = BojaNepronadjenog; e.CellStyle.Font = Theme.Tekstualni(9f, true); } };
            tabSds.DataBindingComplete += (s, e) => { if (tabSds.Columns.Contains("PutanjaFajla")) tabSds.Columns["PutanjaFajla"].Visible = false; };
            tabPoreklo.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
            tabIstorija.DefaultCellStyle.WrapMode = DataGridViewTriState.True;

            // kartica „Agent“: podaci agenta odvojeni od dela koji je identičan formi JOBS
            var agent = new TabControl { Dock = DockStyle.Fill };
            var strAgent = new TabPage("Agent");
            var strDokumenti = new TabPage("Dokumenti");
            var strPoreklo = new TabPage("Poreklo polja");
            var strIstorija = new TabPage("Istorija");
            var strNapomena = new TabPage("Napomena (tekst maila)");
            txtNapomena.Dock = DockStyle.Fill;
            txtNapomena.Font = Theme.Tekstualni(9f);
            strAgent.Controls.Add(tabAgent);
            strDokumenti.Controls.Add(tabDokumenti);
            strPoreklo.Controls.Add(tabPoreklo);
            strIstorija.Controls.Add(tabIstorija);
            strNapomena.Controls.Add(txtNapomena);
            foreach (var t in new[] { strAgent, strDokumenti, strPoreklo, strIstorija, strNapomena }) agent.TabPages.Add(t);
            if (imaSds) { var strSds = new TabPage("SDS"); strSds.Controls.Add(tabSds); agent.TabPages.Insert(2, strSds); }
            ThemeApplier.Apply(agent);
            ThemeApplier.TabeviNovogIzgleda(agent);

            var podela = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, SplitterWidth = Theme.Dp(6) };
            podela.Panel1.Controls.Add(Odeljak("JOBS (planiranje.tmpJobs)", null, tabJobs));
            podela.Panel2.Controls.Add(Odeljak("Agent – podaci izabranog posla", null, agent));
            podela.SizeChanged += (s, e) => { if (podela.Width > Theme.Dp(200)) podela.SplitterDistance = (int)(podela.Width * 0.55); };

            var okvir = new Panel();
            okvir.Controls.Add(podela);
            okvir.Controls.Add(lblRucno);
            okvir.Controls.Add(lblNepronadjeno);
            okvir.Controls.Add(traka);

            Load += (s, e) => { var _ = UcitajSifarnike(); };
            izgled.Zavrsi(okvir, 1500, 900);
        }
    }
}
