using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Windows.Forms;
using Saobracaj.Tema;
using Saobracaj.Tema.Controls;

namespace Saobracaj.Mobile
{
    // Dashboard zahteva za godišnji odmor (forma „Analitička forma“, Evidencija rada / Zahtevi), nad istom tabelom koju prikazuje tab „Tabela“.
    // Samo čitanje. Crta se GDI+-om, raspored i stil kao Servis/KvaroviDashboard.
    // Mera je broj dana (DopustStavke.Ukupno), osim kartice trajanja koja broji zahteve.
    // Godina je godina prava (Dopust.DoLeto), ne godina korišćenja; meseci su po početku odmora (VremeOd), jan te godine – jun naredne.
    // Preostalo = pravo (Dopust.DoSkupaj) − svi zahtevi te godine, samo za aktivne radnike; na njega deluju samo filteri godine, radnog mesta i radnika.
    public class OdmoriDashboard : UserControl
    {
        // ---------- podaci ----------
        private sealed class Red
        {
            public int ID, Sifra, Godina, Dana, StatusID;
            public DateTime? Od, Do;
            public string Napomena;
            public readonly string[] K = new string[BrojDimenzija];
        }

        private sealed class Pravo
        {
            public int Sifra, Godina, Dana;
            public string Radnik, RadnoMesto;
        }

        private sealed class Stavka
        {
            public string Kljuc, Natpis;
            public int Broj, Zahteva;
            public bool Ostalo;
        }

        private sealed class Preostalo
        {
            public string Radnik;
            public int Pravo, Iskorisceno;
            public bool Ostalo;
            public int Ostaje { get { return Pravo - Iskorisceno; } }
        }

        // StatusGodmora kao u frmEvidencijaGodišnjihOdmora; 0 = status nije izabran.
        private static readonly string[] NaziviStatusa = { "Bez statusa", "Zahtevano", "Planirano", "Prihvaćeno", "Realizovano", "Odbijeno" };

        private const int DGodina = 0, DMesec = 1, DStatus = 2, DRadnoMesto = 3, DRadnik = 4, DOdobrio = 5, DTrajanje = 6, DStanje = 7;
        private const int BrojDimenzija = 8;
        private static readonly string[] NaziviDimenzija =
            { "Godina", "Mesec", "Status", "Radno mesto", "Radnik", "Odobrio", "Trajanje", "Stanje" };
        private static readonly string[] Trajanja = { "0 dana", "1 dan", "2–3", "4–5", "6–10", "11–15", "16+" };
        private static readonly string[] Meseci = { "jan", "feb", "mar", "apr", "maj", "jun", "jul", "avg", "sep", "okt", "nov", "dec" };
        private const string UToku = "U toku", Predstoji = "Predstoji", Zavrsen = "Završen";

        private static readonly string[] KoloneListe = { "ID", "Godina", "Radnik", "Radno mesto", "Od", "Do", "Dana", "Status", "Odobrio", "Napomena" };
        private static readonly float[] SirineListe = { .05f, .055f, .14f, .13f, .075f, .075f, .045f, .09f, .12f, .22f };
        private static readonly bool[] DesnoListe = { true, true, false, false, true, true, true, false, false, false };
        private const int KolonaOd = 4, KolonaDo = 5, KolonaDana = 6, KolonaStatus = 7, KolonaNapomena = 9;
        private const int NajviseRedovaListe = 300;

        private List<Red> _redovi = new List<Red>();
        private List<Pravo> _prava = new List<Pravo>();
        private readonly string[] _filter = new string[BrojDimenzija];
        private DateTime _sada = DateTime.Now;
        private DateTime _osvezeno = DateTime.MinValue;
        private string _greska;
        private bool _ucitava;
        private int _sortKolona = KolonaOd;
        private bool _sortOpadajuce = true;
        private int? _izabran;

        // izvedeno (Preracunaj)
        private readonly List<Stavka>[] _raspodele = new List<Stavka>[BrojDimenzija];
        private List<string> _godine = new List<string>();
        private int _zahteva, _dana, _radnika, _uToku, _predstoji, _vanPerioda;
        private int _godinaPrava, _pravo, _iskorisceno;
        private List<Preostalo> _preostalo = new List<Preostalo>();
        private List<Red> _naOdmoru = new List<Red>();

        // ---------- izgled ----------
        private static readonly float Skala = Theme.Dp(1000) / 1000f;
        private static readonly Font FVeliki = NoviFont("Manrope Medium", 24f, "Segoe UI Light", 26f);
        private static readonly Font FPrsten = NoviFont("Manrope Medium", 16f, "Segoe UI Light", 18f);
        private static Font FNaslovTrake => Theme.Naslovni(17f);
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
        private readonly ToolTip _savet = new ToolTip();
        private DateTime _pocetakAnimacije = DateTime.MinValue;
        private float _anim = 1f;
        private string _hoverKljuc, _tekstSaveta;
        private float _vidljivoOd, _vidljivoDo;
        private readonly List<KeyValuePair<RectangleF, string>> _pogoci = new List<KeyValuePair<RectangleF, string>>();
        private PointF _prstenCentar;
        private float _prstenUnutra, _prstenSpolja;
        private readonly List<Tuple<float, float, string>> _prstenDelovi = new List<Tuple<float, float, string>>();

        // Dugme „Osveži“: forma ponovo učitava podatke i poziva Prikazi.
        public event EventHandler Osvezi;
        // Dvoklik na red liste: ID stavke (DopustStavke.ID) koju treba pokazati u tabeli.
        public event EventHandler<int> PrikaziUTabeli;

        public OdmoriDashboard()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Pozadina;
            AutoScroll = true;
            Name = "OdmoriDashboard";
            for (int d = 0; d < BrojDimenzija; d++) _raspodele[d] = new List<Stavka>();
            _tajmer.Tick += (s, e) => Korak();
        }

        private static float D(float v) { return v * Skala; }

        private static Font NoviFont(string porodica, float velicina, string zamena, float velicinaZamene)
        {
            FontFamily f = Theme.Porodica(porodica);
            return f != null ? new Font(f, velicina, FontStyle.Regular, GraphicsUnit.Point) : new Font(zamena, velicinaZamene, FontStyle.Regular, GraphicsUnit.Point);
        }

        private static bool Animacije => Theme.AnimacijeUkljucene;

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _tajmer.Dispose();
                _savet.Dispose();
            }
            base.Dispose(disposing);
        }

        // ================= PODACI =================
        public void Ucitavanje(bool ucitava, string greska = null)
        {
            _ucitava = ucitava;
            _greska = greska;
            if (ucitava) PokreniTajmer();
            Invalidate();
        }

        public static string NazivStatusa(int id) { return id >= 0 && id < NaziviStatusa.Length ? NaziviStatusa[id] : "Status " + id; }

        // Stanje odmora prema danas (po datumima, bez sati): U toku, Predstoji, Završen.
        public static string Stanje(DateTime? od, DateTime? @do, DateTime sada)
        {
            if (!od.HasValue || !@do.HasValue) return null;
            if (od.Value.Date > sada.Date) return Predstoji;
            return @do.Value.Date >= sada.Date ? UToku : Zavrsen;
        }

        // zahtevi: kolone taba Tabela (StavkaID, Godina, SifraRadnik, Radnik, RadnoMesto, VremeOd, VremeDo, Ukupno, StatusID, Status, Odobrio, Napomena).
        // prava: Godina, SifraRadnik, Radnik, RadnoMesto, Pravo (dana), Aktivan; samo aktivni radnici.
        // Stavke bez godine prava (bez reda u Dopust) se ne prikazuju na dashboardu.
        public void Prikazi(DataTable zahtevi, DataTable prava, DateTime sada)
        {
            _sada = sada;
            var redovi = new List<Red>();
            foreach (DataRow r in zahtevi.Rows)
            {
                if (r.IsNull("Godina")) continue;
                var n = new Red
                {
                    ID = Convert.ToInt32(r["StavkaID"]),
                    Sifra = r.IsNull("SifraRadnik") ? 0 : Convert.ToInt32(r["SifraRadnik"]),
                    Godina = Convert.ToInt32(r["Godina"]),
                    Dana = r.IsNull("Ukupno") ? 0 : Convert.ToInt32(r["Ukupno"]),
                    StatusID = r.IsNull("StatusID") ? 0 : Convert.ToInt32(r["StatusID"]),
                    Od = r.IsNull("VremeOd") ? (DateTime?)null : Convert.ToDateTime(r["VremeOd"]),
                    Do = r.IsNull("VremeDo") ? (DateTime?)null : Convert.ToDateTime(r["VremeDo"]),
                    Napomena = Tekst(r, "Napomena", "")
                };
                n.K[DGodina] = n.Godina.ToString();
                n.K[DMesec] = n.Od.HasValue ? n.Od.Value.ToString("MM.yyyy") : null;
                n.K[DStatus] = NazivStatusa(n.StatusID);
                n.K[DRadnoMesto] = Tekst(r, "RadnoMesto", "(bez radnog mesta)");
                n.K[DRadnik] = Tekst(r, "Radnik", "(nepoznat)");
                n.K[DOdobrio] = Tekst(r, "Odobrio", "(nije uneto)");
                n.K[DTrajanje] = TrajanjeKorpa(n.Dana);
                n.K[DStanje] = Stanje(n.Od, n.Do, sada);
                redovi.Add(n);
            }
            var lista = new List<Pravo>();
            foreach (DataRow r in prava.Rows)
                lista.Add(new Pravo
                {
                    Sifra = Convert.ToInt32(r["SifraRadnik"]),
                    Godina = Convert.ToInt32(r["Godina"]),
                    Dana = r.IsNull("Pravo") ? 0 : Convert.ToInt32(r["Pravo"]),
                    Radnik = Tekst(r, "Radnik", "(nepoznat)"),
                    RadnoMesto = Tekst(r, "RadnoMesto", "(bez radnog mesta)")
                });
            _redovi = redovi;
            _prava = lista;
            _godine = redovi.Select(n => n.K[DGodina]).Distinct().OrderBy(g => g).ToList();
            for (int d = 0; d < BrojDimenzija; d++)
                if (_filter[d] != null && !_redovi.Any(n => n.K[d] == _filter[d])) _filter[d] = null;
            if (_izabran.HasValue && !_redovi.Any(n => n.ID == _izabran.Value)) _izabran = null;
            _osvezeno = DateTime.Now;
            _greska = null;
            _ucitava = false;
            Preracunaj();
            PocniAnimaciju();
            Invalidate();
        }

        private static string Tekst(DataRow r, string kolona, string prazno)
        {
            string s = r.Table.Columns.Contains(kolona) && !r.IsNull(kolona) ? Convert.ToString(r[kolona]).Trim() : "";
            return s.Length == 0 ? prazno : s;
        }

        private static string TrajanjeKorpa(int dana)
        {
            if (dana <= 0) return Trajanja[0];
            if (dana == 1) return Trajanja[1];
            if (dana <= 3) return Trajanja[2];
            if (dana <= 5) return Trajanja[3];
            if (dana <= 10) return Trajanja[4];
            if (dana <= 15) return Trajanja[5];
            return Trajanja[6];
        }

        // ================= RAČUNANJE =================
        private bool Prolazi(Red r, int osim)
        {
            for (int d = 0; d < BrojDimenzija; d++)
                if (d != osim && _filter[d] != null && r.K[d] != _filter[d]) return false;
            return true;
        }

        // Godina na koju se odnosi preostalo: izabrana, inače tekuća (ili poslednja sa pravom).
        private int GodinaPrava()
        {
            if (_filter[DGodina] != null) return int.Parse(_filter[DGodina]);
            if (_prava.Any(p => p.Godina == _sada.Year)) return _sada.Year;
            return _prava.Count == 0 ? _sada.Year : _prava.Max(p => p.Godina);
        }

        // Meseci perioda korišćenja prava za godinu G: jan G – jun G+1.
        private static List<string> MeseciPerioda(int godina)
        {
            return Enumerable.Range(0, 18).Select(i => new DateTime(godina, 1, 1).AddMonths(i).ToString("MM.yyyy")).ToList();
        }

        private List<Stavka> Raspodela(int dim)
        {
            bool poZahtevima = dim == DTrajanje;
            var lista = _redovi.Where(r => r.K[dim] != null && Prolazi(r, dim))
                .GroupBy(r => r.K[dim])
                .Select(g => new Stavka { Kljuc = g.Key, Natpis = g.Key, Zahteva = g.Count(), Broj = poZahtevima ? g.Count() : g.Sum(r => r.Dana) })
                .ToList();
            if (dim == DTrajanje)
                return Trajanja.Select(k => lista.FirstOrDefault(s => s.Kljuc == k) ?? new Stavka { Kljuc = k, Natpis = k }).ToList();
            if (dim == DGodina)
                return _godine.Select(k => lista.FirstOrDefault(s => s.Kljuc == k) ?? new Stavka { Kljuc = k, Natpis = k }).ToList();
            if (dim == DMesec)
            {
                if (_filter[DGodina] == null) return new List<Stavka>();
                return MeseciPerioda(int.Parse(_filter[DGodina])).Select(k =>
                {
                    Stavka s = lista.FirstOrDefault(x => x.Kljuc == k) ?? new Stavka { Kljuc = k };
                    s.Natpis = Meseci[int.Parse(k.Substring(0, 2)) - 1];
                    return s;
                }).ToList();
            }
            if (dim == DStatus)
                return lista.OrderBy(s => RedosledStatusa(s.Kljuc)).ToList();
            return lista.OrderByDescending(s => s.Broj).ThenBy(s => s.Kljuc, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        private static int StatusIzNaziva(string naziv) { return Array.IndexOf(NaziviStatusa, naziv); }

        // Prihvaćeni prvi, pa ostali po šifri, bez statusa na kraju.
        private static int RedosledStatusa(string naziv)
        {
            int id = StatusIzNaziva(naziv);
            return id == 3 ? -1 : id <= 0 ? 99 : id;
        }

        private void Preracunaj()
        {
            for (int d = 0; d < BrojDimenzija; d++) _raspodele[d] = Raspodela(d);
            List<Red> f = _redovi.Where(r => Prolazi(r, -1)).ToList();
            _zahteva = f.Count;
            _dana = f.Sum(r => r.Dana);
            _radnika = f.Select(r => r.K[DRadnik]).Distinct().Count();
            List<Red> bezStanja = _redovi.Where(r => Prolazi(r, DStanje)).ToList();
            _uToku = bezStanja.Count(r => r.K[DStanje] == UToku);
            _predstoji = bezStanja.Count(r => r.K[DStanje] == Predstoji);
            _naOdmoru = bezStanja.Where(r => r.K[DStanje] == UToku || r.K[DStanje] == Predstoji).OrderBy(r => r.Od).ToList();
            if (_filter[DGodina] != null)
            {
                var period = new HashSet<string>(MeseciPerioda(int.Parse(_filter[DGodina])));
                _vanPerioda = _redovi.Where(r => Prolazi(r, DMesec) && (r.K[DMesec] == null || !period.Contains(r.K[DMesec]))).Sum(r => r.Dana);
            }
            else _vanPerioda = 0;

            // Preostalo: pravo aktivnih radnika za godinu, umanjeno za sve njihove zahteve te godine.
            _godinaPrava = GodinaPrava();
            var iskorisceno = _redovi.Where(r => r.Godina == _godinaPrava).GroupBy(r => r.Sifra).ToDictionary(g => g.Key, g => g.Sum(r => r.Dana));
            _preostalo = _prava.Where(p => p.Godina == _godinaPrava
                    && (_filter[DRadnoMesto] == null || p.RadnoMesto == _filter[DRadnoMesto])
                    && (_filter[DRadnik] == null || p.Radnik == _filter[DRadnik]))
                .Select(p => { int i; iskorisceno.TryGetValue(p.Sifra, out i); return new Preostalo { Radnik = p.Radnik, Pravo = p.Dana, Iskorisceno = i }; })
                .OrderByDescending(p => p.Ostaje).ThenBy(p => p.Radnik, StringComparer.CurrentCultureIgnoreCase).ToList();
            _pravo = _preostalo.Sum(p => p.Pravo);
            _iskorisceno = _preostalo.Sum(p => p.Iskorisceno);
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

        private static string Procenat(int deo, int ukupno)
        {
            return ukupno <= 0 ? "0%" : Math.Round(100.0 * deo / ukupno).ToString("0") + "%";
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

        private void Prazno(Graphics g, RectangleF u, float a, bool tamna = false, string poruka = null)
        {
            string t = poruka
                ?? (_greska != null ? "Podaci nisu dostupni."
                : _ucitava && _redovi.Count == 0 ? "Učitavanje…"
                : _redovi.Count == 0 ? "Nema zahteva za odmor."
                : "Nema zahteva za izabrane filtere.");
            Pisi(g, t, FTekst, A(tamna ? Theme.ObaveznoIvica : Theme.TekstSporedni, a), new RectangleF(u.X, u.Y + D(52), u.Width, D(24)), SfLevo);
        }

        private static bool NemaStavki(List<Stavka> stavke) { return stavke.Count == 0 || stavke.All(s => s.Broj == 0); }

        private static List<Stavka> Skrati(List<Stavka> stavke, int mesta)
        {
            if (stavke.Count <= mesta) return stavke;
            var ostatak = stavke.Skip(mesta - 1).ToList();
            var lista = stavke.Take(mesta - 1).ToList();
            lista.Add(new Stavka { Kljuc = "Ostalo (" + ostatak.Count + ")", Natpis = "Ostalo (" + ostatak.Count + ")", Broj = ostatak.Sum(s => s.Broj), Zahteva = ostatak.Sum(s => s.Zahteva), Ostalo = true });
            return lista;
        }

        private string BrojStavki(int dim, string jedan, string dva, string pet)
        {
            int n = _raspodele[dim].Count(s => s.Broj > 0);
            return n.ToString("N0") + " " + Rec(n, jedan, dva, pet);
        }

        // Padež uz broj: 1 dan, 2 dana, 5 dana (11–14 kao 5).
        private static string Rec(int n, string jedan, string dva, string pet)
        {
            int k = Math.Abs(n) % 100;
            return k >= 11 && k <= 14 ? pet : k % 10 == 1 ? jedan : k % 10 >= 2 && k % 10 <= 4 ? dva : pet;
        }

        private static string RecDan(int n) { return Rec(n, "dan", "dana", "dana"); }
        private static string RecZahtev(int n) { return Rec(n, "zahtev", "zahteva", "zahteva"); }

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

            float M = D(24), G = D(16);
            float minW = D(1000);
            float W = Math.Max(ClientSize.Width, minW), H = Math.Max(ClientSize.Height, D(600));
            float x0 = M, wUnutra = W - 2 * M;

            float hTraka = D(170);
            Zaglavlje(g, new RectangleF(0, 0, W, hTraka), M);

            float y = hTraka - D(48), hK = D(114);
            float wk = (wUnutra - 3 * G) / 4f;
            KpiKartica(g, new RectangleF(x0, y, wk, hK), 0, "Zahtevi za odmor", _zahteva.ToString("N0"), "", Ikona.Klipbord,
                _radnika.ToString("N0") + " " + Rec(_radnika, "radnik", "radnika", "radnika"), false, true, null);
            KpiKartica(g, new RectangleF(x0 + (wk + G), y, wk, hK), 1, "Dana odmora", _dana.ToString("N0"), "", Ikona.Kalkulator,
                _zahteva == 0 ? "nema zahteva" : "prosek " + ((double)_dana / _zahteva).ToString("N1") + " dana po zahtevu", false, false, null);
            KpiKartica(g, new RectangleF(x0 + 2 * (wk + G), y, wk, hK), 2, "Preostalo za " + _godinaPrava + ".", (_pravo - _iskorisceno).ToString("N0"), " dana", Ikona.Knjiga,
                _pravo == 0 ? "nema prava za aktivne radnike" : "pravo " + _pravo.ToString("N0") + " · iskorišćeno " + Procenat(_iskorisceno, _pravo), _pravo > 0 && _iskorisceno > _pravo, false, null);
            string kljucUToku = KljucFiltera(DStanje, UToku);
            KpiKartica(g, new RectangleF(x0 + 3 * (wk + G), y, wk, hK), 3, "Na odmoru danas", _uToku.ToString("N0"), "", Ikona.Sat,
                "predstoji: " + _predstoji.ToString("N0") + (_filter[DStanje] == UToku ? " · klik poništava" : " · klik filtrira"), _filter[DStanje] == UToku, false, kljucUToku);

            float yr = y + hK + G;
            float hRed = Math.Max(D(270), (H - yr - M - G) / 2f);
            float w1 = (wUnutra - 2 * G) * 0.37f, w2 = (wUnutra - 2 * G) * 0.33f, w3 = wUnutra - 2 * G - w1 - w2;
            float xa = x0, xb = x0 + w1 + G, xc = x0 + w1 + w2 + 2 * G;

            KarticaTrake(g, new RectangleF(xa, yr, w1, hRed), 4, DRadnoMesto, "Dani po radnom mestu", BrojStavki(DRadnoMesto, "radno mesto", "radna mesta", "radnih mesta") + " · klik na traku filtrira ostale kartice");
            KarticaStatus(g, new RectangleF(xb, yr, w2, hRed), 5);
            KarticaLista(g, new RectangleF(xc, yr, w3, hRed), 6, DRadnik, "Radnici", BrojStavki(DRadnik, "radnik", "radnika", "radnika") + " · dana odmora", true);

            float yr2 = yr + hRed + G;
            if (_filter[DGodina] == null)
                KarticaStubici(g, new RectangleF(xa, yr2, w1, hRed), 7, DGodina, "Dani po godini prava", "klik na godinu prikazuje mesece korišćenja", -1);
            else
                KarticaStubici(g, new RectangleF(xa, yr2, w1, hRed), 7, DMesec, "Korišćenje prava za " + _filter[DGodina] + ".",
                    "po početku odmora, jan – jun naredne godine" + (_vanPerioda > 0 ? " · van perioda " + _vanPerioda.ToString("N0") + " dana" : ""), 12);
            KarticaStubici(g, new RectangleF(xb, yr2, w2, hRed), 8, DTrajanje, "Trajanje zahteva", "broj zahteva po broju dana", -1);
            KarticaLista(g, new RectangleF(xc, yr2, w3, hRed), 9, DOdobrio, "Odobrili", BrojStavki(DOdobrio, "odobravalac", "odobravaoca", "odobravalaca") + " · dana odmora", false);

            float yr3 = yr2 + hRed + G;
            KarticaPreostalo(g, new RectangleF(xa, yr3, w1 + G + w2, hRed), 10);
            KarticaNaOdmoru(g, new RectangleF(xc, yr3, w3, hRed), 11);

            float yr4 = yr3 + hRed + G;
            float hLista = KarticaZahtevi(g, new RectangleF(x0, yr4, wUnutra, 0), 12);

            var min = new Size((int)minW, (int)(yr4 + hLista + M));
            if (AutoScrollMinSize != min) AutoScrollMinSize = min;
        }

        // ---------- zaglavlje (bordo traka) ----------
        private void Zaglavlje(Graphics g, RectangleF r, float m)
        {
            var okvir = Rectangle.Round(r);
            BordoPozadina.Crtaj(g, okvir, 18f, new Point(okvir.Right - (int)D(90), -(int)D(40)), (int)D(300), Theme.Sjaj, 190);
            float k = r.Width / 1200f, v = r.Height / 420f;
            using (var linija = new Pen(Color.FromArgb(30, Color.White)))
                foreach (float pomak in new[] { 0f, 30f, 60f, 340f, 370f, 400f })
                    g.DrawLine(linija, (pomak - 40) * k, 430 * v, (pomak + 700) * k, -10 * v);

            float x = r.X + m;
            Pisi(g, "Godišnji odmori", FNaslovTrake, Color.White, new RectangleF(x - D(2), D(14), D(420), D(34)), SfLevo);
            string opseg = _redovi.Count == 0 ? "zahtevi za odmor, samo pregled"
                : _redovi.Count.ToString("N0") + " " + RecZahtev(_redovi.Count) + " · " + _redovi.Sum(n => n.Dana).ToString("N0") + " dana · prava "
                  + _godine.First() + "–" + _godine.Last() + " · samo pregled";
            Pisi(g, opseg, Theme.Tekstualni(9.5f), Theme.SvetloNaBordo, new RectangleF(x, D(48), D(520), D(20)), SfLevo);

            float desno = r.Right - m, vrh = D(16), h = D(32);
            var osvezi = new RectangleF(desno - D(104), vrh, D(104), h);
            float ugao = _ucitava ? (float)(DateTime.Now.TimeOfDay.TotalMilliseconds * 0.36 % 360) : 0f;
            StakleDugme(g, osvezi, _ucitava ? "Učitavam…" : "Osveži", Ikona.Osvezi, ugao, "refresh");

            var segmenti = new List<string> { null };
            segmenti.AddRange(_godine);
            float sw = D(62);
            var traka = new RectangleF(osvezi.X - D(10) - segmenti.Count * sw - D(6), vrh, segmenti.Count * sw + D(6), h);
            using (var p = Zaobljen(traka, h / 2))
            {
                using (var b = new SolidBrush(Color.FromArgb(26, Color.White))) g.FillPath(b, p);
                using (var pen = new Pen(Color.FromArgb(60, Color.White))) g.DrawPath(pen, p);
            }
            for (int i = 0; i < segmenti.Count; i++)
            {
                var seg = new RectangleF(traka.X + D(3) + i * sw, traka.Y + D(3), sw, h - D(6));
                string kljuc = "y:" + (segmenti[i] ?? "");
                bool izabran = _filter[DGodina] == segmenti[i];
                if (izabran || Hover(kljuc))
                    using (var p = Zaobljen(seg, seg.Height / 2))
                    using (var b = new SolidBrush(izabran ? Color.White : Color.FromArgb(30, Color.White)))
                        g.FillPath(b, p);
                Pisi(g, segmenti[i] ?? "Sve", FDugme, izabran ? Theme.Primarna : Color.White, seg, SfSredina);
                Pogodak(seg, kljuc);
            }

            string stanje = _greska ?? (_osvezeno == DateTime.MinValue ? "" : "Osveženo " + _osvezeno.ToString("HH:mm:ss"));
            Pisi(g, stanje, _greska != null ? Theme.Tekstualni(9f, true) : FMali, _greska != null ? Color.White : Theme.RozeNaBordo,
                new RectangleF(traka.X - D(300), vrh + h + D(6), desno - traka.X + D(300), D(18)), SfDesno);

            float cy = D(74), ch = D(28), cx = x;
            if (!_filter.Where((f, d) => d != DGodina).Any(f => f != null))
            {
                Pisi(g, "Klik na traku, deo prstena ili stubić filtrira sve kartice; dvoklik na red liste ga pokazuje u tabeli.", FMali, Theme.RozeNaBordo, new RectangleF(cx, cy, D(640), ch), SfLevo);
                return;
            }
            int cipova = 0;
            for (int dim = 0; dim < BrojDimenzija; dim++)
            {
                if (_filter[dim] == null || dim == DGodina) continue;
                string vrednost = dim == DMesec ? Meseci[int.Parse(_filter[dim].Substring(0, 2)) - 1] + " " + _filter[dim].Substring(3) : _filter[dim];
                string t = NaziviDimenzija[dim] + ": " + vrednost + "   ✕";
                float w = Math.Min(D(340), g.MeasureString(t, FDugme).Width + D(26));
                if (cx + w > desno) break;
                var cip = new RectangleF(cx, cy, w, ch);
                string kljuc = "x:" + dim;
                using (var p = Zaobljen(cip, ch / 2))
                using (var b = new SolidBrush(Hover(kljuc) ? Theme.SvetloNaBordo : Color.White))
                    g.FillPath(b, p);
                Pisi(g, t, FDugme, Theme.Primarna, new RectangleF(cip.X + D(12), cip.Y, cip.Width - D(20), cip.Height), SfLevo);
                Pogodak(cip, kljuc);
                cx += w + D(8);
                cipova++;
            }
            if (cipova > 1)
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
        // kljuc: klik na karticu (npr. filter „U toku“), null kad kartica nije dugme.
        private void KpiKartica(Graphics g, RectangleF r, int i, string naziv, string vrednost, string jedinica, Ikona ikona,
            string pod, bool istakniPod, bool glavna, string kljuc)
        {
            Kartica(g, r, i);
            float a = Lok(i);
            RectangleF u = Unutra(r, i);
            if (kljuc != null)
            {
                if (Hover(kljuc) || istakniPod)
                    using (var p = Zaobljen(new RectangleF(r.X + D(1), r.Y + (1 - a) * D(14) + D(1), r.Width - D(2), r.Height - D(2)), D(15)))
                    using (var pen = new Pen(A(Theme.Primarna, a), D(2))) g.DrawPath(pen, p);
                Pogodak(r, kljuc);
            }
            Pisi(g, naziv, FNaslov, A(Theme.TekstSporedni, a), new RectangleF(u.X, u.Y, u.Width - D(40), D(20)), SfLevo);

            var krug = new RectangleF(u.Right - D(34), u.Y - D(4), D(34), D(34));
            using (var b = new SolidBrush(A(glavna ? Theme.Primarna : Theme.SvetloNaBordo, a))) g.FillEllipse(b, krug);
            Ikone.Crtaj(g, ikona, new RectangleF(krug.X + D(8), krug.Y + D(8), D(18), D(18)), A(glavna ? Color.White : Theme.Primarna, a), 2f);

            var mesto = new RectangleF(u.X - D(2), u.Y + D(20), u.Width, D(46));
            if (_redovi.Count == 0 && (_greska != null || _ucitava || _osvezeno == DateTime.MinValue))
            {
                Pisi(g, _greska == null ? "…" : "–", FVeliki, A(Theme.TekstSporedni, a), mesto, SfLevo);
                return;
            }
            Pisi(g, vrednost, FVeliki, A(glavna ? Theme.Primarna : Theme.Tekst, a), mesto, SfLevo);
            if (jedinica.Length > 0 && vrednost != "–")
            {
                float w = g.MeasureString(vrednost, FVeliki).Width;
                Pisi(g, jedinica.Trim(), Theme.Tekstualni(12f, true), A(Theme.TekstSporedni, a), new RectangleF(mesto.X + w - D(4), mesto.Y + D(10), D(60), mesto.Height - D(10)), SfLevo);
            }
            Pisi(g, pod, istakniPod ? Theme.Tekstualni(8.5f, true) : FMali, A(istakniPod ? Theme.Primarna : Theme.TekstSporedni, a),
                new RectangleF(u.X, u.Bottom - D(18), u.Width, D(18)), SfLevo);
        }

        // ---------- trake: naziv | traka | broj ----------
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
            int max = Math.Max(1, prikaz.Where(x => !x.Ostalo).Select(x => x.Broj).DefaultIfEmpty(1).Max()), zbir = Math.Max(1, sve.Sum(x => x.Broj));
            float sirinaNaziva = Math.Min(D(260), u.Width * 0.40f), sirinaBroja = D(86);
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
                Pisi(g, s.Natpis, izabran ? FBroj : FTekst, A(izabran ? Theme.Primarna : Theme.Tekst, la), new RectangleF(u.X, y, sirinaNaziva - D(8), visinaReda - D(6)), SfLevo);

                var tr = new RectangleF(u.X + sirinaNaziva, y + D(6), staza, D(13));
                using (var pr = Zaobljen(tr, tr.Height / 2)) using (var b = new SolidBrush(A(Staza, la))) g.FillPath(b, pr);
                float w = Math.Max(D(10), staza * Math.Min(1f, (float)s.Broj / max)) * Ublazi(_anim * 1.2f - k * 0.05f);
                if (w > 1 && s.Broj > 0)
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
                Pisi(g, s.Broj.ToString("N0") + "  " + Procenat(s.Broj, zbir), FBroj, A(Theme.Tekst, la), new RectangleF(u.Right - sirinaBroja, y, sirinaBroja, visinaReda - D(6)), SfDesno);
                if (!s.Ostalo) Pogodak(red, kljuc);
                y += visinaReda;
            }
        }

        // ---------- lista: naziv i broj, tanka traka ispod ----------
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
            int max = Math.Max(1, prikaz.Where(x => !x.Ostalo).Select(x => x.Broj).DefaultIfEmpty(1).Max()), zbir = Math.Max(1, sve.Sum(x => x.Broj));
            Color tekst = tamna ? Color.White : Theme.Tekst;
            Color stazaBoja = tamna ? Color.FromArgb(40, Color.White) : Staza;
            float sirinaBroja = D(86);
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

                Pisi(g, s.Natpis, izabran ? FBroj : FTekst, A(izabran && !tamna ? Theme.Primarna : tekst, la), new RectangleF(u.X, y, u.Width - sirinaBroja, D(17)), SfLevo);
                Pisi(g, s.Broj.ToString("N0") + "  " + Procenat(s.Broj, zbir), FBroj, A(tekst, la), new RectangleF(u.Right - sirinaBroja, y, sirinaBroja, D(17)), SfDesno);
                var tr = new RectangleF(u.X, y + D(20), u.Width, D(7));
                using (var pr = Zaobljen(tr, tr.Height / 2)) using (var b = new SolidBrush(A(stazaBoja, la))) g.FillPath(b, pr);
                float w = Math.Max(D(7), u.Width * Math.Min(1f, (float)s.Broj / max)) * Ublazi(_anim * 1.2f - k * 0.05f);
                if (w > 1 && s.Broj > 0)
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
        private static Color BojaStatusa(string naziv)
        {
            switch (StatusIzNaziva(naziv))
            {
                case 1: return Theme.Mesaj(Color.White, Theme.Primarna, .55);
                case 2: return Theme.Mesaj(Color.White, Theme.Primarna, .35);
                case 3: return Theme.Primarna;
                case 4: return Theme.Tamna;
                case 5: return Theme.Sjaj;
                default: return Theme.Mesaj(Color.White, Theme.TekstSporedni, .45);
            }
        }

        private void KarticaStatus(Graphics g, RectangleF r, int i)
        {
            Kartica(g, r, i);
            float a = Lok(i);
            RectangleF u = Unutra(r, i);
            NaslovKartice(g, u, a, "Po statusu", "dana odmora po statusu zahteva", false);
            List<Stavka> stavke = _raspodele[DStatus];
            if (NemaStavki(stavke)) { Prazno(g, u, a); return; }

            int zbir = Math.Max(1, stavke.Sum(x => x.Broj));
            float prostor = u.Height - D(48);
            float dia = Math.Max(D(90), Math.Min(prostor - D(8), u.Width * 0.40f));
            var krug = new RectangleF(u.X, u.Y + D(48) + Math.Max(0, (prostor - dia) / 2), dia, dia);
            float deb = Math.Max(D(12), dia * 0.13f);
            var luk = new RectangleF(krug.X + deb / 2, krug.Y + deb / 2, krug.Width - deb, krug.Height - deb);
            using (var pen = new Pen(A(Staza, a), deb)) g.DrawEllipse(pen, luk);
            _prstenCentar = new PointF(krug.X + dia / 2, krug.Y + dia / 2);
            _prstenSpolja = dia / 2 + D(3);
            _prstenUnutra = dia / 2 - deb - D(3);

            bool filtrirano = _filter[DStatus] != null;
            float pocetak = -90, napredak = Ublazi(_anim * 1.1f);
            float razmak = stavke.Count(x => x.Broj > 0) > 1 ? 2f : 0f;
            foreach (Stavka s in stavke)
            {
                float ugao = 360f * s.Broj / zbir * napredak;
                string kljuc = KljucFiltera(DStatus, s.Kljuc);
                bool izabran = _filter[DStatus] == s.Kljuc, hov = Hover(kljuc);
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
            int sredina = filtrirano ? (stavke.FirstOrDefault(x => x.Kljuc == _filter[DStatus]) ?? new Stavka()).Broj : zbir;
            Pisi(g, Math.Round(sredina * napredak).ToString("N0"), FPrsten, Theme.Tekst, new RectangleF(krug.X, krug.Y + dia * 0.30f, krug.Width, dia * 0.26f), SfSredina);
            Pisi(g, filtrirano ? _filter[DStatus] : RecDan(sredina), FMali, Theme.TekstSporedni, new RectangleF(krug.X + deb, krug.Y + dia * 0.54f, krug.Width - 2 * deb, D(18)), SfSredina);

            float lx = krug.Right + D(14), lw = u.Right - lx;
            float ly = u.Y + D(48) + Math.Max(0, (prostor - stavke.Count * D(28)) / 2);
            foreach (Stavka s in stavke)
            {
                var red = new RectangleF(lx - D(6), ly, lw + D(12), D(24));
                string kljuc = KljucFiltera(DStatus, s.Kljuc);
                bool izabran = _filter[DStatus] == s.Kljuc;
                if (Hover(kljuc) || izabran) using (var pr = Zaobljen(red, D(8))) using (var b = new SolidBrush(Isticanje)) g.FillPath(b, pr);
                using (var b = new SolidBrush(A(BojaStatusa(s.Kljuc), a))) g.FillEllipse(b, red.X + D(8), red.Y + D(7), D(10), D(10));
                float sirinaBroja = lw < D(200) ? D(44) : D(80);
                Pisi(g, s.Kljuc, izabran ? FBroj : FTekst, A(izabran ? Theme.Primarna : Theme.Tekst, a), new RectangleF(red.X + D(24), red.Y, red.Width - D(24) - sirinaBroja - D(6), red.Height), SfLevo);
                Pisi(g, s.Broj.ToString("N0") + (lw < D(200) ? "" : "  " + Procenat(s.Broj, zbir)), FBroj, A(Theme.Tekst, a), new RectangleF(red.Right - sirinaBroja - D(6), red.Y, sirinaBroja, red.Height), SfDesno);
                Pogodak(red, kljuc);
                ly += D(28);
            }
        }

        // ---------- stubići (godine, meseci, trajanje) ----------
        // granica: indeks stubića od kog počinje naredna godina (meseci), -1 bez granice.
        private void KarticaStubici(Graphics g, RectangleF r, int i, int dim, string naslov, string pod, int granica)
        {
            Kartica(g, r, i);
            float a = Lok(i);
            RectangleF u = Unutra(r, i);
            NaslovKartice(g, u, a, naslov, pod, false);
            List<Stavka> stavke = _raspodele[dim];
            if (NemaStavki(stavke)) { Prazno(g, u, a); return; }

            int max = Math.Max(1, stavke.Max(x => x.Broj));
            float vrh = u.Y + D(68), dno = u.Bottom - D(24);
            float sirina = u.Width / stavke.Count, sirinaStuba = Math.Min(D(46), sirina * 0.6f);
            bool filtrirano = _filter[dim] != null;
            if (granica > 0 && granica < stavke.Count)
            {
                float gx = u.X + sirina * granica;
                using (var pen = new Pen(A(Theme.Linija, a)) { DashStyle = DashStyle.Dash }) g.DrawLine(pen, gx, vrh - D(22), gx, dno);
                Pisi(g, stavke[granica].Kljuc.Substring(3) + ".", FMali, A(Theme.TekstSporedni, a), new RectangleF(gx + D(4), vrh - D(24), D(60), D(16)), SfLevo);
            }
            for (int k = 0; k < stavke.Count; k++)
            {
                Stavka s = stavke[k];
                float cx = u.X + sirina * k + sirina / 2;
                float h = s.Broj <= 0 ? D(3) : Math.Max(D(6), (dno - vrh) * s.Broj / max) * Ublazi(_anim * 1.2f - k * 0.06f);
                var stub = new RectangleF(cx - sirinaStuba / 2, dno - h, sirinaStuba, h);
                string kljuc = KljucFiltera(dim, s.Kljuc);
                bool izabran = _filter[dim] == s.Kljuc, hov = Hover(kljuc);
                float bledo = filtrirano && !izabran && !hov ? 0.35f : 1f;
                using (var pr = Zaobljen(stub, Math.Min(D(9), sirinaStuba / 2)))
                {
                    if (s.Broj <= 0)
                    {
                        using (var b = new SolidBrush(A(Staza, a))) g.FillPath(b, pr);
                    }
                    else
                    {
                        Color boja = izabran || hov ? Theme.Primarna : Sekundarna;
                        using (var b = new SolidBrush(A(boja, a * bledo))) g.FillPath(b, pr);
                    }
                }
                if (s.Broj > 0)
                {
                    Font fb = sirina < D(36) ? Theme.Tekstualni(7.5f, true) : FBroj;
                    Pisi(g, s.Broj.ToString("N0"), fb, A(Theme.Tekst, a * Math.Max(bledo, 0.6f)), new RectangleF(cx - sirina / 2 - D(4), stub.Y - D(20), sirina + D(8), D(18)), SfSredina);
                }
                Font natpis = sirina < D(72) ? Theme.Tekstualni(7.5f, izabran) : izabran ? FBroj : FMali;
                Pisi(g, s.Natpis, natpis, A(izabran ? Theme.Primarna : Theme.TekstSporedni, a), new RectangleF(cx - sirina / 2 - D(2), dno + D(4), sirina + D(4), D(18)), SfSredina);
                if (s.Broj > 0) Pogodak(new RectangleF(cx - sirina / 2, vrh - D(20), sirina, dno - vrh + D(44)), kljuc);
            }
        }

        // ---------- preostali dani po radniku (pravo − iskorišćeno) ----------
        private void KarticaPreostalo(Graphics g, RectangleF r, int i)
        {
            Kartica(g, r, i);
            float a = Lok(i);
            RectangleF u = Unutra(r, i);
            int ostaje = _pravo - _iskorisceno;
            string pod = _preostalo.Count.ToString("N0") + " aktivnih " + Rec(_preostalo.Count, "radnik", "radnika", "radnika")
                + " · ukupno " + ostaje.ToString("N0") + " " + RecDan(ostaje) + " · važe samo filteri godine, radnog mesta i radnika";
            NaslovKartice(g, u, a, "Preostali dani za " + _godinaPrava + ". po radniku", pod, false);
            if (_preostalo.Count == 0) { Prazno(g, u, a, false, _redovi.Count == 0 ? null : "Nema prava aktivnih radnika za " + _godinaPrava + ". godinu."); return; }

            float visinaReda = D(30);
            int mesta = Math.Max(1, (int)((u.Height - D(50)) / visinaReda));
            List<Preostalo> prikaz = _preostalo;
            if (prikaz.Count > mesta)
            {
                var ostatak = _preostalo.Skip(mesta - 1).ToList();
                prikaz = _preostalo.Take(mesta - 1).ToList();
                prikaz.Add(new Preostalo { Radnik = "Ostali (" + ostatak.Count + ")", Pravo = ostatak.Sum(p => p.Pravo), Iskorisceno = ostatak.Sum(p => p.Iskorisceno), Ostalo = true });
            }
            int max = Math.Max(1, prikaz.Where(p => !p.Ostalo).Select(p => Math.Max(p.Pravo, p.Iskorisceno)).DefaultIfEmpty(1).Max());
            float sirinaNaziva = Math.Min(D(260), u.Width * 0.32f), sirinaBroja = D(150);
            float staza = u.Width - sirinaNaziva - sirinaBroja - D(8);
            float y = u.Y + D(48);
            for (int k = 0; k < prikaz.Count; k++)
            {
                Preostalo p = prikaz[k];
                string kljuc = KljucFiltera(DRadnik, p.Radnik);
                bool izabran = !p.Ostalo && _filter[DRadnik] == p.Radnik;
                bool hov = !p.Ostalo && Hover(kljuc);
                var red = new RectangleF(u.X - D(8), y - D(2), u.Width + D(16), visinaReda - D(2));
                if (hov || izabran)
                    using (var pr = Zaobljen(red, D(10)))
                    using (var b = new SolidBrush(Isticanje)) g.FillPath(b, pr);
                float la = Math.Max(0, Math.Min(1, a * 1.2f - k * 0.04f));
                Pisi(g, p.Radnik, izabran ? FBroj : FTekst, A(izabran ? Theme.Primarna : Theme.Tekst, la), new RectangleF(u.X, y, sirinaNaziva - D(8), visinaReda - D(6)), SfLevo);

                // Staza je pravo, pun deo iskorišćeno; prekoračenje je jarko.
                var tr = new RectangleF(u.X + sirinaNaziva, y + D(6), p.Ostalo ? staza : staza * Math.Max(p.Pravo, p.Iskorisceno) / max, D(13));
                using (var pr = Zaobljen(tr, tr.Height / 2)) using (var b = new SolidBrush(A(Staza, la))) g.FillPath(b, pr);
                int osnova = Math.Max(1, Math.Max(p.Pravo, p.Iskorisceno));
                float w = tr.Width * p.Iskorisceno / osnova * Ublazi(_anim * 1.2f - k * 0.05f);
                if (w > 1)
                    using (var pr = Zaobljen(new RectangleF(tr.X, tr.Y, Math.Max(w, D(6)), tr.Height), tr.Height / 2))
                    {
                        Color boja = p.Ostaje < 0 ? Theme.Sjaj : izabran || hov ? Theme.Primarna : Sekundarna;
                        if (p.Ostalo)
                        {
                            using (var hb = new HatchBrush(HatchStyle.WideUpwardDiagonal, A(Theme.Primarna, la), A(Color.White, la))) g.FillPath(hb, pr);
                            using (var pen = new Pen(A(Theme.Primarna, la))) g.DrawPath(pen, pr);
                        }
                        else using (var b = new SolidBrush(A(boja, la))) g.FillPath(b, pr);
                    }
                Pisi(g, p.Ostaje.ToString("N0") + " od " + p.Pravo.ToString("N0"), FBroj, A(p.Ostaje < 0 ? Theme.Primarna : Theme.Tekst, la),
                    new RectangleF(u.Right - sirinaBroja, y, sirinaBroja, visinaReda - D(6)), SfDesno);
                if (!p.Ostalo) Pogodak(red, kljuc);
                y += visinaReda;
            }
        }

        // ---------- na odmoru danas i predstojeći ----------
        private void KarticaNaOdmoru(Graphics g, RectangleF r, int i)
        {
            Kartica(g, r, i, true);
            float a = Lok(i);
            RectangleF u = Unutra(r, i);
            NaslovKartice(g, u, a, "Na odmoru i predstoji", _uToku.ToString("N0") + " u toku · " + _predstoji.ToString("N0") + " predstoji · dvoklik pokazuje u tabeli", true);
            if (_naOdmoru.Count == 0) { Prazno(g, u, a, true, _redovi.Count == 0 ? null : "Danas niko nije na odmoru i nema najavljenih."); return; }

            float visinaReda = D(40);
            int mesta = Math.Max(1, (int)((u.Height - D(48)) / visinaReda));
            float y = u.Y + D(48);
            for (int k = 0; k < Math.Min(mesta, _naOdmoru.Count); k++)
            {
                Red n = _naOdmoru[k];
                string kljuc = "n:" + n.ID;
                bool izabran = _izabran == n.ID;
                float la = Math.Max(0, Math.Min(1, a * 1.2f - k * 0.04f));
                var red = new RectangleF(u.X - D(8), y - D(3), u.Width + D(16), visinaReda - D(4));
                if (izabran || Hover(kljuc))
                    using (var pr = Zaobljen(red, D(10))) using (var b = new SolidBrush(Color.FromArgb(34, Color.White))) g.FillPath(b, pr);
                bool uToku = n.K[DStanje] == UToku;
                using (var b = new SolidBrush(A(uToku ? Color.White : Theme.ObaveznoIvica, la))) g.FillEllipse(b, u.X, y + D(5), D(8), D(8));
                Pisi(g, n.K[DRadnik], FBroj, A(Color.White, la), new RectangleF(u.X + D(16), y, u.Width - D(16) - D(70), D(17)), SfLevo);
                Pisi(g, n.Dana.ToString("N0") + " " + RecDan(n.Dana), FBroj, A(Color.White, la), new RectangleF(u.Right - D(70), y, D(70), D(17)), SfDesno);
                Pisi(g, (uToku ? "u toku · " : "od ") + n.Od.Value.ToString("dd.MM.") + " do " + n.Do.Value.ToString("dd.MM.yyyy") + " · " + n.K[DRadnoMesto],
                    FMali, A(Theme.ObaveznoIvica, la), new RectangleF(u.X + D(16), y + D(17), u.Width - D(16), D(16)), SfLevo);
                Pogodak(red, kljuc);
                y += visinaReda;
            }
            if (_naOdmoru.Count > mesta)
                Pisi(g, "+ još " + (_naOdmoru.Count - mesta).ToString("N0"), FMali, A(Theme.ObaveznoIvica, a), new RectangleF(u.X, u.Bottom - D(16), u.Width, D(16)), SfLevo);
        }

        // ---------- lista zahteva (filteri sa kartica važe i za listu) ----------
        private string Celija(Red n, int kolona)
        {
            switch (kolona)
            {
                case 0: return n.ID.ToString();
                case 1: return n.K[DGodina];
                case 2: return n.K[DRadnik];
                case 3: return n.K[DRadnoMesto];
                case KolonaOd: return n.Od.HasValue ? n.Od.Value.ToString("dd.MM.yyyy") : "";
                case KolonaDo: return n.Do.HasValue ? n.Do.Value.ToString("dd.MM.yyyy") : "";
                case KolonaDana: return n.Dana.ToString("N0");
                case KolonaStatus: return n.K[DStatus];
                case 8: return n.K[DOdobrio];
                default: return n.Napomena.Replace("\r", " ").Replace("\n", " ");
            }
        }

        private List<Red> SortiraniZahtevi()
        {
            IEnumerable<Red> f = _redovi.Where(r => Prolazi(r, -1));
            Func<Red, IComparable> kljuc;
            switch (_sortKolona)
            {
                case 0: kljuc = r => r.ID; break;
                case 1: kljuc = r => r.Godina; break;
                case KolonaOd: kljuc = r => r.Od ?? DateTime.MinValue; break;
                case KolonaDo: kljuc = r => r.Do ?? DateTime.MinValue; break;
                case KolonaDana: kljuc = r => r.Dana; break;
                case KolonaStatus: kljuc = r => RedosledStatusa(r.K[DStatus]); break;
                default: kljuc = r => Celija(r, _sortKolona); break;
            }
            return (_sortOpadajuce ? f.OrderByDescending(kljuc) : f.OrderBy(kljuc)).ThenByDescending(r => r.ID).ToList();
        }

        private float KarticaZahtevi(Graphics g, RectangleF r, int i)
        {
            List<Red> lista = SortiraniZahtevi();
            int prikaz = Math.Min(lista.Count, NajviseRedovaListe);
            float visinaReda = D(30), zaglavlje = D(32);
            float h = D(32) + D(46) + zaglavlje + Math.Max(2, prikaz) * visinaReda + (lista.Count > prikaz ? D(24) : 0);
            r = new RectangleF(r.X, r.Y, r.Width, h);
            Kartica(g, r, i);
            float a = Lok(i);
            RectangleF u = Unutra(r, i);
            string pod = (lista.Count > prikaz ? "prikazano " + prikaz.ToString("N0") + " od " + lista.Count.ToString("N0") : lista.Count.ToString("N0") + " " + RecZahtev(lista.Count))
                + (ImaFiltera ? " po izabranim filterima" : "")
                + " · klik na naslov sortira, dvoklik pokazuje zahtev u tabeli";
            NaslovKartice(g, u, a, "Zahtevi", pod, false);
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
                    if (y + visinaReda < _vidljivoOd || y > _vidljivoDo) continue;
                    Red n = lista[j];
                    string kljuc = "n:" + n.ID;
                    bool izabran = _izabran == n.ID;
                    var red = new RectangleF(u.X - D(8), y, u.Width + D(16), visinaReda);
                    if (izabran || Hover(kljuc))
                        using (var pr = Zaobljen(red, D(8))) using (var b = new SolidBrush(Isticanje)) g.FillPath(b, pr);
                    else
                        g.DrawLine(linija, u.X, y + visinaReda - 1, u.Right, y + visinaReda - 1);
                    bool uToku = n.K[DStanje] == UToku;
                    for (int k = 0; k < KoloneListe.Length; k++)
                    {
                        var celija = new RectangleF(x[k] + D(4), y, x[k + 1] - x[k] - D(8), visinaReda);
                        if (k == KolonaStatus)
                        {
                            using (var b = new SolidBrush(A(BojaStatusa(n.K[DStatus]), a))) g.FillEllipse(b, celija.X, y + (visinaReda - D(9)) / 2, D(9), D(9));
                            celija = new RectangleF(celija.X + D(15), y, celija.Width - D(15), visinaReda);
                        }
                        // Odmor u toku je istaknut datumima.
                        bool istakni = uToku && (k == KolonaOd || k == KolonaDo);
                        Color boja = k == KolonaNapomena ? Theme.TekstSporedni : istakni ? Theme.Primarna : Theme.Tekst;
                        Pisi(g, Celija(n, k), istakni || (izabran && k == 0) ? Theme.Tekstualni(9f, true) : fCel, A(boja, a), celija, DesnoListe[k] ? SfDesno : SfLevo);
                    }
                    Pogodak(red, kljuc);
                }
            if (lista.Count > prikaz)
                Pisi(g, "+ još " + (lista.Count - prikaz).ToString("N0") + " · suzite izbor filterom na karticama ili koristite tab Tabela", FMali, A(Theme.TekstSporedni, a), new RectangleF(u.X, y + D(4), u.Width, D(18)), SfLevo);
            return h;
        }

        // ================= MIŠ =================
        private PointF Logicka(Point p) { return new PointF(p.X - AutoScrollPosition.X, p.Y - AutoScrollPosition.Y); }

        private string Pogodi(Point p)
        {
            PointF l = Logicka(p);
            for (int i = _pogoci.Count - 1; i >= 0; i--)
                if (_pogoci[i].Key.Contains(l)) return _pogoci[i].Value;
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
                string akcija = _filter[dim] == vrednost ? " · klik poništava filter" : " · klik filtrira";
                if (dim == DStanje) return "Samo odmori koji su danas u toku" + akcija;
                if (dim == DRadnik)
                {
                    Preostalo p = _preostalo.FirstOrDefault(x => x.Radnik == vrednost);
                    if (p != null && !_raspodele[DRadnik].Any(x => x.Kljuc == vrednost))
                        return vrednost + ": pravo " + p.Pravo + ", iskorišćeno " + p.Iskorisceno + ", preostalo " + p.Ostaje + " (" + _godinaPrava + ".)" + akcija;
                }
                Stavka s = _raspodele[dim].FirstOrDefault(x => x.Kljuc == vrednost);
                if (s == null) return null;
                int zbir = _raspodele[dim].Sum(x => x.Broj);
                string naziv = dim == DMesec ? Meseci[int.Parse(vrednost.Substring(0, 2)) - 1] + " " + vrednost.Substring(3) : vrednost;
                string opis = NaziviDimenzija[dim] + " " + naziv + ": " + s.Zahteva.ToString("N0") + " " + RecZahtev(s.Zahteva);
                if (dim != DTrajanje)
                {
                    int dana = _redovi.Where(r => r.K[dim] == vrednost && Prolazi(r, dim)).Sum(r => r.Dana);
                    opis += ", " + dana.ToString("N0") + " " + RecDan(dana);
                }
                if (dim == DRadnik)
                {
                    Preostalo p = _preostalo.FirstOrDefault(x => x.Radnik == vrednost);
                    if (p != null) opis += " · preostalo za " + _godinaPrava + ".: " + p.Ostaje + " od " + p.Pravo;
                }
                return opis + " · " + Procenat(s.Broj, zbir) + akcija;
            }
            if (kljuc.StartsWith("y:")) return kljuc.Length == 2 ? "Sve godine prava" : "Samo zahtevi na pravo za " + kljuc.Substring(2) + ". godinu (kartica vremena prikazuje mesece korišćenja)";
            if (kljuc.StartsWith("s:")) return "Sortiraj po koloni „" + KoloneListe[int.Parse(kljuc.Substring(2))] + "“ (ponovni klik obrće redosled)";
            if (kljuc.StartsWith("n:")) return "Zahtev " + kljuc.Substring(2) + " · dvoklik ga pokazuje u tabeli";
            if (kljuc == "refresh") return "Ponovo učitaj zahteve iz baze";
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
            if (k == "refresh") { if (!_ucitava) Osvezi?.Invoke(this, EventArgs.Empty); }
            else if (k == "xall") { for (int d = 0; d < BrojDimenzija; d++) if (d != DGodina) _filter[d] = null; Filtriraj(); }
            else if (k.StartsWith("x:")) { _filter[int.Parse(k.Substring(2))] = null; Filtriraj(); }
            else if (k.StartsWith("y:")) { PostaviGodinu(k.Length == 2 ? null : k.Substring(2)); }
            else if (k.StartsWith("s:"))
            {
                int kolona = int.Parse(k.Substring(2));
                _sortOpadajuce = _sortKolona == kolona ? !_sortOpadajuce : kolona == 1 || kolona == KolonaOd || kolona == KolonaDo || kolona == KolonaDana;
                _sortKolona = kolona;
                Invalidate();
            }
            else if (k.StartsWith("n:")) { _izabran = int.Parse(k.Substring(2)); Invalidate(); }
            else if (k.StartsWith("f:"))
            {
                int dvotacka = k.IndexOf(':', 2);
                int dim = int.Parse(k.Substring(2, dvotacka - 2));
                string vrednost = k.Substring(dvotacka + 1);
                if (dim == DGodina) { PostaviGodinu(_filter[DGodina] == vrednost ? null : vrednost); return; }
                _filter[dim] = _filter[dim] == vrednost ? null : vrednost;
                Filtriraj();
            }
        }

        // Meseci pripadaju godini prava, pa se sa promenom godine poništavaju.
        private void PostaviGodinu(string godina)
        {
            if (_filter[DGodina] == godina) return;
            _filter[DGodina] = godina;
            _filter[DMesec] = null;
            Filtriraj();
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left) return;
            string k = Pogodi(e.Location);
            if (k != null && k.StartsWith("n:")) PrikaziUTabeli?.Invoke(this, int.Parse(k.Substring(2)));
        }

        private void Filtriraj()
        {
            Preracunaj();
            PocniAnimaciju();
            Invalidate();
        }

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
