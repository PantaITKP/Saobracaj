using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Planiranje.TmpPlan;

namespace Saobracaj.Planiranje.Tests
{
    // Primeri iz zahteva (stari plan): zadaci su složeni ručno, a tekst mora da bude isti, uključujući padeže iz TmpGenitiv.
    [TestClass]
    public class TekstTests
    {
        private static readonly string[] St = { "", "Valjevo", "Niš ranžirna", "Mladenovac", "Crveni Krst", "Novi Sad ranžirna", "Pančevo Glavna", "Ruma", "Subotica", "Beograd ranžirna", "Šid", "Ralja/Mladenovac", "Sremska Mitrovica", "Šabac", "Stalać", "Niš", "Beograd", "Zrenjanin" };
        private PlanTmp plan;
        private DateTime t;

        [TestInitialize]
        public void Pocetak()
        {
            t = new DateTime(2026, 12, 21, 8, 0, 0);
            plan = new PlanTmp { Od = t, Do = t.AddHours(24) };
        }

        private static int S(string naziv) { int i = Array.IndexOf(St, naziv); Assert.IsTrue(i > 0, naziv); return i; }

        private int Lok(string broj, string stanica)
        {
            plan.Lokomotive.Add(new LokomotivaPlana { ID = int.Parse(broj), Broj = broj, StanicaID = S(stanica) });
            return int.Parse(broj);
        }

        private ZadatakPlana Dodaj(string vrsta, string od, string doS, int vucna, int id = 0, int kola = 0, string serija = "Ea", bool tov = true, int grupa = 1, int? druga = null, int? prevozi = null, int minuta = 60)
        {
            var z = new ZadatakPlana { RB = plan.Zadaci.Count + 1, Vrsta = vrsta, OdID = S(od), DoID = S(doS), Polazak = t, Dolazak = t.AddMinutes(minuta) };
            t = z.Dolazak;
            z.Lokomotive.Add(new LokNaZadatku { LokomotivaID = vucna, Uloga = UlogaLok.Vucna });
            if (druga.HasValue) z.Lokomotive.Add(new LokNaZadatku { LokomotivaID = druga.Value, Uloga = UlogaLok.Druga });
            if (prevozi.HasValue) z.Lokomotive.Add(new LokNaZadatku { LokomotivaID = prevozi.Value, Uloga = UlogaLok.PreveziSe });
            if (id > 0) z.Poslovi.Add(new JobNaZadatku { JobID = id, Grupa = grupa, BrojKola = kola, Serija = serija, Tovareno = tov });
            plan.Zadaci.Add(z);
            return z;
        }

        private string Pasus(int lok, OpcijeTeksta o = null)
        {
            return new TmpTekst(plan, i => St[i], i => TmpGenitiv.Od(St[i]), o ?? new OpcijeTeksta { Trajanja = false, Osoblje = false }).Pasusi().Single(p => p.Lokomotive.Contains(lok)).Tekst;
        }

        [TestMethod]
        public void Primer_185681()
        {
            int l = Lok("185681", "Zrenjanin");
            Dodaj("PREVOZ", "Zrenjanin", "Valjevo", l, 1584, 18);
            Dodaj("PREVOZ", "Valjevo", "Niš ranžirna", l, 1584, 18, grupa: 2);
            Dodaj("REZI", "Niš ranžirna", "Mladenovac", l);
            Dodaj("PREVOZ", "Mladenovac", "Crveni Krst", l, 1581, 37);
            Assert.AreEqual("185.681 – prevlači 18 Ea tov. (ID 1584) do Valjeva. Iz Valjeva, nakon završetka carinskih formalnosti prevlači 18 Ea tov. (ID 1584) do Niš ranžirne. Iz Niš ranžirne ide reži do Mladenovca. Iz Mladenovca prevlači 37 Ea tov. (ID 1581) do Crvenog Krsta.", Pasus(l));
        }

        [TestMethod]
        public void Primer_185691()
        {
            int l = Lok("185691", "Subotica");
            Lok("647103", "Pančevo Glavna"); Lok("647001", "Beograd ranžirna"); Lok("647102", "Beograd ranžirna");
            Dodaj("PREVOZ", "Subotica", "Novi Sad ranžirna", l, 1601, 28, "Ua", false);
            Dodaj("REZI", "Novi Sad ranžirna", "Pančevo Glavna", l);
            Dodaj("PREVOZ", "Pančevo Glavna", "Ruma", l, 1578, 30, "Ua", prevozi: 647103);
            Dodaj("REZI", "Ruma", "Subotica", l);
            Dodaj("PREVOZ", "Subotica", "Beograd ranžirna", l, 1583, 32);
            Dodaj("PREVOZ", "Beograd ranžirna", "Pančevo Glavna", l, 1583, 32, prevozi: 647001);
            Dodaj("REZI", "Pančevo Glavna", "Beograd ranžirna", l);
            Dodaj("PREVOZ", "Beograd ranžirna", "Pančevo Glavna", l, 1608, 28, "Ua", false, prevozi: 647102);
            Dodaj("PREVOZ", "Pančevo Glavna", "Šid", l, 1590, 30, "Ua");
            Assert.AreEqual("185.691 – prevlači 28 Ua praz. (ID 1601) do Novog Sada ranžirne. Iz Novog Sada ranžirne ide reži do Pančevo Glavne. Iz Pančevo Glavne prevlači 30 Ua tov. (ID 1578) + lok. 647-103 do Rume. Iz Rume ide reži do Subotice. Iz Subotice prevlači 32 Ea tov. (ID 1583) do Beograd ranžirne. Iz Beograd ranžirne prevlači 32 Ea tov. (ID 1583) + lok. 647-001 do Pančevo Glavne. Iz Pančevo Glavne ide reži do Beograd ranžirne. Iz Beograd ranžirne prevlači 28 Ua praz. (ID 1608) + lok. 647-102 do Pančevo Glavne. Iz Pančevo Glavne prevlači 30 Ua tov. (ID 1590) do Šida.", Pasus(l));
        }

        [TestMethod]
        public void Primer_647001()
        {
            int l = Lok("647001", "Subotica"), e = Lok("441513", "Beograd ranžirna"), v = Lok("185691", "Beograd ranžirna");
            Dodaj("PREVOZ", "Subotica", "Beograd ranžirna", l, 1621, 24, "Za", false);
            Dodaj("PREVOZ", "Beograd ranžirna", "Ralja/Mladenovac", l, 1621, 25, "Za", false, druga: e);
            Dodaj("REZI", "Ralja/Mladenovac", "Beograd ranžirna", l);
            Dodaj("PREVOZ", "Beograd ranžirna", "Pančevo Glavna", v, 1583, 32, prevozi: l);
            Assert.AreEqual("647.001 – prevlači 24 Za praz. (ID 1621) do Beograd ranžirne. Iz Beograd ranžirne zajedno sa lok. 441-513 prevlači 25 Za praz. (ID 1621) do Ralje/Mladenovca. Iz Ralje/Mladenovca ide reži do Beograd ranžirne. Iz Beograd ranžirne je lok. 185-691 zajedno sa 32 Ea tov. (ID 1583) prevlači do Pančevo Glavne.", Pasus(l));
        }

        [TestMethod]
        public void Primer_647102()
        {
            int l = Lok("647102", "Novi Sad ranžirna"), v = Lok("185691", "Beograd ranžirna");
            Dodaj("PREVOZ", "Novi Sad ranžirna", "Sremska Mitrovica", l, 1618, 28, "Ua", false);
            Dodaj("REZI", "Sremska Mitrovica", "Šabac", l);
            Dodaj("MANEVRA", "Šabac", "Šabac", l).ManevraOpis = "izmenu Ea tov/praz. (ID 1552/1589) na 1. kolosek";
            Dodaj("REZI", "Šabac", "Šid", l);
            Dodaj("PREVOZ", "Šid", "Beograd ranžirna", l, 1608, 28, "Ua", false);
            Dodaj("PREVOZ", "Beograd ranžirna", "Pančevo Glavna", v, 1608, 28, "Ua", false, prevozi: l);
            Assert.AreEqual("647.102 – prevlači 28 Ua praz. (ID 1618) do Sremske Mitrovice. Iz Sremske Mitrovice ide reži do Šapca gde će da radi izmenu Ea tov/praz. (ID 1552/1589) na 1. kolosek. Iz Šapca ide reži do Šida. Iz Šida prevlači 28 Ua praz. (ID 1608) do Beograd ranžirne. Iz Beograd ranžirne je lok. 185-691 zajedno sa 28 Ua praz. (ID 1608) prevlači do Pančevo Glavne.", Pasus(l));
        }

        [TestMethod]
        public void Tekst_sa_trajanjem_smenom_i_osobljem()
        {
            int l = Lok("185681", "Beograd ranžirna");
            ZadatakPlana z = Dodaj("PREVOZ", "Beograd ranžirna", "Niš ranžirna", l, 1584, 18, minuta: 800);
            DateTime smena = z.Polazak.Date.AddHours(19).AddMinutes(10);
            Action<int, string, string, string, DateTime, DateTime, string, string, int?> m = (rb, uloga, ime, oj, od, doV, stOd, stDo, menja) => plan.Osoblje.Add(new MestoOsoblja
            {
                RB = rb, ZadatakRB = z.RB, LokomotivaID = l, Uloga = uloga, DeSifra = rb, Osoba = ime, OJStanicaID = S(oj), Od = od, Do = doV, StanicaOdID = S(stOd), StanicaDoID = S(stDo), MenjaRB = menja,
                Izvor = menja.HasValue ? "NA_POZIV" : "TURNUS", Korak = menja.HasValue ? 2 : 1, SmenaOd = z.Polazak.Date.AddHours(7), SmenaDo = menja.HasValue ? doV : z.Polazak.Date.AddHours(19)
            });
            m(1, PonudaOsoblja.UlogaMasinovodja, "Petar Petrović", "Beograd", z.Polazak, smena, "Beograd ranžirna", "Stalać", null);
            m(2, PonudaOsoblja.UlogaVozovodja, "Jovan Jovanović", "Beograd", z.Polazak, z.Dolazak, "Beograd ranžirna", "Niš ranžirna", null);
            m(3, PonudaOsoblja.UlogaMasinovodja, "Marko Marković", "Niš", smena, z.Dolazak, "Stalać", "Niš ranžirna", 1);
            plan.Lokomotive[0].Napomena = "Čeka nalog.";
            Assert.AreEqual("185.681 – Na lok. dolazi Petar Petrović (OJ Beograd, 07–19h, produžena smena 10 min) u st. Beograd ranžirna u 08:00. Iz Beograd ranžirne prevlači 18 Ea tov. (ID 1584) do Niš ranžirne (13 h 20 min). U st. Stalać u 19:10 smena osoblja: silazi Petar Petrović, preuzima Marko Marković (OJ Niš, na poziv). "
                + "Čeka nalog.\nOstalo osoblje: st. Beograd ranžirna – vozovođa Jovan Jovanović od 08:00.", Pasus(l, new OpcijeTeksta()));
            StringAssert.Contains(Pasus(l, new OpcijeTeksta { Vremena = true }), "do Niš ranžirne (13 h 20 min, 08:00–21:20).");
        }

        [TestMethod]
        public void Via_rasprema_i_dve_lokomotive_ceo_dan()
        {
            int a = Lok("646001", "Ruma"), b = Lok("647005", "Ruma"), c = Lok("667002", "Subotica");
            ZadatakPlana z = Dodaj("MANEVRA", "Ruma", "Ruma", a, druga: b);
            z.ManevraOpis = "po potrebi postavke/izvlačenje x La tov/praz. na IK „FIAT“";
            Assert.AreEqual("646.001/647.005 – u st. Ruma po potrebi radi postavke/izvlačenje x La tov/praz. na IK „FIAT“.", Pasus(a));
            t = plan.Od;
            Dodaj("RASPREMA", "Subotica", "Subotica", c, minuta: 720);
            Dodaj("PREVOZ", "Subotica", "Novi Sad ranžirna", c, 1586, 32, "Ua", false).ViaID = S("Zrenjanin");
            Dodaj("RASPREMA", "Novi Sad ranžirna", "Novi Sad ranžirna", c, minuta: 540);
            Assert.AreEqual("667.002 – raspremljena u st. Subotica do 20h. Iz Subotice prevlači 32 Ua praz. (ID 1586) do Novog Sada ranžirne (Via Zrenjanin) gde se rasprema.", Pasus(c));
        }

        [TestMethod]
        public void Rasprema_bez_kasnijeg_zadatka_nema_vreme()
        {
            int l = Lok("193089", "Ruma");
            Dodaj("RASPREMA", "Ruma", "Ruma", l, minuta: 1440);
            Assert.AreEqual("193.089 – raspremljena u st. Ruma.", Pasus(l));
        }

        [TestMethod]
        public void Kola_bez_serije_imaju_napomenu()
        {
            int l = Lok("185681", "Ruma");
            Dodaj("PREVOZ", "Ruma", "Šid", l, 8755, 25, "").Poslovi[0].Tovareno = null;
            Assert.AreEqual("185.681 – prevlači 25 kola (serija nije upisana, ID 8755) do Šida.", Pasus(l));
        }

        // Odeljak 6: NEDOSTAJE bez razloga, prvi čovek posle praznog mesta nije smena, ostalo osoblje ispod pasusa po stanicama.
        [TestMethod]
        public void Nedostaje_je_bez_razloga_a_ostalo_osoblje_je_u_posebnom_redu()
        {
            int l = Lok("185681", "Ruma");
            ZadatakPlana a = Dodaj("PREVOZ", "Ruma", "Šid", l, 1584, 18), b = Dodaj("REZI", "Šid", "Ruma", l), c = Dodaj("PREVOZ", "Ruma", "Subotica", l, 1590, 20);
            int rb = 0;
            Action<ZadatakPlana, string, string, int?> m = (z, uloga, ime, menja) => plan.Osoblje.Add(new MestoOsoblja
            {
                RB = ++rb, ZadatakRB = z.RB, LokomotivaID = uloga.StartsWith("PREG") || uloga == PonudaOsoblja.UlogaManevrista ? (int?)null : l, Uloga = uloga, Osoba = ime, DeSifra = ime == null ? (int?)null : ime.Length, OJStanicaID = ime == null ? (int?)null : S("Ruma"),
                Od = z.Polazak, Do = z.Dolazak, StanicaOdID = z.OdID, StanicaDoID = z.DoID, MenjaRB = menja, Izvor = ime == null ? "NEDOSTAJE" : "DEZURSTVO", Razlog = ime == null ? "13 u krugu od 100 km: 5 nemaju smenu" : null
            });
            m(a, PonudaOsoblja.UlogaMasinovodja, null, null);
            m(a, PonudaOsoblja.UlogaVozovodja, null, null);
            m(a, PonudaOsoblja.UlogaManevrista, "Jovan Jovanović", null);
            m(a, PonudaOsoblja.UlogaPrijem, "Jovan Jovanović", null);
            m(b, PonudaOsoblja.UlogaMasinovodja, "Petar Petrović", 1);
            m(c, PonudaOsoblja.UlogaMasinovodja, null, 5);
            string t = Pasus(l, new OpcijeTeksta { Trajanja = false });
            Assert.AreEqual("185.681 – NEDOSTAJE mašinovođa od " + a.Polazak.ToString("HH:mm") + ". Iz Rume prevlači 18 Ea tov. (ID 1584) do Šida. U st. Šid u " + b.Polazak.ToString("HH:mm") + " preuzima mašinovođa Petar Petrović (OJ Ruma, dežurstvo). Iz Šida ide reži do Rume. "
                + "U st. Ruma u " + c.Polazak.ToString("HH:mm") + " smena osoblja: silazi Petar Petrović, NEDOSTAJE mašinovođa. Iz Rume prevlači 20 Ea tov. (ID 1590) do Subotice.\nOstalo osoblje: st. Ruma – manevrista i pregledač kola (prijem) Jovan Jovanović, NEDOSTAJE vozovođa.", t);
            Assert.IsFalse(t.Contains("u krugu"));
        }

        [TestMethod]
        public void Genitivi()
        {
            foreach (string[] x in new[] { new[] { "Rimski Šančevi", "Rimskih Šančeva" }, new[] { "Prahovo", "Prahova" }, new[] { "Svrljig", "Svrljiga" }, new[] { "Zaječar", "Zaječara" }, new[] { "Tabanovci", "Tabanovaca" }, new[] { "Erdut", "Erduta" }, new[] { "Futog", "Futoga" }, new[] { "Lapovo", "Lapova" }, new[] { "Dobre Strane", "Dobrih Strana" }, new[] { "Beograd Centar", "Beograd Centra" } })
                Assert.AreEqual(x[1], TmpGenitiv.Od(x[0]));
        }
    }
}
