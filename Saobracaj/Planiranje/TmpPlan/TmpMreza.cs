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
        private int broj;               // izračunat jednom: pretraga pita milionima puta
        internal int Broj { get { return broj > 0 ? broj : (broj = (int)(Osovinsko * 100) * 2 + (Elektro ? 1 : 0) + 2); } }

        internal static KlasaVoza Za(SerijaLok s)
        {
            var kl = new KlasaVoza { Elektro = s.Elektro, Osovinsko = s.MasaPoOsovini ?? 0, Vmax = s.VmaxKmh ?? 0 };
            kl.broj = kl.Broj;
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
        private readonly ConcurrentDictionary<ValueTuple<GrafKlase, int, int, decimal>, PutVoza> rezi = new ConcurrentDictionary<ValueTuple<GrafKlase, int, int, decimal>, PutVoza>();
        private readonly Dictionary<int, List<TelegramOP>> zatvori = new Dictionary<int, List<TelegramOP>>();
        private readonly decimal[] granicaMase, granicaDuzine;
        private readonly List<VezaMreze> vezeBezKiM;
        internal readonly TmpTrajanja Trajanja;
        private readonly TmpParametri p;

        internal TmpMreza(PlanKontekst kontekst, IEnumerable<TrasaZaRutu> sveTrase, IEnumerable<VremeVoznje> vremena, TmpParametri p)
        {
            k = kontekst;
            this.p = p;
            trase = sveTrase.Where(t => t.OdID.HasValue && t.DoID.HasValue && t.OdID != t.DoID).ToList();
            granicaMase = trase.Where(t => t.MaxMasaT.HasValue).Select(t => t.MaxMasaT.Value).Distinct().ToArray();
            granicaDuzine = trase.Where(t => t.MaxDuzinaM.HasValue).Select(t => t.MaxDuzinaM.Value).Distinct().ToArray();
            trasaPoId = trase.GroupBy(t => t.ID).ToDictionary(g => g.Key, g => g.First());
            veze = k.Veze.ToDictionary(v => v.ID);
            vezeBezKiM = k.Veze.Where(v => !v.KiM).ToList();
            Trajanja = new TmpTrajanja(vremena, p, Km);
            foreach (TelegramOP t in k.Telegrami.Where(Ruta.JeZatvor))
                foreach (VezaMreze v in k.Veze)
                    if (Ruta.Pokriva(k, t, new DeonicaRute { VezaID = v.ID, OdID = v.A, DoID = v.B, PrugaID = v.PrugaID }))
                    {
                        List<TelegramOP> l;
                        if (!zatvori.TryGetValue(v.ID, out l)) zatvori[v.ID] = l = new List<TelegramOP>();
                        l.Add(t);
                    }
        }

        // Dozvoljeno osovinsko opterećenje: iz registra, a bez njega po klasi pruge; null = nema podatka.
        internal static decimal? DozvoljenoOsovinsko(VezaMreze v) { return v.OsovinskoT ?? Rutiranje.OsovinskoIzKlase(v.Klasa); }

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
            if (grafovi.TryGetValue(broj, out g)) return g;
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
            var kljuc = ValueTuple.Create(Klasa(kl), od, doS, kl.Vmax);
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
            var kljuc = ValueTuple.Create(p, i, j, Razred(granicaMase, brutoT), Razred(granicaDuzine, duzinaM));
            if (isecci.TryGetValue(kljuc, out r)) return r;
            List<DeonicaRute> d = p.Deonice.Skip(i).Take(j - i).ToList();
            return isecci[kljuc] = IzDeonica(d, Delovi(d, brutoT, duzinaM), false);
        }

        private readonly ConcurrentDictionary<ValueTuple<PutVoza, int, int, int, int>, PutVoza> isecci = new ConcurrentDictionary<ValueTuple<PutVoza, int, int, int, int>, PutVoza>();

        // Deonice puta na kojima uopšte postoji telegram o zatvoru, sa delom puta (0–1) na kom počinju i završavaju.
        private sealed class DeonicaZatvora
        {
            internal int VezaID;
            internal double Od, Do;
            internal List<TelegramOP> Telegrami;
        }

        private readonly ConcurrentDictionary<PutVoza, List<DeonicaZatvora>> naPutu = new ConcurrentDictionary<PutVoza, List<DeonicaZatvora>>();

        private List<DeonicaZatvora> NaPutu(PutVoza p)
        {
            List<DeonicaZatvora> r;
            if (naPutu.TryGetValue(p, out r)) return r;
            r = new List<DeonicaZatvora>();
            decimal km = 0;
            foreach (DeonicaRute d in p.Deonice)
            {
                decimal pre = km;
                km += d.Km;
                List<TelegramOP> l;
                if (p.Km > 0 && zatvori.TryGetValue(d.VezaID, out l)) r.Add(new DeonicaZatvora { VezaID = d.VezaID, Od = (double)(pre / p.Km), Do = (double)(km / p.Km), Telegrami = l });
            }
            return naPutu[p] = r;
        }

        internal bool ImaZatvor(IEnumerable<DeonicaRute> deonice) { return deonice.Any(d => zatvori.ContainsKey(d.VezaID)); }

        private HashSet<int> Zatvorene(PutVoza p, DateTime polazak)
        {
            var z = new HashSet<int>();
            foreach (DeonicaZatvora d in NaPutu(p))
            {
                DateTime a = polazak.AddMinutes(d.Od * p.Trajanje.Minuta), b = polazak.AddMinutes(d.Do * p.Trajanje.Minuta);
                foreach (TelegramOP t in d.Telegrami) if (Zatvorena(t, a, b)) { z.Add(d.VezaID); break; }
            }
            return z;
        }

        private readonly ConcurrentDictionary<ValueTuple<int, DateTime>, List<Interval>> zatvorPoDanu = new ConcurrentDictionary<ValueTuple<int, DateTime>, List<Interval>>();

        // Isto što i Ruta.JeAktivan, ali se trajanje zatvora računa jednom po danu (na minut): pretraga pita stotine hiljada puta.
        private bool Zatvorena(TelegramOP t, DateTime a, DateTime b)
        {
            for (DateTime dan = a.Date; dan <= b; dan = dan.AddDays(1))
            {
                List<Interval> l;
                var kljuc = ValueTuple.Create(t.ID, dan);
                if (!zatvorPoDanu.TryGetValue(kljuc, out l))
                {
                    l = new List<Interval>();
                    for (int m = 0; m < 24 * 60; m++)
                    {
                        DateTime od = dan.AddMinutes(m), doV = od.AddMinutes(1);
                        if (!Ruta.JeAktivan(t, od.AddSeconds(1), od.AddSeconds(59))) continue;
                        if (l.Count > 0 && l[l.Count - 1].Do == od) l[l.Count - 1].Do = doV; else l.Add(new Interval { Od = od, Do = doV });
                    }
                    zatvorPoDanu[kljuc] = l;
                }
                foreach (Interval x in l) if (x.Od < b && x.Do > a) return true;
            }
            return false;
        }

        internal string OpisZatvora(PutVoza p, DateTime polazak)
        {
            HashSet<int> z = Zatvorene(p, polazak);
            DeonicaRute d = p.Deonice.FirstOrDefault(x => z.Contains(x.VezaID));
            return d == null ? "telegram o zatvoru" : Naziv(d.OdID) + " – " + Naziv(d.DoID);
        }

        // Isto za zadatak koji se pomera: zatvor na nekoj deonici u novo vreme prolaska.
        internal bool KrozZatvor(ZadatakPlana z, TimeSpan za)
        {
            if (!ImaZatvor(z.Deonice)) return false;
            List<KeyValuePair<int, DateTime>> pr = z.Prolasci();
            for (int i = 0; i < z.Deonice.Count; i++)
            {
                List<TelegramOP> l;
                if (zatvori.TryGetValue(z.Deonice[i].VezaID, out l) && l.Any(t => Zatvorena(t, pr[i].Value + za, pr[i + 1].Value + za))) return true;
            }
            return false;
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

        internal bool KrozZatvor(PutVoza p, DateTime polazak) { return Zatvorene(p, polazak).Count > 0; }

        // Put koji u vreme prolaska nije zatvoren: obilazak, a kad ga nema, kasniji polazak. Null = ni do 12 h kasnije.
        internal PutVoza UzZatvore(PutVoza p, KlasaVoza kl, bool jeRezi, decimal? brutoT, decimal? duzinaM, ref DateTime polazak, Func<PutVoza, PutVoza> prihvata, object kljuc = null)
        {
            if (NaPutu(p).Count == 0) return p;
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
            for (int m = 0; m <= NajviseZatvoraMin; m += PomerajZatvoraMin)
            {
                DateTime t = polazak.AddMinutes(m);
                var bez = new HashSet<int>();
                PutVoza tek = p;
                for (int i = 0; i < NajviseObilazaka && tek != null; i++)
                {
                    // Obilazak vredi samo kad ga lokomotiva sa tom masom može da vozi; trajanje je za tu masu.
                    if (tek != p && prihvata != null && (tek = prihvata(tek)) == null) break;
                    HashSet<int> z = Zatvorene(tek, t);
                    if (z.Count == 0)
                    {
                        polazak = t;
                        return tek;
                    }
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
