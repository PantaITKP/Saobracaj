using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Planiranje.TmpPlan;

namespace Saobracaj.Planiranje.Tests
{
    // Dorada v7, odeljak 5: izbor celih smena (IZBOR_SMENA = 1).
    [TestClass]
    public class IzborSmenaTests
    {
        [TestCleanup] public void Kraj() { TmpHighs.BezDll = false; }

        private static Svet Mali(int seme, int vozova, int loks, int ljudi)
        {
            var s = new Random(seme);
            Svet w = new Svet().Pruga(1, true, 30, 1, 2, 3, 4, 5).Pruga(2, false, 25, 3, 6, 7);
            w.U.PostaviPeriod(12);
            for (int i = 0; i < loks; i++) w.Lok(100 + i, Svet.Serija(1 + i % 2, i % 2 == 1, 2000), 1 + s.Next(7));
            for (int i = 0; i < vozova; i++) { int a = 1 + s.Next(7), b = 1 + s.Next(6); if (b >= a) b++; w.Posao(i + 1, a, b, pre: s.Next(1, 60)); }
            for (int i = 0; i < ljudi; i++) w.Masinovodja(10 + i, 1 + s.Next(7), i % 3 == 2 ? "DEZURSTVO" : "TURNUS", -s.Next(1, 6), s.Next(5, 11), bezPruge: s.Next(4) == 0 ? 2 : (int?)null);
            return w;
        }

        private static string Zadaci(PlanTmp p) { return string.Join("; ", p.Zadaci.Select(z => z.Vrsta + " " + z.OdID + "-" + z.DoID + " " + z.Polazak.ToString("dd HH:mm") + " " + string.Join(",", z.Lokomotive.Select(l => l.LokomotivaID + "/" + l.Vozac)))); }

        private static List<LokNaZadatku> Mesta(List<ZadatakPlana> z) { return z.SelectMany(q => q.Lokomotive).Where(q => q.Uloga != UlogaLok.PreveziSe).ToList(); }

        // Do 6 ljudi i 8 vožnji: sve moguće dodele, po istoj ceni kao dosadašnji izbor.
        [TestMethod]
        public void Izbor_celih_smena_kao_potpuna_pretraga()
        {
            int poredjeno = 0, najvise = 0;
            string lose = "";
            for (int seme = 1; seme <= 40 && poredjeno < 14; seme++)
            {
                int ljudiN = 4 + seme % 3;
                Svet w = Mali(seme, 3 + seme % 2, 2, ljudiN);
                TmpPlaner pl = w.Planer();
                PlanTmp p = pl.Napravi();
                var ljudi = new TmpLjudi(w.U, pl.Mreza);
                var posada = new TmpPosada(w.U, pl.Mreza, ljudi, w.U.Lokomotive);
                var smene = new TmpSmene(posada, pl.Mreza, w.U.Parametri);
                List<ZadatakPlana> z = p.Zadaci.Where(q => !q.Stajanje).ToList();
                List<LokNaZadatku> mesta = Mesta(z);
                // Ko ne zna seriju ili tada nema smenu ne može ni u jednoj dodeli.
                List<int?[]> ko = mesta.Select(m =>
                {
                    ZadatakPlana t = z.First(q => q.Lokomotive.Contains(m));
                    return new int?[] { null }.Concat(ljudi.Svi.Where(c => posada.MozeSeriju(c, m.LokomotivaID) && c.Smene.Any(r => r.Od.AddHours(-2) <= t.Polazak && r.Do > t.Polazak)).Select(c => (int?)c.Sifra)).ToArray();
                }).ToList();
                double svega = ko.Aggregate(1.0, (a, b) => a * b.Length);
                if (mesta.Count == 0 || mesta.Count > 8 || svega > 40000) continue;
                var izbor = new TmpIzborSmena(w.U, pl.Mreza, ljudi, w.U.Lokomotive);
                izbor.Pripremi(p.Zadaci);
                List<ZadatakPlana> nov = izbor.Izaberi(TmpIzborSmena.Sve[0]);
                Assert.IsNotNull(nov, izbor.Greska);
                double? nasa = smene.Cena(nov);
                Assert.IsNotNull(nasa, "seme " + seme + ": izbor krši pravila");
                double naj = double.MaxValue;
                for (int k = 0; k < svega; k++)
                {
                    int q = k;
                    for (int i = 0; i < mesta.Count; i++) { mesta[i].Vozac = ko[i][q % ko[i].Length]; q /= ko[i].Length; }
                    double? cena = smene.Cena(z);
                    if (cena < naj) naj = cena.Value;
                }
                if (nasa.Value > naj * 1.02 + 0.01) lose += " seme " + seme + ": " + nasa + ", a najbolje " + naj + ";";
                poredjeno++;
                najvise = Math.Max(najvise, mesta.Count);
            }
            Assert.AreEqual("", lose, "poređeno " + poredjeno);
            Assert.IsTrue(poredjeno >= 10 && najvise >= 5, "poređeno " + poredjeno + ", najviše mesta " + najvise);
        }

        [TestMethod]
        public void Dve_lokomotive_na_vozu_dobijaju_dva_masinovodje()
        {
            Svet w = new Svet().Pruga(1, true, 30, 1, 2, 3, 4);
            w.Lok(100, Svet.Serija(1, true, 1000), 1); w.Lok(101, Svet.Serija(1, true, 1000), 1);
            w.Posao(1, 1, 4, 1800);
            w.Masinovodja(10, 1); w.Masinovodja(11, 1); w.Masinovodja(12, 1);
            TmpPlaner pl = w.Planer();
            PlanTmp p = pl.Napravi();
            ZadatakPlana voz = p.Zadaci.First(z => z.Vrsta == VrstaZadatka.Prevoz);
            Assert.AreEqual(2, voz.Vucne.Count(), Svet.Opis(p));
            var izbor = new TmpIzborSmena(w.U, pl.Mreza, new TmpLjudi(w.U, pl.Mreza), w.U.Lokomotive);
            izbor.Pripremi(p.Zadaci);
            ZadatakPlana n = izbor.Izaberi(TmpIzborSmena.Sve[0]).First(z => z.Vrsta == VrstaZadatka.Prevoz);
            Assert.AreEqual(2, n.Lokomotive.Where(l => l.Vozac.HasValue).Select(l => l.Vozac.Value).Distinct().Count());
        }

        // Voz za koji niko nema dozvoljenu smenu ostaje bez mašinovođe, a ostali su pokriveni.
        [TestMethod]
        public void Voz_bez_moguce_smene_ostaje_nepokriven()
        {
            Svet w = new Svet().Pruga(1, true, 30, 1, 2, 3, 4);
            w.Lok(100, Svet.Serija(1, true, 2000), 1); w.Lok(101, Svet.Serija(2, true, 2000), 4);
            w.Posao(1, 1, 4); w.Posao(2, 4, 1);
            w.Masinovodja(10, 1); w.Masinovodja(11, 4);
            TmpPlaner pl = w.Planer();
            PlanTmp p = pl.Napravi();
            Assert.AreEqual(2, p.Mere.Isplanirano, Svet.Opis(p));
            int lok = p.Zadaci.First(z => z.Poslovi.Any(j => j.JobID == 2)).Lokomotive[0].LokomotivaID;
            foreach (int c in new[] { 10, 11 }) w.Osoblje().Kontekst.Kvalifikacije.RemoveAll(k => k.DeSifra == c && k.SerijaID == w.U.Lokomotive.First(l => l.ID == lok).Serija.ID);
            pl = w.Planer();
            var izbor = new TmpIzborSmena(w.U, pl.Mreza, new TmpLjudi(w.U, pl.Mreza), w.U.Lokomotive);
            izbor.Pripremi(p.Zadaci);
            List<ZadatakPlana> n = izbor.Izaberi(TmpIzborSmena.Sve[0]);
            Assert.IsTrue(n.Where(z => z.Lokomotive.Any(l => l.LokomotivaID == lok)).All(z => z.Lokomotive.All(l => !l.Vozac.HasValue)));
            Assert.IsTrue(n.Where(z => z.Voznja && z.Lokomotive.All(l => l.LokomotivaID != lok)).All(z => z.Lokomotive[0].Vozac.HasValue));
        }

        [TestMethod]
        public void Bez_biblioteke_ostaje_dosadasnji_izbor_uz_poruku()
        {
            Func<bool, bool, PlanTmp> plan = (nov, bez) =>
            {
                Svet w = Mali(3, 4, 2, 5);
                w.U.Parametri.Vrednosti["IZBOR_SMENA"] = nov ? 1 : 0;
                TmpHighs.BezDll = bez;
                return w.Planer().Napravi();
            };
            PlanTmp staro = plan(false, false), p = plan(true, true);
            Assert.AreEqual(Zadaci(staro), Zadaci(p));
            StringAssert.Contains(p.Problemi.Single(x => x.Razlog == "izbor smena").Opis, TmpHighs.NemaDll);
            Assert.IsFalse(staro.Problemi.Any(x => x.Razlog == "izbor smena"));
        }

        [TestMethod]
        public void Nov_izbor_nije_gori_i_ponovljiv_je()
        {
            for (int seme = 11; seme <= 14; seme++)
            {
                PlanTmp[] p = new[] { 0, 1, 1 }.Select(k => { Svet w = Mali(seme, 5, 3, 6); w.U.Parametri.Vrednosti["IZBOR_SMENA"] = k; return w.Planer().Napravi(); }).ToArray();
                Assert.AreEqual("", Svet.Krsenja(p[1]), "seme " + seme);
                Assert.IsTrue(p[1].Mere.Isplanirano >= p[0].Mere.Isplanirano, "seme " + seme);
                Assert.AreEqual(Svet.Opis(p[1]), Svet.Opis(p[2]), "seme " + seme);
                Assert.IsFalse(p[1].Problemi.Any(x => x.Razlog == "izbor smena"));
            }
        }
    }
}
