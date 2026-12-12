using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Radionica;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.3.10: S4 (probna obrada ne ostavlja poslove, #150), S5 (Defender – fajl, UID i posao u poruci).</summary>
    public partial class V3310Tests
    {
        [TestMethod]
        public void S4_brisanje_probnih_redova_samo_Alat_i_Provera_nikad_Agent()
        {
            Assert.IsTrue(RadniProstor.SmeDaBriseIzvor("Provera"));
            Assert.IsTrue(RadniProstor.SmeDaBriseIzvor("alat"));
            // nepoznat naziv bi NormIzvor pretvorio u Agent – brisanje se odbija
            Assert.IsFalse(RadniProstor.SmeDaBriseIzvor("Agent"));
            Assert.IsFalse(RadniProstor.SmeDaBriseIzvor("Provera "));
            Assert.IsFalse(RadniProstor.SmeDaBriseIzvor(null));
            Assert.IsFalse(RadniProstor.SmeDaBriseIzvor("Test"));
            Assert.AreEqual(UpisUBazu.IzvorAgent, UpisUBazu.NormIzvor("Provera "), "zato je zaštita potrebna");
            var ex = Assert.ThrowsException<InvalidOperationException>(() => RadniProstor.ObrisiTmpPodatke("Server=nepostoji;Database=x;Connect Timeout=1", null, "Agent"));
            StringAssert.Contains(ex.Message, "nikad ne brišu");
            // provera foldera briše svoje redove na početku i na kraju (bez --zadrzi)
            var kod = Kod("Saobracaj.Agent.CimProvera", "ProveraFoldera.cs");
            StringAssert.Contains(kod, "if (online && !nastavi) RadniProstor.ObrisiTmpPodatke(konekcija, null, IzvorTekuci);");
            StringAssert.Contains(kod, "if (online && !zadrzi)");
        }

        [TestMethod]
        public void S3_najava_4931_nalazi_posao_iz_dokumenta_4836_bez_kola_297F()
        {
            // najava UID 3219 (11.12. 12:56): Zrenjanin Fabrika (143) → Poggio Rusco (480), broj vlaka „naknadno“, predaja Šid 15.12. 08:00, 30 kola
            var tekst = "Predmet / Subject: | NAJAVA VLAKA / train announcement\nbroj vlaka / train number | naknadno\notpremni kolodvor / source station | Zrenjanin Fabrika\n"
                        + "uputni kolodvor / destination station | Poggio Rusco\nbroj vagona / number of wagons | 30\npredviđeni datum i vrijeme predaje / planned handover date and time | 15.12.2026. 08:00\n";
            var s = Citanje.NajavaPosla.IzTeksta(tekst, "Najava voza Zrenjanin Fabrika - Poggio Rusco.xlsx");
            Assert.AreEqual("", s.Voz, "„naknadno“ nije broj voza");
            var o = new UpisUBazu.OdlukaNajave { Grupa = 2, Vrsta = "NEPOTPUN", Stanica2 = 143, Otpravna = 143, Uputna = 480 };
            var predaja = new DateTime(2026, 12, 15, 8, 0, 0);
            var mail = new DateTime(2026, 12, 11, 12, 56, 55);
            Func<int?, int?> cvor = x => x;
            // 4836: CIM 297F (radna verzija, bez kola), dokument 11.12. 11:30, grupa 2 STIGLA
            var k4836 = new UpisUBazu.KandidatNajave { Id = 4836, IzNajave = false, BezKola = true, Stanica2 = 143, Otpravna = 143, Uputna = 480, Datum = new DateTime(2026, 12, 11, 11, 30, 53), Voz = "297F", Stanje = "STIGLA" };
            Assert.AreEqual(4836, UpisUBazu.IzaberiPosaoNajave(o, s, predaja, new[] { k4836 }, cvor, mail).id);
            // bez vremena maila (staro ponašanje) – 3,9 dana > 3, nije kandidat
            Assert.IsNull(UpisUBazu.IzaberiPosaoNajave(o, s, predaja, new[] { k4836 }, cvor).id);
            // posao iz dokumenta SA kolima (prethodni obrt) nije kandidat van ±3 dana
            var saKolima = new UpisUBazu.KandidatNajave { Id = 4700, IzNajave = false, BezKola = false, Stanica2 = 143, Otpravna = 143, Uputna = 480, Datum = new DateTime(2026, 12, 11, 11, 30, 53), Stanje = "STIGLA" };
            Assert.IsNull(UpisUBazu.IzaberiPosaoNajave(o, s, predaja, new[] { saKolima }, cvor, mail).id);
            // dokument stariji od 3 dana pre maila najave – drugi obrt
            var star = new UpisUBazu.KandidatNajave { Id = 4600, IzNajave = false, BezKola = true, Stanica2 = 143, Otpravna = 143, Uputna = 480, Datum = mail.AddDays(-4), Stanje = "STIGLA" };
            Assert.IsNull(UpisUBazu.IzaberiPosaoNajave(o, s, predaja, new[] { star }, cvor, mail).id);
            // kandidati se čitaju sa BrojKola grupe
            StringAssert.Contains(Kod("Saobracaj.Agent.CimProvera.Jezgro", "Baza", "PosaoIzNajave.cs"), "IzaberiPosaoNajave(o, s, datum, kandidati, GlavnaStanica, m.Primljeno)");
        }

        [TestMethod]
        public void S5_Defender_poruka_navodi_fajl_UID_i_posao()
        {
            var ex = new IOException("Operation did not complete successfully because the file contains a virus or potentially unwanted software.");
            var (interno, upoz) = UpisUBazu.PorukaGreskePriloga("GG058.pdf", 30111, 3201, 4540, @"\\192.168.1.6\Cloude\Agenti\CimProvera\poslovi", ex);
            foreach (var t in new[] { interno, upoz })
            {
                StringAssert.Contains(t, "GG058.pdf");
                StringAssert.Contains(t, "UID 3201");
                StringAssert.Contains(t, "posao 4540");
                StringAssert.Contains(t, "dokument 30111");
            }
            StringAssert.Contains(interno, "Defender");
            var (i2, _) = UpisUBazu.PorukaGreskePriloga("a.pdf", 1, 2, null, @"C:\x", new UnauthorizedAccessException("Access denied"));
            StringAssert.Contains(i2, "bez posla");
            Assert.IsFalse(i2.Contains("Defender"));
            // greška jednog priloga ne prekida ostale (try je unutar petlje po dokumentu)
            StringAssert.Contains(Kod("Saobracaj.Agent.CimProvera.Jezgro", "Baza", "UpisUBazu.cs"), "PorukaGreskePriloga(PriloziPosla.ImeFajla(d.ime), d.id, m.Uid, tekuciPosao");
        }
    }
}
