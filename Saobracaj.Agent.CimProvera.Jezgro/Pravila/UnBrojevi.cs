using System.Collections.Generic;
using System.Globalization;

namespace Saobracaj.Agent.CimProvera.Pravila
{
    /// <summary>
    /// v3.8.5 (A1, N150 – UID 5742, zahtev za OM sa UN 1007 umesto 1077): UN brojevi koji se više ne koriste (povučeni ili nikad dodeljeni opasnoj robi u drumskom i
    /// železničkom prevozu). Izvor: javni spiskovi UN brojeva 1001–3600 (29.12.2026); broj van spiska dodeljenih daje samo INTERNO, nikad poruku pošiljaocu.
    /// </summary>
    internal static class UnBrojevi
    {
        private const int Najveci = 3560;
        private const string Povuceni =
            "1004,1007,1014-1015,1019,1031,1034,1042,1047,1054,1059,1068,1074,1084,1101-1103,1115,1118-1119,1124,1132,1137-1138,1142,1151,1168-1169,1174,1200,1205," +
            "1209,1211,1215,1217,1225-1227,1232,1236,1255-1258,1260,1269-1271,1273,1311,1319,1329,1335,1342,1351,1359,1366-1368,1370-1371,1375,1377,1388,1399,1406," +
            "1412,1416,1424-1425,1429-1430,1443,1460,1464,1468,1478,1480,1497,1501,1552,1563,1568,1576,1584,1592,1609-1610,1615,1619,1628,1632-1633,1635,1681-1682," +
            "1696,1703,1705-1706,1772,1785,1795,1797,1820-1822,1842,1844,1850,1861,1864,1867,1890,1893,1896,1901,1904,1909,1924-1927,1930,1943,1960,1979-1981,1985," +
            "2003,2005,2007,2060,2068-2070,2072,2080-2185,2207,2220-2221,2223,2228-2231,2255,2268,2292,2314,2349,2355,2365,2369,2408,2415,2423,2425,2445,2449-2450," +
            "2462,2467,2472,2476,2479,2489,2492,2494,2497,2510,2519,2523,2530,2532,2537,2539-2540,2549-2551,2553,2559,2562-2563,2566,2568-2569,2575,2592-2598,2600," +
            "2613,2625,2652,2654,2658,2662-2663,2665-2666,2675,2700,2703-2704,2706,2708,2711-2712,2718,2731,2736-2737,2755-2756,2765-2770,2773-2774,2791-2792,2808," +
            "2816,2824-2825,2836,2843,2860,2866-2868,2877,2882-2889,2906,2914,2918,2932,2938-2939,2944,2951-2955,2974-2976,2979-2982,2999-3004,3007-3008,3049-3053," +
            "3076,3081,3173,3177,3193,3201-3204,3207,3217,3353,3372,3433,3435,3461,3492-3493";
        private static readonly HashSet<int> Skup = Ucitaj();

        private static HashSet<int> Ucitaj()
        {
            var s = new HashSet<int>();
            foreach (var x in Povuceni.Split(','))
            {
                var p = x.Split('-');
                for (int a = int.Parse(p[0], CultureInfo.InvariantCulture), b = int.Parse(p[p.Length - 1], CultureInfo.InvariantCulture); a <= b; a++) s.Add(a);
            }
            return s;
        }

        /// <summary>UN broj postoji u spisku opasne robe (četiri cifre, dodeljen i nije povučen).</summary>
        internal static bool Postoji(string un) =>
            un != null && un.Length == 4 && int.TryParse(un, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n >= 4 && n <= Najveci && !Skup.Contains(n);
    }
}
