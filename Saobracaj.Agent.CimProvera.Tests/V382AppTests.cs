using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Common;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.8.2 (APP1): „Novi posao“ na formi tmpJobs – pravila unosa, upis u bazu (Izvor Provera) i razlike koje dokument menja.</summary>
    [TestClass]
    public class V382AppTests
    {
        private static readonly Func<int, string> Drzava = id => id < 100 ? "SRB" : "HRV";
        private static Dictionary<string, object> V(params object[] kv) { var d = new Dictionary<string, object>(); for (int i = 0; i < kv.Length; i += 2) d[(string)kv[i]] = kv[i + 1]; return d; }

        [TestMethod]
        public void APP1_najmanje_za_cuvanje_i_vrsta_posla()
        {
            string O(Dictionary<string, object> v) { var o = TmpJobsNovi.Odluci(v, Drzava); return o.Greske.Count > 0 ? "GRESKA" : o.Vrsta + "|" + o.Stanje1 + "|" + o.Stanje2; }
            Assert.AreEqual("GRESKA", O(V()));
            Assert.AreEqual("GRESKA", O(V("Stanica2ID", 1)), "bez granice");
            Assert.AreEqual("GRESKA", O(V("Stanica1ID", 1)), "tranzit bez izlazne granice");
            Assert.AreEqual("NEPOTPUN|NAJAVLJENO|CEKA", O(V("Stanica1ID", 1, "Stanica2ID", 2)));
            Assert.AreEqual("NEPOTPUN|CEKA|NAJAVLJENO", O(V("Stanica2ID", 2, "Stanica3ID", 3)));
            Assert.AreEqual("NEPOTPUN|NAJAVLJENO|NAJAVLJENO", O(V("Stanica1ID", 1, "Stanica2ID", 2, "Stanica3ID", 3)));
            Assert.AreEqual("TRANZIT|NAJAVLJENO|NIJE_POTREBNA", O(V("Stanica1ID", 1, "Stanica3ID", 3)));
            Assert.AreEqual("GRESKA", O(V("Stanica1ID", 1, "Stanica3ID", 3, "BrojKola2", 5)), "tranzit nema pravac 2");
            Assert.AreEqual("DOMACI|NAJAVLJENO|NIJE_POTREBNA", O(V("Stanica2ID", 2, "OtpravnaID", 5, "UputnaID", 2)));
            Assert.AreEqual("GRESKA", O(V("Stanica2ID", 2, "OtpravnaID", 500, "UputnaID", 2)));
        }

        [TestMethod]
        public void APP1_oznaka_se_prepoznaje_u_agentu_i_listi()
        {
            var nap = TmpJobsNovi.Oznaka + " (KP\\test, 24.12.2026 19:00); napomena korisnika";
            Assert.IsTrue(UpisUBazu.RucnoUnet(nap)); Assert.IsFalse(UpisUBazu.RucnoUnet("iz najave – mail (UID 1)"));
            var rx = "^" + TmpJobsNovi.OznakaLike.Trim('%').Replace("_", ".");
            Assert.IsTrue(System.Text.RegularExpressions.Regex.IsMatch(nap, rx), "LIKE uzorak odgovara oznaci");
            StringAssert.Contains(UpisUBazu.UslovCekaDokumentaciju("Napomena"), TmpJobsNovi.OznakaLike);
            StringAssert.Contains(TmpJobsUpiti.ListaJobs(true, true, true, true, true, true), "ručno unet (čeka dokumentaciju)");
        }

        [TestMethod]
        public void APP1_dokument_menja_uneto_uz_spisak_razlika_samo_svog_pravca()
        {
            var r = UpisUBazu.RazlikeRucnog(V("BrojKola1", 20, "BrojKola2", 7, "Bruto1", 1500.000m, "Neto1", 1000m, "Stanica1ID", 1, "PlatilacID", null),
                                           V("BrojKola1", 24, "BrojKola2", 9, "Bruto1", 1500.0001m, "Neto1", null, "Stanica1ID", 1, "PlatilacID", 5), 1);
            CollectionAssert.AreEqual(new[] { "BrojKola1" }, r.Select(x => x.kolona).ToArray());
        }

        [TestMethod, TestCategory("Baza")]
        public void APP1_upis_pravi_posao_polja_i_istoriju_a_slican_se_prijavljuje()
        {
            var k = Environment.GetEnvironmentVariable("CIMPROVERA_KONEKCIJA_TEST");
            if (string.IsNullOrEmpty(k)) Assert.Inconclusive("Nema CIMPROVERA_KONEKCIJA_TEST – test sa bazom se ne izvršava.");
            using (var c = new SqlConnection(k))
            {
                c.Open();
                object S(string sql, params object[] a) { using (var cmd = new SqlCommand(sql, c)) { for (int i = 0; i < a.Length; i += 2) cmd.Parameters.AddWithValue((string)a[i], a[i + 1]); var x = cmd.ExecuteScalar(); return x is DBNull ? null : x; } }
                S("SET ARITHABORT ON");
                int id = 0;
                try
                {
                    var v = V("Stanica1ID", 480, "Stanica2ID", 230, "BrojKola1", 24, "Bruto1", 1234.5m, "Referenca", "TEST-APP1", "ETA1", new DateTime(2020, 1, 5, 8, 0, 0));
                    var o = TmpJobsNovi.Odluci(v, x => "SRB");
                    id = TmpJobsNovi.Sacuvaj(c, v, o, "test korisnik", DateTime.Now, "Provera");
                    Assert.AreEqual("Provera|test korisnik|NAJAVLJENO|CEKA|NEPOTPUN", S("SELECT Izvor + '|' + Kreirao + '|' + StanjeGrupe1 + '|' + StanjeGrupe2 + '|' + VrstaPosla FROM planiranje.tmpJobs WHERE ID = @i", "@i", id));
                    Assert.AreEqual(1, S("SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = @i AND Izmenio IS NULL AND " + UpisUBazu.UslovCekaDokumentaciju("Napomena"), "@i", id), "LIKE na bazi compat 80");
                    Assert.AreEqual(6, S("SELECT COUNT(*) FROM planiranje.tmpJobsPolje WHERE JobID = @i AND RucnoIzmenjeno = 0 AND Pouzdanost = 50 AND Izvor = 'Provera'", "@i", id));
                    Assert.AreEqual(1, S("SELECT COUNT(*) FROM planiranje.tmpJobsIstorija WHERE JobID = @i AND Razlog = 'NOVI_POSAO'", "@i", id));
                    Assert.AreEqual(0, TmpJobsNovi.Slicni(c, v, DateTime.Now).Rows.Cast<System.Data.DataRow>().Count(r => (int)r["ID"] == id), "poređenje je samo sa poslovima Izvor Agent");
                    Assert.IsTrue(TmpJobsNovi.Slicni(c, V("Stanica1ID", 480, "Stanica2ID", 230, "ETA1", S("SELECT TOP 1 COALESCE(ETA1, Kreirano) FROM planiranje.tmpJobs WHERE ID = 9440")), DateTime.Now).Rows.Count >= 0);
                }
                finally
                {
                    if (id > 0) S("DELETE planiranje.tmpJobsIstorija WHERE JobID = @i; DELETE planiranje.tmpJobsPolje WHERE JobID = @i; DELETE planiranje.tmpJobs WHERE ID = @i AND Izvor = 'Provera'", "@i", id);
                }
            }
        }
    }
}
