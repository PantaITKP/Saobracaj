using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Agent.CimProvera.Pravila;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>
    /// v3.2.4 (G, odluka 26.11.): pečat odlučuje o težini i za r29 datum u budućnosti (CUV 26X621), r25 masa nije upisana (Eurolog CIM 280) i X26
    /// spisak naveden u r9 a nije priložen – bez pečata upozorenje uz „Posle overe (pečat prevoznika) ovo će se smatrati greškom.“, sa pečatom
    /// greška, nesigurno – upozorenje + INTERNO. R29 i X25 su jedan nalaz.
    /// </summary>
    public partial class MotorTests
    {
        private const string PosleOvere = "Posle overe (pečat prevoznika) ovo će se smatrati greškom.";

        private static Nalaz Glavni(RezultatProvere r, string pravilo) => Svi(r).Single(n => n.Pravilo == pravilo && !n.SamoInterno);

        private static Scenario SaPecatom(Scenario s, double mastilo) { s.IzvorCim = "ocr"; s.C.MastiloR58a = mastilo; return s; }

        private static Scenario Buducnost() { var s = new Scenario(); s.C.R29.Datum = "2026-11-16"; s.C.R16.Datum = "2026-11-16"; return s; }

        [TestMethod]
        public void G_r29_buducnost_bez_pecata_upozorenje_sa_pecatom_greska()
        {
            var bez = Proveri(Buducnost());
            var n = Glavni(bez, "R29");
            Assert.AreEqual(Tezina.Upozorenje, n.Tezina, Opis(bez));
            StringAssert.Contains(n.Tekst, PosleOvere);
            Assert.IsFalse(Ima(bez, "X25"), "R29 i X25 su jedan nalaz");

            var sa = Proveri(SaPecatom(Buducnost(), 0.06));
            var g = Glavni(sa, "R29");
            Assert.AreEqual(Tezina.Greska, g.Tezina, Opis(sa));
            Assert.IsFalse(g.Tekst.Contains("Posle overe"));
            Assert.IsFalse(Ima(sa, "X25"));

            var nes = Proveri(SaPecatom(Buducnost(), 0.012));
            Assert.AreEqual(Tezina.Upozorenje, Glavni(nes, "R29").Tezina, Opis(nes));
            Assert.IsTrue(Svi(nes).Any(x => x.Pravilo == "R29" && x.SamoInterno && x.Tekst.Contains("pečat nije pouzdano prepoznat")), Opis(nes));
        }

        [TestMethod]
        public void G_r25_masa_nije_upisana_po_overi()
        {
            Scenario BezMase() { var s = new Scenario(); s.C.R25 = F(new Masa(), "Tara: ……  Netto: ……  Bruto: ……"); s.C.R25.Status = StatusRubrike.Oznake; return s; }
            var bez = Proveri(BezMase());
            var n = Glavni(bez, "R25-MASA");
            Assert.AreEqual(Tezina.Upozorenje, n.Tezina, Opis(bez));
            StringAssert.Contains(n.Tekst, PosleOvere);
            var sa = Proveri(SaPecatom(BezMase(), 0.06));
            Assert.AreEqual(Tezina.Greska, Glavni(sa, "R25-MASA").Tezina, Opis(sa));
        }

        [TestMethod]
        public void G_X26_spisak_naveden_a_nije_prilozen_po_overi()
        {
            var bez = new Scenario(); Kvarovi["X26"](bez); bez.C.ElektronskiIspis = false; bez.C.NapomenaIspisa = false;
            var r = Proveri(bez);
            var n = Glavni(r, "X26");
            Assert.AreEqual(Tezina.Upozorenje, n.Tezina, Opis(r));
            StringAssert.Contains(n.Tekst, PosleOvere);
            var sa = new Scenario(); Kvarovi["X26"](sa); sa.C.ElektronskiIspis = false; sa.C.NapomenaIspisa = false; SaPecatom(sa, 0.06);
            var rs = Proveri(sa);
            Assert.AreEqual(Tezina.Greska, Glavni(rs, "X26").Tezina, Opis(rs));
        }
    }
}
