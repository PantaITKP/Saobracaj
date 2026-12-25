using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Planiranje.TmpPlan;

namespace Saobracaj.Planiranje.Tests
{
    [TestClass]
    public class OsobljeTests
    {
        // Voz 1→4 (4 × 30 km); OJ mogu biti i na kraku 1–11–12–13–14 (po 30 km: 30, 60, 90, 120).
        private static Svet Mreza()
        {
            Svet w = new Svet().Pruga(1, true, 30, 1, 2, 3, 4).Pruga(2, true, 30, 1, 11, 12, 13, 14);
            w.Lok(100, Svet.Serija(1, true, 2000), 1);
            w.Posao(1, 1, 4);
            return w;
        }

        private static List<MestoOsoblja> Posada(PlanTmp p, int posao = 1)
        {
            int rb = Svet.Vozovi(p, posao)[0].RB;
            return p.Osoblje.Where(m => m.ZadatakRB == rb && m.Uloga == PonudaOsoblja.UlogaMasinovodja).OrderBy(m => m.Od).ToList();
        }

        private static MestoOsoblja Prvi(Svet w) { return Posada(w.Plan())[0]; }

        [TestMethod]
        public void Korak1_redovni_iz_najblize_OJ()
        {
            Svet w = Mreza();
            w.Masinovodja(10, 11); w.Masinovodja(11, 1); w.Masinovodja(12, 1, "DEZURSTVO");
            MestoOsoblja m = Prvi(w);
            Assert.AreEqual(11, m.DeSifra);
            Assert.AreEqual(1, m.Korak);
            Assert.AreEqual(1, m.OJStanicaID);
            Assert.AreEqual(0m, m.UdaljenostKm);
            Assert.IsFalse(m.Predlog);
        }

        [TestMethod]
        public void Dezurni_u_istoj_stanici_ispred_redovnog_na_90_km()
        {
            Svet w = Mreza();
            // Najbliža redovna OJ je 11 (ne zna prugu), a sledeći redovni je na 90 km.
            w.Masinovodja(10, 11, bezPruge: 1); w.Masinovodja(11, 13); w.Masinovodja(12, 1, "DEZURSTVO");
            MestoOsoblja m = Prvi(w);
            Assert.AreEqual(12, m.DeSifra);
            Assert.AreEqual(2, m.Korak);
            Assert.AreEqual(20, m.KrugKm);
            Assert.AreEqual(IzvorOsobe.Dezurstvo, m.Izvor);
            Assert.IsTrue(m.Predlog);
        }

        [TestMethod]
        public void Dezurni_u_istoj_stanici_ispred_jedinog_redovnog_na_90_km()
        {
            Svet w = Mreza();
            w.Masinovodja(11, 13); w.Masinovodja(12, 1, "DEZURSTVO");
            Assert.AreEqual(12, Prvi(w).DeSifra);
        }

        [TestMethod]
        public void U_koraku_2_blizi_ima_prednost_bez_obzira_na_vrstu()
        {
            Svet w = Mreza();
            w.Masinovodja(20, 12, "DEZURSTVO"); w.Masinovodja(21, 11, "NA_POZIV");
            MestoOsoblja m = Prvi(w);
            Assert.AreEqual(21, m.DeSifra);
            Assert.AreEqual(50, m.KrugKm);
        }

        [TestMethod]
        public void Korak3_redovni_iz_kruga_kad_dezurni_ne_mogu()
        {
            Svet w = Mreza();
            w.Masinovodja(10, 11, bezSerije: 1); w.Masinovodja(11, 13); w.Masinovodja(12, 1, "DEZURSTVO", bezPruge: 1);
            MestoOsoblja m = Prvi(w);
            Assert.AreEqual(11, m.DeSifra);
            Assert.AreEqual(3, m.Korak);
            Assert.AreEqual(100, m.KrugKm);
        }

        [TestMethod]
        public void Korak4_nema_nikoga_do_100_km()
        {
            Svet w = Mreza();
            w.Masinovodja(10, 11, bezPruge: 1); w.Masinovodja(12, 1, "DEZURSTVO", bezPruge: 1); w.Masinovodja(13, 12);
            w.Masinovodja(14, 14);          // 120 km
            w.Osoblje().Kontekst.Odsustva.Add(new OdsustvoOsobe { DeSifra = 13, Vrsta = "GO", Od = Svet.Sada.Date, Do = Svet.Sada.Date });
            PlanTmp p = w.Plan();
            MestoOsoblja m = Posada(p)[0];
            Assert.IsTrue(m.Nedostaje);
            Assert.AreEqual("3 u krugu od 100 km: 2 ne znaju prugu, 1 odsutan", m.Razlog);
            Assert.IsTrue(p.Problemi.Any(x => x.Vrsta == VrstaProblema.Osoblje && x.Razlog == "NEDOSTAJE mašinovođa"));
            Assert.AreEqual(1, p.Mere.BezMasinovodje);
        }

        [TestMethod]
        public void Bez_serije_ili_bez_jedne_deonice_pruge_se_ne_predlaze()
        {
            Svet w = Mreza();
            w.Masinovodja(10, 1, bezSerije: 1);
            Assert.IsTrue(Prvi(w).Nedostaje);
            w = Mreza();
            RadnikTmp r = w.Masinovodja(10, 1, bezPruge: 1);
            // Zna prugu samo od 1 do 3, a voz ide do 4.
            w.Osoblje().Kontekst.Kvalifikacije.Add(new KvalifikacijaOsobe { DeSifra = 10, Vrsta = "PRUGA", PrugaID = 1, OdStanicaID = 1, DoStanicaID = 3 });
            Assert.IsTrue(Prvi(w).Nedostaje);
            w.Osoblje().Kontekst.Kvalifikacije.Last().DoStanicaID = 4;
            Assert.AreEqual(10, Prvi(w).DeSifra);
        }

        [TestMethod]
        public void Odsutan_bez_lekarskog_i_bez_odmora_se_ne_predlaze()
        {
            Svet w = Mreza();
            w.Masinovodja(10, 1);
            w.Osoblje().Kontekst.Odsustva.Add(new OdsustvoOsobe { DeSifra = 10, Vrsta = "BO", Od = Svet.Sada.Date.AddDays(-1), Do = Svet.Sada.Date.AddDays(1) });
            Assert.IsTrue(Prvi(w).Nedostaje);
            w = Mreza();
            w.Masinovodja(10, 1).Osoba.LekarskiDo = Svet.Sada.Date.AddDays(-1);
            Assert.IsTrue(Prvi(w).Nedostaje);
            // Na poziv, a radio je 10 h i završio pre 2 h.
            w = Mreza();
            RadnikTmp r = w.Masinovodja(10, 1, "NA_POZIV");
            r.SatiU24h = 8; r.MinOdmorH = 12;
            w.Osoblje().Prijave.Add(new PrijavaSmene { DeSifra = 10, Prijava = Svet.Sada.AddHours(-12), Odjava = Svet.Sada.AddHours(-2) });
            StringAssert.Contains(Prvi(w).Razlog, "nema odmor");
        }

        [TestMethod]
        public void Zauzet_dezurni_se_preskace()
        {
            Svet w = Mreza();
            w.Lok(101, Svet.Serija(1, true, 2000), 1);
            w.Posao(2, 1, 4);
            w.Masinovodja(12, 1, "DEZURSTVO"); w.Masinovodja(13, 11, "DEZURSTVO");
            PlanTmp p = w.Plan();
            var sifre = new[] { Posada(p, 1)[0].DeSifra, Posada(p, 2)[0].DeSifra };
            CollectionAssert.AreEquivalent(new int?[] { 12, 13 }, sifre, Svet.Opis(p));
            Assert.AreEqual("", Svet.Krsenja(p));
        }

        // Smena 10 ističe u 10:00; voz 08:00–10:15 (90 km, 40 km/h), u S3 je u 09:30.
        private static Svet Istice(double kraj)
        {
            Svet w = new Svet().Pruga(1, true, 60, 1, 2, 3, 4, 5).Pruga(2, true, 30, 4, 11);
            w.Lok(100, Svet.Serija(1, true, 2000), 1);
            w.Posao(1, 1, 5);                                  // 240 km = 6 h: S2 09:30, S3 11:00, S4 12:30, S5 14:00
            w.Masinovodja(10, 1, od: -5, doH: kraj);
            return w;
        }

        [TestMethod]
        public void Smena_posade_usred_puta_sa_zamenom()
        {
            Svet w = Istice(5);                                 // smena do 13:00
            w.Masinovodja(20, 11, "NA_POZIV", bezPruge: 2);     // 30 km od S4
            PlanTmp p = w.Plan();
            List<MestoOsoblja> m = Posada(p);
            Assert.AreEqual(2, m.Count, Svet.Opis(p));
            Assert.AreEqual(10, m[0].DeSifra);
            Assert.AreEqual(4, m[0].StanicaDoID);
            Assert.AreEqual(Svet.Sada.AddHours(4.5), m[0].Do);
            Assert.AreEqual(20, m[1].DeSifra);
            Assert.AreEqual(4, m[1].StanicaOdID);
            Assert.AreEqual(Svet.Sada.AddHours(4.5), m[1].Od);
            Assert.AreEqual(m[0].RB, m[1].MenjaRB);
            Assert.AreEqual("", Svet.Krsenja(p));
        }

        [TestMethod]
        public void Smena_posade_usred_puta_bez_zamene()
        {
            PlanTmp p = Istice(5).Plan();
            List<MestoOsoblja> m = Posada(p);
            Assert.AreEqual(2, m.Count, Svet.Opis(p));
            Assert.IsTrue(m[1].Nedostaje);
            Assert.AreEqual(4, m[1].StanicaOdID);
            Assert.AreEqual(Svet.Sada.AddHours(4.5), m[1].Od);
            Assert.AreEqual(m[0].RB, m[1].MenjaRB);
            Assert.IsTrue(p.Problemi.Any(x => x.Vrsta == VrstaProblema.Osoblje && x.Opis.StartsWith("St. S4 u 21.12. 12:30")));
        }

        [TestMethod]
        public void Smena_posade_ne_u_stanici_gde_voz_ne_staje()
        {
            Svet w = Istice(5);
            w.U.MestaZaStajanje = new HashSet<int> { 1, 2, 3, 5 };
            Assert.AreEqual(3, Posada(w.Plan())[1].StanicaOdID);
        }

        [TestMethod]
        public void Zamena_mora_da_zna_ostatak_pruge()
        {
            Svet w = Istice(5);
            w.Masinovodja(20, 4, "NA_POZIV", bezPruge: 1);
            Assert.IsTrue(Posada(w.Plan())[1].Nedostaje);
            w = Istice(5);
            w.Masinovodja(20, 4, "NA_POZIV", bezPruge: 1);
            w.Osoblje().Kontekst.Kvalifikacije.Add(new KvalifikacijaOsobe { DeSifra = 20, Vrsta = "PRUGA", PrugaID = 1, OdStanicaID = 4, DoStanicaID = 5 });
            Assert.AreEqual(20, Posada(w.Plan())[1].DeSifra);
        }

        [TestMethod]
        public void Smena_ide_u_pauzu_kad_moze()
        {
            // Prvi voz 08:00–09:30, drugi 10:00–13:00; smena do 12:00 pada usred drugog, pa se menja u pauzi u S2.
            Svet w = new Svet().Pruga(1, true, 60, 1, 2, 3, 4);
            w.Lok(100, Svet.Serija(1, true, 2000), 1);
            w.Posao(1, 1, 2); w.Posao(2, 2, 4);
            w.Masinovodja(10, 1, od: -8, doH: 4); w.Masinovodja(20, 2, "DEZURSTVO");
            PlanTmp p = w.Plan();
            Assert.AreEqual(10, Posada(p, 1).Single().DeSifra, Svet.Opis(p));
            MestoOsoblja m = Posada(p, 2).Single();
            Assert.AreEqual(20, m.DeSifra);
            Assert.AreEqual(2, m.StanicaOdID);
        }

        [TestMethod]
        public void Dve_vucne_traze_dva_masinovodje()
        {
            Svet w = new Svet().Pruga(1, true, 30, 1, 2, 3);
            w.Lok(100, Svet.Serija(1, true, 900), 1); w.Lok(101, Svet.Serija(1, true, 900), 1);
            w.Posao(1, 1, 3, 1400);
            w.Masinovodja(10, 1); w.Masinovodja(11, 1);
            CollectionAssert.AreEquivalent(new int?[] { 10, 11 }, Posada(w.Plan()).Select(m => m.DeSifra).ToArray());
        }

        [TestMethod]
        public void Radnik_ostaje_na_lokomotivi_dok_mu_traje_smena()
        {
            Svet w = Mreza();
            w.Posao(2, 4, 2);
            w.Masinovodja(10, 1); w.Masinovodja(11, 4);
            PlanTmp p = w.Plan();
            Assert.AreEqual(Posada(p, 1)[0].DeSifra, Posada(p, 2)[0].DeSifra, Svet.Opis(p));
        }

        // Nalaz sa pravih podataka: pregled u 10:12 dodeljen je pre nego što je vozovođi upisana pauza do 10:15.
        [TestMethod]
        public void Pauza_posade_ne_prelazi_u_vec_dodeljen_pregled()
        {
            Svet w = Mreza();
            w.Lok(101, Svet.Serija(1, true, 2000), 3);
            w.Posao(2, 3, 4);
            OsobljeUlaz o = w.Osoblje();
            foreach (string v in new[] { RadnaMestaTaska.PrijemUn, RadnaMestaTaska.PrijemGr, RadnaMestaTaska.PredajaGr, RadnaMestaTaska.Tranzit })
            {
                o.Pravila.Pravila.Add(new PraviloMesta { VrstaTaska = v, Uloga = PonudaOsoblja.UlogaVozovodja, RB = 2 });
                o.Pravila.Pravila.Add(new PraviloMesta { VrstaTaska = v, Uloga = PonudaOsoblja.UlogaPredaja, Termin = RadnaMestaTaska.PosleDolaska, TrajanjeMin = 60, RB = 3 });
            }
            RadnikTmp r = w.Masinovodja(30, 4); r.Osoba.Masinovodja = false; r.Osoba.Vozovodja = r.Osoba.Pregledac = true;
            TmpPlaner pl = w.Planer();
            PlanTmp p = pl.Napravi();
            ZadatakPlana dug = Svet.Vozovi(p, 1)[0], kratak = Svet.Vozovi(p, 2)[0];
            // Dugi voz kreće prvi iz mesta u koje radnik ne stiže, a stiže usred pauze kratkog.
            dug.Polazak = Svet.Sada; dug.Dolazak = Svet.Sada.AddMinutes(180);
            kratak.Polazak = Svet.Sada.AddMinutes(100); kratak.Dolazak = Svet.Sada.AddMinutes(170); kratak.PauzaMin = 30;
            o.Kontekst.Odsustva.Clear();
            r.Od = Svet.Sada.AddMinutes(30);
            new TmpOsoblje(w.U, pl.Mreza).Dodeli(p);
            MestoOsoblja vozi = p.Osoblje.Single(m => m.DeSifra == 30 && m.Uloga == PonudaOsoblja.UlogaVozovodja), pregled = p.Osoblje.First(m => m.DeSifra == 30 && m.Uloga == PonudaOsoblja.UlogaPredaja);
            Assert.AreEqual(kratak.RB, vozi.ZadatakRB);
            Assert.AreEqual(dug.Dolazak, pregled.Od);
            Assert.AreEqual(pregled.Od, vozi.Do);
        }

        // Nalaz sa pravih podataka: pregled pre polaska dodeljuje se posle kasnijeg pregleda, pa je smena dežurnog računata od kasnijeg.
        private static List<MestoOsoblja> DezurniPregledac(double dolazakH, out PlanTmp p, out Svet w)
        {
            w = Mreza();
            w.Lok(101, Svet.Serija(1, true, 2000), 3);
            w.Posao(2, 3, 4);
            OsobljeUlaz o = w.Osoblje();
            foreach (string v in new[] { RadnaMestaTaska.PrijemUn, RadnaMestaTaska.PrijemGr, RadnaMestaTaska.PredajaGr, RadnaMestaTaska.Tranzit })
            {
                o.Pravila.Pravila.Add(new PraviloMesta { VrstaTaska = v, Uloga = PonudaOsoblja.UlogaPrijem, Termin = RadnaMestaTaska.PrePolaska, TrajanjeMin = 60, RB = 2 });
                o.Pravila.Pravila.Add(new PraviloMesta { VrstaTaska = v, Uloga = PonudaOsoblja.UlogaPredaja, Termin = RadnaMestaTaska.PosleDolaska, TrajanjeMin = 60, RB = 3 });
            }
            RadnikTmp r = w.Masinovodja(30, 4, "DEZURSTVO"); r.Osoba.Masinovodja = false; r.Osoba.Pregledac = true;
            r.Od = Svet.Sada.AddMinutes(20);
            TmpPlaner pl = w.Planer();
            p = pl.Napravi();
            ZadatakPlana dug = Svet.Vozovi(p, 1)[0], kratak = Svet.Vozovi(p, 2)[0];
            dug.Polazak = Svet.Sada; dug.Dolazak = Svet.Sada.AddHours(dolazakH);
            kratak.Polazak = Svet.Sada.AddMinutes(90); kratak.Dolazak = Svet.Sada.AddMinutes(180);
            new TmpOsoblje(w.U, pl.Mreza).Dodeli(p);
            return p.Osoblje.Where(m => m.DeSifra == 30).OrderBy(m => m.Od).ToList();
        }

        [TestMethod]
        public void Smena_dezurnog_tece_od_najranijeg_zadatka()
        {
            PlanTmp p; Svet w;
            List<MestoOsoblja> l = DezurniPregledac(8, out p, out w);
            Assert.AreEqual(3, l.Count, "prijem kratkog, predaja kratkog i predaja dugog");
            Assert.AreEqual(Svet.Sada.AddMinutes(30), l[0].Od);
            foreach (MestoOsoblja m in l)
            {
                Assert.AreEqual(l[0].Od, m.SmenaOd);
                Assert.AreEqual(l[0].Od.AddHours(12), m.SmenaDo);
            }
        }

        [TestMethod]
        public void Dezurni_ne_dobija_raniji_zadatak_ako_bi_radio_duze_od_12_h()
        {
            PlanTmp p; Svet w;
            List<MestoOsoblja> l = DezurniPregledac(13, out p, out w);
            Assert.IsTrue(l.Count > 0);
            Assert.IsTrue((l.Max(m => m.Do) - l[0].Od).TotalHours <= 12, string.Join("; ", l.Select(m => m.Uloga + " " + m.Od + "-" + m.Do)));
        }

        [TestMethod]
        public void Provera_hvata_dezurnog_duze_od_12_h()
        {
            PlanTmp p; Svet w;
            List<MestoOsoblja> l = DezurniPregledac(8, out p, out w);
            Func<int> krsenja = () => TmpProvera.Proveri(p, w.U).Count(x => x.Razlog == "radno vreme");
            Assert.AreEqual(0, krsenja());
            foreach (MestoOsoblja m in l.Skip(2)) { m.Od = m.Od.AddHours(5); m.Do = m.Do.AddHours(5); m.SmenaDo = m.Do; }
            Assert.AreEqual(1, krsenja());
        }

        [TestMethod]
        public void Ostale_uloge_po_pravilima()
        {
            Svet w = Mreza();
            w.Masinovodja(10, 1);
            OsobljeUlaz o = w.Osoblje();
            o.Pravila.Pravila.Add(new PraviloMesta { VrstaTaska = RadnaMestaTaska.PrijemUn, Uloga = PonudaOsoblja.UlogaVozovodja, RB = 2 });
            o.Pravila.Pravila.Add(new PraviloMesta { VrstaTaska = RadnaMestaTaska.PrijemUn, Uloga = PonudaOsoblja.UlogaPrijem, Termin = RadnaMestaTaska.PrePolaska, RB = 3 });
            o.Pravila.Pravila.Add(new PraviloMesta { VrstaTaska = RadnaMestaTaska.PrijemUn, Uloga = PonudaOsoblja.UlogaPomocnik, Pogon = "D", RB = 4 });
            RadnikTmp v = w.Masinovodja(30, 1); v.Osoba.Masinovodja = false; v.Osoba.Vozovodja = true;
            PlanTmp p = w.Plan();
            var uloge = p.Osoblje.Select(m => m.Uloga + (m.Nedostaje ? "-" : "+")).OrderBy(x => x, StringComparer.Ordinal).ToArray();
            CollectionAssert.AreEqual(new[] { "MASINOVODJA+", "PREGLEDAC_PRIJEM-", PonudaOsoblja.UlogaVozovodja + "+" }.OrderBy(x => x, StringComparer.Ordinal).ToArray(), uloge);
        }
    }
}
