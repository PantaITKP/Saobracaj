using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agenti_jobs;
using Saobracaj.Planiranje.TmpPlan;

namespace Saobracaj.Planiranje.Tests
{
    // Dispečerski plan: godina najave, težine u tekstu i zeleno označeni delovi.
    [TestClass]
    public class PlanTezineTests
    {
        private const string N = "\u00A0";
        private static readonly DateTime Dec = new DateTime(2026, 12, 31), Jan = new DateTime(2027, 1, 2);

        private static Dictionary<int, decimal?> T(params object[] x)
        {
            var d = new Dictionary<int, decimal?>();
            for (int i = 0; i < x.Length; i += 2) d[(int)x[i]] = x[i + 1] == null ? (decimal?)null : Convert.ToDecimal(x[i + 1]);
            return d;
        }

        private static string D(string tekst, Dictionary<int, decimal?> t, DateTime? dan = null) { return PlanTezine.Dodaj(tekst, dan ?? Dec, t).Tekst; }

        private static string Brojevi(string tekst) { return string.Join(";", PlanTezine.Grupe(tekst).Select(g => string.Join("/", g.Brojevi))); }

        [TestMethod]
        public void Godina_najave_u_decembru_i_januaru()
        {
            var ima = new HashSet<int> { 261552, 261623, 270001, 260001, 260002 };
            Func<string, DateTime, int?> nadji = (b, d) => BrojNajave.Nadji(b, d, ima.Contains);
            Assert.AreEqual(261552, nadji("1552", Dec));
            Assert.AreEqual(261552, nadji("1552", Jan), "u januaru najava iz decembra");
            foreach (string b in new[] { "1", "001", "0001" })
            {
                Assert.AreEqual(270001, nadji(b, Jan), "tekuća godina ima prednost");
                Assert.AreEqual(260001, nadji(b, Dec), "sledeća godina se ne pretpostavlja");
            }
            Assert.AreEqual(260002, nadji("002", Jan));
            Assert.AreEqual(260001, nadji("260001", Jan), "pun broj važi tačno kako piše");
            Assert.IsNull(nadji("250001", Jan));
            Assert.IsNull(nadji("9999", Jan));
            CollectionAssert.AreEqual(new[] { 1, 990001 }, BrojNajave.Kandidati("1", new DateTime(2100, 1, 1)));
            foreach (string los in new[] { "", null, "0", "000", "12345", "1234567", "12a" }) Assert.AreEqual(0, BrojNajave.Kandidati(los, Jan).Length);
        }

        [TestMethod]
        public void Oblici_pisanja_broja_najave()
        {
            foreach (string s in new[] { "(ID 1552)", "(ID: 1552)", "(ID1552)", "(id 1552)", "(ID. 1552)", "ID 1552 do Šida" }) Assert.AreEqual("1552", Brojevi(s), s);
            foreach (string s in new[] { "(ID 1552/1589)", "(ID 1552, 1589)", "(ID 1552 + 1589)", "(ID 1552 i 1589)", "(ID 1552/ID 1589)", "(ID 1552 i ID: 1589)" }) Assert.AreEqual("1552/1589", Brojevi(s), s);
            Assert.AreEqual("1867", Brojevi("22 Za praz. (ID 1867, EuroGas) do Ralje"));
            Assert.AreEqual("1552", Brojevi("(ID 1552) i 647-001 do Rume"));
            Assert.AreEqual("1552", Brojevi("ID 1552, 647-001 do Rume"));
            Assert.AreEqual("1552", Brojevi("ID 1552 i 30 Ua praz."));
            Assert.AreEqual("1552", Brojevi("ID 1552, 120 t"));
            Assert.AreEqual("1552/1589", Brojevi("ID 1552/1589 prazna kola"));
            Assert.AreEqual("1552", Brojevi("ID 1552/1200 t"));
            Assert.AreEqual("1552;1553", Brojevi("prevlači ID 1552 do Šida, pa ID 1553 do Rume"));
            Assert.AreEqual("", Brojevi("647-001 vuče 22 Za. Vid 1552. ID 12345."));
        }

        [TestMethod]
        public void Tezina_se_upisuje_iza_broja_ili_zagrade()
        {
            var t = T(261552, 1200.4m, 261589, 980);
            Assert.AreEqual("vuče 18 Ea (ID 1552) [1.200" + N + "t] do Šida.", D("vuče 18 Ea (ID 1552) do Šida.", t));
            Assert.AreEqual("ID 1552 [1.200" + N + "t] do Šida", D("ID 1552 do Šida", t));
            Assert.AreEqual("(ID 1552/1589) [ukupno 2.180" + N + "t: 1552 = 1.200, 1589 = 980] do Šida", D("(ID 1552/1589) do Šida", t));
            Assert.AreEqual("(ID 1552, EuroGas) [1.200" + N + "t].", D("(ID 1552, EuroGas).", t));
        }

        [TestMethod]
        public void Bez_tezine_i_nepostojeca_najava_se_prijavljuju_a_tekst_ostaje()
        {
            var t = T(261552, 1200, 261589, null, 261590, 0);
            PlanSaTezinama r = PlanTezine.Dodaj("(ID 1552/1589/1700), (ID 1590), (ID 1700)", Dec, t);
            Assert.AreEqual("(ID 1552/1589/1700) [1552 = 1.200" + N + "t], (ID 1590), (ID 1700)", r.Tekst);
            Assert.AreEqual("1589,1590", string.Join(",", r.BezTezine));
            Assert.AreEqual("1700", string.Join(",", r.NijeNadjena));
            StringAssert.Contains(r.Poruka(), "Najava nije nađena: 1700.");
        }

        [TestMethod]
        public void Ponovljeno_cuvanje_ne_menja_tekst_a_promena_se_osvezava()
        {
            var t = T(261552, 1200, 261589, 980);
            foreach (string s in new[] { "(ID 1552) do Šida (ID 1552/1589) do Rume", "ID 1552", "ID 1552/1589, pa ID 1589 do Rume", "(ID 1552/1700) x" })
            {
                string a = D(s, t);
                Assert.AreEqual(a, D(a, t));
                Assert.AreEqual(s, PlanTezine.Ukloni(a));
                Assert.AreEqual(a, D(a.Replace(N, " "), t), "dodatak kopiran kroz program koji gubi neprelomivi razmak");
            }
            string pre = D("(ID 1552) do Šida", t);
            Assert.AreEqual("(ID 1552) [1.350" + N + "t] do Šida", D(pre, T(261552, 1350)));
            Assert.AreEqual("(ID 1589) [980" + N + "t] do Šida", D(pre.Replace("1552", "1589"), t));
            Assert.AreEqual("vuče do Šida", D(pre.Replace("(ID 1552)", "vuče"), t), "bez broja najave nema ni težine");
        }

        [TestMethod]
        public void Rucno_upisana_masa_ostaje()
        {
            var t = T(261552, 1200);
            Assert.AreEqual("(ID 1552) [1.200" + N + "t] [900 t] do Šida, 1.200 t, [Šid]", D("(ID 1552) [900 t] do Šida, 1.200 t, [Šid]", t));
            Assert.AreEqual("bez najave [900 t]", D("bez najave [900 t]", t));
        }

        [TestMethod]
        public void Najava_sledece_godine_u_planu()
        {
            var t = T(270001, 1000, 260001, 2000, 261552, 1200);
            Assert.AreEqual("(ID 001) [1.000" + N + "t] (ID 1552) [1.200" + N + "t] (ID 260001) [2.000" + N + "t]", D("(ID 001) (ID 1552) (ID 260001)", t, Jan));
            CollectionAssert.IsSubsetOf(new[] { 270001, 260001, 271552, 261552 }, PlanTezine.Kandidati("(ID 001) (ID 1552)", Jan));
        }

        private static string Prenos(string stari, string novi, string oznaceno, bool sTezinom = false)
        {
            int i = stari.IndexOf(oznaceno, StringComparison.Ordinal), s, d;
            Assert.IsTrue(i >= 0);
            return new PrenosOznaka(stari, novi).Prenesi(i, oznaceno.Length, out s, out d) ? novi.Substring(s, d) : null;
        }

        [TestMethod]
        public void Oznake_se_prenose_kroz_dodavanje_promenu_i_brisanje_tezine()
        {
            string bez = "A vuče 18 Ea (ID 1552) do Šida. B ide (ID 1589) do Rume.";
            string sa = D(bez, T(261552, 1200, 261589, 980)), druga = D(bez, T(261552, 1350, 261589, 980));
            Assert.AreEqual("A vuče", Prenos(bez, sa, "A vuče"));
            Assert.AreEqual("do Šida", Prenos(bez, sa, "do Šida"));
            Assert.AreEqual("(ID 1552)", Prenos(bez, sa, "(ID 1552)").Substring(0, 9));
            Assert.AreEqual("(ID 1552) [1.200" + N + "t] do Šida", Prenos(bez, sa, "(ID 1552) do Šida"));
            Assert.AreEqual("(ID 1552) [1.350" + N + "t] do Šida", Prenos(sa, druga, "(ID 1552) [1.200" + N + "t] do Šida"));
            Assert.AreEqual("(ID 1552) do Šida", Prenos(sa, bez, "(ID 1552) [1.200" + N + "t] do Šida"));
            Assert.AreEqual("[1.350" + N + "t]", Prenos(sa, druga, "[1.200" + N + "t]").Trim());
            Assert.IsNull(Prenos(sa, bez, "[1.200" + N + "t]"));
            Assert.AreEqual("do Rume", Prenos(sa, druga, "do Rume"));
        }

        [TestMethod]
        public void Prvi_put_dodate_tezine_na_cetrdeset_najava_ne_gube_nijednu_oznaku()
        {
            var t = new Dictionary<int, decimal?>();
            string bez = "";
            for (int i = 0; i < 40; i++) { bez += "185-6" + (10 + i) + " prevlači 18 Ea tov. (ID " + (1500 + i) + ") do Šida.\n\n"; t[261500 + i] = 1000 + i; }
            string sa = D(bez, t);
            var p = new PrenosOznaka(bez, sa);
            int s, d;
            for (int i = 0; i < 40; i++)
            {
                string pasus = bez.Split('\n')[2 * i];
                Assert.IsTrue(p.Prenesi(bez.IndexOf(pasus, StringComparison.Ordinal), pasus.Length, out s, out d));
                Assert.AreEqual(pasus, PlanTezine.Ukloni(sa.Substring(s, d)));
            }
        }

        [TestMethod]
        public void Kursor_ostaje_na_istom_mestu_teksta()
        {
            string bez = "A (ID 1552) do Šida", sa = D(bez, T(261552, 1200));
            var p = new PrenosOznaka(bez, sa);
            Assert.AreEqual(1, p.Kursor(1));
            Assert.AreEqual(sa.IndexOf("Šida", StringComparison.Ordinal), p.Kursor(bez.IndexOf("Šida", StringComparison.Ordinal)));
            Assert.AreEqual(sa.Length, p.Kursor(bez.Length));
        }

        [TestMethod]
        public void Polje_za_tekst_cuva_neprelomivi_razmak()
        {
            string s = D("(ID 1552) do Šida\n(ID 1552/1589) do Rume", T(261552, 1200, 261589, 980));
            using (var b = new RichTextBox())
            {
                b.CreateControl();
                b.Text = "(ID 1552) do Šida";
                b.Select(13, 4);
                PlanTextView.Zameni(b, s, i => i + 9);
                Assert.AreEqual(s, b.Text);
                Assert.AreEqual(22, b.SelectionStart);
                Assert.AreEqual(4, b.SelectionLength);
            }
        }

        [TestMethod]
        public void Plan_Operatika_iz_plana_sa_tezinama_daje_iste_zadatke()
        {
            string bez = OperatikaTekstTests.Primer.Replace("\r", "");
            var t = new Dictionary<int, decimal?>();
            foreach (int id in PlanTezine.Kandidati(bez, Dec)) t[id] = 1000 + id % 997;
            string sa = D(bez, t);
            Assert.IsTrue(PlanTezine.Dodaci(sa).Count > 10);
            Assert.AreEqual(OperatikaTekstTests.Citaj(bez), OperatikaTekstTests.Citaj(sa));
            foreach (PasusTeksta p in new TmpOperatikaTekst(sa, OperatikaTekstTests.Stanice()).Procitaj())
                foreach (StavkaTeksta x in p.Stavke) Assert.IsTrue(x.Od >= 0 && x.Od + x.Duzina <= sa.Length);
        }

        // Provera nad sačuvanim planovima; fajl nije u repou.
        [TestMethod]
        public void Stvarni_planovi_se_vracaju_na_isti_tekst()
        {
            string f = Environment.GetEnvironmentVariable("DISPMAIN_PLANOVI");
            if (string.IsNullOrEmpty(f) || !File.Exists(f)) Assert.Inconclusive("Nema fajla sa planovima.");
            string bez = PlanRepository.Normalize(File.ReadAllText(f));
            var t = new Dictionary<int, decimal?>();
            foreach (int id in PlanTezine.Kandidati(bez, Dec)) if (id >= 260000) t[id] = 1234;
            string sa = D(bez, t);
            Assert.AreEqual(bez, PlanTezine.Ukloni(sa));
            Assert.AreEqual(sa, D(sa, t));
            Console.WriteLine(string.Join("\n", PlanTezine.Grupe(bez).Select(g => string.Join("/", g.Brojevi) + " <- " + bez.Substring(Math.Max(0, g.Od - 12), Math.Min(bez.Length, g.Mesto + 14) - Math.Max(0, g.Od - 12)).Replace("\n", "|"))));
        }
    }
}
