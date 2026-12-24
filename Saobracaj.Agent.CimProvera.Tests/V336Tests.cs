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
    /// <summary>
    /// v3.3.6 (PROMPT_v3.3.6): pad na velikom skenu (1973, 2250), dupli poslovi (K8, L2–L4), UIC kod kao ponuda (K9), platilac druge deonice (E5a),
    /// mase (E5b, Q1), RID (P) … Testovi čistih funkcija; ponašanje na originalnim mailovima proverava zlatni skup i ciljana ponovna obrada (izveštaj).
    /// </summary>
    [TestClass]
    public class V336Tests
    {
        private static PravilaSkup pravila;

        [ClassInitialize]
        public static void Init(TestContext _)
        {
            var put = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "pravila", "cim_validation_rules.json");
            pravila = PravilaSkup.IzTeksta(File.ReadAllText(put), put);
        }

        // ------------------------------------------------------------------------------------------- A) memorija i bezbedni režim

        [TestMethod]
        public void A2_prvi_OOM_uz_malu_zauzetost_ne_prekida_drugi_prekida()
        {
            var granica = PdfStrane.OomGranicaBajtova;
            try
            {
                PdfStrane.OomGranicaBajtova = long.MaxValue;   // prvi OOM (npr. GDI „Out of memory“ za loš pravougaonik) nije nestanak memorije
                PdfStrane.PocniPrilog();
                PdfStrane.Oom(new ArgumentException("Parameter is not valid."));
                Assert.IsFalse(PdfStrane.MemorijaPrekinuta, "druga greška nije OOM");
                PdfStrane.Oom(new OutOfMemoryException());
                Assert.IsFalse(PdfStrane.MemorijaPrekinuta, "jedan OOM uz malu zauzetost");
                PdfStrane.Oom(new InvalidOperationException("x", new OutOfMemoryException()));
                Assert.IsTrue(PdfStrane.MemorijaPrekinuta, "drugi OOM u istom prilogu → prekid OCR-a priloga");
                PdfStrane.PocniPrilog();
                Assert.IsFalse(PdfStrane.MemorijaPrekinuta, "nov prilog počinje bez prekida");
                PdfStrane.OomGranicaBajtova = 1;               // velika zauzetost → prvi OOM je stvaran
                PdfStrane.Oom(new OutOfMemoryException());
                Assert.IsTrue(PdfStrane.MemorijaPrekinuta);
            }
            finally { PdfStrane.OomGranicaBajtova = granica; PdfStrane.PocniPrilog(); }
        }

        [TestMethod]
        public void A2_Slike_Ucitaj_ne_drzi_tok_ni_unutrasnju_sliku()
        {
            byte[] png;
            using (var b = new System.Drawing.Bitmap(40, 30))
            using (var ms = new MemoryStream()) { b.Save(ms, System.Drawing.Imaging.ImageFormat.Png); png = ms.ToArray(); }
            for (var i = 0; i < 50; i++)
                using (var s = Slike.Ucitaj(png)) Assert.AreEqual(40, s.Width);
        }

        [TestMethod]
        public void A3_stanje_poruke_pamti_prilog_pri_padu_i_preskace_ga()
        {
            var ps = new Stanje.PorukaStanje { PrilogUToku = "CIM-KUMUR_0002-1.pdf", UToku = true };
            var json = Newtonsoft.Json.JsonConvert.SerializeObject(ps);
            var ps2 = Newtonsoft.Json.JsonConvert.DeserializeObject<Stanje.PorukaStanje>(json);
            Assert.AreEqual("CIM-KUMUR_0002-1.pdf", ps2.PrilogUToku);
            var o = new Obrada(pravila, null, null, 0.7) { PreskociPriloge = new HashSet<string> { "CIM-KUMUR_0002-1.pdf" } };
            var pdf = System.Text.Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj<<>>endobj\ntrailer<<>>\n%%EOF\n" + new string('x', 3000));
            var ishod = o.Proveri(new[] { ("CIM-KUMUR_0002-1.pdf", pdf) }, "x@y.com", false, DateTime.Now, false);
            Assert.IsTrue(ishod.NisuProcitani.Any(x => x.StartsWith("CIM-KUMUR_0002-1.pdf:") && x.Contains("bezbedni režim")), string.Join(" | ", ishod.NisuProcitani));
        }

        [TestMethod]
        public void A2_x86_exe_agenta_je_LargeAddressAware()
        {
            var exe = Path.Combine(Repo(), "Saobracaj.Agent.CimProvera", "bin", "x86", "Debug", "net462", "Saobracaj.Agent.CimProvera.exe");
            if (!File.Exists(exe)) Assert.Inconclusive("nema build-a agenta");
            var b = File.ReadAllBytes(exe);
            var pe = BitConverter.ToInt32(b, 0x3C);
            Assert.AreEqual(0x014C, BitConverter.ToUInt16(b, pe + 4), "x86");
            Assert.AreNotEqual(0, BitConverter.ToUInt16(b, pe + 22) & 0x20, "IMAGE_FILE_LARGE_ADDRESS_AWARE");
        }

        // ------------------------------------------------------------------------------------------- K9) UIC kod prevoznika nije ponuda

        [TestMethod]
        public void K9_UIC_kod_HZC_iz_spiska_prevoznika_nije_ponuda()
        {
            Assert.IsNull(Provere.BrojPonude("13.3 3212 KP - 2178 HŽC / 13.5 KP2026, HŽ ZF 4305.01").oznaka, "UID 2205 r13");
            Assert.IsNull(Provere.BrojPonude("3212 KP - 2178 HŽC").oznaka);
            Assert.IsNull(Provere.BrojPonude("KP-2178 HZC, SŽ 0079").oznaka, "iza broja sledi naziv prevoznika");
            Assert.IsNull(Provere.BrojPonude("Frachtzahler auf KP und HŽC ist EurologSystem doo Beograd. CIM6: KP/26, HŽC/26").oznaka, "KP/26 je godina");
            Assert.IsNull(Provere.BrojPonude("KP2026").oznaka);
            Assert.IsNull(Provere.BrojPonude("KP-9343", false).oznaka, "r13 ne daje KP-broj");
            // regresija: UID 049 „KP_9343“, 1806 „KP 7492/25“ i „Ponuda 8331“
            Assert.AreEqual("9343", Provere.BrojPonude("Payer for Serbian stretch is Lokomotiva d.o.o. KP_9343").oznaka);
            Assert.AreEqual("9343", Provere.BrojPonude("KP-9343").oznaka);
            Assert.AreEqual("8331", Provere.BrojPonude("HU Freight payer VTG Rail Logistics Hungaria; SRB: KP UIC 3212, KP Ponuda 8331").oznaka);
            Assert.AreEqual("7492/25", Provere.KpPonudaIzaFirme("Lokomotiva d.o.o. KP 7492/25"));
        }

        // ------------------------------------------------------------------------------------------- E5a) platilac druge deonice

        [TestMethod]
        public void E5a_rečenica_platioca_se_sece_na_sledecoj_deonici()
        {
            var a = Provere.AnalizirajR7("Frachtzahler für IŽS strecke ist Budamar South d.o.o. Belgrade, für MAV strecke ist BUDAMAR LOGISTICS, a.s., Hlavna 1, für ŽSR und ČD strecke ist ČD Cargo, a.s.", pravila.Kp);
            var srb = a.ZaSrbiju.ToList();
            Assert.AreEqual(1, srb.Count, string.Join(" | ", a.Platioci.Select(x => x.Opseg + " = " + x.Naziv)));
            StringAssert.StartsWith(srb[0].Naziv, "Budamar South");
            Assert.IsFalse(srb[0].Naziv.IndexOf("MAV", StringComparison.OrdinalIgnoreCase) >= 0, srb[0].Naziv);
            Assert.IsTrue(a.Platioci.Any(x => !x.PokrivaSrbiju && x.Naziv.StartsWith("BUDAMAR LOGISTICS")), string.Join(" | ", a.Platioci.Select(x => x.Opseg + " = " + x.Naziv)));
        }

        [TestMethod]
        public void E5a_vise_deonica_i_druge_forme()
        {
            var b = Provere.AnalizirajR7("Payer for HU: VTG Rail Logistics Hungaria; SRB: Lokomotiva d.o.o.", pravila.Kp).ZaSrbiju.ToList();
            StringAssert.StartsWith(b.Single().Naziv, "Lokomotiva d.o.o");
            var c = Provere.AnalizirajR7("16: Payer for RS: LQA d.o.o. / 16. Payer for MAV,SK,PL: Kopax d.o.o.", pravila.Kp).ZaSrbiju.ToList();
            StringAssert.StartsWith(c.First().Naziv, "LQA");
            Assert.IsFalse(c.Any(x => x.Naziv.Contains("Kopax")), string.Join(" | ", c.Select(x => x.Naziv)));
        }

        // ------------------------------------------------------------------------------------------- L4) spisak drugog voza

        internal static List<string> Kola(string prefiks, int n)
        {
            var rez = new List<string>();
            for (var i = 0; i < n; i++)
            {
                var jed = prefiks + (1000 + i).ToString("0000");
                jed = jed.Substring(0, 11);
                rez.Add(jed + TabelaKola.KontrolnaCifra(jed));
            }
            return rez;
        }

        [TestMethod]
        public void L4_spisak_27_kola_uz_CUV_jednih_kola_nije_spisak_lista()
        {
            var voz293 = Kola("3380453", 27);
            var cuv = new PodaciPosla(); cuv.Kola.Add("338407643380"); cuv.V["BrojKola2"] = 1;
            Assert.IsTrue(voz293.All(BrojKolaUic.KontrolnaIspravna));
            Assert.IsNotNull(UpisUBazu.SpisakTudjihKola(voz293, new[] { cuv }), "UID 2279: 1 kola CUV-a ↔ 27 kola K200");
            // i kada spisak slučajno sadrži kola lista (ID 1654 pravilo ne sme da ga prihvati)
            var sa = voz293.Take(26).Concat(new[] { "338407643380" }).ToList();
            Assert.IsNotNull(UpisUBazu.SpisakTudjihKola(sa, new[] { cuv }));
            Assert.IsFalse(UpisUBazu.SpisakMenjaPosao(sa, cuv.Kola, 1), "spisak 27 kola ne menja posao jednih kola");
        }

        [TestMethod]
        public void L4_regresija_list_sa_prvim_kolima_i_r21_i_nedostajuci_list()
        {
            var voz = Kola("3380453", 28);
            // CIM u r18 navodi samo prva kola, u r21 28 kola – spisak je njegov
            var cim = new PodaciPosla(); cim.Kola.Add(voz[0]); cim.V["BrojKola1"] = 28;
            Assert.IsNull(UpisUBazu.SpisakTudjihKola(voz, new[] { cim }));
            // ID 1654: 5 kola, pročitana 4 lista – spisak ima prednost
            var pet = Kola("3380453", 5);
            var listovi = pet.Take(4).Select(k => { var p = new PodaciPosla(); p.Kola.Add(k); p.V["BrojKola1"] = 1; return p; }).ToList();
            Assert.IsNull(UpisUBazu.SpisakTudjihKola(pet, listovi));
            Assert.IsTrue(UpisUBazu.SpisakMenjaPosao(pet, pet.Take(4), 4));
            // list bez pročitanih kola – nema osnova za „tuđ“
            Assert.IsNull(UpisUBazu.SpisakTudjihKola(voz, new[] { new PodaciPosla() }));
        }

        // ------------------------------------------------------------------------------------------- L8) CIT_23.xls kao OSTALO

        private static readonly string Prilozi33 = Putanje.U(@"_Provera_3.3\_prilozi\");

        [TestMethod]
        public void L8_CIT_23_xls_je_spisak_kola_UID_2171()
        {
            var f = Prilozi33 + @"2171\CIT_23.xls";
            if (!File.Exists(f)) Assert.Inconclusive("nema " + f);
            var o = new Obrada(pravila, null, null, 0.7);
            var i = o.Proveri(new[] { ("CIT_23.xls", File.ReadAllBytes(f)) }, "priprema@kprevoz.co.rs", false, new DateTime(2026, 12, 4), false);
            var opis = string.Join(" | ", i.Provera.Dokumenti.Select(d => d.Tip + " " + d.Fajl + " kola " + d.Spisak.Sum(s => s.Kola.Count))) + " || nisu: " + string.Join(" | ", i.NisuProcitani);
            var sp = i.Provera.Dokumenti.Where(d => d.Tip == TipDokumenta.SpisakKola).ToList();
            Assert.AreEqual(1, sp.Count, opis);
            var kola = sp[0].Spisak.SelectMany(s => s.Kola).ToList();
            Assert.IsTrue(kola.Count >= 20, opis);
            Assert.IsTrue(kola.All(k => BrojKolaUic.Cifre(k.Broj).StartsWith("378093") && BrojKolaUic.KontrolnaIspravna(BrojKolaUic.Cifre(k.Broj))), string.Join(", ", kola.Select(k => k.Broj)));
            Assert.AreEqual("378093273910", BrojKolaUic.Cifre(kola[0].Broj), "prva kola 37 80 932 7391-0");
            Assert.IsTrue(kola.All(k => k.TaraKg > 0 && k.Prazna), "tara i prazna: " + opis);
        }

        [TestMethod]
        public void L8_format_celije_sa_doslovnim_ciframa_daje_broj_kola()
        {
            Assert.AreEqual("37 80 932 7391-0", FormatCelije.SaFormatom(73910, @"\3\7\ \80\ \9\3\2\ ####\-#"));
            Assert.AreEqual("37 80 932 7391-0", FormatCelije.SaFormatom(3910, @"\3\7\ \80\ \9\3\2\ \7###\-#"), "format 211 sa doslovnom sedmicom");
            Assert.IsNull(FormatCelije.SaFormatom(17640, "#,##0"), "obične mase se ne formatiraju");
            Assert.IsNull(FormatCelije.SaFormatom(17640, "0.000"));
            Assert.IsNull(FormatCelije.SaFormatom(17640, "General"));
            Assert.IsNull(FormatCelije.SaFormatom(45000, "dd.mm.yyyy"), "datum");
            Assert.IsNull(FormatCelije.SaFormatom(1234, "####\\ ###\\ ####\\-#"), "format bez doslovnih cifara ne menja broj");
        }

        // ------------------------------------------------------------------------------------------- K1) 2105: 18 kola, ne 23

        [TestMethod]
        [TestCategory("Spor")]
        public void K1_UID_2105_tovarni_listovi_daju_18_kola()
        {
            var d = Prilozi33 + "2105";
            if (!Directory.Exists(d)) Assert.Inconclusive("nema " + d);
            var cfg = RegresijaTests.Cfg(Path.Combine(Path.GetTempPath(), "CimProveraTest", "stanje336"));
            cfg.CitanjeApi = true; cfg.ApiSamoKes = true;
            cfg.ApiKesFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Saobracaj", "CimProvera", "api_kes");
            var kes = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Saobracaj", "CimProvera", "kes");
            if (Directory.Exists(kes)) cfg.KesFolder = kes;
            var pr = PravilaSkup.Ucitaj(cfg.PravilaFolder, cfg.PravilaFajl, cfg.StanjeFolder, null);
            Ishod i;
            using (var c = new LokalniCitac(cfg, null, pr.Kp))
                i = new Obrada(pr, c, null, cfg.PragPouzdanosti) { NaslovMaila = "Dokumentacija za predaju ID 1756 Niš" }
                    .Proveri(Directory.GetFiles(d).Select(f => (Path.GetFileName(f), File.ReadAllBytes(f))).ToList(), "priprema@kprevoz.co.rs", false, new DateTime(2026, 12, 3), false);
            var opis = Izvestaj.Dokumenti(i.Provera.Dokumenti) + "\r\n" + string.Join("\r\n", i.Provera.Dokumenti.Where(x => x.Cim.Count > 0).SelectMany(x => x.Cim.Select(c =>
                x.Fajl + " str " + string.Join(",", x.Strane) + ": r18 " + Newtonsoft.Json.JsonConvert.SerializeObject(c.R18) + " r21 " + Newtonsoft.Json.JsonConvert.SerializeObject(c.R21) + " r62 " + c.R62?.Tekst)));
            File.WriteAllText(Path.Combine(Path.GetTempPath(), "k1_2105.txt"), opis);
            var pk = new Poklapanje(UpisUBazuTests.Sif());
            var dokId = 0;
            var listovi = i.Provera.Dokumenti.Where(x => TipDokumenta.JeTovarniList(x.Tip)).SelectMany(x => x.Cim.Select(c => new ListPosla { P = PosaoIzDokumenata.Napravi(c, x, null, pk, pr.Kp), DokId = ++dokId, Oznaka = x.Fajl })).ToList();
            Assert.AreEqual(2, listovi.Count, opis);
            var sp = UpisUBazu.SpojiKopije(listovi);
            opis += "\r\n" + string.Join("\r\n", listovi.Select(l => l.Oznaka + ": kljuc " + l.P.KljucPosiljke + ", otpr " + l.P.BrojOtpravljanja + ", mase " + l.P.NetoKg + "/" + l.P.TaraKg + "/" + l.P.BrutoKg
                + ", kola " + l.P.Kola.Count + ", BrojKola1 " + (l.P.V.TryGetValue("BrojKola1", out var bk) ? bk : null) + ", O " + l.Otpravna + ", U " + l.Uputna + ", voz " + l.P.BrojVoza));
            File.WriteAllText(Path.Combine(Path.GetTempPath(), "k1_2105.txt"), opis);
            Assert.AreEqual(1, sp.Count, "isti CIM dva puta u mailu (overen PDF i str. 5 u ZIJIN…pdf) = jedan list: " + opis);
        }

        [TestMethod]
        public void K1_oznaka_obrasca_CIT_23_nije_broj_kola()
        {
            // UID 2105: r18 „CIT-23 wagon list“ (API „Wagon list CIT 23“) dao BrojKola2 23, a voz ima 18 kola
            Assert.AreEqual(0, Provere.BrojKolaUTekstu("CIT-23 wagon list"));
            Assert.AreEqual(0, Provere.BrojKolaUTekstu("CIT 23 wagon list"));
            Assert.AreEqual(0, Provere.BrojKolaUTekstu("see CIT23 wagons list"));
            Assert.AreEqual(0, Provere.BrojKolaUTekstu("K-200 vagona"));
            Assert.AreEqual(30, Provere.BrojKolaUTekstu("Nr. 30 empty private wagons"));
            Assert.AreEqual(18, Provere.BrojKolaUTekstu("18 kola"));
            Assert.AreEqual(6, Provere.BrojKolaUTekstu("(6 Kocsi)"));
        }

        // ------------------------------------------------------------------------------------------- E5b) upisana masa 0 se prepisuje

        private static SpisakKola Spisak35(double? neto, bool sBrutom, string nhm)
        {
            var s = new SpisakKola();
            foreach (var (k, i) in Kola("3380453", 35).Select((k, i) => (k, i)))
            {
                var tara = 21700 + (i % 15) * 100;
                s.Kola.Add(new KolaNaSpisku { Broj = k, Nhm = nhm, TaraKg = tara, NetoKg = neto, BrutoKg = sBrutom ? tara + (neto ?? 0) : (double?)null });
            }
            return s;
        }

        [TestMethod]
        public void E5b_CIT23_masa_robe_0_upisana_prepisuje_se_UID_2070()
        {
            var pk = new Poklapanje(UpisUBazuTests.Sif());
            var s = Spisak35(0, true, "860699");
            var tara = s.Kola.Sum(k => k.TaraKg.Value);
            var p = PosaoIzDokumenata.IzSpiska(s, pk, "", "35 vagona Ostrava hlavni nadraži 04.12.2026.xls");
            Assert.IsTrue(p.V.ContainsKey("Neto1"), string.Join(" | ", p.Napomene) + " || " + string.Join(" | ", p.Interno) + " || " + string.Join(",", p.V.Keys));
            Assert.AreEqual(0m, p.V["Neto1"], string.Join(" | ", p.Napomene));
            Assert.AreEqual(PosaoIzDokumenata.Tone(tara), p.V["Bruto1"]);
            Assert.AreEqual(PosaoIzDokumenata.Tone(tara), p.V["Tara1"]);
            Assert.IsFalse(p.Interno.Any(x => x.Contains("pre utovara")), string.Join(" | ", p.Interno));
        }

        [TestMethod]
        public void E5b_bez_upisane_mase_ostaje_NULL_i_INTERNO_a_9922_neto_0_bruto_tara()
        {
            var pk = new Poklapanje(UpisUBazuTests.Sif());
            var p = PosaoIzDokumenata.IzSpiska(Spisak35(null, false, "860699"), pk, "", "spisak.xls");
            Assert.IsTrue(!p.V.TryGetValue("Neto1", out var n) || n == null, "neto NULL");
            Assert.IsTrue(p.Interno.Any(x => x.Contains("bez neto mase")), string.Join(" | ", p.Interno));
            var s9922 = Spisak35(null, false, "992200");
            foreach (var k in s9922.Kola) k.Prazna = true;
            var q = PosaoIzDokumenata.IzSpiska(s9922, pk, "", "spisak.xls");
            Assert.AreEqual(0m, q.V["Neto1"]);
            Assert.AreEqual(q.V["Tara1"], q.V["Bruto1"], "prazna kola 9922: bruto = tara");
        }

        // ------------------------------------------------------------------------------------------- P) RID u oba oblika

        [TestMethod]
        public void P_RID_prepoznat_u_svim_oblicima()
        {
            foreach (var (t, k, u) in new[] { ("33 UN 1203", "33", "1203"), ("33UN1203", "33", "1203"), ("33 UN-1203", "33", "1203"), ("33 UN No. 1203", "33", "1203"),
                ("X423 UN 2257", "X423", "2257"), ("UN 1830", "", "1830"), ("УН 1203", "", "1203"), ("80, UN 1830 SÜLFÜRİK ASİT", "80", "1830"), ("N° ONU 1203", "", "1203"),
                ("UN-Nr. 1203", "", "1203"), ("11 UN 1111", "11", "1111") })
            {
                var n = RidPrepoznavac.Prepoznaj(t, false);
                Assert.AreEqual(1, n.Count, t);
                Assert.AreEqual(u, n[0].Un, t); Assert.AreEqual(k, n[0].Kemler, t); Assert.IsTrue(n[0].SaRecjuUn, t);
            }
            // bez reči UN – samo u RID kontekstu
            foreach (var (t, k, u) in new[] { ("33/1203", "33", "1203"), ("33 / 1203", "33", "1203"), ("33-1203", "33", "1203"), ("268/1005", "268", "1005"), ("80/1824", "80", "1824"), ("X423/2257", "X423", "2257"), ("11/1111", "11", "1111") })
            {
                var n = RidPrepoznavac.Prepoznaj(t, true);
                Assert.AreEqual(1, n.Count, t); Assert.AreEqual(u, n[0].Un, t); Assert.AreEqual(k, n[0].Kemler, t);
                var sumnjivi = new List<string>();
                Assert.AreEqual(0, RidPrepoznavac.Prepoznaj("roba " + t, false, sumnjivi).Count, "bez konteksta: " + t);
                Assert.AreEqual(1, sumnjivi.Count, "sumnjiv bez konteksta: " + t);
            }
            Assert.AreEqual(1, RidPrepoznavac.Prepoznaj("RID: 33/1203 klasa 3", false).Count, "kontekst u tekstu");
        }

        [TestMethod]
        public void P_nije_RID_ponuda_datum_r62_broj_kola()
        {
            foreach (var t in new[] { "RC 10/2026", "po ponudbi KP št. RC 10/2026", "KP 7492/25", "11/2026", "04/12/2026", "72 16203-2", "33 85 4850 350-1", "voz br. 33/1203", "Ponuda 22/2026" })
            {
                Assert.AreEqual(0, RidPrepoznavac.Prepoznaj(t, true).Count, t + " (RID kontekst)");
                Assert.AreEqual(0, RidPrepoznavac.Prepoznaj("RID " + t, false).Count, "RID " + t);
            }
        }

        [TestMethod]
        public void P_RidPodaci_iz_r21_bez_reci_UN_uz_oznacen_r23()
        {
            var c = new CimList();
            c.R23.Tekst = "X"; c.R23.Status = StatusRubrike.Popunjeno;
            c.R21.Tekst = "Amonijak, bezvodni 268/1005, 2.3 (8)";
            var (rid, _, bezUn) = PosaoIzDokumenata.RidPodaci(c);
            Assert.IsFalse(bezUn);
            Assert.AreEqual("268/1005", rid);   // v3.3.7 (1.1.6, 3703)
        }

        [TestMethod]
        public void E7_prozor_obrta_3_i_4_dana()
        {
            Assert.AreEqual(3, UpisUBazu.ObrtIstiDana);
            Assert.AreEqual(4, UpisUBazu.ObrtDrugiDana);
        }

        // ------------------------------------------------------------------------------------------- B) neobrađen mail na tri mesta

        [TestMethod]
        public void B_pad_procesa_u_INDEKS_u_SAZETKU_i_dnevnom_sazetku()
        {
            var koren = Path.Combine(Path.GetTempPath(), "cim_b336_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(koren);
            try
            {
                var m = new MimeKit.MimeMessage { Subject = "CIM DOCUMENTS KUMUR" };
                m.From.Add(MimeKit.MailboxAddress.Parse("operation@primer.com"));
                var u = new UlaznaPoruka { Poruka = m, Uid = 1973, Folder = "INBOX", Izvor = "imap" };
                var greska = "nije obrađeno – pad procesa / ručna provera (posle 3 pokušaja): obrada prekinuta – proces agenta je pao tokom obrade; prilog pri padu: CIM-KUMUR.pdf";
                var dan = new DateTime(2026, 12, 2);
                var folder = Radionica.Analiza.NapisiNeobradjenAgent(Path.Combine(koren, "Analiza"), u, greska, dan);
                var d = Path.GetDirectoryName(folder);
                StringAssert.Contains(File.ReadAllText(Path.Combine(d, "INDEKS.md")), "pad procesa");
                StringAssert.Contains(File.ReadAllText(Path.Combine(d, "SAZETAK.md")), "Nisu obrađeni (greška okruženja): 1");
                var stanje = Path.Combine(koren, "stanje"); Directory.CreateDirectory(stanje);
                DnevniSazetak.ZapisiPoruku(stanje, dan.AddHours(3), u, null, greska);
                var s = DnevniSazetak.Sastavi(stanje, dan, "Test", "srv", "3.3.6");
                StringAssert.Contains(s, "UID 1973");
                StringAssert.Contains(s, "CIM DOCUMENTS KUMUR");
                StringAssert.Contains(s, "operation@primer.com");
                StringAssert.Contains(s, "CIM-KUMUR.pdf");
            }
            finally { try { Directory.Delete(koren, true); } catch { } }
        }

        // ------------------------------------------------------------------------------------------- Q3) RID/OM iz zahteva za OM

        [TestMethod]
        public void Q3_RID_i_OM_iz_Kemler_UN_zahteva_za_OM()
        {
            var (rid, om) = UpisUBazu.RidOmIzKemlerUn(new[] { "33/1203", "33 / 1203", null, "" });
            Assert.AreEqual("33/1203", rid);   // v3.3.7 (1.1.6): „Kemler/UN“
            Assert.AreEqual("33/1203", om);
            (rid, om) = UpisUBazu.RidOmIzKemlerUn(new[] { "33/1203", "268/1005" });
            Assert.AreEqual("33/1203, 268/1005", rid);   // v3.8.2 (B12, 5002): sve oznake voza, ne „(+1)“
            Assert.AreEqual("33/1203, 268/1005", om);
            Assert.IsNull(UpisUBazu.RidOmIzKemlerUn(new string[0]).rid);
            Assert.IsTrue(UpisUBazu.JeZahtevZaOm("ZAHTEV ZA OM BROJ Prahovo"));
        }

        // ------------------------------------------------------------------------------------------- Q5) isti obrazac maila – isti ishod

        [TestMethod]
        public void Q5_Zaduzenje_sa_TAD_CMR_fakturom_bez_CIM_nije_rucna_provera()
        {
            const string fajl = "89046681 Serbien_001 (1).pdf";
            Ishod I()
            {
                var i = new Ishod { Provera = new RezultatProvere() };
                i.Provera.Dokumenti.Add(new Dokument { Tip = TipDokumenta.Cmr, Fajl = fajl, Strane = { 1, 2, 3 } });
                i.Provera.Dokumenti.Add(new Dokument { Tip = TipDokumenta.IzvoznaDeklaracija, Fajl = fajl, Strane = { 8 } });
                i.NisaPouzdanost.Add(fajl + ": str. 4, 6 skena niske pouzdanosti (ispod 0,75)");
                return i;
            }
            // 2394: nesigurne strane u fajlu CMR/izvozne deklaracije → isti ishod kao 2393 (bez ručne provere)
            Assert.IsFalse(Obrada.MozdaCim(I(), "Zaduzenje ID 1779 ABEU 580576-8", "S poštovanjem"));
            // nesigurna strana u fajlu bez razvrstanog pratećeg dokumenta – i dalje moguć CIM (R-L126)
            var j = I(); j.NisaPouzdanost.Add("scan_0001.pdf: str. 1 skena niske pouzdanosti (ispod 0,75)");
            Assert.IsTrue(Obrada.MozdaCim(j, "Zaduzenje ID 1779 ABEU 580576-8", ""));
            // naslov/telo koji pominju CIM – uvek moguć CIM
            Assert.IsTrue(Obrada.MozdaCim(I(), "Zaduzenje ID 1779 – CIM", ""));
        }

        // ------------------------------------------------------------------------------------------- K7) brojevi sažetka = log

        [TestMethod]
        public void K7_sazetak_predlozi_iz_istog_izvora_kao_log()
        {
            var koren = Path.Combine(Path.GetTempPath(), "cim_k7_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(koren);
            try
            {
                var dan = new DateTime(2026, 12, 4);
                DnevniSazetak.ZapisiParove(koren, dan.AddHours(1), 1, 3);
                DnevniSazetak.ZapisiParove(koren, dan.AddHours(2), 0, 8);
                var s = DnevniSazetak.Sastavi(koren, dan, "Test", "srv", "3.3.6");
                StringAssert.Contains(s, "noćna provera 8 (", "poslednja noćna provera – isti broj kao red „Noćna provera parova … predloga para 8“ u logu:\n" + s);
                Assert.IsFalse(UpisUBazu.PrikaziPredlogeBezZnaka, "K7b: predlog samo po istoj Stanica2 nije predlog");
            }
            finally { try { Directory.Delete(koren, true); } catch { } }
        }

        // ------------------------------------------------------------------------------------------- K2 / Q2) granica prema Crnoj Gori

        [TestMethod]
        public void K2_Q2_granica_Nis_Bar_preko_sinonima_GRANICA()
        {
            var s = new Sifarnici();
            void St(int id, string opis, string drz, bool gr = false) => s.Stanice.Add(new StanicaZapis { Id = id, Opis = opis, Drzava = drz, Granicna = gr });
            // kao u bazi 7.12.: 277 Prijepolje teretna (GranicniPrelaz 0), sinonimi GRANICA „BIJELO POLJE“ i „MNE“ → 277; Vrbnica gr. 802 (GranicniPrelaz 1)
            St(277, "Prijepolje teretna", "SRB"); St(795, "Prijepolje", "SRB"); St(48, "Bijelo Polje", "MNE"); St(27, "Bar", "MNE"); St(606, "Niš ranžirna", "SRB");
            St(802, "Vrbnica gr.", "SRB", true); St(382, "Šid gr.", "SRB", true);
            s.Sinonimi.Add(new SinonimZapis { Tip = "GRANICA", Tekst = "BIJELO POLJE", CiljniId = 277 });
            s.Sinonimi.Add(new SinonimZapis { Tip = "GRANICA", Tekst = "MNE", CiljniId = 277 });
            s.Sinonimi.Add(new SinonimZapis { Tip = "GRANICA", Tekst = "TOVARNIK", CiljniId = 382 });
            var pk = new Poklapanje(s.Pripremi());
            // v3.3.7 (K7, odluka 7.12.): 277 Prijepolje teretna NIJE granični prelaz – prelaz prema Crnoj Gori je Vrbnica gr. (802), u oba smera
            Assert.AreEqual(802, PosaoIzDokumenata.GranicaSrbijeIzPuta(pk, true, "Niš ranžirna – Prijepolje – Bijelo Polje – Bar")?.Id, "izlaz 2105");
            Assert.AreEqual(802, PosaoIzDokumenata.GranicaSrbijeIzPuta(pk, false, "Bar – Bijelo Polje – Prijepolje – Niš ranžirna")?.Id, "ulaz 2455 / 3496");
            Assert.IsFalse(pk.JeGranicna(277), "277 Prijepolje teretna nije granični prelaz (K7)");
            Assert.IsFalse(pk.JeGranicna(795), "Prijepolje (putnička) nije granična");
            Assert.AreEqual(382, PosaoIzDokumenata.GranicaSrbijeIzPuta(pk, true, "Šid gr. / Tovarnik")?.Id, "regresija Šid");
        }

        // ------------------------------------------------------------------------------------------- K6) referenca teretnice

        [TestMethod]
        public void K6_opsti_naslov_nije_referenca_teretnice()
        {
            Assert.IsNull(UpisUBazu.NaslovKaoReferenca("RE: Status najave"), "3374");
            Assert.IsNull(UpisUBazu.NaslovKaoReferenca("Dokumentacija"));
            Assert.IsNull(UpisUBazu.NaslovKaoReferenca("FW: CIM"));
            Assert.IsNull(UpisUBazu.NaslovKaoReferenca("Spisak kola"), "bez cifre");
            Assert.AreEqual("RE: 26G742 KP/LTE", UpisUBazu.NaslovKaoReferenca("RE: 26G742 KP/LTE"));
            Assert.AreEqual("CIT23 za voz 71234", UpisUBazu.NaslovKaoReferenca("CIT23 za voz 71234"));
        }

        // ------------------------------------------------------------------------------------------- Q4) prilog bez imena

        [TestMethod]
        public void Q4_prilog_bez_imena_po_potpisu_i_prosledjena_poruka()
        {
            byte[] Zip(string unutra)
            {
                using (var ms = new MemoryStream())
                {
                    using (var z = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Create, true))
                    using (var w = new StreamWriter(z.CreateEntry(unutra).Open())) w.Write("<x/>");
                    return ms.ToArray();
                }
            }
            var pres = new List<string>();
            var x = Raspakivanje.Raspakuj("prilog", Zip("xl/workbook.xml"), pres);
            Assert.AreEqual(1, x.Count, string.Join(";", pres));
            Assert.AreEqual(VrstaPriloga.Excel, x[0].Vrsta);
            Assert.AreEqual("prilog.xlsx", x[0].Naziv);
            Assert.AreEqual(VrstaPriloga.Word, Raspakivanje.Raspakuj("prilog", Zip("word/document.xml"), pres)[0].Vrsta);
            var pdf = Raspakivanje.Raspakuj("prilog", System.Text.Encoding.ASCII.GetBytes("%PDF-1.4 x"), pres);
            Assert.AreEqual("prilog.pdf", pdf[0].Naziv);
            // prosleđena poruka bez imena fajla (UID 2469) – pri raspakivanju naslov poruke + .eml
            var unutrasnja = new MimeKit.MimeMessage { Subject = "prekid saobraćaja" };
            unutrasnja.Body = new MimeKit.TextPart("plain") { Text = "obaveštenje" };
            var spolja = new MimeKit.BodyBuilder { TextBody = "fw" };
            spolja.Attachments.Add(new MimeKit.MessagePart { Message = unutrasnja, ContentDisposition = new MimeKit.ContentDisposition(MimeKit.ContentDisposition.Attachment) });
            var m = new MimeKit.MimeMessage { Subject = "RE: Šid 07.12.", Body = spolja.ToMessageBody() };
            CollectionAssert.AreEqual(new[] { "prekid saobraćaja.eml" }, Raspakivanje.PriloziMaila(m).Select(p => p.ime).ToArray());
        }

        // ------------------------------------------------------------------------------------------- C) phishing

        private static bool Interni(string a) => (a ?? "").EndsWith("@kprevoz.co.rs", StringComparison.OrdinalIgnoreCase);

        [TestMethod]
        public void C_phishing_1710_1976_2005_sumnjivi()
        {
            var dir = Path.Combine(Prilozi33, "phishing");
            if (!Directory.Exists(dir)) Assert.Inconclusive("nema " + dir);
            foreach (var uid in new[] { 1710, 1976, 2005 })
            {
                var m = MimeKit.MimeMessage.Load(Path.Combine(dir, "UID_" + uid + ".eml"));
                var s = ObradaPoruke.SumnjivaPoruka(m, Interni, out _, out _);
                Assert.IsNotNull(s, "UID " + uid + " nije prepoznat kao sumnjiv");
            }
        }

        [TestMethod]
        public void C_obicni_mailovi_partnera_nisu_sumnjivi()
        {
            var dir = Putanje.U(@"_ZlatniSkup\ulaz");
            if (!Directory.Exists(dir)) Assert.Inconclusive("nema zlatnog skupa");
            var lazni = new List<string>();
            var n = 0;
            var poznatiPhishing = new[] { "UID_663.eml", "UID_1124.eml", "UID_1269.eml", "UID_1710.eml", "UID_1976.eml", "UID_2005.eml", "UID_3518.eml" };   // 3.3.13 (D3, R-L441): 3518 je phishing (RFQ .xls) – mora biti SUMNJIV
            foreach (var f in Directory.GetFiles(dir, "*.eml").Where(x => !poznatiPhishing.Contains(Path.GetFileName(x), StringComparer.OrdinalIgnoreCase)))
            {
                var m = MimeKit.MimeMessage.Load(f); n++;
                var s = ObradaPoruke.SumnjivaPoruka(m, Interni, out _, out _);
                if (s != null) lazni.Add(Path.GetFileName(f) + ": " + s);
            }
            Assert.IsTrue(n >= 20, "premalo mailova: " + n);
            Assert.AreEqual(0, lazni.Count, string.Join(" | ", lazni));
        }

        /// <summary>Pregled arhive (samo čitanje) – spisak sumnjivih u CIMPROVERA_PHISH_IZLAZ; bez promenljive Inconclusive.</summary>
        [TestMethod]
        public void C_pregled_arhive_sumnjivi()
        {
            var izlaz = Environment.GetEnvironmentVariable("CIMPROVERA_PHISH_IZLAZ");
            if (string.IsNullOrEmpty(izlaz)) Assert.Inconclusive("pregled arhive se pokreće ručno (CIMPROVERA_PHISH_IZLAZ)");
            var dir = @"\\192.168.1.6\Cloude\Agenti\CimProvera\arhiva\INBOX";
            var redovi = new List<string>();
            foreach (var f in Directory.GetFiles(dir, "*.eml").Select(x => (f: x, u: int.TryParse(Path.GetFileNameWithoutExtension(x), out var u) ? u : 0)).OrderByDescending(x => x.u).Take(600))
            {
                try
                {
                    var m = MimeKit.MimeMessage.Load(f.f);
                    var s = ObradaPoruke.SumnjivaPoruka(m, Interni, out var od, out _);
                    if (s != null) redovi.Add(f.u + "\t" + od + "\t" + m.Subject + "\t" + s);
                }
                catch (Exception ex) { redovi.Add(f.u + "\tGRESKA\t" + ex.Message); }
            }
            File.WriteAllLines(izlaz, redovi);
        }

        [TestMethod]
        public void C_znaci_poruke_pojedinacno()
        {
            CollectionAssert.Contains(Radionica.IzvlacenjeDogadjaja.ZnaciPoruke("[ Kprevoz ]: Email address confirmation for priprema@kprevoz.co.rs", "", "admin@x-ph.com", false, 0, Interni),
                "naša adresa u naslovu spoljnog pošiljaoca (priprema@kprevoz.co.rs)");
            Assert.AreEqual(0, Radionica.IzvlacenjeDogadjaja.ZnaciPoruke("Re: voz 48891", "u prilogu CIM", "pera@kprevoz.co.rs", false, 0, Interni).Count, "interni pošiljalac – bez znakova");
            Assert.AreEqual(0, Radionica.IzvlacenjeDogadjaja.ZnaciPoruke("Re: CIM 279F", "please find attached", "ops@partner.it", true, 1, Interni).Count, "odgovor sa vezom i prilogom");
            Assert.AreEqual(2, Radionica.IzvlacenjeDogadjaja.ZnaciPoruke("Re: Fwd: Shipping Advice", "Kindly find attached shipping advice", "x@amandalund.info", false, 0, Interni).Count);
        }

        // ------------------------------------------------------------------------------------------- D) događaji

        [TestMethod]
        public void D2_after_arrival_i_buduci_dolazak_nisu_DOLAZAK()
        {
            var dm = new DateTimeOffset(2026, 12, 3, 14, 0, 0, TimeSpan.FromHours(1));
            var l = Radionica.IzvlacenjeDogadjaja.Izvuci("PRAHOVO 06", "Dear colleagues, ETA Subotica 03.12. 23:00. After arrival we can take over the train at 23:30.", dm, "fortrack.hu");
            Assert.IsFalse(l.Any(d => d.Tip == "DOLAZAK"), "after arrival nije DOLAZAK: " + string.Join("; ", l));
            Assert.IsTrue(l.Any(d => d.Tip == "ETA"), "ETA ostaje: " + string.Join("; ", l));
            foreach (var s in new[] { "The train will arrive at Subotica at 18:00.", "Nach Ankunft in Subotica um 18:00 übernehmen wir.", "Posle dolaska u Suboticu u 18:00 preuzimamo voz.", "Voz će stići u Šid u 18:00." })
                Assert.IsFalse(Radionica.IzvlacenjeDogadjaja.Izvuci("voz", s, dm).Any(d => d.Tip == "DOLAZAK"), s);
            // stvarni dolazak ostaje
            Assert.IsTrue(Radionica.IzvlacenjeDogadjaja.Izvuci("voz", "The train arrived at Subotica at 12:40.", dm).Any(d => d.Tip == "DOLAZAK"));
        }

        [TestMethod]
        public void D3_dolazak_bez_vremena_dobija_vreme_maila()
        {
            var dm = new DateTimeOffset(2026, 12, 3, 3, 17, 0, TimeSpan.FromHours(1));
            var d = new Radionica.Dogadjaj { Tip = "DOLAZAK", MestoTekst = "Tovarnik", Pouzdanost = 80 };
            Radionica.IzvlacenjeDogadjaja.DolazakUVremeMaila(d, dm);
            Assert.AreEqual(dm, d.Vreme);
            Assert.AreEqual(Radionica.IzvlacenjeDogadjaja.VremeMaila, d.VremeTekst);
            // sa vremenom iz rečenice ili bez mesta – ne menja se
            var d2 = new Radionica.Dogadjaj { Tip = "DOLAZAK", MestoTekst = "Tovarnik", VremeTekst = "02.12." };
            Radionica.IzvlacenjeDogadjaja.DolazakUVremeMaila(d2, dm);
            Assert.IsNull(d2.Vreme);
            var d3 = new Radionica.Dogadjaj { Tip = "ETA", MestoTekst = "Tovarnik" };
            Radionica.IzvlacenjeDogadjaja.DolazakUVremeMaila(d3, dm);
            Assert.IsNull(d3.Vreme);
            // UID 1981 tekst
            var l = Radionica.IzvlacenjeDogadjaja.Izvuci("Tovarnik", "Poštovani, naša lokomotiva je stigla u Tovarnik. Čekamo prijem za Šid.", dm, "inrail.hr");
            var dol = l.FirstOrDefault(x => x.Tip == "DOLAZAK");
            if (dol != null) Assert.AreEqual(dm, dol.Vreme, string.Join("; ", l));
        }

        [TestMethod]
        public void K5d_stanica_od_dve_reci_kao_mesto_dogadjaja()
        {
            Assert.AreEqual("Niš ranžirna", Radionica.IzvlacenjeDogadjaja.Mesto("ETD Niš ranžirna: 03.12. 20:00"));
            Assert.AreEqual("Niš ranžirna", Radionica.IzvlacenjeDogadjaja.Mesto("ETA Niš ranžirna: 07.12. 08:00"));
            Assert.AreEqual("Beograd ranžirna", Radionica.IzvlacenjeDogadjaja.Mesto("Voz je stigao u Beograd ranžirna u 10:00."));
            Assert.AreEqual("Radinac", Radionica.IzvlacenjeDogadjaja.Mesto("ETD Radinac: 01.12.2026. 02:00"));
        }

        [TestMethod]
        public void D4_dolazak_u_stanicu_van_Srbije_ima_mesto_UID_1992()
        {
            const string rec = "574663 Stamora M – Carpinis (Ferest Rail 19, empty) Arrived Carpinis 21:54/02.12.";
            Assert.AreEqual("Carpinis", Radionica.IzvlacenjeDogadjaja.Mesto(rec));
            var dm = new DateTimeOffset(2026, 12, 3, 7, 0, 0, TimeSpan.FromHours(1));
            var l = Radionica.IzvlacenjeDogadjaja.Izvuci("Handover-Takeover of the empty Busca – Carpinis train BIO", rec, dm, "pspcargo.ro");
            var d = l.FirstOrDefault(x => x.Tip == "DOLAZAK");
            Assert.IsNotNull(d, string.Join("; ", l));
            Assert.AreEqual("Carpinis", d.MestoTekst);
        }

        [TestMethod]
        public void K5b_urgent_u_naslovu_nije_OSTALO_VAZNO()
        {
            var dm = new DateTimeOffset(2026, 12, 3, 9, 0, 0, TimeSpan.FromHours(1));
            var l = Radionica.IzvlacenjeDogadjaja.Izvuci("URGENT – CIM 279F", "Please find attached the CIM documents.", dm);
            Assert.IsFalse(l.Any(d => d.Tip == "OSTALO_VAZNO" && string.IsNullOrEmpty(d.Vrednost) && d.Vreme == null && string.IsNullOrEmpty(d.MestoTekst)), string.Join("; ", l));
        }

        // ------------------------------------------------------------------------------------------- K4 / E1) nesigurna rubrika nije GREŠKA pošiljaocu

        private RezultatProvere ProveriSken(CimList c)
        {
            var u = new UlazProvere
            {
                Dokumenti = new List<Dokument> { new Dokument { Tip = TipDokumenta.Cim, Fajl = "cim.pdf", Izvor = "ocr", Strane = { 1 }, Cim = { c } } },
                RezimKp = "kp", ReferentniDatum = new DateTime(2026, 12, 3), Prag = 0.7,
            };
            return new Motor(pravila).Proveri(u);
        }

        [TestMethod]
        public void K4_E1_r7_sa_skena_ispod_90_posto_KP7_PLATILAC_samo_INTERNO()
        {
            var c = MotorTests.IspravanCim();
            c.R7 = new ListaRubrika { Status = StatusRubrike.Popunjeno, Tekst = "16 Payer lines is Видатаг Logistic", Pouzdanost = 0.78,
                Stavke = { new SifraTekst { Sifra = "16", Tekst = "Payer lines is Видатаг Logistic" } } };
            var nal = MotorTests.Svi(ProveriSken(c)).Where(n => n.Pravilo == "KP7-PLATILAC").ToList();
            Assert.IsFalse(nal.Any(n => n.Tezina == Tezina.Greska && !n.SamoInterno), string.Join(" | ", nal.Select(n => n.Tezina + " " + n.Tekst)));
            // ista r7 pročitana preko API-ja – nesigurnost OCR-a ne važi
            c.ApiRubrike.Add("7");
            var a = Provere.AnalizirajR7("Payer lines is Budamar Logistic", pravila.Kp);
            Assert.IsTrue(a.ZaSrbiju.Any(), "„Payer lines is X“ = platilac i za Srbiju: " + string.Join(" | ", a.Platioci.Select(x => x.Opseg + " = " + x.Naziv)));
        }

        // ------------------------------------------------------------------------------------------- O) napomena korisnika po pravcu

        [TestMethod]
        public void O_spajanje_para_prenosi_napomenu_korisnika()
        {
            Dictionary<string, object> Posao(int id, string n1, string n2) => new Dictionary<string, object>
            { ["ID"] = id, ["Stanica2ID"] = 10, ["NapomenaKorisnika1"] = n1, ["NapomenaKorisnika2"] = n2, ["BrojKola2"] = 5 };
            string Op(string c, object v) => Convert.ToString(v);
            // posao koji ostaje nema napomenu grupe 2 – prelazi napomena pripojenog posla
            var poruke = new List<string>();
            var plan = UpisUBazu.PlanSpajanja(Posao(1, "dolazak – zvati Peru", null), Posao(2, null, "odlazak – plombe proveriti"), 2, new HashSet<string>(), Op, poruke, new Dictionary<string, string>());
            Assert.AreEqual("odlazak – plombe proveriti", plan["NapomenaKorisnika2"]);
            Assert.IsFalse(plan.ContainsKey("NapomenaKorisnika1"), "napomena druge grupe se ne dira");
            Assert.AreEqual(0, poruke.Count);
            // obe napomene iste grupe – spojen tekst sa oznakom izvora + poruka
            plan = UpisUBazu.PlanSpajanja(Posao(1, null, "A"), Posao(2, null, "B"), 2, new HashSet<string>(), Op, poruke, new Dictionary<string, string>());
            Assert.AreEqual("A\n[iz posla 2] B", plan["NapomenaKorisnika2"]);
            Assert.AreEqual(1, poruke.Count(x => x.Contains("napomenu korisnika")));
            // pripojeni posao bez napomene – napomena koja ostaje se ne menja
            plan = UpisUBazu.PlanSpajanja(Posao(1, null, "A"), Posao(2, null, null), 2, new HashSet<string>(), Op, null, new Dictionary<string, string>());
            Assert.IsFalse(plan.ContainsKey("NapomenaKorisnika2"));
            // agent sam nikad ne piše napomenu korisnika (nije kolona posla iz dokumenata)
            Assert.IsFalse(PosaoIzDokumenata.Kolone.Any(k => k.StartsWith("NapomenaKorisnika")));
        }

        // ------------------------------------------------------------------------------------------- M) posao ažuriran posle najave

        [TestMethod]
        public void M_grupa_kolone_i_najava()
        {
            Assert.IsNull(UpisUBazu.NajavaZaKolonu("Bruto1", (null, null)), "posao bez najave – bez oznake");
            Assert.IsNull(UpisUBazu.NajavaZaKolonu("Bruto1", (null, 77)), "grupa 1 nije u najavi");
            var g1 = UpisUBazu.NajavaZaKolonu("Bruto1", (55, null));
            Assert.IsNotNull(g1);
            CollectionAssert.AreEqual(new[] { 1 }, g1.Value.grupe.ToArray());
            Assert.AreEqual("POSLE_NAJAVE: najava 55", g1.Value.napomena);
            var zaj = UpisUBazu.NajavaZaKolonu("BrojPonude", (55, 56));
            CollectionAssert.AreEqual(new[] { 1, 2 }, zaj.Value.grupe.ToArray(), "zajednička kolona – obe grupe sa najavom");
            Assert.AreEqual("POSLE_NAJAVE: najava 55, 56", zaj.Value.napomena);
            var t = UpisUBazu.PorukaPosleNajave(3000, new[] { 1 }, (55, null), new[] { "Bruto1 100 → 120 (cim.pdf)" }, 2400);
            StringAssert.Contains(t, "Posao 3000 (grupa 1) je već u najavi 55");
            StringAssert.Contains(t, "UID 2400");
            StringAssert.Contains(t, "uskladiti najavu ručno");
        }

        [TestMethod]
        public void M_nova_verzija_lista_posle_najave_oznaka_istorija_i_INTERNO()
        {
            var kon = Environment.GetEnvironmentVariable("CIMPROVERA_KONEKCIJA_TEST");
            if (string.IsNullOrEmpty(kon)) kon = Environment.GetEnvironmentVariable("CIMPROVERA_KONEKCIJA");
            if (string.IsNullOrEmpty(kon)) Assert.Inconclusive("Nema CIMPROVERA_KONEKCIJA_TEST – integracioni test se ne izvršava.");
            var voz = new Random().Next(70000, 99999).ToString();
            using (var con = UpisUBazu.Otvori(kon))
            {
                var tx = con.BeginTransaction();
                object Sk(string sql, params object[] a)
                {
                    using (var cmd = new System.Data.SqlClient.SqlCommand(sql, con, tx))
                    {
                        for (int i = 0; i + 1 < a.Length; i += 2) cmd.Parameters.AddWithValue((string)a[i], a[i + 1]);
                        var v = cmd.ExecuteScalar(); return v is DBNull ? null : v;
                    }
                }
                try
                {
                    if (Sk("SELECT COL_LENGTH('planiranje.tmpJobs', 'IzmenjenoPosleNajave1')") == null) Assert.Inconclusive("OP_929 nije pokrenut.");
                    var u = new UpisUBazu(null, null, pravila.Kp);
                    var c = new CimList
                    {
                        R1 = new Model.Strana { Status = StatusRubrike.Popunjeno, Naziv = "Test pošiljalac doo" },
                        R8 = new TekstRubrika { Status = StatusRubrike.Popunjeno, Tekst = "Train no: " + voz + "F" },
                        R16 = new Preuzimanje { Status = StatusRubrike.Popunjeno, Mesto = "Pančevo Glavna", Tekst = "Pančevo Glavna" },
                        R10 = new MestoIsporuke { Status = StatusRubrike.Popunjeno, Stanica = "Portogruaro Caorle", SifraStanice = "83 03200-3" },
                        R13 = new ListaRubrika { Status = StatusRubrike.Popunjeno, Tekst = "13.3 3212 KP, 7853 GPRAIL" },
                        R57 = new PrevozniciRubrika { Status = StatusRubrike.Popunjeno, Tekst = "3212 KP PANČEVO GLAVNA-ŠID\n7853 ŠID-DOBOVA" },
                        R7 = new ListaRubrika { Status = StatusRubrike.Popunjeno, Tekst = "7.16 Frachtzahler auf KP ist EurologSystem doo Beograd" },
                        R62 = new Identifikacija { Status = StatusRubrike.Popunjeno, Zemlja = "72", Stanica = "22001", Preduzece = "3212", Broj = new Random().Next(10000, 99999) + "-0" },
                    };
                    RezultatProvere Rez(string f)
                    {
                        var r = new RezultatProvere(); var d = new Dokument { Tip = TipDokumenta.Cim, Fajl = f, Cim = { c }, Strane = { 1 } };
                        r.Dokumenti.Add(d); r.Listovi.Add(new RezultatLista { Cim = c, Dokument = d, Oznaka = "CIM list 1" }); return r;
                    }
                    (string, byte[]) F(string ime) => (ime, System.Text.Encoding.UTF8.GetBytes(ime + " " + Guid.NewGuid()));
                    var f1 = F("cim " + voz + ".pdf");
                    var i1 = u.Upisi(new MailZaUpis { MessageId = "m1@" + voz, Naslov = "CIM", Posiljalac = "test@primer.rs", Prilozi = { f1 }, Provera = Rez(f1.Item1), Sanduce = "test", Uid = 1 }, tx);
                    Assert.AreEqual(1, i1.NovihPoslova, i1.ToString());
                    var jid = Convert.ToInt32(Sk("SELECT TOP 1 JobID FROM planiranje.tmpDokument WHERE ImeFajla = @f", "@f", f1.Item1));
                    var najava = Sk("SELECT TOP 1 ID FROM dbo.Najava ORDER BY ID DESC");
                    if (najava == null) Assert.Inconclusive("dbo.Najava je prazna.");
                    Sk("UPDATE planiranje.tmpJobs SET NajavaID2 = @n WHERE ID = @j", "@n", najava, "@j", jid);   // samo u transakciji (rollback)

                    // nova verzija lista (r14) – polje se ažurira, oznaka, istorija i INTERNO
                    c.R14 = new TekstRubrika { Status = StatusRubrike.Popunjeno, Tekst = "KP2026" };
                    c.R24 = new ListaRubrika { Status = StatusRubrike.Popunjeno, Stavke = { new SifraTekst { Sifra = "100100" } } };
                    var f2 = F("cim " + voz + " v2.pdf");
                    var i2 = u.Upisi(new MailZaUpis { MessageId = "m2@" + voz, Naslov = "CIM ispravka", Posiljalac = "test@primer.rs", Prilozi = { f2 }, Provera = Rez(f2.Item1), Sanduce = "test", Uid = 2 }, tx);
                    var promenjeno = Sk("SELECT TOP 1 Kolona FROM planiranje.tmpJobsIstorija WHERE JobID = @j AND Razlog = 'NOVA_VERZIJA_CIM' ORDER BY ID DESC", "@j", jid);
                    Assert.IsNotNull(promenjeno, "ažuriranje ostaje (nova verzija lista menja posao u najavi): " + i2 + " | " + string.Join(" | ", i2.Interno) + " | " + string.Join(" | ", i2.Napomene));
                    Assert.IsNotNull(Sk("SELECT IzmenjenoPosleNajave2 FROM planiranje.tmpJobs WHERE ID = @j", "@j", jid), "oznaka grupe 2 (odlazak)");
                    Assert.IsNull(Sk("SELECT IzmenjenoPosleNajave1 FROM planiranje.tmpJobs WHERE ID = @j", "@j", jid), "grupa 1 nije u najavi");
                    Assert.IsNotNull(Sk("SELECT TOP 1 ID FROM planiranje.tmpJobsIstorija WHERE JobID = @j AND Kolona = @k AND Napomena LIKE 'POSLE_NAJAVE: najava %'", "@j", jid, "@k", promenjeno));
                    Assert.AreEqual(1, i2.Interno.Count(x => x.Contains("je već u najavi")), string.Join(" | ", i2.Interno));
                    CollectionAssert.Contains(i2.PosleNajave, jid);

                    // isti dokument bez izmena – nema poruke
                    var i3 = u.Upisi(new MailZaUpis { MessageId = "m3@" + voz, Naslov = "CIM ponovo", Posiljalac = "test@primer.rs", Prilozi = { f2 }, Provera = Rez(f2.Item1), Sanduce = "test", Uid = 3 }, tx);
                    Assert.AreEqual(0, i3.Interno.Count(x => x.Contains("je već u najavi")), string.Join(" | ", i3.Interno));
                    Assert.AreEqual(0, i3.PosleNajave.Count);
                }
                finally { tx.Rollback(); }
            }
        }

        internal static string Repo()
        {
            var d = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (d != null && !File.Exists(Path.Combine(d.FullName, "CLAUDE.md"))) d = d.Parent;
            return d?.FullName ?? throw new InvalidOperationException("repo nije nađen");
        }
    }
}
