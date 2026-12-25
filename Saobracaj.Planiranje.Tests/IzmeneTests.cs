using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Planiranje.TmpPlan;

namespace Saobracaj.Planiranje.Tests
{
    // Ručne izmene plana sa forme tmpJOBS.
    [TestClass]
    public class IzmeneTests
    {
        private static Svet Mreza()
        {
            Svet w = new Svet().Pruga(1, true, 20, 1, 2, 3, 4, 5, 6);
            w.Lok(100, Svet.Serija(1, true, 2000), 1);
            w.Lok(200, Svet.Serija(1, true, 2000), 6);
            return w;
        }

        [TestMethod]
        public void Kopija_plana_je_nezavisna()
        {
            Svet w = Mreza();
            w.Posao(1, 1, 4);
            TmpPlaner pl = w.Planer();
            PlanTmp p = pl.Napravi(), k = p.Kopija();
            string pre = Svet.Opis(p);
            var i = new TmpIzmene(pl);
            Assert.IsNull(i.Izostavi(k, 1, 1).Greska);
            pl.Preracunaj(k);
            Assert.AreEqual(pre, Svet.Opis(p));
            Assert.AreEqual(0, Svet.Vozovi(k, 1).Count);
        }

        [TestMethod]
        public void Dodat_zadatak_ulazi_u_plan_sa_rezi_voznjom_i_opstaje_u_novoj_verziji()
        {
            Svet w = Mreza();
            w.Posao(1, 3, 5);
            w.U.Izuzeci.Add(new IzuzetakPlana { Vrsta = "ZADATAK", JobID = 1, Grupa = 1 });
            TmpPlaner pl = w.Planer();
            PlanTmp p = pl.Napravi();
            Assert.AreEqual(0, Svet.Vozovi(p, 1).Count);
            IshodIzmene r = new TmpIzmene(pl).Upisi(p, new UnosZadatka { Prevoz = "1/1", LokomotivaID = 100, OdID = 3, DoID = 5, Polazak = Svet.Sada.AddHours(6) });
            Assert.IsNull(r.Greska);
            w.U.Izuzeci.Clear();
            pl.Preracunaj(p);
            ZadatakPlana z = p.Zadatak(r.ZadatakRB);
            Assert.AreEqual(Svet.Sada.AddHours(6), z.Polazak);
            Assert.IsTrue(z.Rucno);
            Assert.IsTrue(p.ZaLok(100).Any(x => x.Vrsta == VrstaZadatka.Rezi && x.OdID == 1 && x.DoID == 3), Svet.Opis(p));
            Assert.AreEqual("", Svet.Krsenja(p));
            Assert.AreEqual(1, p.Mere.Isplanirano);

            w.U.Fiksni = TmpIzmene.Fiksni(p, w.U);
            PlanTmp n = w.Plan();
            Assert.AreEqual(Svet.Sada.AddHours(6), Svet.Vozovi(n, 1).Single().Polazak, Svet.Opis(n));
        }

        [TestMethod]
        public void Uklonjen_zadatak_ostavlja_izuzetak_a_rezi_se_ne_uklanja()
        {
            Svet w = Mreza();
            w.Posao(1, 3, 5);
            TmpPlaner pl = w.Planer();
            PlanTmp p = pl.Napravi();
            var i = new TmpIzmene(pl);
            ZadatakPlana rezi = p.Zadaci.First(z => z.Vrsta == VrstaZadatka.Rezi);
            StringAssert.Contains(i.Ukloni(p, rezi.RB).Greska, "Reži vožnja sledi iz redosleda");
            IshodIzmene r = i.Ukloni(p, Svet.Vozovi(p, 1).Single().RB);
            Assert.AreEqual("ZADATAK 1/1", r.Izuzeci.Select(x => x.Vrsta + " " + x.JobID + "/" + x.Grupa).Single());
            w.U.Izuzeci.AddRange(r.Izuzeci);
            pl.Preracunaj(p);
            Assert.IsFalse(p.Zadaci.Any(z => z.Voznja), Svet.Opis(p));
            Assert.AreEqual(RazlogNeisplaniranog.Izostavljen, p.Problemi.Single(x => x.JobID == 1 && x.Vrsta == VrstaProblema.Neisplaniran).Razlog);
            Assert.AreEqual(0, Svet.Vozovi(w.Plan(), 1).Count);
        }

        [TestMethod]
        public void Prevlacenje_menja_vreme_i_lokomotivu()
        {
            Svet w = Mreza();
            w.Posao(1, 1, 4);
            TmpPlaner pl = w.Planer();
            PlanTmp p = pl.Napravi();
            ZadatakPlana z = Svet.Vozovi(p, 1).Single();
            int ima = z.Vucna.Value, druga = ima == 100 ? 200 : 100;
            var i = new TmpIzmene(pl);
            Assert.IsNull(i.Pomeri(p, z.RB, ima, null, Svet.Sada.AddHours(5)).Greska);
            pl.Preracunaj(p);
            Assert.AreEqual(Svet.Sada.AddHours(5), Svet.Vozovi(p, 1).Single().Polazak);
            Assert.AreEqual(z.TrajanjeMin, Svet.Vozovi(p, 1).Single().TrajanjeMin);
            Assert.IsNull(i.Pomeri(p, z.RB, ima, druga, Svet.Sada.AddHours(8)).Greska);
            pl.Preracunaj(p);
            Assert.AreEqual(druga, Svet.Vozovi(p, 1).Single().Vucna);
            Assert.AreEqual(z.RB, Svet.Vozovi(p, 1).Single().RB);
            Assert.AreEqual("", Svet.Krsenja(p));
            StringAssert.Contains(i.Pomeri(p, z.RB, druga, druga, Svet.Sada).Greska, "već na ovom zadatku");
        }

        [TestMethod]
        public void Ista_lokomotiva_ili_osoba_na_dva_mesta_se_odbija()
        {
            Svet w = Mreza();
            w.Posao(1, 1, 4); w.Posao(2, 6, 3);
            w.Masinovodja(1, 1); w.Masinovodja(2, 6);
            TmpPlaner pl = w.Planer();
            PlanTmp p = pl.Napravi();
            var i = new TmpIzmene(pl);
            UnosZadatka n = TmpIzmene.Unos(Svet.Vozovi(p, 1).Single());
            n.DrugaID = n.LokomotivaID;
            StringAssert.Contains(i.Upisi(p, n).Greska, "dva puta");
            n = TmpIzmene.Unos(Svet.Vozovi(p, 1).Single());
            n.MasinovodjaID = 2;
            Assert.IsNull(i.Upisi(p, n).Greska);
            pl.Preracunaj(p);
            MestoOsoblja m = p.Osoblje.Single(o => o.ZadatakRB == n.RB && o.Uloga == PonudaOsoblja.UlogaMasinovodja);
            Assert.AreEqual(2, m.DeSifra);
            Assert.AreEqual(IzvorOsobe.Rucno, m.Izvor);
            UnosZadatka d = TmpIzmene.Unos(Svet.Vozovi(p, 2).Single());
            d.MasinovodjaID = 2;
            d.Polazak = p.Zadatak(n.RB).Polazak;
            StringAssert.Contains(i.Upisi(p, d).Greska, "u to vreme na drugom zadatku");

            // Ručno izabran mašinovođa ostaje i u novoj verziji plana.
            w.U.Fiksni = TmpIzmene.Fiksni(p, w.U);
            PlanTmp nov = w.Plan();
            ZadatakPlana z = Svet.Vozovi(nov, 1).Single();
            Assert.AreEqual(2, nov.Osoblje.Single(o => o.ZadatakRB == z.RB && o.Uloga == PonudaOsoblja.UlogaMasinovodja).DeSifra, Svet.Opis(nov));
        }

        [TestMethod]
        public void Rucna_manevra_i_trajanje()
        {
            Svet w = Mreza();
            w.Posao(1, 1, 4);
            TmpPlaner pl = w.Planer();
            PlanTmp p = pl.Napravi();
            IshodIzmene r = new TmpIzmene(pl).Upisi(p, new UnosZadatka { Vrsta = VrstaZadatka.Manevra, LokomotivaID = 200, OdID = 6, DoID = 6, Polazak = Svet.Sada.AddHours(2), TrajanjeMin = 90, ManevraOpis = "po potrebi izvlačenje sa IK „Luka“" });
            Assert.IsNull(r.Greska);
            pl.Preracunaj(p);
            ZadatakPlana z = p.Zadatak(r.ZadatakRB);
            Assert.AreEqual(90, z.TrajanjeMin);
            Assert.AreEqual(Svet.Sada.AddHours(2), z.Polazak);
            string t = new TmpTekst(p, x => "S" + x, x => "S" + x, new OpcijeTeksta { Osoblje = false }).Sve();
            StringAssert.Contains(t, "po potrebi radi izvlačenje sa IK „Luka“ (1 h 30 min)");
        }
    }
}
