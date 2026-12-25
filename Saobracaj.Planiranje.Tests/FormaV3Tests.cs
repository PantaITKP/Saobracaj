using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Planiranje.TmpPlan;

namespace Saobracaj.Planiranje.Tests
{
    // Dorada v3, odeljak 1: period planiranja, redosled spiska i isključivanje lokomotive.
    [TestClass]
    public class FormaV3Tests
    {
        private static PosaoTmp Posao(int id, double etdZaH, double kreiranoPreDana)
        {
            return new PosaoTmp { ID = id, Vrsta = "DOMACI", Stanje = new[] { "NAJAVLJENO", null }, S1 = 1, S3 = 3, Bruto = new decimal?[] { 800, null }, ETD = Svet.Sada.AddHours(etdZaH), ETA1 = Svet.Sada.AddHours(etdZaH), Kreirano = Svet.Sada.AddDays(-kreiranoPreDana) };
        }

        [TestMethod]
        public void Period_bira_poslove_koji_su_vec_procitani()
        {
            var u = new UlazPlana { Sada = Svet.Sada, Poslovi = { Posao(1, 5, 40), Posao(2, 20, 40), Posao(3, 40, 40), Posao(4, 40, 2) } };
            u.PostaviPeriod(6);
            CollectionAssert.AreEquivalent(new[] { 1, 4 }, u.Prevozi.Select(p => p.JobID).ToList());
            Assert.AreEqual(Svet.Sada.AddHours(6), u.Kraj);
            u.PostaviPeriod(48);
            CollectionAssert.AreEquivalent(new[] { 1, 2, 3, 4 }, u.Prevozi.Select(p => p.JobID).ToList());
            u.PostaviPeriod(100);
            Assert.AreEqual(Svet.Sada.AddHours(48), u.Kraj);
        }

        [TestMethod]
        public void U_plan_ulazi_voz_ciji_je_polazak_u_periodu_i_kad_stize_posle_kraja()
        {
            foreach (var k in new[] { Tuple.Create(1.0, true), Tuple.Create(7.0, false) })
            {
                var s = new Svet().Pruga(1, true, 50, 1, 2, 3, 4, 5, 6, 7);
                s.Lok(1, Svet.Serija(1, true, 2000), 1);
                s.Posao(1, 1, 7).RaspolozivOd = Svet.Sada.AddHours(k.Item1);
                s.U.Parametri.Vrednosti["HORIZONT_H"] = 6;
                PlanTmp p = s.Plan();
                ZadatakPlana z = Svet.Vozovi(p, 1).LastOrDefault();
                Assert.AreEqual(k.Item2, z != null, Svet.Opis(p));
                if (z != null) Assert.IsTrue(z.Dolazak > p.Do && z.Polazak < p.Do, Svet.Opis(p));
            }
        }

        [TestMethod]
        public void Lokomotiva_zauzeta_ceo_kratak_period_ulazi_u_duzi()
        {
            var s = new Svet().Pruga(1, true, 50, 1, 2);
            LokomotivaPlana l = s.Lok(1, Svet.Serija(1, true, 2000), 1);
            l.Zauzece.Add(new Interval { Od = Svet.Sada.AddHours(-1), Do = Svet.Sada.AddHours(8), Opis = "servis" });
            s.U.PostaviPeriod(6);
            Assert.IsFalse(l.UPlanu);
            StringAssert.Contains(l.Razlog, "servis");
            s.U.PostaviPeriod(24);
            Assert.IsTrue(l.UPlanu);
        }

        [TestMethod]
        public void Spisak_prvo_u_planu_po_polasku_pa_ceka_masinovodju_pa_ostali()
        {
            var s = new Svet().Pruga(1, true, 50, 1, 2);
            for (int i = 1; i <= 5; i++) s.Posao(i, 1, 2, pre: i);
            s.U.Prevozi[4].Merodavno = null;
            Func<int, double, ZadatakPlana> z = (id, h) => new ZadatakPlana { RB = id, Vrsta = VrstaZadatka.Prevoz, OdID = 1, DoID = 2, Polazak = Svet.Sada.AddHours(h), Dolazak = Svet.Sada.AddHours(h + 1), Poslovi = { new JobNaZadatku { JobID = id, Grupa = 1 } } };
            var plan = new PlanTmp { Od = Svet.Sada, Do = Svet.Sada.AddDays(1), Zadaci = { z(1, 5), z(3, 2) } };
            plan.Problemi.Add(new ProblemPlana { Vrsta = VrstaProblema.Neisplaniran, Razlog = RazlogNeisplaniranog.CekaMasinovodju, JobID = 2, Grupa = 1 });
            List<KeyValuePair<GrupaSpiska, List<PrevozPosla>>> g = TmpSpisak.Grupe(plan, s.U.Prevozi);
            CollectionAssert.AreEqual(new[] { GrupaSpiska.UPlanu, GrupaSpiska.CekaMasinovodju, GrupaSpiska.NijeUPlanu }, g.Select(x => x.Key).ToList());
            CollectionAssert.AreEqual(new[] { 3, 1 }, g[0].Value.Select(x => x.JobID).ToList());
            CollectionAssert.AreEqual(new[] { 2 }, g[1].Value.Select(x => x.JobID).ToList());
            CollectionAssert.AreEqual(new[] { 4, 5 }, g[2].Value.Select(x => x.JobID).ToList());
            Assert.AreEqual(5, TmpSpisak.Grupe(null, s.U.Prevozi)[2].Value.Count);
        }

        [TestMethod]
        public void Iskljucena_lokomotiva_ne_vuce_ne_prevozi_se_i_ne_manevrise()
        {
            var s = new Svet().Pruga(1, false, 20, 1, 2, 3);
            LokomotivaPlana a = s.Lok(1, Svet.Serija(1, false, 2000), 1);
            s.Lok(2, Svet.Serija(1, false, 2000), 1);
            PrevozPosla x = s.Posao(1, 1, 3);
            x.UtovarnoMesto = "Silos";
            s.Posao(2, 3, 1);
            a.Iskljuci("Korisnik", Svet.Sada, "kvar");
            PlanTmp p = s.Plan();
            Assert.IsTrue(p.Zadaci.Any(z => z.Voznja), Svet.Opis(p));
            Assert.IsFalse(p.Zadaci.Any(z => z.Uloga(1) != null), Svet.Opis(p));
            Assert.AreEqual("", Svet.Krsenja(p));
            PasusPlana zadnji = new TmpTekst(p, q => "S" + q, q => "S" + q).Pasusi().Last();
            StringAssert.StartsWith(zadnji.Tekst, "Isključene iz plana – ");
            StringAssert.Contains(zadnji.Tekst, "Korisnik, 21.12. 08:00, kvar");
        }

        [TestMethod]
        public void Iskljucenje_oslobadja_zakljucane_zadatke_i_posao_dobija_drugu_lokomotivu()
        {
            var s = new Svet().Pruga(1, true, 20, 1, 2, 3);
            s.Lok(1, Svet.Serija(1, true, 2000), 1);
            s.Posao(1, 1, 3);
            PlanTmp stari = s.Plan();
            ZadatakPlana v = Svet.Vozovi(stari, 1).Single();
            v.Zakljucan = true;
            s.Lok(2, Svet.Serija(1, true, 2000), 1);
            Assert.AreEqual(1, TmpIzmene.Fiksni(stari, s.U).Count);
            s.U.Lokomotive[0].Iskljuci("Korisnik", Svet.Sada, null);
            s.U.Fiksni = TmpIzmene.Fiksni(stari, s.U);
            Assert.AreEqual(0, s.U.Fiksni.Count);
            PlanTmp nov = s.Plan();
            Assert.AreEqual(2, Svet.Vozovi(nov, 1).Single().Vucna, Svet.Opis(nov));
        }

        [TestMethod]
        public void Provera_i_rucna_izmena_ne_dozvoljavaju_iskljucenu_lokomotivu()
        {
            var s = new Svet().Pruga(1, true, 20, 1, 2, 3);
            s.Lok(1, Svet.Serija(1, true, 2000), 1);
            s.Posao(1, 1, 3);
            TmpPlaner pl = s.Planer();
            PlanTmp p = pl.Napravi();
            s.U.Lokomotive[0].Iskljuci("Korisnik", Svet.Sada, null);
            Assert.IsTrue(TmpProvera.Proveri(p, s.U).Any(x => x.Razlog == "isključena lokomotiva"));
            IshodIzmene i = new TmpIzmene(pl).Upisi(p, new UnosZadatka { Prevoz = "1/1", LokomotivaID = 1, OdID = 1, DoID = 3, Polazak = Svet.Sada.AddHours(2) });
            StringAssert.Contains(i.Greska, "isključena");
        }

        // Pripojen posao (tmpJobs.PripojenPoslu) ostaje u bazi, a u plan ne sme: obe naredbe čitanja poslova moraju da imaju taj uslov.
        [TestMethod]
        public void Pripojen_posao_se_ne_cita_u_plan()
        {
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            string fajl = null;
            while (dir != null && !File.Exists(fajl = Path.Combine(dir, @"Saobracaj\Planiranje\Podaci\TmpPlanUlazRepo.cs"))) dir = Path.GetDirectoryName(dir);
            Assert.IsNotNull(dir, "repo nije nađen");
            string kod = File.ReadAllText(fajl);
            StringAssert.Contains(kod, "uslov = \"j.PripojenPoslu IS NULL AND ");
            Assert.AreEqual(2, kod.Split(new[] { " + uslov" }, StringSplitOptions.None).Length - 1, "poslovi i teretnice se čitaju sa istim uslovom");
        }
    }
}
