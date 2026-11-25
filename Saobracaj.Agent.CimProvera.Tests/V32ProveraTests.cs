using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Model;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.2 – ispravke posle provere 24.11. (IZVESTAJ_v3.2 odeljak 9 i odluke korisnika 9.1–14).</summary>
    [TestClass]
    public class V32ProveraTests
    {
        private static readonly Pravila.PraviloKp Kp = new Pravila.PraviloKp("3212", "Kombinovani prevoz", new[] { "KP", "Kombinovani prevoz d.o.o." });

        [TestMethod]
        public void T92_test_fw_re_nikad_nisu_oznaka_voza()
        {
            Assert.IsFalse(UpisUBazu.KljuceviPara("FW: fw test1").Any(), string.Join(",", UpisUBazu.KljuceviPara("FW: fw test1")));
            Assert.IsFalse(UpisUBazu.KljuceviPara("FW: FW test 3").Any());
            CollectionAssert.Contains(UpisUBazu.KljuceviPara("HER-SAD 82 plan in Novi Sad").ToList(), "HER|SAD#82");
        }

        [TestMethod]
        public void T96_broj_voza_iz_naslova_i_teksta_ex_za_prazna()
        {
            CollectionAssert.Contains(UpisUBazu.KljuceviPara("RE: Aviso za voz br 4_ugalj_Subotica gr - Prahovo").ToList(), "VOZ#4");
            CollectionAssert.Contains(UpisUBazu.KljuceviPara("RE: Status najave_Prahovo 4").ToList(), "PRAHOVO#4");
            // „ex Prahovo 4“ – bez saEx nije znak, uz saEx (prazna kola u odlasku) jeste
            Assert.IsFalse(UpisUBazu.KljuceviPara("povratak praznih vagona ex Prahovo 4.").Contains("PRAHOVO#4"));
            CollectionAssert.Contains(UpisUBazu.KljuceviPara("povratak praznih vagona ex Prahovo 4.", true).ToList(), "PRAHOVO#4");
            Assert.IsFalse(UpisUBazu.KljuceviPara("Zavrsio kao voz 45660").Any(k => k.StartsWith("VOZ#")), "petocifren broj nije broj voza za par");
        }

        private static ZapisTl Z(string r8, string nhm, int bk, int smer, string kljuc = "ref:x") =>
            new ZapisTl { Ref = r8, Nhm4 = nhm, BrojKola = bk, Smer = smer, Kljuc = kljuc, Obrazac = "CIM" };

        [TestMethod]
        public void T91_T94_nova_verzija_lista_po_referenci_u_istoj_grupi()
        {
            // GK30: nacrt (ref, bez r62) i konačni CIM (r62), grupa 2, 32 kola
            Assert.IsTrue(UpisUBazu.IstaVerzijaLista(Z("GK30", "1205", 32, 2, "ref:GK30|362|1098"), Z("GK30", "1205", 32, 2, "r62:72-240036-3212-161400"), false));
            // 270F: ispravljen nacrt, 0 kola
            Assert.IsTrue(UpisUBazu.IstaVerzijaLista(Z("270F", "1001", 0, 2, "ref:270F|318|480"), Z("270F", "1001", 0, 2, "ref:270F|318|564"), false));
            // druga grupa, druga referenca, list za jedna kola (CIM po vagonu) – nikad
            Assert.IsFalse(UpisUBazu.IstaVerzijaLista(Z("GK30", "1205", 32, 2), Z("GK30", "1205", 32, 1), false));
            Assert.IsFalse(UpisUBazu.IstaVerzijaLista(Z("HERSAD80", "", 19, 1), Z("SADHER80", "", 19, 1), false));
            Assert.IsFalse(UpisUBazu.IstaVerzijaLista(Z("ID1654", "2701", 1, 1, "r62:a"), Z("ID1654", "2701", 1, 1, "r62:b"), false));
            Assert.IsFalse(UpisUBazu.IstaVerzijaLista(Z("4", "1001", 0, 2), Z("4", "1001", 0, 2), false), "referenca samo od cifara nije dovoljna");
            // amonijak UID 259: dva lista sa različitom r62, ista referenca i broj kola – dva lista, ne verzije
            Assert.IsFalse(UpisUBazu.IstaVerzijaLista(Z("AVISA1", "3102", 12, 1, "r62:72-1-3212-001784"), Z("AVISA1", "3102", 12, 1, "r62:72-1-3212-001792"), true));
            var x = Z("LDC8", "1205", 30, 2); x.Neto = 1000000; var y = Z("LDC8", "1205", 30, 2); y.Neto = 500000;
            Assert.IsFalse(UpisUBazu.IstaVerzijaLista(x, y, false), "neto se razlikuje > 10 %");
        }

        [TestMethod]
        public void T10_dva_cuv_sa_razlicitom_r62_nisu_isti_voz()
        {
            ListPosla L(string kljuc, bool prazna) { var p = new PodaciPosla { KljucPosiljke = kljuc, Prazna = prazna, Obrazac = "CUV" }; return new ListPosla { P = p }; }
            Assert.IsTrue(UpisUBazu.RazlicitiCuv(L("r62:83-032003-2183-01840", true), L("ref:263E|564|301", true)));
            Assert.IsFalse(UpisUBazu.RazlicitiCuv(L("r62:83-032003-2183-01840", true), L("r62:83-032003-2183-01840", true)));
        }

        [TestMethod]
        public void T13_napomena_samo_kratki_redovi_bez_ponavljanja()
        {
            Assert.AreEqual("Grupa 1: 27 tov. + 1 praz. kola", UpisUBazu.KratkaNapomena("Grupa 1: 27 tov. + 1 praz. kola"));
            Assert.AreEqual("KP tovarni list po r58a (ugovorni prevoznik 3212)", UpisUBazu.KratkaNapomena("KP tovarni list po r58a (ugovorni prevoznik 3212) – r62 nije pouzdana"));
            Assert.IsTrue(UpisUBazu.KratkaNapomena(new string('x', 500)).Length <= 140);
            var n = UpisUBazu.NapomenaRedovi(null, new[] { "r16 ≠ r62", "Grupa 1: 27 tov. + 1 praz. kola" });
            Assert.AreEqual("r16 ≠ r62\nGrupa 1: 27 tov. + 1 praz. kola", n);
            Assert.IsNull(UpisUBazu.NapomenaRedovi(n, new[] { "r16 ≠ r62" }), "isti red se ne ponavlja");
            StringAssert.StartsWith(UpisUBazu.NapomenaRedovi(n, new[] { "novo" }), "novo\n");
        }

        [TestMethod]
        public void T12_kp_po_r58a_samo_pouzdano()
        {
            UgovorniPrevoznik R(string sifra, string tekst, double p) => new UgovorniPrevoznik { Status = StatusRubrike.Popunjeno, Sifra = sifra, Tekst = tekst, Pouzdanost = p };
            Assert.IsTrue(PosaoIzDokumenata.KpPoR58a(R("3212", "", 0.9), Kp, "3212"));
            Assert.IsTrue(PosaoIzDokumenata.KpPoR58a(R("", "Kombinovani prevoz d.o.o. 3212", 0.95), Kp, "3212"));
            Assert.IsFalse(PosaoIzDokumenata.KpPoR58a(R("3212", "", 0.6), Kp, "3212"), "nepouzdano pročitana r58a ne odlučuje");
            Assert.IsFalse(PosaoIzDokumenata.KpPoR58a(R("2151", "PKP Cargo", 0.95), Kp, "3212"));
        }

        [TestMethod]
        public void V321_broj_kola_iz_r21_pocet_vagonu()
        {
            Assert.AreEqual(20, PosaoIzDokumenata.BrojKolaIzOpisa("viz výkaz vozů / siehe Wagenliste\nHnědé uhlí NHM 27021000\nPočet vagónů/Rechnumg des waggons:   20"));
            Assert.AreEqual(17, PosaoIzDokumenata.BrojKolaIzOpisa("Number of wagons: 17"));
            Assert.AreEqual(0, PosaoIzDokumenata.BrojKolaIzOpisa("Specification of wagons + loading list"));
        }

        [TestMethod]
        public void V321_vrsta_posla_po_vecini_listova()
        {
            var g1 = Enumerable.Range(0, 16).Select(i => new ZapisTl { Kljuc = "d" + i, Obrazac = "CIM", VrstaLista = "DOLAZAK", Smer = 1 }).ToList();
            g1.Add(new ZapisTl { Kljuc = "t", Obrazac = "CIM", VrstaLista = "TRANZIT", Smer = 1 });
            var (vrsta, s1, s2) = UpisUBazu.VrstaPosla(new List<List<ZapisTl>> { g1, new List<ZapisTl>() });
            Assert.AreEqual("NEPOTPUN", vrsta, "16 dolazaka + 1 tranzit = dolazak (čeka grupu 2), ne tranzit");
            Assert.AreEqual("CEKA", s2);
            var tr = new List<ZapisTl> { new ZapisTl { VrstaLista = "TRANZIT", Smer = 1 } };
            Assert.AreEqual("TRANZIT", UpisUBazu.VrstaPosla(new List<List<ZapisTl>> { tr, new List<ZapisTl>() }).vrsta);
        }

        [TestMethod]
        public void V321_uic_platioca_i_placanje_za_druge_deonice()
        {
            Assert.AreEqual("3128", PosaoIzDokumenata.UicPlatioca("INRAIL 3128", "", "3212"));
            Assert.AreEqual("3154", PosaoIzDokumenata.UicPlatioca("Neka firma d.o.o.", "Frachtzahler RS: Neka firma d.o.o. UIC 3154", "3212"));
            Assert.AreEqual("", PosaoIzDokumenata.UicPlatioca("Kombinovani prevoz 3212", "", "3212"), "nikad UIC KP-a");
            Assert.AreEqual("", PosaoIzDokumenata.UicPlatioca("Firma 2026", "", "3212"), "godina nije UIC");
            // UMIAS (tačka 11): InRail plaća deonice HR/SI/IT, ne KP
            var a = Pravila.Provere.AnalizirajR7("Placanje u RS za Flaénik na HR,SI,IT: INRAIL 3128", Kp);
            Assert.IsFalse(a.ZaSrbiju.Any(), string.Join(" | ", a.Platioci.Select(x => x.Opseg + " => " + x.Naziv)));
        }

        private sealed class RedOdgovora : Citanje.IApiKlijent
        {
            public readonly Queue<Citanje.ApiOdgovor> Red = new Queue<Citanje.ApiOdgovor>();
            public int Poziva;
            public Citanje.ApiOdgovor Procitaj(byte[] png, string sistem, string uputstvo, string model) { Poziva++; return Red.Count > 0 ? Red.Dequeue() : new Citanje.ApiOdgovor { Tekst = "nije json" }; }
        }

        private const string IspravanCim = "{\"vrsta\":\"cim\",\"pouzdanost_vrste\":0.9,\"rubrike\":{\"r62\":{\"vrednost\":\"72 24003-6\",\"citat\":\"72 240036\",\"pouzdanost\":0.9}}}";

        [TestMethod]
        public void T7_odsecen_odgovor_ponovo_jednom_u_kes_samo_ispravan()
        {
            var st = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cimprovera-321a-" + System.Guid.NewGuid().ToString("N"));
            try
            {
                var k = new RedOdgovora();
                k.Red.Enqueue(new Citanje.ApiOdgovor { Tekst = "{\"vrsta\":\"cim\",\"rubrike\":{\"r1\":{\"vre", StopReason = "max_tokens" });
                k.Red.Enqueue(new Citanje.ApiOdgovor { Tekst = IspravanCim, StopReason = "end_turn" });
                var api = new Citanje.CitanjeApi(new AgentConfig { StanjeFolder = st, CitanjeApi = true, ApiKljuc = "x", ApiDnevniLimitStrana = 10 }, null, k);
                var png = new byte[] { 0x89, 0x50, 1, 2, 3 };
                var a = api.Procitaj(png, "str. 1");
                Assert.IsNotNull(a); Assert.AreEqual(2, k.Poziva, "odsečen → odmah još jednom");
                Assert.IsTrue(api.Procitaj(png, "str. 1").IzKesa); Assert.AreEqual(2, k.Poziva, "ispravan odgovor je u kešu");
                Assert.IsTrue(api.Interno.Any(x => x.Contains("odsečen")));
            }
            finally { if (System.IO.Directory.Exists(st)) System.IO.Directory.Delete(st, true); }
        }

        [TestMethod]
        public void T7_neispravan_odgovor_najvise_dva_pokusaja_pa_lokalni_ocr()
        {
            var st = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cimprovera-321b-" + System.Guid.NewGuid().ToString("N"));
            try
            {
                var k = new RedOdgovora();   // uvek „nije json“
                var cfg = new AgentConfig { StanjeFolder = st, CitanjeApi = true, ApiKljuc = "x", ApiDnevniLimitStrana = 10 };
                var png = new byte[] { 0x89, 0x50, 7, 7, 7 };
                Assert.IsNull(new Citanje.CitanjeApi(cfg, null, k).Procitaj(png, "str. 1"));
                Assert.IsNull(new Citanje.CitanjeApi(cfg, null, k).Procitaj(png, "str. 1"));
                var api3 = new Citanje.CitanjeApi(cfg, null, k);
                Assert.IsNull(api3.Procitaj(png, "str. 1"));
                Assert.AreEqual(2, k.Poziva, "najviše 2 pokušaja ukupno, i kroz nova pokretanja");
                Assert.IsTrue(api3.Interno.Any(x => x.Contains("ne šalje se ponovo")));
                var kes = System.IO.Path.Combine(st, "api_kes");
                Assert.IsFalse(System.IO.Directory.GetFiles(kes, "*.json").Any(f => !f.EndsWith(".neuspeh.json")), "neispravan odgovor nije u kešu");
                // neispravan zapis koji je ranije upisan u keš se briše
                System.IO.File.WriteAllText(System.IO.Path.Combine(kes, "abc_12345678.json"), "{\"vrsta\":\"cim\",\"rubr");
                System.IO.File.WriteAllText(System.IO.Path.Combine(kes, "def_12345678.json"), IspravanCim);
                Assert.AreEqual(1, Citanje.CitanjeApi.OcistiKes(kes));
                Assert.IsTrue(System.IO.File.Exists(System.IO.Path.Combine(kes, "def_12345678.json")));
            }
            finally { if (System.IO.Directory.Exists(st)) System.IO.Directory.Delete(st, true); }
        }

        [TestMethod]
        public void Coal20_list_bez_masa_ne_obara_proveru_r25()
        {
            var sa = new ZapisTl { Neto = 1706479, Tara = 719060, Bruto = 2425539 };
            var bez = new ZapisTl();
            var g = UpisUBazu.SaMasama(new List<ZapisTl> { sa, bez });
            Assert.AreEqual(1, g.Count);
            Assert.AreSame(sa, g[0]);
            Assert.AreEqual(1, UpisUBazu.SaMasama(new List<ZapisTl> { new ZapisTl() }).Count, "grupa bez ijedne mase ostaje kakva jeste");
        }

        [TestMethod]
        public void T95_kp_is_naziv_je_platilac_deonice_kp()
        {
            var a = Pravila.Provere.AnalizirajR7("18   7.16 Frachtzahler auf MIR, S-TP, H} ist und KP is\nEurologSystem doo Beograd.CIM6: MIR/26, S/26, H/26, KP/26", Kp);
            Assert.IsTrue(a.ZaSrbiju.Any(x => !x.Kp && x.Naziv.IndexOf("Eurolog", System.StringComparison.OrdinalIgnoreCase) >= 0),
                string.Join(" | ", a.Platioci.Select(x => x.Opseg + " => " + x.Naziv + (x.Kp ? " [KP]" : ""))) + " / nejasni: " + a.Nejasni.Count);
            Assert.IsFalse(a.ZaSrbiju.Any(x => x.Kp), "KP nije platilac – „KP is EurologSystem“ znači da Eurolog plaća deonicu KP");
        }
    }
}
