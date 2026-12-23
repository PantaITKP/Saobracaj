using System;
using System.Data.SqlClient;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Common;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>
    /// v3.7.0 (APP, korisnik 21.12. 10:12): „Izmeni stavku“ na pregledu teretnice – provera mase, oznaka ručne izmene u istoriji i zaštita ručno izmenjenih
    /// polja od agenta (nova verzija spiska, dopuna, stanice teretnice). Test sa bazom: Izvor = 'Provera', bez CIMPROVERA_KONEKCIJA_TEST Inconclusive.
    /// </summary>
    [TestClass]
    public class V370AppTests
    {
        [TestMethod, TestCategory("V370")]
        public void APP_provera_mase_bruto_neto_tara_pola_procenta()
        {
            Assert.IsNull(TmpTeretnicaRucno.ProveraMasa(20m, 60m, 80m));
            Assert.IsNull(TmpTeretnicaRucno.ProveraMasa(20m, 60m, 80.3m), "0,375 % je u granici");
            Assert.IsNotNull(TmpTeretnicaRucno.ProveraMasa(20m, 60m, 81m), "1,2 % – upozorenje");
            Assert.IsNull(TmpTeretnicaRucno.ProveraMasa(20m, null, 81m), "nepoznat neto – bez provere");
        }

        [TestMethod, TestCategory("V370")]
        public void APP_napomena_rucne_izmene_daje_kola_i_kolonu()
        {
            var n = TmpTeretnicaRucno.OznakaIzmenjena + "31805270019-8: Tara (RB 3) – Stefan";
            Assert.IsTrue(TmpTeretnicaRucno.RucnoIzmenjenoPolje(n, out var kola, out var kolona));
            Assert.AreEqual("318052700198", kola);
            Assert.AreEqual("Tara", kolona);
            Assert.IsFalse(TmpTeretnicaRucno.RucnoIzmenjenoPolje(TmpTeretnicaRucno.OznakaObrisana + "31805270019-8 (RB 3)", out _, out _), "obrisana kola nisu izmena polja");
            var k = UpisUBazu.KljuceviRucnihPolja(new[] { n, TmpTeretnicaRucno.OznakaIzmenjena + "31805270019-8: Uputna (RB 3) – Stefan", "spisak X" });
            CollectionAssert.AreEquivalent(new[] { "318052700198|Tara", "318052700198|Uputna" }, k.ToArray());
        }

        [TestMethod, TestCategory("V370")]
        public void APP_polja_izmene_ne_obuhvataju_RB_i_primedba_ostaje_100()
        {
            Assert.IsFalse(TmpTeretnicaRucno.PoljaIzmene.Contains("RB"));
            Assert.AreEqual(50, TmpTeretnicaRucno.DuzinaTeksta["Primedba"]);   // v3.8.0 A10: dbo.TeretnicaStavke.Primedba = 50
            StringAssert.Contains(TmpTeretnicaRucno.SqlRucnoPolje("Uputna"), "ri.Kolona = 'Uputna'");
        }

        private static object Skalar(SqlConnection c, string sql, params object[] arg)
        {
            using (var cmd = new SqlCommand(sql, c))
            {
                for (int i = 0; i + 1 < arg.Length; i += 2) cmd.Parameters.AddWithValue((string)arg[i], arg[i + 1] ?? DBNull.Value);
                var v = cmd.ExecuteScalar();
                return v is DBNull ? null : v;
            }
        }

        /// <summary>
        /// Izmena tare i uputne stanice na stavci postojeće teretnice: istorija RUCNO po polju, zbir grupe preračunat; UPDATE stanica teretnice istim uslovom
        /// kao agent (StaniceTeretnice) ne vraća staru uputnu, a stavka bez ručne izmene dobija uputnu posla.
        /// </summary>
        [TestMethod, TestCategory("V370"), TestCategory("Baza")]
        public void APP_izmena_tare_i_uputne_ostaje_posle_agenta()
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
                    int up1 = Convert.ToInt32(Skalar(c, "SELECT MIN(ID) FROM planiranje.OP_Stanice"));
                    int up2 = Convert.ToInt32(Skalar(c, "SELECT MIN(ID) FROM planiranje.OP_Stanice WHERE ID > @i", "@i", up1));
                    job = Convert.ToInt32(Skalar(c, "INSERT planiranje.tmpJobs (Izvor, KljucPosiljke, Referenca, UputnaID, Kreirao, Kreirano) OUTPUT INSERTED.ID VALUES ('Provera', N'test-app370:' + CONVERT(nvarchar(36), NEWID()), N'TEST-APP370', @u, 'CimProvera', SYSDATETIME())", "@u", up1));
                    int t = Convert.ToInt32(Skalar(c, "INSERT planiranje.tmpTeretnica (JobID, Grupa, Izvor, Zamenjena, Kreirano) OUTPUT INSERTED.ID VALUES (@j, 1, 'Provera', 0, SYSDATETIME())", "@j", job));
                    foreach (var (rb, kola) in new[] { (1, "31805270019-8"), (2, "31805270020-6") })
                        Skalar(c, "INSERT planiranje.tmpTeretnicaStavke (RB, BrojTeretnice, BrojKola, Tara, Neto, Duzina, Uputna, Izvor, NamernaGreska, Popisana) VALUES (@rb, @t, @k, 20, 60, 15, @u, 'Provera', 0, 0)",
                            "@rb", rb, "@t", t, "@k", kola, "@u", up1);
                    int s1 = Convert.ToInt32(Skalar(c, "SELECT ID FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @t AND RB = 1", "@t", t));

                    var poruka = TmpTeretnicaRucno.IzmeniStavku(c, s1, new System.Collections.Generic.Dictionary<string, object> { ["Tara"] = 22.5m, ["Uputna"] = up2, ["Primedba"] = "ručna dopuna" }, "test");
                    StringAssert.Contains(poruka, "Izmenjena stavka RB 1");
                    Assert.AreEqual(1, Convert.ToInt32(Skalar(c, "SELECT RB FROM planiranje.tmpTeretnicaStavke WHERE ID = @s", "@s", s1)), "RB se ne menja");
                    Assert.AreEqual(3, Convert.ToInt32(Skalar(c, "SELECT COUNT(*) FROM planiranje.tmpJobsIstorija WHERE JobID = @j AND Razlog = 'RUCNO' AND Napomena LIKE @n", "@j", job, "@n", TmpTeretnicaRucno.OznakaIzmenjena + "%")));
                    Assert.AreEqual(162.5m, Convert.ToDecimal(Skalar(c, "SELECT Bruto1 FROM planiranje.tmpJobs WHERE ID = @j", "@j", job)), "zbir grupe posle izmene tare");

                    // agent (StaniceTeretnice, isti uslov) – uputna posla se upisuje samo na stavku bez ručne izmene
                    Skalar(c, "UPDATE planiranje.tmpJobs SET UputnaID = @u WHERE ID = @j", "@u", up1, "@j", job);
                    Skalar(c, "UPDATE s SET Uputna = CASE WHEN " + TmpTeretnicaRucno.SqlRucnoPolje("Uputna") + " THEN s.Uputna ELSE j.UputnaID END, Tara = CASE WHEN " + TmpTeretnicaRucno.SqlRucnoPolje("Tara") + " THEN s.Tara ELSE 20 END " +
                              "FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice JOIN planiranje.tmpJobs j ON j.ID = t.JobID WHERE t.ID = @t",
                        "@ozRucno", TmpTeretnicaRucno.OznakaIzmenjena, "@t", t);
                    Assert.AreEqual(up2, Convert.ToInt32(Skalar(c, "SELECT Uputna FROM planiranje.tmpTeretnicaStavke WHERE ID = @s", "@s", s1)), "ručna uputna ostaje");
                    Assert.AreEqual(22.5m, Convert.ToDecimal(Skalar(c, "SELECT Tara FROM planiranje.tmpTeretnicaStavke WHERE ID = @s", "@s", s1)), "ručna tara ostaje");

                    // neispravan broj kola – izmena se ne čuva
                    try { TmpTeretnicaRucno.IzmeniStavku(c, s1, new System.Collections.Generic.Dictionary<string, object> { ["BrojKola"] = "318052700197" }, "test"); Assert.Fail("UIC"); }
                    catch (ArgumentException) { }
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
                    }
                }
            }
        }
    }
}
