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
            internal bool Procena;
        }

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
            putevi[Kljuc(od, doS)] = new Put { Km = (float)km, Min = (float)(min / faktor * guzva), MinGrad = (float)(minGrad / faktor) };
        }

        private bool Nadji(int od, int doS, out Put x)
        {
            if (putevi.TryGetValue(Kljuc(od, doS), out x)) return true;
            double[] a, b;
            if (!koordinate.TryGetValue(od, out a) || !koordinate.TryGetValue(doS, out b)) return false;
            double km = GpsLokacije.KmVazdusno(a[0], a[1], b[0], b[1]) * ProcenaFaktor;
            x = new Put { Km = (float)km, Min = (float)(km / ProcenaKmh * 60 * guzva), Procena = true };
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
