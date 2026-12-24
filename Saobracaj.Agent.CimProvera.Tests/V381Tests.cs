using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MimeKit;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Agent.CimProvera.Mail;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Agent.CimProvera.Pravila;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.8.1 – N61–N66, paralelni OCR strana, merenje uslova za Live, prekidač Live.</summary>
    [TestClass]
    public class V381Tests
    {
        // ---------- N64 / A1: paralelni OCR strana ----------

        private static List<Rec> LazniOcr(byte[] slika, int dpi, out string nap, out int ugao)
        {
            nap = "n" + slika[0]; ugao = 90 * (slika[0] % 4);
            Thread.Sleep(15 + slika[0] * 7 % 30);
            if (slika[0] == 7) throw new InvalidOperationException("pad");
            return new List<Rec> { new Rec { T = "s" + slika[0] + "@" + dpi, X0 = slika[0] } };
        }

        [TestMethod, TestCategory("V381")]
        public void N64_glavni_tok_dobija_isti_rezultat_istih_bajtova_a_dve_niti_ne_rade_istu_stranu()
        {
            for (var krug = 0; krug < 5; krug++)
            {
                var citano = new List<int>(); var niti = new HashSet<int>();
                List<Rec> Ocr(byte[] b, int dpi, out string n, out int u) { lock (citano) { citano.Add(b[0]); niti.Add(Thread.CurrentThread.ManagedThreadId); } return LazniOcr(b, dpi, out n, out u); }
                void Rad(PredOcr p, int s, PredOcr.Citanje c) => p.Uradi(new[] { (byte)s }, 300, c);
                using (var p = new PredOcr(20, Rad, Ocr, () => (Rad, Ocr, null), () => false).Pokreni())
                    for (var s = 1; s <= 20; s++)
                    {
                        p.NaStrani(s);
                        var ima = p.Uzmi(new[] { (byte)s }, 300, out var reci, out var nap, out var ugao);
                        if (!ima) { if (s != 7) reci = Ocr(new[] { (byte)s }, 300, out nap, out ugao); else continue; }
                        Assert.AreEqual("s" + s + "@300", reci.Single().T);
                        Assert.AreEqual("n" + s, nap); Assert.AreEqual(90 * (s % 4), ugao);
                        // drugi dpi ili drugi bajtovi nikad ne daju tuđ rezultat
                        Assert.IsFalse(p.Uzmi(new[] { (byte)s }, 110, out _, out _, out _));
                    }
                CollectionAssert.AreEquivalent(citano.Distinct().ToList(), citano, "nijedna strana se ne čita dvaput");
                Assert.AreEqual(2, niti.Count, "dva radnika");
            }
        }

        [TestMethod, TestCategory("V381")]
        public void N64_pad_pomocne_niti_ili_istekao_rok_vracaju_citanje_redom()
        {
            void Rad(PredOcr p, int s, PredOcr.Citanje c) => p.Uradi(new[] { (byte)s }, 300, c);
            using (var p = new PredOcr(5, Rad, LazniOcr, () => throw new IOException("nema mašine"), () => true).Pokreni())
                for (var s = 1; s <= 5; s++) { p.NaStrani(s); Assert.IsFalse(p.Uzmi(new[] { (byte)s }, 300, out _, out _, out _)); }
        }

        [TestMethod, TestCategory("V381")]
        public void N64_kopija_reci_izmena_koordinata_ne_menja_rezultat()
        {
            var r = new Rec { T = "a", X0 = 0.1, Font = "F", Pouzdanost = 0.5 };
            var k = r.Kopija(); k.X0 = 5;
            Assert.AreEqual(0.1, r.X0); Assert.AreEqual("F", k.Font); Assert.AreEqual(0.5, k.Pouzdanost);
        }

        [TestMethod, TestCategory("V381")]
        public void A1_sken_preko_20_Mpx_na_200_dpi_ostalo_isti_bajtovi()
        {
            using (var ms = new MemoryStream())
            {
                using (var b = new System.Drawing.Bitmap(4120, 5905, System.Drawing.Imaging.PixelFormat.Format24bppRgb)) b.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                var slika = ms.ToArray(); var dpi = 500;
                var mala = PdfStrane.SvediVeliku(slika, 4120, 5905, ref dpi);
                Assert.AreEqual(200, dpi);
                using (var i = System.Drawing.Image.FromStream(new MemoryStream(mala))) { Assert.AreEqual(1648, i.Width); Assert.AreEqual(2362, i.Height); }
                dpi = 300; Assert.AreSame(slika, PdfStrane.SvediVeliku(slika, 2480, 3508, ref dpi)); Assert.AreEqual(300, dpi);
                dpi = 200; Assert.AreSame(slika, PdfStrane.SvediVeliku(slika, 4120, 5905, ref dpi), "već 200 dpi");
            }
        }

        /// <summary>
        /// R6: pravi sken (CIMPROVERA_PRED_OCR_PDF) – 1 i 2 radnika daju potpuno iste strane; vreme u izlazu testa. Bez promenljive – preskočen.
        /// </summary>
        [TestMethod, TestCategory("V381")]
        public void N64_pravi_sken_paralelno_isto_kao_redom()
        {
            var pdf = Environment.GetEnvironmentVariable("CIMPROVERA_PRED_OCR_PDF");
            if (string.IsNullOrEmpty(pdf) || !File.Exists(pdf)) Assert.Inconclusive("nema CIMPROVERA_PRED_OCR_PDF");
            var cfg = RegresijaTests.Cfg(Path.Combine(Path.GetTempPath(), "CimProveraTest", "stanje"));
            string Citaj(int radnika)
            {
                var kes = Path.Combine(Path.GetTempPath(), "predocr_" + Guid.NewGuid().ToString("N"));
                var pre = PdfStrane.OcrRadnika; PdfStrane.OcrRadnika = radnika;
                try
                {
                    using (var o = new Ocr(cfg.TessdataFolder, cfg.OcrJezici, cfg.OcrMinPouzdanostReci, cfg.OcrDodatniJezici) { KesFolder = kes })
                    {
                        var sw = Stopwatch.StartNew();
                        var str = PdfStrane.Procitaj(File.ReadAllBytes(pdf), o);
                        Console.WriteLine(radnika + " radnik(a): " + sw.Elapsed.TotalSeconds.ToString("0.0") + " s, strana " + str.Count + ", memorija " + Process.GetCurrentProcess().PrivateMemorySize64 / 1048576 + " MB");
                        return Newtonsoft.Json.JsonConvert.SerializeObject(str);
                    }
                }
                finally { PdfStrane.OcrRadnika = pre; try { Directory.Delete(kes, true); } catch { } }
            }
            var dva = Citaj(2);
            Assert.AreEqual(Citaj(1), dva);
        }

        /// <summary>N64: pomoćna nit posle strana tekućeg priloga čita sledeći; glavni tok ga preuzima gotovog, a nijedna slika se ne čita dvaput.</summary>
        [TestMethod, TestCategory("V381")]
        public void N64_sledeci_prilog_se_cita_unapred_i_preuzima()
        {
            var procitano = new System.Collections.Concurrent.ConcurrentDictionary<string, int>();
            List<Rec> Racun(byte[] b, int dpi, out string n, out int u) { n = ""; u = 0; procitano.AddOrUpdate(System.Text.Encoding.ASCII.GetString(b), 1, (k, v) => v + 1); System.Threading.Thread.Sleep(5); return new List<Rec> { new Rec { T = "x" } }; }
            byte[] Slika(string pr, int s) => System.Text.Encoding.ASCII.GetBytes(pr + s);
            PredOcr.Strana Rad(string pr) => (p, s, ocr) => p.Uradi(Slika(pr, s), 300, ocr);
            using (var p = new PredOcr(3, Rad("A"), Racun, () => (Rad("A"), Racun, null), () => false, null, "A",
                poznati => new[] { "A", "B", "C" }.Where(x => !poznati.Contains(x)).Select(x => new PredOcr.Prilog { Id = x, Poslednja = 4, Rad = Rad(x) }).FirstOrDefault()).Pokreni())
            {
                for (var s = 1; s <= 3; s++) p.NaStrani(s);
                p.Zavrsi();
                Assert.IsNull(p.TekuciId);
                Assert.IsTrue(System.Threading.SpinWait.SpinUntil(() => procitano.Count(k => k.Key[0] != 'A') == 8, 5000), "oba naredna priloga pročitana dok glavni tok ne radi OCR");
                p.Nastavi("B", 4, Rad("B"));
                for (var s = 1; s <= 4; s++) { p.NaStrani(s); Assert.IsTrue(p.Uzmi(Slika("B", s), 300, out _, out _, out _), "B" + s); }
            }
            Assert.IsTrue(procitano.Values.All(v => v == 1), string.Join(",", procitano.Select(k => k.Key + "=" + k.Value)));
        }

        /// <summary>N64: tri prava skena u jednom „mailu“ – isto sa 1 i 2 radnika (CIMPROVERA_PRED_OCR_PDFS, razdvojeno sa |).</summary>
        [TestMethod, TestCategory("V381")]
        public void N64_pravi_mail_vise_skenova_isto_kao_redom()
        {
            var pdf = (Environment.GetEnvironmentVariable("CIMPROVERA_PRED_OCR_PDFS") ?? "").Split('|').Where(File.Exists).Select(File.ReadAllBytes).ToList();
            if (pdf.Count < 2) Assert.Inconclusive("nema CIMPROVERA_PRED_OCR_PDFS");
            var cfg = RegresijaTests.Cfg(Path.Combine(Path.GetTempPath(), "CimProveraTest", "stanje"));
            string Citaj(int radnika)
            {
                var kes = Path.Combine(Path.GetTempPath(), "predocr_" + Guid.NewGuid().ToString("N"));
                var pre = PdfStrane.OcrRadnika; PdfStrane.OcrRadnika = radnika;
                try
                {
                    using (var o = new Ocr(cfg.TessdataFolder, cfg.OcrJezici, cfg.OcrMinPouzdanostReci, cfg.OcrDodatniJezici) { KesFolder = kes })
                    {
                        var sw = Stopwatch.StartNew();
                        var l = pdf.Select(b => (Saobracaj.Agent.CimProvera.Prilozi.Prilog.Sha256(b), b)).ToList();
                        o.SledeciPdf = () => l;
                        var str = pdf.Select(b => { var x = PdfStrane.Procitaj(b, o); if (radnika > 1) System.Threading.Thread.Sleep(int.Parse(Environment.GetEnvironmentVariable("CIMPROVERA_PRED_OCR_CEKAJ") ?? "0") * 1000); return x; }).ToList();
                        var opis = o.KrajMaila();
                        Console.WriteLine(radnika + " radnik(a): " + sw.Elapsed.TotalSeconds.ToString("0.0") + " s; " + opis + "; " + string.Join(" | ", str.SelectMany(x => x).Select(x => x.Broj + ": " + x.Reci.Count + " reči, " + x.Ugao + "°, " + x.Napomena)));
                        if (radnika > 1) Assert.IsNotNull(opis, "pomoćna nit nije pročitala ništa unapred");
                        return Newtonsoft.Json.JsonConvert.SerializeObject(str);
                    }
                }
                finally { PdfStrane.OcrRadnika = pre; try { Directory.Delete(kes, true); } catch { } }
            }
            var dva = Citaj(2);
            Assert.AreEqual(Citaj(1), dva);
        }

        // ---------- N61 / B1: neto kola nije tara ----------

        private const string WagenlisteKragujevac2 = "Nr.   Wagen   Axles   Bezeichnung des Gutes - Description of the good   Masse Ladung   Besonderheiten\n12   RID   Tara (Wg)   Brutto (Wg)\n"
            + "11   338739998197   4   Lastgrenze: 0.0   Länge (dm): 199\ndi   di   per la cost...: 730210, Tare: Okg , Net: 23048kg;\n23048.0 | 23800.0 | 46848.0\n"
            + "12   338739429409   4   Lastgrenze: 0.0   Lange (dm): 199\nRotaie   di   di   per la cost...: 730210, Tare: Okg , Net: 23048kg;\n23048.0 | 23780.0 | 46828.0\n316096   284040   600136";

        [TestMethod, TestCategory("V381")]
        public void N61_wagenliste_5812_mase_iz_kolona_neto_iz_opisa_nije_tara()
        {
            var r = TabelaKola.Procitaj(WagenlisteKragujevac2);
            CollectionAssert.AreEqual(new double?[] { 23048, 23048 }, r.Kola.Select(k => k.NetoKg).ToArray());
            CollectionAssert.AreEqual(new double?[] { 23800, 23780 }, r.Kola.Select(k => k.TaraKg).ToArray());
            CollectionAssert.AreEqual(new double?[] { 46848, 46828 }, r.Kola.Select(k => k.BrutoKg).ToArray());
        }

        [TestMethod, TestCategory("V381")]
        public void N61_wagenliste_madzari_nesigurna_cifra_u_opisu_ne_kvari_red()
        {
            // 26IT5CY03IZ29078A0.pdf str. 15: „Net: 3734j3kg,“ – mase iz reda ispod
            var r = TabelaKola.Procitaj("No   Wagon   Mass goods   Tara (Wg)   Brutto (Wg)\n338739450736   Lastgrenze: 56.5   199\nferro o   acciaio, per la cost.   730210, Tare: Okg   Net: 37338kg;\n37338.0   23260.0   60598.0\n"
                + "338739026247   Last   1\ndi ghisa, di ferro o   acciaio, per la cost.   730210, Tare: Okg   Net: 3734j3kg,\n37343.0   23970.0 61313.0\n74681   47230   121911");
            CollectionAssert.AreEqual(new double?[] { 37338, 37343 }, r.Kola.Select(k => k.NetoKg).ToArray());
            CollectionAssert.AreEqual(new double?[] { 23260, 23970 }, r.Kola.Select(k => k.TaraKg).ToArray());
            Assert.IsTrue(r.Zatvorena, r.Opis);
        }

        [TestMethod, TestCategory("V381")]
        public void N61_samo_neto_iz_opisa_tara_ostaje_prazna()
        {
            var r = TabelaKola.Procitaj("338739361032   4\n730210, Tare: 0kg , Net: 29634kg;\n338739450793   4\n730210, Tare: 0kg , Net: 29634kg;");
            Assert.IsTrue(r.Kola.Count == 2 && r.Kola.All(k => k.NetoKg == 29634 && k.TaraKg == null && k.BrutoKg == null));
        }

        [TestMethod, TestCategory("V381")]
        public void N61_spisak_samo_sa_tarom_praznih_kola_ostaje_tara()
        {
            var r = TabelaKola.Procitaj("Wagen Tara\n338739361032 22660\n338739450793 23200\nUkupno 45860");
            Assert.IsTrue(r.Kola.Count == 2 && r.Kola.All(k => k.TaraKg > 22000 && k.NetoKg == null));
        }

        private static List<Dokument> ListISpisak(string r25, params double[] tare)
        {
            var s = new SpisakKola { TaraKg = tare.Sum(), UkupnoTaraKg = tare.Sum() };
            foreach (var t in tare) s.Kola.Add(new KolaNaSpisku { Broj = "33873936103" + s.Kola.Count, TaraKg = t });
            return new List<Dokument>
            {
                new Dokument { Tip = TipDokumenta.Cim, Cim = { new CimList { R25 = CimParser.MasaIzTeksta(r25, 1) } } },
                new Dokument { Tip = TipDokumenta.SpisakKola, Spisak = { s } },
            };
        }

        [TestMethod, TestCategory("V381")]
        public void N61_zbir_kolone_jednak_netu_r25_je_neto()
        {
            var d = ListISpisak("Net (kg): 46096\nGross (kg): 93676", 23048, 23048);
            Assert.AreEqual(1, Obrada.NetoUKoloniTare(d).Count);
            var s = d[1].Spisak[0];
            Assert.IsTrue(s.Kola.All(k => k.NetoKg == 23048 && k.TaraKg == null)); Assert.AreEqual(46096d, s.NetoKg); Assert.IsNull(s.TaraKg); Assert.IsNull(s.UkupnoTaraKg); Assert.AreEqual(46096d, s.UkupnoNetoKg);
            // zbir = tara iz r25 → ostaje tara; zbir nije nijedna masa → ostaje
            Assert.AreEqual(0, Obrada.NetoUKoloniTare(ListISpisak("Net (kg): 90000\nGross (kg): 136096", 23048, 23048)).Count);
            Assert.AreEqual(0, Obrada.NetoUKoloniTare(ListISpisak("Net (kg): 50000\nGross (kg): 93676", 23048, 23048)).Count);
        }

        // ---------- N66 / A8: dopuna sa primerka ----------

        [TestMethod, TestCategory("V381")]
        public void N66_r16_sa_primerka_samo_stanica_i_samo_sa_sigurnog_primerka()
        {
            CimList L(string r16, double p) { var c = new CimList(); c.R16.Tekst = r16; c.R16.Status = r16.Length > 0 ? StatusRubrike.Popunjeno : StatusRubrike.Prazno; c.R16.Pouzdanost = p; return c; }
            var prvi = L("", 0.3);
            Assert.AreEqual(0, LokalniCitac.DopuniSaPrimerka(prvi, L("by barge from Bratislava to Prahovo, POD Prahovo", 0.95)).Count);
            Assert.AreEqual(0, LokalniCitac.DopuniSaPrimerka(prvi, L("Bratislava Pálenisko", 0.85), null, false).Count, "nije sigurno isti list");
            Assert.AreEqual(0, LokalniCitac.DopuniSaPrimerka(prvi, L("Mustermann", 0.85), t => false).Count, "nije stanica iz šifarnika");
            CollectionAssert.AreEqual(new[] { "16" }, LokalniCitac.DopuniSaPrimerka(prvi, L("Bratislava Pálenisko", 0.85), t => true));
            Assert.AreEqual("Bratislava Pálenisko", prvi.R16.Tekst);
            Assert.IsFalse(LokalniCitac.OpisPuta("Novi Sad ranžirna")); Assert.IsFalse(LokalniCitac.OpisPuta("Podgorica"));
        }

        // ---------- C1 / C2.4: uslovi za Live i „novi poslovi“ ----------

        private static Merenje.Podaci PodaciLive(DateTime ispravka, bool rucno, bool vezan)
        {
            var p = new Merenje.Podaci(); var nov = new DateTime(2026, 12, 24, 10, 0, 0); var star = new DateTime(2026, 12, 1);
            p.Poslovi.Add(new Merenje.Posao { Id = 1, Kreirano = star }); p.Poslovi.Add(new Merenje.Posao { Id = 2, Kreirano = nov });
            for (var i = 0; i < 10; i++) { p.Polja.Add(new Merenje.Polje { JobId = 1, Kolona = "K" + i, Rucno = true }); p.Polja.Add(new Merenje.Polje { JobId = 2, Kolona = "K" + i, Rucno = rucno && i == 0 }); }
            p.Istorija.Add(new Merenje.Istorija { JobId = 1, Razlog = "ISPRAVKA", Napomena = "Ispravka 3.8.1", Vreme = ispravka });
            for (var i = 0; i < 10; i++) { p.Dogadjaji.Add(new Merenje.Dogadjaj { JobId = i < 8 ? 1 : (int?)null, Tip = "ETA", Kreirano = star }); p.Dogadjaji.Add(new Merenje.Dogadjaj { JobId = vezan || i < 5 ? 2 : (int?)null, Tip = "ETA", Kreirano = nov }); }
            return p;
        }
        private static MerenjePokazatelj Zlatni(int lazne) => new MerenjePokazatelj { Oznaka = "M11" }.V("lažne greške (nalaz koji ne sme da postoji, a postoji)", lazne, null);

        [TestMethod, TestCategory("V381")]
        public void C1_live_ispunjeno_tek_posle_14_punih_dana_i_svih_uslova()
        {
            var bez = new List<Merenje.Mail> { new Merenje.Mail { Dan = "2026-12-24", Kljuc = "INBOX/1", O = new Newtonsoft.Json.Linq.JObject() } }; var isp = new DateTime(2026, 12, 24, 1, 0, 0);
            string Red(Merenje.Podaci p, List<Merenje.Mail> m, MerenjePokazatelj z, DateTime d) => Merenje.Live(p, m, z, d).Primeri.Single();
            Assert.AreEqual("Live: ispunjeno", Red(PodaciLive(isp, false, true), bez, Zlatni(0), new DateTime(2027, 1, 8)));
            StringAssert.Contains(Red(PodaciLive(isp, false, true), bez, Zlatni(0), new DateTime(2027, 1, 7)), "(a) SQL ispravke 13 od 14 dana");
            var r = Red(PodaciLive(isp, true, false), null, null, new DateTime(2027, 1, 8));
            foreach (var x in new[] { "(b) ručne izmene 10.0 %", "(c) M6 ceo period 65.0 %, novi 50.0 %", "(d) M7 nema podataka", "(e) lažne greške nema podataka" }) StringAssert.Contains(r, x);
            Assert.IsFalse(r.Contains("(a)"));
            StringAssert.Contains(Red(PodaciLive(isp, false, true), bez, Zlatni(1), new DateTime(2027, 1, 8)), "(e) lažne greške 1");
        }

        [TestMethod, TestCategory("V381")]
        public void C1_tabela_po_danu_od_16_12_i_blok_u_sazetku()
        {
            var l = Merenje.Live(PodaciLive(new DateTime(2026, 12, 24, 1, 0, 0), true, true), new List<Merenje.Mail>(), Zlatni(0), new DateTime(2026, 12, 25));
            Assert.AreEqual(10, l.Tabela.Count); Assert.AreEqual("16.12.", l.Tabela[0][0]);
            CollectionAssert.AreEqual(new[] { "24.12.", "1", "10.0 %", "0", "100.0 %", "0", "ne" }, l.Tabela.Single(x => x[0] == "24.12."));
            var r = new RezultatMerenja { Juce = "2026-12-24" }; r.Pokazatelji.Add(l);
            var t = Merenje.TekstTacnost(r);
            StringAssert.Contains(t, "USLOVI ZA LIVE (po danu)"); StringAssert.Contains(t, "Live: nije – (a)");
        }

        [TestMethod, TestCategory("V381")]
        public void C24_novi_poslovi_posebno_od_celog_perioda()
        {
            var p = PodaciLive(new DateTime(2026, 12, 24), true, false); var juce = new DateTime(2026, 12, 23);
            var r = Merenje.SaNovim(Merenje.IzBaze(p, juce), Merenje.IzBaze(p, juce, Merenje.NoviOd));
            var m6 = r.Single(x => x.Oznaka == "M6").Vrednosti.Single(v => v.Naziv == "vezani (%)");
            Assert.AreEqual(65d, m6.OdPocetka); Assert.AreEqual(50d, m6.Novi);
            var m1 = r.Single(x => x.Oznaka == "M1").Vrednosti.Single(v => v.Naziv == "ručno izmenjeno (% upisanih)");
            Assert.AreEqual(55d, m1.OdPocetka); Assert.AreEqual(10d, m1.Novi);
            // 23.12. pre 04:14 nije „novi“, tačno 04:14 jeste
            Assert.AreEqual(new DateTime(2026, 12, 23, 4, 14, 0), Merenje.NoviOd);
        }

        // ---------- C2: prekidač Live – kome ide koja poruka, u oba režima (na suvo, bez SMTP-a) ----------

        private static AgentConfig CfgLive(string rezim, string odobreni, string kopija)
        {
            var k = AgentConfig.Ucitaj(new System.Collections.Specialized.NameValueCollection
            {
                ["CitajSanduce"] = "agenti@kprevoz.co.rs", ["TestPrimalac"] = "agenti@kprevoz.co.rs", ["InterniDomeni"] = "kprevoz.co.rs", ["Rezim"] = rezim,
                ["OdobreniPosiljaoci"] = odobreni, ["KopijaNa"] = kopija, ["RezultatiFolder"] = "",
            });
            k.StanjeFolder = Path.Combine(Path.GetTempPath(), "v381_" + Guid.NewGuid().ToString("N"));
            k.RezultatiFolder = "";
            return k;
        }

        /// <summary>Šalje svaku vrstu poruke kroz ObradaPoruke i Slanje.Posalji (prekidač uključen, lažni transport); vraća vrsta → stvarni primaoci.</summary>
        private static SortedDictionary<string, string> PosaljiSveVrste(AgentConfig cfg)
        {
            var rez = new SortedDictionary<string, string>();
            var t = Slanje.Transport; var sp = Slanje.SamoPriprema; var fa = Prekidac.FolderAgenta; var z = Slanje.ZapisZastite; var dn = Slanje.Dnevnik; var zs = Slanje.ZapisSlanja;
            var poslato = new List<MimeMessage>();
            var prazan = Path.Combine(Path.GetTempPath(), "v381_agent_" + Guid.NewGuid().ToString("N"));
            Slanje.Transport = (c, x) => poslato.Add(x); Slanje.SamoPriprema = false; Prekidac.FolderAgenta = () => prazan; Slanje.ZapisZastite = x => { }; Slanje.Dnevnik = null; Slanje.ZapisSlanja = null;
            try
            {
                var m = new MimeMessage { Subject = "CIM 4050", MessageId = "x@firma.de" };
                m.From.Add(MailboxAddress.Parse("posiljalac@firma.de")); m.To.Add(MailboxAddress.Parse("agenti@kprevoz.co.rs"));
                m.Cc.Add(MailboxAddress.Parse("disp@kprevoz.co.rs")); m.Cc.Add(MailboxAddress.Parse("drugi@neodobren.com"));
                var put = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "pravila", "cim_validation_rules.json");
                var pravila = PravilaSkup.IzTeksta(File.ReadAllText(put), put);
                RezultatProvere Rez()
                {
                    var c = MotorTests.IspravanCim(); c.R62.Broj = "";
                    var x = new Motor(pravila).Proveri(new UlazProvere { Dokumenti = new List<Dokument> { new Dokument { Tip = TipDokumenta.Cim, Fajl = "cim.pdf", Izvor = "tekst", Strane = { 1 }, Cim = { c } } }, RezimKp = "kp", ReferentniDatum = new DateTime(2026, 12, 23), Prag = 0.7 });
                    x.Cit7 = new List<Cit7Rezultat>();
                    return x;
                }
                var o = new ObradaPoruke(cfg, new Log(null) { Tiho = true }, null, pravila, new Stanje(), false);
                void Zovi(string vrsta, string metoda, params object[] a)
                {
                    poslato.Clear();
                    var mi = typeof(ObradaPoruke).GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Single(x => x.Name == metoda && x.GetParameters().Length == a.Length && x.GetParameters().Zip(a, (q, b) => q.ParameterType.IsInstanceOfType(b)).All(q => q));
                    mi.Invoke(o, a);
                    rez[vrsta] = poslato.Count == 0 ? "(ne šalje se)" : string.Join(" | ", poslato.Select(x => "To: " + string.Join(", ", x.To.Mailboxes.Select(y => y.Address)) + (x.Cc.Count > 0 ? "; Cc: " + string.Join(", ", x.Cc.Mailboxes.Select(y => y.Address)) : "")));
                }
                Zovi("1 izveštaj pošiljaocu", "PosaljiIzvestaj", m, Rez(), false, false, new List<string>(), true);
                Zovi("2 puna interna kopija izveštaja", "PosaljiInterno", m, Rez(), false, new List<string>());
                Zovi("3 interni izveštaj (KP list, ručna provera)", "PosaljiInterniIzvestaj", m, Rez(), new List<string>(), Izvestaj.RazlogKp);
                Zovi("4 interni izveštaj o CIT 7", "PosaljiCit7", m, Rez());
                Zovi("5 INTERNO – ručna provera", "PosaljiInternoRucnaProvera", m, new Ishod { Neprepoznati = { "CIM 4050.pdf" } }, false);
                var iu = new Saobracaj.Agent.CimProvera.Baza.IshodUpisa { IzmenjenihPoslova = 1 }; iu.Promene.Add("posao 1: Tara1 1 → 2");
                Zovi("6 INTERNO – ažuriran posao", "PosaljiInternoAzurirano", m, iu);
                return rez;
            }
            finally { Slanje.Transport = t; Slanje.SamoPriprema = sp; Prekidac.FolderAgenta = fa; Slanje.ZapisZastite = z; Slanje.Dnevnik = dn; Slanje.ZapisSlanja = zs; }
        }

        [TestMethod, TestCategory("V381")]
        public void C2_Test_sve_vrste_poruka_samo_na_agenti()
        {
            var test = PosaljiSveVrste(CfgLive("Test", "firma.de", ""));
            foreach (var x in test) Console.WriteLine("TEST  " + x.Key + " → " + x.Value);
            Assert.AreEqual(6, test.Count);
            foreach (var x in test) Assert.AreEqual("To: agenti@kprevoz.co.rs", x.Value, x.Key);
        }

        [TestMethod, TestCategory("V381")]
        public void C2_Live_INTERNO_na_priprema_izvestaj_odobrenom_posiljaocu()
        {
            // KopijaNa prazno kao u config-u servera
            var live = PosaljiSveVrste(CfgLive("Live", "@firma.de", ""));
            foreach (var x in live) Console.WriteLine("LIVE  " + x.Key + " → " + x.Value);
            Assert.AreEqual("To: posiljalac@firma.de; Cc: disp@kprevoz.co.rs", live["1 izveštaj pošiljaocu"], "neodobren domen se uklanja");
            foreach (var x in live.Where(x => x.Key[0] != '1')) Assert.AreEqual("To: priprema@kprevoz.co.rs", x.Value, x.Key);
        }

        [TestMethod, TestCategory("V381")]
        public void C2_Live_bez_odobrenog_spiska_ne_salje_nista_a_App_config_je_Test()
        {
            foreach (var x in PosaljiSveVrste(CfgLive("Live", "", ""))) Assert.AreEqual("(ne šalje se)", x.Value, x.Key);
            // interni primaoci nikad van našeg domena, ni kada je u config-u pogrešna adresa; sanduče agenta se ne ponavlja
            var c = CfgLive("Live", "firma.de", "neko@gmail.com"); c.UpozorenjaNa = "agenti@kprevoz.co.rs";
            CollectionAssert.AreEqual(new[] { "priprema@kprevoz.co.rs" }, c.PrimaociInterno());
        }

        // ---------- B6 / M6: oznaka serije voza u naslovu (SURC015) ----------

        [TestMethod, TestCategory("V381")]
        public void B6_oznaka_serije_iz_naslova_samo_kada_je_jedina()
        {
            string O(string n) => Saobracaj.Agent.CimProvera.Baza.CekajuciDogadjajiNiti.OznakaSerije(n);
            Assert.AreEqual("SURC015", O("RE: Aviso next Surcin Train (SURC015)"));
            Assert.AreEqual("SURC015", O("RE: UPDATE / Gdynia Port - Surcin (Serbia) loaded train SURC 015"));
            Assert.AreEqual("SURC016", O("AW: Gdynia Port - Surcin (Serbia) loaded train (SURC016) - Missing Customs Documents"));
            // dva voza u naslovu – ne vezuje se
            Assert.AreEqual("", O("RE: Aviso next Surcin Train (SURC 016) + empty train S15"));
            Assert.AreEqual("", O("SURC015 / SURC016"));
            // opšte reči, godina, datum, dužina, ID najave i oznake šatla nisu serija
            foreach (var n in new[] { "Train 279", "Surcin 558m", "Zahtev za NT ID 1629 - PAPIR", "Dokumentacija za predaju ID 1675 Surčin - Subotica gr", "AVISO DBCRO - KP 11/12.12.2026",
                                      "HER-SAD 92 / SAD-HER 93", "Najava voza 48080", "VAGON 123", "CDC V 30/2026 - CIM 6, Bor teretna", "" })
                Assert.AreEqual("", O(n), n);
        }

        [TestMethod, TestCategory("V381")]
        public void B6_cekajuci_dogadjaji_serije_idu_uz_posao_kasnijeg_maila_iste_serije()
        {
            var t0 = new DateTime(2026, 11, 30, 9, 0, 0);
            Saobracaj.Agent.CimProvera.Baza.CekajuciDogadjajiNiti C(string naslov) => new Saobracaj.Agent.CimProvera.Baza.CekajuciDogadjajiNiti
            { Ids = { 1 }, Nit = Saobracaj.Agent.CimProvera.Baza.UpisUBazu.NaslovNiti(naslov), Primljeno = t0, Izvor = "Agent", Oznaka = Saobracaj.Agent.CimProvera.Baza.CekajuciDogadjajiNiti.OznakaSerije(naslov) };
            var l = new[] { C("RE: UPDATE / Gdynia Port - Surcin (Serbia) loaded train SURC 015"), C("Aviso next Surcin Train (SURC017)") };
            List<Saobracaj.Agent.CimProvera.Baza.CekajuciDogadjajiNiti> Iz(string naslov, int dana) => Saobracaj.Agent.CimProvera.Baza.CekajuciDogadjajiNiti.IzNiti(l,
                Saobracaj.Agent.CimProvera.Baza.UpisUBazu.NaslovNiti(naslov), "y@x", null, t0.AddDays(dana), "Agent", null, Saobracaj.Agent.CimProvera.Baza.CekajuciDogadjajiNiti.OznakaSerije(naslov));
            Assert.AreSame(l[0], Iz("RE: Aviso next Surcin Train (SURC015)", 4).Single());
            Assert.AreEqual(0, Iz("RE: Aviso next Surcin Train (SURC015)", 20).Count, "van 14 dana");
            Assert.AreEqual(0, Iz("Zahtev za NT ID 1629 - PAPIR", 1).Count);
        }

        // ---------- R-L657: zastoj posle pada nativnog OCR-a (UID 4552) i nalazi pregleda koda ----------

        [TestMethod, TestCategory("V381"), Timeout(30000)]
        public void R_L657_pad_OCR_a_otpusta_bravu_i_nestala_pomocna_nit_ne_zaustavlja_tok()
        {
            const System.Reflection.BindingFlags bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            using (var o = new Ocr("tessdata", "eng"))
            {
                var brava = typeof(Ocr).GetField("sync", bf).GetValue(o);
                // kao posle pada: lock bez finally, dva puta
                Monitor.Enter(brava); Monitor.Enter(brava);
                typeof(Ocr).GetMethod("Pad", bf).Invoke(o, new object[] { new AccessViolationException() });
                var slobodna = false;
                var n = new Thread(() => { if (Monitor.TryEnter(brava, 2000)) { slobodna = true; Monitor.Exit(brava); } }); n.Start(); n.Join();
                Assert.IsTrue(slobodna, "brava posle pada mora biti slobodna za drugu nit");
                Assert.IsFalse(Monitor.IsEntered(brava));
            }
        }

        [TestMethod, TestCategory("V381")]
        public void CR_prazna_kola_jedini_broj_u_r25_je_tara()
        {
            var d = ListISpisak("46096", 23048, 23048);
            var c = d[0].Cim[0]; c.Obrazac = "CUV"; c.R24 = new ListaRubrika { Tekst = "9922 0000" };
            Assert.AreEqual(0, Obrada.NetoUKoloniTare(d).Count);
            Assert.IsTrue(d[1].Spisak[0].Kola.All(k => k.TaraKg == 23048 && k.NetoKg == null));
        }

        [TestMethod, TestCategory("V381")]
        public void CR_red_zbira_sa_decimalom_nula_hvata_kola_koja_nedostaju()
        {
            const string kola = "Wagen Ladung Tara (Wg) Brutto (Wg)\n338739998197\n23048.0 | 23800.0 | 46848.0\n338739429409\n23048.0 | 23780.0 | 46828.0\n";
            Assert.IsTrue(TabelaKola.Procitaj(kola + "46096.0 47580.0 93676.0").Zatvorena);
            var r = TabelaKola.Procitaj(kola + "592680.0 453200.0 1045880.0");
            Assert.AreEqual(1045880d, r.UkupnoBruto); Assert.IsFalse(r.Zatvorena, r.Opis);
        }

        [TestMethod, TestCategory("V381")]
        public void CR_ispravka_broja_kola_koju_radi_agent_nije_SQL_ispravka()
        {
            bool J(string razlog, string nap, string izvor = "Agent", int? job = 1) => Merenje.JeSqlIspravka(new Merenje.Istorija { JobId = job, Razlog = razlog, Napomena = nap, Izvor = izvor, Vreme = DateTime.Now });
            Assert.IsTrue(J("IZRACUNATO", "Ispravka 3.8.0 A1: 3699 pripojen"));
            Assert.IsTrue(J("ISPRAVKA", ""));
            Assert.IsFalse(J("SPISAK_KOLA", "ispravka broja kola po kontrolnoj cifri UIC 338739998197"));
            Assert.IsFalse(J("IZRACUNATO", "Ispravka 3.8.1 B6", "Provera"));
            Assert.IsFalse(J("IZRACUNATO", "Ispravka 3.4.0 oznaka", "Agent", null));
            Assert.IsFalse(J("RUCNO", "Ispravka 3.8.1"));
        }

        [TestMethod, TestCategory("V381")]
        public void CR_lazne_greske_iz_json_a_kada_tabela_nije_na_racunaru()
        {
            var f = Path.Combine(Path.GetTempPath(), "zlatni_skup_" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                File.WriteAllText(f, "{\"vreme\":\"2026-12-24 02:00:00\",\"build\":\"3.8.1\",\"stavki\":457,\"palo\":0,\"izlaz\":\"X:\\\\nema\",\"laznih_gresaka\":0,\"ocekivanih_nalaza\":40,\"ocekivanih_ok\":40}");
                var m = Merenje.IzZlatnog(f);
                Assert.AreEqual(0d, m.Vrednosti.Single(v => v.Naziv.StartsWith("lažne greške")).OdPocetka);
                Assert.AreEqual(100d, m.Vrednosti.Single(v => v.Naziv.StartsWith("očekivane greške")).OdPocetka);
            }
            finally { File.Delete(f); }
        }

        [TestMethod, TestCategory("V381"), Timeout(30000)]
        public void N64_zauzeta_memorija_samo_pauzira_pomocnu_nit()
        {
            var zauzeto = true; var poPomocnoj = 0; var glavna = Thread.CurrentThread.ManagedThreadId;
            void Rad(PredOcr p, int s, PredOcr.Citanje c) { if (Thread.CurrentThread.ManagedThreadId != glavna) Interlocked.Increment(ref poPomocnoj); p.Uradi(new[] { (byte)s }, 300, c); }
            using (var p = new PredOcr(12, Rad, LazniOcr, () => (Rad, LazniOcr, null), () => false, () => zauzeto).Pokreni())
                for (var s = 1; s <= 12; s++)
                {
                    p.NaStrani(s);
                    if (s <= 2) { Assert.AreEqual(0, poPomocnoj); Thread.Sleep(30); }
                    if (s == 2) { zauzeto = false; Thread.Sleep(700); }
                }
            Assert.IsTrue(poPomocnoj > 0, "posle oslobađanja memorije pomoćna nit nastavlja");
        }

        [TestMethod, TestCategory("V381")]
        public void R_L661_isecak_koji_je_samo_pocetak_ne_skracuje_rubriku()
        {
            const string pun = "CINKOTURK MAD.SAN VE\nTIC LTD.STI.\nCAMLIK MH.DINC SK. NO: 7\nUMRANIYE\nTURKEY";
            Assert.IsTrue(LokalniCitac.PocetakPunijeg("CINKOTURK MAD.SAN VE\nTIC LTD.STI.", pun));
            Assert.IsFalse(LokalniCitac.PocetakPunijeg(pun, pun), "isti tekst");
            Assert.IsFalse(LokalniCitac.PocetakPunijeg("SERBIA ZIJIN COPPER DOO", pun), "drugi tekst");
            Assert.IsFalse(LokalniCitac.PocetakPunijeg("CINKO", pun), "prekratko za dokaz");
            Assert.IsFalse(LokalniCitac.PocetakPunijeg(pun, null));
        }

        [TestMethod, TestCategory("V381")]
        public void R_L662_KP57_na_skenu_sa_nepouzdanom_r13_ili_r7_nije_greska()
        {
            Nalaz Kp57(string izvor, double r13)
            {
                var s = new MotorTests.ScenarioJavni { IzvorCim = izvor, Rezim = "spoljni" };
                s.C.R7 = MotorTests.Popuni(new ListaRubrika(), "jajcon 46/26; ZRS 93/26");
                s.C.R13 = MotorTests.Popuni(new ListaRubrika(), "1 via Kelebia - Subotica"); s.C.R13.Pouzdanost = r13;
                s.C.R16 = MotorTests.Popuni(new Preuzimanje { Mesto = "Budapest", Zemlja = "HU" }, "Budapest HU");
                s.C.R57 = MotorTests.Popuni(new PrevozniciRubrika { Prevoznici = { new Prevoznik { Sifra = "2155", Naziv = "RCH" } } }, "2155 RCH");
                s.C.R58a = MotorTests.Popuni(new UgovorniPrevoznik { Sifra = "2155", Naziv = "RCH" }, "2155 RCH");
                s.C.R62 = MotorTests.Popuni(new Identifikacija { Zemlja = "55", Stanica = "123456", Preduzece = "2155", Broj = "12345-6" });
                s.C.R21.Tekst = "Srbija " + s.C.R21.Tekst; s.C.R10.Zemlja = "RS"; s.Rezim = "kp"; s.C.MastiloR58a = 0;
                return s.Proveri().Listovi.SelectMany(l => l.Nalazi).SingleOrDefault(n => n.Pravilo == "KP57" && !n.SamoInterno);
            }
            Assert.AreEqual(Tezina.Greska, Kp57("ocr", 0.95)?.Tezina, "sve pročitano – KP nije nigde");
            Assert.AreEqual(Tezina.Upozorenje, Kp57("ocr", 0.70)?.Tezina, "r13 nesigurna – ne zna se da li je KP tamo");
            Assert.AreEqual(Tezina.Greska, Kp57("tekst", 0.70)?.Tezina, "tekstualni PDF – bez promene");
        }

        [TestMethod, TestCategory("V381")]
        public void R_L663_oba_modela_ista_cela_r62_u_obliku_je_potvrda()
        {
            var luhn = new[] { "72", "55" };
            ApiRubrika A(string v, double p) => new ApiRubrika { Vrednost = v, Citat = v, Pouzdanost = p };
            var r = LokalniCitac.BoljiIsecak("62", A("56 12006-3 3080 06903-5", 0.60), A("56 12006-3 3080 06903-5", 0.75), luhn, null);
            Assert.AreEqual(0.75, r.izbor.Pouzdanost, r.opis); StringAssert.Contains(r.opis, "potvrda");
            // deo r62 (R-L648), druge cifre, država ≠ preduzeće i bez kontrolne cifre broja ostaju kako jesu
            Assert.AreEqual(0.60, LokalniCitac.BoljiIsecak("62", A("175500", 0.60), A("175500", 0.85), luhn, null).izbor.Pouzdanost);
            Assert.AreEqual(0.60, LokalniCitac.BoljiIsecak("62", A("56 12006-3 3080 06908-5", 0.60), A("56 12006-3 3080 06903-5", 0.75), luhn, null).izbor.Pouzdanost);
            Assert.IsFalse(LokalniCitac.CelaR62UObliku("51 07040-9 2154 14331-2", luhn));
            Assert.IsFalse(LokalniCitac.CelaR62UObliku("56 12006-3 3080 06903", luhn));
            Assert.IsFalse(LokalniCitac.CelaR62UObliku("56 12006-4 3080 06903-5", luhn), "kontrolna cifra stanice (uslov A7)");
            Assert.IsFalse(LokalniCitac.CelaR62UObliku("72 16550-6 3212 17070-0", luhn), "zemlja sa kontrolnom cifrom ide strožim putem");
        }

        [TestMethod, TestCategory("V381")]
        public void N61_tabela_potvrdjena_redom_zbira_ima_prednost_nad_lažnim_kolima_bez_masa()
        {
            // 26IT5CY03IZ29524A8.pdf str. 15 (Beograd ranžirna – Prokop): 6 kola, 130,054 t neto
            var tab = TabelaKola.Procitaj("Nr.   Wagen   Bezeichnung des Gutes   Masse Ladung   Tara (Wg)   Brutto (Wg)\n"
                + "338739360547   Lastgrenze: 56.5\n730210, Tare: Okg   Net: 21675kg;\n21675.0   23200.0   44875.0\n338739450397   Lastgrenze: di\n730210, Tare: Okg   Net: 21675kg;\n21675.0   24900.0   46575.0\n"
                + "338739361784   Lastgrenze: 0.0\n730210, Tare: Okg   Net: 21679kg.\n21679.0   24480.0   46159.0\n338739452369   Last nze: 55.0\n730210, Tare: Okg   Net: 21675kg;\n21675.0   24690.0   46365.0\n"
                + "338739360562   Lastgrenze: 55.\n730210, Tare: Okg   Net: 21675kg;\n21675.0   24900.0   46575.0\n338739363004   Lastgrenze: 0.0\n730210, Tare: Okg   Net: 21675kg;\n21675.0   22600.0   44275.0\n130054   144770   274824");
            Assert.IsTrue(tab.Zatvorena && tab.Kola.Count == 6, tab.Opis);
            Assert.AreEqual(130054d, tab.Kola.Sum(k => k.NetoKg)); Assert.AreEqual(144770d, tab.Kola.Sum(k => k.TaraKg));
            KolaNaSpisku K(string b, double? t = null) => new KolaNaSpisku { Broj = b, TaraKg = t };
            var ranije = tab.Kola.Select(k => K(k.Broj)).Concat(new[] { K("338739998197"), K("338739429409") }).ToList();
            Assert.IsTrue(LokalniCitac.TabelaImaPrednost(tab, ranije));
            Assert.IsFalse(LokalniCitac.TabelaImaPrednost(tab, tab.Kola.Select(k => K(k.Broj, 23000)).Concat(new[] { K("338739998197", 23000), K("338739429409", 23000) }).ToList()), "spisak sa masama ostaje");
        }
    }
}
