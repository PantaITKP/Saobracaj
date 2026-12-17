using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.5.0 – Q2 (odluka 17.12. 08:18, R-L558): Kukujevci 384 i 1525 su 1572 „Kukujevci - Erdevik“ – zamenljiv fajl pravila\stanice_kanonske.csv.</summary>
    [TestClass]
    public class V350StaniceTests
    {
        [TestMethod, TestCategory("V350")]
        public void Q2_fajl_kanonskih_stanica_je_u_izlazu_i_vodi_na_1572()
        {
            Assert.IsTrue(File.Exists(Sifarnici.FajlKanonskih), Sifarnici.FajlKanonskih);
            var k = Sifarnici.KanonskeStanice(Sifarnici.FajlKanonskih);
            Assert.AreEqual(1572, k[384]);
            Assert.AreEqual(1572, k[1525]);
        }

        [TestMethod, TestCategory("V350")]
        public void Q2_naziv_sifra_i_sinonim_stare_stanice_vode_na_kanonsku()
        {
            var s = new Sifarnici();
            s.Stanice.Add(new StanicaZapis { Id = 384, Opis = "Kukujevci", Kod = "16511" });
            s.Stanice.Add(new StanicaZapis { Id = 1572, Opis = "Kukujevci - Erdevik" });
            s.Stanice.Add(new StanicaZapis { Id = 55, Opis = "Bor" });
            s.Sinonimi.Add(new SinonimZapis { Tip = "STANICA", Tekst = "KUKUJEVCI ST", CiljniId = 1525 });
            s.Sinonimi.Add(new SinonimZapis { Tip = "PARTNER", Tekst = "X", CiljniId = 384 });
            s.StaroUNovo[999] = 384;
            Sifarnici.PrimeniKanonske(s, new Dictionary<int, int> { [384] = 1572, [1525] = 1572 });
            Assert.IsTrue(s.Stanice.Where(x => x.Opis.StartsWith("Kukujevci")).All(x => x.Id == 1572));
            Assert.AreEqual(55, s.Stanice.Single(x => x.Opis == "Bor").Id, "druge stanice se ne menjaju");
            Assert.AreEqual(1572, s.Sinonimi.Single(x => x.Tip == "STANICA").CiljniId);
            Assert.AreEqual(384, s.Sinonimi.Single(x => x.Tip == "PARTNER").CiljniId, "sinonim partnera nije stanica");
            Assert.AreEqual(1572, s.StaroUNovo[999]);
            Assert.AreEqual(1572, s.Duplikati[384]);
            Assert.AreEqual(1572, s.Duplikati[1525]);
        }

        [TestMethod, TestCategory("V350")]
        public void Q2_bez_fajla_nema_promene()
        {
            Assert.AreEqual(0, Sifarnici.KanonskeStanice(Path.Combine(Path.GetTempPath(), "nema_ovog_fajla_350.csv")).Count);
        }
    }
}
