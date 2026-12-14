using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Agenti_jobs;
using Saobracaj.Planiranje.Kontrole;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.Forme
{
    // Ponude kupcima (SPECIFIKACIJA_PONUDE.md, odeljak 8): predponuda na mreži pruga, slične ponude i sve ponude.
    public partial class frmOPPonude : Saobracaj.Tema.BaseForm
    {
        public static string code = "frmOPPonude";
        public bool Pravo { get; }

        private static readonly string[] PoljaStanica = { "Stanica1ID", "Stanica2ID", "Stanica3ID" };

        private readonly KontrolaMape mapa = new KontrolaMape { Dock = DockStyle.Fill };
        private readonly Label lblKm = new Label { Dock = DockStyle.Bottom, AutoSize = false, Padding = new Padding(8, 4, 8, 4) };
        private readonly UredjivacReda polja = new UredjivacReda("Lead");
        // Objašnjenje cene je u oblačiću reda (odeljak 8.1), pa kolona nije prikazana.
        private readonly DataGridView tabPredlog = EkranOP.NovaTabela("Indeks", "Objašnjenje", "KmOpis");
        // Km za cenu: komercijalni (DIUM) ili mrežni, za sve stavke predponude (DORADA_KOMERCIJALNI_KM.md, odeljak 5).
        private readonly RadioButton rbKomercijalni = new RadioButton { Text = "Komercijalni (DIUM)", AutoSize = true, Checked = true };
        private readonly RadioButton rbMrezni = new RadioButton { Text = "Mrežni", AutoSize = true };
        private readonly ToolTip oblacic = new ToolTip { AutoPopDelay = 20000 };
        private readonly UredjivacReda poljaSlicne = new UredjivacReda("Slične ponude");
        private readonly DataGridView tabSlicne = EkranOP.NovaTabela("PonudaID", "StavkaID", "LargoPonStPon");
        private readonly Label lblSlicne = new Label { AutoSize = true, Margin = new Padding(12, 8, 4, 0) };
        // Slične fakture: stavke Largo faktura, ruta iz naziva artikla (OP_vFakturaLargo, OP_039).
        private readonly UredjivacReda poljaFakture = new UredjivacReda("Slične fakture");
        private readonly DataGridView tabFakture = EkranOP.NovaTabela("ArtikalSifra", "PartnerID");
        private readonly Label lblFakture = new Label { AutoSize = true, Margin = new Padding(12, 8, 4, 0) };
        private Dictionary<string, List<StanicaPonude>> recnikStanica;
        private readonly Dictionary<string, RutaArtikla> rute = new Dictionary<string, RutaArtikla>();
        private readonly Dictionary<int, RutaArtikla> ruteArtikala = new Dictionary<int, RutaArtikla>();   // šifra artikla → ruta iz naziva

        // Partneri za slične ponude: „Svi partneri“ ili jedan ili više čekiranih. Lista je iz samih ponuda (naših i iz Larga).
        private sealed class StavkaPartnera
        {
            internal int? ID;
            internal string Tekst;
            public override string ToString() { return Tekst; }
        }

        private readonly CheckedListBox clbPartneri = new CheckedListBox { CheckOnClick = true, MultiColumn = true, IntegralHeight = false, BorderStyle = BorderStyle.None };
        private readonly TextBox txtPartneri = new TextBox();
        private readonly List<StavkaPartnera> partneriSlicnih = new List<StavkaPartnera>();
        private readonly HashSet<int> izabraniPartneri = new HashSet<int>();
        private readonly StavkaPartnera sviPartneri = new StavkaPartnera { Tekst = "Svi partneri" };
        private bool punjenjePartnera;
        private readonly UredjivacReda poljaSve = new UredjivacReda("Svi leadovi");
        private readonly DataGridView tabSve = EkranOP.NovaTabela("ID");
        private readonly Timer odlozeno = new Timer { Interval = 400 };
        private TabControl tabovi;
        private TabPage strPredponuda;
        private Button dugmeSacuvaj;

        private SifarniciPonude sif;
        private PodaciObracuna obr;
        private PonudaOP ponuda = new PonudaOP();
        private KmPonude km;
        // Izabrane rute po pravcu (alternative na mapi); nova relacija vraća na prvu, a otvorena ponuda bira rutu po upisanom km.
        private int izbor1, izbor2;
        private string kljucRuta;
        private bool izborIzStavki;
        private const decimal RazlikaRuteKm = 20m;
        private const int NajviseRuta = 5;
        private string relacijaStavki;   // stanice za koje važe ručne cene i artikli stavki
        private string nepotpunUnos;     // greška bruto mase ili relacije zbog koje stavke ne prate polja
        // Lead ima više relacija: polja (stanice, bruto, pravci, NHM) menjaju samo aktivnu, a ostale stavke prevoza ostaju.
        private int aktivnaRelacija = 1;
        private bool sveRelacije;        // osnova km ili datum su promenjeni: preračunavaju se i ostale relacije
        private bool punjenje;
        private bool izmenjeno;

        public frmOPPonude()
        {
            InitializeComponent();
            PrimeniNoviIzgled();
            Pravo = PraviloPristupa.Proveri(code);
        }

        // ---------- Učitavanje ----------

        private async Task Ucitaj()
        {
            await EkranOP.Ucitaj(this, () => new { Sif = PonudeRepo.Sifarnici(), Obr = PonudeRepo.Obracun(DateTime.Today) }, d =>
            {
                sif = d.Sif;
                obr = d.Obr;
                punjenje = true;
                try
                {
                    polja.IzvorIzbora("PlatilacID", sif.Platioci, "Naziv", "ID", true);
                    polja.IzvorIzbora("NHM", sif.NHM, "Prikaz", "Broj", true);
                    foreach (string k in PoljaStanica) polja.IzvorIzbora(k, sif.StaniceIzbor, "Naziv", "ID", true);
                    polja.IzvorIzbora("ReferentSifra", sif.Referenti, "Naziv", "ID", true);
                    polja.IzvorIzbora("UsloviIsporukeSifra", sif.UsloviIsporuke, "Naziv", "ID", true);
                    polja.IzvorIzbora("PrimalacID", sif.Platioci, "Naziv", "ID", true);
                    poljaSve.IzvorIzbora("PlatilacID", sif.Platioci, "Naziv", "ID", true);
                }
                finally { punjenje = false; }
                IskljuciSlojeveMape();
                mapa.Prikazi(sif.StaniceMape, sif.VezeMape);
                PrikaziPonudu();
                var upozorenja = new List<string>(sif.Upozorenja);
                if (obr.Jeftina == null) upozorenja.Add("Nema cenovnika „Jeftina roba“ (uvoz na ekranu Cenovnik).");
                if (obr.Rid == null) upozorenja.Add("Nema cenovnika „RID roba“ (uvoz na ekranu Cenovnik).");
                if (sif.Artikli.Count == 0) upozorenja.Add("Nema artikala (dbo.MaticniPodatki), pa se artikal ne može naći.");
                else if (!sif.Artikli.Any(a => a.ProdSkup.HasValue)) upozorenja.Add("Grupa artikala nije učitana (OP_040_PonudaArtikalGrupa.sql): za prevoz se nude svi artikli, a ne samo grupa 1.");
                else if (sif.ArtikliPrevoz.Count == 0) upozorenja.Add("Nema artikala prevoza (MpSifProdSkup = 1), pa se artikal za prevoz ne može naći.");
                if (obr.Kom == null || !obr.Kom.Ucitana) upozorenja.Add("Nema komercijalnih rastojanja (OP_036_KomercijalnaRastojanja.sql): po komercijalnom km cena se ne računa, izaberite „Mrežni“.");
                if (upozorenja.Count > 0) EkranOP.Poruka(this, string.Join(Environment.NewLine, upozorenja));
                var _ = PrikaziSve();
                var __ = UcitajPartnere();
                var ___ = UcitajPartnereFaktura();
            });
            if (!IsDisposed && !mapa.Ucitana) mapa.PrikaziUcitavanje(false);
        }

        // Za ponude je dovoljna mreža: GPS, telegrami i plan se ne učitavaju, a mogu da se uključe u traci mape.
        private void IskljuciSlojeveMape()
        {
            // Telegrami (zatvori) ostaju uključeni, da se pri izboru rute vidi koja je deonica zatvorena (zahtev korisnika 28.11.2026).
            var iskljuci = new HashSet<string> { "Lokomotive", "Vozila", "Stanje na mreži", "Najave" };
            foreach (CheckBox c in SveKontrole(mapa).OfType<CheckBox>())
                if (iskljuci.Contains(c.Text)) c.Checked = false;
        }

        private static IEnumerable<Control> SveKontrole(Control roditelj)
        {
            foreach (Control c in roditelj.Controls)
            {
                yield return c;
                foreach (Control d in SveKontrole(c)) yield return d;
            }
        }

        // ---------- Stanice i relacija ----------

        private StanicaPonude Stanica(int? id)
        {
            return id.HasValue && sif != null ? sif.Stanice.FirstOrDefault(s => s.ID == id.Value) : null;
        }

        // Stanice 1 i 3 (ili 1 i 2) su jedan pravac, a 1, 2 i 3 dva pravca (odluka 4 specifikacije ponuda).
        private List<StanicaPonude> Relacija(out bool dvaPravca)
        {
            int? s1 = polja.IzabranID("Stanica1ID"), s2 = polja.IzabranID("Stanica2ID"), s3 = polja.IzabranID("Stanica3ID");
            dvaPravca = false;
            var rel = new List<StanicaPonude>();
            if (!s1.HasValue || Stanica(s1) == null) return rel;
            rel.Add(Stanica(s1));
            int? kraj = s3 ?? s2;
            int? sredina = s3.HasValue ? s2 : null;
            if (!kraj.HasValue || Stanica(kraj) == null) return rel;
            if (sredina.HasValue && Stanica(sredina) != null)
            {
                rel.Add(Stanica(sredina));
                dvaPravca = true;
            }
            rel.Add(Stanica(kraj));
            return rel;
        }

        private List<StanicaPonude> RelacijaStavke(PonudaStavkaOP s)
        {
            return new[] { s.Stanica1ID, s.Stanica2ID, s.Stanica3ID }.Where(x => x.HasValue).Select(Stanica).Where(x => x != null).ToList();
        }

        private static string KljucRelacije(IEnumerable<int?> stanice)
        {
            return string.Join("|", stanice.Where(x => x.HasValue).Select(x => x.Value));
        }

        // Klik na mapi postavlja redom stanicu 1, 2, 3; četvrti klik počinje novu relaciju.
        private void KlikNaMapi(int id)
        {
            if (sif == null || ponuda.SamoCitanje) return;
            DataRow red = sif.StaniceMape.Rows.Cast<DataRow>().FirstOrDefault(r => Convert.ToInt32(r["ID"]) == id);
            int glavna = red != null && !red.IsNull("DuplikatOd") ? Convert.ToInt32(red["DuplikatOd"]) : id;
            if (Stanica(glavna) == null)
            {
                EkranOP.Poruka(this, "Stanica „" + (red == null ? id.ToString() : Convert.ToString(red["Naziv"])) + "“ nije aktivna stanica mreže (bez KiM), pa se ne može izabrati.");
                return;
            }
            int? s1 = polja.IzabranID("Stanica1ID"), s2 = polja.IzabranID("Stanica2ID"), s3 = polja.IzabranID("Stanica3ID");
            punjenje = true;
            try
            {
                if (!s1.HasValue) polja.IzaberiID("Stanica1ID", glavna);
                else if (!s2.HasValue && !s3.HasValue) polja.IzaberiID("Stanica2ID", glavna);
                else if (!s3.HasValue) polja.IzaberiID("Stanica3ID", glavna);
                else
                {
                    polja.IzaberiID("Stanica1ID", glavna);
                    polja.IzaberiID("Stanica2ID", null);
                    polja.IzaberiID("Stanica3ID", null);
                }
            }
            finally { punjenje = false; }
            izmenjeno = true;
            Preracunaj();
        }

        private void OcistiStanice()
        {
            if (ponuda.SamoCitanje) return;
            punjenje = true;
            try { foreach (string k in PoljaStanica) polja.IzaberiID(k, null); }
            finally { punjenje = false; }
            izmenjeno = true;
            Preracunaj();
        }

        // Km, rute na mapi i oznake stanica; stavke se ne menjaju.
        // Po pravcu se nude alternativne rute kao na Google mapama (razlika veća od RazlikaRuteKm); klik na rutu menja km (RutaNaMapi).
        private void PrikaziRelaciju()
        {
            if (sif == null || obr == null) return;
            bool dvaPravca;
            List<StanicaPonude> rel = Relacija(out dvaPravca);
            string kljuc = KljucRelacije(rel.Select(s => (int?)s.ID)) + (dvaPravca ? "|2" : "");
            bool novaRelacija = kljuc != kljucRuta;
            if (novaRelacija && !izborIzStavki) { izbor1 = 0; izbor2 = 0; }
            kljucRuta = kljuc;
            km = rel.Count >= 2 ? Km(rel, dvaPravca) : null;
            if (km != null && izborIzStavki)
            {
                // Sačuvana ponuda: izabrana je ruta čiji mrežni km odgovara upisanom km stavke.
                PonudaStavkaOP prva = Aktivne().FirstOrDefault();
                if (prva != null) { izbor1 = NadjiRutu(km.Rute1, prva.Km1); izbor2 = NadjiRutu(km.Rute2, prva.Km2); }
                if (izbor1 != km.Izabrana1 || izbor2 != km.Izabrana2) km = Km(rel, dvaPravca);
            }
            izborIzStavki = false;

            var tacke = new List<Tuple<int, string, string>>();
            for (int i = 0; i < PoljaStanica.Length; i++)
            {
                int? id = polja.IzabranID(PoljaStanica[i]);
                if (id.HasValue) tacke.Add(Tuple.Create(id.Value, (i + 1).ToString(), "#9B2030"));
            }
            if (km == null || (km.Rute1.Count == 0 && km.Rute2.Count == 0))
            {
                NaMapi(() => mapa.CrtajAlternative(null, -1, false));
                NaMapi(() => mapa.CrtajRute(null, null));
            }
            else
            {
                var alternative = AlternativeNaMapi(km);
                var izabrane = new List<int> { km.Izabrana1 };
                if (km.DvaPravca && km.Rute2.Count > 0) izabrane.Add(km.Rute1.Count + km.Izabrana2);
                NaMapi(() => mapa.CrtajAlternative(alternative, izabrane, novaRelacija));
            }
            NaMapi(() => mapa.OznaciTacke(tacke));

            // Oba km: „Km: mreža 270,0 · komercijalno 277 (DIUM)“; razlog kad komercijalnog nema je u oblačiću.
            if (rel.Count < 2) lblKm.Text = "Km: izaberite stanice 1 i 3 (jedan pravac) ili 1, 2 i 3 (dva pravca), klikom na mapi ili u poljima.";
            else lblKm.Text = "Km: " + km.OpisOba + "  ·  " + PonudeArtikal.Relacija(rel) + OpisIzboraRute(km)
                + (PonudeArtikal.Upozorenje(rel) is string u ? Environment.NewLine + u : "");
            oblacic.SetToolTip(lblKm, km == null ? "" : Saobracaj.Lokalizacija.Jezik.T(OpisKomercijalnog(km)));
        }

        private KmPonude Km(List<StanicaPonude> rel, bool dvaPravca)
        {
            return Km(rel, dvaPravca, izbor1, izbor2);
        }

        private KmPonude Km(List<StanicaPonude> rel, bool dvaPravca, int ruta1, int ruta2)
        {
            return PonudeKm.IzracunajSaRutama(obr.Mreza, obr.Kom, rel[0].ID, dvaPravca ? rel[1].ID : (int?)null, rel[rel.Count - 1].ID,
                ruta1, ruta2, RazlikaRuteKm, NajviseRuta);
        }

        private static int NadjiRutu(List<RutaPonude> rute, decimal? upisano)
        {
            return upisano.HasValue ? Math.Max(0, rute.FindIndex(r => Math.Abs(r.Km - upisano.Value) < 0.06m)) : 0;
        }

        // Km relacije iz stavke: ruta čiji mrežni km odgovara upisanom km stavke.
        private KmPonude KmStavke(List<StanicaPonude> rel, bool dvaPravca, PonudaStavkaOP s)
        {
            KmPonude k = Km(rel, dvaPravca, 0, 0);
            int r1 = NadjiRutu(k.Rute1, s.Km1), r2 = NadjiRutu(k.Rute2, s.Km2);
            return r1 == k.Izabrana1 && r2 == k.Izabrana2 ? k : Km(rel, dvaPravca, r1, r2);
        }

        // „ · ruta 2 od 3“ (i za pravac 2), kad ima više ruta.
        private static string OpisIzboraRute(KmPonude k)
        {
            var d = new List<string>();
            if (k.Rute1.Count > 1) d.Add((k.DvaPravca ? "pravac 1: " : "") + "ruta " + (k.Izabrana1 + 1) + " od " + k.Rute1.Count);
            if (k.DvaPravca && k.Rute2.Count > 1) d.Add("pravac 2: ruta " + (k.Izabrana2 + 1) + " od " + k.Rute2.Count);
            return d.Count == 0 ? "" : "  ·  " + string.Join(", ", d) + " (klik na rutu na mapi bira drugu)";
        }

        // Oblačići na mapi: „Ruta 2 · 477 km · kom. 480“; kod dva pravca „P1 Ruta 2 …“ / „P2 Ruta 1 …“.
        private static List<Tuple<string, string, List<int>>> AlternativeNaMapi(KmPonude k)
        {
            var lista = new List<Tuple<string, string, List<int>>>();
            Action<List<RutaPonude>, string> dodaj = (rute, pravac) =>
            {
                for (int i = 0; i < rute.Count; i++)
                {
                    RutaPonude r = rute[i];
                    string kom = r.Kom == null ? "" : r.Kom.Km.HasValue ? " · kom. " + r.Kom.Tekst : " · kom. nema";
                    string natpis = pravac + "Ruta " + (i + 1) + " · " + r.Km.ToString("N0") + " km" + kom;
                    string opis = pravac + "Ruta " + (i + 1) + ": mreža " + r.Km.ToString("N1") + " km"
                        + (r.Kom == null ? "" : r.Kom.Km.HasValue ? ", komercijalno " + r.Kom.Tekst + " km (" + r.Kom.IzvorOpis + ")" : ", komercijalno nema: " + r.Kom.Razlog)
                        + ". Klik bira rutu.";
                    lista.Add(Tuple.Create(natpis, opis, r.Deonice.Select(d => d.VezaID).ToList()));
                }
            };
            dodaj(k.Rute1, k.DvaPravca ? "P1 " : "");
            if (k.DvaPravca) dodaj(k.Rute2, "P2 ");
            return lista;
        }

        // Klik na rutu na mapi: indeks u listi AlternativeNaMapi (prvo rute pravca 1, pa pravca 2).
        private void RutaNaMapi(int indeks)
        {
            if (km == null) return;
            if (indeks < km.Rute1.Count) izbor1 = indeks;
            else if (km.DvaPravca && indeks - km.Rute1.Count < km.Rute2.Count) izbor2 = indeks - km.Rute1.Count;
            else return;
            if (ponuda.SamoCitanje || punjenje) { PrikaziRelaciju(); return; }
            izmenjeno = true;
            Preracunaj();
        }

        private static string OpisKomercijalnog(KmPonude k)
        {
            var d = new List<string>();
            foreach (var p in new[] { Tuple.Create("pravac 1", k.Kom1), Tuple.Create("pravac 2", k.DvaPravca ? k.Kom2 : null) })
            {
                if (p.Item2 == null) continue;
                string pre = k.DvaPravca ? p.Item1 + ": " : "";
                d.Add(pre + (p.Item2.Km.HasValue ? "komercijalno " + p.Item2.Tekst + " km (" + p.Item2.Detalj + ")"
                    : "komercijalno nema: " + p.Item2.Razlog + (p.Item2.Detalj != null ? " (" + p.Item2.Detalj + ")" : "")));
            }
            return string.Join(Environment.NewLine, d);
        }

        private string Osnov()
        {
            return rbMrezni.Checked ? PonudaStavkaOP.OsnovMrezni : PonudaStavkaOP.OsnovKomercijalni;
        }

        // Promena osnove preračunava sve stavke u memoriji; ručne cene, artikli i napomena ostaju (pravilo 4.7).
        private void PromenaOsnove(RadioButton r)
        {
            if (!r.Checked || punjenje || sif == null || ponuda.SamoCitanje) return;
            izmenjeno = true;
            sveRelacije = true;
            Preracunaj();
        }

        // Oblačić kolone Km: oba km i izvor (za sačuvane stavke iz upisanih vrednosti).
        private static string KmOpisStavke(PonudaStavkaOP s)
        {
            if (s.KmOpis != null) return s.KmOpis;
            Func<decimal?, decimal?, bool, string, string> km = (a, b, dva, f) =>
                !a.HasValue && !b.HasValue ? "nema" : (a.HasValue ? a.Value.ToString(f) : "nema") + (dva ? " + " + (b.HasValue ? b.Value.ToString(f) : "nema") : "");
            bool dvaPravca = s.Stanica2ID.HasValue;
            return "Km za cenu: " + CenovnikObracun.OpisOsnove(s.KmOsnov) + Environment.NewLine
                + "Mreža: " + km(s.Km1, s.Km2, dvaPravca, "N1") + " km" + Environment.NewLine
                + "Komercijalno: " + km(s.KmKom1, s.KmKom2, dvaPravca, "0.#") + (s.KmKomIzvor != null ? " km (" + KmKomercijalno.OpisIzvora(s.KmKomIzvor) + ")" : "");
        }

        // Dok se stranica mape učitava, WebBrowser.Document baca InvalidCastException (KontrolaMape.Pozovi ga čita van try).
        // Ruta i tačke su tada već zapamćene u kontroli, pa ih ona ponovo crta kad se stranica učita (DocumentCompleted).
        private static void NaMapi(Action crtanje)
        {
            try { crtanje(); }
            catch (InvalidCastException) { }
        }

        // ---------- Obračun stavki ----------

        private void Promena()
        {
            if (punjenje || sif == null) return;
            izmenjeno = true;
            odlozeno.Stop();
            odlozeno.Start();
        }

        // Ulaz jedne relacije: iz polja (aktivna) ili iz sačuvanih stavki (ostale relacije Leada).
        private sealed class UnosRelacije
        {
            internal List<StanicaPonude> Rel;
            internal bool DvaPravca, P1, P2, Rid, Razdvoji;
            internal List<int> Mase;
            internal string Nhm;
            internal KmPonude Km;
        }

        private List<PonudaStavkaOP> Aktivne()
        {
            return ponuda.Stavke.Where(s => s.Tip == PonudaStavkaOP.Prevoz && s.Relacija == aktivnaRelacija).ToList();
        }

        // Stavke iste relacije imaju iste stanice, rutu (mrežni km), NHM, RID i pravce.
        private static string KljucGrupe(PonudaStavkaOP s)
        {
            // Km kao pri upisu u bazu (jedna decimala), da nesačuvana i sačuvana stavka iste rute imaju isti ključ.
            Func<decimal?, string> k = v => v.HasValue ? Math.Round(v.Value, 1, MidpointRounding.AwayFromZero).ToString("0.0", CultureInfo.InvariantCulture) : "";
            return string.Join("|", s.Stanica1ID, s.Stanica2ID, s.Stanica3ID, k(s.Km1), k(s.Km2), s.NHM, s.JeRID, s.Pravac1Puno, s.Pravac2Puno);
        }

        // Sačuvan Lead: relacije redom kojim se prvi put javljaju u stavkama.
        private void DodeliRelacije()
        {
            var brojevi = new Dictionary<string, int>();
            foreach (PonudaStavkaOP s in ponuda.Stavke)
            {
                if (s.Tip != PonudaStavkaOP.Prevoz) { s.Relacija = 0; continue; }
                string k = KljucGrupe(s);
                int b;
                if (!brojevi.TryGetValue(k, out b)) brojevi[k] = b = brojevi.Count + 1;
                s.Relacija = b;
            }
        }

        private int BrojRelacija()
        {
            return ponuda.Stavke.Where(s => s.Tip == PonudaStavkaOP.Prevoz).Select(s => s.Relacija).Distinct().Count();
        }

        // Stavke prevoza aktivne relacije iz polja: jedna po masi. Ručna cena i artikal ostaju uz istu masu dok se relacija ne promeni.
        // Ostale relacije se ne menjaju; preračunavaju se samo kad se promeni osnova km ili datum (zajednički za ceo Lead).
        private void Preracunaj()
        {
            odlozeno.Stop();
            bool sve = sveRelacije;
            sveRelacije = false;
            if (sif == null || obr == null || ponuda.SamoCitanje) return;
            bool dvaPravca;
            List<StanicaPonude> rel = Relacija(out dvaPravca);
            if (dvaPravca && polja.Tekst("Smer2").Length == 0)
            {
                punjenje = true;
                // Prazna kola u pravcu 1 se vraćaju puna (prazno-prazno ne postoji).
                try { ((ComboBox)polja.Polje("Smer2")).SelectedItem = PraznaKola() ? "Puno" : "Prazno"; }
                finally { punjenje = false; }
            }
            PrikaziRelaciju();

            List<int> mase;
            string greskaMasa = null;
            bool praznaKola = PraznaKola();
            try { mase = polja.Tekst("Mase").Length == 0 ? new List<int>() : frmOPCenovnik.Mase(polja.Tekst("Mase"), praznaKola); }
            catch (FormatException ex) { mase = new List<int>(); greskaMasa = ex.Message; }
            // Prazna kola (NHM 9920) u jednom pravcu: bruto nije potreban, stavka je 0 t (cena je 1/2 cene za 1600 t).
            // Kod dva pravca pun pravac traži bruto.
            if (praznaKola && !dvaPravca && greskaMasa == null && mase.Count == 0 && rel.Count >= 2) mase.Add(0);

            // Unos je u toku (bruto sa greškom, npr. „2000, x“ ili „150.5“, ili bruto bez obe stanice): stavke ostaju iz poslednjeg
            // ispravnog unosa, da se ne izgube ID, ručne cene, artikli i veze sa Job-om. Prazan bruto namerno uklanja stavke prevoza.
            nepotpunUnos = greskaMasa ?? (rel.Count < 2 && mase.Count > 0 ? "Izaberite stanice 1 i 3 (ili 1, 2 i 3)." : null);
            List<PonudaStavkaOP> ostale = ponuda.Stavke.Where(s => s.Tip == PonudaStavkaOP.Prevoz && s.Relacija != aktivnaRelacija).ToList();
            if (sve) ostale = PreracunajOstale(ostale);
            List<PonudaStavkaOP> usluge = ponuda.Stavke.Where(s => s.Tip == PonudaStavkaOP.Usluga).ToList();
            foreach (PonudaStavkaOP u in usluge) u.KmOsnov = Osnov();
            if (nepotpunUnos != null && Aktivne().Any())
            {
                ponuda.Stavke = ostale.Concat(Aktivne()).OrderBy(s => s.Relacija).Concat(usluge).ToList();
                PrikaziPredlog(nepotpunUnos + " Stavke se ne menjaju dok unos nije ispravan.");
                return;
            }

            var unos = new UnosRelacije
            {
                Rel = rel, DvaPravca = dvaPravca, Mase = mase, P1 = polja.Tekst("Smer1") != "Prazno" && !(praznaKola && !dvaPravca), P2 = polja.Tekst("Smer2") == "Puno",
                Nhm = NHM(), Rid = polja.Cek("JeRID"), Razdvoji = polja.Cek("Razdvoji"), Km = km
            };
            string kljuc = KljucRelacije(rel.Select(s => (int?)s.ID));
            List<PonudaStavkaOP> nove = StavkeRelacije(unos, Aktivne(), kljuc == relacijaStavki, aktivnaRelacija);
            relacijaStavki = kljuc;

            // Ista relacija dva puta bi se pri otvaranju spojila u jednu (a ista masa izgubila): bruto se dodaje u postojeću.
            PonudaStavkaOP ista = nove.Count == 0 ? null : ostale.FirstOrDefault(s => KljucGrupe(s) == KljucGrupe(nove[0]));
            if (ista != null) nepotpunUnos = "Relacija je ista kao relacija " + ista.Relacija + " (stanice, ruta, NHM i pravci): bruto dodajte u nju (izaberite njenu stavku i „Izmeni relaciju“).";
            ponuda.Stavke = ostale.Concat(nove).OrderBy(s => s.Relacija).Concat(usluge).ToList();
            PrikaziPredlog(greskaMasa ?? (ista != null ? nepotpunUnos : null));
        }

        // Ostale relacije po novoj osnovi km ili datumu, iz njihovih stavki; ručne cene i artikli ostaju.
        private List<PonudaStavkaOP> PreracunajOstale(List<PonudaStavkaOP> ostale)
        {
            var rezultat = new List<PonudaStavkaOP>();
            foreach (var g in ostale.GroupBy(s => s.Relacija))
            {
                List<PonudaStavkaOP> stare = g.ToList();
                PonudaStavkaOP p = stare[0];
                List<StanicaPonude> rel = RelacijaStavke(p);
                bool dva = p.Stanica2ID.HasValue;
                if (rel.Count < 2 || (dva && rel.Count < 3)) { rezultat.AddRange(stare); continue; }
                var unos = new UnosRelacije
                {
                    Rel = rel, DvaPravca = dva, Mase = stare.Select(s => s.MasaT).Distinct().ToList(), P1 = p.Pravac1Puno != false, P2 = p.Pravac2Puno == true,
                    Nhm = p.NHM, Rid = p.JeRID, Razdvoji = stare.Any(s => s.RazdvojeniPravac.HasValue), Km = KmStavke(rel, dva, p)
                };
                rezultat.AddRange(StavkeRelacije(unos, stare, true, g.Key));
            }
            return rezultat;
        }

        private List<PonudaStavkaOP> StavkeRelacije(UnosRelacije u, List<PonudaStavkaOP> stare, bool istaRelacija, int brojRelacije)
        {
            var nove = new List<PonudaStavkaOP>();
            if (u.Rel.Count < 2 || u.Km == null) return nove;
            List<StanicaPonude> rel = u.Rel;
            bool dvaPravca = u.DvaPravca, p1 = u.P1, p2 = u.P2, rid = u.Rid;
            string nhm = u.Nhm;
            KmPonude km = u.Km;
            DateTime datum = polja.DatumVreme("Datum").Date;
            SlucajPrevoza slucaj = CenovnikObracun.Slucaj(dvaPravca, p1, p2);
            decimal? koef = obr.Koeficijent(slucaj, datum);
            List<ArtikalLargo> kandidati = ArtikliZaRelaciju(rel);
            string upozorenjeStanica = rel.Count >= 2 ? PonudeArtikal.Upozorenje(rel) : null;

            // Km izabrane osnove (pravilo 4.5); mrežni i komercijalni se upisuju oba, kad postoje.
            string osnov = Osnov();
            decimal? kmKom1 = km != null && km.Kom1 != null ? km.Kom1.Km : null, kmKom2 = km != null && km.Kom2 != null ? km.Kom2.Km : null;
            decimal? kmCena = km == null ? null : CenovnikObracun.KmZaCenu(osnov, km.Km1, km.Km2, kmKom1, kmKom2, dvaPravca);
            string razlogBezKom = km == null ? null : km.RazlogBezKomercijalnog;
            List<KmKomercijalno> saKom = km == null ? new List<KmKomercijalno>() : new[] { km.Kom1, dvaPravca ? km.Kom2 : null }.Where(x => x != null && x.Km.HasValue).ToList();
            // Izvor stavke je izvor km pravca 1, jer se i cena dva pravca računa po pravcu 1; bez km pravca 1 izvora nema.
            string izvorKom = kmKom1.HasValue ? km.Kom1.Izvor : null;
            var upozorenjaKom = new List<string>();
            if (osnov == PonudaStavkaOP.OsnovKomercijalni && dvaPravca && kmKom1.HasValue && !kmKom2.HasValue)
                upozorenjaKom.Add("Komercijalnog km za pravac 2 nema (" + km.Kom2.Razlog + "); cena se računa po pravcu 1.");
            if (osnov == PonudaStavkaOP.OsnovKomercijalni)
                foreach (string n in saKom.Where(x => x.Izvor == KmKomercijalno.IzvorDiumNajbliza)
                             .Select(x => x.NajblizaNaziv + " (" + (x.NajblizaKm ?? 0).ToString("N1") + " km po mreži)" + (x == km.Kom1 ? "" : ", pravac 2, ne utiče na cenu")).Distinct())
                    upozorenjaKom.Add("Stanica nema svoj komercijalni km: važi km najbliže stanice " + n + ".");
            if (osnov == PonudaStavkaOP.OsnovKomercijalni)
                foreach (KmKomercijalno x in saKom.Where(x => x.KmBezDium > 0))
                    upozorenjaKom.Add("Deo rute u Crnoj Gori (" + x.KmBezDium.ToString("N1") + " km) je po mrežnom km, jer crnogorskog DIUM nema"
                        + (x == km.Kom1 ? "" : " (pravac 2, ne utiče na cenu)") + ".");
            if (osnov == PonudaStavkaOP.OsnovKomercijalni && kmKom1.HasValue && km.Kom1.Izvor == KmKomercijalno.IzvorPoRuti)
                upozorenjaKom.Add("Izabrana je alternativna ruta: komercijalni km je sabran po njoj (DIUM i ST 34), a ne po tarifi između krajnjih stanica.");
            string upozorenjeKom = upozorenjaKom.Count == 0 ? null : string.Join(" ", upozorenjaKom);

            // Pravilo cene (korisnik 28.11.2026): prazno u jednom pravcu je 1/2 cene za 1600 t, ne za bruto.
            // „Razdvoji“ kod dva pravca puno-prazno: dve stavke po masi, pun pravac 2/3 i prazan 1/3 (zbir 1/1).
            int? masaZaCenu = slucaj == SlucajPrevoza.JedanPravacPrazno ? obr.MasaPrazno(datum) : (int?)null;
            bool razdvoji = u.Razdvoji && CenovnikObracun.MozeRazdvojiti(slucaj);
            string porukaRazdvoji = u.Razdvoji && !razdvoji
                ? "Razdvajanje važi samo za dva pravca puno-prazno ili prazno-puno: stavka je cela." : null;
            decimal? udeoPun = obr.KoeficijentDela(true, datum), udeoPrazan = obr.KoeficijentDela(false, datum);
            int punPravac = p1 ? 1 : 2;

            var uzete = new HashSet<PonudaStavkaOP>();
            foreach (int m in u.Mase.Distinct())
                {
                    // Delovi jedne mase: bez razdvajanja jedna stavka, sa razdvajanjem pravac 1 i pravac 2.
                    Func<decimal?, string, ObracunCene> obracun = (k, opisDela) =>
                        CenovnikObracun.IzracunajPoOsnovi(osnov, kmCena, razlogBezKom, m, obr.Cenovnik(rid), slucaj, k, masaZaCenu, opisDela);
                    ObracunCene[] obracuni = razdvoji ? CenovnikObracun.Razdvoji(obracun, koef, udeoPun, udeoPrazan, p1) : new[] { obracun(koef, null) };
                    for (int d = 0; d < obracuni.Length; d++)
                    {
                        int? pravac = razdvoji ? d + 1 : (int?)null;
                        ObracunCene o = obracuni[d];
                        PonudaStavkaOP stara = StaraStavka(stare, uzete, m, pravac, punPravac);
                        // Ručna cena važi samo za isti deo: ručna cena celog prevoza nije cena dela, i obrnuto.
                        bool istiDeo = stara != null && stara.RazdvojeniPravac == pravac;
                        var s = new PonudaStavkaOP
                        {
                            ID = stara != null ? stara.ID : 0,
                            BrojJobova = stara != null ? stara.BrojJobova : 0,
                            Tip = PonudaStavkaOP.Prevoz,
                            Stanica1ID = rel[0].ID,
                            Stanica2ID = dvaPravca ? rel[1].ID : (int?)null,
                            Stanica3ID = rel[rel.Count - 1].ID,
                            Km1 = km.Km1,
                            Km2 = km.Km2,
                            KmOsnov = osnov,
                            KmKom1 = kmKom1,
                            KmKom2 = dvaPravca ? kmKom2 : null,
                            KmKomIzvor = izvorKom,
                            NHM = nhm,
                            JeRID = rid,
                            MasaT = m,
                            Pravac1Puno = p1,
                            Pravac2Puno = dvaPravca ? p2 : (bool?)null,
                            RazdvojeniPravac = pravac,
                            Relacija = brojRelacije,
                            CenovnikID = o.CenovnikID,
                            KmZaCenu = o.KmZaCenu,
                            OsnovnaCena = o.OsnovnaCena,
                            Koeficijent = o.Koeficijent,
                            CenaIzracunata = o.Cena,
                            ObjasnjenjeCene = o.Objasnjenje ?? o.Greska
                        };
                        s.KmOpis = KmOpisStavke(s) + (razlogBezKom != null ? Environment.NewLine + "Komercijalnog nema: " + razlogBezKom : "");
                        if (istiDeo && istaRelacija)
                        {
                            s.CenaRucna = stara.CenaRucna;
                            s.RazlogRucne = stara.RazlogRucne;
                        }
                        if (stara != null && istaRelacija && stara.ImaArtikal)
                        {
                            s.ArtikalSifra = stara.ArtikalSifra;
                            s.ArtikalNaziv = stara.ArtikalNaziv;
                            s.ArtikalStatus = stara.ArtikalStatus;
                        }
                        else if (kandidati.Count == 1)
                        {
                            s.ArtikalSifra = kandidati[0].Sifra;
                            s.ArtikalNaziv = kandidati[0].NazivPun;
                            s.ArtikalStatus = PonudaStavkaOP.ArtikalNadjen;
                        }
                        var poruke = new List<string> { o.Poruka, upozorenjeKom, porukaRazdvoji };
                        if (!s.ImaArtikal) poruke.Add(kandidati.Count > 1 ? PorukaViseArtikala : PorukaCekaArtikal);
                        poruke.Add(upozorenjeStanica);
                        if (s.BrojJobova > 0 && !istaRelacija) poruke.Add("Stavka je vezana za Job: promena relacije menja osnov Job-a.");
                        s.Upozorenje = string.Join(" ", poruke.Where(x => !string.IsNullOrEmpty(x)));
                        nove.Add(s);
                    }
                }
            return nove;
        }

        // Stara stavka iste mase za novi deo: prvo isti deo. Kad se „Razdvoji“ uključi ili isključi, ceo prevoz i deo za pun pravac
        // nasleđuju jedan drugog (ID, artikal i veza sa Job-om), da se stavka sa Job-om ne briše; kod isključivanja prednost ima deo sa Job-om.
        private static PonudaStavkaOP StaraStavka(List<PonudaStavkaOP> stare, HashSet<PonudaStavkaOP> uzete, int masa, int? pravac, int punPravac)
        {
            List<PonudaStavkaOP> iste = stare.Where(x => x.MasaT == masa && !uzete.Contains(x)).ToList();
            PonudaStavkaOP s = iste.FirstOrDefault(x => x.RazdvojeniPravac == pravac);
            if (s == null && pravac == punPravac) s = iste.FirstOrDefault(x => !x.RazdvojeniPravac.HasValue);
            if (s == null && !pravac.HasValue) s = iste.OrderByDescending(x => x.BrojJobova > 0).ThenByDescending(x => x.DeoPun).FirstOrDefault();
            if (s != null) uzete.Add(s);
            return s;
        }

        private const string PorukaViseArtikala ="Više artikala odgovara relaciji: izaberite artikal.";
        private const string PorukaCekaArtikal = "Čeka artikal: komercijalista otvara novi artikal za relaciju.";

        // Posle izbora artikla otpada samo poruka o artiklu; upozorenja cene, km i stanica ostaju.
        private static string BezPorukeArtikla(string upozorenje)
        {
            if (upozorenje == null) return null;
            string u = upozorenje.Replace(PorukaViseArtikala, "").Replace(PorukaCekaArtikal, "");
            while (u.Contains("  ")) u = u.Replace("  ", " ");
            u = u.Trim();
            return u.Length == 0 ? null : u;
        }

        private string NHM()
        {
            var c = (ComboBox)polja.Polje("NHM");
            string v = c.SelectedValue as string;
            if (!string.IsNullOrWhiteSpace(v)) return v.Trim();
            string t = c.Text.Trim();
            int i = t.IndexOf('·');
            if (i > 0) t = t.Substring(0, i).Trim();
            // Šifra se upisuje bez razmaka, kao u tmpNHM („2905 11 00“ → „29051100“).
            if (t.Length > 0 && t.All(z => char.IsDigit(z) || z == ' ')) t = t.Replace(" ", "");
            return t.Length == 0 ? null : t;
        }

        // NHM 9920 su prazna kola (korisnik 03.12.2026): pravac je prazan, bruto može biti 0, a cena je 1/2 cene za 1600 t.
        private const string NhmPraznaKola = "9920";

        private bool PraznaKola()
        {
            string n = NHM();
            return n != null && n.Replace(" ", "").StartsWith(NhmPraznaKola);
        }

        // RID roba iz šifarnika NHM (tmpNHM: tarifni razred 2); korisnik može da promeni. Prazna kola postavljaju pravac 1 na Prazno.
        private void IzabranNHM()
        {
            if (punjenje || sif == null) return;
            var c = (ComboBox)polja.Polje("NHM");
            var red = c.SelectedItem as DataRowView;
            punjenje = true;
            try
            {
                if (red != null && !red.Row.IsNull("RID")) ((CheckBox)polja.Polje("JeRID")).Checked = Convert.ToBoolean(red.Row["RID"]);
                if (PraznaKola()) ((ComboBox)polja.Polje("Smer1")).SelectedItem = "Prazno";
            }
            finally { punjenje = false; }
            Promena();
        }

        private string NazivCenovnika(int? id)
        {
            if (!id.HasValue || obr == null) return "";
            if (obr.Jeftina != null && obr.Jeftina.ID == id) return obr.Jeftina.Naziv;
            if (obr.Rid != null && obr.Rid.ID == id) return obr.Rid.Naziv;
            return "cenovnik " + id;
        }

        // Izabrana stavka predloga (prati se pri kliku): posle svakog osvežavanja tabele ostaje izabrana ista stavka, a ne prva.
        private PonudaStavkaOP izabranaUPredlogu;
        private int izabranRedPredloga = -1;
        private bool vezivanjePredloga;

        private void ZapamtiIzborPredloga()
        {
            if (vezivanjePredloga) return;
            DataRow r = EkranOP.Izabran(tabPredlog);
            int i = r == null ? -1 : Convert.ToInt32(r["Indeks"]);
            izabranaUPredlogu = i >= 0 && i < ponuda.Stavke.Count ? ponuda.Stavke[i] : null;
            izabranRedPredloga = tabPredlog.CurrentCell != null ? tabPredlog.CurrentCell.RowIndex : -1;
        }

        // Ista stavka (isti objekat), pa ista po relaciji, masi i delu (preračun pravi nove objekte), pa isti red.
        private int RedZaPovratak()
        {
            PonudaStavkaOP s = izabranaUPredlogu;
            if (s == null) return izabranRedPredloga;
            int i = ponuda.Stavke.IndexOf(s);
            if (i < 0)
                i = ponuda.Stavke.FindIndex(x => x.Tip == s.Tip && (x.Tip == PonudaStavkaOP.Usluga
                    ? x.Opis == s.Opis && x.ID == s.ID
                    : x.Relacija == s.Relacija && x.MasaT == s.MasaT && x.RazdvojeniPravac == s.RazdvojeniPravac));
            if (i < 0 && s.Tip == PonudaStavkaOP.Prevoz)
                i = ponuda.Stavke.FindIndex(x => x.Tip == PonudaStavkaOP.Prevoz && x.Relacija == s.Relacija && x.MasaT == s.MasaT);
            return i >= 0 ? i : izabranRedPredloga;
        }

        private void VratiIzborPredloga(int red, int kolona, int prviRed)
        {
            if (tabPredlog.Rows.Count == 0) return;
            if (red < 0) red = 0;
            if (red >= tabPredlog.Rows.Count) red = tabPredlog.Rows.Count - 1;
            DataGridViewCell c = kolona >= 0 && kolona < tabPredlog.Columns.Count && tabPredlog.Columns[kolona].Visible
                ? tabPredlog.Rows[red].Cells[kolona]
                : tabPredlog.Rows[red].Cells.Cast<DataGridViewCell>().FirstOrDefault(x => x.Visible);
            try
            {
                if (prviRed >= 0 && prviRed < tabPredlog.Rows.Count) tabPredlog.FirstDisplayedScrollingRowIndex = prviRed;
                if (c != null) tabPredlog.CurrentCell = c;
            }
            catch (InvalidOperationException) { }
        }

        private void PrikaziPredlog(string poruka = null)
        {
            int redPovratka = RedZaPovratak();
            int kolonaPovratka = tabPredlog.CurrentCell != null ? tabPredlog.CurrentCell.ColumnIndex : -1;
            int prviRed = tabPredlog.Rows.Count > 0 ? tabPredlog.FirstDisplayedScrollingRowIndex : -1;
            var t = new DataTable();
            t.Columns.Add("Indeks", typeof(int));
            t.Columns.Add("RB", typeof(int));
            t.Columns.Add("Rel.", typeof(int));
            t.Columns.Add("Relacija", typeof(string));
            t.Columns.Add("Stavka", typeof(string));
            t.Columns.Add("Bruto (t)", typeof(int));
            t.Columns.Add("Km", typeof(string));
            t.Columns.Add("Cenovnik", typeof(string));
            t.Columns.Add("Osnova", typeof(decimal));
            t.Columns.Add("Koef.", typeof(decimal));
            t.Columns.Add("Izračunata", typeof(decimal));
            t.Columns.Add("Ručna", typeof(decimal));
            t.Columns.Add("Cena EUR", typeof(decimal));
            t.Columns.Add("Artikal", typeof(string));
            t.Columns.Add("Upozorenje", typeof(string));
            t.Columns.Add("Objašnjenje", typeof(string));
            t.Columns.Add("KmOpis", typeof(string));
            for (int i = 0; i < ponuda.Stavke.Count; i++)
            {
                PonudaStavkaOP s = ponuda.Stavke[i];
                bool usluga = s.Tip == PonudaStavkaOP.Usluga;
                // Km izabrane osnove; oba km i izvor su u oblačiću kolone.
                string kmTekst = usluga ? "" : s.KmTekst;
                string upozorenje = s.Upozorenje;
                if (s.CenaRucna.HasValue && !usluga) upozorenje = (upozorenje == null ? "" : upozorenje + " ") + "Ručna cena: " + s.RazlogRucne;
                if (s.BrojJobova > 0) upozorenje = (upozorenje == null ? "" : upozorenje + " ") + "Job-ova: " + s.BrojJobova + ".";
                t.Rows.Add(i, i + 1, usluga ? (object)DBNull.Value : s.Relacija, usluga ? "" : PonudeArtikal.Relacija(RelacijaStavke(s)), usluga ? "usluga: " + s.Opis : s.RazdvojeniPravac.HasValue ? "prevoz, " + s.OpisRazdvojenog : "prevoz", usluga ? (object)DBNull.Value : s.MasaT, kmTekst, NazivCenovnika(s.CenovnikID),
                    Vrednost(s.OsnovnaCena), Vrednost(s.Koeficijent), Vrednost(s.CenaIzracunata), Vrednost(s.CenaRucna), Vrednost(s.Cena),
                    s.ArtikalTekst, upozorenje, s.ObjasnjenjeCene, usluga ? null : KmOpisStavke(s));
            }
            vezivanjePredloga = true;
            try
            {
                tabPredlog.DataSource = t;
                foreach (string k in new[] { "Osnova", "Izračunata", "Ručna" }) tabPredlog.Columns[k].DefaultCellStyle.Format = "N2";
                tabPredlog.Columns["Cena EUR"].DefaultCellStyle.Format = "N0";
                tabPredlog.Columns["Koef."].DefaultCellStyle.Format = "0.####";
                tabPredlog.Columns["Upozorenje"].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
                VratiIzborPredloga(redPovratka, kolonaPovratka, prviRed);
            }
            finally { vezivanjePredloga = false; }
            ZapamtiIzborPredloga();

            polja.Polje("Broj").Text = ponuda.Broj;
            string status = ponuda.SamoCitanje ? ponuda.Status : ponuda.IzvediStatus();
            int relacija = BrojRelacija();
            string opisRelacije = relacija > 1 || aktivnaRelacija > 1
                ? " · polja menjaju relaciju " + aktivnaRelacija + (Aktivne().Count == 0 ? " (nova)" : "") + " od " + Math.Max(relacija, aktivnaRelacija) : "";
            polja.Polje("Status").Text = OpisStatusa(status) + (ponuda.ID == 0 || izmenjeno ? " (nije sačuvano)" : "") + opisRelacije
                + (poruka != null ? " · " + poruka : "");
            if (dugmeSacuvaj != null)
            {
                dugmeSacuvaj.Text = ponuda.ID > 0 ? "Sačuvaj izmene" : "Sačuvaj Lead";
                dugmeSacuvaj.Enabled = !ponuda.SamoCitanje;
            }
            rbKomercijalni.Enabled = rbMrezni.Enabled = !ponuda.SamoCitanje;
        }

        private static object Vrednost(decimal? v)
        {
            return v.HasValue ? (object)v.Value : DBNull.Value;
        }


        internal static string OpisStatusa(string status)
        {
            switch (status)
            {
                case PonudaOP.CekaArtikal: return "čeka artikal";
                case PonudaOP.Spremna: return "spremna";
                case PonudaOP.Upisana: return "upisana u Largo";
                case PonudaOP.Otkazana: return "otkazana";
                default: return "nacrt";
            }
        }

        private PonudaStavkaOP IzabranaStavka()
        {
            DataRow r = EkranOP.Izabran(tabPredlog);
            if (r == null) return null;
            int i = Convert.ToInt32(r["Indeks"]);
            PonudaStavkaOP s = i >= 0 && i < ponuda.Stavke.Count ? ponuda.Stavke[i] : null;
            if (s == null || !odlozeno.Enabled) return s;
            // Odloženi preračun bi tokom dijaloga zamenio stavke novim objektima i izmena bi se izgubila: preračunava se odmah,
            // a izabrana ostaje ista stavka (usluga isti objekat, prevoz ista masa).
            Preracunaj();
            s = s.Tip == PonudaStavkaOP.Usluga ? (ponuda.Stavke.Contains(s) ? s : null)
                : ponuda.Stavke.FirstOrDefault(x => x.Tip == PonudaStavkaOP.Prevoz && x.Relacija == s.Relacija && x.MasaT == s.MasaT && x.RazdvojeniPravac == s.RazdvojeniPravac)
                  ?? ponuda.Stavke.FirstOrDefault(x => x.Tip == PonudaStavkaOP.Prevoz && x.Relacija == s.Relacija && x.MasaT == s.MasaT);
            int novi = s == null ? -1 : ponuda.Stavke.IndexOf(s);
            if (novi >= 0 && novi < tabPredlog.Rows.Count)
            {
                DataGridViewCell c = tabPredlog.Rows[novi].Cells.Cast<DataGridViewCell>().FirstOrDefault(x => x.Visible);
                if (c != null) tabPredlog.CurrentCell = c;
            }
            return s;
        }

        private bool MozeIzmena()
        {
            if (sif == null) return false;
            if (!ponuda.SamoCitanje) return true;
            EkranOP.Poruka(this, "Ponuda " + ponuda.Broj + " je " + OpisStatusa(ponuda.Status) + " i ne menja se.");
            return false;
        }

        // ---------- Ručna cena, artikal, usluga ----------

        private void RucnaCena()
        {
            if (!MozeIzmena()) return;
            PonudaStavkaOP s = IzabranaStavka();
            if (s == null) { EkranOP.Poruka(this, "Izaberite stavku u predlogu cene."); return; }
            using (var d = new MaliDijalog("Ručna cena, stavka " + (ponuda.Stavke.IndexOf(s) + 1)))
            {
                TextBox cena = d.Tekst("Cena (EUR); prazno uklanja ručnu cenu" + (s.CenaIzracunata.HasValue ? " (izračunata " + s.CenaIzracunata.Value.ToString("N0") + ")" : ""));
                cena.Text = s.CenaRucna.HasValue ? s.CenaRucna.Value.ToString("0.##") : "";
                TextBox razlog = d.Tekst("Razlog (obavezan)");
                razlog.Text = s.RazlogRucne ?? "";
                if (!d.Prikazi(this)) return;
                if (cena.Text.Trim().Length == 0)
                {
                    if (s.Tip == PonudaStavkaOP.Usluga) { EkranOP.Poruka(this, "Usluga mora imati cenu."); return; }
                    s.CenaRucna = null;
                    s.RazlogRucne = null;
                }
                else
                {
                    decimal v;
                    if (!Broj(cena.Text, out v) || v <= 0) { EkranOP.Poruka(this, "Cena mora biti broj veći od nule."); return; }
                    if (razlog.Text.Trim().Length == 0) { EkranOP.Poruka(this, "Unesite razlog ručne cene."); return; }
                    s.CenaRucna = Math.Round(v, 2, MidpointRounding.AwayFromZero);
                    s.RazlogRucne = razlog.Text.Trim();
                }
            }
            izmenjeno = true;
            PrikaziPredlog();
        }

        private static bool Broj(string tekst, out decimal v)
        {
            string t = (tekst ?? "").Trim();
            return decimal.TryParse(t, NumberStyles.Number, CultureInfo.CurrentCulture, out v)
                || decimal.TryParse(t.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out v);
        }

        // Duge liste se pretražuju kucanjem; slobodan unos samo gde vrednost ne mora biti na listi (dijalozi).
        private static ComboBox Pretraga(ComboBox c, bool slobodanUnos = true)
        {
            if (slobodanUnos) c.DropDownStyle = ComboBoxStyle.DropDown;
            c.AutoCompleteSource = AutoCompleteSource.ListItems;
            c.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
            return c;
        }

        // Prevoz: artikli prevoza (MpSifProdSkup = 1) po sličnosti rute iz naziva sa relacijom stavke: ★ je artikal čiji naziv
        // odgovara relaciji (status NADJEN), pa ostali od najmanjeg odstupanja po mreži (izbor je RUCNO). Usluga: svi artikli po šifri.
        private void IzaberiArtikal()
        {
            if (!MozeIzmena()) return;
            PonudaStavkaOP s = IzabranaStavka();
            if (s == null) { EkranOP.Poruka(this, "Izaberite stavku u predlogu cene."); return; }
            bool prevoz = s.Tip == PonudaStavkaOP.Prevoz;
            List<StanicaPonude> rel = prevoz ? RelacijaStavke(s) : new List<StanicaPonude>();
            List<ArtikalLargo> kandidati = prevoz ? ArtikliZaRelaciju(rel) : new List<ArtikalLargo>();
            List<ArtikalLargo> lista;
            List<string> prikaz;
            if (prevoz)
            {
                // Redosled po sličnosti je stabilan, pa ★ artikli idu napred bez menjanja ostalog redosleda.
                List<SlicnostArtikla> rang = ArtikalSlicnost.Rangiraj(rel, sif.ArtikliPrevoz, RecnikStanica(), MrezaOd)
                    .OrderByDescending(x => kandidati.Contains(x.Artikal)).ToList();
                // Artikal koji odgovara relaciji bira se sam (prvi ★ po sličnosti); lista se otvara samo ako takvog nema.
                if (kandidati.Count > 0)
                {
                    ArtikalLargo najbolji = rang.Select(x => x.Artikal).First(kandidati.Contains);
                    s.ArtikalSifra = najbolji.Sifra;
                    s.ArtikalNaziv = najbolji.NazivPun;
                    s.ArtikalStatus = PonudaStavkaOP.ArtikalNadjen;
                    s.Upozorenje = BezPorukeArtikla(s.Upozorenje);
                    izmenjeno = true;
                    PrikaziPredlog("Stavka " + (ponuda.Stavke.IndexOf(s) + 1) + ": izabran artikal " + najbolji.Prikaz
                        + (kandidati.Count > 1 ? " (odgovara relaciji još " + (kandidati.Count - 1) + ")" : "") + ". Sačuvajte predponudu.");
                    return;
                }
                // Artikal se može napraviti odmah (odluka korisnika 08.12.2026), a ručni izbor sa liste ostaje.
                if (EkranOP.Potvrdi(this, "Nema artikla koji odgovara relaciji " + PonudeArtikal.Relacija(rel) + "."
                    + Environment.NewLine + Environment.NewLine + "Napraviti nov artikal (matični podatak) za ovu relaciju?"))
                {
                    NoviArtikal(s);
                    return;
                }
                if (!EkranOP.Potvrdi(this, "Da li želite da izaberete postojeći artikal ručno sa liste?")) return;
                lista = rang.Select(x => x.Artikal).ToList();
                prikaz = rang.Select(x => (kandidati.Contains(x.Artikal) ? "★ " : "") + x.Artikal.Prikaz + (string.IsNullOrEmpty(x.Opis) ? "" : "  ·  " + x.Opis)).ToList();
            }
            else
            {
                lista = sif.Artikli;
                prikaz = lista.Select(a => a.Prikaz).ToList();
            }
            if (lista.Count == 0) { EkranOP.Poruka(this, prevoz ? "Nema artikala prevoza (MpSifProdSkup = 1)." : "Nema artikala (dbo.MaticniPodatki)."); return; }
            using (var d = new MaliDijalog("Artikal, stavka " + (ponuda.Stavke.IndexOf(s) + 1)))
            {
                d.Width = Math.Max(d.Width, prevoz ? 960 : 640);
                string natpis = !prevoz ? "Artikal"
                    : (kandidati.Count > 0 ? "Artikal (★ odgovara relaciji; ostali po sličnosti rute sa " : "Artikal po sličnosti rute sa ")
                      + PonudeArtikal.Relacija(rel) + (kandidati.Count > 0 ? ")" : "");
                ComboBox izbor = Pretraga(d.Izbor(natpis, prikaz.ToArray()));
                izbor.SelectedIndex = s.ArtikalSifra.HasValue ? Math.Max(0, lista.FindIndex(a => a.Sifra == s.ArtikalSifra.Value)) : 0;
                if (!d.Prikazi(this)) return;
                int i = izbor.SelectedIndex;
                if (i < 0) i = prikaz.FindIndex(p => p == izbor.Text.Trim());
                // Ukucana šifra artikla („1845“ ili „1845 · ...“).
                int sifra;
                if (i < 0 && int.TryParse(new string(izbor.Text.Replace("★", "").Trim().TakeWhile(char.IsDigit).ToArray()), out sifra))
                    i = lista.FindIndex(a => a.Sifra == sifra);
                if (i < 0) { EkranOP.Poruka(this, "Izaberite artikal sa liste."); return; }
                ArtikalLargo a2 = lista[i];
                s.ArtikalSifra = a2.Sifra;
                s.ArtikalNaziv = a2.NazivPun;
                s.ArtikalStatus = kandidati.Contains(a2) ? PonudaStavkaOP.ArtikalNadjen : PonudaStavkaOP.ArtikalRucno;
                s.Upozorenje = BezPorukeArtikla(s.Upozorenje);
            }
            izmenjeno = true;
            PrikaziPredlog();
        }

        // Usluge (manevrisanje, RCH vuča...) unosi komercijalista ručno (odluka 9).
        private void DodajUslugu()
        {
            if (!MozeIzmena()) return;
            using (var d = new MaliDijalog("Dodaj uslugu"))
            {
                d.Width = Math.Max(d.Width, 640);
                TextBox opis = d.Tekst("Opis (npr. manevrisanje, RCH vuča)");
                ComboBox artikal = Pretraga(d.Izbor("Artikal (prazno: čeka artikal)", new[] { "" }.Concat(sif.Artikli.Select(a => a.Prikaz)).ToArray()));
                TextBox cena = d.Tekst("Cena (EUR)");
                if (!d.Prikazi(this)) return;
                decimal v;
                if (opis.Text.Trim().Length == 0) { EkranOP.Poruka(this, "Unesite opis usluge."); return; }
                if (!Broj(cena.Text, out v) || v <= 0) { EkranOP.Poruka(this, "Cena mora biti broj veći od nule."); return; }
                int i = artikal.SelectedIndex > 0 ? artikal.SelectedIndex - 1 : sif.Artikli.FindIndex(a => a.Prikaz == artikal.Text.Trim());
                var s = new PonudaStavkaOP
                {
                    Tip = PonudaStavkaOP.Usluga,
                    MasaT = 0,
                    Opis = opis.Text.Trim(),
                    CenaRucna = Math.Round(v, 2, MidpointRounding.AwayFromZero),
                    RazlogRucne = "usluga: cenu unosi komercijalista",
                    ArtikalStatus = i >= 0 ? PonudaStavkaOP.ArtikalRucno : PonudaStavkaOP.ArtikalNema
                };
                if (i >= 0)
                {
                    s.ArtikalSifra = sif.Artikli[i].Sifra;
                    s.ArtikalNaziv = sif.Artikli[i].NazivPun;
                }
                ponuda.Stavke.Add(s);
                izabranaUPredlogu = s;
            }
            izmenjeno = true;
            PrikaziPredlog();
        }

        private void ObrisiStavku()
        {
            if (!MozeIzmena()) return;
            PonudaStavkaOP s = IzabranaStavka();
            if (s == null) { EkranOP.Poruka(this, "Izaberite stavku u predlogu cene."); return; }
            if (s.BrojJobova > 0) { EkranOP.Poruka(this, "Stavka je vezana za Job i ne može da se obriše."); return; }
            if (s.Tip == PonudaStavkaOP.Prevoz && s.Relacija != aktivnaRelacija)
            {
                // Druga relacija: briše se masa (oba dela razdvojene stavke), polja aktivne relacije se ne diraju.
                List<PonudaStavkaOP> iste = ponuda.Stavke.Where(x => x.Tip == PonudaStavkaOP.Prevoz && x.Relacija == s.Relacija && x.MasaT == s.MasaT).ToList();
                if (iste.Any(x => x.BrojJobova > 0)) { EkranOP.Poruka(this, "Stavka je vezana za Job i ne može da se obriše."); return; }
                ponuda.Stavke.RemoveAll(iste.Contains);
                izmenjeno = true;
                PrikaziPredlog();
                return;
            }
            if (s.Tip == PonudaStavkaOP.Prevoz)
            {
                // Masa prevoza je u polju Bruto: brisanje mase briše i stavku.
                List<int> mase;
                // Bruto sa greškom bi se prepisao praznim i obrisao sve stavke prevoza.
                try { mase = polja.Tekst("Mase").Length == 0 && PraznaKola() ? new List<int>() : frmOPCenovnik.Mase(polja.Tekst("Mase"), PraznaKola()); }
                catch (FormatException ex) { EkranOP.Poruka(this, "Prvo ispravite bruto masu: " + ex.Message); return; }
                mase.RemoveAll(m => m == s.MasaT);
                punjenje = true;
                try { polja.Polje("Mase").Text = string.Join(", ", mase); }
                finally { punjenje = false; }
                izmenjeno = true;
                Preracunaj();
                return;
            }
            ponuda.Stavke.Remove(s);
            izmenjeno = true;
            PrikaziPredlog();
        }

        // ---------- Čuvanje ----------

        private void Sacuvaj()
        {
            if (!MozeIzmena()) return;
            if (odlozeno.Enabled) Preracunaj();
            // Posle čuvanja polja ostaju na istoj relaciji (Lead se ponovo učitava, a relacije se određuju iz stavki).
            PonudaStavkaOP prvaAktivna = Aktivne().FirstOrDefault();
            string kljucAktivne = prvaAktivna == null ? null : KljucGrupe(prvaAktivna);
            bool uspeh = EkranOP.Izvrsi(this, () =>
            {
                int? platilac = polja.IzabranID("PlatilacID");
                if (!platilac.HasValue) throw new FormatException("Izaberite platioca.");
                if (nepotpunUnos != null) throw new FormatException(nepotpunUnos);
                if (ponuda.Stavke.Any(s => s.Tip == PonudaStavkaOP.Prevoz && s.Pravac1Puno == false && s.Pravac2Puno == false))
                    throw new FormatException(CenovnikObracun.PorukaPraznoPrazno);
                if (ponuda.Stavke.Count == 0) throw new FormatException("Lead nema stavki: izaberite stanice i unesite bruto masu (ili dodajte uslugu).");
                DataRow pl = sif.Platioci.Rows.Cast<DataRow>().First(r => Convert.ToInt32(r["ID"]) == platilac.Value);
                ponuda.PlatilacID = platilac.Value;
                ponuda.PlatilacNaziv = Convert.ToString(pl["Naziv"]);
                ponuda.Datum = polja.DatumVreme("Datum").Date;
                ponuda.Napomena = polja.TekstIliNull("Napomena");
                // Tekst mejla se čuva kako je nalepljen (bez skraćivanja razmaka unutar teksta).
                string mejl = polja.Polje("TekstMaila").Text;
                ponuda.TekstMaila = string.IsNullOrWhiteSpace(mejl) ? null : mejl.Trim();
                ponuda.KontaktOsoba = polja.TekstIliNull("KontaktOsoba");
                ponuda.ReferentSifra = polja.IzabranID("ReferentSifra");
                ponuda.UsloviIsporukeSifra = polja.IzabranID("UsloviIsporukeSifra");
                ponuda.PrimalacID = polja.IzabranID("PrimalacID");
                ponuda.MestoTroska = polja.TekstIliNull("MestoTroska");
                ponuda.Modul = polja.TekstIliNull("Modul");
                bool nova = ponuda.ID == 0;
                PonudeRepo.Sacuvaj(ponuda);
                izmenjeno = false;
                EkranOP.Poruka(this, (nova ? "Napravljen je Lead " : "Sačuvan je Lead ") + ponuda.Broj + ": " + ponuda.Stavke.Count + " stavki, status „" + OpisStatusa(ponuda.Status) + "“."
                    + (ponuda.Status == PonudaOP.CekaArtikal ? " Za stavke bez artikla javite komercijalisti da otvori artikal." : ""));
            });
            if (uspeh) { var _ = OtvoriPonudu(ponuda.ID, false, kljucAktivne); }
        }

        private bool OdbaciIzmene()
        {
            return !izmenjeno || EkranOP.Potvrdi(this, "Lead " + ponuda.Broj + " ima nesačuvane izmene. Odbaciti ih?");
        }

        private void Nova()
        {
            if (!OdbaciIzmene()) return;
            ponuda = new PonudaOP();
            izabranaUPredlogu = null;
            izabranRedPredloga = -1;
            PrikaziPonudu();
        }

        private async Task OtvoriPonudu(int id, bool pitaj = true, string kljucAktivne = null)
        {
            if (pitaj && !OdbaciIzmene()) return;
            await EkranOP.Ucitaj(this, () => PonudeRepo.Ucitaj(id), p =>
            {
                // Drugi Lead počinje od prve stavke; ponovo učitan isti (posle čuvanja) zadržava izabranu.
                if (p.ID != ponuda.ID) { izabranaUPredlogu = null; izabranRedPredloga = -1; }
                ponuda = p;
                PrikaziPonudu(kljucAktivne);
                tabovi.SelectedTab = strPredponuda;
                var _ = PrikaziSve();
                var __ = UcitajPartnere();
            });
        }

        // Polja iz sačuvane ponude; stavke ostaju kako su sačuvane dok korisnik ne promeni polja.
        // Polja prikazuju poslednju relaciju (ili onu sa ključem kljucAktivne, posle čuvanja); ostale se vide u stavkama.
        private void PrikaziPonudu(string kljucAktivne = null)
        {
            DodeliRelacije();
            PonudaStavkaOP prevoz = ponuda.Stavke.Where(s => s.Tip == PonudaStavkaOP.Prevoz)
                .OrderBy(s => kljucAktivne != null && KljucGrupe(s) == kljucAktivne ? 0 : 1).ThenByDescending(s => s.Relacija).FirstOrDefault();
            aktivnaRelacija = prevoz == null ? 1 : prevoz.Relacija;
            PonudaStavkaOP prva = Aktivne().FirstOrDefault();
            PonudaStavkaOP prvaLeada = ponuda.Stavke.FirstOrDefault(s => s.Tip == PonudaStavkaOP.Prevoz);
            punjenje = true;
            try
            {
                polja.IzaberiID("PlatilacID", ponuda.ID > 0 ? ponuda.PlatilacID : (int?)null);
                ((DateTimePicker)polja.Polje("Datum")).Value = ponuda.Datum;
                polja.Polje("Napomena").Text = ponuda.Napomena ?? "";
                polja.Polje("TekstMaila").Text = (ponuda.TekstMaila ?? "").Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
                polja.Polje("KontaktOsoba").Text = ponuda.KontaktOsoba ?? "";
                polja.IzaberiID("ReferentSifra", ponuda.ReferentSifra);
                polja.IzaberiID("UsloviIsporukeSifra", ponuda.UsloviIsporukeSifra);
                polja.IzaberiID("PrimalacID", ponuda.PrimalacID);
                polja.Polje("MestoTroska").Text = ponuda.MestoTroska ?? "";
                polja.Polje("Modul").Text = ponuda.Modul ?? "";
                PoljaRelacije(prva);
                // Osnova km iz stavki (nova ponuda: komercijalni). Mešovite se ne menjaju tiho: prikazuje se osnova prve stavke.
                (prvaLeada == null || prvaLeada.Komercijalni ? rbKomercijalni : rbMrezni).Checked = true;
            }
            finally { punjenje = false; }
            izmenjeno = false;
            kljucRuta = null;
            izborIzStavki = true;
            PrikaziRelaciju();
            PrikaziPredlog();
            List<string> osnove = ponuda.Stavke.Where(s => s.Tip == PonudaStavkaOP.Prevoz).Select(s => s.KmOsnov).Distinct().ToList();
            if (osnove.Count > 1)
                EkranOP.Poruka(this, "Stavke ponude " + ponuda.Broj + " imaju različitu osnovu km (" + string.Join(", ", osnove.Select(CenovnikObracun.OpisOsnove)) + "). "
                    + "Prikazana je osnova prve stavke („" + CenovnikObracun.OpisOsnove(prvaLeada.KmOsnov) + "“); cene stavki se ne menjaju dok ne promenite polja ili osnovu.");
        }

        // Polja relacije (stanice, NHM, RID, bruto, pravci, razdvajanje) iz prve stavke aktivne relacije; bez nje prazna.
        // Poziva se dok je punjenje uključeno.
        private void PoljaRelacije(PonudaStavkaOP prva)
        {
            List<PonudaStavkaOP> aktivne = Aktivne();
            polja.IzaberiID("Stanica1ID", prva == null ? null : prva.Stanica1ID);
            polja.IzaberiID("Stanica2ID", prva == null ? null : prva.Stanica2ID);
            polja.IzaberiID("Stanica3ID", prva == null ? null : prva.Stanica3ID);
            var nhm = (ComboBox)polja.Polje("NHM");
            if (prva == null || prva.NHM == null) nhm.SelectedIndex = nhm.Items.Count > 0 ? 0 : -1;
            else
            {
                nhm.SelectedValue = prva.NHM;
                if (nhm.SelectedIndex < 0) nhm.Text = prva.NHM;
            }
            ((CheckBox)polja.Polje("JeRID")).Checked = prva != null && prva.JeRID;
            polja.Polje("Mase").Text = string.Join(", ", aktivne.Select(s => s.MasaT).Distinct());
            ((CheckBox)polja.Polje("Razdvoji")).Checked = aktivne.Any(s => s.RazdvojeniPravac.HasValue);
            ((ComboBox)polja.Polje("Smer1")).SelectedItem = prva != null && prva.Pravac1Puno == false ? "Prazno" : "Puno";
            ((ComboBox)polja.Polje("Smer2")).SelectedItem = prva == null || !prva.Pravac2Puno.HasValue ? "" : prva.Pravac2Puno.Value ? "Puno" : "Prazno";
            relacijaStavki = prva == null ? null : KljucRelacije(new[] { prva.Stanica1ID, prva.Stanica2ID, prva.Stanica3ID });
            nepotpunUnos = null;
        }

        // Prethodna relacija ostaje sa svojim cenama i artiklima. Za novu se briše samo bruto (odluka korisnika 08.12.2026):
        // stanice, pravci, razdvajanje, NHM i RID ostaju, jer se sledeći unos obično razlikuje samo po masi.
        private void NovaRelacija()
        {
            if (!MozeIzmena()) return;
            if (odlozeno.Enabled) Preracunaj();
            if (nepotpunUnos != null) { EkranOP.Poruka(this, "Prvo završite relaciju " + aktivnaRelacija + ": " + nepotpunUnos); return; }
            if (Aktivne().Count == 0) { EkranOP.Poruka(this, "Relacija " + aktivnaRelacija + " nema stavki: izaberite stanice i unesite bruto, pa dodajte novu relaciju."); return; }
            aktivnaRelacija = ponuda.Stavke.Where(s => s.Tip == PonudaStavkaOP.Prevoz).Select(s => s.Relacija).DefaultIfEmpty(0).Max() + 1;
            punjenje = true;
            try { polja.Polje("Mase").Text = ""; }
            finally { punjenje = false; }
            relacijaStavki = null;
            nepotpunUnos = null;
            Preracunaj();
            PrikaziPredlog("Nova relacija " + aktivnaRelacija + ": unesite bruto (stanice, pravci i NHM su preuzeti iz prethodne relacije i mogu se promeniti).");
            polja.Polje("Mase").Focus();
        }

        // Polja prelaze na relaciju izabrane stavke; nedovršena nova relacija (bez stavki) se odbacuje.
        private void IzmeniRelaciju()
        {
            if (!MozeIzmena()) return;
            PonudaStavkaOP s = IzabranaStavka();
            if (s == null || s.Tip != PonudaStavkaOP.Prevoz) { EkranOP.Poruka(this, "Izaberite stavku prevoza relacije koju menjate."); return; }
            if (s.Relacija == aktivnaRelacija) { EkranOP.Poruka(this, "Polja već menjaju relaciju " + s.Relacija + "."); return; }
            if (nepotpunUnos != null && Aktivne().Count > 0 && !EkranOP.Potvrdi(this, "Unos relacije " + aktivnaRelacija + " nije ispravan (" + nepotpunUnos + "); njene stavke ostaju kakve su bile. Preći na relaciju " + s.Relacija + "?")) return;
            aktivnaRelacija = s.Relacija;
            PonudaStavkaOP prva = Aktivne().First();
            punjenje = true;
            try { PoljaRelacije(prva); }
            finally { punjenje = false; }
            kljucRuta = null;
            izborIzStavki = true;
            PrikaziRelaciju();
            PrikaziPredlog("Polja menjaju relaciju " + aktivnaRelacija + ".");
        }

        // Zaglavlje Tražnje i Ponude (kontakt, referent, uslovi isporuke, mesto troška, modul) iz poslednje Tražnje, a bez nje
        // iz poslednje ponude istog partnera. Popunjavaju se samo prazna polja: ono što je korisnik upisao ostaje.
        private async Task PredloziZaglavlje()
        {
            int? platilac = polja.IzabranID("PlatilacID");
            if (!platilac.HasValue || ponuda.SamoCitanje) return;
            PodrazumevanoLeada p;
            try { p = await Task.Run(() => PonudeRepo.Podrazumevano(platilac.Value)); }
            catch (Exception ex) { PrikaziPredlog("Predlog zaglavlja iz Larga nije učitan: " + ex.Message); return; }
            if (IsDisposed || polja.IzabranID("PlatilacID") != platilac || p.Izvor == null) return;
            var preuzeto = new List<string>();
            Action<string, string, string> tekst = (kolona, vrednost, naziv) =>
            {
                if (string.IsNullOrEmpty(vrednost) || polja.Tekst(kolona).Length > 0) return;
                polja.Polje(kolona).Text = vrednost;
                preuzeto.Add(naziv);
            };
            Action<string, int?, string> izbor = (kolona, vrednost, naziv) =>
            {
                if (!vrednost.HasValue || polja.IzabranID(kolona).HasValue) return;
                polja.IzaberiID(kolona, vrednost);
                if (polja.IzabranID(kolona) == vrednost) preuzeto.Add(naziv);
            };
            tekst("KontaktOsoba", p.KontaktOsoba, "kontakt osoba");
            izbor("ReferentSifra", p.ReferentSifra, "referent");
            izbor("UsloviIsporukeSifra", p.UsloviIsporukeSifra, "uslovi isporuke");
            tekst("MestoTroska", p.MestoTroska, "mesto troška");
            tekst("Modul", p.Modul, "modul");
            if (preuzeto.Count > 0) PrikaziPredlog("Iz " + p.Izvor + " preuzeto: " + string.Join(", ", preuzeto) + " (proverite).");
        }

        // Odeljak 8.4: Job iz stavke spremne ili upisane ponude; JOBS se otvara sa unapred izabranom stavkom.
        private void NapraviJob()
        {
            if (ponuda.ID == 0 || izmenjeno) { EkranOP.Poruka(this, "Prvo sačuvajte Lead."); return; }
            PonudaStavkaOP s = IzabranaStavka();
            if (s == null && ponuda.Stavke.Count(x => x.Tip == PonudaStavkaOP.Prevoz) == 1) s = ponuda.Stavke.First(x => x.Tip == PonudaStavkaOP.Prevoz);
            if (s == null || s.Tip != PonudaStavkaOP.Prevoz) { EkranOP.Poruka(this, "Izaberite stavku prevoza u predlogu cene."); return; }
            if (ponuda.Status != PonudaOP.Spremna && ponuda.Status != PonudaOP.Upisana)
            {
                EkranOP.Poruka(this, "Job se pravi iz spremne ili upisane ponude; ponuda " + ponuda.Broj + " je „" + OpisStatusa(ponuda.Status) + "“.");
                return;
            }
            if (!s.ImaArtikal) { EkranOP.Poruka(this, "Stavka čeka artikal, pa se Job ne može vezati za nju."); return; }
            var f = new frmOPJobs(s.ID);
            if (f.Pravo) f.Show(); else f.Dispose();
        }

        private void OsveziArtikle()
        {
            if (!MozeIzmena()) return;
            var _ = EkranOP.Ucitaj(this, PonudeRepo.Artikli, lista =>
            {
                sif.Artikli = lista;
                ruteArtikala.Clear();
                int nadjeno = 0, vise = 0;
                foreach (PonudaStavkaOP s in ponuda.Stavke.Where(x => x.Tip == PonudaStavkaOP.Prevoz && !x.ImaArtikal))
                {
                    List<ArtikalLargo> k = ArtikliZaRelaciju(RelacijaStavke(s));
                    if (k.Count > 1) { vise++; continue; }
                    if (k.Count == 0) continue;
                    s.ArtikalSifra = k[0].Sifra;
                    s.ArtikalNaziv = k[0].NazivPun;
                    s.ArtikalStatus = PonudaStavkaOP.ArtikalNadjen;
                    s.Upozorenje = BezPorukeArtikla(s.Upozorenje);
                    nadjeno++;
                    izmenjeno = true;
                }
                PrikaziPredlog();
                EkranOP.Poruka(this, nadjeno == 0 && vise == 0 ? "Nije nađen nijedan nov artikal."
                    : (nadjeno > 0 ? "Nađeno artikala: " + nadjeno + ". Sačuvajte predponudu. " : "") + (vise > 0 ? "Stavki sa više mogućih artikala: " + vise + " (dugme „Izaberi artikal…“)." : ""));
            });
        }

        // Nov matični podatak (artikal prevoza) u Largu za relaciju stavke: naziv od naziva stanica (frmOPNoviArtikal). Posle upisa artikal
        // dobijaju izabrana stavka i ostale stavke iste relacije bez artikla.
        private void NoviArtikal(PonudaStavkaOP s = null)
        {
            if (!MozeIzmena()) return;
            s = s ?? IzabranaStavka();
            if (s == null || s.Tip != PonudaStavkaOP.Prevoz) { EkranOP.Poruka(this, "Izaberite stavku prevoza čija relacija treba artikal."); return; }
            List<StanicaPonude> rel = RelacijaStavke(s);
            if (rel.Count < 2) { EkranOP.Poruka(this, "Stavka nema obe stanice relacije."); return; }
            int sifra;
            using (var f = new frmOPNoviArtikal(MaticniPodaciRepo.NazivRelacije(rel)))
            {
                if (f.ShowDialog(this) != DialogResult.OK || !f.Sifra.HasValue) return;
                sifra = f.Sifra.Value;
            }
            string kljuc = KljucRelacije(new[] { s.Stanica1ID, s.Stanica2ID, s.Stanica3ID });
            var _ = EkranOP.Ucitaj(this, PonudeRepo.Artikli, lista =>
            {
                sif.Artikli = lista;
                ruteArtikala.Clear();
                ArtikalLargo a = lista.FirstOrDefault(x => x.Sifra == sifra);
                int n = 0;
                foreach (PonudaStavkaOP x in ponuda.Stavke.Where(x => x.Tip == PonudaStavkaOP.Prevoz
                    && (x == s || (!x.ImaArtikal && KljucRelacije(new[] { x.Stanica1ID, x.Stanica2ID, x.Stanica3ID }) == kljuc))))
                {
                    x.ArtikalSifra = sifra;
                    x.ArtikalNaziv = a == null ? null : a.NazivPun;
                    x.ArtikalStatus = PonudaStavkaOP.ArtikalNadjen;
                    x.Upozorenje = BezPorukeArtikla(x.Upozorenje);
                    n++;
                }
                izmenjeno = true;
                PrikaziPredlog("Nov artikal " + sifra + (a == null ? "" : " · " + a.NazivPun) + " dodeljen je stavkama relacije: " + n + ". Sačuvajte predponudu.");
            });
        }

        // ---------- Slične ponude ----------

        private async Task UcitajPartnere()
        {
            await EkranOP.Ucitaj(this, PonudeSlicneRepo.Partneri, t =>
            {
                partneriSlicnih.Clear();
                foreach (DataRow r in t.Rows)
                    partneriSlicnih.Add(new StavkaPartnera { ID = Convert.ToInt32(r["ID"]), Tekst = Convert.ToString(r["Naziv"]) + " (" + r["Broj"] + ")" });
                izabraniPartneri.IntersectWith(partneriSlicnih.Select(p => p.ID.Value));
                PopuniPartnere();
            });
        }

        // Lista po tekstu pretrage; čekirani partneri ostaju na listi i kad ne odgovaraju pretrazi.
        private void PopuniPartnere()
        {
            string trazi = StationNames.Normalize(txtPartneri.Text);
            punjenjePartnera = true;
            clbPartneri.BeginUpdate();
            try
            {
                clbPartneri.Items.Clear();
                clbPartneri.Items.Add(sviPartneri, izabraniPartneri.Count == 0);
                foreach (StavkaPartnera p in partneriSlicnih)
                    if (izabraniPartneri.Contains(p.ID.Value) || trazi.Length == 0 || StationNames.Normalize(p.Tekst).Contains(trazi))
                        clbPartneri.Items.Add(p, izabraniPartneri.Contains(p.ID.Value));
            }
            finally
            {
                clbPartneri.EndUpdate();
                punjenjePartnera = false;
            }
        }

        // „Svi partneri“ isključuje pojedinačne, a pojedinačni isključuju „Svi partneri“; bez ijednog čekiranog važi „Svi partneri“.
        private void CekiranPartner(ItemCheckEventArgs e)
        {
            if (punjenjePartnera) return;
            var p = clbPartneri.Items[e.Index] as StavkaPartnera;
            if (p == null) return;
            bool cekiran = e.NewValue == CheckState.Checked;
            if (!p.ID.HasValue) { if (cekiran) izabraniPartneri.Clear(); }
            else if (cekiran) izabraniPartneri.Add(p.ID.Value);
            else izabraniPartneri.Remove(p.ID.Value);
            // ItemCheck dolazi pre promene stanja, pa se ostala čekiranja usklađuju posle njega.
            BeginInvoke((Action)UskladiCekiranjaPartnera);
        }

        private void UskladiCekiranjaPartnera()
        {
            punjenjePartnera = true;
            try
            {
                for (int i = 0; i < clbPartneri.Items.Count; i++)
                {
                    var p = (StavkaPartnera)clbPartneri.Items[i];
                    bool treba = p.ID.HasValue ? izabraniPartneri.Contains(p.ID.Value) : izabraniPartneri.Count == 0;
                    if (clbPartneri.GetItemChecked(i) != treba) clbPartneri.SetItemChecked(i, treba);
                }
            }
            finally { punjenjePartnera = false; }
        }

        // Svaki uslov se uključuje svojim čekiranjem; partneri: „Svi partneri“ ili čekirani.
        private async Task TraziSlicne()
        {
            bool poDaljini = poljaSlicne.Cek("PoDaljini"), poNHM = poljaSlicne.Cek("PoNHM"), poRelaciji = poljaSlicne.Cek("PoRelaciji");
            decimal? od = null, doKm = null;
            try
            {
                if (poDaljini)
                {
                    od = poljaSlicne.DecimalIliNull("KmOd", "Daljina od");
                    doKm = poljaSlicne.DecimalIliNull("KmDo", "Daljina do");
                }
            }
            catch (FormatException ex) { EkranOP.Greska(this, ex); return; }
            List<int> partneri = izabraniPartneri.Count == 0 ? null : izabraniPartneri.ToList();
            bool bezKm = poljaSlicne.Cek("BezKm");
            string nhm = poNHM ? poljaSlicne.TekstIliNull("NHM") : null;
            string relacija = poRelaciji ? poljaSlicne.TekstIliNull("Relacija") : null;
            string osnov = Osnov();
            await EkranOP.Ucitaj(this, () => PonudeSlicneRepo.Trazi(partneri, od, doKm, bezKm, nhm, relacija, osnov), r =>
            {
                DataTable t = r.Tabela;
                tabSlicne.DataSource = t;
                tabSlicne.Columns["EUR"].DefaultCellStyle.Format = "N0";
                tabSlicne.Columns["Km"].DefaultCellStyle.Format = "N1";
                tabSlicne.Columns["Bruto"].DefaultCellStyle.Format = "0.###";
                tabSlicne.Columns["Relacija"].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
                int largo = t.Rows.Cast<DataRow>().Count(x => Convert.ToString(x["Izvor"]) == "LARGO");
                var tekst = new List<string>
                {
                    "Nađeno: " + t.Rows.Count + " (naših " + (t.Rows.Count - largo) + ", iz Larga " + largo + ")"
                        + (r.Odseceno ? ", ima ih više, prikazane su najnovije; suzite filtere" : "")
                        + (r.OdsecenoCitanje ? " (relacija je tražena među najnovijih " + PonudeSlicneRepo.NajviseZaRelaciju.ToString("N0") + " stavki)" : "") + ".",
                    r.LargoUkupno == 0
                        ? "U Largu nema nijedne stavke ponude: pogled Largo ponuda je prazan. Pustite OP_034 ponovo na bazi u kojoj su dbo.Ponudba, dbo.PonudbaPostav i dbo.Partnerji."
                        : "U Largu je ukupno " + r.LargoUkupno.ToString("N0") + " stavki ponuda, od toga " + r.LargoSaNHM.ToString("N0") + " sa NHM-om u napomeni."
                };
                if (poDaljini && (od.HasValue || doKm.HasValue))
                {
                    if (!r.ImaOsnovu) tekst.Add("Pogled sličnih ponuda nema osnovu km (pustite OP_037), pa se daljina poredi bez obzira na osnovu.");
                    else tekst.Add("Daljina se poredi samo sa stavkama iste osnove kao predponuda (" + CenovnikObracun.OpisOsnove(osnov) + ").");
                    tekst.Add(bezKm ? "Largo ponude i stavke druge osnove nemaju uporediv km, pa ih daljina ne isključuje." : "Largo ponude i stavke druge osnove nemaju uporediv km, pa ih daljina isključuje.");
                }
                lblSlicne.Text = string.Join(" ", tekst);
            });
        }

        // Daljina (km ± tolerancija), NHM i relacija iz predponude; partneri se ne menjaju.
        private void PrenesiIzPredponude()
        {
            bool dvaPravca;
            List<StanicaPonude> rel = Relacija(out dvaPravca);
            // Daljina je km izabrane osnove, zaokružen naviše kao KmZaCenu stavki.
            decimal? kmCena = km == null ? null : CenovnikObracun.KmZaCenu(Osnov(), km.Km1, km.Km2, km.Kom1 == null ? null : km.Kom1.Km, km.Kom2 == null ? null : km.Kom2.Km, dvaPravca);
            if (kmCena.HasValue) kmCena = Math.Ceiling(kmCena.Value);
            decimal tolerancija = obr != null ? obr.KmTolerancija(polja.DatumVreme("Datum").Date) : 15;
            poljaSlicne.Polje("KmOd").Text = kmCena.HasValue ? Math.Max(0, Math.Floor(kmCena.Value - tolerancija)).ToString("0") : "";
            poljaSlicne.Polje("KmDo").Text = kmCena.HasValue ? Math.Ceiling(kmCena.Value + tolerancija).ToString("0") : "";
            poljaSlicne.Polje("NHM").Text = NHM() ?? "";
            poljaSlicne.Polje("Relacija").Text = rel.Count >= 2 ? PonudeArtikal.Relacija(rel) : "";
            var _ = TraziSlicne();
        }

        private void OtvoriSlicnu()
        {
            DataRow r = EkranOP.Izabran(tabSlicne);
            if (r == null) { EkranOP.Poruka(this, "Izaberite ponudu u listi."); return; }
            if (!r.IsNull("PonudaID")) { var _ = OtvoriPonudu(Convert.ToInt32(r["PonudaID"])); return; }
            if (r.IsNull("LargoPonStPon")) return;
            int broj = Convert.ToInt32(r["LargoPonStPon"]);
            var __ = EkranOP.Ucitaj(this, () => PonudeSlicneRepo.LargoStavke(broj), t => PrikaziTabelu("Largo ponuda " + broj, t));
        }

        private void PrikaziTabelu(string naslov, DataTable t)
        {
            using (var f = new Form { Text = naslov, StartPosition = FormStartPosition.CenterParent, Size = new Size(1000, 420), Font = Font, MinimizeBox = false })
            {
                DataGridView g = EkranOP.NovaTabela();
                g.Dock = DockStyle.Fill;
                f.Controls.Add(g);
                f.Shown += (s, e) => { g.DataSource = t; };
                f.ShowDialog(this);
            }
        }

        // Stavka predloga za poređenje i za „Primeni cenu“: izabrana, ili prva stavka prevoza.
        private PonudaStavkaOP StavkaZaPoredjenje()
        {
            PonudaStavkaOP s = IzabranaStavka();
            return s != null && s.Tip == PonudaStavkaOP.Prevoz ? s : ponuda.Stavke.FirstOrDefault(x => x.Tip == PonudaStavkaOP.Prevoz);
        }

        private void Uporedi()
        {
            DataRow r = EkranOP.Izabran(tabSlicne);
            if (r == null) { EkranOP.Poruka(this, "Izaberite ponudu u listi."); return; }
            UporediSa(r["Izvor"] + " " + r["Ponuda"] + " od " + Convert.ToDateTime(r["Datum"]).ToString("dd.MM.yyyy") + ", " + r["Partner"], Convert.ToString(r["Relacija"]),
                Dec(r, "Bruto"), Dec(r, "Km"), r.Table.Columns.Contains("Osnova km") && !r.IsNull("Osnova km") ? " (" + r["Osnova km"] + " km)" : "",
                Dec(r, "EUR"), Convert.ToString(r["Valuta"]), "ponuda");
        }

        private static string Tekst(DataRow r, string kolona)
        {
            return r.Table.Columns.Contains(kolona) && !r.IsNull(kolona) ? Convert.ToString(r[kolona]) : null;
        }

        private static decimal? Dec(DataRow r, string kolona)
        {
            return r.Table.Columns.Contains(kolona) && !r.IsNull(kolona) ? Convert.ToDecimal(r[kolona]) : (decimal?)null;
        }

        // Poređenje izabrane ponude ili fakture sa stavkom predponude: razlika u km i u ceni.
        private void UporediSa(string izabrana, string relacija, decimal? bruto, decimal? kmS, string osnovS, decimal? eur, string valuta, string vrsta)
        {
            PonudaStavkaOP s = StavkaZaPoredjenje();
            if (s == null) { EkranOP.Poruka(this, "U predponudi nema stavke prevoza za poređenje."); return; }
            valuta = (valuta ?? "").Trim();
            decimal? kmP = s.KmZaCenu ?? CenovnikObracun.KmZaCenu(s.KmOsnov, s.Km1, s.Km2, s.KmKom1, s.KmKom2, s.Stanica2ID.HasValue);
            string osnovP = " (" + CenovnikObracun.OpisOsnove(s.KmOsnov) + ")";
            var redovi = new List<string>
            {
                "Izabrana: " + izabrana,
                "   " + relacija + ", " + (bruto.HasValue ? bruto.Value.ToString("0.###") : "?") + " t, "
                    + (kmS.HasValue ? kmS.Value.ToString("N1") + " km" + osnovS : "km nepoznat") + ", " + (eur.HasValue ? eur.Value.ToString("N0") + " " + valuta : "bez cene"),
                "Predlog: stavka " + (ponuda.Stavke.IndexOf(s) + 1) + ", " + s.MasaT + " t, " + (kmP.HasValue ? kmP.Value.ToString("N1") + " km" + osnovP : "km nepoznat") + ", "
                    + (s.Cena.HasValue ? s.Cena.Value.ToString("N0") + " EUR" : "bez cene"),
                ""
            };
            if (kmS.HasValue && kmP.HasValue && osnovS.Length > 0 && osnovS != osnovP) redovi.Add("Pažnja: km nisu iste osnove" + osnovS + " /" + osnovP + ", pa razlika u km nije uporediva.");
            redovi.Add(kmS.HasValue && kmP.HasValue ? "Razlika u km: " + (kmS.Value - kmP.Value).ToString("+0.0;-0.0;0") + " km" : "Razlika u km: ne može se izračunati (km nepoznat).");
            redovi.Add(eur.HasValue && s.Cena.HasValue && s.Cena.Value != 0
                ? "Razlika u ceni: " + ((eur.Value - s.Cena.Value) / s.Cena.Value * 100).ToString("+0.0;-0.0;0") + " % (" + (eur.Value - s.Cena.Value).ToString("+#,0;-#,0;0") + " EUR)"
                : "Razlika u ceni: ne može se izračunati.");
            if (valuta.Length > 0 && valuta != "EUR") redovi.Add("Pažnja: izabrana " + vrsta + " je u valuti " + valuta + ".");
            EkranOP.Poruka(this, string.Join(Environment.NewLine, redovi));
        }

        private void PrimeniCenu()
        {
            if (!MozeIzmena()) return;
            DataRow r = EkranOP.Izabran(tabSlicne);
            if (r == null) { EkranOP.Poruka(this, "Izaberite ponudu u listi."); return; }
            PrimeniCenuIz(Dec(r, "EUR"), Convert.ToString(r["Valuta"]),
                "po ponudi " + Convert.ToString(r["Ponuda"]).Trim() + (Convert.ToString(r["Izvor"]) == "LARGO" ? " (Largo)" : ""), "ponuda");
        }

        // Cena izabrane ponude ili fakture postaje ručna cena stavke predponude, sa razlogom.
        private void PrimeniCenuIz(decimal? eur, string valuta, string razlog, string vrsta)
        {
            if (!eur.HasValue) { EkranOP.Poruka(this, "Izabrana " + vrsta + " nema cenu."); return; }
            PonudaStavkaOP s = StavkaZaPoredjenje();
            if (s == null) { EkranOP.Poruka(this, "U predponudi nema stavke prevoza: prvo izaberite stanice i unesite bruto."); return; }
            valuta = (valuta ?? "").Trim();
            if (valuta.Length > 0 && valuta != "EUR" && !EkranOP.Potvrdi(this, "Izabrana " + vrsta + " je u valuti " + valuta + ", a predponuda u EUR. Primeniti cenu?")) return;
            s.CenaRucna = Math.Round(eur.Value, 2, MidpointRounding.AwayFromZero);
            s.RazlogRucne = razlog;
            izmenjeno = true;
            PrikaziPredlog();
            tabovi.SelectedTab = strPredponuda;
        }

        // ---------- Slične fakture ----------

        private async Task UcitajPartnereFaktura()
        {
            await EkranOP.Ucitaj(this, PonudeFaktureRepo.Partneri, t =>
            {
                punjenje = true;
                try { poljaFakture.IzvorIzbora("PartnerID", t, "Naziv", "ID", true); }
                finally { punjenje = false; }
            });
        }

        // Artikli prevoza čija je ruta iz naziva iste stanice istim redom kao relacija (rute artikala se pamte).
        private List<ArtikalLargo> IstaRelacija(IList<StanicaPonude> rel)
        {
            if (rel.Count < 2) return new List<ArtikalLargo>();
            var rezultat = new List<ArtikalLargo>();
            foreach (ArtikalLargo a in sif.ArtikliPrevoz)
            {
                RutaArtikla r;
                if (!ruteArtikala.TryGetValue(a.Sifra, out r)) ruteArtikala[a.Sifra] = r = FaktureRuta.Razlozi(a, RecnikStanica());
                if (r.Cela && r.Stanice.Select(s => s.ID).SequenceEqual(rel.Select(s => s.ID))) rezultat.Add(a);
            }
            return rezultat;
        }

        // Artikal za relaciju: naziv odgovara relaciji (PonudeArtikal.Nadji), a kad takvog nema, ruta iz naziva ima iste stanice.
        // Kao i Nadji: stanica bez veze sa dbo.stanice ne može za artikal ni Job (odeljak 6 specifikacije), pa tada nema kandidata.
        private List<ArtikalLargo> ArtikliZaRelaciju(IList<StanicaPonude> rel)
        {
            if (rel.Count < 2 || rel.Any(s => !s.IzvorniID.HasValue)) return new List<ArtikalLargo>();
            List<ArtikalLargo> k = PonudeArtikal.Nadji(rel, sif.ArtikliPrevoz);
            return k.Count > 0 ? k : IstaRelacija(rel);
        }

        // Naziv stanice (normalizovan, sa „gr“ i bez) → stanice mreže, za razlaganje naziva artikla na stanice.
        private Dictionary<string, List<StanicaPonude>> RecnikStanica()
        {
            if (recnikStanica == null) recnikStanica = FaktureRuta.Recnik(sif.Stanice);
            return recnikStanica;
        }

        // Mrežni km od stanice do svih stanica, sa kešom (isti keš koristi i najbliža stanica za komercijalni km).
        private Dictionary<int, decimal> MrezaOd(int stanica)
        {
            Dictionary<int, decimal> d;
            if (!obr.Kom.MrezaOd.TryGetValue(stanica, out d)) obr.Kom.MrezaOd[stanica] = d = obr.Mreza.Rastojanja(stanica);
            return d;
        }

        // Ruta iz današnjeg naziva artikla (pun naziv, dodatni naziv ili naziv, odsečen na 35 znakova), sa km prvog pravca;
        // pamti se po nazivima.
        private RutaArtikla Ruta(string nazivArtikla, string naziv = null, string doNaziv = null)
        {
            string kljuc = (nazivArtikla ?? "") + "|" + (naziv ?? "") + "|" + (doNaziv ?? "");
            RutaArtikla r;
            if (rute.TryGetValue(kljuc, out r)) return r;
            r = FaktureRuta.RazloziNajbolje(RecnikStanica(), nazivArtikla, doNaziv, naziv);
            FaktureRuta.Km(r, obr.Mreza, obr.Kom);
            rute[kljuc] = r;
            return r;
        }

        // Partner, datum i NHM traži baza; relaciju (reči naziva artikla i naziva na fakturi), istu rutu kao predponuda
        // i daljinu (km iste osnove kao predponuda, prvi pravac rute) proverava program.
        private async Task TraziFakture()
        {
            if (sif == null || obr == null) return;
            decimal? kmOd, kmDo;
            try
            {
                kmOd = poljaFakture.DecimalIliNull("KmOd", "Daljina od");
                kmDo = poljaFakture.DecimalIliNull("KmDo", "Daljina do");
            }
            catch (FormatException ex) { EkranOP.Greska(this, ex); return; }
            int? partner = poljaFakture.IzabranID("PartnerID");
            DateTime? od = poljaFakture.DatumIliNull("Od"), doDatuma = poljaFakture.DatumIliNull("Do");
            string nhm = poljaFakture.TekstIliNull("NHM");
            HashSet<string> reci = PonudeSlicneRepo.Reci(poljaFakture.TekstIliNull("Relacija"));
            bool bezKm = poljaFakture.Cek("BezKm");
            List<int> istaRuta = null;
            if (poljaFakture.Cek("IstaRelacija"))
            {
                bool dvaPravca;
                List<StanicaPonude> rel = Relacija(out dvaPravca);
                if (rel.Count < 2) { EkranOP.Poruka(this, "Za istu relaciju izaberite stanice predponude (tab Predponuda)."); return; }
                istaRuta = rel.Select(s => s.ID).ToList();
            }
            string osnov = Osnov();
            bool poKm = kmOd.HasValue || kmDo.HasValue;
            int citaj = istaRuta != null || reci.Count > 0 || poKm ? PonudeFaktureRepo.NajviseZaFilter : PonudeFaktureRepo.NajviseRedova;
            await EkranOP.Ucitaj(this, () => PonudeFaktureRepo.Trazi(partner, od, doDatuma, nhm, citaj), r =>
            {
                var t = new DataTable();
                // Masa je količina sa jedinicom mere „T“ (OP_039); obe količine se vide pored nje.
                foreach (var k in new[]
                {
                    Tuple.Create("Faktura", typeof(string)), Tuple.Create("Datum", typeof(DateTime)), Tuple.Create("Partner", typeof(string)),
                    Tuple.Create("Relacija", typeof(string)), Tuple.Create("Na fakturi", typeof(string)), Tuple.Create("Stanice", typeof(string)),
                    Tuple.Create("Km", typeof(decimal)), Tuple.Create("Izvor km", typeof(string)), Tuple.Create("NHM", typeof(string)),
                    Tuple.Create("Količina", typeof(decimal)), Tuple.Create("JM", typeof(string)), Tuple.Create("Količina 2", typeof(decimal)),
                    Tuple.Create("JM 2", typeof(string)), Tuple.Create("Bruto (t)", typeof(decimal)), Tuple.Create("Cena", typeof(decimal)),
                    Tuple.Create("Valuta", typeof(string)), Tuple.Create("ArtikalSifra", typeof(int)), Tuple.Create("PartnerID", typeof(int))
                })
                    t.Columns.Add(k.Item1, k.Item2);
                int ukupnoNadjeno = 0, saRutom = 0;
                var artikli = new HashSet<string>();
                if (r.Tabela.Columns.Contains("Datum"))
                    foreach (DataRow f in r.Tabela.Rows)
                    {
                        string naziv = f.IsNull("NazivArtikla") ? null : Convert.ToString(f["NazivArtikla"]);
                        string naFakturi = f.IsNull("NazivNaFakturi") ? null : Convert.ToString(f["NazivNaFakturi"]);
                        RutaArtikla ruta = Ruta(naziv, Tekst(f, "ArtikalNaziv"), Tekst(f, "ArtikalDoNaziv"));
                        if (artikli.Add(naziv ?? "") && ruta.Cela) saRutom++;
                        if (istaRuta != null && !(ruta.Cela && ruta.Stanice.Select(s => s.ID).SequenceEqual(istaRuta))) continue;
                        if (reci.Count > 0 && !reci.All(PonudeSlicneRepo.Reci((naziv ?? "") + " " + (naFakturi ?? "")).Contains)) continue;
                        decimal? km = osnov == PonudaStavkaOP.OsnovKomercijalni ? ruta.KmKom : ruta.KmMreza;
                        if (km.HasValue) km = Math.Ceiling(km.Value);
                        if (poKm && (km.HasValue ? (kmOd.HasValue && km < kmOd) || (kmDo.HasValue && km > kmDo) : !bezKm)) continue;
                        ukupnoNadjeno++;
                        if (t.Rows.Count >= PonudeFaktureRepo.NajviseRedova) continue;
                        t.Rows.Add(f["Faktura"], f["Datum"], f["Partner"], naziv, naFakturi != null && naFakturi != naziv ? naFakturi : "", ruta.Opis,
                            (object)km ?? DBNull.Value, km.HasValue ? (osnov == PonudaStavkaOP.OsnovKomercijalni ? KmKomercijalno.OpisIzvora(ruta.IzvorKom) : "mrežni") : "",
                            f["NHM"], f["Kolicina"], f["JM"], f["Kolicina2"], f["JM2"], f["Masa"], f["Cena"], f["Valuta"], f["ArtikalSifra"], f["PartnerID"]);
                    }
                tabFakture.DataSource = t;
                tabFakture.Columns["Cena"].DefaultCellStyle.Format = "N2";
                tabFakture.Columns["Km"].DefaultCellStyle.Format = "N0";
                foreach (string k in new[] { "Količina", "Količina 2", "Bruto (t)" }) tabFakture.Columns[k].DefaultCellStyle.Format = "0.###";
                // Mnogo kolona: nazivi dobijaju stalnu širinu (popuna ostatka bi ih skupila), a tabela se pomera vodoravno.
                foreach (var k in new[] { Tuple.Create("Relacija", 280), Tuple.Create("Na fakturi", 200), Tuple.Create("Stanice", 260), Tuple.Create("Partner", 180) })
                {
                    tabFakture.Columns[k.Item1].AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
                    tabFakture.Columns[k.Item1].Width = Saobracaj.Tema.Theme.Dp(k.Item2);
                }
                var tekst = new List<string>();
                if (r.Ukupno == 0)
                    tekst.Add("Pogled faktura je prazan: pustite OP_039_SlicneFakture.sql na bazi u kojoj su dbo.Faktur i dbo.FakturPostav i pošaljite njen izveštaj ako ostane prazan.");
                else
                {
                    tekst.Add("Nađeno: " + ukupnoNadjeno.ToString("N0") + " stavki" + (ukupnoNadjeno > t.Rows.Count ? ", prikazane su najnovije " + t.Rows.Count.ToString("N0") + "; suzite filtere" : "")
                        + (r.Odseceno ? " (pregledano je najnovijih " + r.Tabela.Rows.Count.ToString("N0") + " stavki)" : "") + ".");
                    tekst.Add("U Largu je ukupno " + r.Ukupno.ToString("N0") + " stavki faktura; ruta je prepoznata za " + saRutom + " od " + artikli.Count + " artikala.");
                    if (poKm) tekst.Add("Km je prvi pravac rute (" + CenovnikObracun.OpisOsnove(osnov) + ", kao predponuda); fakture bez km " + (bezKm ? "nisu isključene." : "su isključene."));
                }
                lblFakture.Text = string.Join(" ", tekst);
            });
        }

        // Daljina (km ± tolerancija), NHM i ista relacija iz predponude.
        private void PrenesiUFakture()
        {
            bool dvaPravca;
            List<StanicaPonude> rel = Relacija(out dvaPravca);
            decimal? kmCena = km == null ? null : CenovnikObracun.KmZaCenu(Osnov(), km.Km1, km.Km2, km.Kom1 == null ? null : km.Kom1.Km, km.Kom2 == null ? null : km.Kom2.Km, dvaPravca);
            if (kmCena.HasValue) kmCena = Math.Ceiling(kmCena.Value);
            decimal tolerancija = obr != null ? obr.KmTolerancija(polja.DatumVreme("Datum").Date) : 15;
            poljaFakture.Polje("KmOd").Text = kmCena.HasValue ? Math.Max(0, Math.Floor(kmCena.Value - tolerancija)).ToString("0") : "";
            poljaFakture.Polje("KmDo").Text = kmCena.HasValue ? Math.Ceiling(kmCena.Value + tolerancija).ToString("0") : "";
            poljaFakture.Polje("NHM").Text = NHM() ?? "";
            ((CheckBox)poljaFakture.Polje("IstaRelacija")).Checked = rel.Count >= 2;
            var _ = TraziFakture();
        }

        private void OtvoriFakturu()
        {
            DataRow r = EkranOP.Izabran(tabFakture);
            if (r == null) { EkranOP.Poruka(this, "Izaberite fakturu u listi."); return; }
            string broj = Convert.ToString(r["Faktura"]);
            var _ = EkranOP.Ucitaj(this, () => PonudeFaktureRepo.Stavke(broj), t => PrikaziTabelu("Faktura " + broj, t));
        }

        private void UporediFakturu()
        {
            DataRow r = EkranOP.Izabran(tabFakture);
            if (r == null) { EkranOP.Poruka(this, "Izaberite fakturu u listi."); return; }
            UporediSa("faktura " + r["Faktura"] + " od " + Convert.ToDateTime(r["Datum"]).ToString("dd.MM.yyyy") + ", " + r["Partner"], Convert.ToString(r["Relacija"]),
                Dec(r, "Bruto (t)"), Dec(r, "Km"), r.IsNull("Km") ? "" : " (" + CenovnikObracun.OpisOsnove(Osnov()) + ")",
                Dec(r, "Cena"), Convert.ToString(r["Valuta"]), "faktura");
        }

        private void PrimeniCenuFakture()
        {
            if (!MozeIzmena()) return;
            DataRow r = EkranOP.Izabran(tabFakture);
            if (r == null) { EkranOP.Poruka(this, "Izaberite fakturu u listi."); return; }
            PrimeniCenuIz(Dec(r, "Cena"), Convert.ToString(r["Valuta"]), "po fakturi " + Convert.ToString(r["Faktura"]).Trim() + " (Largo)", "faktura");
        }

        // ---------- Sve ponude ----------

        private async Task PrikaziSve()
        {
            string status = poljaSve.TekstIliNull("Status");
            int? platilac = poljaSve.IzabranID("PlatilacID");
            DateTime? od = poljaSve.DatumIliNull("Od"), doDatuma = poljaSve.DatumIliNull("Do");
            await EkranOP.Ucitaj(this, () => PonudeRepo.Lista(status, platilac, od, doDatuma), t =>
            {
                tabSve.DataSource = t;
                tabSve.Columns["Ukupno EUR"].DefaultCellStyle.Format = "N0";
                tabSve.Columns["Relacija"].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            });
        }

        private int? IzabranaUListi()
        {
            DataRow r = EkranOP.Izabran(tabSve);
            return r == null ? (int?)null : Convert.ToInt32(r["ID"]);
        }

        private void OtvoriIzListe()
        {
            int? id = IzabranaUListi();
            if (!id.HasValue) { EkranOP.Poruka(this, "Izaberite ponudu u listi."); return; }
            var _ = OtvoriPonudu(id.Value);
        }

        private void Otkazi()
        {
            int? id = IzabranaUListi();
            if (!id.HasValue) { EkranOP.Poruka(this, "Izaberite ponudu u listi."); return; }
            if (!EkranOP.Potvrdi(this, "Otkazati Lead " + PonudaOP.BrojZa(id.Value) + "? Otkazan Lead se više ne menja i ne nudi se za Job.")) return;
            bool uspeh = EkranOP.Izvrsi(this, () =>
            {
                PonudaOP p = PonudeRepo.Ucitaj(id.Value);
                if (p.Status == PonudaOP.Upisana) throw new InvalidOperationException("Ponuda upisana u Largo se ne otkazuje ovde.");
                PonudeRepo.Otkazi(id.Value, p.RowVer);
            });
            if (!uspeh) return;
            if (ponuda.ID == id.Value) { var __ = OtvoriPonudu(id.Value, false); }
            var _ = PrikaziSve();
        }

        private void Dogadjaji()
        {
            int? id = IzabranaUListi() ?? (ponuda.ID > 0 ? ponuda.ID : (int?)null);
            if (!id.HasValue) { EkranOP.Poruka(this, "Izaberite ponudu u listi."); return; }
            var _ = EkranOP.Ucitaj(this, () => PonudeRepo.Dogadjaji(id.Value), t => PrikaziTabelu("Događaji, Lead " + PonudaOP.BrojZa(id.Value), t));
        }

        private void frmOPPonude_Load(object sender, EventArgs e)
        {

        }
    }
}
