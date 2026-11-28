using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Agent.CimProvera.Model;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>
    /// v3.2 – model posla po grupama (PROMPT_v3.2 tačka 2: grupa 1 = dolazak, grupa 2 = odlazak oko Stanice2), referenca iz r7 (17.0c/2),
    /// poređenje teksta OCR/API (17.0c/3) i spajanje lista kompleta (17.0c/1).
    /// </summary>
    [TestClass]
    public class V32ModelTests
    {
        private static PodaciPosla Posao() { var p = new PodaciPosla(); p.Postavi("Stanica1ID", 10, "x", "r57"); p.Postavi("Stanica3ID", 30, "x", "r57"); return p; }

        [TestMethod]
        public void Smer_i_stanice_po_tabeli_2_1()
        {
            var otp = new Pogodak { Id = 100, Pouzdanost = 95 }; var up = new Pogodak { Id = 200, Pouzdanost = 95 };
            // dolazak: otpravna van Srbije, uputna u Srbiji → grupa 1, Stanica2 = uputna, Stanica3 prazna
            var p = Posao(); PosaoIzDokumenata.PrimeniSmer(p, false, true, otp, up, null, "");
            Assert.AreEqual(1, p.Smer); Assert.AreEqual("DOLAZAK", p.VrstaLista);
            Assert.AreEqual(200, p.V["Stanica2ID"]); Assert.AreEqual(10, p.V["Stanica1ID"]); Assert.IsNull(p.V["Stanica3ID"]);
            // odlazak: otpravna u Srbiji → grupa 2, Stanica2 = otpravna, Stanica1 prazna
            p = Posao(); PosaoIzDokumenata.PrimeniSmer(p, true, false, otp, up, null, "");
            Assert.AreEqual(2, p.Smer); Assert.AreEqual(100, p.V["Stanica2ID"]); Assert.IsNull(p.V["Stanica1ID"]); Assert.AreEqual(30, p.V["Stanica3ID"]);
            // odlazak sa utovarnim mestom (u.m.) – Stanica2 ostaje utovarno mesto
            p = Posao(); p.Postavi("Stanica2ID", 383, "u.m.", "r16"); PosaoIzDokumenata.PrimeniSmer(p, true, false, otp, up, new Pogodak { Id = 383 }, "");
            Assert.AreEqual(383, p.V["Stanica2ID"]);
            // tranzit i domaći – samo grupa 1
            p = Posao(); PosaoIzDokumenata.PrimeniSmer(p, false, false, otp, up, null, "");
            Assert.AreEqual(1, p.Smer); Assert.AreEqual("TRANZIT", p.VrstaLista); Assert.AreEqual(10, p.V["Stanica1ID"]); Assert.AreEqual(30, p.V["Stanica3ID"]);
            p = Posao(); PosaoIzDokumenata.PrimeniSmer(p, true, true, otp, up, null, "");
            Assert.AreEqual("DOMACI", p.VrstaLista);
        }

        private static ZapisTl Z(int smer, string vl, string obr, bool prazna = false, int kola = 20, string nhm = "2702") =>
            new ZapisTl { Kljuc = "k" + smer + vl + kola + nhm, Smer = smer, VrstaLista = vl, Obrazac = obr, Prazna = prazna, BrojKola = kola, Nhm4 = prazna ? "" : nhm };

        [TestMethod]
        public void Grupe_po_smeru_i_vrsta_posla()
        {
            // samo dolazak: grupa 2 čeka
            var g = UpisUBazu.Grupe(new[] { Z(1, "DOLAZAK", "CIM") });
            Assert.AreEqual(2, g.Count); Assert.AreEqual(1, g[0].Count); Assert.AreEqual(0, g[1].Count);
            Assert.AreEqual(("NEPOTPUN", "STIGLA", "CEKA"), UpisUBazu.VrstaPosla(g));
            // dolazak CIM + odlazak CUV (povratak praznih)
            g = UpisUBazu.Grupe(new[] { Z(1, "DOLAZAK", "CIM"), Z(2, "ODLAZAK", "CUV", prazna: true) });
            Assert.AreEqual(("CIM-CUV", "STIGLA", "STIGLA"), UpisUBazu.VrstaPosla(g));
            // samo odlazak: grupa 1 čeka
            Assert.AreEqual(("NEPOTPUN", "CEKA", "STIGLA"), UpisUBazu.VrstaPosla(UpisUBazu.Grupe(new[] { Z(2, "ODLAZAK", "CIM") })));
            // tranzit i domaći – grupa 2 nije potrebna
            Assert.AreEqual(("TRANZIT", "STIGLA", "NIJE_POTREBNA"), UpisUBazu.VrstaPosla(UpisUBazu.Grupe(new[] { Z(1, "TRANZIT", "CIM") })));
            Assert.AreEqual(("DOMACI", "STIGLA", "NIJE_POTREBNA"), UpisUBazu.VrstaPosla(UpisUBazu.Grupe(new[] { Z(1, "DOMACI", "CUV") })));
            // mešovita roba i prazna kola u istom vozu (isti smer) ostaju u ISTOJ grupi – ne idu u grupu 2
            g = UpisUBazu.Grupe(new[] { Z(1, "DOLAZAK", "CIM", kola: 27), Z(1, "DOLAZAK", "CIM", kola: 3, nhm: "3105"), Z(1, "DOLAZAK", "CUV", prazna: true, kola: 1) });
            Assert.AreEqual(3, g[0].Count); Assert.AreEqual(0, g[1].Count);
            // stari zapis bez smera: prazna → grupa 2, inače 1
            Assert.AreEqual(2, new ZapisTl { Prazna = true }.GrupaPosla);
            Assert.AreEqual(1, new ZapisTl().GrupaPosla);
        }

        [TestMethod]
        public void Uparena_oznaka_voza()
        {
            var a = UpisUBazu.KljuceviPara("HER-SAD 82").ToList();
            var b = UpisUBazu.KljuceviPara("Aviso: 45685/19 / SAD-HER 82").ToList();
            Assert.IsTrue(a.Intersect(b).Any(), string.Join(",", a) + " / " + string.Join(",", b));
            Assert.IsFalse(UpisUBazu.KljuceviPara("SAD-HER 81").Intersect(a).Any(), "drugi broj voza nije par");
            Assert.IsFalse(UpisUBazu.KljuceviPara("ex256").Any(), "„ex…“ sama nije znak");
            Assert.IsTrue(UpisUBazu.KljuceviPara("Budamar Coal 20").Intersect(UpisUBazu.KljuceviPara("najava za Coal 20")).Any());
        }

        [TestMethod]
        public void Spisak_je_jedna_grupa_najcesci_NHM()
        {
            var s = new SpisakKola();
            for (int i = 0; i < 27; i++) s.Kola.Add(new KolaNaSpisku { Broj = "3156" + i.ToString("00000000"), Nhm = "270100" });
            s.Kola.Add(new KolaNaSpisku { Broj = "315699999999", Nhm = "992200", Prazna = true });
            s.Kola.Add(new KolaNaSpisku { Broj = "315688888888", Nhm = "310500" });
            var g = PosaoIzDokumenata.Grupe(s, "");
            Assert.AreEqual(1, g.Count, "jedna grupa za ceo spisak");
            Assert.AreEqual(29, g[0].Kola.Count);
            StringAssert.StartsWith(g[0].Nhm, "2701");
            StringAssert.Contains(g[0].OstaliNhm, "3105 ×1");
            StringAssert.Contains(g[0].OstaliNhm, "9922 ×1 (prazna kola)");
        }

        [TestMethod]
        public void Referenca_iz_r7_kada_je_r8_prazna()
        {
            Assert.AreEqual("264F", PosaoIzDokumenata.BrojVozaIzR7("Train no: 264F\n7.16 Frachtzahler auf KP"));
            Assert.AreEqual("265", PosaoIzDokumenata.BrojVozaIzR7("Voz br. 265 Ruma"));
            Assert.AreEqual("47121", PosaoIzDokumenata.BrojVozaIzR7("Zug Nr. 47121"));
            Assert.IsNull(PosaoIzDokumenata.BrojVozaIzR7("Frachtzahler auf KP ist Budamar"));
        }

        [TestMethod]
        public void Broj_i_serija_kola_iz_opisa()
        {
            Assert.AreEqual(32, PosaoIzDokumenata.BrojKolaIzOpisa("32 Uagps\nSustainable rapeseed 00, non GMO"));
            Assert.AreEqual("U", PosaoIzDokumenata.SerijaIzOpisa("32 Uagps\nSustainable rapeseed"));
            Assert.AreEqual(20, PosaoIzDokumenata.BrojKolaIzOpisa("20 empty x CD Cargo railway owned wagon / Leer Eisenbahnwagen"));
            Assert.AreEqual(18, PosaoIzDokumenata.BrojKolaIzOpisa("Metal Tovarna-Kraljevo 18 praz.. vagona"));
            Assert.AreEqual(0, PosaoIzDokumenata.BrojKolaIzOpisa("Tara 627.000 KG"));
            Assert.AreEqual("", PosaoIzDokumenata.SerijaIzOpisa("22 Tons"));
        }

        [TestMethod]
        public void Platilac_Serbian_path_Kopax()
        {
            var kp = new Pravila.PraviloKp("3212", "Kombinovani prevoz", new[] { "KP", "Kombinovani prevoz d.o.o." });
            var a = Pravila.Provere.AnalizirajR7("- Payer   Serbian path: Kopax   Services doo\n- Import   clearance: Vršac", kp);
            Assert.IsTrue(a.ZaSrbiju.Any(x => x.Naziv.IndexOf("Kopax", System.StringComparison.OrdinalIgnoreCase) >= 0), string.Join(" | ", a.ZaSrbiju.Select(x => x.Naziv)) + " / nejasni: " + a.Nejasni.Count);
        }

        [TestMethod]
        public void Neslaganje_po_edit_rastojanju_normalizovanog_teksta()
        {
            // OCR šum u jednoj reči nije neslaganje (≥ 0,70)
            Assert.IsTrue(CitanjeApi.SlicnostTeksta("AGRICER BA BARIN SRL Via Saive Regina 2 / Cittadella 35013 Italy / on behalf of BORSARI E&C SRL",
                "AGRICER BARIN SRL Via Salve Regina 21, / Cittadella 35013 Italy / on behalf of BORSARI E&C SRL") >= 0.7);
            Assert.IsTrue(CitanjeApi.SlicnostTeksta("Rail Cargo Hungaria", "Budamar Logistics a.s.") < 0.7);
            Assert.AreEqual(1.0, CitanjeApi.SlicnostTeksta("Pančevo, 18.11.", "Pancevo 18 11"), 1e-9, "bez dijakritika, razmaka i interpunkcije");
        }

        [TestMethod]
        public void Spajanje_lista_kompleta_samo_bez_protivrecnih_kljucnih_rubrika()
        {
            CimList L(string r1, string r25) => new CimList
            {
                R1 = new Model.Strana { Status = StatusRubrike.Popunjeno, Tekst = r1, Pouzdanost = 0.9 },
                R25 = new Masa { Status = StatusRubrike.Popunjeno, Tekst = r25, Pouzdanost = 0.9 },
            };
            Assert.IsNull(LokalniCitac.ProtivrecnaKljucnaRubrika(L("GRANEXPORT D.O.O. Pančevo", "Tara 564.215\nNeto 1.637.963"), L("GRANEXPORT DOO Pancevo", "Tara 564.215\nNeto 1.637.963")));
            StringAssert.Contains(LokalniCitac.ProtivrecnaKljucnaRubrika(L("GRANEXPORT D.O.O.", "Neto 1.637.963"), L("Budamar Logistics", "Neto 1.637.963")), "r1");
            StringAssert.Contains(LokalniCitac.ProtivrecnaKljucnaRubrika(L("GRANEXPORT", "Neto 1.637.963"), L("GRANEXPORT", "Neto 1.200.000")), "mase");
        }
    }
}
