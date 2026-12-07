using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Planiranje.Podaci;

namespace Saobracaj.Planiranje.Forme
{
    // Ponude i porudžbine Larga (docs/LARGO_DOKUMENTI.md, 07.12.2026): lista, zaglavlje i stavke kao na ekranima ponudba.bdf i
    // narocilo.bdf, samo sa poljima koja se stvarno koriste. Nov dokument, kopija ponude, porudžbina iz ponude, izmena i brisanje stavki;
    // čuvanje ide prvo probno, a stvarno uz LARGO_DOKUMENTI_UPIS = 1 i potvrdu.
    public partial class frmOPLargoDokumenti : Saobracaj.Tema.BaseForm
    {
        public static string code = "frmOPLargoDokumenti";
        public bool Pravo { get; }

        private const int VaziDana = 30;

        private readonly UredjivacReda filter = new UredjivacReda("Ponude i porudžbine (Largo)");
        private readonly Dictionary<string, UredjivacReda> zaglavlja = new Dictionary<string, UredjivacReda>();
        private readonly DataGridView tabLista = EkranOP.NovaTabela("Šifra platioca");
        private readonly DataGridView tabStavke = EkranOP.NovaTabela("Zap", "Roditelj", "RefVrsta", "RefBroj", "RefZap");
        private readonly Label natpisDokumenta = new Label();

        private VrstaDokumenta vrsta = VrstaDokumenta.Ponuda;
        private LargoSifarnici sif;
        private DokumentLargo dok;
        private bool izmenjeno, vezivanje, cuvanje;
        private int verzijaListe, verzijaDokumenta;

        public frmOPLargoDokumenti()
        {
            InitializeComponent();
            PrimeniNoviIzgled();
            Pravo = PraviloPristupa.Proveri(code);
        }

        private UredjivacReda Zag { get { return zaglavlja[vrsta.Sifra]; } }

        // ---------- Čitanje ----------

        private async Task UcitajSifarnike()
        {
            await EkranOP.Ucitaj(this, LargoDokumentiRepo.Sifarnici, s =>
            {
                sif = s;
                vezivanje = true;
                try
                {
                    foreach (UredjivacReda z in zaglavlja.Values)
                    {
                        z.IzvorIzbora("PlatilacID", s.Partneri, "Naziv", "ID", true);
                        z.IzvorIzbora("PrimalacID", s.Partneri, "Naziv", "ID", true);
                        z.IzvorIzbora("ReferentID", s.Referenti, "Naziv", "ID", true);
                        z.IzvorIzbora("UsloviID", s.Uslovi, "Naziv", "ID", true);
                        z.IzvorIzbora("NacinDobaveID", s.NaciniDobave, "Naziv", "ID", true);
                        z.IzvorIzbora("NacinPlacanjaID", s.NaciniPlacanja, "Naziv", "ID", true);
                        Vrednosti(z, "MestoTroska", s.MestaTroska);
                        Vrednosti(z, "Valuta", s.Valute);
                        Vrednosti(z, "Jezik", s.Jezici);
                        Vrednosti(z, "Modul", s.Moduli);
                    }
                    zaglavlja["NAR"].IzvorIzbora("ObjekatID", s.Objekti, "Naziv", "ID", true);
                }
                finally { vezivanje = false; }
            });
            await OsveziListu(null);
        }

        private static void Vrednosti(UredjivacReda z, string kolona, string[] vrednosti)
        {
            var c = (ComboBox)z.Polje(kolona);
            c.Items.Clear();
            c.Items.AddRange(vrednosti.Cast<object>().ToArray());
        }

        private async Task OsveziListu(int? izaberi)
        {
            int verzija = ++verzijaListe;
            VrstaDokumenta v = vrsta;
            DateTime od = filter.DatumVreme("Od").Date;
            await EkranOP.Ucitaj(this, () => ZaFiltere(LargoDokumentiRepo.Lista(v, od)), t =>
            {
                if (verzija != verzijaListe) return;
                vezivanje = true;
                try
                {
                    tabLista.DataSource = t;
                    tabLista.ClearSelection();
                    if (izaberi.HasValue)
                        foreach (DataGridViewRow red in tabLista.Rows)
                        {
                            var r = red.DataBoundItem as DataRowView;
                            if (r == null || Convert.ToInt32(r["Broj"]) != izaberi.Value) continue;
                            tabLista.CurrentCell = red.Cells.Cast<DataGridViewCell>().First(c => c.Visible);
                            red.Selected = true;
                            break;
                        }
                }
                finally { vezivanje = false; }
            });
        }

        // Kolone filtera (__filter_…) se dodaju odmah posle čitanja, dok nijedan red nije izmenjen (Prepare radi AcceptChanges).
        private static DataTable ZaFiltere(DataTable t)
        {
            Saobracaj.Agenti_jobs.GridColumnFilters.Prepare(t);
            return t;
        }

        private bool MozeDaNapusti()
        {
            tabStavke.EndEdit();
            return !izmenjeno || EkranOP.Potvrdi(this, "Izmene u dokumentu " + OpisDokumenta() + " nisu sačuvane. Odbaciti ih?");
        }

        private async Task IzabranDokument()
        {
            if (vezivanje || cuvanje) return;
            DataRow r = EkranOP.Izabran(tabLista);
            if (r == null) return;
            int broj = Convert.ToInt32(r["Broj"]);
            if (dok != null && dok.Broj == broj && dok.Vrsta == vrsta) return;
            if (!MozeDaNapusti()) return;
            await Otvori(vrsta, broj);
        }

        private async Task Otvori(VrstaDokumenta v, int broj)
        {
            int verzija = ++verzijaDokumenta;
            await EkranOP.Ucitaj(this, () =>
            {
                DokumentLargo d = LargoDokumentiRepo.Ucitaj(v, broj);
                ZaFiltere(d.Stavke);
                return d;
            }, d =>
            {
                if (verzija == verzijaDokumenta && v == vrsta) Prikazi(d);
            });
        }

        private void Prikazi(DokumentLargo d)
        {
            dok = d;
            vezivanje = true;
            try
            {
                Zag.Popuni(d.Zaglavlje);
                if (!d.Broj.HasValue) Zag.Polje("Broj").Text = "nova";
                tabStavke.DataSource = d.Stavke;
            }
            finally { vezivanje = false; }
            izmenjeno = d.Stavke.GetChanges() != null || !d.Broj.HasValue;
            OsveziIznos();
            OsveziNatpis();
        }

        private void Ocisti()
        {
            dok = null;
            vezivanje = true;
            try
            {
                Zag.Popuni(null);
                tabStavke.DataSource = null;
            }
            finally { vezivanje = false; }
            izmenjeno = false;
            OsveziNatpis();
        }

        private string OpisDokumenta()
        {
            return dok == null ? "" : dok.Vrsta.Naziv.ToLowerInvariant() + " " + (dok.Broj.HasValue ? dok.Broj.ToString() : "(nova)");
        }

        private void OsveziNatpis()
        {
            natpisDokumenta.Text = dok == null ? "Izaberite dokument u listi ili kliknite „Nova“."
                : dok.Vrsta.Naziv + " " + (dok.Broj.HasValue ? dok.Broj.ToString() : "(nova, još nije u Largu)") + (izmenjeno ? "  ·  IZMENJENO, nije sačuvano" : "");
        }

        private void Izmena()
        {
            if (vezivanje || dok == null) return;
            if (!izmenjeno) { izmenjeno = true; OsveziNatpis(); }
        }

        private void OsveziIznos()
        {
            var t = tabStavke.DataSource as DataTable;
            decimal zbir = t == null ? 0m : t.Rows.Cast<DataRow>().Where(r => r.RowState != DataRowState.Deleted && !r.IsNull("Ukupno")).Sum(r => Convert.ToDecimal(r["Ukupno"]));
            Zag.Polje("Iznos").Text = zbir.ToString("N2");
        }

        // ---------- Vrsta ----------

        private async Task PromeniVrstu(VrstaDokumenta v, DokumentLargo zadrzi)
        {
            if (v == vrsta) return;
            vrsta = v;
            foreach (KeyValuePair<string, UredjivacReda> p in zaglavlja) p.Value.Kartica.Visible = p.Key == v.Sifra;
            RasporediZaglavlje?.Invoke();
            if (zadrzi != null) Prikazi(zadrzi); else Ocisti();
            await OsveziListu(null);
        }

        private async Task IzabranaVrsta()
        {
            if (vezivanje) return;
            VrstaDokumenta v = filter.Tekst("Vrsta") == "Porudžbine" ? VrstaDokumenta.Narudzbina : VrstaDokumenta.Ponuda;
            if (v == vrsta) return;
            if (!MozeDaNapusti())
            {
                vezivanje = true;
                try { ((ComboBox)filter.Polje("Vrsta")).SelectedItem = vrsta.Mnozina; }
                finally { vezivanje = false; }
                return;
            }
            await PromeniVrstu(v, null);
        }

        private void PostaviVrstuUFilteru(VrstaDokumenta v)
        {
            vezivanje = true;
            try { ((ComboBox)filter.Polje("Vrsta")).SelectedItem = v.Mnozina; }
            finally { vezivanje = false; }
        }

        // ---------- Nov dokument ----------

        private async Task Nova()
        {
            if (sif == null || !MozeDaNapusti()) return;
            VrstaDokumenta v = vrsta;
            await EkranOP.Ucitaj(this, () => ZaFiltere(LargoDokumentiRepo.PraznaTabelaStavki(v)), t =>
            {
                Prikazi(new DokumentLargo { Vrsta = v, Stavke = t });
                PodrazumevanaPolja();
                tabLista.ClearSelection();
            });
        }

        private void PodrazumevanaPolja()
        {
            vezivanje = true;
            try
            {
                Zag.Polje("Broj").Text = "nova";
                ((ComboBox)Zag.Polje("Status")).SelectedItem = "OD";
                ((DateTimePicker)Zag.Polje("Datum")).Value = DateTime.Today;
                if (vrsta.JePonuda)
                {
                    ((DateTimePicker)Zag.Polje("DatumUpita")).Value = DateTime.Today;
                    ((DateTimePicker)Zag.Polje("VaziDo")).Value = DateTime.Today.AddDays(VaziDana);
                }
                else Zag.Polje("BrojKupca").Text = "";
                foreach (var p in new[] { new { K = "Valuta", V = "EUR" }, new { K = "Jezik", V = "SR" }, new { K = "MestoTroska", V = "VUCA" } })
                {
                    var c = (ComboBox)Zag.Polje(p.K);
                    if (c.SelectedIndex < 0 && c.Items.Contains(p.V)) c.SelectedItem = p.V;
                }
                Zag.Polje("Napomena3").Text = "";
            }
            finally { vezivanje = false; }
        }

        // Nov dokument: izbor platioca popunjava ostala polja iz njegovog poslednjeg dokumenta iste vrste (uslovi, referent, jezik…).
        private async Task IzabranPlatilac()
        {
            if (vezivanje || dok == null || dok.Broj.HasValue) return;
            int? platilac = Zag.IzabranID("PlatilacID");
            if (!platilac.HasValue) return;
            VrstaDokumenta v = vrsta;
            DokumentLargo d = dok;
            await EkranOP.Ucitaj(this, () => LargoDokumentiRepo.PodrazumevanoZaglavlje(v, platilac.Value), r =>
            {
                if (dok != d || r == null) return;
                DataTable stavke = d.Stavke;
                DateTime datum = Zag.DatumVreme("Datum");
                vezivanje = true;
                try
                {
                    Zag.Popuni(r);
                    tabStavke.DataSource = stavke;
                }
                finally { vezivanje = false; }
                PodrazumevanaPolja();
                vezivanje = true;
                try { ((DateTimePicker)Zag.Polje("Datum")).Value = datum; }
                finally { vezivanje = false; }
                OsveziIznos();
            });
            if (!Zag.IzabranID("PrimalacID").HasValue) Zag.IzaberiID("PrimalacID", platilac);
        }

        // Kopija izabranog dokumenta kao nov dokument iste vrste (sve stavke, bez veze na izvorni dokument).
        private async Task Kopiraj()
        {
            if (dok == null) { EkranOP.Poruka(this, "Izaberite dokument koji se kopira."); return; }
            if (!MozeDaNapusti()) return;
            DokumentLargo izvor = dok;
            VrstaDokumenta v = vrsta;
            await EkranOP.Ucitaj(this, () => ZaFiltere(LargoDokumentiRepo.PraznaTabelaStavki(v)), t =>
            {
                foreach (DataRow r in izvor.Stavke.Rows.Cast<DataRow>().Where(x => x.RowState != DataRowState.Deleted))
                {
                    DataRow n = NovaStavka(t, r);
                    t.Rows.Add(n);
                }
                DataRow zag = izvor.Zaglavlje;
                Prikazi(new DokumentLargo { Vrsta = v, Zaglavlje = zag, Stavke = t });
                PodrazumevanaPolja();
                tabLista.ClearSelection();
            });
        }

        private static DataRow NovaStavka(DataTable t, DataRow izvor)
        {
            DataRow n = t.NewRow();
            foreach (string k in new[] { "Oznaka", "Artikal", "Naziv", "JM", "Kol", "JM2", "Kol2", "Cena", "Rabat %", "Iznos", "PDV", "Ukupno", "Napomena", "Neto kg" })
                if (izvor.Table.Columns.Contains(k) && t.Columns.Contains(k)) n[k] = izvor[k];
            n["Status"] = "OD";
            n["RB"] = t.Rows.Count + 1;
            n["RefVrsta"] = "";
            return n;
        }

        // Nova porudžbina iz izabrane ponude: zaglavlje i otvorene stavke ponude, sa vezom PON na svaku stavku (kao uvoz ponude u Largu).
        // Stavka koja je već delom preneta nudi se sa preostalom količinom.
        private async Task PorudzbinaIzPonude()
        {
            if (!vrsta.JePonuda || dok == null || !dok.Broj.HasValue) { EkranOP.Poruka(this, "Izaberite sačuvanu ponudu."); return; }
            if (izmenjeno) { EkranOP.Poruka(this, "Prvo sačuvajte ili odbacite izmene ponude."); return; }
            DokumentLargo ponuda = dok;
            IDictionary<string, object> polja = PoljaZaglavlja(VrstaDokumenta.Ponuda);
            await EkranOP.Ucitaj(this, () => ZaFiltere(LargoDokumentiRepo.PraznaTabelaStavki(VrstaDokumenta.Narudzbina)), t =>
            {
                var preskoceno = new List<string>();
                foreach (DataRow r in ponuda.Stavke.Rows.Cast<DataRow>())
                {
                    if (Convert.ToString(r["Status"]) == "ZA") { preskoceno.Add("RB " + r["RB"] + " (zatvorena)"); continue; }
                    decimal kol = Dec(r, "Kol"), preneto = Dec(r, "U porudžbini"), ostatak = kol - preneto;
                    if (ostatak <= 0m) { preskoceno.Add("RB " + r["RB"] + " (već preneta)"); continue; }
                    DataRow n = NovaStavka(t, r);
                    if (preneto > 0m)
                    {
                        decimal faktor = kol == 0m ? 1m : ostatak / kol;
                        n["Kol"] = ostatak;
                        n["Kol2"] = Math.Round(Dec(r, "Kol2") * faktor, 4, MidpointRounding.AwayFromZero);
                        n["Iznos"] = Math.Round(Dec(r, "Iznos") * faktor, 2, MidpointRounding.AwayFromZero);
                        n["PDV"] = Math.Round(Dec(r, "PDV") * faktor, 2, MidpointRounding.AwayFromZero);
                        n["Ukupno"] = Dec(n, "Iznos") + Dec(n, "PDV");
                    }
                    n["RefVrsta"] = "PON";
                    n["RefBroj"] = ponuda.Broj.Value;
                    n["RefZap"] = r["Zap"];
                    t.Rows.Add(n);
                }
                if (t.Rows.Count == 0) { EkranOP.Poruka(this, "Ponuda nema otvorenih stavki za porudžbinu: " + string.Join(", ", preskoceno) + "."); return; }
                var nar = new DokumentLargo { Vrsta = VrstaDokumenta.Narudzbina, Stavke = t };
                PostaviVrstuUFilteru(VrstaDokumenta.Narudzbina);
                var _ = PromeniVrstu(VrstaDokumenta.Narudzbina, nar);
                vezivanje = true;
                try
                {
                    UredjivacReda z = zaglavlja["NAR"];
                    foreach (KeyValuePair<string, object> p in polja)
                    {
                        Control c;
                        try { c = z.Polje(p.Key); } catch (KeyNotFoundException) { continue; }
                        if (c is ComboBox cb && cb.DataSource != null) cb.SelectedValue = p.Value ?? DBNull.Value;
                        else if (c is ComboBox cv) cv.SelectedItem = p.Value;
                        else if (c is DateTimePicker d && p.Value is DateTime dt) d.Value = dt;
                        else if (c is NumericUpDown nu && p.Value != null) nu.Value = Convert.ToDecimal(p.Value);
                        else if (c is TextBox tb) tb.Text = Convert.ToString(p.Value);
                    }
                }
                finally { vezivanje = false; }
                PodrazumevanaPolja();
                OsveziIznos();
                if (preskoceno.Count > 0) EkranOP.Poruka(this, "Nisu prenete stavke: " + string.Join(", ", preskoceno) + ".");
            });
        }

        // ---------- Stavke ----------

        private static decimal Dec(DataRow r, string k)
        {
            return r.Table.Columns.Contains(k) && !r.IsNull(k) ? Convert.ToDecimal(r[k]) : 0m;
        }

        private void StavkaPromenjena(DataGridViewCellEventArgs e)
        {
            if (vezivanje || e.RowIndex < 0 || e.ColumnIndex < 0) return;
            var v = tabStavke.Rows[e.RowIndex].DataBoundItem as DataRowView;
            if (v == null) return;
            string k = tabStavke.Columns[e.ColumnIndex].Name;
            if (k == "Kol" || k == "Cena" || k == "Rabat %")
            {
                vezivanje = true;
                try { LargoDokumentiRepo.Izracunaj(v.Row); }
                finally { vezivanje = false; }
                OsveziIznos();
            }
            Izmena();
        }

        private async Task DodajStavku()
        {
            if (dok == null || sif == null) { EkranOP.Poruka(this, "Izaberite dokument ili kliknite „Nova“."); return; }
            int? platilac = Zag.IzabranID("PlatilacID");
            var unos = new UredjivacReda("Nova stavka");
            unos.IzborSaPretragom("Artikal", "Artikal", siroko: true).Broj("Kol", "Količina", 4).Broj("Kol2", "Količina 2 (t)", 4)
                .BrojPrazno("Cena", "Cena (prazno = zadnja cena za platioca)").Tekst("Napomena", "Napomena", siroko: true);
            unos.IzvorIzbora("Artikal", sif.Artikli, "Naziv", "ID", false);
            ((NumericUpDown)unos.Polje("Kol")).Value = 1;
            int? artikal = null;
            decimal kol = 1, kol2 = 0;
            decimal? cena = null;
            string napomena = "";
            using (var f = new Form { Text = "Nova stavka", StartPosition = FormStartPosition.CenterParent, Width = 720, Height = 300, MinimizeBox = false, MaximizeBox = false })
            {
                var ok = new Button { Text = "Dodaj", DialogResult = DialogResult.OK };
                var ne = new Button { Text = "Odustani", DialogResult = DialogResult.Cancel };
                unos.Dugmad(ok, ne);
                unos.Kartica.Dock = DockStyle.Fill;
                f.Controls.Add(unos.Kartica);
                f.AcceptButton = ok; f.CancelButton = ne;
                f.Shown += (s, e) => unos.Kartica.Rasporedi(f.ClientSize.Width);
                f.Resize += (s, e) => unos.Kartica.Rasporedi(f.ClientSize.Width);
                while (true)
                {
                    if (f.ShowDialog(this) != DialogResult.OK) return;
                    artikal = unos.IzabranID("Artikal");
                    kol = unos.Decimal("Kol");
                    kol2 = unos.Decimal("Kol2");
                    napomena = unos.Tekst("Napomena");
                    try { cena = unos.DecimalIliNull("Cena", "Cena"); }
                    catch (FormatException ex) { EkranOP.Poruka(this, ex.Message); continue; }
                    if (!artikal.HasValue) { EkranOP.Poruka(this, "Izaberite artikal."); continue; }
                    if (kol <= 0) { EkranOP.Poruka(this, "Količina mora biti veća od nule."); continue; }
                    break;
                }
            }
            VrstaDokumenta v = vrsta;
            DokumentLargo d = dok;
            int a = artikal.Value;
            await EkranOP.Ucitaj(this, () => new
            {
                Art = LargoDokumentiRepo.Artikal(a),
                Cena = cena ?? (platilac.HasValue ? LargoDokumentiRepo.ZadnjaCena(v, platilac.Value, a) : null) ?? 0m
            }, r =>
            {
                if (dok != d) return;
                DataTable t = d.Stavke;
                DataRow n = t.NewRow();
                string em1 = Convert.ToString(r.Art["MpSifEnoteMere1"]).Trim(), em2 = r.Art.Table.Columns.Contains("MpSifEnoteMere2") ? Convert.ToString(r.Art["MpSifEnoteMere2"]).Trim() : "";
                string oznaka = r.Art.Table.Columns.Contains("MpSifKarKljInt") ? Convert.ToString(r.Art["MpSifKarKljInt"]).Trim() : "";
                n["RB"] = t.Rows.Cast<DataRow>().Where(x => x.RowState != DataRowState.Deleted && !x.IsNull("RB")).Select(x => Convert.ToInt32(x["RB"])).DefaultIfEmpty(0).Max() + 1;
                n["Oznaka"] = oznaka.Length > 0 ? oznaka.Substring(0, 1) : "S";
                n["Artikal"] = a;
                n["Naziv"] = Convert.ToString(r.Art["MpNaziv"]).Trim();
                n["JM"] = em1.Length > 0 ? em1 : "VOZ";
                n["JM2"] = em2;
                n["Kol"] = kol;
                n["Kol2"] = kol2;
                n["Cena"] = r.Cena;
                n["Rabat %"] = 0m;
                n["Status"] = "OD";
                n["Napomena"] = napomena;
                n["RefVrsta"] = "";
                LargoDokumentiRepo.Izracunaj(n);
                t.Rows.Add(n);
                Izmena();
                OsveziIznos();
            });
        }

        private void ObrisiStavku()
        {
            DataRow r = EkranOP.Izabran(tabStavke);
            if (dok == null || r == null) { EkranOP.Poruka(this, "Izaberite stavku."); return; }
            if (r.RowState != DataRowState.Added)
            {
                if (Dec(r, "U porudžbini") > 0m) { EkranOP.Poruka(this, "Stavka je preneta u porudžbinu i ne može da se obriše. Zatvorite je (status ZA)."); return; }
                if (Dec(r, "Otpremljeno") > 0m) { EkranOP.Poruka(this, "Stavka je otpremljena i ne može da se obriše. Zatvorite je (status ZA)."); return; }
            }
            if (!EkranOP.Potvrdi(this, "Obrisati stavku RB " + r["RB"] + " (" + Convert.ToString(r["Naziv"]) + ")?" + (r.RowState != DataRowState.Added ? "\nBriše se iz Larga pri čuvanju." : ""))) return;
            r.Delete();
            Izmena();
            OsveziIznos();
        }

        // ---------- Čuvanje ----------

        private IDictionary<string, object> PoljaZaglavlja(VrstaDokumenta v)
        {
            UredjivacReda z = zaglavlja[v.Sifra];
            var d = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, string> p in v.Zaglavlje)
            {
                if (p.Key.EndsWith("ID")) d[p.Key] = z.IzabranID(p.Key);
                else if (p.Key.StartsWith("Datum") || p.Key == "VaziDo") d[p.Key] = z.DatumVreme(p.Key).Date;
                else if (p.Key == "DanaDoPlacanja") d[p.Key] = z.CeoBroj(p.Key);
                else d[p.Key] = z.Tekst(p.Key);
            }
            d["Status"] = z.Tekst("Status");
            return d;
        }

        private void Sacuvaj()
        {
            if (cuvanje || dok == null) return;
            tabStavke.EndEdit();
            IDictionary<string, object> z = PoljaZaglavlja(vrsta);
            if (z["PlatilacID"] == null) { EkranOP.Poruka(this, "Izaberite platioca."); return; }
            if (z["PrimalacID"] == null) z["PrimalacID"] = z["PlatilacID"];
            if (Convert.ToString(z["Status"]).Length == 0) { EkranOP.Poruka(this, "Izaberite status."); return; }
            if (Convert.ToString(z["Valuta"]).Length == 0) { EkranOP.Poruka(this, "Izaberite valutu."); return; }
            DataRow losStatus = dok.Stavke.Rows.Cast<DataRow>().FirstOrDefault(r => r.RowState != DataRowState.Deleted && !LargoDokumentiRepo.StatusiStavke.Contains(Convert.ToString(r["Status"])));
            if (losStatus != null) { EkranOP.Poruka(this, "Status stavke RB " + losStatus["RB"] + " mora biti OD ili ZA."); return; }
            if (vrsta.JePonuda && Convert.ToString(z["Status"]) == "ZA" && !EkranOP.Potvrdi(this, "Zatvorena ponuda zatvara i sve svoje stavke (kao u Largu). Nastaviti?")) return;
            if (!EkranOP.Potvrdi(this, "Sačuvati " + OpisDokumenta() + " u Largo?\n\nDokument ne sme biti otvoren za izmenu u Largu. Prvo se radi probni upis.")) return;
            cuvanje = true;
            var kopija = new DokumentLargo { Vrsta = dok.Vrsta, Broj = dok.Broj, Otisak = dok.Otisak, Stavke = dok.Stavke.Copy() };
            var _ = Upisi(kopija, z);
        }

        private async Task Upisi(DokumentLargo kopija, IDictionary<string, object> z)
        {
            try
            {
                bool potvrdjeno = false;
                await EkranOP.Ucitaj(this, () => new { Rez = LargoDokumentiRepo.Sacuvaj(kopija, z, true), Omoguceno = LargoDokumentiRepo.UpisOmogucen() }, r =>
                {
                    if (!r.Omoguceno)
                        EkranOP.Poruka(this, r.Rez.Tekst + "\n\nStvarni upis je isključen (parametar " + LargoDokumentiRepo.KljucUpis + " = 0, OP_058): ništa nije upisano.");
                    else
                        potvrdjeno = EkranOP.Potvrdi(this, r.Rez.Tekst + "\n\nUpisati stvarno u Largo?");
                });
                if (!potvrdjeno) return;
                int? broj = null;
                await EkranOP.Ucitaj(this, () => LargoDokumentiRepo.Sacuvaj(kopija, z, false), rez =>
                {
                    broj = rez.NoviKljucevi.FirstOrDefault();
                    EkranOP.Poruka(this, rez.Tekst);
                });
                if (!broj.HasValue || broj.Value == 0) return;
                izmenjeno = false;
                VrstaDokumenta v = kopija.Vrsta;
                await OsveziListu(broj);
                await Otvori(v, broj.Value);
            }
            finally { cuvanje = false; }
        }

        private async Task Odustani()
        {
            if (dok == null || !izmenjeno) return;
            if (!EkranOP.Potvrdi(this, "Odbaciti izmene u dokumentu " + OpisDokumenta() + "?")) return;
            izmenjeno = false;
            if (dok.Broj.HasValue) { int b = dok.Broj.Value; dok = null; await Otvori(vrsta, b); }
            else Ocisti();
        }
    }
}
