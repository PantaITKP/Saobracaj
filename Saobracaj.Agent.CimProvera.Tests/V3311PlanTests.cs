using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Prilozi;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.3.11 A5/A8: nedeljni plan šatla Novi Sad – Herne (UID 3263 „week 50 UPD 3“, 3326 „week 50 UPD 4“) i oznaka voza „SAD-HER 89“.</summary>
    [TestClass]
    public class V3311PlanTests
    {
        private const string Folder = @"C:\Users\Stefan\Desktop\Testiranje\_Provera_3.3\plan_3311";

        private static PlanNedelje Plan(string ime)
        {
            var put = Path.Combine(Folder, ime);
            if (!File.Exists(put)) Assert.Inconclusive("nema fajla " + put);
            return NedeljniPlanCitac.Procitaj(ExcelCitac.VidljiviRedovi(File.ReadAllBytes(put)));
        }

        /// <summary>code-review 3.3.11: datum plana kao tekst „05.12.2026 14:30“ je 5. decembar (dd.MM), ne 12. maj; ćelija datuma (invarijantni oblik) i dalje radi.</summary>
        [TestMethod]
        public void A5_datum_plana_dd_MM_pre_invarijantnog()
        {
            Assert.AreEqual(new DateTime(2026, 12, 5, 14, 30, 0), NedeljniPlanCitac.Datum("05.12.2026 14:30"));
            Assert.AreEqual(new DateTime(2026, 12, 5), NedeljniPlanCitac.Datum("5.12.2026"));
            Assert.AreEqual(new DateTime(2026, 12, 5, 14, 30, 0), NedeljniPlanCitac.Datum("12/05/2026 14:30:00"));
            Assert.IsNull(NedeljniPlanCitac.Datum("31.31.2026"));
        }

        [TestMethod]
        public void A5_oznaka_satla_normalizacija()
        {
            foreach (var t in new[] { "SAD-HER 89", "SAD-HER89", "sad - her 89", "Folder SAD-HER 89 docs" })
                Assert.AreEqual("SADHER89", NedeljniPlanCitac.OznakaSatla(t), t);
            Assert.AreEqual("HERSAD91", NedeljniPlanCitac.OznakaSatla("RE: Folder HER-SAD 91"));
            Assert.AreEqual("", NedeljniPlanCitac.OznakaSatla("KP 42/26"));
            Assert.AreEqual("", NedeljniPlanCitac.OznakaSatla("284F"));
            Assert.AreEqual("", NedeljniPlanCitac.OznakaSatla("SADHER 89"), "bez crtice nije oznaka šatla (premalo sigurno)");
        }

        [TestMethod]
        public void A5_plan_week_50_UPD_3_pet_vozova_sa_datumima_i_predajom()
        {
            var p = Plan("Novi Sad - Herne plan week 50 UPD 3.xlsx");
            Assert.IsNotNull(p);
            Assert.AreEqual(50, p.Nedelja); Assert.AreEqual(2026, p.Godina);
            var o = p.Stavke.Select(s => s.OznakaNorm + "@" + s.Datum.ToString("dd.MM")).OrderBy(x => x).ToArray();
            CollectionAssert.AreEqual(new[] { "HERSAD91@10.12", "HERSAD92@12.12", "HERSAD93@14.12", "SADHER89@07.12", "SADHER91@12.12" }, o, string.Join(", ", o));
            var h92 = p.Stavke.Single(s => s.OznakaNorm == "HERSAD92");
            Assert.AreEqual("Wanne-Eickel", h92.Od); Assert.AreEqual("Novi Sad", h92.Do);
            Assert.AreEqual(new DateTime(2026, 12, 14, 2, 0, 0), h92.Vreme, "ARR Subotice iz LOCO PLAN");
            StringAssert.StartsWith(h92.VremeMesto, "ARR Subotic");
            Assert.IsTrue(p.Stavke.All(s => s.Status == 'P'));
        }

        [TestMethod]
        public void A5_plan_week_50_UPD_4_SAD_HER_92_umesto_91()
        {
            var p = Plan("Novi Sad - Herne plan week 50 UPD 4.xlsx");
            Assert.IsNotNull(p);
            // nedeljni plan: „SAD-HER 92“ u koloni J (MO 14.12.) – u LOCO PLAN-u ga nema (ispravljeno očekivanje: ranije pogrešno 12.12.)
            Assert.IsTrue(p.Stavke.Any(s => s.OznakaNorm == "SADHER92" && s.Datum == new DateTime(2026, 12, 14)), string.Join(", ", p.Stavke.Select(s => s.Oznaka + " " + s.Datum.ToString("dd.MM"))));
            Assert.IsFalse(p.Stavke.Any(s => s.OznakaNorm == "SADHER91"));
        }

        [TestMethod]
        public void A5_isti_voz_oznaka_satla_i_broj_sa_lista()
        {
            Assert.IsTrue(Baza.UpisUBazu.IstiVoz("HERSAD92", "92"));
            Assert.IsTrue(Baza.UpisUBazu.IstiVoz("92", "HERSAD92"));
            Assert.IsTrue(Baza.UpisUBazu.IstiVoz("284F", "284"));
            Assert.IsFalse(Baza.UpisUBazu.IstiVoz("HERSAD92", "91"));
            Assert.IsFalse(Baza.UpisUBazu.IstiVoz("HERSAD92", "SADHER92"), "suprotan smer nije isti voz");
            Assert.AreEqual("HERSAD92", Baza.UpisUBazu.VozIzReference("HER-SAD92"));
            Assert.AreEqual("284", Baza.UpisUBazu.VozIzReference("284F"));
        }

        /// <summary>A5: iz plana posao otvara samo dolazak u Srbiju koji nije prošao; odlazak (SAD-HER) i prošli voz – samo izmena postojećeg posla.</summary>
        [TestMethod]
        public void A5_stavke_plana_dolazak_otvara_odlazak_i_prosli_samo_izmena()
        {
            var p = Plan("Novi Sad - Herne plan week 50 UPD 3.xlsx");
            var st = Baza.UpisUBazu.StavkePlana(p, "x.xlsx", new DateTime(2026, 12, 11, 15, 17, 0), t => t.Trim() == "Novi Sad");
            var otvara = st.Where(x => !x.samoIzmena).Select(x => x.s.Voz).OrderBy(x => x).ToArray();
            CollectionAssert.AreEqual(new[] { "HERSAD91", "HERSAD92", "HERSAD93" }, otvara, string.Join(", ", st.Select(x => x.s.Voz + ":" + x.zasto)));
            Assert.IsTrue(st.Where(x => x.s.Voz.StartsWith("SADHER")).All(x => x.samoIzmena && x.zasto.Contains("1.1.1") || x.zasto.Contains("prošao")));
            var h92 = st.Single(x => x.s.Voz == "HERSAD92").s;
            Assert.AreEqual(new DateTime(2026, 12, 14, 2, 0, 0), h92.Predaja); Assert.IsFalse(h92.PredajaBezSata);
        }

        [TestMethod]
        public void A5_plan_nije_spisak_ni_najava_bez_naslova()
        {
            Assert.IsFalse(NedeljniPlanCitac.JePlan(new[] { new[] { "Week 50/2026" }, new[] { "Novi Sad", "Herne" } }));
            Assert.IsNull(NedeljniPlanCitac.Procitaj(new[] { new[] { "WEEK PLAN: X" }, new[] { "Week 50/2026" } }));
        }
    }
}
