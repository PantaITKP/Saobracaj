using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Podaci;

namespace Saobracaj.Planiranje.Forme
{
    // Largo faktura iz stavke porudžbenice ili iz Joba (docs/FAKTURA_IZ_PORUDZBINE.md): izbor platioca i stavki, predlog fakture,
    // probni upis, pa (uz FAKTURA_LARGO_UPIS = 1 i potvrdu) stvarni upis u statusu OD. Preračun, potvrda i štampa su u Largu.
    public partial class frmOPFakture : Saobracaj.Tema.BaseForm
    {
        public static string code = "frmOPFakture";
        public bool Pravo { get; }

        internal const string IzvorPorudzbenica = "Iz porudžbenice";
        internal const string IzvorJob = "Iz Joba";

        private readonly UredjivacReda polja = new UredjivacReda("Fakture");
        private readonly UredjivacReda zaglavlje = new UredjivacReda("Predlog fakture");
        private readonly DataGridView tabGore = EkranOP.NovaTabela("Zap", "Cena por.");
        private readonly DataGridView tabDole = EkranOP.NovaTabela("Zap", "Cena por.");
        private readonly DataGridView tabPredlog = EkranOP.NovaTabela();
        private readonly Label lblGore = new Label(), lblDole = new Label();
        private readonly Label lblZbir = new Label(), lblUpozorenja = new Label();

        private int? platilacID;
        private int? porudzbenicaID;
        private DataTable porezi;
        // Stavke svake otvorene porudžbenice: čekirane stavke ostaju izabrane i kad se pređe na drugu porudžbenicu.
        private readonly Dictionary<int, DataTable> stavkePorudzbenica = new Dictionary<int, DataTable>();
        private DataTable jobovi;
        private FakturaPredlog predlog;
        // Predlog važi dok se izbor ne promeni; zakasneli odgovor čitanja se odbacuje.
        private int verzijaIzbora, verzijaPredloga = -1, verzijaPlatioca, verzijaPorudzbenice;
        private bool vezivanje, upisUToku;

        public frmOPFakture()
        {
            InitializeComponent();
            PrimeniNoviIzgled();
            Pravo = PraviloPristupa.Proveri(code);
        }

        private bool IzJoba
        {
            get { return polja.Tekst("Izvor") == IzvorJob; }
        }

        // ---------- Čitanje ----------

        private async Task UcitajPocetno()
        {
            await EkranOP.Ucitaj(this, () => new { Platioci = FaktureLargoRepo.Platioci(), Banke = FaktureLargoRepo.Banke(), Porezi = FaktureLargoRepo.Porezi() }, r =>
            {
                vezivanje = true;
                try
                {
                    polja.IzvorIzbora("PlatilacID", r.Platioci, "Naziv", "ID", true);
                    polja.IzvorIzbora("Banka", r.Banke, "Naziv", "ID", true);
                }
                finally { vezivanje = false; }
                porezi = r.Porezi;
            });
        }

        private async Task IzabranPlatilac()
        {
            if (vezivanje) return;
            int? id = polja.IzabranID("PlatilacID");
            if (id == platilacID) return;
            platilacID = id;
            await Osvezi();
        }

        // Leva strana po izvoru: porudžbenice i stavke, ili Jobovi spremni za fakturisanje i oni koji to nisu.
        private async Task Osvezi()
        {
            int verzija = ++verzijaPlatioca;
            verzijaPorudzbenice++;
            stavkePorudzbenica.Clear();
            porudzbenicaID = null;
            jobovi = null;
            IzborPromenjen();
            Postavi(tabGore, null);
            Postavi(tabDole, null);
            bool izJoba = IzJoba;
            lblGore.Text = izJoba ? "Jobovi spremni za fakturisanje (status Predato, sa stavkom potvrđene porudžbenice) – čekirajte i po potrebi promenite količinu, cenu i PDV"
                : "Potvrđene porudžbenice platioca (važeća je prva)";
            lblDole.Text = izJoba ? "Jobovi koji se ne mogu fakturisati, sa razlogom"
                : "Stavke izabrane porudžbenice – čekirajte i po potrebi promenite količinu, cenu i PDV";
            if (!platilacID.HasValue) return;
            int platilac = platilacID.Value;
            if (izJoba)
            {
                await EkranOP.Ucitaj(this, () => FaktureLargoRepo.Jobovi(platilac), r =>
                {
                    if (verzija != verzijaPlatioca) return;
                    jobovi = ZaFiltere(r.Spremni);
                    Postavi(tabGore, jobovi);
                    Postavi(tabDole, ZaFiltere(r.NeMogu));
                });
                return;
            }
            bool svi = polja.Cek("SviPartneri");
            await EkranOP.Ucitaj(this, () => ZaFiltere(FaktureLargoRepo.Porudzbenice(platilac, svi)), t =>
            {
                if (verzija == verzijaPlatioca) Postavi(tabGore, t);
            });
        }

        private static DataTable ZaFiltere(DataTable t)
        {
            Saobracaj.Agenti_jobs.GridColumnFilters.Prepare(t);
            return t;
        }

        // Posle vezivanja nijedan red nije izabran.
        private void Postavi(DataGridView g, DataTable t)
        {
            vezivanje = true;
            try
            {
                g.DataSource = t;
                g.ClearSelection();
            }
            finally { vezivanje = false; }
        }

        private async Task IzabranaPorudzbenica()
        {
            if (vezivanje || IzJoba || tabGore.SelectedRows.Count != 1) return;
            var v = tabGore.SelectedRows[0].DataBoundItem as DataRowView;
            if (v == null || !v.Row.Table.Columns.Contains("Porudžbenica")) return;
            int id = Convert.ToInt32(v["Porudžbenica"]);
            if (id == porudzbenicaID) return;
            porudzbenicaID = id;
            DataTable vec;
            if (stavkePorudzbenica.TryGetValue(id, out vec)) { Postavi(tabDole, vec); return; }
            int verzija = ++verzijaPorudzbenice;
            int platilac = platilacID.Value;
            Postavi(tabDole, null);
            await EkranOP.Ucitaj(this, () => ZaFiltere(FaktureLargoRepo.StavkePorudzbenice(id, platilac)), t =>
            {
                if (verzija != verzijaPorudzbenice) return;
                stavkePorudzbenica[id] = t;
                Postavi(tabDole, t);
            });
        }

        // ---------- Izbor ----------

        // Svaka izmena izbora, datuma ili banke poništava prikazani predlog.
        private void IzborPromenjen()
        {
            verzijaIzbora++;
        }

        private static bool Cekirano(DataRow r)
        {
            return !r.IsNull("Izaberi") && Convert.ToBoolean(r["Izaberi"]);
        }

        private static decimal Broj(DataRow r, string kolona)
        {
            return r.IsNull(kolona) ? 0m : Convert.ToDecimal(r[kolona]);
        }

        private List<DataRow> Izabrani()
        {
            if (IzJoba) return jobovi == null ? new List<DataRow>() : jobovi.Rows.Cast<DataRow>().Where(Cekirano).ToList();
            return stavkePorudzbenica.Values.SelectMany(t => t.Rows.Cast<DataRow>()).Where(Cekirano).ToList();
        }

        // Ulaz za predlog i upis; zaglavlje: true kad se uzimaju polja predloga koja je korisnik menjao.
        private FakturaUlaz Ulaz(bool saZaglavljem)
        {
            tabGore.EndEdit();
            tabDole.EndEdit();
            if (!platilacID.HasValue) throw new FormatException("Izaberite platioca.");
            List<DataRow> izabrani = Izabrani();
            if (izabrani.Count == 0) throw new FormatException(IzJoba ? "Čekirajte bar jedan Job." : "Čekirajte bar jednu stavku porudžbenice.");
            DataRow bezPdv = izabrani.FirstOrDefault(r => r.IsNull("PDV"));
            if (bezPdv != null) throw new FormatException("Izaberite šifru PDV-a za " + Opis(bezPdv) + " (šifra se ne može izvesti iz artikla ni iz partnera).");
            var u = new FakturaUlaz
            {
                Platilac = platilacID.Value,
                DatumFakture = polja.DatumVreme("DatumFakture").Date,
                DatumPrometa = polja.DatumVreme("DatumPrometa").Date,
                Banka = polja.IzabranID("Banka")
            };
            foreach (DataRow r in izabrani)
                u.Stavke.Add(new FakturaIzbor
                {
                    NaPNarZap = Convert.ToInt32(r["Zap"]),
                    Kolicina = Broj(r, "Količina"),
                    Cena = Broj(r, "Cena"),
                    DavZapSt = Convert.ToInt32(r["PDV"]),
                    JobID = r.Table.Columns.Contains("Job") ? Convert.ToInt32(r["Job"]) : (int?)null,
                    Pravac = r.Table.Columns.Contains("Pravac") ? Convert.ToInt32(r["Pravac"]) : 0,
                    ProcitanoFakturisano = Broj(r, "Fakturisano"),
                    ProcitanaCena = Broj(r, "Cena por.")
                });
            if (saZaglavljem)
            {
                u.Napomena1 = zaglavlje.Tekst("Napomena1");
                u.Napomena2 = zaglavlje.Tekst("Napomena2");
                u.Napomena3 = zaglavlje.Tekst("Napomena3");
                u.Kontakt = zaglavlje.Tekst("Kontakt");
                u.DanaDoPlacanja = zaglavlje.CeoBroj("DanaDoPlacanja");
            }
            return u;
        }

        private static string Opis(DataRow r)
        {
            return r.Table.Columns.Contains("Job") ? "Job " + r["Job"] + " (pravac " + r["Pravac"] + ")" : "stavku RB " + r["RB"] + " (" + r["Naziv"] + ")";
        }

        // ---------- Predlog ----------

        private async Task NapraviPredlog()
        {
            FakturaUlaz u = null;
            if (!EkranOP.Izvrsi(this, () => u = Ulaz(false))) return;
            int verzija = verzijaIzbora;
            await EkranOP.Ucitaj(this, () => FaktureLargoRepo.Predlog(u), p =>
            {
                if (verzija != verzijaIzbora) return;
                predlog = p;
                verzijaPredloga = verzija;
                PrikaziPredlog(p);
            });
        }

        private void PrikaziPredlog(FakturaPredlog p)
        {
            var t = new DataTable();
            t.Columns.Add("RB", typeof(int)); t.Columns.Add("Vrsta"); t.Columns.Add("Porudžbenica"); t.Columns.Add("Job");
            t.Columns.Add("Naziv"); t.Columns.Add("JM"); t.Columns.Add("Količina", typeof(decimal));
            t.Columns.Add("JM2"); t.Columns.Add("Količina JM2", typeof(decimal)); t.Columns.Add("Cena", typeof(decimal));
            t.Columns.Add("Osnovica", typeof(decimal)); t.Columns.Add("PDV šifra", typeof(int)); t.Columns.Add("PDV", typeof(decimal)); t.Columns.Add("Ukupno", typeof(decimal));
            t.Columns.Add("Napomena");
            int rb = 0;
            foreach (FakturaStavka s in p.Stavke)
                t.Rows.Add(++rb, "usluga", s.NaStNar + "/" + s.NaPStPos, s.JobID.HasValue ? s.JobID + "/" + s.Pravac : "", s.Naziv, s.JM, s.Kolicina,
                    s.JM2, s.KolicinaJM2.HasValue ? (object)s.KolicinaJM2.Value : DBNull.Value, s.Cena, s.Osnovica, s.DavZapSt, s.Pdv, s.Ukupno, s.JobID.HasValue ? s.Relacija + "; " + s.Napomena : s.Napomena);
            foreach (FakturaPorez d in p.Porezi)
                t.Rows.Add(++rb, "porez", "", "", d.Naziv, "", 1m, "", DBNull.Value, d.Iznos, d.Osnovica, d.DavZapSt, d.Iznos, d.Iznos, "");
            tabPredlog.DataSource = ZaFiltere(t);

            zaglavlje.Polje("Napomena1").Text = p.Napomena1;
            zaglavlje.Polje("Napomena2").Text = p.Napomena2;
            zaglavlje.Polje("Napomena3").Text = p.Napomena3;
            zaglavlje.Polje("Kontakt").Text = p.Kontakt;
            ((NumericUpDown)zaglavlje.Polje("DanaDoPlacanja")).Value = Math.Min(999, p.DanaDoPlacanja);
            vezivanje = true;
            try { if (p.Banka.HasValue && polja.IzabranID("Banka") != p.Banka) polja.IzaberiID("Banka", p.Banka); }
            finally { vezivanje = false; }
            lblZbir.Text = p.NazivPlatioca + " · " + p.Modul + " · osnovica " + p.Osnovica.ToString("N2") + " · PDV " + p.Pdv.ToString("N2") + " · ukupno " + p.Ukupno.ToString("N2") + " " + p.Valuta
                + (p.Preracunato ? " · kurs 1 " + p.ValutaPorudzbenice + " = " + p.Kurs.ToString("0.0000") + " RSD" : "")
                + " · valuta plaćanja " + p.DatumValute.ToString("dd.MM.yyyy");
            lblUpozorenja.Text = string.Join(Environment.NewLine, p.Upozorenja);
        }

        private void OcistiPredlog()
        {
            predlog = null;
            verzijaPredloga = -1;
            tabPredlog.DataSource = null;
            lblZbir.Text = "Predlog nije napravljen: izaberite stavke i kliknite „Napravi predlog“.";
            lblUpozorenja.Text = "";
        }

        // ---------- Upis ----------

        private void Upisi(bool samoProbni)
        {
            if (upisUToku) return;
            if (predlog == null || verzijaPredloga != verzijaIzbora)
            {
                EkranOP.Poruka(this, "Izbor se promenio posle predloga (ili predlog nije napravljen): kliknite „Napravi predlog“, proverite ga, pa upišite.");
                return;
            }
            FakturaUlaz u = null;
            if (!EkranOP.Izvrsi(this, () => u = Ulaz(true))) return;
            if (!samoProbni && !EkranOP.Potvrdi(this, "Upisati fakturu za " + predlog.NazivPlatioca + " (" + predlog.Stavke.Count + " stavki, ukupno " + predlog.Ukupno.ToString("N2") + " " + predlog.Valuta + ") u Largo?"
                + "\n\nPrvo se radi probni upis. Porudžbenice ne smeju biti otvorene za izmenu u Largu.")) return;
            upisUToku = true;
            var _ = Upis(u, predlog, samoProbni);
        }

        private async Task Upis(FakturaUlaz u, FakturaPredlog videni, bool samoProbni)
        {
            try
            {
                bool potvrdjeno = false;
                await EkranOP.Ucitaj(this, () => new { Rez = FaktureLargoRepo.Upisi(u, videni, true), Omoguceno = FaktureLargoRepo.UpisOmogucen() }, r =>
                {
                    if (samoProbni)
                        EkranOP.Poruka(this, r.Rez.Tekst);
                    else if (!r.Omoguceno)
                        EkranOP.Poruka(this, r.Rez.Tekst + "\n\nStvarni upis je isključen (parametar " + FaktureLargoRepo.KljucUpis + " = 0, OP_074): ništa nije upisano.");
                    else
                        potvrdjeno = EkranOP.Potvrdi(this, r.Rez.Tekst + "\n\nUpisati fakturu stvarno u Largo?");
                });
                if (!potvrdjeno) return;
                bool upisano = false;
                string broj = "";
                await EkranOP.Ucitaj(this, () => FaktureLargoRepo.Upisi(u, videni, false), rez =>
                {
                    upisano = true;
                    broj = rez.NoviKljucevi.Count > 0 ? rez.NoviKljucevi[0].ToString() : "";
                    if (broj.Length > 0 && EkranOP.Potvrdi(this, rez.Tekst + "\n\nKopirati broj fakture " + broj + "?"))
                        Clipboard.SetText(broj);
                    else if (broj.Length == 0)
                        EkranOP.Poruka(this, rez.Tekst);
                });
                if (upisano)
                {
                    OcistiPredlog();
                    await Osvezi();
                }
            }
            finally { upisUToku = false; }
        }
    }
}
