using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MimeKit;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Agent.CimProvera.Pravila;
using Saobracaj.Agent.CimProvera.Prilozi;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.3.14 – pogrešni izveštaji i podaci (A1–A6), odgovori 15.12. (B), ostatak 3.3.13 (C), nalazi 15.12. (D).</summary>
    [TestClass]
    public partial class V3314Tests
    {
        internal const string Skup = @"C:\Users\Stefan\Desktop\Testiranje\_ZlatniSkup\ulaz\";

        /// <summary>Stvarni mail iz zlatnog skupa kroz čitanje i proveru (lokalni OCR, API samo iz keša, bez baze).</summary>
        internal static Ishod Procitaj(int uid, Func<string, bool> uzmi = null, string posiljalac = "dispo@fortrack.hu")
        {
            var f = Skup + "UID_" + uid + ".eml";
            if (!File.Exists(f)) Assert.Inconclusive("Nema maila: " + f);
            var m = MimeMessage.Load(f);
            var stanje = Path.Combine(Path.GetTempPath(), "CimProveraTest", "v3314-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stanje);
            var cfg = RegresijaTests.Cfg(stanje);
            cfg.Konekcija = null; cfg.UpisUBazu = false;
            cfg.CitanjeApi = true; cfg.ApiSamoKes = true; cfg.ApiKljuc = null;
            var lok = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Saobracaj", "CimProvera");
            cfg.ApiKesFolder = Path.Combine(lok, "api_kes");
            var pr = PravilaSkup.Ucitaj(cfg.PravilaFolder, cfg.PravilaFajl, cfg.StanjeFolder, null);
            try { WordUPdf.UcitajKljuc(); } catch { }
            var prilozi = Raspakivanje.PriloziMaila(m).Where(p => uzmi == null || uzmi(p.ime)).ToList();
            using (var c = new LokalniCitac(cfg, null, pr.Kp))
                return new Obrada(pr, c, null, cfg.PragPouzdanosti) { NaslovMaila = m.Subject }.Proveri(prilozi, posiljalac, false, m.Date.DateTime, false);
        }

        // ------------------------------------------------------------------------------------------- A1 – N5: Word ugovor nije CIM

        [TestMethod, TestCategory("V3314")]
        public void A1_tekst_ugovora_nije_tovarni_list()
        {
            var str3 = "2.2 RUS KP & TMK-TRAIN Kft. have knowledge and take into consideration the valid legal\nconditions of the SRB, MAV, and NRIM.\n"
                     + "1 2.3 Contractual parties further commit to hand-over technical regular freight train with all required train\n"
                     + "documentation, i.e. CIM consignment note and wagon list, at least.\nArticle 3\nRailway vehicles\n3.1   Operation of freight trains on section:\n";
            StringAssert.Contains(LokalniCitac.UgovorZnaci(str3), "tekst ugovora");
            var sr = "Član 4\nUgovorne strane su saglasne da se kola predaju u stanici Subotica.\n4.1 Predaja kola se vrši uz tovarni list CIM.\n";
            StringAssert.Contains(LokalniCitac.UgovorZnaci(sr), "tekst ugovora");
            var de = "Artikel 2\nDie Vertragsparteien vereinbaren Folgendes:\n2.1 Übergabe der Wagen in Kelebia.\n2.2 Der CIM Frachtbrief begleitet den Zug.\n";
            StringAssert.Contains(LokalniCitac.UgovorZnaci(de), "tekst ugovora");
        }

        [TestMethod, TestCategory("V3314")]
        public void A1_tovarni_list_sa_kolima_ili_sifrom_stanice_nije_ugovor()
        {
            // r9/r50 pravog lista sme da pominje ugovor – sadržaj tovarnog lista (kola, šifra stanice) ima prednost
            var cim = "Article 3\nContractual parties: KP / TMK\n2.1 note\n2.2 note\n33 56 4993 174-8\n";
            Assert.IsNull(LokalniCitac.UgovorZnaci(cim), "kola");
            Assert.IsNull(LokalniCitac.UgovorZnaci("Frachtbrief CIM\nVertrag Nr. 42/26\n"), "samo jedan znak");
            Assert.IsNull(LokalniCitac.UgovorZnaci("Consignment note CIM 7 Absender 72 16513-4\nContractual parties\nArticle 3\n"), "šifra stanice");
        }

        [TestMethod, TestCategory("V3314")]
        public void A1_UID_3760_Word_ugovor_nema_tovarnih_listova()
        {
            var i = Procitaj(3760, posiljalac: "csonkatibor@tmktrain.hu");
            var listovi = i.Provera.Dokumenti.Where(d => TipDokumenta.JeTovarniList(d.Tip)).ToList();
            Assert.AreEqual(0, listovi.Count, string.Join(" | ", listovi.Select(d => d.Opis)));
            Assert.IsFalse(i.Provera.ImaTovarniList, "bez lista – bez izveštaja pošiljaocu");
        }

        // ------------------------------------------------------------------------------------------- A2 – N10: KP prvi prevoznik = KP list i pre overe

        [TestMethod, TestCategory("V3314")]
        public void A2_UID_3784_nacrt_gde_je_KP_prvi_prevoznik_je_KP_list_interno()
        {
            var i = Procitaj(3784, posiljalac: "stefan.janjic@eurologsystem.rs");
            Assert.AreEqual(1, i.Provera.Listovi.Count);
            var l = i.Provera.Listovi[0];
            Assert.IsTrue(l.KpPrvi, "KP je prvi prevoznik (Subotica, Transport in SRB: 3212)");
            Assert.AreEqual(Izvestaj.RazlogKp, Izvestaj.RazlogInternog(i.Provera, null), "kao UID 3807 – interni izveštaj, ne pošiljaocu");
            var kp7 = l.Nalazi.Where(n => n.Pravilo == "KP7-PLATILAC").ToList();
            Assert.IsTrue(kp7.All(n => n.Tezina != Tezina.Greska), "KP7-PLATILAC na KP listu je info (kao 3807): " + string.Join("; ", kp7.Select(n => n.Tezina)));
            var r62 = l.Nalazi.Where(n => n.Pravilo == "R62").ToList();
            Assert.IsTrue(r62.All(n => n.Tezina != Tezina.Greska), "prazna r62 na listu pre overe – napomena „posle overe“");
        }

        // ------------------------------------------------------------------------------------------- A5 – N1/N9: oznaka voza grupe 2

        [TestMethod, TestCategory("V3314")]
        public void A5_oznaka_teretnice_grupe_2_Novi_Sad_Herne_92_je_SADHER92()
        {
            // teretnica 5753 posla 3710 (grupa 2): Referenca „Specification and CIM Novi Sad-Herne 92“, Napomena „Specification Novi Sad-Herne 92.xls, str. 1“
            var o = Baza.UpisUBazu.OznakeRelacije("Specification and CIM Novi Sad-Herne 92 | Specification Novi Sad-Herne 92.xls, str. 1");
            Assert.IsTrue(o.Contains("SADHER92"), string.Join(",", o));
            Assert.IsFalse(o.Contains("HERSAD92"));
            // teretnica 3628 grupe 1 – „Herne nach Novi Sad, (HERSAD91)“
            Assert.IsTrue(Baza.UpisUBazu.OznakeRelacije("Aviso_ 44280_15_SAD-HER 92").Contains("SADHER92"));
            Assert.IsTrue(Baza.UpisUBazu.SuprotanSmerOznake("SADHER92", "HERSAD91"), "referenca posla je suprotan smer – zato se gleda grupa 2");
        }

        // ------------------------------------------------------------------------------------------- A3 – N6: vozila kao roba

        [TestMethod, TestCategory("V3314")]
        public void A3_UID_3735_EMU_vozila_su_roba_7_stavki()
        {
            var i = Procitaj(3735, posiljalac: "kombipro@kombipro.si");
            var spisak = i.Provera.Dokumenti.Where(d => d.Tip == TipDokumenta.SpisakKola && d.Spisak.Count > 0).Select(d => d.Spisak[0]).FirstOrDefault();
            Assert.IsNotNull(spisak, "CIT 23 Excel nije pročitan");
            Assert.AreEqual(7, spisak.Kola.Count, string.Join(", ", spisak.Kola.Select(k => k.Broj)));
            Assert.IsTrue(Baza.UpisUBazu.VozilaKaoRoba(spisak, i.Provera.Dokumenti), "NHM 8603/8605 u r24 – vozila su predmet prevoza");
        }

        [TestMethod, TestCategory("V3314")]
        public void A3_lokomotiva_bez_NHM_vozila_ostaje_izvan()
        {
            var sp = new SpisakKola();
            sp.Kola.Add(new KolaNaSpisku { Broj = "915663832201" });
            sp.Kola.Add(new KolaNaSpisku { Broj = "335649931748", Nhm = "2701" });
            var list = new Dokument { Tip = TipDokumenta.Cim, Cim = { new CimList { R24 = new ListaRubrika { Status = StatusRubrike.Popunjeno, Tekst = "2701" } } } };
            Assert.IsFalse(Baza.UpisUBazu.VozilaKaoRoba(sp, new[] { list }));
        }

        // ------------------------------------------------------------------------------------------- A4 – N12: red veličine mase sa skena

        [TestMethod, TestCategory("V3314")]
        public void A4_UID_3704_tara_0_526_i_bruto_430_75_za_28_kola_se_ne_upisuju()
        {
            // r21 sa skena: „Tara 526 / Nate : 1.904.000 / Bruto 430.750“ (28 kola); tačno: tara 526,75 t, neto 1.904 t, bruto 2.430,75 t
            StringAssert.Contains(Baza.PosaoIzDokumenata.RedVelicineMasa(526, null, 430750, 28), "tara");
            StringAssert.Contains(Baza.PosaoIzDokumenata.RedVelicineMasa(526750, 1904000, 430750, 28), "bruto");
            Assert.IsNull(Baza.PosaoIzDokumenata.RedVelicineMasa(526750, 1904000, 2430750, 28), "ispravne mase prolaze");
            Assert.IsNull(Baza.PosaoIzDokumenata.RedVelicineMasa(638600, 0, 638600, 25), "prazna kola");
            StringAssert.Contains(Baza.PosaoIzDokumenata.RedVelicineMasa(null, 2474605, 2474605, 1), "sumnjiv", "R-L458: 2.474 t za 1 kolo");
        }

        // ------------------------------------------------------------------------------------------- B1 – O1: Šid (u.m. Kukujevci) = Šid

        [TestMethod, TestCategory("V3314")]
        public void B1_Sid_um_Kukujevci_je_Sid_a_samo_Kukujevci_je_Kukujevci()
        {
            var a = Baza.PosaoIzDokumenata.StanicaSaUm("SID (U.M. KUKUJEVCI)");
            Assert.IsTrue(a.HasValue); Assert.AreEqual("SID", a.Value.glavna); Assert.AreEqual("KUKUJEVCI", a.Value.um);
            Assert.AreEqual("Sid", Baza.PosaoIzDokumenata.StanicaSaUm("Sid (U.M Kukujevci)").Value.glavna);
            Assert.AreEqual("Šid", Baza.PosaoIzDokumenata.StanicaSaUm("Šid (u.m. Kukujevci)\n72 16513-4").Value.glavna);
            Assert.IsFalse(Baza.PosaoIzDokumenata.StanicaSaUm("Kukujevci").HasValue, "samo Kukujevci – stanica je Kukujevci");
            Assert.IsFalse(Baza.PosaoIzDokumenata.StanicaSaUm("Beograd Ranžirna (Ostružnica)").HasValue, "zagrada bez u.m. – pravilo 2.9.1 ostaje");
            // u.m. u zagradi iza naziva stanice nije Stanica2; samostalno „u.m. Kukujevci“ jeste utovarno mesto
            Assert.AreEqual(0, Baza.PosaoIzDokumenata.UtovarnaMesta(("r16", "SID (U.M. KUKUJEVCI)")).Count(x => x.rubrika.EndsWith("(utovarno mesto)")));
            Assert.AreEqual(1, Baza.PosaoIzDokumenata.UtovarnaMesta(("r16", "utovar u.m. Kukujevci")).Count(x => x.rubrika.EndsWith("(utovarno mesto)")));
        }
    
        // ------------------------------------------------------------------------------------------- B2 – poslednji dokument ažurira datum grupe (O4, R-L460)

        [TestMethod, TestCategory("V3314")]
        public void B2_4589_datum_dolaska_po_poslednjem_dokumentu_13_12()
        {
            // listovi 11.12., spisak drugog dela voza primljen 13.12. → datum dolaska grupe 13.12.
            var d = Baza.UpisUBazu.DatumGrupe(1, new[] { new DateTime(2026, 12, 11) }, null, new DateTime(2026, 12, 13, 22, 33, 53));
            Assert.AreEqual(new DateTime(2026, 12, 13), d);
            // bez poslednjeg dokumenta – kao ranije (najkasniji list)
            Assert.AreEqual(new DateTime(2026, 12, 11), Baza.UpisUBazu.DatumGrupe(1, new[] { new DateTime(2026, 12, 11) }, null));
            // odlazak ostaje najraniji (konzervativno – 1.1.1 evidencija u vremenu)
            Assert.AreEqual(new DateTime(2026, 12, 2), Baza.UpisUBazu.DatumGrupe(2, new[] { new DateTime(2026, 12, 2) }, null, new DateTime(2026, 12, 9)));
        }

        [TestMethod, TestCategory("V3314")]
        public void B2_razmak_se_racuna_od_poslednjeg_dokumenta_a_hronologija_ostaje_po_listu()
        {
            var k = V337Tests.Kola("3580495", 20);
            var dol = new Baza.StranaPara { Grupa = 1, Kola = k, Datum = new DateTime(2026, 12, 1), DatumPoslednji = new DateTime(2026, 12, 9) };
            var odl = new Baza.StranaPara { Grupa = 2, Kola = k, Datum = new DateTime(2026, 12, 10) };
            var oc = Baza.UpisUBazu.OceniPar(dol, odl);
            Assert.IsFalse(oc.Napomene.Any(n => n.StartsWith("razmak")), string.Join(" | ", oc.Napomene));
            dol.DatumPoslednji = null;
            Assert.IsTrue(Baza.UpisUBazu.OceniPar(dol, odl).Napomene.Any(n => n.StartsWith("razmak 9 dana")));
            // poslednji dokument dolaska posle odlaska ne čini sam sledeći obrt (hronologija po datumu lista)
            dol.DatumPoslednji = new DateTime(2026, 12, 12);
            Assert.IsFalse(Baza.UpisUBazu.OceniPar(dol, odl).Sukobi.Any(x => x.Contains("posle odlaska")));
        }
    
        // ------------------------------------------------------------------------------------------- B4 / O9 – šifra van RICS 2021 je INTERNO (R-L461)

        [TestMethod, TestCategory("V3314")]
        public void B4_O9_sifra_preduzeca_van_RICS_2021_je_samo_interno()
        {
            var (drz, drzP, nepoznato) = Provere.R62DrzavaPreduzeca("72", "9998");
            Assert.AreEqual("RS", drz);
            Assert.IsNull(drzP);
            Assert.IsTrue(nepoznato);
            StringAssert.Contains(V3310Tests.Kod("Saobracaj.Agent.CimProvera.Jezgro", "Pravila", "Provere.cs"), "šifra nije u RICS 2021 (odluka 14.12., O9)");
        }
    
        // ------------------------------------------------------------------------------------------- D10 – ista INTERNO poruka jednom (UID 3803, R-L462)

        [TestMethod, TestCategory("V3314")]
        public void D10_UID_3803_ista_poruka_platioca_iz_dva_lista_jednom()
        {
            var l = new Baza.ListaInterno();
            l.Add("Platilac nije upisan: u dokumentu piše „16: Transport in Romania: PSP 3414; Transport in HR: HZ CARGO 2178;Frachtzahler fuer SZ ist Ferest Rail ⏎ CIM 6§6: PSP 3414“ – KP ne može biti platilac.");
            l.Add("Platilac nije upisan: u dokumentu piše „16: Transport in Romania: PSP 3414; Transport in HR: HZ CARGO 2178; ⏎ Frachtzahler fuer SZ ist Ferest Rail ⏎ CIM 6§6: PSP 3414“ – KP ne može biti platilac.");
            l.AddRange(new[] { "Druga poruka.", "Druga  poruka." });
            Assert.AreEqual(2, l.Count, string.Join(" | ", l));
            Assert.IsTrue(l.Contains("Druga poruka."));
        }
    
        // ------------------------------------------------------------------------------------------- D6 – ISO kod nije „zemlja rečima“ (UID 3791, R-L463)

        [TestMethod, TestCategory("V3314")]
        public void D6_UID_3791_upisan_ISO_kod_CZ_bez_napomene_ISO()
        {
            var i = Procitaj(3791, posiljalac: "disp@kprevoz.co.rs");
            var svi = i.Provera.Listovi.SelectMany(l => l.Nalazi).ToList();
            var iso = svi.Where(n => (n.Detalj + " " + n.Tekst).Contains("upisana kao „CZ“") || (n.Detalj + " " + n.Tekst).Contains("upisana kao „SK“")).ToList();
            Assert.AreEqual(0, iso.Count, string.Join(" | ", iso.Select(n => n.Pravilo + ": " + n.Detalj)));
        }
    
        // ------------------------------------------------------------------------------------------- D1 – Rajka nije Rajac i nije ETA posla (UID 3684, R-L464)

        [TestMethod, TestCategory("V3314")]
        public void D1_Rajka_nije_Rajac_a_ETA_na_stranoj_stanici_je_prolaz()
        {
            Assert.IsFalse(Baza.Poklapanje.SigurnoMestoDogadjaja("Rajka", "Rajac", 87));
            Assert.IsTrue(Baza.Poklapanje.SigurnoMestoDogadjaja("Sid", "Šid", 90));
            Assert.IsTrue(Baza.Poklapanje.SigurnoMestoDogadjaja("Subotica", "Subotica teretna", 88));
            Assert.IsTrue(Baza.Poklapanje.SigurnoMestoDogadjaja("Subotca", "Subotica", 96));
            Func<int, string> drz = id => id == 286 ? "SRB" : id == 1043 ? "HU" : null;
            var rajka = new Radionica.Dogadjaj { Tip = "ETA", MestoTekst = "Rajka", VremeTekst = "2026.12.15 15:00" };
            Assert.IsTrue(Baza.UpisUBazu.ProlazVanSrbije(rajka, drz), "Rajka bez šifre (nije Rajac)");
            Assert.IsTrue(Baza.UpisUBazu.ProlazVanSrbije(new Radionica.Dogadjaj { Tip = "ETA", MestoTekst = "Hegyeshalom", MestoID = 1043 }, drz));
            Assert.IsFalse(Baza.UpisUBazu.ProlazVanSrbije(new Radionica.Dogadjaj { Tip = "ETA", MestoTekst = "Rajac", MestoID = 286 }, drz), "srpska stanica – ETA");
            Assert.IsFalse(Baza.UpisUBazu.ProlazVanSrbije(new Radionica.Dogadjaj { Tip = "ETA", MestoTekst = "X", MestoID = 999 }, drz), "država nepoznata – ne menja se");
            Assert.IsFalse(Baza.UpisUBazu.ProlazVanSrbije(new Radionica.Dogadjaj { Tip = "ETA" }, drz), "bez mesta");
            Assert.IsFalse(Baza.UpisUBazu.ProlazVanSrbije(new Radionica.Dogadjaj { Tip = "DOLAZAK", MestoTekst = "Rajka" }, drz));
            // zlatni skup 3322 (UID 130): odredište pošiljke nije prolaz – ETA ostaje ETA
            Assert.IsTrue(Baza.UpisUBazu.OdredisteMaila("Ghergani", "RE: ROT/026/26 - NHM 7302 - 26° train of rails 108 mt - EXCEPTIONAL TRANSPORT - destination Ghergani"));
            Assert.IsFalse(Baza.UpisUBazu.OdredisteMaila("Rajka", "expected arrival of the train at Rajka station 15:00, destination Novi Sad"));
            Assert.IsFalse(Baza.UpisUBazu.OdredisteMaila("", "destination Ghergani"));
        }
    
        // ------------------------------------------------------------------------------------------- D8 – dozvola nije tovarni list (UID 3711 / 3726, R-L465)

        [TestMethod, TestCategory("V3314")]
        public void D8_dozvola_CD_Cargo_nije_rucna_provera_ni_uz_CIM_u_naslovu()
        {
            Assert.IsTrue(Obrada.JeDozvola(new ApiOdbacenaStrana { Vrsta = "Kombinovani prevoz permission letter for closed block trains", Pouzdanost = 0.97, Citat = "Permission No 054/26" }));
            Assert.IsTrue(Obrada.JeDozvola(new ApiOdbacenaStrana { Vrsta = "Genehmigung", Pouzdanost = 0.95 }));
            Assert.IsFalse(Obrada.JeDozvola(new ApiOdbacenaStrana { Vrsta = "commercial invoice", Pouzdanost = 0.97 }));
            Assert.IsFalse(Obrada.JeDozvola(new ApiOdbacenaStrana { Vrsta = "permission letter", Pouzdanost = 0.80 }), "nesiguran API");
            var od = new List<(string, bool, ApiOdbacenaStrana)> { ("054 CD - KP Bor Teretna.pdf", false, new ApiOdbacenaStrana { Strana = 1, Vrsta = "permission letter", Pouzdanost = 0.97, Napomena = "liči na obrazac CIM/CUV" }) };
            var ishod = new Ishod();
            Obrada.ApiOdbaceneStrane(od, new List<Dokument>(), ishod, "RE: CDC V 30/2026 - CIM 6, BOR TERETNA - DRINGEND", "Permission for one CIM attached.", null);
            Assert.AreEqual(0, ishod.NisuProcitani.Count, string.Join(" | ", ishod.NisuProcitani));
            Assert.AreEqual(1, ishod.ApiOdbacene.Count);
            StringAssert.Contains(ishod.ApiOdbacene[0], "dozvola");
        }
    
        // ------------------------------------------------------------------------------------------- D5 – ETA sa upitnikom (UID 3836, R-L466)

        [TestMethod, TestCategory("V3314")]
        public void D5_UID_3836_ETA_Vrsac_sa_upitnikom_je_dogadjaj_nize_pouzdanosti()
        {
            var telo = "Hello,\n\nOur loco is in Stamora Moravita and wait for your arrival with loaded train from Zvornik Novi in Vrsac.\nETA remain 16.12.2026 08:00 ?\n\nKind regards,\n";
            var dog = Radionica.IzvlacenjeDogadjaja.Izvuci("Aviso DBCRo - KP 15/16.12.2026", telo, new DateTimeOffset(2026, 12, 15, 22, 15, 0, TimeSpan.Zero), "deutschebahn.com", null);
            var eta = dog.Where(d => d.Tip == "ETA").ToList();
            Assert.AreEqual(1, eta.Count, string.Join(" | ", dog.Select(d => d.Tip + " " + d.MestoTekst + " " + d.VremeTekst)));
            StringAssert.Contains(eta[0].MestoTekst, "Vr");
            StringAssert.Contains(eta[0].VremeTekst, "08:00");
            Assert.IsTrue(eta[0].Pouzdanost < 85, "upitnik smanjuje pouzdanost: " + eta[0].Pouzdanost);
            // pravo pitanje ostaje pitanje
            Assert.IsFalse(Radionica.IzvlacenjeDogadjaja.UpitnikIzjave("ETA Subotica?"));
            Assert.IsFalse(Radionica.IzvlacenjeDogadjaja.UpitnikIzjave("When is ETA 08:00?"));
            Assert.IsTrue(Radionica.IzvlacenjeDogadjaja.UpitnikIzjave("ETA remain 16.12.2026 08:00 ?"));
        }
    
        // ------------------------------------------------------------------------------------------- D3 – sažetak noćne provere (R-L467)

        [TestMethod, TestCategory("V3314")]
        public void D3_nocna_provera_predlozi_odvojeno_od_nije_spojen()
        {
            var det = new[]
            {
                "Par poslova 4892 + 2153 nije spojen – 33/33 kola, ali dolazak (11.12.2026) je posle odlaska (28.11.2026) – početak sledećeg obrta (Stanica2 Vreoci (91)).",
                "Predlog para 3478 + 4548 – kola nepoznata, nije spojeno (Stanica2 Prahovo (270)).",
                "Posao 1866 ← 3473 (tranzit) spojen – 28/28 kola.",
            };
            var b = DnevniSazetak.PodeliNocnu(det);
            Assert.AreEqual(1, b.Single(x => x.naslov == "spojeno").redovi.Count);
            Assert.AreEqual(1, b.Single(x => x.naslov.StartsWith("predlozi")).redovi.Count);
            Assert.AreEqual(1, b.Single(x => x.naslov.StartsWith("nije spojen")).redovi.Count);
            Assert.AreEqual(DnevniSazetak.KljucRedaNocne("Predlog 1 + 2 (07:01)"), DnevniSazetak.KljucRedaNocne("Predlog 1 + 2  (07:02)"));
        }
    
        // ------------------------------------------------------------------------------------------- D7 – zamenjene tara/neto u redu „Ukupno“ OCR spiska (UID 3805, R-L468)

        [TestMethod, TestCategory("V3314")]
        public void D7_UID_3805_Ukupno_tara_975_neto_302_za_15_kola_je_zamenjeno()
        {
            // red „Ukupno“: tara 975,225 t, neto 302,680 t; zbir stavki: tara 306,225 t, neto 971,680 t (OCR cifre)
            Assert.IsTrue(Baza.PosaoIzDokumenata.UkupnoZamenjeno(302680, 975225, 971680, 306225, 15));
            Assert.IsFalse(Baza.PosaoIzDokumenata.UkupnoZamenjeno(302680, 975225, 971680, 306225), "bez broja kola – samo tačno poklapanje (kao ranije)");
            Assert.IsFalse(Baza.PosaoIzDokumenata.UkupnoZamenjeno(886715, 281680, 886715, 281680, 14), "nije zamenjeno");
        }
    
        // ------------------------------------------------------------------------------------------- C3 – R-L446: kolona „Dokument“ K-200 nije NHM (UID 3609)

        [TestMethod, TestCategory("V3314")]
        public void C3_R_L446_UID_3609_K200_kolona_Dokument_nije_NHM()
        {
            var i = Procitaj(3609, ime => ime.IndexOf("K200", StringComparison.OrdinalIgnoreCase) >= 0 || ime.IndexOf("Kol65", StringComparison.OrdinalIgnoreCase) >= 0, "priprema@kprevoz.co.rs");
            var kola = i.Provera.Dokumenti.Where(d => d.Tip == TipDokumenta.SpisakKola).SelectMany(d => d.Spisak).SelectMany(s => s.Kola).ToList();
            if (kola.Count == 0) Assert.Inconclusive("K200/KOL-65 iz 3609 nije pročitan");
            var los = kola.Where(k => (k.Nhm ?? "").StartsWith("1782") || (k.Nhm ?? "") == "178200").ToList();
            Assert.AreEqual(0, los.Count, "broj dokumenta 178200 kao NHM: " + string.Join(", ", los.Select(k => k.Broj + "=" + k.Nhm)));
        }
    
        // ------------------------------------------------------------------------------------------- D4 – drugi voz iz teksta maila (UID 3780, R-L477)

        [TestMethod, TestCategory("V3314")]
        public void D4_UID_3780_oba_voza_iz_teksta_maila()
        {
            var telo = "Здравейте колеги,\n\nЗа 17.12.2026 г  в 00:30 - Амоняк - 1 част - 48008\n\nЗа 17.12.2026 г  в 03:00  - Амоняк - 2 част - 48068\n\nМоля за отговор дали приемате влаковете?\n";
            var v = Baza.UpisUBazu.VoziIzTekstaMaila(telo, 2026);
            Assert.AreEqual(2, v.Count, string.Join(" | ", v.Select(x => x.voz + " " + x.predaja)));
            Assert.AreEqual("48068", v[1].voz);
            Assert.AreEqual(new DateTime(2026, 12, 17, 3, 0, 0), v[1].predaja);
            Assert.AreEqual(0, Baza.UpisUBazu.VoziIzTekstaMaila("Faktura 12345 od 17.12.2026, iznos 12.345,00 i 67890", 2026).Count, "dva broja u redu – nije voz");
        }
    
        // ------------------------------------------------------------------------------------------- C1 – R-L440: CIM po grupi kola (Euro Gas, UID 3603)

        [TestMethod, TestCategory("V3314")]
        public void C1_R_L440_CIM_po_grupi_kola_broji_kola_lista_a_ne_jedno_kolo()
        {
            // 5 listova, svaki sa prvim kolom u r18, a r21 / r25 za grupu od 2, 7, 2, 5 i 8 kola – grupa ima 24 kola
            var tl = new[] { 2, 7, 2, 5, 8 }.Select((n, i) => new Baza.ZapisTl { BrojKola = n, Kola = new List<string> { "3381" + (7300000 + i).ToString() + "0" } }).ToList();
            var (uk, po) = Baza.UpisUBazu.KolaListovaGrupe(tl, 0);
            Assert.AreEqual(24, uk);
            CollectionAssert.AreEqual(new[] { 2, 7, 2, 5, 8 }, po);
            Assert.IsFalse(Baza.UpisUBazu.SpisakPrelaziTovarniList(24, uk), "spisak od 24 kola ne prelazi listove grupe");
            Assert.IsNull(Baza.UpisUBazu.NapomenaBrojaKola(po, 24));
            // dva primerka istog lista sa svim kolima – kola se ne sabiraju
            var a = new Baza.ZapisTl { BrojKola = 3, Kola = new List<string> { "1", "2", "3" } };
            var b = new Baza.ZapisTl { BrojKola = 3, Kola = new List<string> { "1", "2", "3" } };
            Assert.AreEqual(3, Baza.UpisUBazu.KolaListovaGrupe(new List<Baza.ZapisTl> { a, b }, 0).ukupno);
        }

        [TestMethod, TestCategory("V3314")]
        public void CR2_ispravke_posle_drugog_pregleda_R_L493_R_L496()
        {
            // R-L493: kopija sa jednim pročitanim kolom (podskup drugog primerka) se ne sabira – 3 kola, ne 6
            var a = new Baza.ZapisTl { BrojKola = 3, Kola = new List<string> { "1", "2", "3" } };
            var b = new Baza.ZapisTl { BrojKola = 3, Kola = new List<string> { "1" } };
            Assert.AreEqual(3, Baza.UpisUBazu.KolaListovaGrupe(new List<Baza.ZapisTl> { a, b }, 0).ukupno);
            Assert.AreEqual(3, Baza.UpisUBazu.KolaListovaGrupe(new List<Baza.ZapisTl> { b, a }, 0).ukupno);
            // dva ista nepotpuna primerka (isto prvo kolo) – jedan list
            var c1 = new Baza.ZapisTl { BrojKola = 7, Kola = new List<string> { "9" } };
            var c2 = new Baza.ZapisTl { BrojKola = 7, Kola = new List<string> { "9" } };
            Assert.AreEqual(7, Baza.UpisUBazu.KolaListovaGrupe(new List<Baza.ZapisTl> { c1, c2 }, 0).ukupno);
            // R-L495: jedna kola – tara 0,526 t je i dalje sumnjiva (donja granica), a 218 t za „1 kola“ iz r18 nije osnova za odbijanje
            StringAssert.Contains(Baza.PosaoIzDokumenata.RedVelicineMasa(526, 59474, 60000, 1, true), "tara");
            Assert.IsNull(Baza.PosaoIzDokumenata.RedVelicineMasa(218750, 279950, 498700, 1, true));
            // R-L496: „Tankcontainer“ i „tanks container“ nisu broj kola
            Assert.AreEqual(0, Baza.PosaoIzDokumenata.BrojVozilaURecima("20 Tankcontainer"));
            Assert.AreEqual(0, Baza.PosaoIzDokumenata.BrojVozilaURecima("24 tanks container"));
            Assert.AreEqual(24, Baza.PosaoIzDokumenata.BrojVozilaURecima("24 tanks"));
            Assert.AreEqual(20, Baza.PosaoIzDokumenata.BrojVozilaURecima("20 Kesselwagen"));
        }
    }
}
