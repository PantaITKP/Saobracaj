using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Citanje;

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
    }
}
