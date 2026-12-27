using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Planiranje.TmpPlan;

namespace Saobracaj.Planiranje.Tests
{
    // Dorada v5: izvor je svojstvo posla, pa isti broj posla u dva izvora nikad nije isti posao.
    [TestClass]
    public class IzvorPlanaTests
    {
        [TestMethod]
        public void Kljuc_posla_iz_tmpJobs_je_kao_ranije_a_ostali_nose_izvor()
        {
            Assert.AreEqual("9431/2", new PrevozPosla { JobID = 9431, Grupa = 2 }.Kljuc);
            Assert.AreEqual("9431/2", new JobNaZadatku { JobID = 9431, Grupa = 2 }.Kljuc);
            Assert.AreEqual("NAJAVA:9431/2", new PrevozPosla { Izvor = IzvorPlana.Najava, JobID = 9431, Grupa = 2 }.Kljuc);
            Assert.AreEqual(3, IzvorPlana.Svi.Select(i => new JobNaZadatku { Izvor = i, JobID = 5, Grupa = 1 }.Kljuc).Distinct().Count());
        }

        [TestMethod]
        public void Prikaz_broja_u_tabelama()
        {
            Assert.AreEqual("9431/2", new PrevozPosla { JobID = 9431, Grupa = 2 }.Prikaz);
            Assert.AreEqual("261001", new PrevozPosla { Izvor = IzvorPlana.Najava, JobID = 261001, Oznaka = "1001" }.Prikaz);
            Assert.AreEqual("1001", new JobNaZadatku { Izvor = IzvorPlana.Najava, JobID = 261001, Oznaka = "1001" }.Naziv);
            Assert.AreEqual("9431", new JobNaZadatku { JobID = 9431, Grupa = 1 }.Naziv);
            Assert.AreEqual("bez broja", new PrevozPosla { Izvor = IzvorPlana.Operatika, JobID = -1 }.Prikaz);
        }

        [TestMethod]
        public void Izuzetak_jednog_izvora_ne_vazi_za_drugi()
        {
            var u = new UlazPlana();
            u.Izuzeci.Add(new IzuzetakPlana { Vrsta = "POSAO", Izvor = IzvorPlana.Najava, JobID = 1, Grupa = 1 });
            Assert.IsFalse(u.Izuzet(new PrevozPosla { JobID = 1 }));
            Assert.IsFalse(u.Izuzet(new PrevozPosla { Izvor = IzvorPlana.Operatika, JobID = 1 }));
            Assert.IsTrue(u.Izuzet(new PrevozPosla { Izvor = IzvorPlana.Najava, JobID = 1 }));
        }

        [TestMethod]
        public void Problem_i_grupa_spiska_razlikuju_izvor()
        {
            var p = new PlanTmp();
            p.Problemi.Add(new ProblemPlana { Vrsta = VrstaProblema.Neisplaniran, Razlog = RazlogNeisplaniranog.CekaMasinovodju, Izvor = IzvorPlana.Najava, JobID = 1, Grupa = 1 });
            Assert.AreEqual(GrupaSpiska.CekaMasinovodju, TmpSpisak.Grupa(p, new PrevozPosla { Izvor = IzvorPlana.Najava, JobID = 1 }));
            Assert.AreEqual(GrupaSpiska.NijeUPlanu, TmpSpisak.Grupa(p, new PrevozPosla { JobID = 1 }));
        }

        private static Svet Mreza(string izvor)
        {
            var s = new Svet().Pruga(1, true, 20, 1, 2, 3, 4);
            s.U.Izvor = izvor;
            s.Lok(1, Svet.Serija(185, true, 2000), 1);
            s.Masinovodja(1, 1);
            foreach (PrevozPosla x in new[] { s.Posao(5, 1, 4), s.Posao(6, 4, 1) }) x.Izvor = izvor;
            return s;
        }

        [TestMethod]
        public void Plan_iz_drugog_izvora_je_isti_racun_a_zadaci_nose_izvor()
        {
            PlanTmp a = Mreza(IzvorPlana.Cim).Plan(), b = Mreza(IzvorPlana.Najava).Plan();
            Assert.AreEqual(IzvorPlana.Cim, a.Izvor);
            Assert.AreEqual(IzvorPlana.Najava, b.Izvor);
            Assert.IsTrue(b.Zadaci.Any(z => z.Poslovi.Count > 0) && b.Zadaci.SelectMany(z => z.Poslovi).All(j => j.Izvor == IzvorPlana.Najava));
            Assert.AreEqual(Svet.Opis(a), Svet.Opis(b).Replace("NAJAVA:", ""));
        }

        [TestMethod]
        public void Izostavljen_posao_upisuje_izuzetak_svog_izvora_i_ne_dira_isti_broj_iz_drugog()
        {
            Svet s = Mreza(IzvorPlana.Najava);
            TmpPlaner pl = s.Planer();
            PlanTmp p = pl.Napravi();
            IshodIzmene cim = new TmpIzmene(pl).Izostavi(p.Kopija(), 5, 1);
            Assert.AreEqual(IzvorPlana.Cim, cim.Izuzeci.Single().Izvor);
            PlanTmp k = p.Kopija();
            new TmpIzmene(pl).Izostavi(k, 5, 1);
            Assert.AreEqual(p.Zadaci.Count, k.Zadaci.Count, "izuzetak iz tmpJobs ne sme da skine voz iz najave");
            IshodIzmene i = new TmpIzmene(pl).Izostavi(k, 5, 1, IzvorPlana.Najava);
            Assert.AreEqual(IzvorPlana.Najava, i.Izuzeci.Single().Izvor);
            Assert.IsFalse(k.Zadaci.Any(z => z.Poslovi.Any(j => j.JobID == 5)));
        }
    }
}
