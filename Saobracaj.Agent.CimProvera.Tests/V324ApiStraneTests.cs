using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Agent.CimProvera.Pravila;
using Saobracaj.Agent.CimProvera.Prilozi;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>
    /// v3.2.4 (F, krug J): UID 909 „ZADUŽENJE ID 1711 HROM8235“ – IMG_20261117_0026.pdf str. 1–2 su „kopija ili poleđina lista“ bez tovarnog lista
    /// ispred (posle postaju „ostalo“ uz „liči na obrazac CIM/CUV … ručna provera“) – moraju na API. Lažni klijent, bez stvarnih poziva.
    /// </summary>
    [TestClass]
    public class V324ApiStraneTests
    {
        private sealed class Lazni : IApiKlijent
        {
            public int Poziva;
            public ApiOdgovor Procitaj(byte[] png, string sistem, string uputstvo, string model) { Poziva++; return new ApiOdgovor { Tekst = "{\"vrsta\":\"ostalo\",\"pouzdanost_vrste\":0.95,\"rubrike\":{}}", StopReason = "end_turn" }; }
        }

        [TestMethod, TestCategory("Regresija")]
        public void F_kopija_lista_bez_lista_ispred_koja_lici_na_obrazac_ide_na_API()
        {
            var f = Environment.GetEnvironmentVariable("CIMPROVERA_IMG_0026") is string e && e.Length > 0 ? e
                  : @"C:\Users\Stefan\Desktop\Testiranje\_Provera_3.2\_Prilozi\_bez_posla\IMG_20261117_0026.pdf";
            if (!File.Exists(f)) Assert.Inconclusive("Nema " + f);
            var st = Path.Combine(Path.GetTempPath(), "cimprovera-v324api-" + Guid.NewGuid().ToString("N"));
            try
            {
                var cfg = RegresijaTests.Cfg(st);
                cfg.CitanjeApi = true; cfg.ApiKljuc = "x"; cfg.ApiDnevniLimitStrana = 50;
                var pravila = PravilaSkup.Ucitaj(cfg.PravilaFolder, cfg.PravilaFajl, cfg.StanjeFolder, null);
                var k = new Lazni();
                using (var c = new LokalniCitac(cfg, null, pravila.Kp))
                {
                    c.Api = new CitanjeApi(cfg, null, k);
                    var r = c.Procitaj(new Prilog { Naziv = "IMG_20261117_0026.pdf", Sadrzaj = File.ReadAllBytes(f), Vrsta = VrstaPriloga.Pdf });
                    Assert.AreEqual(2, k.Poziva, string.Join(" | ", r.StraneOpis));
                    // v3.5.0 (D3.1): strane 1–2 su fakture („INVOICE“ i iznos/PDV u zaglavlju; pravi API: „commercial invoice“ 0,98) – sigurna klasa koja nije list
                    // skida ručnu proveru „liči na obrazac“ i kada lažni API kaže „ostalo“ (do 3.4.0: ručna provera)
                    Assert.IsFalse((r.Napomena ?? "").Contains("liči na obrazac CIM/CUV"), r.Napomena);
                    Assert.IsTrue(r.Klase.Where(x => x.Strana <= 2).All(x => x.Klasa == Klasifikator.Faktura && x.Sigurna), string.Join(" | ", r.Klase.Select(x => x.Strana + " " + x.Klasa)));
                }
            }
            finally { try { if (Directory.Exists(st)) Directory.Delete(st, true); } catch { } }
        }
    }
}
