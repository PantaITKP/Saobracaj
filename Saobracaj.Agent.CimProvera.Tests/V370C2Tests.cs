using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>
    /// v3.7.0 – C2 (M6): nevezani događaji čekaju posao svoje niti (stanje\dogadjaji_niti.json). Primeri iz rezultata servera 1.–21.12.:
    /// „Info: SAD-HER 83“ → 1794, „Voz 006BARNIS26 // Bar - Nis“ → 3477, „Aviso next Surcin Train (SURC015)“ → 2612; opšti naslovi
    /// („Kopija Nova najava KP.xlsx“, „Aviso DBCRo - KP 12.12.2026“, „Unos partnera“, „WEEK 50 PLAN“) ne vezuju po naslovu.
    /// </summary>
    [TestClass]
    public class V370C2Tests
    {
        private static readonly DateTime T0 = DateTime.Now.Date.AddHours(10);

        [TestMethod]
        public void C2_opsti_naslov_ne_vezuje_po_naslovu()
        {
            foreach (var n in new[] { "kopija nova najava kp.xlsx", "aviso dbcro - kp 12.12.2026", "unos partnera", "update 3 week 50 - plan - lkw walter novi sad-herne",
                                      "pozicije kola sa rid materijom 01.12.2026.", "info", "voz", "" })
                Assert.IsTrue(CekajuciDogadjajiNiti.OpstaNit(UpisUBazu.NaslovNiti(n)), n);
        }

        [TestMethod]
        public void C2_naslov_sa_oznakom_voza_ili_relacijom_vezuje()
        {
            foreach (var n in new[] { "Info: SAD-HER 83", "RE: Voz 006BARNIS26 // Bar - Nis", "Aviso next Surcin Train (SURC015)", "Customs documents: 26G742",
                                      "Aviso vlak 44280/08", "Šabac - Visonta Erőmü", "Empty train from Prahovo", "Zaduženje ID 1757 Glinica",
                                      "Plan SAD-HER 94" })
                Assert.IsFalse(CekajuciDogadjajiNiti.OpstaNit(UpisUBazu.NaslovNiti(n)), n);
        }

        private static CekajuciDogadjajiNiti C(string naslov, DateTime kada, string izvor = "Agent", params string[] poruke) =>
            new CekajuciDogadjajiNiti { Ids = { 101, 102 }, Nit = UpisUBazu.NaslovNiti(naslov), Primljeno = kada, Izvor = izvor, Uid = 4000, Poruke = poruke.ToList() };

        [TestMethod]
        public void C2_nit_po_naslovu_u_14_dana_istog_izvora()
        {
            var l = new List<CekajuciDogadjajiNiti> { C("Info: SAD-HER 83", T0.AddDays(-3), "Agent", "a1@x") };
            Assert.AreEqual(1, CekajuciDogadjajiNiti.IzNiti(l, UpisUBazu.NaslovNiti("RE: Info: SAD-HER 83"), "b1@y", null, T0, "Agent").Count, "isti naslov niti");
            Assert.AreEqual(0, CekajuciDogadjajiNiti.IzNiti(l, UpisUBazu.NaslovNiti("RE: Info: SAD-HER 84"), "b1@y", null, T0, "Agent").Count, "drugi voz");
            Assert.AreEqual(0, CekajuciDogadjajiNiti.IzNiti(l, UpisUBazu.NaslovNiti("RE: Info: SAD-HER 83"), "b1@y", null, T0.AddDays(20), "Agent").Count, "posle 14 dana");
            Assert.AreEqual(0, CekajuciDogadjajiNiti.IzNiti(l, UpisUBazu.NaslovNiti("RE: Info: SAD-HER 83"), "b1@y", null, T0, "Provera").Count, "drugi izvor");
        }

        [TestMethod]
        public void C2_opsta_nit_samo_po_message_id()
        {
            var l = new List<CekajuciDogadjajiNiti> { C("Aviso DBCRo - KP 12.12.2026", T0.AddDays(-1), "Agent", "aviso1@dbcro", "koren@dbcro") };
            var nit = UpisUBazu.NaslovNiti("RE: Aviso DBCRo - KP 12.12.2026");
            Assert.AreEqual(0, CekajuciDogadjajiNiti.IzNiti(l, nit, "x@kp", new[] { "drugi@dbcro" }, T0, "Agent").Count, "opšti naslov bez reference");
            Assert.AreEqual(1, CekajuciDogadjajiNiti.IzNiti(l, nit, "x@kp", new[] { "<aviso1@dbcro>" }, T0, "Agent").Count, "odgovor na tu poruku");
            Assert.AreEqual(1, CekajuciDogadjajiNiti.IzNiti(l, nit, "x@kp", new[] { "KOREN@dbcro" }, T0, "Agent").Count, "ista nit (zajednički koren)");
        }

        [TestMethod]
        public void C2_dva_voza_u_naslovu_ne_cekaju_nit()
        {
            Assert.IsTrue(CekajuciDogadjajiNiti.ViseVozova(UpisUBazu.NaslovNiti("RE: HER-SAD 95 / SAD-HER 94")));
            Assert.IsFalse(CekajuciDogadjajiNiti.ViseVozova(UpisUBazu.NaslovNiti("RE: HER-SAD 95 locomotive usage HU+SRB")));
            CollectionAssert.AreEqual(new[] { "SADHER83" }, CekajuciDogadjajiNiti.OznakeNiti(UpisUBazu.NaslovNiti("RE: info: SAD-HER 83")));
        }

        [TestMethod]
        public void C2_veza_po_oznaci_voza_reference_posla()
        {
            var c = C("Folder SAD-HER 88", T0.AddDays(-2), "Agent", "f88@x"); c.Oznaka = "SADHER88";
            var l = new List<CekajuciDogadjajiNiti> { c };
            Assert.AreEqual(1, CekajuciDogadjajiNiti.IzNiti(l, UpisUBazu.NaslovNiti("CIM SAD-HER 88"), "z@y", null, T0, "Agent", "SAD-HER 88").Count, "referenca posla = oznaka niti");
            Assert.AreEqual(0, CekajuciDogadjajiNiti.IzNiti(l, UpisUBazu.NaslovNiti("CIM SAD-HER 88"), "z@y", null, T0, "Agent", "HER-SAD87").Count, "šatl povratak nije ista oznaka (N22 – samo predlog)");
            Assert.AreEqual(0, CekajuciDogadjajiNiti.IzNiti(l, UpisUBazu.NaslovNiti("CIM"), "z@y", null, T0, "Agent", "KP 42/26").Count, "referenca ugovora");
        }

        [TestMethod]
        public void C2_stanje_cuva_i_brise_istekle()
        {
            var f = Path.Combine(Path.GetTempPath(), "c2_" + Guid.NewGuid().ToString("N"));
            try
            {
                CekajuciDogadjajiNiti.Sacuvaj(f, new List<CekajuciDogadjajiNiti> { C("Info: SAD-HER 83", T0, "Agent", "a@x"), C("Info: SAD-HER 70", T0.AddDays(-30), "Agent", "b@x") }, T0);
                var l = CekajuciDogadjajiNiti.Ucitaj(f);
                Assert.AreEqual(1, l.Count);
                Assert.AreEqual("a@x", l[0].Poruke[0]);
                CollectionAssert.AreEqual(new[] { 101, 102 }, l[0].Ids);
            }
            finally { try { Directory.Delete(f, true); } catch { } }
        }
    }
}
