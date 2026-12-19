using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Citanje;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>
    /// v3.6.0 (A16 / A17, A6a): najava posle lista (N33), najava u niti i ETA pre maila (N34), „ex &lt;voz&gt;“ i razmak para (N43),
    /// najava sa jednim mestom (N45), isti čvor stanica (A6a Niš = Niš ranžirna, dupli red Portogruaro Caorle).
    /// </summary>
    [TestClass]
    public class V360ATests
    {
        private static int? Cvor(int? x) => x;

        // ---------- N33 (R-L577): 4105 „Najava voza Ortisoara - Busca“ 28 kola 2157 t → grupa 2 posla 3697 (tranzit Busca → Ortisoara, povratak) ----------

        private static UpisUBazu.OdlukaNajave Tranzit(int od, int doS) => new UpisUBazu.OdlukaNajave { Grupa = 1, Vrsta = "TRANZIT", Otpravna = od, Uputna = doS };

        [TestMethod, TestCategory("V360")]
        public void N33_4105_najava_posle_lista_dopunjuje_grupu_2_tranzita_3697()
        {
            var s = new StavkaNajave { BrojKola = 28, BrutoT = 2157m, Predaja = new DateTime(2026, 12, 21, 10, 0, 0) };
            var kand = new[]
            {
                new UpisUBazu.KandidatGrupe { Id = 3697, Grupa = 1, Vrsta = "TRANZIT", Otpravna = 420, Uputna = 1030, Kola = 28, Bruto = 556.22m, Datum = new DateTime(2026, 12, 15) },
                new UpisUBazu.KandidatGrupe { Id = 3697, Grupa = 2, Vrsta = "TRANZIT", Otpravna = 420, Uputna = 1030, Kola = 28, Bruto = 2155.87m, Datum = new DateTime(2026, 12, 17) },
            };
            var (id, g, opis) = UpisUBazu.IzaberiPoKolimaIMasi(Tranzit(1030, 420), s, s.Predaja.Value, kand, Cvor);
            Assert.AreEqual(3697, id, opis);
            Assert.AreEqual(2, g);
        }

        [TestMethod, TestCategory("V360")]
        public void N33_bruto_van_2_posto_ili_drugi_broj_kola_ili_razmak_vise_od_7_dana_nije_kandidat()
        {
            var datum = new DateTime(2026, 12, 21, 10, 0, 0);
            UpisUBazu.KandidatGrupe K(int kola, decimal bruto, int dan) => new UpisUBazu.KandidatGrupe { Id = 1, Grupa = 1, Vrsta = "TRANZIT", Otpravna = 1030, Uputna = 420, Kola = kola, Bruto = bruto, Datum = new DateTime(2026, 12, dan) };
            var s = new StavkaNajave { BrojKola = 28, BrutoT = 2157m };
            Assert.IsNull(UpisUBazu.IzaberiPoKolimaIMasi(Tranzit(1030, 420), s, datum, new[] { K(28, 2100m, 20) }, Cvor).id, "bruto −2,6 %");
            Assert.IsNull(UpisUBazu.IzaberiPoKolimaIMasi(Tranzit(1030, 420), s, datum, new[] { K(27, 2157m, 20) }, Cvor).id, "27 kola");
            Assert.IsNull(UpisUBazu.IzaberiPoKolimaIMasi(Tranzit(1030, 420), s, datum, new[] { K(28, 2157m, 13) }, Cvor).id, "8 dana");
            Assert.AreEqual(1, UpisUBazu.IzaberiPoKolimaIMasi(Tranzit(1030, 420), s, datum, new[] { K(28, 2120m, 15) }, Cvor).id, "−1,7 %, 6 dana");
            // bez broja kola ili mase u najavi – nema pravila N33
            Assert.IsNull(UpisUBazu.IzaberiPoKolimaIMasi(Tranzit(1030, 420), new StavkaNajave { BrojKola = 28 }, datum, new[] { K(28, 2157m, 20) }, Cvor).id);
        }

        [TestMethod, TestCategory("V360")]
        public void N33_vise_kandidata_samo_INTERNO_bez_novog_posla()
        {
            var s = new StavkaNajave { BrojKola = 28, BrutoT = 2157m };
            var kand = new[]
            {
                new UpisUBazu.KandidatGrupe { Id = 1, Grupa = 1, Vrsta = "TRANZIT", Otpravna = 1030, Uputna = 420, Kola = 28, Bruto = 2150m, Datum = new DateTime(2026, 12, 20) },
                new UpisUBazu.KandidatGrupe { Id = 2, Grupa = 1, Vrsta = "TRANZIT", Otpravna = 1030, Uputna = 420, Kola = 28, Bruto = 2160m, Datum = new DateTime(2026, 12, 19) },
            };
            var (id, _, opis) = UpisUBazu.IzaberiPoKolimaIMasi(Tranzit(1030, 420), s, new DateTime(2026, 12, 21), kand, Cvor);
            Assert.IsNull(id);
            StringAssert.Contains(opis, "1/g1, 2/g1");
        }

        [TestMethod, TestCategory("V360")]
        public void N33_dolazak_iste_stanice2_i_druge_strane_po_cvoru()
        {
            var o = new UpisUBazu.OdlukaNajave { Grupa = 2, Vrsta = "NEPOTPUN", Stanica2 = 296, Uputna = 1001 };
            var s = new StavkaNajave { BrojKola = 28, BrutoT = 2426m };
            var kand = new[] { new UpisUBazu.KandidatGrupe { Id = 4052, Grupa = 2, Vrsta = "NEPOTPUN", Stanica2 = 296, Otpravna = 960, Uputna = 960, Kola = 28, Bruto = 2426m, Datum = new DateTime(2026, 12, 17) } };
            Func<int?, int?> cvor = x => x == 1001 ? 960 : x;   // dupli red šifarnika (isti naziv i država)
            Assert.AreEqual(4052, UpisUBazu.IzaberiPoKolimaIMasi(o, s, new DateTime(2026, 12, 19, 8, 0, 0), kand, cvor).id);
            Assert.IsNull(UpisUBazu.IzaberiPoKolimaIMasi(o, s, new DateTime(2026, 12, 19, 8, 0, 0), kand, Cvor).id, "bez istog čvora 1001 ≠ 960");
        }

        // ---------- N34 (R-L578): 4097 „nova najava … 16.00.xlsx“ u niti posla 4052 ----------

        [TestMethod, TestCategory("V360")]
        public void N34_4097_najava_u_niti_posla_4052_bira_taj_posao_preko_istog_cvora()
        {
            var o = new UpisUBazu.OdlukaNajave { Grupa = 2, Vrsta = "NEPOTPUN", Stanica2 = 296, Uputna = 1001 };
            var s = new StavkaNajave { BrojKola = 28, BrutoT = 2500m, Predaja = new DateTime(2026, 12, 19, 8, 0, 0) };
            var k = new UpisUBazu.KandidatNajave { Id = 4052, Stanica2 = 296, Otpravna = 960, Uputna = 960, Prepiska = true, Stanje = "STIGLA", Datum = new DateTime(2026, 12, 15) };
            Func<int?, int?> cvor = x => x == 1001 ? 960 : x;
            var (id, opis, izNajave) = UpisUBazu.IzaberiPosaoNajave(o, s, s.Predaja.Value, new[] { k }, cvor, new DateTime(2026, 12, 17, 17, 38, 0));
            Assert.AreEqual(4052, id, opis);
            Assert.IsFalse(izNajave);
            Assert.IsNull(UpisUBazu.IzaberiPosaoNajave(o, s, s.Predaja.Value, new[] { k }, Cvor, new DateTime(2026, 12, 17, 17, 38, 0)).id, "bez istog čvora (stanje 3.5.0) – nov posao 7373");
        }

        [TestMethod, TestCategory("V360")]
        public void N34_ETA_ranija_od_vremena_maila_nije_ETA()
        {
            var mail = new DateTime(2026, 12, 17, 17, 38, 0);
            Assert.IsTrue(UpisUBazu.EtaPreMaila(new DateTime(2026, 12, 17, 8, 0, 0), mail), "4097: planned handover 17.12. 08:00 u mailu 17:38");
            Assert.IsTrue(UpisUBazu.EtaPreMaila(new DateTime(2026, 12, 15, 20, 0, 0), new DateTime(2026, 12, 16, 9, 0, 0)), "5817: 15.12. u prošlosti");
            Assert.IsFalse(UpisUBazu.EtaPreMaila(new DateTime(2026, 12, 19, 8, 0, 0), mail));
            Assert.IsFalse(UpisUBazu.EtaPreMaila(new DateTime(2026, 12, 17, 17, 0, 0), mail), "do sat vremena pre maila – tolerancija");
            Assert.IsFalse(UpisUBazu.EtaPreMaila(new DateTime(2026, 12, 17, 8, 0, 0), null));
        }

        // ---------- N45 (R-L579): 4154 najava „? → Subotica“ vezana za 5813 ----------

        [TestMethod, TestCategory("V360")]
        public void N45_4154_najava_sa_jednim_mestom_ne_vezuje_se_po_relaciji()
        {
            var o = new UpisUBazu.OdlukaNajave { Grupa = 1, Vrsta = "NEPOTPUN", Stanica2 = 350 };   // druga strana nepoznata
            var s = new StavkaNajave { Voz = "", Predaja = new DateTime(2026, 12, 18, 12, 0, 0) };
            var k = new UpisUBazu.KandidatNajave { Id = 5813, Stanica2 = 350, Otpravna = 1500, Stanje = "STIGLA", Datum = new DateTime(2026, 12, 17) };
            var (id, opis, _) = UpisUBazu.IzaberiPosaoNajave(o, s, s.Predaja.Value, new[] { k }, Cvor, new DateTime(2026, 12, 18));
            Assert.IsNull(id);
            StringAssert.Contains(opis, "samo jedno mesto");
            StringAssert.Contains(opis, "5813");
            // ista nit ili isti broj voza – vezuje se
            k.Prepiska = true;
            Assert.AreEqual(5813, UpisUBazu.IzaberiPosaoNajave(o, s, s.Predaja.Value, new[] { k }, Cvor, new DateTime(2026, 12, 18)).id);
            k.Prepiska = false; k.Voz = "47599"; s.Voz = "47599";
            Assert.AreEqual(5813, UpisUBazu.IzaberiPosaoNajave(o, s, s.Predaja.Value, new[] { k }, Cvor, new DateTime(2026, 12, 18)).id);
        }

        // ---------- N43 (R-L580): 4217 „ex Budamar Coal 21“ → 3480 „Budamar Coal 15“, 4168 „ex Budamar Coal 22“ → 4892 „Budamar Coal 19“ ----------

        [TestMethod, TestCategory("V360")]
        public void N43_ex_iz_r8()
        {
            Assert.AreEqual("Budamar Coal 21", UpisUBazu.ExIzR8("ex Budamar Coal 21"));
            Assert.AreEqual("279", UpisUBazu.ExIzR8("ex279"));
            Assert.AreEqual("Budamar Coal 22", UpisUBazu.ExIzR8("Train EX Budamar Coal 22"));
            Assert.IsNull(UpisUBazu.ExIzR8("KP 42/26"));
            Assert.IsNull(UpisUBazu.ExIzR8("Texas 12"), "ex unutar reči");
            CollectionAssert.AreEqual(new[] { "Budamar Coal 21" }, UpisUBazu.ExIzNapomene("iz lista; ex voza: Budamar Coal 21; INTERNO").ToArray());
        }

        [TestMethod, TestCategory("V360")]
        public void N43_ex_drugog_voza_je_sukob_para_a_isti_voz_nije()
        {
            StringAssert.Contains(UpisUBazu.ExNeSlaze(new[] { "Budamar Coal 21" }, "Budamar Coal 15"), "nema automatskog para");
            StringAssert.Contains(UpisUBazu.ExNeSlaze(new[] { "Budamar Coal 22" }, "Budamar Coal 19"), "nema automatskog para");
            Assert.IsNull(UpisUBazu.ExNeSlaze(new[] { "Budamar Coal 21" }, "Budamar Coal 21"));
            Assert.IsNull(UpisUBazu.ExNeSlaze(new[] { "Coal 21" }, "Budamar Coal 21"));
            Assert.IsNull(UpisUBazu.ExNeSlaze(new[] { "279" }, "279E"));
            StringAssert.Contains(UpisUBazu.ExNeSlaze(new[] { "279" }, "281E"), "nema automatskog para");
            Assert.IsNull(UpisUBazu.ExNeSlaze(new[] { "Budamar Coal 21" }, ""), "dolazak bez reference – odlučuju kola");
            Assert.IsNull(UpisUBazu.ExNeSlaze(new string[0], "Budamar Coal 15"));
            Assert.IsNull(UpisUBazu.ExNeSlaze(new[] { "Budamar Coal 21" }, "SAD-HER 93"), "druga reč – nepoznato");
        }

        private static List<string> KolaIspravna(string osnova, int n)
        {
            var rez = new List<string>();
            for (int i = 0; rez.Count < n && i < 1000; i++)
            {
                var b = osnova + (100 + i).ToString("000");
                for (int k = 0; k <= 9; k++) if (BrojKolaUic.KontrolnaIspravna(b + k)) { rez.Add(b + k); break; }
            }
            return rez;
        }

        private static List<string> Kola(int n) => Enumerable.Range(0, n).Select(i => "3380" + (6950000 + i).ToString("0000000") + "0").ToList();

        [TestMethod, TestCategory("V360")]
        public void N43_4217_ista_kola_ali_ex_drugog_voza_i_razmak_13_dana_nije_automatski_par()
        {
            var kola = Kola(33);
            var dol = new StranaPara { Id = 3480, Grupa = 1, Kola = kola, Referenca = "Budamar Coal 15", Datum = new DateTime(2026, 12, 3) };
            var odl = new StranaPara { Grupa = 2, Kola = kola, Ex = new List<string> { "Budamar Coal 21" }, Datum = new DateTime(2026, 12, 16) };
            var o = UpisUBazu.OceniPar(dol, odl);
            Assert.IsFalse(o.Spoji);
            Assert.IsTrue(o.Sukobi.Any(x => x.Contains("ex Budamar Coal 21")), string.Join(" | ", o.Sukobi));
            // razmak 13 dana uz 33/33 ista kola nije sukob (odluka 8.12., K1) – presuđuje „ex <voz>“
            Assert.IsFalse(o.Sukobi.Any(x => x.Contains("razmak 13 dana")), string.Join(" | ", o.Sukobi));
        }

        [TestMethod, TestCategory("V360")]
        public void N43_razmak_do_7_dana_ostaje_par_a_preko_7_je_predlog()
        {
            var kola = KolaIspravna("31754960", 20);   // ispravne kontrolne cifre – bez poređenja „uz grešku OCR-a“
            var dol = new StranaPara { Id = 1, Grupa = 1, Kola = kola, Datum = new DateTime(2026, 12, 10) };
            Assert.IsTrue(UpisUBazu.OceniPar(dol, new StranaPara { Grupa = 2, Kola = kola, Datum = new DateTime(2026, 12, 17) }).Spoji, "7 dana");
            Assert.IsTrue(UpisUBazu.OceniPar(dol, new StranaPara { Grupa = 2, Kola = kola, Datum = new DateTime(2026, 12, 18) }).Spoji, "8 dana, 20/20 kola – napomena (K1)");
            var deo = kola.Take(17).Concat(KolaIspravna("21817955", 3)).ToList();   // tri druga kola
            var o85 = UpisUBazu.OceniPar(dol, new StranaPara { Grupa = 2, Kola = deo, Datum = new DateTime(2026, 12, 18) });
            Assert.IsFalse(o85.Spoji, "8 dana, 17/20 kola – predlog; " + o85.OpisKola + " " + o85.Udeo + " | " + string.Join(" | ", o85.Sukobi) + " | " + string.Join(" | ", o85.Napomene));
            Assert.IsTrue(o85.Sukobi.Any(x => x.Contains("razmak 8 dana") && x.Contains("< 95 %")), string.Join(" | ", o85.Sukobi));
            Assert.IsTrue(UpisUBazu.OceniPar(dol, new StranaPara { Grupa = 2, Kola = deo, Datum = new DateTime(2026, 12, 16) }).Spoji, "6 dana, 17/20 kola – par");
            Assert.IsTrue(UpisUBazu.OceniPar(dol, new StranaPara { Grupa = 2, Kola = kola, Ex = new List<string> { "Coal 21" }, Datum = new DateTime(2026, 12, 12) }).Spoji, "dolazak bez reference");
        }

        // ---------- N46 (R-L582): 4136 SŽ „Napoved vlaka / train announcement: 47599“ – kolone sa 2 razmaka i tankim razmakom, godina „26“ ----------

        [TestMethod, TestCategory("V360")]
        public void N46_4136_SZ_najava_u_tekstu_relacija_kola_masa_i_predaja()
        {
            const string t = "številka vlaka / train number   47599\u2009\n"
                + "predhodni/zaporedni prevoznik / handover/receiving carrier      KOMBINOVANI PREVOZ D.O.O.\u2009\n"
                + "odpravna postaja / source station       Novo mesto\u2009\n"
                + "odpravna država / source country        SI\n"
                + "namembna postaja / destination station  Novi Sad ranžirna\u2009\n"
                + "namembna država / destination country   RS\n"
                + "prevozna pot/sodelujoči prevozniki / route/other carriers       DOBOVA/ŠID\n"
                + "bruto teža vlaka (t) / gross train weight       \u2009860\u2009\n"
                + "število vagonov / number of wagons      \u200923\u2009\n"
                + "predvideni datum in čas primopredaje / planned handover date and time   22. 12. 26 10:00\u2009\n"
                + "postaja primopredaje / handover station \u2009Šid\u2009\n"
                + "predvidena zamuda pri primopredaji / planned delay at handover  \u2009\n";
            Assert.IsFalse(NajavaPosla.IzTeksta(t, "tekst maila", 2026).ImaRelaciju, "stanje 3.5.0: ? → ?");
            var s = NajavaPosla.IzTeksta(NajavaPosla.KoloneUTabelu(t, dvaRazmaka: true), "tekst maila", 2026);
            Assert.AreEqual("Novo mesto", s.Od);
            Assert.AreEqual("Novi Sad ranžirna", s.Do);
            Assert.AreEqual(23, s.BrojKola);
            Assert.AreEqual(860m, s.BrutoT);
            Assert.AreEqual(new DateTime(2026, 12, 22, 10, 0, 0), s.Predaja);
            Assert.AreEqual("Šid", s.MestoPredaje);
        }

        // ---------- A6a (R-L581): Niš = Niš ranžirna; isti naziv i država = isti čvor ----------

        [TestMethod, TestCategory("V360")]
        public void A6a_Nis_i_Nis_ranzirna_iz_fajla_isti_cvor_i_dupli_red_istog_naziva()
        {
            var stanice = new[] { (225, "Niš", "SRB"), (226, "Niš ranžirna", "SRB"), (960, "Portogruaro Caorle", "ITA"), (1001, "Portogruaro Caorle", "ITA"), (55, "Bor", "SRB"), (2000, "Bor", "BIH") };
            var g = Sifarnici.GrupeIstogCvora(stanice, new[] { (225, 226) });
            Assert.AreEqual(g[225], g[226]);
            Assert.AreEqual(g[960], g[1001]);
            Assert.AreNotEqual(g.TryGetValue(55, out var a) ? a : 55, g.TryGetValue(2000, out var b) ? b : 2000, "isti naziv, druga država");
        }

        [TestMethod, TestCategory("V360")]
        public void A6a_fajl_isti_cvor_ima_par_Nis_225_226()
        {
            var dir = Path.GetDirectoryName(typeof(UpisUBazu).Assembly.Location);
            var f = Path.Combine(dir, "pravila", "isti_cvor.csv");
            Assert.IsTrue(File.Exists(f), f);
            CollectionAssert.Contains(Sifarnici.ParoviIstogCvora(f).ToList(), (225, 226));
        }

        // ------------------------------------------------------------------ C2: granica iz susedne granične stanice u prevoznom putu

        [TestMethod, TestCategory("V360")]
        public void C2_granica_iz_susedne_granicne_stanice_u_putu()
        {
            Pravila.GranicniPrelazi.Osvezi();
            var a = PosaoIzDokumenata.SusedneGranicneUTekstu("Marl-Hüls-Passau-Hegyshalom-Kelebia-Pancevo");
            Assert.AreEqual(1, a.Count); Assert.AreEqual(329, a[0].StanicaId);
            var b = PosaoIzDokumenata.SusedneGranicneUTekstu("Sabac - Dimitrovgrad Gr. / Dragoman Gr. - Povelyanovo");
            Assert.AreEqual(119, b.Single().StanicaId);
            var c = PosaoIzDokumenata.SusedneGranicneUTekstu("Villa Opicina - Dobova - Tovarnik - Šid - Novi Sad - Kelebia");
            CollectionAssert.AreEqual(new[] { 382, 329 }, c.Select(x => x.StanicaId).ToArray(), "redom pojavljivanja: ulaz Šid, izlaz Subotica");
            Assert.AreEqual(0, PosaoIzDokumenata.SusedneGranicneUTekstu("Erdutovac Kelebiaxx").Count, "samo cela reč");
        }

        // ------------------------------------------------------------------ C3: referenca iz naslova maila / imena fajla

        [DataTestMethod, TestCategory("V360")]
        [DataRow("RE: HER-SAD 82 documents", "HER-SAD 82")]
        [DataRow("CIM 296F.pdf", "296F")]
        [DataRow("CUV 288 F", "288F")]
        [DataRow("Dokumenti za voz 26G750", "26G750")]
        [DataRow("CIT23 009BARNIS26", "009BARNIS26")]
        [DataRow("Budamar Coal 19 - dokumenta", "Budamar Coal 19")]
        [DataRow("SBGT26_SRB05 CIM", "SBGT26_SRB05")]
        [DataRow("Voz br. 284 Šid", "284")]
        [DataRow("exSDEE17 - Frachtbrief", "SDEE17")]
        [DataRow("Dokumentacija za predaju ID 1701 Pančevo Varoš", null)]
        [DataRow("Najava 21.12.2026 10:00", null)]
        [DataRow("CIT 23.pdf", null)]
        public void C3_oznaka_voza_iz_naslova_i_imena_fajla(string tekst, string ocekivano) =>
            Assert.AreEqual(ocekivano, PosaoIzDokumenata.OznakaVozaIzTeksta(tekst));

        // ------------------------------------------------------------------ N47 (R-L585): KOL-65 / K-200 = KP izveštaj teretnice voza

        [TestMethod, TestCategory("V360")]
        public void N47_Kol65_i_K200_su_KP_izlaz()
        {
            Assert.IsTrue(UpisUBazu.KpIzlazSpisak("Kol65.pdf"));
            Assert.IsTrue(UpisUBazu.KpIzlazSpisak(@"C:\x\K200.pdf"));
            Assert.IsTrue(UpisUBazu.KpIzlazSpisak("KOL-65 voz 293.pdf"));
            Assert.IsFalse(UpisUBazu.KpIzlazSpisak("CIT 23.pdf"));
            Assert.IsFalse(UpisUBazu.KpIzlazSpisak("K2001.pdf"));
            Assert.IsFalse(UpisUBazu.KpIzlazSpisak("CIM Paraćin - za štampu.pdf"));
        }

        // ------------------------------------------------------------------ A15: PDF primer do 5 MB

        private static System.Drawing.Bitmap Sum(int w, int h, int seme)
        {
            var b = new System.Drawing.Bitmap(w, h); var r = new Random(seme);
            for (int y = 0; y < h; y += 2) for (int x = 0; x < w; x += 2) b.SetPixel(x, y, System.Drawing.Color.FromArgb(r.Next(256), r.Next(256), r.Next(256)));
            return b;
        }

        [TestMethod, TestCategory("V360")]
        public void A15_pdf_se_smanjuje_i_izostavlja_strane_bez_nalaza()
        {
            var strane = new List<System.Drawing.Bitmap> { Sum(1600, 2200, 1), Sum(1600, 2200, 2), Sum(1600, 2200, 3) };
            try
            {
                var ceo = PrimerPdf.PdfUGranici(strane, null, out var izo0, out var opis0, long.MaxValue);
                Assert.IsNotNull(ceo); Assert.IsNull(opis0); Assert.AreEqual(0, izo0.Count);
                // malo ispod punog kvaliteta → manji kvalitet ili manja slika, sve strane
                var manji = PrimerPdf.PdfUGranici(strane, null, out var izo1, out var opis1, ceo.Length - 1);
                Assert.IsNotNull(manji); Assert.IsNotNull(opis1); Assert.AreEqual(0, izo1.Count); Assert.IsTrue(manji.Length < ceo.Length);
                // granica koju staju samo dve strane sa nalazima (najmanji korak) → strana 2 izostavljena
                var najmanji3 = PrimerPdf.PdfUGranici(strane, null, out _, out var opisN, 1);
                Assert.IsNull(najmanji3, "granica 1 bajt: nijedan korak ne staje → mail bez priloga (WARN)");
                var dve = PrimerPdf.PdfUGranici(new List<System.Drawing.Bitmap> { strane[0], strane[2] }, null, out _, out _, long.MaxValue);
                var tri50 = PrimerPdf.PdfUGranici(strane, null, out _, out _, long.MaxValue);
                var granica = PrimerPdf.PdfUGranici(strane, new[] { true, false, true }, out var izo2, out var opis2, dve.Length / 3);
                if (granica != null) { CollectionAssert.AreEqual(new[] { 1 }, izo2.ToArray()); StringAssert.Contains(opis2, "samo strane sa nalazima"); }
                Assert.IsTrue(tri50.Length > 0);
            }
            finally { foreach (var s in strane) s.Dispose(); }
        }

        /// <summary>A13 (R-L594): 5815 = 1735 – ista relacija, 26 kola i sve tri mase; samo natovarena kola i tačna invarijanta.</summary>
        [TestMethod, TestCategory("V360")]
        public void A13_ista_posiljka_po_masama_samo_natovarena_i_tacna_invarijanta()
        {
            Assert.IsTrue(UpisUBazu.MaseZaIstuPosiljku(2051.56m, 1432.86m, 618.70m));
            Assert.IsFalse(UpisUBazu.MaseZaIstuPosiljku(618.70m, 0m, 618.70m), "prazan povratak šatla – drugi obrt (B11)");
            Assert.IsFalse(UpisUBazu.MaseZaIstuPosiljku(2051.56m, 1432.86m, 600m), "bruto ≠ neto + tara");
            Assert.IsFalse(UpisUBazu.MaseZaIstuPosiljku(0m, 0m, 0m));
        }

        /// <summary>C1 „deo voza“ (6704: spisak 12 od 24 kola dva lista): dopisuju se samo kola listova kojih nema na spisku, kada je spisak podskup i zbir = BrojKola.</summary>
        [TestMethod, TestCategory("V360")]
        public void C1_deo_voza_dopuna_samo_kada_je_spisak_podskup_listova()
        {
            var listovi = Kola(24); var spisak = listovi.Take(12).ToList();
            Assert.AreEqual(12, UpisUBazu.DopunaDelaVoza(spisak, listovi, 24).Count);
            Assert.AreEqual(0, UpisUBazu.DopunaDelaVoza(spisak, listovi, 25).Count, "zbir ≠ BrojKola");
            Assert.AreEqual(0, UpisUBazu.DopunaDelaVoza(spisak.Concat(new[] { "999999999999" }).ToList(), listovi, 24).Count, "kola spiska van listova – spisak merodavan");
            Assert.AreEqual(0, UpisUBazu.DopunaDelaVoza(listovi, listovi, 24).Count, "spisak ima sva kola");
            Assert.AreEqual(0, UpisUBazu.DopunaDelaVoza(new List<string>(), listovi, 24).Count);
        }
        // A10 (3941 / 4025): sken koji ponavlja listove i spiskove iz tekstualnih priloga istog maila – bez punog OCR-a i API-ja
        private static List<Rec> Reci(string t) => t.Split(' ').Select(x => new Rec { T = x, Pouzdanost = 0.7 }).ToList();

        [TestMethod]
        public void A10_kopija_spiska_i_lista_iz_teksta_se_ne_cita_ponovo()
        {
            var kola = KolaIspravna("33557845", 5);
            var tekst = new Model.Dokument { Tip = Model.TipDokumenta.SpisakKola, Izvor = "tekst" };
            var sp = new Model.SpisakKola(); foreach (var k in kola) sp.Kola.Add(new Model.KolaNaSpisku { Broj = k }); tekst.Spisak.Add(sp);
            var list = new Model.Dokument { Tip = Model.TipDokumenta.Cim, Izvor = "tekst" };
            var c = new Model.CimList(); c.R62.Broj = "70604-4"; c.R25.Ukupno = "1.772.450"; list.Cim.Add(c);
            var ocrSpisak = new Model.Dokument { Tip = Model.TipDokumenta.SpisakKola, Izvor = "ocr" };
            var sp2 = new Model.SpisakKola(); sp2.Kola.Add(new Model.KolaNaSpisku { Broj = KolaIspravna("31807845", 1)[0] }); ocrSpisak.Spisak.Add(sp2);
            var poz = PoznatiListovi.IzDokumenata(new[] { tekst, list, ocrSpisak });
            Assert.AreEqual(5, poz.Kola.Count, "kola sa OCR spiska nisu poznata iz teksta");
            Assert.AreEqual(1, poz.Listovi.Count);
            Assert.AreEqual("1772450", poz.Listovi[0].masa);

            // spisak na skenu: 3 kola, sva poznata (sa razmacima i crticom kao na skenu)
            var k0 = kola[0]; var k1 = kola[1]; var k2 = kola[2];
            string Sken(string k) => k.Substring(0, 2) + " " + k.Substring(2, 2) + " " + k.Substring(4, 4) + " " + k.Substring(8, 3) + "-" + k.Substring(11);
            Assert.IsNotNull(PdfStrane.KopijaPoznatog(Reci("Wagenliste " + Sken(k0) + " 22,5 " + Sken(k1) + " 23,1 " + Sken(k2)), poz));
            // jedna kola nisu poznata → puni OCR
            Assert.IsNull(PdfStrane.KopijaPoznatog(Reci("Wagenliste " + Sken(k0) + " " + Sken(k1) + " " + Sken(KolaIspravna("31807845", 1)[0])), poz));
            // samo 2 kola → puni OCR
            Assert.IsNull(PdfStrane.KopijaPoznatog(Reci("Wagenliste " + Sken(k0) + " " + Sken(k1)), poz));
            // CIM: ista r62 i ista ukupna masa
            Assert.IsNotNull(PdfStrane.KopijaPoznatog(Reci("62 55 12740-7 2155 70604-4 25 Masse 1 772 450"), poz));
            // ista r62, druga masa → drugi list (puni OCR)
            Assert.IsNull(PdfStrane.KopijaPoznatog(Reci("62 55 12740-7 2155 70604-4 25 Masse 1 772 460"), poz));
            // ista masa, druga r62 → puni OCR
            Assert.IsNull(PdfStrane.KopijaPoznatog(Reci("62 55 12740-7 2155 70600-2 25 Masse 1772450"), poz));
            // bez poznatih listova (mail bez tekstualnih priloga) → nikad kopija
            Assert.IsNull(PdfStrane.KopijaPoznatog(Reci("Wagenliste " + Sken(k0) + " " + Sken(k1) + " " + Sken(k2)), null));
            // nastavak kopije (spisak posle kopije lista, 2103_001.pdf str. 16–19): isti broj otpravljanja r62 u zaglavlju spiska
            Assert.IsNotNull(PdfStrane.KopijaPoznatog(Reci("Wagenliste Versandnummer 70604-4 Kazincbarcika"), poz, "706044", out var b1));
            Assert.AreEqual("706044", b1);
            Assert.IsNull(PdfStrane.KopijaPoznatog(Reci("Wagenliste Versandnummer 70600-2 Kazincbarcika"), poz, "706044", out _), "drugi list nije nastavak");
            Assert.IsNotNull(PdfStrane.KopijaPoznatog(Reci("62 55 12740-7 2155 70604-4 25 Masse 1 772 450"), poz, null, out var b2));
            Assert.AreEqual("706044", b2, "kopija lista daje broj za nastavak");
            Assert.AreEqual("21500", PoznatiListovi.CeoBrojKg("21500,5"));
            Assert.AreEqual("1772450", PoznatiListovi.CeoBrojKg("1 772 450"));
        }
        // A8 (S2 r62/r4/r23/r7): isečak rubrike ide na API samo kada je čitanje cele strane nesigurno
        [TestMethod]
        public void A8_isecak_rubrike_samo_za_nesigurno_citanje()
        {
            Func<string, bool> prolazi = v => v.Contains("16509-2");
            Assert.IsTrue(LokalniCitac.TrebaIsecakPoApi("62", "72 16509-2 3212 17870-0", 0.55, prolazi), "r62 ispod 0,80");
            Assert.IsTrue(LokalniCitac.TrebaIsecakPoApi("62", "4042 165048 4042", 0.90, prolazi), "r62 ne prolazi proveru");
            Assert.IsTrue(LokalniCitac.TrebaIsecakPoApi("62", "", 0, prolazi), "API nije pročitao r62");
            Assert.IsFalse(LokalniCitac.TrebaIsecakPoApi("62", "72 16509-2 3212 17870-0", 0.90, prolazi), "pouzdana r62 koja prolazi proveru");
            Assert.IsTrue(LokalniCitac.TrebaIsecakPoApi("4", "obo Ghirardi Giordano SRL", 0.50, prolazi));
            Assert.IsFalse(LokalniCitac.TrebaIsecakPoApi("4", "United Minerals", 0.85, prolazi));
            Assert.IsTrue(LokalniCitac.SamoBrojOtpravljanja("18663"));
            Assert.IsTrue(LokalniCitac.SamoBrojOtpravljanja("17870-0"));
            Assert.IsFalse(LokalniCitac.SamoBrojOtpravljanja("72 16509-2 3212 17870-0"));
            Assert.IsTrue(LokalniCitac.RubrikeIsecka.SetEquals(new[] { "62", "4", "7", "23" }));
            var sis = CitanjeApi.SistemIsecak("62");
            StringAssert.Contains(sis, "\"r62\"");
            Assert.IsTrue(CitanjeApi.IspravanOdgovor("{\"vrsta\":\"cim\",\"pouzdanost_vrste\":1,\"rubrike\":{\"r62\":{\"vrednost\":\"72 16509-2 3212 17870-0\",\"citat\":\"=\",\"pouzdanost\":0.9}}}", sis));
        }
        // C2 (posao 1865): tranzit „Kelebia/Subotica gr- Presevo gr/Tabanovce“ – ulaz Subotica gr. je prvi prelaz puta, izlaz je drugi (Preševo gr.)
        [TestMethod]
        public void C2_tranzit_drugi_prelaz_iz_puta_kada_bi_oba_kraja_bila_ista_granica()
        {
            var s = new Sifarnici();
            void St(int id, string opis, string drz, bool gr = false) => s.Stanice.Add(new StanicaZapis { Id = id, Opis = opis, Drzava = drz, Granicna = gr });
            St(329, "Subotica gr.", "SRB", true); St(328, "Subotica", "SRB"); St(274, "Presevo gr.", "SRB", true); St(273, "Presevo", "SRB"); St(382, "Šid gr.", "SRB", true);
            s.Sinonimi.Add(new SinonimZapis { Tip = "GRANICA", Tekst = "KELEBIA", CiljniId = 329 });
            s.Sinonimi.Add(new SinonimZapis { Tip = "GRANICA", Tekst = "TABANOVCE", CiljniId = 274 });
            var pk = new Poklapanje(s.Pripremi());
            const string put = "1. Sajószentpéter-Miskolc Rendezo-Kelebia/Subotica gr- Presevo gr/Tabanovce gr.-Gevgelija gr/Idomeni";
            Assert.AreEqual(274, PosaoIzDokumenata.DrugaGranicaPuta(pk, 329, put)?.Id, "izlaz posle ulaza Subotica gr.");
            Assert.AreEqual(274, PosaoIzDokumenata.DrugaGranicaPuta(pk, 329, null, "Dokumentacija za predaju ID 1726 Subotica gr. - Presevo gr.")?.Id, "iz naslova maila");
            Assert.IsNull(PosaoIzDokumenata.DrugaGranicaPuta(pk, 274, put), "ulaz nije prvi prelaz puta – ne pogađa se");
            Assert.IsNull(PosaoIzDokumenata.DrugaGranicaPuta(pk, 329, "Kelebia / Subotica gr."), "samo jedan prelaz");
            Assert.IsNull(PosaoIzDokumenata.DrugaGranicaPuta(pk, 329, "Subotica gr. - Presevo gr. - Šid gr."), "tri prelaza – nejasno");
        }

        // ---------- A9 (R-L601): ista kućica CIM na 5 primeraka PDF obrasca (CheckBox1, „skup kućica“) – „X“ na svakoj strani ----------
        [TestMethod]
        public void A9_kucica_CIM_skup_polja_obrasca_na_svakoj_strani_UID_3735()
        {
            var f = Path.Combine(Path.GetTempPath(), "CimProveraTest", "a9_3735.pdf");
            var eml = @"C:\Users\Stefan\Desktop\Testiranje\_Arhiva_350\v350g\deo_03474_03776\ulaz\UID_3735.eml";
            if (!File.Exists(eml)) Assert.Inconclusive("Nema maila: " + eml);
            var m = MimeKit.MimeMessage.Load(eml);
            var pdf = Saobracaj.Agent.CimProvera.Prilozi.Raspakivanje.PriloziMaila(m).First(p => p.ime.StartsWith("CIM_Koper", StringComparison.OrdinalIgnoreCase)).sadrzaj;
            Directory.CreateDirectory(Path.GetDirectoryName(f)); File.WriteAllBytes(f, pdf);
            using (var doc = UglyToad.PdfPig.PdfDocument.Open(f))
                for (int i = 1; i <= doc.NumberOfPages; i++)
                {
                    var pg = doc.GetPage(i);
                    var reci = PdfStrane.PoljaObrasca(doc, i, pg.Width, pg.Height);
                    var x = reci.Where(w => w.T == "X").ToList();
                    Assert.IsTrue(x.Any(w => w.X0 > 0.30 && w.X1 < 0.38 && w.Y0 < 0.13), "strana " + i + ": X " + string.Join("; ", x.Select(w => w.X0.ToString("0.000") + "," + w.Y0.ToString("0.000")))
                        + " | reči obrasca " + reci.Count);
                }
        }

        // ---------- A11 (R-L602): odobrenje prevoza jednim tovarnim listom po CIM čl. 6 § 6 (UID 1021/1047/3629) je dozvola, ne tovarni list ----------
        [TestMethod]
        public void A11_odobrenje_CIM_clan_6_nije_tovarni_list()
        {
            var sz = "ZADEVA: ODOBRITEV PREVOZA Z ENIM TOVORNIM LISTOM CIM § Art. 6\nGEGENSTAND: DIE ZUSTIMMUNG CIM § Art.6\nS tem dopisom dajemo soglasje za prevoz z enim tovornim listom.\n"
                   + "Številka odobritve / Nr. der Zustimmung: - SŽ (2179) (SŽ&HŽ): SŽ-TP/2027 CIM § Art. 6\n(Vse številke soglasij morajo biti vpisane v rubriki 7 tovornega lista s kodo štev. 16/einzuschreiben im Frachtbrief Feld 7 mit Kode 16)\n"
                   + "Odpravna postaja/Versandbahnhof: Koper Luka, Ljubljana KT / 79\nNamembna postaja / Empfangsbahnhof: Surčin, Sremska Mitrovica / 72\nVrsta blaga / Art des Gutes: NHM 9931, 9941 in nazaj/und zurück 9922";
            StringAssert.Contains(LokalniCitac.OdobrenjeCimClan6(sz) ?? "(null)", "dozvola");
            Assert.IsNotNull(LokalniCitac.OdobrenjeCimClan6("Please find enclosed approval ZRSM 1/27 according to CIM 6§6 with one consignment note provided that the train runs within the agreed parameters."));
            // pravi list: naslov obrasca + r7 „Zustimmung CIM 6§6 Nr. 12/27“ (šifra 16), stanica UIC, kola – ostaje list
            Assert.IsNull(LokalniCitac.OdobrenjeCimClan6("Frachtbrief CIM 7 Erklärungen des Absenders 16 Zustimmung gem. CIM 6§6 Nr. 12/27 10 Bestimmungsbahnhof Surčin 72 16203-2 18 Wagen 31 80 4562 123-4"));
            Assert.IsNull(LokalniCitac.OdobrenjeCimClan6("Frachtbrief CIM 7 Erklärungen des Absenders: 16 Zustimmung CIM 6§6 Nr. 12/27"), "naslov obrasca");
            // pominjanje člana bez odobrenja nije dozvola
            Assert.IsNull(LokalniCitac.OdobrenjeCimClan6("Transport according to CIM 6§6 – please prepare documents for the train."));
        }

        [TestMethod, TestCategory("V360")]
        public void CR_ex_voza_je_posebna_rec_a_referenca_ugovora_nije_oznaka_voza()
        {
            // code-review 3.6.0 (R-L603): „EXPORT 2026“ nije „ex PORT 2026“; referenca ugovora „KP 42/26“ nije oznaka dolaska
            Assert.IsNull(UpisUBazu.ExIzR8("EXPORT 2026"));
            Assert.AreEqual("Budamar Coal 21", UpisUBazu.ExIzR8("ex Budamar Coal 21"));
            Assert.AreEqual("279E", UpisUBazu.ExIzR8("ex279E"));
            Assert.IsNull(UpisUBazu.ExNeSlaze(new[] { "Budamar Coal 21" }, "KP 42/26"));
            Assert.IsNull(UpisUBazu.ExNeSlaze(new[] { "Budamar Coal 21" }, "RC 10/2026"));
            Assert.IsNotNull(UpisUBazu.ExNeSlaze(new[] { "Budamar Coal 21" }, "Budamar Coal 15"));
        }

        [TestMethod, TestCategory("V360")]
        public void CR_voz_sa_datumom_iz_naslova_nije_oznaka_voza()
        {
            // code-review 3.6.0 (R-L604): „Voz 22.12. Subotica“ / „Zug 18.12.2026“ – broj je datum
            Assert.IsNull(PosaoIzDokumenata.OznakaVozaIzTeksta("Voz 22.12. Subotica"));
            Assert.IsNull(PosaoIzDokumenata.OznakaVozaIzTeksta("Zug 18.12.2026"));
            Assert.AreEqual("284", PosaoIzDokumenata.OznakaVozaIzTeksta("voz 284 Subotica"));
            Assert.AreEqual("296F", PosaoIzDokumenata.OznakaVozaIzTeksta("Train 296 F"));
        }

        [TestMethod, TestCategory("V360")]
        public void CR_A10_strana_obrasca_lista_nije_kopija_spiska_po_kolima()
        {
            // code-review 3.6.0 (R-L605): sken CUV-a sa kolima koja su već u Excel CIT 23 – list se čita, nije „kopija spiska“
            Assert.IsTrue(PdfStrane.LiciNaObrazacLista("CUV Wagenbrief 31 80 4721 001-5 Frachtbrief"));
            Assert.IsTrue(PdfStrane.LiciNaObrazacLista("CIM Lettre de voiture Frachtbrief Consignment note"));
            Assert.IsFalse(PdfStrane.LiciNaObrazacLista("Wagenliste CIT 23 Wagon list 31 80 4721 001-5 Tara Netto"));
        }
    }
}
