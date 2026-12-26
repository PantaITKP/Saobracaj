using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Planiranje.TmpPlan;

namespace Saobracaj.Planiranje.Tests
{
    // Dorada v4, odeljak 2: vreme puta automobilom i početno mesto automobila.
    [TestClass]
    public class AutomobiliTests
    {
        private static readonly DateTime Ponedeljak = new DateTime(2026, 12, 21, 11, 0, 0);

        private static PuteviAuta Putevi()
        {
            var p = new PuteviAuta(new TmpParametri(), new Dictionary<int, double[]> { { 1, new[] { 44.80, 20.40 } }, { 2, new[] { 44.80, 20.90 } }, { 3, new[] { 44.80, 21.40 } } });
            p.Dodaj(1, 2, 60, 60, 10);
            return p;
        }

        [TestMethod]
        public void Vreme_puta_ima_faktor_guzvu_i_pet_minuta_za_polazak()
        {
            // 60 min na ograničenju / 0,85 × 1,10 = 77,6 → 78, i 5 min za polazak i parkiranje.
            Assert.AreEqual(Ponedeljak.AddMinutes(83), Putevi().Stize(1, 2, Ponedeljak));
            Assert.AreEqual(Ponedeljak, Putevi().Stize(1, 1, Ponedeljak));
        }

        [TestMethod]
        public void Gradski_deo_je_sporiji_samo_u_spicu_radnog_dana()
        {
            DateTime spic = new DateTime(2026, 12, 21, 7, 30, 0), subota = new DateTime(2026, 12, 26, 7, 30, 0);
            // Još 30 % na 10 min kroz grad: 77,6 + 3,5 = 81,2 → 82 + 5.
            Assert.AreEqual(spic.AddMinutes(87), Putevi().Stize(1, 2, spic));
            Assert.AreEqual(subota.AddMinutes(83), Putevi().Stize(1, 2, subota));
            Assert.AreEqual(spic.Date.AddHours(6).AddMinutes(87), Putevi().Stize(1, 2, spic.Date.AddHours(6)), "u špic ulazi usput");
        }

        [TestMethod]
        public void Par_bez_puta_je_procena_iz_vazdusne_udaljenosti()
        {
            PuteviAuta p = Putevi();
            double vazdusno = Pravila.GpsLokacije.KmVazdusno(44.80, 20.90, 44.80, 21.40);
            Assert.AreEqual(vazdusno * 1.3, p.Km(2, 3).Value, 0.1);
            Assert.IsTrue(p.Procena(2, 3));
            Assert.IsFalse(p.Procena(1, 2));
            // 60 km/h: minuta koliko i kilometara, bez faktora brzine, uz gužvu.
            Assert.AreEqual(Math.Ceiling(vazdusno * 1.3 * 1.1) + 5, (p.Stize(2, 3, Ponedeljak) - Ponedeljak).TotalMinutes, 0.01);
            Assert.IsNull(p.Km(1, 99), "bez koordinata nema ni procene");
            Assert.AreEqual(DateTime.MaxValue, p.Stize(1, 99, Ponedeljak));
        }

        [TestMethod]
        public void Najkasniji_polazak_stize_na_vreme()
        {
            PuteviAuta p = Putevi();
            foreach (int h in new[] { 6, 8, 9, 10, 14, 16, 18, 19, 23 })
            {
                DateTime rok = Ponedeljak.Date.AddHours(h), k = p.Krece(1, 2, rok);
                Assert.IsTrue(p.Stize(1, 2, k) <= rok, h + " h");
                Assert.IsTrue(p.Stize(1, 2, k.AddMinutes(1)) > rok || p.Stize(1, 2, k.AddMinutes(5)) > rok, h + " h: može i kasnije");
            }
        }

        private static TackaAuta Tacka(int id, string oznaka, double? lat, double lon = 20.40, double starostH = 0.1, double brzina = 0)
        {
            return new TackaAuta { ID = id, Oznaka = oznaka, Lat = lat, Lon = lat.HasValue ? lon : (double?)null, Vreme = lat.HasValue ? Ponedeljak.AddHours(-starostH) : (DateTime?)null, Brzina = brzina };
        }

        private static readonly Dictionary<int, double[]> Stanice = new Dictionary<int, double[]> { { 1, new[] { 44.80, 20.40 } }, { 2, new[] { 44.815, 20.40 } }, { 3, new[] { 45.80, 20.40 } } };

        private static AutoPlana Jedan(TackaAuta t, params int[] oj) { return TmpAutomobili.Napravi(new[] { t }, Stanice, new HashSet<int>(oj), new Dictionary<int, RucnoMestoAuta>(), Ponedeljak, new TmpParametri()).Single(); }

        [TestMethod]
        public void Automobil_je_u_najblizoj_stanici_a_prednost_ima_OJ_u_istom_mestu()
        {
            AutoPlana a = Jedan(Tacka(5, "BG-1", 44.811));
            Assert.AreEqual(2, a.StanicaID);
            Assert.IsTrue(a.UPlanu);
            Assert.AreEqual(Ponedeljak, a.SlobodanOd);
            Assert.AreEqual(0.58m, a.KmDoStanice.Value, "vazdušna × 1,3");
            Assert.AreEqual(1, Jedan(Tacka(5, "BG-1", 44.811), 1).StanicaID, "OJ je 0,8 km dalje");
        }

        [TestMethod]
        public void Cisterna_i_vagon_nisu_automobili()
        {
            Assert.AreEqual(0, TmpAutomobili.Napravi(new[] { Tacka(2910, "Cisterna (BG-2289-KA)", 44.8), Tacka(2964, "BG VAGON", 44.8) }, Stanice, new HashSet<int>(), new Dictionary<int, RucnoMestoAuta>(), Ponedeljak, new TmpParametri()).Count);
        }

        [TestMethod]
        public void U_pokretu_bez_GPS_star_GPS_i_daleko_od_stanice_se_ne_koriste()
        {
            foreach (var x in new[] { Tuple.Create(Tacka(5, "A", 44.8, brzina: 60), "kreće se"), Tuple.Create(Tacka(5, "A", null), "nema GPS"), Tuple.Create(Tacka(5, "A", 44.8, starostH: 30), "stara"), Tuple.Create(Tacka(5, "A", 45.2), "km od najbliže stanice") })
            {
                AutoPlana a = Jedan(x.Item1);
                Assert.IsFalse(a.UPlanu, x.Item2);
                StringAssert.Contains(a.Razlog, x.Item2);
            }
        }

        [TestMethod]
        public void Masinovodja_dolazi_drumom_uz_pet_minuta_i_primopredaju()
        {
            // Prugom je 20 km (24 min pri 50 km/h), a drumom 40 min + 5 + 10 za primopredaju: polazak najranije u 08:55.
            Svet s = new Svet().Pruga(1, true, 10, 1, 2, 3, 4).Put(3, 1, 25, 40).Put(4, 1, 35, 50).Put(4, 3, 10, 12);
            s.Lok(185, Svet.Serija(1, true, 2000), 1);
            s.Posao(100, 1, 4);
            RadnikTmp r = s.Masinovodja(1, 3);
            r.Osoba.Auto = true;
            PlanTmp p = s.Plan();
            ZadatakPlana z = Svet.Vozovi(p, 100).First();
            Assert.AreEqual(Svet.Sada.AddMinutes(55), z.Polazak, Svet.Opis(p));
            Assert.AreEqual(25m, p.Osoblje.First(m => m.DeSifra == 1).UdaljenostKm);
            Assert.AreEqual("", Svet.Krsenja(p));
        }

        [TestMethod]
        public void Rucno_mesto_ima_prednost_i_vraca_automobil_u_plan()
        {
            var rucno = new Dictionary<int, RucnoMestoAuta> { { 5, new RucnoMestoAuta { StanicaID = 3, SlobodanOd = Ponedeljak.AddHours(2), Uneto = Ponedeljak } } };
            AutoPlana a = TmpAutomobili.Napravi(new[] { Tacka(5, "A", 44.8, brzina: 60) }, Stanice, new HashSet<int>(), rucno, Ponedeljak, new TmpParametri()).Single();
            Assert.IsTrue(a.UPlanu);
            Assert.AreEqual(3, a.StanicaID);
            Assert.AreEqual(Ponedeljak.AddHours(2), a.SlobodanOd);
            Assert.AreEqual("RUCNO", a.IzvorPozicije);
            a.Iskljuci("Petar", Ponedeljak, "servis");
            Assert.IsFalse(a.UPlanu);
            StringAssert.Contains(a.Razlog, "servis");
        }
    }
}
