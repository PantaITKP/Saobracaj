using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Saobracaj.Tema;
using Saobracaj.Tema.Controls;

namespace Saobracaj.Planiranje.Forme
{
    public partial class frmOPOsoblje
    {
        private void PrimeniNoviIzgled()
        {
            var izgled = new IzgledForme(this, "Transport / Šifarnici planiranja", "Osoblje i kvalifikacije", null);

            // Uloge se menjaju u tabeli i upisuju u Delavci; ime i aktivnost se samo prikazuju.
            poljaOsoba.Izbor("MaticnaStanicaID", "Matična stanica")
                .Tekst("Napomena", "Napomena")
                .Cekiranja("UPlaniranju", "Uključi u plan", "Auto", "AUTO", "SamoDomicilna", "Samo domicilna")
                .Cekiranja("LekarskiPregled", "Lekarski pregled", "PeriodicniIspit", "Položio periodični ispit", "Skolovanje", "Prošao školovanje")
                .Dugmad(
                    EkranOP.Dugme("Sačuvaj", (s, e) => SacuvajOsobe()),
                    EkranOP.Dugme("Osveži", (s, e) => { var _ = Osvezi(); }));
            tabOsoblje.SelectionChanged += (s, e) => { if (tabOsoblje.SelectedRows.Count > 0) { var _ = PrikaziOsobu(); } };
            tabOsoblje.DataBindingComplete += (s, e) =>
            {
                tabOsoblje.ReadOnly = false;
                foreach (DataGridViewColumn c in tabOsoblje.Columns)
                    c.ReadOnly = !Uloge.Contains(c.Name);
                foreach (var n in new[] { new[] { "UPlaniranju", "Uključi u plan" }, new[] { "Masinovodja", "Mašinovođa" }, new[] { "PregledacKola", "Pregledač kola" },
                    new[] { "Vozovodja", "Vozovođa" }, new[] { "MasinovodjaManevra", "Mašinovođa manevre" }, new[] { "MaticnaStanica", "Matična stanica" }, new[] { "Auto", "AUTO" },
                    new[] { "SamoDomicilna", "Samo domicilna" }, new[] { "LekarskiPregled", "Lekarski pregled" }, new[] { "PeriodicniIspit", "Periodični ispit" }, new[] { "Skolovanje", "Školovanje" } })
                    if (tabOsoblje.Columns.Contains(n[0])) tabOsoblje.Columns[n[0]].HeaderText = n[1];
            };
            // Čekiranje mora odmah da uđe u izvor podataka, da bi Sačuvaj video izmenu.
            tabOsoblje.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (tabOsoblje.IsCurrentCellDirty) tabOsoblje.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };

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
            poljaOdsustvo.Kartica.Cekiranja(cekMasinovodje, cekPregledaci, cekVozovodje, cekManevristi);
            EventHandler filter = (s, e) => { var _ = OsveziOdsustva(); };
            foreach (CheckBox c in new[] { cekMasinovodje, cekPregledaci, cekVozovodje, cekManevristi }) c.CheckedChanged += filter;
            dtPregledOd.ValueChanged += filter;
            dtPregledDo.ValueChanged += filter;

            // Kvalifikacije: dve matrice i zajedničko čuvanje.
            var kartKval = new KarticaPolja("Poznavanje pruga i serija lokomotiva");
            kartKval.Tekst(new Label { Text = "Prikazani su aktivni radnici. Kvalifikacija bez roka je trajna, a istekla se ne računa pri planiranju." });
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
            kartPregledi.Dugmad(EkranOP.Dugme("Ažuriraj", (s, e) => { var _ = AzurirajLekarske(); }));
            kartPregledi.Tekst(new Label { Text = "Prikazani su aktivni mašinovođe, pregledači, vozovođe i manevristi. Za radnika sa više pregleda prikazuje se i važi najnoviji." });
            kartPregledi.Tekst(new Label { Text = "Crveno: istekao ili nema pregleda (Lekarski pregled nečekiran). Žuto: ističe za " + DanaDoIsteka + " dana ili manje." });
            tabPregledi.CellFormatting += BojaPregleda;
            tabPregledi.DataBindingComplete += (s, e) =>
            {
                tabPregledi.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
                foreach (string k in new[] { "Datum pregleda", "Datum isteka" })
                    if (tabPregledi.Columns.Contains(k)) tabPregledi.Columns[k].DefaultCellStyle.Format = "dd.MM.yyyy";
                if (tabPregledi.Columns.Contains("Radnik")) tabPregledi.Columns["Radnik"].FillWeight = 250;
            };

            var tabovi = new TabControl();
            var s0 = new TabPage("Osobe");
            var s1 = new TabPage("Kvalifikacije");
            var s2 = new TabPage("Turnus");
            var s3 = new TabPage("Odsustva");
            var s4 = new TabPage("Zdravstveni pregledi");
            EkranOP.Strana(s0, poljaOsoba.Kartica, tabOsoblje);
            s1.Controls.Add(unutra);
            s1.Controls.Add(kartKval);
            s1.Resize += (s, e) => { if (s1.ClientSize.Width > 0) kartKval.Height = kartKval.Rasporedi(s1.ClientSize.Width); };
            EkranOP.Strana(s2, poljaTurnus.Kartica, tabTurnusi);
            EkranOP.Strana(s3, poljaOdsustvo.Kartica, tabOdsustva);
            EkranOP.Strana(s4, kartPregledi, tabPregledi);
            tabovi.TabPages.AddRange(new[] { s0, s1, s2, s3, s4 });
            // Preostali dani zavise od današnjeg datuma, pa se tabela puni pri svakom otvaranju taba.
            tabovi.Selected += (s, e) => { if (e.TabPage == s4) { var _ = OsveziPreglede(); } };

            FormClosing += (s, e) =>
            {
                if (ImaNesacuvano() && !EkranOP.Potvrdi(this, "Imate nesačuvane izmene. Zatvoriti formu bez čuvanja?")) e.Cancel = true;
            };
            Load += (s, e) => { var _ = Osvezi(); };
            izgled.Zavrsi(tabovi, 1300, 820);
        }

        // Boje kao kod rokova kvalifikacija u matrici: crveno je bez važećeg pregleda, žuto ističe uskoro.
        private const int DanaDoIsteka = 30;
        private static readonly Color BojaIstekao = ColorTranslator.FromHtml("#F3B8C0");
        private static readonly Color BojaIstice = ColorTranslator.FromHtml("#F7E8C4");

        private void BojaPregleda(object sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || !tabPregledi.Columns.Contains("Preostalo dana")) return;
            object v = tabPregledi.Rows[e.RowIndex].Cells["Preostalo dana"].Value;
            int? dana = v == null || v == DBNull.Value ? (int?)null : Convert.ToInt32(v);
            if (dana == null || dana < 0) e.CellStyle.BackColor = e.CellStyle.SelectionBackColor = BojaIstekao;
            else if (dana <= DanaDoIsteka) e.CellStyle.BackColor = e.CellStyle.SelectionBackColor = BojaIstice;
            else return;
            e.CellStyle.SelectionForeColor = Theme.Tekst;
        }
    }
}
