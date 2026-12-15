using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Pravila;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.3.12 – ispravke iz dnevne analize 13.12. (Y1–Y4).</summary>
    [TestClass]
    public partial class V3312Tests
    {
        // ------------------------------------------------------------------------------------------- Y6 / K5e – broj voza već vezan za posao (UID 2122, 26G742 → 1731)

        [TestMethod]
        public void K5e_broj_voza_vec_vezan_za_jedan_posao_tekuceg_obrta_vezuje_dogadjaj()
        {
            // 1731 ima referencu 26X621; događaji „voz br. 26G742“ su vezani za 1731 03.12. u 13:15 (nit / ID najave). Mail „26G742 KP/LTE“ 03.12. u 16:57.
            var prim = new DateTime(2026, 12, 3, 16, 57, 0);
            var vezani = new List<(int job, DateTime kreirano)> { (1731, new DateTime(2026, 12, 3, 13, 15, 0)), (1731, new DateTime(2026, 12, 2, 15, 57, 0)) };
            Assert.AreEqual(1731, UpisUBazu.PosaoPoVezanomBrojuVoza(vezani, prim));
        }

        [TestMethod]
        public void K5e_broj_voza_dva_posla_ili_stari_obrt_ne_vezuje()
        {
            var prim = new DateTime(2026, 12, 3, 16, 57, 0);
            Assert.IsNull(UpisUBazu.PosaoPoVezanomBrojuVoza(new List<(int, DateTime)> { (1731, prim.AddHours(-3)), (1800, prim.AddDays(-1)) }, prim), "dva posla – šatl, nije jedan");
            Assert.IsNull(UpisUBazu.PosaoPoVezanomBrojuVoza(new List<(int, DateTime)> { (1731, prim.AddDays(-9)) }, prim), "poslednja veza starija od 7 dana – drugi obrt istog broja");
            Assert.IsNull(UpisUBazu.PosaoPoVezanomBrojuVoza(new List<(int, DateTime)>(), prim));
            // code-review 3.3.12 (R-L434): šatl B11 – isti broj voza posle 4 dana je drugi obrt (ranije 7 dana)
            Assert.IsNull(UpisUBazu.PosaoPoVezanomBrojuVoza(new List<(int, DateTime)> { (1731, prim.AddDays(-5)) }, prim), "5 dana – drugi obrt šatla");
            Assert.AreEqual(1731, UpisUBazu.PosaoPoVezanomBrojuVoza(new List<(int, DateTime)> { (1731, prim.AddDays(-3.5)) }, prim));
        }

        // ------------------------------------------------------------------------------------------- Y3 / #154 – razlog predloga 2450 + 2451

        [TestMethod]
        public void Y3_2450_2451_list_bez_datuma_razlog_po_razmaku_ne_nepoznat_datum()
        {
            // Stvarno stanje u bazi (13.12.): oba prijema 30.11.2026 21:44 / 21:52 (isti dan), list 2450 ima datum 08.10.2025,
            // list 2451 nema datum (zapis TL "dt":"" – i u bkp_3311_f19, F19 nije menjao datume).
            var o = UpisUBazu.OdlukaTranzita(2450, new DateTime(2026, 11, 30, 21, 44, 19), new DateTime(2025, 10, 8),
                                             2451, new DateTime(2026, 11, 30, 21, 52, 34), null, null, null);
            Assert.IsFalse(o.spoji, "nikad automatsko spajanje kada hronologija nije sigurna");
            StringAssert.Contains(o.razlog, "418 dana");
            StringAssert.Contains(o.razlog, "> 45");
            Assert.IsFalse(o.razlog.Contains("nije poznat"), "razlog mora biti #154 (razmak), ne „datum prolaza nije poznat“: " + o.razlog);
        }

        // ------------------------------------------------------------------------------------------- Y1 / Y2 – nova verzija SBGT26_SRB05 (UID 3451, posao 3702)

        // Stvarni zapisi TL posla 3702 (tmpJobsPolje 105140 iz UID 2679 – OCR, i 157660 iz UID 3451 – tekst PDF-a)
        private const string Tl2679 = "{\"k\":\"ref:SBGT26SRBOS|539|141\",\"o\":\"CIM\",\"p\":false,\"n4\":\"1201\",\"nid\":14193,\"on\":\"\",\"bk\":27,\"ne\":1337500.0,\"ta\":null,\"br\":null,\"om\":\"\",\"rid\":\"\",\"pov\":false,\"kola\":[],\"r8\":\"SBGT26SRBOS\",\"sm\":1,\"vl\":\"DOLAZAK\",\"dt\":\"2026-12-03\",\"se\":\"\",\"pos\":null,\"pri\":null,\"m25\":[1337500]}";
        private const string Tl3451 = "{\"k\":\"r62:22-382507-0022-151076\",\"o\":\"CIM\",\"p\":false,\"n4\":\"\",\"nid\":null,\"on\":\"\",\"bk\":27,\"ne\":1337500.0,\"ta\":null,\"br\":null,\"om\":\"\",\"rid\":\"\",\"pov\":false,\"kola\":[],\"r8\":\"SBGT26SRB05\",\"sm\":1,\"vl\":\"DOLAZAK\",\"dt\":\"2026-12-04\",\"se\":\"K\",\"pos\":3414,\"pri\":2864,\"m25\":[13375000]}";

        [TestMethod]
        public void Y1_nova_verzija_sa_referencom_bez_OCR_zamene_O0_S5_je_ista_verzija_lista()
        {
            var stari = Newtonsoft.Json.JsonConvert.DeserializeObject<ZapisTl>(Tl2679);
            var novi = Newtonsoft.Json.JsonConvert.DeserializeObject<ZapisTl>(Tl3451);
            Assert.IsTrue(UpisUBazu.IstaVerzijaLista(stari, novi), "SBGT26SRBOS (OCR) i SBGT26SRB05 (tekst) – isti list, 27 kola, isti neto: zapis se zamenjuje (27, ne 54)");
            Assert.IsTrue(UpisUBazu.IstaReferencaOcr("SBGT26SRBOS", "SBGT26SRB05"));
            Assert.IsTrue(UpisUBazu.IstaReferencaOcr("KP1I0", "KP110"));
            Assert.IsFalse(UpisUBazu.IstaReferencaOcr("SBGT26SRB05", "SBGT26SRB06"), "različita cifra nije OCR zamena");
            Assert.IsFalse(UpisUBazu.IstaReferencaOcr("284F", "288F"));
            // code-review 3.3.12: razdvajači ostaju granice („KP 1/26“ ≠ „KP 12/6“), a „_“ / razmak / „-“ su isti razdvajač
            Assert.IsFalse(UpisUBazu.IstaReferencaOcr("KP 1/26", "KP 12/6"));
            Assert.IsTrue(UpisUBazu.IstaReferencaOcr("SBGT26_SRBOS", "SBGT26 SRB05"));
        }

        [TestMethod]
        public void Y1_ista_verzija_je_simetricna_i_trazi_cifru_i_slovo_u_obe_reference()
        {
            ZapisTl Z(string r) => new ZapisTl { Kljuc = "ref:" + r, Ref = r, BrojKola = 20, Neto = 1000000 };
            Assert.AreEqual(UpisUBazu.IstaVerzijaLista(Z("S0I7"), Z("SOI7")), UpisUBazu.IstaVerzijaLista(Z("SOI7"), Z("S0I7")), "redosled argumenata ne sme da menja odluku");
            Assert.IsFalse(UpisUBazu.IstaVerzijaLista(Z("S0I"), Z("SOI")), "„SOI“ nema cifru – nije oznaka koja sme da veže verzije");
            Assert.IsFalse(UpisUBazu.IstaVerzijaLista(Z("SOI"), Z("S0I")));
        }

        [TestMethod]
        public void Y1_razlicite_reference_koje_nisu_OCR_zamena_ostaju_dva_lista()
        {
            var stari = Newtonsoft.Json.JsonConvert.DeserializeObject<ZapisTl>(Tl2679);
            var novi = Newtonsoft.Json.JsonConvert.DeserializeObject<ZapisTl>(Tl3451.Replace("SBGT26SRB05", "SBGT26SRB06"));
            Assert.IsFalse(UpisUBazu.IstaVerzijaLista(stari, novi), "druga oznaka voza (SRB06) je drugi list");
        }

        [TestMethod]
        public void Y3_datum_nepoznat_i_kratak_razmak_ostaje_nepoznat_datum()
        {
            // isti mail, jedan list bez datuma, drugi list 5 dana pre prijema – razmak ≤ 60: hronologija i dalje nepoznata, ne spaja se
            var prim = new DateTime(2026, 11, 30, 10, 0, 0);
            var o = UpisUBazu.OdlukaTranzita(1, prim, new DateTime(2026, 11, 25), 2, prim, null, null, null);
            Assert.IsFalse(o.spoji);
            StringAssert.Contains(o.razlog, "nije poznat");
        }
    }
}
