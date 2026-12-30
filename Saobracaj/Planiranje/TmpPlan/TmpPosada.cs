using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.TmpPlan
{
    internal sealed class Covek
    {
        internal int I;
        internal OsobaPlan Osoba;
        internal List<RadnikTmp> Smene;
        internal int Sifra { get { return Osoba.DeSifra; } }
    }

    // Dokle je čovek stigao sa radom. Ne menja se: svaki novi zadatak daje novo stanje, pa pretraga može da se vrati.
    internal sealed class Smena
    {
        internal RadnikTmp R;
        internal DateTime Pocetak, Kraj;        // prvi zadatak; kraj radnog vremena bez produženja
        internal DateTime Radio, Slobodan;      // kraj poslednje vožnje; kraj pauze lokomotive uz koju ostaje
        internal int Mesto, Lok;
        internal int[] Ostavljene = Prazno;     // lokomotive na koje se u ovoj smeni ne vraća
        private static readonly int[] Prazno = new int[0];
        internal bool NeZna;                    // sišao je jer ne zna dalje prugu (tada redovni sme da pređe na drugu lokomotivu)
        internal Smena Kopija() { return (Smena)MemberwiseClone(); }
        internal Smena Ostavio(int lok, bool neZna = false)
        {
            Smena s = Kopija();
            s.NeZna = neZna;
            if (Ostavljene.Contains(lok)) return s;
             s.Ostavljene = Ostavljene.Concat(new[] { lok }).ToArray();
            return s;
        }
    }

    internal sealed class ZabranaVoznje
    {
        internal int DeSifra, LokomotivaID;
        internal bool SveOsim;    // sve lokomotive osim LokomotivaID: redovni ostaje na svojoj
        internal bool Ostalima;   // ovu lokomotivu tada ne preuzima niko osim njega: ista posada vozi do krajnje stanice
        internal DateTime Od, Do;
        // Sve zabrane koje bi mu skratile poslednju smenu: od svakog njegovog zadatka do kraja, od prvog ka poslednjem.
        internal static IEnumerable<ZabranaVoznje> Skrati(IEnumerable<ZadatakPlana> zadaci, int sifra)
        {
            List<ZadatakPlana> l = zadaci.Where(z => z.Voznja && z.Lokomotive.Any(q => q.Vozac == sifra)).OrderBy(z => z.Polazak).ToList();
            int prvi = l.Count - 1;
            while (prvi > 0 && (l[prvi].Polazak - l[prvi - 1].Dolazak).TotalHours < TmpPrevozPlana.NovaSmenaH) prvi--;
            for (int i = Math.Max(prvi, 0); i < l.Count; i++)
                yield return new ZabranaVoznje { DeSifra = sifra, LokomotivaID = l[i].Lokomotive.First(q => q.Vozac == sifra).LokomotivaID, Od = l[i].Polazak.AddMinutes(i == prvi ? -180 : -1), Do = l[l.Count - 1].Dolazak.AddHours(3) };
        }

        internal bool Vazi(int sifra, int lok, DateTime t) { return Ostalima ? DeSifra != sifra && LokomotivaID == lok && t >= Od && t <= Do : DeSifra == sifra && (LokomotivaID == lok) != SveOsim && t >= Od && t <= Do; }
    }

    // Ljudi, njihove smene i znanje; zajedničko za sve lance pretrage.
    internal sealed class TmpLjudi
    {
        private readonly UlazPlana u;
        private readonly OsobljeUlaz o;
        private readonly TmpMreza mreza;
        internal TmpMreza Mreza { get { return mreza; } }
        private readonly TmpBrziParametri p;
        private readonly Dictionary<int, int> lokSerije = new Dictionary<int, int>();
        private readonly ConcurrentDictionary<ValueTuple<int, int>, bool> znaSeriju = new ConcurrentDictionary<ValueTuple<int, int>, bool>();
        private readonly Dictionary<ValueTuple<int, int>, int> mestoDeonice = new Dictionary<ValueTuple<int, int>, int>();
        private readonly sbyte[][] znaDeonicu;      // 0 = još nije provereno
        // Plan-Operatika: mašinovođa na lokomotivi oko vremena u kom bi po proveri prekršio pravilo; važi samo dok se plan iz teksta ponavlja.
        internal readonly List<ZabranaVoznje> Zabrane = new List<ZabranaVoznje>();
        internal bool Zabranjen(int sifra, int lok, DateTime t) { return Zabrane.Count > 0 && Zabrane.Exists(q => q.Vazi(sifra, lok, t)); }
        internal readonly List<Covek> Svi = new List<Covek>();
        internal readonly Dictionary<int, Covek> PoSifri = new Dictionary<int, Covek>();
        internal readonly List<DateTime> Pocetci;
        internal readonly List<RadnikTmp> Radnici = new List<RadnikTmp>();  // svi, sa dežurstvima podeljenim po danima

        internal TmpLjudi(UlazPlana ulaz, TmpMreza m)
        {
            u = ulaz;
            o = ulaz.Osoblje;
            p = new TmpBrziParametri(ulaz.Parametri);
            mreza = m;
            foreach (LokomotivaPlana l in ulaz.Lokomotive.Where(x => x.Serija != null)) if (!lokSerije.ContainsKey(l.Serija.ID)) lokSerije[l.Serija.ID] = l.ID;
            foreach (VezaMreze v in ulaz.Kontekst.Veze) { mestoDeonice[ValueTuple.Create(v.ID, v.A)] = mestoDeonice.Count; mestoDeonice[ValueTuple.Create(v.ID, v.B)] = mestoDeonice.Count; }
            if (o != null) Radnici.AddRange(Prozori(o.Radnici));
            if (o != null)
                foreach (var g in Radnici.Where(r => r.Osoba.Masinovodja && r.OJ.HasValue).GroupBy(r => r.Osoba.DeSifra).OrderBy(g => g.Key))
                {
                    var c = new Covek { I = Svi.Count, Osoba = g.First().Osoba, Smene = g.OrderBy(r => r.Od).ThenBy(r => r.Redovni ? 0 : 1).ToList() };
                    Svi.Add(c);
                    PoSifri[c.Sifra] = c;
                }
            znaDeonicu = Svi.Select(c => new sbyte[mestoDeonice.Count]).ToArray();
            Pocetci = Svi.SelectMany(c => c.Smene).Select(r => r.Od).Where(t => t > ulaz.Sada && t < ulaz.Kraj).Distinct().OrderBy(t => t).ToList();
        }

        // Dežurstvo i rad na poziv kroz više dana: svaki dan je posebna mogućnost za jedan izlazak od najviše MAX_RAD_POZIV_H.
        internal static IEnumerable<RadnikTmp> Prozori(IEnumerable<RadnikTmp> radnici)
        {
            foreach (RadnikTmp r in radnici)
            {
                if (r.Redovni || (r.Do - r.Od).TotalHours <= 36) { yield return r; continue; }
                for (DateTime od = r.Od; od < r.Do; od = od.AddDays(1))
                {
                    DateTime doV = od.AddDays(1) < r.Do ? od.AddDays(1) : r.Do;
                    yield return new RadnikTmp { Osoba = r.Osoba, OJ = r.OJ, Izvor = r.Izvor, Od = od, Do = doV, SatiU24h = r.SatiU24h, MinOdmorH = r.MinOdmorH };
                }
            }
        }

        // ---- znanje (samo ono što je upisano) -----------------------------------------------------------------------------

        private string Nezna(int sifra, int lok, TerminPosla t)
        {
            // Kontekst puni svoje indekse pri prvom pozivu, pa uporedni lanci pretrage ulaze jedan po jedan.
            lock (o.Kontekst) return PonudaOsoblja.NeznaVoz(o.Kontekst, sifra, new[] { lok }, t, u.Sada);
        }

        internal bool ZnaSeriju(Covek c, SerijaLok s)
        {
            bool r;
            if (s == null) return true;
            var kljuc = ValueTuple.Create(c.I, s.ID);
            if (!znaSeriju.TryGetValue(kljuc, out r)) znaSeriju[kljuc] = r = Nezna(c.Sifra, lokSerije[s.ID], new TerminPosla()) == null;
            return r;
        }

        internal int Mesto(DeonicaRute d) { return mestoDeonice[ValueTuple.Create(d.VezaID, d.OdID)]; }

        // Znanje pruge se čita uz seriju koju čovek zna; ko ne zna nijednu iz plana ionako nije kandidat.
        internal bool ZnaDeonicu(Covek c, DeonicaRute d, int mesto)
        {
            sbyte z = znaDeonicu[c.I][mesto];
            if (z != 0) return z > 0;
            var t = new TerminPosla();
            t.DodajDeonicu(d.PrugaID, d.OdID, d.DoID);
            SerijaLok s = u.Lokomotive.Select(l => l.Serija).FirstOrDefault(q => q != null && ZnaSeriju(c, q));
            bool r = s != null && Nezna(c.Sifra, lokSerije[s.ID], t) == null;
            znaDeonicu[c.I][mesto] = (sbyte)(r ? 1 : -1);
            return r;
        }

        // Dokle sme da vozi od mesta m (uvek do deonice koju zna) i da li je u tome spoj bez znanja: neprekidan deo do SPOJ_BEZ_ZNANJA_KM
        // između dve poznate deonice iste vožnje.
        internal int ZnaDo(Covek c, List<DeonicaRute> deonice, int[] mesta, int m, List<KeyValuePair<int, int>> spojevi)
        {
            int zna = m;
            decimal km = 0;
            for (int i = m; i < deonice.Count; i++)
            {
                if (ZnaDeonicu(c, deonice[i], mesta[i]))
                {
                    if (km > 0 && spojevi != null) spojevi.Add(new KeyValuePair<int, int>(zna, i));
                    zna = i + 1;
                    km = 0;
                    continue;
                }
                km += deonice[i].Km > 0 ? deonice[i].Km : 0.001m;
                if (zna == m || km > p.SpojBezZnanjaKm) break;
            }
            return zna;
        }

        internal int[] Mesta(List<DeonicaRute> d) { return d.Select(Mesto).ToArray(); }

        // Da li iko raspoloživ u periodu zna seriju i ceo put (za izbor lokomotive).
        internal bool Ima(SerijaLok s, List<DeonicaRute> put)
        {
            if (o == null) return true;
            int[] m = Mesta(put);
            return Svi.Any(c => Sposoban(c.Osoba, u.Sada) == null && ZnaSeriju(c, s) && c.Smene.Any(r => r.Do > u.Sada && r.Od < u.Kraj) && ZnaDo(c, put, m, 0, null) == put.Count);
        }

        // Da li je čovek u to vreme (i do dva sata pre početka, kad preuzima ranije) redovni u smeni.
        internal bool UTurnusu(Covek c, DateTime t)
        {
            foreach (RadnikTmp r in c.Smene) if (r.Redovni && r.Od.AddMinutes(-p.SmenaNajranijeMin) <= t && r.Do.AddMinutes(p.ProduzenjeSmeneMin) > t) return true;
            return false;
        }

        internal static string Sposoban(OsobaPlan x, DateTime dan)
        {
            if (!x.Aktivan) return "nije aktivan";
            if (!x.VaziLekarski(dan)) return "bez važećeg lekarskog";
            return x.PeriodicniIspit ? null : "bez periodičnog ispita";
        }

        internal bool Odsutan(int sifra, DateTime od, DateTime doV) { return o.Kontekst.Odsustva.Any(x => x.DeSifra == sifra && x.Od.Date <= doV.Date && x.Do.Date >= od.Date); }

        internal bool PraviloOdmoraVazi(RadnikTmp r, DateTime od)
        {
            return r.Redovni || r.SatiU24h <= 0 || PraviloOdmora.Proveri(r.Osoba.DeSifra, o.Prijave.Where(q => q.DeSifra == r.Osoba.DeSifra), od, r.SatiU24h, r.MinOdmorH) == null;
        }

        // Rang iz dorade v4: 0 redovni iz najbliže OJ, 1–3 redovni po krugovima, 4–6 dežurni i na poziv po krugovima; -1 = dalje od najvećeg kruga.
        // Brojevi koraka (1 najbliža OJ, 2 dežurni i na poziv, 3 redovni iz kruga) su isti kao u ranijim verzijama planova.
        internal int Rang(RadnikTmp r, decimal km, decimal? najbliza, out int korak, out int? krug)
        {
            decimal[] k = p.Krugovi;
            int n = 0;
            while (n < k.Length && km > k[n]) n++;
            if (n == k.Length) n = -1;
            krug = null;
            korak = 1;
            if (n < 0) return -1;
            if (r.Redovni && najbliza.HasValue && km <= najbliza.Value) return 0;
            krug = (int)k[n];
            korak = r.Redovni ? 3 : 2;
            return (r.Redovni ? 1 : 4) + n;
        }

        // Najbliža OJ u kojoj je redovni mašinovođa u smeni u to vreme.
        internal decimal? NajblizaOJ(int stanica, DateTime t)
        {
            decimal? naj;
            var kljuc = ValueTuple.Create(stanica, t);
            if (najblizaOJ.TryGetValue(kljuc, out naj)) return naj;
            foreach (Covek c in Svi)
                foreach (RadnikTmp r in c.Smene)
                {
                    if (!r.Redovni || r.Do <= t || r.Od > t.AddMinutes(p.SmenaCekanjeMin)) continue;
                    decimal? x = mreza.KmOsoblja(r.OJ.Value, stanica);
                    if (x.HasValue && (!naj.HasValue || x.Value < naj.Value)) naj = x;
                }
            return najblizaOJ[kljuc] = naj;
        }

        private readonly ConcurrentDictionary<ValueTuple<int, DateTime>, decimal?> najblizaOJ = new ConcurrentDictionary<ValueTuple<int, DateTime>, decimal?>();
    }

    // Jedna vožnja koju treba pokriti: može ponovo da se napravi sa kasnijim polaskom, dok se čeka mašinovođa.
    internal sealed class Noga
    {
        internal int[] Loks;
        internal DateTime Najranije;
        internal double CekaH;                                      // koliko posle najranijeg polaska sme da se čeka mašinovođa
        internal Func<DateTime, List<ZadatakPlana>> Napravi;        // null = ne može
        internal List<ZadatakPlana> Procena;
    }

    // Ko je na kojoj lokomotivi, dok se raspored pravi. Lokomotive su po rednom broju u pretrazi.
    internal sealed class StanjePosade
    {
        internal Smena[] Ljudi;
        internal int[] Vozac, Zadnji;                               // ko je sada uz lokomotivu; ko ju je poslednji vozio (-1 = niko)
        internal DateTime[] VozioDo, RedovniDo, Slobodna;
        internal DateTime[] Presao;                                 // kada je njen redovni prešao na drugu lokomotivu: od tada je slobodna i za drugog redovnog
        internal ZadatakPlana[] Poslednji;                         // njena poslednja vožnja

        internal StanjePosade(int ljudi, int loks, DateTime sada)
        {
            Ljudi = new Smena[ljudi];
            Vozac = Enumerable.Repeat(-1, loks).ToArray();
            Zadnji = Enumerable.Repeat(-1, loks).ToArray();
            VozioDo = new DateTime[loks];
            RedovniDo = new DateTime[loks];
            Presao = new DateTime[loks];
            Poslednji = new ZadatakPlana[loks];
            Slobodna = Enumerable.Repeat(sada, loks).ToArray();
        }

        internal StanjePosade Kopija()
        {
            var s = (StanjePosade)MemberwiseClone();
            s.Ljudi = (Smena[])Ljudi.Clone(); s.Vozac = (int[])Vozac.Clone(); s.Zadnji = (int[])Zadnji.Clone();
            s.VozioDo = (DateTime[])VozioDo.Clone(); s.RedovniDo = (DateTime[])RedovniDo.Clone(); s.Presao = (DateTime[])Presao.Clone(); s.Slobodna = (DateTime[])Slobodna.Clone();
            s.Poslednji = (ZadatakPlana[])Poslednji.Clone();
            return s;
        }
    }

    // Mašinovođe na lokomotivama (dorada v3). Lokomotiva ne kreće bez mašinovođe, isti ostaje do kraja smene, a smenjuje se samo u stanici.
    // Ista pravila koriste raspored lokomotiva (Pokrij), izbor smena (TmpSmene) i preračun posle ručne izmene.
    internal sealed class TmpPosada
    {
        private const double ProzorSmeneH = 2, NajmanjeRadaH = 3, NajmanjeUopsteH = 1;
        private const int NajviseIzbora = 4, NajviseCvorova = 36;

        private readonly UlazPlana u;
        private readonly TmpBrziParametri p;
        private readonly TmpMreza mreza;
        internal readonly TmpLjudi Ljudi;
        private readonly List<LokomotivaPlana> loks;
        private readonly Dictionary<int, int> indeks = new Dictionary<int, int>();
        private readonly Dictionary<List<DeonicaRute>, Put> putevi = new Dictionary<List<DeonicaRute>, Put>();

        private readonly Dictionary<int, DateTime> rezervisan = new Dictionary<int, DateTime>();
        // Ko i na kom putu nije imao prevoz (čovek, odakle, dokle): pretraga ga tu više ne šalje.
        internal readonly HashSet<ValueTuple<int, int, int>> NemaPrevoza = new HashSet<ValueTuple<int, int, int>>();
        // Sledeći zaključan ili ručni zadatak lokomotive: dok ga ima, njen redovni ne prelazi na drugu.
        internal Func<int, DateTime?> SledeciFiksni = l => null;

        // Put pripremljen za brzo računanje: mesta deonica u tabeli znanja i pređeni km.
        private sealed class Put
        {
            internal List<DeonicaRute> D;
            internal int[] Mesta;
            internal double[] Km;
            internal bool[] Smena;
            internal readonly Dictionary<int, KeyValuePair<int, bool>> Zna = new Dictionary<int, KeyValuePair<int, bool>>();
        }

        private sealed class Domet
        {
            internal double Sati;
            internal int Mesto = -1;        // mesto smene na prvom zadatku; -1 = prvi zadatak vozi ceo
            internal bool Ceo, Spoj;
        }

        private sealed class Izbor
        {
            internal int C;
            internal DateTime T;
            internal Smena S;
            internal double Rang, Red, Km;
            internal int Klasa;             // -1 već je na lokomotivi, 0 redovni koji može, 1 dežurni i na poziv, 2 redovni koji kasni ili može premalo
        }

        private sealed class Cvor
        {
            internal int K;
            internal Noga N;
            internal bool NaPocetku;
            internal List<ZadatakPlana> Red = new List<ZadatakPlana>(), Gotovi = new List<ZadatakPlana>();
            internal List<int> Ukrcani = new List<int>();
            internal StanjePosade S;
            // Stanje posade se menja samo u kopiji koja ga ima, pa sledeća noga može da deli prethodno.
            internal Cvor Dalje() { var x = (Cvor)MemberwiseClone(); x.Red = new List<ZadatakPlana>(); x.Gotovi = new List<ZadatakPlana>(Gotovi); x.Ukrcani = new List<int>(); return x; }
            internal Cvor Kopija() { var x = (Cvor)MemberwiseClone(); x.Red = new List<ZadatakPlana>(Red); x.Gotovi = new List<ZadatakPlana>(Gotovi); x.Ukrcani = new List<int>(Ukrcani); x.S = S.Kopija(); return x; }
        }

        private readonly double najdalje;

        internal TmpPosada(UlazPlana ulaz, TmpMreza m, TmpLjudi ljudi, List<LokomotivaPlana> lokomotive)
        {
            u = ulaz;
            p = new TmpBrziParametri(ulaz.Parametri);
            mreza = m;
            Ljudi = ljudi;
            loks = lokomotive;
            najdalje = (double)p.Krugovi[p.Krugovi.Length - 1];
            for (int i = 0; i < loks.Count; i++) indeks[loks[i].ID] = i;
        }

        internal int Indeks(int lok) { return indeks[lok]; }

        internal StanjePosade Pocetno() { rezervisan.Clear(); return new StanjePosade(Ljudi.Svi.Count, loks.Count, u.Sada); }

        // Čovek ručno upisan na zadatak ne dobija druge lokomotive dok taj zadatak ne prođe.
        internal void Rezervisi(int sifra, DateTime doV) { Covek c; if (Ljudi.PoSifri.TryGetValue(sifra, out c) && (!rezervisan.ContainsKey(c.I) || rezervisan[c.I] < doV)) rezervisan[c.I] = doV; }

        private Put PutZa(List<DeonicaRute> d)
        {
            Put x;
            if (putevi.TryGetValue(d, out x)) return x;
            x = new Put { D = d, Mesta = Ljudi.Mesta(d), Km = new double[d.Count + 1], Smena = new bool[d.Count + 1] };
            for (int i = 0; i < d.Count; i++) { x.Km[i + 1] = x.Km[i] + (double)d[i].Km; x.Smena[i + 1] = MestoSmene(d[i].DoID); }
            return putevi[d] = x;
        }

        private KeyValuePair<int, bool> ZnaDo(Covek c, Put x)
        {
            KeyValuePair<int, bool> r;
            if (x.Zna.TryGetValue(c.I, out r)) return r;
            var spojevi = new List<KeyValuePair<int, int>>();
            int n = Ljudi.ZnaDo(c, x.D, x.Mesta, 0, spojevi);
            return x.Zna[c.I] = new KeyValuePair<int, bool>(n, spojevi.Count > 0);
        }

        private bool MestoSmene(int stanica) { return u.MestaSmene.Count == 0 || u.MestaSmene.Contains(stanica); }

        private DateTime Stize(int od, int doS, DateTime krece)
        {
            return mreza.StizeOsoblje(od, doS, krece, true);
        }

        // Prelazak na drugu lokomotivu u istoj stanici: primopredaja (dorada v4).
        private DateTime Prelazi(int od, int doS, DateTime krece) { return od == doS && mreza.Putevi != null ? krece.AddMinutes(p.PrimopredajaMin) : Stize(od, doS, krece); }

        private static DateTime Kasnije(DateTime a, DateTime b) { return a > b ? a : b; }

        private DateTime Prolaz(ZadatakPlana z, Put x, int i) { double n = x.Km[x.D.Count]; return n <= 0 ? z.Dolazak : z.Polazak.AddMinutes((z.Dolazak - z.Polazak).TotalMinutes * x.Km[i] / n); }

        // U pauzi od NovaSmenaH čovek ide kući, pa pre sledećeg voza mora da se odmori, i kad je dežurstvo isto (dorada v6).
        private static bool DugaPauza(Smena s, DateTime t) { return (t - s.Radio).TotalHours >= TmpPrevozPlana.NovaSmenaH; }

        // Zabrane samo za ovaj lanac pretrage: proba se plan u kome drugi vozi deo sa kog mašinovođa nema povratak (dorada v7).
        internal readonly List<ZabranaVoznje> Zabrane = new List<ZabranaVoznje>();
        private bool NeSme(int sifra, int lok, DateTime t) { return Ljudi.Zabranjen(sifra, lok, t) || Zabrane.Count > 0 && Zabrane.Exists(q => q.Vazi(sifra, lok, t)); }

        // Mašinovođa koji iz te stanice nema povratak; upisuje se umesto odredišta u NemaPrevoza.
        internal const int BezPovratka = 0;

        // Dežurnom i čoveku na poziv 12 h teče od dolaska u stanicu, a pre preuzimanja je primopredaja (dorada v6).
        private DateTime KrajPoziva(RadnikTmp r, int stanica, DateTime preuzima) { return preuzima.AddMinutes(mreza.Putevi != null && r.OJ != stanica ? -p.PrimopredajaMin : 0).AddHours(p.MaxRadPozivH); }

        // ---- jedan čovek --------------------------------------------------------------------------------------------------

        // Kada čovek može da bude u stanici i u kojoj smeni; null = ne može do „najkasnije“.
        // krajPrethodne: do kada je u turnusu redovni koga na toj lokomotivi smenjuje.
        private Smena Dodji(Covek c, Smena s, int stanica, DateTime treba, DateTime najkasnije, DateTime? krajPrethodne, out DateTime stize, out string ne)
        {
            ne = "nema smenu u to vreme";
            stize = DateTime.MaxValue;
            if (s != null && treba < s.Kraj && DugaPauza(s, treba)) ne = "nema odmor";
            else if (s != null && treba < s.Kraj)
            {
                if (NemaPrevoza.Contains(ValueTuple.Create(c.Sifra, s.Mesto, stanica))) { ne = "nema prevoza"; return null; }
                DateTime t = Prelazi(s.Mesto, stanica, s.Slobodan);
                if (t < s.Kraj && t <= najkasnije && !DugaPauza(s, Kasnije(t, treba))) { stize = Kasnije(t, treba); return s; }
                ne = s.Slobodan > treba ? "zauzet na drugom zadatku" : "ne stiže sa prethodnog zadatka";
            }
            foreach (RadnikTmp r in c.Smene)
            {
                bool ranije = r.Od > treba && UlazPlana.NarednaSmena(r, krajPrethodne);
                DateTime najranije = ranije ? r.Od.AddMinutes(-p.SmenaNajranijeMin) : r.Od;
                if (najranije > najkasnije) break;
                if (r.Do <= treba || (s != null && r == s.R)) continue;
                // Ko nije imao čime da se vrati u OJ ne može iz nje da krene na novu smenu (dorada v6).
                if (s != null && s.Mesto != r.OJ.Value && NemaPrevoza.Contains(ValueTuple.Create(c.Sifra, s.Mesto, BezPovratka))) { ne = "nema prevoza"; continue; }
                if (NemaPrevoza.Contains(ValueTuple.Create(c.Sifra, r.OJ.Value, stanica))) { ne = "nema prevoza"; continue; }
                DateTime t = Stize(r.OJ.Value, stanica, u.KreceIzOJ(r, ranije));
                if (najranije > t) t = najranije;
                if (s != null) { DateTime odmoran = mreza.PosleOdmora(s.Radio, s.Mesto, r.OJ.Value, stanica, u.Osoblje.OdmorPosleSmeneH); if (odmoran > t) t = odmoran; if (t > najkasnije) { ne = "nema odmor"; continue; } }
                if (t > najkasnije) { ne = "ne stiže iz OJ"; continue; }
                t = Kasnije(t, treba);
                if (t >= r.Do) continue;
                if (!Ljudi.PraviloOdmoraVazi(r, t)) { ne = "nema odmor"; continue; }
                stize = t;
                return new Smena { R = r, Pocetak = t, Kraj = r.Redovni ? r.Do : KrajPoziva(r, stanica, t), Radio = t, Slobodan = t, Mesto = stanica, Lok = -1 };
            }
            return null;
        }

        // Koliko čovek može da vozi od početka niza zadataka jedne lokomotive.
        private Domet Dokle(Covek c, List<ZadatakPlana> niz, DateTime t, DateTime kraj, out string ne)
        {
            var d = new Domet();
            ne = null;
            DateTime slobodna = t, produzeno = kraj.AddMinutes(p.ProduzenjeSmeneMin);
            for (int k = 0; k < niz.Count; k++)
            {
                ZadatakPlana q = niz[k];
                DateTime pocetak = Kasnije(q.Polazak, slobodna);
                TimeSpan za = pocetak - q.Polazak;
                DateTime dolazak = q.Dolazak + za;
                if (pocetak >= kraj) { if (k == 0) { ne = "smena mu ističe"; return null; } return d; }
                Put x = PutZa(q.Deonice);
                int n = x.D.Count;
                KeyValuePair<int, bool> zna = ZnaDo(c, x);
                bool stigne = dolazak <= kraj || (q.Voznja && dolazak < produzeno);
                bool odsutan = Ljudi.Odsutan(c.Sifra, pocetak, dolazak);
                if (zna.Key == n && stigne && !odsutan)
                {
                    d.Sati += (dolazak - pocetak).TotalHours;
                    d.Spoj |= zna.Value;
                    slobodna = dolazak.AddMinutes(q.PauzaMin);
                    if (dolazak > kraj && k < niz.Count - 1) return d;
                    continue;
                }
                int i = -1;
                if (!odsutan)
                    for (int j = Math.Min(zna.Key, n - 1); j > 0 && i < 0; j--) if (x.Smena[j] && Prolaz(q, x, j) + za <= kraj && Ljudi.ZnaDeonicu(c, x.D[j - 1], x.Mesta[j - 1])) i = j;
                if (i > 0) d.Sati += (Prolaz(q, x, i) + za - pocetak).TotalHours;
                else if (k == 0) { ne = odsutan ? "odsutan" : zna.Key < n ? "ne zna prugu" : "smena mu ističe"; return null; }
                if (k == 0) d.Mesto = i;
                return d;
            }
            d.Ceo = true;
            return d;
        }

        private List<ZadatakPlana> Niz(Cvor x, int l)
        {
            int id = loks[l].ID;
            var niz = x.Red.Where(z => z.Lokomotive.Any(q => q.LokomotivaID == id && q.Uloga != UlogaLok.PreveziSe)).ToList();
            for (int k = x.K; k < noge.Count; k++) if (noge[k].Loks.Contains(l) && noge[k].Procena != null) niz.AddRange(noge[k].Procena.Where(z => z.Uloga(id) != null));
            return niz;
        }

        // Mašinovođa koji je uz lokomotivu, pa redovni, pa tek onda dežurni i na poziv. Redovni ima prednost kad stiže za CEKANJE_REDOVNOG_H i može
        // celu narednu vožnju (ili bar NajmanjeRadaH); unutar iste klase odlučuju rang i koliko niza pokriva. Želja iz ranijeg rasporeda ne menja klasu.
        private List<Izbor> Izbori(Cvor x, ZadatakPlana z, int l, Dictionary<int, string> odbijeni)
        {
            var r = new List<Izbor>();
            StanjePosade s = x.S;
            SerijaLok serija = loks[l].Serija;
            List<ZadatakPlana> niz = Niz(x, l);
            int uz = s.Vozac[l], st = z.OdID;
            string ne;
            DateTime treba = z.Polazak, najkasnije = treba.AddHours(x.NaPocetku ? x.N.CekaH : Math.Min(x.N.CekaH, p.SmenaCekaPosaduMin / 60));
            Smena drzi = uz < 0 ? null : s.Ljudi[uz];
            if (drzi != null && (treba >= drzi.Kraj || DugaPauza(drzi, treba))) { drzi = null; uz = -1; }
            if (drzi != null)
            {
                Domet d = Dokle(Ljudi.Svi[uz], niz, treba, drzi.Kraj, out ne);
                if (d != null && !NeSme(Ljudi.Svi[uz].Sifra, loks[l].ID, treba)) { r.Add(new Izbor { C = uz, T = treba, S = drzi, Klasa = -1 }); if (d.Ceo || grubo) return r; }
            }
            // Redovni je već raspoređen da sa ove lokomotive pređe na drugu: dotle je zauzeta, a ostatak istog voza vozi samo on ako može.
            DateTime presao = s.Presao[l];
            if (presao > DateTime.MinValue && OstatakZaIstog(s, l, z)) return r;
            decimal? najbliza = Ljudi.NajblizaOJ(st, treba);
            bool imao = s.Zadnji[l] >= 0;
            // Prethodni redovni koji ne zna dalje prugu ne može ni da vozi do kraja svoje smene.
            DateTime redovniDo = imao && s.RedovniDo[l] > DateTime.MinValue && NeZnaCeo(s.Zadnji[l], z) ? DateTime.MinValue : s.RedovniDo[l];
            double ukupno = niz.Sum(q => (q.Dolazak - q.Polazak).TotalHours);
            foreach (Covek c in Ljudi.Svi)
            {
                if (c.I == uz) { if (odbijeni != null && r.Count == 0) { Dokle(c, niz, treba, drzi.Kraj, out ne); odbijeni[c.Sifra] = ne ?? "smena mu ističe"; } continue; }
                Smena sc = s.Ljudi[c.I];
                bool uSmeni = sc != null && treba < sc.Kraj && !DugaPauza(sc, treba);
                double kmd = mreza.DaljinaOsoblja(uSmeni ? sc.Mesto : c.Smene[0].OJ.Value, st);
                if (kmd > najdalje + 0.001) continue;
                ne = NaDrugoj(x, l, c.I) ? "zauzet na drugom zadatku" : uSmeni && sc.R.Redovni && s.Vozac[indeks[sc.Lok]] == c.I && sc.Lok != loks[l].ID && Predstoji(x, indeks[sc.Lok]) ? "vezan za svoju lokomotivu" : Provera(c, sc, uSmeni, serija, l, s, treba);
                DateTime t = DateTime.MaxValue;
                Smena nova = ne != null ? null : Dodji(c, sc, st, treba, najkasnije, imao ? s.RedovniDo[l] : (DateTime?)null, out t, out ne);
                if (nova != null && imao && s.Zadnji[l] != c.I)
                {
                    // Primopredaja u stanici; van nje, i redovni posle redovnog pre kraja smene, samo posle raspreme.
                    DateTime rasprema = s.VozioDo[l].AddHours(p.RaspremaOdH), najranije = MestoSmene(st) ? s.VozioDo[l].AddMinutes(p.PrimopredajaMin) : rasprema;
                    if (nova.R.Redovni && redovniDo > najranije)
                    {
                        // Naredna smena preuzima i pre kraja prethodne; ako je redovni prešao na drugu lokomotivu, ova je slobodna od tada.
                        DateTime smena = nova.R.Do > redovniDo.AddHours(1) ? redovniDo.AddMinutes(-p.SmenaNajranijeMin) : redovniDo;
                        if (s.Presao[l] > DateTime.MinValue && s.Presao[l] < smena) smena = s.Presao[l];
                        if (rasprema < smena) smena = rasprema;
                        if (smena > najranije) najranije = smena;
                    }
                    if (presao > najranije) najranije = presao;
                    if (najranije > t) t = najranije;
                    if (t > najkasnije || t >= nova.R.Do && nova.R.Redovni) { nova = null; ne = MestoSmene(st) ? "lokomotiva već ima redovnog u toj smeni" : "smena nije moguća van stanice"; }
                }
                // Zabrana važi za stvarno preuzimanje, i kad lokomotiva čeka od ranije.
                if (nova != null && NeSme(c.Sifra, loks[l].ID, t)) { nova = null; ne = Zabranjen; }
                Domet d = null;
                if (nova != null)
                {
                    if (nova != sc) { nova.Pocetak = nova.Radio = nova.Slobodan = t; if (!nova.R.Redovni) nova.Kraj = KrajPoziva(nova.R, st, t); }
                    d = Dokle(c, niz, t, nova.Kraj, out ne);
                    if (d != null && !grubo && !d.Ceo && d.Sati < NajmanjeUopsteH && ukupno > NajmanjeUopsteH) { d = null; ne = ne ?? "ne zna prugu"; }
                    // Redovni koji je sišao jer ne zna dalje prugu prelazi samo ako na novoj ima dovoljno vožnje.
                    if (d != null && nova == sc && nova.R.Redovni && s.Vozac[indeks[sc.Lok]] != c.I && (!sc.NeZna || (!grubo && d.Sati < p.MinVoznjaPrelazH))) { d = null; ne = "vezan za svoju lokomotivu"; }
                }
                if (d == null) { if (odbijeni != null) odbijeni[c.Sifra] = ne; continue; }
                int korak;
                int? krug;
                double rang = Ljudi.Rang(nova.R, (decimal)kmd, najbliza, out korak, out krug);
                if (rang < 0) continue;
                if (nova == sc) rang += 5;
                if (d.Spoj) rang += 7;
                if (!d.Ceo) rang += d.Sati < NajmanjeRadaH ? 30 : 15;
                if ((t - treba).TotalMinutes > p.SmenaCekanjeMin) rang += 20;
                int zelja = zelje == null ? -1 : Array.IndexOf(zelje, c.Sifra);
                if (zelja >= 0) rang = -100 + zelja;
                int klasa = !nova.R.Redovni ? 1 : (t - treba).TotalHours <= p.CekanjeRedovnogH + 0.01 && (d.Mesto < 0 || d.Sati >= NajmanjeRadaH) ? 0 : 2;
                r.Add(new Izbor { C = c.I, T = t, S = nova, Klasa = klasa, Rang = rang, Red = -Math.Round(d.Sati - 0.5 * (t - treba).TotalHours, 1), Km = kmd });
                if (grubo) return r;
            }
            List<Izbor> svi = r.OrderBy(q => q.Klasa).ThenBy(q => q.Rang).ThenBy(q => q.Red).ThenBy(q => q.Km).ThenByDescending(q => q.S.Kraj).ThenBy(q => q.C).ToList();
            List<Izbor> l0 = svi.Take(NajviseIzbora).ToList();
            // Kad redovni popune izbor, a put posle njih niko ne može da nastavi, probaju se i dva najbolja na poziv.
            if (l0.All(q => q.Klasa <= 0)) l0.AddRange(svi.Skip(NajviseIzbora).Where(q => q.Klasa == 1).Take(2));
            return l0;
        }

        // Zadatak nastavlja poslednji voz ove lokomotive, a njen mašinovođa bi u krajnju stanicu stigao na vreme i zna put.
        private bool OstatakZaIstog(StanjePosade s, int l, ZadatakPlana z)
        {
            ZadatakPlana pre = s.Poslednji[l];
            return pre != null && z.Poslovi.Count > 0 && Nastavlja(pre, z) && pre.Dolazak + (z.Dolazak - z.Polazak) <= s.RedovniDo[l].AddMinutes(p.ProduzenjeSmeneMin) && !NeZnaCeo(s.Zadnji[l], z);
        }

        private static bool NaDrugoj(Cvor x, int l, int c) { foreach (int w in x.N.Loks) if (w != l && x.S.Vozac[w] == c) return true; return false; }

        // Lokomotiva ima još vožnji u ovom istom potezu.
        private bool Predstoji(Cvor x, int l) { for (int k = x.K; k < noge.Count; k++) if (Array.IndexOf(noge[k].Loks, l) >= 0) return true; return false; }

        private const string Zabranjen = "na ovoj lokomotivi bi prekršio pravilo o smeni ili ne bi imao prevoz";

        private string Provera(Covek c, Smena sc, bool uSmeni, SerijaLok serija, int l, StanjePosade s, DateTime t)
        {
            DateTime rez;
            if (rezervisan.TryGetValue(c.I, out rez) && rez > t) return "zauzet na drugom zadatku";
            if (NeSme(c.Sifra, loks[l].ID, t)) return Zabranjen;
            string ne = TmpLjudi.Sposoban(c.Osoba, t);
            if (ne != null) return ne;
            if (!Ljudi.ZnaSeriju(c, serija)) return "ne zna seriju";
            if (!uSmeni) return null;
            if (sc.Ostavljene.Contains(loks[l].ID)) return "već je sišao sa te lokomotive";
            if (sc.R.Redovni && s.Vozac[indeks[sc.Lok]] == c.I) { DateTime? f = SledeciFiksni(indeks[sc.Lok]); if (f.HasValue && f.Value < sc.Kraj) return "vezan za svoju lokomotivu"; }
            return null;
        }

        // ---- pokrivanje vožnji --------------------------------------------------------------------------------------------

        private List<Noga> noge;
        private int[] zelje;
        private int budzet;

        internal sealed class Ishod
        {
            internal List<ZadatakPlana> Zadaci;
            internal StanjePosade S;
        }

        // Mašinovođe za niz vožnji koje se rade jedna za drugom, na celom putu i za svaku vučnu lokomotivu. Null = ne može.
        internal Ishod Pokrij(List<Noga> n, StanjePosade s, int[] zeljeni, int mesto = 0)
        {
            mestoIzbor = mesto;
            noge = n;
            zelje = zeljeni;
            budzet = NajviseCvorova;
            Cvor x = Dalje(new Cvor { S = s });
            return x == null ? null : new Ishod { Zadaci = x.Gotovi, S = x.S };
        }

        // Može li iko da krene prvom od ovih vožnji, bez granica najmanje vožnje: one zavise od toga šta dolazi posle.
        internal bool ImaZa(List<Noga> n, StanjePosade s)
        {
            grubo = true;
            noge = n;
            zelje = null;
            try { return Izbori(new Cvor { K = 1, N = n[0], NaPocetku = true, S = s, Red = n[0].Procena }, n[0].Procena[0], n[0].Loks[0], null).Count > 0; }
            finally { grubo = false; }
        }

        private bool grubo;

        private Cvor Dalje(Cvor x)
        {
            if (x.Red.Count == 0)
            {
                if (x.K == noge.Count) return x;
                x = x.Dalje();
                x.N = noge[x.K++];
                x.NaPocetku = true;
                List<ZadatakPlana> prvi = x.N.Napravi(x.N.Loks.Select(l => x.S.Slobodna[l]).Concat(new[] { x.N.Najranije }).Max());
                if (prvi == null) return null;
                x.Red = prvi;
            }
            if (--budzet < 0) return null;
            ZadatakPlana z = x.Red[0];
            foreach (int id in z.Vucne)
            {
                int l = indeks[id];
                if (x.Ukrcani.Contains(l)) continue;
                foreach (Izbor q in Izbori(x, z, l, null))
                {
                    Cvor y = Ukrcaj(x, l, q);
                    Cvor r = y == null ? null : Dalje(y);
                    if (r != null) return r;
                    if (budzet < 0) return null;
                }
                return null;
            }
            // Svi su na lokomotivama: dokle može onaj koji mora najranije da siđe.
            string ne;
            int n = z.Deonice.Count, mesto = n;
            var ceo = new Dictionary<int, bool>();
            foreach (int id in z.Vucne)
            {
                int l = indeks[id];
                Domet d = Dokle(Ljudi.Svi[x.S.Vozac[l]], new List<ZadatakPlana> { z }, z.Polazak, x.S.Ljudi[x.S.Vozac[l]].Kraj, out ne);
                if (d == null) return null;
                ceo[l] = d.Ceo;
                if (!d.Ceo && d.Mesto < mesto) mesto = d.Mesto;
            }
            if (mesto == n)
            {
                Cvor y = x.Kopija();
                y.Red.RemoveAt(0);
                y.NaPocetku = false;
                Upisi(y, z, null);
                return Dalje(y);
            }
            Put put = PutZa(z.Deonice);
            DateTime najdalje = Prolaz(z, put, mesto);
            var mesta = new List<KeyValuePair<double, int>>();
            for (int i = mesto; i > 0 && (najdalje - Prolaz(z, put, i)).TotalHours <= ProzorSmeneH; i--)
                if (put.Smena[i] && !ceo.Any(q => !q.Value && !Ljudi.ZnaDeonicu(Ljudi.Svi[x.S.Vozac[q.Key]], put.D[i - 1], put.Mesta[i - 1])))
                    mesta.Add(new KeyValuePair<double, int>(CenaMesta(z, put.D[i - 1].DoID, Prolaz(z, put, i), najdalje, ceo.Where(q => !q.Value).Select(q => x.S.Vozac[q.Key])), i));
            if (mreza.Putevi != null) mesta = mesta.OrderBy(q => q.Key).ThenByDescending(q => q.Value).ToList();
            // Pretraga može da traži i drugo mesto po redu.
            if (mestoIzbor > 0 && mestoIzbor < mesta.Count) { KeyValuePair<double, int> prvo = mesta[mestoIzbor]; mesta.RemoveAt(mestoIzbor); mesta.Insert(0, prvo); }
            foreach (int i in mesta.Take(3).Select(q => q.Value))
            {
                Cvor y = x.Kopija();
                ZadatakPlana[] delovi = TmpPomeranje.Podeli(mreza, z, i);
                y.Red.RemoveAt(0);
                y.NaPocetku = false;
                Upisi(y, delovi[0], ceo.Where(q => !q.Value).Select(q => q.Key), delovi[1]);
                y.Red.Insert(0, delovi[1]);
                if (!Odlozi(y, delovi[0].Dolazak.AddMinutes(p.PrimopredajaMin))) continue;
                Cvor r = Dalje(y);
                if (r != null) return r;
                if (budzet < 0) return null;
            }
            return null;
        }

        // Koliko je mesto pogodno za smenu, u minutima: put stare posade do njihove OJ, uz prednost gde automobil već stoji, i vreme izgubljeno
        // ranijom smenom. Tačan prevoz (nova posada dolazi autom kojim se stara vraća, naš voz) računa se za ceo raspored.
        private double CenaMesta(ZadatakPlana z, int stanica, DateTime kada, DateTime najdalje, IEnumerable<int> silaze)
        {
            double c = (najdalje - kada).TotalMinutes / 2;
            if (mreza.Putevi == null) return c;
            if (autoU == null) autoU = new HashSet<int>(u.Automobili.Where(a => a.UPlanu && a.StanicaID.HasValue).Select(a => a.StanicaID.Value));
            foreach (int v in silaze)
            {
                int oj = Ljudi.Svi[v].Smene[0].OJ.Value;
                double? km = mreza.Putevi.Km(stanica, oj);
                c += oj == stanica ? 0 : 30 + (km ?? 300);
            }
            return c - (autoU.Contains(stanica) ? 30 : 0);
        }

        private HashSet<int> autoU;
        private int mestoIzbor;

        private Cvor Ukrcaj(Cvor x, int l, Izbor q)
        {
            Cvor y = x.Kopija();
            StanjePosade s = y.S;
            int uz = s.Vozac[l];
            if (uz != q.C || s.Ljudi[uz] != q.S)
            {
                int id = loks[l].ID;
                if (uz >= 0 && uz != q.C) s.Ljudi[uz] = s.Ljudi[uz].Ostavio(id, NeZnaCeo(uz, y.Red[0]));
                Smena nova = q.S;
                if (nova.Lok >= 0 && nova.Lok != id)
                {
                    // Lokomotiva sa koje redovni pređe odmah je slobodna za drugog mašinovođu.
                    int stara = indeks[nova.Lok];
                    if (s.Vozac[stara] == q.C) { s.Vozac[stara] = -1; if (nova.R.Redovni) s.Presao[stara] = q.T; }
                    nova = nova.Ostavio(nova.Lok);
                }
                // Ko počinje novu smenu više nije ni na jednoj lokomotivi iz prethodne.
                for (int i = 0; i < s.Vozac.Length; i++) if (s.Vozac[i] == q.C) s.Vozac[i] = -1;
                s.Ljudi[q.C] = nova;
                s.Vozac[l] = q.C;
            }
            y.Ukrcani.Add(l);
            return q.T <= y.Red[0].Polazak || Odlozi(y, q.T) ? y : null;
        }

        // Ostatak vožnje kreće kasnije: na početku se pravi ponovo (obilazak, zatvor), a usred puta se samo pomera.
        private bool Odlozi(Cvor x, DateTime od)
        {
            if (x.NaPocetku)
            {
                List<ZadatakPlana> z = x.N.Napravi(od);
                if (z == null || (z[0].Polazak - x.N.Loks.Select(l => x.S.Slobodna[l]).Concat(new[] { x.N.Najranije }).Max()).TotalHours > x.N.CekaH + 6) return false;
                x.Red = z;
                return true;
            }
            for (int i = 0; i < x.Red.Count; i++)
            {
                TimeSpan za = od - x.Red[i].Polazak;
                if (za <= TimeSpan.Zero) break;
                if (mreza.KrozZatvor(x.Red[i], za)) return false;
                ZadatakPlana z = x.Red[i].Plitka();
                z.Polazak += za;
                z.Dolazak += za;
                if (z.KolaOd.HasValue) z.KolaOd = z.Polazak;
                x.Red[i] = z;
                od = z.Dolazak;
            }
            return true;
        }

        private void Upisi(Cvor x, ZadatakPlana z, IEnumerable<int> silaze, ZadatakPlana dalje = null)
        {
            z = z.Plitka();
            foreach (LokNaZadatku q in z.Lokomotive.Where(q => q.Uloga != UlogaLok.PreveziSe)) Upisi(x.S, z, q, x.S.Vozac[indeks[q.LokomotivaID]]);
            x.Gotovi.Add(z);
            x.Ukrcani.Clear();
            if (silaze == null) return;
            foreach (int l in silaze) { int c = x.S.Vozac[l]; x.S.Ljudi[c] = x.S.Ljudi[c].Ostavio(loks[l].ID, NeZnaCeo(c, dalje)); x.S.Vozac[l] = -1; }
        }

        private bool NeZnaCeo(int c, ZadatakPlana z) { return ZnaDo(Ljudi.Svi[c], PutZa(z.Deonice)).Key < z.Deonice.Count; }

        internal void Upisi(StanjePosade s, ZadatakPlana z, LokNaZadatku q, int c)
        {
            int l = indeks[q.LokomotivaID];
            q.Vozac = c < 0 ? (int?)null : Ljudi.Svi[c].Sifra;
            s.Slobodna[l] = z.SlobodnaOd(q.LokomotivaID);
            s.VozioDo[l] = z.Dolazak;
            s.Poslednji[l] = z;
            s.Zadnji[l] = c;
            s.Vozac[l] = c;
            s.RedovniDo[l] = DateTime.MinValue;
            s.Presao[l] = DateTime.MinValue;
            if (c < 0) return;
            Smena n = Posle(s.Ljudi[c], z, q.LokomotivaID);
            s.Ljudi[c] = n;
            if (n.R.Redovni) s.RedovniDo[l] = n.Kraj;
        }

        private static Smena Posle(Smena s, ZadatakPlana z, int lok)
        {
            Smena n = s.Kopija();
            n.Radio = z.Dolazak;
            n.Slobodan = z.Kraj <= n.Kraj ? z.Kraj : z.Dolazak;
            n.Mesto = z.DoID;
            n.Lok = lok;
            return n;
        }

        // Stanje posade na kraju gotovog rasporeda, iz samih zadataka: izbor smena menja ljude posle dekodera, pa njegovo stanje više ne važi.
        internal StanjePosade Stanje(List<ZadatakPlana> zadaci)
        {
            var s = new StanjePosade(Ljudi.Svi.Count, loks.Count, u.Sada);
            var smene = new Dictionary<int, Dictionary<ZadatakPlana, Smena>>();
            foreach (ZadatakPlana z in zadaci.Where(q => !q.Stajanje).OrderBy(q => q.Polazak).ThenBy(q => q.Dolazak))
                foreach (LokNaZadatku q in z.Lokomotive)
                {
                    int l = indeks[q.LokomotivaID], uz = s.Vozac[l];
                    if (q.Uloga == UlogaLok.PreveziSe) { s.Slobodna[l] = z.SlobodnaOd(q.LokomotivaID); continue; }
                    Covek c = null;
                    if (q.Vozac.HasValue && !Ljudi.PoSifri.TryGetValue(q.Vozac.Value, out c)) { Rucno(s, z, q, q.Vozac.Value); continue; }
                    if (uz >= 0 && (c == null || uz != c.I)) { s.Ljudi[uz] = s.Ljudi[uz].Ostavio(q.LokomotivaID, NeZnaCeo(uz, z)); s.Vozac[l] = -1; }
                    if (c == null) { Upisi(s, z, q, -1); continue; }
                    Dictionary<ZadatakPlana, Smena> njegove;
                    if (!smene.TryGetValue(c.Sifra, out njegove))
                    {
                        List<KeyValuePair<ZadatakPlana, Smena>> x = Smene(c.Sifra, zadaci);
                        smene[c.Sifra] = njegove = x == null ? null : x.ToDictionary(w => w.Key, w => w.Value);
                    }
                    if (njegove == null) { Rucno(s, z, q, c.Sifra); continue; }
                    for (int i = 0; i < s.Vozac.Length; i++)
                        if (i != l && s.Vozac[i] == c.I) { s.Vozac[i] = -1; if (njegove[z].R.Redovni) s.Presao[i] = z.Polazak; }
                    s.Ljudi[c.I] = njegove[z];
                    Upisi(s, z, q, c.I);
                }
            return s;
        }

        // Ručno upisan mašinovođa vozi bez provere; nezavisna provera prijavljuje kršenja.
        internal void Rucno(StanjePosade s, ZadatakPlana z, LokNaZadatku q, int sifra)
        {
            Covek c;
            if (!Ljudi.PoSifri.TryGetValue(sifra, out c)) { Upisi(s, z, q, -1); q.Vozac = sifra; return; }
            Smena sm = s.Ljudi[c.I];
            if (sm == null || z.Polazak >= sm.Kraj)
            {
                RadnikTmp r = c.Smene.FirstOrDefault(x => x.Od <= z.Polazak && x.Do > z.Polazak) ?? c.Smene.OrderBy(x => Math.Abs((x.Od - z.Polazak).TotalHours)).First();
                sm = new Smena { R = r, Pocetak = z.Polazak, Kraj = r.Redovni ? r.Do : KrajPoziva(r, z.OdID, z.Polazak), Radio = z.Polazak, Slobodan = z.Polazak, Mesto = z.OdID, Lok = -1 };
            }
            int l = indeks[q.LokomotivaID], uz = s.Vozac[l];
            for (int i = 0; i < s.Vozac.Length; i++) if (i != l && s.Vozac[i] == c.I) s.Vozac[i] = -1;
            if (uz >= 0 && uz != c.I) s.Ljudi[uz] = s.Ljudi[uz].Ostavio(q.LokomotivaID);
            s.Ljudi[c.I] = sm;
            Upisi(s, z, q, c.I);
        }

        // Mašinovođe za zadatak čije je vreme određeno (zaključan, ručni, manevra); kad ih nema, zadatak ostaje, a mesto je prazno.
        internal List<ZadatakPlana> PokrijFiksan(ZadatakPlana z, ref StanjePosade s, int[] zeljeni)
        {
            List<LokNaZadatku> vucne = z.Lokomotive.Where(q => q.Uloga != UlogaLok.PreveziSe).ToList(), bez = new List<LokNaZadatku>();
            foreach (LokNaZadatku q in vucne)
            {
                q.Vozac = null;
                MestoOsoblja m = z.RucnoOsoblje == null ? null : z.RucnoOsoblje.FirstOrDefault(w => w.Uloga == PonudaOsoblja.UlogaMasinovodja && w.DeSifra.HasValue && (w.LokomotivaID ?? vucne[0].LokomotivaID) == q.LokomotivaID);
                if (m == null) bez.Add(q); else Rucno(s, z, q, m.DeSifra.Value);
            }
            var ceo = new List<ZadatakPlana> { z };
            if (bez.Count == 0) return ceo;
            ZadatakPlana njihov = z;
            if (bez.Count < vucne.Count) { njihov = z.Plitka(); njihov.Lokomotive.RemoveAll(q => bez.All(w => w.LokomotivaID != q.LokomotivaID)); }
            Ishod i = Pokrij(new List<Noga> { new Noga { Loks = bez.Select(q => indeks[q.LokomotivaID]).ToArray(), Najranije = z.Polazak, Napravi = x => x > z.Polazak.AddSeconds(30) ? null : new List<ZadatakPlana> { njihov } } }, s, zeljeni);
            // Zadatak sa ručno izabranom posadom ostaje ceo.
            if (i != null && (i.Zadaci.Count == 1 || (njihov == z && (z.RucnoOsoblje == null || z.RucnoOsoblje.Count == 0))))
            {
                s = i.S;
                if (njihov == z) return i.Zadaci;
                foreach (LokNaZadatku q in bez) q.Vozac = i.Zadaci[0].Lokomotive.First(w => w.LokomotivaID == q.LokomotivaID).Vozac;
                return ceo;
            }
            foreach (LokNaZadatku q in bez) Upisi(s, z, q, -1);
            return ceo;
        }

        internal bool MozeSeriju(Covek c, int lok) { return Ljudi.ZnaSeriju(c, loks[indeks[lok]].Serija); }

        // Da li uopšte ima koga da pozove na lokomotivu u to vreme (brza provera pre probanja vozova).
        internal bool ImaKoga(StanjePosade s, int l, int stanica, DateTime t)
        {
            int uz = s.Vozac[l];
            if (uz >= 0 && s.Ljudi[uz].Kraj > t && !DugaPauza(s.Ljudi[uz], t)) return true;
            DateTime najkasnije = t.AddHours(p.MaxCekanjeH), stize;
            string ne;
            return Ljudi.Svi.Any(c => { Smena sc = s.Ljudi[c.I]; return Provera(c, sc, sc != null && t < sc.Kraj, loks[l].Serija, l, s, t) == null && Dodji(c, sc, stanica, t, najkasnije, s.Zadnji[l] >= 0 ? s.RedovniDo[l] : (DateTime?)null, out stize, out ne) != null; });
        }

        // Koliko ljudi zna seriju i put i u to vreme je u smeni ili na poziv, u krugu iz kog stiže.
        internal int MoguOkvirno(SerijaLok serija, List<DeonicaRute> deonice, DateTime od, DateTime doV)
        {
            Put x = PutZa(deonice);
            int n = 0;
            foreach (Covek c in Ljudi.Svi)
            {
                if (!Ljudi.ZnaSeriju(c, serija) || ZnaDo(c, x).Key < x.D.Count) continue;
                foreach (RadnikTmp r in c.Smene)
                    if (r.Od.AddMinutes(r.Redovni ? -p.SmenaNajranijeMin : 0) <= od && (r.Redovni ? r.Do.AddMinutes(p.ProduzenjeSmeneMin) : r.Do) > doV && mreza.DaljinaOsoblja(r.OJ.Value, x.D[0].OdID) <= najdalje) { n++; break; }
            }
            return n;
        }

        private StanjePosade moguceZa;
        private readonly Dictionary<ValueTuple<int, int, DateTime>, List<Covek>> moguci = new Dictionary<ValueTuple<int, int, DateTime>, List<Covek>>();

        // Zna li iko ko može da preuzme lokomotivu bar prvu deonicu puta.
        internal bool ImaZaPut(StanjePosade s, int l, int stanica, DateTime t, List<DeonicaRute> deonice)
        {
            if (moguceZa != s) { moguci.Clear(); moguceZa = s; }
            List<Covek> lj;
            var kljuc = ValueTuple.Create(l, stanica, t);
            if (!moguci.TryGetValue(kljuc, out lj))
            {
                lj = new List<Covek>();
                int uz = s.Vozac[l];
                DateTime najkasnije = t.AddHours(p.MaxCekanjeH), stize;
                string ne;
                foreach (Covek c in Ljudi.Svi)
                {
                    Smena sc = s.Ljudi[c.I];
                    if ((c.I == uz && sc.Kraj > t && !DugaPauza(sc, t)) || (Provera(c, sc, sc != null && t < sc.Kraj, loks[l].Serija, l, s, t) == null && Dodji(c, sc, stanica, t, najkasnije, s.Zadnji[l] >= 0 ? s.RedovniDo[l] : (DateTime?)null, out stize, out ne) != null)) lj.Add(c);
                }
                moguci[kljuc] = lj;
            }
            Put x = PutZa(deonice);
            foreach (Covek c in lj) if (ZnaDo(c, x).Key > 0) return true;
            return false;
        }

        // ---- zašto nema mašinovođe ----------------------------------------------------------------------------------------

        // Prvo mesto na kome fali mašinovođa za vožnje i zašto; najdalje dokle može onaj ko stiže.
        internal string Zasto(List<Noga> n, StanjePosade s, out int stanica, out DateTime kada)
        {
            Pokriva = false;
            stanica = 0;
            kada = DateTime.MaxValue;
            Dictionary<int, string> razlozi = null;
            noge = n;
            zelje = null;
            s = s.Kopija();
            for (int k = 0; k < n.Count; k++)
            {
                budzet = NajviseCvorova;
                List<ZadatakPlana> zs = n[k].Napravi(n[k].Loks.Select(l => s.Slobodna[l]).Concat(new[] { n[k].Najranije }).Max());
                if (zs == null) return null;
                foreach (int l in n[k].Loks)
                {
                    var x = new Cvor { K = n.Count, N = n[k], NaPocetku = true, S = s, Red = zs };
                    ZadatakPlana z = zs[0];
                    for (int smena = 0; smena < 4; smena++)
                    {
                        var ne = new Dictionary<int, string>();
                        Izbor q = Izbori(x, z, l, ne).FirstOrDefault();
                        if (q == null) { stanica = z.OdID; kada = z.Polazak; razlozi = ne; break; }
                        string r;
                        Domet d = Dokle(Ljudi.Svi[q.C], new List<ZadatakPlana> { z }, q.T, q.S.Kraj, out r);
                        if (d == null || d.Mesto <= 0) break;
                        ZadatakPlana[] delovi = TmpPomeranje.Podeli(mreza, z, d.Mesto);
                        Cvor y = Ukrcaj(x, l, q);
                        if (y == null) break;
                        y.NaPocetku = false;
                        Upisi(y, delovi[0], new[] { l }, delovi[1]);
                        y.Red = new List<ZadatakPlana> { delovi[1] };
                        x = y;
                        z = delovi[1];
                    }
                    if (razlozi != null) return Razlog(razlozi);
                }
                noge = n.GetRange(k, 1);
                Cvor posle = Dalje(new Cvor { S = s });
                noge = n;
                if (posle == null)
                {
                    stanica = zs[0].OdID;
                    kada = zs[0].Polazak;
                    return n[k].Loks.Length > 1 ? "za dve lokomotive nema dva slobodna mašinovođe" : "nema smena koje bi zajedno pokrile ceo put";
                }
                s = posle.S;
            }
            Pokriva = true;
            return null;
        }

        internal bool Pokriva { get; private set; }     // posle Zasto = null: ceo put ima mašinovođe (inače vožnja u to vreme ne može)

        // Razlog za zadatak koji ostaje u planu bez mašinovođe (zaključan, ručni).
        internal string ZastoFali(ZadatakPlana z, int lok, List<ZadatakPlana> zadaci)
        {
            var ne = new Dictionary<int, string>();
            foreach (Covek c in Ljudi.Svi)
            {
                RadnikTmp r = c.Smene.FirstOrDefault(q => q.Od <= z.Polazak && q.Do > z.Polazak);
                int oj = (r ?? c.Smene[0]).OJ.Value;
                if (!(mreza.KmOsoblja(oj, z.OdID) <= p.Krugovi.Max())) continue;
                ne[c.Sifra] = TmpLjudi.Sposoban(c.Osoba, z.Polazak) ?? (Ljudi.Odsutan(c.Sifra, z.Polazak, z.Dolazak) ? "odsutan" : r == null ? "nema smenu u to vreme" : !MozeSeriju(c, lok) ? "ne zna seriju"
                    : ZnaDo(c, PutZa(z.Deonice)).Key < z.Deonice.Count ? "ne zna prugu" : zadaci.Any(q => q != z && q.Polazak < z.Dolazak && q.Dolazak > z.Polazak && q.Lokomotive.Any(w => w.Vozac == c.Sifra)) ? "zauzet na drugom zadatku"
                    : Stize(oj, z.OdID, u.KreceIzOJ(r)) > z.Polazak ? "ne stiže iz OJ" : (r.Redovni ? r.Do : KrajPoziva(r, z.OdID, z.Polazak)) < z.Dolazak ? "smena mu ističe" : "nema odmor ili ne stiže sa drugog zadatka");
            }
            return Razlog(ne);
        }

        // Uz dežurnog ili čoveka na poziv: zašto nijedan redovni iz turnusa do 100 km nije mogao. Null u rečniku = mogao je.
        internal string ZastoPoziv(ZadatakPlana z, int lok, List<ZadatakPlana> zadaci)
        {
            var ne = RedovniZa(z, lok, zadaci);
            if (ne.Count == 0) return "Nema redovnog u turnusu do " + p.Krugovi.Max().ToString("0") + " km.";
            string broj = ne.Count == 1 ? "Jedini redovni" : "Nijedan od " + ne.Count + " redovn" + (ne.Count % 10 >= 2 && ne.Count % 10 <= 4 && ne.Count / 10 != 1 ? "a" : "ih");
            Func<string, string> rec = q => q ?? "slobodan je";
            return broj + " do " + p.Krugovi.Max().ToString("0") + " km nije mogao: "
                + string.Join(", ", ne.GroupBy(q => rec(q.Item3)).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).Select(g => g.Count() + " " + TmpOsoblje.Mnozina(g.Key, g.Count())))
                + ". Najbliži: " + string.Join("; ", ne.Take(3).Select(q => q.Item1.Osoba.Naziv + " (OJ " + mreza.Naziv(q.Item1.OJ.Value) + ", " + q.Item2.ToString("0") + " km) " + rec(q.Item3))) + ".";
        }

        // Redovni u smeni do najvećeg kruga, od najbližeg, i razlog zbog kog ne može na zadatak.
        internal List<Tuple<RadnikTmp, decimal, string>> RedovniZa(ZadatakPlana z, int lok, List<ZadatakPlana> zadaci)
        {
            var l = new List<Tuple<RadnikTmp, decimal, string>>();
            DateTime rok = z.Polazak.AddHours(p.CekanjeRedovnogH);
            foreach (Covek c in Ljudi.Svi)
            {
                RadnikTmp r = c.Smene.FirstOrDefault(q => q.Redovni && q.Od <= rok && q.Do > z.Polazak);
                decimal? d = r == null ? null : mreza.KmOsoblja(r.OJ.Value, z.OdID);
                if (!(d <= p.Krugovi.Max())) continue;
                l.Add(Tuple.Create(r, d.Value, ZastoNe(c, r, z, lok, zadaci)));
            }
            return l.OrderBy(q => q.Item2).ThenBy(q => q.Item1.Osoba.DeSifra).ToList();
        }

        // Isto pitanje bez teksta, za pretragu: postoji li redovni koji je mogao.
        internal bool MogaoRedovni(ZadatakPlana z, int lok, List<ZadatakPlana> zadaci)
        {
            DateTime rok = z.Polazak.AddHours(p.CekanjeRedovnogH);
            foreach (Covek c in Ljudi.Svi)
            {
                if (!MozeSeriju(c, lok)) continue;
                foreach (RadnikTmp r in c.Smene)
                {
                    if (!r.Redovni || r.Od > rok || r.Do <= z.Polazak) continue;
                    if (mreza.KmOsoblja(r.OJ.Value, z.OdID) <= p.Krugovi[p.Krugovi.Length - 1] && ZastoNe(c, r, z, lok, zadaci) == null) return true;
                    break;
                }
            }
            return false;
        }

        // Zadatak i njegovi nastavci na istoj lokomotivi pre kojih posada ne može da se smeni.
        private List<ZadatakPlana> DoPrimopredaje(ZadatakPlana z, int lok, List<ZadatakPlana> zadaci)
        {
            var r = new List<ZadatakPlana> { z };
            for (ZadatakPlana t = z; t != null;)
            {
                ZadatakPlana n = null;
                foreach (ZadatakPlana q in zadaci) if (q != t && !q.Stajanje && q.Polazak >= t.Dolazak && (n == null || q.Polazak < n.Polazak) && q.Vucne.Contains(lok)) n = q;
                double min = n == null ? 0 : (n.Polazak - t.Dolazak).TotalMinutes;
                t = n == null || min >= p.RaspremaOdH * 60 || (min >= p.PrimopredajaMin - 0.5 && MestoSmene(n.OdID)) || r.Contains(n) ? null : n;
                if (t != null) r.Add(t);
            }
            return r;
        }

        internal string ZastoNe(Covek c, RadnikTmp r, ZadatakPlana z, int lok, List<ZadatakPlana> zadaci)
        {
            string ne = TmpLjudi.Sposoban(c.Osoba, z.Polazak);
            if (ne != null) return ne;
            if (Ljudi.Odsutan(c.Sifra, z.Polazak, z.Dolazak)) return "odsutan";
            if (!MozeSeriju(c, lok)) return "ne zna seriju";
            if (NeZnaCeo(c.I, z)) return "ne zna prugu";
            // Ko preuzme lokomotivu vozi bar do prvog mesta gde ima vremena za primopredaju.
            List<ZadatakPlana> rad = DoPrimopredaje(z, lok, zadaci);
            if (rad.Any(q => NeZnaCeo(c.I, q))) return "ne zna prugu";
            ZadatakPlana poslednji = rad[rad.Count - 1];
            List<ZadatakPlana> njegovi = zadaci.Where(q => q != z && q.Lokomotive.Any(w => w.Vozac == c.Sifra)).ToList();
            if (njegovi.Any(q => q.Polazak < poslednji.Dolazak && q.Dolazak > z.Polazak)) return "zauzet na drugom zadatku";
            if (njegovi.Any(q => q.Polazak >= r.Od.AddMinutes(-p.SmenaNajranijeMin) && q.Polazak < r.Do)) return "vezan za svoju lokomotivu";
            double odmor = u.Osoblje.OdmorPosleSmeneH;
            if (njegovi.Any(q => (q.Dolazak <= z.Polazak && mreza.PosleOdmora(q.Dolazak, q.DoID, r.OJ.Value, z.OdID, odmor) > z.Polazak) || (q.Polazak >= poslednji.Dolazak && mreza.PosleOdmora(poslednji.Dolazak, poslednji.DoID, r.OJ.Value, q.OdID, odmor) > q.Polazak)) || !Ljudi.PraviloOdmoraVazi(r, z.Polazak)) return "nema odmor";
            DateTime stize = Stize(r.OJ.Value, z.OdID, u.KreceIzOJ(r));
            if (stize > z.Polazak.AddHours(p.CekanjeRedovnogH)) return "ne stiže za " + p.CekanjeRedovnogH.ToString("0.#") + " h";
            if (Kasnije(stize, z.Polazak) + (poslednji.Dolazak - z.Polazak) >= r.Do.AddMinutes(p.ProduzenjeSmeneMin)) return "smena mu ističe";
            if (stize > z.Polazak) return "zakasnio bi na polazak";
            // Lokomotiva u toj smeni već ima redovnog, koji se redovnim ne menja usred smene.
            ZadatakPlana pre = zadaci.Where(q => q != z && q.Dolazak <= z.Polazak && (z.Polazak - q.Dolazak).TotalHours < p.RaspremaOdH && q.Vucne.Contains(lok)).OrderByDescending(q => q.Dolazak).FirstOrDefault();
            int? vozio = pre == null ? null : pre.Lokomotive.First(q => q.LokomotivaID == lok).Vozac;
            Covek pv;
            if (vozio.HasValue && Ljudi.PoSifri.TryGetValue(vozio.Value, out pv) && pv.Smene.Any(q => q.Redovni && q.Od <= pre.Polazak && q.Do > z.Polazak) && !NeZnaCeo(pv.I, z)) return "lokomotiva već ima redovnog u toj smeni";
            return null;
        }

        internal string Razlog(Dictionary<int, string> odbijeni)
        {
            string krug = p.Krugovi.Max().ToString("0") + " km";
            return odbijeni.Count == 0 ? "nijedan mašinovođa sa turnusom u krugu od " + krug
                : odbijeni.Count + " u krugu od " + krug + ": " + string.Join(", ", odbijeni.Values.GroupBy(q => q).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).Select(g => g.Count() + " " + TmpOsoblje.Mnozina(g.Key, g.Count())));
        }

        // ---- provera gotovog rasporeda ------------------------------------------------------------------------------------

        // Zadaci jednog čoveka redom sa smenom u kojoj ih radi; null = krši pravila. Vremena se ne menjaju.
        internal List<KeyValuePair<ZadatakPlana, Smena>> Smene(int sifra, List<ZadatakPlana> zadaci)
        {
            Covek c = Ljudi.PoSifri[sifra];
            var r = new List<KeyValuePair<ZadatakPlana, Smena>>();
            Smena s = null;
            ZadatakPlana pre = null;
            List<DeonicaRute> voznja = null;
            foreach (ZadatakPlana z in zadaci.Where(q => q.Lokomotive.Any(w => w.Vozac == sifra)).OrderBy(q => q.Polazak).ThenBy(q => q.Dolazak))
            {
                int lok = z.Lokomotive.First(w => w.Vozac == sifra).LokomotivaID;
                if (TmpLjudi.Sposoban(c.Osoba, z.Polazak) != null || !Ljudi.ZnaSeriju(c, loks[indeks[lok]].Serija) || Ljudi.Odsutan(sifra, z.Polazak, z.Dolazak) || NeSme(sifra, lok, z.Polazak)) return null;
                bool ista = s != null && z.Polazak < s.Kraj && s.Lok == lok;
                if (ista)
                {
                    if (z.Polazak < s.Radio.AddSeconds(-30) || DugaPauza(s, z.Polazak) || Izmedju(zadaci, lok, s.Radio, z.Polazak, sifra)) return null;
                }
                else
                {
                    if (s != null && z.Polazak < s.Kraj)
                    {
                        if (s.Ostavljene.Contains(lok)) return null;
                        if (s.R.Redovni && !SmeDaPredje(c, s, pre, z, zadaci)) return null;
                    }
                    DateTime t;
                    string ne;
                    Smena n = Dodji(c, s, z.OdID, z.Polazak, z.Polazak.AddSeconds(30), KrajPrethodne(lok, z, zadaci), out t, out ne);
                    if (n == null) return null;
                    if (n == s) n = s.Ostavio(s.Lok);
                    s = n;
                }
                if (z.Dolazak > s.Kraj.AddSeconds(30) && !(z.Voznja && z.Dolazak < s.Kraj.AddMinutes(p.ProduzenjeSmeneMin))) return null;
                // Delovi iste vožnje se za znanje pruge gledaju zajedno: spoj sme da bude i na mestu gde je voz podeljen.
                bool nastavak = ista && pre != null && Nastavlja(pre, z);
                if (!nastavak) { if (voznja != null && !ZnaCeo(c, voznja)) return null; voznja = z.Deonice; }
                else voznja = voznja.Concat(z.Deonice).ToList();
                s = Posle(s, z, lok);
                r.Add(new KeyValuePair<ZadatakPlana, Smena>(z, s));
                pre = z;
            }
            return voznja != null && !ZnaCeo(c, voznja) ? null : r;
        }

        // Smene čoveka čiji raspored krši pravila (upisao ga je korisnik): prema turnusu ili prvom zadatku, bez provere.
        internal List<KeyValuePair<ZadatakPlana, Smena>> SmeneUzKrsenje(Covek c, List<ZadatakPlana> zadaci)
        {
            var r = new List<KeyValuePair<ZadatakPlana, Smena>>();
            var s = new StanjePosade(Ljudi.Svi.Count, loks.Count, u.Sada);
            foreach (ZadatakPlana z in zadaci.Where(q => q.Lokomotive.Any(w => w.Vozac == c.Sifra)))
            {
                Rucno(s, z, z.Lokomotive.First(w => w.Vozac == c.Sifra), c.Sifra);
                r.Add(new KeyValuePair<ZadatakPlana, Smena>(z, s.Ljudi[c.I]));
            }
            return r;
        }

        // Delovi puta koje mašinovođa vozi bez položenog znanja, između dve poznate pruge iste vožnje.
        internal List<SpojPlana> Spojevi(List<ZadatakPlana> zadaci)
        {
            var r = new List<SpojPlana>();
            foreach (int sifra in zadaci.SelectMany(z => z.Lokomotive).Where(l => l.Vozac.HasValue).Select(l => l.Vozac.Value).Distinct())
            {
                Covek c;
                if (!Ljudi.PoSifri.TryGetValue(sifra, out c)) continue;
                var d = new List<KeyValuePair<DeonicaRute, ZadatakPlana>>();
                ZadatakPlana pre = null;
                Action kraj = () =>
                {
                    List<DeonicaRute> put = d.Select(q => q.Key).ToList();
                    var spojevi = new List<KeyValuePair<int, int>>();
                    Ljudi.ZnaDo(c, put, Ljudi.Mesta(put), 0, spojevi);
                    foreach (KeyValuePair<int, int> s in spojevi)
                        for (int i = s.Key; i < s.Value; i++)
                        {
                            SpojPlana zadnji = i > s.Key ? r[r.Count - 1] : null;
                            if (zadnji != null && zadnji.PrugaID == d[i].Key.PrugaID && zadnji.ZadatakRB == d[i].Value.RB) { zadnji.DoID = d[i].Key.DoID; zadnji.Km += d[i].Key.Km; continue; }
                            r.Add(new SpojPlana { ZadatakRB = d[i].Value.RB, LokomotivaID = d[i].Value.Lokomotive.First(w => w.Vozac == sifra).LokomotivaID, DeSifra = sifra, Osoba = c.Osoba.Naziv, PrugaID = d[i].Key.PrugaID, OdID = d[i].Key.OdID, DoID = d[i].Key.DoID, Km = d[i].Key.Km });
                        }
                    d.Clear();
                };
                foreach (ZadatakPlana z in zadaci.Where(q => q.Lokomotive.Any(w => w.Vozac == sifra)).OrderBy(q => q.Polazak).ThenBy(q => q.Dolazak))
                {
                    if (pre == null || !Nastavlja(pre, z)) kraj();
                    d.AddRange(z.Deonice.Select(q => new KeyValuePair<DeonicaRute, ZadatakPlana>(q, z)));
                    pre = z;
                }
                kraj();
            }
            return r;
        }

        private static bool Nastavlja(ZadatakPlana pre, ZadatakPlana z)
        {
            return pre.Vrsta == z.Vrsta && pre.DoID == z.OdID && pre.Poslovi.Count == z.Poslovi.Count && pre.Poslovi.All(a => z.Poslovi.Any(b => a.Kljuc == b.Kljuc && a.Deo == b.Deo));
        }

        private bool ZnaCeo(Covek c, List<DeonicaRute> d) { return Ljudi.ZnaDo(c, d, Ljudi.Mesta(d), 0, null) == d.Count; }

        // Lokomotivu je u međuvremenu vozio neko drugi.
        private static bool Izmedju(List<ZadatakPlana> zadaci, int lok, DateTime od, DateTime doV, int sifra)
        {
            foreach (ZadatakPlana z in zadaci) if (z.Polazak >= od && z.Polazak < doV) foreach (LokNaZadatku q in z.Lokomotive) if (q.LokomotivaID == lok && q.Vozac.HasValue && q.Vozac != sifra) return true;
            return false;
        }

        // Kraj turnusa redovnog koji je lokomotivu vozio pre ovog zadatka.
        private DateTime? KrajPrethodne(int lok, ZadatakPlana z, List<ZadatakPlana> zadaci)
        {
            ZadatakPlana pre = null;
            foreach (ZadatakPlana q in zadaci) if (q != z && q.Dolazak <= z.Polazak && !q.Stajanje && (pre == null || q.Dolazak > pre.Dolazak) && q.Vucne.Contains(lok)) pre = q;
            int? v = pre == null ? null : pre.Lokomotive.First(q => q.LokomotivaID == lok).Vozac;
            Covek c;
            if (!v.HasValue || !Ljudi.PoSifri.TryGetValue(v.Value, out c)) return null;
            foreach (RadnikTmp r in c.Smene) if (r.Redovni && r.Od.AddMinutes(-p.SmenaNajranijeMin) <= pre.Polazak && r.Do > pre.Polazak) return r.Do;
            return null;
        }

        // Redovni prelazi kad njegova lokomotiva dotle nema posla ili kad dalje ne zna prugu.
        // Lokomotivu je pred kraj njegove smene po pravilu preuzela naredna; do kraja smene sme da odveze i neku drugu.
        private bool PredataNarednoj(ZadatakPlana n, Smena s)
        {
            int? preuzeo = n.Lokomotive.First(q => q.LokomotivaID == s.Lok).Vozac;
            Covek c;
            return s.R.Redovni && preuzeo.HasValue && n.Polazak >= s.Kraj.AddMinutes(-p.SmenaNajranijeMin) && Ljudi.PoSifri.TryGetValue(preuzeo.Value, out c) && c.Smene.Any(r => UlazPlana.NarednaSmena(r, s.Kraj) && r.Do > s.Kraj.AddHours(1));
        }

        private bool SmeDaPredje(Covek c, Smena s, ZadatakPlana pre, ZadatakPlana novi, List<ZadatakPlana> zadaci)
        {
            ZadatakPlana n = zadaci.Where(z => z != pre && z.Polazak >= pre.Dolazak && z.Polazak < novi.Polazak && z.Vucne.Contains(s.Lok)).OrderBy(z => z.Polazak).FirstOrDefault();
            if (n == null || PredataNarednoj(n, s)) return true;
            if (!NeZnaCeo(c.I, n)) return false;
            double h = zadaci.Where(z => z.Polazak >= pre.Dolazak && z.Polazak < s.Kraj && z.Lokomotive.Any(q => q.Vozac == c.Sifra && q.LokomotivaID != s.Lok)).Sum(z => (z.Dolazak - z.Polazak).TotalHours);
            return h >= p.MinVoznjaPrelazH;
        }

        // Između ova dva zadatka iste lokomotive posada sme da se smeni, ko god da su ljudi.
        internal bool SmeSmena(ZadatakPlana pre, ZadatakPlana z)
        {
            return (z.Polazak - pre.Dolazak).TotalHours >= p.RaspremaOdH || (MestoSmene(z.OdID) && (z.Polazak - pre.Dolazak).TotalMinutes >= p.PrimopredajaMin - 0.5);
        }

        // Primopredaje na jednoj lokomotivi: u stanici, uz vreme za primopredaju, redovni za redovnog najranije SMENA_NAJRANIJE_MIN pre kraja smene.
        internal bool Primopredaje(int lok, List<ZadatakPlana> zadaci, Dictionary<int, List<KeyValuePair<ZadatakPlana, Smena>>> smene)
        {
            ZadatakPlana pre = null;
            int? vozio = null;
            foreach (ZadatakPlana z in zadaci.Where(q => q.Lokomotive.Any(w => w.LokomotivaID == lok && w.Uloga != UlogaLok.PreveziSe)).OrderBy(q => q.Polazak).ThenBy(q => q.Dolazak))
            {
                int? c = z.Lokomotive.First(w => w.LokomotivaID == lok).Vozac;
                if (pre != null && vozio.HasValue && c.HasValue && vozio != c && (z.Polazak - pre.Dolazak).TotalHours < p.RaspremaOdH)
                {
                    if (!SmeSmena(pre, z)) return false;
                    Smena a = Nadji(smene, vozio.Value, pre), b = Nadji(smene, c.Value, z);
                    if (a != null && b != null && a.R.Redovni && b.R.Redovni && z.Polazak < a.Kraj && !(b.R.Do > a.Kraj.AddHours(1) && z.Polazak >= a.Kraj.AddMinutes(-p.SmenaNajranijeMin - 0.5)) && !NeZnaOstatak(Ljudi.PoSifri[vozio.Value].I, z, zadaci)
                        && !zadaci.Any(q => q.Polazak >= pre.Dolazak && q.Polazak <= z.Polazak && q.Lokomotive.Any(w => w.Vozac == vozio && w.LokomotivaID != lok))) return false;
                }
                pre = z;
                vozio = c;
            }
            return true;
        }

        // Ostatak iste vožnje, i kad je dalje podeljena za sledeću smenu.
        private bool NeZnaOstatak(int c, ZadatakPlana z, List<ZadatakPlana> zadaci)
        {
            while (z != null)
            {
                if (NeZnaCeo(c, z)) return true;
                ZadatakPlana t = z;
                z = zadaci.Where(q => q != t && q.Polazak >= t.Dolazak && Nastavlja(t, q) && q.Poslovi.Count > 0).OrderBy(q => q.Polazak).FirstOrDefault();
            }
            return false;
        }

        private static Smena Nadji(Dictionary<int, List<KeyValuePair<ZadatakPlana, Smena>>> smene, int sifra, ZadatakPlana z)
        {
            List<KeyValuePair<ZadatakPlana, Smena>> l;
            return smene.TryGetValue(sifra, out l) ? l.Where(q => q.Key == z).Select(q => q.Value).FirstOrDefault() : null;
        }

        // Nov rad lokomotive u gotovom rasporedu (manevra): isti mašinovođa pre ili posle toga, pa najbliži koji može.
        internal bool Dodaj(List<ZadatakPlana> zadaci, List<ZadatakPlana> novi, int lok)
        {
            var svi = zadaci.Concat(novi).ToList();
            var njeni = zadaci.Where(z => !z.Stajanje && z.Uloga(lok) != null && z.Uloga(lok) != UlogaLok.PreveziSe).OrderBy(z => z.Polazak).ToList();
            Func<ZadatakPlana, int?> vozi = z => z == null ? null : z.Lokomotive.First(l => l.LokomotivaID == lok).Vozac;
            var redom = new[] { vozi(njeni.LastOrDefault(z => z.Polazak <= novi[0].Polazak)), vozi(njeni.FirstOrDefault(z => z.Polazak > novi[0].Polazak)) }.Where(q => q.HasValue && Ljudi.PoSifri.ContainsKey(q.Value)).Select(q => Ljudi.PoSifri[q.Value]).ToList();
            redom.AddRange(Ljudi.Svi.Where(c => MozeSeriju(c, lok) && c.Smene.Any(r => r.Od <= novi[0].Polazak && r.Do > novi[0].Polazak)).Select(c => new { C = c, Km = mreza.KmOsoblja(c.Smene[0].OJ.Value, novi[0].OdID) ?? 9999 })
                .Where(q => q.Km <= p.Krugovi[p.Krugovi.Length - 1]).OrderBy(q => q.Km).ThenBy(q => q.C.I).Select(q => q.C));
            foreach (Covek c in redom.Distinct())
            {
                foreach (ZadatakPlana z in novi) z.Lokomotive[0].Vozac = c.Sifra;
                if (Smene(c.Sifra, svi) != null && Sve(svi) != null) return true;
            }
            return false;
        }

        // Ceo raspored po istim pravilima; null = nešto ne može. Ručno upisane ljude bira korisnik, pa se ne proveravaju.
        internal Dictionary<int, List<KeyValuePair<ZadatakPlana, Smena>>> Sve(List<ZadatakPlana> zadaci)
        {
            var r = new Dictionary<int, List<KeyValuePair<ZadatakPlana, Smena>>>();
            foreach (int sifra in zadaci.SelectMany(z => z.Lokomotive).Where(q => q.Vozac.HasValue).Select(q => q.Vozac.Value).Distinct().Where(q => Ljudi.PoSifri.ContainsKey(q) && !rezervisan.ContainsKey(Ljudi.PoSifri[q].I)))
            {
                List<KeyValuePair<ZadatakPlana, Smena>> l = Smene(sifra, zadaci);
                if (l == null) return null;
                r[sifra] = l;
            }
            return loks.All(l => Primopredaje(l.ID, zadaci, r)) ? r : null;
        }
    }
}
