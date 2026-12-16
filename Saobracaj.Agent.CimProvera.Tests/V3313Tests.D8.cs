using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Radionica;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.3.13 D8 – događaji 14.12. (tekst iz arhive, samo čitanje): tuđa lokomotiva nije ETA voza, ETA ne preuzima mesto ETD-a.</summary>
    public partial class V3313Tests
    {
        private static readonly DateTimeOffset Dan1412 = new DateTimeOffset(2026, 12, 14, 9, 0, 0, TimeSpan.FromHours(1));

        private static readonly string[] Vremenski = { "ETA", "ETD", "DOLAZAK", "POLAZAK" };

        [TestMethod]
        public void D8_3516_nasa_lokomotiva_ceka_i_pitanje_nisu_dogadjaj()
        {
            var d = IzvlacenjeDogadjaja.Izvuci("RE: Aviso DBCRo - KP 14.12.2026",
                "Hello,\nOur loco is in Stamora Moravita and wait for your arrival with loaded train from Zvornik Novi in Vrsac.\nETA remain 14.12.2026 20:00 ?\n\nKind regards,",
                Dan1412, "deutschebahn.com");
            // v3.3.14 (D5, N8 – isti tekst kao UID 3836): „ETA remain … ?“ posle „loaded train … in Vrsac“ je ETA Vršac niže pouzdanosti (upitnik samo smanjuje
            // pouzdanost) – ranije (3.3.13) nije bio događaj; jedini vremenski događaj je ETA, i to sa pouzdanošću < 85
            Assert.IsTrue(d.Where(x => Vremenski.Contains(x.Tip)).All(x => x.Tip == "ETA" && x.Pouzdanost < 85), string.Join("; ", d.Select(x => x.Tip + " " + x.MestoTekst + " " + x.Pouzdanost)));
            Assert.IsFalse(d.Any(x => x.Tip == "POZICIJA"), "pozicija tuđe lokomotive nije pozicija voza");
        }

        [TestMethod]
        public void D8_3530_dolazak_tudje_lokomotive_nije_ETA_voza()
        {
            var d = IzvlacenjeDogadjaja.Izvuci("RE: ROT/026/26 - NHM 7302 - 26° train of rails 108 mt - EXCEPTIONAL TRANSPORT - destination Ghergani",
                "Dear KP Team ,\nThe locomotive PSP will arrive in Vrsac around 10:00/14.12.2026.\n\nThank you !", Dan1412, "pspcargo.ro");
            Assert.IsFalse(d.Any(x => Vremenski.Contains(x.Tip)), string.Join("; ", d.Select(x => x.Tip + " " + x.MestoTekst)));
            var o = d.SingleOrDefault(x => x.Tip == "OSTALO_VAZNO");
            Assert.IsNotNull(o, "vest o dolasku lokomotive ostaje");
            StringAssert.Contains(o.Vrednost, "nije ETA voza");
        }

        [TestMethod]
        public void D8_3519_ETA_strane_medjustanice_ne_preuzima_mesto_ETD()
        {
            var d = IzvlacenjeDogadjaja.Izvuci("AW: UPDATE WEEK 50-51 - PLAN - LKW Walter Novi Sad-Herne",
                "Good morning.\n\nHER-SAD 93 is planned: ETD Herne 14.12. 15:00 / ETA Decin 15.12. 05:00\n", Dan1412, "hsl-logistik.de");
            var etd = d.Single(x => x.Tip == "ETD");
            Assert.AreEqual("Herne", etd.MestoTekst);
            StringAssert.Contains(etd.VremeTekst, "15:00");
            var eta = d.SingleOrDefault(x => x.Tip == "ETA");
            Assert.IsNotNull(eta);
            Assert.AreEqual("Decin", eta.MestoTekst, "ETA nosi svoje mesto (Děčín – strana stanica, #145 ne menja polje posla)");
            StringAssert.Contains(eta.VremeTekst, "05:00");
        }

        [TestMethod]
        public void D8_lokomotiva_sa_brojem_voza_i_obican_ETA_ostaju()
        {
            // „Lokomotiva“ samo kao reč u rečenici o vozu nije subjekat – ETA voza ostaje
            var d = IzvlacenjeDogadjaja.Izvuci("Info", "ETA Subotica 15.12. 10:00, the locomotive will be changed there.", Dan1412, "crw.sk");
            Assert.IsTrue(d.Any(x => x.Tip == "ETA"), string.Join("; ", d.Select(x => x.Tip)));
            Assert.IsFalse(IzvlacenjeDogadjaja.LokomotivaSubjekat.IsMatch("Loco number 383 216 is broken down in Kiskunhalas."));
            Assert.IsTrue(IzvlacenjeDogadjaja.LokomotivaSubjekat.IsMatch("Our loco is in Stamora Moravita"));
            Assert.IsTrue(IzvlacenjeDogadjaja.LokomotivaSubjekat.IsMatch("The locomotive PSP will arrive in Vrsac"));
            // DeoRecenice: „ / “ je granica dela rečenice
            Assert.AreEqual("ETA Decin 15.12. 05:00", IzvlacenjeDogadjaja.DeoRecenice("ETD Herne 14.12. 15:00 / ETA Decin 15.12. 05:00", 26).Trim());
        }

        [TestMethod]
        public void D5_RL436_nova_verzija_iz_teksta_menja_OCR_varijantu_reference()
        {
            // posao 3702: upisana OCR r8 „SBGT26_SRBOS“, nova verzija iz teksta PDF-a (UID 3451) „SBGT26_SRB05“ – pouzdanija, menja se
            Assert.IsTrue(UpisUBazu.OcrVarijanta("SBGT26_SRBOS", "SBGT26_SRB05"));
            Assert.IsFalse(UpisUBazu.OcrVarijantaZadrzava("SBGT26_SRBOS", "SBGT26_SRB05", 80, 98), "tekst PDF-a (98) je pouzdaniji od OCR-a (80)");
            // v3.0.2 (5.4): tačan tekst ostaje kada je nova vrednost OCR (manje ili jednako pouzdana) ili pouzdanost nije poznata
            Assert.IsTrue(UpisUBazu.OcrVarijantaZadrzava("SBGT26_SRB04", "SBGT26_SRBO4", 98, 80));
            Assert.IsTrue(UpisUBazu.OcrVarijantaZadrzava("SBGT26_SRB04", "SBGT26_SRBO4", 90, 90));
            Assert.IsTrue(UpisUBazu.OcrVarijantaZadrzava("SBGT26_SRB04", "SBGT26_SRBO4", null, 98));
            Assert.IsFalse(UpisUBazu.OcrVarijantaZadrzava("SBGT26_SRB04", "SBGT26_SRB06", 80, 98), "prava razlika cifre nije OCR varijanta");
        }

        [TestMethod]
        public void D6_RL430_sirova_r8_KP_1_26_nije_KP_12_6()
        {
            Assert.IsFalse(UpisUBazu.IsteGrupeCifara("KP 1/26", "KP 12/6"));
            Assert.IsTrue(UpisUBazu.IsteGrupeCifara("SBGT26_SRBOS", "SBGT26_SRB05"), "OCR O/0, S/5 (Y1, UID 3451)");
            Assert.IsTrue(UpisUBazu.IsteGrupeCifara("KP 42/26", "KP42/26"), "razmak nije grupa cifara");
            Assert.IsTrue(UpisUBazu.IsteGrupeCifara(null, "KP 12/6"), "zapis pre 3.3.13 nema sirovu r8");
            ZapisTl Z(string r8s) => new ZapisTl { Kljuc = "ref:x", Ref = UpisUBazu.NormOznaka(r8s), RefSirova = r8s, Nhm4 = "1201", BrojKola = 20, Neto = 1000000 };
            Assert.AreEqual(Z("KP 1/26").Ref, Z("KP 12/6").Ref, "normalizovana r8 je ista – zato se čuva sirova");
            Assert.IsFalse(UpisUBazu.IstaVerzijaLista(Z("KP 1/26"), Z("KP 12/6"), false));
            Assert.IsTrue(UpisUBazu.IstaVerzijaLista(Z("SBGT26_SRBOS"), Z("SBGT26_SRB05"), false));
        }
    }
}
