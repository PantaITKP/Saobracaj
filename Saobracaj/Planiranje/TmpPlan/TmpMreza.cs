using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.TmpPlan
{
    // Šta ruta mora da izdrži: vuča i najveća masa po osovini svih lokomotiva u vozu.
    internal struct KlasaVoza
    {
        internal bool Elektro;
        internal decimal Osovinsko;
        internal decimal Vmax;          // najmanji Vmax serija u vozu; 0 = nije upisan. Ne utiče na put, samo na trajanje reži vožnje.
        private int broj, brzina;       // izračunati jednom: pretraga pita milionima puta
        internal int Brzina { get { return brzina > 0 ? brzina : (brzina = (int)(Vmax * 10) + 1); } }
        internal int Broj { get { return broj > 0 ? broj : (broj = (int)(Osovinsko * 100) * 2 + (Elektro ? 1 : 0) + 2); } }

        internal static KlasaVoza Za(SerijaLok s)
        {
            var kl = new KlasaVoza { Elektro = s.Elektro, Osovinsko = s.MasaPoOsovini ?? 0, Vmax = s.VmaxKmh ?? 0 };
            kl.broj = kl.Broj;
            kl.brzina = kl.Brzina;
            return kl;
        }

        internal static KlasaVoza Za(params SerijaLok[] serije)
        {
            return new KlasaVoza { Elektro = serije.Any(s => s.Elektro), Osovinsko = serije.Max(s => s.MasaPoOsovini ?? 0), Vmax = serije.Where(s => s.VmaxKmh > 0).Select(s => s.VmaxKmh.Value).DefaultIfEmpty(0).Min() };
        }
    }

    // Keš je bezbedan za više niti: priprema i lanci pretrage idu uporedo.
    // Rute po mreži (Dijkstra iz postojećeg Graf), trase uz njih i zatvori pruga; sve što se ponavlja je u kešu.
    internal sealed class TmpMreza
    {
        internal const int PomerajZatvoraMin = 30, NajviseZatvoraMin = 12 * 60, NajviseObilazaka = 10;
        // Kilometar bez trase se vrednuje kao kilometar dužeg puta: lanac trasa sme da bude duži od najkraće rute.
        private const decimal KaznaBezTrase = 1m;
        private const decimal NajvecaDuzinaLanca = 1.4m;     // isto ograničenje kao u KombinacijeTrasa

        private readonly PlanKontekst k;
        private readonly List<TrasaZaRutu> trase;
        private readonly Dictionary<int, TrasaZaRutu> trasaPoId;
        private readonly Dictionary<int, VezaMreze> veze;
        private readonly ConcurrentDictionary<int, GrafKlase> grafovi = new ConcurrentDictionary<int, GrafKlase>();
        private readonly ConcurrentDictionary<ValueTuple<Graf, int>, Dictionary<int, decimal>> rastojanja = new ConcurrentDictionary<ValueTuple<Graf, int>, Dictionary<int, decimal>>();
        private readonly ConcurrentDictionary<ValueTuple<Izbor, int, int>, Lazy<List<PutVoza>>> putevi = new ConcurrentDictionary<ValueTuple<Izbor, int, int>, Lazy<List<PutVoza>>>();
        private readonly ConcurrentDictionary<ValueTuple<GrafKlase, int, int, int>, PutVoza> rezi = new ConcurrentDictionary<ValueTuple<GrafKlase, int, int, int>, PutVoza>();
        internal readonly TmpZatvori Zatvori;
        private readonly decimal[] granicaMase, granicaDuzine;
        private readonly List<VezaMreze> vezeBezKiM;
        internal readonly TmpTrajanja Trajanja;
        private readonly TmpParametri p;
        private readonly int primopredajaMin, zatvorKolosekaMin;

        internal TmpMreza(PlanKontekst kontekst, IEnumerable<TrasaZaRutu> sveTrase, IEnumerable<VremeVoznje> vremena, TmpParametri p)
        {
            k = kontekst;
            this.p = p;
            primopredajaMin = p.PrimopredajaMin;
            zatvorKolosekaMin = p.ZatvorKolosekaMin;
            trase = sveTrase.Where(t => t.OdID.HasValue && t.DoID.HasValue && t.OdID != t.DoID).ToList();
            granicaMase = trase.Where(t => t.MaxMasaT.HasValue).Select(t => t.MaxMasaT.Value).Distinct().ToArray();
            granicaDuzine = trase.Where(t => t.MaxDuzinaM.HasValue).Select(t => t.MaxDuzinaM.Value).Distinct().ToArray();
            trasaPoId = trase.GroupBy(t => t.ID).ToDictionary(g => g.Key, g => g.First());
            veze = k.Veze.ToDictionary(v => v.ID);
            vezeBezKiM = k.Veze.Where(v => !v.KiM).ToList();
            Trajanja = new TmpTrajanja(vremena, p, Km);
            Zatvori = new TmpZatvori(k, p);
        }

        // Dozvoljeno osovinsko opterećenje: iz registra, a bez njega po klasi pruge; null = nema podatka.
        internal static decimal? DozvoljenoOsovinsko(VezaMreze v) { return v.OsovinskoT ?? Rutiranje.OsovinskoIzKlase(v.Klasa); }

        // Put osoblja: drumom po matrici (dorada v4), a bez nje po dužini pruge i BRZINA_PUTA_OSOBLJA_KMH.
        internal PuteviAuta Putevi;

        internal decimal? KmOsoblja(int od, int doS)
        {
            if (od == doS) return 0;
            return Putevi == null ? Km(od, doS) : Putevi.KmZaokruzeno(od, doS);
        }

        // Isto za pretragu; double.MaxValue = nema puta.
        internal double DaljinaOsoblja(int od, int doS)
        {
            if (od == doS) return 0;
            if (Putevi != null) return Putevi.Daljina(od, doS);
            decimal? km = Km(od, doS);
            return km.HasValue ? (double)km.Value : double.MaxValue;
        }

        // Kad čovek može da krene na posao u drugoj stanici; na lokomotivi posle puta ide i primopredaja. MaxValue = nema puta.
        internal DateTime StizeOsoblje(int od, int doS, DateTime krece, bool naLokomotivu)
        {
            if (od == doS) return krece;
            if (Putevi != null)
            {
                DateTime t = Putevi.Stize(od, doS, krece);
                return naLokomotivu && t < DateTime.MaxValue ? t.AddMinutes(primopredajaMin) : t;
            }
            decimal? km = Km(od, doS);
            return km.HasValue ? krece.AddHours((double)(km.Value / p.BrzinaPutaOsoblja)) : DateTime.MaxValue;
        }

        // Odmor teče od dolaska u OJ (dorada v4): kad čovek posle rada najranije sme da krene iz OJ na sledeću smenu. Povratak retko kreće
        // odmah i pravo, pa se računa i dozvoljeno skretanje.
        internal DateTime Odmoran(DateTime krajRada, int mesto, int oj, double odmorH)
        {
            if (Putevi != null && mesto != oj)
            {
                DateTime kuci = Putevi.Stize(mesto, oj, krajRada.AddMinutes(primopredajaMin));
                if (kuci < DateTime.MaxValue) krajRada = kuci.AddMinutes(p.AutoSkretanjeMin);
            }
            return krajRada.AddHours(odmorH);
        }

        // Kad posle odmora može da bude na radu u stanici. Bez matrice puteva odmor teče do početka rada, kao ranije.
        internal DateTime PosleOdmora(DateTime krajRada, int mesto, int oj, int stanica, double odmorH)
        {
            DateTime t = Odmoran(krajRada, mesto, oj, odmorH);
            return Putevi == null ? t : StizeOsoblje(oj, stanica, t, true);
        }

        internal VezaMreze Veza(int id) { return veze[id]; }
        internal TrasaZaRutu Trasa(int id) { TrasaZaRutu t; return trasaPoId.TryGetValue(id, out t) ? t : null; }

        internal bool Sme(VezaMreze v, KlasaVoza kl)
        {
            if (v.KiM || (kl.Elektro && v.Elektrificirana != true)) return false;
            decimal? o = DozvoljenoOsovinsko(v);
            return !o.HasValue || kl.Osovinsko <= o.Value;
        }

        private sealed class GrafKlase
        {
            internal int Broj;
            internal Graf Graf;
            internal List<VezaMreze> Veze;
        }

        // Samo deo mreže u kom put od–do nije duži od granice: lanci trasa do te dužine su isti kao na celoj mreži, a traže se mnogo brže.
        private Graf Uzi(Graf g, IEnumerable<VezaMreze> sve, int od, int doS, decimal granica)
        {
            Dictionary<int, decimal> a = SvaRastojanja(g, od), b = SvaRastojanja(g, doS);
            Func<int, bool> tu = s => { decimal x, y; return a.TryGetValue(s, out x) && b.TryGetValue(s, out y) && x + y <= granica; };
            return new Graf(sve.Where(v => tu(v.A) && tu(v.B)));
        }

        private readonly Dictionary<string, GrafKlase> poVezama = new Dictionary<string, GrafKlase>();

        // Klase voza koje smeju na iste veze dele jedan Graf (i sve rute i rastojanja izračunate na njemu).
        private GrafKlase Klasa(KlasaVoza kl)
        {
            GrafKlase g;
            int broj = kl.Broj;
            return grafovi.TryGetValue(broj, out g) ? g : NovaKlasa(kl, broj);
        }

        private GrafKlase NovaKlasa(KlasaVoza kl, int broj)
        {
            GrafKlase g;
            List<VezaMreze> sme = k.Veze.Where(v => Sme(v, kl)).ToList();
            string potpis = string.Join(",", sme.Select(v => v.ID));
            lock (poVezama)
            {
                if (!poVezama.TryGetValue(potpis, out g)) poVezama[potpis] = g = new GrafKlase { Broj = poVezama.Count, Graf = new Graf(sme), Veze = sme };
            }
            return grafovi[broj] = g;
        }

        private Graf GrafZa(KlasaVoza kl) { return Klasa(kl).Graf; }

        // Najkraći km po celoj mreži (bez KiM), bez obzira na lokomotivu.
        internal decimal? Km(int od, int doS) { return Nadji(k.Graf, od, doS); }
        internal decimal? Km(int od, int doS, KlasaVoza kl) { return od == doS ? 0 : Nadji(GrafZa(kl), od, doS); }

        private decimal? Nadji(Graf g, int od, int doS)
        {
            if (od == doS) return 0;
            decimal km;
            return SvaRastojanja(g, od).TryGetValue(doS, out km) ? km : (decimal?)null;
        }

        private Dictionary<int, decimal> SvaRastojanja(Graf g, int od)
        {
            Dictionary<int, decimal> d;
            var kk = ValueTuple.Create(g, od);
            if (!rastojanja.TryGetValue(kk, out d)) rastojanja[kk] = d = g.Rastojanja(od);
            return d;
        }

        // Km od jedne stanice do svih dostupnih (i do nje same: 0).
        internal Dictionary<int, decimal> OdStanice(int od, KlasaVoza kl) { return SvaRastojanja(GrafZa(kl), od); }

        private static List<DeonicaRute> Kopija(IEnumerable<DeonicaRute> d)
        {
            return d.Select((x, i) => new DeonicaRute { RB = i + 1, VezaID = x.VezaID, OdID = x.OdID, DoID = x.DoID, PrugaID = x.PrugaID, Km = x.Km, Elektrificirana = x.Elektrificirana }).ToList();
        }

        // Trase uz datu rutu; susedni delovi bez trase su jedan ad hoc zahtev.
        internal List<DeoPuta> Delovi(IList<DeonicaRute> deonice, decimal? brutoT, decimal? duzinaM)
        {
            if (deonice.Count == 0) return new List<DeoPuta>();
            var r = new RezultatRute { Deonice = deonice.ToList(), Km = deonice.Sum(d => d.Km) };
            r.Mesta.Add(deonice[0].OdID);
            r.Mesta.AddRange(deonice.Select(d => d.DoID));
            // Trasa dolazi u obzir samo između dva mesta rute.
            var mesta = new HashSet<int>(r.Mesta);
            KombinacijaTrasa naj = KombinacijeTrasa.Izracunaj(new[] { r }, trase.Where(t => mesta.Contains(t.OdID.Value) && mesta.Contains(t.DoID.Value)).ToList(), brutoT, duzinaM, 1, null, Uzi(k.Graf, vezeBezKiM, r.Mesta[0], r.Mesta[r.Mesta.Count - 1], r.Km + 0.01m)).FirstOrDefault();
            return naj == null ? new List<DeoPuta> { new DeoPuta { OdID = r.Mesta[0], DoID = r.Mesta[r.Mesta.Count - 1], Km = r.Km } } : IzKombinacije(naj);
        }

        internal static List<DeoPuta> IzKombinacije(KombinacijaTrasa komb)
        {
            var l = new List<DeoPuta>();
            foreach (DeoKombinacije d in komb.Delovi)
            {
                DeoPuta pre = l.LastOrDefault();
                if (d.Trasa == null && pre != null && pre.BezTrase)
                {
                    pre.DoID = d.DoID;
                    pre.Km += d.Km;
                    continue;
                }
                l.Add(new DeoPuta { OdID = d.OdID, DoID = d.DoID, Km = d.Km, TrasaID = d.Trasa == null ? (int?)null : d.Trasa.ID, TrasaBroj = d.Trasa == null ? null : (d.Trasa.Broj ?? "").Trim() });
            }
            return l;
        }

        // Najkraće vreme po deonicama bez obzira na masu: Vmax deonice, serije i teretnog voza.
        internal double[] MinutaPoVmaxu(IEnumerable<DeonicaRute> deonice, decimal vmaxSerije)
        {
            return deonice.Select(d =>
            {
                VezaMreze v = veze[d.VezaID];
                decimal b = Math.Min(v.Vmax.HasValue && v.Vmax.Value > 0 ? v.Vmax.Value : p.BrzinaBezVmax, p.VmaxTeretnog);
                return (double)(d.Km / (vmaxSerije > 0 ? Math.Min(b, vmaxSerije) : b) * 60);
            }).ToArray();
        }

        // Računato vreme između dve stanice najkraćim putem (za proveru istorije); null = nema puta.
        internal double? Racunato(int od, int doS)
        {
            double? r;
            var kljuc = ValueTuple.Create(od, doS);
            if (racunata.TryGetValue(kljuc, out r)) return r;
            List<DeonicaRute> d = od == doS ? null : k.Graf.Najkraca(od, doS);
            return racunata[kljuc] = d == null || d.Count == 0 ? (double?)null : MinutaPoVmaxu(d, 0).Sum() + p.DodatakPolazakMin;
        }

        private readonly ConcurrentDictionary<ValueTuple<int, int>, double?> racunata = new ConcurrentDictionary<ValueTuple<int, int>, double?>();

        // Isti put sa trajanjem za masu voza: teži voz od uobičajenog vozi duže od proseka iz istorije.
        internal PutVoza ZaMasu(PutVoza put, IList<double> minuta)
        {
            TrajanjeVoznje t = Trajanja.Iz(put.Osnova, minuta);
            return t.Minuta == put.Trajanje.Minuta && t.Racunato == put.Trajanje.Racunato ? put : put.SaTrajanjem(t);
        }

        internal PutVoza IzDeonica(IList<DeonicaRute> deonice, List<DeoPuta> delovi, bool jeRezi, decimal vmaxSerije = 0)
        {
            var p = new PutVoza { OdID = deonice[0].OdID, DoID = deonice[deonice.Count - 1].DoID, Deonice = Kopija(deonice), Km = deonice.Sum(d => d.Km), Delovi = delovi };
            p.KmNajkrace = Km(p.OdID, p.DoID) ?? p.Km;
            p.ViaID = Via(p);
            p.Osnova = Trajanja.Osnova(p.Deonice, p.Delovi, jeRezi);
            p.Trajanje = Trajanja.Iz(p.Osnova, MinutaPoVmaxu(p.Deonice, vmaxSerije));
            return p;
        }

        // Stanica po kojoj se vidi da ruta nije najkraća: najudaljenija od najkraće rute (npr. „Via Bogojevo“).
        private int? Via(PutVoza p)
        {
            if (p.Km <= p.KmNajkrace * 1.05m + 2) return null;
            List<DeonicaRute> naj = k.Graf.Najkraca(p.OdID, p.DoID);
            if (naj == null) return null;
            var na = new HashSet<int>(naj.Select(d => d.DoID)) { p.OdID };
            decimal km = 0, sredina = p.Km / 2, najbolje = decimal.MaxValue;
            int? via = null;
            foreach (DeonicaRute d in p.Deonice)
            {
                km += d.Km;
                if (na.Contains(d.DoID) || (stajanje.Count > 0 && !stajanje.Contains(d.DoID))) continue;
                decimal o = Math.Abs(km - sredina);
                if (o < najbolje) { najbolje = o; via = d.DoID; }
            }
            return via;
        }

        private HashSet<int> stajanje = new HashSet<int>();
        internal void PostaviMestaZaStajanje(HashSet<int> mesta) { stajanje = mesta; }
        internal bool MozeDaStane(int stanica) { return stajanje.Count == 0 || stajanje.Contains(stanica); }

        // Masa i dužina voza utiču samo na to koje trase dolaze u obzir, pa vozovi između istih granica dele put.
        private static int Razred(decimal[] granice, decimal? v)
        {
            if (!v.HasValue) return -1;
            int n = 0;
            decimal x = v.Value;
            foreach (decimal g in granice) if (g < x) n++;
            return n;
        }

        // Trase koje uopšte mogu da budu deo lanca: put preko njih nije duži od dozvoljenog produženja (1,4 × najkraća ruta).
        private List<TrasaZaRutu> UzPut(Graf g, int od, int doS, decimal km)
        {
            Dictionary<int, decimal> a = SvaRastojanja(g, od), b = SvaRastojanja(g, doS);
            return trase.Where(t =>
            {
                decimal x, y, d;
                return a.TryGetValue(t.OdID.Value, out x) && b.TryGetValue(t.DoID.Value, out y) && x + y <= km * NajvecaDuzinaLanca
                    && SvaRastojanja(g, t.OdID.Value).TryGetValue(t.DoID.Value, out d) && x + d + y <= km * NajvecaDuzinaLanca;
            }).ToList();
        }

        // Najkraća ruta i trase koje dolaze u obzir; granice mase i dužine samo tih trasa odlučuju da li dva voza dele put.
        private sealed class Izbor
        {
            internal List<DeonicaRute> Najkraca;
            internal Graf Graf, Mreza;
            internal List<TrasaZaRutu> Trase = new List<TrasaZaRutu>();
            internal decimal[] Mase = new decimal[0], Duzine = new decimal[0];
        }

        private readonly ConcurrentDictionary<ValueTuple<GrafKlase, int, int>, Izbor> izbori = new ConcurrentDictionary<ValueTuple<GrafKlase, int, int>, Izbor>();

        private Izbor NoviIzbor(GrafKlase gk, int od, int doS)
        {
            Graf g = gk.Graf;
            var c = new Izbor { Najkraca = od == doS ? null : g.Najkraca(od, doS) };
            if (c.Najkraca == null || c.Najkraca.Count == 0) return c;
            decimal km = c.Najkraca.Sum(d => d.Km);
            c.Trase = UzPut(g, od, doS, km);
            c.Graf = Uzi(g, gk.Veze, od, doS, km * NajvecaDuzinaLanca);
            c.Mreza = Uzi(k.Graf, vezeBezKiM, od, doS, km * NajvecaDuzinaLanca);
            c.Mase = c.Trase.Where(t => t.MaxMasaT.HasValue).Select(t => t.MaxMasaT.Value).Distinct().ToArray();
            c.Duzine = c.Trase.Where(t => t.MaxDuzinaM.HasValue).Select(t => t.MaxDuzinaM.Value).Distinct().ToArray();
            return c;
        }

        // Putevi voza: najbolji lanac trasa i, kad se razlikuje, najkraća ruta (za slučaj da je na prvom voz pretežak). Prazno = nema puta.
        internal List<PutVoza> Voz(int od, int doS, KlasaVoza kl, decimal? brutoT, decimal? duzinaM)
        {
            GrafKlase gk = Klasa(kl);
            Izbor c;
            var par = ValueTuple.Create(gk, od, doS);
            if (!izbori.TryGetValue(par, out c)) c = izbori.GetOrAdd(par, NoviIzbor(gk, od, doS));
            var kljuc = ValueTuple.Create(c, Razred(c.Mase, brutoT), Razred(c.Duzine, duzinaM));
            Lazy<List<PutVoza>> z;
            // Lanci pretrage traže iste puteve u isto vreme: računa ih jedan, a ostali čekaju.
            if (!putevi.TryGetValue(kljuc, out z)) z = putevi.GetOrAdd(kljuc, new Lazy<List<PutVoza>>(() => NoviPutevi(c, od, doS, brutoT, duzinaM)));
            return z.Value;
        }

        private List<PutVoza> NoviPutevi(Izbor c, int od, int doS, decimal? brutoT, decimal? duzinaM)
        {
            var r = new List<PutVoza>();
            List<DeonicaRute> naj = c.Najkraca;
            if (naj != null && naj.Count > 0)
            {
                var rr = new RezultatRute { Deonice = naj, Km = naj.Sum(d => d.Km) };
                rr.Mesta.Add(od);
                rr.Mesta.AddRange(naj.Select(d => d.DoID));
                List<KombinacijaTrasa> komb = KombinacijeTrasa.Izracunaj(new[] { rr }, c.Trase, brutoT, duzinaM, 5, c.Graf, c.Mreza, d =>
                {
                    var x = new RezultatRute { Deonice = d, Km = d.Sum(q => q.Km) };
                    x.Mesta.Add(od);
                    x.Mesta.AddRange(d.Select(q => q.DoID));
                    return x;
                });
                KombinacijaTrasa izbor = komb.OrderBy(q => q.Ruta.Km + q.KmBezTrase * KaznaBezTrase).ThenBy(q => q.BrojTrasa).FirstOrDefault();
                if (izbor != null) r.Add(IzDeonica(izbor.Ruta.Deonice, IzKombinacije(izbor), false));
                if (izbor == null || !izbor.Ruta.Deonice.Select(d => d.VezaID).SequenceEqual(naj.Select(d => d.VezaID))) r.Add(IzDeonica(naj, Delovi(naj, brutoT, duzinaM), false));
            }
            return r;
        }

        // Reži vožnja najkraćim putem; null = puta nema.
        internal PutVoza Rezi(int od, int doS, KlasaVoza kl)
        {
            var kljuc = ValueTuple.Create(Klasa(kl), od, doS, kl.Brzina);
            PutVoza p;
            if (rezi.TryGetValue(kljuc, out p)) return p;
            List<DeonicaRute> d = od == doS ? null : GrafZa(kl).Najkraca(od, doS);
            p = d == null || d.Count == 0 ? null : IzDeonica(d, Delovi(d, null, null), true, kl.Vmax);
            rezi[kljuc] = p;
            return p;
        }

        // Deo puta od mesta i do mesta j (redni broj mesta), kao poseban put.
        internal PutVoza Isecak(PutVoza p, int i, int j, decimal? brutoT, decimal? duzinaM)
        {
            PutVoza r;
            var kljuc = ValueTuple.Create(p.Deonice, i, j, Razred(granicaMase, brutoT), Razred(granicaDuzine, duzinaM));
            if (isecci.TryGetValue(kljuc, out r)) return r;
            List<DeonicaRute> d = p.Deonice.Skip(i).Take(j - i).ToList();
            return isecci[kljuc] = IzDeonica(d, Delovi(d, brutoT, duzinaM), false);
        }

        private readonly ConcurrentDictionary<ValueTuple<List<DeonicaRute>, int, int, int, int>, PutVoza> isecci = new ConcurrentDictionary<ValueTuple<List<DeonicaRute>, int, int, int, int>, PutVoza>();

        // Deonice puta na kojima uopšte postoji telegram o zatvoru za taj smer, sa delom puta (0–1) na kom počinju i završavaju.
        private sealed class DeonicaZatvora
        {
            internal int VezaID;
            internal double Od, Do;
            internal TmpZatvori.NaVezi Telegrami;
        }

        private readonly ConcurrentDictionary<List<DeonicaRute>, List<DeonicaZatvora>> naPutu = new ConcurrentDictionary<List<DeonicaRute>, List<DeonicaZatvora>>();

        private List<DeonicaZatvora> NaPutu(List<DeonicaRute> deonice)
        {
            List<DeonicaZatvora> r;
            if (naPutu.TryGetValue(deonice, out r)) return r;
            r = new List<DeonicaZatvora>();
            decimal km = 0, ukupno = deonice.Sum(d => d.Km);
            foreach (DeonicaRute d in deonice)
            {
                decimal pre = km;
                km += d.Km;
                TmpZatvori.NaVezi l = Zatvori.Za(d);
                if (ukupno > 0 && l != null) r.Add(new DeonicaZatvora { VezaID = d.VezaID, Od = (double)(pre / ukupno), Do = (double)(km / ukupno), Telegrami = l });
            }
            return naPutu[deonice] = r;
        }

        internal bool BezZatvora(List<DeonicaRute> deonice) { return NaPutu(deonice).Count == 0; }

        private static readonly HashSet<int> Prazno = new HashSet<int>();

        // Zatvorene veze u vreme prolaska i telegrami koji samo produžavaju vožnju.
        private HashSet<int> Zatvorene(List<DeonicaZatvora> l, DateTime polazak, double min, List<TelegramOP> dodaje, List<TelegramOP> zatvara)
        {
            HashSet<int> z = Prazno;
            foreach (DeonicaZatvora d in l)
            {
                DateTime a = polazak.AddMinutes(d.Od * min), b = polazak.AddMinutes(d.Do * min);
                foreach (TelegramOP t in d.Telegrami.Zatvara)
                    if (Zatvori.Aktivan(t, a, b))
                    {
                        if (z.Count == 0) z = new HashSet<int>();
                        z.Add(d.VezaID);
                        if (zatvara != null && !zatvara.Contains(t)) zatvara.Add(t);
                        break;
                    }
                if (dodaje != null) foreach (TelegramOP t in d.Telegrami.Dodaje) if (!dodaje.Contains(t) && Zatvori.Aktivan(t, a, b)) dodaje.Add(t);
            }
            return z;
        }

        // Prolazi li vožnja sa osnovnim trajanjem „min“ i dodatkom od 15 min po zatvoru suprotnog koloseka; dodatak pomera prolaske, pa se ponavlja dok se ne ustali.
        private HashSet<int> Prolazak(List<DeonicaRute> deonice, DateTime polazak, int min, List<TelegramOP> dodaje, List<TelegramOP> zatvara)
        {
            List<DeonicaZatvora> l = NaPutu(deonice);
            if (l.Count == 0) return Prazno;
            for (int pre = -1; ;)
            {
                pre = dodaje.Count;
                HashSet<int> z = Zatvorene(l, polazak, min + pre * zatvorKolosekaMin, dodaje, zatvara);
                if (z.Count > 0 || dodaje.Count == pre) return z;
            }
        }

        // Voz ulazi u zatvor, ili nailazi na zatvor suprotnog koloseka za koji dodatak nije uračunat.
        private bool Smeta(List<DeonicaRute> deonice, DateTime polazak, int ukupno, HashSet<int> uracunati)
        {
            if (NaPutu(deonice).Count == 0) return false;
            var dodaje = new List<TelegramOP>();
            return Zatvorene(NaPutu(deonice), polazak, ukupno, dodaje, null).Count > 0 || dodaje.Any(t => uracunati == null || !uracunati.Contains(t.ID));
        }

        internal string OpisZatvora(PutVoza p, DateTime polazak)
        {
            var z = new List<TelegramOP>();
            Prolazak(p.Deonice, polazak, p.Trajanje.Minuta, new List<TelegramOP>(), z);
            return z.Count == 0 ? "telegram o zatvoru" : Zatvori.Opis(z[0], polazak, polazak.AddMinutes(p.Trajanje.Minuta));
        }

        // Isto za zadatak koji se pomera: zatvor na nekoj deonici u novo vreme prolaska.
        internal bool KrozZatvor(ZadatakPlana z, TimeSpan za) { return Smeta(z.Deonice, z.Polazak + za, z.TrajanjeMin, z.ZatvorTelegrami); }
        internal bool KrozZatvor(PutVoza p, DateTime polazak) { return Smeta(p.Deonice, polazak, p.Trajanje.Minuta, p.Zatvor == null ? null : p.Zatvor.Telegrami); }

        private string OpisDodatka(TelegramOP t, DateTime a, DateTime b)
        {
            return "+" + p.ZatvorKolosekaMin + " min, " + TmpZatvori.Naziv(TmpZatvori.Kolosek(t), t.Kolosek) + " " + Zatvori.Opis(t, a, b);
        }

        // Zadatak čiji se put ne menja: dodatak i opis se računaju ponovo za njegovo vreme, a kad pada u zatvor, čeka njegov kraj (najviše 12 h).
        internal void Zatvor(ZadatakPlana z, bool smePomeranje)
        {
            string obilazak = Delovi(z.ZatvorOpis).FirstOrDefault(x => x.StartsWith(PocetakObilaska));
            int min = Math.Max(1, z.TrajanjeMin - z.ZatvorMin);
            z.ZatvorMin = 0;
            z.ZatvorTelegrami = null;
            z.ZatvorOpis = obilazak;
            z.Dolazak = z.Polazak.AddMinutes(min);
            if (!z.Voznja || NaPutu(z.Deonice).Count == 0) return;
            DateTime prvi = z.Polazak;
            var smeta = new List<TelegramOP>();
            for (int m = 0; m <= (smePomeranje ? NajviseZatvoraMin : 0); m += PomerajZatvoraMin)
            {
                var dodaje = new List<TelegramOP>();
                bool prolazi = Prolazak(z.Deonice, prvi.AddMinutes(m), min, dodaje, m == 0 ? smeta : null).Count == 0;
                if (!prolazi && smePomeranje) continue;
                z.Polazak = prvi.AddMinutes(m);
                z.Dolazak = z.Polazak.AddMinutes(min);
                Upisi(z, dodaje, m == 0 || smeta.Count == 0 ? null : OpisPomeranja(prvi, z.Polazak, smeta[0], min));
                return;
            }
        }

        // Vožnja je podeljena, a svaki deo ima prepisan zatvor cele: dodatak i opis ostaju delu na kom je zatvor, jednom po telegramu.
        internal void RazdeliZatvor(params ZadatakPlana[] delovi)
        {
            if (delovi.All(z => z.ZatvorOpis == null)) return;
            var uracunati = new HashSet<int>();
            foreach (ZadatakPlana z in delovi)
            {
                List<string> opis = Delovi(z.ZatvorOpis).Where(x => z == delovi[0] && !x.StartsWith("+")).ToList();
                z.ZatvorMin = 0;
                foreach (TelegramOP t in z.Deonice.Select(d => Zatvori.Za(d)).Where(n => n != null).SelectMany(n => n.Dodaje).Distinct().Where(t => z.ZatvorTelegrami != null && z.ZatvorTelegrami.Contains(t.ID) && uracunati.Add(t.ID)).ToList())
                {
                    z.ZatvorMin += p.ZatvorKolosekaMin;
                    opis.Add(OpisDodatka(t, z.Polazak, z.Dolazak));
                }
                z.ZatvorOpis = opis.Count == 0 ? null : string.Join("; ", opis);
            }
        }

        internal static void SpojiZatvor(ZadatakPlana a, ZadatakPlana b)
        {
            a.ZatvorMin += b.ZatvorMin;
            a.ZatvorOpis = a.ZatvorOpis == null ? b.ZatvorOpis : b.ZatvorOpis == null ? a.ZatvorOpis : a.ZatvorOpis + "; " + b.ZatvorOpis;
            if (b.ZatvorTelegrami != null) a.ZatvorTelegrami = a.ZatvorTelegrami == null ? b.ZatvorTelegrami : new HashSet<int>(a.ZatvorTelegrami.Concat(b.ZatvorTelegrami));
        }

        private void Upisi(ZadatakPlana z, List<TelegramOP> dodaje, string pomeranje)
        {
            z.ZatvorMin = dodaje.Count * p.ZatvorKolosekaMin;
            z.ZatvorTelegrami = new HashSet<int>(dodaje.Select(t => t.ID));
            z.Dolazak = z.Dolazak.AddMinutes(z.ZatvorMin);
            z.ZatvorOpis = string.Join("; ", new[] { z.ZatvorOpis, pomeranje }.Concat(dodaje.Select(t => OpisDodatka(t, z.Polazak, z.Dolazak))).Where(x => !string.IsNullOrEmpty(x)));
            if (z.ZatvorOpis.Length == 0) z.ZatvorOpis = null;
            if (z.Trajanje != null && z.ZatvorMin > 0) z.Trajanje = new TrajanjeVoznje { Minuta = z.TrajanjeMin, Nivo = z.Trajanje.Nivo, Uzoraka = z.Trajanje.Uzoraka, Izbaceno = z.Trajanje.Izbaceno, Opis = z.Trajanje.Opis, Racunato = z.Trajanje.Racunato };
        }

        internal const string PocetakObilaska = "obilazak zbog", PocetakPomeranja = "polazak pomeren sa ";
        internal static IEnumerable<string> Delovi(string opis) { return (opis ?? "").Split(new[] { "; " }, StringSplitOptions.RemoveEmptyEntries); }

        private string OpisPomeranja(DateTime sa, DateTime na, TelegramOP t, int min)
        {
            string f = sa.Date == na.Date ? "HH:mm" : "dd.MM. HH:mm";
            return PocetakPomeranja + sa.ToString(f) + " na " + na.ToString(f) + " zbog zatvora " + Zatvori.Opis(t, sa, sa.AddMinutes(min));
        }

        // Koloseci stanica i skretnice na putu, i pruga za koju nije poznato koliko ima koloseka: samo upozorenje.
        internal IEnumerable<string> UpozorenjaZatvora(ZadatakPlana z)
        {
            if (!z.Voznja) yield break;
            foreach (KeyValuePair<int, DateTime> m in z.Prolasci())
            {
                List<TelegramOP> l;
                if (!Zatvori.UStanici.TryGetValue(m.Key, out l)) continue;
                foreach (TelegramOP t in l.Where(q => Zatvori.Aktivan(q, m.Value, m.Value.AddMinutes(1)))) yield return "Telegram " + (t.Broj ?? "").Trim() + ", st. " + Naziv(m.Key) + ": " + TmpZatvori.Naziv(KolosekTelegrama.UStanici, t.Kolosek) + ", " + Zatvori.DoKada(t, m.Value, m.Value.AddMinutes(1)) + ".";
            }
            if (z.ZatvorTelegrami == null) yield break;
            foreach (DeonicaRute d in z.Deonice)
            {
                TmpZatvori.NaVezi n = Zatvori.Za(d);
                TelegramOP t = n == null ? null : n.Dodaje.FirstOrDefault(q => z.ZatvorTelegrami.Contains(q.ID));
                if (t == null || Zatvori.Dvokolosecna(veze[d.VezaID]).HasValue) continue;
                yield return "Telegram " + (t.Broj ?? "").Trim() + ": za " + Naziv(d.OdID) + " – " + Naziv(d.DoID) + " nije upisano da li je pruga dvokolosečna, pa je uzeto da voz prolazi.";
                yield break;
            }
        }

        // Deo zadatka od mesta i do mesta j sa svojim trasama.
        internal Tuple<List<DeonicaRute>, List<DeoPuta>> IsecakRute(List<DeonicaRute> deonice, int i, int j, decimal? masa, decimal? duzina)
        {
            var kljuc = ValueTuple.Create(deonice, i, j, Razred(granicaMase, masa), Razred(granicaDuzine, duzina));
            Tuple<List<DeonicaRute>, List<DeoPuta>> t;
            if (isecciRute.TryGetValue(kljuc, out t)) return t;
            List<DeonicaRute> d = deonice.Skip(i).Take(j - i).ToList();
            return isecciRute[kljuc] = Tuple.Create(d, Delovi(d, masa, duzina));
        }

        private readonly ConcurrentDictionary<ValueTuple<List<DeonicaRute>, int, int, int, int>, Tuple<List<DeonicaRute>, List<DeoPuta>>> isecciRute = new ConcurrentDictionary<ValueTuple<List<DeonicaRute>, int, int, int, int>, Tuple<List<DeonicaRute>, List<DeoPuta>>>();

        // Put koji u vreme prolaska nije zatvoren: obilazak, a kad ga nema, kasniji polazak. Null = ni do 12 h kasnije.
        internal PutVoza UzZatvore(PutVoza p, KlasaVoza kl, bool jeRezi, decimal? brutoT, decimal? duzinaM, ref DateTime polazak, Func<PutVoza, PutVoza> prihvata, object kljuc = null)
        {
            if (NaPutu(p.Deonice).Count == 0) return p;
            // Isti put (ili ista opcija voza) i isti polazak daju isti odgovor.
            var kk = ValueTuple.Create(kljuc ?? p, polazak);
            KeyValuePair<PutVoza, DateTime> r;
            if (!uzZatvore.TryGetValue(kk, out r))
            {
                PutVoza nadjen = TraziUzZatvore(p, kl, jeRezi, brutoT, duzinaM, ref polazak, prihvata);
                uzZatvore[kk] = r = new KeyValuePair<PutVoza, DateTime>(nadjen, polazak);
            }
            polazak = r.Value;
            return r.Key;
        }

        private readonly ConcurrentDictionary<ValueTuple<object, DateTime>, KeyValuePair<PutVoza, DateTime>> uzZatvore = new ConcurrentDictionary<ValueTuple<object, DateTime>, KeyValuePair<PutVoza, DateTime>>();

        private PutVoza TraziUzZatvore(PutVoza p, KlasaVoza kl, bool jeRezi, decimal? brutoT, decimal? duzinaM, ref DateTime polazak, Func<PutVoza, PutVoza> prihvata)
        {
            var prvi = new List<TelegramOP>();
            for (int m = 0; m <= NajviseZatvoraMin; m += PomerajZatvoraMin)
            {
                DateTime t = polazak.AddMinutes(m);
                var bez = new HashSet<int>();
                var smeta = new List<TelegramOP>();
                PutVoza tek = p;
                for (int i = 0; i < NajviseObilazaka && tek != null; i++)
                {
                    // Obilazak vredi samo kad ga lokomotiva sa tom masom može da vozi; trajanje je za tu masu.
                    if (tek != p && prihvata != null && (tek = prihvata(tek)) == null) break;
                    var dodaje = new List<TelegramOP>();
                    HashSet<int> z = Prolazak(tek.Deonice, t, tek.Trajanje.Minuta, dodaje, i == 0 ? smeta : null);
                    if (z.Count == 0)
                    {
                        DateTime sa = polazak;
                        polazak = t;
                        if (tek == p && m == 0 && dodaje.Count == 0) return p;
                        int min = p.Trajanje.Minuta, dodatak = dodaje.Count * zatvorKolosekaMin;
                        var opis = new List<string>();
                        if (tek != p) opis.Add(PocetakObilaska + " zatvora " + Zatvori.Opis(smeta[0], t, t.AddMinutes(min)));
                        if (m > 0) opis.Add(OpisPomeranja(sa, t, prvi[0], min));
                        opis.AddRange(dodaje.Select(q => OpisDodatka(q, t, t.AddMinutes(tek.Trajanje.Minuta + dodatak))));
                        TrajanjeVoznje s = tek.Trajanje;
                        PutVoza r = tek.SaTrajanjem(dodatak == 0 ? s : new TrajanjeVoznje { Minuta = s.Minuta + dodatak, Nivo = s.Nivo, Uzoraka = s.Uzoraka, Izbaceno = s.Izbaceno, Opis = s.Opis, Racunato = s.Racunato });
                        r.Zatvor = new UticajZatvora { DodatakMin = dodatak, Opis = string.Join("; ", opis), Telegrami = new HashSet<int>(dodaje.Select(q => q.ID)) };
                        return r;
                    }
                    if (m == 0 && i == 0) prvi = smeta;
                    bez.UnionWith(z);
                    tek = Obilazak(p, kl, jeRezi, brutoT, duzinaM, bez);
                }
            }
            return null;
        }

        private readonly ConcurrentDictionary<string, PutVoza> obilasci = new ConcurrentDictionary<string, PutVoza>();

        private PutVoza Obilazak(PutVoza p, KlasaVoza kl, bool jeRezi, decimal? brutoT, decimal? duzinaM, HashSet<int> bez)
        {
            string kljuc = p.OdID + "|" + p.DoID + "|" + Klasa(kl).Broj + "|" + (jeRezi ? kl.Vmax : -1) + "|" + (brutoT ?? 0).ToString("0") + "|" + (duzinaM ?? 0).ToString("0") + "|" + string.Join(",", bez.OrderBy(x => x));
            PutVoza r;
            if (obilasci.TryGetValue(kljuc, out r)) return r;
            List<DeonicaRute> d = GrafZa(kl).Najkraca(p.OdID, p.DoID, bez);
            return obilasci[kljuc] = d == null || d.Count == 0 ? null : IzDeonica(d, Delovi(d, brutoT, duzinaM), jeRezi, jeRezi ? kl.Vmax : 0);
        }

        internal string Naziv(int id) { return k.Naziv(id); }
    }
}
