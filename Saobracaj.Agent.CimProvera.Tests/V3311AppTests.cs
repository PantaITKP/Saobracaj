using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.3.11 K3 (APP): lista poslova – kolona „Stanje“ (NAJAVLJENO = „iz najave – mail“), filter „čeka dokumentaciju“ i šifra posla kome je pripojen.</summary>
    [TestClass]
    public class V3311AppTests
    {
        [TestMethod]
        public void K3_lista_sa_grupama_ima_kolonu_stanje_i_filter_ceka_dokumentaciju()
        {
            string sql = Saobracaj.Common.TmpJobsUpiti.ListaJobs(true, true, true, true, true);
            StringAssert.Contains(sql, "AS [Stanje]");
            StringAssert.Contains(sql, "N'NAJAVLJENO'");
            StringAssert.Contains(sql, "iz najave – mail");
            StringAssert.Contains(sql, "@ceka = 0");
            StringAssert.Contains(sql, "AS [PripojenSifra]");
        }

        [TestMethod]
        public void K3_lista_bez_grupa_nema_kolonu_stanje_ni_filter()
        {
            string sql = Saobracaj.Common.TmpJobsUpiti.ListaJobs(true, true, true, true, false);
            Assert.IsFalse(sql.Contains("[Stanje]"));
            Assert.IsFalse(sql.Contains("@ceka"));
            Assert.AreEqual(Saobracaj.Common.TmpJobsUpiti.ListaJobs(true, true, true, true), sql);
        }

        [TestMethod]
        public void K3_opis_stanja_grupe()
        {
            Assert.AreEqual("iz najave – mail (čeka dokumentaciju)", Saobracaj.Common.TmpJobsUpiti.OpisStanja("NAJAVLJENO", "CEKA"));
            Assert.AreEqual("pripojen", Saobracaj.Common.TmpJobsUpiti.OpisStanja("PRIPOJEN", "PRIPOJEN"));
            Assert.AreEqual("STIGLA / CEKA", Saobracaj.Common.TmpJobsUpiti.OpisStanja("STIGLA", "CEKA"));
        }
    }
}
