using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.TmpPlan;

namespace Saobracaj.Planiranje.Tests
{
    [TestClass]
    public class AlgoritamTests
    {
        // Glavna pruga pod mrežom 1–6, sporedna bez mreže 3–7–8.
        private static Svet Mreza() { return new Svet().Pruga(1, true, 30, 1, 2, 3, 4, 5, 6).Pruga(2, false, 30, 3, 7, 8); }

        private static void Uredan(PlanTmp p)
        {
            Assert.AreEqual("", Svet.Krsenja(p), Svet.Opis(p));
            foreach (LokomotivaPlana l in p.Lokomotive)
            {
                ZadatakPlana pre = null;
                foreach (ZadatakPlana z in p.ZaLok(l.ID))
                {
                    Assert.AreEqual(pre == null ? l.StanicaID.Value : pre.DoID, z.OdID, "lanac " + l.Broj + ": " + Svet.Opis(p));
                    if (pre != null) Assert.IsTrue(z.Polazak >= pre.Dolazak, "dva mesta " + l.Broj + ": " + Svet.Opis(p));
                    if (l.Serija.Elektro && z.Voznja && z.Uloga(l.ID) != UlogaLok.PreveziSe) Assert.IsTrue(z.Deonice.All(d => d.Elektrificirana == true), "van mreže: " + Svet.Opis(p));
                    pre = z;
                }
            }
        }

        [TestMethod]
        public void Lanac_je_neprekinut_i_niko_nije_na_dva_mesta()
        {
            Svet w = Mreza();
            SerijaLok e = Svet.Serija(1, true, 1500), d = Svet.Serija(2, false, 1200);
            w.Lok(100, e, 1); w.Lok(101, e, 6); w.Lok(200, d, 3); w.Lok(201, d, 8);
            int[,] r = { { 1, 6 }, { 6, 1 }, { 2, 8 }, { 8, 4 }, { 5, 7 }, { 7, 3 }, { 4, 1 }, { 3, 6 }, { 1, 8 }, { 6, 2 } };
            for (int i = 0; i < r.GetLength(0); i++) w.Posao(10 + i, r[i, 0], r[i, 1], 700 + i * 60, 2 * i);
            PlanTmp p = w.Plan();
            Uredan(p);
            Assert.IsTrue(p.Mere.Isplanirano >= 7, Svet.Opis(p));
            Assert.AreEqual(p.Mere.Prevoza - p.Mere.Isplanirano, p.Problemi.Count(x => x.Vrsta == VrstaProblema.Neisplaniran && !string.IsNullOrEmpty(x.Razlog)));
        }

        [TestMethod]
        public void Elektricna_ne_ide_van_mreze()
        {
            Svet w = Mreza();
            w.Lok(100, Svet.Serija(1, true, 2000), 3);
            w.Posao(1, 3, 8);
            PlanTmp p = w.Plan();
            Assert.AreEqual(0, p.Mere.Isplanirano, Svet.Opis(p));
            Assert.AreEqual(RazlogNeisplaniranog.Mreza, p.Problemi.Single(x => x.Vrsta == VrstaProblema.Neisplaniran).Razlog);
        }

        [TestMethod]
        public void Pretezak_voz_prvo_jaca_lokomotiva()
        {
            Svet w = Mreza();
            w.Lok(100, Svet.Serija(1, true, 900), 1); w.Lok(101, Svet.Serija(1, true, 900), 1); w.Lok(110, Svet.Serija(3, true, 1600), 2);
            w.Posao(1, 1, 5, 1400);
            PlanTmp p = w.Plan();
            ZadatakPlana z = Svet.Vozovi(p, 1).Single();
            CollectionAssert.AreEqual(new[] { 110 }, z.Lokomotive.Select(l => l.LokomotivaID).ToArray(), Svet.Opis(p));
            Uredan(p);
        }

        [TestMethod]
        public void Pretezak_voz_bez_jace_ide_sa_dve()
        {
            Svet w = Mreza();
            w.Lok(100, Svet.Serija(1, true, 900), 1); w.Lok(101, Svet.Serija(1, true, 900), 1);
            w.Posao(1, 1, 5, 1400);
            PlanTmp p = w.Plan();
            ZadatakPlana z = Svet.Vozovi(p, 1).Single();
            Assert.AreEqual(2, z.Vucne.Count(), Svet.Opis(p));
            Assert.AreEqual(1620m, z.DozvoljenaT);
            Uredan(p);
        }

        [TestMethod]
        public void Pretezak_voz_bez_druge_lokomotive_se_deli()
        {
            Svet w = Mreza();
            w.Lok(100, Svet.Serija(1, true, 900), 1);
            w.Posao(1, 1, 3, 1400);
            PlanTmp p = w.Plan();
            List<ZadatakPlana> z = Svet.Vozovi(p, 1);
            CollectionAssert.AreEqual(new[] { 1, 2 }, z.Select(x => x.Poslovi[0].Deo).ToArray(), Svet.Opis(p));
            Assert.AreEqual(20, z.Sum(x => x.Poslovi[0].BrojKola));
            Assert.AreEqual(1, p.Mere.Isplanirano);
            Uredan(p);
        }

        [TestMethod]
        public void Plan_nije_prazan_kad_postoji_izvodljiv_posao()
        {
            Svet w = new Svet().Pruga(1, true, 80, 1, 2, 3, 4);
            w.Lok(100, Svet.Serija(1, true, 2000), 1);
            w.Posao(1, 4, 3);                       // 240 km reži za posao od 80 km
            PlanTmp p = w.Plan();
            Assert.AreEqual(1, p.Mere.Isplanirano, Svet.Opis(p));
            Assert.AreEqual(240m, p.Mere.ReziKm);
        }

        [TestMethod]
        public void Rezi_duzi_od_dozvoljenog_ostavlja_posao_sa_razlogom()
        {
            Svet w = new Svet().Pruga(1, true, 90, 1, 2, 3, 4);
            w.Lok(100, Svet.Serija(1, true, 2000), 1);
            w.Posao(1, 4, 3);
            PlanTmp p = w.Plan();
            Assert.AreEqual(RazlogNeisplaniranog.Rezi, p.Problemi.Single(x => x.Vrsta == VrstaProblema.Neisplaniran).Razlog);
        }

        [TestMethod]
        public void Prevoz_lokomotive_u_vozu_smanjuje_rezi()
        {
            // Dizel u 1 treba u 6 (posao 8→7 bez mreže je tamo); voz ide baš 1→6.
            Svet w = new Svet().Pruga(1, true, 30, 1, 2, 3, 4, 5, 6).Pruga(2, false, 30, 6, 7, 8);
            w.Lok(100, Svet.Serija(1, true, 2000), 1);
            w.Lok(200, Svet.Serija(2, false, 1000), 1);
            w.Posao(1, 1, 6, 1200);
            w.Posao(2, 6, 8, 700);
            PlanTmp p = w.Plan();
            Assert.AreEqual(2, p.Mere.Isplanirano, Svet.Opis(p));
            Assert.AreEqual(0m, p.Mere.ReziKm, Svet.Opis(p));
            Assert.AreEqual(UlogaLok.PreveziSe, Svet.Vozovi(p, 1).Single().Uloga(200), Svet.Opis(p));
            Uredan(p);
        }

        // Nalaz sa pravih podataka: deo voza sa lokomotivom u sastavu dobijao je trasu koja dozvoljava samo dužinu bez nje.
        [TestMethod]
        public void Trasa_dela_voza_odgovara_duzini_sa_lokomotivom_u_sastavu()
        {
            Svet w = new Svet().Pruga(1, true, 30, 1, 2, 3, 4, 5, 6).Pruga(2, false, 30, 5, 7, 8);
            w.Lok(100, Svet.Serija(1, true, 2000), 1);
            w.Lok(200, Svet.Serija(2, false, 1000), 2);
            w.Posao(1, 1, 6, 1200);
            w.Posao(2, 5, 8, 700);
            w.Trasa(1, "cela", 1, 6, 3000, 1000);
            w.Trasa(2, "kratka", 2, 5, 3000, 330);       // voz sa jednom lokomotivom ima 320 m, sa dve 340 m
            PlanTmp p = w.Plan();
            ZadatakPlana deo = Svet.Vozovi(p, 1).Single(z => z.Uloga(200) == UlogaLok.PreveziSe);
            Assert.AreEqual(340m, deo.DuzinaM, Svet.Opis(p));
            Assert.IsFalse(deo.Delovi.Any(d => d.TrasaBroj == "kratka"), Svet.Opis(p));
            Uredan(p);
        }

        [TestMethod]
        public void Kad_druga_lokomotiva_ostane_trase_i_dalje_odgovaraju_duzini()
        {
            Svet w = new Svet().Pruga(1, true, 30, 1, 2, 3, 4, 5, 6);
            w.Veza(1, 2).MerodavniUspon = 30;
            SerijaLok s = Svet.Serija(1, true, 600);
            foreach (int v in new[] { 20, 100 }) s.Tablica.Add(new Saobracaj.Planiranje.Podaci.TackaTablice { TipTablice = "7b", UsponPromil = 5, BrzinaKmh = v, OpterecenjeT = 1200 });
            w.Lok(100, s, 1);
            w.Lok(200, s, 1);
            w.Posao(1, 1, 6, 1000);
            w.Trasa(1, "kratka", 2, 6, 3000, 310);       // voz ima 320 m i sa jednom lokomotivom
            PlanTmp p = w.Plan();
            List<ZadatakPlana> z = Svet.Vozovi(p, 1);
            Assert.AreEqual(2, z.Count, Svet.Opis(p));
            Assert.IsFalse(z.SelectMany(x => x.Delovi).Any(d => d.TrasaBroj == "kratka"), Svet.Opis(p));
            Uredan(p);
        }

        [TestMethod]
        public void Lokomotiva_koja_se_prevozi_ulazi_u_masu_voza()
        {
            Svet w = new Svet().Pruga(1, true, 30, 1, 2, 3, 4, 5, 6).Pruga(2, false, 30, 6, 7, 8);
            w.Lok(100, Svet.Serija(1, true, 1250), 1);      // 1200 t kola + 80 t lokomotiva je previše
            w.Lok(200, Svet.Serija(2, false, 1000), 1);
            w.Posao(1, 1, 6, 1200);
            w.Posao(2, 6, 8, 700);
            PlanTmp p = w.Plan();
            Assert.IsNull(Svet.Vozovi(p, 1).Single().Uloga(200), Svet.Opis(p));
            Uredan(p);
        }

        [TestMethod]
        public void Pauza_samo_posle_prevoza_kola_u_krajnju_stanicu()
        {
            Svet w = Mreza();
            w.Lok(100, Svet.Serija(1, true, 2000), 1);
            w.Posao(1, 2, 4, 800, 9);
            w.Posao(2, 4, 6, 800, 1);
            PlanTmp p = w.Plan();
            List<ZadatakPlana> z = Svet.Voznje(p, 100);
            Assert.AreEqual("REZI,PREVOZ,PREVOZ", string.Join(",", z.Select(x => x.Vrsta)), Svet.Opis(p));
            Assert.AreEqual(Svet.Sada, z[0].Polazak, "nema pauze pre prvog putovanja");
            Assert.AreEqual(z[0].Dolazak, z[1].Polazak, "nema pauze posle reži vožnje");
            Assert.AreEqual(z[1].Dolazak.AddMinutes(30), z[2].Polazak, "30 min posle prevoza");
        }

        [TestMethod]
        public void U_usputnoj_stanici_nema_pauze()
        {
            // Voz 1→8 od 3 ide bez mreže: ako se lokomotiva menja u 3, tamo nema pauze.
            Svet w = new Svet().Pruga(1, true, 40, 1, 2, 3).Pruga(2, false, 40, 3, 7, 8);
            w.Lok(100, Svet.Serija(1, true, 2000), 1);
            w.Lok(200, Svet.Serija(2, false, 2000), 3);
            w.Posao(1, 1, 8);
            PlanTmp p = w.Plan();
            List<ZadatakPlana> z = Svet.Vozovi(p, 1);
            Assert.AreEqual(2, z.Count, Svet.Opis(p));
            Assert.AreEqual(3, z[0].DoID);
            Assert.AreEqual(0, z[0].PauzaMin);
            Assert.AreEqual(z[0].Dolazak, z[1].Polazak);
            Assert.AreEqual(30, z[1].PauzaMin);
            Uredan(p);
        }

        [TestMethod]
        public void Lokomotiva_van_stanice_prvo_ide_rezi_do_najblize()
        {
            Svet w = Mreza();
            LokomotivaPlana l = w.Lok(100, Svet.Serija(1, true, 2000), 1);
            l.KmDoStanice = 12;
            w.Posao(1, 1, 3);
            PlanTmp p = w.Plan();
            List<ZadatakPlana> z = Svet.Voznje(p, 100);
            Assert.AreEqual(VrstaZadatka.Rezi, z[0].Vrsta, Svet.Opis(p));
            Assert.AreEqual(1, z[0].DoID);
            Assert.AreEqual(12m, z[0].Km);
            Assert.IsTrue(z[1].Polazak >= z[0].Dolazak);
            // U stanici (do 2 km) toga nema.
            Svet w2 = Mreza();
            w2.Lok(100, Svet.Serija(1, true, 2000), 1).KmDoStanice = 1.9m;
            w2.Posao(1, 1, 3);
            Assert.AreEqual(VrstaZadatka.Prevoz, Svet.Voznje(w2.Plan(), 100)[0].Vrsta);
        }

        [TestMethod]
        public void Posao_iz_iste_stanice_ima_prednost_nad_starijim_iz_druge()
        {
            Svet w = Mreza();
            w.Lok(100, Svet.Serija(1, true, 2000), 2);
            w.Posao(1, 1, 3, 800, 200);     // stoji osam dana, ali u susednoj stanici
            w.Posao(2, 2, 5, 800, 0.1);
            PlanTmp p = w.Plan();
            Assert.AreEqual(2, Svet.Voznje(p, 100)[0].Poslovi.Single().JobID, Svet.Opis(p));
            Uredan(p);
        }

        [TestMethod]
        public void Posao_cija_kola_jos_nisu_stigla_ne_krece_pre_vremena()
        {
            Svet w = Mreza();
            w.Lok(100, Svet.Serija(1, true, 2000), 1);
            PrevozPosla x = w.Posao(1, 1, 3, 800, -4);
            x.RaspolozivOd = x.Merodavno;
            PlanTmp p = w.Plan();
            Assert.AreEqual(Svet.Sada.AddHours(4), Svet.Vozovi(p, 1).Single().Polazak, Svet.Opis(p));
        }

        [TestMethod]
        public void Isti_ulaz_daje_isti_plan()
        {
            Func<string> plan = () =>
            {
                Svet w = Mreza();
                w.Lok(100, Svet.Serija(1, true, 1500), 1); w.Lok(101, Svet.Serija(1, true, 1500), 5); w.Lok(200, Svet.Serija(2, false, 1200), 7);
                int[,] r = { { 1, 6 }, { 6, 1 }, { 2, 8 }, { 8, 4 }, { 5, 7 }, { 7, 3 }, { 4, 1 }, { 3, 6 } };
                for (int i = 0; i < r.GetLength(0); i++) w.Posao(10 + i, r[i, 0], r[i, 1], 700 + i * 90, i);
                return Svet.Opis(w.Plan());
            };
            Assert.AreEqual(plan(), plan());
        }

        [TestMethod]
        public void Zakljucan_zadatak_ostaje_a_uklonjen_se_ne_vraca()
        {
            Svet w = Mreza();
            w.Lok(100, Svet.Serija(1, true, 2000), 1); w.Lok(101, Svet.Serija(1, true, 2000), 1);
            w.Posao(1, 1, 4); w.Posao(2, 1, 5); w.Posao(3, 5, 2);
            PlanTmp p = w.Plan();
            Assert.AreEqual(3, p.Mere.Isplanirano, Svet.Opis(p));
            ZadatakPlana z = Svet.Vozovi(p, 1).Single().Kopija();
            z.Zakljucan = true;
            z.Polazak = z.Polazak.AddHours(3); z.Dolazak = z.Dolazak.AddHours(3);
            w.U.Fiksni.Add(z);
            w.U.Izuzeci.Add(new IzuzetakPlana { Vrsta = "ZADATAK", JobID = 2, Grupa = 1 });
            PlanTmp n = w.Plan();
            ZadatakPlana isti = Svet.Vozovi(n, 1).Single();
            Assert.AreEqual(z.Polazak, isti.Polazak, Svet.Opis(n));
            Assert.AreEqual(z.Vucna, isti.Vucna);
            Assert.IsTrue(isti.Zakljucan);
            Assert.AreEqual(0, Svet.Vozovi(n, 2).Count);
            Assert.AreEqual(RazlogNeisplaniranog.Izostavljen, n.Problemi.Single(x => x.JobID == 2).Razlog);
            Uredan(n);
        }

        // Nalaz sa pravih podataka (v7, najava 07:00): obilazak oko zatvora je birao trasu bez obzira na dužinu voza.
        [TestMethod]
        public void Obilazak_oko_zatvora_postuje_duzinu_trase()
        {
            var w = new Svet().Pruga(1, false, 40, 1, 2, 3, 4).Pruga(2, false, 60, 2, 5, 3);
            w.Lok(100, Svet.Serija(1, false, 2000), 1);
            w.Posao(1, 1, 4).DuzinaM = 540;
            w.Trasa(1, "57451", 2, 5, 3000, 550);
            w.U.Kontekst.Telegrami.Add(new TelegramOP { ID = 1, Broj = "1", PrugaID = 1, OdID = 2, DoID = 3, Vrsta = "ZATVOR", Kolosek = "pruga", VaziOd = Svet.Sada.AddHours(-3), VaziDo = Svet.Sada.AddHours(15) });
            PlanTmp p = w.Plan();
            Assert.AreEqual("", Svet.Krsenja(p));
            List<ZadatakPlana> v = Svet.Vozovi(p, 1);
            Assert.IsTrue(v.Count > 0 && v.All(z => z.Delovi.All(d => d.TrasaID != 1)), Svet.Opis(p));
        }

        [TestMethod]
        public void Zatvorena_pruga_se_obilazi_ili_ceka()
        {
            Svet w = Mreza();
            w.Lok(100, Svet.Serija(1, true, 2000), 1);
            w.U.Kontekst.Telegrami.Add(new TelegramOP { ID = 1, Broj = "1", PrugaID = 1, OdID = 2, DoID = 3, Vrsta = "ZATVOR", Kolosek = "pruga", VaziOd = Svet.Sada.AddHours(-3), VaziDo = Svet.Sada.AddHours(4) });
            w.Posao(1, 1, 4);
            PlanTmp p = w.Plan();
            Uredan(p);
            ZadatakPlana z = Svet.Vozovi(p, 1).Single();
            Assert.IsTrue(z.Prolasci().First(x => x.Key == 2).Value >= Svet.Sada.AddHours(4), Svet.Opis(p));
        }

        // Do zaključanog voza lokomotiva kreće na vreme da prođe pre zatvora ili posle njega.
        [TestMethod]
        public void Rezi_do_zakljucanog_zadatka_ne_ide_kroz_zatvor()
        {
            Svet w = new Svet().Pruga(1, true, 60, 1, 2, 3, 4);
            w.Lok(100, Svet.Serija(1, true, 2000), 1);
            w.Posao(1, 3, 4);
            ZadatakPlana z = Svet.Vozovi(w.Plan(), 1).Single().Kopija();
            z.Zakljucan = true;
            z.Dolazak = Svet.Sada.AddHours(12) + (z.Dolazak - z.Polazak); z.Polazak = Svet.Sada.AddHours(12);
            w.U.Fiksni.Add(z);
            w.U.Kontekst.Telegrami.Add(new TelegramOP { ID = 1, Broj = "1", PrugaID = 1, OdID = 1, DoID = 2, Vrsta = "ZATVOR", VaziOd = Svet.Sada.AddHours(6), VaziDo = Svet.Sada.AddHours(16) });
            PlanTmp n = w.Plan();
            Assert.AreEqual("", Svet.Krsenja(n), Svet.Opis(n));
            Assert.AreEqual(Svet.Sada.AddHours(12), Svet.Vozovi(n, 1).Single().Polazak, Svet.Opis(n));
        }

        // Preračun pravi reži vožnje ponovo: i tada čekaju kraj zatvora, kao u računu.
        [TestMethod]
        public void Preracun_ne_vodi_kroz_zatvorenu_prugu()
        {
            foreach (int posao in new[] { 1, 3 })            // voz od početne stanice; reži do voza
            {
                Svet w = new Svet().Pruga(1, true, 60, 1, 2, 3, 4);
                w.Lok(100, Svet.Serija(1, true, 2000), 1);
                w.Posao(1, posao, 4);
                w.U.Kontekst.Telegrami.Add(new TelegramOP { ID = 1, Broj = "1", PrugaID = 1, OdID = 1, DoID = 2, Vrsta = "ZATVOR", VaziOd = Svet.Sada.AddHours(-3), VaziDo = Svet.Sada.AddHours(4) });
                TmpPlaner pl = w.Planer();
                PlanTmp p = pl.Napravi();
                Assert.AreEqual("", Svet.Krsenja(p), Svet.Opis(p));
                string pre = Svet.Opis(p);
                pl.Preracunaj(p);
                Assert.AreEqual(pre, Svet.Opis(p));
                Assert.AreEqual("", Svet.Krsenja(p));
            }
        }

        [TestMethod]
        public void Rucna_izmena_pomera_vremena_i_prijavljuje_krsenje()
        {
            Svet w = Mreza();
            w.Lok(100, Svet.Serija(1, true, 2000), 1);
            LokomotivaPlana slaba = w.Lok(101, Svet.Serija(3, true, 500), 1);
            w.Posao(1, 1, 4); w.Posao(2, 4, 6);
            TmpPlaner pl = w.Planer();
            PlanTmp p = pl.Napravi();
            ZadatakPlana prvi = Svet.Vozovi(p, 1).Single(), drugi = Svet.Vozovi(p, 2).Single();
            prvi.Polazak = prvi.Polazak.AddHours(2); prvi.Dolazak = prvi.Dolazak.AddHours(2); prvi.Rucno = true;
            pl.Preracunaj(p);
            Assert.AreEqual(prvi.Dolazak.AddMinutes(30), Svet.Vozovi(p, 2).Single().Polazak, Svet.Opis(p));
            Assert.AreEqual("", Svet.Krsenja(p));
            // Slabija lokomotiva: dozvoljeno, ali se kršenje mase prikazuje.
            string greska;
            ZadatakPlana nov = TmpDopuna.Novi(VrstaZadatka.Prevoz, w.U.Prevozi[0], new[] { slaba }, 1, 4, Svet.Sada, w.U, pl.Mreza, pl.Moc, out greska);
            p.Zadaci.Remove(prvi);
            p.Zadaci.Add(nov);
            pl.Preracunaj(p);
            StringAssert.Contains(Svet.Krsenja(p), "masa: Voz 800 t, a dozvoljeno je 500 t");
        }

        [TestMethod]
        public void Nezavisna_provera_nalazi_podmetnute_greske()
        {
            Svet w = Mreza();
            w.Lok(100, Svet.Serija(1, true, 2000), 1);
            w.Posao(1, 1, 4); w.Posao(2, 4, 6);
            TmpPlaner pl = w.Planer();
            PlanTmp p = pl.Napravi();
            Func<Action<PlanTmp>, string> los = a =>
            {
                var q = new PlanTmp { Od = p.Od, Do = p.Do, Lokomotive = p.Lokomotive, Zadaci = p.Zadaci.Select(z => z.Kopija()).ToList() };
                a(q);
                return string.Join(",", TmpProvera.Proveri(q, w.U).Select(x => x.Razlog));
            };
            Assert.AreEqual("", los(q => { }));
            StringAssert.Contains(los(q => { ZadatakPlana z = Svet.Vozovi(q, 2)[0]; z.Polazak = z.Polazak.AddHours(-3); }), "na dva mesta");
            StringAssert.Contains(los(q => { ZadatakPlana z = Svet.Vozovi(q, 2)[0]; z.Polazak = z.Polazak.AddMinutes(-20); }), "pauza");
            StringAssert.Contains(los(q => q.Zadaci.Remove(Svet.Vozovi(q, 1)[0])), "lanac stanica");
            StringAssert.Contains(los(q => { ZadatakPlana z = Svet.Vozovi(q, 1)[0]; z.Poslovi = new List<JobNaZadatku> { new JobNaZadatku { JobID = 1, Grupa = 1, BrutoT = 5000 } }; }), "masa");
            w.Veza(2, 3).Elektrificirana = false;
            StringAssert.Contains(los(q => { }), "van kontaktne mreže");
        }

        [TestMethod]
        public void Redosled_spiska_najduze_stoji_prvi_bez_vremena_na_kraju()
        {
            var w = new Svet();
            w.Posao(1, 1, 2, 800, 2); w.Posao(2, 1, 2, 800, 50); w.Posao(3, 1, 2).Merodavno = null; w.Posao(4, 1, 2, 800, -3);
            PrevozPosla stari = w.Posao(5, 1, 2); stari.Merodavno = null; stari.Kreirano = Svet.Sada.AddDays(-9);
            CollectionAssert.AreEqual(new[] { 2, 1, 4, 5, 3 }, TmpSpisak.Poredak(w.U.Prevozi).Select(p => p.JobID).ToArray());
        }

        [TestMethod]
        public void Prevozi_iz_posla_po_grupama()
        {
            var j = new PosaoTmp { ID = 7, Vrsta = "UVOZ", S1 = 1, S2 = 2, S3 = 3, ETA1 = Svet.Sada.AddHours(2), Kreirano = Svet.Sada };
            j.Stanje[0] = "NAJAVLJENO"; j.Stanje[1] = "STIGLA";
            j.Bruto[0] = 900; j.BrojKola[0] = 20;
            List<PrevozPosla> l = TmpPoslovi.Prevozi(new[] { j }, Svet.Sada);
            PrevozPosla g1 = l.Single(p => p.Grupa == 1), g2 = l.Single(p => p.Grupa == 2);
            Assert.AreEqual(Svet.Sada.AddHours(2), g1.RaspolozivOd);
            Assert.AreEqual(2, g2.OdID); Assert.AreEqual(3, g2.DoID);
            Assert.IsTrue(g2.CekaGrupu1);
            CollectionAssert.AreEqual(new[] { "masa", "broj kola" }, g2.Nedostaje);
            j.Stanje[1] = "CEKA";
            Assert.AreEqual(1, TmpPoslovi.Prevozi(new[] { j }, Svet.Sada).Count);
            j.Vrsta = "TRANZIT"; j.Stanje[1] = null;
            Assert.AreEqual(3, TmpPoslovi.Prevozi(new[] { j }, Svet.Sada).Single().DoID);
        }

        [TestMethod]
        public void Manevra_se_predlaze_za_utovarno_mesto()
        {
            Svet w = Mreza();
            w.Lok(100, Svet.Serija(1, true, 2000), 1);
            w.Lok(200, Svet.Serija(2, false, 1000), 4);
            w.Posao(1, 1, 4).UtovarnoMesto = "IK Naziv";
            PlanTmp p = w.Plan();
            ZadatakPlana m = p.Zadaci.Single(z => z.Vrsta == VrstaZadatka.Manevra);
            Assert.AreEqual(200, m.Vucna);
            Assert.IsTrue(m.Predlog);
            Assert.AreEqual("postavku 20 Ea tov. (ID 1) na IK „Naziv“", m.ManevraOpis);
            Uredan(p);
        }
    }
}
