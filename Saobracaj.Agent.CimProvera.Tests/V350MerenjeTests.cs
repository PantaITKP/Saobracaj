using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using M = Saobracaj.Agent.CimProvera.Merenje;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.5.0 – A3.3 (R-L559): M2 podeljen po vrsti SQL ispravke – podaci posla / vezivanje dokumenata / ostalo.</summary>
    [TestClass]
    public class V350MerenjeTests
    {
        [TestMethod, TestCategory("V350")]
        public void A33_vrsta_ispravke()
        {
            var polja = new List<M.Polje> { new M.Polje { JobId = 1, Kolona = "Neto1", Izmenio = "Ispravka 3.4.0" } };
            var ist = new List<M.Istorija>
            {
                new M.Istorija { JobId = 1, Razlog = "ISPRAVKA", Napomena = "Ispravka 3.4.0 – neto" },
                new M.Istorija { JobId = 2, Razlog = "ISPRAVKA", Napomena = "Ispravka 3.4.0 P2 – prateći dokument vezan za posao" },
                new M.Istorija { JobId = 3, Razlog = "ISPRAVKA", Napomena = "Ispravka 3.4.0 – StanjeGrupe2 = PRIPOJEN" },
            };
            Assert.AreEqual(M.IspravkaPodataka, M.VrstaIspravke(1, polja, ist));
            Assert.AreEqual(M.IspravkaDokumenata, M.VrstaIspravke(2, polja, ist));
            Assert.AreEqual(M.IspravkaOstalo, M.VrstaIspravke(3, polja, ist));
            Assert.AreEqual(M.IspravkaOstalo, M.VrstaIspravke(4, polja, ist), "bez istorije");
        }

        [TestMethod, TestCategory("V350")]
        public void A33_M2_ima_redove_po_vrsti()
        {
            var juce = new DateTime(2026, 12, 16);
            var p = new M.Podaci();
            p.Poslovi.Add(new M.Posao { Id = 1, Izmenio = "Ispravka 3.4.0", Izmenjeno = juce, Kreirano = juce });
            p.Poslovi.Add(new M.Posao { Id = 2, Izmenio = "Ispravka 3.4.0", Izmenjeno = juce, Kreirano = juce });
            p.Poslovi.Add(new M.Posao { Id = 3, Izmenio = "CimProvera", Izmenjeno = juce, Kreirano = juce });
            p.Polja.Add(new M.Polje { JobId = 1, Kolona = "Neto1", Izmenio = "Ispravka 3.4.0" });
            p.Istorija.Add(new M.Istorija { JobId = 2, Razlog = "ISPRAVKA", Napomena = "Ispravka 3.4.0 – dokument 6712 vezan", Vreme = juce });
            var m2 = M.IzBaze(p, juce).Single(x => x.Oznaka == "M2");
            var t = string.Join("\n", m2.Tabela.Select(r => string.Join("|", r)));
            Assert.AreEqual("3.4.0|2|1|1|0|1|1", m2.Tabela.Single(r => r[0] == "3.4.0").Aggregate((a, b) => a + "|" + b), t);
        }
    }
}
