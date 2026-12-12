using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Agent.CimProvera.Pravila;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.3.10 C4 (#98, J2 7.12.): KP7-INFO (platilac za deonicu SRB nije KP) ide samo u INTERNO, pošiljaocu ni kao informacija.</summary>
    public partial class V3310Tests
    {
        [TestMethod]
        public void C4_KP7_INFO_samo_interno()
        {
            MotorTests.Init(null);   // pravila se učitavaju u ClassInitialize klase MotorTests (i kada se pokreće samo V3310)
            var r = MotorTests.Proveri(new MotorTests.Scenario());
            var info = MotorTests.Svi(r).Single(n => n.Pravilo == "KP7-INFO");
            Assert.AreEqual("Platilac za deonicu kroz Srbiju: Lokomotiva d.o.o.", info.Tekst);
            Assert.IsTrue(info.SamoInterno, "pošiljaocu se ne javlja");
            Assert.AreEqual(Tezina.Info, info.Tezina);
            Assert.IsTrue(r.Ispravan);
        }
    }
}
