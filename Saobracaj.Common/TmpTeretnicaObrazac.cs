using System;
using System.Data;
using System.Data.SqlClient;

namespace Saobracaj.Common
{
    // CimProvera 3.3.14 (E): podaci za obrasce K-200 i KOL-65 (Izvestaji\K200.rdlc, Izvestaji\Kol65.rdlc – ne menjaju se) iz teretnice agenta
    // (planiranje.tmpTeretnica + tmpTeretnicaStavke), sa ISTIM kolonama kao dbo.SelectTeretnica (OBJECT_DEFINITION, 16.12.2026):
    //   ID, BrojTeretnice, StanicaOd, StanicaDo, StanicaPopisa, VremeOd, VremeDo, BrojLista, RB, BrojTeretniceStavke, StanicaOd1 (naziv), StanicaDo1,
    //   StanicaPopisa1, Uvrstrena, Otkacena, Otpravna, Uputna, IDNajave, BrojKola, Serija, BrojOsovina, Duzina, Tara, Neto, G, P, R, RR, VRNP, Reon,
    //   Primedba, RucKoc, Dokument, NHM, DrzavaOd, DrzavaDo, Uvozna, Izvozna, Dokument2, ZemljaOd, ZemljaDo.
    // Razlike prema dbo: stanice su iz planiranje.OP_Stanice (agent upisuje te ID-jeve), LEFT JOIN (stavka bez stanice ostaje u obrascu), bez najave
    // (IDNajave i Dokument = NULL – teretnica agenta nije u najavi), NHM = roba grupe posla (tmpJobs.NHM1/NHM2 → dbo.NHM). Stavke redom RB.
    // Samo čitanje (SELECT); ništa se ne upisuje.
    public static class TmpTeretnicaObrazac
    {
        public const string Upit = @"
SELECT t.ID, t.BrojTeretnice, t.StanicaOd, t.StanicaDo, t.StanicaPopisa, t.VremeOd, t.VremeDo, t.BrojLista,
       s.RB, s.BrojTeretnice AS BrojTeretniceStavke,
       so.Naziv AS StanicaOd1, sd.Naziv AS StanicaDo1, sp.Naziv AS StanicaPopisa1,
       CASE WHEN s.Uvrstena IS NULL THEN NULL ELSE su.Naziv END AS Uvrstrena,
       CASE WHEN s.Otkacena = 1 THEN N'da' ELSE sk.Naziv END AS Otkacena,
       sot.Naziv AS Otpravna, sup.Naziv AS Uputna, CAST(NULL AS int) AS IDNajave,
       s.BrojKola, s.Serija, s.BrojOsovina, s.Duzina, s.Tara, s.Neto, s.G, s.P, s.R, s.RR, s.VRNP, s.Reon, s.Primedba, s.RucKoc,
       CAST(NULL AS nvarchar(50)) AS Dokument, LEFT(n.Kod8, 6) + ISNULL(N' ' + n.NazivLat, N'') AS NHM,
       suv.Drzava AS DrzavaOd, siz.Drzava AS DrzavaDo, suv.Naziv AS Uvozna, siz.Naziv AS Izvozna,
       s.Dokument AS Dokument2, sot.Drzava AS ZemljaOd, sup.Drzava AS ZemljaDo
FROM planiranje.tmpTeretnica t
INNER JOIN planiranje.tmpTeretnicaStavke s ON s.BrojTeretnice = t.ID
LEFT JOIN planiranje.tmpJobs j ON j.ID = t.JobID
LEFT JOIN planiranje.tmpNHM n ON n.ID = CASE WHEN t.Grupa = 2 THEN j.NHM2 ELSE j.NHM1 END
LEFT JOIN planiranje.OP_Stanice so ON so.ID = t.StanicaOd
LEFT JOIN planiranje.OP_Stanice sd ON sd.ID = t.StanicaDo
LEFT JOIN planiranje.OP_Stanice sp ON sp.ID = t.StanicaPopisa
LEFT JOIN planiranje.OP_Stanice su ON su.ID = s.Uvrstena
LEFT JOIN planiranje.OP_Stanice sk ON sk.ID = s.Otkacena
LEFT JOIN planiranje.OP_Stanice sot ON sot.ID = s.Otpravna
LEFT JOIN planiranje.OP_Stanice sup ON sup.ID = s.Uputna
LEFT JOIN planiranje.OP_Stanice suv ON suv.ID = s.Uvozna
LEFT JOIN planiranje.OP_Stanice siz ON siz.ID = s.Izvozna
WHERE t.ID = @ID
ORDER BY s.RB, s.ID";

        /// <summary>Podaci za DataSet „DataSet2“ obrazaca K-200 i KOL-65; prazna tabela = teretnica nema stavki.</summary>
        public static DataTable Podaci(SqlConnection c, int id)
        {
            using (var cmd = new SqlCommand(Upit, c))
            {
                cmd.Parameters.AddWithValue("@ID", id);
                cmd.CommandTimeout = 120;
                var dt = new DataTable("DataSet2");
                using (var da = new SqlDataAdapter(cmd)) da.Fill(dt);
                return dt;
            }
        }

        /// <summary>Naziv ugrađenog izveštaja aplikacije Saobracaj (Izvestaji\K200.rdlc / Izvestaji\Kol65.rdlc).</summary>
        public static string Resurs(bool kol65) => kol65 ? "Saobracaj.Izvestaji.Kol65.rdlc" : "Saobracaj.Izvestaji.K200.rdlc";

        /// <summary>Ime fajla izveštaja (kao na formi Teretnica – ReportPath u folderu programa).</summary>
        public static string Fajl(bool kol65) => kol65 ? "Kol65.rdlc" : "K200.rdlc";
    }
}
