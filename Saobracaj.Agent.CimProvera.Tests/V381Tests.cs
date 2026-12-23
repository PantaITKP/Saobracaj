using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Agent.CimProvera.Model;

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
    }
}
