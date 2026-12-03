using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.Forme
{
    // Cenovnik ponuda (SPECIFIKACIJA_PONUDE.md, odeljak 8.5): uvoz iz Excela, pregled, istorija i probni obračun.
    public partial class frmOPCenovnik : Saobracaj.Tema.BaseForm
    {
        public static string code = "frmOPCenovnik";
        public bool Pravo { get; }

        private readonly DataGridView tabNalazi = EkranOP.NovaTabela();
        private readonly DataGridView tabPregled = EkranOP.NovaTabela();
        private readonly DataGridView tabIstorija = EkranOP.NovaTabela("ID");
        private readonly DataGridView tabObracun = EkranOP.NovaTabela();
        private readonly UredjivacReda poljaUvoz = new UredjivacReda("Uvoz iz Excela");
        private readonly UredjivacReda poljaPregled = new UredjivacReda("Cenovnik");
        private readonly UredjivacReda poljaIstorija = new UredjivacReda("Verzije cenovnika");
        private readonly UredjivacReda poljaObracun = new UredjivacReda("Probni obračun");

        private byte[] fajl;
        private string putanja;
        private UvozCenovnika uvoz;
        private Graf mreza;

        public frmOPCenovnik()
        {
            InitializeComponent();
            PrimeniNoviIzgled();
            Pravo = PraviloPristupa.Proveri(code);
        }

        private async Task Osvezi()
        {
            await EkranOP.Ucitaj(this, () => new { Cen = CenovnikRepo.Cenovnici(), Sta = StaniceRepo.ZaRutu() }, p =>
            {
                tabIstorija.DataSource = p.Cen;
                int? izabran = poljaPregled.IzabranID("CenovnikID");
                poljaPregled.IzvorIzbora("CenovnikID", p.Cen, "Naziv", "ID", false);
                if (izabran.HasValue) poljaPregled.IzaberiID("CenovnikID", izabran);
                if (((ComboBox)poljaObracun.Polje("Stanica1ID")).DataSource == null)
                {
                    poljaObracun.IzvorIzbora("Stanica1ID", p.Sta, "Naziv", "ID", true);
                    poljaObracun.IzvorIzbora("Stanica2ID", p.Sta, "Naziv", "ID", true);
                    poljaObracun.IzvorIzbora("Stanica3ID", p.Sta, "Naziv", "ID", true);
                }
                var _ = PrikaziCenovnik();
            });
        }

        // ---------- Uvoz ----------

        private void IzaberiFajl()
        {
            using (var d = new OpenFileDialog { Filter = "Excel (*.xlsx)|*.xlsx", Title = "Cenovnik (listovi „Jeftina roba " + Godina() + "“ i „RID roba " + Godina() + "“)" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                putanja = d.FileName;
            }
            EkranOP.Izvrsi(this, () =>
            {
                fajl = XlsxCitac.ProcitajBajtove(putanja);
                poljaUvoz.Polje("Fajl").Text = putanja;
                ProcitajFajl();
            });
        }

        private int Godina()
        {
            return poljaUvoz.CeoBroj("Godina");
        }

        private void ProcitajFajl()
        {
            uvoz = CenovnikUvoz.Procitaj(fajl, putanja, Godina());
            var t = new DataTable();
            t.Columns.Add("List", typeof(string));
            t.Columns.Add("Vrsta", typeof(string));
            t.Columns.Add("Pojas (km)", typeof(string));
            t.Columns.Add("Masa (t)", typeof(int));
            t.Columns.Add("Cena 2026", typeof(decimal));
            t.Columns.Add("Cena", typeof(decimal));
            t.Columns.Add("Opis", typeof(string));
            foreach (NalazUvoza n in uvoz.Nalazi.OrderBy(n => n.Vrsta == NalazUvoza.Greska ? 0 : n.Vrsta == NalazUvoza.Ispravka ? 1 : n.Vrsta == NalazUvoza.Odstupanje ? 2 : 3))
                t.Rows.Add(n.List, n.Vrsta, n.Pojas, (object)n.MasaT ?? DBNull.Value, (object)n.Cena2026 ?? DBNull.Value, (object)n.Cena ?? DBNull.Value, n.Opis);
            tabNalazi.DataSource = t;
            tabNalazi.Columns["Cena 2026"].DefaultCellStyle.Format = "N2";
            tabNalazi.Columns["Cena"].DefaultCellStyle.Format = "N2";
            tabNalazi.Columns["Opis"].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            poljaUvoz.Polje("Sazetak").Text = uvoz.Sazetak;
        }

        private void Uvezi()
        {
            if (fajl == null)
            {
                EkranOP.Poruka(this, "Prvo izaberite fajl cenovnika.");
                return;
            }
            bool uspeh = EkranOP.Izvrsi(this, () =>
            {
                ProcitajFajl();     // godina je mogla da se promeni posle izbora fajla
                if (uvoz.ImaGresaka) throw new InvalidDataException(uvoz.Sazetak);
                DateTime vaziOd = poljaUvoz.DatumVreme("VaziOd").Date;
                if (!EkranOP.Potvrdi(this, "Uvesti cenovnike koji važe od " + vaziOd.ToString("dd.MM.yyyy") + "?\n\n" + uvoz.Sazetak
                    + "\n\nAko cenovnik iste vrste sa istim datumom već postoji, njegove stavke se zamenjuju.")) return;
                CenovnikRepo.Uvezi(uvoz, vaziOd);
                EkranOP.Poruka(this, "Cenovnik je uvezen. Rupe i odstupanja nisu ispravljeni; izveštaj se čuva dugmetom „Sačuvaj izveštaj“.");
            });
            if (uspeh) { var _ = Osvezi(); }
        }

        private void SacuvajIzvestaj()
        {
            if (uvoz == null)
            {
                EkranOP.Poruka(this, "Prvo izaberite fajl cenovnika.");
                return;
            }
            using (var d = new SaveFileDialog { Filter = "Markdown (*.md)|*.md", FileName = "PROVERA_UVOZ_CENOVNIKA.md" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                EkranOP.Izvrsi(this, () => File.WriteAllText(d.FileName, CenovnikUvoz.Izvestaj(uvoz), new UTF8Encoding(true)));
            }
        }

        // ---------- Pregled ----------

        private async Task PrikaziCenovnik()
        {
            int? id = poljaPregled.IzabranID("CenovnikID");
            if (!id.HasValue) { tabPregled.DataSource = null; return; }
            bool sa2026 = poljaPregled.Cek("Sa2026");
            await EkranOP.Ucitaj(this, () => CenovnikRepo.Pregled(id.Value, sa2026), t =>
            {
                tabPregled.DataSource = t;
                foreach (DataGridViewColumn c in tabPregled.Columns)
                    if (c.ValueType == typeof(decimal)) c.DefaultCellStyle.Format = "N2";
            });
        }

        // ---------- Probni obračun ----------

        private void Izracunaj()
        {
            decimal? kmRucno;
            List<int> mase;
            int? s1 = poljaObracun.IzabranID("Stanica1ID"), s2 = poljaObracun.IzabranID("Stanica2ID"), s3 = poljaObracun.IzabranID("Stanica3ID");
            string vrsta = poljaObracun.Tekst("Vrsta"), smer1 = poljaObracun.Tekst("Smer1"), smer2 = poljaObracun.Tekst("Smer2");
            DateTime datum = poljaObracun.DatumVreme("Datum").Date;
            bool dvaPravca;
            try
            {
                kmRucno = poljaObracun.DecimalIliNull("Km", "Km");
                mase = Mase(poljaObracun.Tekst("Mase"));
                if (!kmRucno.HasValue && (!s1.HasValue || !s3.HasValue))
                    throw new FormatException("Izaberite stanice 1 i 3 ili unesite km.");
                dvaPravca = kmRucno.HasValue ? smer2.Length > 0 : s2.HasValue;
                if (dvaPravca && smer2.Length == 0) throw new FormatException("Za dva pravca izaberite i smer pravca 2.");
            }
            catch (FormatException ex)
            {
                EkranOP.Greska(this, ex);
                return;
            }
            SlucajPrevoza slucaj = CenovnikObracun.Slucaj(dvaPravca, smer1 != "Prazno", smer2 == "Puno");

            var _ = EkranOP.Ucitaj(this, () =>
            {
                KmPonude km;
                if (kmRucno.HasValue) km = new KmPonude { Km1 = kmRucno, DvaPravca = dvaPravca };
                else
                {
                    if (mreza == null) mreza = PonudeRepo.Mreza();
                    km = PonudeKm.Izracunaj(mreza, s1.Value, s2, s3.Value);
                }
                CenovnikPodaci cenovnik = CenovnikRepo.ZaObracun(vrsta, datum);
                decimal? koef = PonudeRepo.Koeficijent(slucaj, datum);
                decimal? kmZaCenu = CenovnikObracun.KmZaCenu(km.Km1, km.Km2, dvaPravca);
                // Prazno u jednom pravcu: 1/2 cene za 1600 t (OP_043), kao u ponudi.
                int? masaZaCenu = null;
                if (slucaj == SlucajPrevoza.JedanPravacPrazno)
                {
                    decimal? masaPrazno = ParametriPravila.Nadji(ParametriRepo.ZaKljuc(CenovnikObracun.KljucMasaPrazno), datum, null, null, null);
                    masaZaCenu = masaPrazno.HasValue && masaPrazno.Value > 0 ? (int)masaPrazno.Value : CenovnikObracun.PodrazumevanaMasaPrazno;
                }
                return new { Km = km, Rezultati = mase.Select(m => CenovnikObracun.Izracunaj(kmZaCenu, m, cenovnik, slucaj, koef, null, masaZaCenu)).ToList() };
            }, p =>
            {
                poljaObracun.Polje("KmOpis").Text = kmRucno.HasValue ? "uneto ručno" : p.Km.Opis;
                var t = new DataTable();
                t.Columns.Add("Bruto (t)", typeof(int));
                t.Columns.Add("Km", typeof(decimal));
                t.Columns.Add("Pojas (km)", typeof(string));
                t.Columns.Add("Cenovnik", typeof(string));
                t.Columns.Add("Osnova", typeof(decimal));
                t.Columns.Add("Koef.", typeof(decimal));
                t.Columns.Add("Cena EUR", typeof(decimal));
                t.Columns.Add("Upozorenje", typeof(string));
                t.Columns.Add("Objašnjenje", typeof(string));
                foreach (ObracunCene o in p.Rezultati)
                    t.Rows.Add(o.MasaT, (object)o.Km ?? DBNull.Value, o.Pojas, o.Cenovnik,
                        o.OsnovnaCena.HasValue ? (object)Math.Round(o.OsnovnaCena.Value, 2) : DBNull.Value,
                        (object)o.Koeficijent ?? DBNull.Value, (object)o.Cena ?? DBNull.Value, o.Poruka, o.Objasnjenje);
                tabObracun.DataSource = t;
                tabObracun.Columns["Osnova"].DefaultCellStyle.Format = "N2";
                tabObracun.Columns["Cena EUR"].DefaultCellStyle.Format = "N0";
                tabObracun.Columns["Km"].DefaultCellStyle.Format = "N1";
                tabObracun.Columns["Objašnjenje"].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            });
        }

        // „1800, 2000; 2100“: svaka masa je posebna stavka. dozvoliNulu: prazna kola (NHM 9920) mogu imati bruto 0.
        internal static List<int> Mase(string tekst, bool dozvoliNulu = false)
        {
            var mase = new List<int>();
            foreach (string deo in (tekst ?? "").Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string t = deo.Replace(" ", "");
                if (t.Length == 0) continue;   // „2000, “ dok se kuca sledeća masa
                // Tačka je samo razdvajač hiljada („1.200“): „150.5“ je greška, a ne 1505 t.
                string[] grupe = t.Split('.');
                bool hiljade = grupe.Length == 1 || (grupe[0].Length >= 1 && grupe[0].Length <= 3 && grupe.Skip(1).All(g => g.Length == 3));
                int m;
                if (!hiljade || !int.TryParse(t.Replace(".", ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out m) || m < 0 || (m == 0 && !dozvoliNulu))
                    throw new FormatException("Bruto „" + deo.Trim() + "“ nije ceo broj tona.");
                mase.Add(m);
            }
            if (mase.Count == 0) throw new FormatException("Unesite bar jednu bruto masu (t).");
            return mase;
        }
    }
}
