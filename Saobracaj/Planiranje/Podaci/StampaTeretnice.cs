using System;
using System.Data;
using System.Data.SqlClient;

namespace Saobracaj.Planiranje.Podaci
{
    // Podaci za štampu teretnice na formi Teretnica (Teretnica, K-200, KOL-65 …), zahtev 005: dbo.SelectTeretnica ima INNER JOIN na dbo.Najava, pa bi
    // teretnica sa brojem JOBS-a u TeretnicaStavke.IDNajave bila prazna. Za takvu teretnicu (IDNajave postoji u planiranje.OP_Jobs) koristi se
    // planiranje.OP_SelectTeretnicaJobs (OP_090, iste kolone), inače stara procedura kao do sada. Bez OP_090 sve ide starom procedurom.
    internal static class StampaTeretnice
    {
        internal static Perftech_BeogradDataSet.SelectTeretnicaDataTable Podaci(int id)
        {
            var dt = new Perftech_BeogradDataSet.SelectTeretnicaDataTable();
            var ta = new Perftech_BeogradDataSetTableAdapters.SelectTeretnicaTableAdapter();
            using (var c = new SqlConnection(ta.Connection.ConnectionString))
            {
                c.Open();
                if (!JeJobs(c, id))
                {
                    ta.Fill(dt, id);
                    return dt;
                }
                using (var cmd = new SqlCommand("planiranje.OP_SelectTeretnicaJobs", c) { CommandType = CommandType.StoredProcedure, CommandTimeout = 120 })
                using (var da = new SqlDataAdapter(cmd))
                {
                    cmd.Parameters.AddWithValue("@ID", id);
                    da.Fill(dt);
                }
            }
            return dt;
        }

        // Teretnica čije stavke nose broj JOBS-a (OP_Jobs.ID u IDNajave); bez procedure OP_090 uvek false.
        // JOBS sa istim brojem kao najava iz koje je prenet (IzvornaNajavaID = ID, stari prenosi na test bazi) ne menja ništa: to je teretnica najave.
        internal static bool JeJobs(SqlConnection c, int id)
        {
            using (var cmd = new SqlCommand("SELECT CASE WHEN OBJECT_ID(N'planiranje.OP_SelectTeretnicaJobs', N'P') IS NOT NULL AND OBJECT_ID(N'planiranje.OP_Jobs', N'U') IS NOT NULL THEN 1 ELSE 0 END", c))
                if (Convert.ToInt32(cmd.ExecuteScalar()) == 0) return false;
            using (var cmd = new SqlCommand("SELECT CASE WHEN EXISTS (SELECT 1 FROM dbo.TeretnicaStavke s JOIN planiranje.OP_Jobs j ON j.ID = s.IDNajave " +
                "WHERE s.BrojTeretnice = @id AND ISNULL(j.IzvornaNajavaID, -1) <> s.IDNajave) THEN 1 ELSE 0 END", c))
            {
                cmd.Parameters.AddWithValue("@id", id);
                return Convert.ToInt32(cmd.ExecuteScalar()) == 1;
            }
        }
    }
}
