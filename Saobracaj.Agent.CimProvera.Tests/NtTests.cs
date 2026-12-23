using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.NT;
using Saobracaj.Common.NT;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>
    /// NT1 – kontrola dokumenata za NT (PROMPT_NT1, tabela T1–T12; T13 je deo 2). Ulaz: C:\Users\Stefan\Desktop\Testiranje\_ZlatniSkup_NT\ulaz
    /// (kopije mailova iz arhive – podaci kupaca nisu u git-u). Bez foldera testovi su Inconclusive. Bez baze (T11 sa bazom: --nt-arhiva --suvo dvaput).
    /// </summary>
    [TestClass]
    [TestCategory("NT")]
    public class NtTests
    {
        private const string Folder = @"C:\Users\Stefan\Desktop\Testiranje\_ZlatniSkup_NT\ulaz";
        private static readonly Dictionary<string, NtMailUlaz> Kes = new Dictionary<string, NtMailUlaz>();
        private static Citanje.Ocr ocr;

        private static NtMailUlaz Mail(long uid)
        {
            var f = Path.Combine(Folder, uid + ".eml");
            if (!File.Exists(f)) Assert.Inconclusive("nema " + f);
            lock (Kes)
            {
                if (Kes.TryGetValue(f, out var u)) return u;
                if (ocr == null) ocr = NtMail.NoviOcr(AgentConfig.Ucitaj());
                u = NtMail.IzEml(File.ReadAllBytes(f), uid, ocr, null, false);
                Kes[f] = u;
                return u;
            }
        }

        private static List<NtDokument> Docs(params long[] uid) => uid.SelectMany(u => Mail(u).Svi).ToList();
        private static NtRezultat Uporedi(List<NtDokument> d) => NtPoredjenje.Uporedi(d, new NtPragovi());
        private static List<NtRed> Crveni(NtRezultat r) => r.Redovi.Where(x => x.Ocena == NtOcena.CRVENO).ToList();
        private static NtRed Red(NtRezultat r, string grupa, string podatak) => r.Redovi.Single(x => x.Grupa == grupa && x.Podatak == podatak);

        private static List<NtDokument> Obo()
        {
            var f = Path.Combine(Folder, "Docs_06X048604.pdf");
            if (!File.Exists(f)) Assert.Inconclusive("nema " + f);
            if (ocr == null) ocr = NtMail.NoviOcr(AgentConfig.Ucitaj());
            return NtCitac.CitajPdf("Docs_06X048604.pdf", File.ReadAllBytes(f), ocr);
        }

        /// <summary>Duboka kopija dokumenata (T10 menja vrednosti).</summary>
        private static List<NtDokument> Kopija(List<NtDokument> d) =>
            d.Select(x => Newtonsoft.Json.JsonConvert.DeserializeObject<NtDokument>(Newtonsoft.Json.JsonConvert.SerializeObject(x))).ToList();

        [TestMethod]
        public void T1_Primer1_crveno_neto_fakture_i_NT()
        {
            var r = Uporedi(Docs(3395, 3461));
            var c = Crveni(r);
            Assert.AreEqual(2, c.Count, string.Join("\n", c));
            var f = Red(r, "Faktura 438Q5800746682", "Neto (kg)");
            Assert.AreEqual(NtOcena.CRVENO, f.Ocena); Assert.AreEqual("1.500,000", f.Faktura); Assert.AreEqual("1.459,119", f.EX);
            var n = Red(r, "Pošiljka", "Neto NT (kg)");
            Assert.AreEqual(NtOcena.CRVENO, n.Ocena); Assert.AreEqual("4.682,247", n.NT); Assert.AreEqual("4.641,366", n.EX);
            Assert.AreEqual(NtOcena.ZELENO, Red(r, "Pošiljka", "Iznos").Ocena);
            Assert.AreEqual(NtOcena.ZELENO, Red(r, "Pošiljka", "Bruto (kg)").Ocena);
            Assert.AreEqual("RAZLIKA", r.Status);
        }

        [TestMethod]
        public void T2_Primer2_Bilstein_stavke_poreklo()
        {
            var d = Docs(4326, 4402);
            // isti EX (isti fajl) stiže u oba maila – poređenje ga broji jednom (po MRN-u)
            Assert.AreEqual(1, d.Where(x => x.Vrsta == NtVrsta.EX).Select(x => x.MRN).Distinct().Count());
            var ex = d.First(x => x.Vrsta == NtVrsta.EX);
            Assert.AreEqual(562, ex.Stavke.Count); Assert.AreEqual(true, ex.StavkePotpune);
            Assert.AreEqual(12824.98m, ex.Bruto); Assert.AreEqual(100, ex.Koleta);
            var f = d.Where(x => x.Vrsta == NtVrsta.Faktura).GroupBy(x => x.Broj).Select(g => g.First()).OrderBy(x => x.Broj).ToList();
            CollectionAssert.AreEqual(new[] { 449, 841, 175 }, f.Select(x => x.Stavke.Count).ToArray());
            CollectionAssert.AreEqual(new[] { 21051.82m, 56852.35m, 14025.68m }, f.Select(x => x.Iznos.Value).ToArray());
            var r = Uporedi(d);
            foreach (var p in new[] { Tuple.Create("12684972", "2.294,883", "52"), Tuple.Create("12684973", "7.178,934", "72"), Tuple.Create("12684974", "1.092,566", "44") })
            {
                var n = Red(r, "Faktura " + p.Item1, "Neto (kg)");
                Assert.AreEqual(NtOcena.ZELENO, n.Ocena); Assert.AreEqual(p.Item2, n.Faktura); Assert.AreEqual(p.Item2, n.EX);
                var t = Red(r, "Faktura " + p.Item1, "Tarife");
                Assert.AreEqual(NtOcena.ZELENO, t.Ocena); Assert.AreEqual(p.Item3, t.Faktura);
            }
            var c = Crveni(r);
            Assert.AreEqual(1, c.Count, string.Join("\n", c));
            Assert.AreEqual("Faktura 12684972", c[0].Grupa); Assert.AreEqual("Poreklo 87088035", c[0].Podatak); StringAssert.StartsWith(c[0].Faktura, "TN");
            // 21 red fakture bez porekla – žuto
            int bez = r.Redovi.Where(x => x.Ocena == NtOcena.ZUTO && x.Podatak.StartsWith("Poreklo ") && x.Faktura.StartsWith("nije upisano"))
                .Sum(x => int.Parse(System.Text.RegularExpressions.Regex.Match(x.Faktura, @"\((\d+) red").Groups[1].Value));
            Assert.AreEqual(21, bez);
            Assert.AreEqual(NtOcena.ZELENO, Red(r, "Pošiljka", "Iznos").Ocena);
            Assert.AreEqual(NtOcena.ZELENO, Red(r, "Pošiljka", "Koleta").Ocena);
        }

        [TestMethod]
        public void T3_OBO_stavke_tarife_po_masi()
        {
            var d = Obo();
            var f = d.Single(x => x.Vrsta == NtVrsta.Faktura);
            Assert.AreEqual("OBO", f.Izgled); Assert.AreEqual(27, f.Stavke.Count);
            Assert.AreEqual(13132.858m, f.Neto); Assert.AreEqual(13656.358m, f.Bruto);
            var ex = d.Single(x => x.Vrsta == NtVrsta.EX);
            Assert.AreEqual(12, ex.Stavke.Count); Assert.AreEqual(35, ex.Koleta);
            var r = Uporedi(d);
            var t = Red(r, "Faktura " + f.Broj, "Neto po tarifi");
            Assert.AreEqual(NtOcena.ZELENO, t.Ocena); Assert.AreEqual("11", t.Faktura);
            Assert.AreEqual(NtOcena.ZELENO, Red(r, "Pošiljka", "Bruto (kg)").Ocena);
            Assert.AreEqual(NtOcena.ZELENO, Red(r, "Pošiljka", "Koleta").Ocena);
            // samo porekla (EX DE, faktura CH/ES/NL/CN) – otvoreno pitanje 1
            Assert.IsTrue(Crveni(r).All(x => x.Podatak.StartsWith("Poreklo ")), string.Join("\n", Crveni(r)));
            Assert.IsNull(d.FirstOrDefault(x => x.Vrsta == NtVrsta.Mail));   // bez jedinice i posla
        }

        [TestMethod]
        public void T4_Siemens_sve_zeleno()
        {
            var r = Uporedi(Docs(4327, 4403));
            Assert.AreEqual("SLAZE_SE", r.Status, string.Join("\n", r.Redovi));
            Assert.AreEqual("3.625,000", Red(r, "Pošiljka", "Bruto (kg)").EX);
            Assert.AreEqual(NtOcena.ZELENO, Red(r, "Pošiljka", "Iznos").Ocena);
            StringAssert.Contains(Red(r, "Pošiljka", "Iznos").NT, "25.000,00");
        }

        [TestMethod]
        public void T5_sedam_EX_i_MRN_posle_4504()
        {
            var d = Docs(4328, 4404, 4504);
            Assert.AreEqual(7, d.Where(x => x.Vrsta == NtVrsta.EX).Select(x => x.MRN).Distinct().Count());
            Assert.AreEqual(7, d.Where(x => x.Vrsta == NtVrsta.Faktura).Select(x => x.Broj).Distinct().Count());
            var r = Uporedi(d);
            Assert.AreEqual("SLAZE_SE", r.Status, string.Join("\n", r.Redovi.Where(x => x.Ocena != NtOcena.ZELENO)));
            Assert.AreEqual("MRN", r.StanjeNT);
            Assert.IsTrue(d.Any(x => x.Vrsta == NtVrsta.NT && x.MRN == "26RS025046N421P1J0"));
            Assert.AreEqual("4.308,000", Red(r, "Pošiljka", "Bruto (kg)").NT);
            Assert.AreEqual("3.985,482", Red(r, "Pošiljka", "Neto NT (kg)").NT);
            Assert.AreEqual("8", Red(r, "Pošiljka", "Koleta").NT);
        }

        [TestMethod]
        public void T6_Bilstein_mase_zeleno_TCD()
        {
            var r = Uporedi(Docs(3072, 3191));
            Assert.AreEqual("SLAZE_SE", r.Status, string.Join("\n", r.Redovi.Where(x => x.Ocena != NtOcena.ZELENO)));
            Assert.AreEqual("21.678,500", Red(r, "Pošiljka", "Bruto (kg)").NT);
            Assert.AreEqual("20.724,864", Red(r, "Pošiljka", "Neto NT (kg)").NT);
            StringAssert.Contains(Red(r, "Pošiljka", "Iznos").NT, "40.354,56");
            Assert.AreEqual("31", Red(r, "Pošiljka", "Koleta").NT);
        }

        [TestMethod]
        public void T7_pedeset_naimenovanja_neto_zeleno()
        {
            var d = Docs(4324, 4399);
            Assert.AreEqual(1, d.Where(x => x.Vrsta == NtVrsta.EX).Select(x => x.MRN).Distinct().Count());
            var ex = d.First(x => x.Vrsta == NtVrsta.EX);
            Assert.AreEqual(50, ex.Stavke.Count);
            Assert.AreEqual(17845.102m, ex.Neto);
            Assert.AreEqual(5, d.Where(x => x.Vrsta == NtVrsta.Faktura).Select(x => x.Broj).Distinct().Count());
            var r = Uporedi(d);
            var n = Red(r, "Pošiljka", "Neto NT (kg)");
            Assert.AreEqual(NtOcena.ZELENO, n.Ocena); Assert.AreEqual("17.845,096", n.NT);
            StringAssert.Contains(Red(r, "Pošiljka", "Iznos").NT, "58.020,16");
            Assert.AreEqual(NtOcena.ZELENO, Red(r, "Pošiljka", "Iznos").Ocena);
            Assert.AreEqual("19.403,200", Red(r, "Pošiljka", "Bruto (kg)").NT);
            Assert.AreEqual("69", Red(r, "Pošiljka", "Koleta").NT);
        }

        [TestMethod]
        public void T8_ispravka_voza_i_ID_1812_ista_posiljka()
        {
            var m1 = Mail(3392); var m2 = Mail(3393); var m3 = Mail(3464);
            var k1 = NtPosiljke.Kljuc(NtPosiljke.Grupisi(m1)[0]);
            Assert.AreEqual("POZ:0246/612/0035/001", k1);
            Assert.AreEqual("HER-SAD 92", m2.Mail.OznakaVoza);           // kasnija ispravka (UID 3393)
            Assert.AreEqual(1812, m3.Mail.IDNajave);
            // 3464 nosi iste fajlove (heš) kao 3392 → ista pošiljka u bazi; ovde: zajednički heš
            Assert.IsTrue(m3.Dokumenti.Any(d => d.HashFajla != null && m1.Dokumenti.Any(x => x.HashFajla == d.HashFajla)) || m3.Mail.Jedinica == m1.Mail.Jedinica);
        }

        [TestMethod]
        public void T9_nepodrzan_izgled_bez_crvenog()
        {
            foreach (var u in new long[] { 909, 3076, 4323, 3942 })
            {
                var r = Uporedi(Docs(u));
                Assert.AreEqual(0, r.Crvenih, u + ":\n" + string.Join("\n", Crveni(r)));
            }
        }

        [TestMethod]
        public void T10_kvarenje_tacno_taj_red_crven()
        {
            var baza = Docs(4327, 4403);
            Assert.AreEqual(0, Uporedi(baza).Crvenih);
            // masa: neto na EX-u
            var d = Kopija(baza); foreach (var x in d.Where(y => y.Vrsta == NtVrsta.EX)) { x.Neto += 25m; x.Stavke[0].Neto += 25m; }   // masa naimenovanja [18 01]
            var c = Crveni(Uporedi(d)); Assert.IsTrue(c.Count > 0 && c.All(x => x.Podatak.StartsWith("Neto")), string.Join("\n", c));
            // iznos: faktura
            d = Kopija(baza); foreach (var x in d.Where(y => y.Vrsta == NtVrsta.Faktura)) x.Iznos += 100m;
            c = Crveni(Uporedi(d)); Assert.AreEqual(1, c.Count, string.Join("\n", c)); Assert.AreEqual("Iznos", c[0].Podatak);
            // koleta: NT
            d = Kopija(baza); foreach (var x in d.Where(y => y.Vrsta == NtVrsta.NT)) x.Koleta += 2;
            c = Crveni(Uporedi(d)); Assert.AreEqual(1, c.Count, string.Join("\n", c)); Assert.AreEqual("Koleta", c[0].Podatak);
            // tarifa: jedno naimenovanje EX-a u Primeru 2 dobija tarifu koje nema na fakturi
            var p2 = Docs(4326, 4402);
            var pre = Crveni(Uporedi(p2)).Count;
            d = Kopija(p2);
            foreach (var ex in d.Where(x => x.Vrsta == NtVrsta.EX)) ex.Stavke.First(s => s.RB == 1).Tarifa = "99999999";   // sve kopije istog EX-a
            c = Crveni(Uporedi(d));
            Assert.IsTrue(c.Count > pre && c.Any(x => (x.Podatak.StartsWith("Tarif") || x.Podatak.Contains("99999999"))), string.Join("\n", c));
        }

        [TestMethod]
        public void T11_isti_mail_isti_kljuc_i_hesevi()
        {
            var f = Path.Combine(Folder, "4327.eml");
            if (!File.Exists(f)) Assert.Inconclusive("nema " + f);
            var a = NtMail.IzEml(File.ReadAllBytes(f), 4327, null, null, false);
            var b = NtMail.IzEml(File.ReadAllBytes(f), 4327, null, null, false);
            Assert.AreEqual(NtPosiljke.Kljuc(NtPosiljke.Grupisi(a)[0]), NtPosiljke.Kljuc(NtPosiljke.Grupisi(b)[0]));
            CollectionAssert.AreEqual(a.Dokumenti.Select(x => x.HashFajla + "|" + x.StranaOd).ToList(), b.Dokumenti.Select(x => x.HashFajla + "|" + x.StranaOd).ToList());
            Assert.IsTrue(a.Dokumenti.All(x => x.HashFajla != null));
        }

        [TestMethod]
        public void T12_sifarnik_ispostava()
        {
            var tekst = new NtDokument { Vrsta = NtVrsta.NT, Nacin = "TEKST", OdredisnaIspostava = "RS099001" };
            tekst.Ispostave["RS099001"] = "Nova ispostava";
            var n = NtIspostave.Nadji(new[] { tekst }).Single();
            Assert.IsTrue(n.Potvrdjena);
            Assert.AreEqual(NtIspostavaAkcija.Nova, NtIspostave.Akcija(n, null));                                  // nova šifra iz teksta → NOVO
            Assert.AreEqual(NtIspostavaAkcija.SamoVreme, NtIspostave.Akcija(n, new NtPostojecaIspostava { Stanje = "NOVO", Naziv = "Nova ispostava" }));   // isti dokument ponovo → 0 novih
            var ocrDok = new NtDokument { Vrsta = NtVrsta.EX, Nacin = "OCR" }; ocrDok.Ispostave["DE009999"] = "";
            Assert.AreEqual(NtIspostavaAkcija.Nista, NtIspostave.Akcija(NtIspostave.Nadji(new[] { ocrDok }).Single(), null));   // OCR sa jednog mesta → ništa
            var ocr2 = new NtDokument { Vrsta = NtVrsta.T1, Nacin = "OCR" }; ocr2.Ispostave["DE009999"] = "";
            Assert.IsTrue(NtIspostave.Nadji(new[] { ocrDok, ocr2 }).Single().Potvrdjena);                                    // potvrđena na drugom mestu
            var drugiNaziv = new NtDokument { Vrsta = NtVrsta.NT, Nacin = "TEKST" }; drugiNaziv.Ispostave["RS025046"] = "Subotica teretna";
            var a = NtIspostave.Akcija(NtIspostave.Nadji(new[] { drugiNaziv }).Single(), new NtPostojecaIspostava { Stanje = "POTVRDJENO", Naziv = "Železnička stanica Subotica" });
            Assert.AreEqual(NtIspostavaAkcija.Predlog, a);                                                                     // potvrđen naziv ostaje
            Assert.AreEqual(NtIspostavaAkcija.SamoVreme, NtIspostave.Akcija(NtIspostave.Nadji(new[] { drugiNaziv }).Single(),
                new NtPostojecaIspostava { Stanje = "ODBACENO", Naziv = "x", NazivPredlog = "y" }));                            // ODBACENO ostaje odbačen
            Assert.IsFalse(NtIspostave.Ispravna("RS01A034"));
            // nepoznata ispostava nije crvena: poređenje nikad ne ocenjuje šifarnik
            var r = Uporedi(Docs(4327, 4403));
            Assert.IsFalse(r.Redovi.Any(x => x.Ocena == NtOcena.CRVENO && x.Podatak.IndexOf("ispostav", StringComparison.OrdinalIgnoreCase) >= 0));
        }

        // ---------- nalazi arhive na suvo (23.12.) ----------

        [TestMethod]
        public void A1691_poljski_tranzit_neto_0_nije_crveno()
        {
            // IEA29 (poljski TAD) – neto stavki nije pročitan (0) → nije masa; ranije CRVENO 0 / 1.632.000
            var r = Uporedi(Docs(1691));
            Assert.AreEqual(0, r.Crvenih, string.Join("\n", r.Redovi));
            Assert.IsFalse(Mail(1691).Dokumenti.Any(d => d.Vrsta == NtVrsta.EX && d.Neto == 0m));
        }

        [TestMethod]
        public void A941_paleta_na_EX_a_ne_na_NT_je_stvarna_razlika()
        {
            // EX: poz. 1 Eigenmasse 19.773 + poz. 2 palete 227 = 20.000; NT samo 843149 = 19.773 → CRVENO (vrednosti su tačno pročitane)
            var r = Uporedi(Docs(941));
            var n = Red(r, "Pošiljka", "Neto NT (kg)");
            Assert.AreEqual(NtOcena.CRVENO, n.Ocena);
            StringAssert.Contains(n.EX, "20.000,000");
            StringAssert.Contains(n.NT, "19.773,000");
        }

        [TestMethod]
        public void A3557_zbirni_mail_pripreme_nije_jedna_posiljka()
        {
            Assert.IsTrue(NtPosiljke.Zbirni(Mail(3557)), "3557 Izrada NT-a za HER-SAD91 (10 jedinica)");
            Assert.IsTrue(NtPosiljke.Zbirni(Mail(2548)), "2548 Izrada NT-a za HER-SAD 87/ HER-SAD 89");
            foreach (var uid in new long[] { 3395, 3461, 4327, 4326, 3076, 2374, 941 })
                Assert.IsFalse(NtPosiljke.Zbirni(Mail(uid)), "UID " + uid);
            Assert.IsFalse(NtPosiljke.Zbirni(Mail(3443)), "3443 ima NT-ove");
        }

        [TestMethod]
        public void A3313_kopija_EX_iste_MRN_se_ne_sabira()
        {
            var ex = new NtDokument { Vrsta = NtVrsta.EX, MRN = "26NLCAFSFRVZ055DA3", HashFajla = "a", Koleta = 1583 };
            var kopija = new NtDokument { Vrsta = NtVrsta.EX, MRN = "26NLCAFSFRVZ055DA3", HashFajla = "b", Koleta = 1583 };
            var drugi = new NtDokument { Vrsta = NtVrsta.EX, MRN = "26NL000855HETV2KJ0", HashFajla = "c" };
            Assert.IsTrue(NtBaza.IstiSadrzaj(new[] { ex }, kopija));
            Assert.IsFalse(NtBaza.IstiSadrzaj(new[] { ex }, drugi));
            var f1 = new NtDokument { Vrsta = NtVrsta.Faktura, Broj = "438Q5800746435", StranaOd = 1, Izgled = "SIEMENS" };
            var f2 = new NtDokument { Vrsta = NtVrsta.Faktura, Broj = "438Q5800746435", StranaOd = 1, Izgled = "SIEMENS", HashFajla = "x" };
            Assert.IsTrue(NtBaza.IstiSadrzaj(new[] { f1 }, f2));
            Assert.IsFalse(NtBaza.IstiSadrzaj(new[] { new NtDokument { Vrsta = NtVrsta.Faktura, StranaOd = 1 } }, new NtDokument { Vrsta = NtVrsta.Faktura, StranaOd = 1 }));   // bez broja – nije ista
            var nt1 = new NtDokument { Vrsta = NtVrsta.NT, LRN = "26101555174500102932" };
            Assert.IsTrue(NtBaza.IstiSadrzaj(new[] { nt1 }, new NtDokument { Vrsta = NtVrsta.NT, LRN = "26101555174500102932" }));
            Assert.IsFalse(NtBaza.IstiSadrzaj(new[] { nt1 }, new NtDokument { Vrsta = NtVrsta.NT, LRN = "26101555174500102932", MRN = "26RS025046N421P1J0" }));   // MRN naknadno – nova verzija
        }

        [TestMethod]
        public void A3313_tranzit_NL_i_PL_su_T1_ne_EX()
        {
            Assert.IsTrue(Mail(3313).Dokumenti.Any(d => d.Vrsta == NtVrsta.T1 && d.MRN == "26NL000855HETV2KJ0"));
            Assert.IsFalse(Mail(3313).Dokumenti.Any(d => d.Vrsta == NtVrsta.EX));
            Assert.IsTrue(Mail(1691).Dokumenti.Any(d => d.Vrsta == NtVrsta.T1 && d.MRN == "26PL301020NSXGSIJ0"));
            Assert.IsFalse(Mail(1691).Dokumenti.Any(d => d.Vrsta == NtVrsta.EX));
            // EX 3076 i T1 3313 iste robe: koleta se ne sabiraju (T1 se ne poredi)
            var r = Uporedi(Docs(3076, 3313));
            Assert.AreEqual(0, r.Crvenih, string.Join("\n", r.Redovi));
        }

        [TestMethod]
        public void A2374_EX_bez_MRN_sa_skenera_nije_pouzdan()
        {
            // „89046681 Serbien_001 (1).pdf“ str. 8: tekstualni sloj skenera, bruto pročitan 9 umesto 26.920 – bez MRN-a nije osnova za crveno
            var ex = Mail(2374).Dokumenti.Where(d => d.Vrsta == NtVrsta.EX && string.IsNullOrEmpty(d.MRN)).ToList();
            Assert.IsTrue(ex.Count > 0);
            Assert.IsTrue(ex.All(d => !d.Pouzdan));
            var nt = new NtDokument { Vrsta = NtVrsta.NT, Nacin = "TEKST", LRN = "26101555174500102999", Bruto = 26920m, Neto = 26920m, Koleta = 1 };
            var r = Uporedi(Docs(2374).Concat(new[] { nt }).ToList());
            Assert.AreEqual(0, r.Crvenih, string.Join("\n", r.Redovi));
        }

        [TestMethod]
        public void A2378_jedinica_samo_iz_teksta_pre_citata()
        {
            Assert.IsNull(Mail(2378).Mail.Jedinica, "2378: jedinica iz citirane prepiske");
            Assert.AreEqual("LKWA9038454", Mail(2567).Mail.Jedinica);   // „we now have the full set of documents for LKWA9038454“
            Assert.AreEqual("LKWA9042428", Mail(3395).Mail.Jedinica);
        }

        // ---------- deo 2 (E) ----------

        [TestMethod]
        public void E2_veza_sa_poslom_ID_najave_voz_jedinica()
        {
            Assert.AreEqual(261846, NtVezaPosla.NajavaId(1846, new DateTime(2026, 12, 17)));
            Assert.AreEqual(261812, NtVezaPosla.NajavaId(261812, new DateTime(2026, 12, 17)));
            Assert.IsNull(NtVezaPosla.NajavaId(null, DateTime.Now));
            Assert.AreEqual("HERSAD92", NtVezaPosla.NormVoz("HER-SAD 92"));
            Assert.AreEqual("HERSAD92", NtVezaPosla.NormVoz("HER-SAD92"));
            Assert.IsNull(NtVezaPosla.NormVoz("92"));
            // T8: ID 1812 → 4550; voz HER-SAD 92 isti posao → bez žutog
            var v = NtVezaPosla.Odluci(new[] { 4550 }, new[] { 4550 }, new int[0]);
            Assert.AreEqual(4550, v.JobID); Assert.IsNull(v.Upozorenje);
            // ID i voz različiti → važi ID, uz žuto
            v = NtVezaPosla.Odluci(new[] { 4550 }, new[] { 3710 }, new int[0]);
            Assert.AreEqual(4550, v.JobID); Assert.IsNotNull(v.Upozorenje);
            // bez ID-a: voz, pa jedinica; više kandidata → prazno + kandidati (bez pogađanja po datumu)
            Assert.AreEqual(3710, NtVezaPosla.Odluci(null, new[] { 3710 }, null).JobID);
            v = NtVezaPosla.Odluci(null, new[] { 3491, 9056 }, null);
            Assert.IsNull(v.JobID); Assert.AreEqual("3491, 9056", v.Kandidati);
            Assert.AreEqual(9056, NtVezaPosla.Odluci(null, new[] { 3491, 9056 }, new[] { 9056 }).JobID);
            Assert.AreEqual(7554, NtVezaPosla.Odluci(null, null, new[] { 7554 }).JobID);
            v = NtVezaPosla.Odluci(new[] { 1, 2 }, null, null);
            Assert.IsNull(v.JobID); Assert.AreEqual("1, 2", v.Kandidati);
            Assert.IsNull(NtVezaPosla.Odluci(null, null, null).JobID);
        }

        [TestMethod]
        public void T13_izvori_i_primalac()
        {
            Assert.IsTrue(NtKontrola.SmeSlati("Agent"));
            Assert.IsFalse(NtKontrola.SmeSlati("Arhiva"));    // punjenje iz arhive ne šalje
            Assert.IsFalse(NtKontrola.SmeSlati("Alat"));
            Assert.IsFalse(NtKontrola.SmeSlati("Provera"));   // ponovna obrada ne šalje (osim lažnog slanja u testu)
            Assert.IsFalse(NtKontrola.Ukljucena(k => null));  // podrazumevano isključeno
            Assert.IsFalse(NtKontrola.Ukljucena(k => "false"));
            Assert.IsTrue(NtKontrola.Ukljucena(k => "true"));
            var cfg = new AgentConfig { PosiljalacIzvestaja = "agenti@kprevoz.co.rs" };
            var ulaz = new NtMailUlaz { UID = 1, Naslov = "Zahtev za NT", Posiljalac = "x@y.com" };
            var ishod = new NtKontrolaIshod();
            ishod.NoviNt.Add(new NtNoviNt { LRN = "26RS1", Status = "SLAZE_SE" });
            var m = NtKontrola.Poruka(cfg, ulaz, ishod);
            CollectionAssert.AreEqual(new[] { "agenti@kprevoz.co.rs" }, m.To.Mailboxes.Concat(m.Cc.Mailboxes).Concat(m.Bcc.Mailboxes).Select(x => x.Address).ToArray());
            StringAssert.Contains(m.TextBody, "26RS1");
            StringAssert.Contains(m.TextBody, "bez posla");
        }

        /// <summary>
        /// T13 sa bazom (Izvor Provera, lažno slanje): samo uz CIMPROVERA_NT_BAZA=1 (konekcija korisnika); probni redovi se brišu na početku i kraju.
        /// Ne pokretati dok radi --nt-arhiva --suvo (isti probni izvor).
        /// </summary>
        [TestMethod]
        public void T13_INTERNO_Unet_NT_sa_bazom()
        {
            if (Environment.GetEnvironmentVariable("CIMPROVERA_NT_BAZA") != "1") Assert.Inconclusive("Bez CIMPROVERA_NT_BAZA=1 – test sa bazom se ne izvršava.");
            foreach (var uid in new long[] { 3443, 4328, 4404, 4504, 3395, 3461, 2374, 2548 }) if (!File.Exists(Path.Combine(Folder, uid + ".eml"))) Assert.Inconclusive("nema " + uid);
            var cfg0 = AgentConfig.Ucitaj();
            var kon = ProveraFoldera.Konekcija(cfg0);
            if (string.IsNullOrEmpty(kon)) Assert.Inconclusive("nema konekcije");
            var cfg = new AgentConfig { PosiljalacIzvestaja = "agenti@kprevoz.co.rs" };
            var poslate = new List<MimeKit.MimeMessage>();
            var staro = NtKontrola.Slanje;
            NtKontrola.ProbaSlanja = true;
            NtKontrola.Slanje = (c, m) => { poslate.Add(m); return true; };
            if (ocr == null) ocr = NtMail.NoviOcr(cfg0);
            Func<long, NtKontrolaIshod> obradi = uid =>
                NtKontrola.Obradi(cfg, kon, "Provera", NtMail.IzEml(File.ReadAllBytes(Path.Combine(Folder, uid + ".eml")), uid, ocr, null, true), new NtPragovi(), s => Console.WriteLine("WARN " + s));
            try
            {
                using (var b = new NtBaza(kon, "Provera", null, null)) b.ObrisiProveru();
                // 3443: jedna poruka sa 24 NT-a
                var i1 = obradi(3443);
                Assert.AreEqual(1, poslate.Count);
                Assert.AreEqual(24, i1.NoviNt.Count);
                Assert.AreEqual(24, i1.NoviNt.Select(x => x.LRN).Distinct().Count());
                // isti mail ponovo (FW / restart) → 0 poruka
                var i2 = obradi(3443);
                Assert.AreEqual(1, poslate.Count);
                Assert.AreEqual(0, i2.NoviNt.Count);
                // 4328 + 4404 + 4504: MRN naknadno ne šalje novu poruku
                var p0 = poslate.Count;
                var a = obradi(4328); var bb = obradi(4404); var c3 = obradi(4504);
                Assert.AreEqual(0, c3.NoviNt.Count, "MRN naknadno – bez nove poruke za NT");
                Assert.IsTrue(a.NoviNt.Count + bb.NoviNt.Count <= 1);
                // 2548 (NT za HER-SAD 87 / 89) nosi 2 fajla pošiljke ABEU iz 2374 – Siemens deo ne sme u pošiljku ABEU
                var abeu = obradi(2374);
                var dva = obradi(2548);
                Assert.IsFalse(dva.PosiljkaIds.Intersect(abeu.PosiljkaIds).Any(), "2548 je upisan u pošiljku 2374");
                // T1: razlika – jednom, i ne ponovo za isti skup crvenih
                var r1 = obradi(3395); var r2 = obradi(3461);
                Assert.IsTrue(r1.Razlike.Count + r2.Razlike.Count >= 1, "Razlika za T1");
                var r3 = obradi(3461);
                Assert.AreEqual(0, r3.Razlike.Count);
                Assert.IsTrue(poslate.All(m => m.To.Mailboxes.Concat(m.Cc.Mailboxes).Concat(m.Bcc.Mailboxes).All(x => x.Address == "agenti@kprevoz.co.rs")));
                Console.WriteLine("poruka: " + poslate.Count + Environment.NewLine + string.Join(Environment.NewLine + "-----" + Environment.NewLine, poslate.Select(m => m.Subject + Environment.NewLine + m.TextBody)));
            }
            finally
            {
                NtKontrola.Slanje = staro; NtKontrola.ProbaSlanja = false;
                using (var b = new NtBaza(kon, "Provera", null, null)) b.ObrisiProveru();
            }
        }
    }
}
