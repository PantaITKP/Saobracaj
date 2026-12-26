using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.TmpPlan;

namespace Saobracaj.Planiranje.Tests
{
    // Dorada v4, odeljak 7: zašto mašinovođe nemaju posao i zašto vozovi čekaju.
    [TestClass]
    public class NeiskorisceniTests
    {
        // Voz S1–S4 (90 km); druga pruga vodi 200 km dalje.
        private static Svet Mreza()
        {
            Svet w = new Svet().Pruga(1, true, 30, 1, 2, 3, 4).Pruga(2, true, 100, 4, 21, 22);
            w.Lok(100, Svet.Serija(1, true, 2000), 1);
            w.Lok(101, Svet.Serija(2, true, 100), 1);
            w.Posao(1, 1, 4);
            return w;
        }

        private static Neiskorisceno Nadji(Svet w, out PlanTmp p) { TmpPlaner pl = w.Planer(); p = pl.Napravi(); return pl.Neiskorisceno(p); }

        [TestMethod]
        public void Ko_ne_zna_seriju_pise_koju_i_voz_moze_kad_bi_je_znao()
        {
            Svet w = Mreza();
            w.Masinovodja(10, 1, bezSerije: 1);
            PlanTmp p;
            Neiskorisceno n = Nadji(w, out p);
            CovekBezPosla c = n.Ljudi.Single();
            Assert.AreEqual(10, c.R.Osoba.DeSifra);
            StringAssert.Contains(c.Razlog, "ne zna seriju 1");
            VozKojiCeka v = n.Vozovi.Single();
            Assert.AreEqual(1, v.Provereno);
            CollectionAssert.AreEqual(new[] { KociVoz.Znanje }, v.Otvara.ToArray());
            Assert.IsFalse(v.Moze);
            Assert.IsTrue(p.Problemi.Any(x => x.Razlog == TmpNeiskorisceno.BezPosla && x.Opis.Contains("Radnik 10")), Svet.Opis(p));
            Assert.IsTrue(p.Problemi.Any(x => x.Razlog == TmpNeiskorisceno.ZastoCeka && x.JobID == 1));
        }

        // Nalaz sa pravih podataka: čovek na poziv ima posao pred sam početak narednog reda; analiza je prekidala pravljenje plana.
        [TestMethod]
        public void Posao_pred_pocetak_narednog_dezurstva_ne_prekida_plan()
        {
            Svet w = Mreza();
            w.Posao(2, 4, 21);
            RadnikTmp r = w.Masinovodja(10, 1, "NA_POZIV", bezPruge: 2);
            TmpPlaner pl = w.Planer();
            PlanTmp p = pl.Napravi();
            Assert.IsTrue(p.Problemi.Any(x => x.Razlog == RazlogNeisplaniranog.CekaMasinovodju), Svet.Opis(p));
            r.Od = p.Osoblje.Where(m => m.DeSifra == 10).Min(m => m.Od).AddMinutes(30);
            Assert.IsNotNull(TmpNeiskorisceno.Nadji(p, w.U, pl.Mreza, new TmpLjudi(w.U, pl.Mreza)));
        }

        // Nalaz sa pravih podataka (07:00, ID 9436): put je zatvoren telegramom, a obilazak čovek ne zna; pisalo je „slobodan čovek postoji“.
        [TestMethod]
        public void Zbog_zatvora_se_gleda_znanje_obilaska()
        {
            Svet w = Mreza().Pruga(3, true, 35, 2, 9, 3);
            w.U.Kontekst.Telegrami.Add(new TelegramOP { ID = 7, Broj = "7", PrugaID = 1, OdID = 2, DoID = 3, Vrsta = "ZATVOR", Kolosek = "pruga", VaziOd = Svet.Sada.AddHours(-1), VaziDo = Svet.Sada.AddHours(20) });
            w.Masinovodja(10, 1, bezPruge: 3);
            PlanTmp p;
            Neiskorisceno n = Nadji(w, out p);
            Assert.AreEqual(0, p.Mere.Isplanirano, Svet.Opis(p));
            VozKojiCeka v = n.Vozovi.Single();
            Assert.IsFalse(v.Moze, TmpNeiskorisceno.Opis(v));
            CollectionAssert.AreEqual(new[] { KociVoz.Znanje }, v.Otvara.ToArray());
            StringAssert.Contains(n.Ljudi.Single().Razlog, "ne zna prugu S2 – S3");
        }

        [TestMethod]
        public void Ko_ne_zna_prugu_pise_koju()
        {
            Svet w = Mreza();
            w.Masinovodja(10, 1, bezPruge: 1);
            PlanTmp p;
            StringAssert.Contains(Nadji(w, out p).Ljudi.Single().Razlog, "ne zna prugu S1 – S4");
        }

        [TestMethod]
        public void Daleko_od_svakog_voza_nema_posla_do_100_km()
        {
            Svet w = Mreza();
            w.Masinovodja(10, 1);
            w.Masinovodja(11, 22);
            PlanTmp p;
            CovekBezPosla c = Nadji(w, out p).Ljudi.Single();
            Assert.AreEqual(11, c.R.Osoba.DeSifra);
            StringAssert.Contains(c.Razlog, "nema posla do 100 km");
        }

        [TestMethod]
        public void Ko_je_mogao_a_vozi_drugi_ima_boljeg_kandidata()
        {
            Svet w = Mreza();
            w.Masinovodja(10, 1);
            w.Masinovodja(11, 1);
            PlanTmp p;
            Neiskorisceno n = Nadji(w, out p);
            StringAssert.Contains(n.Ljudi.Single().Razlog, "bolji kandidat");
            Assert.AreEqual(0, n.Vozovi.Count);
        }

        [TestMethod]
        public void Kratka_smena_je_raspored_smena()
        {
            Svet w = Mreza();
            w.Masinovodja(10, 1, doH: 0.4);
            PlanTmp p;
            VozKojiCeka v = Nadji(w, out p).Vozovi.Single();
            CollectionAssert.AreEqual(new[] { KociVoz.Smene }, v.Otvara.ToArray());
        }

        [TestMethod]
        public void Bez_prevoza_koci_prevoz()
        {
            // OJ je u S3, bez dozvole i bez kolege: do lokomotive u S1 nema čime.
            Svet w = Mreza();
            w.Put(3, 1, 60, 50);
            w.Masinovodja(10, 3).Osoba.Auto = false;
            PlanTmp p;
            Neiskorisceno n = Nadji(w, out p);
            Assert.AreEqual(0, p.Mere.Isplanirano, Svet.Opis(p));
            CollectionAssert.AreEqual(new[] { KociVoz.Prevoz }, n.Vozovi.Single().Otvara.ToArray());
            StringAssert.Contains(n.Ljudi.Single().Razlog, "nema prevoza");
        }
    }
}
