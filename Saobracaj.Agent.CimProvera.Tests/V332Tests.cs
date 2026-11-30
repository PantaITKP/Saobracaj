using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Agent.CimProvera.Pravila;
using Saobracaj.Agent.CimProvera.Prilozi;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.3.2 (PROMPT_v3.3.2): teretnica (redosled, RB, kontrolna cifra), više listova u PDF-u, K-200/KOL-65, invarijanta mase, tranzit, HŽ teretnica.</summary>
    [TestClass]
    public class V332Tests
    {
        private static PravilaSkup pravila;

        [ClassInitialize]
        public static void Init(TestContext _)
        {
            var put = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "pravila", "cim_validation_rules.json");
            pravila = PravilaSkup.IzTeksta(File.ReadAllText(put), put);
        }

        // brojevi kola iz K200.xlsx (Vt 0072) – ispravna kontrolna cifra
        private static readonly string[] Kola = { "338793321609", "338793451463", "338793362165", "358007648886" };

        // ------------------------------------------------------------------------------------------- A) teretnica

        [TestMethod]
        public void A3_kontrolna_cifra_UIC()
        {
            foreach (var k in Kola.Concat(new[] { "338739380115" })) Assert.IsTrue(BrojKolaUic.KontrolnaIspravna(k), k);
            Assert.IsFalse(BrojKolaUic.KontrolnaIspravna("338793321608"));
            Assert.IsFalse(BrojKolaUic.KontrolnaIspravna("237800627961"), "spojene tara i bruto iz OCR-a (2452/1)");
        }

        private static Dokument Spisak(string fajl, string izvor, params (string broj, int rb)[] kola)
        {
            var s = new SpisakKola();
            foreach (var (b, rb) in kola) s.Kola.Add(new KolaNaSpisku { Broj = b, Rb = rb, TaraKg = 20000 });
            return new Dokument { Tip = TipDokumenta.SpisakKola, Fajl = fajl, Izvor = izvor, Spisak = { s } };
        }

        [TestMethod]
        public void A1_A2_RB_1_do_N_redom_glavnog_spiska_bez_sortiranja()
        {
            // glavni (Excel) ima obrnut redosled i RB iz dokumenta 7, 7, 9, 3; fotografija drugi redosled
            var glavni = Spisak("K200.xlsx", "excel", (Kola[3], 7), (Kola[2], 7), (Kola[1], 9), (Kola[0], 3));
            var foto = Spisak("K-200 S-2078.jpg", "ocr", (Kola[0], 1), (Kola[1], 2), (Kola[2], 3), (Kola[3], 4));
            var g = UpisUBazu.RedosledGrupe(new List<Dokument> { foto, glavni });
            Assert.AreSame(glavni, g[0], "Excel ima prednost nad fotografijom");
            var s = UpisUBazu.Spoji(g);
            var st = UpisUBazu.Stavke(s, "100300");
            CollectionAssert.AreEqual(new[] { 1, 2, 3, 4 }, st.Select(x => x.Rb).ToList(), "RB = 1…N");
            CollectionAssert.AreEqual(new[] { Kola[3], Kola[2], Kola[1], Kola[0] }, st.Select(x => BrojKolaUic.Cifre(x.BrojKola)).ToList(), "redosled glavnog spiska");
        }

        [TestMethod]
        public void A3_neispravan_broj_kola_se_ne_upisuje_ili_se_ispravlja_sa_drugog_spiska()
        {
            var ocr = Spisak("CIM.pdf", "ocr", (Kola[0], 0), ("237800627961", 0), (Kola[2], 0));
            var s = UpisUBazu.Spoji(new List<Dokument> { ocr });
            Assert.AreEqual(2, s.Kola.Count);
            Assert.AreEqual("237800627961", s.NeispravniBrojevi.Single());
            // ista kola na drugom spisku istog mesta: ispravka
            var ocr2 = Spisak("CIM.pdf", "ocr", (Kola[0], 0), ("338793451464", 0), (Kola[2], 0));
            var drugi = Spisak("K200.pdf", "tekst", (Kola[0], 0), (Kola[1], 0), (Kola[2], 0));
            var s2 = UpisUBazu.Spoji(new List<Dokument> { ocr2, drugi });
            CollectionAssert.AreEqual(new[] { Kola[0], Kola[1], Kola[2] }, s2.Kola.Select(k => k.Broj).ToList());
            StringAssert.Contains(s2.NeispravniBrojevi.Single(), "→ " + Kola[1]);
        }

        [TestMethod]
        public void A4_A5_osovine_2_12_i_VRNP_NHM_posla()
        {
            var s = new SpisakKola { Kola = { new KolaNaSpisku { Broj = Kola[0], Osovine = 11, Nhm = "300100" }, new KolaNaSpisku { Broj = Kola[1], Osovine = 4 } } };
            var st = UpisUBazu.Stavke(s, "730210");
            Assert.AreEqual(4m, st[0].Osovine, "11 je greška čitanja – iz broja kola (4 osovine)");
            Assert.AreEqual(4m, st[1].Osovine);
            Assert.IsTrue(st.All(x => x.Vrnp == "7302"), string.Join(",", st.Select(x => x.Vrnp)));
        }

        [TestMethod]
        public void A6_deo_puta_teretnice_po_grupi()
        {
            Assert.AreEqual(((int?)382, (int?)256), UpisUBazu.DeoPutaTeretnice(1, "CIM-CUV", "STIGLA", "STIGLA", 382, 256, 382), "dolazak: Stanica1 → Stanica2");
            Assert.AreEqual(((int?)256, (int?)382), UpisUBazu.DeoPutaTeretnice(2, "CIM-CUV", "STIGLA", "STIGLA", 382, 256, 382), "odlazak: Stanica2 → Stanica3 (Pirot → Šid gr.)");
            Assert.AreEqual(((int?)382, (int?)94), UpisUBazu.DeoPutaTeretnice(1, "TRANZIT", "STIGLA", "NIJE_POTREBNA", 382, null, 94), "tranzit: Stanica1 → Stanica3");
            Assert.AreEqual(((int?)256, (int?)382), UpisUBazu.DeoPutaTeretnice(null, "NEPOTPUN", "CEKA", "STIGLA", null, 256, 382), "grupa nepoznata, stigla samo grupa 2");
        }

        [TestMethod]
        public void B4_prioritet_spiska()
        {
            Assert.AreEqual(1, UpisUBazu.PrioritetSpiska(Spisak("CIT23.xls", "excel", (Kola[0], 1))));
            Assert.AreEqual(2, UpisUBazu.PrioritetSpiska(Spisak("K200.pdf", "tekst", (Kola[0], 1))));
            Assert.AreEqual(3, UpisUBazu.PrioritetSpiska(Spisak("sken.pdf", "ocr", (Kola[0], 1))));
            Assert.AreEqual(4, UpisUBazu.PrioritetSpiska(Spisak("sken.pdf", "api", (Kola[0], 1))));
            Assert.AreEqual(5, UpisUBazu.PrioritetSpiska(Spisak("viber_image.jpg", "ocr", (Kola[0], 1))));
            var hz = Spisak("Teretnica 47591.pdf", "tekst", (Kola[0], 1)); hz.Spisak[0].TeretnicaPrevoznika = true;
            Assert.AreEqual(1, UpisUBazu.PrioritetSpiska(hz));
            // isti prioritet: spisak samo dela kola (jedan od dva lista istog voza) ne određuje redosled
            var deo = Spisak("Spisak uz list 60615.xlsx", "excel", (Kola[0], 1), (Kola[1], 2));
            var ceo = Spisak("K200.xlsx", "excel", (Kola[3], 1), (Kola[2], 2), (Kola[1], 3), (Kola[0], 4));
            Assert.AreSame(ceo, UpisUBazu.RedosledGrupe(new List<Dokument> { deo, ceo })[0]);
            // granični K-200 PDF celog voza (30 kola, i kola druge pošiljke) ne potiskuje Excel spisak pošiljke (GG056, 15 kola)
            var gg = Spisak("GG056_empty.xls", "excel", (Kola[0], 1), (Kola[1], 2));
            var k200 = Spisak("K200.pdf", "tekst", (Kola[0], 1), (Kola[1], 2), (Kola[2], 3), (Kola[3], 4));
            Assert.AreSame(gg, UpisUBazu.RedosledGrupe(new List<Dokument> { k200, gg })[0]);
        }

        // ------------------------------------------------------------------------------------------- C) K-200 / KOL-65

        private static List<string[]> K200(string neto1, string tara1, string neto2, string tara2) => new List<string[]>
        {
            new[] { "K - 200" }, new[] { "SPISAK PRELAZA BROJ", "voz broj", "Stanica", "Šid gr." },
            new[] { "RB", "Otpravna stanica", "Uputna stanica", "tov/pra.", "Broj kola", "JCI", "ostalo", "COD", "Naznačenje vrste robe", "Dokument", "Neto", "Tara" },
            new[] { "1", "Ortisoara", "Portogruaro Caorle", "TOV", "33879332160-9", "", "", "100300", "", "250110", neto1, tara1 },
            new[] { "2", "Ortisoara", "Portogruaro Caorle", "TOV", "33879345146-3", "", "", "100300", "", "250110", neto2, tara2 },
        };

        [TestMethod]
        public void C1_decimalna_tacka_i_zarez_i_kolona_Dokument_nije_NHM()
        {
            foreach (var (n1, t1, n2, t2) in new[] { ("53,25", "20,42", "53", "20,15"), ("53.25", "20.42", "53", "20.15") })
            {
                var s = ExcelCitac.AnalizaRedova(K200(n1, t1, n2, t2), pravila.Kp, "K200.xlsx", "excel", "Excel").First(x => x.Tip == TipDokumenta.SpisakKola).Spisak[0];
                Assert.AreEqual(2, s.Kola.Count);
                Assert.AreEqual(53250, s.Kola[0].NetoKg, n1); Assert.AreEqual(20420, s.Kola[0].TaraKg, t1);
                Assert.AreEqual(20150, s.Kola[1].TaraKg);
                Assert.IsTrue(s.Kola.All(k => k.Nhm == "100300"), "NHM iz kolone COD, ne „Dokument“ 250110: " + string.Join(",", s.Kola.Select(k => k.Nhm)));
            }
        }

        [TestMethod]
        public void C1_KOL65_tezina_prazna_je_tara()
        {
            var redovi = new List<string[]>
            {
                new[] { "KOL-65" }, new[] { "Dana:", "Tranzitna lista", "Stanica: Vršac gr." },
                new[] { "RB", "Broj Kola", "tov pra", "zemlja", "stanica", "zemlja", "stanica", "Dokument", "Težina" },
                new[] { "1", "33870764437-7", "PRA", "HR", "Savski Marof", "RO", "Ortisoara", "250110", "20.000" },
                new[] { "2", "33879335219-0", "PRA", "HR", "Savski Marof", "RO", "Ortisoara", "250110", "20,500" },
            };
            var s = ExcelCitac.AnalizaRedova(redovi, pravila.Kp, "Kol65.xlsx", "excel", "Excel").First(x => x.Tip == TipDokumenta.SpisakKola).Spisak[0];
            Assert.IsTrue(s.Kola.All(k => k.Prazna));
            Assert.AreEqual(20000, s.Kola[0].TaraKg); Assert.AreEqual(20500, s.Kola[1].TaraKg);
            Assert.IsTrue(s.Kola.All(k => string.IsNullOrEmpty(k.Nhm) || !k.Nhm.StartsWith("2501")), "250110 nije NHM");
        }

        [TestMethod]
        public void C2_stroga_invarijanta_mase()
        {
            // 2451: posle izmene samo tare (571,45) uz neto 752,6 i bruto 1.036,18 – nijedna masa se ne upisuje
            var stari = new Dictionary<string, object> { ["Neto1"] = 752.6m, ["Tara1"] = null, ["Bruto1"] = 1036.18m, ["BrojKola1"] = 28 };
            var novi = new Dictionary<string, object> { ["Neto1"] = 752.6m, ["Tara1"] = 571.45m, ["Bruto1"] = 1036.18m, ["BrojKola1"] = 28 };
            var z = UpisUBazu.ZastitaKolaIMasa(stari, novi, new List<string> { "Tara1" }, g => 28);
            Assert.AreEqual("Tara1", z.Single().kolona);
            // mase koje se slažu se upisuju
            var ok = new Dictionary<string, object> { ["Neto1"] = 1490.85m, ["Tara1"] = 571.44m, ["Bruto1"] = 2062.29m, ["BrojKola1"] = 28 };
            Assert.AreEqual(0, UpisUBazu.ZastitaKolaIMasa(stari, ok, new List<string> { "Neto1", "Tara1", "Bruto1" }, g => 28).Count);
        }

        // ------------------------------------------------------------------------------------------- B) više listova u PDF-u

        private static LokalniCitac.Primerak P(string imena, string broj, string mase, string stanice = "savskimarofortisoara") =>
            new LokalniCitac.Primerak { Imena = imena, Kola = "", Broj = broj, Mase = mase, Stanice = stanice };

        [TestMethod]
        public void B2_dva_CIM_a_u_istom_PDF_u_nisu_primerci()
        {
            var a = P("cargotransvagonsaportogruaro", "606155", "752600 283580 1036180");
            var b = P("cargotransvagonsaportogruaro", "606163", "738250 287860 1026110");
            Assert.IsFalse(a.IstiList(b), "r62 60615 / 60616 i različite mase r25 – dva lista");
            Assert.IsFalse(a.IstiSadrzaj(b));
        }

        [TestMethod]
        public void B1_pet_primeraka_istog_lista_su_jedan_list()
        {
            var o = P("jswsteelitalypiombinospajswsteelpirot", "", "702289 1139409");
            var drugi = P("jswsteelitalypiombinospajswsteelpirot", "", "702289 1139409");
            Assert.IsTrue(o.IstiList(drugi));
            Assert.IsTrue(o.IstiSadrzaj(drugi), "i kada strana nosi „Original“: isti sadržaj = isti list");
            Assert.IsFalse(o.IstiSadrzaj(P("jswsteelitalypiombinospajswsteelpirot", "", "650000 1100000")));
        }

        // ------------------------------------------------------------------------------------------- D) tranzit suprotnog smera

        [TestMethod]
        public void D2_tranzit_suprotnog_smera_nije_ista_posiljka_po_kolima()
        {
            var prazan = new List<Dosije.ListZapis> { new Dosije.ListZapis { Otpravna = "savski marof", Uputna = "ortisoara", OtpravnaZemlja = "78", UputnaZemlja = "53" } };
            var tovaren = new List<Dosije.ListZapis> { new Dosije.ListZapis { Otpravna = "ortisoara", Uputna = "portogruaro caorle", OtpravnaZemlja = "53", UputnaZemlja = "83" } };
            Assert.IsFalse(Dosije.KolaUIstomSmeru(tovaren, prazan), "Vt 0072 posle Vt 0033 – dva posla, bez dosijea po kolima");
            // par dolazak + odlazak oko stanice u Srbiji (Vp 0040 + Vo 0065) – i dalje ista pošiljka po kolima
            var dolazak = new List<Dosije.ListZapis> { new Dosije.ListZapis { Otpravna = "fiorentina di piombino", Uputna = "pirot", OtpravnaZemlja = "83", UputnaZemlja = "72" } };
            var odlazak = new List<Dosije.ListZapis> { new Dosije.ListZapis { Otpravna = "pirot", Uputna = "fiorentina di piombino", OtpravnaZemlja = "72", UputnaZemlja = "83" } };
            Assert.IsTrue(Dosije.KolaUIstomSmeru(odlazak, dolazak));
            Assert.IsTrue(Dosije.KolaUIstomSmeru(prazan, prazan), "isti smer");
            Assert.IsTrue(Dosije.KolaUIstomSmeru(new List<Dosije.ListZapis>(), prazan), "bez listova – kao do sada");
        }

        // ------------------------------------------------------------------------------------------- E) HŽ teretnica

        private const string HzTekst = @"Hrvatske zeljeznice
Kolodvor: Savski-Marof-GR-----
                                           T  e  r  e  t  n  i  c  a
 Red !Uvrs !      Broj      !Slovna !br.! Duz !Tara !Neto ! SKM !   Vrsta   !    Otpravni   !    Uputni
broj !ten  !     vagona     !serija !os.! (m) ! (t) ! (t) ! (t) !  tereta   !    kolodvor   !    kolodvor
01          33 87 393 8011 5 Res       4  19.9  23.2  39.0 P  48 730210      Savski Marof GR Tovarnik GR     50    IP 391/25      14
02          33 87 394 5240 1 Res       4  19.9  24.9  39.0 P  48 730210      Savski Marof GR Tovarnik GR     50    3212           12
03          33 87 393 6060 4 Res       4  19.9  24.9  39.0 P  48 730210      Savski Marof GR Tovarnik GR     50    3212           12";

        [TestMethod]
        public void E1_HZ_teretnica_je_spisak_kola()
        {
            var k = LokalniCitac.TeretnicaPrevoznika(HzTekst);
            Assert.AreEqual(3, k.Count);
            Assert.AreEqual("338739380115", k[0].Broj);
            Assert.AreEqual("Res", k[0].Serija); Assert.AreEqual(4, k[0].Osovine); Assert.AreEqual(19.9, k[0].DuzinaM.Value, 0.001);
            Assert.AreEqual(23200, k[0].TaraKg.Value, 0.1); Assert.AreEqual(39000, k[0].NetoKg.Value, 0.1); Assert.AreEqual(62200, k[0].BrutoKg.Value, 0.1);
        }

        [TestMethod]
        public void E2_najava_partnera_po_sadrzaju()
        {
            var redovi = new List<string[]> { new[] { "NAJAVA VLAKA / train announcement" }, new[] { "Predaja", "10.01.2025. 03:00", "Tovarnik / Šid" }, new[] { "Broj vagona", "28" }, new[] { "Dužina", "420 m" } };
            Assert.IsTrue(ExcelCitac.NajavaPoSadrzaju(redovi));
            Assert.IsFalse(ExcelCitac.NajavaPoSadrzaju(K200("53", "20", "53", "20")));
        }

        // ------------------------------------------------------------------------------------------- I) suva provera SQL ispravke

        private static string Repo([System.Runtime.CompilerServices.CallerFilePath] string ovaj = "") => Path.GetDirectoryName(Path.GetDirectoryName(ovaj));

        [TestMethod]
        public void I_suva_provera_Ispravka_poslova_332_prolazi()
        {
            var sql = File.ReadAllText(Path.Combine(Repo(), "Saobracaj", "Planiranje", "SQL", "Ispravke", "Ispravka_poslova_3.3.2.sql"), System.Text.Encoding.UTF8);
            var s = SqlProvera.SuvaProveraSql.IzJsona(Path.Combine(Repo(), "Saobracaj.Agent.CimProvera.Tests", "SqlProvera", "stanje_332.json"));
            s.Izvrsi(sql);
            var opis = "greške: " + string.Join("; ", s.Greske) + "\nneprepoznato: " + string.Join("; ", s.Neprepoznato) + "\n" + string.Join("\n", s.Dnevnik);
            var izl = Path.Combine(Repo(), "Saobracaj.Agent.CimProvera", "TestResults");
            Directory.CreateDirectory(izl);
            File.WriteAllText(Path.Combine(izl, "suva_provera_sql_332.txt"), "Suva provera Ispravka_poslova_3.3.2.sql (" + DateTime.Now.ToString("dd.MM.yyyy HH:mm") + "): uslova " + s.Uslovi.Count + "\nuslovi:\n  " + string.Join("\n  ", s.Uslovi) + "\n" + opis + "\n", new System.Text.UTF8Encoding(false));
            Assert.AreEqual(0, s.Neprepoznato.Count, opis);
            Assert.AreEqual(0, s.Greske.Count, opis);
            Assert.IsTrue(s.Uslovi.Count >= 13, "uslova: " + s.Uslovi.Count);
            Assert.AreEqual(94, s.Poslovi[2450]["Stanica3ID"]);
            Assert.AreEqual(18, s.Poslovi[2452]["BrojKola1"]);
            // pokvarena skripta (pogrešna očekivana tara 2451) se hvata
            var s2 = SqlProvera.SuvaProveraSql.IzJsona(Path.Combine(Repo(), "Saobracaj.Agent.CimProvera.Tests", "SqlProvera", "stanje_332.json"));
            s2.Izvrsi(sql.Replace("AND Tara1 = 571.440 AND Bruto1 = 2062.290 AND BrojKola1 = 28", "AND Tara1 = 571.450 AND Bruto1 = 2062.290 AND BrojKola1 = 28"));
            Assert.AreEqual(1, s2.Greske.Count, string.Join("; ", s2.Greske));
        }

        // ------------------------------------------------------------------------------------------- H) brzina

        [TestMethod]
        public void H1_carinska_strana_i_strana_lista()
        {
            List<Rec> R(string t) => t.Split(' ').Select(w => new Rec { T = w }).ToList();
            Assert.IsTrue(PdfStrane.LiciNaCarinsku(R("DICHIARAZIONE DI ESPORTAZIONE Ufficio di dogana MRN 25ITQR501AD78649A5 esportatore")));
            Assert.IsFalse(PdfStrane.LiciNaListIliSpisak(R("DICHIARAZIONE DI ESPORTAZIONE Ufficio di dogana"), null));
            Assert.IsTrue(PdfStrane.LiciNaListIliSpisak(R("LETTERA DI VETTURA CIM 338739380115"), null));
            Assert.IsTrue(PdfStrane.LiciNaListIliSpisak(R("33 87 393 8011 5 33 87 394 5240 1"), null));
        }
    }
}
