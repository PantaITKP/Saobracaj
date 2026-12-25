using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.TmpPlan;

namespace Saobracaj.Planiranje.Tests
{
    [TestClass]
    public class MasaITraseTests
    {
        // 10 ‰: 30 km/h 1200 t, 60 km/h 900 t, 100 km/h 500 t; 20 ‰: samo 30 km/h 600 t.
        private static SerijaLok Tablica(decimal vmax)
        {
            SerijaLok s = Svet.Serija(1, true, 0);
            s.VmaxKmh = vmax;
            s.Tablica.Clear();
            Action<int, int, int> t = (u, v, q) => s.Tablica.Add(new TackaTablice { TipTablice = "7b", UsponPromil = u, BrzinaKmh = v, OpterecenjeT = q });
            t(10, 30, 1200); t(10, 60, 900); t(10, 100, 500); t(20, 30, 600);
            return s;
        }

        private static MasaNaRuti Masa(SerijaLok s, decimal uspon, int? vmax)
        {
            var w = new Svet().Pruga(1, true, 40, uspon, vmax, 22.5m, 1, 2);
            return w.Planer().Moc.Dozvoljena(s, w.U.Kontekst.Graf.Najkraca(1, 2));
        }

        [TestMethod]
        public void Brzina_je_Vmax_deonice_ogranicen_Vmaxom_lokomotive()
        {
            Assert.AreEqual(900m, Masa(Tablica(100), 10, 60).DozvoljenaT);
            Assert.AreEqual(500m, Masa(Tablica(100), 10, 120).DozvoljenaT);
            Assert.AreEqual(900m, Masa(Tablica(60), 10, 120).DozvoljenaT);
        }

        [TestMethod]
        public void Deonica_bez_Vmaxa_racuna_se_na_30_uz_upozorenje()
        {
            MasaNaRuti m = Masa(Tablica(100), 10, null);
            Assert.AreEqual(1200m, m.DozvoljenaT);
            Assert.IsTrue(m.Upozorenja.Any(x => x.StartsWith("Vmax nije upisan")));
        }

        [TestMethod]
        public void Brzina_van_tablice_uzima_najvecu_koju_tablica_ima()
        {
            MasaNaRuti m = Masa(Tablica(100), 20, 100);
            Assert.AreEqual(600m, m.DozvoljenaT);
            Assert.AreEqual(30m, m.Brzina);
            Assert.IsTrue(m.DoBrzine);
        }

        [TestMethod]
        public void Uspon_se_uzima_u_smeru_voznje()
        {
            var w = new Svet().Pruga(1, true, 40, 10, 60, 22.5m, 1, 2);
            w.Veza(1, 2).MerodavniPad = 20;
            TmpVucnaMoc moc = w.Planer().Moc;
            Assert.AreEqual(900m, moc.Dozvoljena(Tablica(100), w.U.Kontekst.Graf.Najkraca(1, 2)).DozvoljenaT);
            Assert.AreEqual(600m, moc.Dozvoljena(Tablica(100), w.U.Kontekst.Graf.Najkraca(2, 1)).DozvoljenaT);
        }

        [TestMethod]
        public void Kada_je_pretezak_opis_kaze_do_koje_brzine_bi_smela()
        {
            var w = new Svet().Pruga(1, true, 40, 10, 100, 22.5m, 1, 2);
            TmpVucnaMoc moc = w.Planer().Moc;
            var ruta = w.U.Kontekst.Graf.Najkraca(1, 2);
            string t = moc.Opis(Tablica(100), moc.Dozvoljena(Tablica(100), ruta), ruta, 900);
            StringAssert.Contains(t, "dozvoljeno 500 t, ograničava S1 – S2");
            StringAssert.Contains(t, "900 t bi smela da vuče do 60 km/h");
        }

        [TestMethod]
        public void Preteska_lokomotiva_ne_ide_na_deonicu_ni_kad_se_prevozi()
        {
            var w = new Svet().Pruga(1, false, 20, 5, 60, 18m, 1, 2, 3);
            LokomotivaPlana teska = w.Lok(100, Svet.Serija(1, false, 2000, 22), 1);
            w.Lok(200, Svet.Serija(2, false, 2000, 16), 1);
            w.Posao(1, 1, 3);
            w.Posao(2, 3, 1);
            PlanTmp p = w.Plan();
            Assert.AreEqual(2, p.Mere.Isplanirano, Svet.Opis(p));
            Assert.IsFalse(p.Zadaci.Any(z => z.Voznja && z.Uloga(teska.ID) != null), Svet.Opis(p));
            Assert.AreEqual("", Svet.Krsenja(p));
        }

        [TestMethod]
        public void Osovinsko_bez_podatka_u_registru_ide_po_klasi_pruge()
        {
            var w = new Svet().Pruga(1, false, 20, 1, 2);
            w.Veza(1, 2).OsovinskoT = null;
            w.Veza(1, 2).Klasa = "C3";
            TmpMreza m = w.Planer().Mreza;
            Assert.IsNotNull(m.Rezi(1, 2, KlasaVoza.Za(Svet.Serija(1, false, 1000, 20))));
            Assert.IsNull(m.Rezi(1, 2, KlasaVoza.Za(Svet.Serija(2, false, 1000, 21))));
        }

        [TestMethod]
        public void Susedne_deonice_bez_trase_su_jedan_ad_hoc_zahtev()
        {
            var w = new Svet().Pruga(1, true, 20, 1, 2, 3, 4, 5);
            w.Trasa(1, "45001", 1, 2);
            w.Trasa(2, "45002", 4, 5);
            List<DeoPuta> d = w.Planer().Mreza.Voz(1, 5, new KlasaVoza { Elektro = true, Osovinsko = 20 }, 800, 320)[0].Delovi;
            Assert.AreEqual(3, d.Count);
            DeoPuta ad = d.Single(x => x.BezTrase);
            Assert.AreEqual(2, ad.OdID);
            Assert.AreEqual(4, ad.DoID);
            Assert.AreEqual(40m, ad.Km);
            Assert.AreEqual("45001", d[0].TrasaBroj);
            Assert.AreEqual("45002", d[2].TrasaBroj);
        }

        [TestMethod]
        public void Trasa_sa_manjom_masom_ili_duzinom_se_ne_koristi()
        {
            var w = new Svet().Pruga(1, true, 20, 1, 2);
            w.Trasa(1, "M", 1, 2, masa: 700);
            w.Trasa(2, "D", 1, 2, duzina: 250);
            Assert.IsTrue(w.Planer().Mreza.Voz(1, 2, new KlasaVoza(), 800, 320)[0].Delovi.Single().BezTrase);
        }

        [TestMethod]
        public void Zeljeni_polazak_ad_hoc_dela_je_vreme_prolaska()
        {
            var w = new Svet().Pruga(1, true, 40, 1, 2, 3);
            w.Trasa(1, "45001", 1, 2);
            w.Lok(100, Svet.Serija(1, true, 2000), 1);
            w.Posao(1, 1, 3);
            ZadatakPlana z = Svet.Vozovi(w.Plan(), 1).Single();
            DeoPuta ad = z.Delovi.Single(d => d.BezTrase);
            Assert.AreEqual(z.Polazak.AddMinutes(60), ad.ZeljeniPolazak);
        }

        [TestMethod]
        public void Deljenje_ide_po_stvarnim_kolima_redom()
        {
            var p = new PrevozPosla { JobID = 1, BrutoT = 300, BrojKola = 4 };
            foreach (decimal b in new[] { 90m, 60m, 60m, 90m }) p.Kola.Add(new KolaTeretnice { RB = p.Kola.Count + 1, Tara = 20, Neto = b - 20, Duzina = 15 });
            var d = TmpAlgoritam.Podeli(p, 160);
            Assert.AreEqual(2, d.Count);
            Assert.AreEqual(150m, d[0].Item2); Assert.AreEqual(2, d[0].Item1);
            Assert.AreEqual(150m, d[1].Item2);
            // Bez teretnice: srazmerno broju kola.
            p.Kola.Clear();
            d = TmpAlgoritam.Podeli(p, 160);
            CollectionAssert.AreEqual(new[] { 2, 2 }, d.Select(x => x.Item1).ToArray());
            Assert.IsNull(TmpAlgoritam.Podeli(p, 50));
        }
    }
}
