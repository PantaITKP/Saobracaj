using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>
    /// v3.3.11 D7 (#135, K25): prilozi spojenog posla (dokumenti obe grupe) idu u podfoldere <c>pravac1</c> / <c>pravac2</c> po <c>tmpDokument.Grupa</c>;
    /// dokument bez grupe ostaje u korenu foldera posla. Premeštanje postojećih: suva provera (spisak), kopija, provera heša, pa uklanjanje.
    /// </summary>
    [TestClass]
    public class V3311D7Tests
    {
        private string koren;
        private static byte[] B(string s) => Encoding.UTF8.GetBytes(s);

        [TestInitialize] public void Init() { koren = Path.Combine(Path.GetTempPath(), "cim_d7_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(koren); }
        [TestCleanup] public void Kraj() { try { Directory.Delete(koren, true); } catch (IOException) { } }

        [TestMethod, TestCategory("V3311")]
        public void D7_folder_pravca_i_provera_foldera_posla()
        {
            var p = new PriloziPosla(koren);
            Assert.AreEqual(Path.Combine(koren, "1931"), p.FolderPosla(1931, null));
            Assert.AreEqual(Path.Combine(koren, "1931", "pravac2"), p.FolderPosla(1931, 2));
            Assert.AreEqual(Path.Combine(koren, PriloziPosla.BezPosla), p.FolderPosla(null, 1), "dokument bez posla nema pravac");
            // bez pravca: koren posla ili bilo koji podfolder pravca je „u folderu posla“
            Assert.IsTrue(p.UFolderuPosla(Path.Combine(koren, "1931", "pravac1", "CIM.pdf"), 1931));
            Assert.IsTrue(p.UFolderuPosla(Path.Combine(koren, "1931", "CIM.pdf"), 1931));
            Assert.IsFalse(p.UFolderuPosla(Path.Combine(koren, "1931", "drugo", "CIM.pdf"), 1931));
            Assert.IsFalse(p.UFolderuPosla(Path.Combine(koren, "4543", "pravac1", "CIM.pdf"), 1931));
            // sa pravcem: samo taj podfolder
            Assert.IsTrue(p.UFolderuPosla(Path.Combine(koren, "1931", "pravac2", "CIM.pdf"), 1931, 2));
            Assert.IsFalse(p.UFolderuPosla(Path.Combine(koren, "1931", "CIM.pdf"), 1931, 2));
            Assert.IsFalse(p.UFolderuPosla(Path.Combine(koren, "1931", "pravac1", "CIM.pdf"), 1931, 2));
        }

        [TestMethod, TestCategory("V3311")]
        public void D7_pravac_samo_za_spojen_posao_i_poznatu_grupu()
        {
            Assert.AreEqual(1, PriloziPosla.PravacPriloga(1, true));
            Assert.AreEqual(2, PriloziPosla.PravacPriloga(2, true));
            Assert.IsNull(PriloziPosla.PravacPriloga(2, false), "posao samo jedne grupe – bez podfoldera");
            Assert.IsNull(PriloziPosla.PravacPriloga(null, true), "dokument bez grupe (spisak) – koren posla");
            Assert.IsNull(PriloziPosla.PravacPriloga(0, true));
        }

        [TestMethod, TestCategory("V3311")]
        public void D7_premestanje_u_pravac_istog_posla_bez_beleske()
        {
            var p = new PriloziPosla(koren);
            var (stari, _) = p.Smesti(p.FolderPosla(1931), "CIM povratak.pdf", B("cim2"), new DateTime(2026, 12, 1, 8, 0, 0));
            var novi = p.Prebaci(stari, 1931, new DateTime(2026, 12, 1, 8, 0, 0), null, 2);
            Assert.AreEqual(Path.Combine(koren, "1931", "pravac2", "CIM povratak.pdf"), novi);
            Assert.IsFalse(File.Exists(stari));
            Assert.AreEqual("cim2", File.ReadAllText(novi));
            Assert.AreEqual(0, Directory.GetFiles(Path.Combine(koren, "1931"), "PREBACENO_U_*").Length, "premeštanje u pravac istog posla nije prebacivanje u drugi posao");
        }

        [TestMethod, TestCategory("V3311")]
        public void D7_plan_premestanja_postojecih_priloga()
        {
            var p = new PriloziPosla(koren);
            var dok = new List<(int id, int job, int? grupa, string put)>
            {
                (1, 1931, 1, Path.Combine(koren, "1931", "CIM dolazak.pdf")),
                (2, 1931, 2, Path.Combine(koren, "1931", "CIM povratak.pdf")),
                (3, 1931, null, Path.Combine(koren, "1931", "spisak.xlsx")),
                (4, 1931, 2, Path.Combine(koren, "1931", "pravac2", "vec.pdf")),
                (5, 2296, 1, Path.Combine(koren, "2296", "CIM.pdf")),
            };
            var plan = PriloziPosla.PlanPravaca(p, dok, new HashSet<int> { 1931 });
            CollectionAssert.AreEquivalent(new[] { 1, 2 }, plan.Select(x => x.id).ToList(), "spisak bez grupe, već premešten i posao jedne grupe se ne diraju");
            Assert.AreEqual(Path.Combine(koren, "1931", "pravac1", "CIM dolazak.pdf"), plan.Single(x => x.id == 1).cilj);
            Assert.AreEqual(Path.Combine(koren, "1931", "pravac2", "CIM povratak.pdf"), plan.Single(x => x.id == 2).cilj);
        }
    }
}
