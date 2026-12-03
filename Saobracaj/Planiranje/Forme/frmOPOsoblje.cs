using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Planiranje.Kontrole;
using Saobracaj.Planiranje.Podaci;

namespace Saobracaj.Planiranje.Forme
{
    public partial class frmOPOsoblje : Saobracaj.Tema.BaseForm
    {
        public static string code = "frmOPOsoblje";
        // Mašinovođa manevre se menja tek kad Delavci ima kolonu (OP_026); do tada pogled daje 0 i kolona je samo za čitanje.
        private static string[] uloge;
        private static string[] Uloge => uloge ?? (uloge = OsobljeRepo.ImaMasinovodjuManevra
            ? new[] { "Masinovodja", "PregledacKola", "Vozovodja", "Manevrista", "MasinovodjaManevra" }
            : new[] { "Masinovodja", "PregledacKola", "Vozovodja", "Manevrista" });

        public bool Pravo { get; }

        // Syncfusion tabela sa Excel filterom; uloge se čekiraju u tabeli (Uredjive u PrimeniNoviIzgled), izbor se vraća po šifri radnika.
        private readonly TabelaSaFilterom tabOsoblje = new TabelaSaFilterom("DeSifra", "MaticnaStanicaID", "Ime", "Prezime");
        private readonly MatricaPanel matricaPruga = new MatricaPanel("Pruga", false);
        private readonly MatricaPanel matricaSerija = new MatricaPanel("Serija", true);
        private readonly DataGridView tabTurnusi = EkranOP.NovaTabela("ID", "DeSifra", "TurnusID");
        private readonly DataGridView tabOdsustva = EkranOP.NovaTabela();
        // Syncfusion tabela sa Excel filterom (TabelaSaFilterom); izbor se vraća po šifri radnika.
        private readonly TabelaSaFilterom tabPregledi = new TabelaSaFilterom("DeSifra");
        private readonly TabelaSaFilterom tabSmene = new TabelaSaFilterom("DeSifra");
        private readonly Label lblPeriodSmena = new Label();
        private readonly UredjivacReda poljaOsoba = new UredjivacReda("Dopuna za planiranje");
        private readonly UredjivacReda poljaTurnus = new UredjivacReda("Dodela turnusa");
        private readonly UredjivacReda poljaOdsustvo = new UredjivacReda("Odsustva");
        private readonly CheckBox cekMasinovodje = new CheckBox { Text = "Mašinovođe" };
        private readonly CheckBox cekPregledaci = new CheckBox { Text = "Pregledači" };
        private readonly CheckBox cekVozovodje = new CheckBox { Text = "Vozovođe" };
        private readonly CheckBox cekManevristi = new CheckBox { Text = "Manevristi" };
        // Tab Osobe: bez neaktivnih i bez radnika koji nemaju nijednu ulogu (administracija i ostali).
        private readonly CheckBox cekSamoSaUlogom = new CheckBox { Text = "Samo aktivni sa ulogom (bez neaktivnih i administracije)", Checked = true };
        private readonly DateTimePicker dtPregledOd = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "dd.MM.yyyy", Value = DateTime.Today.AddDays(-30) };
        private readonly DateTimePicker dtPregledDo = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "dd.MM.yyyy", Value = DateTime.Today.AddDays(60) };
        private byte[] planRowVer;

        public frmOPOsoblje()
        {
            InitializeComponent();
            PrimeniNoviIzgled();
            Pravo = PraviloPristupa.Proveri(code);
        }

        private int? IzabranaOsoba
        {
            get
            {
                DataRow r = tabOsoblje.IzabranRed;
                return r == null ? (int?)null : Convert.ToInt32(r["DeSifra"]);
            }
        }

        private async Task Osvezi()
        {
            int? izabrana = IzabranaOsoba;
            await EkranOP.Ucitaj(this, () => new
            {
                Osobe = OsobljeRepo.Svi(false),
                Stanice = StaniceRepo.ZaIzborSrb(),
                Turnusi = TurnusiRepo.Svi(),
                Razlozi = OdsustvaRepo.Razlozi(),
                Zaposleni = OdsustvaRepo.Zaposleni(),
                Pruge = KvalifikacijeRepo.Pruge(),
                Serije = KvalifikacijeRepo.Serije()
            }, p =>
            {
                poljaOsoba.IzvorIzbora("MaticnaStanicaID", p.Stanice, "Naziv", "ID", true);
                poljaTurnus.IzvorIzbora("TurnusID", p.Turnusi, "Naziv", "ID", false);
                poljaOdsustvo.IzvorIzbora("DeSifra", p.Zaposleni, "Naziv", "DeSifra", true);
                poljaOdsustvo.IzvorIzbora("RazlogID", p.Razlozi, "Naziv", "ID", true);
                poljaOdsustvo.IzvorIzbora("OdobrioDeSifra", p.Zaposleni.Copy(), "Naziv", "DeSifra", true);
                // Filteri ostaju; izbor se vraća bez događaja, pa se dopuna i turnusi pune ovde.
                tabOsoblje.Prikazi(SamoSaUlogom(p.Osobe), izabrana);
                var _ = PrikaziOsobu();
                // Neupisane izmene u matrici se ne gaze osvežavanjem drugog taba.
                if (!matricaPruga.ImaIzmena) matricaPruga.Postavi(p.Pruge.Radnici, p.Pruge.Redovi, p.Pruge.Stavke);
                if (!matricaSerija.ImaIzmena) matricaSerija.Postavi(p.Serije.Radnici, p.Serije.Redovi, p.Serije.Stavke);
            });
            await OsveziOdsustva();
        }

        private async Task PrikaziOsobu()
        {
            DataRow r = tabOsoblje.IzabranRed;
            poljaOsoba.Popuni(r);
            if (r == null) return;
            int d = Convert.ToInt32(r["DeSifra"]);
            await EkranOP.Ucitaj(this, () => new
            {
                Rv = OsobljeRepo.PlanRowVer(d),
                Tur = TurnusiRepo.DodeleOsobe(d)
            }, p =>
            {
                if (IzabranaOsoba != d) return;
                planRowVer = p.Rv;
                tabTurnusi.DataSource = p.Tur;
            });
        }

        // Redovi se brišu iz učitane tabele i prihvataju, pa izmene uloga u tabeli i dalje imaju Original verziju (IzmeneUloga).
        private DataTable SamoSaUlogom(DataTable osobe)
        {
            if (!cekSamoSaUlogom.Checked) return osobe;
            string[] sveUloge = { "Masinovodja", "PregledacKola", "Vozovodja", "Manevrista", "MasinovodjaManevra" };
            string[] kolone = sveUloge.Where(osobe.Columns.Contains).ToArray();
            foreach (DataRow r in osobe.Rows.Cast<DataRow>().ToList())
                if (!Bit(r, "Aktivan") || !kolone.Any(k => Bit(r, k))) r.Delete();
            osobe.AcceptChanges();
            return osobe;
        }

        private static bool Bit(DataRow r, string kolona, DataRowVersion verzija = DataRowVersion.Current)
        {
            object v = r[kolona, verzija];
            return v != DBNull.Value && Convert.ToBoolean(v);
        }

        private List<IzmenaUloga> IzmeneUloga()
        {
            tabOsoblje.ZavrsiIzmene();
            DataTable t = tabOsoblje.Tabela;
            if (t == null) return new List<IzmenaUloga>();
            // Red koji je ostao u izmeni (RowState Unchanged) se zatvara, da se izmena vidi.
            foreach (DataRow r in t.Rows)
                if (r.HasVersion(DataRowVersion.Proposed)) r.EndEdit();
            return t.Rows.Cast<DataRow>()
                .Where(r => r.RowState == DataRowState.Modified && Uloge.Any(u => Bit(r, u) != Bit(r, u, DataRowVersion.Original)))
                .Select(r => new IzmenaUloga
                {
                    DeSifra = Convert.ToInt32(r["DeSifra"]),
                    Naziv = Convert.ToString(r["Naziv"]),
                    Masinovodja = Bit(r, "Masinovodja"),
                    PregledacKola = Bit(r, "PregledacKola"),
                    Vozovodja = Bit(r, "Vozovodja"),
                    Manevrista = Bit(r, "Manevrista"),
                    MasinovodjaManevra = Bit(r, "MasinovodjaManevra"),
                    StaroMasinovodja = Bit(r, "Masinovodja", DataRowVersion.Original),
                    StaroPregledacKola = Bit(r, "PregledacKola", DataRowVersion.Original),
                    StaroVozovodja = Bit(r, "Vozovodja", DataRowVersion.Original),
                    StaroManevrista = Bit(r, "Manevrista", DataRowVersion.Original),
                    StaroMasinovodjaManevra = Bit(r, "MasinovodjaManevra", DataRowVersion.Original)
                }).ToList();
        }

        private void SacuvajOsobe()
        {
            List<IzmenaUloga> uloge = IzmeneUloga();
            int? d = IzabranaOsoba;
            int? matica = poljaOsoba.IzabranID("MaticnaStanicaID");
            DataTable t = tabOsoblje.Tabela;
            if (t == null) return;

            // Radnik sa ulogom mora imati matičnu stanicu; proveravaju se izmenjeni i izabrani radnik.
            var bezStanice = new List<string>();
            foreach (DataRow r in t.Rows.Cast<DataRow>().Where(x => uloge.Any(u => u.DeSifra == Convert.ToInt32(x["DeSifra"])) || Convert.ToInt32(x["DeSifra"]) == d))
            {
                bool izabran = Convert.ToInt32(r["DeSifra"]) == d;
                if (Uloge.Any(u => Bit(r, u)) && (izabran ? !matica.HasValue : r.IsNull("MaticnaStanicaID")))
                    bezStanice.Add(Convert.ToString(r["Naziv"]));
            }
            if (bezStanice.Count > 0)
            {
                EkranOP.Poruka(this, "Radnik sa ulogom mora imati matičnu stanicu. Izaberite radnika i upišite stanicu:\n\n" + string.Join("\n", bezStanice.Take(15)));
                return;
            }
            if (d.HasValue && poljaOsoba.Cek("SamoDomicilna") && !matica.HasValue)
            {
                EkranOP.Poruka(this, "Za „Samo domicilna“ izaberite matičnu stanicu.");
                return;
            }
            if (EkranOP.Izvrsi(this, () => OsobljeRepo.SacuvajOsobe(uloge, d, planRowVer, matica, poljaOsoba.Cek("UPlaniranju"), poljaOsoba.Cek("Auto"), poljaOsoba.Cek("SamoDomicilna"),
                poljaOsoba.Cek("LekarskiPregled"), poljaOsoba.Cek("PeriodicniIspit"), poljaOsoba.Cek("Skolovanje"), poljaOsoba.TekstIliNull("Napomena"))))
            {
                var _ = Osvezi();
            }
        }

        private async Task SacuvajMatrice()
        {
            IzmeneMatrice pruge = matricaPruga.Izmene(), serije = matricaSerija.Izmene();
            if (!pruge.Ima && !serije.Ima) { EkranOP.Poruka(this, "Nema izmena."); return; }
            bool upisano = false;
            await EkranOP.Ucitaj(this, () =>
            {
                KvalifikacijeRepo.SacuvajPruge(pruge);
                KvalifikacijeRepo.SacuvajSerije(serije);
                return new { Pruge = KvalifikacijeRepo.Pruge(), Serije = KvalifikacijeRepo.Serije() };
            }, p =>
            {
                matricaPruga.Postavi(p.Pruge.Radnici, p.Pruge.Redovi, p.Pruge.Stavke);
                matricaSerija.Postavi(p.Serije.Radnici, p.Serije.Redovi, p.Serije.Stavke);
                upisano = true;
            });
            if (upisano) EkranOP.Poruka(this, "Kvalifikacije su sačuvane.");
        }

        private async Task OsveziMatrice()
        {
            if ((matricaPruga.ImaIzmena || matricaSerija.ImaIzmena) && !EkranOP.Potvrdi(this, "Odbaciti nesačuvane izmene u matrici?")) return;
            await EkranOP.Ucitaj(this, () => new { Pruge = KvalifikacijeRepo.Pruge(), Serije = KvalifikacijeRepo.Serije() }, p =>
            {
                matricaPruga.Postavi(p.Pruge.Radnici, p.Pruge.Redovi, p.Pruge.Stavke);
                matricaSerija.Postavi(p.Serije.Radnici, p.Serije.Redovi, p.Serije.Stavke);
            });
        }

        private bool ImaNesacuvano()
        {
            return IzmeneUloga().Count > 0 || matricaPruga.ImaIzmena || matricaSerija.ImaIzmena;
        }

        private void DodeliTurnus()
        {
            int? d = IzabranaOsoba, t = poljaTurnus.IzabranID("TurnusID");
            if (!d.HasValue || !t.HasValue) { EkranOP.Poruka(this, "Izaberite osobu i turnus."); return; }
            DateTime od = poljaTurnus.DatumVreme("Od").Date;
            DateTime? doDatuma = poljaTurnus.DatumIliNull("Do")?.Date;
            if (doDatuma < od) { EkranOP.Poruka(this, "„Važi do“ ne može biti pre prvog radnog dana. Za turnus bez kraja ostavite „Važi do“ prazno."); return; }
            if (EkranOP.Izvrsi(this, () => TurnusiRepo.Dodeli(d.Value, t.Value, od, doDatuma)))
            {
                var _ = PrikaziOsobu();
            }
        }

        private async Task OsveziOdsustva()
        {
            DateTime od = dtPregledOd.Value.Date, doDan = dtPregledDo.Value.Date;
            bool m = cekMasinovodje.Checked, p = cekPregledaci.Checked, v = cekVozovodje.Checked, a = cekManevristi.Checked;
            await EkranOP.Ucitaj(this, () => OdsustvaRepo.Pregled(od, doDan, m, p, v, a), t => tabOdsustva.DataSource = t);
        }

        private void DodajOdsustvo()
        {
            int? d = poljaOdsustvo.IzabranID("DeSifra"), razlog = poljaOdsustvo.IzabranID("RazlogID"), odobrio = poljaOdsustvo.IzabranID("OdobrioDeSifra");
            DateTime od = poljaOdsustvo.DatumVreme("Od").Date, doDan = poljaOdsustvo.DatumVreme("Do").Date;
            if (!d.HasValue || !razlog.HasValue || !odobrio.HasValue) { EkranOP.Poruka(this, "Izaberite zaposlenog, razlog i ko je odobrio."); return; }
            if (doDan < od) { EkranOP.Poruka(this, "Kraj odsustva ne može biti pre početka."); return; }
            string napomena = poljaOdsustvo.TekstIliNull("Napomena");
            if (EkranOP.Izvrsi(this, () => OdsustvaRepo.DodajRucno(d.Value, razlog.Value, odobrio.Value, od, doDan, napomena)))
            {
                var _ = OsveziOdsustva();
            }
        }

        private async Task OsveziPreglede()
        {
            await EkranOP.Ucitaj(this, () => OsobljeRepo.ZdravstveniPregledi(), t => tabPregledi.Prikazi(t, tabPregledi.Izabran));
        }

        private async Task OsveziSmene()
        {
            DateTime danas = DateTime.Today;
            lblPeriodSmena.Text = "Poslednjih 30 dana: " + danas.AddDays(-29).ToString("dd.MM.yyyy") + " – " + danas.ToString("dd.MM.yyyy") +
                ". Od početka meseca: " + new DateTime(danas.Year, danas.Month, 1).ToString("dd.MM.yyyy") + " – " + danas.ToString("dd.MM.yyyy") + ".";
            await EkranOP.Ucitaj(this, () => OsobljeRepo.ImaAktivnosti ? OsobljeRepo.Smene(danas) : null, t =>
            {
                if (t == null) { lblPeriodSmena.Text = "U ovoj bazi nema tabele dbo.Aktivnosti, pa se smene ne mogu izračunati."; return; }
                tabSmene.Prikazi(t, tabSmene.Izabran);
            });
        }

        // Ažuriraj: „Lekarski pregled“ svih radnika prema najnovijem pregledu, zatim osvežavanje pregleda i taba Osobe.
        private async Task AzurirajLekarske()
        {
            if (IzmeneUloga().Count > 0 && !EkranOP.Potvrdi(this, "Na tabu Osobe imate nesačuvane izmene uloga, a ažuriranje osvežava i taj tab. Nastaviti bez čuvanja?")) return;
            AzuriranjeLekarskih r = null;
            await EkranOP.Ucitaj(this, () => OsobljeRepo.AzurirajLekarske(), x => r = x);
            if (r == null) return;
            await OsveziPreglede();
            await Osvezi();
            EkranOP.Poruka(this, "Ažurirano: " + r.Vazeci + " radnika sa važećim pregledom, " + r.BezVazeceg + " bez važećeg pregleda.\n" +
                (r.Promenjeno == 0 ? "Nijedno čekiranje nije promenjeno." : "Promenjeno čekiranje: " + r.Promenjeno + ".") +
                (r.PromenjenoOstalih == 0 ? "" : "\nNeaktivnim radnicima i radnicima bez ovih uloga promenjeno je još " + r.PromenjenoOstalih + "."));
        }
    }
}
