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

namespace Saobracaj.Dokumenta
{
    // Dashboard učinka (Pregled učinka, dugme „Dashboard“) nad stavkama smena čekiranih radnika u periodu (UcinakPodaci).
    // Samo čitanje. Crta se GDI+-om, boje i fontovi iz Tema.Theme, raspored kao Dashboard najava (Dashboard/NajaveDashboard).
    // Mera gore desno (Iznos, Sati, Stavke) važi za sve kartice; klik na traku, deo prstena ili stubić filtrira ostale kartice.
    // Iznos stavke kao na formi (IznosStavke); sati na karticama su sati stavki, a sati smena (Aktivnosti.Ukupno) su u KPI.
    internal sealed class UcinakDashboard : UserControl
    {
        // ---------- podaci ----------
        private sealed class Red
        {
            public int Rb, SmenaID;
            public bool JeStavka;
            public DateTime Datum;
            public decimal Sati, SatiSmene, Iznos, Kola, Cena;
            public string Napomena;
            public readonly string[] K = new string[BrojDimenzija];
        }

        private sealed class Stavka
        {
            public string Kljuc, Natpis;
            public int Broj;
            public decimal Sati, Iznos;
            public bool Ostalo;
        }

        private const int DRadnik = 0, DRadnoMesto = 1, DAktivnost = 2, DObracun = 3, DDan = 4, DCena = 5;
        private const int BrojDimenzija = 6;
        private static readonly string[] NaziviDimenzija = { "Radnik", "Radno mesto", "Aktivnost", "Obračun", "Dan", "Cena" };
        private const string PoSatu = "po satu", PoUcinku = "po učinku", BezStavki = "(bez stavki)";

        private const int MeraIznos = 0, MeraSati = 1, MeraStavke = 2;
        private static readonly string[] NaziviMera = { "Iznos", "Sati", "Stavke" };

        private static readonly string[] KoloneListe = { "Datum", "Radnik", "Radno mesto", "Aktivnost", "Obračun", "Sati", "Kola", "Cena", "Iznos", "Napomena" };
        private static readonly float[] SirineListe = { .09f, .15f, .12f, .17f, .07f, .06f, .05f, .07f, .08f, .14f };
        private static readonly bool[] DesnoListe = { false, false, false, false, false, true, true, true, true, false };
        private const int NajviseRedovaListe = 300;

        private List<Red> _redovi = new List<Red>();
        private readonly string[] _filter = new string[BrojDimenzija];
        private int _mera = MeraIznos;
        private DateTime _od, _do;
        private bool _poMesecima;
        private int _radnika;
        private DateTime _osvezeno = DateTime.MinValue;
        private string _greska;
        private bool _ucitava;
        private int _sortKolona = 0;
        private bool _sortOpadajuce;
        private int? _izabran;

        // izvedeno (Preracunaj)
        private readonly List<Stavka>[] _raspodele = new List<Stavka>[BrojDimenzija];
        private decimal _iznos, _satiSmena, _satiStavki;
        private int _smena, _stavki, _radnikaURadu;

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

        public UcinakDashboard()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Pozadina;
            AutoScroll = true;
            Name = "UcinakDashboard";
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

        // t: UcinakPodaci.Ucitaj (jedan red po stavci, smena bez stavki jedan red bez aktivnosti).
        public void Prikazi(DataTable t, IList<UcinakRadnik> radnici, DateTime od, DateTime doVremena)
        {
            _od = od;
            _do = doVremena;
            _poMesecima = (doVremena - od).TotalDays > 62;
            _radnika = radnici.Count;
            Dictionary<int, UcinakRadnik> poSifri = UcinakPodaci.PoSifri(radnici);
            var redovi = new List<Red>();
            int rb = 0;
            foreach (DataRow r in t.Rows)
            {
                int sifra = Convert.ToInt32(r["Zaposleni"]);
                UcinakRadnik radnik;
                poSifri.TryGetValue(sifra, out radnik);
                bool jeStavka = !r.IsNull("StavkaID");
                bool poSatu = !r.IsNull("PoSatu") && Convert.ToBoolean(r["PoSatu"]);
                var n = new Red
                {
                    Rb = ++rb,
                    SmenaID = Convert.ToInt32(r["SmenaID"]),
                    JeStavka = jeStavka,
                    Datum = Convert.ToDateTime(r["VremeOd"]),
                    Sati = UcinakPodaci.Broj(r, "Sati"),
                    SatiSmene = UcinakPodaci.Broj(r, "SatiSmene"),
                    Iznos = UcinakPodaci.Broj(r, "Iznos"),
                    Kola = UcinakPodaci.Broj(r, "BrojVagona"),
                    Cena = UcinakPodaci.Broj(r, "Cena"),
                    Napomena = UcinakPodaci.Tekst(r, "Napomena")
                };
                n.K[DRadnik] = radnik?.Ime ?? sifra.ToString();
                n.K[DRadnoMesto] = radnik?.RadnoMesto ?? frmPregledUcinka.NazivRadnogMesta(null);
                string aktivnost = UcinakPodaci.Tekst(r, "Aktivnost");
                n.K[DAktivnost] = !jeStavka ? BezStavki : aktivnost.Length == 0 ? "(bez naziva)" : aktivnost;
                n.K[DObracun] = !jeStavka ? BezStavki : poSatu ? PoSatu : PoUcinku;
                n.K[DDan] = KljucDana(n.Datum);
                n.K[DCena] = jeStavka ? n.Cena.ToString("N2") + (poSatu ? " / sat" : " / kola") : null;
                redovi.Add(n);
            }
            _redovi = redovi;
            for (int d = 0; d < BrojDimenzija; d++)
                if (_filter[d] != null && !_redovi.Any(n => n.K[d] == _filter[d])) _filter[d] = null;
            if (_izabran.HasValue && !_redovi.Any(n => n.Rb == _izabran.Value)) _izabran = null;
            _osvezeno = DateTime.Now;
            _greska = null;
            _ucitava = false;
            Preracunaj();
            PocniAnimaciju();
            Invalidate();
        }

        private string KljucDana(DateTime d) { return _poMesecima ? d.ToString("yyyy-MM") : d.ToString("yyyy-MM-dd"); }

        // ================= RAČUNANJE =================
        private bool Prolazi(Red r, int osim)
        {
            for (int d = 0; d < BrojDimenzija; d++)
                if (d != osim && _filter[d] != null && r.K[d] != _filter[d]) return false;
            return true;
        }

        private decimal V(Stavka s) { return _mera == MeraIznos ? s.Iznos : _mera == MeraSati ? s.Sati : s.Broj; }

        private List<Stavka> Raspodela(int dim)
        {
            var lista = _redovi.Where(r => r.K[dim] != null && Prolazi(r, dim))
                .GroupBy(r => r.K[dim])
                .Select(g => new Stavka { Kljuc = g.Key, Natpis = g.Key, Broj = g.Count(r => r.JeStavka), Sati = g.Sum(r => r.Sati), Iznos = g.Sum(r => r.Iznos) })
                .ToList();
            if (dim == DDan)
            {
                // Svi dani (ili meseci) perioda, i oni bez rada.
                var kljucevi = new List<string>();
                for (DateTime d = _poMesecima ? new DateTime(_od.Year, _od.Month, 1) : _od.Date; d < _do; d = _poMesecima ? d.AddMonths(1) : d.AddDays(1))
                    kljucevi.Add(KljucDana(d));
                foreach (string k in lista.Select(s => s.Kljuc).Where(k => !kljucevi.Contains(k)).OrderBy(k => k)) kljucevi.Add(k);
                return kljucevi.OrderBy(k => k, StringComparer.Ordinal).Select(k =>
                {
                    Stavka s = lista.FirstOrDefault(x => x.Kljuc == k) ?? new Stavka { Kljuc = k };
                    s.Natpis = NatpisDana(k);
                    return s;
                }).ToList();
            }
            if (dim == DObracun)
                return lista.OrderBy(s => s.Kljuc == PoSatu ? 0 : s.Kljuc == PoUcinku ? 1 : 2).ToList();
            return lista.OrderByDescending(x => V(x)).ThenBy(s => s.Kljuc, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        private string NatpisDana(string kljuc)
        {
            DateTime d;
            if (_poMesecima)
                return DateTime.TryParseExact(kljuc, "yyyy-MM", null, System.Globalization.DateTimeStyles.None, out d) ? d.ToString("MM.yy") : kljuc;
            return DateTime.TryParseExact(kljuc, "yyyy-MM-dd", null, System.Globalization.DateTimeStyles.None, out d) ? d.ToString("dd.") : kljuc;
        }

        private static bool Vikend(string kljuc)
        {
            DateTime d;
            return DateTime.TryParseExact(kljuc, "yyyy-MM-dd", null, System.Globalization.DateTimeStyles.None, out d)
                && (d.DayOfWeek == DayOfWeek.Saturday || d.DayOfWeek == DayOfWeek.Sunday);
        }

        private void Preracunaj()
        {
            for (int d = 0; d < BrojDimenzija; d++) _raspodele[d] = Raspodela(d);
            List<Red> f = _redovi.Where(r => Prolazi(r, -1)).ToList();
            _iznos = f.Sum(r => r.Iznos);
            _satiStavki = f.Sum(r => r.Sati);
            _stavki = f.Count(r => r.JeStavka);
            // Sati smene se broje jednom po smeni, bez obzira na broj stavki.
            var smene = f.GroupBy(r => r.SmenaID).Select(g => g.First()).ToList();
            _smena = smene.Count;
            _satiSmena = smene.Sum(r => r.SatiSmene);
            _radnikaURadu = f.Select(r => r.K[DRadnik]).Distinct().Count();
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

        private static string Procenat(decimal deo, decimal ukupno)
        {
            return ukupno <= 0 ? "0%" : Math.Round(100m * deo / ukupno).ToString("0") + "%";
        }

        // Vrednost po izabranoj meri; kratko = bez decimala (stubići).
        private string Format(decimal v, bool kratko = false)
        {
            if (_mera == MeraStavke) return v.ToString("N0");
            if (_mera == MeraSati) return v.ToString(kratko ? "N0" : "N1") + " h";
            return v.ToString(kratko ? "N0" : "N2");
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
            string t = _greska != null ? "Podaci nisu dostupni."
                : _ucitava && _redovi.Count == 0 ? "Učitavanje…"
                : _redovi.Count == 0 ? "Izabrani radnici nemaju smena u periodu."
                : "Nema podataka za izabrane filtere i meru.";
            Pisi(g, t, FTekst, A(tamna ? Theme.ObaveznoIvica : Theme.TekstSporedni, a), new RectangleF(u.X, u.Y + D(52), u.Width, D(24)), SfLevo);
        }

        private bool NemaStavki(List<Stavka> stavke) { return stavke.Count == 0 || stavke.All(s => V(s) <= 0); }

        // Samo stavke sa vrednošću po izabranoj meri; ostatak preko broja mesta ide u „Ostalo“.
        private List<Stavka> Skrati(List<Stavka> stavke, int mesta)
        {
            stavke = stavke.Where(s => V(s) > 0).ToList();
            if (stavke.Count <= mesta) return stavke;
            var ostatak = stavke.Skip(mesta - 1).ToList();
            var lista = stavke.Take(mesta - 1).ToList();
            lista.Add(new Stavka
            {
                Kljuc = "Ostalo (" + ostatak.Count + ")", Natpis = "Ostalo (" + ostatak.Count + ")",
                Broj = ostatak.Sum(s => s.Broj), Sati = ostatak.Sum(s => s.Sati), Iznos = ostatak.Sum(s => s.Iznos), Ostalo = true
            });
            return lista;
        }

        private string BrojStavki(int dim, string jedan, string dva, string pet)
        {
            int n = _raspodele[dim].Count(s => V(s) > 0);
            return n.ToString("N0") + " " + Rec(n, jedan, dva, pet);
        }

        // Padež uz broj: 1 smena, 2 smene, 5 smena (11–14 kao 5).
        private static string Rec(int n, string jedan, string dva, string pet)
        {
            int k = n % 100;
            return k >= 11 && k <= 14 ? pet : n % 10 == 1 ? jedan : n % 10 >= 2 && n % 10 <= 4 ? dva : pet;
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

            float M = D(24), G = D(16);
            float minW = D(1000);
            float W = Math.Max(ClientSize.Width, minW), H = Math.Max(ClientSize.Height, D(600));
            float x0 = M, wUnutra = W - 2 * M;

            float hTraka = D(170);
            Zaglavlje(g, new RectangleF(0, 0, W, hTraka), M);

            float y = hTraka - D(48), hK = D(114);
            float wk = (wUnutra - 3 * G) / 4f;
            KpiKartica(g, new RectangleF(x0, y, wk, hK), 0, "Iznos po stavkama", _iznos.ToString("N2"), "", Ikona.Kalkulator,
                _smena > 0 ? "prosek po smeni " + (_iznos / _smena).ToString("N2") : "nema smena", false, true);
            KpiKartica(g, new RectangleF(x0 + (wk + G), y, wk, hK), 1, "Sati smena", _satiSmena.ToString("N1"), " h", Ikona.Sat,
                "u stavkama: " + _satiStavki.ToString("N1") + " h", false, false);
            KpiKartica(g, new RectangleF(x0 + 2 * (wk + G), y, wk, hK), 2, "Smene", _smena.ToString("N0"), "", Ikona.Klipbord,
                _radnikaURadu.ToString("N0") + " " + Rec(_radnikaURadu, "radnik", "radnika", "radnika") + " · " + _stavki.ToString("N0") + " " + Rec(_stavki, "stavka", "stavke", "stavki"), false, false);
            KpiKartica(g, new RectangleF(x0 + 3 * (wk + G), y, wk, hK), 3, "Iznos po satu", _satiSmena > 0 ? (_iznos / _satiSmena).ToString("N2") : "–", "", Ikona.Aktovka,
                "iznos po stavkama / sati smena", false, false);

            float yr = y + hK + G;
            float hRed = Math.Max(D(270), (H - yr - M - G) / 2f);
            float w1 = (wUnutra - 2 * G) * 0.37f, w2 = (wUnutra - 2 * G) * 0.33f, w3 = wUnutra - 2 * G - w1 - w2;
            float xa = x0, xb = x0 + w1 + G, xc = x0 + w1 + w2 + 2 * G;
            string mera = NaziviMera[_mera].ToLower();

            KarticaTrake(g, new RectangleF(xa, yr, w1, hRed), 4, DRadnik, "Po radniku", BrojStavki(DRadnik, "radnik", "radnika", "radnika") + " · " + mera + " · klik filtrira ostale kartice");
            KarticaObracun(g, new RectangleF(xb, yr, w2, hRed), 5);
            KarticaLista(g, new RectangleF(xc, yr, w3, hRed), 6, DRadnoMesto, "Radna mesta", BrojStavki(DRadnoMesto, "radno mesto", "radna mesta", "radnih mesta") + " · " + mera, true);

            float yr2 = yr + hRed + G;
            KarticaTrake(g, new RectangleF(xa, yr2, w1 + G + w2, hRed), 7, DAktivnost, "Po aktivnosti", BrojStavki(DAktivnost, "aktivnost", "aktivnosti", "aktivnosti") + " · " + mera);
            KarticaLista(g, new RectangleF(xc, yr2, w3, hRed), 8, DCena, "Po ceni aktivnosti", "VrstaAktivnosti.Cena · po satu ili po kolima", false);

            float yr3 = yr2 + hRed + G;
            KarticaStubici(g, new RectangleF(x0, yr3, wUnutra, D(260)), 9, DDan, _poMesecima ? "Po mesecu" : "Po danu",
                (_poMesecima ? "po mesecu početka smene" : "po danu početka smene · šrafirano: vikend") + " · " + mera);

            float yr4 = yr3 + D(260) + G;
            float hLista = KarticaStavke(g, new RectangleF(x0, yr4, wUnutra, 0), 10);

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
            Pisi(g, "Učinak radnika", FNaslovTrake, Color.White, new RectangleF(x - D(2), D(14), D(420), D(34)), SfLevo);
            string opseg = _radnika.ToString("N0") + " " + Rec(_radnika, "radnik", "radnika", "radnika") + " · "
                + _od.ToString("dd.MM.yyyy HH:mm") + " – " + _do.ToString("dd.MM.yyyy HH:mm") + " · samo pregled";
            Pisi(g, opseg, Theme.Tekstualni(9.5f), Theme.SvetloNaBordo, new RectangleF(x, D(48), D(560), D(20)), SfLevo);

            // Desno: mera (segmenti) i Osveži.
            float desno = r.Right - m, vrh = D(16), h = D(32);
            var osvezi = new RectangleF(desno - D(104), vrh, D(104), h);
            float ugao = _ucitava ? (float)(DateTime.Now.TimeOfDay.TotalMilliseconds * 0.36 % 360) : 0f;
            StakleDugme(g, osvezi, _ucitava ? "Učitavam…" : "Osveži", Ikona.Osvezi, ugao, "refresh");

            float sw = D(74);
            var traka = new RectangleF(osvezi.X - D(10) - NaziviMera.Length * sw - D(6), vrh, NaziviMera.Length * sw + D(6), h);
            using (var p = Zaobljen(traka, h / 2))
            {
                using (var b = new SolidBrush(Color.FromArgb(26, Color.White))) g.FillPath(b, p);
                using (var pen = new Pen(Color.FromArgb(60, Color.White))) g.DrawPath(pen, p);
            }
            for (int i = 0; i < NaziviMera.Length; i++)
            {
                var seg = new RectangleF(traka.X + D(3) + i * sw, traka.Y + D(3), sw, h - D(6));
                string kljuc = "m:" + i;
                bool izabran = _mera == i;
                if (izabran || Hover(kljuc))
                    using (var p = Zaobljen(seg, seg.Height / 2))
                    using (var b = new SolidBrush(izabran ? Color.White : Color.FromArgb(30, Color.White)))
                        g.FillPath(b, p);
                Pisi(g, NaziviMera[i], FDugme, izabran ? Theme.Primarna : Color.White, seg, SfSredina);
                Pogodak(seg, kljuc);
            }

            string stanje = _greska ?? (_osvezeno == DateTime.MinValue ? "" : "Osveženo " + _osvezeno.ToString("HH:mm:ss"));
            Pisi(g, stanje, _greska != null ? Theme.Tekstualni(9f, true) : FMali, _greska != null ? Color.White : Theme.RozeNaBordo,
                new RectangleF(traka.X - D(300), vrh + h + D(6), desno - traka.X + D(300), D(18)), SfDesno);

            // Čipovi filtera ili uputstvo.
            float cy = D(74), ch = D(28), cx = x;
            if (!ImaFiltera)
            {
                Pisi(g, "Klik na traku, deo prstena ili stubić filtrira sve kartice; mera gore desno menja sve kartice.", FMali, Theme.RozeNaBordo, new RectangleF(cx, cy, D(640), ch), SfLevo);
                return;
            }
            int cipova = 0;
            for (int dim = 0; dim < BrojDimenzija; dim++)
            {
                if (_filter[dim] == null) continue;
                string vrednost = dim == DDan ? NatpisDana(_filter[dim]) : _filter[dim];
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
        private void KpiKartica(Graphics g, RectangleF r, int i, string naziv, string vrednost, string jedinica, Ikona ikona,
            string pod, bool istakniPod, bool glavna)
        {
            Kartica(g, r, i);
            float a = Lok(i);
            RectangleF u = Unutra(r, i);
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

        // ---------- trake: naziv | traka | vrednost ----------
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
            decimal max = Math.Max(0.0001m, prikaz.Max(x => V(x))), zbir = Math.Max(0.0001m, sve.Sum(x => V(x)));
            float sirinaNaziva = Math.Min(D(260), u.Width * 0.40f), sirinaBroja = D(130);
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
                float w = Math.Max(D(10), staza * (float)(V(s) / max)) * Ublazi(_anim * 1.2f - k * 0.05f);
                if (w > 1 && V(s) > 0)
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
                Pisi(g, Format(V(s)) + "  " + Procenat(V(s), zbir), FBroj, A(Theme.Tekst, la), new RectangleF(u.Right - sirinaBroja, y, sirinaBroja, visinaReda - D(6)), SfDesno);
                if (!s.Ostalo) Pogodak(red, kljuc);
                y += visinaReda;
            }
        }

        // ---------- lista: naziv i vrednost, tanka traka ispod ----------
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
            decimal max = Math.Max(0.0001m, prikaz.Max(x => V(x))), zbir = Math.Max(0.0001m, sve.Sum(x => V(x)));
            Color tekst = tamna ? Color.White : Theme.Tekst;
            Color stazaBoja = tamna ? Color.FromArgb(40, Color.White) : Staza;
            float sirinaBroja = D(130);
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
                Pisi(g, Format(V(s)) + "  " + Procenat(V(s), zbir), FBroj, A(tekst, la), new RectangleF(u.Right - sirinaBroja, y, sirinaBroja, D(17)), SfDesno);
                var tr = new RectangleF(u.X, y + D(20), u.Width, D(7));
                using (var pr = Zaobljen(tr, tr.Height / 2)) using (var b = new SolidBrush(A(stazaBoja, la))) g.FillPath(b, pr);
                float w = Math.Max(D(7), u.Width * (float)(V(s) / max)) * Ublazi(_anim * 1.2f - k * 0.05f);
                if (w > 1 && V(s) > 0)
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

        // ---------- način obračuna (prsten + legenda) ----------
        private static Color BojaObracuna(string kljuc)
        {
            return kljuc == PoSatu ? Theme.Primarna
                : kljuc == PoUcinku ? Theme.Mesaj(Color.White, Theme.Primarna, .55)
                : Theme.Mesaj(Color.White, Theme.TekstSporedni, .45);
        }

        private void KarticaObracun(Graphics g, RectangleF r, int i)
        {
            Kartica(g, r, i);
            float a = Lok(i);
            RectangleF u = Unutra(r, i);
            NaslovKartice(g, u, a, "Način obračuna", "po satu · po učinku (kola) · " + NaziviMera[_mera].ToLower(), false);
            List<Stavka> stavke = _raspodele[DObracun].Where(s => V(s) > 0).ToList();
            if (stavke.Count == 0) { Prazno(g, u, a); return; }

            decimal zbir = Math.Max(0.0001m, stavke.Sum(x => V(x)));
            float prostor = u.Height - D(48);
            float dia = Math.Max(D(90), Math.Min(prostor - D(8), u.Width * 0.40f));
            var krug = new RectangleF(u.X, u.Y + D(48) + Math.Max(0, (prostor - dia) / 2), dia, dia);
            float deb = Math.Max(D(12), dia * 0.13f);
            var luk = new RectangleF(krug.X + deb / 2, krug.Y + deb / 2, krug.Width - deb, krug.Height - deb);
            using (var pen = new Pen(A(Staza, a), deb)) g.DrawEllipse(pen, luk);
            _prstenCentar = new PointF(krug.X + dia / 2, krug.Y + dia / 2);
            _prstenSpolja = dia / 2 + D(3);
            _prstenUnutra = dia / 2 - deb - D(3);

            bool filtrirano = _filter[DObracun] != null;
            float pocetak = -90, napredak = Ublazi(_anim * 1.1f);
            float razmak = stavke.Count > 1 ? 2f : 0f;
            foreach (Stavka s in stavke)
            {
                float ugao = 360f * (float)(V(s) / zbir) * napredak;
                string kljuc = KljucFiltera(DObracun, s.Kljuc);
                bool izabran = _filter[DObracun] == s.Kljuc, hov = Hover(kljuc);
                if (ugao > razmak + 0.5f)
                {
                    Color boja = BojaObracuna(s.Kljuc);
                    if (filtrirano && !izabran && !hov) boja = Color.FromArgb(70, boja);
                    using (var pen = new Pen(boja, hov || izabran ? deb + D(4) : deb))
                        g.DrawArc(pen, luk, pocetak + razmak / 2, ugao - razmak);
                }
                _prstenDelovi.Add(Tuple.Create(pocetak, ugao, kljuc));
                pocetak += ugao;
            }
            decimal sredina = filtrirano ? V(stavke.FirstOrDefault(x => x.Kljuc == _filter[DObracun]) ?? new Stavka()) : zbir;
            Pisi(g, Format(sredina * (decimal)napredak, true), FPrsten, Theme.Tekst, new RectangleF(krug.X, krug.Y + dia * 0.30f, krug.Width, dia * 0.26f), SfSredina);
            Pisi(g, filtrirano ? _filter[DObracun] : "ukupno", FMali, Theme.TekstSporedni, new RectangleF(krug.X + deb, krug.Y + dia * 0.54f, krug.Width - 2 * deb, D(18)), SfSredina);

            float lx = krug.Right + D(14), lw = u.Right - lx;
            float ly = u.Y + D(48) + Math.Max(0, (prostor - stavke.Count * D(28)) / 2);
            foreach (Stavka s in stavke)
            {
                var red = new RectangleF(lx - D(6), ly, lw + D(12), D(24));
                string kljuc = KljucFiltera(DObracun, s.Kljuc);
                bool izabran = _filter[DObracun] == s.Kljuc;
                if (Hover(kljuc) || izabran) using (var pr = Zaobljen(red, D(8))) using (var b = new SolidBrush(Isticanje)) g.FillPath(b, pr);
                using (var b = new SolidBrush(A(BojaObracuna(s.Kljuc), a))) g.FillEllipse(b, red.X + D(8), red.Y + D(7), D(10), D(10));
                float sirinaBroja = lw < D(220) ? D(70) : D(120);
                Pisi(g, s.Kljuc, izabran ? FBroj : FTekst, A(izabran ? Theme.Primarna : Theme.Tekst, a), new RectangleF(red.X + D(24), red.Y, red.Width - D(24) - sirinaBroja - D(6), red.Height), SfLevo);
                Pisi(g, Format(V(s), true) + (lw < D(220) ? "" : "  " + Procenat(V(s), zbir)), FBroj, A(Theme.Tekst, a), new RectangleF(red.Right - sirinaBroja - D(6), red.Y, sirinaBroja, red.Height), SfDesno);
                Pogodak(red, kljuc);
                ly += D(28);
            }
        }

        // ---------- stubići po danu (ili mesecu) ----------
        private void KarticaStubici(Graphics g, RectangleF r, int i, int dim, string naslov, string pod)
        {
            Kartica(g, r, i);
            float a = Lok(i);
            RectangleF u = Unutra(r, i);
            NaslovKartice(g, u, a, naslov, pod, false);
            List<Stavka> stavke = _raspodele[dim];
            if (NemaStavki(stavke)) { Prazno(g, u, a); return; }

            decimal max = Math.Max(0.0001m, stavke.Max(x => V(x)));
            float vrh = u.Y + D(68), dno = u.Bottom - D(24);
            float sirina = u.Width / stavke.Count, sirinaStuba = Math.Min(D(46), sirina * 0.6f);
            bool filtrirano = _filter[dim] != null;
            bool brojevi = sirina >= D(40);
            for (int k = 0; k < stavke.Count; k++)
            {
                Stavka s = stavke[k];
                decimal v = V(s);
                float cx = u.X + sirina * k + sirina / 2;
                float h = v <= 0 ? D(3) : Math.Max(D(6), (dno - vrh) * (float)(v / max)) * Ublazi(_anim * 1.2f - k * 0.03f);
                var stub = new RectangleF(cx - sirinaStuba / 2, dno - h, sirinaStuba, h);
                string kljuc = KljucFiltera(dim, s.Kljuc);
                bool izabran = _filter[dim] == s.Kljuc, hov = Hover(kljuc);
                float bledo = filtrirano && !izabran && !hov ? 0.35f : 1f;
                using (var pr = Zaobljen(stub, Math.Min(D(9), sirinaStuba / 2)))
                {
                    if (v <= 0)
                    {
                        using (var b = new SolidBrush(A(Staza, a))) g.FillPath(b, pr);
                    }
                    else if (!_poMesecima && Vikend(s.Kljuc) && !izabran && !hov)
                    {
                        using (var hb = new HatchBrush(HatchStyle.WideUpwardDiagonal, A(Theme.Primarna, a * bledo), A(Color.White, a))) g.FillPath(hb, pr);
                        using (var pen = new Pen(A(Theme.Primarna, a * bledo))) g.DrawPath(pen, pr);
                    }
                    else
                    {
                        Color boja = izabran || hov ? Theme.Primarna : Sekundarna;
                        using (var b = new SolidBrush(A(boja, a * bledo))) g.FillPath(b, pr);
                    }
                }
                if (v > 0 && (brojevi || izabran || hov))
                    Pisi(g, Format(v, true), FBroj, A(Theme.Tekst, a * Math.Max(bledo, 0.6f)), new RectangleF(cx - Math.Max(sirina, D(80)) / 2, stub.Y - D(20), Math.Max(sirina, D(80)), D(18)), SfSredina);
                Font natpis = sirina < D(40) ? Theme.Tekstualni(7f, izabran) : izabran ? FBroj : FMali;
                Pisi(g, s.Natpis, natpis, A(izabran ? Theme.Primarna : Theme.TekstSporedni, a), new RectangleF(cx - sirina / 2 - D(2), dno + D(4), sirina + D(4), D(18)), SfSredina);
                if (v > 0) Pogodak(new RectangleF(cx - sirina / 2, vrh - D(20), sirina, dno - vrh + D(44)), kljuc);
            }
        }

        // ---------- lista stavki (filteri sa kartica važe i za listu) ----------
        private string Celija(Red n, int kolona)
        {
            switch (kolona)
            {
                case 0: return n.Datum.ToString("dd.MM.yy HH:mm");
                case 1: return n.K[DRadnik];
                case 2: return n.K[DRadnoMesto];
                case 3: return n.K[DAktivnost];
                case 4: return n.K[DObracun];
                case 5: return n.JeStavka ? n.Sati.ToString("N2") : n.SatiSmene.ToString("N2");
                case 6: return n.JeStavka && n.K[DObracun] == PoUcinku ? n.Kola.ToString("N0") : "";
                case 7: return n.JeStavka ? n.Cena.ToString("N2") : "";
                case 8: return n.Iznos.ToString("N2");
                default: return n.Napomena.Replace("\r", " ").Replace("\n", " ");
            }
        }

        private List<Red> SortiraneStavke()
        {
            IEnumerable<Red> f = _redovi.Where(r => Prolazi(r, -1));
            Func<Red, IComparable> kljuc;
            switch (_sortKolona)
            {
                case 0: kljuc = r => r.Datum; break;
                case 5: kljuc = r => r.JeStavka ? r.Sati : r.SatiSmene; break;
                case 6: kljuc = r => r.Kola; break;
                case 7: kljuc = r => r.Cena; break;
                case 8: kljuc = r => r.Iznos; break;
                default: kljuc = r => Celija(r, _sortKolona); break;
            }
            return (_sortOpadajuce ? f.OrderByDescending(kljuc) : f.OrderBy(kljuc)).ThenBy(r => r.Rb).ToList();
        }

        private float KarticaStavke(Graphics g, RectangleF r, int i)
        {
            List<Red> lista = SortiraneStavke();
            int prikaz = Math.Min(lista.Count, NajviseRedovaListe);
            float visinaReda = D(30), zaglavlje = D(32);
            float h = D(32) + D(46) + zaglavlje + Math.Max(2, prikaz) * visinaReda + (lista.Count > prikaz ? D(24) : 0);
            r = new RectangleF(r.X, r.Y, r.Width, h);
            Kartica(g, r, i);
            float a = Lok(i);
            RectangleF u = Unutra(r, i);
            string pod = (lista.Count > prikaz ? "prikazano " + prikaz.ToString("N0") + " od " + lista.Count.ToString("N0") : lista.Count.ToString("N0") + " " + Rec(lista.Count, "red", "reda", "redova"))
                + (ImaFiltera ? " po izabranim filterima" : "")
                + " · smena bez stavki: sati smene · klik na naslov sortira";
            NaslovKartice(g, u, a, "Stavke smena", pod, false);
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
                    string kljuc = "n:" + n.Rb;
                    bool izabran = _izabran == n.Rb;
                    var red = new RectangleF(u.X - D(8), y, u.Width + D(16), visinaReda);
                    if (izabran || Hover(kljuc))
                        using (var pr = Zaobljen(red, D(8))) using (var b = new SolidBrush(Isticanje)) g.FillPath(b, pr);
                    else
                        g.DrawLine(linija, u.X, y + visinaReda - 1, u.Right, y + visinaReda - 1);
                    for (int k = 0; k < KoloneListe.Length; k++)
                    {
                        var celija = new RectangleF(x[k] + D(4), y, x[k + 1] - x[k] - D(8), visinaReda);
                        if (k == 4)
                        {
                            using (var b = new SolidBrush(A(BojaObracuna(n.K[DObracun]), a))) g.FillEllipse(b, celija.X, y + (visinaReda - D(9)) / 2, D(9), D(9));
                            celija = new RectangleF(celija.X + D(15), y, celija.Width - D(15), visinaReda);
                        }
                        Color boja = k == 9 || !n.JeStavka ? Theme.TekstSporedni : k == 8 ? Theme.Primarna : Theme.Tekst;
                        Pisi(g, Celija(n, k), k == 8 ? Theme.Tekstualni(9f, true) : fCel, A(boja, a), celija, DesnoListe[k] ? SfDesno : SfLevo);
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
                string naziv = dim == DDan ? NatpisDana(vrednost) + (_poMesecima ? "" : " " + vrednost.Substring(5, 2) + "." + vrednost.Substring(0, 4) + ".") : vrednost;
                return NaziviDimenzija[dim] + " " + naziv + ": iznos " + s.Iznos.ToString("N2") + " · " + s.Sati.ToString("N2") + " h · "
                    + s.Broj.ToString("N0") + " " + Rec(s.Broj, "stavka", "stavke", "stavki")
                    + (_filter[dim] == vrednost ? " · klik poništava filter" : " · klik filtrira");
            }
            if (kljuc.StartsWith("m:")) return "Mera na svim karticama: " + NaziviMera[int.Parse(kljuc.Substring(2))].ToLower();
            if (kljuc.StartsWith("s:")) return "Sortiraj po koloni „" + KoloneListe[int.Parse(kljuc.Substring(2))] + "“ (ponovni klik obrće redosled)";
            if (kljuc == "refresh") return "Ponovo učitaj smene i stavke iz baze";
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
            else if (k == "xall") { for (int d = 0; d < BrojDimenzija; d++) _filter[d] = null; Filtriraj(); }
            else if (k.StartsWith("x:")) { _filter[int.Parse(k.Substring(2))] = null; Filtriraj(); }
            else if (k.StartsWith("m:"))
            {
                int mera = int.Parse(k.Substring(2));
                if (mera == _mera) return;
                _mera = mera;
                Filtriraj();
            }
            else if (k.StartsWith("s:"))
            {
                int kolona = int.Parse(k.Substring(2));
                _sortOpadajuce = _sortKolona == kolona ? !_sortOpadajuce : kolona >= 5 && kolona <= 8;
                _sortKolona = kolona;
                Invalidate();
            }
            else if (k.StartsWith("n:")) { _izabran = int.Parse(k.Substring(2)); Invalidate(); }
            else if (k.StartsWith("f:"))
            {
                int dvotacka = k.IndexOf(':', 2);
                int dim = int.Parse(k.Substring(2, dvotacka - 2));
                string vrednost = k.Substring(dvotacka + 1);
                _filter[dim] = _filter[dim] == vrednost ? null : vrednost;
                Filtriraj();
            }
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
