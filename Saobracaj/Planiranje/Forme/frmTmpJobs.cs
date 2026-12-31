using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Common;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.Forme
{
    // v3.1 (DOPUNA_v3.1_2): pregled poslova koje je agent CimProvera upisao (planiranje.tmpJobs) – ISTI izgled i raspored kao forma JOBS (frmOPJobs):
    // iste padajuće liste sa nazivima; v3.4.0 (P4): bez kartice „Relacija“ – stanice u „Opšti podaci“ (desno), operater, ETA i utovarno mesto u karticama pravca 1 i 2 (levo).
    // Polja su zaključana; v3.2.3 (C2): „Izmeni ručno“ otključava polja posla i grupa, a „Sačuvaj“ upisuje SAMO u planiranje.tmp* (poreklo „Ručno“,
    // ko i kada; agent ručnu vrednost nikad ne prepisuje). Nema brisanja; u OP_Jobs ide samo kroz „Prebaci u JOBS“ (zahtev 005). Prava forma JOBS se ne menja.
    // Podaci agenta (dokumenti, poreklo polja, istorija, referenca, ponuda, verzija, greške, izvor) su na posebnoj kartici „Agent“.
    // Polje koje agent nije pronašao (NULL) ostaje prazno kao na pravoj formi; ispod kartica se u boji prikazuje tekst iz dokumenta.
    public partial class frmTmpJobs : Saobracaj.Tema.BaseForm
    {
        public static string code = "frmTmpJobs";
        public bool Pravo { get; }

        private static readonly Color BojaNepronadjenog = Color.FromArgb(0xC0, 0x50, 0x00);

        private readonly UredjivacReda poljaOpste = new UredjivacReda("Opšti podaci");
        // v3.4.0 (P4): kartica „Relacija“ je ukinuta – stanice su u „Opšti podaci“, operater i utovarno mesto u kartici pravca
        private readonly UredjivacReda poljaRoba1 = new UredjivacReda("Podaci o robi · pravac 1");
        private readonly UredjivacReda poljaRoba2 = new UredjivacReda("Podaci o robi · pravac 2");
        private readonly DataGridView tabJobs = EkranOP.NovaTabela();
        private readonly DataGridView tabDokumenti = EkranOP.NovaTabela("ID");
        private readonly DataGridView tabPoreklo = EkranOP.NovaTabela();
        private readonly DataGridView tabIstorija = EkranOP.NovaTabela();
        private readonly DataGridView tabAgent = EkranOP.NovaTabela();
        // v3.8.4 (B8, OP_945): bezbednosni listovi (SDS) – roba stigao / nedostaje i primljeni listovi
        private readonly DataGridView tabSds = EkranOP.NovaTabela();
        private readonly bool imaSds;
        private readonly TextBox txtNapomena = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, BackColor = Color.White };
        private readonly Label lblNepronadjeno = new Label { AutoSize = false };
        private readonly DateTimePicker dtOd = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "dd.MM.yyyy" };
        private readonly DateTimePicker dtDo = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "dd.MM.yyyy" };
        private readonly TextBox txtTrazi = new TextBox();
        private readonly ComboBox cboIzvor = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly CheckBox chkPrazni = new CheckBox { Text = "Samo sa praznim partnerom ili stanicom" };
        // v3.3.11 (K3): poslovi iz najave koji čekaju dokumentaciju (NAJAVLJENO) i prelaz na posao kome je izabrani posao pripojen
        private readonly CheckBox chkCeka = new CheckBox { Text = "Čeka dokumentaciju (iz najave ili ručno unet)", AutoSize = true };
        private readonly Button btnPripojenPoslu = new Button { Text = "Otvori posao kome je pripojen", Visible = false, AutoSize = true };
        private int? pripojenPoslu;
        private static readonly Color BojaNajavljenog = Color.FromArgb(0xE3, 0xF0, 0xFF);
        private readonly Label lblStanje = new Label();
        private bool punjenje;
        private int? prikazanPosao;

        // v3.2.3 (C2): ručni unos – samo u planiranje.tmp* (poreklo „Ručno“, ko i kada); agent ručnu vrednost nikad ne prepisuje
        private readonly Button btnIzmeni = new Button { Text = "Izmeni ručno" };
        private readonly Button btnSacuvaj = new Button { Text = "Sačuvaj ručne izmene" };
        private readonly Button btnOdustani = new Button { Text = "Odustani" };
        private readonly Label lblRucno = new Label { AutoSize = false };
        private static readonly Color BojaRucnog = Color.FromArgb(0xD6, 0xE8, 0xFF);
        private readonly ToolTip savet = new ToolTip();
        private bool uredjuje;
        // v3.8.2 (APP1, korisnik 24.12. 17:28): posao unet od nule – red u bazi nastaje tek na „Sačuvaj“
        private readonly Button btnNovi = new Button { Text = "Novi posao" };
        private bool novi;
        private static readonly Color BojaRucnoUnetog = Color.FromArgb(0xE4, 0xF6, 0xE4);
        private DataRow prikazanRed;
        private readonly Dictionary<Control, Color> bojeOkvira = new Dictionary<Control, Color>();

        // „Prebaci u JOBS“ (zahtev 005, ranije „Prebaci u najavu“): vidi ga samo korisnik koji sme da unosi najave (frmNajava: Upis i Izmena)
        private readonly Button btnNajava = new Button { Text = "Prebaci u JOBS" };
        private readonly Button btnOtvoriNajavu = new Button { Text = "Otvori najavu" };
        private readonly Label lblNajava = new Label();
        private readonly bool smeNajavu;
        private int? prebacenaNajava;
        private int? prebaceniJobs;

        // PROMPT_PrebaciUNajavu_teretnica: teretnica prebačena zajedno sa najavom (dbo.Teretnica) – dugme „Otvori teretnicu N“ i oznaka promene posle prebacivanja
        private readonly Button btnOtvoriTeretnicuNajave = new Button { Text = "Otvori teretnicu najave" };
        private int? prebacenaTeretnica;
        private static readonly Color BojaTeretnicePosle = Color.FromArgb(0xB0, 0x30, 0x00);

        // v3.3.1 (F): pošiljalac i primalac po grupi (OP_928) – polja i kolone samo kada kolone postoje
        private readonly bool imaPartnere;

        // v3.3.6 (M, O – OP_929): oznaka „ažurirano posle najave“ + „Najava usklađena“; napomena korisnika po pravcu
        private readonly bool imaOp929;
        private readonly Button btnUskladjena = new Button { Text = "Najava usklađena" };
        private string posleNajaveOpis;
        private static readonly Color BojaPosleNajave = Color.FromArgb(0xFF, 0xF4, 0xC8);

        public frmTmpJobs()
        {
            InitializeComponent();
            try { imaPartnere = TmpCimRepo.ImaPartnereGrupa(); } catch (Exception) { imaPartnere = false; }
            try { imaOp929 = TmpCimRepo.ImaOp929(); } catch (Exception) { imaOp929 = false; }
            try { imaSds = TmpCimRepo.ImaOp945(); } catch (Exception) { imaSds = false; }
            PrimeniNoviIzgled();
            Pravo = PraviloPristupa.Proveri(code);
            try { smeNajavu = Pravo && TmpNajavaRepo.MozeDaUnosiNajave(); } catch (Exception) { smeNajavu = false; }
            btnNajava.Visible = smeNajavu;
            btnOtvoriNajavu.Visible = false;
            btnOtvoriTeretnicuNajave.Visible = false;
        }

        // Zahtev 006: kartica „CIM poslovi“ na modulu Priprema otvara formu sa filterom (svi datumi upisa); kvačica ga uklanja.
        private readonly CheckBox chkKartica = new CheckBox { AutoSize = true, Visible = false };
        private FilterCimPoslova filterKartice = FilterCimPoslova.Svi;

        internal frmTmpJobs(FilterCimPoslova filter) : this()
        {
            if (filter == FilterCimPoslova.Svi) return;
            filterKartice = filter;
            dtOd.Value = new DateTime(2020, 1, 1);
            dtDo.Value = DateTime.Today;
            chkKartica.Text = KarticePripreme.Natpis(filter);
            chkKartica.Checked = chkKartica.Visible = true;
            chkKartica.CheckedChanged += (s, e) => { var _ = Osvezi(); };
        }

        private IEnumerable<UredjivacReda> SvaPolja { get { return new[] { poljaOpste, poljaRoba1, poljaRoba2 }; } }

        private string Izvor => cboIzvor.SelectedIndex <= 0 ? null : Convert.ToString(cboIzvor.SelectedItem);

        private async Task UcitajSifarnike()
        {
            await EkranOP.Ucitaj(this, TmpCimRepo.Sifarnici, d =>
            {
                poljaOpste.IzvorIzbora("PlatilacID", d.Partneri, "Naziv", "ID", true);
                poljaOpste.IzvorIzbora("OrganizatorID", d.Partneri, "Naziv", "ID", true);
                poljaOpste.IzvorIzbora("TipPrevozaID", d.TipoviPrevoza, "Naziv", "ID", true);
                poljaOpste.IzvorIzbora("OtpravnaID", d.Stanice, "Naziv", "ID", true);
                poljaOpste.IzvorIzbora("UputnaID", d.Stanice, "Naziv", "ID", true);
                poljaOpste.IzvorIzbora("Status", d.Statusi, "Naziv", "ID", true);
                poljaRoba1.IzvorIzbora("PreuzimaOdID", d.Prevoznici, "Naziv", "ID", true);
                poljaRoba2.IzvorIzbora("PredajeOperateruID", d.Partneri, "Naziv", "ID", true);
                poljaRoba1.IzvorIzbora("PredajeOperateruID", d.Partneri, "Naziv", "ID", true);
                poljaOpste.IzvorIzbora("Stanica1ID", d.Stanice, "Naziv", "ID", true);
                poljaOpste.IzvorIzbora("Stanica2ID", d.Stanice, "Naziv", "ID", true);
                poljaOpste.IzvorIzbora("Stanica3ID", d.Stanice, "Naziv", "ID", true);
                // v3.3.14.1 (B3): utovarno mesto po pravcu – isti šifarnik stanica (zasebna kopija liste, da izbor ne pomera druga polja)
                if (imaUm)
                {
                    poljaRoba1.IzvorIzbora("UtovarnoMesto1ID", d.Stanice.Copy(), "Naziv", "ID", true);
                    poljaRoba2.IzvorIzbora("UtovarnoMesto2ID", d.Stanice.Copy(), "Naziv", "ID", true);
                }
                poljaRoba1.IzvorIzbora("NHM1", d.NHM, "Naziv", "ID", true);
                poljaRoba2.IzvorIzbora("NHM2", d.NHM, "Naziv", "ID", true);
                poljaRoba1.IzvorIzbora("SerijaKola1", d.SerijeKola, "Naziv", "ID", true);
                poljaRoba2.IzvorIzbora("SerijaKola2", d.SerijeKola, "Naziv", "ID", true);
                if (imaPartnere)
                {
                    poljaRoba1.IzvorIzbora("PosiljalacID1", d.Partneri, "Naziv", "ID", true);
                    poljaRoba1.IzvorIzbora("PrimalacID1", d.Partneri, "Naziv", "ID", true);
                    poljaRoba2.IzvorIzbora("PosiljalacID2", d.Partneri, "Naziv", "ID", true);
                    poljaRoba2.IzvorIzbora("PrimalacID2", d.Partneri, "Naziv", "ID", true);
                }
                foreach (UredjivacReda p in SvaPolja) p.Isprazni();
                var _ = Osvezi();
            });
        }

        private async Task Osvezi()
        {
            DateTime od = dtOd.Value, doDana = dtDo.Value;
            string tekst = txtTrazi.Text, izvor = Izvor;
            bool prazni = chkPrazni.Checked, ceka = chkCeka.Checked;
            int? bio = prikazanPosao;
            var filter = chkKartica.Checked ? filterKartice : FilterCimPoslova.Svi;
            await EkranOP.Ucitaj(this, () => TmpCimRepo.ListaJobs(od, doDana, tekst, prazni, izvor, ceka, filter), t =>
            {
                punjenje = true;
                tabJobs.DataSource = t;
                punjenje = false;
                lblStanje.Text = "Poslova: " + t.Rows.Count + (izvor != null ? " · izvor " + izvor : "") + (t.Rows.Count == 0 ? " – agent u izabranom periodu nije upisao nijedan posao." : "");
                if (bio.HasValue)
                    foreach (DataGridViewRow r in tabJobs.Rows)
                        if (Convert.ToInt32(r.Cells["Sifra"].Value) == bio.Value) { tabJobs.CurrentCell = r.Cells["Sifra"]; r.Selected = true; return; }
                if (t.Rows.Count == 0) Prikazi(null);
            });
        }

        private void IzabranPosao()
        {
            if (punjenje) return;
            DataRow r = EkranOP.Izabran(tabJobs);
            if (r == null) return;
            // v3.3.11 (K3): pripojen posao – dugme vodi na posao kome je pripojen (PripojenPoslu)
            pripojenPoslu = r.Table.Columns.Contains("PripojenSifra") && r["PripojenSifra"] != DBNull.Value ? Convert.ToInt32(r["PripojenSifra"]) : (int?)null;
            btnPripojenPoslu.Visible = pripojenPoslu.HasValue;
            if (pripojenPoslu.HasValue) btnPripojenPoslu.Text = "Otvori posao " + pripojenPoslu.Value + " (pripojen mu je)";
            Prikazi(Convert.ToInt32(r["Sifra"]));
        }

        // v3.3.11 (K3): izabere posao kome je izabrani posao pripojen; ako nije u listi (drugi period ili filter), traži ga po šifri
        private void OtvoriPripojenPosao()
        {
            if (pripojenPoslu.HasValue) OtvoriPosao(pripojenPoslu.Value);
        }

        private void OtvoriPosao(int cilj)
        {
            foreach (DataGridViewRow r in tabJobs.Rows)
                if (Convert.ToInt32(r.Cells["Sifra"].Value) == cilj) { tabJobs.CurrentCell = r.Cells["Sifra"]; r.Selected = true; return; }
            dtOd.Value = new DateTime(2020, 1, 1);
            chkPrazni.Checked = false; chkCeka.Checked = false;
            prikazanPosao = cilj;
            txtTrazi.Text = cilj.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var _ = Osvezi();
        }

        private void Prikazi(int? id)
        {
            if (novi) return;   // v3.8.2: „Osveži“ i filteri liste ne smeju da obrišu započet unos novog posla
            prikazanPosao = id;
            if (!id.HasValue)
            {
                prikazanRed = null;
                foreach (UredjivacReda p in SvaPolja) p.Isprazni();
                FormatETD();
                OznaciRucna(new DataTable { Columns = { "Kolona", "Izmenio", "Izmenjeno" } });
                txtNapomena.Text = ""; lblNepronadjeno.Text = "";
                tabDokumenti.DataSource = null; tabPoreklo.DataSource = null; tabIstorija.DataSource = null; tabAgent.DataSource = null; tabSds.DataSource = null;
                PrikaziNajave(new Dictionary<int, int>(), null);
                PrikaziPosleNajave(null);
                PrikaziTeretniceNajave(null);
                return;
            }
            int posao = id.Value;
            var _ = EkranOP.Ucitaj(this, () => new
            {
                Red = TmpCimRepo.Jedan(posao),
                Nep = TmpCimRepo.TekstNepronadjenih(posao),
                Dok = TmpCimRepo.Dokumenti(posao),
                Por = TmpCimRepo.PorekloPolja(posao),
                Ist = TmpCimRepo.Istorija(posao),
                Agt = TmpCimRepo.PodaciAgenta(posao),
                Sds = imaSds ? TmpCimRepo.SdsSpisak(posao) : null,
                Ruc = TmpCimRepo.RucnaPolja(posao),
                Naj = TmpNajavaRepo.Prebaceno(posao),
                Jobs = CimUJobsRepo.OpJobs(posao),
                Pn = TmpCimRepo.PosleNajave(posao),
                Ter = TmpNajavaRepo.Teretnice(posao),
            }, d =>
            {
                if (prikazanPosao != posao || novi) return;   // korisnik je u međuvremenu izabrao drugi posao ili unosi nov
                if (d.Red == null) { EkranOP.Poruka(this, "Posao " + posao + " više ne postoji."); return; }
                prikazanRed = d.Red;
                ObezbediSeriju(poljaRoba1, "SerijaKola1", d.Red);
                ObezbediSeriju(poljaRoba2, "SerijaKola2", d.Red);
                // v3.2.3 (C1): upisana šifra koje nema u listi (npr. stanica označena kao duplikat) se prikazuje, ne izgleda kao prazno polje
                foreach (UredjivacReda u in SvaPolja)
                    foreach (string k in TmpCimRepo.RucneKolone)
                        ObezbediIzbor(u, k, d.Red);
                foreach (UredjivacReda p in SvaPolja) p.Popuni(d.Red);
                // v3.8.2 (B12, 9431/9432): posao bez grupe 2 (tranzit, domaći) – pravac 2 ostaje prazan; „Predaje operateru“ se vidi i menja na pravcu 1
                bezPravca2 = d.Red.Table.Columns.Contains("StanjeGrupe2") && Convert.ToString(d.Red["StanjeGrupe2"]) == "NIJE_POTREBNA";
                Isprazni((bezPravca2 ? poljaRoba2 : poljaRoba1).Polje("PredajeOperateruID"));
                FormatETD();
                OznaciNepronadjeno(d.Nep);
                OznaciRucna(d.Ruc);
                txtNapomena.Text = (d.Red.IsNull("Napomena") ? "" : Convert.ToString(d.Red["Napomena"])).Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
                tabDokumenti.DataSource = d.Dok;
                tabPoreklo.DataSource = d.Por;
                tabIstorija.DataSource = d.Ist;
                tabAgent.DataSource = d.Agt;
                tabSds.DataSource = d.Sds;
                PrikaziNajave(d.Naj, d.Jobs);
                PrikaziPosleNajave(d.Pn);
                PrikaziTeretniceNajave(d.Ter);
            });
        }

        // PROMPT_PrebaciUNajavu_teretnica: prebačene teretnice (grupa → dbo.Teretnica) i oznaka „TERETNICA PROMENJENA POSLE PREBACIVANJA“ (agent je
        // zamenio ili izmenio tmp teretnicu, ili je grupa dobila novu) – dbo teretnica se ne menja automatski, korisnik je usklađuje ručno na frmTeretnica
        private void PrikaziTeretniceNajave(StanjeTeretnica st)
        {
            var preb = st == null ? new List<KeyValuePair<int, int>>() : st.Prebacene;
            prebacenaTeretnica = preb.Count > 0 ? preb.Last().Value : (int?)null;
            btnOtvoriTeretnicuNajave.Visible = prebacenaTeretnica.HasValue;
            btnOtvoriTeretnicuNajave.Text = prebacenaTeretnica.HasValue ? "Otvori teretnicu " + prebacenaTeretnica.Value : "Otvori teretnicu najave";
            if (preb.Count > 0)
                lblNajava.Text = (lblNajava.Text.Length > 0 ? lblNajava.Text + " · " : "") + "teretnica: " + string.Join(", ", preb.Select(x => "grupa " + x.Key + " → " + x.Value));
            bool promena = st != null && st.Promene.Count > 0;
            if (promena)
                lblNajava.Text = (lblNajava.Text.Length > 0 ? lblNajava.Text + " · " : "") + "TERETNICA PROMENJENA POSLE PREBACIVANJA: " + string.Join("; ", st.Promene) + " – uskladite ručno na formi Teretnica";
            lblNajava.ForeColor = promena ? BojaTeretnicePosle : Saobracaj.Tema.Theme.TekstSporedni;
        }

        // isto kao „Izmeni“ na frmTeretnicePregled: frmTeretnica sa šifrom teretnice
        internal static void OtvoriTeretnicuNajave(int id)
        {
            new Saobracaj.Dokumenta.frmTeretnica(id.ToString(System.Globalization.CultureInfo.InvariantCulture), PlaniranjeDb.Korisnik).Show();
        }

        // v3.3.6 (M): grupa ažurirana posle prebacivanja u najavu – oznaka uz „već prebačeno“ i dugme „Najava usklađena“ (izmene su na kartici Istorija: „POSLE_NAJAVE“)
        private void PrikaziPosleNajave(DataRow pn)
        {
            var delovi = new List<string>();
            if (pn != null)
                for (int g = 1; g <= 2; g++)
                {
                    string k = "IzmenjenoPosleNajave" + g;
                    if (pn.IsNull(k)) continue;
                    delovi.Add("grupa " + g + (pn.IsNull("NajavaID" + g) ? "" : " (najava " + Convert.ToString(pn["NajavaID" + g]) + ")") + " " + Convert.ToDateTime(pn[k]).ToString("dd.MM.yyyy HH:mm"));
                }
            posleNajaveOpis = delovi.Count == 0 ? null : string.Join(", ", delovi);
            btnUskladjena.Visible = posleNajaveOpis != null && Pravo;
            if (posleNajaveOpis != null)
                lblNajava.Text = (lblNajava.Text.Length > 0 ? lblNajava.Text + " · " : "") + "AŽURIRANO POSLE NAJAVE: " + posleNajaveOpis + " – izmene na kartici Istorija (POSLE_NAJAVE)";
        }

        private void NajavaUskladjena()
        {
            int? id = prikazanPosao;
            if (!id.HasValue || posleNajaveOpis == null) return;
            if (!EkranOP.Potvrdi(this, "Potvrđujete da je najava usklađena sa izmenama posla " + id.Value + " (" + posleNajaveOpis + ")?\n\nOznaka se briše; najava se ne menja automatski.")) return;
            string bilo = posleNajaveOpis;
            if (!EkranOP.Izvrsi(this, () => TmpCimRepo.NajavaUskladjena(id.Value, bilo))) return;
            Prikazi(id.Value);
            var _ = Osvezi();
        }

        // „već prebačeno: najava <ID>“ / „prebačeno u JOBS <ID>“ i dugme „Otvori najavu“ / „Otvori JOBS“ za izabrani posao.
        // Zahtev 005 (O13 = B): broj JOBS-a je i u NajavaID1/2 prebačene grupe – grupa sa tim brojem je u JOBS-u, ne u najavi.
        private void PrikaziNajave(Dictionary<int, int> naj, int? opJobs)
        {
            prebaceniJobs = opJobs;
            var najave = naj.Where(x => !opJobs.HasValue || x.Value != opJobs.Value).OrderBy(x => x.Key).ToList();
            var uJobsu = naj.Where(x => opJobs.HasValue && x.Value == opJobs.Value).OrderBy(x => x.Key).Select(x => x.Key).ToList();
            prebacenaNajava = najave.Count > 0 ? najave.Last().Value : (int?)null;
            var delovi = new List<string>();
            if (najave.Count > 0) delovi.Add("već prebačeno: " + string.Join(", ", najave.Select(x => "grupa " + x.Key + " → najava " + x.Value)));
            if (opJobs.HasValue) delovi.Add("prebačeno u JOBS " + opJobs.Value + (uJobsu.Count > 0 ? " (grupa " + string.Join(" i ", uJobsu) + ")" : ""));
            lblNajava.Text = string.Join(" · ", delovi);
            btnOtvoriNajavu.Visible = prebacenaNajava.HasValue || opJobs.HasValue;
            btnOtvoriNajavu.Text = opJobs.HasValue ? "Otvori JOBS " + opJobs.Value : prebacenaNajava.HasValue ? "Otvori najavu " + prebacenaNajava.Value : "Otvori najavu";
        }

        private void OtvoriNajavuIliJobs()
        {
            if (prebaceniJobs.HasValue)
            {
                var f = frmOPJobs.ZaPosao(prebaceniJobs.Value);
                if (f.Pravo) f.Show(); else { f.Dispose(); EkranOP.Poruka(this, "Nemate pravo na ekran JOBS."); }
            }
            else if (prebacenaNajava.HasValue) OtvoriNajavu(prebacenaNajava.Value);
        }

        // „Prebaci u JOBS“ (zahtev 005; ranije „Prebaci u najavu“): jedan JOBS za posao, teretnice sa brojem JOBS-a (CimUJobsTok)
        private void PrebaciUJobs()
        {
            if (!smeNajavu) { EkranOP.Poruka(this, "Nemate pravo da prebacujete poslove (isto pravo kao unos najava: forma frmNajava, Upis i Izmena)."); return; }
            if (uredjuje) { EkranOP.Poruka(this, "Prvo sačuvajte ili odustanite od ručnih izmena."); return; }
            int? id = prikazanPosao;
            if (!id.HasValue) { EkranOP.Poruka(this, "Izaberite posao."); return; }
            int posao = id.Value;
            CimUJobsTok.PrebaciPosao(this, posao, () => { Prikazi(posao); var _ = Osvezi(); });
        }

        // isto kao „Otvori najavu“ na centralnoj tabli (frmCentralnaTablaCpajal): frmNajava sa šifrom najave
        internal static void OtvoriNajavu(int id)
        {
            new Saobracaj.Dokumenta.frmNajava(id.ToString(System.Globalization.CultureInfo.InvariantCulture)).Show();
        }

        // Natpisi polja forme JOBS po kolonama – za red „nije pronađeno u šifarniku“ ispod kartica.
        private static readonly Dictionary<string, string> Natpisi = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["PlatilacID"] = "Platilac", ["OrganizatorID"] = "Organizator", ["OtpravnaID"] = "Otpravna", ["UputnaID"] = "Uputna",
            ["PreuzimaOdID"] = "Preuzima od operatera", ["PredajeOperateruID"] = "Predaje operateru", ["Stanica1ID"] = "Stanica preuzimanja (1)",
            ["Stanica2ID"] = "Stanica utovara/istovara (2)", ["Stanica3ID"] = "Stanica predaje (3)", ["NHM1"] = "NHM 1", ["NHM2"] = "NHM 2",
            // v3.3.1 (F2): pošiljalac i primalac po grupi (OP_928)
            ["PosiljalacID1"] = "Pošiljalac 1", ["PrimalacID1"] = "Primalac 1", ["PosiljalacID2"] = "Pošiljalac 2", ["PrimalacID2"] = "Primalac 2",
            // v3.3.6 (O): napomena korisnika po pravcu
            ["NapomenaKorisnika1"] = "Napomena – dolazak (1)", ["NapomenaKorisnika2"] = "Napomena – odlazak (2)",
            // v3.3.7 (K2): ETA po pravcu (OP_931)
            ["ETA1"] = "ETA – dolazak", ["ETA2"] = "ETA – odlazak",
            // v3.3.14.1 (B3): utovarno mesto po pravcu (OP_932)
            ["UtovarnoMesto1ID"] = "Utovarno mesto – dolazak (1)", ["UtovarnoMesto2ID"] = "Utovarno mesto – odlazak (2)",
            ["UtovarnoMesto1Tekst"] = "Utovarno mesto 1 – van šifarnika", ["UtovarnoMesto2Tekst"] = "Utovarno mesto 2 – van šifarnika",
        };

        // Prazno polje (agent nije pronašao šifru) ostaje prazno; tekst iz dokumenta se prikazuje u boji ispod kartica i polje dobija istu boju okvira.
        private void OznaciNepronadjeno(DataTable t)
        {
            var delovi = new List<string>();
            foreach (UredjivacReda u in SvaPolja)
                foreach (string k in Natpisi.Keys)
                {
                    Control c;
                    try { c = u.Polje(k); } catch (KeyNotFoundException) { continue; }
                    c.BackColor = SystemColors.Window;
                }
            foreach (DataRow r in t.Rows)
            {
                string k = Convert.ToString(r["Kolona"]);
                if (!Natpisi.ContainsKey(k)) continue;
                delovi.Add(Natpisi[k] + ": „" + Convert.ToString(r["TekstIzDokumenta"]).Replace("\n", " ").Trim() + "“");
                foreach (UredjivacReda u in SvaPolja)
                {
                    try { u.Polje(k).BackColor = Color.FromArgb(0xFF, 0xF0, 0xE0); } catch (KeyNotFoundException) { }
                }
            }
            lblNepronadjeno.Text = delovi.Count == 0 ? "" : "Nije pronađeno u šifarniku (tekst iz dokumenta): " + string.Join(" · ", delovi);
        }

        // Serija koje nema u dbo.VagoniSerije – dodaje se u listu (kao na formi JOBS), da se vidi šta je agent upisao.
        private static void ObezbediSeriju(UredjivacReda u, string kolona, DataRow red)
        {
            if (!red.Table.Columns.Contains(kolona) || red.IsNull(kolona)) return;
            string s = Convert.ToString(red[kolona]).Trim();
            var t = ((ComboBox)u.Polje(kolona)).DataSource as DataTable;
            if (s.Length == 0 || t == null || t.Rows.Cast<DataRow>().Any(r => string.Equals(Convert.ToString(r["ID"]).Trim(), s, StringComparison.OrdinalIgnoreCase))) return;
            t.Rows.Add(s, s);
        }

        // v3.2.3 (C1): šifra iz posla koje nema u padajućoj listi se dodaje („ID n – nije u listi“) – polje sa vrednošću nikad ne izgleda prazno
        // i ručni unos je ne briše
        private static void ObezbediIzbor(UredjivacReda u, string kolona, DataRow red)
        {
            Control c;
            try { c = u.Polje(kolona); } catch (KeyNotFoundException) { return; }
            var k = c as ComboBox;
            if (k == null || !red.Table.Columns.Contains(kolona) || red.IsNull(kolona)) return;
            var t = k.DataSource as DataTable;
            if (t == null || !t.Columns.Contains("ID")) return;
            string v = Convert.ToString(red[kolona]).Trim();
            if (t.Rows.Cast<DataRow>().Any(r => !r.IsNull("ID") && string.Equals(Convert.ToString(r["ID"]).Trim(), v, StringComparison.OrdinalIgnoreCase))) return;
            DataRow n = t.NewRow();
            n["ID"] = t.Columns["ID"].DataType == typeof(string) ? (object)v : Convert.ChangeType(red[kolona], t.Columns["ID"].DataType);
            n[k.DisplayMember] = "ID " + v + " – nije u listi";
            t.Rows.Add(n);
        }

        // v3.2.3 (C1): ETD koji agent nije pročitao je prazan (ne današnji datum)
        private void FormatETD()
        {
            // v3.3.7 (K2): i ETA1 / ETA2 (pravac 1 / 2); ETD nije na formi kada postoje ETA1/ETA2
            foreach (var (u, k) in new[] { (poljaOpste, "ETD"), (poljaRoba1, "ETA1"), (poljaRoba2, "ETA2") })
            {
                DateTimePicker d = null;
                try { d = u.Polje(k) as DateTimePicker; } catch (KeyNotFoundException) { }
                if (d != null) d.CustomFormat = d.Checked ? "dd.MM.yyyy HH:mm" : " ";
            }
        }

        // v3.2.3 (C2): ručno uneta polja – okvir u boji, savet „ručno: ko, kada“ i red ispod kartica; podatak je isti kao na pravoj formi
        private void OznaciRucna(DataTable rucna)
        {
            foreach (var kv in bojeOkvira) kv.Key.BackColor = kv.Value;
            bojeOkvira.Clear();
            var delovi = new List<string>();
            foreach (DataRow r in rucna.Rows)
            {
                string k = Convert.ToString(r["Kolona"]);
                string ko = r.IsNull("Izmenio") ? "" : Convert.ToString(r["Izmenio"]);
                string kada = r.IsNull("Izmenjeno") ? "" : Convert.ToDateTime(r["Izmenjeno"]).ToString("dd.MM.yyyy HH:mm");
                foreach (UredjivacReda u in SvaPolja)
                {
                    Control c;
                    try { c = u.Polje(k); } catch (KeyNotFoundException) { continue; }
                    Control okvir = c.Parent ?? c;
                    if (!bojeOkvira.ContainsKey(okvir)) bojeOkvira[okvir] = okvir.BackColor;
                    okvir.BackColor = BojaRucnog;
                    if (c is TextBox) { if (!bojeOkvira.ContainsKey(c)) bojeOkvira[c] = c.BackColor; c.BackColor = BojaRucnog; }
                    savet.SetToolTip(c, "Ručno uneto" + (ko.Length > 0 ? ": " + ko : "") + (kada.Length > 0 ? ", " + kada : ""));
                }
                delovi.Add((Natpisi.ContainsKey(k) ? Natpisi[k] : k) + (ko.Length > 0 ? " (" + ko + (kada.Length > 0 ? ", " + kada : "") + ")" : ""));
            }
            lblRucno.Text = delovi.Count == 0 ? "" : "Ručno uneto (agent ne menja): " + string.Join(" · ", delovi);
        }

        // v3.8.2 (B12): izabran posao nema grupu 2 (StanjeGrupe2 = NIJE_POTREBNA)
        private bool bezPravca2;
        private static void Isprazni(Control c) { var k = c as ComboBox; if (k != null) k.SelectedIndex = k.Items.Count > 0 ? 0 : -1; }

        private void UrediMod(bool da)
        {
            uredjuje = da;
            Otkljucaj(poljaOpste, da, KoloneOpste);
            Otkljucaj(poljaRoba1, da, KoloneRobe(1));
            Otkljucaj(poljaRoba2, da && (novi || !bezPravca2), KoloneRobe(2));
            Otkljucaj(poljaRoba1, da && !novi && bezPravca2, "PredajeOperateruID");
            ((TextBox)poljaOpste.Polje("Referenca")).ReadOnly = !(da && novi);
            btnIzmeni.Visible = btnNovi.Visible = !da;
            btnSacuvaj.Text = novi ? "Sačuvaj nov posao" : "Sačuvaj ručne izmene";
            btnSacuvaj.Visible = btnOdustani.Visible = da;
            tabJobs.Enabled = !da;
        }

        private void PocniIzmenu()
        {
            if (!prikazanPosao.HasValue || prikazanRed == null) { EkranOP.Poruka(this, "Izaberite posao."); return; }
            bool moze = false;
            if (!EkranOP.Izvrsi(this, () => moze = TmpCimRepo.RucniUnosMoguc())) return;
            if (!moze) { EkranOP.Poruka(this, "Ručni unos traži skriptu OP_925_tmp_Prilozi_Rucno.sql (kolona Izmenio i razlog istorije RUCNO) – javite administratoru baze."); return; }
            UrediMod(true);
        }

        // v3.8.2 (APP1): prazna i otključana ista polja kao „Izmeni ručno“; „Odustani“ ne ostavlja ništa u bazi
        private void PocniNovi()
        {
            bool moze = false;
            if (uredjuje || !EkranOP.Izvrsi(this, () => moze = TmpCimRepo.RucniUnosMoguc())) return;
            if (!moze) { EkranOP.Poruka(this, "Ručni unos traži skriptu OP_925_tmp_Prilozi_Rucno.sql – javite administratoru baze."); return; }
            novi = true;
            foreach (UredjivacReda p in SvaPolja) p.Isprazni();
            FormatETD();
            OznaciRucna(new DataTable { Columns = { "Kolona", "Izmenio", "Izmenjeno" } });
            OznaciNepronadjeno(new DataTable { Columns = { "Kolona", "TekstIzDokumenta" } });
            txtNapomena.Text = "";
            lblRucno.Text = "Nov posao – unesite stanicu 2 i bar jednu granicu (stanica 1 ili 3); tranzit: stanice 1 i 3. Ostalo dopunjuje agent kada stigne dokumentacija.";
            UrediMod(true);
        }

        private void SacuvajNovi()
        {
            var v = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            var greske = new List<string>();
            foreach (string k in TmpCimRepo.RucneKolone.Concat(new[] { "Referenca" }))
            {
                if (!ProcitajPolje(k, out object x, out string g)) { if (g != null) greske.Add(g); continue; }
                if (x != null) v[k] = x;
            }
            foreach (string k in Saobracaj.Common.TmpJobsUpiti.KoloneNapomeneKorisnika)
                if (v.ContainsKey(k) && v[k] is string sn && sn.Length > Saobracaj.Common.TmpJobsUpiti.NajduzaNapomenaKorisnika)
                    greske.Add(Natpisi[k] + ": najviše " + Saobracaj.Common.TmpJobsUpiti.NajduzaNapomenaKorisnika + " znakova (uneto " + sn.Length + ")");
            foreach (string k in new[] { "Referenca", "RIDBroj1", "RIDBroj2", "OMBroj1", "OMBroj2" })
                if (v.ContainsKey(k) && Convert.ToString(v[k]).Length > 100) greske.Add(k + ": najviše 100 znakova");
            foreach (string k in new[] { "UtovarnoMesto1Tekst", "UtovarnoMesto2Tekst" })
                if (v.ContainsKey(k) && Convert.ToString(v[k]).Length > 200) greske.Add(Natpisi[k] + ": najviše 200 znakova");
            Saobracaj.Common.TmpJobsNovi.Odluka o = null;
            DataTable slicni = null;
            if (greske.Count == 0 && !EkranOP.Izvrsi(this, () => { o = TmpCimRepo.OdlukaNovog(v); if (o.Greske.Count == 0) slicni = TmpCimRepo.SlicniPoslovi(v); })) return;
            if (o != null) greske.AddRange(o.Greske);
            if (greske.Count > 0) { EkranOP.Poruka(this, "Nije sačuvano:\n" + string.Join("\n", greske)); return; }
            if (slicni.Rows.Count > 0)
            {
                int? otvori; bool ipak = PotvrdiSlicne(slicni, out otvori);
                if (otvori.HasValue) { novi = false; UrediMod(false); OtvoriPosao(otvori.Value); return; }
                if (!ipak) return;
            }
            int id = 0;
            if (!EkranOP.Izvrsi(this, () => id = TmpCimRepo.SacuvajNovi(v, o))) return;
            novi = false;
            UrediMod(false);
            EkranOP.Poruka(this, "Posao " + id + " je sačuvan (ručno unet – čeka dokumentaciju). Agent ga dopunjuje kada stigne dokument istog voza.");
            if (txtTrazi.Text.Trim().Length > 0 || chkPrazni.Checked || dtOd.Value.Date > DateTime.Today || cboIzvor.SelectedIndex > 1) { OtvoriPosao(id); return; }
            if (dtDo.Value.Date < DateTime.Today) dtDo.Value = DateTime.Today;
            prikazanPosao = id;
            var _ = Osvezi();
        }

        // Slični aktivni poslovi (ista relacija i smer ±3 dana ili ista referenca): „Otvori postojeći“ / „Sačuvaj ipak“ / „Nazad“
        private bool PotvrdiSlicne(DataTable slicni, out int? otvori)
        {
            otvori = null;
            using (var f = new Form { Text = "Možda već postoji", StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false, ClientSize = new Size(620, 260), Font = Font })
            {
                var l = new ListBox { Dock = DockStyle.Fill, DisplayMember = "Opis", ValueMember = "ID", DataSource = slicni, IntegralHeight = false };
                var n = new Label { Dock = DockStyle.Top, Height = 44, Padding = new Padding(8), Text = "Već postoji aktivan posao iste relacije i smera (±3 dana) ili iste reference:" };
                var d = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(6) };
                var nazad = new Button { Text = "Nazad", DialogResult = DialogResult.Cancel, AutoSize = true };
                d.Controls.Add(nazad);
                d.Controls.Add(new Button { Text = "Sačuvaj ipak", DialogResult = DialogResult.Yes, AutoSize = true });
                d.Controls.Add(new Button { Text = "Otvori postojeći", DialogResult = DialogResult.No, AutoSize = true });
                f.Controls.Add(l); f.Controls.Add(n); f.Controls.Add(d); f.CancelButton = nazad;
                var r = f.ShowDialog(this);
                if (r == DialogResult.No && l.SelectedValue != null) otvori = Convert.ToInt32(l.SelectedValue);
                return r == DialogResult.Yes;
            }
        }

        // Vrednost polja za upis: prazno = NULL; broj iz teksta; šifra iz padajuće liste; ETD samo kada je čekiran.
        private bool ProcitajPolje(string kolona, out object vrednost, out string greska)
        {
            vrednost = null; greska = null;
            Control c = null;
            // „Predaje operateru“ je na oba pravca: važi pravac 1 samo kod posla bez grupe 2
            if (kolona == "PredajeOperateruID") c = (!novi && bezPravca2 ? poljaRoba1 : poljaRoba2).Polje(kolona);
            else foreach (UredjivacReda u in SvaPolja) { try { c = u.Polje(kolona); break; } catch (KeyNotFoundException) { } }
            if (c == null) return false;
            var k = c as ComboBox;
            if (k != null) { object v = k.SelectedValue; vrednost = v == null || v is DBNull || (v is string s0 && s0.Trim().Length == 0) ? null : v; return true; }
            var d = c as DateTimePicker;
            if (d != null) { vrednost = d.Checked ? (object)d.Value : null; return true; }
            var t = c as TextBox;
            if (t == null) return false;
            if (Convert.ToString(t.Tag) == "broj")
            {
                if (!Saobracaj.Common.TmpJobsForma.ProbajBroj(t.Text, System.Globalization.CultureInfo.CurrentCulture, out decimal? b)) { greska = (Natpisi.ContainsKey(kolona) ? Natpisi[kolona] : kolona) + ": „" + t.Text + "“ nije broj"; return false; }
                if (b.HasValue && kolona.StartsWith("BrojKola", StringComparison.Ordinal))
                {
                    if (b.Value != Math.Floor(b.Value) || b.Value < 0) { greska = kolona + ": broj kola mora biti ceo broj"; return false; }
                    vrednost = (int)b.Value;
                }
                else vrednost = b;
                return true;
            }
            vrednost = t.Text.Trim().Length == 0 ? null : t.Text.Trim();
            return true;
        }

        private void SacuvajIzmene()
        {
            if (novi) { SacuvajNovi(); return; }
            if (!prikazanPosao.HasValue || prikazanRed == null) return;
            var izmene = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            var stare = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            var greske = new List<string>();
            foreach (string k in TmpCimRepo.RucneKolone)
            {
                if (!prikazanRed.Table.Columns.Contains(k)) continue;
                if (!ProcitajPolje(k, out object nova, out string g)) { if (g != null) greske.Add(g); continue; }
                object stara = prikazanRed.IsNull(k) ? null : prikazanRed[k];
                if (!Saobracaj.Common.TmpJobsForma.Promenjeno(stara, nova)) continue;
                izmene[k] = nova; stare[k] = stara;
            }
            foreach (string k in Saobracaj.Common.TmpJobsUpiti.KoloneNapomeneKorisnika)
                if (izmene.ContainsKey(k) && izmene[k] is string sn && sn.Length > Saobracaj.Common.TmpJobsUpiti.NajduzaNapomenaKorisnika)
                    greske.Add(Natpisi[k] + ": najviše " + Saobracaj.Common.TmpJobsUpiti.NajduzaNapomenaKorisnika + " znakova (uneto " + sn.Length + ")");
            if (greske.Count > 0) { EkranOP.Poruka(this, "Nije sačuvano:\n" + string.Join("\n", greske)); return; }
            if (izmene.Count == 0) { EkranOP.Poruka(this, "Nema izmena."); UrediMod(false); return; }
            string spisak = string.Join("\n", izmene.Keys.Select(k => (Natpisi.ContainsKey(k) ? Natpisi[k] : k) + ": " + Saobracaj.Common.TmpJobsForma.Prikaz(stare[k]) + " → " + Saobracaj.Common.TmpJobsForma.Prikaz(izmene[k])));
            if (!EkranOP.Potvrdi(this, "Sačuvati ručne izmene posla " + prikazanPosao.Value + " (samo privremeni posao agenta, prava forma JOBS se ne menja)?\n\n" + spisak)) return;
            int id = prikazanPosao.Value;
            byte[] rv = prikazanRed.Table.Columns.Contains("RowVer") && !prikazanRed.IsNull("RowVer") ? (byte[])prikazanRed["RowVer"] : null;
            if (rv == null) { EkranOP.Poruka(this, "Posao nema RowVer – osvežite prikaz."); return; }
            if (!EkranOP.Izvrsi(this, () => TmpCimRepo.SacuvajRucno(id, rv, izmene, stare))) return;
            UrediMod(false);
            Prikazi(id);
        }

        // v3.2.3 (C3): dokument iz foldera posla – programom koji je u Windows-u podrazumevan za taj tip fajla; nedostupan fajl → jasna poruka
        private void OtvoriDokument()
        {
            DataRow r = EkranOP.Izabran(tabDokumenti);
            if (r == null) { EkranOP.Poruka(this, "Izaberite dokument na kartici „Dokumenti“."); return; }
            string put = r.Table.Columns.Contains("PutanjaFajla") && !r.IsNull("PutanjaFajla") ? Convert.ToString(r["PutanjaFajla"]) : null;
            OtvoriFajl(this, put);
        }

        // v3.8.4 (B8): dvoklik na red kartice „SDS“ otvara bezbednosni list
        private void OtvoriSds()
        {
            DataRow r = EkranOP.Izabran(tabSds);
            if (r == null) return;
            if (r.IsNull("Fajl")) { EkranOP.Poruka(this, "Za ovu robu bezbednosni list (SDS) nije stigao."); return; }
            OtvoriFajl(this, r.IsNull("PutanjaFajla") ? null : Convert.ToString(r["PutanjaFajla"]));
        }

        internal static void OtvoriFajl(Form forma, string put)
        {
            var _ = EkranOP.Ucitaj(forma, () => Saobracaj.Common.TmpJobsForma.ProveriDokument(put), greska =>
            {
                if (greska != null) { EkranOP.Poruka(forma, greska); return; }
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(put) { UseShellExecute = true }); }
                catch (System.ComponentModel.Win32Exception ex) { EkranOP.Poruka(forma, "Fajl „" + put + "“ nije otvoren: " + ex.Message + " (Windows nema podrazumevan program za ovaj tip fajla ili nema prava)."); }
                catch (Exception ex) { EkranOP.Poruka(forma, "Fajl „" + put + "“ nije otvoren: " + ex.Message); }
            });
        }

        private void OtvoriTeretnicu()
        {
            int? id = prikazanPosao;
            if (!id.HasValue) { EkranOP.Poruka(this, "Izaberite posao."); return; }
            int broj = 0;
            if (!EkranOP.Izvrsi(this, () => broj = TmpCimRepo.BrojTeretnica(id.Value))) return;
            if (broj == 0) { EkranOP.Poruka(this, "Za ovaj posao nema teretnice"); return; }
            var forma = new frmTmpTeretnica(id.Value);
            if (forma.Pravo) forma.Show(this); else forma.Dispose();
        }

        // Naziv koji agent nije pronašao („? tekst iz dokumenta“) – u boji, kurzivom.
        private Font kurziv;
        private void Oboji(object sender, DataGridViewCellFormattingEventArgs e)
        {
            // v3.3.6 (M): red posla ažuriranog posle prebacivanja u najavu – svetlo žuta pozadina
            if (e.RowIndex >= 0 && tabJobs.Columns.Contains("Posle najave") && Convert.ToString(tabJobs.Rows[e.RowIndex].Cells["Posle najave"].Value) == "da")
                e.CellStyle.BackColor = BojaPosleNajave;
            // v3.8.2 (APP1): ručno unet posao koji čeka dokumentaciju – svetlo zelena pozadina
            else if (e.RowIndex >= 0 && tabJobs.Columns.Contains("Stanje") && Convert.ToString(tabJobs.Rows[e.RowIndex].Cells["Stanje"].Value).StartsWith("ručno unet", StringComparison.Ordinal))
                e.CellStyle.BackColor = BojaRucnoUnetog;
            // v3.3.11 (K3): posao iz najave koji čeka dokumentaciju (NAJAVLJENO) – svetlo plava pozadina
            else if (e.RowIndex >= 0 && tabJobs.Columns.Contains("Stanje") && Convert.ToString(tabJobs.Rows[e.RowIndex].Cells["Stanje"].Value).StartsWith("iz najave", StringComparison.Ordinal))
                e.CellStyle.BackColor = BojaNajavljenog;
            if (e.RowIndex < 0 || e.ColumnIndex < 0 || !(e.Value is string s) || !s.StartsWith("? ", StringComparison.Ordinal)) return;
            e.CellStyle.ForeColor = BojaNepronadjenog;
            e.CellStyle.Font = kurziv ?? (kurziv = new Font(tabJobs.Font, FontStyle.Italic));
        }
    }
}
