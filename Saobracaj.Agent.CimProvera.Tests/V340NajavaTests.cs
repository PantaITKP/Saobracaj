using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Common;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>CimProvera 3.4.0 P2/A14: utovarno mesto grupe ide u komentar najave („u.m. Y“) pri „Prebaci u najavu“ – bez izmene dbo šeme.</summary>
    [TestClass]
    public class V340NajavaTests
    {
        private static SifarnikNajave Sifarnik()
        {
            var s = new SifarnikNajave();
            s.OpStanice[301] = new OpStanicaNajave { ID = 301, Naziv = "Ruma " };
            return s;
        }

        [TestMethod]
        public void P2_utovarno_mesto_iz_OP_Stanice_pa_tekst_po_grupi()
        {
            var p = new TmpPosaoZaNajavu { ID = 3211, UtovarnoMesto1ID = 301, UtovarnoMesto2Tekst = " Klenak " };
            Assert.AreEqual("Ruma", NajavaIzTmp.UtovarnoMestoNajave(p, 1, Sifarnik()));
            Assert.AreEqual("Klenak", NajavaIzTmp.UtovarnoMestoNajave(p, 2, Sifarnik()));
        }

        [TestMethod]
        public void P2_bez_utovarnog_mesta_prazno_i_ID_van_sifarnika_uzima_tekst()
        {
            Assert.AreEqual("", NajavaIzTmp.UtovarnoMestoNajave(new TmpPosaoZaNajavu { ID = 1 }, 1, Sifarnik()));
            Assert.AreEqual("", NajavaIzTmp.UtovarnoMestoNajave(null, 1, Sifarnik()));
            var p = new TmpPosaoZaNajavu { ID = 2, UtovarnoMesto1ID = 999, UtovarnoMesto1Tekst = "Sremska Mitrovica" };
            Assert.AreEqual("Sremska Mitrovica", NajavaIzTmp.UtovarnoMestoNajave(p, 1, Sifarnik()));
        }
    }
}
