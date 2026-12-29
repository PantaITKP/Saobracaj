using System;
using System.Data;
using System.Data.SqlClient;
using System.Linq;

namespace Saobracaj.Agenti_jobs
{
    // Kolone iz OP_960. Dok skripta nije pokrenuta, forma radi kao pre, a nove mogućnosti daju jasnu poruku.
    internal static class DispSema
    {
        internal const string Skripta = "OP_960_DispMain_Dorade.sql";
        private static readonly string[] Kolone = { "AnnouncementFullId2", "AnnouncementNumber2", "AnnouncementPayer2", "AnnouncementWagons2", "IsIZS", "DissolvedMailUtc" };
        private static volatile bool ima;

        internal static bool Ima(SqlConnection c, SqlTransaction tx)
        {
            if (ima) return true;       // kolone se ne uklanjaju u toku rada
            using (var cmd = Db.Command(c, tx, "SELECT CASE WHEN " + string.Join(" AND ", Kolone.Select(k => "COL_LENGTH('dbo.OperativniPlanVozovi','" + k + "') IS NOT NULL")) + " THEN 1 ELSE 0 END"))
                return ima = Convert.ToInt32(cmd.ExecuteScalar()) == 1;
        }

        internal static void Trazi(SqlConnection c, SqlTransaction tx, string zasta)
        {
            if (!Ima(c, tx)) throw new InvalidOperationException(zasta + " nije moguće dok se u bazi ne pokrene skripta " + Skripta + ".");
        }

        internal static bool Potpuna(DataTable vozovi) { return Kolone.All(vozovi.Columns.Contains); }

        internal static void Dopuni(DataTable vozovi)
        {
            foreach (string k in Kolone.Where(k => !vozovi.Columns.Contains(k)))
                vozovi.Columns.Add(k == "IsIZS" ? new DataColumn(k, typeof(bool)) { DefaultValue = false } : new DataColumn(k, k == "DissolvedMailUtc" ? typeof(DateTime) : typeof(string)));
        }
    }
}
