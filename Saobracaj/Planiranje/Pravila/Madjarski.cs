using System;

namespace Saobracaj.Planiranje.Pravila
{
    // Mađarski algoritam: dodela redova kolonama sa najmanjim zbirom cena (svaki red najviše jednoj koloni, svaka kolona najviše jednom redu).
    // Cena >= Nemoguce znači da veza nije dozvoljena; takav red ostaje bez dodele (-1).
    // Koriste ga lanac lokomotiva (pravilo F) i raspored osoblja po smenama.
    internal static class Madjarski
    {
        internal const double Nemoguce = 1e9;

        // Vraća za svaki red indeks kolone ili -1.
        internal static int[] Resi(double[,] cena)
        {
            int redova = cena.GetLength(0), kolona = cena.GetLength(1);
            var rez = new int[redova];
            for (int i = 0; i < redova; i++) rez[i] = -1;
            if (redova == 0 || kolona == 0) return rez;
            // Algoritam radi za redova <= kolona; inače se rešava transponovana matrica.
            bool transponovano = redova > kolona;
            int n = transponovano ? kolona : redova, m = transponovano ? redova : kolona;
            Func<int, int, double> a = (i, j) => transponovano ? cena[j, i] : cena[i, j];

            var u = new double[n + 1];
            var v = new double[m + 1];
            var p = new int[m + 1];
            var put = new int[m + 1];
            for (int i = 1; i <= n; i++)
            {
                p[0] = i;
                int j0 = 0;
                var minv = new double[m + 1];
                var used = new bool[m + 1];
                for (int j = 0; j <= m; j++) minv[j] = double.PositiveInfinity;
                do
                {
                    used[j0] = true;
                    int i0 = p[j0], j1 = 0;
                    double delta = double.PositiveInfinity;
                    for (int j = 1; j <= m; j++)
                    {
                        if (used[j]) continue;
                        double cur = a(i0 - 1, j - 1) - u[i0] - v[j];
                        if (cur < minv[j]) { minv[j] = cur; put[j] = j0; }
                        if (minv[j] < delta) { delta = minv[j]; j1 = j; }
                    }
                    for (int j = 0; j <= m; j++)
                    {
                        if (used[j]) { u[p[j]] += delta; v[j] -= delta; }
                        else minv[j] -= delta;
                    }
                    j0 = j1;
                } while (p[j0] != 0);
                do
                {
                    int j1 = put[j0];
                    p[j0] = p[j1];
                    j0 = j1;
                } while (j0 != 0);
            }
            for (int j = 1; j <= m; j++)
            {
                if (p[j] == 0) continue;
                int red = transponovano ? j - 1 : p[j] - 1, kol = transponovano ? p[j] - 1 : j - 1;
                if (cena[red, kol] < Nemoguce) rez[red] = kol;
            }
            return rez;
        }
    }
}
