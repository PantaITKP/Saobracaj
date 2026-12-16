using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.4.0 – ispravke uočene u radu 16.12. (P1–P3) i ostatak 3.3.15 (A).</summary>
    [TestClass]
    public partial class V340Tests
    {
        // ------------------------------------------------------------------ P1 (R-L499): teretnica ranijeg obrta se ne premešta (UID 3876 → 6705)

        [TestMethod, TestCategory("V340")]
        public void P1_teretnica_odlaska_ne_prelazi_na_dolazak_sledeceg_obrta()
        {
            // 4918 = CIT23 009NISBAR26 (posao 4934, grupa 2, primljen 11.12. 19:47); mail 3876 = dolazak 009BARNIS26 16.12. 09:28 (posao 6705, grupa 1)
            var r = UpisUBazu.OdlukaDrugogObrtaTeretnice(2, 1, new DateTime(2026, 12, 11, 19, 47, 0), new DateTime(2026, 12, 16, 9, 28, 0), 225, 226);
            Assert.IsNotNull(r, "grupa 2 ≠ smer maila 1 – ne premešta se");
            StringAssert.Contains(r, "grupa 2");
            // ista grupa, ali spisak iz ranijeg obrta (> 4 dana)
            Assert.IsNotNull(UpisUBazu.OdlukaDrugogObrtaTeretnice(1, 1, new DateTime(2026, 12, 11, 19, 47, 0), new DateTime(2026, 12, 16, 9, 28, 0), 225, 225));
            // ista grupa, isti obrt, različita Stanica2 (Niš 225 / Niš ranžirna 226)
            Assert.IsNotNull(UpisUBazu.OdlukaDrugogObrtaTeretnice(1, 1, new DateTime(2026, 12, 15), new DateTime(2026, 12, 16), 225, 226));
            // Bor 55 = Bor teretna 56
            Assert.IsNull(UpisUBazu.OdlukaDrugogObrtaTeretnice(1, 1, new DateTime(2026, 12, 15), new DateTime(2026, 12, 16), 55, 56));
            // isti obrt, ista grupa, ista stanica – dozvoljeno (#144)
            Assert.IsNull(UpisUBazu.OdlukaDrugogObrtaTeretnice(2, 2, new DateTime(2026, 12, 15), new DateTime(2026, 12, 16), 225, 225));
            Assert.IsNull(UpisUBazu.OdlukaDrugogObrtaTeretnice(null, null, null, new DateTime(2026, 12, 16), null, 225));
        }

        [TestMethod, TestCategory("V340")]
        public void P1_list_bez_procitanih_kola_nije_dokaz_za_premestanje()
        {
            var kola18 = Enumerable.Range(0, 18).Select(i => "3380" + (5355000 + i).ToString() + "0").ToList();
            // 4934: CIM 009NISBAR26 bez pročitanih brojeva kola ("0 kola"), 6705: CIM sa 18 kola
            var stari = new List<ZapisTl> { new ZapisTl { Kljuc = "r62:a", Obrazac = "CIM", BrojKola = 0, Smer = 2 } };
            var novi = new List<ZapisTl> { new ZapisTl { Kljuc = "r62:b", Obrazac = "CIM", BrojKola = 18, Smer = 1 } };
            Assert.IsNull(UpisUBazu.OdlukaPremestanjaTeretnice(kola18, "voz:009#20261211", stari, novi, "009BARNIS26"),
                "nepoznat broj kola starog lista nije dokaz da teretnica pripada novom poslu");
        }

        // ------------------------------------------------------------------ P2 (R-L500 / R-L501): VDD nije spisak kola; prateći dokumenti pošiljke idu u posao

        [TestMethod, TestCategory("V340")]
        public void P2_VDD_UID_3882_je_izvozna_deklaracija_a_ne_spisak_kola()
        {
            var i = V3314Tests.Procitaj(3882, ime => ime.IndexOf("VDD", StringComparison.OrdinalIgnoreCase) >= 0, "budamar@budamar.sk");
            var docs = i.Provera.Dokumenti;
            Assert.IsTrue(docs.Count > 0, string.Join(" | ", i.OpisPriloga));
            Assert.IsFalse(docs.Any(d => d.Tip == Model.TipDokumenta.SpisakKola), "VDD (vývozní doprovodný doklad) nije spisak kola: " + string.Join(" | ", i.OpisPriloga));
        }

        // ------------------------------------------------------------------ F0.6 (R-L503): transakcija vraćena na serveru bez uzroka se ponavlja (UID 3841)

        [TestMethod, TestCategory("V340")]
        public void F06_vracena_transakcija_bez_uzroka_je_privremena_greska()
        {
            Assert.IsTrue(UpisPrekinutException.JePrivremena(new UpisPrekinutException(null)), "UID 3841: uzrok nije zabeležen – ponoviti");
            Assert.IsTrue(UpisPrekinutException.JePrivremena(new InvalidOperationException("This SqlTransaction has completed; it is no longer usable.")));
            Assert.IsFalse(UpisPrekinutException.JePrivremena(new InvalidOperationException("nešto drugo")));
        }

        [TestMethod, TestCategory("V340")]
        public void F06_provera_ceka_dok_server_obradjuje_mail()
        {
            var radi = new[] {
                "2026-12-16 02:03:02 +01:00 INFO  INBOX: novih poruka 1",
                "2026-12-16 02:03:02 +01:00 INFO    UID 3841 – obrada: Message-ID x, od dispo@crw.sk",
                "2026-12-16 02:03:03 +01:00 INFO  obrađujem: UID 3841 „Aviso: 45699/16 / HER-SAD 93“ (dispo@crw.sk)" };
            Assert.IsTrue(ProveraFoldera.ServerObradjuje(radi));
            var gotovo = radi.Concat(new[] { "2026-12-16 02:04:10 +01:00 INFO    UID 3841: trajanje obrade 68 s", "2026-12-16 02:04:11 +01:00 INFO  Kraj: obrađeno 1 poruka; OCR strana 0." }).ToList();
            Assert.IsFalse(ProveraFoldera.ServerObradjuje(gotovo));
            Assert.IsFalse(ProveraFoldera.ServerObradjuje(new List<string>()));
        }

        // ------------------------------------------------------------------ P3 (R-L502): CIT 7 po broju voza iz imena fajla (UID 3906)

        [TestMethod, TestCategory("V340")]
        public void P3_broj_voza_iz_imena_CIT7()
        {
            Assert.AreEqual("281E", UpisUBazu.VozIzImenaCit7("281.1E-HŽC-12-26-CIT7.2.pdf"));
            Assert.AreEqual("285E", UpisUBazu.VozIzImenaCit7(@"\\srv\x\285.1E-KP-12-26-CIT7.1.pdf"));
            Assert.AreEqual("264E", UpisUBazu.VozIzImenaCit7("CIT7 264E.pdf"));
            Assert.AreEqual("296F", UpisUBazu.VozIzImenaCit7("CIT7_296F.pdf"));
            Assert.IsNull(UpisUBazu.VozIzImenaCit7("CIT7 naknadni nalog.pdf"));
            Assert.IsNull(UpisUBazu.VozIzImenaCit7("12-26-CIT7.pdf"));
        }

        [TestMethod, TestCategory("V340")]
        public void P3_dosije_prepoznaje_281_1E_kao_voz_281()
        {
            var v = Dosije.Vozovi(new[] { "281.1E-HŽC-12-26-CIT7.2.pdf", "285.1E-KP-12-26-CIT7.1.pdf" });
            Assert.IsTrue(v.Contains("281") && v.Contains("285"), string.Join(",", v));
        }

        [TestMethod, TestCategory("V340")]
        public void P2_prateci_dokumenti_su_ostalo_T1_i_carinski_ne_spisak_ni_CIT7()
        {
            CollectionAssert.AreEquivalent(new[] { "OSTALO", "T1", "JCI" }, UpisUBazu.TipoviPratecih);
        }

        // ------------------------------------------------------------------------------------------- A1 – O1: vraćen A2 iz 3.3.14

        [TestMethod, TestCategory("V340")]
        public void A1_UID_3807_list_sa_r62_KP_ostaje_interni()
        {
            var i = V3314Tests.Procitaj(3807, posiljalac: "office@evroline.rs");
            Assert.IsTrue(i.Provera.Listovi.Count >= 1);
            Assert.AreEqual(Izvestaj.RazlogKp, Izvestaj.RazlogInternog(i.Provera, null), "r62 72 … 3212 – KP tovarni list, interno");
        }

        // ------------------------------------------------------------------------------------------- A2 – O5 (R-L504): 4050 / 5816

        [TestMethod, TestCategory("V340")]
        public void A2_spisak_izvoza_ne_menja_grupu_teretnice_domaceg_posla()
        {
            // UID 3636: teretnica 3969 je posla 4050 (DOMACI, grupa 1); spisak izvoza 5816 je nije smeo prebaciti u grupu 2
            Assert.IsTrue(UpisUBazu.TeretnicaDrugogPosla(4050, 5816));
            Assert.IsFalse(UpisUBazu.TeretnicaDrugogPosla(5816, 5816));
            Assert.IsFalse(UpisUBazu.TeretnicaDrugogPosla(null, 5816), "teretnica bez posla – posao maila je preuzima");
            // listovi maila su grupa 2 (izvoz), teretnica grupa 1, druga Stanica2 (119 / 69) – ne premešta se, nova teretnica
            Assert.IsNotNull(UpisUBazu.OdlukaDrugogObrtaTeretnice(1, 2, new DateTime(2026, 12, 9, 14, 4, 0), new DateTime(2026, 12, 14, 15, 18, 0), 119, 69));
        }
    }
}
