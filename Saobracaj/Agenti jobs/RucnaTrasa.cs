using System;
using System.Data;

namespace Saobracaj.Agenti_jobs
{
    // Ručna trasa: ad hoc ili IŽS (daje je infrastruktura). Postupak je isti, razlikuje se samo oznaka.
    internal static class RucnaTrasa
    {
        internal const string AdHoc = "AdHoc", Izs = "IŽS";

        private static bool Da(DataRow r, string kolona) { return r.Table.Columns.Contains(kolona) && !r.IsNull(kolona) && Convert.ToBoolean(r[kolona]); }

        internal static bool JeIzs(DataRow r) { return Da(r, "IsIZS"); }
        internal static bool Je(DataRow r) { return Da(r, "IsAdHoc") || JeIzs(r); }
        internal static string Oznaka(DataRow r) { return JeIzs(r) ? Izs : Da(r, "IsAdHoc") ? AdHoc : null; }

        // Opis relacije koji je program upisao dok je trasa bila ručna; briše se kad trasa postane redovna.
        internal static bool ProgramskiOpis(string opis)
        {
            string s = StationNames.Normalize(opis).Replace(" ", "");
            return s == "adhoc" || s == "adhock" || s == "izs";
        }

        // Ručno se unosi cena pokretanja ad hoc i IŽS trasa.
        internal static bool RucnaCena(DataRow pokretanje) { return Da(pokretanje, "adHoc") || Da(pokretanje, "IsIZS"); }
    }
}
