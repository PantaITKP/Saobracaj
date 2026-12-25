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

        private static MasaNaRuti Masa(SerijaLok s, decimal uspon, int? vmax, decimal masa = 500)
        {
            var w = new Svet().Pruga(1, true, 40, uspon, vmax, 22.5m, 1, 2);
            return w.Planer().Moc.Dozvoljena(s, w.U.Kontekst.Graf.Najkraca(1, 2), masa);
        }

        // Pravilo v2: Vmax je gornja granica, pa je dozvoljena najveća masa iz reda, a brzina zavisi od mase.
        [TestMethod]
        public void Tezi_voz_sme_ali_sporije()
        {
            MasaNaRuti m = Masa(Tablica(100), 10, 100, 1200);
            Assert.AreEqual(1200m, m.DozvoljenaT);
            Assert.IsTrue(m.Moze(1200));
            Assert.AreEqual(30m, m.NajmanjaBrzina);
            Assert.AreEqual(80, m.Minuta[0], 0.01);
            Assert.IsTrue(m.ZbogMase);
            // Obrnuto čitanje reda, linearno između kolona: 1000 t je dve trećine puta od 30 do 60 km/h.
            Assert.AreEqual(50m, Masa(Tablica(100), 10, 100, 1000).NajmanjaBrzina);
        }

        [TestMethod]
        public void Ispod_najmanje_kolone_tablica_ne_dozvoljava()
        {
            Assert.IsFalse(Masa(Tablica(100), 10, 100, 1201).Moze(1201));
            Assert.IsFalse(Masa(Tablica(100), 10, 20, 1201).Moze(1201), "ni na deonici sa Vmax-om manjim od prve kolone");
            Assert.IsFalse(Masa(Tablica(100), 25, 100, 1).Moze(1), "uspon veći od svih u tablici");
        }

        [TestMethod]
        public void Brzina_nikad_nije_veca_od_Vmaxa_deonice_serije_ni_teretnog_voza()
        {
            Assert.AreEqual(60m, Masa(Tablica(100), 10, 60).NajmanjaBrzina);
            Assert.AreEqual(80m, Masa(Tablica(80), 10, 120).NajmanjaBrzina);
            Assert.AreEqual(100m, Masa(Tablica(140), 10, 120).NajmanjaBrzina);
            SerijaLok bez = Tablica(140);
            bez.Tablica.Clear();
            MasaNaRuti m = Masa(bez, 10, 120, 5000);
            Assert.IsTrue(m.Moze(5000) && m.BezTablice && m.DozvoljenaT == null, "serija bez tablice sme, masa nije proverena");
            Assert.AreEqual(100m, m.NajmanjaBrzina);
            Assert.IsTrue(m.Upozorenja.Any(x => x.StartsWith("Masa nije proverena")));
        }

        [TestMethod]
        public void Dve_lokomotive_zbir_puta_faktor_na_istoj_brzini()
        {
            var w = new Svet().Pruga(1, true, 40, 10, 100, 22.5m, 1, 2);
            var dve = new[] { Tablica(100), Tablica(100) };
            TmpVucnaMoc moc = w.Planer().Moc;
            MasaNaRuti m = moc.Dozvoljena(dve, w.U.Kontekst.Graf.Najkraca(1, 2), 1620);
            Assert.AreEqual(2160m, m.DozvoljenaT);
            Assert.AreEqual(60m, m.NajmanjaBrzina);
        }

        [TestMethod]
        public void Deonica_bez_Vmaxa_racuna_se_na_30_uz_upozorenje()
        {
            MasaNaRuti m = Masa(Tablica(100), 10, null);
            Assert.AreEqual(30m, m.NajmanjaBrzina);
            Assert.IsTrue(m.Upozorenja.Any(x => x.StartsWith("Vmax nije upisan")));
        }

        [TestMethod]
        public void Mala_brzina_se_planira_uz_upozorenje()
        {
            SerijaLok s = Tablica(100);
            s.Tablica.Add(new TackaTablice { TipTablice = "7b", UsponPromil = 10, BrzinaKmh = 20, OpterecenjeT = 1500 });
            MasaNaRuti m = Masa(s, 10, 100, 1500);
            Assert.IsTrue(m.Moze(1500));
            StringAssert.Contains(string.Join("|", m.Upozorenja), "Mala brzina: S1 – S2, uspon 10 ‰, 1500 t sme najviše 20 km/h");
        }

        [TestMethod]
        public void Uspon_se_uzima_u_smeru_voznje()
        {
            var w = new Svet().Pruga(1, true, 40, 10, 60, 22.5m, 1, 2);
            w.Veza(1, 2).MerodavniPad = 20;
            TmpVucnaMoc moc = w.Planer().Moc;
            Assert.AreEqual(1200m, moc.Dozvoljena(Tablica(100), w.U.Kontekst.Graf.Najkraca(1, 2)).DozvoljenaT);
            Assert.AreEqual(600m, moc.Dozvoljena(Tablica(100), w.U.Kontekst.Graf.Najkraca(2, 1)).DozvoljenaT);
        }

        [TestMethod]
        public void Opis_kaze_deonicu_uspon_masu_i_brzinu()
        {
            var w = new Svet().Pruga(1, true, 40, 10, 100, 22.5m, 1, 2);
            TmpVucnaMoc moc = w.Planer().Moc;
            var ruta = w.U.Kontekst.Graf.Najkraca(1, 2);
            var s = new[] { Tablica(100) };
            Func<decimal, string> opis = masa => moc.Opis(s, moc.Dozvoljena(s, ruta, masa), masa);
            StringAssert.Contains(opis(900), "dozvoljeno 1200 t, ograničava S1 – S2 (10 ‰, 30 km/h); sa 900 t najsporije S1 – S2: 10 ‰, 60 km/h zbog mase");
            StringAssert.Contains(opis(1300), "1300 t ne može ni na najmanjoj brzini iz tablice");
        }

        // Nalaz v1: voz koji ne može pri Vmax-u nije ulazio u plan iako sme da se vuče sporije.
        [TestMethod]
        public void Voz_pretezak_na_Vmaxu_ulazi_u_plan_i_traje_duze()
        {
            var w = new Svet().Pruga(1, true, 40, 10, 100, 22.5m, 1, 2, 3);
            w.Lok(100, Tablica(100), 1);
            w.Posao(1, 1, 3, 1200);
            PlanTmp p = w.Plan();
            ZadatakPlana z = Svet.Vozovi(p, 1).Single();
            Assert.AreEqual(165, z.TrajanjeMin, Svet.Opis(p));      // 80 km na 30 km/h + 5 min
            StringAssert.StartsWith(z.Trajanje.Opis, "računato");
            Assert.AreEqual("", Svet.Krsenja(p));
            z.Dolazak = z.Polazak.AddMinutes(40);
            StringAssert.Contains(string.Join(",", TmpProvera.Proveri(p, w.U).Select(x => x.Razlog)), "brže od Vmax");
        }

        [TestMethod]
        public void Uz_jednak_rezi_ide_lokomotiva_sa_kracom_voznjom()
        {
            var w = new Svet().Pruga(1, true, 60, 10, 100, 22.5m, 1, 2, 3);
            SerijaLok jaka = Svet.Serija(2, true, 2000);
            w.Lok(100, Tablica(100), 1);
            w.Lok(101, jaka, 1);
            w.Posao(1, 1, 3, 1200);
            PlanTmp p = w.Plan();
            Assert.AreEqual(101, Svet.Vozovi(p, 1).Single().Vucna, Svet.Opis(p));
        }

        [TestMethod]
        public void Na_pocetku_plana_voz_ceka_pripremu_a_rezi_ide_odmah()
        {
            var w = new Svet().Pruga(1, true, 40, 1, 2, 3);
            w.U.Parametri.Vrednosti.Remove("PRIPREMA_NA_POCETKU_MIN");
            w.Lok(100, Svet.Serija(1, true, 2000), 1);
            w.Lok(101, Svet.Serija(1, true, 2000), 2);
            w.Posao(1, 1, 2, 800, 9);
            w.Posao(2, 3, 2, 800, 9);
            PlanTmp p = w.Plan();
            Assert.AreEqual(Svet.Sada.AddMinutes(60), Svet.Vozovi(p, 1).Single().Polazak, Svet.Opis(p));
            Assert.AreEqual(Svet.Sada, p.Zadaci.Where(z => z.Vrsta == VrstaZadatka.Rezi).Min(z => z.Polazak), Svet.Opis(p));
            Assert.AreEqual("", Svet.Krsenja(p));
            ZadatakPlana v = Svet.Vozovi(p, 1).Single();
            v.Polazak = v.Polazak.AddMinutes(-20);
            StringAssert.Contains(string.Join(",", TmpProvera.Proveri(p, w.U).Select(x => x.Razlog)), "priprema na početku");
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
