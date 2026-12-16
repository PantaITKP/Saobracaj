using System;
using System.Data.SqlClient;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Common;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>
    /// v3.3.14 (C6): ručne izmene teretnice sa bazom (APP1–APP3, R-L455, R-L456). Probni redovi imaju Izvor = 'Provera' i brišu se na kraju testa
    /// (SELECT = 0). Bez CIMPROVERA_KONEKCIJA_TEST test je Inconclusive. Metode aplikacije otvaraju svoju transakciju, pa test ne može da radi u ROLLBACK-u.
    /// </summary>
    [TestClass]
    public class V3314BazaTests
    {
        private static object Skalar(SqlConnection c, string sql, params object[] arg)
        {
            using (var cmd = new SqlCommand(sql, c))
            {
                for (int i = 0; i + 1 < arg.Length; i += 2) cmd.Parameters.AddWithValue((string)arg[i], arg[i + 1] ?? DBNull.Value);
                var v = cmd.ExecuteScalar();
                return v is DBNull ? null : v;
            }
        }

        private static int Teretnica(SqlConnection c, int job, int grupa, params (string kola, decimal tara, decimal neto)[] stavke)
        {
            int t = Convert.ToInt32(Skalar(c, "INSERT planiranje.tmpTeretnica (JobID, Grupa, Izvor, Zamenjena, Kreirano) OUTPUT INSERTED.ID VALUES (@j, @g, 'Provera', 0, SYSDATETIME())", "@j", job, "@g", grupa));
            int rb = 1;
            foreach (var s in stavke)
                Skalar(c, "INSERT planiranje.tmpTeretnicaStavke (RB, BrojTeretnice, BrojKola, Tara, Neto, Duzina, Izvor, NamernaGreska, Popisana) VALUES (@rb, @t, @k, @ta, @ne, 15, 'Provera', 0, 0)",
                    "@rb", rb++, "@t", t, "@k", s.kola, "@ta", s.tara, "@ne", s.neto);
            return t;
        }

        [TestMethod, TestCategory("V3314"), TestCategory("Baza")]
        public void C6_APP_brisanje_dodavanje_i_premestanje_preracunava_obe_grupe()
        {
            var k = Environment.GetEnvironmentVariable("CIMPROVERA_KONEKCIJA_TEST");
            if (string.IsNullOrEmpty(k)) Assert.Inconclusive("Nema CIMPROVERA_KONEKCIJA_TEST – test sa bazom se ne izvršava.");
            using (var c = new SqlConnection(k))
            {
                c.Open();
                Skalar(c, "SET ARITHABORT ON");
                int job = 0;
                try
                {
                    job = Convert.ToInt32(Skalar(c, "INSERT planiranje.tmpJobs (Izvor, KljucPosiljke, Referenca, Kreirao, Kreirano) OUTPUT INSERTED.ID VALUES ('Provera', N'test-c6:' + CONVERT(nvarchar(36), NEWID()), N'TEST-C6', 'CimProvera', SYSDATETIME())"));
                    int t1 = Teretnica(c, job, 1, ("318052700198", 20m, 60m), ("318052700206", 20m, 60m), ("318052700214", 20m, 60m));
                    int t2 = Teretnica(c, job, 1, ("318052700222", 21m, 0m));

                    // APP3 / R-L455: premeštanje teretnice t2 u grupu 2 istog posla preračunava i staru grupu 1
                    TmpTeretnicaRucno.DodeliPoslu(c, t2, job, 2, false, "test");
                    Assert.AreEqual(3, Convert.ToInt32(Skalar(c, "SELECT BrojKola1 FROM planiranje.tmpJobs WHERE ID = @j", "@j", job)), "grupa 1 bez premeštene teretnice");
                    Assert.AreEqual(1, Convert.ToInt32(Skalar(c, "SELECT BrojKola2 FROM planiranje.tmpJobs WHERE ID = @j", "@j", job)));
                    Assert.AreEqual(240m, Convert.ToDecimal(Skalar(c, "SELECT Bruto1 FROM planiranje.tmpJobs WHERE ID = @j", "@j", job)));

                    // APP1: brisanje stavke – RB 1…N i zbir grupe
                    int s2 = Convert.ToInt32(Skalar(c, "SELECT ID FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @t AND RB = 2", "@t", t1));
                    TmpTeretnicaRucno.ObrisiStavku(c, s2, "test");
                    Assert.AreEqual(2, Convert.ToInt32(Skalar(c, "SELECT MAX(RB) FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @t", "@t", t1)));
                    Assert.AreEqual(2, Convert.ToInt32(Skalar(c, "SELECT BrojKola1 FROM planiranje.tmpJobs WHERE ID = @j", "@j", job)));

                    // APP2 / R-L456: dodata stavka bez mase – broj kola 3, mase se ne preračunavaju (upozorenje), ne ostaju „nove“ uz stari broj
                    var poruka = TmpTeretnicaRucno.DodajStavku(c, t1, new TmpTeretnicaRucno.NovaStavka { BrojKola = "318052700206" }, "test");
                    Assert.AreEqual(3, Convert.ToInt32(Skalar(c, "SELECT BrojKola1 FROM planiranje.tmpJobs WHERE ID = @j", "@j", job)));
                    StringAssert.Contains(poruka, "nisu preračunate");
                    Assert.AreEqual(160m, Convert.ToDecimal(Skalar(c, "SELECT Bruto1 FROM planiranje.tmpJobs WHERE ID = @j", "@j", job)), "posle brisanja 2 × 80 t; nepoznata masa novog kola ne menja zbir");

                    // R-L456: grupa bez kola (sve stavke grupe 2 obrisane) – broj kola i mase NULL
                    int s4 = Convert.ToInt32(Skalar(c, "SELECT ID FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @t", "@t", t2));
                    TmpTeretnicaRucno.ObrisiStavku(c, s4, "test");
                    Assert.IsNull(Skalar(c, "SELECT BrojKola2 FROM planiranje.tmpJobs WHERE ID = @j", "@j", job));
                    Assert.IsNull(Skalar(c, "SELECT Tara2 FROM planiranje.tmpJobs WHERE ID = @j", "@j", job));
                }
                finally
                {
                    if (job > 0)
                    {
                        Skalar(c, "DELETE s FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = @j AND t.Izvor = 'Provera'", "@j", job);
                        Skalar(c, "DELETE FROM planiranje.tmpJobsIstorija WHERE JobID = @j", "@j", job);
                        Skalar(c, "DELETE FROM planiranje.tmpJobsPolje WHERE JobID = @j", "@j", job);
                        Skalar(c, "DELETE FROM planiranje.tmpTeretnica WHERE JobID = @j AND Izvor = 'Provera'", "@j", job);
                        Skalar(c, "DELETE FROM planiranje.tmpJobs WHERE ID = @j AND Izvor = 'Provera'", "@j", job);
                        Assert.AreEqual(0, Convert.ToInt32(Skalar(c, "SELECT (SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = @j) + (SELECT COUNT(*) FROM planiranje.tmpTeretnica WHERE JobID = @j) + (SELECT COUNT(*) FROM planiranje.tmpJobsIstorija WHERE JobID = @j)", "@j", job)), "probni redovi obrisani");
                    }
                }
            }
        }
    }
}
