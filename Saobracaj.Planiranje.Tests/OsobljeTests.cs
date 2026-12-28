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
            // Voz se na mestu smene posade deli na dva zadatka, pa se gledaju svi.
            var rb = new HashSet<int>(Svet.Vozovi(p, posao).Select(z => z.RB));
            return p.Osoblje.Where(m => rb.Contains(m.ZadatakRB) && m.Uloga == PonudaOsoblja.UlogaMasinovodja).OrderBy(m => m.Od).ToList();
        }

        private static MestoOsoblja Prvi(Svet w) { return Posada(w.Plan())[0]; }

        // Dorada v3: voz bez mašinovođe na celom putu ne ide u plan, nego u „Čeka mašinovođu“, sa razlogom.
        private static string Ceka(PlanTmp p, int posao = 1)
        {
            Assert.AreEqual(0, Svet.Vozovi(p, posao).Count, Svet.Opis(p));
            ProblemPlana x = p.Problemi.Single(q => q.Vrsta == VrstaProblema.Neisplaniran && q.JobID == posao);
            Assert.AreEqual(RazlogNeisplaniranog.CekaMasinovodju, x.Razlog, x.Opis);
            Assert.AreEqual(100, x.LokomotivaID);
            Assert.AreEqual("", Svet.Krsenja(p));
            return x.Opis;
        }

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

        // Dorada v4: prvo svi redovni do 100 km, pa tek onda dežurni i na poziv.
        [TestMethod]
        public void Redovni_na_90_km_ispred_dezurnog_u_istoj_stanici()
        {
            Svet w = Mreza();
            // Najbliža redovna OJ je 11 (ne zna prugu), a sledeći redovni je na 90 km (1 h 48 min).
            w.Masinovodja(10, 11, bezPruge: 1); w.Masinovodja(11, 13); w.Masinovodja(12, 1, "DEZURSTVO");
            PlanTmp p = w.Plan();
            MestoOsoblja m = Posada(p)[0];
            Assert.AreEqual(11, m.DeSifra);
            Assert.AreEqual(3, m.Korak);
            Assert.AreEqual(100, m.KrugKm);
            Assert.AreEqual(IzvorOsobe.Turnus, m.Izvor);
            Assert.IsNull(m.ZastoPoziv);
            Assert.AreEqual("", Svet.Krsenja(p));
        }

        [TestMethod]
        public void Dezurni_kad_redovni_ne_stize_za_dva_sata_i_pise_zasto()
        {
            Svet w = Mreza();
            // Redovni 11 iz OJ na 90 km počinje u 09:00, pa stiže u 10:48; čeka se najviše do 10:00.
            w.Masinovodja(10, 11, bezPruge: 1); w.Masinovodja(11, 13, od: 1, doH: 13); w.Masinovodja(12, 1, "DEZURSTVO");
            PlanTmp p = w.Plan();
            MestoOsoblja m = Posada(p)[0];
            Assert.AreEqual(12, m.DeSifra);
            Assert.AreEqual(2, m.Korak);
            Assert.AreEqual(20, m.KrugKm);
            Assert.IsTrue(m.Predlog);
            Assert.AreEqual("Nijedan od 2 redovna do 100 km nije mogao: 1 ne stiže za 2 h, 1 ne zna prugu. Najbliži: Radnik 10 (OJ S11, 30 km) ne zna prugu; Radnik 11 (OJ S13, 90 km) ne stiže za 2 h.", m.ZastoPoziv);
            Assert.AreEqual("", Svet.Krsenja(p));
        }

        // Redovni može celu narednu vožnju, a za onu posle nje treba druga posada; dežurni bi mogao obe.
        [TestMethod]
        public void Redovni_za_narednu_voznju_ispred_dezurnog_koji_moze_ceo_niz()
        {
            Svet w = new Svet().Pruga(1, true, 60, 1, 2).Pruga(2, true, 60, 2, 3);
            w.Lok(100, Svet.Serija(1, true, 2000), 1);
            w.Posao(1, 1, 2); w.Posao(2, 2, 3);
            w.Masinovodja(10, 1, bezPruge: 2); w.Masinovodja(20, 1, "DEZURSTVO");
            PlanTmp p = w.Plan();
            Assert.AreEqual(10, Posada(p, 1)[0].DeSifra, Svet.Opis(p));
            Assert.AreEqual(20, Posada(p, 2)[0].DeSifra, Svet.Opis(p));
        }

        // Izbor smena (tabu) i želje iz ranijeg rasporeda ne smeju da vrate dežurnog ispred redovnog.
        [TestMethod]
        public void Izbor_smena_zamenjuje_dezurnog_redovnim()
        {
            Svet w = Mreza();
            w.Masinovodja(11, 13); w.Masinovodja(12, 1, "DEZURSTVO");
            TmpPlaner pl = w.Planer();
            PlanTmp p = pl.Napravi();
            List<ZadatakPlana> z = p.Zadaci.Where(q => !q.Stajanje).ToList();
            var smene = new TmpSmene(new TmpPosada(w.U, pl.Mreza, new TmpLjudi(w.U, pl.Mreza), w.U.Lokomotive), pl.Mreza, w.U.Parametri);
            foreach (LokNaZadatku l in z.SelectMany(q => q.Lokomotive)) l.Vozac = 12;
            Assert.IsTrue(smene.Poboljsaj(z));
            Assert.IsTrue(z.SelectMany(q => q.Lokomotive).All(l => l.Vozac == 11));
        }

        [TestMethod]
        public void Provera_hvata_dezurnog_kad_je_redovni_mogao()
        {
            Svet w = Mreza();
            w.Masinovodja(11, 13); w.Masinovodja(12, 1, "DEZURSTVO");
            PlanTmp p = w.Plan();
            foreach (MestoOsoblja m in Posada(p)) { m.DeSifra = 12; m.Osoba = "Radnik 12"; m.Izvor = IzvorOsobe.Dezurstvo; m.OJStanicaID = 1; m.SmenaOd = m.Od; m.SmenaDo = m.Od.AddHours(12); }
            Assert.IsTrue(TmpProvera.Proveri(p, w.U).Any(x => x.Razlog == "redovni pre na poziv" && x.Opis.Contains("Radnik 11")), string.Join("; ", TmpProvera.Proveri(p, w.U).Select(x => x.Opis)));
        }

        // Nalaz sa pravih podataka (26.12. 19:01): redovnom smena traje samo za izlazak od GPS tačke do stanice (3 min), a voz kreće odmah posle
        // toga, bez vremena za primopredaju. Dežurni je zato opravdan, a razlog je kraj smene redovnog.
        [TestMethod]
        public void Redovni_koji_moze_samo_do_stanice_nije_mogao_umesto_dezurnog()
        {
            Svet w = new Svet().Pruga(1, true, 60, 1, 2, 3, 4);
            w.Lok(100, Svet.Serija(1, true, 2000), 1);
            w.U.Lokomotive[0].KmDoStanice = 3;
            w.Posao(1, 1, 4);
            w.Masinovodja(11, 1, od: -10, doH: 1.5); w.Masinovodja(12, 1, "DEZURSTVO");
            PlanTmp p = w.Plan();
            List<ZadatakPlana> v = Svet.Voznje(p, 100);
            MestoOsoblja m = p.Osoblje.First(q => q.Uloga == PonudaOsoblja.UlogaMasinovodja);
            Assert.AreEqual(12, m.DeSifra, Svet.Opis(p));
            Assert.IsTrue((v[1].Polazak - v[0].Dolazak).TotalMinutes < 10, Svet.Opis(p));
            Assert.AreEqual("", Svet.Krsenja(p));
            Assert.AreEqual(0, p.Mere.NaPoziv);
            StringAssert.Contains(m.ZastoPoziv, "smena mu ističe");
        }

        [TestMethod]
        public void Pregledac_redovni_iz_kruga_ispred_dezurnog_u_stanici()
        {
            Svet w = Mreza();
            w.Masinovodja(10, 1);
            OsobljeUlaz o = w.Osoblje();
            o.Pravila.Pravila.Add(new PraviloMesta { VrstaTaska = RadnaMestaTaska.PrijemUn, Uloga = PonudaOsoblja.UlogaPredaja, Termin = RadnaMestaTaska.PosleDolaska, TrajanjeMin = 60, RB = 2 });
            RadnikTmp a = w.Masinovodja(30, 2), b = w.Masinovodja(31, 4, "DEZURSTVO");
            a.Osoba.Masinovodja = b.Osoba.Masinovodja = false; a.Osoba.Pregledac = b.Osoba.Pregledac = true;
            // Najbliži redovni 32 je odsutan.
            RadnikTmp c = w.Masinovodja(32, 4); c.Osoba.Masinovodja = false; c.Osoba.Pregledac = true;
            o.Kontekst.Odsustva.Add(new OdsustvoOsobe { DeSifra = 32, Vrsta = "GO", Od = Svet.Sada.Date, Do = Svet.Sada.Date });
            Assert.AreEqual(30, w.Plan().Osoblje.Single(m => m.Uloga == PonudaOsoblja.UlogaPredaja).DeSifra);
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
            Assert.AreEqual("Predložena lokomotiva 100 (st. S1, slobodna od 21.12. 08:00). Kola su spremna od 21.12. 08:00. Nema mašinovođe od st. S1 u 21.12. 08:00: 3 u krugu od 100 km: 2 ne znaju prugu, 1 odsutan.", Ceka(p));
            Assert.AreEqual(0, p.Mere.Isplanirano);
            Assert.AreEqual(1, p.Mere.CekaMasinovodju);
            Assert.AreEqual(0, p.Mere.Nepopunjeno);
        }

        [TestMethod]
        public void Bez_serije_ili_bez_jedne_deonice_pruge_se_ne_predlaze()
        {
            Svet w = Mreza();
            w.Masinovodja(10, 1, bezSerije: 1);
            StringAssert.Contains(Ceka(w.Plan()), "ne zna seriju");
            w = Mreza();
            RadnikTmp r = w.Masinovodja(10, 1, bezPruge: 1);
            // Zna prugu samo od 1 do 3, a voz ide do 4.
            w.Osoblje().Kontekst.Kvalifikacije.Add(new KvalifikacijaOsobe { DeSifra = 10, Vrsta = "PRUGA", PrugaID = 1, OdStanicaID = 1, DoStanicaID = 3 });
            StringAssert.Contains(Ceka(w.Plan()), "Nema mašinovođe od st. S3");
            w.Osoblje().Kontekst.Kvalifikacije.Last().DoStanicaID = 4;
            Assert.AreEqual(10, Prvi(w).DeSifra);
        }

        [TestMethod]
        public void Odsutan_bez_lekarskog_i_bez_odmora_se_ne_predlaze()
        {
            Svet w = Mreza();
            w.Masinovodja(10, 1);
            w.Osoblje().Kontekst.Odsustva.Add(new OdsustvoOsobe { DeSifra = 10, Vrsta = "BO", Od = Svet.Sada.Date.AddDays(-1), Do = Svet.Sada.Date.AddDays(1) });
            StringAssert.Contains(Ceka(w.Plan()), "1 odsutan");
            w = Mreza();
            w.Masinovodja(10, 1).Osoba.LekarskiDo = Svet.Sada.Date.AddDays(-1);
            StringAssert.Contains(Ceka(w.Plan()), "lekarskog");
            // Na poziv, a radio je 10 h i završio pre 2 h.
            w = Mreza();
            RadnikTmp r = w.Masinovodja(10, 1, "NA_POZIV");
            r.SatiU24h = 8; r.MinOdmorH = 12;
            w.Osoblje().Prijave.Add(new PrijavaSmene { DeSifra = 10, Prijava = Svet.Sada.AddHours(-12), Odjava = Svet.Sada.AddHours(-2) });
            StringAssert.Contains(Ceka(w.Plan()), "nema odmor");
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
            Assert.AreEqual(Svet.Sada.AddHours(4.5).AddMinutes(10), m[1].Od);     // primopredaja dok voz stoji
            Assert.AreEqual(m[0].RB, m[1].MenjaRB);
            Assert.AreEqual("", Svet.Krsenja(p));
        }

        [TestMethod]
        public void Smena_posade_usred_puta_bez_zamene()
        {
            StringAssert.Contains(Ceka(Istice(5).Plan()), "Nema mašinovođe od st. S4 u 21.12. 12:30");
        }

        [TestMethod]
        public void Smena_posade_ne_u_stanici_gde_voz_ne_staje()
        {
            Svet w = Istice(5);
            w.Masinovodja(20, 11, "NA_POZIV", bezPruge: 2);
            w.U.MestaSmene = new HashSet<int> { 1, 2, 3, 5 };
            Assert.AreEqual(3, Posada(w.Plan())[1].StanicaOdID);
        }

        [TestMethod]
        public void Zamena_mora_da_zna_ostatak_pruge()
        {
            Svet w = Istice(5);
            w.Masinovodja(20, 4, "NA_POZIV", bezPruge: 1);
            StringAssert.Contains(Ceka(w.Plan()), "ne zna prugu");
            w = Istice(5);
            w.Masinovodja(20, 4, "NA_POZIV", bezPruge: 1);
            w.Osoblje().Kontekst.Kvalifikacije.Add(new KvalifikacijaOsobe { DeSifra = 20, Vrsta = "PRUGA", PrugaID = 1, OdStanicaID = 4, DoStanicaID = 5 });
            Assert.AreEqual(20, Posada(w.Plan())[1].DeSifra);
        }

        // v1 je redovnog menjao u pauzi pre kraja smene; po dorada v2 on vozi do poslednje stanice pre kraja, pa preuzima dežurni.
        [TestMethod]
        public void Redovni_vozi_do_poslednje_stanice_pre_kraja_smene()
        {
            // Prvi voz 08:00–09:30, drugi 10:00–13:00 (S3 u 11:30); smena do 12:00.
            Svet w = new Svet().Pruga(1, true, 60, 1, 2, 3, 4);
            w.Lok(100, Svet.Serija(1, true, 2000), 1);
            w.Posao(1, 1, 2); w.Posao(2, 2, 4);
            w.Masinovodja(10, 1, od: -8, doH: 4); w.Masinovodja(20, 2, "DEZURSTVO");
            PlanTmp p = w.Plan();
            Assert.AreEqual(10, Posada(p, 1).Single().DeSifra, Svet.Opis(p));
            List<MestoOsoblja> m = Posada(p, 2);
            CollectionAssert.AreEqual(new int?[] { 10, 20 }, m.Select(q => q.DeSifra).ToArray(), Svet.Opis(p));
            Assert.AreEqual(3, m[1].StanicaOdID);
            Assert.AreEqual("", Svet.Krsenja(p));
        }

        // Preračun (i svaka ručna izmena) prvo spaja vožnju podeljenu zbog posade, inače bi se delila sve sitnije.
        [TestMethod]
        public void Preracun_ne_deli_vec_podeljenu_voznju()
        {
            Svet w = Istice(3.5);
            w.Masinovodja(20, 3, "NA_POZIV");
            var pl = w.Planer();
            PlanTmp p = pl.Napravi();
            Assert.IsTrue(p.Zadaci.Count(z => z.Vrsta == VrstaZadatka.Prevoz) > 1, Svet.Opis(p));
            string pre = Svet.Opis(p);
            for (int i = 0; i < 2; i++)
            {
                pl.Preracunaj(p);
                Assert.AreEqual(pre, Svet.Opis(p));
            }
            TmpPomeranje.Spoji(p, pl.Mreza);
            ZadatakPlana ceo = p.Zadaci.Single(z => z.Vrsta == VrstaZadatka.Prevoz);
            Assert.AreEqual(240m, ceo.Km);
            Assert.IsTrue(ceo.Krajnji);
        }

        // Zaključan je samo deo posle smene posade: nova verzija mora da zadrži i deo kojim kola dolaze do te stanice.
        [TestMethod]
        public void Zakljucan_deo_podeljene_voznje_zadrzava_i_ostale_delove()
        {
            Svet w = Istice(3.5);
            w.Masinovodja(20, 3, "NA_POZIV");
            var pl = w.Planer();
            PlanTmp p = pl.Napravi();
            ZadatakPlana kraj = p.Zadaci.Where(z => z.Vrsta == VrstaZadatka.Prevoz).OrderBy(z => z.Polazak).Last();
            Assert.AreNotEqual(1, kraj.OdID);
            new TmpIzmene(pl).Zakljucaj(p, kraj.RB, true);
            w.U.Fiksni = TmpIzmene.Fiksni(p, w.U);
            PlanTmp n = w.Plan();
            Assert.AreEqual("", Svet.Krsenja(n), Svet.Opis(n));
            Assert.AreEqual(1, n.Mere.Isplanirano);
            Assert.AreEqual(1, n.Zadaci.Where(z => z.Vrsta == VrstaZadatka.Prevoz).OrderBy(z => z.Polazak).First().OdID);
        }

        [TestMethod]
        public void Preracun_cuva_razlog_rezi_voznje()
        {
            Svet w = new Svet().Pruga(1, true, 60, 1, 2, 3);
            w.Lok(100, Svet.Serija(1, true, 2000), 1);
            w.Posao(1, 2, 3);
            var pl = w.Planer();
            PlanTmp p = pl.Napravi();
            Func<string> razlog = () => p.Zadaci.Single(z => z.Vrsta == VrstaZadatka.Rezi).Upozorenja.Single(x => x.StartsWith(TmpDopuna.ZastoRezi));
            string pre = razlog();
            pl.Preracunaj(p);
            Assert.AreEqual(pre, razlog());
        }

        // Voz 1→5 (240 km, 6 h) kreće u 08:00: S2 09:30, S3 11:00, S4 12:30, S5 14:00.
        [TestMethod]
        public void Produzenje_do_kraja_posla_ispod_60_min()
        {
            Svet w = Istice(5.5);                               // smena do 13:30, voz stiže u 14:00
            w.Masinovodja(20, 4, "NA_POZIV");
            PlanTmp p = w.Plan();
            MestoOsoblja m = Posada(p).Single();
            Assert.AreEqual(10, m.DeSifra);
            Assert.AreEqual(30, m.ProduzenoMin);
            Assert.AreEqual(Svet.Sada.AddHours(6), m.Do);
            Assert.AreEqual("", Svet.Krsenja(p));
        }

        [TestMethod]
        public void Od_60_min_preko_smena_se_planira_u_poslednjoj_stanici()
        {
            Svet w = Istice(5);                                 // 14:00 je tačno 60 min posle 13:00
            w.Masinovodja(20, 4, "NA_POZIV");
            PlanTmp p = w.Plan();
            List<MestoOsoblja> m = Posada(p);
            Assert.AreEqual(2, m.Count);
            Assert.AreEqual(4, m[1].StanicaOdID);
            Assert.AreEqual(0, m[0].ProduzenoMin);
        }

        [TestMethod]
        public void U_produzenju_se_ne_pocinje_nov_zadatak()
        {
            Svet w = Istice(5.5);
            w.Posao(2, 5, 4);
            w.Masinovodja(20, 5, "DEZURSTVO");
            PlanTmp p = w.Plan();
            Assert.AreEqual(10, Posada(p, 1).Single().DeSifra);
            Assert.AreEqual(20, Posada(p, 2)[0].DeSifra, Svet.Opis(p));
            Assert.AreEqual("", Svet.Krsenja(p));
        }

        [TestMethod]
        public void Dva_redovna_primopredaja_na_pocetku_nove_smene_i_put_od_OJ()
        {
            Svet w = Istice(5);                                 // stara smena do 13:00, voz je u S4 u 12:30
            w.Masinovodja(20, 11, od: 5, doH: 17);              // nova od 13:00, OJ 30 km od S4; po dorada v4 polazi ranije i preuzima čim voz stigne
            PlanTmp p = w.Plan();
            List<MestoOsoblja> m = Posada(p);
            CollectionAssert.AreEqual(new int?[] { 10, 20 }, m.Select(q => q.DeSifra).ToArray(), Svet.Opis(p));
            Assert.AreEqual(Svet.Sada.AddHours(4.5).AddMinutes(10), m[1].Od);
            Assert.AreEqual("", Svet.Krsenja(p));
        }

        [TestMethod]
        public void Redovni_se_ne_menja_redovnim_ranije_od_dva_sata_pre_kraja_smene()
        {
            Svet w = Istice(5);
            w.Masinovodja(20, 4, od: -1, doH: 11);              // drugi redovni ima slobodno vreme od 07:00
            PlanTmp p = w.Plan();
            List<MestoOsoblja> m = Posada(p);
            Assert.IsFalse(m.Zip(m.Skip(1), (a, b) => a.DeSifra == 10 && b.DeSifra == 20 && b.Od < a.SmenaDo.Value.AddHours(-2)).Any(q => q), string.Join("; ", m.Select(q => q.DeSifra + " " + q.Od)));
            Assert.AreEqual("", Svet.Krsenja(p));
        }

        [TestMethod]
        public void Dezurni_preuzima_kad_redovni_ne_zna_ostatak_pruge()
        {
            Svet w = Istice(12);
            w.Osoblje().Kontekst.Kvalifikacije.RemoveAll(q => q.Vrsta == "PRUGA");
            w.Osoblje().Kontekst.Kvalifikacije.Add(new KvalifikacijaOsobe { DeSifra = 10, Vrsta = "PRUGA", PrugaID = 1, OdStanicaID = 1, DoStanicaID = 4 });
            w.Masinovodja(20, 4, od: -1, doH: 11, bezPruge: 1); w.Masinovodja(21, 11, "NA_POZIV");
            PlanTmp p = w.Plan();
            CollectionAssert.AreEqual(new int?[] { 10, 21 }, Posada(p).Select(q => q.DeSifra).ToArray());
        }

        // Dorada v4: prvo svi redovni; prethodni ne zna dalje prugu, pa ga smenjuje i redovni iste smene.
        [TestMethod]
        public void Redovni_iste_smene_preuzima_kad_prethodni_ne_zna_dalje_prugu()
        {
            Svet w = Istice(12);
            w.Osoblje().Kontekst.Kvalifikacije.RemoveAll(q => q.Vrsta == "PRUGA");
            w.Osoblje().Kontekst.Kvalifikacije.Add(new KvalifikacijaOsobe { DeSifra = 10, Vrsta = "PRUGA", PrugaID = 1, OdStanicaID = 1, DoStanicaID = 4 });
            w.Masinovodja(20, 4, od: -1, doH: 11); w.Masinovodja(21, 11, "NA_POZIV");
            PlanTmp p = w.Plan();
            CollectionAssert.AreEqual(new int?[] { 10, 20 }, Posada(p).Select(q => q.DeSifra).ToArray(), Svet.Opis(p));
            Assert.AreEqual("", Svet.Krsenja(p));
        }

        [TestMethod]
        public void Ko_ne_stize_iz_OJ_nije_kandidat()
        {
            // Ručni voz kreće odmah, a radnik je na 60 km (1 h 12 min).
            Svet w = Mreza();
            w.Masinovodja(10, 12);
            TmpPlaner pl = w.Planer();
            PlanTmp p = pl.Napravi();
            Assert.AreEqual(Svet.Sada.AddMinutes(72), Posada(p)[0].Od, "voz čeka posadu iz OJ");
            ZadatakPlana z = Svet.Vozovi(p, 1)[0];
            z.Polazak = Svet.Sada; z.Dolazak = Svet.Sada.AddHours(3); z.Rucno = true;
            pl.Preracunaj(p);
            StringAssert.Contains(Posada(p)[0].Razlog, "ne stiže iz OJ");
        }

        [TestMethod]
        public void Posada_se_bira_za_ceo_niz()
        {
            // Bliži dežurni zna samo prvu prugu; onaj koji zna obe pokriva ceo niz (isti krug do 20 km).
            Svet w = new Svet().Pruga(1, true, 60, 1, 2).Pruga(2, true, 60, 2, 3).Pruga(3, true, 10, 1, 9);
            w.Lok(100, Svet.Serija(1, true, 2000), 1);
            w.Posao(1, 1, 2); w.Posao(2, 2, 3);
            w.Masinovodja(20, 1, "DEZURSTVO", bezPruge: 2); w.Masinovodja(21, 9, "DEZURSTVO");
            PlanTmp p = w.Plan();
            Assert.AreEqual(21, Posada(p, 1)[0].DeSifra, Svet.Opis(p));
            Assert.AreEqual(21, Posada(p, 2)[0].DeSifra);
        }

        [TestMethod]
        public void Covek_se_cuva_za_voz_koji_samo_on_moze()
        {
            // Dva voza u isto vreme: 20 zna sve, 21 samo prugu 1. Jedini raspored bez praznog mesta je 21 na 1, a 20 na 2.
            Svet w = new Svet().Pruga(1, true, 60, 1, 2).Pruga(2, true, 60, 1, 3);
            w.Lok(100, Svet.Serija(1, true, 2000), 1); w.Lok(101, Svet.Serija(1, true, 2000), 1);
            w.Posao(1, 1, 2); w.Posao(2, 1, 3);
            w.Masinovodja(20, 1); w.Masinovodja(21, 1, bezPruge: 2);
            PlanTmp p = w.Plan();
            Assert.AreEqual(21, Posada(p, 1)[0].DeSifra, Svet.Opis(p));
            Assert.AreEqual(20, Posada(p, 2)[0].DeSifra, Svet.Opis(p));
        }

        [TestMethod]
        public void Provera_hvata_smenu_redovnog_van_stanice_i_produzenje()
        {
            Svet w = Istice(5);
            w.Masinovodja(20, 11, od: 5, doH: 17);
            PlanTmp p = w.Plan();
            List<MestoOsoblja> m = Posada(p);
            Func<string, int> n = razlog => TmpProvera.Proveri(p, w.U).Count(x => x.Razlog == razlog);
            Assert.AreEqual(0, n("smena redovnog") + n("smena van stanice") + n("radno vreme"));
            w.U.MestaSmene = new HashSet<int> { 1, 5 };
            Assert.AreEqual(1, n("smena van stanice"));
            m[0].SmenaDo = m[1].Od.AddHours(1);
            Assert.AreEqual(0, n("smena redovnog"), "do dva sata pre kraja smene");
            m[0].SmenaDo = m[1].Od.AddHours(2.2);
            Assert.AreEqual(1, n("smena redovnog"));
            m[0].SmenaDo = m[0].Od.AddHours(3); m[0].Do = Svet.Vozovi(p, 1)[0].Dolazak;     // 90 min preko
            Assert.AreEqual(1, n("radno vreme"));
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
            w.Masinovodja(10, 1); w.Masinovodja(11, 3);
            RadnikTmp r = w.Masinovodja(30, 4); r.Osoba.Masinovodja = false; r.Osoba.Vozovodja = r.Osoba.Pregledac = true;
            TmpPlaner pl = w.Planer();
            PlanTmp p = pl.Napravi();
            ZadatakPlana dug = Svet.Vozovi(p, 1)[0], kratak = Svet.Vozovi(p, 2)[0];
            // Dugi voz kreće prvi iz mesta u koje radnik ne stiže, a stiže usred pauze kratkog.
            dug.Polazak = Svet.Sada; dug.Dolazak = Svet.Sada.AddMinutes(180);
            kratak.Polazak = Svet.Sada.AddMinutes(100); kratak.Dolazak = Svet.Sada.AddMinutes(170); kratak.PauzaMin = 30;
            o.Kontekst.Odsustva.Clear();
            r.Od = Svet.Sada.AddMinutes(30);
            new TmpOsoblje(w.U, pl.Mreza, new TmpLjudi(w.U, pl.Mreza)).Dodeli(p);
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
            w.Masinovodja(10, 1); w.Masinovodja(11, 3);
            RadnikTmp r = w.Masinovodja(30, 4, "DEZURSTVO"); r.Osoba.Masinovodja = false; r.Osoba.Pregledac = true;
            r.Od = Svet.Sada.AddMinutes(20);
            TmpPlaner pl = w.Planer();
            p = pl.Napravi();
            ZadatakPlana dug = Svet.Vozovi(p, 1)[0], kratak = Svet.Vozovi(p, 2)[0];
            dug.Polazak = Svet.Sada; dug.Dolazak = Svet.Sada.AddHours(dolazakH);
            kratak.Polazak = Svet.Sada.AddMinutes(120); kratak.Dolazak = Svet.Sada.AddMinutes(180);     // prijem u S3 u 09:00, iz OJ stiže u 08:56
            new TmpOsoblje(w.U, pl.Mreza, new TmpLjudi(w.U, pl.Mreza)).Dodeli(p);
            return p.Osoblje.Where(m => m.DeSifra == 30).OrderBy(m => m.Od).ToList();
        }

        [TestMethod]
        public void Smena_dezurnog_tece_od_najranijeg_zadatka()
        {
            PlanTmp p; Svet w;
            List<MestoOsoblja> l = DezurniPregledac(8, out p, out w);
            Assert.AreEqual(3, l.Count, "prijem kratkog, predaja kratkog i predaja dugog");
            Assert.AreEqual(Svet.Sada.AddMinutes(60), l[0].Od);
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

        // Nalaz sa pravih podataka: vozovođa koji drži lokomotivu već je upisan kao mašinovođa na njenom sledećem vozu.
        [TestMethod]
        public void Vozovodja_koji_drzi_lokomotivu_ne_radi_i_kao_masinovodja_istog_voza()
        {
            Svet w = new Svet().Pruga(1, true, 30, 1, 2, 3, 4).Pruga(3, true, 30, 4, 5, 6);
            w.Lok(100, Svet.Serija(1, true, 2000), 1);
            w.Posao(1, 1, 4); w.Posao(2, 4, 6);
            OsobljeUlaz o = w.Osoblje();
            foreach (string v in new[] { RadnaMestaTaska.PrijemUn, RadnaMestaTaska.PrijemGr, RadnaMestaTaska.PredajaGr, RadnaMestaTaska.Tranzit }) o.Pravila.Pravila.Add(new PraviloMesta { VrstaTaska = v, Uloga = PonudaOsoblja.UlogaVozovodja, RB = 2 });
            w.Masinovodja(10, 1, bezPruge: 3);
            w.Masinovodja(30, 2, "DEZURSTVO", bezPruge: 1).Osoba.Vozovodja = true;
            w.U.Parametri.Vrednosti["PRIPREMA_NA_POCETKU_MIN"] = 60;       // da vozovođa stigne iz svoje OJ
            TmpPlaner pl = w.Planer();
            PlanTmp p = pl.Napravi();
            ZadatakPlana prvi = Svet.Vozovi(p, 1)[0];
            Assert.IsTrue(p.Osoblje.Any(m => m.DeSifra == 30 && m.Uloga == PonudaOsoblja.UlogaVozovodja && m.ZadatakRB == prvi.RB), Svet.Opis(p));
            Assert.IsTrue(p.Osoblje.Any(m => m.DeSifra == 30 && m.Uloga == PonudaOsoblja.UlogaMasinovodja), Svet.Opis(p));
            foreach (ZadatakPlana z in p.Zadaci) Assert.IsTrue(p.Osoblje.Count(m => m.ZadatakRB == z.RB && m.DeSifra == 30) < 2, Svet.Opis(p));
            Assert.AreEqual(0, TmpProvera.Proveri(p, w.U).Count, string.Join("; ", TmpProvera.Proveri(p, w.U).Select(x => x.Opis)));
        }

        // Nalaz sa pravih podataka (dorada v4): isti čovek ima dva dežurstva zaredom, pa je u drugom dobio voz dok je prvi još trajao.
        [TestMethod]
        public void Vozovodja_sa_dva_dezurstva_zaredom_nije_na_dva_voza()
        {
            Svet w = Mreza();
            w.Lok(101, Svet.Serija(1, true, 2000), 3);
            w.Posao(2, 3, 4);
            OsobljeUlaz o = w.Osoblje();
            foreach (string v in new[] { RadnaMestaTaska.PrijemUn, RadnaMestaTaska.PrijemGr, RadnaMestaTaska.PredajaGr, RadnaMestaTaska.Tranzit }) o.Pravila.Pravila.Add(new PraviloMesta { VrstaTaska = v, Uloga = PonudaOsoblja.UlogaVozovodja, RB = 2 });
            w.Masinovodja(10, 1); w.Masinovodja(11, 3);
            RadnikTmp a = w.Masinovodja(30, 1, "DEZURSTVO"); a.Osoba.Masinovodja = false; a.Osoba.Vozovodja = true;
            a.Od = Svet.Sada.AddHours(-23); a.Do = Svet.Sada.AddHours(1);
            o.Radnici.Add(new RadnikTmp { Osoba = a.Osoba, OJ = 1, Izvor = a.Izvor, Od = a.Do, Do = a.Do.AddDays(1) });
            TmpPlaner pl = w.Planer();
            PlanTmp p = pl.Napravi();
            ZadatakPlana dug = Svet.Vozovi(p, 1)[0], kratak = Svet.Vozovi(p, 2)[0];
            dug.Polazak = Svet.Sada; dug.Dolazak = Svet.Sada.AddHours(6);
            kratak.Polazak = Svet.Sada.AddHours(5); kratak.Dolazak = Svet.Sada.AddHours(5.8);
            new TmpOsoblje(w.U, pl.Mreza, new TmpLjudi(w.U, pl.Mreza)).Dodeli(p);
            Assert.AreEqual(1, p.Osoblje.Count(m => m.DeSifra == 30), Svet.Opis(p));
            Assert.IsTrue(p.Osoblje.Any(m => m.ZadatakRB == kratak.RB && m.Uloga == PonudaOsoblja.UlogaVozovodja && m.Nedostaje), Svet.Opis(p));
        }

        // Nalaz sa pravih podataka (dorada v5): dežurni posle kratkog voza ide kući, a posle 11 h dobija drugi voz. Za prevoz i proveru je to nova
        // smena, pa pre nje treba 12 h odmora. Kraći razmak ostaje isto dežurstvo.
        [TestMethod]
        public void Vozovodja_posle_duge_pauze_u_istom_dezurstvu_mora_da_se_odmori()
        {
            foreach (double spremna in new[] { 5, 11 })
            {
                Svet w = new Svet().Pruga(1, true, 30, 1, 2);
                w.Lok(100, Svet.Serija(1, true, 2000), 1);
                w.Posao(1, 1, 2);
                w.Posao(2, 2, 1).RaspolozivOd = Svet.Sada.AddHours(spremna);
                w.Put(1, 2, 30, 30);
                w.Auto(1, 1); w.Auto(2, 2);
                OsobljeUlaz o = w.Osoblje();
                foreach (string v in new[] { RadnaMestaTaska.PrijemUn, RadnaMestaTaska.PrijemGr, RadnaMestaTaska.PredajaGr, RadnaMestaTaska.Tranzit }) o.Pravila.Pravila.Add(new PraviloMesta { VrstaTaska = v, Uloga = PonudaOsoblja.UlogaVozovodja, RB = 2 });
                w.Masinovodja(10, 1, od: -2, doH: 6); w.Masinovodja(11, 2, od: 4, doH: 16);
                RadnikTmp a = w.Masinovodja(30, 1, "DEZURSTVO"); a.Osoba.Masinovodja = false; a.Osoba.Vozovodja = true;
                PlanTmp p = w.Plan();
                Assert.AreEqual("", Svet.Krsenja(p), spremna + " h: " + Svet.Opis(p));
                Assert.AreEqual(2, p.Mere.Isplanirano, spremna + " h: " + Svet.Opis(p));
                Assert.AreEqual(spremna < 8 ? 2 : 1, p.Osoblje.Count(m => m.DeSifra == 30 && m.LokomotivaID.HasValue), spremna + " h: " + Svet.Opis(p));
            }
        }

        // 10 min za primopredaju važi i za vozovođu koji u istoj stanici prelazi na drugu lokomotivu.
        [TestMethod]
        public void Vozovodja_na_drugu_lokomotivu_prelazi_posle_10_minuta()
        {
            foreach (int min in new[] { 5, 10 })
            {
                Svet w = Mreza();
                w.U.Parametri.Vrednosti["PAUZA_MIN"] = 0;
                w.Lok(101, Svet.Serija(1, true, 2000), 4);
                w.Posao(2, 4, 1);
                w.Put(1, 4, 90, 60);
                OsobljeUlaz o = w.Osoblje();
                foreach (string v in new[] { RadnaMestaTaska.PrijemUn, RadnaMestaTaska.PrijemGr, RadnaMestaTaska.PredajaGr, RadnaMestaTaska.Tranzit }) o.Pravila.Pravila.Add(new PraviloMesta { VrstaTaska = v, Uloga = PonudaOsoblja.UlogaVozovodja, RB = 2 });
                w.Masinovodja(10, 1); w.Masinovodja(11, 4);
                RadnikTmp a = w.Masinovodja(30, 1); a.Osoba.Masinovodja = false; a.Osoba.Vozovodja = true;
                TmpPlaner pl = w.Planer();
                PlanTmp p = pl.Napravi();
                ZadatakPlana prvi = Svet.Vozovi(p, 1)[0], drugi = Svet.Vozovi(p, 2)[0];
                prvi.Polazak = Svet.Sada; prvi.Dolazak = Svet.Sada.AddHours(3);
                drugi.Polazak = prvi.Dolazak.AddMinutes(min); drugi.Dolazak = drugi.Polazak.AddHours(3);
                new TmpOsoblje(w.U, pl.Mreza, new TmpLjudi(w.U, pl.Mreza)).Dodeli(p);
                Assert.AreEqual(min == 10 ? 2 : 1, p.Osoblje.Count(m => m.DeSifra == 30 && m.LokomotivaID.HasValue), min + " min: " + Svet.Opis(p));
            }
        }

        // Nalaz sa pravih podataka: voz stiže pre ponoći, a pauza lokomotive prelazi u dan kad je posada odsutna.
        [TestMethod]
        public void Pauza_lokomotive_ne_prelazi_u_dan_odsustva()
        {
            Svet w = Mreza();
            w.U.Parametri.Vrednosti["PAUZA_MIN"] = 120;
            w.U.Prevozi[0].RaspolozivOd = Svet.Sada.AddHours(13);
            OsobljeUlaz o = w.Osoblje();
            foreach (string v in new[] { RadnaMestaTaska.PrijemUn, RadnaMestaTaska.PrijemGr, RadnaMestaTaska.PredajaGr, RadnaMestaTaska.Tranzit }) o.Pravila.Pravila.Add(new PraviloMesta { VrstaTaska = v, Uloga = PonudaOsoblja.UlogaVozovodja, RB = 2 });
            w.Masinovodja(10, 1, od: 10, doH: 22);
            RadnikTmp r = w.Masinovodja(30, 1, od: 10, doH: 22); r.Osoba.Masinovodja = false; r.Osoba.Vozovodja = true;
            foreach (int s in new[] { 10, 30 }) o.Kontekst.Odsustva.Add(new OdsustvoOsobe { DeSifra = s, Od = Svet.Sada.Date.AddDays(1), Do = Svet.Sada.Date.AddDays(3) });
            PlanTmp p = w.Plan();
            Assert.AreEqual(1, p.Mere.Isplanirano, Svet.Opis(p));
            Assert.AreEqual(2, p.Osoblje.Count(m => m.DeSifra.HasValue), Svet.Opis(p));
            Assert.AreEqual("", string.Join("; ", TmpProvera.Proveri(p, w.U).Select(x => x.Opis)));
        }

        // Dorada v4: ko jedini može da odveze mašinovođu na voz ne dobija pregled na drugom mestu.
        [TestMethod]
        public void Prevoz_masinovodje_ima_prednost_nad_pregledom()
        {
            Svet w = Mreza();
            w.Put(2, 1, 30, 30).Put(2, 4, 60, 60).Put(1, 4, 90, 90).Auto(1, 2);
            OsobljeUlaz o = w.Osoblje();
            foreach (string v in new[] { RadnaMestaTaska.PrijemUn, RadnaMestaTaska.PrijemGr, RadnaMestaTaska.PredajaGr, RadnaMestaTaska.Tranzit })
                o.Pravila.Pravila.Add(new PraviloMesta { VrstaTaska = v, Uloga = PonudaOsoblja.UlogaPredaja, Termin = RadnaMestaTaska.PosleDolaska, TrajanjeMin = 60, RB = 3 });
            w.Masinovodja(10, 2).Osoba.Auto = false;
            RadnikTmp r = w.Masinovodja(30, 2); r.Osoba.Masinovodja = false; r.Osoba.Pregledac = true;
            PlanTmp p = w.Plan();
            Assert.AreEqual(1, p.Mere.Isplanirano, Svet.Opis(p));
            PutovanjeOsobe d = p.Putovanja.Single(q => q.DeSifra == 10 && q.Svrha == SvrhaPuta.Dolazak);
            Assert.AreEqual(NacinPuta.Kolega, d.Nacin, Svet.Opis(p));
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
