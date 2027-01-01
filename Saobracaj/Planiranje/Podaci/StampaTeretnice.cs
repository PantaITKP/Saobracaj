using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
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
                // zahtev 008: teretnica sa više brojeva može imati i stavke najave (dbo.SelectTeretnica) i stavke JOBS-a (OP_SelectTeretnicaJobs);
                // svaka procedura vraća samo svoje stavke, pa se spajaju (stavka koju vrate obe ostaje jednom; RB nije jedinstven u dbo, pa ključ nosi i broj i kola).
                ta.Fill(dt, id);
                var jobs = new Perftech_BeogradDataSet.SelectTeretnicaDataTable();
                using (var cmd = new SqlCommand("planiranje.OP_SelectTeretnicaJobs", c) { CommandType = CommandType.StoredProcedure, CommandTimeout = 120 })
                using (var da = new SqlDataAdapter(cmd))
                {
                    cmd.Parameters.AddWithValue("@ID", id);
                    da.Fill(jobs);
                }
                if (dt.Rows.Count == 0) return jobs;
                Func<DataRow, string> kljuc = r => Convert.ToString(r["RB"]) + "|" + Convert.ToString(r["IDNajave"]) + "|" + Convert.ToString(r["BrojKola"]).Trim();
                var vec = new HashSet<string>(dt.Rows.Cast<DataRow>().Select(kljuc));
                foreach (DataRow r in jobs.Rows)
                    if (vec.Add(kljuc(r))) dt.ImportRow(r);
                var spojeno = (Perftech_BeogradDataSet.SelectTeretnicaDataTable)dt.Clone();
                foreach (DataRow r in dt.Select("", "RB")) spojeno.ImportRow(r);
                return spojeno;
            }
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
