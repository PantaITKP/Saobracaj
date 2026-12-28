using System;
using System.Collections.Generic;
using System.Linq;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.TmpPlan
{
    // Pravac grafikona pruge: stanice redom, sa kilometrima od prve.
    internal sealed class PravacPruge
    {
        internal readonly List<int> Stanice = new List<int>();
        internal readonly List<double> Km = new List<double>();
        internal readonly List<int> Veze = new List<int>();         // veza i je između stanica i i i+1
        internal int Vozova;
        internal double VozKm;
        internal double Duzina { get { return Km.Count == 0 ? 0 : Km[Km.Count - 1]; } }
    }

    internal sealed class TackaVoza
    {
        internal DateTime Vreme;
        internal double Km;
    }

    // Neprekidan deo jedne vožnje na pravcu.
    internal sealed class LinijaVoza
    {
        internal ZadatakPlana Zadatak;
        internal bool Rezi;
        internal List<TackaVoza> Tacke = new List<TackaVoza>();
        internal List<int> Veze = new List<int>();                  // redni broj veze pravca, jedan manje od tačaka
    }

    internal sealed class SusretVozova
    {
        internal DateTime Vreme;
        internal double Km;
        internal bool Sustizanje;           // isti smer
        internal bool Proveriti;            // van stanice, a pruga nema drugi kolosek
        internal bool? Dvokolosecna;
        internal bool UStanici;
        internal ZadatakPlana A, B;
    }

    internal sealed class ZatvorNaPravcu
    {
        internal double KmOd, KmDo;
        internal DateTime Od, Do;
        internal bool Ceo;
        internal string Opis;
    }

    // Zatvor jedne deonice u jednom neprekidnom vremenu.
    internal sealed class ZatvorUVremenu
    {
        internal int VezaID;
        internal bool Ceo;
        internal DateTime Od, Do;
        internal string Opis;
    }

    // Grafikon pruge (dorada v6, 3.5): pravci iz ruta plana, linije vozova i njihovi susreti. Bez baze i ekrana; planer ukrštanja ne računa.
    internal static class TmpGrafikonPruge
    {
        internal const double UStaniciKm = 1;

        // Svaka različita ruta plana, bez onih koje su deo duže; najviše voz-kilometara prvo.
        internal static List<PravacPruge> Pravci(PlanTmp plan)
        {
            List<ZadatakPlana> voznje = plan.Zadaci.Where(z => z.Voznja && z.Deonice.Count > 0).ToList();
            var sve = new List<PravacPruge>();
            var skupovi = new List<HashSet<int>>();
            foreach (ZadatakPlana z in voznje.OrderByDescending(q => q.Deonice.Sum(d => d.Km)))
            {
                if (skupovi.Any(s => z.Deonice.All(d => s.Contains(d.VezaID)))) continue;
                PravacPruge p = Od(z.Deonice);
                sve.Add(p);
                skupovi.Add(new HashSet<int>(p.Veze));
            }
            for (int i = 0; i < sve.Count; i++)
                foreach (ZadatakPlana z in voznje)
                {
                    double km = z.Deonice.Where(d => skupovi[i].Contains(d.VezaID)).Sum(d => (double)d.Km);
                    if (km <= 0) continue;
                    sve[i].Vozova++;
                    sve[i].VozKm += km;
                }
            return sve.OrderByDescending(p => p.VozKm).ThenByDescending(p => p.Vozova).ToList();
        }

        // Ruta koja se vraća kroz istu stanicu (promena smera) ide do prvog ponavljanja: na grafikonu stanica ima samo jedno mesto.
        private static PravacPruge Od(List<DeonicaRute> deonice)
        {
            var p = new PravacPruge();
            p.Stanice.Add(deonice[0].OdID);
            p.Km.Add(0);
            foreach (DeonicaRute d in deonice)
            {
                if (p.Stanice.Contains(d.DoID)) break;
                Dodaj(p, d.DoID, d.VezaID, (double)d.Km);
            }
            return p;
        }

        private static void Dodaj(PravacPruge p, int stanica, int veza, double km)
        {
            p.Stanice.Add(stanica);
            p.Veze.Add(veza);
            p.Km.Add(p.Duzina + Math.Max(km, 0.05));
        }

        // Najkraći put kroz mrežu za ručno zadat pravac; null = nema puta.
        internal static PravacPruge Put(IEnumerable<VezaMreze> mreza, int od, int doS)
        {
            if (od == doS) return null;
            var susedi = new Dictionary<int, List<VezaMreze>>();
            foreach (VezaMreze v in mreza)
                foreach (int s in new[] { v.A, v.B })
                {
                    List<VezaMreze> l;
                    if (!susedi.TryGetValue(s, out l)) susedi[s] = l = new List<VezaMreze>();
                    l.Add(v);
                }
            var km = new Dictionary<int, decimal> { { od, 0 } };
            var preko = new Dictionary<int, VezaMreze>();
            var gotove = new HashSet<int>();
            var red = new SortedSet<ValueTuple<decimal, int>> { ValueTuple.Create(0m, od) };
            while (red.Count > 0)
            {
                ValueTuple<decimal, int> x = red.Min;
                red.Remove(x);
                if (x.Item2 == doS) break;
                List<VezaMreze> l;
                if (!gotove.Add(x.Item2) || !susedi.TryGetValue(x.Item2, out l)) continue;
                foreach (VezaMreze v in l)
                {
                    int n = v.A == x.Item2 ? v.B : v.A;
                    decimal novo = x.Item1 + v.Km, staro;
                    if (gotove.Contains(n) || km.TryGetValue(n, out staro) && staro <= novo) continue;
                    km[n] = novo;
                    preko[n] = v;
                    red.Add(ValueTuple.Create(novo, n));
                }
            }
            if (!preko.ContainsKey(doS)) return null;
            var put = new List<VezaMreze>();
            for (int s = doS; s != od; ) { VezaMreze v = preko[s]; put.Add(v); s = v.A == s ? v.B : v.A; }
            put.Reverse();
            var p = new PravacPruge();
            p.Stanice.Add(od);
            p.Km.Add(0);
            int tu = od;
            foreach (VezaMreze v in put) { tu = v.A == tu ? v.B : v.A; Dodaj(p, tu, v.ID, (double)v.Km); }
            return p;
        }

        internal static List<LinijaVoza> Linije(TmpStanje s, PravacPruge p)
        {
            var mesto = new Dictionary<int, int>();
            for (int i = 0; i < p.Veze.Count; i++) mesto[p.Veze[i]] = i;
            var l = new List<LinijaVoza>();
            foreach (ZadatakPlana z in s.Plan.Zadaci.Where(q => q.Voznja))
            {
                DateTime[] t = s.Prolazi(z);
                LinijaVoza x = null;
                for (int i = 0; i < z.Deonice.Count; i++)
                {
                    DeonicaRute d = z.Deonice[i];
                    int v;
                    if (!mesto.TryGetValue(d.VezaID, out v)) { x = null; continue; }
                    bool napred = p.Stanice[v] == d.OdID;
                    if (x == null)
                    {
                        l.Add(x = new LinijaVoza { Zadatak = z, Rezi = z.Vrsta == VrstaZadatka.Rezi });
                        x.Tacke.Add(new TackaVoza { Vreme = t[i], Km = p.Km[napred ? v : v + 1] });
                    }
                    x.Tacke.Add(new TackaVoza { Vreme = t[i + 1], Km = p.Km[napred ? v + 1 : v] });
                    x.Veze.Add(v);
                }
            }
            return l;
        }

        // Dva voza na istoj deonici u isto vreme i na istom kilometru.
        internal static List<SusretVozova> Susreti(List<LinijaVoza> linije, PravacPruge p, Func<int, bool> stajanje, Func<int, bool?> dvokolosecna)
        {
            double[] stanice = Enumerable.Range(0, p.Stanice.Count).Where(i => stajanje(p.Stanice[i])).Select(i => p.Km[i]).ToArray();
            var l = new List<SusretVozova>();
            for (int a = 0; a < linije.Count; a++)
                for (int b = a + 1; b < linije.Count; b++)
                {
                    LinijaVoza x = linije[a], y = linije[b];
                    if (x.Zadatak == y.Zadatak || x.Tacke[0].Vreme >= y.Tacke[y.Tacke.Count - 1].Vreme || y.Tacke[0].Vreme >= x.Tacke[x.Tacke.Count - 1].Vreme) continue;
                    for (int i = 0; i < x.Veze.Count; i++)
                        for (int j = 0; j < y.Veze.Count; j++)
                        {
                            if (x.Veze[i] != y.Veze[j]) continue;
                            SusretVozova s = Susret(x.Tacke[i], x.Tacke[i + 1], y.Tacke[j], y.Tacke[j + 1]);
                            if (s == null) continue;
                            s.A = x.Zadatak;
                            s.B = y.Zadatak;
                            s.Dvokolosecna = dvokolosecna(p.Veze[x.Veze[i]]);
                            s.UStanici = stanice.Any(k => Math.Abs(k - s.Km) <= UStaniciKm);
                            // Sustizanje van stanice nije moguće ni na dva koloseka, jer oba voza idu istim.
                            s.Proveriti = !s.UStanici && (s.Sustizanje || s.Dvokolosecna == false);
                            l.Add(s);
                        }
                }
            return l.OrderBy(q => q.Vreme).ToList();
        }

        private static SusretVozova Susret(TackaVoza a1, TackaVoza a2, TackaVoza b1, TackaVoza b2)
        {
            DateTime od = a1.Vreme > b1.Vreme ? a1.Vreme : b1.Vreme, doV = a2.Vreme < b2.Vreme ? a2.Vreme : b2.Vreme;
            if (od >= doV) return null;
            double r1 = Km(a1, a2, od) - Km(b1, b2, od), r2 = Km(a1, a2, doV) - Km(b1, b2, doV);
            // Dodir samo na kraju deonice (jedan voz stiže kad drugi polazi) je susret u stanici, a ne ukrštanje na pruzi.
            if (r1 * r2 >= 0) return null;
            DateTime t = od.AddSeconds((doV - od).TotalSeconds * r1 / (r1 - r2));
            return new SusretVozova { Vreme = t, Km = Km(a1, a2, t), Sustizanje = a2.Km > a1.Km == b2.Km > b1.Km };
        }

        private static double Km(TackaVoza a, TackaVoza b, DateTime t)
        {
            double u = (b.Vreme - a.Vreme).TotalSeconds;
            return u <= 0 ? b.Km : a.Km + (b.Km - a.Km) * (t - a.Vreme).TotalSeconds / u;
        }

        // Zatvorene deonice po neprekidnom vremenu u periodu plana.
        internal static List<ZatvorUVremenu> Zatvori(TmpZatvori zatvori, DateTime od, DateTime doV)
        {
            var l = new List<ZatvorUVremenu>();
            var vremena = new Dictionary<int, List<Interval>>();
            foreach (TmpZatvori.ZatvorenaVeza z in zatvori.UPeriodu(od, doV))
            {
                List<Interval> v;
                if (!vremena.TryGetValue(z.Telegram.ID, out v))
                {
                    v = new List<Interval>();
                    for (DateTime dan = od.Date; dan <= doV; dan = dan.AddDays(1))
                        foreach (Interval x in zatvori.NaDan(z.Telegram, dan))
                        {
                            if (x.Do <= od || x.Od >= doV) continue;
                            if (v.Count > 0 && v[v.Count - 1].Do == x.Od) v[v.Count - 1].Do = x.Do; else v.Add(new Interval { Od = x.Od, Do = x.Do });
                        }
                    vremena[z.Telegram.ID] = v;
                }
                l.AddRange(v.Select(x => new ZatvorUVremenu { VezaID = z.VezaID, Ceo = z.Ceo, Opis = z.Opis, Od = x.Od, Do = x.Do }));
            }
            return l;
        }

        internal static List<ZatvorNaPravcu> NaPravcu(IEnumerable<ZatvorUVremenu> zatvori, PravacPruge p)
        {
            return zatvori.Select(z => new { z, i = p.Veze.IndexOf(z.VezaID) }).Where(x => x.i >= 0)
                .Select(x => new ZatvorNaPravcu { KmOd = p.Km[x.i], KmDo = p.Km[x.i + 1], Od = x.z.Od, Do = x.z.Do, Ceo = x.z.Ceo, Opis = x.z.Opis }).ToList();
        }
    }
}
