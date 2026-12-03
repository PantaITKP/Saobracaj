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
            poljaOsoba.Kartica.Cekiranja(cekSamoSaUlogom);
            // Promena filtera ponovo učitava listu; nesačuvane uloge u tabeli bi se izgubile, pa se pita.
            bool vracanje = false;
            cekSamoSaUlogom.CheckedChanged += (s, e) =>
            {
                if (vracanje) return;
                if (IzmeneUloga().Count > 0 && !EkranOP.Potvrdi(this, "Imate nesačuvane izmene uloga. Promeniti prikaz bez čuvanja?"))
                {
                    vracanje = true;
                    cekSamoSaUlogom.Checked = !cekSamoSaUlogom.Checked;
                    vracanje = false;
                    return;
                }
                var _ = Osvezi();
            };
            // Uloge se čekiraju u tabeli; čekiranje odmah ulazi u DataTable, pa ga Sačuvaj vidi.
            tabOsoblje.Uredjive(Uloge);
            foreach (var n in new[] { new[] { "UPlaniranju", "Uključi u plan" }, new[] { "Masinovodja", "Mašinovođa" }, new[] { "PregledacKola", "Pregledač kola" },
                new[] { "Vozovodja", "Vozovođa" }, new[] { "MasinovodjaManevra", "Mašinovođa manevre" }, new[] { "MaticnaStanica", "Matična stanica" }, new[] { "Auto", "AUTO" },
                new[] { "SamoDomicilna", "Samo domicilna" }, new[] { "LekarskiPregled", "Lekarski pregled" }, new[] { "PeriodicniIspit", "Periodični ispit" }, new[] { "Skolovanje", "Školovanje" } })
                tabOsoblje.Kolona(n[0], n[1]);
            tabOsoblje.RedIzabran += r => { var _ = PrikaziOsobu(); };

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
            EkranOP.Strana(s0, poljaOsoba.Kartica, tabOsoblje.Grid);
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
