using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.Forme
{
    // Taskovi perioda (pretraga po prikazu i statusu); na tasku se bira ruta, task se deli po ruti ili brutu, spaja, dobija lokomotive i prolazi statuse.
    public partial class frmOPTaskovi : Saobracaj.Tema.BaseForm
    {
        public static string code = "frmOPTaskovi";
        public bool Pravo { get; }

        private readonly DateTimePicker dtOd = new DateTimePicker { Format = DateTimePickerFormat.Short };
        private readonly DateTimePicker dtDo = new DateTimePicker { Format = DateTimePickerFormat.Short };
        private readonly CheckBox chkStorno = new CheckBox { Text = "Prikaži stornirane" };
        private readonly Label lblStanje = new Label();
        private readonly DataGridView tabRute = EkranOP.NovaTabela("RB");
        private readonly Label lblRute = new Label { Text = "Izaberite task." };
        // Syncfusion tabela sa Excel filterom po kolonama (kao JOBS); više taskova se bira Ctrl/Shift + klik (spajanje).
        private readonly TabelaSaFilterom tabelaTaskova = new TabelaSaFilterom("Task", true);
        private readonly DataGridView tabLokomotive = EkranOP.NovaTabela("LokomotivaID");
        private readonly DataGridView tabOsoblje = EkranOP.NovaTabela("ID");
        private readonly DataGridView tabStanice = EkranOP.NovaTabela();
        private readonly DataGridView tabTrase = EkranOP.NovaTabela();
        private readonly Label lblTask = new Label { Text = "Izaberite task." };
        // Mapa sa rutom izabranog taska (deo „Ruta“), pravi se tek kad se deo prvi put uključi.
        private Kontrole.KontrolaMape mapaRute;
        private readonly Panel okvirMape = new Panel { Dock = DockStyle.Fill };

        private PlanKontekst kontekst;
        private List<TaskOP> taskovi = new List<TaskOP>();
        private DataTable aktivneLokomotive;
        private readonly Dictionary<int, RuteJoba> rute = new Dictionary<int, RuteJoba>();
        // Posao (pravac) čija je ponuda trasa prikazana ili se računa.
        private int? posaoRuta;
        // Trase na tasku (broj voza, najveća masa i dužina; negativan TrasaID je red vožnje DispMain-a), čitaju se kad zatreba.
        private readonly Dictionary<int, TrasaZaRutu> podaciTrasa = new Dictionary<int, TrasaZaRutu>();

        private sealed class RuteJoba
        {
            internal string Oznaka;
            internal RezultatPosla Racun;
            internal List<KombinacijaTrasa> Kombinacije;
            internal DataTable Tabela;
        }

        private sealed class PodaciEkrana
        {
            internal PlanKontekst Kontekst;
            internal List<TaskOP> Taskovi;
            internal DataTable Lokomotive;
            internal PravilaOsoblja Pravila;
        }

        // Pravila radnih mesta taska (OP_054); null dok skripta nije puštena.
        private PravilaOsoblja pravilaOsoblja;

        public frmOPTaskovi()
        {
            InitializeComponent();
            dtOd.Value = DateTime.Today;
            dtDo.Value = DateTime.Today.AddDays(7);
            PrimeniNoviIzgled();
            Pravo = PraviloPristupa.Proveri(code);
        }

        // Kartica Taskovi na ekranu Transport: svi taskovi perioda, odmah filtrirani.
        // Za otvorene i taskove koji kasne period se pri otvaranju širi na sve takve taskove.
        internal frmOPTaskovi(FilterTaskova filter) : this()
        {
            cboFilter.SelectedIndex = (int)filter;
            prosiriPeriod = filter == FilterTaskova.Otvoreni || filter == FilterTaskova.Kasne;
        }

        private readonly ComboBox cboFilter = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        // Pretraga po statusu taska: prva stavka su svi statusi, ostale prate StatusiPretrage.
        private readonly ComboBox cboStatus = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        private static readonly string[] StatusiPretrage = { StatusTaska.Otvoren, StatusTaska.Lansiran, StatusTaska.Zavrsen, StatusTaska.Storniran };
        private bool prosiriPeriod;

        private FilterTaskova Filter => cboFilter.SelectedIndex < 0 ? FilterTaskova.Svi : (FilterTaskova)cboFilter.SelectedIndex;
        private string IzabranStatus => cboStatus.SelectedIndex <= 0 ? null : StatusiPretrage[cboStatus.SelectedIndex - 1];

        private async Task PrvoOsvezavanje()
        {
            if (prosiriPeriod)
            {
                bool kasne = Filter == FilterTaskova.Kasne;
                Tuple<DateTime?, DateTime?> p = null;
                try { p = await Task.Run(() => TaskRepo.PeriodOtvorenih(kasne)); }
                catch (Exception) { }
                DateTime danas = DateTime.Today;
                if (p != null && p.Item1.HasValue && p.Item1.Value < danas) dtOd.Value = p.Item1.Value;
                if (p != null && p.Item2.HasValue && !kasne && p.Item2.Value > danas) dtDo.Value = p.Item2.Value;
                if (kasne) dtDo.Value = danas;
            }
            else if (Filter == FilterTaskova.Danas)
                dtDo.Value = DateTime.Today;
            await Osvezi();
        }

        private DateTime PeriodOd => dtOd.Value.Date;
        private DateTime PeriodDo => dtDo.Value.Date.AddDays(1);

        private async Task Osvezi()
        {
            DateTime od = PeriodOd, doDatuma = PeriodDo;
            if (doDatuma <= od) { EkranOP.Poruka(this, "Datum Do mora biti posle datuma Od."); return; }
            bool storno = chkStorno.Checked;
            DataTable lok = aktivneLokomotive;
            await EkranOP.Ucitaj(this, () => new PodaciEkrana
            {
                Kontekst = PlanRepo.Ucitaj(od, doDatuma),
                Taskovi = TaskRepo.ZaPeriod(od, doDatuma, storno),
                Lokomotive = lok ?? LokomotiveRepo.Lokomotive(true),
                Pravila = TaskVrsteRepo.Ucitaj()
            }, d =>
            {
                rute.Clear();
                posaoRuta = null;
                kontekst = d.Kontekst;
                taskovi = d.Taskovi;
                aktivneLokomotive = d.Lokomotive;
                pravilaOsoblja = d.Pravila;
                PrikaziTaskove();
            });
        }

        // Posle promene taska čitaju se samo taskovi.
        private async Task OsveziTaskove()
        {
            DateTime od = PeriodOd, doDatuma = PeriodDo;
            bool storno = chkStorno.Checked;
            lblStanje.Text = "Osvežavam taskove...";
            await EkranOP.Ucitaj(this, () => TaskRepo.ZaPeriod(od, doDatuma, storno), t =>
            {
                taskovi = t;
                PrikaziTaskove();
            });
        }

        // Task koji se bira posle sledećeg prikaza (novi delovi posle splita ili spajanja).
        private int? izaberiPosle;
        private readonly List<Control> trakeAkcija = new List<Control>();

        // Ponuda trasa za posao (pravac) izabranog taska, samo dok je deo „Ponuda trasa“ uključen.
        private void PrikaziRuteTaska()
        {
            if (!chkPrikazTrasa.Checked) return;
            List<TaskOP> lista = IzabraniTaskovi();
            TaskOP t = lista.Count == 1 ? lista[0] : null;
            TaskNajavaDeo n = t?.Najave.FirstOrDefault(x => x.PosaoID.HasValue);
            if (n == null)
            {
                posaoRuta = null;
                tabRute.DataSource = PraznaTabelaRuta();
                lblRute.Text = t == null ? "Izaberite task." : "Task " + t.ID + " nema posao, pa nema ni ponude trasa.";
                return;
            }
            if (posaoRuta == n.PosaoID.Value) return;
            posaoRuta = n.PosaoID.Value;
            var _ = UcitajRute(n.PosaoID.Value, n.BrojNajave);
        }

        // Rute kojima se posao može završiti: isti račun kao ponuda trasa na ekranu Posao.
        private async Task UcitajRute(int posaoId, string oznaka)
        {
            RuteJoba gotove;
            if (rute.TryGetValue(posaoId, out gotove)) { PrikaziRute(gotove); return; }
            tabRute.DataSource = PraznaTabelaRuta();
            lblRute.Text = "Računam rute za " + oznaka + "...";
            PlanKontekst k = kontekst;
            if (k == null) return;
            await EkranOP.Ucitaj(this, () =>
            {
                PosaoPlan p = PlanRepo.Posao(posaoId);
                if (p == null) return new RuteJoba { Oznaka = oznaka };
                RezultatPosla racun = PlanRacun.Izracunaj(k, p);
                List<KombinacijaTrasa> komb = frmOPPosao.KombinacijeZa(k, racun);
                return new RuteJoba { Oznaka = oznaka, Racun = racun, Kombinacije = komb, Tabela = EkranOP.TabelaKombinacija(komb, k.NaziviStanica, true) };
            }, d =>
            {
                rute[posaoId] = d;
                if (posaoRuta == posaoId) PrikaziRute(d);
            });
        }

        // Tabela ruta se nikad ne prazni sa DataSource = null niti dobija istu tabelu dvaput:
        // DataGridView tada pada pri crtanju kad se poveća (NullReferenceException u GetEditedFormattedValue).
        private DataTable PraznaTabelaRuta()
        {
            return EkranOP.TabelaKombinacija(new List<KombinacijaTrasa>(), kontekst?.NaziviStanica ?? new Dictionary<int, string>(), true);
        }

        private void PrikaziRute(RuteJoba d)
        {
            if (d.Racun == null) { tabRute.DataSource = PraznaTabelaRuta(); lblRute.Text = d.Oznaka + ": posao nije nađen ili nema planirani prijem."; return; }
            tabRute.DataSource = d.Tabela.Copy();
            PosaoPlan p = d.Racun.Posao;
            // Isti tekst kao „Ponuda trasa“ na ekranu Posao.
            lblRute.Text = d.Kombinacije.Count == 0
                ? d.Oznaka + " · " + p.Relacija + ": nema rute."
                : d.Oznaka + " · " + p.Relacija + ". Trase koje dozvoljavaju bruto " + Bro(d.Racun.Bruto, " t") + (p.DuzinaM.HasValue ? " i dužinu " + Bro(p.DuzinaM, " m") : "")
                  + ". Trase nemaju vremena, pa presedanje nije provereno.";
        }

        private static string Bro(decimal? v, string jedinica = "")
        {
            return v.HasValue ? v.Value.ToString("#,##0.##", CultureInfo.GetCultureInfo("sr-Latn-RS")) + jedinica : "–";
        }

        private string Naziv(int id)
        {
            return kontekst == null ? id.ToString() : kontekst.Naziv(id);
        }

        // Jedan red po tasku, po prikazu i statusu; delovi istog posla su jedan do drugog, redom po ruti.
        private void PrikaziTaskove()
        {
            int? izabran = izaberiPosle ?? IzabraniTaskovi().Select(t => (int?)t.ID).FirstOrDefault();
            izaberiPosle = null;
            FilterTaskova filter = Filter;
            string status = IzabranStatus;
            DateTime danas = DateTime.Today;
            List<TaskOP> vidljivi = taskovi.Where(t => KarticeTransporta.Prolazi(t, filter, danas) && (status == null || t.Status == status)).ToList();
            // Rezi vožnja nema najavu: stoji odmah ispred taska zbog koga se vozi, sa njegovim JOBS-om (pravilo 8.17).
            Dictionary<int, TaskOP> poId = taskovi.ToDictionary(t => t.ID);
            Func<TaskOP, TaskOP> nosilac = t =>
            {
                TaskOP z;
                return t.RezijaZaTaskID.HasValue && poId.TryGetValue(t.RezijaZaTaskID.Value, out z) ? z : t;
            };
            var redovi = vidljivi.Where(t => nosilac(t).Najave.Count > 0).Select(t => new { T = t, Z = nosilac(t), N = nosilac(t).Najave.OrderBy(n => n.NajavaID).First() })
                .OrderBy(x => x.N.NajavaID)
                .ThenBy(x => x.N.PosaoID ?? 0)
                .ThenBy(x => x.Z.Status == StatusTaska.Storniran ? 1 : 0)
                .ThenBy(x => x.N.KmOd).ThenBy(x => x.N.RBDela).ThenBy(x => x.Z.ID)
                .ThenBy(x => x.T.Rezija ? 0 : 1).ThenBy(x => x.T.ID).ToList();
            // Rezi vožnja čiji task nije u periodu ekrana ide na kraj liste.
            redovi.AddRange(vidljivi.Where(t => t.Rezija && nosilac(t).Najave.Count == 0)
                .Select(t => new { T = t, Z = t, N = new TaskNajavaDeo() }));

            // Brojevi i vremena su pravog tipa: Excel filter nudi drvo datuma, a sortiranje ide po vrednosti.
            var tab = new DataTable();
            tab.Columns.Add("Redosled");
            tab.Columns.Add("Task", typeof(int));
            tab.Columns.Add(KolonaAktivan, typeof(bool));
            foreach (string k in new[] { "JOBS", "Od", "Do" }) tab.Columns.Add(k);
            foreach (string k in new[] { "Km", "Bruto t" }) tab.Columns.Add(k, typeof(decimal));
            tab.Columns.Add("EA", typeof(int));
            tab.Columns.Add("Dužina m", typeof(decimal));
            foreach (string k in new[] { "ETD", "ATD", "ETA", "ATA" }) tab.Columns.Add(k, typeof(DateTime));
            tab.Columns.Add("Trajanje");
            tab.Columns.Add("Zauzeta do", typeof(DateTime));
            foreach (string k in new[] { "Status", "Lokomotive", "Nastao", "Upozorenje", "Ruta" }) tab.Columns.Add(k);
            foreach (var x in redovi)
            {
                TaskOP t = x.T;
                tab.Rows.Add(t.Rezija ? "Rezi vožnja" : TaskPravila.Redosled(x.N.DeoRute, x.N.DelovaBruto, x.N.RBDela), t.ID, t.AktivanPlan,
                    t.Rezija ? (x.Z != t ? x.Z.OznakaNajava + " · " : "") + "rezi vožnja za task " + t.RezijaZaTaskID : t.OznakaNajava,
                    Naziv(t.OdID), Naziv(t.DoID), t.Km, t.Rezija ? (object)DBNull.Value : t.BrutoT, t.Rezija ? (object)DBNull.Value : t.BrojKola, t.Rezija ? DBNull.Value : Prazno(t.DuzinaM), Prazno(t.ETD), Prazno(t.ATD), Prazno(t.ETA), Prazno(t.ATA),
                    TaskPravila.TekstTrajanja(t.TrajanjeMin), Prazno(t.Do),
                    StatusTaska.Naziv(t.Status), TaskRepo.OpisLokomotiva(t.Lokomotive), NastanakTaska.Naziv(t.Nastanak), TaskPravila.UpozorenjeVremena(t, taskovi), t.OpisRute);
            }
            prikazujemTaskove = true;
            try
            {
                tabelaTaskova.Prikazi(tab, izabran);
                PoveziAktivan();
            }
            finally { prikazujemTaskove = false; }
            lblStanje.Text = "Prikazano taskova: " + vidljivi.Count + " od " + taskovi.Count
                + " · otvorenih: " + vidljivi.Count(x => x.Status == StatusTaska.Otvoren)
                + " · lansiranih: " + vidljivi.Count(x => x.Status == StatusTaska.Lansiran)
                + " · završenih: " + vidljivi.Count(x => x.Status == StatusTaska.Zavrsen)
                + (chkStorno.Checked ? " · storniranih: " + vidljivi.Count(x => x.Status == StatusTaska.Storniran) : "");
            PrikaziDetaljeTaska();
        }

        private static string Vreme(DateTime? v)
        {
            return v.HasValue ? v.Value.ToString("dd.MM.yy HH:mm") : "";
        }

        private static object Prazno<T>(T? v) where T : struct
        {
            return v.HasValue ? (object)v.Value : DBNull.Value;
        }

        // Tabela se puni iz koda (filteri i sortiranje ostaju); za to vreme izbor i čekiranje ne pokreću radnje.
        private bool prikazujemTaskove;
        private DataTable tabelaAktivan;

        // Čekiranje „Aktivan za planiranje“ u tabeli menja polje na tasku (posle potvrde), pa se taskovi čitaju iznova.
        private void PoveziAktivan()
        {
            if (tabelaTaskova.Tabela == tabelaAktivan) return;
            if (tabelaAktivan != null) tabelaAktivan.ColumnChanged -= AktivanPromenjen;
            tabelaAktivan = tabelaTaskova.Tabela;
            if (tabelaAktivan != null) tabelaAktivan.ColumnChanged += AktivanPromenjen;
        }

        private int? aktivanUToku;

        private void AktivanPromenjen(object sender, DataColumnChangeEventArgs e)
        {
            if (prikazujemTaskove || e.Column.ColumnName != KolonaAktivan || e.Row.IsNull("Task")) return;
            int id = Convert.ToInt32(e.Row["Task"]);
            if (aktivanUToku == id) return;
            aktivanUToku = id;
            // Posle izmene ćelije: tabela završava upis, pa tek onda pitanje i čitanje.
            BeginInvoke(new Action(() => { var _ = PromeniAktivan(id); }));
        }

        private async Task PromeniAktivan(int id)
        {
            try
            {
                TaskOP t = taskovi.FirstOrDefault(x => x.ID == id);
                bool osvezeno = false;
                if (t != null && !EkranOP.UcitavaSe(this))
                {
                    izaberiPosle = id;
                    await EkranOP.PromeniAktivanTask(this, t, () => { osvezeno = true; var __ = OsveziTaskove(); });
                }
                // Odustajanje ili greška: čekiranje se vraća na stanje taska.
                if (!osvezeno && !IsDisposed) { izaberiPosle = id; PrikaziTaskove(); }
            }
            finally { aktivanUToku = null; }
        }

        // Detalji izabranog taska posle promene izbora; događaj izbora dolazi više puta, pa se prikaz radi jednom.
        private bool detaljiNaCekanju;

        private void ZakaziDetalje()
        {
            if (prikazujemTaskove || detaljiNaCekanju || IsDisposed || !IsHandleCreated) return;
            detaljiNaCekanju = true;
            BeginInvoke(new Action(() =>
            {
                detaljiNaCekanju = false;
                if (!IsDisposed) PrikaziDetaljeTaska();
            }));
        }

        // Veza mreže između dve susedne stanice rute (u bilo kom smeru), ili null.
        private VezaMreze Deonica(int a, int b)
        {
            return kontekst?.Veze?.FirstOrDefault(v => (v.A == a && v.B == b) || (v.A == b && v.B == a));
        }

        private List<TaskOP> IzabraniTaskovi()
        {
            var ids = new List<int>();
            foreach (DataRow r in tabelaTaskova.IzabraniRedovi)
            {
                int id = Convert.ToInt32(r["Task"]);
                if (!ids.Contains(id)) ids.Add(id);
            }
            return ids.Select(id => taskovi.FirstOrDefault(t => t.ID == id)).Where(t => t != null).ToList();
        }

        private TaskOP JedanTask()
        {
            List<TaskOP> lista = IzabraniTaskovi();
            if (lista.Count != 1) { EkranOP.Poruka(this, "Izaberite jedan task."); return null; }
            return lista[0];
        }

        private void PrikaziDetaljeTaska()
        {
            List<TaskOP> lista = IzabraniTaskovi();
            TaskOP t = lista.Count == 1 ? lista[0] : null;
            var lok = new DataTable();
            lok.Columns.Add("LokomotivaID", typeof(int));
            lok.Columns.Add("Lokomotiva");
            lok.Columns.Add("Uloga");
            var st = new DataTable();
            foreach (string k in new[] { "RB", "Mesto", "Km", "Trasa", "Elektrificirana", "Klasa", "Vmax km/h", "Kolosečnost", "Merodavni uspon ‰", "Merodavni pad ‰" })
                st.Columns.Add(k);
            if (t != null)
            {
                foreach (TaskLokomotiva l in t.Lokomotive)
                    lok.Rows.Add(l.LokomotivaID, l.Broj, l.Uloga == TaskLokomotiva.Vucna ? "Vučna" : "Potisak");
                UcitajTrase(t);
                for (int i = 0; i < t.Stanice.Count; i++)
                {
                    TaskStanica s = t.Stanice[i];
                    string tekst = i == 0 ? "" : BrojTrase(s.TrasaID);
                    // Podaci pruge su za deonicu od prethodne stanice do ove (kao trasa).
                    VezaMreze v = i == 0 ? null : Deonica(t.Stanice[i - 1].StanicaID, s.StanicaID);
                    if (v == null) st.Rows.Add(i + 1, Naziv(s.StanicaID), Bro(s.Km), tekst);
                    else st.Rows.Add(i + 1, Naziv(s.StanicaID), Bro(s.Km), tekst,
                        v.Elektrificirana.HasValue ? (v.Elektrificirana.Value ? "Da" : "Ne") : "–", v.Klasa ?? "–",
                        v.Vmax.HasValue ? v.Vmax.Value.ToString() : "–",
                        v.Dvokolosecna.HasValue ? (v.Dvokolosecna.Value ? "dvokolosečna" : "jednokolosečna") : "–",
                        Bro(v.MerodavniUspon), Bro(v.MerodavniPad));
                }
                lblTask.Text = "Task " + t.ID + " · " + StatusTaska.Naziv(t.Status) + " · " + Naziv(t.OdID) + " – " + Naziv(t.DoID) + " · " + Bro(t.Km, " km")
                    + (t.Rezija ? " · rezi vožnja (lokomotiva prazna) za task " + t.RezijaZaTaskID + " · ETD " + Vreme(t.ETD) + " → ETA " + Vreme(t.ETA)
                        : " · " + Bro(t.BrutoT, " t") + " · " + t.BrojKola + " EA · JOBS: " + t.OznakaNajava) + OpisVrste(t);
            }
            else lblTask.Text = lista.Count > 1 ? "Izabrano taskova: " + lista.Count + " (za spajanje)." : "Izaberite task.";
            tabLokomotive.DataSource = lok;
            var os = new DataTable();
            os.Columns.Add("ID", typeof(int));
            foreach (string k in new[] { "Radno mesto", "Stanica početka rada", "Od", "Do", "Osoba", "Zadatak", "Izvor", "Napomena" }) os.Columns.Add(k);
            if (t != null)
                foreach (TaskOsoba m in t.Osoblje)
                    os.Rows.Add(m.ID, TaskOsoba.NazivUloge(m.Uloga), Naziv(m.StanicaID), m.Od.ToString("dd.MM. HH:mm"), m.Do.ToString("dd.MM. HH:mm"),
                        m.Osoba ?? "–", m.StatusZadatka == null ? "nije izabrano" : m.StatusZadatka.ToLowerInvariant(),
                        pravilaOsoblja == null ? "" : m.Izvor == TaskOsoba.IzvorAuto ? "A" : "R", m.Napomena);
            tabOsoblje.DataSource = os;
            tabStanice.DataSource = st;
            tabTrase.DataSource = TabelaTrasa(t);
            CrtajRutuTaska();
            PrikaziRuteTaska();
        }

        // Podaci trasa sa taska koje još nisu pročitane (jednom po trasi).
        private void UcitajTrase(TaskOP t)
        {
            List<int> nepoznate = t.Stanice.Where(s => s.TrasaID.HasValue && !podaciTrasa.ContainsKey(s.TrasaID.Value)).Select(s => s.TrasaID.Value).Distinct().ToList();
            if (nepoznate.Count == 0) return;
            try { foreach (var b in TraseRepo.ZaTask(nepoznate)) podaciTrasa[b.Key] = b.Value; }
            catch (Exception) { }
        }

        private TrasaZaRutu Trasa(int? id)
        {
            TrasaZaRutu tr;
            if (!id.HasValue) return null;
            if (podaciTrasa.TryGetValue(id.Value, out tr)) return tr;
            TrasaOP o = kontekst?.Trase.FirstOrDefault(x => x.ID == id.Value);
            return o == null ? null : new TrasaZaRutu { ID = o.ID, Broj = o.BrojVoza, MaxMasaT = o.MaxMasaT, MaxDuzinaM = o.MaxDuzinaM };
        }

        private string BrojTrase(int? id)
        {
            TrasaZaRutu tr = Trasa(id);
            return tr != null ? tr.Broj : id.HasValue ? "#" + id : "bez trase";
        }

        private decimal? MasaTrase(int id)
        {
            return Trasa(id)?.MaxMasaT;
        }

        private bool? Elektrificirana(int a, int b)
        {
            return Deonica(a, b)?.Elektrificirana;
        }

        // Trase taska: susedne deonice iste trase su jedan red, sa masom i dužinom koje trasa dozvoljava i proverom bruta i dužine taska.
        private DataTable TabelaTrasa(TaskOP t)
        {
            var tab = new DataTable();
            foreach (string k in new[] { "RB", "Trasa", "Od", "Do", "Km", "Max masa t", "Max dužina m", "Bruto taska", "Dužina taska" })
                tab.Columns.Add(k);
            if (t == null || TaskPravila.BezRute(t)) return tab;
            int pocetak = 0, rb = 0;
            for (int i = 1; i < t.Stanice.Count; i++)
            {
                bool kraj = i == t.Stanice.Count - 1 || t.Stanice[i + 1].TrasaID != t.Stanice[i].TrasaID;
                if (!kraj) continue;
                TaskStanica a = t.Stanice[pocetak], b = t.Stanice[i];
                TrasaZaRutu tr = Trasa(b.TrasaID);
                decimal? masa = tr?.MaxMasaT, duzina = tr?.MaxDuzinaM;
                tab.Rows.Add(++rb, BrojTrase(b.TrasaID), Naziv(a.StanicaID), Naziv(b.StanicaID), Bro(b.Km - a.Km), Bro(masa), Bro(duzina),
                    !masa.HasValue || t.Rezija ? "–" : t.BrutoT <= masa.Value ? "staje" : "PREKO (" + Bro(t.BrutoT - masa.Value, " t") + ")",
                    !duzina.HasValue || !t.DuzinaM.HasValue || t.Rezija ? "–" : t.DuzinaM.Value <= duzina.Value ? "staje" : "PREKO (" + Bro(t.DuzinaM.Value - duzina.Value, " m") + ")");
                pocetak = i;
            }
            return tab;
        }

        // Deo „Ruta“: mapa mreže sa rutom izabranog taska (zeleno) i oznakama Od i Do. Mapa se pravi i učitava kad se deo prvi put uključi.
        private async Task PripremiMapu()
        {
            if (mapaRute != null) { mapaRute.Aktiviraj(); CrtajRutuTaska(); return; }
            mapaRute = new Kontrole.KontrolaMape { Dock = DockStyle.Fill };
            okvirMape.Controls.Add(mapaRute);
            frmOPIzborRute.IskljuciSlojeve(mapaRute);
            await EkranOP.Ucitaj(this, () => new { Stanice = StaniceRepo.Sve(false), Veze = StaniceRepo.Veze() }, x =>
            {
                mapaRute.Prikazi(x.Stanice, x.Veze);
                CrtajRutuTaska();
            });
            if (!IsDisposed && !mapaRute.Ucitana) mapaRute.PrikaziUcitavanje(false);
        }

        private void CrtajRutuTaska()
        {
            if (mapaRute == null || !mapaRute.Ucitana || !chkPrikazRute.Checked) return;
            List<TaskOP> lista = IzabraniTaskovi();
            TaskOP t = lista.Count == 1 ? lista[0] : null;
            List<int> veze = frmOPIzborRute.VezeTaska(t, kontekst?.Veze);
            var tacke = new List<Tuple<int, string, string>>();
            if (t != null)
            {
                tacke.Add(Tuple.Create(t.OdID, "Od", "#9B2030"));
                tacke.Add(Tuple.Create(t.DoID, "Do", "#9B2030"));
            }
            // Dok se stranica mape učitava, mapa baca InvalidCastException; crtež je zapamćen i ponavlja se kad se stranica učita.
            try
            {
                mapaRute.CrtajRute(null, veze.Count > 0 ? veze : null, true);
                mapaRute.OznaciTacke(tacke);
            }
            catch (InvalidCastException) { }
        }

        // Akcija nad taskom: upis van UI niti, pa novo čitanje taskova. Dugmad akcija su zaključana dok traju upis
        // i osvežavanje, da se sledeća akcija ne bi izvršila nad starim stanjem.
        private Task Radnja(Action upis, string poruka = null)
        {
            return Radnja(() => { upis(); return (int?)null; }, poruka);
        }

        // upis vraća task koji se bira posle osvežavanja (prvi novi deo), ili null da ostane isti.
        private async Task Radnja(Func<int?> upis, string poruka = null)
        {
            ZakljucajAkcije(true);
            try
            {
                bool upisano = false;
                await EkranOP.Ucitaj(this, upis, id =>
                {
                    upisano = true;
                    if (id.HasValue) izaberiPosle = id;
                    if (poruka != null) EkranOP.Poruka(this, poruka);
                });
                if (upisano && !IsDisposed) await OsveziTaskove();
            }
            finally
            {
                if (!IsDisposed) ZakljucajAkcije(false);
            }
        }

        private void ZakljucajAkcije(bool zakljucaj)
        {
            foreach (Control c in trakeAkcija) c.Enabled = !zakljucaj;
        }

        // Ruta taska na mapi mreže; na otvorenom tasku se tu bira i druga ruta (isti task, lokomotive i osoblje ostaju).
        private void PrikaziRutu()
        {
            TaskOP t = JedanTask();
            if (t == null) return;
            izaberiPosle = t.ID;
            if (frmOPIzborRute.Izaberi(this, t.ID)) { var _ = OsveziTaskove(); }
        }

        // Predlog splita: ruta se deli na promenama elektrifikacije, a bruto po najmanjoj masi trasa dela rute; korisnik bira kako deli.
        private async Task PredloziSplit()
        {
            TaskOP t = JedanTask();
            if (t == null) return;
            if (!t.Otvoren) { EkranOP.Poruka(this, "Deli se samo otvoren task."); return; }
            if (t.Rezija) { EkranOP.Poruka(this, "Rezi vožnja se ne deli."); return; }
            if (TaskPravila.BezRute(t) && t.Najave.Count != 1) { EkranOP.Poruka(this, "Task " + t.ID + " nema izabranu rutu. Prvo izaberite rutu (dugme Prikaži rutu)."); return; }
            UcitajTrase(t);
            List<TaskOP> delovi;
            string vrsta;
            using (var dlg = new DijalogSplitRute(t, Naziv, TaskPravila.PromeneTrase(t), Elektrificirana, MasaTrase))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                delovi = dlg.Delovi;
                vrsta = dlg.Vrsta;
            }
            if (!EkranOP.Potvrdi(this, "Task " + t.ID + " se stornira, a nastaje " + delovi.Count + (delovi.Count < 5 ? " taska" : " taskova") + ":\n\n"
                + string.Join("\n", delovi.Select((x, i) => (i + 1) + ". " + Naziv(x.OdID) + " – " + Naziv(x.DoID) + " (" + Bro(x.Km, " km") + ", " + Bro(x.BrutoT, " t") + ", " + x.BrojKola + " EA, ETD " + Vreme(x.ETD)
                    + (x.Lokomotive.Count > 0 ? ", " + TaskRepo.OpisLokomotiva(x.Lokomotive) : "") + ")")))) return;
            await Radnja(() => (int?)TaskRepo.Zameni(new[] { t }, delovi, vrsta).FirstOrDefault());
        }

        private async Task Spoji()
        {
            List<TaskOP> lista = IzabraniTaskovi();
            if (lista.Any(x => x.Rezija)) { EkranOP.Poruka(this, "Rezi vožnja se ne spaja."); return; }
            TaskOP spojen;
            try { spojen = TaskPravila.Spoji(lista); }
            catch (Exception ex) { EkranOP.Greska(this, ex); return; }
            if (!EkranOP.Potvrdi(this, "Taskovi " + string.Join(", ", lista.Select(t => t.ID)) + " se storniraju, a nastaje jedan task:\n\n"
                + Naziv(spojen.OdID) + " – " + Naziv(spojen.DoID) + ", " + Bro(spojen.Km, " km") + ", " + Bro(spojen.BrutoT, " t") + ", " + spojen.BrojKola + " EA"
                + "\nJOBS: " + spojen.OznakaNajava + (spojen.Lokomotive.Count > 0 ? "\nLokomotive: " + TaskRepo.OpisLokomotiva(spojen.Lokomotive) : ""))) return;
            await Radnja(() => (int?)TaskRepo.Zameni(lista, new[] { spojen }, NastanakTaska.Spajanje).FirstOrDefault());
        }

        // Vučna ili potisak iz aktivnih lokomotiva; nova vučna prebacuje dosadašnju u potisak.
        private async Task DodajLokomotivu(string uloga)
        {
            TaskOP t = JedanTask();
            if (t == null) return;
            if (!t.Otvoren) { EkranOP.Poruka(this, "Lokomotive se menjaju na otvorenom tasku."); return; }
            if (kontekst == null) return;
            if (!t.Od.HasValue) { EkranOP.Poruka(this, "Task nema ETD. Upišite vremena (dugme Vremena), pa dodelite lokomotivu."); return; }
            // Ponuda po udaljenosti, vremenu dolaska, vuči i zauzetosti na drugim taskovima.
            LokomotivaOP izabrana;
            KandidatTaska kandidat;
            using (var dlg = new DijalogLokomotiveTaska(kontekst, t, taskovi, uloga, Naziv))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK || dlg.Izabrana == null) return;
                izabrana = dlg.Izabrana;
                uloga = dlg.Uloga;
                kandidat = dlg.Kandidat;
            }
            List<TaskLokomotiva> nove = t.Lokomotive.Select(l => new TaskLokomotiva
            {
                LokomotivaID = l.LokomotivaID,
                Broj = l.Broj,
                Uloga = uloga == TaskLokomotiva.Vucna ? TaskLokomotiva.Potisak : l.Uloga
            }).ToList();
            nove.Add(new TaskLokomotiva { LokomotivaID = izabrana.ID, Broj = izabrana.Broj, Uloga = uloga == TaskLokomotiva.Potisak && nove.Count == 0 ? TaskLokomotiva.Vucna : uloga });
            // Pravilo 8.17: lokomotiva iz druge stanice dolazi rezi vožnjom (REZI task ispred ovog).
            await SacuvajLokomotive(t, nove, !t.Rezija && RezijskaVoznja.Potrebna(t, kandidat) ? kandidat : null);
        }

        private int? IzabranaLokomotiva()
        {
            DataRow r = EkranOP.Izabran(tabLokomotive);
            return r == null ? (int?)null : Convert.ToInt32(r["LokomotivaID"]);
        }

        private async Task UkloniLokomotivu()
        {
            TaskOP t = JedanTask();
            int? lok = IzabranaLokomotiva();
            if (t == null) return;
            if (!lok.HasValue) { EkranOP.Poruka(this, "Izaberite lokomotivu taska."); return; }
            if (!t.Otvoren) { EkranOP.Poruka(this, "Lokomotive se menjaju na otvorenom tasku."); return; }
            List<TaskLokomotiva> nove = t.Lokomotive.Where(l => l.LokomotivaID != lok.Value)
                .Select(l => new TaskLokomotiva { LokomotivaID = l.LokomotivaID, Broj = l.Broj, Uloga = l.Uloga }).ToList();
            // Kad se ukloni vučna, prva potisna postaje vučna.
            if (nove.Count > 0 && nove.All(l => l.Uloga != TaskLokomotiva.Vucna)) nove[0].Uloga = TaskLokomotiva.Vucna;
            await SacuvajLokomotive(t, nove);
        }

        private async Task PostaviVucnu()
        {
            TaskOP t = JedanTask();
            int? lok = IzabranaLokomotiva();
            if (t == null) return;
            if (!lok.HasValue) { EkranOP.Poruka(this, "Izaberite lokomotivu taska."); return; }
            if (!t.Otvoren) { EkranOP.Poruka(this, "Lokomotive se menjaju na otvorenom tasku."); return; }
            List<TaskLokomotiva> nove = t.Lokomotive.Select(l => new TaskLokomotiva
            {
                LokomotivaID = l.LokomotivaID,
                Broj = l.Broj,
                Uloga = l.LokomotivaID == lok.Value ? TaskLokomotiva.Vucna : TaskLokomotiva.Potisak
            }).ToList();
            await SacuvajLokomotive(t, nove);
        }

        private static DateTimePicker DatumPrazno(MaliDijalog dlg, string natpis, DateTime? vrednost)
        {
            DateTimePicker d = dlg.Datum(natpis, vrednost ?? DateTime.Now, true);
            d.ShowCheckBox = true;
            d.Checked = vrednost.HasValue;
            return d;
        }

        private static DateTime? Vrednost(DateTimePicker d)
        {
            if (!d.Checked) return null;
            DateTime v = d.Value;
            return new DateTime(v.Year, v.Month, v.Day, v.Hour, v.Minute, 0);
        }

        private async Task Vremena()
        {
            TaskOP t = JedanTask();
            if (t == null) return;
            if (t.Status == StatusTaska.Storniran) { EkranOP.Poruka(this, "Storniran task se ne menja."); return; }
            // ETA se ne unosi: (ATD, a bez njega ETD) + trajanje; sledeći taskovi pravca polaze kad prethodni stigne (ATA, inače ETA).
            var dlg = new MaliDijalog("Vremena · task " + t.ID + " · ETA = ATD (ili ETD) + " + TaskPravila.TekstTrajanja(t.TrajanjeMin));
            DateTimePicker etd = DatumPrazno(dlg, "ETD (planirani polazak)", t.ETD), atd = DatumPrazno(dlg, "ATD (stvarni polazak)", t.ATD),
                ata = DatumPrazno(dlg, "ATA (stvarni dolazak, prenosi se u ETD sledećeg taska)", t.ATA);
            using (dlg)
            {
                if (!dlg.Prikazi(this)) return;
            }
            DateTime? vEtd = Vrednost(etd), vAtd = Vrednost(atd), vAta = Vrednost(ata);
            List<TaskOP> pre = null, posle = null;
            await Radnja(() => { pre = TaskRepo.TaskoviJobsa(t); TaskRepo.SacuvajVremena(t, vEtd, vAtd, vAta); posle = TaskRepo.TaskoviJobsa(t); });
            await PonudiRadnaMesta(pre, posle);
        }

        // Pravilo 8.16: posle promene vremena javlja radna mesta koja više ne prate vremena taskova; korisnik bira šta se pomera.
        private async Task PonudiRadnaMesta(List<TaskOP> pre, List<TaskOP> posle)
        {
            if (!IsDisposed && await DijalogRadnaMesta.Ponudi(this, pre, posle)) await OsveziTaskove();
        }

        private async Task Lansiraj()
        {
            TaskOP t = JedanTask();
            if (t == null) return;
            await Radnja(() => TaskRepo.PromeniStatus(t, StatusTaska.Lansiran));
        }

        private async Task Zavrsi()
        {
            TaskOP t = JedanTask();
            if (t == null) return;
            if (t.Status != StatusTaska.Lansiran) { EkranOP.Poruka(this, "Završava se samo lansiran task."); return; }
            var dlg = new MaliDijalog("Završetak · task " + t.ID);
            DateTimePicker atd = dlg.Datum("ATD (stvarni polazak)", t.ATD ?? t.ETD ?? DateTime.Now, true);
            DateTimePicker ata = dlg.Datum("ATA (stvarni dolazak)", t.ATA ?? DateTime.Now, true);
            using (dlg)
            {
                if (!dlg.Prikazi(this)) return;
            }
            DateTime? vAtd = Vrednost(atd), vAta = Vrednost(ata);
            List<TaskOP> pre = null, posle = null;
            await Radnja(() => { pre = TaskRepo.TaskoviJobsa(t); TaskRepo.PromeniStatus(t, StatusTaska.Zavrsen, vAtd, vAta); posle = TaskRepo.TaskoviJobsa(t); });
            await PonudiRadnaMesta(pre, posle);
        }

        private async Task VratiUOtvoren()
        {
            TaskOP t = JedanTask();
            if (t == null) return;
            await Radnja(() => TaskRepo.PromeniStatus(t, StatusTaska.Otvoren));
        }

        private async Task Storniraj()
        {
            TaskOP t = JedanTask();
            if (t == null) return;
            if (!EkranOP.Potvrdi(this, "Stornirati task " + t.ID + " (" + Naziv(t.OdID) + " – " + Naziv(t.DoID) + ")?")) return;
            await Radnja(() => TaskRepo.PromeniStatus(t, StatusTaska.Storniran));
        }

        // Predlog stanice početka rada i vremena za ulogu: po pravilu vrste taska (OP_054), a bez njega
        // prijem i manevra sat pre polaska, predaja u krajnjoj stanici sat posle dolaska, ostali vožnja.
        private void PredlogMesta(TaskOP t, TaskOsoba m)
        {
            RadnaMestaTaska.PredlogZaUlogu(t, m, pravilaOsoblja);
        }

        // Vrsta taska u natpisu izabranog taska; bez sačuvane vrste prikazuje se predlog iz stanica.
        private string OpisVrste(TaskOP t)
        {
            if (pravilaOsoblja == null) return "";
            string v = RadnaMestaTaska.Vrsta(t, pravilaOsoblja);
            return v == null ? "" : " · Vrsta: " + pravilaOsoblja.NazivVrste(v) + (t.VrstaTaska == null ? " (predlog)" : "");
        }

        // Radno mesto taska: uloga (samo kod novog), stanica sa rute taska, vreme i napomena.
        private bool UrediMesto(TaskOP t, TaskOsoba m, bool novo)
        {
            List<int> stanice = t.Stanice.Select(s => s.StanicaID).Distinct().ToList();
            if (!stanice.Contains(m.StanicaID)) stanice.Insert(0, m.StanicaID);
            var dlg = new MaliDijalog((novo ? "Novo radno mesto" : TaskOsoba.NazivUloge(m.Uloga)) + " · task " + t.ID);
            ComboBox uloga = dlg.Izbor("Radno mesto", TaskOsoba.Uloge.Select(TaskOsoba.NazivUloge).ToArray());
            uloga.SelectedIndex = Array.IndexOf(TaskOsoba.Uloge, m.Uloga);
            uloga.Enabled = novo;
            ComboBox stanica = dlg.Izbor("Stanica početka rada", stanice.Select(Naziv).ToArray());
            stanica.SelectedIndex = stanice.IndexOf(m.StanicaID);
            DateTimePicker od = dlg.Datum("Od", m.Od, true), doV = dlg.Datum("Do", m.Do, true);
            TextBox napomena = dlg.Tekst(novo ? "Napomena (za „Ostali“: koji posao)" : "Napomena");
            napomena.Text = m.Napomena ?? "";
            // Nova uloga menja predlog stanice i vremena.
            uloga.SelectedIndexChanged += (s, e) =>
            {
                m.Uloga = TaskOsoba.Uloge[uloga.SelectedIndex];
                PredlogMesta(t, m);
                stanica.SelectedIndex = Math.Max(0, stanice.IndexOf(m.StanicaID));
                od.Value = m.Od;
                doV.Value = m.Do;
            };
            using (dlg)
            {
                if (!dlg.Prikazi(this)) return false;
            }
            m.Uloga = TaskOsoba.Uloge[uloga.SelectedIndex];
            m.StanicaID = stanice[stanica.SelectedIndex];
            m.Od = Vrednost(od).Value;
            m.Do = Vrednost(doV).Value;
            m.Napomena = napomena.Text.Trim().Length == 0 ? null : napomena.Text.Trim();
            return true;
        }

        private async Task DodajMesto()
        {
            TaskOP t = JedanTask();
            if (t == null) return;
            var m = new TaskOsoba { TaskID = t.ID, Uloga = Pravila.PonudaOsoblja.UlogaMasinovodja };
            PredlogMesta(t, m);
            if (!UrediMesto(t, m, true)) return;
            await Radnja(() => TaskRepo.SacuvajOsobu(t, m));
        }

        private TaskOsoba IzabranoMesto(TaskOP t)
        {
            DataRow r = EkranOP.Izabran(tabOsoblje);
            return r == null ? null : t.Osoblje.FirstOrDefault(x => x.ID == Convert.ToInt32(r["ID"]));
        }

        private async Task IzmeniMesto()
        {
            TaskOP t = JedanTask();
            if (t == null) return;
            TaskOsoba m = IzabranoMesto(t);
            if (m == null) { EkranOP.Poruka(this, "Izaberite radno mesto."); return; }
            if (!UrediMesto(t, m, false)) return;
            await Radnja(() => TaskRepo.SacuvajOsobu(t, m));
        }

        private async Task UkloniMesto()
        {
            TaskOP t = JedanTask();
            if (t == null) return;
            TaskOsoba m = IzabranoMesto(t);
            if (m == null) { EkranOP.Poruka(this, "Izaberite radno mesto."); return; }
            if (!EkranOP.Potvrdi(this, "Ukloniti radno mesto „" + TaskOsoba.NazivUloge(m.Uloga) + ", " + Naziv(m.StanicaID) + "“ sa taska " + t.ID + "?")) return;
            await Radnja(() => TaskRepo.ObrisiOsobu(t, m));
        }

        // Radna mesta po pravilima vrste taska za izabrane taskove; postojeća mesta ostaju, dodaju se samo čekirana.
        private async Task PopuniMesta()
        {
            List<TaskOP> lista = IzabraniTaskovi();
            if (lista.Count == 0) { EkranOP.Poruka(this, "Izaberite task."); return; }
            if (pravilaOsoblja == null) { EkranOP.Poruka(this, "Popunjavanje radnih mesta traži skriptu OP_054_TaskOsobljeAuto.sql na bazi."); return; }
            List<TaskOP> zaPopunu = lista.Where(t => (t.Status == StatusTaska.Otvoren || t.Status == StatusTaska.Lansiran) && t.AktivanPlan).ToList();
            if (zaPopunu.Count == 0) { EkranOP.Poruka(this, "Radna mesta se dodaju otvorenom ili lansiranom tasku aktivnom za planiranje."); return; }
            // Pravilo 8.20: manevristi svih taskova oko perioda izabranih (ekran može biti filtriran), da se u stanici ne doda drugi.
            List<DateTime> polasci = zaPopunu.Where(t => t.Od.HasValue).Select(t => t.Od.Value).ToList();
            DateTime odM = polasci.Count > 0 ? polasci.Min().AddDays(-1) : DateTime.Today.AddDays(-1), doM = polasci.Count > 0 ? polasci.Max().AddDays(2) : DateTime.Today.AddDays(2);
            List<RadnaMestaTaska.ManevristaUStanici> manevristi = null;
            await EkranOP.Ucitaj(this, () => TaskRepo.Manevristi(odM, doM), r => manevristi = r);
            if (manevristi == null) return;
            List<Tuple<TaskOP, string, List<TaskOsoba>>> izbor;
            using (var dlg = new DijalogPopuniMesta(zaPopunu, pravilaOsoblja, Naziv, manevristi))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                izbor = dlg.Izbor;
            }
            int preskoceno = lista.Count - zaPopunu.Count;
            await Radnja(() => { foreach (var x in izbor) TaskRepo.PopuniOsoblje(x.Item1, x.Item2, x.Item3); },
                "Dodato radnih mesta: " + izbor.Sum(x => x.Item3.Count) + (izbor.Count > 1 ? " (taskova: " + izbor.Count + ")" : "") + "."
                + (preskoceno > 0 ? " Preskočeno taskova (nisu otvoreni ili aktivni): " + preskoceno + "." : ""));
        }

        // Lokomotive taska; posle upisa poruka o mašinovođama dodatnih lokomotiva i pomoćniku (pravilo 8.15).
        // Sa kandidatom iz druge stanice pravi se i rezi vožnja: ruta i trase do polazne stanice, upis u istoj transakciji,
        // pa zahtev za ad hoc trasu za delove bez trase (kao kod izbora rute).
        private async Task SacuvajLokomotive(TaskOP t, List<TaskLokomotiva> nove, KandidatTaska rezija = null)
        {
            List<string> upozorenja = null;
            PlanKontekst k = kontekst;
            await Radnja(() =>
            {
                var pre = new List<string>();
                RezijskaVoznjaOP r = rezija != null && k != null ? TaskRepo.PripremiReziVoznju(k, t, rezija, pre) : null;
                upozorenja = TaskRepo.SacuvajLokomotive(t, nove, r == null ? null : new[] { r });
                upozorenja.InsertRange(0, pre);
                if (r != null && r.Task.ID > 0)
                {
                    upozorenja.Insert(0, "Rezi vožnja lokomotive " + rezija.Lokomotiva.Broj + ": task " + r.Task.ID + ", " + Naziv(r.Task.OdID) + " → " + Naziv(r.Task.DoID)
                        + " (" + Bro(r.Task.Km, " km") + "), ETD " + Vreme(r.Task.ETD) + ", ETA " + Vreme(r.Task.ETA) + ".");
                    TaskRepo.ZatraziAdHocReziVoznje(t, r, Naziv, upozorenja);
                }
            });
            if (upozorenja != null && upozorenja.Count > 0 && !IsDisposed) EkranOP.Poruka(this, string.Join("\n", upozorenja));
        }

        // Konkretnu osobu za radna mesta taska bira Ponuda osoblja; po zatvaranju se taskovi čitaju iznova.
        private void OdaberiOsoblje()
        {
            TaskOP t = JedanTask();
            if (t == null) return;
            if (t.Osoblje.Count == 0) { EkranOP.Poruka(this, "Task nema radna mesta. Dodajte mašinovođu ili pregledača, pa odaberite osoblje."); return; }
            var f = new frmOPPonudaOsoblja(null, t.ID);
            if (!f.Pravo) { f.Dispose(); return; }
            f.FormClosed += (s, e) => { if (!IsDisposed) { var _ = OsveziTaskove(); } };
            f.Show(this);
        }

        // Gantogram zauzetosti lokomotiva ili osoblja za period ekrana; dvoklik na task u gantogramu ga bira ovde.
        private void OtvoriGantogram(frmOPGanttTaskova.Vrsta v)
        {
            if (kontekst == null) { EkranOP.Poruka(this, "Sačekajte da se taskovi učitaju."); return; }
            var f = new frmOPGanttTaskova(v, PeriodOd, PeriodDo.AddDays(-1), kontekst, taskovi.ToList(), IzaberiTask);
            f.Show(this);
        }

        // Planiranje, status (u putu, rasformirana) i ručna lokacija lokomotiva; posle promene ponuda za task čita novi kontekst.
        private void OtvoriLokomotive()
        {
            bool promenjeno;
            using (var dlg = new DijalogLokomotivePlaniranje())
            {
                dlg.ShowDialog(this);
                promenjeno = dlg.Promenjeno;
            }
            if (promenjeno && !IsDisposed) { var _ = Osvezi(); }
        }

        private void IzaberiTask(int id)
        {
            if (IsDisposed) return;
            TaskOP t = taskovi.FirstOrDefault(x => x.ID == id);
            if (t == null) { EkranOP.Poruka(this, "Task " + id + " nije u periodu ekrana. Osvežite taskove."); return; }
            izaberiPosle = id;
            PrikaziTaskove();
            Activate();
        }
    }
}
