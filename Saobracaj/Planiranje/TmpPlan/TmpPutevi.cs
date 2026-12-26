using System;
using System.Collections.Generic;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.TmpPlan
{
    // Put automobilom između stanica (dorada v4, odeljak 2.4): matrica iz planiranje.tmpPlanPutAuto, izračunata iz OpenStreetMap-a van aplikacije.
    // Minuti u matrici su pri dozvoljenoj brzini; ovde se dodaju faktor brzine, gužva i vreme za polazak i parkiranje.
    internal sealed class PuteviAuta
    {
        internal const double PolazakMin = 5, ProcenaFaktor = 1.3, ProcenaKmh = 60;

        private struct Put
        {
            internal float Km, Min, MinGrad;    // Min i MinGrad već sa faktorom brzine i stalnom gužvom
            internal bool Ima, Procena;
        }

        // Pretraga traži puteve milionima puta, pa se rečnik pri prvom čitanju prepisuje u tabelu po rednom broju stanice.
        private sealed class Tabela
        {
            internal int[] Indeks;
            internal Put[] P;
            internal decimal[] Km;
            internal int N;
        }

        private volatile Tabela tabela;
        private readonly object brava = new object();

        private readonly Dictionary<long, Put> putevi = new Dictionary<long, Put>();
        private readonly Dictionary<int, double[]> koordinate;
        private readonly double faktor, guzva, spic;

        internal PuteviAuta(TmpParametri p, Dictionary<int, double[]> koordinateStanica)
        {
            koordinate = koordinateStanica ?? new Dictionary<int, double[]>();
            faktor = p.AutoFaktorBrzine;
            guzva = 1 + p.AutoGuzvaPct / 100;
            spic = p.AutoGuzvaSpicPct / 100;
        }

        private static long Kljuc(int od, int doS) { return ((long)od << 32) | (uint)doS; }

        internal int Parova { get { return putevi.Count; } }
        internal Dictionary<int, double[]> Koordinate { get { return koordinate; } }

        internal void Dodaj(int od, int doS, double km, double min, double minGrad)
        {
            tabela = null;
            putevi[Kljuc(od, doS)] = new Put { Ima = true, Km = (float)km, Min = (float)(min / faktor * guzva), MinGrad = (float)(minGrad / faktor) };
        }

        private Tabela Napravi()
        {
            lock (brava)
            {
                if (tabela != null) return tabela;
                var st = new SortedSet<int>(koordinate.Keys);
                foreach (long k in putevi.Keys) { st.Add((int)(k >> 32)); st.Add((int)(uint)k); }
                st.RemoveWhere(s => s < 0);
                var t = new Tabela { N = st.Count, Indeks = new int[st.Count == 0 ? 0 : st.Max + 1] };
                for (int i = 0; i < t.Indeks.Length; i++) t.Indeks[i] = -1;
                int n = 0;
                foreach (int s in st) t.Indeks[s] = n++;
                t.P = new Put[n * n];
                t.Km = new decimal[n * n];
                foreach (int a in st)
                    foreach (int b in st)
                    {
                        int i = t.Indeks[a] * n + t.Indeks[b];
                        Put x;
                        if (a == b || !Izracunaj(a, b, out x)) continue;
                        t.P[i] = x;
                        t.Km[i] = Math.Round((decimal)x.Km, 1);
                    }
                return tabela = t;
            }
        }

        private int Mesto(Tabela t, int od, int doS)
        {
            int a = od >= 0 && od < t.Indeks.Length ? t.Indeks[od] : -1, b = doS >= 0 && doS < t.Indeks.Length ? t.Indeks[doS] : -1;
            return a < 0 || b < 0 ? -1 : a * t.N + b;
        }

        private bool Nadji(int od, int doS, out Put x)
        {
            Tabela t = tabela ?? Napravi();
            int i = Mesto(t, od, doS);
            x = i < 0 ? default(Put) : t.P[i];
            return x.Ima;
        }

        // Zaokruženo na 0,1 km, za krugove i rang.
        internal decimal? KmZaokruzeno(int od, int doS)
        {
            if (od == doS) return 0;
            Tabela t = tabela ?? Napravi();
            int i = Mesto(t, od, doS);
            return i < 0 || !t.P[i].Ima ? (decimal?)null : t.Km[i];
        }

        internal double Daljina(int od, int doS)
        {
            Tabela t = tabela ?? Napravi();
            int i = Mesto(t, od, doS);
            return i < 0 || !t.P[i].Ima ? double.MaxValue : Math.Round((double)t.P[i].Km, 1);
        }

        private bool Izracunaj(int od, int doS, out Put x)
        {
            if (putevi.TryGetValue(Kljuc(od, doS), out x)) return true;
            double[] a, b;
            if (!koordinate.TryGetValue(od, out a) || !koordinate.TryGetValue(doS, out b)) return false;
            double km = GpsLokacije.KmVazdusno(a[0], a[1], b[0], b[1]) * ProcenaFaktor;
            x = new Put { Ima = true, Km = (float)km, Min = (float)(km / ProcenaKmh * 60 * guzva), Procena = true };
            return true;
        }

        internal double? Km(int od, int doS) { Put x; return od == doS ? 0 : Nadji(od, doS, out x) ? x.Km : (double?)null; }

        internal bool Procena(int od, int doS) { Put x; return od != doS && Nadji(od, doS, out x) && x.Procena; }

        // Radnim danom 07–09 i 15–18.
        private static bool Spic(DateTime od, DateTime doV)
        {
            for (DateTime d = od.Date; d <= doV; d = d.AddDays(1))
                if (d.DayOfWeek != DayOfWeek.Saturday && d.DayOfWeek != DayOfWeek.Sunday && ((od < d.AddHours(9) && doV > d.AddHours(7)) || (od < d.AddHours(18) && doV > d.AddHours(15)))) return true;
            return false;
        }

        private double Minuta(Put x, bool uSpicu) { return Math.Ceiling(x.Min + (uSpicu ? x.MinGrad * spic : 0) - 0.001) + PolazakMin; }

        internal DateTime Stize(int od, int doS, DateTime polazak)
        {
            Put x;
            if (od == doS) return polazak;
            if (polazak == DateTime.MaxValue || !Nadji(od, doS, out x)) return DateTime.MaxValue;
            DateTime t = polazak.AddMinutes(Minuta(x, false));
            return x.MinGrad > 0 && Spic(polazak, t) ? polazak.AddMinutes(Minuta(x, true)) : t;
        }

        // Najkasniji polazak kojim se stiže do roka.
        internal DateTime Krece(int od, int doS, DateTime rok)
        {
            Put x;
            if (od == doS) return rok;
            if (!Nadji(od, doS, out x)) return DateTime.MinValue;
            DateTime t = rok.AddMinutes(-Minuta(x, false));
            return Stize(od, doS, t) <= rok ? t : rok.AddMinutes(-Minuta(x, true));
        }
    }
}
