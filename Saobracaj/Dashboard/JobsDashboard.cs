using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Agenti_jobs;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Tema;
using Saobracaj.Tema.Controls;

namespace Saobracaj.Dashboard
{
    // Početna strana: pregled aktivnih JOBS-a (planiranje.OP_Jobs), isti skup koji prikazuje ekran JOBS bez „Svi JOBS“:
    // svi poslovi osim predatih (Status <> 7). Najave (dbo.Najava) se ovde više ne čitaju (korisnik 31.12.2026).
    // Samo čitanje. Crta se GDI+-om, boje i fontovi iz Tema.Theme; raspored po uzoru na TerminalPriv dashboard (SaobracajMTA).
    // Klik na traku, deo prstena ili stubić filtrira ostale kartice; ponovni klik ili čip „✕“ poništava filter.
    public class JobsDashboard : UserControl
    {
        // ---------- podaci ----------
        private sealed class Red
        {
            public int ID, Status, Kola;
            public int? IzNajave;                              // OP_Jobs.IzvornaNajavaID
            public decimal Bruto, Neto;                        // zbir oba pravca
            public bool Rid, Tovareno;
            public DateTime? Etd;
            public int Stanica1, Stanica3;                     // dbo.stanice: preuzimanje i predaja
            public int? Stanica2;                              // istovar; samo kod posla sa dva pravca
            public decimal Bruto1, Bruto2;
            public decimal? Km;                                // po mreži planiranja, zbir pravaca; null kad stanica nije u mreži ili puta nema
            public decimal? Btkm;                              // bruto tonski km: km pravca × bruto pravca
            public readonly string[] K = new string[BrojDimenzija];
        }

        private sealed class Stavka
        {
            public string Kljuc;
            public int Broj;
            public decimal Bruto;
            public bool Ostalo;
        }

        private const int DPlatilac = 0, DStatus = 1, DTip = 2, DPolazak = 3, DStarost = 4, DTaskovi = 5, DRelacija = 6, DPreuzimanje = 7, DPredaja = 8,
            DPreuzimaOd = 9, DPredaje = 10, DNhm = 11;
        private const int BrojDimenzija = 12;
        private static readonly string[] NaziviDimenzija =
            { "Platilac", "Status", "Vrsta prevoza", "Polazak", "Otvoren", "Taskovi", "Relacija", "Preuzimanje", "Predaja", "Preuzima od", "Predaje operateru", "NHM" };

        // Lista poslova ispod kartica: kolone, udeo u širini, poravnanje desno za brojeve.
        private static readonly string[] KoloneListe = { "Šifra", "Iz najave", "Status", "Platilac", "Relacija", "Taskovi", "Preuzima od", "Bruto t", "Km", "Btkm", "Kola", "ETD" };
        private static readonly float[] SirineListe = { .055f, .055f, .11f, .13f, .16f, .085f, .10f, .06f, .05f, .075f, .04f, .08f };
        private static readonly bool[] DesnoListe = { true, true, false, false, false, false, false, true, true, true, true, true };
        private const int NajviseRedovaListe = 300;
        private static readonly string[] Polasci = { "kasni", "danas", "sutra", "2–7 dana", "kasnije", "bez datuma" };
        private static readonly string[] Starosti = { "do 7 dana", "8–14 dana", "15–30 dana", "31–90 dana", "preko 90" };
        private static readonly string[] StanjaTaskova = { "bez taskova", "otvoreni taskovi", "taskovi završeni" };
        // Statusi pre polaska (StatusVoza): 0 bez statusa, 1 Najava, 2 Najava prevoznika, 4 Nije pokrenuto. Samo kod njih ETD govori da li se kasni.
        private static readonly int[] StatusiPrePolaska = { 0, 1, 2, 4 };
        // Neto do 1 t je prazan pravac (prazna kola se upisuju sa netom 0,01).
        private const decimal NetoPrazno = 1m;
        // Pravo na dashboard je pravo na ekran JOBS (frmOPJobs.code).
        private const string KodFormeJobs = "frmOPJobs";
        private const int OsvezavanjeMs = 60000;

        private readonly string korisnik;
        private List<Red> _redovi = new List<Red>();
        private readonly Dictionary<string, int> _redosledStatusa = new Dictionary<string, int>();
        private List<string> _statusiRedom = new List<string>();   // svi statusi po šifri: boja statusa ne zavisi od filtera
        private int _sortKolona = 2;
        private bool _sortOpadajuce;
        private int? _izabraniJob;
        private DateTime _serverSada = DateTime.Now;
        private DateTime _osvezeno = DateTime.MinValue;
        private string _greska;
        private bool? _imaPravo;
        private bool _ucitava;
        private bool _meraBruto;
        private readonly string[] _filter = new string[BrojDimenzija];

        // izvedeno (Preracunaj)
        private readonly List<Stavka>[] _raspodele = new List<Stavka>[BrojDimenzija];
        private int _ukupno, _bezTaskova, _kola, _rid, _tovareno, _prazno, _cekaPolazak, _kasniPolazak, _bezDatumaPolaska;
        private decimal _bruto, _neto;

        // ---------- izgled ----------
        private static readonly float Skala = Theme.Dp(1000) / 1000f;
        private static readonly Font FVeliki = NoviFont("Manrope Medium", 24f, "Segoe UI Light", 26f);
        private static readonly Font FPrsten = NoviFont("Manrope Medium", 16f, "Segoe UI Light", 18f);
        private static Font FPozdrav => Theme.Naslovni(20f);
        private static Font FNaslov => Theme.Tekstualni(10f, true);
        private static Font FTekst => Theme.Tekstualni(9.5f);
        private static Font FMali => Theme.Tekstualni(8.5f);
        private static Font FBroj => Theme.Tekstualni(9.5f, true);
        private static Font FDugme => Theme.Tekstualni(9f, true);

        private static readonly Color Sekundarna = Theme.Mesaj(Color.White, Theme.Primarna, .42);
        private static readonly Color Staza = Theme.Mesaj(Color.White, Theme.Pozadina2, .75);
        private static readonly Color Isticanje = Theme.SvetloNaBordo;

        // ---------- animacija i miš ----------
        private readonly Timer _tajmer = new Timer { Interval = 16 };
        private readonly Timer _osvezavanje = new Timer { Interval = OsvezavanjeMs };
        private readonly ToolTip _savet = new ToolTip();
        private DateTime _pocetakAnimacije = DateTime.MinValue;
        private float _anim = 1f;                             // 0..1 pojavljivanje i punjenje
        private string _hoverKljuc;
        private float _vidljivoOd, _vidljivoDo;               // vidljivi deo (logičke koordinate), za listu poslova
        private string _tekstSaveta;
        private readonly List<KeyValuePair<RectangleF, string>> _pogoci = new List<KeyValuePair<RectangleF, string>>();
        // Prsten statusa: pogodak po uglu, ne po pravougaoniku.
        private PointF _prstenCentar;
        private float _prstenUnutra, _prstenSpolja;
        private readonly List<Tuple<float, float, string>> _prstenDelovi = new List<Tuple<float, float, string>>();

        public event EventHandler OtvoriJobs;
        // Dvoklik na red liste: šifra posla koji treba otvoriti na ekranu JOBS.
        public event EventHandler<int> OtvoriJob;

        public JobsDashboard(string korisnik)
        {
            this.korisnik = (korisnik ?? "").Trim();
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Pozadina;
            AutoScroll = true;
            Name = "JobsDashboard";
            for (int d = 0; d < BrojDimenzija; d++) _raspodele[d] = new List<Stavka>();

            _tajmer.Tick += (s, e) => Korak();
            _osvezavanje.Tick += (s, e) => { if (Prikazan) UcitajAsync(); };
            _osvezavanje.Start();
        }

        private static float D(float v) { return v * Skala; }

        private static Font NoviFont(string porodica, float velicina, string zamena, float velicinaZamene)
        {
            FontFamily f = Theme.Porodica(porodica);
            return f != null ? new Font(f, velicina, FontStyle.Regular, GraphicsUnit.Point) : new Font(zamena, velicinaZamene, FontStyle.Regular, GraphicsUnit.Point);
        }

        private static bool Animacije => Theme.AnimacijeUkljucene;

        // Vidi se na ekranu: kontrola je prikazana, a glavni prozor nije umanjen.
        private bool Prikazan
        {
            get
            {
                if (IsDisposed || !Visible || !IsHandleCreated) return false;
                Form f = FindForm();
                return f == null || f.WindowState != FormWindowState.Minimized;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _tajmer.Dispose();
                _osvezavanje.Dispose();
                _savet.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            if (!DesignMode && Visible) UcitajAsync();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (!DesignMode && Prikazan && (DateTime.Now - _osvezeno).TotalSeconds > 30)
                UcitajAsync();
        }

        // ================= UČITAVANJE =================
        private sealed class Rezultat
        {
            public bool Pravo;
            public List<Red> Redovi;
            public DateTime Sada;
        }

        private async void UcitajAsync()
        {
            if (_ucitava) return;
            _ucitava = true;
            PokreniTajmer();
            Invalidate();
            bool? pravo = _imaPravo;
            try
            {
                Rezultat rez = await Task.Run(() => Ucitaj(pravo));
                if (IsDisposed) return;
                _imaPravo = rez.Pravo;
                _greska = null;
                _osvezeno = DateTime.Now;
                if (rez.Pravo)
                {
                    _redovi = rez.Redovi;
                    _serverSada = rez.Sada;
                    _redosledStatusa.Clear();
                    foreach (Red r in _redovi)
                        if (!_redosledStatusa.ContainsKey(r.K[DStatus])) _redosledStatusa[r.K[DStatus]] = r.Status;
                    _statusiRedom = _redosledStatusa.OrderBy(p => p.Value).Select(p => p.Key).ToList();
                    if (_izabraniJob.HasValue && !_redovi.Any(r => r.ID == _izabraniJob.Value)) _izabraniJob = null;
                    // Filter na vrednost koje više nema (npr. posao predat) se poništava.
                    for (int d = 0; d < BrojDimenzija; d++)
                        if (_filter[d] != null && !_redovi.Any(r => r.K[d] == _filter[d])) _filter[d] = null;
                }
                Preracunaj();
                PocniAnimaciju();
            }
            catch (Exception ex)
            {
                if (IsDisposed) return;
                _greska = "Podaci nisu učitani: " + ex.Message;
            }
            finally
            {
                _ucitava = false;
                if (!IsDisposed) Invalidate();
            }
        }

        private static Rezultat Ucitaj(bool? pravo)
        {
            var rez = new Rezultat { Redovi = new List<Red>(), Sada = DateTime.Now };
            rez.Pravo = pravo ?? PravaRepo.Ucitaj(KodFormeJobs).Pristup;
            if (!rez.Pravo) return rez;
            using (var c = Db.Open())
            {
                bool imaTip = Db.Table(c, null, "SELECT OBJECT_ID(N'dbo.TipSaobPrevoza', N'U') AS T").Rows[0]["T"] != DBNull.Value;
                DataTable t = Db.Table(c, null,
                    "SELECT j.ID, j.Status, sv.Opis AS StatusNaziv, j.IzvornaNajavaID, RTRIM(pl.PaNaziv) AS Platilac, RTRIM(po.PaNaziv) AS PreuzimaOd, RTRIM(pd.PaNaziv) AS Predaje, " +
                    (imaTip ? "tp.Naziv" : "CAST(NULL AS nvarchar(100))") + " AS Tip, " +
                    "j.Stanica1ID, j.Stanica2ID, j.Stanica3ID, RTRIM(s1.Opis) AS Stanica1, RTRIM(s2.Opis) AS Stanica2, RTRIM(s3.Opis) AS Stanica3, j.ETD, " +
                    "ISNULL(j.Bruto1, 0) AS Bruto1, ISNULL(j.Bruto2, 0) AS Bruto2, ISNULL(j.Neto1, 0) AS Neto1, ISNULL(j.Neto2, 0) AS Neto2, " +
                    "ISNULL(j.BrojKola1, 0) AS Kola1, ISNULL(j.BrojKola2, 0) AS Kola2, ISNULL(j.RIDBroj1, N'') AS Rid1, ISNULL(j.RIDBroj2, N'') AS Rid2, " +
                    "RTRIM(n1.Broj) AS Nhm1, RTRIM(n2.Broj) AS Nhm2, tk.Taskova, tk.Otvorenih, " +
                    // Posao prenet iz najave je otvoren od prvog upisa najave, ne od prenosa u JOBS.
                    "COALESCE(lg.Prvi, j.Kreirano) AS Prvi " +
                    "FROM planiranje.OP_Jobs j " +
                    "LEFT JOIN dbo.Partnerji pl ON pl.PaSifra = j.PlatilacID " +
                    "LEFT JOIN dbo.Partnerji po ON po.PaSifra = j.PreuzimaOdID " +
                    "LEFT JOIN dbo.Partnerji pd ON pd.PaSifra = j.PredajeOperateruID " +
                    "LEFT JOIN dbo.stanice s1 ON s1.ID = j.Stanica1ID LEFT JOIN dbo.stanice s2 ON s2.ID = j.Stanica2ID LEFT JOIN dbo.stanice s3 ON s3.ID = j.Stanica3ID " +
                    "LEFT JOIN dbo.NHM n1 ON n1.ID = j.NHM1 LEFT JOIN dbo.NHM n2 ON n2.ID = j.NHM2 " +
                    "OUTER APPLY (SELECT TOP 1 RTRIM(x.Opis) AS Opis FROM dbo.StatusVoza x WHERE x.ID = j.Status) sv " +
                    (imaTip ? "OUTER APPLY (SELECT TOP 1 RTRIM(x.Naziv) AS Naziv FROM dbo.TipSaobPrevoza x WHERE x.ID = j.TipPrevozaID) tp " : "") +
                    "OUTER APPLY (SELECT MIN(l.Datum) AS Prvi FROM dbo.NajavaLog l WHERE j.IzvornaNajavaID IS NOT NULL AND l.ID = j.IzvornaNajavaID) lg " +
                    // Taskovi kao na ekranu JOBS: nestornirani, i od njih otvoreni i lansirani.
                    "OUTER APPLY (SELECT COUNT(DISTINCT tn.TaskID) AS Taskova, COUNT(DISTINCT CASE WHEN t.Status IN (N'OTVOREN', N'LANSIRAN') THEN tn.TaskID END) AS Otvorenih " +
                    "FROM planiranje.OP_TaskNajava tn JOIN planiranje.OP_Task t ON t.ID = tn.TaskID WHERE tn.NajavaID = j.ID AND t.Status <> N'STORNIRAN') tk " +
                    // Isti skup kao podrazumevana lista ekrana JOBS (bez „Svi JOBS“): bez predatih.
                    "WHERE j.Status <> @predato",
                    "@predato", JobsRepo.StatusPredato);
                rez.Sada = Convert.ToDateTime(Db.Table(c, null, "SELECT GETDATE() AS Sada").Rows[0]["Sada"]);

                foreach (DataRow r in t.Rows)
                {
                    bool dvaPravca = !r.IsNull("Stanica2ID");
                    var red = new Red
                    {
                        ID = Convert.ToInt32(r["ID"]),
                        Status = Convert.ToInt32(r["Status"]),
                        IzNajave = r.IsNull("IzvornaNajavaID") ? (int?)null : Convert.ToInt32(r["IzvornaNajavaID"]),
                        Etd = r.IsNull("ETD") ? (DateTime?)null : Convert.ToDateTime(r["ETD"]),
                        Stanica1 = Convert.ToInt32(r["Stanica1ID"]),
                        Stanica2 = dvaPravca ? Convert.ToInt32(r["Stanica2ID"]) : (int?)null,
                        Stanica3 = Convert.ToInt32(r["Stanica3ID"]),
                        Bruto1 = Convert.ToDecimal(r["Bruto1"]),
                        // Drugi pravac (roba 2) važi samo kad posao ima stanicu istovara, kao na ekranu JOBS.
                        Bruto2 = dvaPravca ? Convert.ToDecimal(r["Bruto2"]) : 0m
                    };
                    decimal neto1 = Convert.ToDecimal(r["Neto1"]), neto2 = dvaPravca ? Convert.ToDecimal(r["Neto2"]) : 0m;
                    red.Bruto = red.Bruto1 + red.Bruto2;
                    red.Neto = neto1 + neto2;
                    red.Kola = Convert.ToInt32(r["Kola1"]) + (dvaPravca ? Convert.ToInt32(r["Kola2"]) : 0);
                    red.Rid = Tekst(r, "Rid1", "").Length > 0 || (dvaPravca && Tekst(r, "Rid2", "").Length > 0);
                    red.Tovareno = neto1 > NetoPrazno || neto2 > NetoPrazno;

                    string s1 = Tekst(r, "Stanica1", "(bez stanice)"), s3 = Tekst(r, "Stanica3", "(bez stanice)");
                    string nhm1 = Tekst(r, "Nhm1", ""), nhm2 = dvaPravca ? Tekst(r, "Nhm2", "") : "";
                    red.K[DPlatilac] = Tekst(r, "Platilac", "(bez platioca)");
                    red.K[DStatus] = Tekst(r, "StatusNaziv", "Status " + red.Status);
                    red.K[DTip] = Tekst(r, "Tip", "(nije definisano)");
                    red.K[DPolazak] = Array.IndexOf(StatusiPrePolaska, red.Status) >= 0 ? PolazakKorpa(red.Etd, rez.Sada) : null;
                    red.K[DStarost] = StarostKorpa(Convert.ToDateTime(r["Prvi"]), rez.Sada);
                    int taskova = r.IsNull("Taskova") ? 0 : Convert.ToInt32(r["Taskova"]), otvorenih = r.IsNull("Otvorenih") ? 0 : Convert.ToInt32(r["Otvorenih"]);
                    red.K[DTaskovi] = taskova == 0 ? StanjaTaskova[0] : otvorenih > 0 ? StanjaTaskova[1] : StanjaTaskova[2];
                    red.K[DRelacija] = s1 + (dvaPravca ? " → " + Tekst(r, "Stanica2", "(bez stanice)") : "") + " → " + s3;
                    red.K[DPreuzimanje] = s1;
                    red.K[DPredaja] = s3;
                    red.K[DPreuzimaOd] = Tekst(r, "PreuzimaOd", "(nije uneto)");
                    red.K[DPredaje] = Tekst(r, "Predaje", "(nije uneto)");
                    // NHM pravca 1, a kod dva pravca sa različitom robom oba („pravac 1 / pravac 2“).
                    red.K[DNhm] = nhm2.Length == 0 || nhm2 == nhm1 ? (nhm1.Length > 0 ? nhm1 : "(bez NHM)") : (nhm1.Length > 0 ? nhm1 : "–") + " / " + nhm2;
                    rez.Redovi.Add(red);
                }
                KmPoMrezi(c, rez.Redovi);
            }
            return rez;
        }

        // Km po mreži planiranja: isti graf kao Ponude i Planiranje (OP_MrezaVeza, bez KiM, najkraći put), po pravcima posla:
        // stanica 1 → stanica 2 → stanica 3 (bez stanice 2: 1 → 3). Stanica posla (dbo.stanice) je čvor preko OP_Stanice.IzvorniID
        // (i duplikata). Km i btkm ostaju prazni kad bilo koji pravac nema put.
        private static void KmPoMrezi(System.Data.SqlClient.SqlConnection c, List<Red> redovi)
        {
            if (Db.Table(c, null, "SELECT OBJECT_ID(N'planiranje.OP_MrezaVeza', N'U') AS T").Rows[0]["T"] == DBNull.Value) return;
            var cvor = new Dictionary<int, int>();
            foreach (DataRow r in Db.Table(c, null,
                "SELECT x.IzvorniID, COALESCE(x.DuplikatOd, x.ID) AS ID FROM planiranje.OP_Stanice x WHERE x.IzvorniID IS NOT NULL " +
                "ORDER BY CASE WHEN x.DuplikatOd IS NULL THEN 0 ELSE 1 END, x.ID").Rows)
            {
                int izvorni = Convert.ToInt32(r["IzvorniID"]);
                if (!cvor.ContainsKey(izvorni)) cvor[izvorni] = Convert.ToInt32(r["ID"]);
            }
            Graf graf = PonudeRepo.Mreza();
            var izracunato = new Dictionary<long, decimal?>();
            Func<int, int, decimal?> km = (od, ka) =>
            {
                int a, b;
                if (!cvor.TryGetValue(od, out a) || !cvor.TryGetValue(ka, out b)) return null;
                long par = ((long)a << 32) | (uint)b;
                decimal? v;
                if (!izracunato.TryGetValue(par, out v)) izracunato[par] = v = a == b ? 0m : PonudeKm.Km(graf, a, b);
                return v;
            };
            foreach (Red r in redovi)
            {
                decimal? km1 = km(r.Stanica1, r.Stanica2 ?? r.Stanica3);
                decimal? km2 = r.Stanica2.HasValue ? km(r.Stanica2.Value, r.Stanica3) : 0m;
                if (!km1.HasValue || !km2.HasValue) continue;
                r.Km = km1 + km2;
                r.Btkm = km1 * r.Bruto1 + km2 * r.Bruto2;
            }
        }

        private static string Tekst(DataRow r, string kolona, string prazno)
        {
            string s = r.IsNull(kolona) ? "" : Convert.ToString(r[kolona]).Trim();
            return s.Length == 0 ? prazno : s;
        }

        private static string PolazakKorpa(DateTime? etd, DateTime sada)
        {
            if (!etd.HasValue || etd.Value.Year < 2000) return Polasci[5];
            int dana = (int)(etd.Value.Date - sada.Date).TotalDays;
            if (dana < 0) return Polasci[0];
            if (dana == 0) return Polasci[1];
            if (dana == 1) return Polasci[2];
            if (dana <= 7) return Polasci[3];
            return Polasci[4];
        }

        // Starost od upisa posla, a za posao prenet iz najave od prvog zapisa najave u NajavaLog.
        private static string StarostKorpa(DateTime prvi, DateTime sada)
        {
            double dana = (sada - prvi).TotalDays;
            if (dana < 7) return Starosti[0];
            if (dana < 15) return Starosti[1];
            if (dana < 31) return Starosti[2];
            if (dana < 91) return Starosti[3];
            return Starosti[4];
        }

        // ================= RAČUNANJE =================
        // Red prolazi sve filtere osim filtera dimenzije "osim" (kartica izabrane dimenzije i dalje pokazuje sve svoje stavke).
        private bool Prolazi(Red r, int osim)
        {
            for (int d = 0; d < BrojDimenzija; d++)
                if (d != osim && _filter[d] != null && r.K[d] != _filter[d]) return false;
            return true;
        }

        private decimal Vrednost(Stavka s) { return _meraBruto ? s.Bruto : s.Broj; }

        private List<Stavka> Raspodela(int dim)
        {
            var lista = _redovi.Where(r => r.K[dim] != null && Prolazi(r, dim))
                .GroupBy(r => r.K[dim])
                .Select(g => new Stavka { Kljuc = g.Key, Broj = g.Count(), Bruto = g.Sum(r => r.Bruto) })
                .ToList();
            if (dim == DPolazak || dim == DStarost)
            {
                string[] redosled = dim == DPolazak ? Polasci : Starosti;
                return redosled.Select(k => lista.FirstOrDefault(s => s.Kljuc == k) ?? new Stavka { Kljuc = k }).ToList();
            }
            if (dim == DStatus)
                return lista.OrderBy(s => RedosledStatusa(s.Kljuc)).ToList();
            return lista.OrderByDescending(x => Vrednost(x)).ThenBy(s => s.Kljuc, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        private int RedosledStatusa(string naziv)
        {
            int id;
            return _redosledStatusa.TryGetValue(naziv, out id) ? id : int.MaxValue;
        }

        private void Preracunaj()
        {
            for (int d = 0; d < BrojDimenzija; d++) _raspodele[d] = Raspodela(d);
            List<Red> f = _redovi.Where(r => Prolazi(r, -1)).ToList();
            _ukupno = f.Count;
            _bezTaskova = f.Count(r => r.K[DTaskovi] == StanjaTaskova[0]);
            _bruto = f.Sum(r => r.Bruto);
            _neto = f.Sum(r => r.Neto);
            _kola = f.Sum(r => r.Kola);
            _rid = f.Count(r => r.Rid);
            _tovareno = f.Count(r => r.Tovareno);
            _prazno = f.Count - _tovareno;
            _cekaPolazak = f.Count(r => r.K[DPolazak] != null);
            _kasniPolazak = f.Count(r => r.K[DPolazak] == Polasci[0]);
            _bezDatumaPolaska = f.Count(r => r.K[DPolazak] == Polasci[5]);
        }

        private bool ImaFiltera => _filter.Any(x => x != null);

        // ================= ANIMACIJA =================
        private void PocniAnimaciju()
        {
            if (!Animacije) { _anim = 1f; return; }
            _anim = 0f;
            _pocetakAnimacije = DateTime.Now;
            PokreniTajmer();
        }

        private void PokreniTajmer() { if (!_tajmer.Enabled) _tajmer.Start(); }

        private void Korak()
        {
            bool radi = _ucitava;
            if (_anim < 1f)
            {
                _anim = Math.Min(1f, (float)((DateTime.Now - _pocetakAnimacije).TotalMilliseconds / 1000.0));
                radi = true;
            }
            if (!radi) _tajmer.Stop();
            Invalidate();
        }

        private static float Ublazi(float t) { t = Math.Max(0, Math.Min(1, t)); return 1f - (float)Math.Pow(1 - t, 3); }

        // Napredak kartice i: kartice se pojavljuju redom, sa pomakom od 70 ms.
        private float Lok(int i) { return Ublazi((_anim * 1.5f - i * 0.07f) / 0.6f); }

        // ================= CRTANJE: pomoćno =================
        private static Color A(Color c, float a) { return Color.FromArgb((int)(c.A * Math.Max(0, Math.Min(1, a))), c); }

        private static GraphicsPath Zaobljen(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            if (d <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        private static readonly StringFormat SfLevo = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter, LineAlignment = StringAlignment.Center };
        private static readonly StringFormat SfDesno = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };
        private static readonly StringFormat SfSredina = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };

        private static void Pisi(Graphics g, string s, Font f, Color c, RectangleF r, StringFormat sf)
        {
            if (r.Width <= 1 || r.Height <= 1) return;
            using (var b = new SolidBrush(c)) g.DrawString(s, f, b, r, sf);
        }

        private string Format(decimal v) { return _meraBruto ? v.ToString("N0") + " t" : v.ToString("N0"); }

        private static string Procenat(decimal deo, decimal ukupno)
        {
            return ukupno <= 0 ? "0%" : Math.Round(100m * deo / ukupno).ToString("0") + "%";
        }

        private void Pogodak(RectangleF r, string kljuc) { _pogoci.Add(new KeyValuePair<RectangleF, string>(r, kljuc)); }

        private bool Hover(string kljuc) { return _hoverKljuc == kljuc; }

        private static string KljucFiltera(int dim, string vrednost) { return "f:" + dim + ":" + vrednost; }

        private void Kartica(Graphics g, RectangleF r, int i, bool tamna = false)
        {
            float a = Lok(i);
            var rr = new RectangleF(r.X, r.Y + (1 - a) * D(14), r.Width, r.Height);
            using (var sen = Zaobljen(new RectangleF(rr.X, rr.Y + D(3), rr.Width, rr.Height), D(16)))
            using (var bs = new SolidBrush(A(Color.FromArgb(40, Theme.Najtamnija), a * 0.35f)))
                g.FillPath(bs, sen);
            using (var p = Zaobljen(rr, D(16)))
            {
                if (tamna)
                {
                    using (var b = new LinearGradientBrush(rr, A(Theme.Tamna, a), A(Theme.Najtamnija, a), 60f)) g.FillPath(b, p);
                }
                else
                {
                    using (var b = new SolidBrush(A(Color.White, a))) g.FillPath(b, p);
                    using (var pen = new Pen(A(Theme.Linija, a))) g.DrawPath(pen, p);
                }
            }
        }

        private RectangleF Unutra(RectangleF r, int i)
        {
            float a = Lok(i);
            return new RectangleF(r.X + D(20), r.Y + (1 - a) * D(14) + D(16), r.Width - D(40), r.Height - D(32));
        }

        private void NaslovKartice(Graphics g, RectangleF u, float a, string naslov, string pod, bool tamna)
        {
            Pisi(g, naslov, FNaslov, A(tamna ? Color.White : Theme.Tekst, a), new RectangleF(u.X, u.Y, u.Width, D(20)), SfLevo);
            Pisi(g, pod, FMali, A(tamna ? Theme.ObaveznoIvica : Theme.TekstSporedni, a), new RectangleF(u.X, u.Y + D(20), u.Width, D(18)), SfLevo);
        }

        private void Prazno(Graphics g, RectangleF u, float a, bool tamna = false)
        {
            string t = _imaPravo == false ? "Nemate pravo na pregled JOBS-a."
                : _greska != null ? "Podaci nisu dostupni."
                : _ucitava && _redovi.Count == 0 ? "Učitavanje…"
                : _redovi.Count == 0 ? "Nema aktivnih poslova."
                : "Nema poslova za izabrane filtere.";
            Pisi(g, t, FTekst, A(tamna ? Theme.ObaveznoIvica : Theme.TekstSporedni, a), new RectangleF(u.X, u.Y + D(52), u.Width, D(24)), SfLevo);
        }

        // Bez stavki, ili sve stavke na nuli (npr. filter isključio sve), kartica pokazuje poruku umesto praznog grafikona.
        private bool NemaStavki(List<Stavka> stavke) { return stavke.Count == 0 || stavke.All(s => s.Broj == 0); }

        // Najviše "mesta" stavki; ostale se sabiraju u jednu šrafiranu „Ostalo“ (ne filtrira).
        private List<Stavka> Skrati(List<Stavka> stavke, int mesta)
        {
            if (stavke.Count <= mesta) return stavke;
            var ostatak = stavke.Skip(mesta - 1).ToList();
            var lista = stavke.Take(mesta - 1).ToList();
            lista.Add(new Stavka { Kljuc = "Ostalo (" + ostatak.Count + ")", Broj = ostatak.Sum(s => s.Broj), Bruto = ostatak.Sum(s => s.Bruto), Ostalo = true });
            return lista;
        }

        // ================= CRTANJE =================
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.TranslateTransform(AutoScrollPosition.X, AutoScrollPosition.Y);
            _vidljivoOd = -AutoScrollPosition.Y;
            _vidljivoDo = _vidljivoOd + ClientSize.Height;
            _pogoci.Clear();
            _prstenDelovi.Clear();

            float M = D(28), G = D(16);
            float minW = D(1000);
            float W = Math.Max(ClientSize.Width, minW), H = Math.Max(ClientSize.Height, D(640));
            float x0 = M, wUnutra = W - 2 * M;

            float hTraka = D(196);
            Zaglavlje(g, new RectangleF(0, 0, W, hTraka), M);

            // KPI red prelazi preko donje ivice bordo trake.
            float y = hTraka - D(48), hK = D(114);
            float wk = (wUnutra - 3 * G) / 4f;
            KpiKartica(g, new RectangleF(x0, y, wk, hK), 0, "Aktivni JOBS", _ukupno, "", Ikona.Aktovka, null,
                _bezTaskova > 0 ? "bez taskova: " + _bezTaskova.ToString("N0") : "svi imaju taskove", false, true);
            KpiKartica(g, new RectangleF(x0 + (wk + G), y, wk, hK), 1, "Bruto", _bruto, " t", null, "teg",
                "neto " + _neto.ToString("N0") + " t · RID: " + _rid.ToString("N0"), false, false);
            KpiKartica(g, new RectangleF(x0 + 2 * (wk + G), y, wk, hK), 2, "Broj kola", _kola, "", null, "vagon",
                "tovareno: " + _tovareno.ToString("N0") + " · prazno: " + _prazno.ToString("N0") + " " + RecPosao(_prazno), false, false);
            KpiKartica(g, new RectangleF(x0 + 3 * (wk + G), y, wk, hK), 3, "Čeka polazak", _cekaPolazak, "", Ikona.Sat, null,
                "kasni: " + _kasniPolazak.ToString("N0") + " · bez ETD: " + _bezDatumaPolaska.ToString("N0"), _kasniPolazak > 0, false);

            // Dva reda kartica popunjavaju ekran, treći je ispod (skrol).
            float yr = y + hK + G;
            float hRed = Math.Max(D(270), (H - yr - M - G) / 2f);
            float w1 = (wUnutra - 2 * G) * 0.37f, w2 = (wUnutra - 2 * G) * 0.33f, w3 = wUnutra - 2 * G - w1 - w2;
            float xa = x0, xb = x0 + w1 + G, xc = x0 + w1 + w2 + 2 * G;

            KarticaTrake(g, new RectangleF(xa, yr, w1, hRed), 4, DPlatilac, "JOBS po platiocu", BrojStavki(DPlatilac, "platilac", "platioca", "platilaca") + " · klik na traku filtrira ostale kartice");
            KarticaStatus(g, new RectangleF(xb, yr, w2, hRed), 5);
            KarticaLista(g, new RectangleF(xc, yr, w3, hRed), 6, DTip, "Vrsta prevoza", "unutrašnji, uvoz, izvoz, tranzit", true);

            float yr2 = yr + hRed + G;
            KarticaStubici(g, new RectangleF(xa, yr2, w1, hRed), 7, DPolazak, "Planirani polazak (ETD)", "poslovi pre polaska (Najava, Najava prevoznika, Nije pokrenuto)", k => k == 0 || k == 5);
            KarticaStubici(g, new RectangleF(xb, yr2, w2, hRed), 8, DStarost, "Koliko dugo su otvoreni", "od upisa posla (preneti: od upisa najave)", k => k == 4);
            KarticaLista(g, new RectangleF(xc, yr2, w3, hRed), 9, DTaskovi, "Taskovi", "nestornirani taskovi posla; otvoreni = otvoren ili lansiran", false);

            float yr3 = yr2 + hRed + G;
            KarticaTrake(g, new RectangleF(xa, yr3, w1, hRed), 10, DRelacija, "Relacije", "stanica 1 → (stanica 2 →) stanica 3");
            KarticaLista(g, new RectangleF(xb, yr3, w2, hRed), 11, DPreuzimanje, "Stanice preuzimanja", BrojStavki(DPreuzimanje, "stanica", "stanice", "stanica") + " · stanica 1", false);
            KarticaLista(g, new RectangleF(xc, yr3, w3, hRed), 12, DPredaja, "Stanice predaje", BrojStavki(DPredaja, "stanica", "stanice", "stanica") + " · stanica 3", false);

            float yr4 = yr3 + hRed + G;
            KarticaTrake(g, new RectangleF(xa, yr4, w1, hRed), 13, DPreuzimaOd, "Preuzima od", BrojStavki(DPreuzimaOd, "operater", "operatera", "operatera"));
            KarticaLista(g, new RectangleF(xb, yr4, w2, hRed), 14, DPredaje, "Predaje operateru", BrojStavki(DPredaje, "operater", "operatera", "operatera"), false);
            KarticaLista(g, new RectangleF(xc, yr4, w3, hRed), 15, DNhm, "NHM", BrojStavki(DNhm, "šifra", "šifre", "šifara") + " · roba pravca 1 (i 2)", false);

            float yr5 = yr4 + hRed + G;
            float hLista = KarticaJobs(g, new RectangleF(x0, yr5, wUnutra, 0), 16);

            var min = new Size((int)minW, (int)(yr5 + hLista + M));
            if (AutoScrollMinSize != min) AutoScrollMinSize = min;
        }

        private string BrojStavki(int dim, string jedan, string dva, string pet)
        {
            int n = _raspodele[dim].Count(s => s.Broj > 0);
            return n.ToString("N0") + " " + Rec(n, jedan, dva, pet);
        }

        // Padež uz broj: 1 platilac, 2 platioca, 5 platilaca (11–14 kao 5).
        private static string Rec(int n, string jedan, string dva, string pet)
        {
            int k = n % 100;
            return k >= 11 && k <= 14 ? pet : n % 10 == 1 ? jedan : n % 10 >= 2 && n % 10 <= 4 ? dva : pet;
        }

        private static string RecPosao(int n) { return Rec(n, "posao", "posla", "poslova"); }

        // ---------- zaglavlje (bordo traka) ----------
        private void Zaglavlje(Graphics g, RectangleF r, float m)
        {
            var okvir = Rectangle.Round(r);
            BordoPozadina.Crtaj(g, okvir, 18f, new Point(okvir.Right - (int)D(90), -(int)D(40)), (int)D(340), Theme.Sjaj, 190);
            float k = r.Width / 1200f, v = r.Height / 420f;
            using (var linija = new Pen(Color.FromArgb(30, Color.White)))
                foreach (float pomak in new[] { 0f, 30f, 60f, 340f, 370f, 400f })
                    g.DrawLine(linija, (pomak - 40) * k, 430 * v, (pomak + 700) * k, -10 * v);

            DateTime d = _serverSada;
            string[] dani = { "nedelja", "ponedeljak", "utorak", "sreda", "četvrtak", "petak", "subota" };
            string pozdrav = d.Hour < 11 ? "Dobro jutro" : d.Hour < 18 ? "Dobar dan" : "Dobro veče";

            float x = r.X + m;
            Pisi(g, "Kepi  /", FTekst, Theme.RozeNaBordo, new RectangleF(x, D(18), D(90), D(20)), SfLevo);
            float sirina = g.MeasureString("Kepi  /", FTekst).Width;
            Pisi(g, "Dashboard", Theme.Tekstualni(9.5f, true), Color.White, new RectangleF(x + sirina, D(18), D(120), D(20)), SfLevo);
            Pisi(g, pozdrav + (korisnik.Length > 0 ? ", " + korisnik : ""), FPozdrav, Color.White, new RectangleF(x - D(2), D(40), D(560), D(40)), SfLevo);
            Pisi(g, dani[(int)d.DayOfWeek] + ", " + d.ToString("dd.MM.yyyy") + " · aktivni JOBS, bez predatih", Theme.Tekstualni(10f), Theme.SvetloNaBordo,
                new RectangleF(x, D(80), D(560), D(22)), SfLevo);

            // Dugmad desno: Osveži, Otvori JOBS, izbor mere.
            float desno = r.Right - m, vrh = D(20), h = D(34);
            var osvezi = new RectangleF(desno - D(108), vrh, D(108), h);
            float ugao = _ucitava ? (float)(DateTime.Now.TimeOfDay.TotalMilliseconds * 0.36 % 360) : 0f;
            StakleDugme(g, osvezi, _ucitava ? "Učitavam…" : "Osveži", Ikona.Osvezi, ugao, "refresh");
            var otvori = new RectangleF(osvezi.X - D(10) - D(138), vrh, D(138), h);
            StakleDugme(g, otvori, "Otvori JOBS", Ikona.Lista, 0f, "open");

            var mera = new RectangleF(otvori.X - D(10) - D(214), vrh, D(214), h);
            using (var p = Zaobljen(mera, h / 2))
            {
                using (var b = new SolidBrush(Color.FromArgb(26, Color.White))) g.FillPath(b, p);
                using (var pen = new Pen(Color.FromArgb(60, Color.White))) g.DrawPath(pen, p);
            }
            string[] mere = { "Broj poslova", "Bruto (t)" };
            for (int i = 0; i < 2; i++)
            {
                var seg = new RectangleF(mera.X + D(3) + i * (mera.Width - D(6)) / 2, mera.Y + D(3), (mera.Width - D(6)) / 2, h - D(6));
                bool izabran = (i == 1) == _meraBruto;
                if (izabran || Hover("m:" + i))
                    using (var p = Zaobljen(seg, seg.Height / 2))
                    using (var b = new SolidBrush(izabran ? Color.White : Color.FromArgb(30, Color.White)))
                        g.FillPath(b, p);
                Pisi(g, mere[i], FDugme, izabran ? Theme.Primarna : Color.White, seg, SfSredina);
                Pogodak(seg, "m:" + i);
            }

            string stanje = _greska ?? (_osvezeno == DateTime.MinValue ? "" : "Osveženo " + _osvezeno.ToString("HH:mm:ss") + " · samo pregled, ništa se ne menja");
            Pisi(g, stanje, _greska != null ? Theme.Tekstualni(9f, true) : FMali, _greska != null ? Color.White : Theme.RozeNaBordo,
                new RectangleF(mera.X - D(200), vrh + h + D(8), desno - mera.X + D(200), D(18)), SfDesno);

            // Čipovi filtera, ili uputstvo kad filtera nema.
            float cy = D(106), ch = D(28), cx = x;
            if (!ImaFiltera)
            {
                Pisi(g, "Klik na traku, deo prstena ili stubić filtrira sve kartice po toj vrednosti.", FMali, Theme.RozeNaBordo, new RectangleF(cx, cy, D(560), ch), SfLevo);
                return;
            }
            for (int dim = 0; dim < BrojDimenzija; dim++)
            {
                if (_filter[dim] == null) continue;
                string t = NaziviDimenzija[dim] + ": " + _filter[dim] + "   ✕";
                float w = Math.Min(D(360), g.MeasureString(t, FDugme).Width + D(26));
                if (cx + w > desno) break;
                var cip = new RectangleF(cx, cy, w, ch);
                string kljuc = "x:" + dim;
                using (var p = Zaobljen(cip, ch / 2))
                using (var b = new SolidBrush(Hover(kljuc) ? Theme.SvetloNaBordo : Color.White))
                    g.FillPath(b, p);
                Pisi(g, t, FDugme, Theme.Primarna, new RectangleF(cip.X + D(12), cip.Y, cip.Width - D(20), cip.Height), SfLevo);
                Pogodak(cip, kljuc);
                cx += w + D(8);
            }
            if (_filter.Count(f => f != null) > 1)
            {
                var sve = new RectangleF(cx, cy, D(110), ch);
                Pisi(g, "Poništi sve", Theme.Tekstualni(9f, true), Hover("xall") ? Color.White : Theme.RozeNaBordo, sve, SfLevo);
                Pogodak(sve, "xall");
            }
        }

        private void StakleDugme(Graphics g, RectangleF r, string tekst, Ikona ikona, float ugao, string kljuc)
        {
            bool hov = Hover(kljuc);
            using (var p = Zaobljen(r, r.Height / 2))
            {
                using (var b = new SolidBrush(Color.FromArgb(hov ? 52 : 26, Color.White))) g.FillPath(b, p);
                using (var pen = new Pen(Color.FromArgb(60, Color.White))) g.DrawPath(pen, p);
            }
            var ik = new RectangleF(r.X + D(14), r.Y + (r.Height - D(16)) / 2, D(16), D(16));
            GraphicsState st = g.Save();
            if (ugao != 0)
            {
                g.TranslateTransform(ik.X + ik.Width / 2, ik.Y + ik.Height / 2);
                g.RotateTransform(ugao);
                g.TranslateTransform(-(ik.X + ik.Width / 2), -(ik.Y + ik.Height / 2));
            }
            Ikone.Crtaj(g, ikona, ik, Color.White, 2f);
            g.Restore(st);
            Pisi(g, tekst, FDugme, Color.White, new RectangleF(ik.Right + D(8), r.Y, r.Right - ik.Right - D(14), r.Height), SfLevo);
            Pogodak(r, kljuc);
        }

        // ---------- KPI ----------
        private void KpiKartica(Graphics g, RectangleF r, int i, string naziv, decimal vrednost, string jedinica, Ikona? ikona, string mojaIkona,
            string pod, bool istakniPod, bool glavna)
        {
            Kartica(g, r, i);
            float a = Lok(i);
            RectangleF u = Unutra(r, i);
            Pisi(g, naziv, FNaslov, A(Theme.TekstSporedni, a), new RectangleF(u.X, u.Y, u.Width - D(40), D(20)), SfLevo);

            var krug = new RectangleF(u.Right - D(34), u.Y - D(4), D(34), D(34));
            using (var b = new SolidBrush(A(glavna ? Theme.Primarna : Theme.SvetloNaBordo, a))) g.FillEllipse(b, krug);
            var ik = new RectangleF(krug.X + D(8), krug.Y + D(8), D(18), D(18));
            Color bojaIkone = A(glavna ? Color.White : Theme.Primarna, a);
            if (ikona.HasValue) Ikone.Crtaj(g, ikona.Value, ik, bojaIkone, 2f);
            else MojaIkona(g, mojaIkona, ik, bojaIkone);

            // Bez podataka nula bi izgledala kao stvaran broj: „…“ dok se učitava, „–“ bez prava ili baze.
            if (_imaPravo == false || (_redovi.Count == 0 && (_greska != null || _ucitava || _osvezeno == DateTime.MinValue)))
            {
                Pisi(g, _imaPravo != false && _greska == null ? "…" : "–", FVeliki, A(Theme.TekstSporedni, a), new RectangleF(u.X - D(2), u.Y + D(20), u.Width, D(46)), SfLevo);
                return;
            }
            decimal prikaz = Math.Round(vrednost * (decimal)Lok(i));
            string broj = prikaz.ToString("N0");
            Color bojaBroja = glavna ? Theme.Primarna : Theme.Tekst;
            var mesto = new RectangleF(u.X - D(2), u.Y + D(20), u.Width, D(46));
            Pisi(g, broj, FVeliki, A(bojaBroja, a), mesto, SfLevo);
            if (jedinica.Length > 0)
            {
                float w = g.MeasureString(broj, FVeliki).Width;
                Pisi(g, jedinica.Trim(), Theme.Tekstualni(12f, true), A(Theme.TekstSporedni, a), new RectangleF(mesto.X + w - D(4), mesto.Y + D(10), D(40), mesto.Height - D(10)), SfLevo);
            }
            Pisi(g, pod, istakniPod ? Theme.Tekstualni(8.5f, true) : FMali, A(istakniPod ? Theme.Primarna : Theme.TekstSporedni, a),
                new RectangleF(u.X, u.Bottom - D(18), u.Width, D(18)), SfLevo);
        }

        // Ikone koje tema nema (mreža 24 x 24, isti potez kao Ikone).
        private static void MojaIkona(Graphics g, string naziv, RectangleF r, Color boja)
        {
            GraphicsState st = g.Save();
            g.TranslateTransform(r.X, r.Y);
            g.ScaleTransform(r.Width / 24f, r.Height / 24f);
            using (var p = new Pen(boja, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                if (naziv == "teg")
                {
                    g.DrawEllipse(p, 9.5f, 3f, 5f, 5f);
                    g.DrawPolygon(p, new[] { new PointF(6.5f, 8f), new PointF(17.5f, 8f), new PointF(20.5f, 21f), new PointF(3.5f, 21f) });
                }
                else if (naziv == "vagon")
                {
                    g.DrawRectangle(p, 3f, 6f, 18f, 10f);
                    g.DrawLine(p, 1.5f, 16f, 22.5f, 16f);
                    g.DrawEllipse(p, 5f, 17f, 4f, 4f);
                    g.DrawEllipse(p, 15f, 17f, 4f, 4f);
                }
            }
            g.Restore(st);
        }

        // ---------- trake: naziv | traka | broj (platioci, relacije) ----------
        private void KarticaTrake(Graphics g, RectangleF r, int i, int dim, string naslov, string pod)
        {
            Kartica(g, r, i);
            float a = Lok(i);
            RectangleF u = Unutra(r, i);
            NaslovKartice(g, u, a, naslov, pod, false);
            List<Stavka> sve = _raspodele[dim];
            if (NemaStavki(sve)) { Prazno(g, u, a); return; }

            float visinaReda = D(30);
            int mesta = Math.Max(1, (int)((u.Height - D(50)) / visinaReda));
            List<Stavka> prikaz = Skrati(sve, mesta);
            decimal max = Math.Max(1, prikaz.Max(x => Vrednost(x))), zbir = Math.Max(1, sve.Sum(x => Vrednost(x)));
            float sirinaNaziva = Math.Min(D(230), u.Width * 0.40f), sirinaBroja = _meraBruto ? D(118) : D(86);
            float staza = u.Width - sirinaNaziva - sirinaBroja - D(8);
            float y = u.Y + D(48);
            bool filtrirano = _filter[dim] != null;
            for (int k = 0; k < prikaz.Count; k++)
            {
                Stavka s = prikaz[k];
                string kljuc = KljucFiltera(dim, s.Kljuc);
                bool izabran = !s.Ostalo && _filter[dim] == s.Kljuc;
                bool hov = !s.Ostalo && Hover(kljuc);
                var red = new RectangleF(u.X - D(8), y - D(2), u.Width + D(16), visinaReda - D(2));
                if (hov || izabran)
                    using (var pr = Zaobljen(red, D(10)))
                    using (var b = new SolidBrush(Isticanje)) g.FillPath(b, pr);

                float la = Math.Max(0, Math.Min(1, a * 1.2f - k * 0.04f));
                Pisi(g, s.Kljuc, izabran ? FBroj : FTekst, A(izabran ? Theme.Primarna : Theme.Tekst, la), new RectangleF(u.X, y, sirinaNaziva - D(8), visinaReda - D(6)), SfLevo);

                var tr = new RectangleF(u.X + sirinaNaziva, y + D(6), staza, D(13));
                using (var pr = Zaobljen(tr, tr.Height / 2)) using (var b = new SolidBrush(A(Staza, la))) g.FillPath(b, pr);
                float w = Math.Max(D(10), staza * (float)(Vrednost(s) / max)) * Ublazi(_anim * 1.2f - k * 0.05f);
                if (w > 1 && Vrednost(s) > 0)
                {
                    var pun = new RectangleF(tr.X, tr.Y, Math.Max(w, D(6)), tr.Height);
                    using (var pr = Zaobljen(pun, tr.Height / 2))
                    {
                        if (s.Ostalo)
                        {
                            using (var hb = new HatchBrush(HatchStyle.WideUpwardDiagonal, A(Theme.Primarna, la), A(Color.White, la))) g.FillPath(hb, pr);
                            using (var pen = new Pen(A(Theme.Primarna, la))) g.DrawPath(pen, pr);
                        }
                        else
                        {
                            Color boja = izabran || hov ? Theme.Primarna : filtrirano ? Theme.LinijaHover : Sekundarna;
                            using (var b = new SolidBrush(A(boja, la))) g.FillPath(b, pr);
                        }
                    }
                }
                Pisi(g, Format(Vrednost(s)) + "  " + Procenat(Vrednost(s), zbir), FBroj, A(Theme.Tekst, la), new RectangleF(u.Right - sirinaBroja, y, sirinaBroja, visinaReda - D(6)), SfDesno);
                if (!s.Ostalo) Pogodak(red, kljuc);
                y += visinaReda;
            }
        }

        // ---------- lista: naziv i broj, tanka traka ispod (vrsta prevoza, stanice, granični prelazi) ----------
        private void KarticaLista(Graphics g, RectangleF r, int i, int dim, string naslov, string pod, bool tamna)
        {
            Kartica(g, r, i, tamna);
            float a = Lok(i);
            RectangleF u = Unutra(r, i);
            NaslovKartice(g, u, a, naslov, pod, tamna);
            List<Stavka> sve = _raspodele[dim];
            if (NemaStavki(sve)) { Prazno(g, u, a, tamna); return; }

            float visinaReda = D(36);
            int mesta = Math.Max(1, (int)((u.Height - D(48)) / visinaReda));
            List<Stavka> prikaz = Skrati(sve, mesta);
            decimal max = Math.Max(1, prikaz.Max(x => Vrednost(x))), zbir = Math.Max(1, sve.Sum(x => Vrednost(x)));
            Color tekst = tamna ? Color.White : Theme.Tekst;
            Color stazaBoja = tamna ? Color.FromArgb(40, Color.White) : Staza;
            float sirinaBroja = _meraBruto ? D(118) : D(86);
            bool filtrirano = _filter[dim] != null;
            float y = u.Y + D(48);
            for (int k = 0; k < prikaz.Count; k++)
            {
                Stavka s = prikaz[k];
                string kljuc = KljucFiltera(dim, s.Kljuc);
                bool izabran = !s.Ostalo && _filter[dim] == s.Kljuc;
                bool hov = !s.Ostalo && Hover(kljuc);
                float la = Math.Max(0, Math.Min(1, a * 1.2f - k * 0.04f));
                var red = new RectangleF(u.X - D(8), y - D(3), u.Width + D(16), visinaReda - D(2));
                if (hov || izabran)
                    using (var pr = Zaobljen(red, D(10)))
                    using (var b = new SolidBrush(tamna ? Color.FromArgb(34, Color.White) : Isticanje)) g.FillPath(b, pr);

                Pisi(g, s.Kljuc, izabran ? FBroj : FTekst, A(izabran && !tamna ? Theme.Primarna : tekst, la), new RectangleF(u.X, y, u.Width - sirinaBroja, D(17)), SfLevo);
                Pisi(g, Format(Vrednost(s)) + "  " + Procenat(Vrednost(s), zbir), FBroj, A(tekst, la), new RectangleF(u.Right - sirinaBroja, y, sirinaBroja, D(17)), SfDesno);
                var tr = new RectangleF(u.X, y + D(20), u.Width, D(7));
                using (var pr = Zaobljen(tr, tr.Height / 2)) using (var b = new SolidBrush(A(stazaBoja, la))) g.FillPath(b, pr);
                float w = Math.Max(D(7), u.Width * (float)(Vrednost(s) / max)) * Ublazi(_anim * 1.2f - k * 0.05f);
                if (w > 1 && Vrednost(s) > 0)
                    using (var pr = Zaobljen(new RectangleF(tr.X, tr.Y, w, tr.Height), tr.Height / 2))
                    {
                        if (s.Ostalo)
                        {
                            Color c = tamna ? Color.White : Theme.Primarna;
                            using (var hb = new HatchBrush(HatchStyle.WideUpwardDiagonal, A(c, la), A(tamna ? Theme.Tamna : Color.White, la))) g.FillPath(hb, pr);
                            using (var pen = new Pen(A(c, la))) g.DrawPath(pen, pr);
                        }
                        else
                        {
                            Color boja = tamna
                                ? (izabran || hov ? Color.White : filtrirano ? Color.FromArgb(70, Color.White) : Theme.ObaveznoIvica)
                                : (izabran || hov ? Theme.Primarna : filtrirano ? Theme.LinijaHover : Sekundarna);
                            using (var b = new SolidBrush(A(boja, la))) g.FillPath(b, pr);
                        }
                    }
                if (!s.Ostalo) Pogodak(red, kljuc);
                y += visinaReda;
            }
        }

        // ---------- status (prsten + legenda) ----------
        private static Color BojaStatusa(int i)
        {
            // Od najtamnije bordo ka svetloj; status se razlikuje i legendom i brojem.
            Color[] paleta =
            {
                Theme.Najtamnija, Theme.Primarna, Theme.Sjaj, Theme.Mesaj(Color.White, Theme.Primarna, .72), Theme.Mesaj(Color.White, Theme.Primarna, .52),
                Theme.Mesaj(Color.White, Theme.Primarna, .34), Theme.Mesaj(Color.White, Theme.Tekst, .40), Theme.LinijaHover, Theme.Linija
            };
            return paleta[Math.Max(0, Math.Min(i, paleta.Length - 1))];
        }

        // Boja po statusu (redom šifara svih učitanih statusa), pa ista je u prstenu, legendi i listi i kad filter neki status skloni.
        private Color BojaStatusa(string naziv)
        {
            return BojaStatusa(_statusiRedom.IndexOf(naziv));
        }

        private void KarticaStatus(Graphics g, RectangleF r, int i)
        {
            Kartica(g, r, i);
            float a = Lok(i);
            RectangleF u = Unutra(r, i);
            NaslovKartice(g, u, a, "Po statusu", "od najave do predaje", false);
            List<Stavka> stavke = _raspodele[DStatus];
            if (NemaStavki(stavke)) { Prazno(g, u, a); return; }

            decimal zbir = Math.Max(1, stavke.Sum(x => Vrednost(x)));
            // Prsten levo, legenda desno: i sedam statusa staje u karticu na 1366 × 768.
            float prostor = u.Height - D(48);
            float dia = Math.Max(D(90), Math.Min(prostor - D(8), u.Width * 0.34f));
            var krug = new RectangleF(u.X, u.Y + D(48) + Math.Max(0, (prostor - dia) / 2), dia, dia);
            int staje = Math.Max(1, (int)(prostor / D(24)));
            int redovaLegende = stavke.Count <= staje ? stavke.Count : staje - 1;
            float deb = Math.Max(D(12), dia * 0.13f);
            var luk = new RectangleF(krug.X + deb / 2, krug.Y + deb / 2, krug.Width - deb, krug.Height - deb);
            using (var pen = new Pen(A(Staza, a), deb)) g.DrawEllipse(pen, luk);
            _prstenCentar = new PointF(krug.X + dia / 2, krug.Y + dia / 2);
            _prstenSpolja = dia / 2 + D(3);
            _prstenUnutra = dia / 2 - deb - D(3);

            bool filtrirano = _filter[DStatus] != null;
            float pocetak = -90, napredak = Ublazi(_anim * 1.1f);
            for (int k = 0; k < stavke.Count; k++)
            {
                Stavka s = stavke[k];
                float ugao = 360f * (float)(Vrednost(s) / zbir) * napredak;
                string kljuc = KljucFiltera(DStatus, s.Kljuc);
                bool izabran = _filter[DStatus] == s.Kljuc, hov = Hover(kljuc);
                float razmak = stavke.Count(x => Vrednost(x) > 0) > 1 ? 2f : 0f;
                if (ugao > razmak + 0.5f)
                {
                    Color boja = BojaStatusa(s.Kljuc);
                    if (filtrirano && !izabran && !hov) boja = Color.FromArgb(70, boja);
                    using (var pen = new Pen(boja, hov || izabran ? deb + D(4) : deb))
                        g.DrawArc(pen, luk, pocetak + razmak / 2, ugao - razmak);
                }
                _prstenDelovi.Add(Tuple.Create(pocetak, ugao, kljuc));
                pocetak += ugao;
            }
            decimal sredina = filtrirano ? Vrednost(stavke.FirstOrDefault(x => x.Kljuc == _filter[DStatus]) ?? new Stavka()) : zbir;
            Pisi(g, Format(Math.Round(sredina * (decimal)napredak)), FPrsten, Theme.Tekst, new RectangleF(krug.X, krug.Y + dia * 0.30f, krug.Width, dia * 0.26f), SfSredina);
            Pisi(g, filtrirano ? _filter[DStatus] : _meraBruto ? "bruto" : "poslova", FMali, Theme.TekstSporedni, new RectangleF(krug.X + deb, krug.Y + dia * 0.54f, krug.Width - 2 * deb, D(18)), SfSredina);

            float lx = krug.Right + D(14), lw = u.Right - lx;
            float ly = u.Y + D(48) + Math.Max(0, (prostor - (redovaLegende + (stavke.Count > redovaLegende ? 1 : 0)) * D(24)) / 2);
            for (int k = 0; k < redovaLegende; k++)
            {
                Stavka s = stavke[k];
                var red = new RectangleF(lx - D(6), ly, lw + D(12), D(22));
                string kljuc = KljucFiltera(DStatus, s.Kljuc);
                bool izabran = _filter[DStatus] == s.Kljuc;
                if (Hover(kljuc) || izabran) using (var pr = Zaobljen(red, D(8))) using (var b = new SolidBrush(Isticanje)) g.FillPath(b, pr);
                using (var b = new SolidBrush(A(BojaStatusa(s.Kljuc), a))) g.FillEllipse(b, red.X + D(8), red.Y + D(6), D(10), D(10));
                // Uska legenda (glavni prozor na 1366 px) pokazuje samo broj; procenat je u savetu.
                bool uska = lw < D(230);
                float sirinaBroja = uska ? (_meraBruto ? D(76) : D(40)) : (_meraBruto ? D(104) : D(70));
                Pisi(g, s.Kljuc, izabran ? FBroj : FTekst, A(izabran ? Theme.Primarna : Theme.Tekst, a), new RectangleF(red.X + D(24), red.Y, red.Width - D(24) - sirinaBroja - D(6), red.Height), SfLevo);
                Pisi(g, Format(Vrednost(s)) + (uska ? "" : "  " + Procenat(Vrednost(s), zbir)), FBroj, A(Theme.Tekst, a), new RectangleF(red.Right - sirinaBroja - D(6), red.Y, sirinaBroja, red.Height), SfDesno);
                Pogodak(red, kljuc);
                ly += D(24);
            }
            if (stavke.Count > redovaLegende)
                Pisi(g, "+ još " + (stavke.Count - redovaLegende) + " (" + Format(stavke.Skip(redovaLegende).Sum(x => Vrednost(x))) + ")", FMali, Theme.TekstSporedni,
                    new RectangleF(lx + D(18), ly, lw - D(18), D(20)), SfLevo);
        }

        // ---------- stubići (planirani prijem, starost) ----------
        private void KarticaStubici(Graphics g, RectangleF r, int i, int dim, string naslov, string pod, Func<int, bool> srafiran)
        {
            Kartica(g, r, i);
            float a = Lok(i);
            RectangleF u = Unutra(r, i);
            NaslovKartice(g, u, a, naslov, pod, false);
            List<Stavka> stavke = _raspodele[dim];
            if (NemaStavki(stavke)) { Prazno(g, u, a); return; }

            decimal max = Math.Max(1, stavke.Max(x => Vrednost(x)));
            float vrh = u.Y + D(68), dno = u.Bottom - D(24);
            float sirina = u.Width / stavke.Count, sirinaStuba = Math.Min(D(46), sirina * 0.55f);
            bool filtrirano = _filter[dim] != null;
            for (int k = 0; k < stavke.Count; k++)
            {
                Stavka s = stavke[k];
                float cx = u.X + sirina * k + sirina / 2;
                float h = Vrednost(s) <= 0 ? D(3) : Math.Max(D(6), (dno - vrh) * (float)(Vrednost(s) / max)) * Ublazi(_anim * 1.2f - k * 0.06f);
                var stub = new RectangleF(cx - sirinaStuba / 2, dno - h, sirinaStuba, h);
                string kljuc = KljucFiltera(dim, s.Kljuc);
                bool izabran = _filter[dim] == s.Kljuc, hov = Hover(kljuc);
                float bledo = filtrirano && !izabran && !hov ? 0.35f : 1f;
                using (var pr = Zaobljen(stub, Math.Min(D(9), sirinaStuba / 2)))
                {
                    if (Vrednost(s) <= 0)
                    {
                        using (var b = new SolidBrush(A(Staza, a))) g.FillPath(b, pr);
                    }
                    else if (srafiran(k) && !izabran)
                    {
                        // Šrafura nosi značenje (kasni, bez datuma, preko 90 dana): razlikuje se oblikom, ne samo bojom.
                        Color c = k == 5 && dim == DPolazak ? Theme.TekstSporedni : Theme.Primarna;
                        using (var hb = new HatchBrush(HatchStyle.WideUpwardDiagonal, A(c, a * bledo), A(Color.White, a))) g.FillPath(hb, pr);
                        using (var pen = new Pen(A(c, a * bledo))) g.DrawPath(pen, pr);
                    }
                    else
                    {
                        Color boja = izabran || hov ? Theme.Primarna : Sekundarna;
                        using (var b = new SolidBrush(A(boja, a * bledo))) g.FillPath(b, pr);
                    }
                }
                Pisi(g, Format(Vrednost(s)), FBroj, A(Theme.Tekst, a * Math.Max(bledo, 0.6f)), new RectangleF(cx - sirina / 2, stub.Y - D(20), sirina, D(18)), SfSredina);
                // Uski stubići (glavni prozor na 1366 px): manji natpis, da „bez datuma“ i „8–14 dana“ stanu.
                Font natpis = sirina < D(72) ? Theme.Tekstualni(7.5f, izabran) : izabran ? FBroj : FMali;
                Pisi(g, s.Kljuc, natpis, A(izabran ? Theme.Primarna : Theme.TekstSporedni, a), new RectangleF(cx - sirina / 2 - D(2), dno + D(4), sirina + D(4), D(18)), SfSredina);
                if (s.Broj > 0) Pogodak(new RectangleF(cx - sirina / 2, vrh - D(20), sirina, dno - vrh + D(44)), kljuc);
            }
        }

        // ---------- lista poslova (filteri sa kartica važe i za listu) ----------
        private static string Celija(Red n, int kolona)
        {
            switch (kolona)
            {
                case 0: return n.ID.ToString();
                case 1: return n.IzNajave.HasValue ? n.IzNajave.Value.ToString() : "—";
                case 2: return n.K[DStatus];
                case 3: return n.K[DPlatilac];
                case 4: return n.K[DRelacija];
                case 5: return n.K[DTaskovi];
                case 6: return n.K[DPreuzimaOd];
                case 7: return n.Bruto.ToString("N0");
                case 8: return n.Km.HasValue ? n.Km.Value.ToString("N0") : "—";
                case 9: return n.Btkm.HasValue ? n.Btkm.Value.ToString("N0") : "—";
                case 10: return n.Kola.ToString("N0");
                default: return n.Etd.HasValue ? n.Etd.Value.ToString("dd.MM. HH:mm") : "—";
            }
        }

        private List<Red> SortiraniJobs()
        {
            IEnumerable<Red> f = _redovi.Where(r => Prolazi(r, -1));
            Func<Red, IComparable> kljuc;
            switch (_sortKolona)
            {
                case 0: kljuc = r => r.ID; break;
                case 2: kljuc = r => RedosledStatusa(r.K[DStatus]); break;
                case 7: kljuc = r => r.Bruto; break;
                case 8: kljuc = r => r.Km ?? -1m; break;
                case 9: kljuc = r => r.Btkm ?? -1m; break;
                case 10: kljuc = r => r.Kola; break;
                case 1: kljuc = r => r.IzNajave ?? -1; break;
                case 11: kljuc = r => r.Etd ?? DateTime.MaxValue; break;
                default: kljuc = r => Celija(r, _sortKolona); break;
            }
            return (_sortOpadajuce ? f.OrderByDescending(kljuc) : f.OrderBy(kljuc)).ThenByDescending(r => r.ID).ToList();
        }

        // Visina kartice zavisi od broja poslova; vraća je da bi se znao kraj sadržaja (skrol).
        private float KarticaJobs(Graphics g, RectangleF r, int i)
        {
            List<Red> lista = _imaPravo == true ? SortiraniJobs() : new List<Red>();
            int prikaz = Math.Min(lista.Count, NajviseRedovaListe);
            float visinaReda = D(30), zaglavlje = D(32);
            float h = D(32) + D(46) + zaglavlje + Math.Max(2, prikaz) * visinaReda + (lista.Count > prikaz ? D(24) : 0);
            r = new RectangleF(r.X, r.Y, r.Width, h);
            Kartica(g, r, i);
            float a = Lok(i);
            RectangleF u = Unutra(r, i);
            string pod = (lista.Count > prikaz ? "prikazano " + prikaz.ToString("N0") + " od " + lista.Count.ToString("N0") : lista.Count.ToString("N0") + " " + RecPosao(lista.Count))
                + (ImaFiltera ? " po izabranim filterima" : "")
                + " · ukupno " + lista.Sum(n => n.Btkm ?? 0).ToString("N0") + " btkm (km po mreži × bruto)"
                + (lista.Any(n => !n.Km.HasValue) ? ", bez km: " + lista.Count(n => !n.Km.HasValue) : "")
                + " · klik na naslov kolone sortira, dvoklik otvara JOBS";
            NaslovKartice(g, u, a, "JOBS", pod, false);
            if (lista.Count == 0) { Prazno(g, u, a); return h; }

            var x = new float[KoloneListe.Length + 1];
            x[0] = u.X;
            for (int k = 0; k < KoloneListe.Length; k++) x[k + 1] = x[k] + u.Width * SirineListe[k];

            float y = u.Y + D(46);
            var zag = new RectangleF(u.X - D(8), y, u.Width + D(16), zaglavlje);
            using (var pr = Zaobljen(zag, D(8))) using (var b = new SolidBrush(A(Theme.ZaglavljeTabele, a))) g.FillPath(b, pr);
            Font fZag = Theme.Tekstualni(8.5f, true), fCel = Theme.Tekstualni(9f);
            for (int k = 0; k < KoloneListe.Length; k++)
            {
                string t = KoloneListe[k] + (_sortKolona == k ? (_sortOpadajuce ? " ▼" : " ▲") : "");
                var celija = new RectangleF(x[k] + D(4), y, x[k + 1] - x[k] - D(8), zaglavlje);
                bool hov = Hover("s:" + k);
                Pisi(g, t, fZag, A(_sortKolona == k || hov ? Theme.Primarna : Theme.TekstSporedni, a), celija, DesnoListe[k] ? SfDesno : SfLevo);
                Pogodak(new RectangleF(x[k], y, x[k + 1] - x[k], zaglavlje), "s:" + k);
            }
            y += zaglavlje;

            using (var linija = new Pen(A(Staza, a)))
                for (int j = 0; j < prikaz; j++, y += visinaReda)
                {
                    // Crtaju se samo redovi na ekranu.
                    if (y + visinaReda < _vidljivoOd || y > _vidljivoDo) continue;
                    Red n = lista[j];
                    string kljuc = "n:" + n.ID;
                    bool izabran = _izabraniJob == n.ID;
                    var red = new RectangleF(u.X - D(8), y, u.Width + D(16), visinaReda);
                    if (izabran || Hover(kljuc))
                        using (var pr = Zaobljen(red, D(8))) using (var b = new SolidBrush(Isticanje)) g.FillPath(b, pr);
                    else
                        g.DrawLine(linija, u.X, y + visinaReda - 1, u.Right, y + visinaReda - 1);
                    bool kasni = n.K[DPolazak] == Polasci[0];
                    for (int k = 0; k < KoloneListe.Length; k++)
                    {
                        var celija = new RectangleF(x[k] + D(4), y, x[k + 1] - x[k] - D(8), visinaReda);
                        if (k == 2)
                        {
                            using (var b = new SolidBrush(A(BojaStatusa(n.K[DStatus]), a))) g.FillEllipse(b, celija.X, y + (visinaReda - D(9)) / 2, D(9), D(9));
                            celija = new RectangleF(celija.X + D(15), y, celija.Width - D(15), visinaReda);
                        }
                        bool istakni = k == 11 && kasni;
                        Pisi(g, Celija(n, k), istakni || (izabran && k == 0) ? Theme.Tekstualni(9f, true) : fCel, A(istakni ? Theme.Primarna : Theme.Tekst, a), celija, DesnoListe[k] ? SfDesno : SfLevo);
                    }
                    Pogodak(red, kljuc);
                }
            if (lista.Count > prikaz)
                Pisi(g, "+ još " + (lista.Count - prikaz).ToString("N0") + " · suzite izbor filterom na karticama", FMali, A(Theme.TekstSporedni, a), new RectangleF(u.X, y + D(4), u.Width, D(18)), SfLevo);
            return h;
        }

        // ================= MIŠ =================
        private PointF Logicka(Point p) { return new PointF(p.X - AutoScrollPosition.X, p.Y - AutoScrollPosition.Y); }

        private string Pogodi(Point p)
        {
            PointF l = Logicka(p);
            for (int i = _pogoci.Count - 1; i >= 0; i--)
                if (_pogoci[i].Key.Contains(l)) return _pogoci[i].Value;
            // Prsten: rastojanje od centra i ugao od vrha (crta se od -90°, u smeru kazaljke).
            float dx = l.X - _prstenCentar.X, dy = l.Y - _prstenCentar.Y;
            double rast = Math.Sqrt(dx * dx + dy * dy);
            if (_prstenDelovi.Count > 0 && rast >= _prstenUnutra && rast <= _prstenSpolja)
            {
                double ugao = Math.Atan2(dy, dx) * 180 / Math.PI;
                if (ugao < -90) ugao += 360;
                foreach (Tuple<float, float, string> deo in _prstenDelovi)
                    if (ugao >= deo.Item1 && ugao < deo.Item1 + deo.Item2) return deo.Item3;
            }
            return null;
        }

        private string OpisZa(string kljuc)
        {
            if (kljuc == null) return null;
            if (kljuc.StartsWith("f:"))
            {
                int dvotacka = kljuc.IndexOf(':', 2);
                int dim = int.Parse(kljuc.Substring(2, dvotacka - 2));
                string vrednost = kljuc.Substring(dvotacka + 1);
                Stavka s = _raspodele[dim].FirstOrDefault(x => x.Kljuc == vrednost);
                if (s == null) return null;
                decimal zbir = _raspodele[dim].Sum(x => Vrednost(x));
                return NaziviDimenzija[dim] + " " + vrednost + ": " + s.Broj.ToString("N0") + " " + RecPosao(s.Broj) + " · bruto " + s.Bruto.ToString("N0") + " t"
                    + " · " + Procenat(Vrednost(s), zbir) + (_meraBruto ? " bruta" : " poslova")
                    + (_filter[dim] == vrednost ? " · klik poništava filter" : " · klik filtrira");
            }
            if (kljuc.StartsWith("s:")) return "Sortiraj po koloni „" + KoloneListe[int.Parse(kljuc.Substring(2))] + "“ (ponovni klik obrće redosled)";
            if (kljuc.StartsWith("n:")) return "JOBS " + kljuc.Substring(2) + " · dvoklik otvara ekran JOBS";
            if (kljuc == "refresh") return "Ponovo učitaj JOBS iz baze";
            if (kljuc == "open") return "Otvori ekran JOBS";
            if (kljuc == "m:0") return "Brojevi na karticama su broj poslova";
            if (kljuc == "m:1") return "Brojevi na karticama su bruto tone (Bruto pravca 1 i 2 iz JOBS-a)";
            if (kljuc == "xall") return "Poništi sve filtere";
            if (kljuc.StartsWith("x:")) return "Poništi filter";
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            string k = Pogodi(e.Location);
            if (k == _hoverKljuc) return;
            _hoverKljuc = k;
            Cursor = k != null ? Cursors.Hand : Cursors.Default;
            string savet = OpisZa(k);
            if (savet != _tekstSaveta) { _tekstSaveta = savet; _savet.SetToolTip(this, savet ?? ""); }
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverKljuc != null) { _hoverKljuc = null; Invalidate(); }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            string k = Pogodi(e.Location);
            if (k == null) return;
            if (k == "refresh") UcitajAsync();
            else if (k == "open") OtvoriJobs?.Invoke(this, EventArgs.Empty);
            else if (k == "m:0" || k == "m:1") PostaviMeru(k == "m:1");
            else if (k == "xall") { for (int d = 0; d < BrojDimenzija; d++) _filter[d] = null; Filtriraj(); }
            else if (k.StartsWith("x:")) { _filter[int.Parse(k.Substring(2))] = null; Filtriraj(); }
            else if (k.StartsWith("s:"))
            {
                int kolona = int.Parse(k.Substring(2));
                _sortOpadajuce = _sortKolona == kolona && !_sortOpadajuce;
                _sortKolona = kolona;
                Invalidate();
            }
            else if (k.StartsWith("n:")) { _izabraniJob = int.Parse(k.Substring(2)); Invalidate(); }
            else if (k.StartsWith("f:"))
            {
                int dvotacka = k.IndexOf(':', 2);
                int dim = int.Parse(k.Substring(2, dvotacka - 2));
                string vrednost = k.Substring(dvotacka + 1);
                _filter[dim] = _filter[dim] == vrednost ? null : vrednost;
                Filtriraj();
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left) return;
            string k = Pogodi(e.Location);
            if (k != null && k.StartsWith("n:")) OtvoriJob?.Invoke(this, int.Parse(k.Substring(2)));
        }

        private void PostaviMeru(bool bruto)
        {
            if (_meraBruto == bruto) return;
            _meraBruto = bruto;
            Preracunaj();
            PocniAnimaciju();
            Invalidate();
        }

        private void Filtriraj()
        {
            Preracunaj();
            PocniAnimaciju();
            Invalidate();
        }

        // Crtanje zavisi od pomeraja skrola, pa se posle skrola crta ceo prikaz.
        protected override void OnScroll(ScrollEventArgs se)
        {
            base.OnScroll(se);
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            Invalidate();
        }
    }
}
