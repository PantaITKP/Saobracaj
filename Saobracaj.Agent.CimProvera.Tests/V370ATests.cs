using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Model;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.7.0 – blok A (ostatak 3.6.0).</summary>
    [TestClass]
    public class V370ATests
    {
        [TestMethod]
        public void A5_ex_oznaka_je_oznaka_prethodnog_voza_ne_OCR_sum()
        {
            foreach (var o in new[] { "exRuSz008/26", "ex SDEE17", "EX-279F", "ex.GG054" })
                Assert.AreEqual("oznaka prethodnog voza", PosaoIzDokumenata.NijeReferenca(o, o, new CimList()), o);
            // nije „ex“ + oznaka: obične reči i reference ostaju kako su bile
            Assert.IsFalse(PosaoIzDokumenata.OznakaPrethodnogVoza("export"));
            Assert.IsFalse(PosaoIzDokumenata.OznakaPrethodnogVoza("Expedition"));
            Assert.IsFalse(PosaoIzDokumenata.OznakaPrethodnogVoza("KP 42/26"));
            Assert.IsNull(PosaoIzDokumenata.NijeReferenca("KP 42/26", "KP 42/26", new CimList()));
        }

        [TestMethod]
        public void A1_satl_treci_posao_drugog_obrta_ne_blokira_par()
        {
            System.DateTime D(int d) => new System.DateTime(2026, 12, d);
            // 3477 (raniji obrt, odlazak 03.12.) ne blokira par 3496 (dolazak 06.12.) + 3699 (odlazak 07.12.)
            Assert.IsTrue(UpisUBazu.ObrtVanPara(D(1), D(3), D(6), D(7)));
            // 8652 (dolazak 20.12.) je sledeći obrt
            Assert.IsTrue(UpisUBazu.ObrtVanPara(D(20), D(20), D(6), D(7)));
            // preklapanje, isti dan i nepoznat datum – zaštita ostaje
            Assert.IsFalse(UpisUBazu.ObrtVanPara(D(5), D(6), D(6), D(7)));
            Assert.IsFalse(UpisUBazu.ObrtVanPara(D(7), D(9), D(6), D(7)));
            // odlazak trećeg posla pre dolaska para je dokaz i bez datuma njegovog dolaska
            Assert.IsTrue(UpisUBazu.ObrtVanPara(null, D(3), D(6), D(7)));
            // code-review 3.7.0: samo dolazak trećeg posla pre para (kola možda još stoje) – nije dokaz, zaštita ostaje
            Assert.IsFalse(UpisUBazu.ObrtVanPara(D(1), null, D(6), D(7)));
            Assert.IsFalse(UpisUBazu.ObrtVanPara(null, null, D(6), D(7)));
        }

        [TestMethod]
        public void A3_prateca_strana_nije_CIT7_najava_ni_list()
        {
            System.Collections.Generic.List<Saobracaj.Agent.CimProvera.Citanje.Rec> R(string t) =>
                new System.Collections.Generic.List<Saobracaj.Agent.CimProvera.Citanje.Rec>(System.Linq.Enumerable.Select(t.Split(' '), x => new Saobracaj.Agent.CimProvera.Citanje.Rec { T = x }));
            var faktura = R("FAKTURA Invoice No 6472 Seller Buyer Amount EUR VAT total payment terms bank IBAN certificate of origin quality analysis");
            Assert.IsFalse(Saobracaj.Agent.CimProvera.Citanje.PdfStrane.LiciNaCit7IliNajavu(faktura));
            Assert.IsFalse(Saobracaj.Agent.CimProvera.Citanje.PdfStrane.LiciNaListIliSpisak(faktura, null));
            Assert.IsTrue(Saobracaj.Agent.CimProvera.Citanje.PdfStrane.LiciNaCit7IliNajavu(R("CIT 7 Nachträgliche Verfügung")));
            Assert.IsTrue(Saobracaj.Agent.CimProvera.Citanje.PdfStrane.LiciNaCit7IliNajavu(R("Najava voza za 22.12.")));
            Assert.IsTrue(Saobracaj.Agent.CimProvera.Citanje.PdfStrane.LiciNaCit7IliNajavu(R("Wagon number list")));
            Assert.IsTrue(Saobracaj.Agent.CimProvera.Citanje.PdfStrane.LiciNaCarinskuIliT1(R("TRANZITNA DEKLARACIJA T1 MRN 26RS")));
            Assert.IsFalse(Saobracaj.Agent.CimProvera.Citanje.PdfStrane.LiciNaCarinskuIliT1(faktura));
        }

        [TestMethod]
        public void CR_referenca_ugovora_nije_oznaka_voza()
        {
            Assert.IsNull(UpisUBazu.OznakaIzReference("KP 42/26"));
            Assert.IsNull(UpisUBazu.OznakaIzReference("KP04826"));
            Assert.IsNull(UpisUBazu.OznakaIzReference(""));
            Assert.IsNotNull(UpisUBazu.OznakaIzReference("009BARNIS26"));
            Assert.IsNotNull(UpisUBazu.OznakaIzReference("284F"));
            Assert.IsNotNull(UpisUBazu.OznakaIzReference("06/2026"));
            Assert.IsNotNull(UpisUBazu.OznakaIzReference("HER-SAD87"));
        }

        private static byte[] Slika(int w, int h, System.Drawing.Imaging.ImageFormat f)
        {
            using (var b = new System.Drawing.Bitmap(w, h))
            using (var ms = new System.IO.MemoryStream()) { b.Save(ms, f); return ms.ToArray(); }
        }

        [TestMethod]
        public void A2_strana_veca_od_8000_px_se_smanjuje_pre_API()
        {
            var velika = Slika(8400, 120, System.Drawing.Imaging.ImageFormat.Png);
            var mala = Saobracaj.Agent.CimProvera.Citanje.CitanjeApi.SmanjiZaApi(velika);
            using (var i = System.Drawing.Image.FromStream(new System.IO.MemoryStream(mala)))
            {
                Assert.IsTrue(i.Width <= 8000 && i.Width >= 7700, "širina " + i.Width);
                Assert.AreEqual(System.Drawing.Imaging.ImageFormat.Png.Guid, i.RawFormat.Guid);
            }
            var visoka = Slika(100, 9000, System.Drawing.Imaging.ImageFormat.Jpeg);
            using (var i = System.Drawing.Image.FromStream(new System.IO.MemoryStream(Saobracaj.Agent.CimProvera.Citanje.CitanjeApi.SmanjiZaApi(visoka))))
            {
                Assert.IsTrue(i.Height <= 8000, "visina " + i.Height);
                Assert.AreEqual(System.Drawing.Imaging.ImageFormat.Jpeg.Guid, i.RawFormat.Guid);
            }
            var obicna = Slika(2480, 3508, System.Drawing.Imaging.ImageFormat.Png);
            Assert.AreSame(obicna, Saobracaj.Agent.CimProvera.Citanje.CitanjeApi.SmanjiZaApi(obicna));
        }
    }
}
