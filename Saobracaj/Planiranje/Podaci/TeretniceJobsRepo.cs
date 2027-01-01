using System;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using Saobracaj.Agenti_jobs;
using Saobracaj.Common;

namespace Saobracaj.Planiranje.Podaci
{
    // Zahtev 008: teretnice po broju najave i po broju JOBS-a. Oba broja su u dbo.TeretnicaStavke.IDNajave i stari broj se ne prepisuje,
    // pa se traži u oba smera: broj najave daje i JOBS poslove prenete iz nje (OP_Jobs.IzvornaNajavaID), broj JOBS-a daje i njegovu izvornu najavu.
    internal static class TeretniceJobsRepo
    {
        // Brojevi (IDNajave) koji pripadaju unetom broju @br.
        internal const string BrojeviZa =
            "SELECT @br UNION SELECT j.ID FROM planiranje.OP_Jobs j WHERE j.IzvornaNajavaID = @br " +
            "UNION SELECT j.IzvornaNajavaID FROM planiranje.OP_Jobs j WHERE j.ID = @br AND j.IzvornaNajavaID IS NOT NULL";

        // Uslov nad dbo.Teretnica sa aliasom d1 (frmTeretnicePregled).
        internal const string UslovTeretnice =
            "EXISTS (SELECT 1 FROM dbo.TeretnicaStavke s WHERE s.BrojTeretnice = d1.ID AND s.IDNajave IN (" + BrojeviZa + "))";

        // Teretnice broja @br za listu na ekranu JOBS: iz kog broja je svaka (najava ili JOBS).
        internal static DataTable Teretnice(int broj)
        {
            using (var c = Db.Open())
                return Db.Table(c, null,
                    "SELECT d1.ID AS [Teretnica], RTRIM(d1.BrojTeretnice) AS [Voz], RTRIM(so.Opis) + N' – ' + RTRIM(sd.Opis) AS [Relacija], d1.VremeOd AS [Datum], " +
                    "STUFF((SELECT DISTINCT N', ' + CASE WHEN EXISTS (SELECT 1 FROM planiranje.OP_Jobs j WHERE j.ID = s.IDNajave) THEN N'JOBS ' ELSE N'najava ' END + CAST(s.IDNajave AS nvarchar(10)) " +
                    "       FROM dbo.TeretnicaStavke s WHERE s.BrojTeretnice = d1.ID AND s.IDNajave IN (" + BrojeviZa + ") FOR XML PATH('')), 1, 2, N'') AS [Iz broja], " +
                    "(SELECT COUNT(*) FROM dbo.TeretnicaStavke s WHERE s.BrojTeretnice = d1.ID) AS [Kola] " +
                    "FROM dbo.Teretnica d1 LEFT JOIN dbo.stanice so ON so.ID = d1.StanicaOd LEFT JOIN dbo.stanice sd ON sd.ID = d1.StanicaDo " +
                    "WHERE " + UslovTeretnice + " ORDER BY d1.ID DESC", "@br", broj);
        }

        // Nova teretnica za JOBS (zaglavlje bez stavki): relacija stanica 1 → stanica 3 posla, vreme ETD. Stavke se unose na formi Teretnica
        // sa brojem JOBS-a. Zaglavlje ide postojećom procedurom dbo.InsertTeretnica, kao „Prebaci u teretnicu“ (NajavaIzTmpTeretnicaUpis).
        internal static int NovaZaJobs(int jobId, string korisnik)
        {
            using (var c = Db.Open())
            using (SqlTransaction tx = c.BeginTransaction())
            {
                DataTable j = Db.Table(c, tx, "SELECT Stanica1ID, Stanica3ID, ETD FROM planiranje.OP_Jobs WHERE ID = @id", "@id", jobId);
                if (j.Rows.Count == 0) throw new InvalidOperationException("JOBS " + jobId + " više ne postoji.");
                DataRow r = j.Rows[0];
                if (r.IsNull("Stanica1ID") || r.IsNull("Stanica3ID"))
                    throw new InvalidOperationException("JOBS " + jobId + " nema stanicu preuzimanja (1) ili predaje (3) – unesite ih pa napravite teretnicu.");
                int od = Convert.ToInt32(r["Stanica1ID"]), @do = Convert.ToInt32(r["Stanica3ID"]);
                DateTime vreme = r.IsNull("ETD") ? DateTime.Now : Convert.ToDateTime(r["ETD"]);
                string brojLista = NajavaIzTmpTeretnica.BrojListaIzNajave(jobId);
                korisnik = korisnik ?? "";
                if (korisnik.Length > NajavaIzTmpTeretnica.MaxKorisnik) korisnik = korisnik.Substring(0, NajavaIzTmpTeretnica.MaxKorisnik);

                // MAX + 1 u proceduri: tabela zaključana do kraja transakcije
                int pre;
                using (var cmd = Db.Command(c, tx, "SELECT ISNULL(MAX(ID), 0) FROM dbo.Teretnica WITH (TABLOCKX, HOLDLOCK)"))
                    pre = Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
                using (var cmd = new SqlCommand("InsertTeretnica", c, tx) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.Add("@BrojTeretnice", SqlDbType.NVarChar, 50).Value = NajavaIzTmpTeretnica.BrojTeretniceForme;
                    cmd.Parameters.Add("@StanicaOd", SqlDbType.Int).Value = od;
                    cmd.Parameters.Add("@StanicaDo", SqlDbType.Int).Value = @do;
                    cmd.Parameters.Add("@StanicaPopisa", SqlDbType.Int).Value = od;
                    cmd.Parameters.Add("@VremeOd", SqlDbType.DateTime).Value = vreme;
                    cmd.Parameters.Add("@VremeDo", SqlDbType.DateTime).Value = vreme;
                    cmd.Parameters.Add("@BrojLista", SqlDbType.NVarChar, 20).Value = brojLista;
                    cmd.Parameters.Add("@Prijemna", SqlDbType.TinyInt).Value = 0;
                    cmd.Parameters.Add("@Predajna", SqlDbType.TinyInt).Value = 0;
                    cmd.Parameters.Add("@Korisnik", SqlDbType.NVarChar, 50).Value = korisnik;
                    cmd.Parameters.Add("@Prevozna", SqlDbType.TinyInt).Value = 0;
                    cmd.Parameters.Add("@RN", SqlDbType.Int).Value = 0;
                    cmd.Parameters.Add("@Carinska", SqlDbType.Int).Value = 1;   // kao teretnica iz „Prebaci u teretnicu“
                    DuzineDbo.Prilagodi(cmd, "Teretnica");
                    cmd.ExecuteNonQuery();
                }
                DataTable n = Db.Table(c, tx, "SELECT COUNT(*) AS n, MAX(ID) AS id FROM dbo.Teretnica WHERE ID > @pre AND RTRIM(BrojLista) = @bl AND ISNULL(Korisnik, '') = @k",
                    "@pre", pre, "@bl", brojLista, "@k", korisnik);
                if (Convert.ToInt32(n.Rows[0]["n"]) != 1 || n.Rows[0].IsNull("id"))
                    throw new InvalidOperationException("ID nove teretnice nije jednoznačan – upis je poništen.");
                int id = Convert.ToInt32(n.Rows[0]["id"]);
                tx.Commit();
                return id;
            }
        }
    }
}
