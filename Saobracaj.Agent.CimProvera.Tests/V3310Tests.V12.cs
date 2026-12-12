using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Agent.CimProvera.Model;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.3.10 V12 (#142, UID 3080): domaći K501 je uvek KP pošiljka – NIJE-KP se na K501 ne primenjuje.</summary>
    public partial class V3310Tests
    {
        [TestMethod]
        public void V12_K501_bez_Srbije_u_tekstu_nije_NIJE_KP()
        {
            MotorTests.Init(null);
            // kontrola: list bez ijednog znaka Srbije (nije K501) → NIJE-KP
            var bez = new MotorTests.Scenario { C = new CimList() };
            Assert.IsTrue(MotorTests.Svi(MotorTests.Proveri(bez)).Any(n => n.Pravilo == "NIJE-KP"), "kontrola");
            // isti prazan list po obrascu K501 → proverava se kao KP pošiljka (K-pravila), bez NIJE-KP
            var k501 = new MotorTests.Scenario { C = new CimList { Sablon = K501Citac.Sablon } };
            var r = MotorTests.Proveri(k501);
            Assert.IsFalse(MotorTests.Svi(r).Any(n => n.Pravilo == "NIJE-KP" || n.Pravilo == "KP-NESIGURNO"), string.Join(" | ", MotorTests.Svi(r).Select(n => n.Pravilo)));
            Assert.IsFalse(r.Listovi.Any(l => l.NijeKp));
        }
    }
}

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.3.10 B5 (3703): razlika neta istih kola između spiskova &gt; 1 % → INTERNO sa obe vrednosti.</summary>
    public partial class V3310Tests
    {
        [TestMethod]
        public void B5_razlika_neta_istih_kola_izmedju_spiskova()
        {
            var kola = Enumerable.Range(0, 11).Select(i => "3380" + i.ToString("00000000")).ToList();
            // „OM 4608“ (zadržan) 492,55 t, „reexport docs_11 wagons.pdf“ 599,90 t – ista 11 kola
            var stari = kola.ToDictionary(k => k, k => 492.55m / 11);
            var novi = kola.Select(k => (k, 599.90m / 11));
            var p = Baza.UpisUBazu.RazlikaNetaSpiskova(novi, stari, "reexport docs_11 wagons.pdf", "OM 4608.xlsx");
            Assert.IsNotNull(p);
            StringAssert.Contains(p, "11 kola");
            StringAssert.Contains(p, "492.55");
            StringAssert.Contains(p, "599.9");
            // razlika ≤ 1 % ili spisak bez neta – ništa
            Assert.IsNull(Baza.UpisUBazu.RazlikaNetaSpiskova(kola.Select(k => (k, 492.55m / 11 * 1.005m)), stari, "a", "b"));
            Assert.IsNull(Baza.UpisUBazu.RazlikaNetaSpiskova(kola.Select(k => (k, 0m)), stari, "a", "b"));
            StringAssert.Contains(V3310Tests.Kod("Saobracaj.Agent.CimProvera.Jezgro", "Baza", "UpisUBazu.cs"), "RazlikaNetaSpiskova(nove.Select(");
        }
    }
}
