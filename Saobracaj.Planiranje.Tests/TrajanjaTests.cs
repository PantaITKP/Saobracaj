using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.TmpPlan;

namespace Saobracaj.Planiranje.Tests
{
    [TestClass]
    public class TrajanjaTests
    {
        private static readonly TmpParametri P = new TmpParametri();

        // Prevozi 1→2 (40 km): prvi u nizu je najnoviji.
        private static List<PrevozIstorije> Istorija(string trasa, int od, int doS, bool rezi, params int[] minuta)
        {
            return minuta.Select((m, i) => new PrevozIstorije { Trasa = trasa, OdID = od, DoID = doS, Rezi = rezi, Polazak = Svet.Sada.AddDays(-1 - i), Dolazak = Svet.Sada.AddDays(-1 - i).AddMinutes(m) }).ToList();
        }

        private static List<VremeVoznje> Racun(IEnumerable<PrevozIstorije> l, Svet s)
        {
            s.Planer();
            return TmpTrajanja.Izracunaj(l, P, (a, b) => Math.Abs(a - b) * 40m, s.U.Kontekst, Svet.Sada);
        }

        private static VremeVoznje Par(List<VremeVoznje> l, bool rezi = false) { return l.SingleOrDefault(v => v.Vrsta == "PAR" && v.OdID == 1 && v.DoID == 2 && v.Rezi == rezi); }

        private static Svet Mreza() { return new Svet().Pruga(1, true, 40, 1, 2, 3, 4); }

        [TestMethod]
        public void Prosek_poslednjih_10_bez_ekstrema_a_stariji_se_ne_racunaju()
        {
            // Deset najnovijih: devet po 60 i jedan od 200 (ekstrem); jedanaesti i dvanaesti po 90 ne ulaze.
            VremeVoznje v = Par(Racun(Istorija("A", 1, 2, false, 60, 60, 60, 60, 200, 60, 60, 60, 60, 60, 90, 90), Mreza()));
            Assert.AreEqual(60m, v.Vrednost);
            Assert.AreEqual(9, v.Koriscenih);
            Assert.AreEqual(1, v.Izbacenih);
        }

        [TestMethod]
        public void Manje_od_10_koristi_koliko_ih_ima_a_manje_od_3_ne_vazi()
        {
            VremeVoznje v = Par(Racun(Istorija("A", 1, 2, false, 50, 60, 70), Mreza()));
            Assert.AreEqual(60m, v.Vrednost);
            Assert.AreEqual(3, v.Koriscenih);
            Assert.IsNull(Par(Racun(Istorija("A", 1, 2, false, 50, 60), Mreza())));
            // Tri prevoza, ali posle izbacivanja ekstrema ostaju dva.
            Assert.IsNull(Par(Racun(Istorija("A", 1, 2, false, 50, 60, 200), Mreza())));
        }

        [TestMethod]
        public void Prazan_datum_se_preskace_i_ne_zauzima_mesto_medju_10()
        {
            DateTime prazan = new DateTime(1900, 1, 1);
            List<PrevozIstorije> dobri = Istorija("A", 1, 2, false, 60, 60, 60, 60, 60, 60, 60, 60, 60, 80);
            DateTime nov = Svet.Sada.AddHours(-1);
            foreach (var los in new[]
            {
                new PrevozIstorije { Trasa = "A", OdID = 1, DoID = 2, Polazak = prazan, Dolazak = nov },
                new PrevozIstorije { Trasa = "A", OdID = 1, DoID = 2, Polazak = nov, Dolazak = prazan },
                new PrevozIstorije { Trasa = "A", OdID = 1, DoID = 2, Polazak = prazan, Dolazak = prazan },
                new PrevozIstorije { Trasa = "A", OdID = 1, DoID = 2, Polazak = nov, Dolazak = null },
                new PrevozIstorije { Trasa = "A", OdID = 1, DoID = 2, Polazak = null, Dolazak = nov }
            })
            {
                Assert.IsFalse(TmpTrajanja.Ispravan(los, 40, Svet.Sada));
                VremeVoznje v = Par(Racun(new[] { los, los, los }.Concat(dobri), Mreza()));
                Assert.AreEqual(10, v.Koriscenih, "prazan red je zauzeo mesto");
                Assert.AreEqual(62m, v.Vrednost);
            }
        }

        [TestMethod]
        public void Trajanje_nula_i_nemoguca_brzina_ne_vaze()
        {
            Func<int, bool> isp = m => TmpTrajanja.Ispravan(Istorija("A", 1, 2, false, m)[0], 40, Svet.Sada);
            Assert.IsFalse(isp(0));
            Assert.IsFalse(isp(-30));
            Assert.IsFalse(isp(19), "126 km/h");
            Assert.IsTrue(isp(20), "120 km/h");
            Assert.IsTrue(isp(480), "5 km/h");
            Assert.IsFalse(isp(490), "4,9 km/h");
        }

        private static TrajanjeVoznje Racunaj(Svet s, IEnumerable<PrevozIstorije> istorija, string trasa, int od, int doS, bool rezi = false)
        {
            s.U.Vremena = Racun(istorija, s);
            TmpPlaner pl = s.Planer();
            var deonice = s.U.Kontekst.Graf.Najkraca(od, doS);
            var delovi = new List<DeoPuta> { new DeoPuta { OdID = od, DoID = doS, TrasaBroj = trasa, TrasaID = trasa == null ? (int?)null : 1, Km = deonice.Sum(d => d.Km) } };
            return pl.Mreza.Trajanja.Racunaj(deonice, delovi, rezi);
        }

        [TestMethod]
        public void Svih_pet_nivoa()
        {
            var a = Istorija("A", 1, 2, false, 50, 50, 50);
            var b = Istorija("B", 1, 2, false, 70, 70, 70);
            TrajanjeVoznje t = Racunaj(Mreza(), a.Concat(b), "A", 1, 2);
            Assert.AreEqual(1, t.Nivo); Assert.AreEqual(50, t.Minuta); Assert.AreEqual(3, t.Uzoraka);
            t = Racunaj(Mreza(), a.Concat(b), "C", 1, 2);
            Assert.AreEqual(2, t.Nivo); Assert.AreEqual(60, t.Minuta); Assert.AreEqual(6, t.Uzoraka);
            t = Racunaj(Mreza(), a.Concat(Istorija("A", 2, 3, false, 40, 40, 40)), "C", 1, 3);
            Assert.AreEqual(3, t.Nivo); Assert.AreEqual(90, t.Minuta);
            // Prevoz 1→2 od 60 min je 40 km/h na celoj pruzi, a za 3→4 nema istorije: 40 km / 40 km/h.
            t = Racunaj(Mreza(), Istorija("A", 1, 2, false, 48, 48, 48), null, 3, 4);
            Assert.AreEqual(4, t.Nivo); Assert.AreEqual(48, t.Minuta);
            t = Racunaj(Mreza(), new PrevozIstorije[0], null, 1, 3);
            Assert.AreEqual(5, t.Nivo); Assert.AreEqual(120, t.Minuta);
            t = Racunaj(Mreza(), new PrevozIstorije[0], null, 1, 3, true);
            Assert.AreEqual(5, t.Nivo); Assert.AreEqual(96, t.Minuta);
        }

        [TestMethod]
        public void Rezi_se_racuna_odvojeno_od_vozova()
        {
            var l = Istorija("A", 1, 2, false, 60, 60, 60).Concat(Istorija("A", 1, 2, true, 30, 30, 30)).ToList();
            Assert.AreEqual(60, Racunaj(Mreza(), l, "A", 1, 2).Minuta);
            Assert.AreEqual(30, Racunaj(Mreza(), l, "A", 1, 2, true).Minuta);
        }

        private static List<VremeVoznje> SaRacunatim(IEnumerable<PrevozIstorije> l, Svet s)
        {
            TmpMreza m = s.Planer().Mreza;
            return TmpTrajanja.Izracunaj(l, P, (a, b) => m.Km(a, b), s.U.Kontekst, Svet.Sada, m.Racunato);
        }

        // 80 km na 60 km/h + 5 min = 85 min računato; 3 × 85 = 255 za voz, 2,5 × 85 = 212 za reži.
        [TestMethod]
        public void Stajanje_upisano_kao_voznja_ne_ulazi_u_istoriju_i_ne_zauzima_mesto()
        {
            Func<bool, int, List<VremeVoznje>> r = (rezi, dugo) => SaRacunatim(Istorija("A", 1, 3, rezi, dugo, dugo, dugo, dugo, dugo, dugo, dugo, dugo, dugo, dugo, 100, 100, 100), Mreza());
            Func<List<VremeVoznje>, decimal> par = l => l.Single(v => v.Vrsta == "PAR").Vrednost;
            Assert.AreEqual(100m, par(r(false, 260)));
            Assert.AreEqual(250m, par(r(false, 250)));
            Assert.AreEqual(100m, par(r(true, 220)));
            // Kraća relacija (40 km) se ne proverava.
            Assert.AreEqual(300m, Par(SaRacunatim(Istorija("A", 1, 2, false, 300, 300, 300), Mreza())).Vrednost);
        }

        [TestMethod]
        public void Bez_istorije_rezi_je_racunato_puta_koeficijent_pruge()
        {
            Svet s = Mreza();
            int[] deset = Enumerable.Repeat(90, 10).ToArray();       // 1–2: 40 km, računato 45 min, koeficijent 2
            s.U.Vremena = SaRacunatim(Istorija("A", 1, 2, true, deset), s);
            VremeVoznje k = s.U.Vremena.Single(v => v.Vrsta == "KOEF" && v.PrugaID == 1);
            Assert.AreEqual(2m, k.Vrednost);
            PutVoza p = s.Planer().Mreza.Rezi(3, 4, KlasaVoza.Za(Svet.Serija(1, true, 1000)));
            Assert.AreEqual(90, p.Trajanje.Minuta);
            StringAssert.Contains(p.Trajanje.Opis, "računato × koeficijent");
            StringAssert.Contains(p.Trajanje.Opis, "računato 45 min");
            // Devet vožnji je premalo za koeficijent.
            Assert.IsFalse(SaRacunatim(Istorija("A", 1, 2, true, deset.Take(9).ToArray()), Mreza()).Any(v => v.Vrsta == "KOEF"));
        }

        [TestMethod]
        public void Istorija_ostaje_a_kad_je_racunato_duze_uzima_se_racunato()
        {
            Svet s = Mreza();
            s.U.Vremena = SaRacunatim(Istorija("A", 1, 2, false, 70, 70, 70), s);
            PutVoza p = s.Planer().Mreza.Voz(1, 2, new KlasaVoza(), 800, 300)[0];
            Assert.AreEqual(70, p.Trajanje.Minuta);
            StringAssert.StartsWith(p.Trajanje.Opis, "istorija (3 vožnji)");
            PutVoza tezak = s.Planer().Mreza.ZaMasu(p, new[] { 120.0 });
            Assert.AreEqual(125, tezak.Trajanje.Minuta);
            StringAssert.StartsWith(tezak.Trajanje.Opis, "računato");
        }
    }
}
