using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Planiranje.Podaci;

namespace Saobracaj.Planiranje.Forme
{
    // Prenos stavki Largo ponude u važeću porudžbinu platioca (docs/ZADATAK_PONUDA_U_NARUDZBINU.md): izbor platioca, ponude i stavki,
    // probni upis, pa (uz NARUDZBINA_IZ_PONUDE_UPIS = 1 i potvrdu) stvarni upis.
    public partial class frmOPPonudaUNarudzbinu : Saobracaj.Tema.BaseForm
    {
        public static string code = "frmOPPonudaUNarudzbinu";
        public bool Pravo { get; }

        private readonly UredjivacReda polja = new UredjivacReda("Ponude u porudžbinu");
        private readonly DataGridView tabPonude = EkranOP.NovaTabela();
        private readonly DataGridView tabStavke = EkranOP.NovaTabela("Zap", "Roditelj");

        private int? platilacID;
        private int? ponudaID;
        private NarudzbinaLargo narudzbina;
        // Zaštita od zakasnelog odgovora: rezultat čitanja važi samo ako se u međuvremenu nije izabrao drugi platilac ili ponuda.
        private int verzijaPlatioca, verzijaPonude;
        private bool vezivanje, menjaStavke, prenosUToku;

        public frmOPPonudaUNarudzbinu()
        {
            InitializeComponent();
            PrimeniNoviIzgled();
            Pravo = PraviloPristupa.Proveri(code);
        }

        // ---------- Čitanje ----------

        private async Task UcitajPlatioce()
        {
            await EkranOP.Ucitaj(this, PonudaUNarudzbinuRepo.Platioci, t =>
            {
                vezivanje = true;
                try { polja.IzvorIzbora("PlatilacID", t, "Naziv", "ID", true); }
                finally { vezivanje = false; }
            });
        }

        private async Task IzabranPlatilac()
        {
            if (vezivanje) return;
            int? id = polja.IzabranID("PlatilacID");
            if (id == platilacID) return;
            platilacID = id;
            await Osvezi(null);
        }

        // Važeća porudžbina i ponude izabranog platioca; zadrzi: ponuda koja ostaje izabrana (posle upisa ili „Osveži“).
        private async Task Osvezi(int? zadrzi)
        {
            int verzija = ++verzijaPlatioca;
            verzijaPonude++;
            narudzbina = null;
            ponudaID = null;
            PostaviPonude(null);
            tabStavke.DataSource = null;
            polja.Polje("Narudzbina").Text = "";
            if (!platilacID.HasValue) return;
            int platilac = platilacID.Value;
            await EkranOP.Ucitaj(this, () => new { Nar = PonudaUNarudzbinuRepo.VazecaNarudzbina(platilac), Pon = ZaFiltere(PonudaUNarudzbinuRepo.Ponude(platilac)) }, r =>
            {
                if (verzija != verzijaPlatioca) return;
                narudzbina = r.Nar;
                polja.Polje("Narudzbina").Text = r.Nar == null ? "platilac nema važeću porudžbinu (obeležite je u Prodaja / Važeće porudžbine)" : r.Nar.Opis;
                PostaviPonude(r.Pon);
                if (!zadrzi.HasValue) return;
                foreach (DataGridViewRow red in tabPonude.Rows)
                {
                    var v = red.DataBoundItem as DataRowView;
                    if (v == null || Convert.ToInt32(v["Ponuda"]) != zadrzi.Value) continue;
                    tabPonude.CurrentCell = red.Cells.Cast<DataGridViewCell>().First(c => c.Visible);
                    break;
                }
            });
        }

        // Kolone filtera (__filter_…) se dodaju još pri čitanju (kao DispMain): kad ih filter tabele doda tek pri vezivanju, mreža se
        // preslaže usred vezivanja, pa filter kolone ostanu vidljive, a izmena u redu stigne do zastarelog reda.
        private static DataTable ZaFiltere(DataTable t)
        {
            Saobracaj.Agenti_jobs.GridColumnFilters.Prepare(t);
            return t;
        }

        // Posle vezivanja nijedna ponuda nije izabrana: korisnik bira ponudu, pa se prikazuju njene stavke.
        private void PostaviPonude(DataTable t)
        {
            vezivanje = true;
            try
            {
                tabPonude.DataSource = t;
                tabPonude.ClearSelection();
            }
            finally { vezivanje = false; }
        }

        private async Task IzabranaPonuda()
        {
            if (vezivanje || tabPonude.SelectedRows.Count != 1) return;
            var v = tabPonude.SelectedRows[0].DataBoundItem as DataRowView;
            if (v == null) return;
            int id = Convert.ToInt32(v["Ponuda"]);
            if (id == ponudaID) return;
            ponudaID = id;
            int verzija = ++verzijaPonude;
            tabStavke.DataSource = null;
            await EkranOP.Ucitaj(this, () => ZaFiltere(PonudaUNarudzbinuRepo.Stavke(id)), t =>
            {
                if (verzija == verzijaPonude) tabStavke.DataSource = t;
            });
        }

        // ---------- Stavke ----------

        private DataRow RedStavke(int indeks)
        {
            var v = indeks >= 0 && indeks < tabStavke.Rows.Count ? tabStavke.Rows[indeks].DataBoundItem as DataRowView : null;
            return v?.Row;
        }

        private static decimal Preneto(DataRow r)
        {
            return r.IsNull("Već preneto") ? 0m : Convert.ToDecimal(r["Već preneto"]);
        }

        private static decimal Broj(DataRow r, string kolona)
        {
            return r.IsNull(kolona) ? 0m : Convert.ToDecimal(r[kolona]);
        }

        // Ključ glavne stavke reda (za glavnu je to njen ključ).
        private static int GlavnaReda(DataRow r, ICollection<int> kljucevi)
        {
            return PonudaUNarudzbinuRepo.Glavna(Convert.ToInt32(r["Zap"]), r.IsNull("Roditelj") ? 0 : Convert.ToInt32(r["Roditelj"]), kljucevi);
        }

        // Čekiranje glavne stavke čekira i njene podstavke; nova količina glavne srazmerno menja količine podstavki (tako ih i upis računa).
        private void StavkaPromenjena(DataGridViewCellEventArgs e)
        {
            if (menjaStavke || e.RowIndex < 0 || e.ColumnIndex < 0) return;
            string kolona = tabStavke.Columns[e.ColumnIndex].Name;
            DataRow red = RedStavke(e.RowIndex);
            if (red == null || (kolona != "Izaberi" && kolona != "Kol. za prenos")) return;
            List<DataRow> sve = red.Table.Rows.Cast<DataRow>().ToList();
            var kljucevi = new HashSet<int>(sve.Select(r => Convert.ToInt32(r["Zap"])));
            int zap = Convert.ToInt32(red["Zap"]);
            if (GlavnaReda(red, kljucevi) != zap) return;
            List<DataRow> podstavke = sve.Where(r => r != red && GlavnaReda(r, kljucevi) == zap).ToList();
            if (podstavke.Count == 0) return;
            menjaStavke = true;
            try
            {
                if (kolona == "Izaberi")
                {
                    bool izabrana = !red.IsNull("Izaberi") && Convert.ToBoolean(red["Izaberi"]);
                    foreach (DataRow p in podstavke) p["Izaberi"] = izabrana;
                }
                else
                {
                    decimal kolPonude = Broj(red, "Kol. ponuda");
                    decimal faktor = kolPonude == 0m ? 1m : Broj(red, "Kol. za prenos") / kolPonude;
                    foreach (DataRow p in podstavke) p["Kol. za prenos"] = Math.Round(Broj(p, "Kol. ponuda") * faktor, 4, MidpointRounding.AwayFromZero);
                }
            }
            finally { menjaStavke = false; }
            tabStavke.Invalidate();
        }

        // ---------- Prenos ----------

        private void Prenesi()
        {
            if (prenosUToku) return;
            tabStavke.EndEdit();
            if (!platilacID.HasValue) { EkranOP.Poruka(this, "Izaberite platioca."); return; }
            if (!ponudaID.HasValue || !(tabStavke.DataSource is DataTable stavke)) { EkranOP.Poruka(this, "Izaberite ponudu."); return; }
            if (narudzbina == null) { EkranOP.Poruka(this, "Platilac nema važeću porudžbinu: obeležite je u Prodaja / Važeće porudžbine, pa osvežite."); return; }

            List<DataRow> izabrane = stavke.Rows.Cast<DataRow>().Where(r => !r.IsNull("Izaberi") && Convert.ToBoolean(r["Izaberi"])).ToList();
            if (izabrane.Count == 0) { EkranOP.Poruka(this, "Čekirajte bar jednu stavku ponude."); return; }
            // Podstavka čija je glavna stavka čekirana ide sa njom (količinu računa upis, a podstavku sa količinom 0 preskače),
            // pa se ne proverava i ne šalje posebno.
            var kljucevi = new HashSet<int>(stavke.Rows.Cast<DataRow>().Select(r => Convert.ToInt32(r["Zap"])));
            var cekirane = new HashSet<int>(izabrane.Select(r => Convert.ToInt32(r["Zap"])));
            izabrane = izabrane.Where(r => { int g = GlavnaReda(r, kljucevi); return g == Convert.ToInt32(r["Zap"]) || !cekirane.Contains(g); }).ToList();
            DataRow bezKolicine = izabrane.FirstOrDefault(r => Broj(r, "Kol. za prenos") <= 0m);
            if (bezKolicine != null) { EkranOP.Poruka(this, "Količina za prenos stavke RB " + bezKolicine["RB"] + " mora biti veća od nule."); return; }

            List<DataRow> vecPreneto = izabrane.Where(r => Preneto(r) > 0).ToList();
            if (vecPreneto.Count > 0 && !EkranOP.Potvrdi(this, "Ove stavke su već prenete u porudžbinu:\n\n"
                + string.Join("\n", vecPreneto.Select(r => "RB " + r["RB"] + ", " + Convert.ToString(r["Naziv"]) + ": " + Preneto(r).ToString("#,##0.####")
                    + " (porudžbina " + Convert.ToString(r["Zadnja porudžbina"]) + ")"))
                + "\n\nPreneti ih ponovo?")) return;

            var izabranaPonuda = tabPonude.Rows.Cast<DataGridViewRow>().Select(r => r.DataBoundItem as DataRowView)
                .FirstOrDefault(v => v != null && Convert.ToInt32(v["Ponuda"]) == ponudaID.Value);
            string valuta = izabranaPonuda == null || izabranaPonuda["Valuta"] == DBNull.Value ? "" : Convert.ToString(izabranaPonuda["Valuta"]).Trim();
            decimal kurs = 1m;
            if (!valuta.Equals(PonudaUNarudzbinuRepo.Evro, StringComparison.OrdinalIgnoreCase))
            {
                decimal? unet = UnesiKurs(valuta);
                if (!unet.HasValue) return;
                kurs = unet.Value;
            }

            NarudzbinaLargo nar = narudzbina;
            int platilac = platilacID.Value, ponuda = ponudaID.Value;
            var kolicine = new Dictionary<int, decimal>();
            foreach (DataRow r in izabrane) kolicine[Convert.ToInt32(r["Zap"])] = Broj(r, "Kol. za prenos");
            if (!EkranOP.Potvrdi(this, "Preneti čekirane stavke ponude " + ponuda + " (glavna stavka sa svojim podstavkama) u porudžbinu " + nar.Opis + "?"
                + (kurs != 1m ? "\nKurs: 1 EUR = " + kurs.ToString("0.####") + " " + valuta + "." : "")
                + "\n\nPorudžbina ne sme biti otvorena za izmenu u Largu. Prvo se radi probni upis.")) return;

            prenosUToku = true;
            var _ = Probni(platilac, nar, ponuda, kolicine, kurs);
        }

        private async Task Probni(int platilac, NarudzbinaLargo nar, int ponuda, Dictionary<int, decimal> kolicine, decimal kurs)
        {
            try
            {
                bool potvrdjeno = false;
                await EkranOP.Ucitaj(this, () => new
                {
                    Rez = PonudaUNarudzbinuRepo.Prenesi(platilac, nar.Broj, ponuda, kolicine, kurs, true),
                    Omoguceno = PonudaUNarudzbinuRepo.UpisOmogucen()
                }, r =>
                {
                    if (!r.Omoguceno)
                        EkranOP.Poruka(this, r.Rez.Tekst + "\n\nStvarni upis je isključen (parametar " + PonudaUNarudzbinuRepo.KljucUpis + " = 0, OP_056): ništa nije upisano.");
                    else
                        potvrdjeno = EkranOP.Potvrdi(this, r.Rez.Tekst + "\n\nUpisati stvarno u porudžbinu " + nar.Broj + "?");
                });
                if (!potvrdjeno) return;
                bool upisano = false;
                await EkranOP.Ucitaj(this, () => PonudaUNarudzbinuRepo.Prenesi(platilac, nar.Broj, ponuda, kolicine, kurs, false), rez =>
                {
                    upisano = true;
                    EkranOP.Poruka(this, rez.Tekst);
                });
                if (upisano && platilacID == platilac) await Osvezi(ponuda);
            }
            finally { prenosUToku = false; }
        }

        // Kurs se uvek unosi ručno (odluka 07.12.2026): koliko jedinica valute ponude vredi 1 EUR.
        private decimal? UnesiKurs(string valuta)
        {
            string oznaka = valuta.Length > 0 ? valuta : "valute ponude";
            string uneto = "";
            while (true)
            {
                using (var d = new MaliDijalog("Kurs"))
                {
                    d.Natpis("Ponuda je u " + (valuta.Length > 0 ? valuta : "valuti koja nije upisana") + ", a stavke porudžbine se upisuju u EUR.");
                    TextBox t = d.Tekst("Koliko " + oznaka + " vredi 1 EUR na dan " + narudzbina.Datum.ToString("dd.MM.yyyy") + " (datum porudžbine)");
                    t.Text = uneto;
                    if (!d.Prikazi(this)) return null;
                    uneto = t.Text.Trim();
                }
                decimal? k = Kurs(uneto);
                if (k.HasValue) return k;
                EkranOP.Poruka(this, "Kurs mora biti broj veći od nule (npr. 117,2).");
            }
        }

        // „117,2“ i „117.2“ su isto (tačka je ovde decimalni zarez, ne razdvajač hiljada); „1.234,5“ ima i jedno i drugo.
        internal static decimal? Kurs(string tekst)
        {
            string s = (tekst ?? "").Replace(" ", "");
            if (s.Contains(",") && s.Contains(".")) s = s.Replace(".", "");
            s = s.Replace(',', '.');
            decimal k;
            return decimal.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out k) && k > 0 ? k : (decimal?)null;
        }
    }
}
