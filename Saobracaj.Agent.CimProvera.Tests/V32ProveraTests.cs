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
