using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.TmpPlan;

namespace Saobracaj.Planiranje.Tests
{
    // Dorada v3, odeljak 2: zatvor jednog koloseka po pravcu vožnje.
    [TestClass]
    public class ZatvorTests
    {
        private static readonly DateTime T = Svet.Sada;

        // Pruga 1: 1-2-3-4 (stacionaža raste od 1 do 4), a obilazak 2-5-3 je duži.
        private static Svet Mreza(bool? dva, bool obilazak = false)
        {
            Svet s = new Svet().Pruga(1, true, 30, 1, 2, 3, 4);
            foreach (VezaMreze v in s.U.Kontekst.Veze) v.Dvokolosecna = dva;
            if (obilazak) s.Pruga(2, true, 40, 2, 5, 3);
            return s;
        }

        private static TelegramOP Telegram(Svet s, string kolosek, int od = 2, int doS = 3, double odH = -1, double doH = 3, string vrsta = "UPOZORENJE", int id = 7)
        {
            var t = new TelegramOP { ID = id, Broj = id.ToString(), PrugaID = 1, OdID = od, DoID = doS, Vrsta = vrsta, Kolosek = kolosek, VaziOd = T.AddHours(odH), VaziDo = T.AddHours(doH), Napomena = "neprekidan zatvor" };
            s.U.Kontekst.Telegrami.Add(t);
            return t;
        }

        private static ZadatakPlana Voz(Svet s, int od, int doS, out PlanTmp plan)
        {
            s.Lok(100, Svet.Serija(1, true, 2000), od);
            s.Posao(1, od, doS);
            plan = s.Plan();
            Assert.AreEqual("", Svet.Krsenja(plan));
            return Svet.Vozovi(plan, 1).SingleOrDefault();
        }

        private static ZadatakPlana Voz(Svet s, int od, int doS) { PlanTmp p; return Voz(s, od, doS, out p); }

        [TestMethod]
        public void Bez_telegrama_vozi_90_km_odmah()
        {
            ZadatakPlana z = Voz(Mreza(true), 1, 4);
            Assert.AreEqual(T, z.Polazak);
            Assert.AreEqual(0, z.ZatvorMin);
            Assert.IsNull(z.ZatvorOpis);
        }

        [TestMethod]
        public void Zatvoren_kolosek_mog_pravca_pomera_polazak()
        {
            // Desni je za vožnju u smeru rasta stacionaže (1 → 4).
            Svet s = Mreza(true);
            Telegram(s, "desni");
            ZadatakPlana z = Voz(s, 1, 4);
            Assert.IsTrue(z.Polazak > T, z.Polazak.ToString());
            StringAssert.Contains(z.ZatvorOpis, "polazak pomeren sa 08:00 na " + z.Polazak.ToString("HH:mm") + " zbog zatvora S2 – S3 (telegram 7, do 11:00)");
            Assert.IsTrue(z.Prolasci()[1].Value >= T.AddHours(3));
        }

        [TestMethod]
        public void Zatvoren_suprotan_kolosek_dodaje_15_min()
        {
            int osnovno = Voz(Mreza(true), 1, 4).TrajanjeMin;
            Svet s = Mreza(true);
            Telegram(s, "levi");
            PlanTmp p;
            ZadatakPlana z = Voz(s, 1, 4, out p);
            Assert.AreEqual(T, z.Polazak);
            Assert.AreEqual(osnovno + 15, z.TrajanjeMin);
            Assert.AreEqual(z.TrajanjeMin, z.Trajanje.Minuta);
            StringAssert.StartsWith(z.ZatvorOpis, "+15 min, zatvoren levi kolosek");
            StringAssert.Contains(new TmpTekst(p, x => "S" + x, x => "S" + x).Sve(), "+15 min, zatvoren levi kolosek S2 – S3 (telegram 7, do 11:00)");
        }

        [TestMethod]
        public void U_suprotnom_smeru_vazi_obrnuto()
        {
            Svet s = Mreza(true);
            Telegram(s, "desni");
            Assert.AreEqual(15, Voz(s, 4, 1).ZatvorMin);
            s = Mreza(true);
            Telegram(s, "levi");
            Assert.IsTrue(Voz(s, 4, 1).Polazak > T);
        }

        [TestMethod]
        public void Parametar_okrece_smer_koloseka()
        {
            Svet s = Mreza(true);
            s.U.Parametri.Vrednosti["DESNI_KOLOSEK_RAST_STACIONAZE"] = 0;
            Telegram(s, "desni");
            Assert.AreEqual(15, Voz(s, 1, 4).ZatvorMin);
        }

        [TestMethod]
        public void Dodatak_je_jednom_po_telegramu_a_ne_po_deonici()
        {
            Svet s = Mreza(true);
            Telegram(s, "levi", 1, 4);
            Assert.AreEqual(15, Voz(s, 1, 4).ZatvorMin);
            s = Mreza(true);
            Telegram(s, "levi", 1, 2);
            Telegram(s, "kolosek", 3, 4, id: 8);
            Assert.AreEqual(30, Voz(s, 1, 4).ZatvorMin);
        }

        [TestMethod]
        public void Zatvoren_kolosek_mog_pravca_se_obilazi()
        {
            Svet s = Mreza(true, true);
            Telegram(s, "desni", doH: 20);
            ZadatakPlana z = Voz(s, 1, 4);
            Assert.AreEqual(T, z.Polazak);
            Assert.IsTrue(z.Deonice.Any(d => d.DoID == 5));
            StringAssert.Contains(z.ZatvorOpis, "obilazak zbog zatvora S2 – S3 (telegram 7, do 22.12. 04:00)");
        }

        [TestMethod]
        public void Levi_i_desni_svi_i_jednokolosecna_su_ceo_zatvor()
        {
            foreach (string k in new[] { "levi i desni", "svi", "pruga", "deo pruge" })
            {
                Svet s = Mreza(true);
                Telegram(s, k);
                Assert.IsTrue(Voz(s, 1, 4).Polazak > T, k);
            }
            foreach (string k in new[] { "levi", "desni", "kolosek" })
            {
                Svet s = Mreza(false);
                Telegram(s, k);
                Assert.IsTrue(Voz(s, 1, 4).Polazak > T, "jednokolosečna, " + k);
            }
        }

        [TestMethod]
        public void Nepoznat_kolosek_na_dvokolosecnoj_dodaje_15_min()
        {
            foreach (string k in new[] { "kolosek", null })
            {
                Svet s = Mreza(true);
                Telegram(s, k);
                Assert.AreEqual(15, Voz(s, 1, 4).ZatvorMin, k);
            }
        }

        [TestMethod]
        public void Koloseci_u_stanici_i_skretnice_su_samo_upozorenje()
        {
            foreach (string k in new[] { "1,2,3.", "skretnica br.14" })
            {
                Svet s = Mreza(true);
                Telegram(s, k, 2, 2);
                ZadatakPlana z = Voz(s, 1, 4);
                Assert.AreEqual(T, z.Polazak);
                Assert.AreEqual(0, z.ZatvorMin);
                Assert.IsTrue(z.Upozorenja.Any(x => x.StartsWith("Telegram 7, st. S2")), k);
            }
        }

        [TestMethod]
        public void Svi_koloseci_stanice_zatvaraju_prolaz_kroz_nju()
        {
            Svet s = Mreza(true);
            Telegram(s, "svi", 2, 2);
            Assert.IsTrue(Voz(s, 1, 4).Polazak > T);
        }

        [TestMethod]
        public void Nepoznat_broj_koloseka_sa_susednih_deonica_a_bez_njih_dodatak_uz_upozorenje()
        {
            Svet s = Mreza(false);
            s.Veza(2, 3).Dvokolosecna = null;
            Telegram(s, "levi");
            Assert.IsTrue(Voz(s, 1, 4).Polazak > T, "susedne deonice su jednokolosečne");
            s = Mreza(null);
            Telegram(s, "desni");
            ZadatakPlana z = Voz(s, 1, 4);
            Assert.AreEqual(15, z.ZatvorMin);
            Assert.IsTrue(z.Upozorenja.Any(x => x.Contains("nije upisano da li je pruga dvokolosečna")));
        }

        [TestMethod]
        public void Bez_obilaska_i_posle_12_h_voz_nije_u_planu()
        {
            Svet s = Mreza(true);
            Telegram(s, "desni", doH: 40);
            PlanTmp p;
            Assert.IsNull(Voz(s, 1, 4, out p));
            Assert.AreEqual(RazlogNeisplaniranog.Zatvor, p.Problemi.Single(x => x.Vrsta == VrstaProblema.Neisplaniran).Razlog);
        }

        [TestMethod]
        public void Provera_nalazi_zatvoren_kolosek_i_neuracunat_dodatak()
        {
            Svet s = Mreza(true);
            PlanTmp p;
            Voz(s, 1, 4, out p);
            TelegramOP t = Telegram(s, "desni");
            Assert.IsTrue(TmpProvera.Proveri(p, s.U).Any(x => x.Razlog == "zatvor pruge"));
            t.Kolosek = "levi";
            Assert.IsTrue(TmpProvera.Proveri(p, s.U).Any(x => x.Razlog == "zatvoren kolosek"));
        }

        [TestMethod]
        public void Dodatak_ostaje_jednom_i_posle_preracuna_i_deljenja()
        {
            Svet s = Mreza(true);
            Telegram(s, "levi", 1, 4);
            s.Lok(100, Svet.Serija(1, true, 2000), 1);
            s.Posao(1, 1, 4);
            TmpPlaner pl = s.Planer();
            PlanTmp p = pl.Napravi();
            int min = Svet.Vozovi(p, 1).Single().TrajanjeMin;
            for (int i = 0; i < 2; i++)
            {
                ZadatakPlana z = Svet.Vozovi(p, 1)[0];
                ZadatakPlana[] delovi = TmpPomeranje.Podeli(pl.Mreza, z, 1);
                p.Zadaci.Remove(z);
                p.Zadaci.AddRange(delovi);
                p.Numerisi();
                Assert.AreEqual(15, Svet.Vozovi(p, 1).Sum(q => q.ZatvorMin));
                pl.Preracunaj(p);
                Assert.AreEqual(min, Svet.Vozovi(p, 1).Sum(q => q.TrajanjeMin));
                Assert.AreEqual(1, Svet.Vozovi(p, 1).Sum(q => TmpMreza.Delovi(q.ZatvorOpis).Count()));
            }
            Assert.AreEqual("", Svet.Krsenja(p));
        }

        [TestMethod]
        public void Nov_izmenjen_i_povucen_telegram_na_otvorenoj_formi()
        {
            Svet s = Mreza(true);
            TelegramOP uracunat = Telegram(s, "levi");
            PlanTmp p;
            ZadatakPlana z = Voz(s, 1, 4, out p);
            Func<TelegramOP[], List<TmpProvera.UticajTelegrama>> proveri = l => TmpProvera.Telegrami(p, s.U, l, T.AddMinutes(-1));
            Assert.AreEqual(0, proveri(new[] { uracunat }).Count, "već je u planu");
            var nov = new TelegramOP { ID = 9, Broj = "9", PrugaID = 1, OdID = 3, DoID = 4, Vrsta = "ZATVOR", Kolosek = "pruga", VaziOd = T, VaziDo = T.AddHours(9), Napomena = "neprekidan" };
            Assert.AreSame(z, proveri(new[] { uracunat, nov }).Single(x => x.Broj == "9").Zadaci.Single());
            nov.VaziOd = T.AddHours(8);
            Assert.AreEqual(0, proveri(new[] { uracunat, nov }).Count, "počinje posle prolaska");
            Assert.IsTrue(proveri(new TelegramOP[0]).Single().Povucen);
            uracunat.Kolosek = "desni";
            Assert.AreEqual("7", proveri(new[] { uracunat }).Single().Broj, "izmenjen kolosek");
        }

        [TestMethod]
        public void Provera_kratke_deonice_van_nocnog_zatvora_nije_krsenje()
        {
            // Prolazak kraći od pola minuta: noćni prozor 22:50–04:50 ne važi u 08:00.
            Svet s = new Svet().Pruga(1, true, 0.3m, 1, 2, 3);
            s.U.Kontekst.Telegrami.Add(new TelegramOP { ID = 11, Broj = "11", PrugaID = 1, OdID = 1, DoID = 3, Vrsta = "ZATVOR", Kolosek = "pruga", VaziOd = T.AddDays(-2), VaziDo = T.AddDays(2), TrajeOd = new TimeSpan(22, 50, 0), TrajeDo = new TimeSpan(4, 50, 0) });
            Voz(s, 1, 3);
        }

        [TestMethod]
        public void Zatvorene_deonice_u_periodu_za_mapu()
        {
            Svet s = Mreza(true);
            Telegram(s, "levi");
            Telegram(s, "svi", 3, 4, id: 8);
            Telegram(s, "svi", 1, 2, 30, 40, id: 9);
            List<TmpZatvori.ZatvorenaVeza> l = s.Planer().Mreza.Zatvori.UPeriodu(T, T.AddHours(24));
            Assert.AreEqual(2, l.Count);
            Assert.IsFalse(l.Single(x => x.VezaID == s.Veza(2, 3).ID).Ceo);
            Assert.IsTrue(l.Single(x => x.VezaID == s.Veza(3, 4).ID).Ceo);
            StringAssert.Contains(l.Single(x => x.Ceo).Opis, "do 11:00");
        }
    }
}
