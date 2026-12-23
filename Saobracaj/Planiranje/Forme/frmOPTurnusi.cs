using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Planiranje.Kontrole;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.Forme
{
    // Turnusi (KP-26-12-09), odozgo nadole:
    //  1. šifarnik pravila: pravila na nivou meseca (OP_TurnusPraviloMesec) i na nivou dana (OP_TurnusPraviloDan), unos u tabeli;
    //  2. definisanje turnusa: lista turnusa, naziv, opis, grupa (mesečno pravilo) i stavke redom (OP_TurnusStavka) sa proverom
    //     broja smena prema mesečnom pravilu i upozorenjem na preklapanje radnih stavki;
    //  3. dijagram: izmišljene osobe („Osoba 1“ …) za narednih 7 dana od danas, svaka sledeća počinje dan kasnije – samo prikaz.
    // Polja starog modela OP_Turnus (Obrazac, Pocetak, TrajanjeMin, DanaRada, DanaOdmora, Nocna) se računaju iz stavki pri čuvanju
    // (TurnusStavke.Obrazac), da postojeći generator smena i dalje radi.
    public partial class frmOPTurnusi : Saobracaj.Tema.BaseForm
    {
        public static string code = "frmOPTurnusi";
        public bool Pravo { get; }

        private static readonly string[] KoloneListe = { "Naziv", "Vrsta", "Grupa", "Aktivan" };
        private readonly DataGridView tabela = EkranOP.NovaTabela("ID", "MesecPraviloID", "Opis", "Pocetak", "TrajanjeMin", "DanaRada", "DanaOdmora", "Nocna", "Obrazac", "BrojStavki", "Dodeljen");
        private readonly UredjivacReda polja = new UredjivacReda("Turnus");
        private readonly UredjivacReda poljaGen = new UredjivacReda("Generisanje smena");

        // Šifarnik pravila: unos u tabeli; AutoNaziv = poslednji predlog naziva (naziv prati brojeve dok ga korisnik ne promeni).
        private readonly DataGridView tabMesec = new DataGridView();
        private readonly DataGridView tabDan = new DataGridView();
        private readonly DataGridView tabOgr = new DataGridView();
        private DataTable mesec = PraznaPravilaMeseca();
        private DataTable dan = PraznaPravilaDana();
        private DataTable ogr = PraznaOgranicenja();
        private bool punimPravila;

        // Smena po izboru (tip I): varijante A/B su sačuvana pravila tipa D ili N.
        private readonly DataGridViewComboBoxColumn kolVarA = KolonaVarijante("VarijantaAID", "Varijanta A");
        private readonly DataGridViewComboBoxColumn kolVarB = KolonaVarijante("VarijantaBID", "Varijanta B");
        private readonly DataGridViewComboBoxColumn kolPodr = new DataGridViewComboBoxColumn
        {
            Name = "Podrazumevana", DataPropertyName = "Podrazumevana", HeaderText = "Podraz.", Width = 60, FlatStyle = FlatStyle.Flat,
            DisplayMember = "Naziv", ValueMember = "Kod", SortMode = DataGridViewColumnSortMode.NotSortable,
            DataSource = new[] { new StavkaTipa { Kod = "A", Naziv = "A" }, new StavkaTipa { Kod = "B", Naziv = "B" } }.ToList()
        };

        // Ograničenja koja važe za izabrani turnus (čekirana); lista nudi aktivna i već čekirana neaktivna.
        private readonly CheckedListBox lstOgr = new CheckedListBox { CheckOnClick = true, IntegralHeight = false, BorderStyle = BorderStyle.None };
        private readonly HashSet<int> cekirana = new HashSet<int>();
        private bool punimOgr;

        private static DataGridViewComboBoxColumn KolonaVarijante(string ime, string naslov)
        {
            return new DataGridViewComboBoxColumn
            {
                Name = ime, DataPropertyName = ime, HeaderText = naslov, Width = 110, FlatStyle = FlatStyle.Flat,
                DisplayMember = "Naziv", ValueMember = "ID", SortMode = DataGridViewColumnSortMode.NotSortable
            };
        }

        private sealed class StavkaOgranicenja
        {
            internal int ID;
            internal string Naziv;
            public override string ToString() { return Naziv; }
        }

        // Stavke izabranog turnusa: PraviloDanID redom; ostale kolone su izračunate (prikaz).
        private readonly DataGridView tabStavke = new DataGridView();
        private readonly DataTable stavke = NovaTabelaStavki();
        private readonly DataGridViewComboBoxColumn kolPravilo = new DataGridViewComboBoxColumn
        {
            Name = "PraviloDanID", DataPropertyName = "PraviloDanID", HeaderText = "Stavka", DisplayMember = "Naziv", ValueMember = "ID",
            Width = 200, FlatStyle = FlatStyle.Flat, SortMode = DataGridViewColumnSortMode.NotSortable
        };
        private readonly Label lblProvera = new Label { AutoSize = false };

        // Dijagram
        private readonly PrikazTurnusa prikaz = new PrikazTurnusa();
        private readonly ComboBox cmbOsoba = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 70 };
        private readonly Label lblPeriod = new Label { AutoSize = true };
        private readonly CheckBox chkDruga = new CheckBox { Text = "Prikaži drugu varijantu (B umesto A)", AutoSize = true };
        // Period dijagrama: 7 ili 30 dana (turnus sa stavkom „jednom u periodu“ se vidi tek na 30).
        private readonly ComboBox cmbDana = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 80 };
        private int DanaDijagrama { get { return cmbDana.SelectedIndex == 1 ? 30 : 7; } }

        private bool imaPravila;        // šema posle OP_060
        private bool imaOgranicenja;    // šema posle OP_061
        private bool punim;             // popunjavanje editora, ne računa se kao izmena
        private bool izmenjeno;
        private bool vracamIzbor;
        private int? prikazanId;
        private int? traziId;           // turnus koji treba izabrati posle učitavanja (Prikaži turnus, posle čuvanja)

        public frmOPTurnusi()
        {
            InitializeComponent();
            PrimeniNoviIzgled();
            Pravo = PraviloPristupa.Proveri(code);
        }

        // Otvaranje sa izabranim turnusom (tab Osobe, desni klik → Prikaži turnus).
        internal void IzaberiTurnus(int id)
        {
            traziId = id;
            if (tabela.DataSource != null) IzaberiRed(id);
        }

        private static DataTable NovaTabelaStavki()
        {
            var t = new DataTable();
            t.Columns.Add("RB", typeof(int));
            t.Columns.Add("PraviloDanID", typeof(int));
            t.Columns.Add("Tip", typeof(string));
            t.Columns.Add("Vreme", typeof(string));
            t.Columns.Add("Dana", typeof(int));
            t.Columns.Add("DaniCiklusa", typeof(string));
            t.Columns.Add("Smena", typeof(string));
            // OP_065: stavka se u periodu (BrojDana mesečnog pravila) javlja samo jednom, u prvom prolazu.
            t.Columns.Add("Jednom", typeof(bool)).DefaultValue = false;
            return t;
        }

        private static DataTable PraznaPravilaMeseca()
        {
            var t = new DataTable();
            t.Columns.Add("ID", typeof(int));
            t.Columns.Add("Naziv", typeof(string));
            t.Columns.Add("BrojDana", typeof(int));
            t.Columns.Add("BrojSmena", typeof(int));
            t.Columns.Add("Opis", typeof(string));
            t.Columns.Add("Aktivan", typeof(bool));
            return t;
        }

        private static DataTable PraznaPravilaDana()
        {
            var t = new DataTable();
            t.Columns.Add("ID", typeof(int));
            t.Columns.Add("Naziv", typeof(string));
            t.Columns.Add("Tip", typeof(string));
            t.Columns.Add("Pocetak", typeof(string));
            t.Columns.Add("TrajanjeH", typeof(decimal));
            t.Columns.Add("BrojDana", typeof(int));
            t.Columns.Add("Smena", typeof(bool));
            t.Columns.Add("Opis", typeof(string));
            t.Columns.Add("Aktivan", typeof(bool));
            t.Columns.Add("VarijantaAID", typeof(int));
            t.Columns.Add("VarijantaBID", typeof(int));
            t.Columns.Add("Podrazumevana", typeof(string));
            return t;
        }

        private static DataTable PraznaOgranicenja()
        {
            var t = new DataTable();
            t.Columns.Add("ID", typeof(int));
            t.Columns.Add("Naziv", typeof(string));
            t.Columns.Add("Tip", typeof(string));
            t.Columns.Add("BrojSmena", typeof(int));
            t.Columns.Add("BrojDana", typeof(int));
            t.Columns.Add("Sati", typeof(decimal));
            t.Columns.Add("Opis", typeof(string));
            t.Columns.Add("Aktivan", typeof(bool));
            return t;
        }

        // ---------- Učitavanje ----------

        private async Task Osvezi()
        {
            if (prikazanId.HasValue && !traziId.HasValue) traziId = prikazanId;
            await EkranOP.Ucitaj(this, () =>
            {
                bool sema = TurnusiRepo.ImaPravila();
                bool sema061 = sema && TurnusiRepo.ImaOgranicenja();
                return new
                {
                    Sema = sema,
                    Sema061 = sema061,
                    Lista = TurnusiRepo.Svi(),
                    Mesec = sema ? TurnusiRepo.PravilaMeseca() : PraznaPravilaMeseca(),
                    Dan = sema ? TurnusiRepo.PravilaDana() : PraznaPravilaDana(),
                    Ogr = sema061 ? TurnusiRepo.Ogranicenja() : PraznaOgranicenja(),
                    Vrste = TurnusVrsteRepo.Vrste()
                };
            }, p =>
            {
                vrsteTurnusa = p.Vrste;
                imaPravila = p.Sema;
                imaOgranicenja = p.Sema061;
                Omoguci();
                PostaviPravilaMeseca(p.Mesec);
                PostaviPravilaDana(p.Dan);
                PostaviOgranicenja(p.Ogr);
                izmenjeno = false;
                prikazanId = null;
                tabela.DataSource = p.Lista;
                if (traziId.HasValue) IzaberiRed(traziId.Value);
                traziId = null;
                if (!prikazanId.HasValue && EkranOP.Izabran(tabela) == null) { var _ = Prikazi(null); }
                if (!imaPravila) EkranOP.Poruka(this, TurnusiRepo.PorukaSema);
            });
        }

        private void Omoguci()
        {
            foreach (Control c in new Control[] { tabMesec, tabDan, tabStavke }) c.Enabled = imaPravila;
            foreach (Control b in dugmadPravila) b.Enabled = imaPravila;
            tabOgr.Enabled = lstOgr.Enabled = imaOgranicenja;
            foreach (Control b in dugmadOgranicenja) b.Enabled = imaOgranicenja;
            kolVarA.Visible = kolVarB.Visible = kolPodr.Visible = imaOgranicenja;
        }

        private readonly List<Control> dugmadPravila = new List<Control>();
        private readonly List<Control> dugmadOgranicenja = new List<Control>();

        private void PostaviPravilaMeseca(DataTable t)
        {
            punimPravila = true;
            try
            {
                if (!t.Columns.Contains("AutoNaziv")) t.Columns.Add("AutoNaziv", typeof(string));
                foreach (DataRow r in t.Rows)
                    r["AutoNaziv"] = TurnusStavke.PredlogNazivaMeseca(Convert.ToInt32(r["BrojDana"]), Convert.ToInt32(r["BrojSmena"]));
                t.AcceptChanges();
                mesec = t;
                tabMesec.DataSource = mesec;
            }
            finally { punimPravila = false; }
            PostaviIzborGrupe();
        }

        private void PostaviPravilaDana(DataTable t)
        {
            punimPravila = true;
            try
            {
                if (!t.Columns.Contains("AutoNaziv")) t.Columns.Add("AutoNaziv", typeof(string));
                dan = t;
                Dictionary<int, PraviloDana> sva = PravilaPoId();
                foreach (DataRow r in t.Rows)
                    r["AutoNaziv"] = PredlogNazivaDana(r, sva);
                t.AcceptChanges();
                PostaviIzborVarijanti();
                tabDan.DataSource = dan;
            }
            finally { punimPravila = false; }
            PostaviIzborStavki();
            Preracunaj();
        }

        // Predlog naziva pravila dana; smena po izboru iz naziva varijanti („12h dan ili noć“).
        private static string PredlogNazivaDana(DataRow r, Dictionary<int, PraviloDana> sva)
        {
            char tip = TipReda(r);
            if (tip == 'I')
            {
                PraviloDana a = null, b = null;
                if (!r.IsNull("VarijantaAID")) sva.TryGetValue(Convert.ToInt32(r["VarijantaAID"]), out a);
                if (!r.IsNull("VarijantaBID")) sva.TryGetValue(Convert.ToInt32(r["VarijantaBID"]), out b);
                return TurnusStavke.PredlogNazivaIzbora(a, b);
            }
            return TurnusStavke.PredlogNazivaDana(tip, r.IsNull("TrajanjeH") ? (decimal?)null : Convert.ToDecimal(r["TrajanjeH"]), BrojDanaReda(r));
        }

        // Izvor combo kolona Varijanta A/B: sačuvana pravila tipa D ili N (neaktivna sa oznakom) i pravila koja su već izabrana.
        private void PostaviIzborVarijanti()
        {
            var koriscena = new HashSet<int>();
            foreach (DataRow r in dan.Rows.Cast<DataRow>().Where(Ziv))
                foreach (string k in new[] { "VarijantaAID", "VarijantaBID" })
                    if (!r.IsNull(k)) koriscena.Add(Convert.ToInt32(r[k]));
            var t = new DataTable();
            t.Columns.Add("ID", typeof(int));
            t.Columns.Add("Naziv", typeof(string));
            foreach (DataRow r in dan.Rows.Cast<DataRow>().Where(Ziv).Where(x => !x.IsNull("ID"))
                         .OrderBy(x => Convert.ToString(x["Naziv"]), StringComparer.Create(CultureInfo.GetCultureInfo("sr-Latn-RS"), true)))
            {
                int id = Convert.ToInt32(r["ID"]);
                char tip = TipReda(r);
                bool aktivan = !r.IsNull("Aktivan") && Convert.ToBoolean(r["Aktivan"]);
                if (((tip == 'D' || tip == 'N') && aktivan) || koriscena.Contains(id))
                    t.Rows.Add(id, Convert.ToString(r["Naziv"]) + (aktivan ? "" : " (neaktivno)") + (tip == 'D' || tip == 'N' ? "" : " (nije D/N)"));
            }
            kolVarA.DataSource = t;
            kolVarB.DataSource = t.Copy();
        }

        private static char TipReda(DataRow r)
        {
            string t = r.IsNull("Tip") ? "" : Convert.ToString(r["Tip"]).Trim();
            return t.Length == 1 ? t[0] : ' ';
        }

        private static int BrojDanaReda(DataRow r)
        {
            return r.IsNull("BrojDana") ? 1 : Convert.ToInt32(r["BrojDana"]);
        }

        private static bool Ziv(DataRow r)
        {
            return r.RowState != DataRowState.Deleted && r.RowState != DataRowState.Detached;
        }

        // Pravilo dana iz reda tabele (i neupisane izmene: dijagram se osvežava odmah).
        private static PraviloDana PraviloIzReda(DataRow r)
        {
            TimeSpan p;
            string poc = r.IsNull("Pocetak") ? "" : Convert.ToString(r["Pocetak"]).Trim();
            string pod = r.IsNull("Podrazumevana") ? "" : Convert.ToString(r["Podrazumevana"]).Trim();
            return new PraviloDana
            {
                VarijantaAID = r.IsNull("VarijantaAID") ? (int?)null : Convert.ToInt32(r["VarijantaAID"]),
                VarijantaBID = r.IsNull("VarijantaBID") ? (int?)null : Convert.ToInt32(r["VarijantaBID"]),
                Podrazumevana = pod.Length == 1 ? pod[0] : (char?)null,
                ID = r.IsNull("ID") ? 0 : Convert.ToInt32(r["ID"]),
                Naziv = r.IsNull("Naziv") ? "" : Convert.ToString(r["Naziv"]).Trim(),
                Tip = TipReda(r),
                Pocetak = TimeSpan.TryParseExact(poc, @"h\:mm", CultureInfo.InvariantCulture, out p) ? p : (TimeSpan?)null,
                TrajanjeH = r.IsNull("TrajanjeH") ? (decimal?)null : Convert.ToDecimal(r["TrajanjeH"]),
                BrojDana = BrojDanaReda(r),
                Smena = !r.IsNull("Smena") && Convert.ToBoolean(r["Smena"]),
                Opis = r.IsNull("Opis") || Convert.ToString(r["Opis"]).Trim().Length == 0 ? null : Convert.ToString(r["Opis"]).Trim(),
                Aktivan = !r.IsNull("Aktivan") && Convert.ToBoolean(r["Aktivan"])
            };
        }

        // Sačuvana pravila dana po ID (sa trenutnim vrednostima iz tabele).
        private Dictionary<int, PraviloDana> PravilaPoId()
        {
            var d = new Dictionary<int, PraviloDana>();
            foreach (DataRow r in dan.Rows)
                if (Ziv(r) && !r.IsNull("ID")) d[Convert.ToInt32(r["ID"])] = PraviloIzReda(r);
            TurnusStavke.PoveziVarijante(d);
            return d;
        }

        // Combo „Grupa (mesečno pravilo)“: prazno, aktivna pravila i neaktivno koje izabrani turnus već ima (sa oznakom).
        private void PostaviIzborGrupe()
        {
            var c = (ComboBox)polja.Polje("MesecPraviloID");
            int? trenutni = polja.IzabranID("MesecPraviloID");
            if (!trenutni.HasValue && polja.Red != null && !polja.Red.IsNull("MesecPraviloID")) trenutni = Convert.ToInt32(polja.Red["MesecPraviloID"]);
            var t = new DataTable();
            t.Columns.Add("ID", typeof(int));
            t.Columns.Add("Naziv", typeof(string));
            foreach (DataRow r in mesec.Rows)
            {
                if (!Ziv(r) || r.IsNull("ID")) continue;
                int id = Convert.ToInt32(r["ID"]);
                bool aktivan = Convert.ToBoolean(r["Aktivan"]);
                if (!aktivan && id != trenutni) continue;
                t.Rows.Add(id, Convert.ToString(r["Naziv"]) + (aktivan ? "" : " (neaktivno)"));
            }
            bool bio = punim;
            punim = true;
            try
            {
                polja.IzvorIzbora("MesecPraviloID", t, "Naziv", "ID", true);
                if (trenutni.HasValue) c.SelectedValue = trenutni.Value;
                else c.SelectedIndex = 0;
            }
            finally { punim = bio; }
        }

        // Izvor combo kolone Stavka: aktivna pravila dana i neaktivna koja turnus već koristi (sa oznakom).
        private void PostaviIzborStavki()
        {
            var koriscena = new HashSet<int>(stavke.Rows.Cast<DataRow>().Where(r => !r.IsNull("PraviloDanID")).Select(r => Convert.ToInt32(r["PraviloDanID"])));
            var t = new DataTable();
            t.Columns.Add("ID", typeof(int));
            t.Columns.Add("Naziv", typeof(string));
            foreach (DataRow r in dan.Rows.Cast<DataRow>().Where(Ziv).Where(x => !x.IsNull("ID")).OrderBy(x => Convert.ToString(x["Naziv"]), StringComparer.Create(CultureInfo.GetCultureInfo("sr-Latn-RS"), true)))
            {
                int id = Convert.ToInt32(r["ID"]);
                bool aktivan = Convert.ToBoolean(r["Aktivan"]);
                if (!aktivan && !koriscena.Contains(id)) continue;
                t.Rows.Add(id, Convert.ToString(r["Naziv"]) + (aktivan ? "" : " (neaktivno)"));
            }
            foreach (int id in koriscena.Where(x => !t.Rows.Cast<DataRow>().Any(r => Convert.ToInt32(r["ID"]) == x)).ToList())
                t.Rows.Add(id, "(pravilo ID " + id + ")");
            kolPravilo.DataSource = t;
        }

        // ---------- Lista i izbor turnusa ----------

        private void IzaberiRed(int id)
        {
            foreach (DataGridViewRow r in tabela.Rows)
                if (r.Visible && Convert.ToInt32(((DataRowView)r.DataBoundItem)["ID"]) == id)
                {
                    tabela.CurrentCell = r.Cells["Naziv"];
                    return;
                }
        }

        // Promena izabranog turnusa: neupisane izmene se ne gube bez pitanja.
        private void IzborPromenjen()
        {
            if (vracamIzbor || tabela.SelectedRows.Count == 0) return;
            DataRow r = EkranOP.Izabran(tabela);
            int? id = r == null ? (int?)null : Convert.ToInt32(r["ID"]);
            if (id == prikazanId) return;
            if (izmenjeno && !EkranOP.Potvrdi(this, "Turnus ima nesačuvane izmene. Odbaciti ih?"))
            {
                vracamIzbor = true;
                try { if (prikazanId.HasValue) IzaberiRed(prikazanId.Value); else tabela.ClearSelection(); }
                finally { vracamIzbor = false; }
                return;
            }
            var _ = Prikazi(r);
        }

        private async Task Prikazi(DataRow r)
        {
            int? id = r == null ? (int?)null : Convert.ToInt32(r["ID"]);
            List<KeyValuePair<int, bool>> lista = new List<KeyValuePair<int, bool>>();
            List<int> ogrTurnusa = new List<int>();
            if (id.HasValue && imaPravila)
            {
                bool ok = false;
                await EkranOP.Ucitaj(this, () => Tuple.Create(TurnusiRepo.StavkeSaJednom(id.Value), TurnusiRepo.OgranicenjaTurnusa(id.Value)),
                    l => { lista = l.Item1; ogrTurnusa = l.Item2; ok = true; });
                if (!ok) return;
                DataRow sada = EkranOP.Izabran(tabela);
                if (sada == null || Convert.ToInt32(sada["ID"]) != id.Value) return;   // u međuvremenu izabran drugi
            }
            punim = true;
            try
            {
                stavke.Rows.Clear();
                foreach (var p in lista)
                {
                    DataRow nr = stavke.NewRow();
                    nr["PraviloDanID"] = p.Key;
                    nr["Jednom"] = p.Value;
                    stavke.Rows.Add(nr);
                }
                stavke.AcceptChanges();
                cekirana.Clear();
                cekirana.UnionWith(ogrTurnusa);
                PostaviListuOgranicenja();
                PostaviIzborStavki();
                polja.Popuni(r);
                PostaviIzborGrupe();
                PrikaziVrstu(id);
                prikazanId = id;
                izmenjeno = false;
            }
            finally { punim = false; }
            Preracunaj();
        }

        private void Novo()
        {
            if (izmenjeno && !EkranOP.Potvrdi(this, "Turnus ima nesačuvane izmene. Odbaciti ih?")) return;
            vracamIzbor = true;
            try { tabela.ClearSelection(); }
            finally { vracamIzbor = false; }
            var _ = Prikazi(null);
            polja.Polje("Naziv").Focus();
        }

        // ---------- Stavke ----------

        private List<int> IdStavki(out bool nepotpuno)
        {
            nepotpuno = false;
            var l = new List<int>();
            foreach (DataRow r in stavke.Rows)
            {
                if (r.IsNull("PraviloDanID")) { nepotpuno = true; continue; }
                l.Add(Convert.ToInt32(r["PraviloDanID"]));
            }
            return l;
        }

        // Stavke redom iz editora (kopije sa rednim brojem i „jednom u periodu“); stavka bez pravila se preskače.
        private List<PraviloDana> StavkeTurnusa(Dictionary<int, PraviloDana> pravila)
        {
            var l = new List<PraviloDana>();
            foreach (DataRow r in stavke.Rows)
            {
                PraviloDana p;
                if (r.IsNull("PraviloDanID") || !pravila.TryGetValue(Convert.ToInt32(r["PraviloDanID"]), out p)) continue;
                PraviloDana k = p.Kopija();
                k.Redni = l.Count + 1;
                k.JednomUPeriodu = !r.IsNull("Jednom") && Convert.ToBoolean(r["Jednom"]);
                l.Add(k);
            }
            return l;
        }

        // „Jednom u periodu“ po stavci sa pravilom (redom, za čuvanje).
        private List<bool> JednomStavki()
        {
            return stavke.Rows.Cast<DataRow>().Where(r => !r.IsNull("PraviloDanID")).Select(r => !r.IsNull("Jednom") && Convert.ToBoolean(r["Jednom"])).ToList();
        }

        // Promena pravila stavke: „kod kuće“ (K) je podrazumevano jednom u periodu, ostale nisu (korisnik može da promeni).
        private void PraviloStavkePromenjeno(int red)
        {
            if (punim || red < 0 || red >= stavke.Rows.Count) return;
            DataRow r = stavke.Rows[red];
            PraviloDana p;
            bool k = !r.IsNull("PraviloDanID") && PravilaPoId().TryGetValue(Convert.ToInt32(r["PraviloDanID"]), out p) && p.Tip == 'K';
            bool bio = punim;
            punim = true;
            try { r["Jednom"] = k; }
            finally { punim = bio; }
            // OP_077: iza noćne se sam doda „Odmor iz noćne“ (R) – korisnik može da ga ukloni. Posle završetka izmene ćelije (BeginInvoke).
            PraviloDana pn;
            if (!r.IsNull("PraviloDanID") && PravilaPoId().TryGetValue(Convert.ToInt32(r["PraviloDanID"]), out pn) && pn.Tip == 'N')
                BeginInvoke(new Action(() => DodajOdmorIza(r)));
        }

        // Odmah iza stavke (noćne) dodaje stavku „Odmor iz noćne“, ako tamo već nije; bez aktivnog pravila R samo poruka.
        private void DodajOdmorIza(DataRow r)
        {
            int i = stavke.Rows.IndexOf(r);
            if (i < 0) return;
            PraviloDana sled;
            if (i + 1 < stavke.Rows.Count && !stavke.Rows[i + 1].IsNull("PraviloDanID") &&
                PravilaPoId().TryGetValue(Convert.ToInt32(stavke.Rows[i + 1]["PraviloDanID"]), out sled) && sled.Tip == TurnusStavke.OdmorIzNocne) return;
            int? odmor = PrvoPravilo(TurnusStavke.OdmorIzNocne);
            if (!odmor.HasValue)
            {
                EkranOP.Poruka(this, "Iza noćne treba „Odmor iz noćne“, ali nema aktivnog pravila tipa „Odmor iz noćne“ (R). Dodajte ga u pravilima dana (desno gore) ili sačuvajte novu noćnu – tada se pravi samo.");
                return;
            }
            tabStavke.EndEdit();
            DataRow n = stavke.NewRow();
            n["PraviloDanID"] = odmor.Value;
            n["Jednom"] = false;
            bool bio = punim;
            punim = true;
            try { stavke.Rows.InsertAt(n, i + 1); }
            finally { punim = bio; }
            Izmena();
        }

        // Mesečno pravilo izabrano na formi: (broj dana, minimum) ili null.
        private Tuple<int, int> IzabranaGrupa()
        {
            int? grupa = polja.IzabranID("MesecPraviloID");
            DataRow m = grupa.HasValue ? mesec.Rows.Cast<DataRow>().FirstOrDefault(x => Ziv(x) && !x.IsNull("ID") && Convert.ToInt32(x["ID"]) == grupa.Value) : null;
            return m == null ? null : Tuple.Create(Convert.ToInt32(m["BrojDana"]), Convert.ToInt32(m["BrojSmena"]));
        }

        private void DodajStavku()
        {
            tabStavke.EndEdit();
            stavke.Rows.Add(null, DBNull.Value);
            Izmena();
            tabStavke.CurrentCell = tabStavke.Rows[tabStavke.Rows.Count - 1].Cells["PraviloDanID"];
            tabStavke.BeginEdit(true);
            var combo = tabStavke.EditingControl as ComboBox;
            if (combo != null) combo.DroppedDown = true;
        }

        private void UkloniStavku()
        {
            if (tabStavke.CurrentRow == null || tabStavke.CurrentRow.Index < 0) return;
            tabStavke.EndEdit();
            stavke.Rows.RemoveAt(tabStavke.CurrentRow.Index);
            Izmena();
        }

        private void PomeriStavku(int smer)
        {
            if (tabStavke.CurrentRow == null) return;
            tabStavke.EndEdit();
            int i = tabStavke.CurrentRow.Index, j = i + smer;
            if (j < 0 || j >= stavke.Rows.Count) return;
            int kolona = tabStavke.CurrentCell.ColumnIndex;
            bool bio = punim;
            punim = true;
            try
            {
                foreach (string k in new[] { "PraviloDanID", "Jednom" })
                {
                    object a = stavke.Rows[i][k], b = stavke.Rows[j][k];
                    stavke.Rows[i][k] = b;
                    stavke.Rows[j][k] = a;
                }
            }
            finally { punim = bio; }
            Izmena();
            tabStavke.CurrentCell = tabStavke.Rows[j].Cells[kolona];
        }

        private void Izmena()
        {
            if (punim) return;
            izmenjeno = true;
            Preracunaj();
        }

        // Izračunate kolone stavki, provera prema mesečnom pravilu, preklapanja i dijagram – odmah, bez čuvanja.
        private void Preracunaj()
        {
            if (punim) return;
            Dictionary<int, PraviloDana> pravila = PravilaPoId();
            bool nepotpuno;
            IdStavki(out nepotpuno);
            List<PraviloDana> osnovne = StavkeTurnusa(pravila);
            Tuple<int, int> grupaDana = IzabranaGrupa();
            // Šablon perioda (OP_065): turnus sa stavkom „jednom u periodu“ ima ciklus = BrojDana grupe; inače su to same stavke.
            List<PraviloDana> lista = TurnusStavke.SablonPerioda(osnovne, grupaDana == null ? (int?)null : grupaDana.Item1);
            bool jednom = TurnusStavke.ImaJednom(osnovne);

            int pomak = 0;
            bool bio = punim;
            punim = true;
            try
            {
                for (int i = 0; i < stavke.Rows.Count; i++)
                {
                    DataRow r = stavke.Rows[i];
                    r["RB"] = i + 1;
                    PraviloDana p;
                    if (r.IsNull("PraviloDanID") || !pravila.TryGetValue(Convert.ToInt32(r["PraviloDanID"]), out p))
                    {
                        foreach (string k in new[] { "Tip", "Vreme", "DaniCiklusa", "Smena" }) r[k] = "";
                        r["Dana"] = DBNull.Value;
                        continue;
                    }
                    r["Tip"] = TurnusStavke.NazivTipa(p.Tip);
                    r["Vreme"] = TurnusStavke.OpisVremena(p);
                    r["Dana"] = Math.Max(1, p.BrojDana);
                    r["DaniCiklusa"] = TurnusStavke.OpisDana(pomak, p.BrojDana);
                    r["Smena"] = p.Smena ? "Da" : "";
                    pomak += Math.Max(1, p.BrojDana);
                }
            }
            finally { punim = bio; }

            // Provera
            var linije = new List<string>();
            bool upozorenje = false;
            if (!imaPravila) linije.Add(TurnusiRepo.PorukaSema);
            else if (lista.Count == 0 && !nepotpuno) linije.Add("Dodajte stavke turnusa (dugme Dodaj); stavke se ređaju redom i ponavljaju u krug.");
            else
            {
                if (nepotpuno) { linije.Add("Stavka bez izabranog pravila se ne računa."); upozorenje = true; }
                int ciklus = TurnusStavke.CiklusDana(lista);
                string tekst = (jednom ? "Period (ciklus): " : "Ciklus: ") + ciklus + " " + TurnusStavke.Mnozina(ciklus, "dan", "dana", "dana") + ".";
                List<string> greskePerioda = TurnusStavke.ProveriPeriod(osnovne, grupaDana == null ? (int?)null : grupaDana.Item1);
                if (greskePerioda.Count > 0) { upozorenje = true; linije.AddRange(greskePerioda.Select(x => "Period: " + x + " (turnus se ne može sačuvati)")); }
                else if (jednom)
                    linije.Add(TurnusStavke.OpisPerioda(osnovne, grupaDana.Item1, null) +
                               " Stavke „jednom u periodu“ samo u prvom prolazu; ostale se ponavljaju do kraja perioda, pa period kreće od RB 1.");
                if (grupaDana == null)
                    tekst += "  Izaberite grupu (mesečno pravilo) za proveru broja smena.";
                else
                {
                    // KP-26-12-14: minimum (BrojSmena grupe) važi za ceo kalendarski mesec – broj smena za mesec od 30 i od 31 dan.
                    bool ispod;
                    tekst += "  " + TurnusStavke.OpisMeseca(osnovne, grupaDana.Item2, out ispod);
                    if (ispod) upozorenje = true;
                }
                linije.Add(tekst);
                List<int> bezOdmora = TurnusStavke.NocneBezOdmora(osnovne);
                if (bezOdmora.Count > 0)
                {
                    upozorenje = true;
                    linije.Add("Iza noćne (stavka " + string.Join(", ", bezOdmora.Select(x => x.ToString()).ToArray()) + ") nema „Odmor iz noćne“ (R) – upozorenje, čuvanje je dozvoljeno.");
                }
                List<string> preklapanja = TurnusStavke.Preklapanja(lista);
                if (preklapanja.Count > 0) { upozorenje = true; linije.AddRange(preklapanja.Select(x => "Preklapanje: " + x)); }
                // Čekirana ograničenja (sa trenutnim vrednostima iz šifarnika): ✓ ili šta je prekršeno i za koju kombinaciju varijanti.
                if (imaOgranicenja && lista.Count > 0)
                {
                    List<OgranicenjeTurnusa> og = OgranicenjaIzTabele().Where(o => cekirana.Contains(o.ID)).ToList();
                    if (og.Count == 0) linije.Add("Ograničenja: nijedno nije čekirano.");
                    else
                    {
                        List<string> prekrsaji = TurnusStavke.ProveriOgranicenja(lista, og);
                        string nazivi = string.Join(", ", og.Select(TurnusStavke.Oznaka).ToArray());
                        if (prekrsaji.Count == 0) linije.Add("Ograničenja (" + nazivi + ") ✓");
                        else
                        {
                            upozorenje = true;
                            linije.Add("Ograničenja (" + nazivi + ") – prekršeno:");
                            linije.AddRange(prekrsaji.Select(x => "   " + x));
                        }
                    }
                }
                ObrazacIzStavki ob = TurnusStavke.Obrazac(osnovne);
                if (lista.Count > 0)
                    linije.Add(jednom
                        ? "Obrazac dana za stari generator smena: nema (NULL) – " + ob.Razlog + "."
                        : "Obrazac dana za generator smena: " + (ob.Obrazac ?? "–") + (ob.Razlog == null ? "" : " (generator ga ne prati tačno: " + ob.Razlog + ")") + ".");
            }
            lblProvera.ForeColor = upozorenje ? Color.DarkOrange : Color.DarkGreen;
            lblProvera.Text = string.Join("\n", linije.ToArray());
            if (KodKuce.Vazi(osnovne))
                linije.Add("Kod kuće: jedan pun blok od " + KodKuce.Dana(KodKuce.Blok(osnovne)) + " dana po kalendarskom mesecu, počinje dan posle noćne; između dva bloka bar jedan ceo osnovni ciklus (" +
                           KodKuce.Dana(KodKuce.Ciklus(osnovne)) + " dana), posle povratka ciklus kreće od RB 1. " + KodKuce.Objasnjenje);
            OsveziDijagram(lista, osnovne);
        }

        // Dijagram: N izmišljenih osoba, osoba k počinje ciklus (k−1) dan posle danas; ništa se ne čuva.
        private void OsveziDijagram(List<PraviloDana> lista, List<PraviloDana> osnovne = null)
        {
            DateTime prvi = DateTime.Today, kraj = prvi.AddDays(DanaDijagrama);
            int n = cmbOsoba.SelectedIndex == 0 ? 3 : 4;
            // OP_066: turnus sa blokom kod kuće – isto pravilo kao generator (jedan blok po kalendarskom mesecu, posle noćne), Osoba 1…N.
            if (osnovne != null && KodKuce.Vazi(osnovne))
            {
                prikaz.Postavi(prvi, DanaDijagrama, DijagramKodKuce(osnovne, prvi, kraj, n));
                lblPeriod.Text = prvi.ToString("dd.MM.yyyy") + " – " + kraj.AddDays(-1).ToString("dd.MM.yyyy");
                return;
            }
            var redovi = new List<RedGantograma>();
            for (int k = 1; k <= n; k++)
            {
                List<IntervalTurnusa> l = TurnusStavke.Intervali(lista, prvi.AddDays(k - 1), prvi, kraj, chkDruga.Checked).ToList();
                redovi.Add(new RedGantograma
                {
                    Naziv = "Osoba " + k,
                    Desno = lista.Count == 0 ? "" : TurnusStavke.Sati(TurnusStavke.RadniSati(l, prvi, kraj)) + " h",
                    Intervali = l
                });
            }
            prikaz.Postavi(prvi, DanaDijagrama, redovi);
            lblPeriod.Text = prvi.ToString("dd.MM.yyyy") + " – " + kraj.AddDays(-1).ToString("dd.MM.yyyy");
        }

        // ---------- Čuvanje turnusa ----------

        private void Sacuvaj()
        {
            if (!imaPravila) { EkranOP.Poruka(this, TurnusiRepo.PorukaSema); return; }
            tabStavke.EndEdit();
            string naziv = polja.Tekst("Naziv");
            if (naziv.Length == 0) { EkranOP.Poruka(this, "Unesite naziv turnusa."); return; }
            if (ImaIzmenaPravila(dan) || ImaIzmenaPravila(mesec) || ImaIzmenaPravila(ogr))
            {
                EkranOP.Poruka(this, "Šifarnik pravila ili ograničenja ima nesačuvane izmene. Prvo ih sačuvajte (dugme Sačuvaj iznad liste), pa turnus.");
                return;
            }
            // 017: vrsta turnusa (Na poziv bez stavki, dežurstvo N + N stavki) – upis u istoj transakciji.
            var upisVrste = PripremiVrstu();
            if (upisVrste == null) return;
            bool naPoziv = IzabranaVrsta == VrstaTurnusa.NaPoziv;
            bool nepotpuno;
            List<int> ids = IdStavki(out nepotpuno);
            List<bool> jednom = JednomStavki();
            if (nepotpuno) { EkranOP.Poruka(this, "Svaka stavka mora imati izabrano pravilo (ili je uklonite)."); return; }
            Dictionary<int, PraviloDana> pravila = PravilaPoId();
            List<int> nepoznata = ids.Where(x => !pravila.ContainsKey(x)).Distinct().ToList();
            if (nepoznata.Count > 0) { EkranOP.Poruka(this, "Pravilo stavke ne postoji u šifarniku (ID " + string.Join(", ", nepoznata) + "). Osvežite formu."); return; }
            if (ids.Count == 0 && !naPoziv && !EkranOP.Potvrdi(this, "Turnus nema stavki. Sačuvati ga ovako?")) return;
            List<PraviloDana> lista = StavkeTurnusa(pravila);
            Tuple<int, int> grupaDana = IzabranaGrupa();
            List<string> greskePerioda = TurnusStavke.ProveriPeriod(lista, grupaDana == null ? (int?)null : grupaDana.Item1);
            if (greskePerioda.Count > 0) { EkranOP.Poruka(this, string.Join("\n", greskePerioda.ToArray())); return; }
            // OP_077: upozorenje (ne zabrana) – noćna bez „Odmor iz noćne“ iza nje.
            List<int> bezOdmora = TurnusStavke.NocneBezOdmora(lista);
            if (bezOdmora.Count > 0 && !EkranOP.Potvrdi(this, "Iza noćne (stavka " + string.Join(", ", bezOdmora.Select(x => x.ToString()).ToArray()) +
                                                               ") nema stavke „Odmor iz noćne“ (R). U evidenciji dan posle noćne (07–24) je odmor iz noćne.\n\nSačuvati turnus ipak?")) return;
            ObrazacIzStavki ob = TurnusStavke.Obrazac(lista);
            int? id = polja.ID, grupa = polja.IzabranID("MesecPraviloID");
            string opis = polja.TekstIliNull("Opis");
            bool aktivan = polja.Cek("Aktivan");
            int novi = 0;
            List<int> ogrTurnusa = imaOgranicenja ? cekirana.ToList() : null;
            if (EkranOP.Izvrsi(this, () => { novi = TurnusiRepo.SacuvajTurnus(id, naziv, opis, aktivan, grupa, ids, ob, ogrTurnusa, jednom, upisVrste); }))
            {
                izmenjeno = false;
                traziId = novi;
                var _ = Osvezi();
            }
        }

        // Turnus se ne briše (radnici i smene ga čuvaju), samo se deaktivira.
        private void Deaktiviraj()
        {
            DataRow r = EkranOP.Izabran(tabela);
            if (r == null || !polja.ID.HasValue) { EkranOP.Poruka(this, "Izaberite turnus u listi."); return; }
            if (!Convert.ToBoolean(r["Aktivan"])) { EkranOP.Poruka(this, "Turnus je već neaktivan."); return; }
            int id = polja.ID.Value;
            string naziv = Convert.ToString(r["Naziv"]);
            bool dodeljen = Convert.ToBoolean(r["Dodeljen"]);
            if (!EkranOP.Potvrdi(this, "Deaktivirati turnus „" + naziv + "“?" + (dodeljen ? "\n\nTurnus imaju radnici: ostaje im, a više se ne nudi za nove dodele (OP_004, provera 25)." : ""))) return;
            if (EkranOP.Izvrsi(this, () => TurnusiRepo.Deaktiviraj(id)))
            {
                izmenjeno = false;
                traziId = id;
                var _ = Osvezi();
            }
        }

        // ---------- Šifarnik pravila ----------

        private static bool ImaIzmenaPravila(DataTable t)
        {
            return t.Rows.Cast<DataRow>().Any(r => r.RowState == DataRowState.Added || r.RowState == DataRowState.Modified);
        }

        private static List<DataRow> IzmenjeniRedovi(DataGridView g, DataTable t)
        {
            g.EndEdit();
            foreach (DataRow r in t.Rows)
                if (r.HasVersion(DataRowVersion.Proposed)) r.EndEdit();
            return t.Rows.Cast<DataRow>().Where(r => r.RowState == DataRowState.Added || r.RowState == DataRowState.Modified).ToList();
        }

        private void NovoPraviloMeseca()
        {
            if (!imaPravila) { EkranOP.Poruka(this, TurnusiRepo.PorukaSema); return; }
            tabMesec.EndEdit();
            string predlog = TurnusStavke.PredlogNazivaMeseca(30, 15);
            DataRow r = mesec.NewRow();
            r["Naziv"] = predlog;
            r["AutoNaziv"] = predlog;
            r["BrojDana"] = 30;
            r["BrojSmena"] = 15;
            r["Aktivan"] = true;
            mesec.Rows.Add(r);
            FokusNaRed(tabMesec, r, "BrojDana");
        }

        private void NovoPraviloDana()
        {
            if (!imaPravila) { EkranOP.Poruka(this, TurnusiRepo.PorukaSema); return; }
            tabDan.EndEdit();
            string predlog = TurnusStavke.PredlogNazivaDana('D', 12m, 1);
            DataRow r = dan.NewRow();
            r["Naziv"] = predlog;
            r["AutoNaziv"] = predlog;
            r["Tip"] = "D";
            r["Pocetak"] = "07:00";
            r["TrajanjeH"] = 12m;
            r["BrojDana"] = 1;
            r["Smena"] = true;
            r["Aktivan"] = true;
            dan.Rows.Add(r);
            FokusNaRed(tabDan, r, "Tip");
        }

        private static void FokusNaRed(DataGridView g, DataRow r, string kolona)
        {
            foreach (DataGridViewRow gr in g.Rows)
                if ((gr.DataBoundItem as DataRowView)?.Row == r)
                {
                    g.CurrentCell = gr.Cells[kolona];
                    return;
                }
        }

        private void SacuvajPravilaMeseca()
        {
            List<DataRow> redovi = IzmenjeniRedovi(tabMesec, mesec);
            if (redovi.Count == 0) { EkranOP.Poruka(this, "Nema izmena u pravilima na nivou meseca."); return; }
            var greske = new List<string>();
            var lista = new List<TurnusiRepo.PraviloMeseca>();
            foreach (DataRow r in redovi)
            {
                var p = new TurnusiRepo.PraviloMeseca
                {
                    ID = r.IsNull("ID") ? (int?)null : Convert.ToInt32(r["ID"]),
                    Naziv = r.IsNull("Naziv") ? "" : Convert.ToString(r["Naziv"]).Trim(),
                    BrojDana = r.IsNull("BrojDana") ? 0 : Convert.ToInt32(r["BrojDana"]),
                    BrojSmena = r.IsNull("BrojSmena") ? -1 : Convert.ToInt32(r["BrojSmena"]),
                    Opis = r.IsNull("Opis") || Convert.ToString(r["Opis"]).Trim().Length == 0 ? null : Convert.ToString(r["Opis"]).Trim(),
                    Aktivan = r.IsNull("Aktivan") || Convert.ToBoolean(r["Aktivan"])
                };
                string ime = p.Naziv.Length == 0 ? "(bez naziva)" : p.Naziv;
                if (p.Naziv.Length == 0) greske.Add("Mesečno pravilo nema naziv.");
                if (p.BrojDana < 1 || p.BrojDana > 31) greske.Add(ime + ": broj dana mora biti od 1 do 31.");
                if (p.BrojSmena < 0 || p.BrojSmena > p.BrojDana) greske.Add(ime + ": najmanje smena mora biti od 0 do broja dana.");
                lista.Add(p);
            }
            foreach (var g in lista.Where(x => x.Naziv.Length > 0).GroupBy(x => x.Naziv, StringComparer.CurrentCultureIgnoreCase).Where(x => x.Count() > 1))
                greske.Add("Naziv „" + g.Key + "“ je unet više puta.");
            if (greske.Count > 0) { EkranOP.Poruka(this, string.Join("\n", greske.Distinct().ToArray())); return; }
            if (EkranOP.Izvrsi(this, () => TurnusiRepo.SacuvajPravilaMeseca(lista)))
            {
                var _ = OsveziPravila();
            }
        }

        private void SacuvajPravilaDana()
        {
            List<DataRow> redovi = IzmenjeniRedovi(tabDan, dan);
            if (redovi.Count == 0) { EkranOP.Poruka(this, "Nema izmena u pravilima na nivou dana."); return; }
            var greske = new List<string>();
            var lista = new List<PraviloDana>();
            Dictionary<int, PraviloDana> sva = PravilaPoId();     // trenutne vrednosti (i neupisane izmene tipa varijante)
            foreach (DataRow r in redovi)
            {
                PraviloDana p = PraviloIzReda(r);
                string poc = r.IsNull("Pocetak") ? "" : Convert.ToString(r["Pocetak"]).Trim();
                if (poc.Length > 0 && !p.Pocetak.HasValue && !p.Izbor) greske.Add(p.Naziv + ": početak unesite kao vreme, npr. 07:00.");
                // Slobodan i kod kuće zauzimaju cele dane: vreme se ne čuva.
                if (p.Tip == 'S' || p.Tip == 'K') { p.Pocetak = null; p.TrajanjeH = null; }
                // Odmor iz noćne (OP_077): ceo dan, jedan dan, nije smena.
                if (p.Tip == TurnusStavke.OdmorIzNocne) { p.Pocetak = null; p.TrajanjeH = null; p.BrojDana = 1; p.Smena = false; }
                // Smena po izboru: vreme iz varijanti, jedan dan, uvek smena; ostali tipovi nemaju varijante.
                if (p.Izbor)
                {
                    if (!imaOgranicenja) greske.Add(TurnusiRepo.PorukaSemaOgranicenja);
                    p.Pocetak = null; p.TrajanjeH = null; p.BrojDana = 1; p.Smena = true;
                    if (!p.Podrazumevana.HasValue) p.Podrazumevana = 'A';
                    PraviloDana v;
                    if (p.VarijantaAID.HasValue && sva.TryGetValue(p.VarijantaAID.Value, out v)) p.VarijantaA = v;
                    if (p.VarijantaBID.HasValue && sva.TryGetValue(p.VarijantaBID.Value, out v)) p.VarijantaB = v;
                }
                else { p.VarijantaAID = p.VarijantaBID = null; p.Podrazumevana = null; }
                greske.AddRange(TurnusStavke.ProveriPravilo(p));
                // Pravilo koje je varijanta neke smene po izboru mora ostati dnevna ili noćna.
                if (!p.Radna && p.ID > 0)
                    foreach (PraviloDana i in sva.Values.Where(x => x.Izbor && (x.VarijantaAID == p.ID || x.VarijantaBID == p.ID)))
                        greske.Add(p.Naziv + ": varijanta je smene po izboru „" + i.Naziv + "“, pa mora ostati dnevna ili noćna.");
                lista.Add(p);
            }
            foreach (var g in lista.Where(x => x.Naziv.Length > 0).GroupBy(x => x.Naziv, StringComparer.CurrentCultureIgnoreCase).Where(x => x.Count() > 1))
                greske.Add("Naziv „" + g.Key + "“ je unet više puta.");
            if (greske.Count > 0) { EkranOP.Poruka(this, string.Join("\n", greske.Distinct().ToArray())); return; }
            int turnusa = 0;
            string odmor = null;
            if (EkranOP.Izvrsi(this, () => { turnusa = TurnusiRepo.SacuvajPravilaDana(lista, out odmor); }))
            {
                // OP_077: uz novu noćnu napravljeno je pravilo „Odmor iz noćne“ (R) jer ga nije bilo.
                if (odmor != null)
                    EkranOP.Poruka(this, "Sačuvano je novo pravilo noćne smene, a pravila tipa „Odmor iz noćne“ nije bilo, pa je napravljeno: „" + odmor +
                                         "“ (tip R, ceo dan, nije smena).\n\nKada u turnus dodate noćnu, iza nje se sam doda odmor iz noćne (može da se ukloni).");
                if (turnusa > 0) EkranOP.Poruka(this, "Pravila su sačuvana. Obrazac dana (za generator smena) je ponovo izračunat za turnuse koji ih koriste: " + turnusa + ".");
                var _ = OsveziPravila();
            }
        }

        // Pravilo se ne briše, samo deaktivira; neupisan nov red se samo uklanja.
        // vrsta: 'M' pravilo meseca, 'D' pravilo dana, 'O' ograničenje.
        private void DeaktivirajPravilo(DataGridView g, DataTable t, char vrsta)
        {
            g.EndEdit();
            string sta = vrsta == 'O' ? "ograničenje" : "pravilo";
            DataRow r = (g.CurrentRow?.DataBoundItem as DataRowView)?.Row;
            if (r == null) { EkranOP.Poruka(this, "Izaberite " + sta + " u tabeli."); return; }
            if (r.RowState == DataRowState.Added) { t.Rows.Remove(r); Preracunaj(); return; }
            if (!Convert.ToBoolean(r["Aktivan"])) { EkranOP.Poruka(this, (vrsta == 'O' ? "Ograničenje" : "Pravilo") + " je već neaktivno."); return; }
            int id = Convert.ToInt32(r["ID"]);
            string naziv = Convert.ToString(r["Naziv", DataRowVersion.Original]);
            if (!EkranOP.Potvrdi(this, "Deaktivirati " + sta + " „" + naziv + "“?\n\nTurnusi koji ga koriste ga zadržavaju, a za nove turnuse" + (vrsta == 'O' ? "" : " i stavke") + " se više ne nudi.")) return;
            if (!EkranOP.Izvrsi(this, () =>
            {
                if (vrsta == 'M') TurnusiRepo.DeaktivirajPraviloMeseca(id);
                else if (vrsta == 'D') TurnusiRepo.DeaktivirajPraviloDana(id);
                else TurnusiRepo.DeaktivirajOgranicenje(id);
            })) return;
            // Samo ovaj red: ostale neupisane izmene u tabeli ostaju.
            punimPravila = true;
            try
            {
                r.RejectChanges();
                r["Aktivan"] = false;
                r.AcceptChanges();
            }
            finally { punimPravila = false; }
            if (vrsta == 'M') PostaviIzborGrupe();
            else if (vrsta == 'D') { PostaviIzborStavki(); PostaviIzborVarijanti(); }
            else PostaviListuOgranicenja();
            Preracunaj();
        }

        // Prvo aktivno sačuvano pravilo datog tipa (predlog varijante za novu smenu po izboru).
        private int? PrvoPravilo(char tip)
        {
            DataRow r = dan.Rows.Cast<DataRow>().Where(Ziv)
                .Where(x => !x.IsNull("ID") && TipReda(x) == tip && !x.IsNull("Aktivan") && Convert.ToBoolean(x["Aktivan"]))
                .OrderBy(x => Convert.ToString(x["Naziv"]), StringComparer.Create(CultureInfo.GetCultureInfo("sr-Latn-RS"), true)).FirstOrDefault();
            return r == null ? (int?)null : Convert.ToInt32(r["ID"]);
        }

        // ---------- Šifarnik ograničenja ----------

        private void PostaviOgranicenja(DataTable t)
        {
            punimPravila = true;
            try
            {
                if (!t.Columns.Contains("AutoNaziv")) t.Columns.Add("AutoNaziv", typeof(string));
                foreach (DataRow r in t.Rows) r["AutoNaziv"] = PredlogNazivaOgranicenja(r);
                t.AcceptChanges();
                ogr = t;
                tabOgr.DataSource = ogr;
            }
            finally { punimPravila = false; }
            PostaviListuOgranicenja();
            Preracunaj();
        }

        private static string PredlogNazivaOgranicenja(DataRow r)
        {
            return TurnusStavke.PredlogNazivaOgranicenja(r.IsNull("Tip") ? "" : Convert.ToString(r["Tip"]).Trim(),
                r.IsNull("BrojSmena") ? (int?)null : Convert.ToInt32(r["BrojSmena"]),
                r.IsNull("BrojDana") ? (int?)null : Convert.ToInt32(r["BrojDana"]),
                r.IsNull("Sati") ? (decimal?)null : Convert.ToDecimal(r["Sati"]));
        }

        private static OgranicenjeTurnusa OgranicenjeIzReda(DataRow r)
        {
            return new OgranicenjeTurnusa
            {
                ID = r.IsNull("ID") ? 0 : Convert.ToInt32(r["ID"]),
                Naziv = r.IsNull("Naziv") ? "" : Convert.ToString(r["Naziv"]).Trim(),
                Tip = r.IsNull("Tip") ? "" : Convert.ToString(r["Tip"]).Trim(),
                BrojSmena = r.IsNull("BrojSmena") ? (int?)null : Convert.ToInt32(r["BrojSmena"]),
                BrojDana = r.IsNull("BrojDana") ? (int?)null : Convert.ToInt32(r["BrojDana"]),
                Sati = r.IsNull("Sati") ? (decimal?)null : Convert.ToDecimal(r["Sati"]),
                Opis = r.IsNull("Opis") || Convert.ToString(r["Opis"]).Trim().Length == 0 ? null : Convert.ToString(r["Opis"]).Trim(),
                Aktivan = r.IsNull("Aktivan") || Convert.ToBoolean(r["Aktivan"])
            };
        }

        // Sačuvana ograničenja sa trenutnim vrednostima iz tabele (provera se osvežava odmah).
        private List<OgranicenjeTurnusa> OgranicenjaIzTabele()
        {
            return ogr.Rows.Cast<DataRow>().Where(Ziv).Where(r => !r.IsNull("ID")).Select(OgranicenjeIzReda).ToList();
        }

        // Lista „Ograničenja koja važe“: aktivna i neaktivna koja su čekirana za turnus (sa oznakom).
        private void PostaviListuOgranicenja()
        {
            punimOgr = true;
            try
            {
                lstOgr.Items.Clear();
                foreach (OgranicenjeTurnusa o in OgranicenjaIzTabele()
                             .Where(x => x.Aktivan || cekirana.Contains(x.ID))
                             .OrderBy(x => Array.IndexOf(TurnusStavke.TipoviOgranicenja, x.Tip)).ThenBy(x => x.Naziv, StringComparer.Create(CultureInfo.GetCultureInfo("sr-Latn-RS"), true)))
                {
                    int i = lstOgr.Items.Add(new StavkaOgranicenja { ID = o.ID, Naziv = o.Naziv + " (" + TurnusStavke.Oznaka(o) + ")" + (o.Aktivan ? "" : " (neaktivno)") });
                    lstOgr.SetItemChecked(i, cekirana.Contains(o.ID));
                }
            }
            finally { punimOgr = false; }
        }

        private void OgranicenjeCekirano(ItemCheckEventArgs e)
        {
            if (punimOgr) return;
            var s = lstOgr.Items[e.Index] as StavkaOgranicenja;
            if (s == null) return;
            if (e.NewValue == CheckState.Checked) cekirana.Add(s.ID); else cekirana.Remove(s.ID);
            Izmena();
        }

        private void NovoOgranicenje()
        {
            if (!imaOgranicenja) { EkranOP.Poruka(this, TurnusiRepo.PorukaSemaOgranicenja); return; }
            tabOgr.EndEdit();
            string predlog = TurnusStavke.PredlogNazivaOgranicenja("MS", 6, 7, null);
            DataRow r = ogr.NewRow();
            r["Naziv"] = predlog;
            r["AutoNaziv"] = predlog;
            r["Tip"] = "MS";
            r["BrojSmena"] = 6;
            r["BrojDana"] = 7;
            r["Aktivan"] = true;
            ogr.Rows.Add(r);
            FokusNaRed(tabOgr, r, "Tip");
        }

        private void SacuvajOgranicenja()
        {
            List<DataRow> redovi = IzmenjeniRedovi(tabOgr, ogr);
            if (redovi.Count == 0) { EkranOP.Poruka(this, "Nema izmena u ograničenjima."); return; }
            var greske = new List<string>();
            var lista = new List<OgranicenjeTurnusa>();
            foreach (DataRow r in redovi)
            {
                OgranicenjeTurnusa o = OgranicenjeIzReda(r);
                // Polja koja tip ne koristi se ne čuvaju (CHECK u bazi traži da budu prazna).
                if (o.Tip == "MS") o.Sati = null; else { o.BrojSmena = null; o.BrojDana = null; }
                greske.AddRange(TurnusStavke.ProveriPravilo(o));
                lista.Add(o);
            }
            foreach (var g in lista.Where(x => x.Naziv.Length > 0).GroupBy(x => x.Naziv, StringComparer.CurrentCultureIgnoreCase).Where(x => x.Count() > 1))
                greske.Add("Naziv „" + g.Key + "“ je unet više puta.");
            if (greske.Count > 0) { EkranOP.Poruka(this, string.Join("\n", greske.Distinct().ToArray())); return; }
            if (EkranOP.Izvrsi(this, () => TurnusiRepo.SacuvajOgranicenja(lista)))
            {
                var _ = OsveziOgranicenja();
            }
        }

        private async Task OsveziOgranicenja()
        {
            await EkranOP.Ucitaj(this, () => TurnusiRepo.Ogranicenja(), PostaviOgranicenja);
        }

        // Izmena ćelije ograničenja: polja koja tip ne koristi se prazne, podrazumevane vrednosti, predlog naziva i odmah provera.
        private void OgranicenjePromenjeno(int red, string kolona)
        {
            if (punimPravila || red < 0) return;
            DataRow r = (tabOgr.Rows[red].DataBoundItem as DataRowView)?.Row;
            if (r == null) return;
            if (kolona == "Tip")
            {
                string tip = r.IsNull("Tip") ? "" : Convert.ToString(r["Tip"]).Trim();
                punimPravila = true;
                try
                {
                    if (tip == "MS")
                    {
                        r["Sati"] = DBNull.Value;
                        if (r.IsNull("BrojSmena")) r["BrojSmena"] = 6;
                        if (r.IsNull("BrojDana")) r["BrojDana"] = 7;
                    }
                    else
                    {
                        r["BrojSmena"] = DBNull.Value;
                        r["BrojDana"] = DBNull.Value;
                        r["Sati"] = tip == "OP" ? 24m : 12m;
                    }
                }
                finally { punimPravila = false; }
            }
            if (kolona == "Tip" || kolona == "BrojSmena" || kolona == "BrojDana" || kolona == "Sati")
                PredloziNaziv(r, PredlogNazivaOgranicenja(r));
            if (kolona == "Naziv" || kolona == "Aktivan") PostaviListuOgranicenja();
            Preracunaj();
        }

        // Posle čuvanja pravila: ponovo se čitaju samo pravila; izabrani turnus i njegove neupisane izmene ostaju.
        private async Task OsveziPravila()
        {
            await EkranOP.Ucitaj(this, () => new { Mesec = TurnusiRepo.PravilaMeseca(), Dan = TurnusiRepo.PravilaDana() }, p =>
            {
                PostaviPravilaMeseca(p.Mesec);
                PostaviPravilaDana(p.Dan);
            });
        }

        // Izmena ćelije pravila: predlog naziva (dok ga korisnik ne promeni), podrazumevane vrednosti po tipu i odmah dijagram.
        private void PraviloMesecaPromenjeno(int red, string kolona)
        {
            if (punimPravila || red < 0) return;
            DataRow r = (tabMesec.Rows[red].DataBoundItem as DataRowView)?.Row;
            if (r == null) return;
            if (kolona == "BrojDana" || kolona == "BrojSmena")
                PredloziNaziv(r, r.IsNull("BrojDana") || r.IsNull("BrojSmena") ? null
                    : TurnusStavke.PredlogNazivaMeseca(Convert.ToInt32(r["BrojDana"]), Convert.ToInt32(r["BrojSmena"])));
            if (kolona == "Naziv") PostaviIzborGrupe();
            Preracunaj();
        }

        private void PraviloDanaPromenjeno(int red, string kolona)
        {
            if (punimPravila || red < 0) return;
            DataRow r = (tabDan.Rows[red].DataBoundItem as DataRowView)?.Row;
            if (r == null) return;
            if (kolona == "Tip")
            {
                char tip = TipReda(r);
                punimPravila = true;
                try
                {
                    if (tip == TurnusStavke.OdmorIzNocne)
                    {
                        r["Pocetak"] = DBNull.Value;
                        r["TrajanjeH"] = DBNull.Value;
                        r["BrojDana"] = 1;
                        r["Smena"] = false;
                    }
                    else if (tip == 'S' || tip == 'K')
                    {
                        r["Pocetak"] = DBNull.Value;
                        r["TrajanjeH"] = DBNull.Value;
                        r["Smena"] = false;
                    }
                    else if (tip == 'D' || tip == 'N')
                    {
                        if (r.IsNull("Pocetak") || Convert.ToString(r["Pocetak"]).Trim().Length == 0) r["Pocetak"] = tip == 'D' ? "07:00" : "19:00";
                        if (r.IsNull("TrajanjeH")) r["TrajanjeH"] = 12m;
                        r["Smena"] = true;
                    }
                    else if (tip == 'I')
                    {
                        // Dan ili noć: bez svog vremena, jedan dan, smena; predlog varijanti: prvo aktivno dnevno i prvo noćno pravilo.
                        r["Pocetak"] = DBNull.Value;
                        r["TrajanjeH"] = DBNull.Value;
                        r["BrojDana"] = 1;
                        r["Smena"] = true;
                        if (r.IsNull("Podrazumevana")) r["Podrazumevana"] = "A";
                        if (r.IsNull("VarijantaAID")) r["VarijantaAID"] = PrvoPravilo('D') ?? (object)DBNull.Value;
                        if (r.IsNull("VarijantaBID")) r["VarijantaBID"] = PrvoPravilo('N') ?? (object)DBNull.Value;
                    }
                    if (tip != 'I')
                    {
                        r["VarijantaAID"] = DBNull.Value;
                        r["VarijantaBID"] = DBNull.Value;
                        r["Podrazumevana"] = DBNull.Value;
                    }
                }
                finally { punimPravila = false; }
            }
            if (kolona == "Tip" || kolona == "TrajanjeH" || kolona == "BrojDana" || kolona == "VarijantaAID" || kolona == "VarijantaBID")
                PredloziNaziv(r, PredlogNazivaDana(r, PravilaPoId()));
            if (kolona == "Naziv" || kolona == "Tip") { PostaviIzborStavki(); PostaviIzborVarijanti(); }
            Preracunaj();
        }

        // Naziv prati predlog dok je prazan ili jednak poslednjem predlogu.
        private void PredloziNaziv(DataRow r, string predlog)
        {
            if (string.IsNullOrEmpty(predlog)) return;
            string naziv = r.IsNull("Naziv") ? "" : Convert.ToString(r["Naziv"]).Trim();
            string auto = r.IsNull("AutoNaziv") ? "" : Convert.ToString(r["AutoNaziv"]);
            punimPravila = true;
            try
            {
                if (naziv.Length == 0 || naziv == auto) r["Naziv"] = predlog;
                r["AutoNaziv"] = predlog;
            }
            finally { punimPravila = false; }
        }

        // ---------- Ostalo ----------

        private void UvozIzExcela()
        {
            using (var d = new DijalogUvozTurnusa())
                d.ShowDialog(this);
            var _ = Osvezi();
        }

        private async Task Generisi()
        {
            DateTime od = poljaGen.DatumVreme("Od").Date, doDan = poljaGen.DatumVreme("Do").Date;
            if (doDan < od) { EkranOP.Poruka(this, "Kraj perioda ne može biti pre početka."); return; }
            await EkranOP.Ucitaj(this, () => TurnusiRepo.GenerisiSmene(od, doDan, null),
                n => EkranOP.Poruka(this, "Upisano smena: " + n + ". Ručno unete smene nisu menjane."));
        }

        private bool ImaNesacuvano()
        {
            tabMesec.EndEdit();
            tabDan.EndEdit();
            tabOgr.EndEdit();
            tabStavke.EndEdit();
            return izmenjeno || ImaIzmenaPravila(mesec) || ImaIzmenaPravila(dan) || ImaIzmenaPravila(ogr);
        }
    }
}
