using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Agent.CimProvera.Pravila;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.4.0 – grupa „Čitanje“: A7 (R-L492 Euro Gas), A8 (R-L447 „12wagons“), A10/N23 (keš OCR-a po hešu slike), A10/N24 (brojač „Kraj: obrađeno“).</summary>
    [TestClass]
    public class V340CitanjeTests
    {
        private static List<string> Kola(int n, int pocetak = 0) => Enumerable.Range(pocetak, n).Select(i => "3381" + (7300000 + i).ToString() + "0").ToList();

        // ------------------------------------------------------------------ A7 – R-L492 (UID 3603 Euro Gas, posao 5813, teretnica 5748)

        [TestMethod, TestCategory("V340")]
        public void A7_R_L520_spisak_sa_brojem_kola_grupe_prima_se_kada_r18_navodi_samo_prva_kola()
        {
            // 5 listova (r21: 2/7/2/5/8 kola), r18 svakog lista navodi samo prvo kolo; spisak CIT 23 ima svih 24 kola
            var spisak = Kola(24);
            var prva = new[] { 0, 2, 9, 11, 16 }.Select(i => spisak[i]).ToList();
            var listovi = new[] { 2, 7, 2, 5, 8 }.Select((n, i) => new Baza.ZapisTl { BrojKola = n, Kola = new List<string> { prva[i] } }).ToList();
            var (broj, _) = Baza.UpisUBazu.KolaListovaGrupe(listovi, 0);
            Assert.AreEqual(24, broj);
            Assert.IsTrue(Baza.UpisUBazu.SpisakMenjaPosao(spisak, prva, broj), "spisak od 24 kola sa svim kolima iz r18 je spisak listova grupe (R-L492)");
            // 3698 / 1865 (Triassio): 30 kola po r21, r18 navodi 1 (odnosno 3) kola – spisak od 30 kola sa tim kolima
            var sp30 = Kola(30, 100);
            Assert.IsTrue(Baza.UpisUBazu.SpisakMenjaPosao(sp30, sp30.Take(1), 30));
            Assert.IsTrue(Baza.UpisUBazu.SpisakMenjaPosao(sp30, new[] { sp30[3], sp30[17], sp30[29] }, 30));
        }

        [TestMethod, TestCategory("V340")]
        public void A7_R_L520_zastite_ostaju()
        {
            var spisak = Kola(24);
            // kolo iz r18 koga nema na spisku – drugi spisak
            Assert.IsFalse(Baza.UpisUBazu.SpisakMenjaPosao(spisak, new[] { spisak[0], Kola(1, 500)[0] }, 24));
            // manje kola od broja kola listova (LDC8: 28 od 30)
            Assert.IsFalse(Baza.UpisUBazu.SpisakMenjaPosao(spisak.Take(23), spisak.Take(2), 24));
            // L4 (UID 2279): CUV jednih kola + K200 voza sa 27 kola – spisak drugog voza
            var k27 = Kola(27, 200);
            Assert.IsFalse(Baza.UpisUBazu.SpisakMenjaPosao(k27, k27.Take(1), 1));
            // V300: isti skup, više kola od pročitanih listova (ID 1654) – nepromenjeno
            Assert.IsTrue(Baza.UpisUBazu.SpisakMenjaPosao(Kola(5), Kola(4), 4));
        }

        // ------------------------------------------------------------------ A8 – R-L447 (UID 3131 „reexport docs_12wagons.pdf“, teretnica 4556)

        [TestMethod, TestCategory("V340")]
        public void A8_R_L521_broj_kola_u_tekstu_bez_razmaka_i_na_vise_jezika()
        {
            Assert.AreEqual(12, Provere.BrojKolaUTekstu("reexport docs_12wagons"));
            Assert.AreEqual(13, Provere.BrojKolaUTekstu("reexport docs_13 wagons"));
            Assert.AreEqual(12, Provere.BrojKolaUTekstu("12Wagen"));
            Assert.AreEqual(12, Provere.BrojKolaUTekstu("12 Waggons"));
            Assert.AreEqual(12, Provere.BrojKolaUTekstu("12waggons"));
            Assert.AreEqual(12, Provere.BrojKolaUTekstu("wykaz 12 wagonów"));
            Assert.AreEqual(12, Provere.BrojKolaUTekstu("12 wagony"));
            Assert.AreEqual(35, Provere.BrojKolaUTekstu("35 vagónov"));
            Assert.AreEqual(35, Provere.BrojKolaUTekstu("35 vagonů"));
            Assert.AreEqual(12, Provere.BrojKolaUTekstu("12vagona"));
            Assert.AreEqual(12, Provere.BrojKolaUTekstu("12kola"));
            Assert.AreEqual(20, Provere.BrojKolaUTekstu("20 вагони"));
            Assert.AreEqual(33, Provere.BrojKolaUTekstu("CUV_Beograd ran.-Malasewice 33 empty wagons NHM-9922"));
            Assert.AreEqual(35, Provere.BrojKolaUTekstu("CIT 23 35 vagona Ostrava hlavni nadrazi"));
            Assert.AreEqual(0, Provere.BrojKolaUTekstu("CIT 23 wagon list"));
            Assert.AreEqual(0, Provere.BrojKolaUTekstu("wagon list 26G749"));
        }

        [TestMethod, TestCategory("V340")]
        public void A8_R_L521_ocekivan_broj_kola_spiska_iz_imena_fajla()
        {
            // OCR je pročitao 11 od 12 kola – spisak nije potpun (API za stranu)
            Assert.AreEqual(12, LokalniCitac.OcekivanoKolaIzImena("reexport docs_12wagons.pdf", 11));
            Assert.AreEqual(12, LokalniCitac.OcekivanoKolaIzImena("Mail.eml/reexport docs_12wagons.pdf", 11));
            Assert.AreEqual(28, LokalniCitac.OcekivanoKolaIzImena("CIT 23 za 28 vagona.xls", 27));
            Assert.AreEqual(0, LokalniCitac.OcekivanoKolaIzImena("reexport docs_12wagons.pdf", 12), "sva kola pročitana");
            Assert.AreEqual(0, LokalniCitac.OcekivanoKolaIzImena("reexport docs_12wagons.pdf", 6), "pola kola – fajl ima više spiskova / deo voza, ne nagađa se");
            Assert.AreEqual(0, LokalniCitac.OcekivanoKolaIzImena("reexport docs_1.pdf", 11), "„_1“ nije broj kola");
            Assert.AreEqual(0, LokalniCitac.OcekivanoKolaIzImena("CIT-23 wagon list.xlsx", 5));
            Assert.AreEqual(0, LokalniCitac.OcekivanoKolaIzImena("reexport docs_12wagons.pdf", 0), "bez pročitanih kola – nije spisak");
        }

        // ------------------------------------------------------------------ A10 / N23 – keš OCR-a po hešu slike (UID 3853 posle 3807, 26G750)

        [TestMethod, TestCategory("V340")]
        public void A10_N23_R_L522_kes_OCR_a_po_hesu_slike_daje_isti_rezultat()
        {
            var cfg = RegresijaTests.Cfg(Path.Combine(Path.GetTempPath(), "CimProveraTest", "stanje"));
            if (!Ocr.Dostupan(cfg.TessdataFolder, cfg.OcrJezici, out var razlog)) Assert.Inconclusive(razlog);
            var kes = Path.Combine(Path.GetTempPath(), "CimProveraTest", "ocr_kes_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                var slika = V284Tests.SlikaTeksta(1240, 1000, System.Drawing.RotateFlipType.Rotate90FlipNone);
                List<Rec> prvo; string nap1; int ugao1;
                using (var o = new Ocr(cfg.TessdataFolder, cfg.OcrJezici) { KesFolder = kes })
                {
                    prvo = o.Prepoznaj(slika, out nap1);
                    ugao1 = o.PoslednjiUgao;
                    Assert.AreEqual(0, o.KesPogodaka, "prvo čitanje je OCR");
                    Assert.AreEqual(270, ugao1, nap1);
                }
                var ocekivano = prvo.Select(r => r.T + "@" + r.X0.ToString("0.0000") + "," + r.Y0.ToString("0.0000") + "," + r.Pouzdanost.ToString("0.000")).ToList();
                // pozivalac menja koordinate vraćenih reči (pretvaranje u koordinate strane) – keš ne sme da se promeni
                foreach (var r in prvo) { r.X0 += 0.5; r.Y0 += 0.5; }
                // drugi PDF (drugo ime i drugi bajtovi fajla), iste slike strana – novi proces (nova instanca), isti keš
                using (var o = new Ocr(cfg.TessdataFolder, cfg.OcrJezici) { KesFolder = kes })
                {
                    o.Prepoznaj(V284Tests.SlikaTeksta(1240, 1000, System.Drawing.RotateFlipType.RotateNoneFlipNone), out _);
                    Assert.AreEqual(0, o.KesPogodaka, "druga slika – OCR");
                    var drugo = o.Prepoznaj(slika, out var nap2);
                    Assert.AreEqual(1, o.KesPogodaka, "ista slika – iz keša");
                    Assert.AreEqual(ugao1, o.PoslednjiUgao, "ugao se vraća iz keša");
                    Assert.AreEqual(nap1, nap2);
                    CollectionAssert.AreEqual(ocekivano, drugo.Select(r => r.T + "@" + r.X0.ToString("0.0000") + "," + r.Y0.ToString("0.0000") + "," + r.Pouzdanost.ToString("0.000")).ToList());
                }
                // bez keša – isti rezultat kao iz keša (R6: keš samo ubrzava)
                using (var o = new Ocr(cfg.TessdataFolder, cfg.OcrJezici))
                {
                    var bez = o.Prepoznaj(slika, out _);
                    CollectionAssert.AreEqual(ocekivano, bez.Select(r => r.T + "@" + r.X0.ToString("0.0000") + "," + r.Y0.ToString("0.0000") + "," + r.Pouzdanost.ToString("0.000")).ToList());
                    Assert.IsNull(o.FajlKesa(slika, 300), "bez KesFolder nema keša");
                }
            }
            finally { try { Directory.Delete(kes, true); } catch { } }
        }

        [TestMethod, TestCategory("V340")]
        public void A10_N23_R_L522_kljuc_kesa_zavisi_od_slike_i_dpi_a_ne_od_imena_fajla()
        {
            var o = new Ocr(Path.GetTempPath(), "eng") { KesFolder = Path.Combine(Path.GetTempPath(), "nema") };
            var a = new byte[] { 1, 2, 3 }; var b = new byte[] { 1, 2, 4 };
            Assert.AreEqual(o.FajlKesa(a, 300), o.FajlKesa((byte[])a.Clone(), 300));
            Assert.AreNotEqual(o.FajlKesa(a, 300), o.FajlKesa(b, 300));
            Assert.AreNotEqual(o.FajlKesa(a, 300), o.FajlKesa(a, 110));
            Assert.AreNotEqual(o.FajlKesa(a, 300), new Ocr(Path.GetTempPath(), "eng", 0.5) { KesFolder = o.KesFolder }.FajlKesa(a, 300), "drugi prag reči – drugi ključ");
            Assert.IsNull(o.FajlKesa(new byte[0], 300));
        }

        // ------------------------------------------------------------------ A10 / N24 – „Kraj: obrađeno N poruka“ (log 16.12. 07:45 UID 3848)

        private static RedPoruka.Stavka S(long uid) => new RedPoruka.Stavka { Uid = uid, Folder = "INBOX", Kljuc = "agenti@kprevoz.co.rs|n24-" + uid + "@test", MessageId = "n24-" + uid + "@test", Od = "a@b.c", Naslov = "test " + uid };

        [TestMethod, TestCategory("V340")]
        public void A10_N24_R_L523_brojac_obradjenih_broji_i_mail_bez_izvestaja()
        {
            var q = new RedPoruka(new Stanje(), new Stanje.FolderStanje { PoslednjiUid = 10 }, 3, null, false);
            // 3848: samo slike iz potpisa + događaj (Gotova); 3853: isti list kao 3807 (Gotova); treći mail sa izveštajem (Obradjena)
            var n = q.Obradi(new[] { S(11), S(12), S(13) }, (s, ps) => { ps.Status = "Ok"; return s.Uid == 13 ? Korak.Obradjena : Korak.Gotova; });
            Assert.AreEqual(3, n, "obrađene su sve tri poruke");
            Assert.AreEqual(1, q.Izvestaja);
            // privremena greška se ne broji
            var q2 = new RedPoruka(new Stanje(), new Stanje.FolderStanje { PoslednjiUid = 10 }, 3, null, false);
            Assert.AreEqual(0, q2.Obradi(new[] { S(21) }, (s, ps) => Korak.PrivremenaGreska));
            Assert.AreEqual(0, q2.Izvestaja);
            Assert.AreEqual("Kraj: obrađeno 2 poruka (izveštaj za 1); OCR strana 14.", AgentRad.KrajProlaza(2, 1, 14));
            Assert.AreEqual("Kraj: obrađeno 0 poruka; OCR strana 0.", AgentRad.KrajProlaza(0, 0, 0));
        }
    }
}
