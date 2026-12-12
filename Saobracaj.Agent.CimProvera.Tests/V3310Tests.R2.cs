using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Citanje;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.3.10 R2: testovi za pravila koja su bila „delimično“ (arhitektonska pravila nad izvornim kodom agenta).</summary>
    public partial class V3310Tests
    {
        /// <summary>Svi .cs fajlovi agenta (Jezgro + exe), bez bin/obj.</summary>
        private static (string put, string kod)[] KodAgenta() =>
            new[] { "Saobracaj.Agent.CimProvera.Jezgro", "Saobracaj.Agent.CimProvera" }
                .SelectMany(p => Directory.GetFiles(Path.Combine(V336Tests.Repo(), p), "*.cs", SearchOption.AllDirectories))
                .Where(f => !Regex.IsMatch(f, @"\\(bin|obj)\\"))
                .Select(f => (f, File.ReadAllText(f))).ToArray();

        [TestMethod]
        public void R2_121_agent_ne_pise_u_dbo_i_ne_prebacuje_u_najavu()
        {
            var kod = KodAgenta();
            Assert.IsTrue(kod.Length > 50);
            foreach (var (put, k) in kod)
            {
                Assert.IsFalse(Regex.IsMatch(k, @"(?i)\b(?:INSERT\s+(?:INTO\s+)?|UPDATE\s+|DELETE\s+(?:FROM\s+)?|MERGE\s+(?:INTO\s+)?)dbo\."), "upis u dbo: " + put);
                Assert.IsFalse(k.Contains("InsertNajava"), "InsertNajava: " + put);
                Assert.IsFalse(Regex.IsMatch(k, @"(?i)\b(?:INSERT|UPDATE|DELETE)\b[^;""]{0,40}\bPartnerji\b"), "upis u Partnerji: " + put);
            }
        }

        [TestMethod]
        public void R2_132_iz_sanduceta_se_nista_ne_brise()
        {
            foreach (var (put, k) in KodAgenta())
            {
                Assert.IsFalse(Regex.IsMatch(k, @"\bExpunge\w*\s*\("), "Expunge: " + put);
                Assert.IsFalse(Regex.IsMatch(k, @"MessageFlags\.Deleted"), "Deleted: " + put);
                Assert.IsFalse(Regex.IsMatch(k, @"\.MoveTo(?:Async)?\s*\("), "MoveTo: " + put);
                Assert.IsFalse(Regex.IsMatch(k, @"SpecialFolder\.Trash"), "Trash: " + put);
            }
        }

        [TestMethod]
        public void R2_114_agent_nikad_ne_pise_OMBroj()
        {
            foreach (var (put, k) in KodAgenta())
            {
                Assert.IsFalse(Regex.IsMatch(k, @"(?i)SET\s+[^;""]{0,80}\bOMBroj[12]?\s*="), "SQL upis OMBroj: " + put);
                Assert.IsFalse(Regex.IsMatch(k, @"Postavi\(\s*""OMBroj"), "Postavi OMBroj: " + put);
                // jedino dozvoljeno: brisanje vrednosti (= null) pri zbiru grupe
                foreach (Match m in Regex.Matches(k, @"V\[\s*""OMBroj[12]?""\s*\]\s*=\s*(?<v>[^;]+);"))
                    Assert.AreEqual("null", m.Groups["v"].Value.Trim(), put);
            }
        }

        [TestMethod]
        public void R2_101_prioritetne_rubrike_na_skenu_API_0_70()
        {
            CollectionAssert.AreEquivalent(new[] { "1", "4", "7", "10", "13", "16", "18", "21", "23", "24", "57", "62", "58a" }, LokalniCitac.PrioritetneRubrike.ToArray());
            Assert.AreEqual(0.70, LokalniCitac.PragApiPrioritetne, 1e-9);
        }
    }
}
