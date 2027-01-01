using System;
using System.Drawing;
using System.Windows.Forms;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Forme
{
    public partial class frmOPJobs
    {
        // Uska traka u jednom redu, isto kao na ekranu Taskovi.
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
                t.Controls.Add(c);
            }
            return t;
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

        // Duge liste (stanice, partneri) se pretražuju kucanjem.
        private void Pretraga(UredjivacReda u, params string[] kolone)
        {
            foreach (string k in kolone)
            {
                var c = (ComboBox)u.Polje(k);
                c.AutoCompleteSource = AutoCompleteSource.ListItems;
                c.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
            }
        }

        private void PrimeniNoviIzgled()
        {
            var izgled = new IzgledForme(this, "Transport / Planiranje", "JOBS", null);
            izgled.Mreza.MaxKolona = 4;

            poljaOpste.Prikaz("ID", "Šifra")
                .Izbor("PlatilacID", "Platilac", true)
                .Izbor("PonPPonZap", "Stavka ponude (naziv | količina EM | količina 2 EM 2 | ponuda)", true)
                .Izbor("OrganizatorID", "Organizator", true)
                .Izbor("TipPrevozaID", "Tip prevoza", true)
                .Izbor("OtpravnaID", "Otpravna")
                .Izbor("UputnaID", "Uputna")
                .Izbor("Status", "Status JOBS")
                .Tekst("Napomena", "Napomena", true, Theme.Dp(40));
            poljaRelacija.Izbor("PreuzimaOdID", "Preuzima od operatera", true)
                .Izbor("PredajeOperateruID", "Predaje operateru", true)
                .Izbor("Stanica1ID", "Stanica preuzimanja (1)", true)
                .Izbor("Stanica2ID", "Stanica istovara (2) – drugi pravac", true)
                .Izbor("Stanica3ID", "Stanica predaje (3)", true)
                .Datum("ETD", "ETD", true, true);
            poljaRoba1.Izbor("NHM1", "NHM 1").BrojPrazno("Bruto1", "Bruto 1 (t)").BrojPrazno("BrojKola1", "Broj kola 1").Izbor("SerijaKola1", "Serija kola 1")
                .BrojPrazno("Duzina1", "Dužina 1 (m)").BrojPrazno("Neto1", "Neto težina 1 (t)").Tekst("RIDBroj1", "RID broj 1").Tekst("OMBroj1", "OM broj 1");
            poljaRoba2.Izbor("NHM2", "NHM 2").BrojPrazno("Bruto2", "Bruto 2 (t)").BrojPrazno("BrojKola2", "Broj kola 2").Izbor("SerijaKola2", "Serija kola 2")
                .BrojPrazno("Duzina2", "Dužina 2 (m)").BrojPrazno("Neto2", "Neto težina 2 (t)").Tekst("RIDBroj2", "RID broj 2").Tekst("OMBroj2", "OM broj 2");
            Pretraga(poljaOpste, "PlatilacID", "PonPPonZap", "OrganizatorID", "OtpravnaID", "UputnaID");
            // Stavke ponude zavise od platioca: promena platioca učitava njegove stavke i briše izbor.
            ((ComboBox)poljaOpste.Polje("PlatilacID")).SelectionChangeCommitted += (s, e) => PlatilacPromenjen();
            // Platilac izabran kucanjem (pretraga) ne javlja SelectionChangeCommitted.
            poljaOpste.Polje("PlatilacID").Leave += (s, e) => PlatilacPromenjen();
            Pretraga(poljaRelacija, "PreuzimaOdID", "PredajeOperateruID", "Stanica1ID", "Stanica2ID", "Stanica3ID");
            Pretraga(poljaRoba1, "NHM1");
            Pretraga(poljaRoba2, "NHM2");
            ((ComboBox)poljaRelacija.Polje("Stanica2ID")).SelectedIndexChanged += (s, e) => OmoguciPravac2();
            foreach (UredjivacReda u in SvaPolja) izgled.Mreza.Dodaj(u.Kartica);

            FlowLayoutPanel traka = Traka(
                EkranOP.Dugme("Novi", (s, e) => Novi()),
                EkranOP.Dugme("Sačuvaj", (s, e) => { var _ = Sacuvaj(); }),
                EkranOP.Dugme("Obriši", (s, e) => { var _ = Obrisi(); }),
                EkranOP.Dugme("Osveži", (s, e) => { var _ = Osvezi(); }),
                EkranOP.Dugme("Poništi filtere", (s, e) => PonistiFiltere()),
                EkranOP.Dugme("Filtriraj po platiocu", (s, e) => FiltrirajPoPlatiocu()),
                chkSvi, new Label { Text = "Taskovi" }, cboTaskovi,
                EkranOP.Dugme("Dokumentacija", (s, e) => OtvoriDokumentaciju()),
                EkranOP.Dugme("Teretnica", (s, e) => { var _ = OtvoriTeretnice(); }),
                EkranOP.Dugme("Štampaj", (s, e) => { var _ = Stampaj(); }),
                EkranOP.Dugme("Pošalji email", (s, e) => { var _ = PosaljiMail(); }),
                EkranOP.Dugme("Excel kašnjenja", (s, e) => { var _ = ExcelKasnjenja(); }),
                EkranOP.Dugme("LOG", (s, e) => PrikaziLog()),
                EkranOP.Dugme("LOG svih", (s, e) => PrikaziLogSvih()),
                EkranOP.Dugme("Taskovi", (s, e) => OtvoriTaskove()),
                EkranOP.Dugme("Gantogram taskova", (s, e) => OtvoriGantogram()),
                EkranOP.Dugme("Gantogram lokomotiva", (s, e) => OtvoriGantogramZauzetosti(frmOPGanttTaskova.Vrsta.Lokomotive)),
                EkranOP.Dugme("Gantogram osoblja", (s, e) => OtvoriGantogramZauzetosti(frmOPGanttTaskova.Vrsta.Osoblje)),
                EkranOP.Dugme("Prenesi najave u JOBS (privremeno)", (s, e) => { var _ = PrenesiNajave(); }),
                EkranOP.Dugme("Test: izbor najava", (s, e) => { var _ = TestOkruzenjeNapravi(); }),
                EkranOP.Dugme("Test: obriši JOBS i taskove", (s, e) => { var _ = TestOkruzenjeObrisi(); }),
                lblStanje);
            chkSvi.CheckedChanged += (s, e) => { var _ = Osvezi(); };
            // Redosled stavki prati FilterJobsTaskova.
            cboTaskovi.Items.AddRange(new object[] { "Svi", "Bez taskova", "Sa taskovima" });
            Saobracaj.Lokalizacija.Prevodilac.Lista(cboTaskovi);
            cboTaskovi.SelectedIndex = 0;
            cboTaskovi.Width = Theme.Dp(130);
            cboTaskovi.Font = Theme.Tekstualni(9.5f);
            cboTaskovi.Margin = new Padding(0, Theme.Dp(4), Theme.Dp(6), 0);
            cboTaskovi.SelectedIndexChanged += (s, e) => { if (Visible) { var _ = Osvezi(); } };

            // Izbor u tabeli JOBS prikazuje posao; desni klik nudi izbor rute i dokumentaciju.
            tabelaJobs.RedIzabran += r => { var _ = Prikazi(Convert.ToInt32(r["Sifra"])); };
            tabelaJobs.DodajUMeni("Izaberi rutu…", () => { var _ = IzaberiRutu(); });
            // Dvoklik na task bira njegovu rutu i trase.
            tabTaskovi.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0 && !EkranOP.UcitavaSe(this)) { var _ = IzaberiRutu(true); } };
            tabelaJobs.DodajUMeni("Dokumentacija…", OtvoriDokumentaciju);
            tabelaJobs.DodajUMeni("Teretnica…", () => { var _ = OtvoriTeretnice(); });
            tabelaJobs.DodajUMeni("Štampaj…", () => { var _ = Stampaj(); });
            tabelaJobs.DodajUMeni("Pošalji email…", () => { var _ = PosaljiMail(); });
            tabelaJobs.DodajUMeni("Gantogram taskova i kašnjenja…", OtvoriGantogram);
            tabelaJobs.DodajUMeni("Gantogram lokomotiva…", () => OtvoriGantogramZauzetosti(frmOPGanttTaskova.Vrsta.Lokomotive));
            tabelaJobs.DodajUMeni("Gantogram osoblja…", () => OtvoriGantogramZauzetosti(frmOPGanttTaskova.Vrsta.Osoblje));
            tabTaskovi.DataBindingComplete += (s, e) =>
            {
                tabTaskovi.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
                if (tabTaskovi.Columns.Contains(KolonaAktivan)) tabTaskovi.Columns[KolonaAktivan].ToolTipText = "Klik menja: neaktivan task ne ulazi u gantograme i Ponudu osoblja.";
            };
            tabTaskovi.CellContentClick += (s, e) => KlikNaTask(e);
            // Neaktivan task je siv, kao storniran na ekranu Taskovi.
            tabTaskovi.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0 || !tabTaskovi.Columns.Contains(KolonaAktivan)) return;
                object v = tabTaskovi.Rows[e.RowIndex].Cells[KolonaAktivan].Value;
                if (v is bool && !(bool)v) { e.CellStyle.ForeColor = Theme.TekstSporedni; e.CellStyle.BackColor = Theme.Pozadina; }
            };
            lblTaskovi.Dock = DockStyle.Top;
            lblTaskovi.Height = Theme.Dp(20);
            lblTaskovi.ForeColor = Theme.TekstSporedni;

            podela = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, SplitterWidth = Theme.Dp(6), BackColor = Theme.Pozadina2 };
            podela.Panel1.BackColor = Color.White;
            podela.Panel2.BackColor = Color.White;
            podela.Panel1.Controls.Add(Odeljak("JOBS", null, tabelaJobs.Grid));
            podela.Panel2.Controls.Add(Odeljak("Taskovi izabranog posla", lblTaskovi, tabTaskovi));
            podela.SizeChanged += (s, e) => { if (podela.Width > Theme.Dp(200)) podela.SplitterDistance = (int)(podela.Width * 0.55); };

            // Delovi ekrana se sakrivaju kao na ekranu Taskovi; prostor sakrivenog dela preuzimaju ostali.
            trakaPrikaza = Traka(new Label { Text = "Prikaži:" }, chkPrikazGlavni, chkPrikazJobs, chkPrikazTaskova);
            trakaPrikaza.Padding = new Padding(Theme.Dp(8), 0, Theme.Dp(8), Theme.Dp(2));
            foreach (CheckBox c in new[] { chkPrikazGlavni, chkPrikazJobs, chkPrikazTaskova })
            {
                c.Checked = true;
                CheckBox ovaj = c;
                c.CheckedChanged += (s, e) => PrikaziDelove(ovaj);
            }

            var okvir = new Panel();
            okvir.Controls.Add(podela);

            Load += (s, e) => { var _ = UcitajSifarnike(); };
            this.izgled = izgled;
            izgled.Zavrsi(okvir, 1500, 900);
            // Akcije i „Prikaži:“ su na vrhu, iznad polja posla (korisnik 31.12.2026); tabele ostaju dole.
            traka.BackColor = Color.White;
            trakaPrikaza.BackColor = Color.White;
            izgled.DodajIspodZaglavlja(traka);
            izgled.DodajIspodZaglavlja(trakaPrikaza);
        }

        private readonly CheckBox chkPrikazGlavni = new CheckBox { Text = "Glavni deo" };
        private readonly CheckBox chkPrikazJobs = new CheckBox { Text = "Tabela JOBS" };
        private readonly CheckBox chkPrikazTaskova = new CheckBox { Text = "Tabela taskova" };
        private IzgledForme izgled;
        private SplitContainer podela;
        private FlowLayoutPanel trakaPrikaza;

        // Glavni deo su kartice sa poljima posla; tabele JOBS i taskova dele donji deo. Jedan deo uvek ostaje vidljiv.
        private void PrikaziDelove(CheckBox promenjen)
        {
            bool glavni = chkPrikazGlavni.Checked, jobs = chkPrikazJobs.Checked, taskovi = chkPrikazTaskova.Checked;
            if (!glavni && !jobs && !taskovi)
            {
                promenjen.Checked = true;
                return;
            }
            // SplitContainer ne dozvoljava da oba dela budu skrivena, zato se prvo otvara ono što ostaje.
            podela.Panel1Collapsed = false;
            podela.Panel2Collapsed = false;
            if (!jobs && taskovi) podela.Panel1Collapsed = true;
            if (jobs && !taskovi) podela.Panel2Collapsed = true;
            podela.Visible = jobs || taskovi;
            // Trake su iznad polja, pa od donjeg dela bez tabela ne ostaje ništa.
            izgled.PrikaziDelove(glavni, jobs || taskovi, 0);
        }
    }
}
