using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Citanje;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>
    /// v3.7.0 – A6 (3941 „Zahtev za NT ID 1824“, Propilen.pdf: kopije listova iz 3919 + 3 strane CIT 7): poznati list (r62 + masa r25 + kola) važi i za listove
    /// ranijih mailova – druga kopija ne ide na pun OCR ni API. Zapis bez mase (pre 3.7.0) i strana sa drugom masom (nova verzija lista) nisu kopija.
    /// </summary>
    [TestClass]
    public class V370A6Tests
    {
        /// <summary>Broj kola sa ispravnom kontrolnom cifrom UIC (12 cifara) iz prvih 11 cifara.</summary>
        private static string Kola(string prvih11)
        {
            for (var c = 0; c <= 9; c++) if (BrojKolaUic.KontrolnaIspravna(prvih11 + c)) return prvih11 + c;
            throw new InvalidOperationException(prvih11);
        }

        private static List<Rec> Strana(params string[] reci) => reci.Select((t, i) => new Rec { T = t, X0 = 0.1, X1 = 0.2, Y0 = 0.01 * i, Y1 = 0.01 * i + 0.005, Pouzdanost = 0.9 }).ToList();

        private static string Razmak(string k) => k.Substring(0, 2) + " " + k.Substring(2, 2) + " " + k.Substring(4, 4) + " " + k.Substring(8, 3) + "-" + k.Substring(11);

        [TestMethod]
        public void A6_kopija_lista_iz_ranijeg_maila()
        {
            string k1 = Kola("33875380012"), k2 = Kola("33875380013"), k3 = Kola("33875380014");
            var poz = new PoznatiListovi().DodajRanije(new[]
            {
                new ZapisLista { Datum = DateTime.Now.AddDays(-2), Broj = "045871", Masa = "1234560", Kola = new List<string> { k1, k2, k3 } },
                new ZapisLista { Datum = DateTime.Now.AddDays(-2), Broj = "045999", Masa = "", Kola = new List<string> { k1, k2 } },          // bez mase (pre 3.7.0)
                new ZapisLista { Datum = DateTime.Now.AddDays(-60), Broj = "045777", Masa = "999999", Kola = new List<string> { k1, k2 } },   // starije od 30 dana
            }, DateTime.Now);
            Assert.AreEqual(1, poz.Ranije.Count);
            Assert.IsFalse(poz.Prazno);

            var kopija = PdfStrane.KopijaPoznatog(Strana("62", "80", "0075", "045871", Razmak(k1), Razmak(k2), "25", "1.234.560"), poz, null, out var broj);
            Assert.IsNotNull(kopija);
            StringAssert.Contains(kopija, "ranijeg maila");
            Assert.AreEqual("045871", broj);

            Assert.IsNull(PdfStrane.KopijaPoznatog(Strana("62", "045871", Razmak(k1), Razmak(k2), "25", "1.250.000"), poz, null, out _), "druga masa = nova verzija lista");
            Assert.IsNull(PdfStrane.KopijaPoznatog(Strana("62", "045871", Razmak(k1), "25", "1.234.560"), poz, null, out _), "samo jedna kola");
            Assert.IsNull(PdfStrane.KopijaPoznatog(Strana("62", "045871", Razmak(k1), Razmak(k2), Razmak(Kola("33875380099")), "25", "1.234.560"), poz, null, out _), "kola drugog lista");
            Assert.IsNull(PdfStrane.KopijaPoznatog(Strana("62", "045999", Razmak(k1), Razmak(k2)), poz, null, out _), "zapis bez mase se ne koristi");
        }
    }
}
