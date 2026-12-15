using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.3.13 – Z1 (2546), nalazi 14.12. (B1–B6), odgovori korisnika O1–O12 (C), nacrt (D), APP.</summary>
    [TestClass]
    public partial class V3313Tests
    {
        private static Dictionary<string, object> Grupa1(object kola, object neto, object tara, object bruto, object nhm) =>
            new Dictionary<string, object> { ["BrojKola1"] = kola, ["Neto1"] = neto, ["Tara1"] = tara, ["Bruto1"] = bruto, ["NHM1"] = nhm };

        // ------------------------------------------------------------------------------------------- A / Z1 – 2546: spisak praznog povratka prepisao grupu 1

        [TestMethod]
        public void A_Z1_tranzit_sa_pripojenim_povratkom_nije_samo_grupa1()
        {
            // 2546: grupa 1 = tranzit Zvornik → Slatina (1 zapis TL, TRANZIT), povratak 5181 pripojen kao grupa 2 (StanjeGrupe2 STIGLA, teretnica 5171 u grupi 2)
            Assert.IsFalse(UpisUBazu.SamoGrupa1Spiska(1, 1, 0, "STIGLA", 2), "pripojen povratak – spisak praznih ide u grupu 2");
            Assert.IsFalse(UpisUBazu.SamoGrupa1Spiska(1, 1, 0, "STIGLA", 0), "grupa 2 je stigla – posao ima dve grupe");
            Assert.IsFalse(UpisUBazu.SamoGrupa1Spiska(1, 1, 1, null, 0), "zapis lista grupe 2");
            Assert.IsFalse(UpisUBazu.SamoGrupa1Spiska(1, 1, 0, null, 2), "teretnica je već u grupi 2");
            // obican tranzit (ID 1650 Carpinis – Busca): samo grupa 1
            Assert.IsTrue(UpisUBazu.SamoGrupa1Spiska(1, 1, 0, "NIJE_POTREBNA", 0));
            Assert.IsTrue(UpisUBazu.SamoGrupa1Spiska(2, 2, 0, null, 1));
            Assert.IsFalse(UpisUBazu.SamoGrupa1Spiska(2, 1, 0, null, 0), "pola listova nije tranzit");
        }

        [TestMethod]
        public void A_Z1_ista_kola_dva_puta_u_aktivnim_teretnicama_zaustavlja_mase_i_NHM()
        {
            // UID 3479: grupa 1 posle prebacivanja teretnice 5171 ima 50 stavki za 25 različitih kola; spisak bi upisao 0 / 638,6 / 638,6 i NHM 24794
            var stari = Grupa1(25, 1329.570m, 649.780m, 1979.350m, 15967);
            var novi = Grupa1(25, 0m, 638.600m, 638.600m, 24794);
            var promene = new List<string> { "Neto1", "Tara1", "Bruto1", "NHM1" };
            var z = UpisUBazu.ZastitaKolaIMasa(stari, novi, promene, g => g == 1 ? 25 : (int?)null, g => g == 1 ? 50 : (int?)null);
            CollectionAssert.AreEquivalent(promene, z.Select(x => x.kolona).Distinct().ToList());
            StringAssert.Contains(z[0].zasto, "50 stavki za 25 kola");
        }

        [TestMethod]
        public void A_Z1_prazna_kola_preko_natovarene_grupe_zaustavlja()
        {
            // i bez duplih stavki: neto 1.329,57 → 0 (prazna kola preko natovarenog voza) se ne upisuje, ni NHM
            var stari = Grupa1(25, 1329.570m, 649.780m, 1979.350m, 15967);
            var novi = Grupa1(25, 0m, 638.600m, 638.600m, 24794);
            var promene = new List<string> { "Neto1", "Tara1", "Bruto1", "NHM1" };
            var z = UpisUBazu.ZastitaKolaIMasa(stari, novi, promene, g => 25, g => 25);
            CollectionAssert.AreEquivalent(promene, z.Select(x => x.kolona).Distinct().ToList());
            StringAssert.Contains(z[0].zasto, "praznih kola");
        }

        [TestMethod]
        public void A_Z1_obican_spisak_bez_duplih_kola_i_sa_netom_prolazi()
        {
            var stari = Grupa1(25, 1325.245m, 646.005m, 1971.250m, 15967);
            var novi = Grupa1(25, 1329.570m, 649.780m, 1979.350m, 15967);
            var z = UpisUBazu.ZastitaKolaIMasa(stari, novi, new List<string> { "Neto1", "Tara1", "Bruto1" }, g => 25, g => 25);
            Assert.AreEqual(0, z.Count);
            // prazna grupa (neto 0) ostaje prazna – nije „preko natovarene“
            var z2 = UpisUBazu.ZastitaKolaIMasa(Grupa1(25, 0m, 640m, 640m, 24794), Grupa1(25, 0m, 638.6m, 638.6m, 24794), new List<string> { "Tara1", "Bruto1" }, g => 25, g => 25);
            Assert.AreEqual(0, z2.Count);
        }

        [TestMethod]
        public void A_Z1_tacka3_posao_izmenjen_spiskom_nije_isti()
        {
            var i = new IshodUpisa();
            i.IstihPoslova++; i.IstiBezIzmene.Add(2546);
            i.Napomene.Add("isti tovarni list kao UID 3373, sadržaj rubrika nepromenjen – posao 2546 se ne menja");
            i.OznaciIzmenjen(2546);
            Assert.AreEqual(0, i.IstihPoslova);
            Assert.AreEqual(1, i.IzmenjenihPoslova);
            Assert.IsFalse(i.Napomene[0].EndsWith("se ne menja"), i.Napomene[0]);
            StringAssert.Contains(i.Napomene[0], "izmenjen drugim dokumentom");
            i.OznaciIzmenjen(2546);
            Assert.AreEqual(1, i.IzmenjenihPoslova, "jednom po poslu");
        }

        [TestMethod]
        public void D4_Z4_zaustavljen_upis_ima_posao_grupu_i_polja()
        {
            var i = new IshodUpisa();
            i.ZabeleziZaustavljeno(2546, new[] { ("Neto1", "grupa 1: X"), ("Tara1", "grupa 1: X") }, "spisak kola, teretnica 5171");
            i.ZabeleziZaustavljeno(2546, new[] { ("Neto1", "grupa 1: X"), ("Tara1", "grupa 1: X") }, "spisak kola, teretnica 5171");
            Assert.AreEqual(1, i.InvarijantiZaustavilo);
            StringAssert.Contains(i.Zaustavljeno[0], "posao 2546");
            StringAssert.Contains(i.Zaustavljeno[0], "Neto1, Tara1");
            StringAssert.Contains(i.ToString(), "INVARIJANTA ZAUSTAVILA");
        }

        // ------------------------------------------------------------------------------------------- B1 – 2231: 33 → 64 kola (Excel sa dva lista)

        private static List<string[]> L(params string[][] r) => r.ToList();

        [TestMethod]
        public void B1_Excel_list_bez_natpisa_uz_list_CIT23_se_ne_cita()
        {
            // UID 3645 „CIT 23.xls“: list 1 = CIT 23 (zaglavlje „Spisak kola - Wagenliste“, 34 kola, Ukupno 719,06); list 2 = samo broj kola i tara (30 drugih kola)
            var cit23 = L(new[] { "", "Spisak kola - Wagenliste", "Prilog - Anlage 4 GLV - TC 23 GTM - CIT" }, new[] { "1", "", "", "31785300693-9", "empty", "992200", "20.9" },
                          new[] { "2", "", "", "31785300690-4", "empty", "992200", "20.82" }, new[] { "", "", "", "Ukupno", "", "", "719.06" });
            var pomocni = L(new[] { "31785900805-8", "21.54" }, new[] { "31785301057-5", "20.5" });
            var rez = Saobracaj.Agent.CimProvera.Prilozi.ExcelCitac.IzaberiListove(new List<List<string[]>> { cit23, pomocni });
            Assert.AreEqual(1, rez.Count);
            Assert.AreSame(cit23, rez[0]);
            // bez zaglavlja spiska ni na jednom listu – svi listovi kao i ranije
            var rez2 = Saobracaj.Agent.CimProvera.Prilozi.ExcelCitac.IzaberiListove(new List<List<string[]>> { pomocni, pomocni });
            Assert.AreEqual(2, rez2.Count);
            // dva lista sa natpisima (npr. dva dela voza) – oba
            var drugi = L(new[] { "Wagon list part 2" }, new[] { "31785301057-5", "20.5" });
            Assert.AreEqual(2, Saobracaj.Agent.CimProvera.Prilozi.ExcelCitac.IzaberiListove(new List<List<string[]>> { cit23, drugi }).Count);
        }

        [TestMethod]
        public void B1_spisak_sa_znatno_vise_kola_od_tovarnog_lista_zaustavlja()
        {
            Assert.IsTrue(UpisUBazu.SpisakPrelaziTovarniList(64, 33), "2231: 64 prema 33");
            Assert.IsTrue(UpisUBazu.SpisakPrelaziTovarniList(54, 27), "isti list sabran dvaput");
            Assert.IsFalse(UpisUBazu.SpisakPrelaziTovarniList(34, 33), "jedno kolo razlike – samo napomena");
            Assert.IsFalse(UpisUBazu.SpisakPrelaziTovarniList(26, 26));
            Assert.IsFalse(UpisUBazu.SpisakPrelaziTovarniList(64, 0), "broj kola listova nije poznat");
            Assert.IsFalse(UpisUBazu.SpisakPrelaziTovarniList(5, 3), "mali broj kola – bar 3 kola razlike i 25 %");
        }

        // ------------------------------------------------------------------------------------------- C3 / B6 – #154 45 dana, odbijen par 2450 + 2451, tekst bez ponavljanja

        [TestMethod]
        public void C3_granica_45_dana_po_odluci_14_12()
        {
            Assert.AreEqual(45, Saobracaj.Agent.CimProvera.Pravila.PragoviSigurnosti.MaxRazmakTranzitaDana);
            var a = new DateTime(2026, 9, 1);
            Assert.IsFalse(UpisUBazu.OdlukaTranzita(1, a, a, 2, a.AddDays(50), a.AddDays(50), null, null).spoji, "50 dana – samo predlog (ranije bi se spojilo)");
            StringAssert.Contains(UpisUBazu.OdlukaTranzita(1, a, a, 2, a.AddDays(50), a.AddDays(50), null, null).razlog, "> 45 (odluka 14.12., #154)");
        }

        [TestMethod]
        public void C3_odbijen_par_2450_2451_se_ne_predlaze()
        {
            Assert.IsTrue(Saobracaj.Agent.CimProvera.Pravila.PragoviSigurnosti.OdbijenPar(2450, 2451));
            Assert.IsTrue(Saobracaj.Agent.CimProvera.Pravila.PragoviSigurnosti.OdbijenPar(2451, 2450));
            Assert.IsFalse(Saobracaj.Agent.CimProvera.Pravila.PragoviSigurnosti.OdbijenPar(1866, 3473));
            var staro = Saobracaj.Agent.CimProvera.Pravila.PragoviSigurnosti.OdbijeniParovi;
            try
            {
                Saobracaj.Agent.CimProvera.Pravila.PragoviSigurnosti.Ucitaj(new System.Collections.Specialized.NameValueCollection { { "OdbijeniParovi", "2450-2451; 100+99" } });
                Assert.IsTrue(Saobracaj.Agent.CimProvera.Pravila.PragoviSigurnosti.OdbijenPar(99, 100));
            }
            finally { Saobracaj.Agent.CimProvera.Pravila.PragoviSigurnosti.OdbijeniParovi = staro; }
        }

        [TestMethod]
        public void B6_razlog_predloga_bez_ponovljenog_proveriti()
        {
            var o = UpisUBazu.OdlukaTranzita(2450, new DateTime(2026, 11, 30, 21, 44, 19), new DateTime(2025, 10, 8), 2451, new DateTime(2026, 11, 30, 21, 52, 34), null, null, null);
            var t = UpisUBazu.PorukaTranzitPar(2450, 2451, 100, o.razlog + "; " + o.napomena);
            Assert.AreEqual(1, System.Text.RegularExpressions.Regex.Matches(t, "proveriti").Count, t);
            StringAssert.EndsWith(t, "proveriti i spojiti ručno.");
            StringAssert.Contains(t, "418 dana");
        }

        // ------------------------------------------------------------------------------------------- B2 / B3 / B4 / C1 / C4 / C7

        [TestMethod]
        public void B2_plombe_sa_crticom_nisu_broj_kola()
        {
            Assert.IsNull(Saobracaj.Agent.CimProvera.Prilozi.ExcelCitac.BrojKola("162783-162785"), "R-L438: plombe UID 3539 dale lažno kolo 16278316278-5");
            Assert.IsNull(Saobracaj.Agent.CimProvera.Prilozi.ExcelCitac.BrojKola("162783 / 162785"));
            Assert.AreEqual("338407646078", Saobracaj.Agent.CimProvera.Prilozi.ExcelCitac.BrojKola("33 84 0764 607-8"));
        }

        [TestMethod]
        public void B2_rezervni_izvor_stanice_ne_obara_vezu()
        {
            Assert.IsTrue(UpisUBazu.RezervniIzvorStanice("r4 (grad primaoca; r10/r12 nisu dale stanicu)"));
            Assert.IsTrue(UpisUBazu.RezervniIzvorStanice("r57 (prevozni put; r10/r12 nisu dale stanicu)"));
            Assert.IsFalse(UpisUBazu.RezervniIzvorStanice("r10"));
            Assert.IsFalse(UpisUBazu.RezervniIzvorStanice(null));
        }

        [TestMethod]
        public void B3_dve_kopije_bez_kola_sa_istim_masama_su_jedan_list()
        {
            ZapisTl Z(string k) => new ZapisTl { Kljuc = k, Obrazac = "CIM", Smer = 2, Nhm4 = "1001", BrojKola = 0, Neto = 1848.840, Tara = 625.765, Bruto = 2474.605, VrstaLista = "ODLAZAK" };
            Assert.IsTrue(UpisUBazu.IstiUIstomMailu(Z("sadrzaj:c9b2441f"), Z("sadrzaj:cc0a6aed")), "R-L439: UID 3617 r25 3.697,680 = 2 × 1.848,840");
            var drugi = Z("sadrzaj:x"); drugi.Neto = 1700; drugi.Bruto = 2325.765;
            Assert.IsFalse(UpisUBazu.IstiUIstomMailu(Z("sadrzaj:c9b2441f"), drugi), "druge mase = drugi list istog voza (sabira se)");
        }

        [TestMethod]
        public void B4_nacrt_bez_kola_i_masa_nije_dokaz_obrta()
        {
            Assert.IsTrue(UpisUBazu.NacrtBezSadrzaja(new ZapisTl { Kljuc = "ref:287F|381|564", Obrazac = "CIM", BrojKola = 0 }));
            Assert.IsFalse(UpisUBazu.NacrtBezSadrzaja(new ZapisTl { Kljuc = "ref:287F|381|564", Obrazac = "CIM", Neto = 1866.5 }));
            Assert.IsFalse(UpisUBazu.NacrtBezSadrzaja(new ZapisTl { Kljuc = "r62:x", Kola = new List<string> { "338707625806" } }));
        }

        [TestMethod]
        public void C1_konacni_list_sa_r62_zamenjuje_nacrt_i_sa_drugim_brojem_kola()
        {
            var nacrt = new ZapisTl { Kljuc = "sadrzaj:ecfc68b7e065549062d23a9d", Obrazac = "CUV", Prazna = true, Nhm4 = "9922", BrojKola = 21, Neto = 475200, Smer = 2, VrstaLista = "ODLAZAK" };
            var konacni = new ZapisTl { Kljuc = "r62:72-141150-3212-171000", Obrazac = "CUV", Prazna = true, Nhm4 = "9922", BrojKola = 12, Neto = 271200, Smer = 2, VrstaLista = "ODLAZAK", Datum = "2026-11-27" };
            Assert.IsFalse(UpisUBazu.IstiZapis(nacrt, konacni), "ranije: različit broj kola = drugi list (sabiralo se 21 + 12)");
            Assert.IsTrue(UpisUBazu.NacrtIKonacni(nacrt, konacni), "R-L413 / O1 = A: posao 1932");
            Assert.IsFalse(UpisUBazu.NacrtIKonacni(konacni, nacrt), "nacrt ne zamenjuje konačni");
            var pun = new ZapisTl { Kljuc = "r62:72-1", Obrazac = "CUV", Prazna = false, Nhm4 = "2818", BrojKola = 12, Smer = 2, VrstaLista = "ODLAZAK" };
            Assert.IsFalse(UpisUBazu.NacrtIKonacni(nacrt, pun), "druga vrsta (prazna / puna)");
            var cim = new ZapisTl { Kljuc = "r62:72-2", Obrazac = "CIM", Prazna = true, Nhm4 = "9922", BrojKola = 12, Smer = 2, VrstaLista = "ODLAZAK" };
            Assert.IsFalse(UpisUBazu.NacrtIKonacni(nacrt, cim), "drugi obrazac");
        }

        [TestMethod]
        public void C4_dogadjaji_iz_maila_sa_kprevoz_se_ne_upisuju()
        {
            Assert.IsTrue(UpisUBazu.InterniPosiljalacDogadjaja("Dispecer <disp@kprevoz.co.rs>"), "UID 3513 / 3529");
            Assert.IsTrue(UpisUBazu.InterniPosiljalacDogadjaja("agenti@KPREVOZ.co.rs"));
            Assert.IsFalse(UpisUBazu.InterniPosiljalacDogadjaja("ops@srbijakargo.rs"));
            Assert.IsFalse(UpisUBazu.InterniPosiljalacDogadjaja("x@kprevoz.co.rs.example.com"));
            Assert.IsFalse(UpisUBazu.InterniPosiljalacDogadjaja(null));
        }

        [TestMethod]
        public void C7_RIV_narudzbenica_D248_trazi_rucnu_proveru()
        {
            Assert.IsTrue(UpisUBazu.RivNarudzbenica("RIV narudžbenica D248", "spisak.pdf"), "UID 2096");
            Assert.IsTrue(UpisUBazu.RivNarudzbenica("FW: kola", "RIV_D 248.xlsx"));
            Assert.IsFalse(UpisUBazu.RivNarudzbenica("CIT 23 voz 287", "CIT 23.xls"));
        }

        [TestMethod]
        public void B5_CIM_po_grupi_kola_spisak_nije_tudj()
        {
            var kola = new List<string> { "338078181199", "338078181207", "338078181215", "338078181223", "338078181231", "338078181249", "338078181256" };
            var list = new PodaciPosla { BrutoKg = 498700 }; list.Kola.Add("338078181199");
            Assert.IsNull(UpisUBazu.SpisakTudjihKola(kola, new[] { list }), "R-L440: UID 3603 – 7 kola, r25 498,7 t");
            Assert.IsNull(UpisUBazu.SpisakTudjihKola(kola, new[] { list }, 498700));
            Assert.IsNotNull(UpisUBazu.SpisakTudjihKola(kola, new[] { list }, 900000), "bruto spiska drugačiji – tuđ spisak");
            var jedna = new PodaciPosla { BrutoKg = 80000 }; jedna.Kola.Add("338078181199");
            Assert.IsNotNull(UpisUBazu.SpisakTudjihKola(kola, new[] { jedna }), "CUV jednih kola (80 t) uz spisak 7 kola ostaje tuđ (L4)");
        }

        [TestMethod]
        public void D3_phishing_RFQ_sa_xls_bez_To_i_tudjim_imenom()
        {
            var z = Saobracaj.Agent.CimProvera.Radionica.IzvlacenjeDogadjaja.ZnaciZaglavljaPhishing("Barbara Brkić", "varga.zoltan1@faferi.hu", 0, "RFQ81746963 ZAHTJEV ZA PONUDU - Novi ugovor", new[] { "RFQ-94746214122026.xls" });
            Assert.AreEqual(3, z.Count, "R-L441: UID 3518 – " + string.Join(" | ", z));
            var dobar = Saobracaj.Agent.CimProvera.Radionica.IzvlacenjeDogadjaja.ZnaciZaglavljaPhishing("Stefan Janjic", "stefan.janjic@eurologsystem.rs", 2, "RE: Status najave", new[] { "CIT 23.xls" });
            Assert.AreEqual(0, dobar.Count, string.Join(" | ", dobar));
            var ponuda = Saobracaj.Agent.CimProvera.Radionica.IzvlacenjeDogadjaja.ZnaciZaglavljaPhishing("Marko Petrović", "m.petrovic@firma.rs", 1, "Zahtev za ponudu – prevoz kontejnera", new[] { "relacije.xls" });
            Assert.IsTrue(ponuda.Count < 2, "pravi zahtev za ponudu (ime = adresa, ima primaoca) nije sumnjiv");
        }

        [TestMethod]
        public void C6_prazno_polje_sa_kandidatima_daje_PRAZNO_KANDIDAT()
        {
            var po = new PoljePorekla { Kolona = "PredajePartneruID", Vrednost = null, Rubrika = "r4 (KP poslednji u lancu)",
                Kandidati = "1304 MILSPED DOO BEOGRAD (SRB) 0.84; 3128 MILSPED DOO (HR) 0.84; 3188 MILSPED DOO SLOVENIA (SI) 0.84; 9 X 0.80" };
            var t = UpisUBazu.PraznoKandidat(po);
            StringAssert.StartsWith(t, "PRAZNO_KANDIDAT: PredajePartneruID prazno – kandidati: 1304 MILSPED DOO BEOGRAD (SRB) 0.84; 3128");
            Assert.IsFalse(t.Contains("9 X"), "najviše 3 kandidata");
            StringAssert.Contains(t, "(izvor: r4 (KP poslednji u lancu))");
            Assert.IsNull(UpisUBazu.PraznoKandidat(new PoljePorekla { Kolona = "PlatilacID", Kandidati = "platilac za deonicu KP nije pronađen u r7" }), "objašnjenje bez kandidata");
            Assert.IsNull(UpisUBazu.PraznoKandidat(new PoljePorekla { Kolona = "PlatilacID", Vrednost = 1669, Kandidati = "1669 Nova Alumina 0.90" }), "popunjeno polje");
            Assert.IsNull(UpisUBazu.PraznoKandidat(new PoljePorekla { Kolona = "Referenca", Kandidati = "1 X 0.9" }), "samo partner/stanica");
        }

        [TestMethod]
        public void C2_upisano_po_UIC_broju_sa_RICS_nazivom_iz_zamenljivog_fajla()
        {
            var staro = Saobracaj.Agent.CimProvera.Pravila.RicsKodovi.FajlRics;
            var f = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "rics_test_3313.csv");
            try
            {
                System.IO.File.WriteAllLines(f, new[] { "Sifra;Naziv;Drzava;VaziDo", "3659;FHU Orion Kolej;PL;", "3146;DB Cargo Romania;RO;" }, System.Text.Encoding.UTF8);
                Saobracaj.Agent.CimProvera.Pravila.RicsKodovi.FajlRics = f; Saobracaj.Agent.CimProvera.Pravila.RicsKodovi.Osvezi();
                Assert.AreEqual("upisano po UIC broju 3659 (RICS 2021: FHU Orion Kolej, PL)", Saobracaj.Agent.CimProvera.Pravila.RicsKodovi.TekstPoUic("3659"));
                Assert.AreEqual("PL", Saobracaj.Agent.CimProvera.Pravila.RicsKodovi.DrzavaPreduzeca("3659"));
                Assert.AreEqual("upisano po UIC broju 3212 (RICS 2021: RS)", Saobracaj.Agent.CimProvera.Pravila.RicsKodovi.TekstPoUic("3212"), "ugrađena tabela bez naziva");
                StringAssert.Contains(Saobracaj.Agent.CimProvera.Pravila.RicsKodovi.TekstPoUic("9998"), "nije u RICS 2021");
            }
            finally { Saobracaj.Agent.CimProvera.Pravila.RicsKodovi.FajlRics = staro; Saobracaj.Agent.CimProvera.Pravila.RicsKodovi.Osvezi(); try { System.IO.File.Delete(f); } catch { } }
        }

        [TestMethod]
        public void APP_UIC_kontrolna_cifra_i_obrisana_kola()
        {
            Assert.AreEqual("378078199791", Saobracaj.Common.TmpTeretnicaRucno.IspravanBrojKola("37807819979-1"), "D2 / 4589");
            Assert.AreEqual("338407646078", Saobracaj.Common.TmpTeretnicaRucno.IspravanBrojKola("33 84 0764 607-8"));
            Assert.IsNull(Saobracaj.Common.TmpTeretnicaRucno.IspravanBrojKola("33870674580-6"), "R-L: K200 3609 – pogrešna kontrolna cifra");
            Assert.IsNull(Saobracaj.Common.TmpTeretnicaRucno.IspravanBrojKola("12345"));
            Assert.AreEqual("37807819979-1", Saobracaj.Common.TmpTeretnicaRucno.ZapisKola("378078199791"));
            Assert.AreEqual("378078199791", UpisUBazu.KoloRucnoObrisano(Saobracaj.Common.TmpTeretnicaRucno.OznakaObrisana + "37807819979-1 (RB 3) – teodora"));
            Assert.IsNull(UpisUBazu.KoloRucnoObrisano("ručni unos na formi tmpJobs - teodora"));
            Assert.AreEqual(2, Saobracaj.Common.TmpTeretnicaRucno.PredlogGrupe(null, 12, 12), "sva kola prazna → grupa 2");
            Assert.AreEqual(1, Saobracaj.Common.TmpTeretnicaRucno.PredlogGrupe(null, 12, 3));
            Assert.AreEqual(2, Saobracaj.Common.TmpTeretnicaRucno.PredlogGrupe(2, 12, 0), "teretnica zadržava svoju grupu");
            Assert.AreEqual(4932, Saobracaj.Common.TmpTeretnicaRucno.KandidatAgenta("spisak bez posla – verovatno posao 4932 – nedostaje: kola/r62"));
            Assert.IsNull(Saobracaj.Common.TmpTeretnicaRucno.KandidatAgenta("spisak"));
            StringAssert.Contains(Saobracaj.Common.TmpTeretnicaRucno.SqlPosloviZaDodelu, "PRIPOJEN");
            StringAssert.Contains(Saobracaj.Common.TmpTeretnicaRucno.SqlPrenumerisi, "ROW_NUMBER() OVER (ORDER BY RB, ID)");
        }

        [TestMethod]
        public void C12_broj_voza_bez_sufiksa()
        {
            Assert.AreEqual("287", UpisUBazu.BrojVozaBezSufiksa("287F"));
            Assert.AreEqual("287", UpisUBazu.BrojVozaBezSufiksa("287"));
            Assert.AreEqual("279", UpisUBazu.BrojVozaBezSufiksa("279E"));
            Assert.IsNull(UpisUBazu.BrojVozaBezSufiksa("KP 42/26"));
            Assert.IsNull(UpisUBazu.BrojVozaBezSufiksa(null));
        }
    }
}
