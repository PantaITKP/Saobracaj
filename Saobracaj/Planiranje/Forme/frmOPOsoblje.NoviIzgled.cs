using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Tema;
using Saobracaj.Tema.Controls;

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
            cbPrikaz.SelectedIndex = 0;
            kartOsobe.Polje(new Label { Text = "Prikaz" }, cbPrikaz);
            kartOsobe.Polje(new Label { Text = "Pretraga po imenu" }, txtIme);
            kartOsobe.Polje(new Label { Text = "Stanica" }, cbStanica);
            kartOsobe.Cekiranja(cekUloge);
            kartOsobe.Tekst(new Label { Text = "Uloge: prikazuje se radnik sa bilo kojom čekiranom ulogom; bez čekiranja – sve. Stanica: matična, stanica na terenu ili stanica premeštaja i terena po periodu (od danas). Klik na zaglavlje Šifra / Radnik: sortiranje i filter. Zaglavlja: plavo Uloge, zeleno Stanica, žuto Status. Uklanjanje radnika je odčekiranje „Aktivan“." });
            kartOsobe.Dugmad(
                EkranOP.Dugme("Sačuvaj", (s, e) => SacuvajOsobe()),
                EkranOP.Dugme("Dodaj radnika", (s, e) => { var _ = DodajRadnika(); }),
                EkranOP.Dugme("Osveži", (s, e) => { var _ = Osvezi(); }),
                EkranOP.Dugme("Gantogram osoblja", (s, e) => OtvoriGantogram()));
            cbPrikaz.SelectedIndexChanged += (s, e) => PrimeniFilter();
            txtIme.TextChanged += (s, e) => PrimeniFilter();
            foreach (CheckBox c in cekUloge) c.CheckedChanged += (s, e) => PrimeniFilter();
            cbStanica.SelectedIndexChanged += (s, e) => { if (!punimStanice) PrimeniFilter(); };
            // Meni filtera u zaglavlju dobija sortiranje samo za Šifru i Radnika.
            var filterZaglavlja = Saobracaj.Agenti_jobs.GridColumnFilters.Za(tabOsoblje);
            if (filterZaglavlja != null)
            {
                filterZaglavlja.MozeSortiranje = c => c.Name == "DeSifra" || c.Name == "Naziv";
                filterZaglavlja.Sortiraj = SortirajOsobe;
            }

            // Kolone definiše forma, jednom, pre prvog učitavanja; grid ih ne pravi iz izvora podataka, pa se sirovi ID-jevi
            // (MaticnaStanicaID, TerenStanicaID), RowVer, StatusDelavci i Izmenio nikad ne prikazuju.
            DefinisiKoloneOsoba();
            tabOsoblje.SelectionChanged += (s, e) => { if (tabOsoblje.SelectedRows.Count > 0) { var _ = PrikaziOsobu(); } };
            tabOsoblje.DataBindingComplete += (s, e) =>
            {
                tabOsoblje.ReadOnly = false;
                foreach (DataGridViewColumn c in tabOsoblje.Columns)
                    c.ReadOnly = !(CekiranjaOsobe.Contains(c.Name) || c == cmbMaticna || c == cmbTeren || c.Name == "Napomena");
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
            tabOsoblje.CellFormatting += (s, e) =>
            {
                // Red bez Terena: ćelija „Stanica na terenu“ je prazna, siva i ne može da se menja (CellBeginEdit).
                if (e.RowIndex >= 0 && e.ColumnIndex >= 0 && tabOsoblje.Columns[e.ColumnIndex] == cmbTeren && !TerenCekiran(e.RowIndex))
                {
                    e.CellStyle.BackColor = e.CellStyle.SelectionBackColor = BojaNeaktivno;
                    e.Value = "";
                    e.FormattingApplied = true;
                }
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
            // Ispod radnika: periodi premeštaja i terena izabranog radnika (pravilo 8.14), po uzoru na dodelu turnusa.
            poljaPeriod.Izbor("StanicaID", "Stanica")
                .Datum("Od", "Od")
                .Datum("Do", "Do", moguPrazno: true)
                .IzborVrednosti("Vrsta", "Vrsta", "Premeštaj", "Teren")
                .Tekst("Napomena", "Napomena")
                .Dugmad(
                    EkranOP.Dugme("Dodaj period", (s, e) => DodajPeriod()),
                    EkranOP.Dugme("Obriši period", (s, e) => ObrisiPeriod()));
            poljaPeriod.Kartica.Tekst(new Label { Text = "Dok period traje, matična stanica radnika je stanica iz perioda (ponuda osoblja, „Samo domicilna“, gantogram). Prazno „Do“ = do daljeg. Preklopljeni periodi istog radnika se skraćuju." });
            var periodi = new Panel { Dock = DockStyle.Bottom, Height = Theme.Dp(250) };
            tabPeriodi.Dock = DockStyle.Fill;
            periodi.Controls.Add(tabPeriodi);
            poljaPeriod.Kartica.Dock = DockStyle.Top;
            periodi.Controls.Add(poljaPeriod.Kartica);
            periodi.Resize += (s, e) => { if (periodi.ClientSize.Width > 0) poljaPeriod.Kartica.Height = poljaPeriod.Kartica.Rasporedi(periodi.ClientSize.Width); };
            s0.Controls.Add(new Splitter { Dock = DockStyle.Bottom, Height = Theme.Dp(4) });
            s0.Controls.Add(periodi);
            s1.Controls.Add(unutra);
            s1.Controls.Add(kartKval);
            s1.Resize += (s, e) => { if (s1.ClientSize.Width > 0) kartKval.Height = kartKval.Rasporedi(s1.ClientSize.Width); };
            EkranOP.Strana(s2, poljaTurnus.Kartica, tabTurnusi);
            EkranOP.Strana(s3, poljaOdsustvo.Kartica, tabOdsustva);
            EkranOP.Strana(s4, kartPregledi, tabPregledi.Grid);
            EkranOP.Strana(s5, kartSmene, tabSmene.Grid);
            tabovi.TabPages.AddRange(new[] { s0, s1, s2, s3, s4, s5 });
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
            Load += (s, e) => { var _ = Osvezi(); };
            izgled.Zavrsi(tabovi, 1300, 820);
        }

        // Tab Osobe: redosled kolona i grupe (Uloge | Stanica | Status) bojom zaglavlja; ime je zamrznuto.
        private static readonly Color BojaUloge = ColorTranslator.FromHtml("#D6E4F5");
        private static readonly Color BojaStanica = ColorTranslator.FromHtml("#D9EED9");
        private static readonly Color BojaStatus = ColorTranslator.FromHtml("#F5EBC9");
        private static readonly Color BojaNeaktivno = ColorTranslator.FromHtml("#ECECEC");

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
            tabOsoblje.Columns.Add(cek("Aktivan", "Aktivan"));
            tabOsoblje.Columns.Add(cmbMaticna);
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
                    : c == cmbMaticna || c == cmbTeren || c.Name == "Teren" ? BojaStanica
                    : new[] { "Aktivan", "Auto", "SamoDomicilna", "Lekarski", "PeriodicniIspit", "Skolovanje" }.Contains(c.Name) ? BojaStatus
                    : (Color?)null;
                if (b.HasValue) c.HeaderCell.Style.BackColor = b.Value;
            }
            tabOsoblje.Columns["Naziv"].Frozen = true;   // zamrzava i Šifru levo od nje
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
