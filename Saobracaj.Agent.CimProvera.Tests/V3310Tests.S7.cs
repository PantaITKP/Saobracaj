using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Agent.CimProvera.Pravila;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.3.10 S7: šifre carinskih dokumenata u r9 (820 T1, 830 izvozna deklaracija, MRN) su poznat oblik PDF primera.</summary>
    public partial class V3310Tests
    {
        [TestMethod]
        public void S7_r9_820_T1_830_i_MRN_nisu_nepoznate_reci_primera()
        {
            var put = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "pravila", "cim_validation_rules.json");
            var pravila = PravilaSkup.IzTeksta(File.ReadAllText(put), put);
            var s = new MotorTests.Scenario();
            var u = new UlazProvere { Dokumenti = new List<Dokument> { new Dokument { Tip = TipDokumenta.Cim, Fajl = "cim.pdf", Izvor = "tekst", Strane = { 1 }, Cim = { s.C } } }, RezimKp = "spoljni", ReferentniDatum = new DateTime(2026, 12, 11), Prag = 0.7 };
            var k = new Kontekst(s.C, u.Dokumenti[0], u, pravila);
            // dopune iz loga 11.12. (15 WARN-ova)
            foreach (var d in new[] { "820 T1", "820 T1 26SK526402637204B7", "830 Izvozna deklaracija 26BA01030102362825, 820 T1", "830 Izvozna deklaracija, 820 T1 26RS017345NAMYLB8S" })
                Assert.AreEqual(0, Dopune.NepoznateReci(new Nalaz { Dopuna = d }, k).Count, d + ": " + string.Join(", ", Dopune.NepoznateReci(new Nalaz { Dopuna = d }, k)));
            // stvarno nepoznata reč i dalje daje WARN
            CollectionAssert.AreEqual(new[] { "Pera" }, Dopune.NepoznateReci(new Nalaz { Dopuna = "820 T1 Pera" }, k));
            Assert.IsTrue(Dopune.OblikMrn("26RS017345NAMYLB8S"));
            Assert.IsFalse(Dopune.OblikMrn("Marković"));
            Assert.IsFalse(Dopune.OblikMrn("26RS"));
        }
    }
}
