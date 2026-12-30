using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace Saobracaj.Planiranje.TmpPlan
{
    // Celobrojni model: najmanja cena, svaki red između donje i gornje granice. Sve promenljive su od 0 do 1.
    internal sealed class ModelIzbora
    {
        internal readonly List<double> Cena = new List<double>();
        internal readonly List<bool> Ceo = new List<bool>();
        internal readonly List<double> Od = new List<double>(), Do = new List<double>();
        internal readonly List<List<KeyValuePair<int, double>>> Redovi = new List<List<KeyValuePair<int, double>>>();

        internal int Promenljiva(double cena, bool ceo) { Cena.Add(cena); Ceo.Add(ceo); return Cena.Count - 1; }
        internal void Red(double od, double doV, IEnumerable<KeyValuePair<int, double>> clanovi) { Od.Add(od); Do.Add(doV); Redovi.Add(clanovi.ToList()); }
    }

    // Rešavač HiGHS 1.16.1 (NuGet Highs.Native, licenca MIT, highs.dll win-x86 uz program). Kad ga nema na računaru, Resi vraća null i Greska kaže zašto.
    internal static class TmpHighs
    {
        private const string Dll = "highs.dll";
        private const int PoRedovima = 2, Optimalno = 7;

        internal const string NemaDll = "na računaru nema highs.dll";
        internal static bool BezDll;     // samo za testove: kao da biblioteke nema

        internal static string Resi(ModelIzbora m, out double[] x) { return Resi(m, 20, out x); }

        // Vraća razlog zbog kog nema rešenja, ili null. Broj čvorova je ograničen da isti ulaz da isto rešenje; vreme je samo osigurač.
        internal static string Resi(ModelIzbora m, double sekundi, out double[] x)
        {
            x = null;
            if (BezDll) return NemaDll;
            IntPtr h = IntPtr.Zero;
            try
            {
                h = Highs_create();
                if (h == IntPtr.Zero) return "rešavač nije pokrenut";
                Highs_setBoolOptionValue(h, "output_flag", 0);
                Highs_setIntOptionValue(h, "threads", 1);
                Highs_setIntOptionValue(h, "random_seed", 0);
                Highs_setIntOptionValue(h, "mip_max_nodes", 2000);
                Highs_setDoubleOptionValue(h, "mip_rel_gap", 0);
                Highs_setDoubleOptionValue(h, "mip_abs_gap", 0.5);
                Highs_setDoubleOptionValue(h, "time_limit", sekundi);
                int n = m.Cena.Count, r = m.Redovi.Count;
                var pocetak = new int[r + 1];
                for (int i = 0; i < r; i++) pocetak[i + 1] = pocetak[i] + m.Redovi[i].Count;
                int[] kolona = m.Redovi.SelectMany(q => q).Select(q => q.Key).ToArray();
                double[] vrednost = m.Redovi.SelectMany(q => q).Select(q => q.Value).ToArray();
                if (Highs_passMip(h, n, r, kolona.Length, PoRedovima, 1, 0, m.Cena.ToArray(), new double[n], Enumerable.Repeat(1.0, n).ToArray(), m.Od.ToArray(), m.Do.ToArray(), pocetak, kolona, vrednost, m.Ceo.Select(q => q ? 1 : 0).ToArray()) < 0) return "model nije prihvaćen";
                if (Highs_run(h) < 0) return "račun nije uspeo";
                if (Highs_getModelStatus(h) != Optimalno) return "nije nađeno najbolje rešenje u granici računa";
                x = new double[n];
                Highs_getSolution(h, x, new double[n], new double[r], new double[r]);
                return null;
            }
            catch (DllNotFoundException) { return NemaDll; }
            catch (EntryPointNotFoundException) { return "highs.dll nije odgovarajuća verzija"; }
            catch (BadImageFormatException) { return "highs.dll nije 32-bitna"; }
            finally { if (h != IntPtr.Zero) Highs_destroy(h); }
        }

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr Highs_create();
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern void Highs_destroy(IntPtr h);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern int Highs_run(IntPtr h);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern int Highs_getModelStatus(IntPtr h);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)] private static extern int Highs_setBoolOptionValue(IntPtr h, string opcija, int v);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)] private static extern int Highs_setIntOptionValue(IntPtr h, string opcija, int v);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)] private static extern int Highs_setDoubleOptionValue(IntPtr h, string opcija, double v);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern int Highs_getSolution(IntPtr h, [Out] double[] x, [Out] double[] dx, [Out] double[] r, [Out] double[] dr);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        private static extern int Highs_passMip(IntPtr h, int kolona, int redova, int clanova, int oblik, int smer, double pomak, double[] cena, double[] donja, double[] gornja, double[] redOd, double[] redDo, int[] pocetak, int[] indeks, double[] vrednost, int[] ceo);
    }
}
