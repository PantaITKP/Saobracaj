using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Planiranje.Kontrole;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Tema.Controls;

namespace Saobracaj.Planiranje.Forme
{
    public partial class frmOPOsoblje : Saobracaj.Tema.BaseForm
    {
        public static string code = "frmOPOsoblje";
        // Dorada 2: uloge i podaci radnika su u OP_OsobljePlan (šest uloga); u dbo.Delavci se ništa ne upisuje.
        private static string[] Uloge => OsobljeRepo.KoloneUloga;
        // Čekiranja u gridu taba Osobe (uloge i status).
        private static readonly string[] CekiranjaOsobe =
            { "Aktivan", "Masinovodja", "PregledacKola", "Vozovodja", "Manevrista", "PomocnikMasinovodje", "MasinovodjaManevre",
              "Teren", "Auto", "SamoDomicilna", "Lekarski", "PeriodicniIspit", "Skolovanje" };

        public bool Pravo { get; }

        // Faza 2: svi podaci radnika se menjaju u gridu. Stanice su combo kolone (cmbMaticna, cmbTeren) vezane na ID kolone,
        // a same ID kolone se ne prikazuju.
        // Status iz Delavci i Izmenio ostaju u podacima (DodajRadnika, Sačuvaj), ali se ne prikazuju.
        private readonly DataGridView tabOsoblje = EkranOP.NovaTabela("RowVer", "MaticnaStanicaID", "TerenStanicaID", "OJStanicaID", "StatusDelavci", "Izmenio", "PotvrdaMoguca", "PlanDanasID", "MaticnaNaziv", "OJNaziv", "VrstaDanas", "SifraZvanja");
        // 020 (D): filter po zvanju (šifra radnog mesta iz dbo.Delavci) – samo prikaz, izbor važi dok je forma otvorena.
        private readonly CheckBox cekZvMasinovodje = new CheckBox { Text = ZvanjeOsoblja.NazivMasinovodje, Checked = true, AutoSize = true };
        private readonly CheckBox cekZvOstalo = new CheckBox { Text = ZvanjeOsoblja.NazivOstalo, Checked = true, AutoSize = true };
        // Filter po stanici: matična ili stanica na terenu (Teren = 1).
        private readonly ComboBox cbStanica = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
        private bool punimStanice;
        // Sortiranje iz zaglavlja (Šifra, Radnik) – pamti se i posle Osveži/Sačuvaj.
        private string sortOsoba;
        // Srpski redosled slova (č, ć posle c; đ posle d; š posle s; ž posle z) za sortiranje i spisak stanica.
        private static readonly System.Globalization.CultureInfo Srpski = SrpskaKultura();
        private readonly DataGridViewComboBoxColumn cmbMaticna = KolonaStanice("cmbMaticna", "MaticnaStanicaID", "Matična stanica");
        private readonly DataGridViewComboBoxColumn cmbTeren = KolonaStanice("cmbTeren", "TerenStanicaID", "Stanica na terenu");
        private readonly KarticaPolja kartOsobe = new KarticaPolja("Radnici u planiranju");
        private readonly ComboBox cbPrikaz = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly TextBox txtIme = new TextBox();
        private readonly CheckBox[] cekUloge =
        {
            new CheckBox { Text = "Mašinovođa", Tag = "Masinovodja" }, new CheckBox { Text = "Pregledač kola", Tag = "PregledacKola" },
            new CheckBox { Text = "Vozovođa", Tag = "Vozovodja" }, new CheckBox { Text = "Manevrista", Tag = "Manevrista" },
            new CheckBox { Text = "Pomoćnik mašinovođe", Tag = "PomocnikMasinovodje" }, new CheckBox { Text = "Mašinovođa manevre", Tag = "MasinovodjaManevre" }
        };
        private bool filtriram;
        private readonly MatricaPanel matricaPruga = new MatricaPanel("Pruga", false);
        private readonly MatricaPanel matricaSerija = new MatricaPanel("Serija", true);
        private readonly DataGridView tabTurnusi = EkranOP.NovaTabela("ID", "DeSifra", "TurnusID");
        private readonly DataGridView tabOdsustva = EkranOP.NovaTabela();
        // Syncfusion tabela sa Excel filterom (TabelaSaFilterom); izbor se vraća po šifri radnika.
        private readonly TabelaSaFilterom tabPregledi = new TabelaSaFilterom("DeSifra");
        private readonly TabelaSaFilterom tabSmene = new TabelaSaFilterom("DeSifra");
        private readonly Label lblPeriodSmena = new Label();
        private readonly UredjivacReda poljaTurnus = new UredjivacReda("Dodela turnusa");
        // Pravilo 8.14: premeštaj u drugu stanicu i teren po periodu (OP_OsobljeStanica) za izabranu osobu.
        private readonly DataGridView tabPeriodi = EkranOP.NovaTabela("ID", "DeSifra", "StanicaID");
        private readonly UredjivacReda poljaPeriod = new UredjivacReda("Premeštaj i teren po periodu (izabrani radnik)");
        // Periodi od danas pa nadalje, po radniku (filter „Stanica“).
        private ILookup<int, PeriodStanice> periodiOsoba = new PeriodStanice[0].ToLookup(p => p.DeSifra);
        // Panel „Premeštaj i teren po periodu“ ispod grida: sakriven, otvara ga dugme „Premeštaj“ (režim PREMESTAJ),
        // čekiranje Terena ili dupli klik na „Stanica na terenu“ (režim TEREN). Promena reda dok je panel otvoren = Otkaži.
        private Panel panelPeriod;
        private Splitter splitPeriod;
        private readonly Label lblPeriod = new Label();
        private bool rezimTeren;
        private DataRow terenRed;          // radnik za koga je panel otvoren u režimu TEREN
        private bool terenNovo;            // panel je otvorilo čekiranje Terena: Otkaži vraća Teren na 0
        private int? terenPeriodId;        // izmena postojećeg zapisa TEREN
        private int? panelOsoba;
        // Radnici kojima je Teren odčekiran: pri čuvanju se zatvara zapis TEREN koji važi danas (ne briše se).
        private readonly HashSet<int> zatvoriTeren = new HashSet<int>();
        // Turnus radnika (OP_OsobljePlan.TurnusID): combo posle kolone Radnik; prazno = bez turnusa.
        private readonly DataGridViewComboBoxColumn cmbTurnus = new DataGridViewComboBoxColumn
        {
            Name = "cmbTurnus", DataPropertyName = "TurnusID", HeaderText = "Turnus", DisplayMember = "Naziv", ValueMember = "ID",
            DisplayStyle = DataGridViewComboBoxDisplayStyle.Nothing, FlatStyle = FlatStyle.Flat, Width = 190, SortMode = DataGridViewColumnSortMode.NotSortable
        };
        private Dictionary<int, string> naziviStanica = new Dictionary<int, string>();
        private Dictionary<int, string> naziviTurnusa = new Dictionary<int, string>();
        private readonly UredjivacReda poljaOdsustvo = new UredjivacReda("Odsustva");
        private readonly CheckBox cekMasinovodje = new CheckBox { Text = "Mašinovođe" };
        private readonly CheckBox cekPregledaci = new CheckBox { Text = "Pregledači" };
        private readonly CheckBox cekVozovodje = new CheckBox { Text = "Vozovođe" };
        private readonly CheckBox cekManevristi = new CheckBox { Text = "Manevristi" };
        private readonly CheckBox cekPomocnici = new CheckBox { Text = "Pomoćnici mašinovođe" };
        private readonly CheckBox cekMasinovodjeManevre = new CheckBox { Text = "Mašinovođe manevre" };
        private readonly DateTimePicker dtPregledOd = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "dd.MM.yyyy", Value = DateTime.Today.AddDays(-30) };
        private readonly DateTimePicker dtPregledDo = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "dd.MM.yyyy", Value = DateTime.Today.AddDays(60) };

        public frmOPOsoblje()
        {
            InitializeComponent();
            PrimeniNoviIzgled();
            PoveziMatrice();
            Pravo = PraviloPristupa.Proveri(code);
        }

        private int? IzabranaOsoba
        {
            get
            {
                DataRow r = EkranOP.Izabran(tabOsoblje);
                return r == null ? (int?)null : Convert.ToInt32(r["DeSifra"]);
            }
        }

        private async Task Osvezi()
        {
            if (panelPeriod != null && panelPeriod.Visible) OtkaziPeriod();
            int? izabrana = IzabranaOsoba;
            await EkranOP.Ucitaj(this, () => new
            {
                Osobe = OsobljeRepo.Svi(false),
                Stanice = StaniceRepo.ZaIzborSrb(),
                Turnusi = TurnusiRepo.Svi(),
                Razlozi = OdsustvaRepo.Razlozi(),
                Zaposleni = OdsustvaRepo.Zaposleni(),
                Pruge = KvalifikacijeRepo.Pruge(),
                Serije = KvalifikacijeRepo.Serije(),
                Mesta = KvalifikacijeRepo.MestaPruga(),
                Periodi = OsobljeStanicaRepo.ZaPeriod(DateTime.Today, DateTime.Today.AddYears(50))
            }, p =>
            {
                periodiOsoba = p.Periodi.ToLookup(x => x.DeSifra);
                poljaPeriod.IzvorIzbora("StanicaID", p.Stanice, "Naziv", "ID", true);
                PostaviStanice(p.Stanice, p.Osobe);
                PostaviTurnuse(p.Turnusi, p.Osobe);
                zatvoriTeren.Clear();
                PostaviMesta(p.Mesta);
                poljaTurnus.IzvorIzbora("TurnusID", p.Turnusi, "Naziv", "ID", false);
                poljaOdsustvo.IzvorIzbora("DeSifra", p.Zaposleni, "Naziv", "DeSifra", true);
                poljaOdsustvo.IzvorIzbora("RazlogID", p.Razlozi, "Naziv", "ID", true);
                poljaOdsustvo.IzvorIzbora("OdobrioDeSifra", p.Zaposleni.Copy(), "Naziv", "DeSifra", true);
                PostaviFilterStanica(p.Osobe);
                p.Osobe.Locale = Srpski;
                if (sortOsoba != null) p.Osobe.DefaultView.Sort = sortOsoba;
                tabOsoblje.DataSource = p.Osobe;
                var __ = UcitajPromeneDanas();
                IzaberiOsobu(izabrana);
                // Neupisane izmene u matrici se ne gaze osvežavanjem drugog taba.
                if (!matricaPruga.ImaIzmena) matricaPruga.Postavi(p.Pruge.Radnici, p.Pruge.Redovi, p.Pruge.Stavke);
                if (!matricaSerija.ImaIzmena) matricaSerija.Postavi(p.Serije.Radnici, p.Serije.Redovi, p.Serije.Stavke);
            });
            await OsveziOdsustva();
        }

        private void IzaberiOsobu(int? sifra)
        {
            if (!sifra.HasValue) return;
            foreach (DataGridViewRow r in tabOsoblje.Rows)
                if (r.Visible && Convert.ToInt32(r.Cells["DeSifra"].Value) == sifra.Value)
                {
                    tabOsoblje.CurrentCell = r.Cells["Naziv"];
                    return;
                }
        }

        private async Task PrikaziOsobu()
        {
            DataRow r = EkranOP.Izabran(tabOsoblje);
            if (r == null) return;
            int d = Convert.ToInt32(r["DeSifra"]);
            await EkranOP.Ucitaj(this, () => new { Turnusi = TurnusiRepo.DodeleOsobe(d), Periodi = OsobljeStanicaRepo.Postoji ? OsobljeStanicaRepo.ZaOsobu(d) : null }, t =>
            {
                if (IzabranaOsoba != d) return;
                tabTurnusi.DataSource = t.Turnusi;
                tabPeriodi.DataSource = t.Periodi;
            });
        }

        // ---------- Panel „Premeštaj i teren po periodu“ ----------

        private static DataRow RedGrida(DataGridView g, int red)
        {
            return red < 0 || red >= g.Rows.Count ? null : (g.Rows[red].DataBoundItem as DataRowView)?.Row;
        }

        private static bool Ziv(DataRow r)
        {
            return r != null && r.RowState != DataRowState.Detached && r.RowState != DataRowState.Deleted;
        }

        // Dugme „Premeštaj“: panel u režimu PREMESTAJ za izabranog radnika (upis odmah, kao do sada).
        private void OtvoriPremestaj()
        {
            if (!OsobljeStanicaRepo.Postoji) { EkranOP.Poruka(this, "U bazi nema tabele OP_OsobljeStanica. Pokrenite skriptu OP_053."); return; }
            DataRow r = EkranOP.Izabran(tabOsoblje);
            if (r == null) { EkranOP.Poruka(this, "Izaberite radnika u tabeli."); return; }
            if (panelPeriod.Visible) OtkaziPeriod();
            rezimTeren = false;
            terenRed = null;
            terenNovo = false;
            terenPeriodId = null;
            panelOsoba = Convert.ToInt32(r["DeSifra"]);
            PripremiPolja("Premeštaj", null, DateTime.Today, null, null);
            lblPeriod.Text = "Premeštaj: " + Convert.ToString(r["Naziv"]) + ". Izaberite stanicu i period, pa Potvrdi (upisuje se odmah). Teren se unosi čekiranjem kolone Teren.";
            PrikaziPanel();
        }

        // Čekiranje Terena (novo = true) ili dupli klik na „Stanica na terenu“: panel u režimu TEREN.
        // Novo: stanica prazna, Od = danas, Do prazno; postojeći zapis TEREN (i posle ponovnog čekiranja) se menja.
        private void OtvoriTeren(DataRow r, bool novo)
        {
            if (!Ziv(r)) return;
            if (!OsobljeStanicaRepo.Postoji)
            {
                // Pre OP_053 teren nema period: stanica na terenu se bira u gridu kao do sada.
                cmbTeren.ReadOnly = false;
                return;
            }
            if (panelPeriod.Visible && !(rezimTeren && terenRed == r)) OtkaziPeriod();
            int sifra = Convert.ToInt32(r["DeSifra"]);
            int? postojeci = r.IsNull("TerenID") ? (int?)null : Convert.ToInt32(r["TerenID"]);
            PeriodStanice p = postojeci.HasValue ? periodiOsoba[sifra].FirstOrDefault(x => x.ID == postojeci.Value) : null;
            rezimTeren = true;
            terenRed = r;
            terenNovo = novo;
            terenPeriodId = postojeci;
            panelOsoba = sifra;
            if (p != null)
                PripremiPolja("Teren", p.StanicaID, p.Od, p.Do, p.Napomena);
            else if (novo)
                PripremiPolja("Teren", null, DateTime.Today, null, null);
            else
                PripremiPolja("Teren", IdIliNull(r, "TerenStanicaID"), DateTime.Today, null, null);
            lblPeriod.Text = "Teren: " + Convert.ToString(r["Naziv"]) + (p != null ? " (izmena zapisa od " + p.Od.ToString("dd.MM.yyyy") + ")" : "") +
                ". Izaberite stanicu na terenu i period, pa Potvrdi (upisuje se odmah). Otkaži" + (novo ? " vraća Teren na nečekirano." : " zatvara panel bez izmena.");
            PrikaziPanel();
            poljaPeriod.Polje("StanicaID").Focus();
        }

        private void PripremiPolja(string vrsta, int? stanica, DateTime od, DateTime? doDatuma, string napomena)
        {
            poljaPeriod.Popuni(null);
            var v = (ComboBox)poljaPeriod.Polje("Vrsta");
            v.SelectedItem = vrsta;
            poljaPeriod.Omoguci("Vrsta", false);
            var s = (ComboBox)poljaPeriod.Polje("StanicaID");
            if (stanica.HasValue) s.SelectedValue = stanica.Value; else s.SelectedIndex = s.Items.Count > 0 ? 0 : -1;
            ((DateTimePicker)poljaPeriod.Polje("Od")).Value = od;
            var d = (DateTimePicker)poljaPeriod.Polje("Do");
            if (doDatuma.HasValue) { d.Value = doDatuma.Value; d.Checked = true; } else d.Checked = false;
            poljaPeriod.Polje("Napomena").Text = napomena ?? "";
        }

        private void PrikaziPanel()
        {
            if (panelOdsustva != null && panelOdsustva.Visible) SakrijOdsustva();
            splitPeriod.Visible = panelPeriod.Visible = true;
            if (panelPeriod.ClientSize.Width > 0) poljaPeriod.Kartica.Height = poljaPeriod.Kartica.Rasporedi(panelPeriod.ClientSize.Width);
            var _ = PrikaziOsobu();
        }

        private void SakrijPanel()
        {
            splitPeriod.Visible = panelPeriod.Visible = false;
            rezimTeren = false;
            terenRed = null;
            terenNovo = false;
            terenPeriodId = null;
            panelOsoba = null;
            tabOsoblje.Invalidate();
        }

        // Promena reda dok je panel otvoren: posle obrade događaja (filter, sortiranje i osvežavanje vraćaju isti red) – Otkaži.
        private void ProveriIzborPanela()
        {
            if (panelPeriod.Visible && !filtriram && IzabranaOsoba != panelOsoba) OtkaziPeriod();
        }

        // Redovi čije se kolone (osim navedenih) nisu menjale od učitavanja.
        private static bool OstaloNeizmenjeno(DataRow r, params string[] osim)
        {
            if (r.RowState != DataRowState.Modified) return true;
            foreach (DataColumn c in r.Table.Columns)
            {
                if (osim.Contains(c.ColumnName) || c.ColumnName.StartsWith("__filter_") || c.DataType == typeof(byte[])) continue;
                if (!Equals(r[c, DataRowVersion.Original], r[c, DataRowVersion.Current])) return false;
            }
            return true;
        }

        private static readonly string[] KoloneTerena = { "Teren", "TerenStanicaID", "TerenID", "TerenOd", "TerenDo" };

        private void OtkaziPeriod()
        {
            DataRow r = terenRed;
            bool vrati = rezimTeren && terenNovo && Ziv(r);
            SakrijPanel();
            if (!vrati) return;
            if (r.HasVersion(DataRowVersion.Proposed)) r.EndEdit();
            // Red koji se menjao samo čekiranjem Terena vraća se u učitano stanje; inače se samo odčekira Teren.
            if (OstaloNeizmenjeno(r, KoloneTerena) && !Bit(r, "Teren", DataRowVersion.Original) && r.IsNull(r.Table.Columns["TerenStanicaID"], DataRowVersion.Original))
                r.RejectChanges();
            else
            {
                r["Teren"] = false;
                if (!r.IsNull("TerenStanicaID")) r["TerenStanicaID"] = DBNull.Value;
            }
            OsveziKolonuTerena();
            tabOsoblje.Invalidate();
        }

        // Potvrdi: proverava stanicu i Do >= Od. Premeštaj se upisuje kao do sada; teren u jednoj transakciji sa Teren = 1
        // i stanicom na terenu u OP_OsobljePlan (OsobljeRepo.PostaviTeren), pa se red grida usklađuje bez osvežavanja.
        private void PotvrdiPeriod()
        {
            int? s = poljaPeriod.IzabranID("StanicaID");
            if (!s.HasValue) { EkranOP.Poruka(this, "Izaberite stanicu."); return; }
            DateTime od = poljaPeriod.DatumVreme("Od").Date;
            DateTime? doDatuma = poljaPeriod.DatumIliNull("Do")?.Date;
            if (doDatuma < od) { EkranOP.Poruka(this, "Kraj perioda ne može biti pre početka. Za period bez kraja ostavite „Do“ prazno."); return; }
            string napomena = poljaPeriod.TekstIliNull("Napomena");
            if (!panelOsoba.HasValue) return;
            int sifra = panelOsoba.Value;

            if (!rezimTeren)
            {
                if (EkranOP.Izvrsi(this, () => OsobljeStanicaRepo.Dodaj(sifra, s.Value, od, doDatuma, OsobljeStanicaRepo.Premestaj, napomena)))
                {
                    SakrijPanel();
                    var _ = OsveziPeriode();
                }
                return;
            }

            DataRow r = terenRed;
            if (!Ziv(r)) { SakrijPanel(); return; }
            tabOsoblje.EndEdit();
            if (r.HasVersion(DataRowVersion.Proposed)) r.EndEdit();
            byte[] rv = r.IsNull("RowVer") ? null : (byte[])r["RowVer"];
            int? tid = terenPeriodId;
            byte[] novi = null;
            int noviId = 0;
            if (!EkranOP.Izvrsi(this, () => { novi = OsobljeRepo.PostaviTeren(sifra, rv, tid, s.Value, od, doDatuma, napomena, out noviId); })) return;
            bool samoTeren = OstaloNeizmenjeno(r, KoloneTerena);
            r["Teren"] = true;
            r["TerenStanicaID"] = s.Value;
            r["RowVer"] = novi;
            r["TerenID"] = noviId;
            r["TerenOd"] = od;
            r["TerenDo"] = (object)doDatuma ?? DBNull.Value;
            // Teren je upisan u bazu: red bez drugih izmena više nije „izmenjen“ (Sačuvaj ga ne šalje ponovo).
            if (samoTeren) r.AcceptChanges();
            zatvoriTeren.Remove(sifra);
            SakrijPanel();
            OsveziKolonuTerena();
            var __ = OsveziPeriode();
        }

        // Posle upisa perioda: periodi (filter „Stanica“, tabela perioda) bez ponovnog učitavanja radnika – izmene u gridu ostaju.
        private async Task OsveziPeriode()
        {
            await EkranOP.Ucitaj(this, () => OsobljeStanicaRepo.ZaPeriod(DateTime.Today, DateTime.Today.AddYears(50)), p =>
            {
                periodiOsoba = p.ToLookup(x => x.DeSifra);
                var t = tabOsoblje.DataSource as DataTable;
                if (t != null) PostaviFilterStanica(t);
                tabOsoblje.Invalidate();
            });
            await PrikaziOsobu();
        }

        // Teren = 1 bez zapisa TEREN koji važi danas (nema ga ili počinje kasnije): red je narandžast (provera 25 u OP_004).
        private bool TerenBezPerioda(DataRow r)
        {
            if (!OsobljeStanicaRepo.Postoji || !Bit(r, "Teren")) return false;
            if (panelPeriod.Visible && rezimTeren && terenRed == r) return false;
            return r.IsNull("TerenID") || (!r.IsNull("TerenOd") && Convert.ToDateTime(r["TerenOd"]).Date > DateTime.Today);
        }

        // ---------- Turnus u gridu Osoba ----------

        // Izvor combo kolone Turnus: prazno, aktivni turnusi i neaktivni koji su nekome dodeljeni (sa oznakom).
        // Uz to kolona TurnusNaziv (za sortiranje po nazivu) i nazivi za filter u zaglavlju.
        private void PostaviTurnuse(DataTable turnusi, DataTable osobe)
        {
            var t = new DataTable();
            t.Columns.Add("ID", typeof(int));
            t.Columns.Add("Naziv", typeof(string));
            t.Rows.Add(DBNull.Value, "");
            var dodeljeni = new HashSet<int>(osobe.Rows.Cast<DataRow>().Where(o => !o.IsNull("TurnusID")).Select(o => Convert.ToInt32(o["TurnusID"])));
            naziviTurnusa = new Dictionary<int, string>();
            foreach (DataRow r in turnusi.Rows)
            {
                int id = Convert.ToInt32(r["ID"]);
                bool aktivan = Convert.ToBoolean(r["Aktivan"]);
                if (!aktivan && !dodeljeni.Contains(id)) continue;
                string naziv = Convert.ToString(r["Naziv"]) + (aktivan ? "" : " (neaktivan)");
                t.Rows.Add(id, naziv);
                naziviTurnusa[id] = naziv;
            }
            foreach (int id in dodeljeni.Where(x => !naziviTurnusa.ContainsKey(x)).ToList())
            {
                naziviTurnusa[id] = "(turnus ID " + id + ")";
                t.Rows.Add(id, naziviTurnusa[id]);
            }
            cmbTurnus.DataSource = t;
            if (!osobe.Columns.Contains("TurnusNaziv")) osobe.Columns.Add("TurnusNaziv", typeof(string));
            foreach (DataRow o in osobe.Rows)
                o["TurnusNaziv"] = o.IsNull("TurnusID") ? (object)DBNull.Value : NazivTurnusa(Convert.ToInt32(o["TurnusID"]));
            osobe.AcceptChanges();
        }

        private string NazivTurnusa(int id)
        {
            string n;
            return naziviTurnusa.TryGetValue(id, out n) ? n : "(turnus ID " + id + ")";
        }

        // Izbor turnusa: naziv za sortiranje (datum početka se ne bira ovde, nego pri generisanju po mesecu).
        private void TurnusIzabran(DataRow r)
        {
            int? novi = IdIliNull(r, "TurnusID");
            object naziv = novi.HasValue ? (object)NazivTurnusa(novi.Value) : DBNull.Value;
            if (!Equals(r["TurnusNaziv"], naziv)) r["TurnusNaziv"] = naziv;
        }

        // Filter u zaglavlju combo kolona traži po prikazanom nazivu (stanica, turnus).
        private object PrikazZaFilter(string kolona, object v)
        {
            if (v == null || v == DBNull.Value) return v;
            string n;
            switch (kolona)
            {
                case "MaticnaStanicaID":
                case "TerenStanicaID":
                case "OJStanicaID":
                    return naziviStanica.TryGetValue(Convert.ToInt32(v), out n) ? n : v;
                case "TurnusID":
                    return naziviTurnusa.TryGetValue(Convert.ToInt32(v), out n) ? n : v;
                default:
                    return v;
            }
        }

        // Desni klik → Prikaži turnus: forma Turnusi sa izabranim turnusom.
        // Turnus radnika (generisani plan): jedan nemodalni prozor po radniku; bez plana – poruka i ponuda Turnusi → Generisanje.
        private void OtvoriTurnusRadnika(DateTime? dan)
        {
            DataRow r = EkranOP.Izabran(tabOsoblje);
            if (r == null) { EkranOP.Poruka(this, "Izaberite radnika."); return; }
            var _ = frmTurnusRadnika.Otvori(this, Convert.ToInt32(r["DeSifra"]), dan);
        }

        private void PrikaziTurnus()
        {
            DataRow r = EkranOP.Izabran(tabOsoblje);
            int? t = r == null ? null : IdIliNull(r, "TurnusID");
            if (!t.HasValue) { EkranOP.Poruka(this, "Radnik nema turnus."); return; }
            var f = new frmOPTurnusi();
            f.IzaberiTurnus(t.Value);
            f.Show(this);
        }

        private void ObrisiPeriod()
        {
            DataRow r = EkranOP.Izabran(tabPeriodi);
            if (r == null) { EkranOP.Poruka(this, "Izaberite period u tabeli."); return; }
            if (!EkranOP.Potvrdi(this, "Obrisati period " + Convert.ToString(r["Vrsta"]).ToLowerInvariant() + " " + Convert.ToString(r["Stanica"]) + " od " + Convert.ToDateTime(r["Od"]).ToString("dd.MM.yyyy") + "?")) return;
            int id = Convert.ToInt32(r["ID"]);
            if (EkranOP.Izvrsi(this, () => OsobljeStanicaRepo.Obrisi(id)))
            {
                var _ = OsveziPeriode();
            }
        }

        private static bool Bit(DataRow r, string kolona, DataRowVersion verzija = DataRowVersion.Current)
        {
            object v = r[kolona, verzija];
            return v != DBNull.Value && Convert.ToBoolean(v);
        }

        // Izmenjeni redovi taba Osobe (DataRow sa RowState Modified).
        private List<DataRow> IzmenjeniRedovi()
        {
            tabOsoblje.EndEdit();
            var t = tabOsoblje.DataSource as DataTable;
            if (t == null) return new List<DataRow>();
            // EndEdit zatvara samo ćeliju; red ostaje u izmeni (RowState Unchanged) dok se ne pređe na drugi red, pa se izmena ne bi videla.
            foreach (DataRow r in t.Rows)
                if (r.HasVersion(DataRowVersion.Proposed)) r.EndEdit();
            return t.Rows.Cast<DataRow>().Where(r => r.RowState == DataRowState.Modified).ToList();
        }

        private static int? IdIliNull(DataRow r, string kolona, DataRowVersion verzija)
        {
            object v = r[kolona, verzija];
            return v == DBNull.Value ? (int?)null : Convert.ToInt32(v);
        }

        private RadnikPlana Radnik(DataRow r)
        {
            DataRowVersion o = r.HasVersion(DataRowVersion.Original) ? DataRowVersion.Original : DataRowVersion.Current;
            return new RadnikPlana
            {
                TurnusID = IdIliNull(r, "TurnusID", DataRowVersion.Current),
                ZatvoriTeren = zatvoriTeren.Contains(Convert.ToInt32(r["DeSifra"])),
                DeSifra = Convert.ToInt32(r["DeSifra"]),
                Naziv = Convert.ToString(r["Naziv"]),
                Aktivan = Bit(r, "Aktivan"),
                Masinovodja = Bit(r, "Masinovodja"),
                PregledacKola = Bit(r, "PregledacKola"),
                Vozovodja = Bit(r, "Vozovodja"),
                Manevrista = Bit(r, "Manevrista"),
                PomocnikMasinovodje = Bit(r, "PomocnikMasinovodje"),
                MasinovodjaManevre = Bit(r, "MasinovodjaManevre"),
                MaticnaStanicaID = r.IsNull("MaticnaStanicaID") ? (int?)null : Convert.ToInt32(r["MaticnaStanicaID"]),
                OJStanicaID = !r.Table.Columns.Contains("OJStanicaID") || r.IsNull("OJStanicaID") ? (int?)null : Convert.ToInt32(r["OJStanicaID"]),
                Teren = Bit(r, "Teren"),
                // Bez Terena stanica na terenu ne postoji (CK_OP_OsobljePlan_TerenStanica).
                TerenStanicaID = !Bit(r, "Teren") || r.IsNull("TerenStanicaID") ? (int?)null : Convert.ToInt32(r["TerenStanicaID"]),
                Auto = Bit(r, "Auto"),
                SamoDomicilna = Bit(r, "SamoDomicilna"),
                Lekarski = Bit(r, "Lekarski"),
                PeriodicniIspit = Bit(r, "PeriodicniIspit"),
                Skolovanje = Bit(r, "Skolovanje"),
                Napomena = r.IsNull("Napomena") || string.IsNullOrWhiteSpace(Convert.ToString(r["Napomena"])) ? null : Convert.ToString(r["Napomena"]).Trim(),
                RowVer = r.IsNull("RowVer") ? null : (byte[])r["RowVer"]
            };
        }

        // Sačuvaj: svi izmenjeni redovi grida u jednoj transakciji (OsobljeRepo.Sacuvaj proverava RowVer po redu).
        private void SacuvajOsobe()
        {
            List<RadnikPlana> radnici = IzmenjeniRedovi().Select(Radnik).ToList();
            if (radnici.Count == 0) { EkranOP.Poruka(this, "Nema izmena."); return; }

            // Radnik sa bar jednom od šest uloga ili „Samo domicilna“ mora imati matičnu stanicu.
            List<string> bezStanice = radnici.Where(r => (r.ImaUlogu || r.SamoDomicilna) && !r.MaticnaStanicaID.HasValue).Select(r => r.Naziv).ToList();
            if (bezStanice.Count > 0)
            {
                EkranOP.Poruka(this, "Radnik sa ulogom ili „Samo domicilna“ mora imati matičnu stanicu. Izaberite stanicu u koloni „Matična stanica“:\n\n" + string.Join("\n", bezStanice.Take(15)) +
                    (bezStanice.Count > 15 ? "\n… i još " + (bezStanice.Count - 15) : ""));
                return;
            }
            // Radnik na terenu mora imati stanicu na terenu (ispravka 04.12.).
            List<string> terenBez = radnici.Where(r => r.Teren && !r.TerenStanicaID.HasValue).Select(r => r.Naziv).ToList();
            if (terenBez.Count > 0)
            {
                EkranOP.Poruka(this, "Radnik na terenu mora imati stanicu na terenu. Dupli klik na „Stanica na terenu“ otvara unos terena, ili odčekirajte Teren:\n\n" + string.Join("\n", terenBez.Take(15)) +
                    (terenBez.Count > 15 ? "\n… i još " + (terenBez.Count - 15) : ""));
                return;
            }
            if (EkranOP.Izvrsi(this, () => OsobljeRepo.Sacuvaj(radnici)))
            {
                // Promena turnusa / matične stanice preračunava plan od sutra: otvoreni prozori „Turnus radnika“ se osvežavaju.
                foreach (RadnikPlana r in radnici) ObavestenjePlana.Javi(r.DeSifra);
                var _ = Osvezi();
            }
        }

        // ---------- Tab Osobe: stanice, Teren, filteri, dodavanje radnika (faza 2) ----------

        private static DataGridViewComboBoxColumn KolonaStanice(string ime, string kolona, string naslov)
        {
            return new DataGridViewComboBoxColumn
            {
                Name = ime,
                DataPropertyName = kolona,
                HeaderText = naslov,
                DisplayMember = "Naziv",
                ValueMember = "ID",
                DisplayStyle = DataGridViewComboBoxDisplayStyle.Nothing,
                FlatStyle = FlatStyle.Flat,
                Width = 170,
                SortMode = DataGridViewColumnSortMode.NotSortable
            };
        }

        // Izvor combo kolona: prazna stavka + aktivne stanice u Srbiji. Stanica koju radnik već ima, a nije na spisku
        // (neaktivna ili van Srbije), dodaje se sa oznakom, da se vrednost ne izgubi i da grid ne javlja grešku.
        private void PostaviStanice(DataTable stanice, DataTable osobe)
        {
            var t = new DataTable();
            t.Columns.Add("ID", typeof(int));
            t.Columns.Add("Naziv", typeof(string));
            t.Rows.Add(DBNull.Value, "");
            var ima = new HashSet<int>();
            foreach (DataRow s in stanice.Rows)
            {
                int id = Convert.ToInt32(s["ID"]);
                if (ima.Add(id)) t.Rows.Add(id, Convert.ToString(s["Naziv"]));
            }
            foreach (DataRow o in osobe.Rows)
                foreach (string k in new[] { "MaticnaStanicaID", "TerenStanicaID", "OJStanicaID" })
                    if (osobe.Columns.Contains(k) && !o.IsNull(k) && ima.Add(Convert.ToInt32(o[k])))
                        t.Rows.Add(Convert.ToInt32(o[k]), "(stanica ID " + Convert.ToInt32(o[k]) + " – nije na spisku)");
            cmbMaticna.DataSource = t;
            cmbTeren.DataSource = t.Copy();
            cmbOJ.DataSource = t.Copy();
            naziviStanica = t.Rows.Cast<DataRow>().Where(x => !x.IsNull("ID")).ToDictionary(x => Convert.ToInt32(x["ID"]), x => Convert.ToString(x["Naziv"]));
            PostaviNaziveStanica(osobe);
        }

        // Teren (ispravka 04.12., OP_056): matična stanica se nikad ne menja. Čekiranje otvara panel „Premeštaj i teren“
        // u režimu TEREN (Potvrdi upisuje zapis TEREN, Otkaži vraća Teren na 0). Odčekiranje briše stanicu na terenu (NULL),
        // a pri čuvanju se zapis TEREN koji važi danas zatvara (Do = juče ili danas). Stanica na terenu jednaka matičnoj: upozorenje.
        private void TerenPromenjen(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            DataGridViewColumn kolona = tabOsoblje.Columns[e.ColumnIndex];
            var r = (tabOsoblje.Rows[e.RowIndex].DataBoundItem as DataRowView)?.Row;
            if (r == null) return;
            int red = e.RowIndex;
            if (kolona == cmbMaticna || kolona == cmbOJ)
            {
                StanicaIzabrana(r, kolona);
                return;
            }
            if (kolona == cmbTurnus)
            {
                TurnusIzabran(r);
                tabOsoblje.InvalidateRow(red);
                return;
            }
            if (kolona.Name == "Teren")
            {
                if (!Bit(r, "Teren"))
                {
                    if (!r.IsNull("TerenStanicaID")) r["TerenStanicaID"] = DBNull.Value;
                    zatvoriTeren.Add(Convert.ToInt32(r["DeSifra"]));
                    if (panelPeriod.Visible && rezimTeren && terenRed == r) SakrijPanel();
                    tabOsoblje.InvalidateRow(red);
                    // Poslednji radnik na terenu: kolona „Stanica na terenu“ se skriva (posle obrade događaja).
                    BeginInvoke((Action)OsveziKolonuTerena);
                    return;
                }
                tabOsoblje.InvalidateRow(red);
                // Promena tekuće ćelije i kolona unutar CellValueChanged nije dozvoljena (ponovni ulaz), pa ide posle obrade događaja.
                BeginInvoke((Action)(() =>
                {
                    OsveziKolonuTerena();
                    if (!Ziv(r) || !Bit(r, "Teren")) return;
                    OtvoriTeren(r, true);
                    if (!OsobljeStanicaRepo.Postoji && red < tabOsoblje.Rows.Count && tabOsoblje.Rows[red].Visible)
                    {
                        tabOsoblje.CurrentCell = tabOsoblje.Rows[red].Cells[cmbTeren.Index];
                        tabOsoblje.BeginEdit(true);
                    }
                }));
            }
            else if (kolona == cmbTeren && Bit(r, "Teren") && !r.IsNull("TerenStanicaID") && Equals(r["TerenStanicaID"], r["MaticnaStanicaID"]))
            {
                string ime = Convert.ToString(r["Naziv"]);
                BeginInvoke((Action)(() => EkranOP.Poruka(this, "Stanica na terenu je ista kao matična stanica (" + ime + "). Proverite izbor – čuvanje nije blokirano.")));
            }
        }

        // Stanica na terenu se bira samo kad je Teren čekiran.
        private bool TerenCekiran(int red)
        {
            var r = (tabOsoblje.Rows[red].DataBoundItem as DataRowView)?.Row;
            return r != null && Bit(r, "Teren");
        }

        // Kolona „Stanica na terenu“ se vidi samo kad bar jedan prikazan radnik ima čekiran Teren.
        private void OsveziKolonuTerena()
        {
            bool ima = tabOsoblje.Rows.Cast<DataGridViewRow>().Any(g => g.Visible && TerenCekiran(g.Index));
            if (cmbTeren.Visible == ima) return;
            if (!ima && tabOsoblje.CurrentCell != null && tabOsoblje.CurrentCell.OwningColumn == cmbTeren)
            {
                tabOsoblje.EndEdit();
                tabOsoblje.CurrentCell = tabOsoblje.CurrentRow.Cells["Naziv"];
            }
            cmbTeren.Visible = ima;
        }

        private static System.Globalization.CultureInfo SrpskaKultura()
        {
            foreach (string ime in new[] { "sr-Latn-RS", "sr-Latn-CS" })
                try { return System.Globalization.CultureInfo.GetCultureInfo(ime); }
                catch (System.Globalization.CultureNotFoundException) { }
            return System.Globalization.CultureInfo.CurrentCulture;
        }

        // Sortiranje iz menija zaglavlja (Šifra kao broj, Radnik po prezimenu i imenu srpskim redosledom).
        // Menja se samo redosled prikaza (DataView.Sort): izmene u redovima ostaju, a filteri se ponovo primenjuju.
        private void SortirajOsobe(DataGridViewColumn kolona, bool rastuce)
        {
            var t = tabOsoblje.DataSource as DataTable;
            if (t == null) return;
            int? izabrana = IzabranaOsoba;
            tabOsoblje.EndEdit();
            sortOsoba = "[" + KolonaSortiranja(kolona) + "] " + (rastuce ? "ASC" : "DESC");
            t.Locale = Srpski;
            t.DefaultView.Sort = sortOsoba;
            PrimeniFilter();
            IzaberiOsobu(izabrana);
        }

        // Stavka filtera po stanici.
        private sealed class StavkaStanice
        {
            internal int? ID;
            internal bool BezMaticne;
            internal string Naziv;
            public override string ToString() { return Naziv; }
        }

        private static int? IdIliNull(DataRow r, string kolona)
        {
            return r.IsNull(kolona) ? (int?)null : Convert.ToInt32(r[kolona]);
        }

        // Spisak filtera: (sve stanice), (bez matične stanice), zatim stanice koje su matične ili stanice na terenu
        // bar jednog radnika, po nazivu. Izbor se zadržava ako stanica i dalje postoji.
        private void PostaviFilterStanica(DataTable osobe)
        {
            var nazivi = new Dictionary<int, string>();
            var izvor = cmbMaticna.DataSource as DataTable;
            if (izvor != null)
                foreach (DataRow s in izvor.Rows)
                    if (!s.IsNull("ID")) nazivi[Convert.ToInt32(s["ID"])] = Convert.ToString(s["Naziv"]);
            var ids = new HashSet<int>();
            foreach (DataRow o in osobe.Rows)
            {
                int? m = IdIliNull(o, "MaticnaStanicaID"), t = IdIliNull(o, "TerenStanicaID");
                if (m.HasValue) ids.Add(m.Value);
                if (t.HasValue && Bit(o, "Teren")) ids.Add(t.Value);
                foreach (PeriodStanice p in periodiOsoba[Convert.ToInt32(o["DeSifra"])]) ids.Add(p.StanicaID);
            }
            var stanice = ids.Select(id => new StavkaStanice { ID = id, Naziv = nazivi.ContainsKey(id) ? nazivi[id] : "stanica ID " + id })
                .OrderBy(s => s.Naziv, StringComparer.Create(Srpski, true)).ToList();

            var bila = cbStanica.SelectedItem as StavkaStanice;
            punimStanice = true;
            try
            {
                cbStanica.Items.Clear();
                cbStanica.Items.Add(new StavkaStanice { Naziv = "(sve stanice)" });
                cbStanica.Items.Add(new StavkaStanice { BezMaticne = true, Naziv = "(bez matične stanice)" });
                foreach (StavkaStanice s in stanice) cbStanica.Items.Add(s);
                int i = 0;
                if (bila != null && bila.BezMaticne) i = 1;
                else if (bila != null && bila.ID.HasValue)
                {
                    int k = stanice.FindIndex(s => s.ID == bila.ID);
                    if (k >= 0) i = k + 2;
                }
                cbStanica.SelectedIndex = i;
            }
            finally { punimStanice = false; }
        }

        private bool ProlaziStanicu(DataRow r)
        {
            var s = cbStanica.SelectedItem as StavkaStanice;
            if (s == null || (!s.BezMaticne && !s.ID.HasValue)) return true;
            if (s.BezMaticne) return r.IsNull("MaticnaStanicaID");
            // Matična, stanica na terenu ili stanica premeštaja/terena po periodu od danas nadalje (pravilo 8.14).
            return IdIliNull(r, "MaticnaStanicaID") == s.ID || (Bit(r, "Teren") && IdIliNull(r, "TerenStanicaID") == s.ID)
                || periodiOsoba[Convert.ToInt32(r["DeSifra"])].Any(p => p.StanicaID == s.ID);
        }

        // Filteri iznad grida: Aktivni/Svi, uloge (unija – radnik sa bilo kojom čekiranom ulogom) i deo imena.
        // Redovi se skrivaju u gridu (ne preko RowFilter-a), jer RowFilter koristi filter u zaglavlju kolona.
        private void PrimeniFilter()
        {
            if (filtriram || !(tabOsoblje.DataSource is DataTable)) return;
            filtriram = true;
            try
            {
                int? izabrana = IzabranaOsoba;
                tabOsoblje.EndEdit();
                tabOsoblje.CurrentCell = null;
                bool samoAktivni = cbPrikaz.SelectedIndex != 1;
                string[] uloge = cekUloge.Where(c => c.Checked).Select(c => (string)c.Tag).ToArray();
                string ime = Saobracaj.Agenti_jobs.StationNames.Normalize(txtIme.Text.Trim());
                foreach (DataGridViewRow g in tabOsoblje.Rows)
                {
                    var r = (g.DataBoundItem as DataRowView)?.Row;
                    if (r == null) continue;
                    bool vidi = (!samoAktivni || Bit(r, "Aktivan"))
                        && (uloge.Length == 0 || uloge.Any(u => Bit(r, u)))
                        && (!r.Table.Columns.Contains("SifraZvanja") || ZvanjeOsoblja.Prikazi(ZvanjeOsoblja.Sifra(r["SifraZvanja"]), cekZvMasinovodje.Checked, cekZvOstalo.Checked))
                        && (ime.Length == 0 || Saobracaj.Agenti_jobs.StationNames.Normalize(Convert.ToString(r["Naziv"])).Contains(ime))
                        && ProlaziStanicu(r);
                    if (g.Visible != vidi) g.Visible = vidi;
                }
                OsveziKolonuTerena();
                IzaberiOsobu(izabrana);
                if (tabOsoblje.CurrentCell == null)
                {
                    DataGridViewRow prvi = tabOsoblje.Rows.Cast<DataGridViewRow>().FirstOrDefault(x => x.Visible);
                    if (prvi != null) tabOsoblje.CurrentCell = prvi.Cells["Naziv"];
                }
            }
            finally { filtriram = false; }
        }

        // Gantogram osoblja za narednu nedelju, sa ulogama čekiranim u filteru; taskove i plan učitava sam.
        private void OtvoriGantogram()
        {
            var f = new frmOPGanttTaskova(frmOPGanttTaskova.Vrsta.Osoblje, DateTime.Today, DateTime.Today.AddDays(7), null, null, null);
            f.PostaviUloge(cekUloge.Where(c => c.Checked).Select(c => (string)c.Tag));
            f.Show(this);
        }

        // ---------- 020 (B): „kod kuće“ po kalendaru ----------

        // Kalendar izabranog radnika: dodavanje, izmena (od datuma) i zatvaranje, sa istorijom; plan radnika se odmah preračunava.
        private async Task KodKuceKalendar()
        {
            DataRow r = EkranOP.Izabran(tabOsoblje);
            if (r == null) { EkranOP.Poruka(this, "Izaberite radnika u tabeli."); return; }
            int d = Convert.ToInt32(r["DeSifra"]);
            string naziv = Convert.ToString(r["Naziv"]);
            List<KalendarKodKuce> l = null;
            await EkranOP.Ucitaj(this, () => TurnusPlanRepo.ImaKalendar() ? TurnusPlanRepo.Kalendari(new[] { d }, false) : null, x => l = x);
            if (l == null) { EkranOP.Poruka(this, TurnusPlanRepo.PorukaSemaKalendar); return; }
            List<KalendarKodKuce> aktivni = l.Where(x => x.Aktivan && (!x.VaziDo.HasValue || x.VaziDo.Value >= DateTime.Today)).ToList();
            Func<KalendarKodKuce, string> opis = x => "#" + x.ID + " " + x.Opis + ", od " + x.VaziOd.ToString("dd.MM.yyyy.") + (x.VaziDo.HasValue ? " do " + x.VaziDo.Value.ToString("dd.MM.yyyy.") : "") +
                                                      (x.Aktivan ? "" : " (zatvoren)");
            var radnje = new List<string> { "Dodaj nov kalendar" };
            radnje.AddRange(aktivni.Select(x => "Izmeni " + opis(x)));
            radnje.AddRange(aktivni.Select(x => "Zatvori " + opis(x)));
            KalendarKodKuce prvi = aktivni.FirstOrDefault();
            string radnja, sOd, sDo, napomena;
            DateTime vazi;
            bool prviD;
            using (var dl = new MaliDijalog("Kod kuće po kalendaru – " + naziv))
            {
                dl.Natpis(l.Count == 0 ? "Radnik nema kalendar. Program inače raspoređuje jedan blok kod kuće po mesecu (turnus sa stavkom „kod kuće“)."
                                       : "Kalendari: " + string.Join("; ", l.Take(6).Select(opis).ToArray()));
                ComboBox cbR = dl.Izbor("Radnja", radnje.ToArray());
                TextBox tOd = dl.Tekst("Kod kuće od dana u mesecu (1–31)");
                TextBox tDo = dl.Tekst("Do dana u mesecu (prazno = do kraja meseca; manji od „od“ = u sledećem mesecu, npr. 26.–5.)");
                if (prvi != null) { tOd.Text = prvi.DanOd.ToString(); tDo.Text = prvi.DanDo.HasValue ? prvi.DanDo.Value.ToString() : ""; }
                DateTimePicker dVazi = dl.Datum("Važi od (izmena: od tog dana; zatvaranje: važi do tog dana)", DateTime.Today.AddDays(1));
                ComboBox cbPrvi = dl.Izbor("Prvi radni dan posle", "Dnevna (D)", "Nastavak turnusa od prve stavke");
                TextBox tNap = dl.Tekst("Napomena / razlog");
                dl.Natpis("Dan iz kalendara je „kod kuće“; odsustvo ima prednost; zaključani, potvrđeni i ručno menjani dani se ne menjaju. Za zaposlenog u paru (PAR) taj dan se ne preslikava – „par razdvojen“.");
                if (!dl.Prikazi(this)) return;
                radnja = Convert.ToString(cbR.SelectedItem);
                sOd = tOd.Text.Trim(); sDo = tDo.Text.Trim(); napomena = tNap.Text;
                vazi = dVazi.Value.Date;
                prviD = cbPrvi.SelectedIndex != 1;
            }
            KalendarKodKuce izabran = aktivni.FirstOrDefault(x => radnja.EndsWith(opis(x), StringComparison.Ordinal));
            int od = 0, @do = 0;
            bool zatvori = radnja.StartsWith("Zatvori", StringComparison.Ordinal);
            if (!zatvori && (!int.TryParse(sOd, out od) || (sDo.Length > 0 && !int.TryParse(sDo, out @do))))
            { EkranOP.Poruka(this, "Dan „od“ i „do“ su brojevi 1–31 („do“ prazno = do kraja meseca)."); return; }
            int? doDan = sDo.Length == 0 ? (int?)null : @do;
            char pd = prviD ? KalendarKodKuce.PrviDnevna : KalendarKodKuce.PrviPrvaStavka;
            RezultatIzmenePlana rez = null;
            await EkranOP.Ucitaj(this, () => IzmenaPlana.U(PotvrdaSmene.FormaOsoblje, napomena, () =>
                zatvori ? TurnusPlanRepo.ZatvoriKalendar(izabran.ID, vazi, napomena, DateTime.Now)
                : izabran != null ? TurnusPlanRepo.IzmeniKalendar(izabran.ID, od, doDan, pd, napomena, vazi, DateTime.Now)
                : TurnusPlanRepo.DodajKalendar(new KalendarKodKuce { DeSifra = d, DanOd = od, DanDo = doDan, VaziOd = vazi, PrviDanPosle = pd, Napomena = napomena }, DateTime.Now)), x => rez = x);
            if (rez == null) return;
            ObavestenjePlana.Javi(null);
            EkranOP.Poruka(this, rez.Opis + "\nPreračunato dana plana: " + rez.Preracunato + "." +
                                 (rez.Neslaganja.Count > 0 ? "\n\n" + string.Join("\n", rez.Neslaganja.Take(12).ToArray()) : ""));
        }

        // Dodaj radnika: izbor iz dbo.Delavci onih kojih nema u OP_OsobljePlan; upisuje se aktivan, bez uloga.
        private async Task DodajRadnika()
        {
            if (IzmenjeniRedovi().Count > 0 && !EkranOP.Potvrdi(this, "Imate nesačuvane izmene, a dodavanje osvežava tabelu. Nastaviti bez čuvanja?")) return;
            DataTable kandidati = null;
            await EkranOP.Ucitaj(this, () => OsobljeRepo.ZaDodavanje(), t => kandidati = t);
            if (kandidati == null) return;
            if (kandidati.Rows.Count == 0) { EkranOP.Poruka(this, "Svi zaposleni iz kadrovske evidencije su već u planiranju."); return; }
            kandidati.Columns.Add("Prikaz", typeof(string), "Naziv + ' (' + DeSifra + ISNULL(', ' + StatusDelavci, '') + ')'");
            int? izabran;
            using (var d = new MaliDijalog("Dodaj radnika"))
            {
                ComboBox c = d.Izbor("Radnik (prezime i ime, šifra, status u Delavci)");
                c.DropDownStyle = ComboBoxStyle.DropDown;
                c.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
                c.AutoCompleteSource = AutoCompleteSource.ListItems;
                c.DisplayMember = "Prikaz";
                c.ValueMember = "DeSifra";
                c.DataSource = kandidati;
                c.SelectedIndex = -1;
                if (!d.Prikazi(this)) return;
                izabran = c.SelectedValue == null || c.SelectedIndex < 0 ? (int?)null : Convert.ToInt32(c.SelectedValue);
            }
            if (!izabran.HasValue) { EkranOP.Poruka(this, "Izaberite radnika sa spiska."); return; }
            int sifra = izabran.Value;
            if (!EkranOP.Izvrsi(this, () => OsobljeRepo.DodajRadnika(sifra))) return;
            // Novi radnik mora biti vidljiv: filteri se vraćaju na sve uloge i bez imena.
            foreach (CheckBox u in cekUloge) u.Checked = false;
            txtIme.Text = "";
            if (cbStanica.Items.Count > 0) cbStanica.SelectedIndex = 0;   // nov radnik nema matičnu stanicu
            await Osvezi();
            IzaberiOsobu(sifra);
            EkranOP.Poruka(this, "Radnik je dodat kao aktivan. Čekirajte uloge i izaberite matičnu stanicu, pa Sačuvaj.");
        }

        // ---------- Tab Kvalifikacije: deo pruge i dijalozi (faza 3) ----------

        // Mesta sa stanicom po pruzi (RB redom) – za celu prugu, dijalog i opis dela u ćeliji.
        private Dictionary<int, List<MestoNaPruzi>> mestaPoPruzi = new Dictionary<int, List<MestoNaPruzi>>();

        private void PostaviMesta(List<MestoNaPruzi> mesta)
        {
            mestaPoPruzi = mesta.GroupBy(m => m.PrugaID).ToDictionary(g => g.Key, g => g.OrderBy(m => m.RB).ToList());
        }

        private List<MestoNaPruzi> Mesta(int prugaID)
        {
            List<MestoNaPruzi> m;
            return mestaPoPruzi.TryGetValue(prugaID, out m) ? m : new List<MestoNaPruzi>();
        }

        // Kuke matrica: MatricaPanel ostaje opšta, a značenje dela (Od–Do = ID stanica pruge) zna forma.
        private void PoveziMatrice()
        {
            // Klik na praznu ćeliju = cela pruga (prvo i poslednje mesto sa stanicom po RB), bez roka.
            matricaPruga.PripremiNovu = s =>
            {
                List<MestoNaPruzi> m = Mesta(s.RedID);
                if (m.Count == 0) return;
                s.OdID = m[0].StanicaID;
                s.DoID = m[m.Count - 1].StanicaID;
            };
            matricaPruga.Uredi = (s, radnik, red) => DijalogPoznavanjePruge.Prikazi(this, radnik.Naziv, red.Naziv, Mesta(s.RedID), s);
            matricaPruga.Oznaka = s => !s.OdID.HasValue || !s.DoID.HasValue ? "?" : CelaPruga(s) ? null : "deo";
            matricaPruga.Opis = OpisDela;
            matricaSerija.Uredi = (s, radnik, red) => DijalogPoznavanjeSerije.Prikazi(this, radnik.Naziv, red.Naziv, s);
        }

        // Cela pruga: krajevi su prvo i poslednje mesto sa stanicom (u bilo kom smeru).
        private bool CelaPruga(StavkaMatrice s)
        {
            List<MestoNaPruzi> m = Mesta(s.RedID);
            if (m.Count == 0) return true;
            int a = m[0].StanicaID, b = m[m.Count - 1].StanicaID;
            return (s.OdID == a && s.DoID == b) || (s.OdID == b && s.DoID == a);
        }

        private string OpisDela(StavkaMatrice s)
        {
            if (!s.OdID.HasValue || !s.DoID.HasValue) return "Deo pruge nije zadat (pri čuvanju: cela pruga)";
            List<MestoNaPruzi> m = Mesta(s.RedID);
            Func<int, string> naziv = id => m.Where(x => x.StanicaID == id).Select(x => x.RB + " – " + x.Naziv).FirstOrDefault() ?? "stanica ID " + id + " (nije na pruzi)";
            return (CelaPruga(s) ? "Cela pruga: " : "Deo pruge: ") + naziv(s.OdID.Value) + "  →  " + naziv(s.DoID.Value) +
                (s.OdID == s.DoID ? "  (Od = Do)" : "");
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
            return IzmenjeniRedovi().Count > 0 || matricaPruga.ImaIzmena || matricaSerija.ImaIzmena;
        }

        private void DodeliTurnus()
        {
            int? d = IzabranaOsoba, t = poljaTurnus.IzabranID("TurnusID");
            if (!d.HasValue || !t.HasValue) { EkranOP.Poruka(this, "Izaberite osobu i turnus."); return; }
            DateTime od = poljaTurnus.DatumVreme("Od").Date;
            DateTime? doDatuma = poljaTurnus.DatumIliNull("Do")?.Date;
            if (doDatuma < od) { EkranOP.Poruka(this, "„Važi do“ ne može biti pre prvog radnog dana. Za turnus bez kraja ostavite „Važi do“ prazno."); return; }
            // Dodela sa datumima (OP_OsobljeTurnus) za postojeći generator smena; kolona „Turnus“ na tabu Osobe je OP_OsobljePlan.TurnusID.
            if (EkranOP.Izvrsi(this, () => TurnusiRepo.Dodeli(d.Value, t.Value, od, doDatuma)))
            {
                var _ = PrikaziOsobu();
            }
        }

        private async Task OsveziOdsustva()
        {
            DateTime od = dtPregledOd.Value.Date, doDan = dtPregledDo.Value.Date;
            // Filter uloga (šest uloga, unija): kolona uloge u OP_vOdsustvoPregled za svako čekiranje.
            var uloge = new List<string>();
            if (cekMasinovodje.Checked) uloge.Add("Masinovodja");
            if (cekPregledaci.Checked) uloge.Add("PregledacKola");
            if (cekVozovodje.Checked) uloge.Add("Vozovodja");
            if (cekManevristi.Checked) uloge.Add("Manevrista");
            if (cekPomocnici.Checked) uloge.Add("PomocnikMasinovodje");
            if (cekMasinovodjeManevre.Checked) uloge.Add("MasinovodjaManevre");
            await EkranOP.Ucitaj(this, () => OdsustvaRepo.Pregled(od, doDan, uloge), t => tabOdsustva.DataSource = t);
        }

        // Unos sa taba Odsustva ide kroz isti tok kao panel (OP_064): provera preklapanja, istorija i preračun plana turnusa.
        private async void DodajOdsustvo()
        {
            int? d = poljaOdsustvo.IzabranID("DeSifra"), razlog = poljaOdsustvo.IzabranID("RazlogID"), odobrio = poljaOdsustvo.IzabranID("OdobrioDeSifra");
            DateTime od = poljaOdsustvo.DatumVreme("Od").Date, doDan = poljaOdsustvo.DatumVreme("Do").Date;
            if (!d.HasValue || !razlog.HasValue || !odobrio.HasValue) { EkranOP.Poruka(this, "Izaberite zaposlenog, razlog i ko je odobrio."); return; }
            if (doDan < od) { EkranOP.Poruka(this, "Kraj odsustva ne može biti pre početka."); return; }
            string napomena = poljaOdsustvo.TekstIliNull("Napomena");
            string vrsta = null;
            await EkranOP.Ucitaj(this, () => OdsustvaRepo.VrstaRazloga(razlog.Value), v => vrsta = v);
            if (vrsta == null) return;
            var u = new OdsustvoTok.Unos { Kod = KodZaVrstu(vrsta), Od = od, Do = doDan, Napomena = napomena };
            string naziv = ((ComboBox)poljaOdsustvo.Polje("DeSifra")).Text;
            if (await OdsustvoTok.Sacuvaj(this, null, d.Value, naziv, u, razlog.Value, odobrio.Value, Saobracaj.Planiranje.Pravila.TurnusPlan.UlogaPlaner))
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
            if (IzmenjeniRedovi().Count > 0 && !EkranOP.Potvrdi(this, "Na tabu Osobe imate nesačuvane izmene, a ažuriranje osvežava i taj tab. Nastaviti bez čuvanja?")) return;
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
