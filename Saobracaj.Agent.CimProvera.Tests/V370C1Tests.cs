using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.7.0 – C1 (S6): jedna funkcija identiteta voza – znaci, težine, razlozi; klase (R1), ne samo primeri.</summary>
    [TestClass]
    public class V370C1Tests
    {
        private static IdentitetVoza Id(string oznaka = null, int? otp = null, int? up = null, int? st2 = null, DateTime? datum = null, int brojKola = 0,
                                        decimal? neto = null, decimal? bruto = null, string r62 = null, string nit = null, params string[] kola)
        {
            var i = new IdentitetVoza { Otpravna = otp, Uputna = up, Stanica2 = st2 ?? up, Datum = datum, BrojKola = brojKola, NetoT = neto, BrutoT = bruto, R62 = r62, Nit = nit };
            if (oznaka != null) i.Oznake.Add(oznaka);
            foreach (var k in kola) i.Kola.Add(k);
            return i;
        }

        private static readonly DateTime D = new DateTime(2026, 12, 19, 8, 38, 0);

        /// <summary>N50 (4254 sken / 4314): ista oznaka „06/2026“, ista otpravna, iste mase i broj kola, uputna pročitana različito (247 / 405) → isti voz.</summary>
        [TestMethod, TestCategory("V370")]
        public void C1_N50_isti_list_sken_i_digitalni_isti_voz()
        {
            var sken = Id("06/2026", 448, 247, datum: D, brojKola: 28, neto: 1340.969m, bruto: 1938.189m, nit: "train notice no. 6/2026 cellulose");
            var dig = Id("06/2026", 448, 405, datum: D.AddHours(5), brojKola: 28, neto: 1340.969m, bruto: 1938.189m, nit: "kopax 001");
            var o = OceneIdentiteta.Oceni(dig, sken);
            Assert.IsTrue(o.Isti, o.Opis);
            StringAssert.Contains(o.Opis, "oznaka voza");
            StringAssert.Contains(o.Opis, "iste mase");
        }

        /// <summary>N50: CUV 07/2026 (5 praznih) i CIM 06/2026 nisu isti list (različita oznaka) – spoj ide preko spiska celog voza, ne identiteta lista.</summary>
        [TestMethod, TestCategory("V370")]
        public void C1_druga_oznaka_serije_nije_isti_voz()
        {
            var cuv = Id("07/2026", 448, 405, datum: D, brojKola: 5);
            var cim = Id("06/2026", 448, 405, datum: D, brojKola: 28, neto: 1340.969m, bruto: 1938.189m);
            Assert.IsFalse(OceneIdentiteta.Oceni(cuv, cim).Isti);
        }

        [TestMethod, TestCategory("V370")]
        public void C1_suprotan_smer_relacije_je_veto()
        {
            var a = Id("010BARNIS26", 27, 226, datum: D, kola: new[] { "378048507974", "378048506364" });
            var b = Id("010NISBAR26", 226, 27, datum: D, kola: new[] { "378048507974", "378048506364" });
            var o = OceneIdentiteta.Oceni(a, b);
            Assert.IsFalse(o.Isti);
            StringAssert.Contains(o.Veto, "suprotnog smera");
        }

        [TestMethod, TestCategory("V370")]
        public void C1_razmak_i_medjuobrt_su_veto()
        {
            var a = Id("284F", 1, 2, datum: D, kola: new[] { "378048507974" });
            var b = Id("284F", 1, 2, datum: D.AddDays(60), kola: new[] { "378048507974" });
            StringAssert.Contains(OceneIdentiteta.Oceni(a, b).Veto, "razmak");
            var c = Id("284F", 1, 2, datum: D.AddDays(7), kola: new[] { "378048507974" });
            StringAssert.Contains(OceneIdentiteta.Oceni(a, c, "drugi obrt (7 dana)").Veto, "međuobrta");
        }

        /// <summary>Kola ≥ 80 % uz jednu OCR cifru (broj bez ispravne kontrolne cifre) + ista relacija = isti voz.</summary>
        [TestMethod, TestCategory("V370")]
        public void C1_kola_uz_jednu_OCR_cifru()
        {
            Assert.IsTrue(BrojKolaUic.KontrolnaIspravna("317553796325"));
            Assert.IsTrue(OceneIdentiteta.IstaKolaUic("317553796325", "317553796825"), "jedna cifra, OCR broj bez ispravne kontrolne cifre");
            var a = Id(null, 1074, 370, datum: D, kola: new[] { "317553796325", "317553794569", "317553792589", "317553800416", "317553792803" });
            var b = Id(null, 1074, 370, datum: D, kola: new[] { "317553796825", "317553794569", "317553792589", "317553800416", "317553792803" });
            var o = OceneIdentiteta.Oceni(a, b);
            // sama kola i relacija (šatl bez oznake) nisu jak znak – samo „možda“ (predlog + INTERNO)
            Assert.IsTrue(o.IstaKola);
            Assert.IsFalse(o.Isti, o.Opis);
            Assert.IsTrue(o.Mozda, o.Opis);
            // uz istu oznaku voza – isti voz
            a.Oznake.Add("N56"); b.Oznake.Add("N56");
            var o2 = OceneIdentiteta.Oceni(a, b);
            Assert.IsTrue(o2.Isti, o2.Opis);
        }

        /// <summary>Različita cela r62 i različite mase (iste relacije i kola) – drugi list, nije isti voz bez oznake voza.</summary>
        [TestMethod, TestCategory("V370")]
        public void C1_razlicita_r62_i_mase_nisu_isti_list()
        {
            var a = Id(null, 1, 2, datum: D, neto: 500m, bruto: 900m, r62: "r62:72-1-3212-100", kola: new[] { "317553796325", "317553794569" });
            var b = Id(null, 1, 2, datum: D, neto: 600m, bruto: 1000m, r62: "r62:72-1-3212-200", kola: new[] { "317553796325", "317553794569" });
            var o = OceneIdentiteta.Oceni(a, b);
            Assert.IsFalse(o.Isti, o.Opis);
            StringAssert.Contains(o.Opis, "različita r62 i mase");
        }

        /// <summary>Šatl: ista relacija, druga kola (nijedna ista) – nije isti voz, i kada je oznaka ista.</summary>
        [TestMethod, TestCategory("V370")]
        public void C1_druga_kola_nisu_isti_voz()
        {
            var a = Id("SAD-HER 89", 296, 1001, datum: D, kola: new[] { "317553796325", "317553794569" });
            var b = Id("SAD-HER 89", 296, 1001, datum: D, kola: new[] { "317553792589", "317553800416" });
            Assert.IsFalse(OceneIdentiteta.Oceni(a, b).Isti);
        }

        [TestMethod, TestCategory("V370")]
        public void C1_izbor_jednog_kandidata()
        {
            var isti = OceneIdentiteta.Oceni(Id("06/2026", 448, 405, datum: D, neto: 1m, bruto: 2m), Id("06/2026", 448, 405, datum: D, neto: 1m, bruto: 2m));
            var mozda = OceneIdentiteta.Oceni(Id("06/2026", 448, 405, datum: D), Id("06/2026", 448, 405, datum: D));
            Assert.IsTrue(isti.Isti, isti.Opis);
            Assert.IsTrue(mozda.Mozda, mozda.Opis);
            Assert.AreEqual(8650, OceneIdentiteta.Izaberi(new List<(int, OcenaIdentiteta)> { (8650, isti), (8648, mozda) }).id);
            var dva = OceneIdentiteta.Izaberi(new List<(int, OcenaIdentiteta)> { (1, isti), (2, isti) });
            Assert.IsNull(dva.id);
            StringAssert.Contains(dva.opis, "više poslova");
            Assert.IsNull(OceneIdentiteta.Izaberi(new List<(int, OcenaIdentiteta)> { (3, mozda) }).id);
        }

        [TestMethod, TestCategory("V370")]
        public void C1_nit_maila_bez_RE_FW()
        {
            Assert.AreEqual("kopax 001", OceneIdentiteta.Nit("RE: FW: KOPAX 001"));
            Assert.AreEqual("train notice no. 6/2026", OceneIdentiteta.Nit("Re:  Train notice no. 6/2026"));
        }
    }
}
