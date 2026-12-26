using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Planiranje.TmpPlan;

namespace Saobracaj.Planiranje.Tests
{
    // Dorada v4, odeljak 4: smena se radi u stanici i u vreme koje odgovara vožnji i automobilima, a ne tačno u 07:00 i 19:00.
    [TestClass]
    public class SmenaTests
    {
        // Jedan voz S1 – S3 preko S2; prvi mašinovođa ima smenu do „kraj“, a drugi od „kraj“. Brzina voza je 40 km/h.
        private static Svet Voz(decimal doS2, decimal doS3, double kraj, int ojDrugog = 2)
        {
            Svet w = new Svet().Pruga(1, true, doS2, 1, 2).Pruga(2, true, doS3, 2, 3);
            w.Lok(100, Svet.Serija(1, true, 2000), 1);
            w.Posao(1, 1, 3);
            w.Masinovodja(10, 1, od: kraj - 12, doH: kraj);
            w.Masinovodja(20, ojDrugog, od: kraj, doH: kraj + 12, bezPruge: 1);
            return w;
        }

        private static List<MestoOsoblja> Posada(PlanTmp p) { return p.Osoblje.Where(m => m.Uloga == PonudaOsoblja.UlogaMasinovodja && m.LokomotivaID == 100).OrderBy(m => m.Od).ToList(); }

        private static string Opis(PlanTmp p) { return string.Join("; ", Posada(p).Select(q => q.DeSifra + " S" + q.StanicaOdID + " " + q.Od.ToString("HH:mm") + "-" + q.Do.ToString("HH:mm"))) + " | " + Svet.Opis(p); }

        [TestMethod]
        public void Smena_je_u_poslednjoj_stanici_i_pre_kraja_turnusa()
        {
            // Primer korisnika: pola sata pre kraja smene voz je u S2, a do S3 ima još 2 sata: smena je tu, ne čeka se kraj turnusa.
            Svet w = Voz(100, 80, 3);
            PlanTmp p = w.Plan();
            List<MestoOsoblja> m = Posada(p);
            CollectionAssert.AreEqual(new int?[] { 10, 20 }, m.Select(q => q.DeSifra).ToArray(), Opis(p));
            Assert.AreEqual(2, m[1].StanicaOdID);
            Assert.AreEqual(p.Zadatak(m[0].ZadatakRB).Dolazak.AddMinutes(10), m[1].Od, Opis(p));
            Assert.IsTrue(m[1].Od < Svet.Sada.AddHours(3), Opis(p));
            Assert.AreEqual("", Svet.Krsenja(p));
        }

        [TestMethod]
        public void Ko_stize_do_sat_vremena_posle_kraja_vozi_do_krajnje_stanice()
        {
            Svet w = Voz(100, 80, 4);
            PlanTmp p = w.Plan();
            Assert.AreEqual(10, Posada(p).Single().DeSifra, Opis(p));
            Assert.AreEqual("", Svet.Krsenja(p));
        }

        [TestMethod]
        public void Nova_posada_krece_iz_OJ_pre_turnusa_da_stigne_na_smenu()
        {
            // OJ druge posade je S4, sat vremena autom od S2.
            Svet w = Voz(100, 80, 3, 4);
            w.Pruga(3, true, 50, 2, 4).Put(1, 2, 110, 100).Put(2, 3, 90, 80).Put(2, 4, 60, 60).Put(1, 4, 150, 150).Put(1, 3, 190, 180).Put(3, 4, 140, 130);
            foreach (int s in new[] { 10, 20 }) w.Osoblje().Kontekst.Kvalifikacije.Add(new KvalifikacijaOsobe { DeSifra = s, Vrsta = "PRUGA", PrugaID = 3 });
            w.Auto(1, 4);
            PlanTmp p = w.Plan();
            List<MestoOsoblja> m = Posada(p);
            CollectionAssert.AreEqual(new int?[] { 10, 20 }, m.Select(q => q.DeSifra).ToArray(), Opis(p));
            Assert.AreEqual(p.Zadatak(m[0].ZadatakRB).Dolazak.AddMinutes(10), m[1].Od, Opis(p));
            PutovanjeOsobe dolazi = p.Putovanja.First(q => q.DeSifra == 20 && q.Svrha == SvrhaPuta.Dolazak);
            Assert.AreEqual(m[1].Od.AddMinutes(-10), dolazi.Dolazak);
            Assert.IsTrue(dolazi.Polazak < Svet.Sada.AddHours(3), "polazi pre početka turnusa");
            Assert.AreEqual(Svet.Sada.AddHours(15), m[1].SmenaDo, "kraj turnusa ostaje isti");
            Assert.AreEqual("", Svet.Krsenja(p));
        }

        [TestMethod]
        public void Smena_nije_ranije_od_dva_sata_pre_kraja_turnusa()
        {
            // U S2 je 2 h 20 min pre kraja, a do S3 ima 4 h: voz sačeka da ostanu dva sata.
            Svet w = Voz(40, 160, 3.4);
            PlanTmp p = w.Plan();
            List<MestoOsoblja> m = Posada(p);
            CollectionAssert.AreEqual(new int?[] { 10, 20 }, m.Select(q => q.DeSifra).ToArray(), Opis(p));
            Assert.AreEqual(Svet.Sada.AddHours(1.4), m[1].Od, Opis(p));
            Assert.AreEqual("", Svet.Krsenja(p));
        }

        [TestMethod]
        public void Lokomotiva_ciji_redovni_predje_na_drugu_odmah_je_slobodna_za_drugog()
        {
            // Samo 10 zna seriju druge lokomotive; kad na nju pređe, prvu preuzima 20 u istoj smeni.
            Svet w = new Svet().Pruga(1, true, 40, 1, 2).Pruga(2, false, 40, 2, 3).Pruga(3, true, 40, 2, 4);
            w.Lok(100, Svet.Serija(1, true, 2000), 1);
            w.Lok(200, Svet.Serija(2, false, 2000), 2);
            w.Posao(1, 1, 2); w.Posao(2, 2, 3); w.Posao(3, 2, 4);
            w.U.Parametri.Vrednosti["HORIZONT_H"] = 5;
            w.Masinovodja(10, 1);
            w.Masinovodja(20, 2, od: 1, bezSerije: 2);
            PlanTmp p = w.Plan();
            Assert.AreEqual(3, p.Mere.Isplanirano, Svet.Opis(p));
            Assert.AreEqual("", Svet.Krsenja(p));
        }

        [TestMethod]
        public void Mesto_smene_se_bira_gde_se_posada_smenjuje_istim_autom()
        {
            // I S2 (11:30) i S3 (12:30) su moguće za smenu do kraja turnusa u 13:36. Obojici je OJ u S2, a auto je tamo: smena je u S2, iako je S3 kasnije.
            Svet w = new Svet().Pruga(1, true, 80, 1, 2).Pruga(2, true, 40, 2, 3).Pruga(3, true, 120, 3, 4);
            w.Put(1, 2, 90, 80).Put(2, 3, 60, 60).Put(3, 4, 150, 120).Put(1, 3, 150, 140).Put(2, 4, 210, 180).Put(1, 4, 300, 260);
            w.Lok(100, Svet.Serija(1, true, 2000), 1);
            w.Posao(1, 1, 4);
            w.Masinovodja(10, 2, od: -6.4, doH: 5.6);
            w.Masinovodja(20, 2, od: 5.6, doH: 17.6, bezPruge: 1);
            w.Auto(1, 2);
            PlanTmp p = w.Plan();
            List<MestoOsoblja> m = Posada(p);
            CollectionAssert.AreEqual(new int?[] { 10, 20 }, m.Select(q => q.DeSifra).ToArray(), Opis(p));
            Assert.AreEqual(2, m[1].StanicaOdID, Opis(p));
            Assert.AreEqual(0, p.Mere.BezPovratka - p.Putovanja.Count(q => q.DeSifra == 20 && q.Nacin == NacinPuta.Nema && q.Svrha == SvrhaPuta.Povratak), Opis(p));
            Assert.AreEqual("", Svet.Krsenja(p));
        }

        [TestMethod]
        public void I_vozovodju_smenjuje_naredna_smena_pre_kraja_turnusa()
        {
            Svet w = Voz(100, 80, 3);
            foreach (string v in new[] { RadnaMestaTaska.PrijemUn, RadnaMestaTaska.PrijemGr, RadnaMestaTaska.PredajaGr, RadnaMestaTaska.Tranzit }) w.Osoblje().Pravila.Pravila.Add(new PraviloMesta { VrstaTaska = v, Uloga = PonudaOsoblja.UlogaVozovodja, RB = 2 });
            foreach (var x in new[] { new { S = 30, OJ = 1, Od = -9.0 }, new { S = 40, OJ = 2, Od = 3.0 } })
            {
                RadnikTmp r = w.Masinovodja(x.S, x.OJ, od: x.Od, doH: x.Od + 12);
                r.Osoba.Masinovodja = false;
                r.Osoba.Vozovodja = true;
            }
            PlanTmp p = w.Plan();
            List<MestoOsoblja> m = p.Osoblje.Where(q => q.Uloga == PonudaOsoblja.UlogaVozovodja).OrderBy(q => q.Od).ToList();
            CollectionAssert.AreEqual(new int?[] { 30, 40 }, m.Select(q => q.DeSifra).ToArray(), Opis(p) + " | " + string.Join("; ", m.Select(q => q.Razlog)));
            Assert.IsTrue(m[1].Od < Svet.Sada.AddHours(3), Opis(p));
            Assert.AreEqual("", Svet.Krsenja(p));
        }

        [TestMethod]
        public void Od_dvojice_jednako_blizu_ide_onaj_ko_na_kraju_stize_kuci()
        {
            // Obojici je S1 na 40 km; voz ide u S3, a tamo je OJ drugog.
            Svet w = new Svet().Pruga(1, true, 40, 1, 2).Pruga(2, true, 40, 1, 3).Put(1, 2, 40, 40).Put(1, 3, 40, 40).Put(2, 3, 80, 80);
            w.Lok(100, Svet.Serija(1, true, 2000), 1);
            w.Posao(1, 1, 3);
            w.Masinovodja(10, 2);
            w.Masinovodja(20, 3);
            w.Auto(1, 2);
            w.Auto(2, 3);
            TmpPlaner pl = w.Planer();
            PlanTmp p = pl.Napravi();
            List<ZadatakPlana> z = p.Zadaci.Where(q => !q.Stajanje).ToList();
            Assert.AreEqual(1, z.Count, Opis(p));
            z[0].Lokomotive[0].Vozac = 10;
            new TmpSmene(new TmpPosada(w.U, pl.Mreza, new TmpLjudi(w.U, pl.Mreza), w.U.Lokomotive), pl.Mreza, w.U.Parametri).Poboljsaj(z);
            Assert.AreEqual(20, z[0].Lokomotive[0].Vozac);
        }

        [TestMethod]
        public void Rad_duzi_od_13_sati_je_upozorenje()
        {
            Svet w = Voz(100, 80, 3);
            PlanTmp p = w.Plan();
            MestoOsoblja b = Posada(p)[1];
            Assert.IsFalse(TmpPrevozPlana.Upozorenja(p, w.U).Any(x => x.Razlog == TmpPrevozPlana.DugaSmena));
            ZadatakPlana z = p.Zadatak(b.ZadatakRB);
            z.Dolazak = b.Do = b.Od.AddHours(13.5);
            Assert.AreEqual(1, TmpPrevozPlana.Upozorenja(p, w.U).Count(x => x.Razlog == TmpPrevozPlana.DugaSmena));
        }

        [TestMethod]
        public void Provera_hvata_smenu_ko_je_mogao_do_krajnje_stanice()
        {
            Svet w = Voz(100, 80, 3);
            PlanTmp p = w.Plan();
            Assert.AreEqual("", Svet.Krsenja(p));
            MestoOsoblja a = Posada(p)[0];
            a.SmenaDo = p.Zadaci.Last(z => z.Voznja).Dolazak.AddMinutes(-50);
            Assert.IsTrue(TmpProvera.Proveri(p, w.U).Any(x => x.Razlog == "smena pre krajnje stanice"), Opis(p));
            a.SmenaDo = p.Zadaci.Last(z => z.Voznja).Dolazak.AddMinutes(-80);
            Assert.IsFalse(TmpProvera.Proveri(p, w.U).Any(x => x.Razlog == "smena pre krajnje stanice"), Opis(p));
        }

        [TestMethod]
        public void Provera_hvata_smenu_redovnih_ranije_od_dva_sata()
        {
            Svet w = Voz(40, 160, 3.4);
            PlanTmp p = w.Plan();
            MestoOsoblja b = Posada(p)[1];
            TimeSpan za = TimeSpan.FromHours(-0.3);
            b.Od += za;
            Assert.IsTrue(TmpProvera.Proveri(p, w.U).Any(x => x.Razlog == "smena redovnog"));
        }
    }
}
