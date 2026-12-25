using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.TmpPlan;

namespace Saobracaj.Planiranje.Tests
{
    // Dorada v2, odeljci 4 i 5: poslovi bez ETD-a, voz umesto reži vožnje, deljenje voza i predaja lokomotive.
    [TestClass]
    public class UmestoReziTests
    {
        private static List<ZadatakPlana> Rezi(PlanTmp p) { return p.Zadaci.Where(z => z.Vrsta == VrstaZadatka.Rezi).ToList(); }
        private static void BezKrsenja(PlanTmp p) { Assert.AreEqual("", Svet.Krsenja(p), Svet.Opis(p)); }

        private static PosaoTmp Odlazak(DateTime? eta1, DateTime? eta2, DateTime? etd)
        {
            return new PosaoTmp { ID = 1, Vrsta = "UVOZ", S1 = 1, S2 = 2, S3 = 3, Stanje = new[] { "OTISLA", "STIGLA" }, ETA1 = eta1, ETA2 = eta2, ETD = etd, Bruto = new decimal?[] { 800, 400 }, BrojKola = new int?[] { 20, 20 }, Kreirano = Svet.Sada };
        }

        [TestMethod]
        public void Kola_bez_ETDa_u_stanici_spremna_su_odmah_a_ETD_se_postuje()
        {
            DateTime s = Svet.Sada;
            Assert.IsNull(TmpPoslovi.Prevozi(new[] { Odlazak(s.AddDays(-1), null, null) }, s).Single().RaspolozivOd);
            Assert.IsNull(TmpPoslovi.Prevozi(new[] { Odlazak(s.AddDays(-1), s.AddHours(8), null) }, s).Single().RaspolozivOd, "ETA2 nije vreme od kada su kola spremna");
            Assert.AreEqual(s.AddHours(5), TmpPoslovi.Prevozi(new[] { Odlazak(s.AddDays(-1), null, s.AddHours(5)) }, s).Single().RaspolozivOd);
        }

        [TestMethod]
        public void Kola_dovezena_u_planu_spremna_su_posle_pauze_i_pregleda_i_manevre()
        {
            var p = new TmpParametri();
            DateTime d = Svet.Sada;
            Assert.AreEqual(d.AddMinutes(90), TmpPomeranje.SpremnoPosleDolaska(new PrevozPosla(), d, p));
            Assert.AreEqual(d.AddMinutes(90 + 240), TmpPomeranje.SpremnoPosleDolaska(new PrevozPosla { Utovar = true }, d, p));
            Assert.AreEqual(d.AddHours(9), TmpPomeranje.SpremnoPosleDolaska(new PrevozPosla { ETD = d.AddHours(9) }, d, p));
            Assert.AreEqual(d, TmpPomeranje.SpremnoPosleDolaska(new PrevozPosla { ETD = d.AddHours(-9) }, d, p));
        }

        [TestMethod]
        public void Odlazak_bez_ETDa_ide_u_plan_posle_dolaska_uz_napomenu()
        {
            Svet w = new Svet().Pruga(1, true, 30, 1, 2, 3, 4);
            w.Lok(100, Svet.Serija(1, true, 2000), 1);
            w.Posao(1, 1, 3);
            PrevozPosla o = w.Posao(1, 3, 4, grupa: 2);
            o.CekaGrupu1 = true; o.Merodavno = null;
            PlanTmp p = w.Plan();
            BezKrsenja(p);
            ZadatakPlana dolazak = p.Zadaci.Single(z => z.Poslovi.Any(j => j.Kljuc == "1/1")), odlazak = p.Zadaci.Single(z => z.Poslovi.Any(j => j.Kljuc == "1/2"));
            Assert.AreEqual(dolazak.Dolazak.AddMinutes(90), odlazak.Polazak);
            Assert.IsTrue(odlazak.Upozorenja.Any(x => x.StartsWith("ETD nije upisan – proveriti da li su kola spremna")));
            Assert.IsFalse(dolazak.Upozorenja.Any(x => x.StartsWith("ETD nije upisan")));
        }

        // Primer korisnika: lokomotiva je u Beogradu, a sledeći posao joj je u Subotici; vozi voz bez vremena koji ide na tu stranu.
        [TestMethod]
        public void Voz_bez_vremena_se_vozi_umesto_rezi()
        {
            Svet w = new Svet().Pruga(1, true, 30, 1, 2, 3, 4, 5).Pruga(2, true, 30, 5, 6);
            w.Lok(100, Svet.Serija(1, true, 2000), 1);
            w.Posao(1, 5, 6);
            PrevozPosla x = w.Posao(2, 2, 4, grupa: 2);
            x.Merodavno = null;
            PlanTmp p = w.Plan();
            BezKrsenja(p);
            Assert.AreEqual(2, p.Mere.Isplanirano, Svet.Opis(p));
            CollectionAssert.AreEquivalent(new[] { "1-2", "4-5" }, Rezi(p).Select(z => z.OdID + "-" + z.DoID).ToArray(), Svet.Opis(p));
        }

        // Kola X stižu u plan posle odluke lokomotive 100 da krene po posao 1, pa ih raspored po redu ne vidi; provera reži vožnje ih nalazi.
        // Stoje na kraku 3–7: voz 7–4 produžava put do posla 1 za dva kraka.
        [TestMethod]
        public void Rezi_se_zamenjuje_vozom_uz_obilazak_do_30_km()
        {
            foreach (int krak in new[] { 2, 15 })
            {
                Svet w = new Svet().Pruga(1, true, 30, 1, 2, 3, 4, 5, 6).Pruga(2, true, krak, 3, 7).Pruga(3, false, 20, 8, 7);
                w.Lok(100, Svet.Serija(1, true, 2000), 1);
                w.Lok(101, Svet.Serija(2, false, 900), 8);         // dizel dovozi kola, a preslab je za odlazak
                PrevozPosla dalje = w.Posao(1, 5, 6, 1500), odlazak = w.Posao(2, 7, 4, 1500, grupa: 2);
                dalje.Merodavno = dalje.RaspolozivOd = Svet.Sada.AddHours(5.5);
                w.Posao(2, 8, 7);
                odlazak.Merodavno = null; odlazak.CekaGrupu1 = true;
                PlanTmp p = w.Plan();
                BezKrsenja(p);
                bool pre = Svet.Vozovi(p, 1)[0].Vucna == 100 && Svet.Voznje(p, 100).TakeWhile(z => z.Poslovi.All(j => j.JobID != 1)).Any(z => z.Poslovi.Any(j => j.Kljuc == "2/2"));
                Assert.IsTrue(pre, Svet.Opis(p));
                Assert.AreEqual(Svet.Sada.AddHours(5.5), Svet.Vozovi(p, 1)[0].Polazak, "sledeći zadatak ostaje na vreme");
            }
        }

        [TestMethod]
        public void Preostala_rezi_voznja_ima_razlog()
        {
            Svet w = new Svet().Pruga(1, true, 30, 1, 2, 3, 4, 5);
            w.Lok(100, Svet.Serija(1, true, 1000), 1);
            w.Posao(1, 4, 5);
            PrevozPosla x = w.Posao(2, 1, 4, 9000);
            PlanTmp p = w.Plan();
            BezKrsenja(p);
            ZadatakPlana r = Rezi(p).Single();
            string zasto = r.Upozorenja.Single(q => q.StartsWith(TmpDopuna.ZastoRezi));
            StringAssert.Contains(zasto, "ID 2 S1 – S4: voz od 9000 t je pretežak");
            w.U.Prevozi.Remove(x);
            zasto = Rezi(w.Plan()).Single().Upozorenja.Single(q => q.StartsWith(TmpDopuna.ZastoRezi));
            StringAssert.Contains(zasto, "nema kola za prevoz na putu S1 – S4");
        }

        // Put od 600 km: jedna lokomotiva u periodu ne stiže da se vrati po drugi deo.
        private static Svet Dugacka() { return new Svet().Pruga(1, true, 200, 1, 2, 3, 4); }

        private static Dictionary<int, List<ZadatakPlana>> Delovi(PlanTmp p, int posao) { return Svet.Vozovi(p, posao).GroupBy(z => z.Poslovi[0].Deo).ToDictionary(g => g.Key, g => g.ToList()); }

        [TestMethod]
        public void Delovi_se_mere_prema_lokomotivama_koje_postoje_i_smeju_da_budu_razliciti()
        {
            Svet w = Dugacka();
            w.Lok(100, Svet.Serija(1, true, 1000), 1);
            w.Lok(101, Svet.Serija(2, true, 500), 1); w.Lok(102, Svet.Serija(2, true, 500), 1);
            w.U.Parametri.Vrednosti["FAKTOR_DVE_LOK"] = 0.1m;      // dve zajedno ovde ne pomažu
            w.Posao(1, 1, 4, 1600);                                 // 20 kola po 80 t
            PlanTmp p = w.Plan();
            BezKrsenja(p);
            Assert.AreEqual(1, p.Mere.Isplanirano, Svet.Opis(p));
            Dictionary<int, List<ZadatakPlana>> d = Delovi(p, 1);
            Assert.AreEqual(3, d.Count, Svet.Opis(p));
            Assert.AreEqual(20, d.Values.Sum(q => q[0].Poslovi[0].BrojKola.Value));
            Assert.IsTrue(d.Values.Select(q => q[0].Poslovi[0].BrojKola).Distinct().Count() > 1);
        }

        [TestMethod]
        public void Deo_voza_smeju_da_vuku_dve_lokomotive()
        {
            Svet w = Dugacka();
            for (int i = 0; i < 4; i++) w.Lok(100 + i, Svet.Serija(1, true, 500), 1);
            w.Posao(1, 1, 4, 1800);                                 // 20 kola po 90 t: 10 kola po deonici za dve (900 t)
            PlanTmp p = w.Plan();
            BezKrsenja(p);
            Assert.AreEqual(1, p.Mere.Isplanirano, Svet.Opis(p));
            Dictionary<int, List<ZadatakPlana>> d = Delovi(p, 1);
            Assert.AreEqual(2, d.Count, Svet.Opis(p));
            Assert.IsTrue(d.Values.All(q => q.All(z => z.Vucne.Count() == 2)), Svet.Opis(p));
        }

        [TestMethod]
        public void Deo_voza_se_ne_salje_bez_ostalih_delova()
        {
            Svet w = Dugacka();
            w.Lok(100, Svet.Serija(1, true, 1000), 1);
            w.Posao(1, 1, 4, 1600);
            PlanTmp p = w.Plan();
            BezKrsenja(p);
            Assert.AreEqual(0, Svet.Vozovi(p, 1).Count, Svet.Opis(p));
            ProblemPlana n = p.Problemi.Single(x => x.Vrsta == VrstaProblema.Neisplaniran);
            Assert.AreEqual(RazlogNeisplaniranog.Lokomotiva, n.Razlog);
            StringAssert.Contains(n.Opis, "u 2 dela");
        }

        [TestMethod]
        public void Provera_hvata_deo_voza_bez_ostalih_delova()
        {
            Svet w = Dugacka();
            w.Lok(100, Svet.Serija(1, true, 1000), 1); w.Lok(101, Svet.Serija(1, true, 1000), 1);
            w.U.Parametri.Vrednosti["FAKTOR_DVE_LOK"] = 0.1m;
            w.Posao(1, 1, 4, 1600);
            PlanTmp p = w.Plan();
            BezKrsenja(p);
            Assert.AreEqual(2, Delovi(p, 1).Count, Svet.Opis(p));
            ZadatakPlana drugi = Svet.Vozovi(p, 1).Last();
            p.Zadaci.Remove(drugi);
            Assert.AreEqual(1, TmpProvera.Proveri(p, w.U).Count(x => x.Razlog == "deo voza"));
            Svet.Vozovi(p, 1)[0].Rucno = true;                      // ručna izmena korisnika je dozvoljena
            Assert.AreEqual(0, TmpProvera.Proveri(p, w.U).Count(x => x.Razlog == "deo voza"));
        }

        // Električna vuče sama do kraja mreže, a dalje moraju dve dizel lokomotive.
        [TestMethod]
        public void Predaja_na_kraju_mreze_a_dalje_dve()
        {
            Svet w = new Svet().Pruga(1, true, 40, 1, 2, 3).Pruga(2, false, 40, 3, 4, 5);
            w.Lok(100, Svet.Serija(1, true, 3000), 1);
            w.Lok(200, Svet.Serija(2, false, 800), 3); w.Lok(201, Svet.Serija(2, false, 800), 3);
            w.U.Parametri.Vrednosti["MAX_REZI_KM_PO_POSLU"] = 50;   // dizel lokomotive ne smeju po voz u stanicu 1
            w.Posao(1, 1, 5, 1400);
            PlanTmp p = w.Plan();
            BezKrsenja(p);
            Assert.AreEqual(1, p.Mere.Isplanirano, Svet.Opis(p));
            List<ZadatakPlana> v = Svet.Vozovi(p, 1);
            Assert.AreEqual(3, v[0].DoID, Svet.Opis(p));
            CollectionAssert.AreEqual(new[] { 100 }, v[0].Vucne.ToArray());
            CollectionAssert.AreEquivalent(new[] { 200, 201 }, v[1].Vucne.ToArray());
        }

        [TestMethod]
        public void Voz_koji_ne_moze_ni_na_jedan_nacin_ima_razlog_masa_i_sta_je_probano()
        {
            Svet w = Dugacka();
            w.Lok(100, Svet.Serija(1, true, 500), 1); w.Lok(101, Svet.Serija(1, true, 500), 1);
            w.Posao(1, 1, 4, 9000);                                 // 450 t po kolima: deo od jednih kola
            PlanTmp p = w.Plan();
            ProblemPlana n = p.Problemi.Single(x => x.Vrsta == VrstaProblema.Neisplaniran);
            Assert.AreEqual(RazlogNeisplaniranog.Masa, n.Razlog);
            foreach (string s in new[] { "jedna lokomotiva do 500 t", "dve do 900 t", "deljenje ni u 6 delova", "predaja" }) StringAssert.Contains(n.Opis, s);
        }
    }
}
