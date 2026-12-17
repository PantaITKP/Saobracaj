using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Citanje;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.5.0 – A3/A4: nalazi provere 3.4.0 i dnevne analize 17.12. (R-L546 – R-L552).</summary>
    [TestClass]
    public class V350Tests
    {
        private static UpisUBazu.AktivnaTeretnica Ter(int id, int prioritet, IEnumerable<string> kola)
        {
            var t = new UpisUBazu.AktivnaTeretnica { Id = id, Prioritet = prioritet };
            foreach (var k in kola) t.Kola.Add(k);
            return t;
        }

        private static List<string> Kola(int od, int n) => Enumerable.Range(od, n).Select(i => "5380" + (6550000 + i).ToString()).ToList();

        // ------------------------------------------------------------------ A3.1 (R-L546): 3697 grupa 2 – 56 stavki za 28 kola

        [TestMethod, TestCategory("V350")]
        public void A31_ista_kola_u_dve_aktivne_teretnice_grupe_je_duplikat_zadrzava_se_excel()
        {
            // 6196 = 26_CIT23 … (RO39).xlsm (prioritet 1), 6623 = CIT23 … (RO39).pdf (prioritet 3) – istih 28 kola
            var r = UpisUBazu.DupleTeretniceOdluka(new[] { Ter(6623, 3, Kola(0, 28)), Ter(6196, 1, Kola(0, 28)) });
            Assert.AreEqual(1, r.Count);
            Assert.AreEqual(6623, r[0].zamenjena);
            Assert.AreEqual(6196, r[0].zadrzana);
            Assert.AreEqual(28, r[0].istih);
        }

        [TestMethod, TestCategory("V350")]
        public void A31_delovi_voza_sa_razlicitim_kolima_nisu_duplikat()
        {
            // 2298: GG055_empty.xls (15) + GG057.empty.xls (15) – dva dela istog voza
            Assert.AreEqual(0, UpisUBazu.DupleTeretniceOdluka(new[] { Ter(2248, 1, Kola(0, 15)), Ter(2249, 1, Kola(100, 15)) }).Count);
            // 7284: 22 + 15 kola sa 7 istih (manje od 80 % manje) – nije duplikat (otvoreno pitanje, INTERNO invarijante)
            Assert.AreEqual(0, UpisUBazu.DupleTeretniceOdluka(new[] { Ter(7221, 3, Kola(0, 22)), Ter(7222, 1, Kola(15, 15)) }).Count);
        }

        [TestMethod, TestCategory("V350")]
        public void A31_isti_prioritet_zadrzava_vise_kola_pa_stariju()
        {
            var r = UpisUBazu.DupleTeretniceOdluka(new[] { Ter(10, 3, Kola(0, 20)), Ter(11, 3, Kola(0, 21)) });
            Assert.AreEqual(10, r.Single().zamenjena, "više kola ostaje");
            r = UpisUBazu.DupleTeretniceOdluka(new[] { Ter(12, 3, Kola(0, 20)), Ter(11, 3, Kola(0, 20)) });
            Assert.AreEqual(12, r.Single().zamenjena, "stariji (manji ID) ostaje");
        }

        // ------------------------------------------------------------------ A4.6 (R-L547): lanac pripajanja 6713 → 6315 → 4052

        [TestMethod, TestCategory("V350")]
        public void A46_krajnji_posao_lanca_pripajanja()
        {
            var p = new Dictionary<int, int> { { 6713, 6315 }, { 6315, 4052 } };
            Assert.AreEqual(4052, UpisUBazu.KrajnjiPosao(6713, p));
            Assert.AreEqual(4052, UpisUBazu.KrajnjiPosao(6315, p));
            Assert.AreEqual(4052, UpisUBazu.KrajnjiPosao(4052, p));
            // petlja se ne vrti
            Assert.AreEqual(2, UpisUBazu.KrajnjiPosao(1, new Dictionary<int, int> { { 1, 2 }, { 2, 1 } }));
        }

        // ------------------------------------------------------------------ A4.3 (R-L548): vrsta posla iz nesigurnih listova (3941 → 5813)

        private static ZapisTl Tl(string vrsta, bool nesigurna) => new ZapisTl { Kljuc = Guid.NewGuid().ToString(), Obrazac = "CIM", VrstaLista = vrsta, Smer = 1, VrstaNesigurna = nesigurna ? true : (bool?)null };

        [TestMethod, TestCategory("V350")]
        public void A43_vecina_samo_iz_pouzdano_procitanih_listova()
        {
            // 3919: 4 od 5 „dolazak“ (pouzdani), 3941: tranzit iz nečitljivih uputnih – ne odlučuju
            var g1 = new List<ZapisTl> { Tl("DOLAZAK", false), Tl("DOLAZAK", false), Tl("TRANZIT", true), Tl("TRANZIT", true), Tl("TRANZIT", true) };
            var (v, s1, s2) = UpisUBazu.VrstaPosla(new List<List<ZapisTl>> { g1, new List<ZapisTl>() });
            Assert.AreEqual("NEPOTPUN", v);
            Assert.AreEqual("CEKA", s2);
            // bez pouzdanih listova – svi listovi (kao do sada); posao se tada štiti u upisu (ZadrzatiVrstuPosla)
            var (v2, _, s22) = UpisUBazu.VrstaPosla(new List<List<ZapisTl>> { new List<ZapisTl> { Tl("TRANZIT", true), Tl("TRANZIT", true) }, new List<ZapisTl>() });
            Assert.AreEqual("TRANZIT", v2);
            Assert.AreEqual("NIJE_POTREBNA", s22);
        }

        [TestMethod, TestCategory("V350")]
        public void A43_promena_vrste_iz_nesigurnih_listova_se_ne_prihvata()
        {
            Assert.IsTrue(UpisUBazu.ZadrzatiVrstuPosla("NEPOTPUN", "TRANZIT"));
            Assert.IsTrue(UpisUBazu.ZadrzatiVrstuPosla("TRANZIT", "NEPOTPUN"));
            Assert.IsTrue(UpisUBazu.ZadrzatiVrstuPosla("NEPOTPUN", "DOMACI"));
            Assert.IsFalse(UpisUBazu.ZadrzatiVrstuPosla("NEPOTPUN", "CIM-CIM"), "dopuna grupe 2 nije promena vrste");
            Assert.IsFalse(UpisUBazu.ZadrzatiVrstuPosla("TRANZIT", "TRANZIT"));
            Assert.IsFalse(UpisUBazu.ZadrzatiVrstuPosla(null, "TRANZIT"));
        }

        [TestMethod, TestCategory("V350")]
        public void A43_nesigurne_stanice_lista()
        {
            var p = new PodaciPosla();
            p.Poreklo.Add(new PoljePorekla { Kolona = "OtpravnaID", Vrednost = 482, Pouzdanost = 100 });
            p.Poreklo.Add(new PoljePorekla { Kolona = "UputnaID", Vrednost = 328, Pouzdanost = 100 });
            Assert.IsFalse(UpisUBazu.StaniceNesigurne(p));
            p.Poreklo.Add(new PoljePorekla { Kolona = "UputnaID", Vrednost = null, Pouzdanost = 0, Tekst = "Bedgugen" });
            Assert.IsTrue(UpisUBazu.StaniceNesigurne(p), "uputna nečitljiva (3941)");
            var q = new PodaciPosla();
            q.Poreklo.Add(new PoljePorekla { Kolona = "OtpravnaID", Vrednost = 482, Pouzdanost = 72 });
            q.Poreklo.Add(new PoljePorekla { Kolona = "UputnaID", Vrednost = 329, Pouzdanost = 100 });
            Assert.IsTrue(UpisUBazu.StaniceNesigurne(q), "pouzdanost < 85");
        }

        // ------------------------------------------------------------------ A4.7 (R-L549): list = zbir dve najave (6704 ↔ 6313 + 6703)

        [TestMethod, TestCategory("V350")]
        public void A47_list_24_kola_je_zbir_dve_najave()
        {
            var k = new List<UpisUBazu.KandidatZbiraNajava>
            {
                new UpisUBazu.KandidatZbiraNajava { Id = 6313, Kola = 12, BrutoT = 950m },
                new UpisUBazu.KandidatZbiraNajava { Id = 6703, Kola = 12, BrutoT = 960m },
            };
            var (jedna, zbir, opis) = UpisUBazu.NajaveZaList(k, 24, 1910.95m);
            Assert.IsNull(jedna);
            CollectionAssert.AreEquivalent(new[] { 6313, 6703 }, zbir);
            StringAssert.Contains(opis, "zbir najava");
        }

        [TestMethod, TestCategory("V350")]
        public void A47_jedna_najava_od_vise_kandidata_po_kolima_i_brutu()
        {
            var k = new List<UpisUBazu.KandidatZbiraNajava>
            {
                new UpisUBazu.KandidatZbiraNajava { Id = 1, Kola = 12, BrutoT = 950m },
                new UpisUBazu.KandidatZbiraNajava { Id = 2, Kola = 20, BrutoT = 1500m },
            };
            var (jedna, zbir, _) = UpisUBazu.NajaveZaList(k, 12, 955m);
            Assert.AreEqual(1, jedna);
            Assert.IsNull(zbir);
        }

        [TestMethod, TestCategory("V350")]
        public void A47_nejednoznacno_ili_bez_poklapanja_je_interno()
        {
            var k = new List<UpisUBazu.KandidatZbiraNajava>
            {
                new UpisUBazu.KandidatZbiraNajava { Id = 1, Kola = 12, BrutoT = 950m },
                new UpisUBazu.KandidatZbiraNajava { Id = 2, Kola = 12, BrutoT = 952m },
            };
            var (j1, z1, o1) = UpisUBazu.NajaveZaList(k, 12, 951m);
            Assert.IsNull(j1); Assert.IsNull(z1); StringAssert.Contains(o1, "više mogućnosti");
            var (j2, z2, o2) = UpisUBazu.NajaveZaList(k, 24, 2500m);
            Assert.IsNull(j2); Assert.IsNull(z2); StringAssert.Contains(o2, "nijedna");
        }

        // ------------------------------------------------------------------ A4.2 (R-L550): stanice iz teksta najave (UID 3916 SURC017)

        [TestMethod, TestCategory("V350")]
        public void A42_mesta_iz_eta_redova_i_odrediste()
        {
            const string telo = "Dear CER & KP,\r\n\r\nNext week we will have the next train to Surcin (SURC017):\r\n\r\nParameter: 36x 2axle HB wagons, max. 560 m\r\n\r\n"
                              + "ETA Sturovo\r\nFriday, 25.12.2026 at 18:00\r\nPKPC hand over to CER\r\nETA Subotica\r\nCER HU - ?\r\nCER hand over to KP\r\nETA Surcin\r\nKP - ?\r\n";
            var (mesta, odr) = NajavaPosla.MestaIzTeksta(telo, "Aviso next Surcin Train (SURC017)");
            Assert.AreEqual("Surcin", odr);
            CollectionAssert.AreEqual(new[] { "Surcin", "Sturovo", "Subotica" }.OrderBy(x => x).ToList(), mesta.OrderBy(x => x).ToList());
            Assert.IsTrue(mesta.IndexOf("Sturovo") < mesta.IndexOf("Subotica"), "redom puta");
        }

        [TestMethod, TestCategory("V350")]
        public void A42_tekst_bez_mesta_ne_daje_relaciju()
        {
            var (mesta, odr) = NajavaPosla.MestaIzTeksta("Please confirm the transport.\r\nThank you!", "RE: transport");
            Assert.AreEqual(0, mesta.Count);
            Assert.AreEqual("", odr);
        }

        // ------------------------------------------------------------------ A4.1 (R-L551): najava iz imena nepročitanog .doc (UID 3880)

        [TestMethod, TestCategory("V350")]
        public void A41_relacija_i_vreme_iz_imena_fajla_najave()
        {
            const string ime = "NAJAVA - KP Polesella - Sremska Mitrovica 20.12.2026. 23.00";
            Assert.IsTrue(NajavaPosla.MozdaNajava(ime));
            var (od, doS) = UpisUBazu.RelacijaIzNaslova(ime);
            StringAssert.Contains(doS, "Sremska Mitrovica");
            StringAssert.Contains(od, "Polesella");
            var s = NajavaPosla.IzTeksta("ETA: " + ime, "ime fajla", 2026);
            Assert.AreEqual(new DateTime(2026, 12, 20, 23, 0, 0), s.Predaja);
            Assert.IsFalse(s.PredajaBezSata);
        }
    }
}
