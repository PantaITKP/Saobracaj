using System;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Tema;
using Saobracaj.Tema.Controls;
using ContextMenuStrip = Saobracaj.Lokalizacija.PrevedeniMeni;

namespace Saobracaj.Planiranje.Forme
{
    public partial class frmOPOsoblje
    {
        private void PrimeniNoviIzgled()
        {
            var izgled = new IzgledForme(this, "Transport / Šifarnici planiranja", "Osoblje i kvalifikacije", null);

            // Dorada 2, faza 2: grid je jedini unos podataka radnika (OP_OsobljePlan) i čuva se dugmetom Sačuvaj.
            // Ime i status se samo prikazuju (dbo.Delavci). Iznad grida su filteri i dugmad.
            cbPrikaz.Items.AddRange(new object[] { "Aktivni", "Svi" });
            Saobracaj.Lokalizacija.Prevodilac.Lista(cbPrikaz);
            cbPrikaz.SelectedIndex = 0;
            kartOsobe.Polje(new Label { Text = "Prikaz" }, cbPrikaz);
            kartOsobe.Polje(new Label { Text = "Pretraga po imenu" }, txtIme);
            kartOsobe.Polje(new Label { Text = "Stanica" }, cbStanica);
            kartOsobe.Cekiranja(cekUloge);
            kartOsobe.Cekiranja(cekZvMasinovodje, cekZvOstalo);   // 020 (D): filter po zvanju (šifra radnog mesta)
            kartOsobe.Tekst(new Label { Text = "Uloge: prikazuje se radnik sa bilo kojom čekiranom ulogom; bez čekiranja – sve. Stanica: matična, stanica na terenu ili stanica premeštaja i terena po periodu (od danas). Klik na zaglavlje: filter (Šifra, Radnik, Turnus i sortiranje). Turnus: prazno = bez turnusa; datum početka se određuje pri generisanju po mesecu. Teren: čekiranje otvara unos terena, dupli klik na „Stanica na terenu“ ga menja; narandžast red = Teren bez važećeg perioda. Desni klik: Prikaži turnus. Uklanjanje radnika je odčekiranje „Aktivan“. Odsustva: panel izabranog radnika (godišnji, slobodan, lekarski, bolovanje, ostalo); Smena danas / sutra prikazuje odsustvo. Radnik crveno = lekarski istekao (ne planira se), narandžasto = ističe za " + DanaDoIsteka + " dana ili manje." });
            kartOsobe.Dugmad(
                EkranOP.Dugme("Sačuvaj", (s, e) => SacuvajOsobe()),
                EkranOP.Dugme("Dodaj radnika", (s, e) => { var _ = DodajRadnika(); }),
                EkranOP.Dugme("Osveži", (s, e) => { var _ = Osvezi(); }),
                EkranOP.Dugme("Premeštaj", (s, e) => OtvoriPremestaj()),
                EkranOP.Dugme("Odsustva", (s, e) => { var _ = OtvoriOdsustva(); }),
                EkranOP.Dugme("Kod kuće (kalendar)…", (s, e) => { var _ = KodKuceKalendar(); }),
                EkranOP.Dugme("Gantogram osoblja", (s, e) => OtvoriGantogram()));
            cbPrikaz.SelectedIndexChanged += (s, e) => PrimeniFilter();
            txtIme.TextChanged += (s, e) => PrimeniFilter();
            foreach (CheckBox c in cekUloge) c.CheckedChanged += (s, e) => PrimeniFilter();
            cekZvMasinovodje.CheckedChanged += (s, e) => PrimeniFilter();
            cekZvOstalo.CheckedChanged += (s, e) => PrimeniFilter();
            cbStanica.SelectedIndexChanged += (s, e) => { if (!punimStanice) PrimeniFilter(); };
            // Meni filtera u zaglavlju dobija sortiranje samo za Šifru i Radnika.
            var filterZaglavlja = Saobracaj.Agenti_jobs.GridColumnFilters.Za(tabOsoblje);
            if (filterZaglavlja != null)
            {
                filterZaglavlja.MozeSortiranje = c => c.Name == "DeSifra" || c.Name == "Naziv" || c == cmbTurnus || c.Name == "SmenaDanas" || c.Name == "SmenaSutra"
                                                  || c == cmbMaticna || c == cmbOJ || c.Name == KolonaPotvrde;
                filterZaglavlja.Sortiraj = SortirajOsobe;
                filterZaglavlja.Prikaz = PrikazZaFilter;
            }

            // Kolone definiše forma, jednom, pre prvog učitavanja; grid ih ne pravi iz izvora podataka, pa se sirovi ID-jevi
            // (MaticnaStanicaID, TerenStanicaID), RowVer, StatusDelavci i Izmenio nikad ne prikazuju.
            DefinisiKoloneOsoba();
            PostaviPotvrduOsoblja();
            tabOsoblje.SelectionChanged += (s, e) =>
            {
                if (panelPeriod != null && panelPeriod.Visible) BeginInvoke((Action)ProveriIzborPanela);
                if (tabOsoblje.SelectedRows.Count > 0) { var _ = PrikaziOsobu(); }
            };
            tabOsoblje.DataBindingComplete += (s, e) =>
            {
                tabOsoblje.ReadOnly = false;
                foreach (DataGridViewColumn c in tabOsoblje.Columns)
                    c.ReadOnly = !(CekiranjaOsobe.Contains(c.Name) || c == cmbMaticna || (c == cmbOJ && OsobljeRepo.ImaOJ) || (c == cmbTurnus && OsobljeRepo.ImaTurnus) || c.Name == "Napomena"
                                   || (c == cmbTeren && !OsobljeStanicaRepo.Postoji));
                if (e.ListChangedType == System.ComponentModel.ListChangedType.Reset) PrimeniFilter();
            };
            // Čekiranje i izbor iz combo-a moraju odmah da uđu u izvor podataka, da bi Sačuvaj video izmenu.
            tabOsoblje.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (tabOsoblje.IsCurrentCellDirty && !(tabOsoblje.CurrentCell is DataGridViewTextBoxCell)) tabOsoblje.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            tabOsoblje.CellValueChanged += TerenPromenjen;
            tabOsoblje.CellBeginEdit += (s, e) =>
            {
                if (e.RowIndex >= 0 && tabOsoblje.Columns[e.ColumnIndex] == cmbTeren && !TerenCekiran(e.RowIndex)) e.Cancel = true;
            };
            // Stanica na terenu se menja kroz panel (usklađena sa zapisom TEREN): dupli klik kod radnika na terenu.
            tabOsoblje.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex < 0 || e.ColumnIndex < 0 || tabOsoblje.Columns[e.ColumnIndex] != cmbTeren || !TerenCekiran(e.RowIndex)) return;
                OtvoriTeren(RedGrida(tabOsoblje, e.RowIndex), false);
            };
            // Desni klik na red: „Turnus radnika…“ (generisani plan radnika – glavna stavka) i „Pravila turnusa…“ (pravila turnusa radnika).
            var meni = new ContextMenuStrip();
            var turnusRadnika = new ToolStripMenuItem("Turnus radnika…", null, (s, e) => OtvoriTurnusRadnika(null));
            turnusRadnika.Font = new Font(turnusRadnika.Font, FontStyle.Bold);
            turnusRadnika.ToolTipText = "Generisani plan radnika po mesecima (smene, odsustva, potvrde, kod kuće). Isto: dupli klik na „Smena danas“ / „Smena sutra“.";
            meni.Items.Add(turnusRadnika);
            ToolStripItem prikaziTurnus = meni.Items.Add("Pravila turnusa…", null, (s, e) => PrikaziTurnus());
            prikaziTurnus.ToolTipText = "Pravila turnusa radnika (forma Turnusi, tab Pravila).";
            tabOsoblje.CellMouseDown += (s, e) =>
            {
                if (e.Button != MouseButtons.Right || e.RowIndex < 0 || e.ColumnIndex < 0 || !tabOsoblje.Rows[e.RowIndex].Visible) return;
                if (!tabOsoblje.Rows[e.RowIndex].Selected) tabOsoblje.CurrentCell = tabOsoblje.Rows[e.RowIndex].Cells["Naziv"];
                DataRow r = RedGrida(tabOsoblje, e.RowIndex);
                turnusRadnika.Enabled = r != null;
                prikaziTurnus.Enabled = r != null && !r.IsNull("TurnusID");
                meni.Show(Cursor.Position);
            };
            // Dupli klik na „Smena danas“ / „Smena sutra“: Turnus radnika (izabran taj dan).
            tabOsoblje.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
                string ime = tabOsoblje.Columns[e.ColumnIndex].Name;
                if (ime != "SmenaDanas" && ime != "SmenaSutra") return;
                if (!tabOsoblje.Rows[e.RowIndex].Selected) tabOsoblje.CurrentCell = tabOsoblje.Rows[e.RowIndex].Cells["Naziv"];
                OtvoriTurnusRadnika(ime == "SmenaSutra" ? DateTime.Today.AddDays(1) : DateTime.Today);
            };
            tabOsoblje.CellFormatting += (s, e) =>
            {
                DataRow red = RedGrida(tabOsoblje, e.RowIndex);
                if (red != null && e.ColumnIndex >= 0 && (tabOsoblje.Columns[e.ColumnIndex].Name == "SmenaDanas" || tabOsoblje.Columns[e.ColumnIndex].Name == "SmenaSutra"))
                {
                    BojaSmene(red, tabOsoblje.Columns[e.ColumnIndex].Name + "Tip", e.CellStyle);
                    return;
                }
                if (red != null && e.ColumnIndex >= 0 && tabOsoblje.Columns[e.ColumnIndex].Name == "Naziv")
                {
                    BojaLekarskog(red, e.CellStyle);
                    return;
                }
                if (red != null && TerenBezPerioda(red))
                {
                    e.CellStyle.BackColor = BojaTerenIstekao;
                    e.CellStyle.SelectionBackColor = BojaTerenIstekaoIzabran;
                }
                // Red bez Terena: ćelija „Stanica na terenu“ je prazna, siva i ne može da se menja (CellBeginEdit).
                if (e.RowIndex >= 0 && e.ColumnIndex >= 0 && tabOsoblje.Columns[e.ColumnIndex] == cmbTeren && !TerenCekiran(e.RowIndex))
                {
                    e.CellStyle.BackColor = e.CellStyle.SelectionBackColor = BojaNeaktivno;
                    e.Value = "";
                    e.FormattingApplied = true;
                }
            };
            // OP_068: dan slave u „Smena danas / sutra“ – opis „Krsna slava: Nikoljdan“ (tekst kolone je „Slava – Nikoljdan“).
            tabOsoblje.CellToolTipTextNeeded += (s, e) =>
            {
                if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
                string ime = tabOsoblje.Columns[e.ColumnIndex].Name;
                if (ime != "SmenaDanas" && ime != "SmenaSutra") return;
                DataRow red = RedGrida(tabOsoblje, e.RowIndex);
                string ods = red == null || !red.Table.Columns.Contains(ime + "Ods") || red.IsNull(ime + "Ods") ? null : Convert.ToString(red[ime + "Ods"]).Trim();
                if (ods != Saobracaj.Planiranje.Pravila.TurnusPlan.Slava) return;
                string tekst = Convert.ToString(red[ime]).Trim();
                int crta = tekst.IndexOf('–');
                e.ToolTipText = "Krsna slava" + (crta >= 0 ? ": " + tekst.Substring(crta + 1).Trim() : "") + " – radnik ne radi";
            };
            // Vrednost koja nije u spisku stanica ne sme da sruši grid (PostaviStanice ih dodaje, ovo je samo zaštita).
            tabOsoblje.DataError += (s, e) => { e.ThrowException = false; };

            poljaTurnus.Izbor("TurnusID", "Turnus")
                .Datum("Od", "Prvi radni dan")
                .Datum("Do", "Važi do", moguPrazno: true)
                .Dugmad(EkranOP.Dugme("Dodeli", (s, e) => DodeliTurnus()));

            poljaOdsustvo.Izbor("DeSifra", "Zaposleni")
                .Izbor("RazlogID", "Razlog")
                .Izbor("OdobrioDeSifra", "Odobrio")
                .Datum("Od", "Od")
                .Datum("Do", "Do")
                .Tekst("Napomena", "Napomena")
                .Dugmad(
                    EkranOP.Dugme("Dodaj odsustvo", (s, e) => DodajOdsustvo()),
                    EkranOP.Dugme("Osveži", (s, e) => { var _ = OsveziOdsustva(); }));
            poljaOdsustvo.Kartica.Polje(new Label { Text = "Pregled od" }, dtPregledOd);
            poljaOdsustvo.Kartica.Polje(new Label { Text = "Pregled do" }, dtPregledDo);
            poljaOdsustvo.Kartica.Cekiranja(cekMasinovodje, cekPregledaci, cekVozovodje, cekManevristi, cekPomocnici, cekMasinovodjeManevre);
            EventHandler filter = (s, e) => { var _ = OsveziOdsustva(); };
            foreach (CheckBox c in new[] { cekMasinovodje, cekPregledaci, cekVozovodje, cekManevristi, cekPomocnici, cekMasinovodjeManevre }) c.CheckedChanged += filter;
            dtPregledOd.ValueChanged += filter;
            dtPregledDo.ValueChanged += filter;

            // Kvalifikacije: dve matrice i zajedničko čuvanje.
            var kartKval = new KarticaPolja("Poznavanje pruga i serija lokomotiva");
            kartKval.Tekst(new Label { Text = "Prikazani su aktivni radnici. Kvalifikacija bez roka je trajna, a istekla se ne računa pri planiranju." });
            kartKval.Tekst(new Label { Text = "Pruge: klik na praznu ćeliju = cela pruga bez roka; dvoklik ili desni klik → Uredi: deo pruge Od–Do i rok. „deo“ u ćeliji = radnik zna samo deo pruge (Od–Do u opisu ćelije). Serije: dvoklik → rok i napomena." });
            kartKval.Dugmad(
                EkranOP.Dugme("Sačuvaj", (s, e) => { var _ = SacuvajMatrice(); }),
                EkranOP.Dugme("Osveži", (s, e) => { var _ = OsveziMatrice(); }));
            kartKval.Dock = DockStyle.Top;
            var unutra = new TabControl { Dock = DockStyle.Fill };
            var sPruge = new TabPage("Poznavanje pruga");
            var sLok = new TabPage("Poznavanje serija");
            matricaPruga.Dock = DockStyle.Fill;
            matricaSerija.Dock = DockStyle.Fill;
            sPruge.Controls.Add(matricaPruga);
            sLok.Controls.Add(matricaSerija);
            unutra.TabPages.AddRange(new[] { sPruge, sLok });
            ThemeApplier.TabeviNovogIzgleda(unutra);

            // Zdravstveni pregledi: samo prikaz iz dbo.ZdravPreg; Ažuriraj prenosi važenje u „Lekarski pregled“ svih radnika.
            var kartPregledi = new KarticaPolja("Važenje lekarskog pregleda");
            kartPregledi.Dugmad(
                EkranOP.Dugme("Ažuriraj", (s, e) => { var _ = AzurirajLekarske(); }),
                EkranOP.Dugme("Poništi filtere", (s, e) => tabPregledi.PonistiFiltere()));
            kartPregledi.Tekst(new Label { Text = "Prikazani su aktivni mašinovođe, pregledači, vozovođe i manevristi. Za radnika sa više pregleda prikazuje se i važi najnoviji." });
            kartPregledi.Tekst(new Label { Text = "Crveno: istekao ili nema pregleda (Lekarski pregled nečekiran). Žuto: ističe za " + DanaDoIsteka + " dana ili manje." });
            tabPregledi.Kolona("DeSifra", "Šifra")
                .Kolona("DatumPregleda", "Datum pregleda", "dd.MM.yyyy")
                .Kolona("VaziMeseci", "Važi (meseci)")
                .Kolona("DatumIsteka", "Datum isteka", "dd.MM.yyyy")
                .Kolona("PreostaloDana", "Preostalo dana");
            tabPregledi.BojaReda = BojaPregleda;

            // Smene: obračun kao u izveštaju Broj smena, za poslednjih 30 dana i od početka meseca.
            var kartSmene = new KarticaPolja("Broj smena");
            kartSmene.Dugmad(
                EkranOP.Dugme("Osveži", (s, e) => { var _ = OsveziSmene(); }),
                EkranOP.Dugme("Poništi filtere", (s, e) => tabSmene.PonistiFiltere()));
            kartSmene.Tekst(lblPeriodSmena);
            kartSmene.Tekst(new Label { Text = "Smena iz evidencije aktivnosti: do 7 sati 0,5; od 7 do 17 sati 1; preko 17 sati 0. Bez smene: aktivnosti od tačno 0, 7 ili 17 sati i preko 17 sati." });
            tabSmene.Kolona("DeSifra", "Šifra")
                .Kolona("RadnoMesto", "Radno mesto")
                .Kolona("Smene30", "Smene 30 dana", "0.0")
                .Kolona("SmeneMesec", "Smene od 1. u mesecu", "0.0")
                .Kolona("Sati30", "Sati 30 dana", "0.##")
                .Kolona("SatiMesec", "Sati od 1. u mesecu", "0.##")
                .Kolona("BezSmene30", "Bez smene (30 dana)")
                .Kolona("PoslednjaAktivnost", "Poslednja aktivnost", "dd.MM.yyyy HH:mm");

            var tabovi = new TabControl();
            var s0 = new TabPage("Osobe");
            var s1 = new TabPage("Kvalifikacije");
            var s2 = new TabPage("Turnus");
            var s3 = new TabPage("Odsustva");
            var s4 = new TabPage("Zdravstveni pregledi");
            var s5 = new TabPage("Smene");
            EkranOP.Strana(s0, kartOsobe, tabOsoblje);
            // Ispod radnika: periodi premeštaja i terena izabranog radnika (pravilo 8.14). Panel je sakriven; otvara ga dugme
            // „Premeštaj“ (Vrsta = Premeštaj) ili čekiranje Terena / dupli klik na „Stanica na terenu“ (Vrsta = Teren).
            poljaPeriod.Izbor("StanicaID", "Stanica")
                .Datum("Od", "Od")
                .Datum("Do", "Do", moguPrazno: true)
                .IzborVrednosti("Vrsta", "Vrsta", "Premeštaj", "Teren")
                .Tekst("Napomena", "Napomena")
                .Dugmad(
                    EkranOP.Dugme("Potvrdi", (s, e) => PotvrdiPeriod()),
                    EkranOP.Dugme("Otkaži", (s, e) => OtkaziPeriod()),
                    EkranOP.Dugme("Obriši period", (s, e) => ObrisiPeriod()));
            poljaPeriod.Kartica.Tekst(lblPeriod);
            poljaPeriod.Kartica.Tekst(new Label { Text = "Dok period traje, matična stanica radnika je stanica iz perioda (ponuda osoblja, „Samo domicilna“, gantogram). Prazno „Do“ = do daljeg. Preklopljeni periodi istog radnika se skraćuju." });
            var periodi = new Panel { Dock = DockStyle.Bottom, Height = Theme.Dp(270), Visible = false };
            panelPeriod = periodi;
            tabPeriodi.Dock = DockStyle.Fill;
            periodi.Controls.Add(tabPeriodi);
            poljaPeriod.Kartica.Dock = DockStyle.Top;
            periodi.Controls.Add(poljaPeriod.Kartica);
            periodi.Resize += (s, e) => { if (periodi.ClientSize.Width > 0) poljaPeriod.Kartica.Height = poljaPeriod.Kartica.Rasporedi(periodi.ClientSize.Width); };
            splitPeriod = new Splitter { Dock = DockStyle.Bottom, Height = Theme.Dp(4), Visible = false };
            s0.Controls.Add(splitPeriod);
            s0.Controls.Add(periodi);
            NapraviPanelOdsustva(s0);
            s1.Controls.Add(unutra);
            s1.Controls.Add(kartKval);
            s1.Resize += (s, e) => { if (s1.ClientSize.Width > 0) kartKval.Height = kartKval.Rasporedi(s1.ClientSize.Width); };
            EkranOP.Strana(s2, poljaTurnus.Kartica, tabTurnusi);
            EkranOP.Strana(s3, poljaOdsustvo.Kartica, tabOdsustva);
            EkranOP.Strana(s4, kartPregledi, tabPregledi.Grid);
            EkranOP.Strana(s5, kartSmene, tabSmene.Grid);
            // Stari tab „Turnus“ (dodela sa datumima, OP_OsobljeTurnus) se ne prikazuje: turnus je kolona na tabu Osobe, a plan je na formi Turnusi.
            tabovi.TabPages.AddRange(new[] { s0, s1, s3, s4, s5 });
            // Preostali dani i periodi smena zavise od današnjeg datuma, pa se tabela puni pri svakom otvaranju taba.
            tabovi.Selected += (s, e) =>
            {
                if (e.TabPage == s4) { var _ = OsveziPreglede(); }
                if (e.TabPage == s5) { var _ = OsveziSmene(); }
            };

            FormClosing += (s, e) =>
            {
                if (ImaNesacuvano() && !EkranOP.Potvrdi(this, "Imate nesačuvane izmene. Zatvoriti formu bez čuvanja?")) e.Cancel = true;
            };
            // OP_065: pri otvaranju se oznake odsustva u planu turnusa usklađuju sa evidencijom (tiho, greška u log), pa se prikaz učitava.
            Load += async (s, e) =>
            {
                await System.Threading.Tasks.Task.Run(() => TurnusPlanRepo.UskladiOdsustvaTiho(DateTime.Now, Saobracaj.Agenti_jobs.OperationalDiagnostics.Write));
                var _ = Osvezi();
            };
            izgled.Zavrsi(tabovi, 1300, 820);
        }

        // Tab Osobe: redosled kolona i grupe (Uloge | Stanica | Status) bojom zaglavlja; ime je zamrznuto.
        private static readonly Color BojaUloge = ColorTranslator.FromHtml("#D6E4F5");
        private static readonly Color BojaStanica = ColorTranslator.FromHtml("#D9EED9");
        private static readonly Color BojaStatus = ColorTranslator.FromHtml("#F5EBC9");
        private static readonly Color BojaTurnus = ColorTranslator.FromHtml("#E6DDF3");
        private static readonly Color BojaNeaktivno = ColorTranslator.FromHtml("#ECECEC");
        private static readonly Color BojaTerenIstekao = ColorTranslator.FromHtml("#FFD8A8");
        private static readonly Color BojaTerenIstekaoIzabran = ColorTranslator.FromHtml("#F0A860");

        // Kolone taba Osobe, redom prikaza: Šifra, Radnik (zamrznute), Aktivan, Matična stanica, Teren, Stanica na terenu,
        // uloge, ostala čekiranja, Napomena. Ime kolone = ime polja u podacima (osim combo kolona cmbMaticna / cmbTeren).
        private void DefinisiKoloneOsoba()
        {
            tabOsoblje.AutoGenerateColumns = false;
            tabOsoblje.Columns.Clear();
            Func<string, string, int, DataGridViewTextBoxColumn> tekst = (ime, naslov, sirina) =>
                new DataGridViewTextBoxColumn { Name = ime, DataPropertyName = ime, HeaderText = naslov, Width = sirina };
            Func<string, string, DataGridViewCheckBoxColumn> cek = (ime, naslov) =>
                new DataGridViewCheckBoxColumn { Name = ime, DataPropertyName = ime, HeaderText = naslov, Width = 82 };

            tabOsoblje.Columns.Add(tekst("DeSifra", "Šifra", 70));
            tabOsoblje.Columns.Add(tekst("Naziv", "Radnik", 210));
            // Turnus odmah posle radnika (OP_OsobljePlan.TurnusID, čuva se dugmetom Sačuvaj).
            tabOsoblje.Columns.Add(cmbTurnus);
            // Smena danas i sutra iz plana turnusa (OP_TurnusPlanDan), samo za čitanje; boja kao na gantogramu plana.
            tabOsoblje.Columns.Add(tekst("SmenaDanas", "Smena danas", 95));
            // Potvrda današnje smene (OP_066): klik potvrđuje / skida potvrdu, sivo = potvrda nije moguća.
            tabOsoblje.Columns.Add(NapraviKolonuPotvrde());
            tabOsoblje.Columns.Add(tekst("SmenaSutra", "Smena sutra", 95));
            tabOsoblje.Columns.Add(cek("Aktivan", "Aktivan"));
            tabOsoblje.Columns.Add(cmbMaticna);
            // OJ (organizaciona jedinica, OP_066) odmah posle matične stanice; nije obavezna, prazno = bez OJ.
            tabOsoblje.Columns.Add(cmbOJ);
            tabOsoblje.Columns.Add(cek("Teren", "Teren"));
            tabOsoblje.Columns.Add(cmbTeren);
            foreach (var n in new[] { new[] { "Masinovodja", "Mašinovođa" }, new[] { "PregledacKola", "Pregledač kola" }, new[] { "Vozovodja", "Vozovođa" },
                new[] { "Manevrista", "Manevrista" }, new[] { "PomocnikMasinovodje", "Pomoćnik mašinovođe" }, new[] { "MasinovodjaManevre", "Mašinovođa manevre" },
                new[] { "Auto", "AUTO" }, new[] { "SamoDomicilna", "Samo domicilna" }, new[] { "Lekarski", "Lekarski pregled" },
                new[] { "PeriodicniIspit", "Periodični ispit" }, new[] { "Skolovanje", "Školovanje" } })
                tabOsoblje.Columns.Add(cek(n[0], n[1]));
            DataGridViewTextBoxColumn napomena = tekst("Napomena", "Napomena", 220);
            napomena.MaxInputLength = 300;   // OP_OsobljePlan.Napomena nvarchar(300)
            tabOsoblje.Columns.Add(napomena);
            // Kolona „Stanica na terenu“ se pojavljuje tek kad je neko na terenu (OsveziKolonuTerena).
            cmbTeren.Visible = false;

            tabOsoblje.EnableHeadersVisualStyles = false;
            foreach (DataGridViewColumn c in tabOsoblje.Columns)
            {
                Color? b = OsobljeRepo.KoloneUloga.Contains(c.Name) ? BojaUloge
                    : c == cmbMaticna || c == cmbOJ || c == cmbTeren || c.Name == "Teren" ? BojaStanica
                    : c == cmbTurnus || c.Name == "SmenaDanas" || c.Name == "SmenaSutra" || c.Name == KolonaPotvrde ? BojaTurnus
                    : new[] { "Aktivan", "Auto", "SamoDomicilna", "Lekarski", "PeriodicniIspit", "Skolovanje" }.Contains(c.Name) ? BojaStatus
                    : (Color?)null;
                if (b.HasValue) c.HeaderCell.Style.BackColor = b.Value;
            }
            tabOsoblje.Columns["Naziv"].Frozen = true;   // zamrzava i Šifru levo od nje
        }

        // Smena danas / sutra: boja tipa kao na gantogramu plana turnusa; otkazano svetlo crveno, dan ili noć bez izbora svetlo žuto.
        private static readonly Color BojaSmeneOtkazano = ColorTranslator.FromHtml("#F3B8C0");
        private static readonly Color BojaSmeneIzbor = ColorTranslator.FromHtml("#FFF0B3");

        private static void BojaSmene(DataRow red, string kolonaTipa, DataGridViewCellStyle stil)
        {
            // Odsustvo (OP_064): boja vrste odsustva kao na gantogramu plana.
            string kolonaOds = kolonaTipa.Replace("Tip", "Ods");
            if (red.Table.Columns.Contains(kolonaOds) && !red.IsNull(kolonaOds) && Convert.ToString(red[kolonaOds]).Trim().Length > 0)
            {
                Color a = BojaOdsustva(Convert.ToString(red[kolonaOds]).Trim());
                stil.BackColor = stil.SelectionBackColor = a;
                stil.ForeColor = stil.SelectionForeColor = a.GetBrightness() < 0.6f ? Color.White : Theme.Tekst;
                return;
            }
            if (!red.Table.Columns.Contains(kolonaTipa) || red.IsNull(kolonaTipa)) return;
            string t = Convert.ToString(red[kolonaTipa]).Trim();
            if (t.Length == 0) return;
            Color b = t[0] == 'X' ? BojaSmeneOtkazano : t[0] == 'I' ? BojaSmeneIzbor : Saobracaj.Planiranje.Kontrole.PrikazTurnusa.Boja(t[0]);
            stil.BackColor = stil.SelectionBackColor = b;
            stil.ForeColor = stil.SelectionForeColor = b.GetBrightness() < 0.45f ? Color.White : Theme.Tekst;
        }

        private static Color BojaOdsustva(string kod)
        {
            switch (kod)
            {
                case "GO": return Saobracaj.Planiranje.Kontrole.PlanTurnusaPanel.BojaGO;
                case "SD": return Saobracaj.Planiranje.Kontrole.PlanTurnusaPanel.BojaSD;
                case "LP": return ColorTranslator.FromHtml("#F6D5D5");
                case "BO": return Saobracaj.Planiranje.Kontrole.PlanTurnusaPanel.BojaBO;
                case "IL": case "IP": return Saobracaj.Planiranje.Kontrole.PlanTurnusaPanel.BojaIstek;
                case Saobracaj.Planiranje.Pravila.TurnusPlan.Slava: return Saobracaj.Planiranje.Kontrole.PlanTurnusaPanel.BojaSL;   // krsna slava (OP_068)
                default: return Saobracaj.Planiranje.Kontrole.PlanTurnusaPanel.BojaOS;
            }
        }

        // Boje kao kod rokova kvalifikacija u matrici: crveno je bez važećeg pregleda, žuto ističe uskoro.
        private const int DanaDoIsteka = 30;
        private static readonly Color BojaIstekao = ColorTranslator.FromHtml("#F3B8C0");
        private static readonly Color BojaIstice = ColorTranslator.FromHtml("#F7E8C4");

        private static Color? BojaPregleda(System.Data.DataRow r)
        {
            int? dana = r.IsNull("PreostaloDana") ? (int?)null : Convert.ToInt32(r["PreostaloDana"]);
            if (dana == null || dana < 0) return BojaIstekao;
            if (dana <= DanaDoIsteka) return BojaIstice;
            return null;
        }
    }
}
