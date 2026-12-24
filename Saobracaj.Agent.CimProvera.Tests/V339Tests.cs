using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json;
using Saobracaj.Agent.CimProvera.Baza;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.3.9: hitno V1/V15/V6/V7 (#139, #140, #144) i ostale tačke.</summary>
    [TestClass]
    public partial class V339Tests
    {
        // ------------------------------------------------------------------------------------------- pomoćno

        internal static ListPosla List(string kljuc, int? st2, int smer, int? otp = null, int? up = null, int brojKola = 0, string obrazac = "CIM", bool prazna = false,
                                      int? pos = null, int? pri = null, string nhm4 = "", string brojVoza = "", int? dok = null)
        {
            var p = new PodaciPosla { KljucPosiljke = kljuc, Smer = smer, Obrazac = obrazac, Prazna = prazna, Nhm4 = prazna ? "9922" : nhm4, BrojVoza = brojVoza, VrstaLista = smer == 2 ? "ODLAZAK" : "DOLAZAK" };
            if (st2.HasValue) p.V["Stanica2ID"] = st2.Value;
            if (otp.HasValue) p.V["OtpravnaID"] = otp.Value;
            if (up.HasValue) p.V["UputnaID"] = up.Value;
            if (brojKola > 0) p.V["BrojKola1"] = brojKola;
            if (pos.HasValue) p.V["PosiljalacID"] = pos.Value;
            if (pri.HasValue) p.V["PrimalacID"] = pri.Value;
            return new ListPosla { P = p, DokId = dok, Oznaka = kljuc };
        }

        // zapisi TL iz baze 10.12. (posao 3697 i 4542 – isti CUV 83 007047 3832 011469, Ferest Busca → Ortisoara)
        private const string Z3697a = "{\"k\":\"sadrzaj:69e623a55321b62e833dd47d\",\"o\":\"CUV\",\"p\":true,\"n4\":\"9922\",\"nid\":24794,\"on\":\"\",\"bk\":28,\"ne\":0.0,\"ta\":null,\"br\":null,\"om\":\"\",\"rid\":\"\",\"pov\":false,\"kola\":[],\"r8\":\"\",\"sm\":1,\"vl\":\"TRANZIT\",\"dt\":\"\",\"se\":\"\",\"pos\":1584,\"pri\":2708,\"r1z\":\"ferest rail roma 33100 udine firma\",\"r4z\":\"cereal docks east europe municipiul timisoara ortisoara timis romania\"}";
        private const string Z3697b = "{\"k\":\"sadrzaj:8d97b3d513b0355892910b9c\",\"o\":\"CUV\",\"p\":true,\"n4\":\"9922\",\"nid\":24794,\"on\":\"\",\"bk\":28,\"ne\":0.0,\"ta\":null,\"br\":null,\"om\":\"\",\"rid\":\"\",\"pov\":false,\"kola\":[],\"r8\":\"\",\"sm\":1,\"vl\":\"TRANZIT\",\"dt\":\"\",\"se\":\"\",\"pos\":1584,\"pri\":2708,\"r1z\":\"ferest rail roma 33100 udine firma\",\"r4z\":\"cereal docks east europe municipiul timisoara ortisoara timis romania\"}";
        private const string Z3697c = "{\"k\":\"sadrzaj:90245a3574482332caffb7fc\",\"o\":\"CUV\",\"p\":true,\"n4\":\"9922\",\"nid\":24794,\"on\":\"\",\"bk\":28,\"ne\":0.0,\"ta\":null,\"br\":null,\"om\":\"\",\"rid\":\"\",\"pov\":false,\"kola\":[],\"r8\":\"\",\"sm\":1,\"vl\":\"TRANZIT\",\"dt\":\"\",\"se\":\"\",\"pos\":1584,\"pri\":2708,\"r1z\":\"ferest rail roma 33100 udine firma\",\"r4z\":\"cereal docks east europe municipiul timisoara ortisoara timis romania\"}";
        private const string Z4542 = "{\"k\":\"r62:83-007047-3832-011469\",\"o\":\"CUV\",\"p\":true,\"n4\":\"9922\",\"nid\":24794,\"on\":\"\",\"bk\":28,\"ne\":0.0,\"ta\":null,\"br\":null,\"om\":\"\",\"rid\":\"\",\"pov\":false,\"kola\":[],\"r8\":\"\",\"sm\":1,\"vl\":\"TRANZIT\",\"dt\":\"2026-12-04\",\"se\":\"\",\"pos\":1584,\"pri\":2708,\"r1z\":\"ferest rail roma 33100 udine firma\",\"r4z\":\"cereal docks east europe municipiul timisoara ortisoara timis romania\"}";
        // posao 3488: CUV 1 kola Vrbas → Sl. Brod i prazan „1.CIM_291_1.pdf“ (ref:291F, Prigrevica → Revere) iz UID 2205
        private const string Z3488cuv = "{\"k\":\"r62:72-233064-3212-175201\",\"o\":\"CUV\",\"p\":true,\"n4\":\"9922\",\"nid\":24794,\"on\":\"\",\"bk\":1,\"ne\":0.0,\"ta\":null,\"br\":null,\"om\":\"\",\"rid\":\"\",\"pov\":false,\"kola\":[\"338407643380\"],\"r8\":\"\",\"sm\":2,\"vl\":\"ODLAZAK\",\"dt\":\"\",\"se\":\"Ta\",\"pos\":1857,\"pri\":null}";
        private const string Z3488cim291 = "{\"k\":\"ref:291F|276|400\",\"o\":\"CIM\",\"p\":false,\"n4\":\"1001\",\"nid\":14022,\"on\":\"\",\"bk\":0,\"ne\":null,\"ta\":null,\"br\":null,\"om\":\"\",\"rid\":\"\",\"pov\":false,\"kola\":[],\"r8\":\"291F\",\"sm\":2,\"vl\":\"ODLAZAK\",\"dt\":\"\",\"se\":\"\",\"pos\":1671,\"pri\":1701}";

        private static ZapisTl Z(string json) => JsonConvert.DeserializeObject<ZapisTl>(json);

        // ------------------------------------------------------------------------------------------- V1 / V15 (#139, #9, #5)

        [TestMethod]
        public void V1_UID_2205_prazan_CIM_291_Prigrevica_i_CUV_Vrbas_nisu_isti_voz()
        {
            // UID 2205 (4.12.): CUV 72 233064 3212 17520-1 (1 kola, Vrbas → Sl. Brod, Stanica2 Vrbas) i „1.CIM_291_1.pdf“ (voz 291, Prigrevica → Revere) –
            // do 3.3.8 jedan voz, pa je CIM 291 postao zapis posla 3488 (i kasnije „nova verzija“ CIM-a voza 291 – V1)
            var cuv = List("r62:72-233064-3212-175201", 88, 2, 88, 979, 1, "CUV", true, 1857, dok: 1);
            var cim = List("ref:291F|276|400", 276, 2, 276, 400, 0, "CIM", false, 1671, 1701, "1001", "291F", 2);
            var v = UpisUBazu.Vozovi(new List<ListPosla> { cuv, cim });
            Assert.AreEqual(2, v.Count, "različita Stanica2 = različit obrt, nikad isti voz");
            // Bor 55 i Bor teretna 56 su isti čvor – isti voz
            var b1 = List("r62:72-1-3212-1", 55, 2, 55, 400, 10, nhm4: "2601", pos: 1, pri: 2, dok: 3);
            var b2 = List("r62:72-1-3212-2", 56, 2, 56, 400, 10, nhm4: "2601", pos: 1, pri: 2, dok: 4);
            Assert.AreEqual(1, UpisUBazu.Vozovi(new List<ListPosla> { b1, b2 }).Count);
            Assert.IsFalse(UpisUBazu.RazlicitaStanica2(b1, b2));
            // nepročitana Stanica2 jednog lista ne razdvaja
            Assert.IsFalse(UpisUBazu.RazlicitaStanica2(cuv, List("x", null, 2)));
        }

        [TestMethod]
        public void V1_jaka_veza_po_kljucu_samo_pun_r62()
        {
            Assert.IsTrue(UpisUBazu.JakaVeza("ključ r62:72-255026-3212-176700"));
            Assert.IsFalse(UpisUBazu.JakaVeza("ključ ref:291F|276|400"), "ref sa brojem voza (UID 3002 → 3488) je slaba veza – prolazi proveru stanica i obrta");
            Assert.IsFalse(UpisUBazu.JakaVeza("ključ sadrzaj:e8d9f9ff027809e549d0b913"));
            Assert.IsFalse(UpisUBazu.JakaVeza("ključ list:he mim has anpeca|2bif|prigrevica|revere italy"));
            Assert.IsFalse(UpisUBazu.JakaVeza("referenca i relacija ref:KP4226|391|1350"));
            Assert.IsFalse(UpisUBazu.JakaVeza("dosije: isti tovarni list kao UID 2205"));
            Assert.IsFalse(UpisUBazu.JakaVeza(""));
            Assert.IsFalse(UpisUBazu.JakaVeza(null));
        }

        [TestMethod]
        public void V1_V15_kod_slaba_veza_prolazi_proveru_stanica_i_obrta()
        {
            // UpisVoza: provera „drugi tovarni list?“ (DrugeStanice) i „drugi obrt“ (DrugiObrt) važi za svaku vezu osim punog r62
            var kod = System.IO.File.ReadAllText(System.IO.Path.Combine(KorenRepoa(), @"Saobracaj.Agent.CimProvera.Jezgro\Baza\UpisVoza.cs"));
            Assert.IsTrue(kod.Contains("!JakaVeza(veza) && !noviPosloviMaila.Contains(id.Value) && !IspravkaIstogVoza("));   // v3.8.2 (B16): izuzetak je samo ispravljen list istog voza
            Assert.IsTrue(kod.Contains("!JakaVeza(veza) && !noviPosloviMaila.Contains(id.Value) && DrugiObrt("));
            Assert.IsFalse(kod.Contains("!veza.StartsWith(\"ključ\", StringComparison.Ordinal) && !noviPosloviMaila"), "stari uslov (svaki ključ je jak) ne sme ostati");
            Assert.IsTrue(kod.Contains("Vozovi(List<ListPosla> listovi, Func<int?, int?> cvor = null)"));
        }

        // ------------------------------------------------------------------------------------------- V7 (#140, #4, #56)

        [TestMethod]
        public void V7_tri_kopije_istog_CUV_bez_r62_i_kola_su_jedan_list_UID_2998()
        {
            var a = Z(Z3697a); var b = Z(Z3697b); var c = Z(Z3697c); var r = Z(Z4542);
            Assert.IsTrue(UpisUBazu.IstaKopijaBezKola(a, b));
            Assert.IsTrue(UpisUBazu.IstiZapis(a, b), "kopije u istom mailu – jedan zapis, ne 28 + 28");
            Assert.IsTrue(UpisUBazu.IstiZapis(a, c), "kopija iz ranijeg maila (7.12.) – zamena, ne zbir");
            Assert.IsTrue(UpisUBazu.IstaKopijaBezKola(c, r), "LDV sa punim r62 (UID 2991) je isti list kao zapis posla 3697 – nema novog posla 4542");
            Assert.IsTrue(UpisUBazu.IstaVerzijaLista(c, r));
        }

        [TestMethod]
        public void V7_kopija_bez_kola_negativni_slucajevi()
        {
            var a = Z(Z3697a);
            var drugiPrimalac = Z(Z3697b); drugiPrimalac.Primalac = 9999; drugiPrimalac.R4Znaci = "neko drugi";
            Assert.IsFalse(UpisUBazu.IstaKopijaBezKola(a, drugiPrimalac), "druge stranke – drugi list");
            var drugiBroj = Z(Z3697b); drugiBroj.BrojKola = 27;
            Assert.IsFalse(UpisUBazu.IstaKopijaBezKola(a, drugiBroj), "drugi broj kola");
            var drugiDatum = Z(Z4542); var d2 = Z(Z4542); d2.Kljuc = "sadrzaj:x"; d2.Datum = "2026-12-11";
            Assert.IsFalse(UpisUBazu.IstaKopijaBezKola(drugiDatum, d2), "drugi datum lista – drugi obrt šatla");
            var jedna = Z(Z3697b); jedna.BrojKola = 1; var jedna2 = Z(Z3697a); jedna2.BrojKola = 1;
            Assert.IsFalse(UpisUBazu.IstaKopijaBezKola(jedna, jedna2), "list jednih kola (CIM po vagonu) nikad");
            var masa = Z(Z3697b); masa.Tara = 556220; var masa2 = Z(Z3697a); masa2.Tara = 600000;
            Assert.IsFalse(UpisUBazu.IstaKopijaBezKola(masa, masa2), "različita tara");
            var r1 = Z(Z4542); var r2 = Z(Z4542); r2.Kljuc = "r62:83-007047-3832-011470";
            Assert.IsFalse(UpisUBazu.IstaKopijaBezKola(r1, r2), "dve pune različite r62 su dva lista (#5)");
        }

        [TestMethod]
        public void V7_kopije_u_istom_mailu_spojene_pre_upisa()
        {
            // SpojiKopije: CUV NHM 9922 … .pdf i CUV za stampu.pdf (UID 2998) – ista otpravna/uputna, 28 kola, iste stranke, bez r62 i masa
            var a = List("sadrzaj:69e6", null, 1, 420, 1030, 28, "CUV", true, 1584, 2708, dok: 30282);
            var b = List("sadrzaj:8d97", null, 1, 420, 1030, 28, "CUV", true, 1584, 2708, dok: 30283);
            a.P.VrstaLista = b.P.VrstaLista = "TRANZIT";
            var s = UpisUBazu.SpojiKopije(new List<ListPosla> { a, b });
            Assert.AreEqual(1, s.Count, "jedan list – 28 kola, ne 56");
            // druga uputna – dva lista
            var c = List("sadrzaj:8d97", null, 1, 420, 1031, 28, "CUV", true, 1584, 2708, dok: 30283);
            c.P.VrstaLista = "TRANZIT";
            Assert.AreEqual(2, UpisUBazu.SpojiKopije(new List<ListPosla> { a, c }).Count);
        }

        // ------------------------------------------------------------------------------------------- V6 (#144)

        [TestMethod]
        public void V6_teretnica_voza_291_ide_poslu_ciji_list_nosi_kola()
        {
            var kola28 = V337Tests.Kola("3380497", 28).Select(BrojKolaUic.Cifre).ToList();
            var stari = new List<ZapisTl> { Z(Z3488cuv), Z(Z3488cim291) };
            // 4543: CIM voza 291 – 28 kola (r18/r21)
            var novi = new List<ZapisTl> { new ZapisTl { Kljuc = "list:he mim", Obrazac = "CIM", BrojKola = 28, Smer = 2 } };
            Assert.IsNotNull(UpisUBazu.OdlukaPremestanjaTeretnice(kola28, "voz:291#1", stari, novi, ""), "list novog posla navodi 28 kola");
            // list novog posla bez broja kola, ali spisak je voza 291 = voz novog posla
            var noviBez = new List<ZapisTl> { new ZapisTl { Kljuc = "list:he mim", Obrazac = "CIM", BrojKola = 0, Smer = 2 } };
            Assert.IsNotNull(UpisUBazu.OdlukaPremestanjaTeretnice(kola28, "voz:291#1", stari, noviBez, "291F"));
            Assert.IsNull(UpisUBazu.OdlukaPremestanjaTeretnice(kola28, "voz:288#1", stari, noviBez, "291F"), "drugi voz – ostaje");
            // stari posao nosi kola teretnice – ostaje (v3.3.6 L3.2)
            var stariNosi = new List<ZapisTl> { new ZapisTl { Kljuc = "r62:x", Kola = kola28.Take(3).ToList(), BrojKola = 3, Smer = 2 } };
            Assert.IsNull(UpisUBazu.OdlukaPremestanjaTeretnice(kola28, "voz:291#1", stariNosi, novi, "291F"));
            // stari posao po broju kola nosi teretnicu (list bez brojeva kola, 28 kola) – ostaje
            var stariBroj = new List<ZapisTl> { new ZapisTl { Kljuc = "r62:x", BrojKola = 28, Smer = 2 } };
            Assert.IsNull(UpisUBazu.OdlukaPremestanjaTeretnice(kola28, "voz:291#1", stariBroj, novi, "291F"));
        }

        // ------------------------------------------------------------------------------------------- pomoćno

        internal static string KorenRepoa()
        {
            var d = new System.IO.DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (d != null && !System.IO.Directory.Exists(System.IO.Path.Combine(d.FullName, "Saobracaj.Agent.CimProvera.Jezgro"))) d = d.Parent;
            return d?.FullName ?? @"C:\Users\Stefan\source\repos\Saobracaj";
        }
    }
}
