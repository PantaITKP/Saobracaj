using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.4.0 – grupa „Par“: A3 (O7 raniji obrt), A13 (utovarno mesto u paru), A5 (O9 nečitljiva stanica), A15 (oznake voza E/F). R-L530–R-L539.</summary>
    [TestClass]
    public class V340ParTests
    {
        private static List<string> Kola(int n, int od = 0) => Enumerable.Range(od, n).Select(i => "3384" + (10000000 + i).ToString()).ToList();

        // ---------- A3 – O7: kola ranijeg obrta ne blokiraju par ----------

        [TestMethod, TestCategory("V340")]
        public void R_L530_A3_4052_6315_kola_posla_3211_ranijeg_obrta_ne_blokiraju_par()
        {
            // noćna 16.12.: par 4052 (dolazak 09.12., 28 kola) + 6315 (296F 15.12., 27/28); ista 27 kola u 3211 grupa 2 (teretnica 3076, odlazak 280F 02.12.)
            var kola6315 = Kola(27);
            var treci = new List<(int, List<string>)> { (3211, Kola(27)) };
            // do 3.4.0: blokira („ista kola (27) su aktivna i u poslu 3211 (grupa 2)“)
            StringAssert.Contains(UpisUBazu.KolaAktivnaUDrugomPoslu(kola6315, 2, treci), "3211");
            var nap = new List<string>();
            var rez = UpisUBazu.KolaAktivnaUDrugomPoslu(kola6315, 2, treci, new DateTime(2026, 12, 9), j => j == 3211 ? new DateTime(2026, 12, 2) : (DateTime?)null, nap);
            Assert.IsNull(rez, "odlazak 3211 (02.12.) je pre dolaska 4052 (09.12.) – raniji obrt, par se spaja");
            Assert.AreEqual(1, nap.Count);
            StringAssert.Contains(nap[0], "3211");
            StringAssert.Contains(nap[0], "raniji obrt");
        }

        [TestMethod, TestCategory("V340")]
        public void R_L530_A3_zastita_ostaje_za_isti_ili_kasniji_obrt_isti_dan_nepoznat_datum_i_dolazak()
        {
            var kola = Kola(27);
            var treci = new List<(int, List<string>)> { (7000, Kola(27)) };
            var dol = new DateTime(2026, 12, 9);
            // odlazak trećeg posla posle dolaska para – isti obrt (ista kola ne smeju u dva posla)
            Assert.IsNotNull(UpisUBazu.KolaAktivnaUDrugomPoslu(kola, 2, treci, dol, j => new DateTime(2026, 12, 10), new List<string>()));
            // isti dan – redosled nije siguran
            Assert.IsNotNull(UpisUBazu.KolaAktivnaUDrugomPoslu(kola, 2, treci, dol, j => dol, new List<string>()));
            // datum trećeg posla nije poznat
            Assert.IsNotNull(UpisUBazu.KolaAktivnaUDrugomPoslu(kola, 2, treci, dol, j => null, new List<string>()));
            // datum dolaska para nije poznat
            Assert.IsNotNull(UpisUBazu.KolaAktivnaUDrugomPoslu(kola, 2, treci, null, j => new DateTime(2026, 12, 2), new List<string>()));
            // treći posao je DOLAZAK (grupa 1) – odluka važi samo za odlazak ranijeg obrta
            Assert.IsNotNull(UpisUBazu.KolaAktivnaUDrugomPoslu(kola, 1, treci, dol, j => new DateTime(2026, 12, 2), new List<string>()));
            Assert.IsTrue(UpisUBazu.RanijiObrt(2, new DateTime(2026, 12, 2), dol));
            Assert.IsFalse(UpisUBazu.RanijiObrt(1, new DateTime(2026, 12, 2), dol));
            Assert.IsFalse(UpisUBazu.RanijiObrt(2, new DateTime(2026, 12, 9, 23, 0, 0), new DateTime(2026, 12, 9, 1, 0, 0)));
        }

        // ---------- A13 – utovarno mesto u paru ----------

        [TestMethod, TestCategory("V340")]
        public void R_L531_A13_Stanica2_jednog_pravca_je_utovarno_mesto_drugog()
        {
            // „Šid (u.m. Kukujevci)“ – Stanica2 381, u.m. 1572 + samo „Kukujevci“ – Stanica2 1572
            Assert.IsTrue(UpisUBazu.IstoMestoPara(381, 1572, 1572, null));
            Assert.IsTrue(UpisUBazu.IstoMestoPara(1572, null, 381, 1572));
            // Sombor (311) / u.m. Bukovački Salaši (67) + Bukovački Salaši (67)
            Assert.IsTrue(UpisUBazu.IstoMestoPara(311, 67, 67, null));
            // isto utovarno mesto, različita Stanica2
            Assert.IsTrue(UpisUBazu.IstoMestoPara(381, 1572, 384, 1572));
            // ista Stanica2 (kao do sada)
            Assert.IsTrue(UpisUBazu.IstoMestoPara(296, null, 296, null));
        }

        [TestMethod, TestCategory("V340")]
        public void R_L531_A13_razlicita_mesta_nisu_par()
        {
            Assert.IsFalse(UpisUBazu.IstoMestoPara(381, 1572, 296, null));
            Assert.IsFalse(UpisUBazu.IstoMestoPara(311, 67, 381, 1572));
            Assert.IsFalse(UpisUBazu.IstoMestoPara(null, null, null, null));
            Assert.IsFalse(UpisUBazu.IstoMestoPara(null, null, 381, null));
        }

        // ---------- A5 – O9: CIM sa nečitljivom stanicom ----------

        [TestMethod, TestCategory("V340")]
        public void R_L532_A5_UID_3621_uputna_necitljiva_bez_kola_nov_posao_i_INTERNO_sa_kandidatom()
        {
            // „JCI i CIM za voz 300“: otpravna Sremska Mitrovica (318), uputna „анца - )Кмбри о ITALY“ ispod praga 0,88 – nije u šifarniku
            var st = UpisUBazu.NecitljivaStanica(318, 100, null, 0);
            Assert.AreEqual("OtpravnaID", st.kolona);
            Assert.AreEqual(318, st.procitana);
            // posao najave 6654/4932 (31 kola), list bez kola – samo INTERNO, bez spajanja
            var (id, poruka) = UpisUBazu.OdlukaNecitljiveStanice(st.opis, "300", new List<string>(), new List<(int, List<string>)> { (6654, Kola(31)) });
            Assert.IsNull(id);
            StringAssert.Contains(poruka, "6654");
            StringAssert.Contains(poruka, "moguć duplikat");
            StringAssert.Contains(poruka, "uputna nečitljiva");
        }

        [TestMethod, TestCategory("V340")]
        public void R_L532_A5_ista_kola_80_posto_vezuje_za_posao_istog_voza()
        {
            var st = UpisUBazu.NecitljivaStanica(318, 100, 481, 70);   // uputna Ferrara iz r4 (pouzdanost 70) – nečitljiva
            Assert.AreEqual("OtpravnaID", st.kolona);
            var (id, poruka) = UpisUBazu.OdlukaNecitljiveStanice(st.opis, "300", Kola(31), new List<(int, List<string>)> { (6654, Kola(31)) });
            Assert.AreEqual(6654, id);
            Assert.IsNull(poruka);
            // 20/31 istih kola – ispod 80 %: nov posao + INTERNO
            var (id2, p2) = UpisUBazu.OdlukaNecitljiveStanice(st.opis, "300", Kola(31), new List<(int, List<string>)> { (6654, Kola(31, 11)) });
            Assert.IsNull(id2);
            StringAssert.Contains(p2, "ispod 80 %");
            // dva posla sa istim kolima – nema izbora
            var (id3, p3) = UpisUBazu.OdlukaNecitljiveStanice(st.opis, "300", Kola(31), new List<(int, List<string>)> { (6654, Kola(31)), (6661, Kola(31)) });
            Assert.IsNull(id3);
            StringAssert.Contains(p3, "više poslova");
        }

        [TestMethod, TestCategory("V340")]
        public void R_L532_A5_pravilo_ne_vazi_kada_su_obe_stanice_procitane_ili_obe_necitljive()
        {
            Assert.IsNull(UpisUBazu.NecitljivaStanica(318, 100, 517, 95).kolona);
            Assert.IsNull(UpisUBazu.NecitljivaStanica(null, 0, null, 0).kolona);
            Assert.AreEqual("UputnaID", UpisUBazu.NecitljivaStanica(null, 0, 517, 100).kolona);
            Assert.AreEqual((null as int?, null as string), UpisUBazu.OdlukaNecitljiveStanice("x", "300", Kola(5), new List<(int, List<string>)>()));
        }

        // ---------- A15 – oznake voza E/F ----------

        [TestMethod, TestCategory("V340")]
        public void R_L533_A15_status_po_oznaci_F_pun_E_ili_bez_oznake_prazan()
        {
            Assert.AreEqual("pun", UpisUBazu.StatusOznakeVoza("287F"));
            Assert.AreEqual("prazan", UpisUBazu.StatusOznakeVoza("279E"));
            Assert.AreEqual("prazan", UpisUBazu.StatusOznakeVoza("287"));
            Assert.AreEqual("pun", UpisUBazu.StatusOznakeVoza("0288F"));
            Assert.IsNull(UpisUBazu.StatusOznakeVoza("SAD-HER 89"));
            Assert.IsNull(UpisUBazu.StatusOznakeVoza(""));
            Assert.AreEqual("300F", UpisUBazu.OznakaVozaIzTeksta(new[] { "300F SZ-TP ist", "JCI and CIM for the train no. 300" }));
            Assert.AreEqual("300", UpisUBazu.OznakaVozaIzTeksta(new[] { "", "JCI and CIM for the train no. 300 Sremska Mitrovica-Polesella" }));
            Assert.AreEqual("287", UpisUBazu.OznakaVozaIzTeksta(new[] { "287" }));
            Assert.AreEqual("", UpisUBazu.OznakaVozaIzTeksta(new[] { "Coal 16" }));
        }

        [TestMethod, TestCategory("V340")]
        public void R_L533_A15_protivrecnost_oznake_i_dokumenta_je_INTERNO()
        {
            StringAssert.Contains(UpisUBazu.ProtivrecnostOznakeVoza("300F", false, "prazna kola"), "oznaka voza 300F (F = pun voz), a dokument kaže prazan voz");
            StringAssert.Contains(UpisUBazu.ProtivrecnostOznakeVoza("279E", true, "neto 1500 t"), "E = prazan voz");
            StringAssert.Contains(UpisUBazu.ProtivrecnostOznakeVoza("287", true), "bez oznake = prazan voz");
            Assert.IsNull(UpisUBazu.ProtivrecnostOznakeVoza("300F", true));
            Assert.IsNull(UpisUBazu.ProtivrecnostOznakeVoza("279E", false));
            Assert.IsNull(UpisUBazu.ProtivrecnostOznakeVoza("287", null));
            Assert.IsNull(UpisUBazu.ProtivrecnostOznakeVoza("SAD-HER 89", true));
        }

        [TestMethod, TestCategory("V340")]
        public void R_L533_A15_C12_287_i_287F_predlog_samo_kada_dokument_kaze_pun_voz()
        {
            // do 3.4.0 C12 je predlagao 287F za spisak „287“ bez obzira na status
            Assert.IsFalse(UpisUBazu.PredlogPoOznaciDozvoljen("287", "287F", null));
            Assert.IsFalse(UpisUBazu.PredlogPoOznaciDozvoljen("287", "287F", false));
            Assert.IsTrue(UpisUBazu.PredlogPoOznaciDozvoljen("287", "287F", true));
            Assert.IsFalse(UpisUBazu.PredlogPoOznaciDozvoljen("287E", "287F", false));
            Assert.IsTrue(UpisUBazu.PredlogPoOznaciDozvoljen("287F", "287F", null));
            Assert.IsTrue(UpisUBazu.PredlogPoOznaciDozvoljen("287", "287", null));
            Assert.IsTrue(UpisUBazu.PredlogPoOznaciDozvoljen("287", "RTC/26", null));
        }
    }
}
