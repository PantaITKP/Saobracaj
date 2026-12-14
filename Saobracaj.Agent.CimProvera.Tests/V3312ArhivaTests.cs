using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>
    /// v3.3.12 (R-L433, arhiva na suvo NASTAVAK 3.3.11 – „posle T“): mail „Lukavac“ (26.11. 08:32, CIM Sisecam Soda Lukavac, BiH) dao je INTERNO
    /// „Stanica „Lukavac“ → 762 Lukavac Kolubarski (SRB), upisano po pravilu reči (0,80)“. Tekst je tačan naziv druge stanice (463 Lukavac, BiH) koja
    /// je isključena filterom države – pravilo reči tada ne sme da izabere drugu stanicu sličnog naziva.
    /// </summary>
    [TestClass]
    public class V3312ArhivaTests
    {
        private static Poklapanje Pk()
        {
            var s = new Sifarnici();
            void St(int id, string opis, string drz) => s.Stanice.Add(new StanicaZapis { Id = id, Opis = opis, Drzava = drz });
            St(463, "Lukavac", "BIH"); St(762, "Lukavac Kolubarski", "SRB"); St(415, "San Giovani In Persiceto", "IT"); St(564, "Venezia Marghera Scalo", "IT");
            St(147, "Ibarska Slatina", "SRB");
            return new Poklapanje(s.Pripremi());
        }

        [TestMethod]
        public void RL433_tacan_naziv_druge_stanice_van_filtera_drzave_ne_daje_pravilo_reci()
        {
            var pk = Pk();
            var p = pk.Stanica("Lukavac", drzavePrednost: new[] { "SRB" }, samoDrzave: new[] { "SRB" });
            Assert.IsNull(p.Id, "pogrešna stanica: " + p + " | " + p.Kandidati + " | " + p.Napomena);
            StringAssert.Contains(p.Napomena, "463");
            Assert.IsFalse(pk.NajbliziNazivi.Any(x => x.Contains("762")), string.Join(" | ", pk.NajbliziNazivi));
            var q = Pk().Stanica("Lukavac", drzavePrednost: new[] { "SRB" });
            Assert.AreEqual(463, q.Id, "bez filtera tačan naziv ostaje: " + q + " | " + q.Kandidati);
        }

        [TestMethod]
        public void RL433_pravilo_reci_i_dalje_vazi_bez_tacnog_naziva_druge_stanice()
        {
            var pk = Pk();
            var a = pk.Stanica("S GIOVANNI IN PERSICETO ITALIA S. GIOVANNI IN");
            Assert.AreEqual(415, a.Id, a + " | " + a.Kandidati);
            Assert.AreEqual(Pogodak.OsnovPraviloReci, a.Osnov);
            var b = Pk().Stanica("Lukavac Kolubarski", drzavePrednost: new[] { "SRB" }, samoDrzave: new[] { "SRB" });
            Assert.AreEqual(762, b.Id, b + " | " + b.Kandidati);
        }
    }
}
