using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Planiranje.TmpPlan;

namespace Saobracaj.Planiranje.Tests
{
    // Dorada v3, odeljci 3 i 6: lokomotiva ne kreće bez mašinovođe, isti čovek celu smenu, spoj bez znanja i nova pretraga.
    [TestClass]
    public class PosadaTests
    {
        private static Svet Mreza()
        {
            Svet w = new Svet().Pruga(1, true, 30, 1, 2, 3, 4).Pruga(2, true, 25, 1, 11);
            w.Lok(100, Svet.Serija(1, true, 2000), 1);
            return w;
        }

        [TestMethod]
        public void Lokomotiva_ceka_masinovodju_koji_dolazi_iz_OJ()
        {
            Svet w = Mreza();
            w.Posao(1, 2, 4);
            w.Masinovodja(10, 11, od: 2, doH: 14);                // smena od 10:00, 25 km od lokomotive = 30 min
            PlanTmp p = w.Plan();
            List<ZadatakPlana> v = Svet.Voznje(p, 100);
            Assert.AreEqual(VrstaZadatka.Rezi, v[0].Vrsta, "ni reži vožnja ne kreće bez mašinovođe");
            Assert.AreEqual(Svet.Sada.AddHours(2.5), v[0].Polazak, Svet.Opis(p));
            Assert.IsTrue(v.All(z => z.Lokomotive[0].Vozac == 10));
            Assert.AreEqual("", Svet.Krsenja(p));
            StringAssert.StartsWith(Tekst(p), "100 – Na lok. dolazi Radnik 10 (OJ S11, 10–22h) u st. S1 u 10:30.");
        }

        // Preračun i nov plan idu koji minut posle prvog; mašinovođa koji je jedva stizao tada je već na putu.
        [TestMethod]
        public void Preracun_posle_nekoliko_minuta_zadrzava_masinovodju_koji_je_krenuo()
        {
            Svet w = Mreza();
            w.Posao(1, 2, 4);
            w.Masinovodja(10, 11);
            PlanTmp p = w.Plan();
            DateTime polazak = Svet.Voznje(p, 100)[0].Polazak;
            Assert.AreEqual(Svet.Sada.AddHours(0.5), polazak, Svet.Opis(p));
            w.U.Sada = w.U.Kontekst.Sada = Svet.Sada.AddMinutes(3);
            w.Planer().Preracunaj(p);
            Assert.AreEqual("", Svet.Krsenja(p));
            Assert.AreEqual(polazak, Svet.Voznje(p, 100)[0].Polazak, Svet.Opis(p));
            Assert.AreEqual(1, p.Mere.Isplanirano);
        }

        // Svaka ručna izmena ide kroz preračun: ono što i dalje važi (vreme, mesto smene, ljudi) ne sme da se bira ispočetka.
        [TestMethod]
        public void Preracun_ne_menja_ono_sto_i_dalje_vazi()
        {
            Svet w = Mreza();
            w.Posao(1, 2, 4);
            w.Masinovodja(10, 11);
            w.Masinovodja(12, 11);
            PlanTmp p = w.Plan();
            int prvi = p.Osoblje.First(m => m.Uloga == PonudaOsoblja.UlogaMasinovodja).DeSifra.Value, drugi = prvi == 10 ? 12 : 10;
            // Isti plan sa drugim, jednako dobrim čovekom i polaskom 40 min kasnije.
            foreach (ZadatakPlana z in p.Zadaci.Where(q => !q.Stajanje)) { z.Polazak = z.Polazak.AddMinutes(40); z.Dolazak = z.Dolazak.AddMinutes(40); }
            foreach (MestoOsoblja m in p.Osoblje.Where(q => q.DeSifra == prvi)) { m.DeSifra = drugi; m.Osoba = "Radnik " + drugi; }
            string pre = string.Join("; ", p.Zadaci.Where(q => !q.Stajanje).Select(z => z.OdID + "-" + z.DoID + " " + z.Polazak.ToString("HH:mm")));
            w.Planer().Preracunaj(p);
            Assert.AreEqual(pre, string.Join("; ", p.Zadaci.Where(q => !q.Stajanje).Select(z => z.OdID + "-" + z.DoID + " " + z.Polazak.ToString("HH:mm"))));
            Assert.IsTrue(p.Osoblje.Where(m => m.Uloga == PonudaOsoblja.UlogaMasinovodja).All(m => m.DeSifra == drugi && m.Izvor == IzvorOsobe.Turnus), Svet.Opis(p));
            Assert.IsFalse(p.Zadaci.Any(z => z.Fiksan), "preračun ne zaključava zadatke");
            Assert.AreEqual("", Svet.Krsenja(p));
        }

        [TestMethod]
        public void Preracun_ponovo_bira_samo_ono_sto_vise_ne_vazi()
        {
            Svet w = Mreza();
            w.Posao(1, 2, 4);
            w.Masinovodja(10, 11);
            RadnikTmp drugi = w.Masinovodja(12, 11);
            PlanTmp p = w.Plan();
            int vozi = p.Osoblje.First(m => m.Uloga == PonudaOsoblja.UlogaMasinovodja).DeSifra.Value;
            w.U.Osoblje.Radnici.RemoveAll(r => r.Osoba.DeSifra == vozi);          // u međuvremenu odsutan
            w.Planer().Preracunaj(p);
            Assert.AreEqual(1, p.Mere.Isplanirano, Svet.Opis(p));
            Assert.IsTrue(p.Osoblje.Where(m => m.Uloga == PonudaOsoblja.UlogaMasinovodja).All(m => m.DeSifra.HasValue && m.DeSifra != vozi), Svet.Opis(p));
            Assert.AreEqual("", Svet.Krsenja(p));
        }

        [TestMethod]
        public void Nov_plan_zadrzava_masinovodju_koji_je_krenuo_na_zakljucan_zadatak()
        {
            Svet w = Mreza();
            w.Posao(1, 2, 4);
            w.Masinovodja(10, 11);
            PlanTmp p = w.Plan();
            Svet.Vozovi(p, 1)[0].Zakljucan = true;
            DateTime polazak = Svet.Vozovi(p, 1)[0].Polazak;
            w.U.Sada = w.U.Kontekst.Sada = Svet.Sada.AddMinutes(3);
            w.U.Fiksni = TmpIzmene.Fiksni(p, w.U);
            PlanTmp q = w.Plan();
            Assert.AreEqual("", Svet.Krsenja(q), Svet.Opis(q));
            Assert.AreEqual(polazak, Svet.Vozovi(q, 1)[0].Polazak);
            Assert.AreEqual(1, q.Mere.Isplanirano);
            w.U.Sada = w.U.Kontekst.Sada = Svet.Sada.AddMinutes(5);
            w.Planer().Preracunaj(q);
            Assert.AreEqual("", Svet.Krsenja(q), "i preračun novog plana");
            Assert.AreEqual(1, q.Mere.Isplanirano);
        }

        [TestMethod]
        public void Preracun_ceka_masinovodju_koji_dolazi_na_pocetku_kasnije_smene()
        {
            Svet w = Mreza();
            w.Posao(1, 2, 4).RaspolozivOd = Svet.Sada.AddHours(6);
            w.Masinovodja(10, 11, od: 7, doH: 19);
            PlanTmp p = w.Plan();
            Assert.AreEqual(1, p.Mere.Isplanirano, Svet.Opis(p));
            w.U.Sada = w.U.Kontekst.Sada = Svet.Sada.AddMinutes(1);
            w.Planer().Preracunaj(p);
            Assert.AreEqual("", Svet.Krsenja(p), Svet.Opis(p));
            Assert.AreEqual(1, p.Mere.Isplanirano);
        }

        [TestMethod]
        public void Masinovodju_zakljucanog_zadatka_ne_uzima_druga_lokomotiva()
        {
            Svet w = Mreza();
            w.Lok(101, Svet.Serija(1, true, 2000), 1);
            w.Posao(1, 2, 4);
            w.Masinovodja(10, 1, izvor: "NA_POZIV");
            PlanTmp p = w.Plan();
            ZadatakPlana z = Svet.Vozovi(p, 1)[0];
            z.Zakljucan = true;
            int lok = z.Vucna.Value;
            w.U.Sada = w.U.Kontekst.Sada = Svet.Sada.AddMinutes(1);
            // Dva nova voza koja bi drugoj lokomotivi dala više od jednog zaključanog.
            w.Posao(2, 1, 11, pre: 200);
            w.Posao(3, 11, 1, pre: 200);
            w.U.Fiksni = TmpIzmene.Fiksni(p, w.U);
            PlanTmp q = w.Plan();
            Assert.AreEqual("", Svet.Krsenja(q), Svet.Opis(q));
            Assert.AreEqual(10, Svet.Vozovi(q, 1)[0].Lokomotive.Single(l => l.LokomotivaID == lok).Vozac);
        }

        private static string Tekst(PlanTmp p) { return new TmpTekst(p, i => "S" + i, i => "S" + i).Pasusi().Single(x => x.Lokomotive.Contains(100)).Tekst; }

        [TestMethod]
        public void Bez_masinovodje_lokomotiva_stoji_a_voz_se_ne_broji()
        {
            Svet w = Mreza();
            w.Posao(1, 2, 4);
            w.Masinovodja(10, 11, bezPruge: 1);
            PlanTmp p = w.Plan();
            Assert.AreEqual(0, p.Zadaci.Count(z => z.Voznja), Svet.Opis(p));
            Assert.AreEqual(0, p.Mere.Isplanirano);
            Assert.AreEqual(1, p.Mere.CekaMasinovodju);
        }

        [TestMethod]
        public void Kad_za_voz_nema_masinovodje_lokomotiva_uzima_drugi_voz()
        {
            Svet w = Mreza().Pruga(3, true, 30, 1, 21, 22);
            w.Posao(1, 1, 22, pre: 30);
            w.Posao(2, 1, 4);
            w.Masinovodja(10, 1, bezPruge: 3);
            PlanTmp p = w.Plan();
            Assert.AreEqual(0, Svet.Vozovi(p, 1).Count);
            Assert.AreEqual(1, Svet.Vozovi(p, 2).Count, Svet.Opis(p));
            Assert.AreEqual(1, p.Mere.Isplanirano);
            Assert.AreEqual(1, p.Mere.CekaMasinovodju);
        }

        // 1 –30– 2 –(spoj)– 3 –30– 4: spoj je zasebna pruga 9.
        private static Svet Spoj(decimal km, params int[] put)
        {
            Svet w = new Svet().Pruga(1, true, 30, 1, 2).Pruga(9, true, km, 2, 3).Pruga(1, true, 30, 3, 4);
            w.Lok(100, Svet.Serija(1, true, 2000), put[0]);
            w.Posao(1, put[0], put[1]);
            return w;
        }

        [TestMethod]
        public void Spoj_do_25_km_nastavlja_i_belezi_se()
        {
            Svet w = Spoj(25, 1, 4);
            w.Masinovodja(10, 1, bezPruge: 9);
            PlanTmp p = w.Plan();
            Assert.AreEqual(1, p.Mere.Isplanirano, Svet.Opis(p));
            Assert.AreEqual("", Svet.Krsenja(p));
            SpojPlana s = p.Spojevi.Single();
            Assert.AreEqual(10, s.DeSifra);
            Assert.AreEqual(25m, s.Km);
            Assert.IsTrue(p.Problemi.Any(x => x.Razlog == TmpDopuna.SpojBezZnanja && x.Vrsta != VrstaProblema.Krsenje));
            StringAssert.Contains(Tekst(p), "bez položenog: S2 – S3, 25 km");
        }

        [TestMethod]
        public void Spoj_preko_25_km_ili_na_kraju_puta_nije_dozvoljen()
        {
            Svet w = Spoj(25.5m, 1, 4);
            w.Masinovodja(10, 1, bezPruge: 9);
            Assert.AreEqual(0, w.Plan().Mere.Isplanirano);
            w = Spoj(10, 1, 3);
            w.Masinovodja(10, 1, bezPruge: 9);
            Assert.AreEqual(0, w.Plan().Mere.Isplanirano, "spoj je na kraju puta");
            w = Spoj(10, 2, 4);
            w.Masinovodja(10, 2, bezPruge: 9);
            Assert.AreEqual(0, w.Plan().Mere.Isplanirano, "spoj je na početku puta");
        }

        [TestMethod]
        public void Provera_hvata_predug_spoj()
        {
            Svet w = Spoj(25, 1, 4);
            w.Masinovodja(10, 1, bezPruge: 9);
            PlanTmp p = w.Plan();
            w.U.Parametri.Vrednosti["SPOJ_BEZ_ZNANJA_KM"] = 20;
            Assert.IsTrue(TmpProvera.Proveri(p, w.U).Any(x => x.Razlog == "kvalifikacija"));
        }

        [TestMethod]
        public void Prednost_ima_ko_zna_ceo_put()
        {
            Svet w = Spoj(20, 1, 4);
            w.Masinovodja(10, 1, bezPruge: 9);
            w.Masinovodja(11, 1);
            PlanTmp p = w.Plan();
            Assert.AreEqual(11, Svet.Vozovi(p, 1)[0].Lokomotive[0].Vozac);
            Assert.AreEqual(0, p.Spojevi.Count);
        }

        [TestMethod]
        public void Isti_masinovodja_ostaje_na_lokomotivi_iako_je_drugi_blizi()
        {
            Svet w = Mreza();
            w.Posao(1, 1, 3); w.Posao(2, 3, 4);
            w.Masinovodja(10, 1); w.Masinovodja(11, 3);
            PlanTmp p = w.Plan();
            Assert.AreEqual(2, p.Mere.Isplanirano, Svet.Opis(p));
            Assert.AreEqual(1, Svet.Voznje(p, 100).Select(z => z.Lokomotive[0].Vozac).Distinct().Count());
            Assert.AreEqual(0, p.Mere.Smenjivanja);
        }

        private static MestoOsoblja Mesto(ZadatakPlana z, int lok, int sifra, DateTime smena)
        {
            return new MestoOsoblja { ZadatakRB = z.RB, LokomotivaID = lok, Uloga = PonudaOsobljaUloga, DeSifra = sifra, Osoba = "Radnik " + sifra, Od = z.Polazak, Do = z.Dolazak, StanicaOdID = z.OdID, StanicaDoID = z.DoID, SmenaOd = smena, SmenaDo = smena.AddHours(12), Izvor = IzvorOsobe.Turnus, OJStanicaID = z.OdID };
        }

        private const string PonudaOsobljaUloga = Saobracaj.Planiranje.Pravila.PonudaOsoblja.UlogaMasinovodja;

        [TestMethod]
        public void Provera_hvata_povratak_na_istu_lokomotivu_i_kretanje_bez_masinovodje()
        {
            Svet w = Mreza();
            w.Posao(1, 1, 2); w.Posao(2, 2, 3); w.Posao(3, 3, 4);
            w.Masinovodja(10, 1); w.Masinovodja(11, 1, "DEZURSTVO");
            PlanTmp p = w.Plan();
            List<ZadatakPlana> v = Svet.Voznje(p, 100);
            Assert.AreEqual(3, v.Count, Svet.Opis(p));
            Assert.AreEqual(0, TmpProvera.Proveri(p, w.U).Count);
            List<MestoOsoblja> m = p.Osoblje.Where(x => x.Uloga == PonudaOsobljaUloga).OrderBy(x => x.Od).ToList();
            MestoOsoblja srednji = m.Single(x => x.ZadatakRB == v[1].RB);
            p.Osoblje.Remove(srednji);
            Assert.IsTrue(TmpProvera.Proveri(p, w.U).Any(x => x.Razlog == "kretanje bez mašinovođe"));
            p.Osoblje.Add(Mesto(v[1], 100, 11, v[1].Polazak));
            Assert.IsTrue(TmpProvera.Proveri(p, w.U).Any(x => x.Razlog == "povratak na lokomotivu"), string.Join("; ", TmpProvera.Proveri(p, w.U).Select(x => x.Razlog + " " + x.Opis)));
        }

        // Nalaz sa pravih podataka: red „na poziv“ od više dana nije jedna smena; čovek radi najviše 12 h, pa odmara.
        [TestMethod]
        public void Na_poziv_kroz_dva_dana_radi_po_smenama_sa_odmorom()
        {
            Svet w = new Svet().Pruga(1, true, 60, 1, 2, 3, 4, 5, 6, 7, 8);
            w.U.PostaviPeriod(48);
            w.Lok(100, Svet.Serija(1, true, 2000), 1);
            for (int i = 1; i < 8; i++) w.Posao(i, i, i + 1);
            for (int i = 1; i < 8; i++) w.Posao(10 + i, i + 1, i);
            RadnikTmp r = w.Masinovodja(10, 1, "NA_POZIV");
            r.Do = Svet.Sada.Date.AddDays(3);
            PlanTmp p = w.Plan();
            Assert.AreEqual("", Svet.Krsenja(p));
            foreach (var g in p.Osoblje.Where(x => x.DeSifra == 10).GroupBy(x => x.SmenaOd)) Assert.IsTrue((g.Max(x => x.Do) - g.Min(x => x.Od)).TotalHours <= 12.01);
            Assert.IsTrue(p.Mere.Isplanirano > 1, Svet.Opis(p));
        }

        // Nalaz sa pravih podataka: lokomotive stoje slobodne, a pisalo je da su zauzete.
        [TestMethod]
        public void Tezak_voz_za_koji_nema_dva_masinovodje_ceka_masinovodju()
        {
            Svet w = new Svet().Pruga(1, true, 30, 1, 2, 3, 4);
            w.Lok(100, Svet.Serija(1, true, 1000), 1); w.Lok(101, Svet.Serija(1, true, 1000), 1);
            w.Posao(1, 1, 4, bruto: 1700).BrojKola = 1;             // ne može da se podeli
            w.Masinovodja(10, 1);
            PlanTmp p = w.Plan();
            ProblemPlana x = p.Problemi.Single(q => q.Vrsta == VrstaProblema.Neisplaniran);
            Assert.AreEqual(RazlogNeisplaniranog.CekaMasinovodju, x.Razlog, x.Opis);
            StringAssert.StartsWith(x.Opis, "Predložene lokomotive 100");
            Assert.AreEqual(1, p.Mere.CekaMasinovodju);
        }

        // Nalaz sa pravih podataka (ID 5103): voz podeljen na delove, a odlazak je krenuo kad je stigao prvi deo.
        [TestMethod]
        public void Odlazak_ceka_poslednji_deo_podeljenog_voza()
        {
            Svet w = new Svet().Pruga(1, true, 30, 1, 2, 3, 4);
            w.Lok(100, Svet.Serija(1, true, 1000), 1); w.Lok(101, Svet.Serija(1, true, 1000), 4);
            w.Posao(1, 1, 3, bruto: 1800);
            w.U.Parametri.Vrednosti["FAKTOR_DVE_LOK"] = 0.5m;       // ni dve ne mogu ceo voz
            PrevozPosla o = w.Posao(1, 3, 4, bruto: 600, grupa: 2);
            o.CekaGrupu1 = true; o.Merodavno = null;
            PlanTmp p = w.Plan();
            Assert.AreEqual("", Svet.Krsenja(p));
            List<ZadatakPlana> dolazak = p.Zadaci.Where(z => z.Poslovi.Any(j => j.Kljuc == "1/1")).ToList(), odlazak = p.Zadaci.Where(z => z.Poslovi.Any(j => j.Kljuc == "1/2")).ToList();
            Assert.IsTrue(dolazak.Count > 1 && odlazak.Count == 1, Svet.Opis(p));
            Assert.IsTrue(odlazak[0].Polazak >= dolazak.Max(z => z.Dolazak).AddHours(3), Svet.Opis(p));
            odlazak[0].Polazak = dolazak.Max(z => z.Dolazak).AddMinutes(-10);
            Assert.IsTrue(TmpProvera.Proveri(p, w.U).Any(x => x.Razlog == "redosled grupa"));
        }

        // Nalaz sa pravih podataka (07:00, ID 9436): izbor smena je oslobodio čoveka, a pretraga ga je i dalje vodila kao zauzetog, pa je
        // voz čekao pored slobodne lokomotive i slobodnog mašinovođe.
        [TestMethod]
        public void Voz_ne_ceka_kad_na_kraju_racuna_postoji_slobodan_covek()
        {
            Svet w = new Svet().Pruga(1, true, 30, 1, 2, 3, 4).Pruga(2, true, 25, 1, 11);
            w.Lok(100, Svet.Serija(1, true, 2000), 1); w.Lok(101, Svet.Serija(1, true, 2000), 1);
            w.Posao(1, 1, 4); w.Posao(2, 1, 3);
            w.Masinovodja(10, 11); w.Masinovodja(12, 11);
            TmpPlaner pl = w.Planer();
            bool vremeIsteklo = false;
            var a = new TmpAlgoritam(w.U, pl.Mreza, pl.Moc, new TmpLjudi(w.U, pl.Mreza));
            a.Pocni(() => vremeIsteklo, null, DateTime.Now);
            Assert.AreEqual(2, a.Najbolje.Broj, "polazni raspored ima oba voza");
            vremeIsteklo = true;
            int drugi = TmpSpisak.Poredak(w.U.Prevozi).ToList().FindIndex(x => x.JobID == 2);
            int lok = a.Najbolje.Zadaci.First(z => z.Poslovi.Any(j => j.JobID == 2)).Lokomotive[0].LokomotivaID;
            a.Najbolje.Zadaci.RemoveAll(z => z.Uloga(lok) != null);     // zadataka više nema, a stanje posade je ostalo staro
            a.Najbolje.Isplaniran[drugi] = false;
            a.Najbolje.Broj = 1;
            a.Najbolje.G.Izostavljen[drugi] = true;
            PlanTmp p = a.Zavrsi();
            Assert.AreEqual(2, p.Mere.Isplanirano, Svet.Opis(p));
            Assert.AreEqual(2, p.Zadaci.Where(z => z.Vrsta == VrstaZadatka.Prevoz).SelectMany(z => z.Lokomotive).Select(l => l.Vozac).Distinct().Count());
        }

        // Nalaz sa pravih podataka (ID 8647, Kisač): voz podeljen radi predaje, a drugi deo uzme ista lokomotiva tek pošto je njen redovni već
        // raspoređen na drugu. Isti voz tada ne sme da preuzme drugi čovek, a drugi posao lokomotiva počinje tek kad redovni zaista pređe.
        [TestMethod]
        public void Lokomotivu_sa_koje_redovni_tek_prelazi_ne_preuzima_drugi_pre_toga()
        {
            Svet w = new Svet().Pruga(1, true, 30, 1, 2, 3, 4).Pruga(2, true, 25, 1, 11);
            w.Lok(100, Svet.Serija(1, true, 2000), 1); w.Lok(101, Svet.Serija(1, true, 2000), 2);
            w.Masinovodja(10, 11); w.Masinovodja(12, 11, "NA_POZIV");
            TmpPlaner pl = w.Planer();
            var ljudi = new TmpLjudi(w.U, pl.Mreza);
            var posada = new TmpPosada(w.U, pl.Mreza, ljudi, w.U.Lokomotive);
            posada.SledeciFiksni = l => null;
            int redovni = ljudi.PoSifri[10].I, poziv = ljudi.PoSifri[12].I;
            Func<int, int, int, int, double, ZadatakPlana> voz = (job, lok, od, doS, h) =>
            {
                PutVoza put = pl.Mreza.Rezi(od, doS, KlasaVoza.Za(w.U.Lokomotive[0].Serija));
                return new ZadatakPlana { Vrsta = VrstaZadatka.Prevoz, OdID = od, DoID = doS, Polazak = Svet.Sada.AddHours(h), Dolazak = Svet.Sada.AddHours(h + 1), Deonice = put.Deonice, Lokomotive = { new LokNaZadatku { LokomotivaID = lok, Uloga = UlogaLok.Vucna } }, Poslovi = { new JobNaZadatku { JobID = job, Grupa = 1, Deo = 1, Delova = 1 } } };
            };
            Func<ZadatakPlana, int, List<Noga>> noga = (z, l) =>
            {
                Func<DateTime, List<ZadatakPlana>> napravi = x => { ZadatakPlana q = z.Kopija(); if (x > q.Polazak) { q.Polazak = x; q.Dolazak = x.AddHours(1); } return new List<ZadatakPlana> { q }; };
                return new List<Noga> { new Noga { Loks = new[] { l }, Najranije = z.Polazak, CekaH = 6, Napravi = napravi, Procena = new List<ZadatakPlana> { z } } };
            };
            TmpPosada.Ishod a = posada.Pokrij(noga(voz(1, 100, 1, 2, 2), 0), posada.Pocetno(), new[] { 10 });
            TmpPosada.Ishod b = posada.Pokrij(noga(voz(2, 101, 2, 3, 5), 1), a.S, new[] { 10 });
            Assert.AreEqual(redovni, b.S.Vozac[1], "redovni prelazi na lokomotivu 101");
            Assert.IsNull(posada.Pokrij(noga(voz(1, 100, 2, 3, 3), 0), b.S, new[] { 12 }), "ostatak istog voza");
            TmpPosada.Ishod c = posada.Pokrij(noga(voz(3, 100, 2, 3, 3), 0), b.S, new[] { 12 });
            Assert.AreEqual(poziv, c.S.Vozac[0]);
            Assert.IsTrue(c.Zadaci[0].Polazak >= b.Zadaci[0].Polazak, c.Zadaci[0].Polazak + " / " + b.Zadaci[0].Polazak);
            Assert.IsNotNull(posada.Sve(a.Zadaci.Concat(b.Zadaci).Concat(c.Zadaci).ToList()));
        }

        // ---- pretraga prema potpunoj pretrazi --------------------------------------------------------------------------------

        // Mreža od dva kraka i mali broj vozova, lokomotiva i mašinovođa; isto seme daje isti primer.
        private static Svet Mali(int seme, int vozova, int loks, int ljudi)
        {
            var s = new Random(seme);
            Svet w = new Svet().Pruga(1, true, 30, 1, 2, 3, 4, 5).Pruga(2, false, 25, 3, 6, 7);
            w.U.PostaviPeriod(12);
            SerijaLok e = Svet.Serija(1, true, 2000), d = Svet.Serija(2, false, 2000);
            for (int i = 0; i < loks; i++) w.Lok(100 + i, i % 2 == 0 ? d : e, 1 + s.Next(7));
            for (int i = 0; i < vozova; i++) { int a = 1 + s.Next(7), b = 1 + s.Next(6); if (b >= a) b++; w.Posao(i + 1, a, b, pre: s.Next(1, 60)); }
            for (int i = 0; i < ljudi; i++) w.Masinovodja(10 + i, 1 + s.Next(7), i % 3 == 2 ? "DEZURSTVO" : "TURNUS", -s.Next(1, 6), s.Next(5, 11), bezPruge: s.Next(4) == 0 ? 2 : (int?)null);
            return w;
        }

        private static void Uporedi(int seme, int vozova, int loks, int ljudi)
        {
            Svet w = Mali(seme, vozova, loks, ljudi);
            TmpPlaner pl = w.Planer();
            PlanTmp p = pl.Napravi();
            Assert.AreEqual("", Svet.Krsenja(p));
            MerePlana naj;
            double ocena = new TmpAlgoritam(w.U, pl.Mreza, pl.Moc, new TmpLjudi(w.U, pl.Mreza)).Potpuna(out naj);
            MerePlana nas = pl.Lanci[pl.NajboljiLanac];
            Assert.IsTrue(nas.Isplanirano >= naj.Isplanirano, "seme " + seme + ": " + nas.Isplanirano + " vozova, a najviše " + naj.Isplanirano + ". " + Svet.Opis(p));
            if (nas.Isplanirano > naj.Isplanirano) return;
            // Poredak je redom: na poziv, smenjivanja, pa ocena.
            int nasih = nas.NaPoziv * 100 + nas.Smenjivanja, najmanje = naj.NaPoziv * 100 + naj.Smenjivanja;
            Assert.IsTrue(nasih <= najmanje, "seme " + seme + ": na poziv " + nas.NaPoziv + " i smenjivanja " + nas.Smenjivanja + ", a najbolje " + naj.NaPoziv + " i " + naj.Smenjivanja + ". " + Svet.Opis(p));
            if (nasih == najmanje) Assert.IsTrue(nas.Ocena <= ocena * 1.02 + 0.01, "seme " + seme + ": ocena " + nas.Ocena + ", a najbolja " + ocena + ". " + Svet.Opis(p));
        }

        [TestMethod] public void Pretraga_kao_potpuna_1() { Uporedi(1, 4, 3, 5); }
        [TestMethod] public void Pretraga_kao_potpuna_2() { Uporedi(2, 4, 3, 4); }
        [TestMethod] public void Pretraga_kao_potpuna_3() { Uporedi(3, 5, 2, 4); }
        [TestMethod] public void Pretraga_kao_potpuna_4() { Uporedi(4, 4, 4, 5); }
        [TestMethod] public void Pretraga_kao_potpuna_5() { Uporedi(5, 5, 2, 5); }

        [TestMethod]
        public void Izbor_smena_kao_potpuna_pretraga()
        {
            int poredjeno = 0;
            string broj = "";
            for (int seme = 1; seme <= 8; seme++)
            {
                Svet w = Mali(seme, 3, 2, 4);
                TmpPlaner pl = w.Planer();
                PlanTmp p = pl.Napravi();
                var ljudi = new TmpLjudi(w.U, pl.Mreza);
                var smene = new TmpSmene(new TmpPosada(w.U, pl.Mreza, ljudi, w.U.Lokomotive), pl.Mreza, w.U.Parametri);
                List<ZadatakPlana> z = p.Zadaci.Where(q => !q.Stajanje).ToList();
                List<LokNaZadatku> mesta = z.SelectMany(q => q.Lokomotive).Where(q => q.Uloga != UlogaLok.PreveziSe).ToList();
                if (mesta.Count == 0 || mesta.Count > 7) { broj += " " + mesta.Count; continue; }
                double naj = double.MaxValue;
                int ukupno = (int)Math.Pow(ljudi.Svi.Count + 1, mesta.Count);
                for (int k = 0; k < ukupno; k++)
                {
                    int q = k;
                    foreach (LokNaZadatku m in mesta) { int c = q % (ljudi.Svi.Count + 1); m.Vozac = c == 0 ? (int?)null : ljudi.Svi[c - 1].Sifra; q /= ljudi.Svi.Count + 1; }
                    double? cena = smene.Cena(z);
                    if (cena < naj) naj = cena.Value;
                }
                foreach (LokNaZadatku m in mesta) m.Vozac = null;
                smene.Poboljsaj(z);
                double? nasa = smene.Cena(z);
                Assert.IsNotNull(nasa);
                Assert.IsTrue(nasa.Value <= naj * 1.02 + 0.01, "seme " + seme + ": " + nasa + ", a najbolje " + naj);
                poredjeno++;
            }
            Assert.IsTrue(poredjeno >= 4, "poređeno " + poredjeno + ", preskočeno:" + broj);
        }

        // Dorada v3, odeljak 7.
        [TestMethod]
        public void Znanje_koje_nedostaje_je_poredjano_po_koristi()
        {
            Svet w = Mreza().Pruga(3, true, 30, 1, 21, 22);
            w.Posao(1, 1, 22); w.Posao(2, 1, 22); w.Posao(3, 1, 4);
            w.Masinovodja(10, 1, bezPruge: 3); w.Masinovodja(11, 1, bezPruge: 1);
            w.Osoblje().Kontekst.Kvalifikacije.RemoveAll(k => k.DeSifra == 11 && k.PrugaID == 3);
            w.Osoblje().Kontekst.Odsustva.Add(new OdsustvoOsobe { DeSifra = 10, Vrsta = "GO", Od = Svet.Sada.Date, Do = Svet.Sada.Date });
            TmpPlaner pl = w.Planer();
            PlanTmp p = pl.Napravi();
            Assert.AreEqual(3, p.Mere.CekaMasinovodju, Svet.Opis(p));
            List<ZnanjeKojeFali> z = pl.Znanje(p);
            Assert.AreEqual(2, z.Count);
            Assert.IsTrue(z.All(q => q.DeSifra == 11), "odsutan se ne računa");
            Assert.AreEqual("S1 – S22, 60 km", z[0].Sta);
            CollectionAssert.AreEquivalent(new[] { "1/1", "2/1" }, z[0].Vozovi);
            Assert.AreEqual("S1 – S4, 90 km", z[1].Sta);
            Assert.AreEqual(2, p.Problemi.Count(x => x.Razlog == TmpZnanje.Razlog));
        }

        [TestMethod]
        public void Isti_ulaz_daje_isti_plan()
        {
            Assert.AreEqual(Svet.Opis(Mali(7, 6, 4, 5).Plan()), Svet.Opis(Mali(7, 6, 4, 5).Plan()));
        }
    }
}
