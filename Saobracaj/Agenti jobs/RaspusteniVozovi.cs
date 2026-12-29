using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;

namespace Saobracaj.Agenti_jobs
{
    // Prikaz raspuštenih vozova i njihovo pojavljivanje u mailu. Ne utiče na čuvanje, brojeve ni evidentiranje.
    internal static class RaspusteniVozovi
    {
        internal const string Kolona = "LanacSkriven", Uslov = "[LanacSkriven] = false";

        private static bool Da(DataRow r, string kolona) { return !r.IsNull(kolona) && Convert.ToBoolean(r[kolona]); }

        // Lanac čeka dok poslednji podred postoji, a nije pokrenut. Glavni red koji još nije krenuo ostaje vidljiv, inače voz ne bi mogao da se pokrene.
        internal static void Oznaci(DataTable vozovi)
        {
            if (!vozovi.Columns.Contains(Kolona)) vozovi.Columns.Add(Kolona, typeof(bool));
            foreach (var lanac in vozovi.Rows.Cast<DataRow>().Where(r => r.RowState != DataRowState.Deleted).GroupBy(RaspustanjeVoza.Glavni))
            {
                var redovi = lanac.OrderBy(r => Convert.ToInt32(r["SegmentNo"])).ToList();
                bool ceka = redovi.Count > 1 && !Da(redovi[redovi.Count - 1], "Started");
                bool krenuo = Da(redovi[0], "Started");
                foreach (DataRow r in redovi) r[Kolona] = ceka && (krenuo || RaspustanjeVoza.Podred(r));
            }
        }

        // Glavni redovi vozova koji čekaju ponovno pokretanje.
        internal static List<DataRow> Cekaju(DataTable vozovi)
        {
            if (vozovi == null || !vozovi.Columns.Contains(Kolona)) return new List<DataRow>();
            return vozovi.Rows.Cast<DataRow>().Where(r => r.RowState != DataRowState.Deleted && Da(r, Kolona) && !RaspustanjeVoza.Podred(r)).ToList();
        }

        // Pokrenut pa raspušten voz ulazi u mail dok se prvi put ne javi; podred tek kad krene.
        internal static bool ZaMail(DataRow r)
        {
            if (RaspustanjeVoza.Podred(r) && !Da(r, "Started")) return false;
            return !JavljaSe(r) || !r.Table.Columns.Contains("DissolvedMailUtc") || r.IsNull("DissolvedMailUtc");
        }

        // Red koji se posle kopiranja maila računa kao javljen.
        internal static bool JavljaSe(DataRow r) { return Da(r, "Dissolved") && Da(r, "Started"); }

        // Voz je javljen samo ako je njegov naslov u kopiranom delu maila.
        internal static bool Kopiran(PlannedTrain voz, string kopirano)
        {
            string naslov = DispatchEmail.Naslov(voz);
            return (kopirano ?? "").Replace("\r", "").Split('\n').Any(x => string.Equals(x.Trim(), naslov.Trim(), StringComparison.Ordinal));
        }
    }
}
