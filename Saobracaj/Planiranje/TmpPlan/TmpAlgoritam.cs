using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.TmpPlan
{
    // Raspored lokomotiva sa mašinovođama. Plan pravi „dekoder“: simulacija po vremenu u kojoj lokomotiva koja se oslobodi prvo uzima
    // izvodljiv posao iz stanice u kojoj je, a tek kad ga nema ide reži do najbliže stanice sa poslom; ne kreće bez mašinovođe (TmpPosada).
    // Pretraga (TmpAlgoritam.Pretraga.cs) menja samo ulaz dekodera, pa pravilo ne može da se prekrši.
    internal sealed partial class TmpAlgoritam
    {
        private const int Slobodna = -1, Blokirana = -2;
        private const int NajviseDelova = 6, NajvisePodela = 6;
        // Posle neuspeha (mašinovođa, kraj perioda, sledeći zadatak) isti voz se za istu lokomotivu ne proba ponovo ovoliko dugo.
        private const double PonovoH = 2;
        private const int NajviseParova = 3;

        // Kola koja se voze zajedno: ceo voz ili jedan njegov deo.
        private sealed class Teret
        {
            internal PrevozPosla P;
            internal int Deo = 1, Delova = 1;
            internal decimal Bruto;
            internal decimal? Duzina;
            internal int? BrojKola;
            internal JobNaZadatku Posao;
        }

        private sealed class Opcija
        {
            internal PutVoza Put;
            internal KlasaVoza Kl;
            internal decimal? Dozvoljena;
            internal bool Moze, ImaMasinovodju;
        }

        internal sealed class Genom
        {
            internal double[] Prioritet;
            internal int[] Rezervacija;     // -1 = nema
            internal int[] Nacin;           // 1 jedna lokomotiva, 2 sme i dve, 3 i više = deljenje na delove iz Podele
            internal bool[] Predaja;        // menja se lokomotiva na kraju kontaktne mreže
            internal double[] RedLok;
            internal int[][] Vozaci;        // željeni mašinovođe voza, redom; null = bira program
            internal int[] MestoSmene;      // koje od mogućih mesta smene posade: 0 = najpogodnije po brzoj proceni
            internal bool[] Izostavljen;    // u ovom rasporedu ne može ceo do kraja; probava se ponovo kad pretraga dođe do njega

            internal Genom Kopija()
            {
                return new Genom
                {
                    Prioritet = (double[])Prioritet.Clone(), Rezervacija = (int[])Rezervacija.Clone(), Nacin = (int[])Nacin.Clone(),
                    Predaja = (bool[])Predaja.Clone(), RedLok = (double[])RedLok.Clone(), Vozaci = (int[][])Vozaci.Clone(), Izostavljen = (bool[])Izostavljen.Clone(), MestoSmene = (int[])MestoSmene.Clone()
                };
            }
        }

        internal sealed class StanjeLok
        {
            internal int I, SerijaI;
            internal KlasaVoza Kl;
            internal LokomotivaPlana L;
            internal int St;
            internal DateTime T;
            internal bool Aktivna, CekaFiksni, SamoFiksni, VanStanice;
            internal List<ZadatakPlana> Fiksni = new List<ZadatakPlana>();
            internal ZadatakPlana Sledeci { get { return Fiksni.Count > 0 ? Fiksni[0] : null; } }
        }

        private sealed class StanjeT
        {
            internal Teret T;
            internal int P;
            internal List<int> Mesta;       // stanice u kojima teret menja lokomotivu, od početne do krajnje
            internal int Seg;
            internal Opcija[] Jedna, Dve;   // opcije za jednu i za dve lokomotive, po rednom broju serije, za tekući deo puta
            internal DateTime? Spreman;
            internal bool Gotov;
            internal DateTime[] Ponovo;     // po lokomotivi: dotle nema mašinovođe
            internal int St { get { return Mesta[Seg]; } }
            internal int Cilj { get { return Mesta[Seg + 1]; } }
            internal bool Poslednji { get { return Seg == Mesta.Count - 2; } }
        }

        internal sealed class Resenje
        {
            internal Genom G;
            internal List<ZadatakPlana> Zadaci = new List<ZadatakPlana>();
            internal bool[] Isplaniran;
            internal double Ocena;
            internal decimal ReziKm, VozKm;
            internal double KasnjenjeH;
            internal List<int> Ostaju = new List<int>();
            internal int Broj, BezMasinovodje, NaPoziv, Smenjivanja, BezDolaska, BezPovratka, Automobila, SvojAuto;
            internal double AutoKm;
            internal List<ValueTuple<int, int, int>> NemaPrevoza;
            internal bool Prevezeno;        // prevoz je izračunat; pre toga mere prevoza su nula, tj. najbolje moguće
            internal StanjePosade Posada;
            internal List<StanjeLok> Loks;

            // Zadaci se posle računa dopunjavaju, a isto rešenje može da završi u više lanaca.
            internal Resenje Kopija() { var x = (Resenje)MemberwiseClone(); x.G = G.Kopija(); x.Zadaci = Zadaci.Select(z => z.Kopija()).ToList(); return x; }
        }

        private readonly UlazPlana u;
        private readonly TmpBrziParametri p;
        private readonly TmpMreza mreza;
        private readonly TmpVucnaMoc moc;
        private readonly TmpLjudi ljudi;
        private readonly TmpPosada posada;      // null kad osoblje nije učitano: tada se planiraju samo lokomotive
        private DateTime kraj;                  // kraj dela perioda koji se upravo rešava
        private readonly decimal maxRezi;
        private readonly List<PrevozPosla> prevozi;
        private readonly List<LokomotivaPlana> lokomotive;
        private readonly List<SerijaLok> serije;
        private readonly Teret[] celi;
        private readonly Dictionary<ValueTuple<int, bool>, List<List<Teret>>> podele = new Dictionary<ValueTuple<int, bool>, List<List<Teret>>>();
        private readonly Dictionary<int, List<KeyValuePair<bool, int>>> nacini = new Dictionary<int, List<KeyValuePair<bool, int>>>();
        private readonly Dictionary<ValueTuple<Teret, int, int, int, int>, Opcija> opcije = new Dictionary<ValueTuple<Teret, int, int, int, int>, Opcija>();
        private readonly Dictionary<ValueTuple<List<DeonicaRute>, int, int, decimal>, MasaNaRuti> mase = new Dictionary<ValueTuple<List<DeonicaRute>, int, int, decimal>, MasaNaRuti>();
        private readonly Dictionary<int, int?> prelomi = new Dictionary<int, int?>();
        private readonly int[] grupa1, serijaI;
        private readonly int brojSerija;
        private readonly KlasaVoza[] klase;
        private readonly List<ZadatakPlana> fiksni;
        private readonly int lanac;

        internal TmpAlgoritam(UlazPlana ulaz, TmpMreza m, TmpVucnaMoc v, TmpLjudi osobe, int lanac = 0)
        {
            this.lanac = lanac;
            u = ulaz;
            p = new TmpBrziParametri(ulaz.Parametri);
            maxRezi = p.MaxReziKm;
            mreza = m;
            moc = v;
            ljudi = ulaz.Osoblje == null ? null : osobe;
            kraj = ulaz.Kraj;
            fiksni = ulaz.Fiksni.OrderBy(z => z.Polazak).ThenBy(z => z.RB).ToList();
            var uFiksnim = new HashSet<int>(fiksni.SelectMany(z => z.Lokomotive).Select(l => l.LokomotivaID));
            lokomotive = ulaz.Lokomotive.Where(l => l.StanicaID.HasValue && l.Serija != null && (l.UPlanu || uFiksnim.Contains(l.ID))).OrderBy(l => l.Broj, StringComparer.Ordinal).ThenBy(l => l.ID).ToList();
            serije = lokomotive.Where(l => l.UPlanu).Select(l => l.Serija).GroupBy(s => s.ID).Select(g => g.First()).OrderBy(s => s.ID).ToList();
            List<int> sveSerije = lokomotive.Select(l => l.Serija.ID).Distinct().ToList();
            brojSerija = sveSerije.Count;
            serijaI = lokomotive.Select(l => sveSerije.IndexOf(l.Serija.ID)).ToArray();
            klase = lokomotive.Select(l => KlasaVoza.Za(l.Serija)).ToArray();
            if (ljudi != null) { posada = new TmpPosada(ulaz, m, ljudi, lokomotive); smene = new TmpSmene(posada, m, ulaz.Parametri); if (ulaz.Putevi != null) prevoz = new TmpPrevoz(ulaz); }
            prevozi = TmpSpisak.Poredak(ulaz.Prevozi.Where(x => x.Spreman && !ulaz.Izuzet(x)));
            celi = prevozi.Select(x => new Teret { P = x, Bruto = x.BrutoT.Value, Duzina = x.DuzinaM, BrojKola = x.BrojKola }).ToArray();
            grupa1 = prevozi.Select(x =>
            {
                if (x.Grupa != 2 || !x.CekaGrupu1) return Slobodna;
                PrevozPosla g1 = ulaz.Prevozi.FirstOrDefault(y => y.JobID == x.JobID && y.Izvor == x.Izvor && y.Grupa == 1);
                // Korisnik je izostavio samo dolazak: kola su već u stanici, pa odlazak ne čeka.
                if (g1 == null || ulaz.Izuzet(g1)) return Slobodna;
                int i = prevozi.IndexOf(g1);
                return i >= 0 ? i : Blokirana;
            }).ToArray();
        }

        // ---- izvodljivost -------------------------------------------------------------------------------------------------

        // Dozvoljena masa i brzina po deonicama za jednu ili dve lokomotive.
        private MasaNaRuti Masa(List<DeonicaRute> ruta, SerijaLok a, SerijaLok b, decimal masa)
        {
            MasaNaRuti m;
            var kljuc = ValueTuple.Create(ruta, a.ID, b == null ? 0 : b.ID, masa);
            if (!mase.TryGetValue(kljuc, out m)) mase[kljuc] = m = moc.Dozvoljena(b == null ? new[] { a } : new[] { a, b }, ruta, masa);
            return m;
        }

        private decimal? Dozvoljeno(PutVoza put, SerijaLok a, SerijaLok b, decimal masa) { return Masa(put.Deonice, a, b, masa).DozvoljenaT; }

        // Isti put sa trajanjem za tu masu i te lokomotive; null kad je voz pretežak.
        private PutVoza SaMasom(PutVoza put, SerijaLok a, SerijaLok b, decimal masa)
        {
            MasaNaRuti m = Masa(put.Deonice, a, b, masa);
            return m.Moze(masa) ? mreza.ZaMasu(put, m.Minuta) : null;
        }

        private Opcija OpcijaZa(Teret t, int od, int doS, SerijaLok a, SerijaLok b)
        {
            var kljuc = ValueTuple.Create(t, od, doS, a.ID, b == null ? 0 : b.ID);
            Opcija o;
            if (opcije.TryGetValue(kljuc, out o)) return o;
            KlasaVoza kl = b == null ? KlasaVoza.Za(a) : KlasaVoza.Za(a, b);
            decimal? duzina = t.Duzina.HasValue ? t.Duzina + (a.DuzinaM ?? 0) + (b == null ? 0 : b.DuzinaM ?? 0) : null;
            o = new Opcija { Kl = kl };
            foreach (PutVoza put in mreza.Voz(od, doS, kl, t.Bruto, duzina))
            {
                MasaNaRuti m = Masa(put.Deonice, a, b, t.Bruto);
                bool moze = m.Moze(t.Bruto);
                if (o.Put != null && !moze) continue;
                o.Put = moze ? mreza.ZaMasu(put, m.Minuta) : put;
                o.Dozvoljena = m.DozvoljenaT;
                o.Moze = moze;
                if (moze) break;
            }
            o.ImaMasinovodju = o.Put != null && (ljudi == null || (ljudi.Ima(a, o.Put.Deonice) && (b == null || ljudi.Ima(b, o.Put.Deonice))));
            opcije[kljuc] = o;
            return o;
        }

        private Opcija Sama(StanjeT t, StanjeLok l)
        {
            if (t.Jedna == null) t.Jedna = new Opcija[brojSerija];
            return t.Jedna[l.SerijaI] ?? (t.Jedna[l.SerijaI] = OpcijaZa(t.T, t.St, t.Cilj, l.L.Serija, null));
        }

        private Opcija Par(StanjeT t, StanjeLok a, StanjeLok b)
        {
            if (t.Dve == null) t.Dve = new Opcija[brojSerija * brojSerija];
            int i = a.SerijaI * brojSerija + b.SerijaI;
            return t.Dve[i] ?? (t.Dve[i] = OpcijaZa(t.T, t.St, t.Cilj, a.L.Serija, b.L.Serija));
        }

        private bool ParMoze(StanjeT t, StanjeLok a, StanjeLok b)
        {
            Opcija o = Par(t, a, b);
            return o.Put != null && o.Moze && o.Dozvoljena.HasValue;
        }

        // Deljenje voza po stvarnim kolima iz teretnice, redom u vozu; bez teretnice srazmerno broju kola. Null kad ne može.
        // Granice su najveće mase delova redom (poslednja važi i za sve sledeće), pa delovi smeju da budu različiti.
        internal static List<Tuple<int, decimal, decimal?>> Podeli(PrevozPosla x, params decimal[] granice)
        {
            var delovi = new List<Tuple<int, decimal, decimal?>>();
            if (granice.Length == 0 || granice.Any(q => q <= 0) || !x.BrutoT.HasValue) return null;
            Func<decimal> granica = () => granice[Math.Min(delovi.Count, granice.Length - 1)];
            if (x.Kola.Count > 1 && x.Kola.All(k => k.Bruto > 0))
            {
                int n = 0;
                decimal masa = 0, duzina = 0;
                bool imaDuzinu = x.Kola.All(k => k.Duzina.HasValue);
                foreach (KolaTeretnice k in x.Kola.OrderBy(q => q.RB))
                {
                    if (n > 0 && masa + k.Bruto > granica()) { delovi.Add(Tuple.Create(n, masa, imaDuzinu ? duzina : (decimal?)null)); n = 0; masa = duzina = 0; }
                    if (k.Bruto > granica()) return null;
                    n++;
                    masa += k.Bruto;
                    duzina += k.Duzina ?? 0;
                }
                delovi.Add(Tuple.Create(n, masa, imaDuzinu ? duzina : (decimal?)null));
                return delovi;
            }
            int kola = x.BrojKola ?? 0;
            if (kola < 2) return null;
            decimal poKolima = x.BrutoT.Value / kola;
            for (int ostalo = kola, n; ostalo > 0; ostalo -= n)
            {
                n = Math.Min((int)Math.Floor(granica() / poKolima), ostalo);
                if (n < 1) return null;
                delovi.Add(Tuple.Create(n, poKolima * n, x.DuzinaM.HasValue ? x.DuzinaM * n / kola : null));
            }
            return delovi;
        }

        private List<Teret> TeretiZa(int i, bool predaja, int nacin) { return nacin < 3 ? new List<Teret> { celi[i] } : Podele(i, predaja)[nacin - 3]; }

        // Deonice prevoza koje vuku različite lokomotive: ceo put, a kod predaje do mesta predaje i od njega.
        private List<KeyValuePair<int, int>> Segmenti(int i, bool predaja)
        {
            int od = prevozi[i].OdID.Value, doS = prevozi[i].DoID.Value;
            int? m = predaja ? Prelom(i) : null;
            return m.HasValue ? new List<KeyValuePair<int, int>> { new KeyValuePair<int, int>(od, m.Value), new KeyValuePair<int, int>(m.Value, doS) } : new List<KeyValuePair<int, int>> { new KeyValuePair<int, int>(od, doS) };
        }

        private IEnumerable<KeyValuePair<SerijaLok, SerijaLok>> Parovi()
        {
            foreach (SerijaLok a in serije)
                foreach (SerijaLok b in serije.Where(s => s.ID >= a.ID))
                    if (a.ID != b.ID || lokomotive.Count(l => l.UPlanu && l.Serija.ID == a.ID) > 1) yield return new KeyValuePair<SerijaLok, SerijaLok>(a, b);
        }

        private static bool Moze(Opcija o) { return o.Put != null && o.Moze; }

        private bool JednaMoze(Teret t, KeyValuePair<int, int> d) { return serije.Any(s => Moze(OpcijaZa(t, d.Key, d.Value, s, null))); }

        private bool DveMogu(Teret t, KeyValuePair<int, int> d) { return Parovi().Any(q => { Opcija o = OpcijaZa(t, d.Key, d.Value, q.Key, q.Value); return Moze(o) && o.Dozvoljena.HasValue; }); }

        // Mogući načini deljenja: delovi se mere prema lokomotivama koje su u planu (i parovima), ne samo prema najjačoj, i smeju da budu različiti.
        private List<List<Teret>> Podele(int i, bool predaja)
        {
            List<List<Teret>> r;
            var kljuc = ValueTuple.Create(i, predaja);
            if (podele.TryGetValue(kljuc, out r)) return r;
            PrevozPosla x = prevozi[i];
            Teret ceo = celi[i];
            var mase = new HashSet<decimal>();
            decimal najvise = decimal.MaxValue;     // deo mora da prođe svaku deonicu puta
            foreach (KeyValuePair<int, int> d in Segmenti(i, predaja))
            {
                decimal naj = 0;
                foreach (Opcija o in serije.Select(s => OpcijaZa(ceo, d.Key, d.Value, s, null)).Concat(Parovi().Select(q => OpcijaZa(ceo, d.Key, d.Value, q.Key, q.Value))))
                {
                    if (o.Put == null || !o.Dozvoljena.HasValue) continue;
                    if (o.Dozvoljena.Value < ceo.Bruto) mase.Add(o.Dozvoljena.Value);
                    if (o.Dozvoljena.Value > naj) naj = o.Dozvoljena.Value;
                }
                if (naj < najvise) najvise = naj;
            }
            List<decimal> m = mase.OrderByDescending(q => q).ToList();
            // Najviše deset različitih granica, ravnomerno od najjače do najslabije.
            if (m.Count > 10) m = Enumerable.Range(0, 10).Select(q => m[q * (m.Count - 1) / 9]).ToList();
            var svi = new Dictionary<string, List<Tuple<int, decimal, decimal?>>>();
            foreach (decimal a in m)
                foreach (decimal b in new[] { a }.Concat(m.Where(q => q != a)))
                {
                    List<Tuple<int, decimal, decimal?>> d = Podeli(x, a, b);
                    if (d == null || d.Count < 2 || d.Count > NajviseDelova) continue;
                    string potpis = string.Join(",", d.Select(q => q.Item1));
                    if (!svi.ContainsKey(potpis)) svi[potpis] = d;
                }
            // Manje delova pa ravnomernije: tada više lokomotiva može da uzme svaki deo.
            r = svi.OrderBy(q => q.Value.Count).ThenBy(q => q.Value.Max(w => w.Item2)).ThenBy(q => q.Key, StringComparer.Ordinal)
                .Select(q => q.Value.Select((w, n) => new Teret { P = x, Deo = n + 1, Delova = q.Value.Count, BrojKola = w.Item1, Bruto = w.Item2, Duzina = w.Item3 }).ToList())
                .Where(q => q.All(t => t.Bruto <= najvise)).Take(NajvisePodela).ToList();
            return podele[kljuc] = r;
        }

        // Svi načini na koje prevoz uopšte može: jedna lokomotiva, predaja, dve, deljenje – ovim redom. Prazno = voz je pretežak i uz deljenje.
        private List<KeyValuePair<bool, int>> Nacini(int i)
        {
            List<KeyValuePair<bool, int>> r;
            if (nacini.TryGetValue(i, out r)) return r;
            r = new List<KeyValuePair<bool, int>>();
            Teret t = celi[i];
            bool[] pr = Prelom(i).HasValue ? new[] { false, true } : new[] { false };
            foreach (bool p in pr) if (Segmenti(i, p).All(d => JednaMoze(t, d))) r.Add(new KeyValuePair<bool, int>(p, 1));
            foreach (bool p in pr) if (Segmenti(i, p).All(d => JednaMoze(t, d) || DveMogu(t, d)) && Segmenti(i, p).Any(d => DveMogu(t, d))) r.Add(new KeyValuePair<bool, int>(p, 2));
            foreach (bool p in pr) for (int k = 0; k < Podele(i, p).Count; k++) r.Add(new KeyValuePair<bool, int>(p, k + 3));
            return nacini[i] = r;
        }

        // Stanica na kojoj se menja lokomotiva: kraj najdužeg elektrificiranog dela s početka ili početak najdužeg dela do kraja puta.
        private int? Prelom(int i)
        {
            int? r;
            if (prelomi.TryGetValue(i, out r)) return r;
            PrevozPosla x = prevozi[i];
            PutVoza put = mreza.Voz(x.OdID.Value, x.DoID.Value, new KlasaVoza(), x.BrutoT, x.DuzinaM).FirstOrDefault();
            if (put != null && put.Deonice.Any(d => d.Elektrificirana != true))
            {
                decimal kmA = 0, kmB = 0;
                int? a = null, b = null;
                decimal km = 0;
                foreach (DeonicaRute d in put.Deonice)
                {
                    if (d.Elektrificirana != true) break;
                    km += d.Km;
                    if (mreza.MozeDaStane(d.DoID)) { a = d.DoID; kmA = km; }
                }
                km = 0;
                foreach (DeonicaRute d in Enumerable.Reverse(put.Deonice))
                {
                    if (d.Elektrificirana != true) break;
                    km += d.Km;
                    if (mreza.MozeDaStane(d.OdID)) { b = d.OdID; kmB = km; }
                }
                if (Math.Max(kmA, kmB) >= p.MinDeoPutaKm) r = kmA >= kmB ? a : b;
                if (r == x.OdID || r == x.DoID) r = null;
            }
            return prelomi[i] = r;
        }

        // ---- početno rešenje: lanci lokomotiva mađarskim algoritmom -------------------------------------------------------

        private Genom Pocetni()
        {
            int n = prevozi.Count;
            // Prvo se probaju laki slučajevi, da se dve lokomotive i deljenje računaju samo za teške vozove.
            KeyValuePair<bool, int>[] nacin = Enumerable.Range(0, n).Select(i => JednaMoze(celi[i], Segmenti(i, false)[0]) ? new KeyValuePair<bool, int>(false, 1) : Nacini(i).DefaultIfEmpty(new KeyValuePair<bool, int>(false, 1)).First()).ToArray();
            var g = new Genom
            {
                Prioritet = Enumerable.Range(0, n).Select(i => (double)i).ToArray(), Rezervacija = Enumerable.Repeat(-1, n).ToArray(),
                Nacin = nacin.Select(q => q.Value).ToArray(), Predaja = nacin.Select(q => q.Key).ToArray(),
                RedLok = Enumerable.Range(0, lokomotive.Count).Select(i => (double)i).ToArray(), Vozaci = new int[n][], Izostavljen = new bool[n], MestoSmene = new int[n]
            };
            for (int i = 0; i < n; i++)
            {
                PrevozPosla x = prevozi[i];
                var o = serije.Select(s => OpcijaZa(celi[i], x.OdID.Value, x.DoID.Value, s, null)).ToList();
                if (nacin[i].Value == 1 && !o.Any(q => q.Put != null) && Prelom(i).HasValue) g.Predaja[i] = true;
            }
            List<LokomotivaPlana> l = lokomotive.Where(q => q.UPlanu).ToList();
            var gde = l.Select(q => q.StanicaID.Value).ToArray();
            var ostali = Enumerable.Range(0, n).Where(i => grupa1[i] == Slobodna && (prevozi[i].RaspolozivOd ?? u.Sada) < kraj).ToList();
            for (int krug = 0; krug < 4 && ostali.Count > 0 && l.Count > 0; krug++)
            {
                int dim = Math.Max(l.Count, ostali.Count);
                var cena = new double[dim, dim];
                for (int a = 0; a < dim; a++)
                    for (int b = 0; b < dim; b++)
                    {
                        cena[a, b] = Madjarski.Nemoguce;
                        if (a >= l.Count || b >= ostali.Count) continue;
                        PrevozPosla x = prevozi[ostali[b]];
                        Opcija o = OpcijaZa(celi[ostali[b]], x.OdID.Value, x.DoID.Value, l[a].Serija, null);
                        decimal? km = mreza.Km(gde[a], x.OdID.Value, KlasaVoza.Za(l[a].Serija));
                        if (!o.Moze || !km.HasValue || km.Value > maxRezi) continue;
                        cena[a, b] = (double)km.Value + b * 0.01 + (o.ImaMasinovodju ? 0 : p.TezinaBezMasinovodje) + p.TezinaDizelPodMrezom * PodMrezom(l[a].Serija, o.Put.Deonice);
                    }
                int[] r = Madjarski.Resi(cena);
                var uzeti = new List<int>();
                for (int a = 0; a < l.Count; a++)
                {
                    if (r[a] < 0 || r[a] >= ostali.Count || cena[a, r[a]] >= Madjarski.Nemoguce) continue;
                    int i = ostali[r[a]];
                    g.Rezervacija[i] = lokomotive.IndexOf(l[a]);
                    gde[a] = prevozi[i].DoID.Value;
                    uzeti.Add(i);
                }
                if (uzeti.Count == 0) break;
                ostali.RemoveAll(uzeti.Contains);
            }
            return g;
        }

        // ---- dekoder ------------------------------------------------------------------------------------------------------

        private sealed class Potez
        {
            internal StanjeT T;
            internal List<ZadatakPlana> Zadaci;
            internal StanjePosade S;
            internal DateTime Stigla;           // kad lokomotiva stiže do kola
        }

        private bool Zauzeta(StanjeLok l, DateTime od, DateTime doV) 
        {
            foreach (Interval z in l.L.Zauzece) if (z.Od < doV && z.Do > od) return true;
            return false;
        }

        private bool StizeNaFiksni(StanjeLok l, int stanica, DateTime slobodna)
        {
            ZadatakPlana f = l.Sledeci;
            if (f == null) return true;
            KeyValuePair<PutVoza, DateTime> r = DoFiksnog(stanica, f, l.Kl);
            return (f.OdID == stanica || r.Key != null) && slobodna <= r.Value;
        }

        // Reži do zaključanog zadatka i najkasniji polazak kojim se stiže na vreme, a ne prolazi kroz zatvor pruge.
        private KeyValuePair<PutVoza, DateTime> DoFiksnog(int stanica, ZadatakPlana f, KlasaVoza kl)
        {
            if (f.OdID == stanica) return new KeyValuePair<PutVoza, DateTime>(null, f.Polazak);
            PutVoza put = mreza.Rezi(stanica, f.OdID, kl);
            if (put == null) return new KeyValuePair<PutVoza, DateTime>(null, f.Polazak);
            KeyValuePair<PutVoza, DateTime> r;
            var kljuc = ValueTuple.Create(put, f.Polazak);
            if (doFiksnog.TryGetValue(kljuc, out r)) return r;
            r = new KeyValuePair<PutVoza, DateTime>(put, f.Polazak.AddMinutes(-put.Trajanje.Minuta));
            for (int m = 0; m <= 24 * 60; m += TmpMreza.PomerajZatvoraMin)
            {
                DateTime od = f.Polazak.AddMinutes(-put.Trajanje.Minuta - m);
                PutVoza p1 = mreza.UzZatvore(put, kl, true, null, null, ref od, null);
                if (p1 == null || od.AddMinutes(p1.Trajanje.Minuta) > f.Polazak) continue;
                r = new KeyValuePair<PutVoza, DateTime>(p1, od);
                break;
            }
            return doFiksnog[kljuc] = r;
        }

        private readonly Dictionary<ValueTuple<PutVoza, DateTime>, KeyValuePair<PutVoza, DateTime>> doFiksnog = new Dictionary<ValueTuple<PutVoza, DateTime>, KeyValuePair<PutVoza, DateTime>>();

        private Potez Probaj(StanjeLok l, StanjeT t, DateTime sada, Genom g, List<StanjeLok> loks, List<StanjeT> sviT)
        {
            if (t.Ponovo != null && t.Ponovo[l.I] > sada) return null;
            Opcija o = Sama(t, l);
            if (o.Put == null) return null;
            if (o.Moze) return Slozi(l, null, t, o, sada);
            if (g.Nacin[t.P] < 2) return null;
            if (!PrilazMoguc(l, t.St, l.T > sada ? l.T : sada)) { Kasnije(t, l, sada); return null; }
            int proba = 0;
            // Druga lokomotiva (i za deo voza kad se voz deli): najbliža slobodna koja u svojoj stanici nema posao.
            foreach (var b in loks.Where(x => x != l && x.Aktivna && !x.CekaFiksni && !x.SamoFiksni && ParMoze(t, l, x))
                .Select(x => new { L = x, Km = mreza.Km(x.St, t.St, x.Kl) })
                .Where(x => x.Km.HasValue && x.Km.Value <= maxRezi).OrderBy(x => x.Km.Value).ThenBy(x => x.L.T).ThenBy(x => x.L.I))
            {
                Opcija par = Par(t, l, b.L);
                StanjeLok bl = b.L;
                if (sviT.Any(q => q != t && !q.Gotov && q.St == bl.St && q.Spreman.HasValue && q.Spreman.Value <= bl.T && !Tudj(q, bl, g) && MozeSama(q, bl, g))) continue;
                if (posada != null && ++proba > NajviseParova) break;
                Potez z = Slozi(l, bl, t, par, sada);
                if (z != null) return z;
            }
            return null;
        }

        private bool MozeSama(StanjeT t, StanjeLok l, Genom g)
        {
            Opcija o = Sama(t, l);
            return Moze(o);
        }

        private static bool Tudj(StanjeT t, StanjeLok l, Genom g) { return g.Rezervacija[t.P] >= 0 && g.Rezervacija[t.P] != l.I; }

        private bool SloziRezi(StanjeLok l, int cilj, DateTime od, out PutVoza put, out DateTime polazak, out DateTime dolazak)
        {
            put = null;
            polazak = dolazak = od;
            if (l.St == cilj) return true;
            KlasaVoza kl = l.Kl;
            put = mreza.Rezi(l.St, cilj, kl);
            if (put == null) return false;
            put = mreza.UzZatvore(put, kl, true, null, null, ref polazak, null);
            if (put == null || put.Km > maxRezi) return false;
            dolazak = polazak.AddMinutes(put.Trajanje.Minuta);
            return !Zauzeta(l, polazak, dolazak);
        }

        // Vožnje jednog poteza: do stanice, reži do kola i voz; zatim mašinovođe za sve to. Null = ne može.
        private Potez Slozi(StanjeLok a, StanjeLok b, StanjeT t, Opcija o, DateTime sada)
        {
            // Brza provera (dorada v4, odeljak 5): do lokomotive ili sa njom do kola niko ne može, pa se ceo potez ne slaže za svaki voz posebno.
            if (!PrilazMoguc(a, t.St, a.T > sada ? a.T : sada)) { Kasnije(t, a, sada); return null; }
            if (b != null && !PrilazMoguc(b, t.St, b.T > sada ? b.T : sada)) return null;
            var noge = new List<Noga>();
            foreach (StanjeLok l in b == null ? new[] { a } : new[] { a, b }) DodajPrilaz(noge, l, t.St, l.T > sada ? l.T : sada, p.MaxCekanjeH);
            noge.Add(new Noga { Loks = b == null ? new[] { a.I } : new[] { a.I, b.I }, Najranije = t.Spreman.Value > sada ? t.Spreman.Value : sada, CekaH = p.MaxCekanjeH, Napravi = x => Voz(a, b, t, o, x) });
            List<ZadatakPlana> z = Procena(noge);
            if (z == null || !Odgovara(z, a, b)) { if (b == null) Kasnije(t, a, sada); return null; }
            var r = new Potez { T = t, Zadaci = z, Stigla = noge.Count == 1 ? sada : noge.Take(noge.Count - 1).Max(q => q.Procena[0].Dolazak) };
            if (posada == null) return r;
            TmpPosada.Ishod i = posada.Pokrij(noge, tekuca, zelje[t.P], mestaSmene[t.P]);
            if (i == null || !Odgovara(i.Zadaci, a, b))
            {
                Kasnije(t, a, sada);
                return null;
            }
            r.Zadaci = i.Zadaci;
            r.S = i.S;
            return r;
        }

        private readonly Dictionary<ValueTuple<int, int, DateTime>, bool> prilazi = new Dictionary<ValueTuple<int, int, DateTime>, bool>();
        private readonly Dictionary<ValueTuple<int, int, int>, DateTime> bezPrilaza = new Dictionary<ValueTuple<int, int, int>, DateTime>();
        private StanjePosade prilaziZa;

        // Uspeh važi dok se raspored ne promeni (tekuca), a neuspeh se, kao i za voz, ne proverava ponovo PonovoH.
        private bool PrilazMoguc(StanjeLok l, int stanica, DateTime od)
        {
            if (!l.VanStanice && l.St == stanica) return true;
            if (prilaziZa != tekuca || posada == null) { prilazi.Clear(); prilaziZa = tekuca; }
            bool moze;
            DateTime do1;
            var odavde = ValueTuple.Create(l.I, l.St, stanica);
            if (bezPrilaza.TryGetValue(odavde, out do1) && od < do1) return false;
            var kljuc = ValueTuple.Create(l.I, stanica, od);
            if (prilazi.TryGetValue(kljuc, out moze)) return moze;
            // Najpre samo da li iko ko stiže zna prvu deonicu tog puta.
            if (l.St != stanica)
            {
                PutVoza put = mreza.Rezi(l.St, stanica, l.Kl);
                if (put == null || put.Km > maxRezi || (posada != null && !l.VanStanice && mreza.BezZatvora(put.Deonice) && !posada.ImaZaPut(tekuca, l.I, l.St, od, put.Deonice))) { bezPrilaza[odavde] = od.AddHours(PonovoH); return false; }
            }
            var noge = new List<Noga>();
            DodajPrilaz(noge, l, stanica, od, p.MaxCekanjeH);
            moze = Procena(noge) != null && (posada == null || posada.ImaZa(noge, tekuca));
            if (!moze) bezPrilaza[odavde] = od.AddHours(PonovoH);
            return prilazi[kljuc] = moze;
        }

        private void Kasnije(StanjeT t, StanjeLok l, DateTime sada)
        {
            if (t.Ponovo == null) t.Ponovo = new DateTime[lokomotive.Count];
            t.Ponovo[l.I] = sada.AddHours(PonovoH);
        }

        private StanjePosade tekuca;
        private int[][] zelje;
        private int[] mestaSmene;

        // Sve vožnje redom, bez čekanja mašinovođe.
        private List<ZadatakPlana> Procena(List<Noga> noge)
        {
            var svi = new List<ZadatakPlana>();
            foreach (Noga n in noge)
            {
                DateTime od = n.Najranije;
                foreach (ZadatakPlana z in svi) foreach (int l in n.Loks) if (z.Uloga(lokomotive[l].ID) != null) { DateTime s = z.SlobodnaOd(lokomotive[l].ID); if (s > od) od = s; }
                n.Procena = n.Napravi(od);
                if (n.Procena == null) return null;
                svi.AddRange(n.Procena);
            }
            return svi;
        }

        private void DodajPrilaz(List<Noga> noge, StanjeLok l, int stanica, DateTime od, double ceka)
        {
            if (l.VanStanice) noge.Add(new Noga { Loks = new[] { l.I }, Najranije = od, CekaH = ceka, Napravi = x => new List<ZadatakPlana> { DoStanice(l, x) } });
            if (l.St == stanica) return;
            noge.Add(new Noga
            {
                Loks = new[] { l.I }, Najranije = od, CekaH = ceka, Napravi = x =>
                {
                    PutVoza put;
                    DateTime polazak, dolazak;
                    return SloziRezi(l, stanica, x, out put, out polazak, out dolazak) ? new List<ZadatakPlana> { NovaRezi(l, put, polazak) } : null;
                }
            });
        }

        // Čekanje mašinovođe je moglo da pomeri vožnju: lokomotiva mora da bude slobodna i da stigne na svoj zaključan zadatak.
        private bool Odgovara(List<ZadatakPlana> z, params StanjeLok[] loks)
        {
            if (z.First(q => q.Vrsta == VrstaZadatka.Prevoz).Polazak >= kraj) return false;
            foreach (StanjeLok l in loks.Where(q => q != null))
            {
                ZadatakPlana zadnji = null;
                foreach (ZadatakPlana q in z) if (q.Uloga(l.L.ID) != null) { if (Zauzeta(l, q.Polazak, q.Dolazak)) return false; zadnji = q; }
                if (!StizeNaFiksni(l, zadnji.DoID, zadnji.SlobodnaOd(l.L.ID))) return false;
            }
            return true;
        }

        // Dužina voza sa lokomotivama: po njoj se biraju trase, i na obilasku oko zatvora.
        private static decimal? Duzina(Teret t, SerijaLok a, SerijaLok b) { return t.Duzina.HasValue ? t.Duzina + (a.DuzinaM ?? 0) + (b == null ? 0 : b.DuzinaM ?? 0) : null; }

        private List<ZadatakPlana> Voz(StanjeLok a, StanjeLok b, StanjeT t, Opcija o, DateTime polazak)
        {
            PutVoza put = mreza.UzZatvore(o.Put, o.Kl, false, t.T.Bruto, Duzina(t.T, a.L.Serija, b == null ? null : b.L.Serija), ref polazak, x => SaMasom(x, a.L.Serija, b == null ? null : b.L.Serija, t.T.Bruto), o);
            if (put == null || polazak >= kraj) return null;
            if (b != null)
            {
                // Druga lokomotiva ide samo dokle je potrebna, ako posle toga ostaje dovoljno dug put.
                int j = DokleDve(put, a, b, t);
                if (j < 0) { j = DokleDve(put, b, a, t); if (j >= 0) { StanjeLok x = a; a = b; b = x; } }
                if (j > 0)
                {
                    decimal? jedna = t.T.Duzina.HasValue ? t.T.Duzina + (a.L.Serija.DuzinaM ?? 0) : null, obe = jedna + (b.L.Serija.DuzinaM ?? 0);
                    PutVoza prvi = SaMasom(mreza.Isecak(put, 0, j, t.T.Bruto, obe), a.L.Serija, b.L.Serija, t.T.Bruto), drugi = SaMasom(mreza.Isecak(put, j, put.Deonice.Count, t.T.Bruto, jedna), a.L.Serija, null, t.T.Bruto);
                    ZadatakPlana z1 = NoviPrevoz(t, prvi, Dozvoljeno(prvi, a.L.Serija, b.L.Serija, t.T.Bruto), polazak, false, a, b);
                    ZadatakPlana z2 = NoviPrevoz(t, drugi, Dozvoljeno(drugi, a.L.Serija, null, t.T.Bruto), z1.Dolazak, t.Poslednji, a, null);
                    // Delovi zajedno mogu da traju duže od cele vožnje: ne sme da upadne zatvor, servis ni ručni zadatak.
                    if (!mreza.KrozZatvor(prvi, z1.Polazak) && !mreza.KrozZatvor(drugi, z2.Polazak) && !Zauzeta(a, z1.Polazak, z2.Dolazak) && !Zauzeta(b, z1.Polazak, z1.Dolazak) && StizeNaFiksni(a, z2.DoID, z2.Kraj) && StizeNaFiksni(b, z1.DoID, z1.Dolazak))
                    {
                        z2.KolaOd = z1.Dolazak;
                        return new List<ZadatakPlana> { z1, z2 };
                    }
                }
            }
            return new List<ZadatakPlana> { NoviPrevoz(t, put, Dozvoljeno(put, a.L.Serija, b == null ? null : b.L.Serija, t.T.Bruto), polazak, t.Poslednji, a, b) };
        }

        private ZadatakPlana NovaRezi(StanjeLok l, PutVoza put, DateTime od)
        {
            var z = new ZadatakPlana
            {
                Vrsta = VrstaZadatka.Rezi, OdID = put.OdID, DoID = put.DoID, Polazak = od, Dolazak = od.AddMinutes(put.Trajanje.Minuta), Km = put.Km, KmNajkrace = put.KmNajkrace,
                ViaID = put.ViaID, Deonice = put.Deonice, Delovi = put.Delovi, Trajanje = put.Trajanje, Lokomotive = { new LokNaZadatku { LokomotivaID = l.L.ID, Uloga = UlogaLok.Vucna } }
            };
            z.Zatvor(put.Zatvor);
            return z;
        }

        private ZadatakPlana NoviPrevoz(StanjeT t, PutVoza put, decimal? dozvoljena, DateTime od, bool krajnji, StanjeLok a, StanjeLok b)
        {
            PrevozPosla x = t.T.P;
            var z = new ZadatakPlana
            {
                Vrsta = VrstaZadatka.Prevoz, OdID = put.OdID, DoID = put.DoID, Polazak = od, Dolazak = od.AddMinutes(put.Trajanje.Minuta), Km = put.Km, KmNajkrace = put.KmNajkrace, ViaID = put.ViaID,
                Deonice = put.Deonice, Delovi = put.Delovi, Trajanje = put.Trajanje, Krajnji = krajnji, PauzaMin = krajnji ? p.PauzaMin : 0, KolaOd = t.Spreman, MasaT = t.T.Bruto, DozvoljenaT = dozvoljena,
                DuzinaM = t.T.Duzina.HasValue ? t.T.Duzina + (a.L.Serija.DuzinaM ?? 0) + (b == null ? 0 : b.L.Serija.DuzinaM ?? 0) : null
            };
            z.Zatvor(put.Zatvor);
            z.Lokomotive.Add(new LokNaZadatku { LokomotivaID = a.L.ID, Uloga = UlogaLok.Vucna });
            if (b != null) z.Lokomotive.Add(new LokNaZadatku { LokomotivaID = b.L.ID, Uloga = UlogaLok.Druga });
            if (t.T.Posao == null) t.T.Posao = NaZadatku(x, t.T.Deo, t.T.Delova, t.T.BrojKola, t.T.Bruto);
            z.Poslovi.Add(t.T.Posao);
            return z;
        }

        internal static JobNaZadatku NaZadatku(PrevozPosla x, int deo = 1, int delova = 1, int? kola = null, decimal? bruto = null)
        {
            return new JobNaZadatku { Izvor = x.Izvor, Oznaka = x.Oznaka, JobID = x.JobID, Grupa = x.Grupa, Deo = deo, Delova = delova, BrojKola = kola ?? x.BrojKola, Serija = x.Serija, Tovareno = x.Tovareno, BrutoT = bruto ?? x.BrutoT, Otisak = x.Otisak() };
        }

        private void Izvrsi(Potez z, Resenje r, List<StanjeLok> loks)
        {
            r.Zadaci.AddRange(z.Zadaci);
            if (z.S != null) tekuca = z.S;
            foreach (ZadatakPlana q in z.Zadaci) Stoji(q, loks);
            StanjeT t = z.T;
            t.Seg++;
            t.Jedna = t.Dve = null;
            t.Ponovo = null;
            t.Spreman = z.Zadaci[z.Zadaci.Count - 1].Dolazak;
            if (t.Seg == t.Mesta.Count - 1) t.Gotov = true;
        }

        private void Stoji(ZadatakPlana q, List<StanjeLok> loks)
        {
            foreach (LokNaZadatku x in q.Lokomotive) { StanjeLok l = loks[Indeks(x.LokomotivaID)]; l.St = q.DoID; l.T = q.SlobodnaOd(x.LokomotivaID); l.VanStanice = false; }
        }

        private readonly Dictionary<ValueTuple<List<DeonicaRute>, int, decimal>, int> dokleDve = new Dictionary<ValueTuple<List<DeonicaRute>, int, decimal>, int>();

        private int DokleDve(PutVoza put, StanjeLok ostaje, StanjeLok skida, StanjeT t)
        {
            int n;
            var kljuc = ValueTuple.Create(put.Deonice, ostaje.L.Serija.ID, t.T.Bruto);
            if (!dokleDve.TryGetValue(kljuc, out n)) dokleDve[kljuc] = n = DokleDve(put, ostaje.L.Serija, t.T.Bruto);
            return n;
        }

        private int DokleDve(PutVoza put, SerijaLok ostaje, decimal masa)
        {
            decimal km = 0;
            int naj = -1;
            for (int j = put.Deonice.Count - 1; j > 0; j--)
            {
                DeonicaRute d = put.Deonice[j];
                km += d.Km;
                if (!moc.Dozvoljena(ostaje, new[] { d }).Moze(masa)) break;
                if (km >= p.MinDeoPutaKm && mreza.MozeDaStane(d.OdID)) naj = j;
            }
            return naj;
        }

        // Prevoz koji nije stigao do kraja (nisu isplanirani svi delovi, ili kola ostaju na mestu predaje) ne šalje se: raspored se pravi bez njega.
        private Resenje Dekodiraj(Genom g)
        {
            for (int krug = 0; ; krug++)
            {
                List<int> nedovrseni;
                Resenje r = Dekodiraj(g, out nedovrseni);
                if (nedovrseni.Count == 0)
                {
                    Doteraj(r);
                    Oceni(r);
                    return r;
                }
                // Jedan po jedan, od najmanje važnog: ostali možda dobiju njegovu lokomotivu.
                if (krug < 2) g.Izostavljen[nedovrseni.OrderByDescending(i => g.Prioritet[i]).ThenByDescending(i => i).First()] = true;
                else foreach (int i in nedovrseni) g.Izostavljen[i] = true;
            }
        }

        private Resenje Dekodiraj(Genom g, out List<int> nedovrseni)
        {
            var r = new Resenje { G = g, Isplaniran = new bool[prevozi.Count] };
            var loks = lokomotive.Select((l, i) => new StanjeLok
            {
                I = i, SerijaI = serijaI[i], Kl = klase[i], L = l, St = l.StanicaID.Value, T = u.Sada, Aktivna = true, SamoFiksni = !l.UPlanu, Fiksni = fiksni.Where(z => z.Uloga(l.ID) != null).ToList()
            }).ToList();
            r.Loks = loks;
            bezPrilaza.Clear();
            zelje = g.Vozaci;
            mestaSmene = g.MestoSmene;
            if (posada != null)
            {
                tekuca = posada.Pocetno();
                posada.SledeciFiksni = l => loks[l].Sledeci == null ? (DateTime?)null : loks[l].Sledeci.Polazak;
                foreach (ZadatakPlana z in fiksni.Where(q => q.RucnoOsoblje != null)) foreach (MestoOsoblja m in z.RucnoOsoblje.Where(q => q.DeSifra.HasValue)) posada.Rezervisi(m.DeSifra.Value, z.Dolazak);
            }
            // Voz sa kolima: pre prvog polaska moraju da stanu pregled i manevra (PRIPREMA_NA_POCETKU_MIN); reži sme odmah.
            DateTime prviPolazak = u.Sada.AddMinutes(p.PripremaNaPocetkuMin);
            foreach (StanjeLok l in loks) l.VanStanice = (l.L.KmDoStanice ?? 0) > p.GpsStanicaKm;
            var sviT = new List<StanjeT>();
            var preostaloGrupe1 = new int[prevozi.Count];
            for (int i = 0; i < prevozi.Count; i++)
            {
                PrevozPosla x = prevozi[i];
                int pocetak = x.OdID.Value;
                bool zavisi = grupa1[i] != Slobodna;
                List<ZadatakPlana> njegovi = fiksni.Where(z => z.Poslovi.Any(j => j.Kljuc == x.Kljuc)).ToList();
                if (njegovi.Count > 0)
                {
                    pocetak = njegovi.Last().DoID;
                    zavisi = true;
                    if (pocetak == x.DoID) { preostaloGrupe1[i] = njegovi.Count(z => z.DoID == x.DoID); continue; }
                }
                if (njegovi.Count == 0 && g.Izostavljen[i]) continue;
                foreach (Teret t in njegovi.Count > 0 ? new List<Teret> { celi[i] } : TeretiZa(i, g.Predaja[i], g.Nacin[i]))
                {
                    var mesta = new List<int> { pocetak, x.DoID.Value };
                    int? prelom = g.Predaja[i] && njegovi.Count == 0 ? Prelom(i) : null;
                    if (prelom.HasValue) mesta.Insert(1, prelom.Value);
                    sviT.Add(new StanjeT { T = t, P = i, Mesta = mesta, Spreman = zavisi ? (DateTime?)null : x.RaspolozivOd.HasValue && x.RaspolozivOd.Value > prviPolazak ? x.RaspolozivOd.Value : prviPolazak });
                    preostaloGrupe1[i]++;
                }
            }
            // Delovi voza se ne raspoređuju redom kojim stižu: odlazak čeka poslednji.
            var stigao = new DateTime[prevozi.Count];
            Action<int, DateTime> prevezen = (i, kad) =>
            {
                if (kad > stigao[i]) stigao[i] = kad;
                kad = stigao[i];
                if (--preostaloGrupe1[i] > 0) return;
                r.Isplaniran[i] = true;
                for (int j = 0; j < prevozi.Count; j++)
                    if (grupa1[j] == i)
                    {
                        DateTime sp = TmpPomeranje.SpremnoPosleDolaska(prevozi[j], kad, u.Parametri);
                        foreach (StanjeT t in sviT.Where(q => q.P == j && q.Seg == 0)) t.Spreman = sp;
                    }
            };

            for (int korak = 0; korak < 20000; korak++)
            {
                StanjeLok l = null;
                foreach (StanjeLok x in loks)
                    if (x.Aktivna && !x.CekaFiksni && (l == null || x.T < l.T || (x.T == l.T && g.RedLok[x.I] < g.RedLok[l.I]))) l = x;
                if (l == null)
                {
                    // Lokomotive koje se međusobno čekaju oko ručnih zadataka: prvi po vremenu ide bez čekanja ostalih.
                    StanjeLok c = loks.Where(x => x.CekaFiksni && x.Sledeci != null).OrderBy(x => x.Sledeci.Polazak).ThenBy(x => x.I).FirstOrDefault();
                    if (c == null) break;
                    IzvrsiFiksni(c.Sledeci, loks, sviT, r, prevezen);
                    continue;
                }
                Interval servis = l.L.Zauzece.FirstOrDefault(z => z.Od <= l.T && z.Do > l.T);
                if (servis != null) { l.T = servis.Do; continue; }
                if (l.T >= kraj && l.Sledeci == null) { l.Aktivna = false; continue; }

                Potez potez = l.SamoFiksni || l.T >= kraj || (posada != null && !posada.ImaKoga(tekuca, l.I, l.St, l.T)) ? null : Izaberi(l, g, loks, sviT);
                if (potez != null)
                {
                    int i = potez.T.P;
                    StanjeT t = potez.T;
                    Izvrsi(potez, r, loks);
                    if (t.Gotov) prevezen(i, t.Spreman.Value);
                    continue;
                }
                DateTime? sledece = null;
                foreach (StanjeLok x in loks) if (x != l && x.Aktivna && !x.CekaFiksni && x.T > l.T && (!sledece.HasValue || x.T < sledece.Value)) sledece = x.T;
                foreach (StanjeT t in sviT) if (!t.Gotov && t.Spreman.HasValue && t.Spreman.Value > l.T && (!sledece.HasValue || t.Spreman.Value < sledece.Value)) sledece = t.Spreman;
                if (ljudi != null) foreach (DateTime q in ljudi.Pocetci) if (q > l.T && (!sledece.HasValue || q < sledece.Value)) sledece = q;
                ZadatakPlana f = l.Sledeci;
                if (f != null)
                {
                    KeyValuePair<PutVoza, DateTime> doF = DoFiksnog(l.St, f, KlasaVoza.Za(l.L.Serija));
                    DateTime krece = doF.Value;
                    if (l.VanStanice) krece = krece.AddMinutes(-DoStanice(l, l.T).TrajanjeMin);
                    if (l.T < krece && !l.SamoFiksni) { l.T = sledece.HasValue && sledece.Value < krece ? sledece.Value : krece; continue; }
                    Prilaz(l, f, doF.Key, r, loks);
                    l.CekaFiksni = true;
                    if (loks.Where(x => f.Uloga(x.L.ID) != null).All(x => x.CekaFiksni && x.Sledeci == f)) IzvrsiFiksni(f, loks, sviT, r, prevezen);
                    continue;
                }
                if (!sledece.HasValue || sledece.Value >= kraj) l.Aktivna = false;
                else l.T = sledece.Value;
            }
            r.Posada = tekuca;
            nedovrseni = sviT.Where(t => t.Seg > 0 && !r.Isplaniran[t.P] && !fiksni.Any(z => z.Poslovi.Any(j => j.Kljuc == t.T.P.Kljuc))).Select(t => t.P).Distinct().ToList();
            return r;
        }

        private void IzvrsiFiksni(ZadatakPlana f, List<StanjeLok> loks, List<StanjeT> sviT, Resenje r, Action<int, DateTime> prevezen)
        {
            List<StanjeLok> njene = loks.Where(x => x.Fiksni.Contains(f)).ToList();
            ZadatakPlana z = f.Kopija();
            z.RB = 0;
            DateTime od = njene.Where(x => x.St == f.OdID).Select(x => x.T).Concat(new[] { f.Polazak }).Max();
            z.Dolazak = od + (f.Dolazak - f.Polazak);
            z.Polazak = od;
            foreach (StanjeLok l in njene) { l.Fiksni.Remove(f); l.CekaFiksni = false; }
            List<ZadatakPlana> delovi = posada == null ? new List<ZadatakPlana> { z } : posada.PokrijFiksan(z, ref tekuca, null);
            r.Zadaci.AddRange(delovi);
            foreach (ZadatakPlana q in delovi) Stoji(q, loks);
            z = delovi[delovi.Count - 1];
            foreach (JobNaZadatku j in z.Poslovi.Where(q => z.Vrsta == VrstaZadatka.Prevoz))
                foreach (StanjeT t in sviT.Where(q => q.T.P.Kljuc == j.Kljuc && q.St == z.DoID && !q.Spreman.HasValue)) t.Spreman = z.Dolazak;
            if (z.Vrsta == VrstaZadatka.Prevoz)
                for (int i = 0; i < prevozi.Count; i++)
                    if (!r.Isplaniran[i] && prevozi[i].DoID == z.DoID && z.Poslovi.Any(j => j.Kljuc == prevozi[i].Kljuc)) prevezen(i, z.Dolazak);
        }

        // Reži do zaključanog zadatka: najkasniji polazak kojim se stiže. Zakasnela lokomotiva čeka kraj zatvora ili ide obilaskom.
        private void Prilaz(StanjeLok l, ZadatakPlana f, PutVoza put, Resenje r, List<StanjeLok> loks)
        {
            var noge = new List<Noga>();
            if (l.VanStanice) noge.Add(new Noga { Loks = new[] { l.I }, Najranije = l.T, Napravi = x => new List<ZadatakPlana> { DoStanice(l, x) } });
            if (put != null)
                noge.Add(new Noga
                {
                    Loks = new[] { l.I }, Najranije = l.T, Napravi = x =>
                    {
                        PutVoza q = mreza.UzZatvore(put, l.Kl, true, null, null, ref x, null) ?? put;
                        return new List<ZadatakPlana> { NovaRezi(l, q, x) };
                    }
                });
            if (noge.Count == 0) return;
            List<ZadatakPlana> z = Procena(noge);
            if (posada != null)
            {
                TmpPosada.Ishod i = posada.Pokrij(noge, tekuca, null);
                if (i != null) { z = i.Zadaci; tekuca = i.S; }
                else foreach (ZadatakPlana q in z) posada.Upisi(tekuca, q, q.Lokomotive[0], -1);
            }
            r.Zadaci.AddRange(z);
            foreach (ZadatakPlana q in z) Stoji(q, loks);
        }

        // Lokomotiva van stanice (GPS): prvi zadatak je reži do najbliže stanice.
        private ZadatakPlana DoStanice(StanjeLok l, DateTime od)
        {
            int min = Math.Max(1, (int)Math.Ceiling(l.L.KmDoStanice.Value / p.BrzinaRezi * 60));
            var z = new ZadatakPlana
            {
                Vrsta = VrstaZadatka.Rezi, OdID = l.St, DoID = l.St, Polazak = od, Dolazak = od.AddMinutes(min), Km = Math.Round(l.L.KmDoStanice.Value, 1),
                Trajanje = new TrajanjeVoznje { Minuta = min, Nivo = 5, Opis = "od GPS tačke do najbliže stanice" }, Lokomotive = { new LokNaZadatku { LokomotivaID = l.L.ID, Uloga = UlogaLok.Vucna } }
            };
            z.Upozorenja.Add("Lokomotiva po GPS-u nije u stanici: " + l.L.KmDoStanice.Value.ToString("0.#") + " km do najbliže stanice.");
            return z;
        }

        private Potez Izaberi(StanjeLok l, Genom g, List<StanjeLok> loks, List<StanjeT> sviT)
        {
            // 1. Posao iz stanice u kojoj je lokomotiva. Rezervacija važi samo za lokomotivu koja je u istoj stanici i slobodna.
            foreach (StanjeT t in sviT.Where(q => !q.Gotov && q.St == l.St && q.Spreman.HasValue && q.Spreman.Value <= l.T).OrderBy(q => q.Seg > 0 ? 0 : 1).ThenBy(q => g.Prioritet[q.P]).ThenBy(q => q.T.Deo))
            {
                if (Tudj(t, l, g))
                {
                    StanjeLok r = loks[g.Rezervacija[t.P]];
                    if (r.Aktivna && !r.CekaFiksni && r.St == l.St && r.T <= l.T && MozeSama(t, r, g)) continue;
                }
                Potez z = Probaj(l, t, l.T, g, loks, sviT);
                if (z != null) return z;
            }
            // 2. Najbliža stanica sa izvodljivim poslom; posao koji u istoj stanici uskoro stiže je na 0 km.
            Dictionary<int, decimal> odavde = mreza.OdStanice(l.St, l.Kl);
            var blizu = new List<KeyValuePair<decimal, StanjeT>>();
            foreach (StanjeT q in sviT)
            {
                if (q.Gotov || !q.Spreman.HasValue || q.Spreman.Value >= kraj || Tudj(q, l, g) || (q.Ponovo != null && q.Ponovo[l.I] > l.T)) continue;
                // Voz koji ova lokomotiva ne može ni sama ni u paru preskače se odmah.
                Opcija sama = Sama(q, l);
                if (sama.Put == null || (!sama.Moze && g.Nacin[q.P] < 2)) continue;
                decimal km = 0;
                if (q.St != l.St && (!odavde.TryGetValue(q.St, out km) || km > maxRezi)) continue;
                blizu.Add(new KeyValuePair<decimal, StanjeT>(km, q));
            }
            blizu.Sort((a, b) =>
            {
                int c = a.Key.CompareTo(b.Key);
                if (c == 0) c = g.Prioritet[a.Value.P].CompareTo(g.Prioritet[b.Value.P]);
                if (c == 0) c = a.Value.P.CompareTo(b.Value.P);
                return c != 0 ? c : a.Value.T.Deo.CompareTo(b.Value.T.Deo);
            });
            foreach (var x in blizu.Select(q => new { T = q.Value }))
            {
                PutVoza doKola = x.T.St == l.St ? null : mreza.Rezi(l.St, x.T.St, l.Kl);
                if ((x.T.Spreman.Value - l.T).TotalHours - (doKola == null ? 0 : doKola.Trajanje.Minuta / 60.0) > p.MaxCekanjeH) continue;
                Potez z = Probaj(l, x.T, l.T, g, loks, sviT);
                if (z == null) continue;
                if ((x.T.Spreman.Value - z.Stigla).TotalHours <= p.MaxCekanjeH) return z;
            }
            return null;
        }

        // ---- voz umesto reži vožnje ---------------------------------------------------------------------------------------

        // Nijedna reži vožnja bez provere: prvo voz na tom putu, pa prevoz lokomotive u vozu druge, i tako dok ima promena.
        private void Doteraj(Resenje r)
        {
            do VozUmestoRezi(r); while (PrevoziLokomotive(r));
        }

        // Izmena gotovog rasporeda važi samo ako je i dalje sve po pravilima za mašinovođe; inače (ili kad je samo proba) sve se vraća.
        private bool Proba(Resenje r, Func<bool> izmena, bool samoProba = false)
        {
            var pre = r.Zadaci.Select(z => new KeyValuePair<ZadatakPlana, ZadatakPlana>(z, z.Plitka())).ToList();
            bool moze = izmena() && (posada == null || posada.Sve(r.Zadaci) != null);
            if (moze && !samoProba) return true;
            foreach (KeyValuePair<ZadatakPlana, ZadatakPlana> x in pre)
            {
                ZadatakPlana z = x.Key, s = x.Value;
                z.Polazak = s.Polazak; z.Dolazak = s.Dolazak; z.KolaOd = s.KolaOd; z.Lokomotive = s.Lokomotive; z.MasaT = s.MasaT; z.DuzinaM = s.DuzinaM;
            }
            r.Zadaci.Clear();
            r.Zadaci.AddRange(pre.Select(x => x.Key));
            return moze;
        }

        // Kad su kola neisplaniranog prevoza spremna; null = čekaju dolazak koji nije u planu.
        private DateTime? Spremno(Resenje r, int i)
        {
            PrevozPosla x = prevozi[i];
            if (grupa1[i] == Slobodna)
            {
                DateTime prvi = u.Sada.AddMinutes(p.PripremaNaPocetkuMin);
                return x.RaspolozivOd.HasValue && x.RaspolozivOd.Value > prvi ? x.RaspolozivOd.Value : prvi;
            }
            if (grupa1[i] < 0 || !r.Isplaniran[grupa1[i]]) return null;
            string g1 = prevozi[grupa1[i]].Kljuc;
            DateTime? stize = r.Zadaci.Where(z => z.Vrsta == VrstaZadatka.Prevoz && z.DoID == x.OdID && z.Poslovi.Any(j => j.Kljuc == g1)).Select(z => (DateTime?)z.Dolazak).DefaultIfEmpty(null).Max();
            return stize.HasValue ? TmpPomeranje.SpremnoPosleDolaska(x, stize.Value, u.Parametri) : (DateTime?)null;
        }

        // Prevoz C→D koji može da zameni reži A→B: put A–C–D–B je na istom putu ili duži najviše OBILAZAK_UMESTO_REZI_KM, a reži ostaje kraći.
        private sealed class Zamena
        {
            internal int I;
            internal decimal Vise, Rezi;
        }

        private List<Zamena> Zamene(ZadatakPlana rez, KlasaVoza kl, Func<int, bool> koji)
        {
            var l = new List<Zamena>();
            Dictionary<int, decimal> odA = mreza.OdStanice(rez.OdID, kl), odB = mreza.OdStanice(rez.DoID, kl);
            decimal ceo = rez.Km;
            for (int i = 0; i < prevozi.Count; i++)
            {
                if (!koji(i)) continue;
                int c = prevozi[i].OdID.Value, d = prevozi[i].DoID.Value;
                decimal ac = 0, db = 0;
                if ((c != rez.OdID && !odA.TryGetValue(c, out ac)) || (d != rez.DoID && !odB.TryGetValue(d, out db)) || ac + db >= ceo) continue;
                decimal? cd = mreza.Km(c, d, kl);
                if (cd.HasValue && ac + cd.Value + db <= ceo + p.ObilazakUmestoReziKm) l.Add(new Zamena { I = i, Vise = Math.Max(0, ac + cd.Value + db - ceo), Rezi = ac + db });
            }
            return l.OrderBy(q => q.Rezi == 0 ? 0 : q.Vise <= 2 ? 1 : 2).ThenBy(q => q.Rezi).ThenBy(q => q.Vise).ThenBy(q => q.I).ToList();
        }

        private void VozUmestoRezi(Resenje r)
        {
            for (bool promena = true; promena;)
            {
                promena = false;
                foreach (ZadatakPlana rez in r.Zadaci.Where(z => z.Vrsta == VrstaZadatka.Rezi && !z.Fiksan && z.OdID != z.DoID).OrderByDescending(z => z.Km).ToList())
                {
                    StanjeLok l = StanjePre(r.Zadaci, rez);
                    ZadatakPlana sledeci = Sledeci(r.Zadaci, rez);
                    if (sledeci == null) continue;
                    foreach (Zamena q in Zamene(rez, l.Kl, i => !r.Isplaniran[i] && Moguc(r, i)))
                        if (Umetni(r, rez, l, sledeci, q.I) == null) { promena = true; break; }
                    if (promena) break;
                }
            }
        }

        private readonly Dictionary<int, int> indeksLok = new Dictionary<int, int>();

        private int Indeks(int lok)
        {
            if (indeksLok.Count == 0) for (int k = 0; k < lokomotive.Count; k++) indeksLok[lokomotive[k].ID] = k;
            return indeksLok[lok];
        }

        // Lokomotiva u početnoj stanici reži vožnje, od vremena kad je slobodna.
        private StanjeLok StanjePre(List<ZadatakPlana> zadaci, ZadatakPlana rez)
        {
            int lok = rez.Lokomotive[0].LokomotivaID, i = Indeks(lok);
            DateTime od = u.Sada;
            foreach (ZadatakPlana z in zadaci) if (z != rez && z.Polazak < rez.Polazak && z.Uloga(lok) != null) { DateTime t = z.SlobodnaOd(lok); if (t > od) od = t; }
            return new StanjeLok { I = i, SerijaI = serijaI[i], Kl = klase[i], L = lokomotive[i], St = rez.OdID, T = od };
        }

        private static ZadatakPlana Sledeci(List<ZadatakPlana> zadaci, ZadatakPlana rez)
        {
            int lok = rez.Lokomotive[0].LokomotivaID;
            ZadatakPlana naj = null;
            foreach (ZadatakPlana z in zadaci) if (z != rez && z.Polazak >= rez.Dolazak && (naj == null || z.Polazak < naj.Polazak) && z.Uloga(lok) != null) naj = z;
            return naj;
        }

        // Reži A→B postaje: reži do kola, voz, ostatak reži. Vraća razlog kad ne može, a tada se ništa ne menja.
        private string Umetni(Resenje r, ZadatakPlana rez, StanjeLok l, ZadatakPlana sledeci, int i, bool samoRazlog = false)
        {
            PrevozPosla x = prevozi[i];
            Teret t = celi[i];
            Opcija o = OpcijaZa(t, x.OdID.Value, x.DoID.Value, l.L.Serija, null);
            if (o.Put == null) return "nije pod kontaktnom mrežom ili ne dozvoljava osovinsko opterećenje";
            if (!o.Moze) return "voz od " + t.Bruto.ToString("0") + " t je pretežak za tu seriju";
            int? vozac = rez.Lokomotive[0].Vozac;
            if (posada != null && !vozac.HasValue) return "nema mašinovođe";
            DateTime? sp = Spremno(r, i);
            if (!sp.HasValue) return "kola čekaju dolazak koji nije u planu";
            PutVoza r1, r2;
            DateTime r1Od, r2Od, stigla;
            if (!SloziRezi(l, x.OdID.Value, l.T, out r1, out r1Od, out stigla)) return "do kola se ne stiže (zatvor ili zauzeta lokomotiva)";
            DateTime polazak = stigla > sp.Value ? stigla : sp.Value;
            PutVoza put = mreza.UzZatvore(o.Put, o.Kl, false, t.Bruto, Duzina(t, l.L.Serija, null), ref polazak, q => SaMasom(q, l.L.Serija, null, t.Bruto), o);
            if (put == null) return "pruga je zatvorena";
            if (polazak >= kraj) return "kola su spremna tek posle kraja plana";
            DateTime dolazak = polazak.AddMinutes(put.Trajanje.Minuta), kraj2;
            if (Zauzeta(l, polazak, dolazak)) return "lokomotiva je u to vreme zauzeta (servis)";
            var posle = new StanjeLok { I = l.I, SerijaI = l.SerijaI, Kl = l.Kl, L = l.L, St = x.DoID.Value, T = dolazak.AddMinutes(p.PauzaMin) };
            if (!SloziRezi(posle, rez.DoID, posle.T, out r2, out r2Od, out kraj2)) return "od kola se dalje ne stiže (zatvor ili zauzeta lokomotiva)";
            string kasni = "kola su spremna " + sp.Value.ToString("dd.MM. HH:mm") + ", pa bi sledeći zadatak kasnio";
            if (kraj2 > sledeci.Polazak && !Pomeri(r.Zadaci, rez, sledeci, kraj2, null, double.MaxValue, true)) return kasni;
            var st = new StanjeT { T = t, P = i, Mesta = new List<int> { x.OdID.Value, x.DoID.Value }, Spreman = sp };
            bool moze = Proba(r, () =>
            {
                if (kraj2 > sledeci.Polazak) Pomeri(r.Zadaci, rez, sledeci, kraj2, null, double.MaxValue);
                r.Zadaci.Remove(rez);
                var novi = new List<ZadatakPlana> { NoviPrevoz(st, put, Dozvoljeno(put, l.L.Serija, null, t.Bruto), polazak, true, l, null) };
                if (r1 != null) novi.Add(NovaRezi(l, r1, r1Od));
                if (r2 != null) novi.Add(NovaRezi(posle, r2, r2Od));
                foreach (ZadatakPlana z in novi) z.Lokomotive[0].Vozac = vozac;
                r.Zadaci.AddRange(novi);
                return true;
            }, samoRazlog);
            if (!moze) return "mašinovođa sa te lokomotive ne može i njega (put, smena ili sledeći zadatak)";
            if (samoRazlog) return "može, ali raspored sa njim nije bolji";
            r.Isplaniran[i] = true;
            return null;
        }

        // Zašto preostala reži vožnja nema voz: za oblačić i izveštaj.
        private string RazlogRezi(Resenje r, ZadatakPlana rez)
        {
            StanjeLok l = StanjePre(r.Zadaci, rez);
            ZadatakPlana sledeci = Sledeci(r.Zadaci, rez);
            var delovi = new List<string>();
            List<Zamena> sve = Zamene(rez, l.Kl, i => true).Where(q => !(sledeci != null && sledeci.Poslovi.Any(j => j.Kljuc == prevozi[q.I].Kljuc))).ToList();
            List<Zamena> slobodni = sve.Where(q => !r.Isplaniran[q.I]).ToList();
            foreach (Zamena q in slobodni.Take(3))
            {
                PrevozPosla x = prevozi[q.I];
                delovi.Add("ID " + x.Broj + " " + mreza.Naziv(x.OdID.Value) + " – " + mreza.Naziv(x.DoID.Value) + ": " + (sledeci == null ? "nema sledećeg zadatka" : Umetni(r, rez, l, sledeci, q.I, true)));
            }
            int uPlanu = sve.Count - slobodni.Count;
            if (uPlanu > 0) delovi.Add((uPlanu == 1 ? "prevoz ID " : "prevoze ID ") + string.Join(", ", sve.Where(q => r.Isplaniran[q.I]).Select(q => prevozi[q.I].Broj).Distinct().Take(5)) + " na tom putu već vuče druga lokomotiva ili ista u drugo vreme");
            if (delovi.Count == 0) delovi.Add("nema kola za prevoz na putu " + mreza.Naziv(rez.OdID) + " – " + mreza.Naziv(rez.DoID) + ", ni uz obilazak do " + p.ObilazakUmestoReziKm.ToString("0") + " km");
            // Voz druge lokomotive koji prolazi istim putem.
            string prolazi = null;
            foreach (ZadatakPlana voz in r.Zadaci.Where(z => z.Vrsta == VrstaZadatka.Prevoz && z.Uloga(l.L.ID) == null).OrderBy(z => z.Polazak))
            {
                int i, j;
                if (!Prolazi(voz, rez.OdID, rez.DoID, out i, out j)) continue;
                DateTime kad = voz.Prolasci()[i].Value;
                if (kad < l.T || (sledeci != null && voz.Prolasci()[j].Value > sledeci.Polazak)) { prolazi = prolazi ?? "voz koji tuda prolazi (" + kad.ToString("dd.MM. HH:mm") + ") ne odgovara po vremenu"; continue; }
                prolazi = "voz u " + kad.ToString("dd.MM. HH:mm") + " ne može da poveze i lokomotivu (masa, dužina ili sporija vožnja)";
                break;
            }
            delovi.Add(prolazi ?? "nijedan voz ne prolazi celim tim putem");
            return TmpDopuna.ZastoRezi + string.Join("; ", delovi) + ".";
        }

        // ---- prevoz lokomotive u vozu -------------------------------------------------------------------------------------

        private readonly Dictionary<List<DeonicaRute>, Dictionary<int, int>> mestaPuta = new Dictionary<List<DeonicaRute>, Dictionary<int, int>>();

        // Da li voz prolazi obe stanice ovim redom; i, j su redni brojevi mesta na putu.
        private bool Prolazi(ZadatakPlana voz, int od, int doS, out int i, out int j)
        {
            Dictionary<int, int> m;
            if (!mestaPuta.TryGetValue(voz.Deonice, out m))
            {
                m = new Dictionary<int, int> { { voz.OdID, 0 } };
                for (int k = 0; k < voz.Deonice.Count; k++) if (!m.ContainsKey(voz.Deonice[k].DoID)) m[voz.Deonice[k].DoID] = k + 1;
                mestaPuta[voz.Deonice] = m;
            }
            j = -1;
            return m.TryGetValue(od, out i) && m.TryGetValue(doS, out j) && j > i;
        }

        // Reži vožnja se zamenjuje prevozom u vozu druge lokomotive kad voz prolazi obe stanice u pravo vreme i masa dozvoljava.
        private bool PrevoziLokomotive(Resenje r)
        {
            List<ZadatakPlana> zadaci = r.Zadaci;
            bool bilo = false;
            for (bool promena = true; promena;)
            {
                promena = false;
                List<ZadatakPlana> vozovi = zadaci.Where(z => z.Vrsta == VrstaZadatka.Prevoz && !z.Fiksan && z.DozvoljenaT.HasValue).OrderBy(z => z.Polazak).ThenBy(z => z.OdID).ToList();
                foreach (ZadatakPlana rez in zadaci.Where(z => z.Vrsta == VrstaZadatka.Rezi && !z.Fiksan && z.OdID != z.DoID).OrderByDescending(z => z.Km).ToList())
                {
                    int lok = rez.Lokomotive[0].LokomotivaID, i = 0, j = 0;
                    if (!vozovi.Any(z => Prolazi(z, rez.OdID, rez.DoID, out i, out j))) continue;
                    StanjeLok l = StanjePre(zadaci, rez);
                    SerijaLok x = l.L.Serija;
                    ZadatakPlana sledeci = Sledeci(zadaci, rez);
                    if (!x.MasaT.HasValue || sledeci == null) continue;
                    // Čekanje voza je dozvoljeno dok je ušteda na reži km veća od cene kašnjenja.
                    DateTime rok = sledeci.Polazak, najkasnije = rok.AddHours(Math.Min(p.MaxCekanjeH, (double)rez.Km * p.TezinaRezi / Math.Max(0.1, p.TezinaKasnjenje)));
                    foreach (ZadatakPlana voz in vozovi)
                    {
                        if (voz.Dolazak <= l.T || voz.Polazak >= najkasnije || !Prolazi(voz, rez.OdID, rez.DoID, out i, out j) || voz.Uloga(lok) != null || voz.MasaT + x.MasaT > voz.DozvoljenaT) continue;
                        List<KeyValuePair<int, DateTime>> pr = voz.Prolasci();
                        if (pr[i].Value < l.T || pr[j].Value > najkasnije || Zauzeta(l, pr[i].Value, pr[j].Value) || Usporava(voz, voz.MasaT.Value + x.MasaT.Value)) continue;
                        var osovinsko = new KlasaVoza { Osovinsko = x.MasaPoOsovini ?? 0 };
                        if (!voz.Deonice.Skip(i).Take(j - i).All(d => mreza.Sme(mreza.Veza(d.VezaID), osovinsko))) continue;
                        decimal? duzina = voz.DuzinaM + (x.DuzinaM ?? 0);
                        if (voz.Delovi.Any(d => !Odgovara(d, voz.MasaT + x.MasaT, duzina))) continue;
                        int i1 = i, j1 = j;
                        if (!Proba(r, () =>
                        {
                            if (pr[j1].Value > rok && !Pomeri(zadaci, rez, sledeci, pr[j1].Value, voz, (double)rez.Km * p.TezinaRezi)) return false;
                            zadaci.Remove(rez);
                            ZadatakPlana deo = Iseci(zadaci, voz, i1, j1, voz.MasaT + x.MasaT, duzina);
                            deo.Lokomotive.Add(new LokNaZadatku { LokomotivaID = lok, Uloga = UlogaLok.PreveziSe });
                            deo.MasaT += x.MasaT;
                            deo.DuzinaM = duzina;
                            return true;
                        })) continue;
                        promena = bilo = true;
                        break;
                    }
                    if (promena) break;
                }
            }
            return bilo;
        }

        // Teži voz bi išao sporije nego što je planirano.
        private bool Usporava(ZadatakPlana voz, decimal masa)
        {
            List<SerijaLok> s = voz.Vucne.Select(l => lokomotive.First(q => q.ID == l).Serija).ToList();
            MasaNaRuti m = Masa(voz.Deonice, s[0], s.Count > 1 ? s[1] : null, masa);
            return m.Minuta != null && m.Minuta.Sum() > voz.TrajanjeMin + 1;
        }

        // Kasniji polazak zadatka i svega što od njega zavisi (iste lokomotive, ista kola). Ništa se ne menja ako bi to pomerilo ručni zadatak,
        // sam voz koji nosi lokomotivu, prugu u vreme zatvora ili polazak posle kraja plana, ili ako bi kašnjenje koštalo više od „cena“.
        // Prevoz koji je na vreme ne sme zbog ovoga da zakasni na ETA/ETD; bez vremena (ili kad vreme već ne drži) pomera se najviše MAX_CEKANJE_H od spremnosti kola.
        private bool Pomeri(List<ZadatakPlana> zadaci, ZadatakPlana rez, ZadatakPlana prvi, DateTime novi, ZadatakPlana voz, double cena, bool proba = false)
        {
            var polasci = new Dictionary<ZadatakPlana, DateTime> { { prvi, novi } };
            var red = new Queue<ZadatakPlana>();
            red.Enqueue(prvi);
            double sati = 0;
            while (red.Count > 0)
            {
                ZadatakPlana z = red.Dequeue();
                TimeSpan za = polasci[z] - z.Polazak;
                if (z == voz || z.Fiksan || polasci[z] >= kraj || polasci.Count > 12 || mreza.KrozZatvor(z, za) || polasci[z] > NajkasnijiPolazak(z)) return false;
                if (z.Lokomotive.Any(l => Zauzeta(new StanjeLok { L = lokomotive.First(q => q.ID == l.LokomotivaID) }, polasci[z], z.Dolazak + za))) return false;
                if (z.Vrsta == VrstaZadatka.Prevoz) sati += za.TotalHours;
                if (z.Krajnji && zadaci.Any(q => q.Vrsta == VrstaZadatka.Prevoz && q.Poslovi.Any(a => a.Grupa == 2 && z.Poslovi.Any(b => b.Grupa == 1 && b.JobID == a.JobID && b.Izvor == a.Izvor)))) return false;
                foreach (ZadatakPlana q in zadaci.Where(q => q != z && q != rez && q.Polazak >= z.Polazak))
                {
                    DateTime? od = null;
                    foreach (LokNaZadatku l in z.Lokomotive.Where(l => q.Uloga(l.LokomotivaID) != null)) { DateTime t = z.SlobodnaOd(l.LokomotivaID) + za; if (!od.HasValue || t > od.Value) od = t; }
                    if (q.Poslovi.Any(a => z.Poslovi.Any(b => a.Kljuc == b.Kljuc && a.Deo == b.Deo)) && (!od.HasValue || z.Dolazak + za > od.Value)) od = z.Dolazak + za;
                    DateTime tek;
                    if (!od.HasValue || od.Value <= (polasci.TryGetValue(q, out tek) ? tek : q.Polazak)) continue;
                    polasci[q] = od.Value;
                    red.Enqueue(q);
                }
            }
            if (sati * p.TezinaKasnjenje >= cena) return false;
            if (proba) return true;
            foreach (KeyValuePair<ZadatakPlana, DateTime> x in polasci) { TimeSpan za = x.Value - x.Key.Polazak; x.Key.Polazak += za; x.Key.Dolazak += za; }
            return true;
        }

        private DateTime NajkasnijiPolazak(ZadatakPlana z)
        {
            if (z.Vrsta != VrstaZadatka.Prevoz) return DateTime.MaxValue;
            DateTime rok = DateTime.MaxValue;
            foreach (JobNaZadatku j in z.Poslovi)
            {
                PrevozPosla x = prevozi.FirstOrDefault(q => q.Kljuc == j.Kljuc);
                if (x == null) continue;
                DateTime t = x.Merodavno.HasValue && x.Merodavno.Value >= z.Polazak ? x.Merodavno.Value : (z.KolaOd ?? z.Polazak).AddHours(p.MaxCekanjeH);
                if (t < rok) rok = t;
            }
            return rok > z.Polazak ? rok : z.Polazak;
        }

        private bool Odgovara(DeoPuta d, decimal? masa, decimal? duzina)
        {
            TrasaZaRutu t = d.TrasaID.HasValue ? mreza.Trasa(d.TrasaID.Value) : null;
            return t == null || ((!t.MaxMasaT.HasValue || !masa.HasValue || masa <= t.MaxMasaT) && (!t.MaxDuzinaM.HasValue || !duzina.HasValue || duzina <= t.MaxDuzinaM));
        }

        // Voz se deli na delove pre, sa i posle prevoza lokomotive; vraća srednji deo. Masa i dužina su za srednji deo, pa se i njegove trase biraju po njima.
        private ZadatakPlana Iseci(List<ZadatakPlana> zadaci, ZadatakPlana voz, int i, int j, decimal? masa, decimal? duzina)
        {
            int n = voz.Deonice.Count;
            if (i == 0 && j == n) return voz;
            List<KeyValuePair<int, DateTime>> pr = voz.Prolasci();
            zadaci.Remove(voz);
            ZadatakPlana srednji = null;
            var delovi = new List<ZadatakPlana>();
            foreach (Tuple<int, int> g in new[] { Tuple.Create(0, i), Tuple.Create(i, j), Tuple.Create(j, n) }.Where(q => q.Item2 > q.Item1))
            {
                ZadatakPlana z = voz.Kopija();
                z.OdID = pr[g.Item1].Key;
                z.DoID = pr[g.Item2].Key;
                z.Polazak = pr[g.Item1].Value;
                z.Dolazak = pr[g.Item2].Value;
                Tuple<List<DeonicaRute>, List<DeoPuta>> isecak = g.Item1 == i ? mreza.IsecakRute(voz.Deonice, i, j, masa, duzina) : mreza.IsecakRute(voz.Deonice, g.Item1, g.Item2, voz.MasaT, voz.DuzinaM);
                z.Deonice = isecak.Item1;
                z.Km = z.Deonice.Sum(d => d.Km);
                z.KmNajkrace = mreza.Km(z.OdID, z.DoID);
                z.ViaID = null;
                z.Delovi = isecak.Item2;
                z.Trajanje = new TrajanjeVoznje { Minuta = z.TrajanjeMin, Nivo = voz.Trajanje.Nivo, Uzoraka = voz.Trajanje.Uzoraka, Izbaceno = voz.Trajanje.Izbaceno, Opis = "srazmerno km: " + voz.Trajanje.Opis };
                z.Krajnji = voz.Krajnji && g.Item2 == n;
                z.PauzaMin = z.Krajnji ? voz.PauzaMin : 0;
                if (g.Item1 > 0) z.KolaOd = z.Polazak;
                if (g.Item1 == i) srednji = z;
                zadaci.Add(z);
                delovi.Add(z);
            }
            mreza.RazdeliZatvor(delovi.ToArray());
            return srednji;
        }

        // Odlazak može u plan kad mu je dolazak isplaniran.
        private bool Moguc(Resenje r, int i) { return grupa1[i] == Slobodna || (grupa1[i] >= 0 && r.Isplaniran[grupa1[i]]); }

        // ---- gotov plan ---------------------------------------------------------------------------------------------------

        // Uzastopni delovi istog voza sa istim lokomotivama su jedna vožnja.
        private static void Spoji(List<ZadatakPlana> zadaci)
        {
            for (int i = 0; i < zadaci.Count; i++)
            {
                ZadatakPlana a = zadaci[i];
                if (a.Vrsta != VrstaZadatka.Prevoz || a.Krajnji || a.Fiksan) continue;
                Func<ZadatakPlana, string> potpis = z => string.Join(",", z.Lokomotive.Select(l => l.LokomotivaID + l.Uloga + l.Vozac)) + "#" + string.Join(",", z.Poslovi.Select(j => j.Kljuc + "/" + j.Deo));
                ZadatakPlana b = zadaci.FirstOrDefault(z => z != a && z.Vrsta == VrstaZadatka.Prevoz && !z.Fiksan && z.OdID == a.DoID && z.Polazak == a.Dolazak && potpis(z) == potpis(a));
                if (b == null) continue;
                a.DoID = b.DoID;
                a.Dolazak = b.Dolazak;
                a.Km += b.Km;
                a.KmNajkrace = null;
                a.Delovi = a.Delovi.ToList();       // lista pripada kešu puteva
                a.Deonice = a.Deonice.Concat(b.Deonice).ToList();
                foreach (DeoPuta d in b.Delovi)
                {
                    DeoPuta pre = a.Delovi.LastOrDefault();
                    if (pre != null && pre.BezTrase && d.BezTrase)
                    {
                        a.Delovi[a.Delovi.Count - 1] = new DeoPuta { OdID = pre.OdID, DoID = d.DoID, Km = pre.Km + d.Km };
                    }
                    else a.Delovi = a.Delovi.Concat(new[] { d }).ToList();
                }
                a.Trajanje = new TrajanjeVoznje { Minuta = a.TrajanjeMin, Nivo = Math.Max(a.Trajanje.Nivo, b.Trajanje.Nivo), Uzoraka = a.Trajanje.Uzoraka + b.Trajanje.Uzoraka, Izbaceno = a.Trajanje.Izbaceno + b.Trajanje.Izbaceno, Opis = a.Trajanje.Opis + " + " + b.Trajanje.Opis };
                a.DozvoljenaT = a.DozvoljenaT.HasValue && b.DozvoljenaT.HasValue ? Math.Min(a.DozvoljenaT.Value, b.DozvoljenaT.Value) : (decimal?)null;
                TmpMreza.SpojiZatvor(a, b);
                a.Krajnji = b.Krajnji;
                a.PauzaMin = b.PauzaMin;
                zadaci.Remove(b);
                i--;
            }
        }

        // Opis mase, upozorenja, vreme za ad hoc zahteve, predlozi manevre i stajanje.
        private void Dopuni(PlanTmp plan, Resenje r)
        {
            foreach (ZadatakPlana z in plan.Zadaci) TmpDopuna.Zadatak(z, plan, u, mreza, moc);
            foreach (ZadatakPlana z in plan.Zadaci.Where(q => q.Vrsta == VrstaZadatka.Rezi && !q.Fiksan && q.OdID != q.DoID)) z.Upozorenja.Add(RazlogRezi(r, z));
            TmpDopuna.Manevre(plan, u, mreza, posada);
            TmpDopuna.Stajanja(plan, u.Parametri);
        }

        // ---- razlog zašto posao nije isplaniran ---------------------------------------------------------------------------

        private List<ProblemPlana> Neisplanirani(Resenje r)
        {
            var l = new List<ProblemPlana>();
            foreach (PrevozPosla x in u.Prevozi)
            {
                int i = prevozi.IndexOf(x);
                if (i >= 0 && r.Isplaniran[i]) continue;
                string razlog, opis;
                int? lok = null;
                if (i < 0)
                {
                    bool izostavljen = u.Izuzet(x);
                    razlog = izostavljen ? RazlogNeisplaniranog.Izostavljen : x.Nedostaje.Count == 0 ? RazlogNeisplaniranog.ProveritiMasu : RazlogNeisplaniranog.Podaci;
                    opis = izostavljen ? "Korisnik je izostavio posao ili uklonio zadatak." : x.Nedostaje.Count == 0 ? x.Provera : "Nedostaje: " + string.Join(", ", x.Nedostaje) + ".";
                }
                else if (!CekaMasinovodju(i, r, out razlog, out opis, out lok)) Razlog(i, r, out razlog, out opis);
                l.Add(new ProblemPlana { Vrsta = VrstaProblema.Neisplaniran, Razlog = razlog, LokomotivaID = lok, Izvor = x.Izvor, JobID = x.JobID, Grupa = x.Grupa, Opis = opis });
            }
            return l;
        }


        // Lokomotive koje bi posle svog poslednjeg zadatka mogle da vuku voz, od najbolje, sa vožnjama do kola i sa kolima.
        private List<Tuple<double, StanjeLok[], List<Noga>>> Kandidati(int i, Resenje r, DateTime sp)
        {
            var t = new StanjeT { T = celi[i], P = i, Mesta = new List<int> { prevozi[i].OdID.Value, prevozi[i].DoID.Value }, Spreman = sp };
            var moze = new List<Tuple<double, StanjeLok[], List<Noga>>>();
            List<StanjeLok> sve = r.Loks.Where(q => !q.SamoFiksni).Select(x => new StanjeLok { I = x.I, SerijaI = x.SerijaI, Kl = x.Kl, L = x.L, St = x.St, T = r.Posada.Slobodna[x.I], VanStanice = x.VanStanice }).ToList();
            List<StanjeLok[]> izbor = sve.Where(l => Moze(Sama(t, l))).Select(l => new[] { l }).ToList();
            // Pretežak za jednu: dve lokomotive koje su najbliže kolima.
            if (izbor.Count == 0)
            {
                List<StanjeLok> blizu = sve.Select(l => new { L = l, Km = mreza.Km(l.St, t.St, l.Kl) }).Where(q => q.Km.HasValue && q.Km.Value <= maxRezi).OrderBy(q => q.Km.Value).ThenBy(q => q.L.I).Select(q => q.L).ToList();
                izbor = blizu.SelectMany((a, k) => blizu.Skip(k + 1).Select(b => new[] { a, b })).Where(q => ParMoze(t, q[0], q[1])).Take(6).ToList();
            }
            foreach (StanjeLok[] l in izbor)
            {
                List<Noga> noge = NogeZa(t, l, l[0].T);
                List<ZadatakPlana> z = Procena(noge);
                if (z == null || !Odgovara(z, l)) continue;
                moze.Add(Tuple.Create((double)z.Where(q => q.Vrsta == VrstaZadatka.Rezi).Sum(q => q.Km) + p.TezinaKasnjenje * (z[z.Count - 1].Polazak - sp).TotalHours, l, noge));
            }
            return moze.OrderBy(q => q.Item1).ThenBy(q => q.Item2[0].I).Take(5).ToList();
        }

        private List<Noga> NogeZa(StanjeT t, StanjeLok[] l, DateTime od)
        {
            var noge = new List<Noga>();
            StanjeLok b = l.Length > 1 ? l[1] : null;
            Opcija o = b == null ? Sama(t, l[0]) : Par(t, l[0], b);
            foreach (StanjeLok q in l) DodajPrilaz(noge, q, t.St, q.T > od ? q.T : od, p.MaxCekanjeH);
            noge.Add(new Noga { Loks = l.Select(q => q.I).ToArray(), Najranije = t.Spreman.Value > od ? t.Spreman.Value : od, CekaH = p.MaxCekanjeH, Napravi = q => Voz(l[0], b, t, o, q) });
            return noge;
        }

        // Voz koji bi neka lokomotiva posle svog poslednjeg zadatka mogla da vuče, samo nema ko da vozi na celom putu.
        private bool CekaMasinovodju(int i, Resenje r, out string razlog, out string opis, out int? lok)
        {
            razlog = opis = null;
            lok = null;
            DateTime? sp = posada == null || !Moguc(r, i) ? null : Spremno(r, i);
            if (!sp.HasValue || sp.Value >= kraj) return false;
            var t = new StanjeT { T = celi[i], P = i, Mesta = new List<int> { prevozi[i].OdID.Value, prevozi[i].DoID.Value }, Spreman = sp };
            foreach (Tuple<double, StanjeLok[], List<Noga>> x in Kandidati(i, r, sp.Value))
            {
                int st;
                DateTime kada;
                string zasto = posada.Zasto(x.Item3, r.Posada, out st, out kada);
                if (zasto == null && !posada.Pokriva) continue;
                if (zasto == null) zasto = "slobodan mašinovođa postoji, a pretraga voz nije uklopila";
                // Lokomotiva može da sačeka i sledeću smenu; tada je razlog najčešće drugi.
                DateTime smena = ljudi.Pocetci.Where(q => q > kada && q < kraj).DefaultIfEmpty(DateTime.MaxValue).Min();
                if (smena < DateTime.MaxValue)
                {
                    int st2;
                    DateTime kada2;
                    List<Noga> kasnije = NogeZa(t, x.Item2, smena);
                    string zasto2 = Procena(kasnije) == null ? null : posada.Zasto(kasnije, r.Posada, out st2, out kada2);
                    if (zasto2 != null && zasto2 != zasto) zasto += "; ni u smeni od " + smena.ToString("dd.MM. HH:mm") + ": " + zasto2;
                }
                lok = x.Item2[0].L.ID;
                razlog = RazlogNeisplaniranog.CekaMasinovodju;
                opis = (x.Item2.Length > 1 ? "Predložene lokomotive " : "Predložena lokomotiva ") + string.Join(" i ", x.Item2.Select(q => q.L.Oznaka + " (st. " + mreza.Naziv(q.St) + ", slobodna od " + q.T.ToString("dd.MM. HH:mm") + ")")) + ". Kola su spremna od " + sp.Value.ToString("dd.MM. HH:mm")
                    + ". Nema mašinovođe od st. " + mreza.Naziv(st) + " u " + kada.ToString("dd.MM. HH:mm") + ": " + zasto + ".";
                return true;
            }
            return false;
        }

        // Šta je za pretežak voz probano: najveća masa sa jednom i sa dve lokomotive, deljenje i predaja, i deonica koja ograničava.
        private string Probano(int i)
        {
            Teret t = celi[i];
            int od = prevozi[i].OdID.Value, doS = prevozi[i].DoID.Value;
            var jedna = serije.Select(s => new { S = new[] { s }, O = OpcijaZa(t, od, doS, s, null) }).Where(q => q.O.Put != null && q.O.Dozvoljena.HasValue).OrderByDescending(q => q.O.Dozvoljena).FirstOrDefault();
            var dve = Parovi().Select(q => new { S = new[] { q.Key, q.Value }, O = OpcijaZa(t, od, doS, q.Key, q.Value) }).Where(q => q.O.Put != null && q.O.Dozvoljena.HasValue).OrderByDescending(q => q.O.Dozvoljena).FirstOrDefault();
            int delova = Podele(i, false).Concat(Prelom(i).HasValue ? Podele(i, true) : new List<List<Teret>>()).Select(q => q.Count).DefaultIfEmpty(0).Min();
            return "Probano: jedna lokomotiva " + (jedna == null ? "– nema podatka" : "do " + jedna.O.Dozvoljena.Value.ToString("0") + " t (serija " + jedna.S[0].Oznaka + ")")
                + "; dve " + (dve == null ? "– nema para" : "do " + dve.O.Dozvoljena.Value.ToString("0") + " t (" + dve.S[0].Oznaka + " + " + dve.S[1].Oznaka + ")")
                + "; deljenje " + (delova == 0 ? "ni u " + NajviseDelova + " delova" : "na najmanje " + delova + " dela") + "; predaja " + (Prelom(i).HasValue ? "u st. " + mreza.Naziv(Prelom(i).Value) : "nema mesta na putu") + "."
                + (jedna == null ? "" : " " + moc.Opis(jedna.S, Masa(jedna.O.Put.Deonice, jedna.S[0], null, t.Bruto), t.Bruto));
        }

        private void Razlog(int i, Resenje r, out string razlog, out string opis)
        {
            PrevozPosla x = prevozi[i];
            Teret t = celi[i];
            ZadatakPlana delimicno = r.Zadaci.Where(z => z.Poslovi.Any(j => j.Kljuc == x.Kljuc)).OrderByDescending(z => z.Dolazak).FirstOrDefault();
            if (grupa1[i] == Blokirana)
            {
                razlog = RazlogNeisplaniranog.Podaci;
                opis = "Čeka grupu 1 istog posla, kojoj nedostaju podaci.";
                return;
            }
            if (grupa1[i] >= 0)
            {
                razlog = RazlogNeisplaniranog.Van24;
                opis = "Čeka grupu 1 istog posla, koja nije isplanirana.";
                if (!r.Isplaniran[grupa1[i]]) return;
                DateTime sp = Spremno(r, i).Value;
                opis = "Kola stižu grupom 1, a spremna su tek " + sp.ToString("dd.MM. HH:mm") + (x.ETD.HasValue ? " (ETD " + x.ETD.Value.ToString("dd.MM. HH:mm") + ")." : ".");
                if (sp >= kraj) return;
            }
            if ((x.RaspolozivOd ?? u.Sada) >= kraj)
            {
                razlog = RazlogNeisplaniranog.Van24;
                opis = "Kola su u stanici tek od " + x.RaspolozivOd.Value.ToString("dd.MM. HH:mm") + ".";
                return;
            }
            var o = serije.Select(s => new { S = s, O = OpcijaZa(t, x.OdID.Value, x.DoID.Value, s, null) }).ToList();
            var saPutem = o.Where(q => q.O.Put != null).ToList();
            if (saPutem.Count == 0)
            {
                bool dizel = mreza.Voz(x.OdID.Value, x.DoID.Value, new KlasaVoza(), null, null).Count > 0;
                razlog = dizel ? RazlogNeisplaniranog.Mreza : RazlogNeisplaniranog.Put;
                opis = dizel ? "Put postoji, ali ne pod kontaktnom mrežom ili ne za osovinsko opterećenje lokomotiva u planu." : "Između " + mreza.Naziv(x.OdID.Value) + " i " + mreza.Naziv(x.DoID.Value) + " nema puta po mreži.";
                return;
            }
            var mogu = saPutem.Where(q => q.O.Moze).ToList();
            // Put je zatvoren telegramom, a obilaska za ovu masu nema.
            DateTime spreman = x.RaspolozivOd.HasValue && x.RaspolozivOd.Value > u.Sada ? x.RaspolozivOd.Value : u.Sada;
            if (saPutem.All(q => { DateTime kad = spreman; return mreza.UzZatvore(q.O.Put, q.O.Kl, false, t.Bruto, Duzina(t, q.S, null), ref kad, put => SaMasom(put, q.S, null, t.Bruto), mogu.Count > 0 ? q.O : null) == null; }))
            {
                razlog = RazlogNeisplaniranog.Zatvor;
                opis = "Put " + mreza.Naziv(x.OdID.Value) + " – " + mreza.Naziv(x.DoID.Value) + " je zatvoren i narednih 12 h (" + mreza.OpisZatvora(saPutem[0].O.Put, spreman) + "), a obilaska nema.";
                return;
            }
            if (mogu.Count == 0)
            {
                List<KeyValuePair<bool, int>> n = Nacini(i);
                if (n.Count == 0) { razlog = RazlogNeisplaniranog.Masa; opis = "Voz od " + t.Bruto.ToString("0") + " t je pretežak. " + Probano(i); return; }
                KeyValuePair<bool, int> k = n[0];
                List<Teret> delovi = TeretiZa(i, k.Key, k.Value);
                razlog = RazlogNeisplaniranog.Lokomotiva;
                opis = "Voz od " + t.Bruto.ToString("0") + " t može " + (k.Value == 1 ? "sa jednom lokomotivom" : k.Value == 2 ? "sa dve lokomotive" : "u " + delovi.Count + " dela (" + string.Join(" + ", delovi.Select(q => q.BrojKola + " kola " + q.Bruto.ToString("0") + " t")) + ")")
                    + (k.Key ? ", uz promenu lokomotive u st. " + mreza.Naziv(Prelom(i).Value) : "") + ", ali su odgovarajuće lokomotive (" + string.Join(", ", serije.Where(q => delovi.Any(d => Segmenti(i, k.Key).Any(w => Moze(OpcijaZa(d, w.Key, w.Value, q, null)) || (k.Value > 1 && serije.Any(e => Moze(OpcijaZa(d, w.Key, w.Value, q, e))))))).Select(q => q.Oznaka))
                    + ") u periodu zauzete, predaleko, ne stižu na vreme ili za njih nema mašinovođa. " + Probano(i);
                return;
            }
            var serijeMogu = new HashSet<int>((mogu.Count > 0 ? mogu : saPutem).Select(q => q.S.ID));
            var blizu = lokomotive.Where(l => l.UPlanu && serijeMogu.Contains(l.Serija.ID)).Select(l => new { L = l, Km = mreza.Km(l.StanicaID.Value, x.OdID.Value, KlasaVoza.Za(l.Serija)) }).Where(q => q.Km.HasValue).OrderBy(q => q.Km).ToList();
            var krajevi = r.Zadaci.Where(z => z.Voznja).SelectMany(z => z.Vucne.Select(l => new { L = lokomotive.First(q => q.ID == l), z.DoID })).Where(q => serijeMogu.Contains(q.L.Serija.ID))
                .Select(q => mreza.Km(q.DoID, x.OdID.Value, KlasaVoza.Za(q.L.Serija))).Where(q => q.HasValue).ToList();
            if (blizu.Count == 0) { razlog = RazlogNeisplaniranog.Mreza; opis = "Nijedna odgovarajuća lokomotiva ne može po mreži da stigne do stanice " + mreza.Naziv(x.OdID.Value) + "."; return; }
            if (blizu[0].Km > maxRezi && !krajevi.Any(q => q <= maxRezi))
            {
                razlog = RazlogNeisplaniranog.Rezi;
                opis = "Najbliža odgovarajuća lokomotiva " + blizu[0].L.Oznaka + " je " + blizu[0].Km.Value.ToString("0") + " km daleko (najviše " + maxRezi.ToString("0") + " km).";
                return;
            }
            razlog = RazlogNeisplaniranog.Lokomotiva;
            opis = (delimicno != null && delimicno.Poslovi.First(j => j.Kljuc == x.Kljuc).Delova > 1 ? "Voz se deli, a za sve delove nema lokomotive. " : delimicno != null ? "Kola stižu samo do st. " + mreza.Naziv(delimicno.DoID) + ", a dalje nema slobodne lokomotive. " : "") + "Odgovarajuće serije: " + string.Join(", ", (mogu.Count > 0 ? mogu : saPutem).Select(q => q.S.Oznaka).Distinct())
                + "; najbliža " + blizu[0].L.Oznaka + " (" + blizu[0].Km.Value.ToString("0") + " km) i ostale rade druge poslove ili ne stižu u periodu.";
        }
    }
}
