using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Agent.CimProvera.Prilozi;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.8.4: zaštita grupa posla (A1), obrazac za OM broj (A2, K5), lošiji spisak (A3).</summary>
    [TestClass, TestCategory("V384")]
    public class V384Tests
    {
        internal static string Kolo(int n, string serija = "3380781") { var b = serija + n.ToString("0000"); int s = 0; for (int i = 0; i < 11; i++) { var d = (b[i] - '0') * (i % 2 == 0 ? 2 : 1); s += d / 10 + d % 10; } return b + (10 - s % 10) % 10; }
        private static StanjeTeretnice T(int id, int job, int g, int kola, decimal tara, decimal neto, int od = 1)
        {
            var t = new StanjeTeretnice { Id = id, Job = job, Grupa = g };
            for (int i = 0; i < kola; i++) t.Kola[Kolo(od + i)] = (tara, neto);
            return t;
        }
        private static StanjePoslova S(params StanjeTeretnice[] t) { var s = new StanjePoslova(); s.Teretnice.AddRange(t); foreach (var j in t.Select(x => x.Job).Concat(new[] { 5813, 9999 })) s.Poslovi.Add(j); return s; }

        [TestMethod]
        public void A1_grupa_bez_aktivne_teretnice_je_gubitak()   // 5813, 27.12. (UID 5318): teretnice grupe 2 zamenjene, nijedna aktivna
        {
            var pre = S(T(10324, 5813, 1, 24, 32.2m, 41.6m), T(9797, 5813, 2, 24, 32.2m, 24.5m));
            var g = ZastitaGrupa.Gubici(pre, S(T(10324, 5813, 1, 24, 32.2m, 41.6m)));
            Assert.AreEqual(1, g.Count); Assert.AreEqual(2, g[0].Grupa); Assert.IsTrue(g[0].Potpun); StringAssert.Contains(g[0].Opis(), "24 kola");
            Assert.AreEqual(0, ZastitaGrupa.Gubici(pre, pre).Count, "bez promene");
        }

        [TestMethod]
        public void A1_izgubljena_tara_neto_i_kola()   // 5813: 999,05 / 773,4 → 588,55 / 0
        {
            var pre = S(T(1, 5813, 1, 24, 32.2m, 41.6m));
            StringAssert.Contains(ZastitaGrupa.Gubici(pre, S(T(2, 5813, 1, 24, 0m, 24.5m))).Single().Sta, "izgubljena tara");
            StringAssert.Contains(ZastitaGrupa.Gubici(pre, S(T(2, 5813, 1, 24, 32.2m, 0m))).Single().Sta, "izgubljen neto");
            StringAssert.Contains(ZastitaGrupa.Gubici(pre, S(T(2, 5813, 1, 12, 32.2m, 41.6m))).Single().Sta, "izgubljeno 12 kola");
            Assert.AreEqual(0, ZastitaGrupa.Gubici(pre, S(T(2, 5813, 1, 24, 32.3m, 40m))).Count, "druge mase istih kola nisu gubitak");
            Assert.AreEqual(0, ZastitaGrupa.Gubici(pre, S(T(2, 5813, 1, 23, 32.2m, 41.6m))).Count, "jedna otkačena kola");
            Assert.AreEqual(0, ZastitaGrupa.Gubici(pre, S(T(1, 5813, 1, 24, 32.2m, 41.6m), T(3, 5813, 2, 24, 32.2m, 24.5m))).Count, "ista kola u obe grupe");
        }

        [TestMethod]
        public void A1_pripajanje_premestanje_i_otkaz()
        {
            var pre = S(T(1, 5813, 1, 10, 30m, 40m));
            var prip = S(T(1, 9999, 1, 10, 30m, 40m)); prip.Pripojen[5813] = 9999;
            Assert.AreEqual(0, ZastitaGrupa.Gubici(pre, prip).Count, "teretnica je kod posla kome je pripojen");
            var bez = S(T(2, 9999, 1, 10, 0m, 40m)); bez.Pripojen[5813] = 9999;
            Assert.AreEqual(1, ZastitaGrupa.Gubici(pre, bez).Count, "pripajanjem je nestala tara");
            Assert.AreEqual(1, ZastitaGrupa.Gubici(pre, S(T(1, 9999, 1, 10, 30m, 40m))).Count, "teretnica odneta drugom poslu");
            Assert.AreEqual(0, ZastitaGrupa.Gubici(pre, S(T(1, 9999, 1, 10, 30m, 40m)), t => true).Count, "posao nije imao list sa tim kolima");
            Assert.AreEqual(0, ZastitaGrupa.Gubici(pre, S(T(1, 5813, 2, 10, 30m, 40m))).Count, "ista teretnica u drugoj grupi istog posla");
            var otk = S(); otk.Otkazani.Add(5813);
            Assert.AreEqual(0, ZastitaGrupa.Gubici(pre, otk).Count, "otkaz");
        }

        [TestMethod]
        public void A1_mase_zaglavlja()
        {
            StanjePoslova Z(decimal? n, decimal? t, decimal? b) { var s = S(); s.Zaglavlja[(5813, 1)] = new StanjeZaglavlja { Neto = n, Tara = t, Bruto = b }; return s; }
            Assert.AreEqual(1, ZastitaGrupa.Gubici(Z(999.05m, 773.4m, 1772.45m), Z(588.55m, null, null)).Count, "izgubljena tara posla");
            Assert.AreEqual(0, ZastitaGrupa.Gubici(Z(999.05m, 773.4m, 1500m), Z(null, null, null)).Count, "neispravna stara masa sme da se isprazni (K5b)");
            Assert.AreEqual(0, ZastitaGrupa.Gubici(Z(0m, 320m, 320m), Z(0m, 321m, 321m)).Count);
        }

        [TestMethod]
        public void A3_losiji_spisak_samo_dopunjuje()
        {
            List<KolaNaSpisku> L(double? tara, double? neto, bool prazna = false) => Enumerable.Range(1, 5).Select(i => new KolaNaSpisku { Broj = Kolo(i), TaraKg = tara, NetoKg = neto, Prazna = prazna }).ToList();
            Assert.IsTrue(UpisUBazu.LosijiSpisak(L(null, null), L(32000, 41000)), "bez masa");
            Assert.IsTrue(UpisUBazu.LosijiSpisak(L(null, 24500), L(32000, 41000)), "OM: neto bez tare");
            Assert.IsTrue(UpisUBazu.LosijiSpisak(L(32000, null), L(32000, 41000)));
            Assert.IsFalse(UpisUBazu.LosijiSpisak(L(32000, 0, true), L(32000, 41000)), "prazna kola imaju neto 0");
            Assert.IsFalse(UpisUBazu.LosijiSpisak(L(32000, 40000), L(32000, 41000)));
            Assert.IsFalse(UpisUBazu.LosijiSpisak(L(null, 24500), L(32000, null)), "svaki ima ono što drugi nema – odlučuju ostala pravila");
            Assert.IsNotNull(UpisUBazu.BezNeta(false, new[] { 0m, 0m }, new object[] { 41m, DBNull.Value }));
            Assert.IsNull(UpisUBazu.BezNeta(true, new[] { 0m }, new object[] { 41m }));
            Assert.IsNull(UpisUBazu.BezNeta(false, new[] { 0m }, new object[] { 0m }));
        }

        private static List<string[]> Obrazac(string om) => new List<string[]>
        {
            new[] { om == null ? "ЗАХТЕВ ПРЕВОЗНИКА  ЗА  \"ОМ БРОЈ\"  " : "ОДГОВОР НА ЗАХТЕВ ПРЕВОЗНИКА ЗА \"ОМ БРОЈ\"" },
            new[] { "НАЗИВ ПРЕВОЗНИКА", "", "Kombinovani prevoz doo" },
            new[] { "НАЗИВ ПОЛАЗНЕ СТАНИЦЕ НА МРЕЖИ ИЖС А.Д. ИЛИ НАЗИВ УЛАЗНЕ ГРАНИЧНЕ СТАНИЦЕ", "", "Aleksandrovo Predgradje" },
            new[] { "НАЗИВ УПУТНЕ СТАНИЦЕ НА МРЕЖИ ИЖС А.Д. ИЛИ НАЗИВ ИЗЛАЗНЕ ГРАНИЧНЕ СТАНИЦЕ", "", "Subotica gr." },
            new[] { "НАЗИВ ПОШИЉАОЦА", "", "EURO GAS DOO" },
            new[] { "ОДОБРЕНИ \"ОМ БРОЈ\"", om ?? "" },
            new[] { "ДАТУМ УЛАСКА НА ИЖС А.Д. ", "", "БРОЈ ВОЗА ", "", "ВРЕМЕ УЛАСКА " },
            new[] { "26.12.2026.", "", "57450/48627" },
            new[] { "РЕДНИ БРОЈ ПОЗИЦИЈЕ", "ЈЕДИНСТВЕНИ БРОЈ КОЛА ", "", "БРОЈ ЗА ОЗНАЧАВАЊЕ ОПАСНОСТИ ", "UN БРОЈ", "НЕТО МАСА ОПАСНЕ РОБЕ У КОЛИМА (t.)" },
            new[] { "", "33807818414-4", "", "23", "1077", "44" },
            new[] { "", "33807921274-5", "", "23", "1965", "39.05" },
        };

        [TestMethod]
        public void A2_obrazac_za_OM_po_sadrzaju()   // UID 5318 „4794.xlsx“, 5307, 4184
        {
            var z = ObrazacOmCitac.Procitaj(Obrazac(null));
            Assert.IsNotNull(z); Assert.AreEqual("", z.OmBroj); Assert.AreEqual(2, z.Kola.Count); Assert.AreEqual("Aleksandrovo Predgradje", z.Polazna); Assert.AreEqual("Subotica gr.", z.Uputna);
            Assert.AreEqual("23/1077", z.Kola[0].Rid); Assert.AreEqual(39.05, z.Kola[1].NetoT); Assert.AreEqual("57450/48627", z.Voz); Assert.AreEqual(new DateTime(2026, 12, 26), z.Datum);
            Assert.AreEqual("4794/2026", ObrazacOmCitac.Procitaj(Obrazac("ОМ 4794/2026")).OmBroj);
            Assert.AreEqual("", ObrazacOmCitac.Procitaj(Obrazac("ОМ       /2026")).OmBroj, "prazan odgovor");
            // latinica
            Assert.IsNotNull(ObrazacOmCitac.Procitaj(Obrazac(null).Select(r => r.Select(c => Saobracaj.Common.Text.TekstUtil.Kljuc(c).ToUpperInvariant()).ToArray()).ToList()));
            Assert.IsNull(ObrazacOmCitac.Procitaj(new List<string[]> { new[] { "CIT 23", "Spisak kola" }, new[] { "Zahtev za OM broj poslat" }, new[] { "33807818414-4", "32.2", "44" } }), "spisak koji OM samo pominje");
        }

        [TestMethod]
        public void A2_stvarni_obrasci()
        {
            foreach (var (uid, om, kola) in new[] { (5318, "4794/2026", 24), (5307, "", 24), (4184, "", 24) })
            {
                var put = Putanje.U(@"_ZlatniSkup384\ulaz\UID_" + uid + ".eml");
                if (!System.IO.File.Exists(put)) Assert.Inconclusive("nema " + put);
                var m = MimeKit.MimeMessage.Load(put);
                var x = m.BodyParts.OfType<MimeKit.MimePart>().First(p => (p.FileName ?? "").EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase));
                using (var ms = new System.IO.MemoryStream())
                {
                    x.Content.DecodeTo(ms);
                    var d = ExcelCitac.Procitaj(new Prilog { Naziv = "prilog.xlsx", Sadrzaj = ms.ToArray(), Vrsta = VrstaPriloga.Excel }, null);
                    Assert.AreEqual(TipDokumenta.ZahtevOm, d.Single().Tip, "UID " + uid); Assert.AreEqual(om, d[0].Om.OmBroj); Assert.AreEqual(kola, d[0].Om.Kola.Count); Assert.AreEqual(0, d[0].Spisak.Count);
                }
            }
        }

        [TestMethod]
        public void A2_grupa_po_stanicama()
        {
            Assert.AreEqual(2, UpisUBazu.GrupaOm(10, 20, 10, false), "polazna = Stanica2: odlazak (5318)");
            Assert.AreEqual(1, UpisUBazu.GrupaOm(20, 10, 10, false), "uputna = Stanica2: dolazak (4184)");
            Assert.AreEqual(0, UpisUBazu.GrupaOm(20, 30, 10, false)); Assert.AreEqual(0, UpisUBazu.GrupaOm(null, null, null, false)); Assert.AreEqual(1, UpisUBazu.GrupaOm(20, 30, 10, true));
            Assert.IsTrue(UpisUBazu.Prvih11(new[] { "33807921274-5" }).SetEquals(UpisUBazu.Prvih11(new[] { "33807921274-6" })), "pogrešna kontrolna cifra u obrascu");
        }
    }
}
