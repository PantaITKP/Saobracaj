using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Planiranje.TmpPlan;

namespace Saobracaj.Planiranje.Tests
{
    // Dorada v6, odeljak 3.6: gde je u izabranom trenutku svaka lokomotiva, čovek i automobil i šta radi.
    [TestClass]
    public class StanjeTests
    {
        private PlanTmp p;

        private static DateTime T(double h) { return Svet.Sada.Date.AddHours(h); }

        [TestInitialize]
        public void Pripremi() { p = new PlanTmp { Od = T(8), Do = T(32) }; Lok(100, 1); }

        private void Lok(int id, int stanica) { p.Lokomotive.Add(new LokomotivaPlana { ID = id, Broj = id.ToString(), StanicaID = stanica }); }

        // Put „1-2-3“, svaka deonica 30 km ako nije drugačije navedeno.
        private ZadatakPlana Voz(int rb, double od, double doH, int[] put, string vrsta = VrstaZadatka.Prevoz, int lok = 100, int[] km = null)
        {
            var z = new ZadatakPlana { RB = rb, Vrsta = vrsta, OdID = put[0], DoID = put[put.Length - 1], Polazak = T(od), Dolazak = T(doH), MasaT = 800 };
            for (int i = 1; i < put.Length; i++) z.Deonice.Add(new DeonicaRute { RB = i, VezaID = put[i - 1] * 10 + put[i], OdID = put[i - 1], DoID = put[i], Km = km == null ? 30 : km[i - 1] });
            z.Lokomotive.Add(new LokNaZadatku { LokomotivaID = lok, Uloga = UlogaLok.Vucna });
            p.Zadaci.Add(z);
            return z;
        }

        private MestoOsoblja Rad(ZadatakPlana z, int sifra, string uloga = PonudaOsoblja.UlogaMasinovodja, int lok = 100)
        {
            var m = new MestoOsoblja { RB = p.Osoblje.Count + 1, ZadatakRB = z.RB, LokomotivaID = lok, Uloga = uloga, DeSifra = sifra, Osoba = "Radnik " + sifra, OJStanicaID = 1, Od = z.Polazak, Do = z.Dolazak, StanicaOdID = z.OdID, StanicaDoID = z.DoID, Izvor = IzvorOsobe.Turnus };
            p.Osoblje.Add(m);
            return m;
        }

        private PutovanjeOsobe Put(int sifra, string svrha, string nacin, int od, int doS, double t1, double t2, int? voznja = null, int? lok = null)
        {
            var x = new PutovanjeOsobe { RB = p.Putovanja.Count + 1, DeSifra = sifra, Osoba = "Radnik " + sifra, Uloga = PonudaOsoblja.UlogaMasinovodja, Svrha = svrha, Nacin = nacin, OdID = od, DoID = doS, Polazak = T(t1), Dolazak = T(t2), VoznjaRB = voznja, LokomotivaID = lok };
            p.Putovanja.Add(x);
            return x;
        }

        // Službeni automobil: stanica, dolazak, polazak…
        private VoznjaAuta Auto(int rb, int vozilo, params double[] m)
        {
            var v = new VoznjaAuta { RB = rb, VoziloID = vozilo, Oznaka = "BG-" + vozilo };
            for (int i = 0; i < m.Length; i += 3) v.Mesta.Add(new MestoVoznje { StanicaID = (int)m[i], Dolazak = T(m[i + 1]), Polazak = T(m[i + 2]) });
            p.Voznje.Add(v);
            return v;
        }

        private StanjeLokomotive L(double h, int lok = 100) { return TmpStanje.Stanje(p, T(h)).Lokomotive.Single(x => x.LokomotivaID == lok); }
        private StanjeCoveka C(double h, int sifra) { return TmpStanje.Stanje(p, T(h)).Ljudi.Single(x => x.DeSifra == sifra); }
        private StanjeAuta A(double h, int vozilo = 7) { return TmpStanje.Stanje(p, T(h)).Automobili.Single(x => x.Kljuc == vozilo); }
        private static string M(MestoUTrenutku m) { return m.Krece ? m.OdID + "-" + m.DoID + " " + Math.Round(m.Deo, 2).ToString(System.Globalization.CultureInfo.InvariantCulture) : m.OdID.ToString(); }

        [TestMethod]
        public void Pocetak_sredina_i_kraj_voznje()
        {
            // 60 km za 2 h: prva deonica 20 km, druga 40 km, pa je u sredini puta na četvrtini druge deonice.
            ZadatakPlana z = Voz(1, 10, 12, new[] { 1, 2, 3 }, km: new[] { 20, 40 });
            Rad(z, 1);
            Assert.AreEqual("1", M(L(9.99).Mesto), "pre polaska stoji");
            Assert.AreEqual(RadLokomotive.Stoji, L(9.99).Rad);
            Assert.AreSame(z, L(9).Sledeci);
            Assert.AreEqual(T(10), L(9).SledeceVreme);
            Assert.AreEqual("1-2 0", M(L(10).Mesto));
            Assert.AreEqual("2-3 0.25", M(L(11).Mesto));
            Assert.AreEqual(23, L(11).Mesto.VezaID);
            Assert.AreEqual(1, L(11).Mesto.Deonica);
            Assert.AreEqual("Voz Radnik 1", L(11).Rad + " " + L(11).Vozac);
            Assert.AreEqual(T(12), L(11).SledeceVreme);
            Assert.AreEqual("3", M(L(12).Mesto), "u trenutku dolaska je u krajnjoj stanici");
            Assert.AreEqual(RadLokomotive.Stoji, L(12).Rad);
            Assert.IsNull(L(12).VozacID);
            Assert.IsNull(L(12).Sledeci);
            // Bez deonica (stara ručna vožnja) položaj je na pravoj liniji.
            z.Deonice.Clear();
            Assert.AreEqual("1-3 0.5", M(L(11).Mesto));
            Assert.IsNull(L(11).Mesto.VezaID);
        }

        [TestMethod]
        public void Stajanje_manevra_i_rezi()
        {
            Voz(1, 9, 10, new[] { 1, 2 }, VrstaZadatka.Rezi);
            foreach (string v in new[] { VrstaZadatka.Pauza, VrstaZadatka.Manevra, VrstaZadatka.Rasprema })
            {
                int i = p.Zadaci.Count;
                var z = new ZadatakPlana { RB = i + 1, Vrsta = v, OdID = 2, DoID = 2, Polazak = T(9 + i), Dolazak = T(10 + i) };
                z.Lokomotive.Add(new LokNaZadatku { LokomotivaID = 100, Uloga = UlogaLok.Vucna });
                p.Zadaci.Add(z);
            }
            ZadatakPlana dalje = Voz(5, 13, 14, new[] { 2, 3 });
            Assert.AreEqual("Rezi Stoji Manevra Stoji Voz Stoji", string.Join(" ", new[] { 9.5, 10.5, 11.5, 12.5, 13.5, 20 }.Select(h => L(h).Rad)));
            Assert.IsTrue(new[] { 10.5, 11.5, 12.5 }.All(h => M(L(h).Mesto) == "2"));
            Assert.AreEqual(VrstaZadatka.Manevra, L(10.5).Sledeci.Vrsta, "pauza i rasprema nisu sledeći događaj");
            Assert.AreEqual(T(12), L(11.5).SledeceVreme, "kraj manevre");
            Assert.AreSame(dalje, L(12.5).Sledeci);
            // Vožnja ima prednost nad stajanjem koje se sa njom preklapa.
            p.Zadaci.First(z => z.Vrsta == VrstaZadatka.Rasprema).Dolazak = T(13.75);
            Assert.AreEqual(RadLokomotive.Voz, L(13.5).Rad);
        }

        [TestMethod]
        public void Lokomotiva_van_stanice_prvo_dolazi_do_nje()
        {
            Voz(1, 9, 10, new[] { 1 }, VrstaZadatka.Rezi);
            Assert.AreEqual("1", M(L(9.5).Mesto));
            Assert.IsFalse(L(9.5).BezVozaca, "prilaz do stanice nije vožnja bez mašinovođe");
            p.Lokomotive.Clear(); p.Zadaci.Clear();
            Voz(1, 9, 10, new[] { 3, 4 });
            Assert.AreEqual("3", M(L(8).Mesto), "bez početne stanice je tamo odakle kreće prvi zadatak");
        }

        [TestMethod]
        public void Smena_masinovodje()
        {
            Rad(Voz(1, 10, 12, new[] { 1, 2 }), 1);
            MestoOsoblja m = Rad(Voz(2, 12.25, 14, new[] { 2, 3 }), 2);
            Assert.AreEqual(1, L(11).VozacID);
            Assert.IsNull(L(12.1).VozacID, "između smena je niko ne vozi");
            Assert.IsFalse(L(12.1).BezVozaca);
            Assert.AreEqual(2, L(13).VozacID);
            // Predaja u toku stajanja: preuzeo je pre polaska.
            m.Od = T(12.05);
            Assert.AreEqual(2, L(12.1).VozacID);
            Assert.AreEqual("Vozi 2", C(12.1, 2).Rad + " " + M(C(12.1, 2).Mesto));
            Assert.AreEqual("Slobodan 2", C(12.1, 1).Rad + " " + M(C(12.1, 1).Mesto));
        }

        [TestMethod]
        public void Dve_lokomotive_na_istom_vozu()
        {
            Lok(101, 1);
            ZadatakPlana z = Voz(1, 10, 12, new[] { 1, 2 });
            z.Lokomotive.Add(new LokNaZadatku { LokomotivaID = 101, Uloga = UlogaLok.Druga });
            Rad(z, 1); MestoOsoblja drugi = Rad(z, 2, lok: 101);
            Assert.AreEqual("1-2 0.5 1-2 0.5", M(L(11).Mesto) + " " + M(L(11, 101).Mesto));
            Assert.AreEqual("1 2", L(11).VozacID + " " + L(11, 101).VozacID);
            Assert.IsFalse(L(11).BezVozaca || L(11, 101).BezVozaca || L(11, 101).PreveziSe);
            // Kad nema drugog mašinovođe, crvena je samo ta lokomotiva; prvu i dalje vozi prvi.
            p.Osoblje.Remove(drugi);
            Assert.IsTrue(L(11, 101).BezVozaca);
            Assert.IsFalse(L(11).BezVozaca, "prva lokomotiva ima mašinovođu");
            Assert.AreEqual(1, L(11).VozacID);
        }

        [TestMethod]
        public void Lokomotiva_koja_se_prevozi()
        {
            Lok(101, 1);
            ZadatakPlana z = Voz(1, 10, 12, new[] { 1, 2 });
            z.PauzaMin = 180;
            z.Lokomotive.Add(new LokNaZadatku { LokomotivaID = 101, Uloga = UlogaLok.PreveziSe });
            Rad(z, 1);
            StanjeLokomotive s = L(11, 101);
            Assert.IsTrue(s.PreveziSe);
            Assert.AreEqual("1-2 0.5", M(s.Mesto));
            Assert.IsNull(s.VozacID);
            Assert.IsFalse(s.BezVozaca, "ne vozi, pa joj mašinovođa ne treba");
            Assert.IsFalse(L(11).PreveziSe);
            Assert.AreEqual("2", M(L(12.5, 101).Mesto));
            Assert.AreEqual(0, new TmpStanje(p).BezMasinovodje.Count);
        }

        [TestMethod]
        public void Voz_bez_masinovodje_je_crvena_oznaka()
        {
            ZadatakPlana z = Voz(1, 10, 12, new[] { 1, 2 });
            p.Osoblje.Add(new MestoOsoblja { ZadatakRB = 1, LokomotivaID = 100, Uloga = PonudaOsoblja.UlogaMasinovodja, Izvor = IzvorOsobe.Nedostaje, Od = z.Polazak, Do = z.Dolazak, StanicaOdID = 1, StanicaDoID = 2 });
            Assert.IsTrue(L(11).BezVozaca);
            Assert.IsNull(L(11).Vozac);
            OznakaPlana o = new TmpStanje(p).Oznake.Single();
            Assert.IsTrue(o.Crvena);
            Assert.AreEqual("10:00 1 100", o.Vreme.ToString("HH:mm") + " " + o.ZadatakRB + " " + o.LokomotivaID);
        }

        // Ceo dan: autom do lokomotive, čekanje, vožnja, povratak drugim našim vozom kao putnik.
        [TestMethod]
        public void Covek_kao_putnik()
        {
            Lok(101, 3);
            p.Automobili.Add(new AutoPlana { ID = 7, Oznaka = "BG-7", StanicaID = 1 });
            Rad(Voz(1, 11, 12, new[] { 2, 3 }), 1);
            Rad(Voz(2, 13, 15, new[] { 3, 2, 1 }, lok: 101), 2, lok: 101);
            VoznjaAuta v = Auto(1, 7, 1, 8.5, 8.5, 2, 9.5, 9.5);
            v.Putnici.Add(new PutnikVoznje { DeSifra = 1, OdRB = 1, DoRB = 2 });
            Put(1, SvrhaPuta.Dolazak, NacinPuta.Auto, 1, 2, 8.5, 9.5, 1);
            Put(1, SvrhaPuta.Povratak, NacinPuta.Voz, 3, 1, 13, 15, lok: 101);
            Assert.AreEqual("Slobodan 1", C(8, 1).Rad + " " + M(C(8, 1).Mesto));
            Assert.AreEqual("Putuje 1-2 0.5", C(9, 1).Rad + " " + M(C(9, 1).Mesto));
            Assert.AreEqual("1-2 0.5, ljudi 1", M(A(9).Mesto) + ", ljudi " + A(9).Ljudi);
            Assert.AreEqual("Ceka 2", C(10, 1).Rad + " " + M(C(10, 1).Mesto));
            Assert.AreEqual("Vozi 2-3 0.5", C(11.5, 1).Rad + " " + M(C(11.5, 1).Mesto));
            Assert.AreEqual("Ceka 3", C(12.5, 1).Rad + " " + M(C(12.5, 1).Mesto));
            Assert.AreEqual("Putnik 2-1 0.5", C(14.5, 1).Rad + " " + M(C(14.5, 1).Mesto));
            Assert.AreEqual(M(L(14.5, 101).Mesto), M(C(14.5, 1).Mesto), "putnik je na lokomotivi kojom putuje");
            Assert.AreEqual("Slobodan 1", C(15, 1).Rad + " " + M(C(15, 1).Mesto));
            CovekPlana c = new TmpStanje(p).Ljudi.Single(x => x.DeSifra == 1);
            Assert.AreEqual(2.5, c.Smene.Single().Sati, 0.01, "od dolaska u 9:30 do kraja vožnje u 12:00");
        }

        [TestMethod]
        public void Dolazak_sa_presedanjem_radno_vreme_od_dolaska_u_stanicu_preuzimanja()
        {
            Rad(Voz(1, 11, 12, new[] { 2, 3 }), 1);
            Put(1, SvrhaPuta.Dolazak, NacinPuta.Auto, 1, 3, 7, 8);
            Put(1, SvrhaPuta.Dolazak, NacinPuta.Auto, 3, 2, 8.5, 9.5);
            Assert.AreEqual(2.5, new TmpStanje(p).Ljudi.Single(x => x.DeSifra == 1).Smene.Single().Sati, 0.01);
        }

        // Vozovođa i pomoćnik se voze sa vozom, a pregledač zapisan uz isti voz ostaje u stanici.
        [TestMethod]
        public void Vozovodja_se_krece_sa_vozom_a_pregledac_stoji()
        {
            ZadatakPlana z = Voz(1, 10, 12, new[] { 1, 2 });
            Rad(z, 1); Rad(z, 2, PonudaOsoblja.UlogaVozovodja);
            MestoOsoblja g = Rad(z, 3, PonudaOsoblja.UlogaPrijem);
            g.LokomotivaID = null; g.StanicaDoID = 1; g.Od = T(9); g.Do = T(10);
            Assert.AreEqual("Radi 1-2 0.5", C(11, 2).Rad + " " + M(C(11, 2).Mesto));
            Assert.AreEqual("Radi 1", C(9.5, 3).Rad + " " + M(C(9.5, 3).Mesto));
            Assert.AreEqual("Slobodan 1", C(11, 3).Rad + " " + M(C(11, 3).Mesto));
            Assert.AreEqual(1, L(11).VozacID, "vozovođa nije mašinovođa");
        }

        [TestMethod]
        public void Bez_povratka_ostaje_u_stanici()
        {
            Rad(Voz(1, 10, 12, new[] { 1, 2 }), 1);
            Put(1, SvrhaPuta.Povratak, NacinPuta.Nema, 2, 1, 12.17, 12.17);
            foreach (double h in new[] { 12.2, 20, 32 }) Assert.AreEqual("BezPrevoza 2", C(h, 1).Rad + " " + M(C(h, 1).Mesto));
            Assert.AreEqual("Ceka 2", C(12.1, 1).Rad + " " + M(C(12.1, 1).Mesto));
            OznakaPlana o = new TmpStanje(p, id => "S" + id).Oznake.Single();
            Assert.IsTrue(o.Crvena);
            StringAssert.Contains(o.Tekst, "nema povratka iz st. S2");
            Assert.AreEqual(1, o.DeSifra);
        }

        [TestMethod]
        public void Prelazak_preko_ponoci()
        {
            Rad(Voz(1, 23, 25, new[] { 1, 2 }), 1);
            Assert.AreEqual("1-2 0.25 1-2 0.5 1-2 0.75", string.Join(" ", new[] { 23.5, 24, 24.5 }.Select(h => M(L(h).Mesto))));
            Assert.AreEqual("Vozi 1-2 0.5", C(24, 1).Rad + " " + M(C(24, 1).Mesto));
            Assert.AreEqual("2", M(L(25).Mesto));
            Assert.AreEqual(1, new TmpStanje(p).Ljudi[0].Smene.Count, "ponoć ne deli smenu");
            // Voz koji stiže posle kraja plana produžava osu do dolaska.
            Voz(2, 31, 34, new[] { 2, 3 });
            Assert.AreEqual(T(34), new TmpStanje(p).Do);
            Assert.AreEqual("2-3 0.67", M(L(33).Mesto));
        }

        [TestMethod]
        public void Posle_dugog_odmora_je_nova_smena()
        {
            Rad(Voz(1, 9, 11, new[] { 1, 2, 1 }), 1);
            Rad(Voz(2, 24, 26, new[] { 1, 2 }), 1);
            Rad(Voz(3, 28, 29, new[] { 2, 1 }), 1);
            TmpStanje s = new TmpStanje(p);
            CollectionAssert.AreEqual(new[] { "09:00-11:00", "00:00-05:00" }, s.Ljudi[0].Smene.Select(x => x.Od.ToString("HH:mm") + "-" + x.Do.ToString("HH:mm")).ToArray());
            Assert.AreEqual("Slobodan 1", C(18, 1).Rad + " " + M(C(18, 1).Mesto));
            Assert.AreEqual("Ceka 2", C(27, 1).Rad + " " + M(C(27, 1).Mesto));
            Assert.IsFalse(s.Oznake.Any(o => o.DeSifra == 1), "tačno 2 h čekanja nije dugo čekanje");
            p.Zadaci[2].Polazak = p.Osoblje[2].Od = T(28.1);
            OznakaPlana q = new TmpStanje(p).Oznake.Single(o => o.DeSifra == 1);
            Assert.IsFalse(q.Crvena);
            Assert.AreEqual(T(26), q.Vreme);
        }

        [TestMethod]
        public void Automobil_staje_usput_i_menja_broj_ljudi()
        {
            p.Automobili.Add(new AutoPlana { ID = 7, Oznaka = "BG-7", StanicaID = 1 });
            VoznjaAuta v = Auto(1, 7, 1, 9, 9, 2, 10, 10.5, 3, 11.5, 11.5);
            v.Putnici.Add(new PutnikVoznje { DeSifra = 1, OdRB = 1, DoRB = 2 });
            v.Putnici.Add(new PutnikVoznje { DeSifra = 2, OdRB = 1, DoRB = 3 });
            v.Putnici.Add(new PutnikVoznje { DeSifra = 3, OdRB = 2, DoRB = 3 });
            v.Putnici.Add(new PutnikVoznje { DeSifra = 4, OdRB = 2, DoRB = 3 });
            Assert.AreEqual("1 0", M(A(8.5).Mesto) + " " + A(8.5).Ljudi);
            Assert.AreEqual("1-2 0.5 2", M(A(9.5).Mesto) + " " + A(9.5).Ljudi);
            Assert.AreEqual("2", M(A(10.25).Mesto));
            Assert.AreEqual("2-3 0.5 3", M(A(11).Mesto) + " " + A(11).Ljudi);
            Assert.AreEqual("3", M(A(12).Mesto), "ostaje gde ga je poslednji ostavio");
            Assert.IsNull(A(12).Voznja);
        }

        [TestMethod]
        public void Stari_plan_bez_prevoza()
        {
            MestoOsoblja m = Rad(Voz(1, 10, 12, new[] { 1, 2 }), 1);
            m.Do = T(15);                                       // do v4 je mesto trajalo i kroz pauzu lokomotive
            TmpStanje s = new TmpStanje(p);
            Assert.IsFalse(s.ImaPrevoz);
            Assert.AreEqual(0, s.Automobili.Count);
            Assert.IsFalse(s.Oznake.Any(), "ne tvrdi da nema povratka kad se to ne zna");
            Assert.AreEqual(2, s.Ljudi[0].Smene.Single().Sati, 0.01);
            Assert.AreEqual("Slobodan 1", C(9, 1).Rad + " " + M(C(9, 1).Mesto));
            Assert.AreEqual("Slobodan 2", C(13, 1).Rad + " " + M(C(13, 1).Mesto));
            Assert.AreEqual(0, new TmpStanje(new PlanTmp { Od = T(8), Do = T(32) }).Stanje(T(9)).Lokomotive.Count, "ni prazan plan ne pada");
        }

        // Izračunat plan sa vozovima, smenama i prevozom: na svakih 5 min položaj mora da se slaže sa zadacima, vožnjama i putovanjima.
        [TestMethod]
        public void Polozaj_se_u_svakom_trenutku_slaze_sa_zadacima()
        {
            var w = new Svet().Pruga(1, false, 40, 1, 2, 3, 4, 5, 6);
            for (int a = 1; a <= 6; a++) for (int b = a + 1; b <= 6; b++) w.Put(a, b, 45 * (b - a), 35 * (b - a));
            for (int i = 0; i < 3; i++) w.Lok(100 + i, Svet.Serija(1, false, 2000), 1 + 2 * i);
            int[][] put = { new[] { 1, 6 }, new[] { 3, 1 }, new[] { 5, 2 }, new[] { 6, 3 }, new[] { 2, 6 }, new[] { 4, 1 } };
            for (int i = 0; i < put.Length; i++) w.Posao(i + 1, put[i][0], put[i][1]);
            for (int i = 1; i <= 8; i++) w.Masinovodja(i, 1 + i % 4, od: i <= 4 ? -1 : 11, doH: i <= 4 ? 11 : 23);
            for (int i = 1; i <= 4; i++) w.Auto(i, i);
            w.U.Parametri.Vrednosti["RACUN_MAX_S"] = 5;
            PlanTmp plan = w.Plan();
            Assert.IsTrue(plan.Mere.Isplanirano >= 4 && plan.Voznje.Count > 0, Svet.Opis(plan));
            Assert.AreEqual("", string.Join("\n", Neslaganja(plan).Take(10)), Svet.Opis(plan));
        }

        // Nezavisno od TmpStanje: položaj se računa iz samog zadatka, putovanja i vožnje. Koristi ga i proba na pravim planovima.
        internal static IEnumerable<string> Neslaganja(PlanTmp plan)
        {
            var st = new TmpStanje(plan);
            for (DateTime t = plan.Od; t <= st.Do; t = t.AddMinutes(5))
            {
                StanjeUTrenutku x = st.Stanje(t);
                foreach (StanjeLokomotive s in x.Lokomotive)
                {
                    List<ZadatakPlana> njeni = plan.ZaLok(s.LokomotivaID).ToList();
                    ZadatakPlana v = njeni.FirstOrDefault(z => z.Voznja && z.Polazak <= t && z.Dolazak > t), pre = njeni.Where(z => z.Dolazak <= t).OrderBy(z => z.Dolazak).LastOrDefault();
                    string gde = t.ToString("dd. HH:mm") + " lok " + s.LokomotivaID + ": ";
                    if (v == null)
                    {
                        if (s.Mesto.Krece) yield return gde + "kreće se bez vožnje";
                        if (pre != null && s.Mesto.OdID != pre.DoID && !njeni.Any(z => z.Polazak <= t && z.Dolazak > t && z.OdID == s.Mesto.OdID)) yield return gde + "stoji u " + s.Mesto.OdID + ", a stigla je u " + pre.DoID;
                        continue;
                    }
                    if (s.Zadatak != v) yield return gde + "drugi zadatak";
                    foreach (string l in Put(v, s.Mesto, t)) yield return gde + l;
                    MestoOsoblja m = plan.Osoblje.FirstOrDefault(q => q.ZadatakRB == v.RB && q.LokomotivaID == s.LokomotivaID && q.DeSifra.HasValue && q.Uloga == PonudaOsoblja.UlogaMasinovodja);
                    if (!s.PreveziSe && v.OdID != v.DoID && s.BezVozaca != (m == null)) yield return gde + "mašinovođa";
                    if (m != null && !s.PreveziSe && s.VozacID != m.DeSifra) yield return gde + "vozi " + s.VozacID + ", a u planu je " + m.DeSifra;
                }
                foreach (StanjeCoveka c in x.Ljudi)
                {
                    string gde = t.ToString("dd. HH:mm") + " čovek " + c.DeSifra + " (" + c.Rad + "): ";
                    MestoOsoblja m = plan.Osoblje.FirstOrDefault(q => q.DeSifra == c.DeSifra && q.Od <= t && TmpPrikazPrevoza.Kraj(plan, q) > t);
                    ZadatakPlana z = m == null ? null : plan.Zadatak(m.ZadatakRB);
                    PutovanjeOsobe u = plan.Putovanja.FirstOrDefault(q => q.DeSifra == c.DeSifra && q.Polazak <= t && q.Dolazak > t && q.Nacin != NacinPuta.Nema && q.Nacin != NacinPuta.Tu);
                    if (m != null && z.Voznja && m.StanicaOdID != m.StanicaDoID && t >= z.Polazak) { foreach (string l in Put(z, c.Mesto, t)) yield return gde + l; }
                    else if (m != null) { if (c.Mesto.Krece || c.Mesto.OdID != m.StanicaOdID) yield return gde + "radi u " + m.StanicaOdID + ", a prikazan je u " + c.Mesto.OdID; }
                    else if (u != null && u.Nacin == NacinPuta.Voz)
                    {
                        StanjeLokomotive s = x.Lokomotive.First(q => q.LokomotivaID == u.LokomotivaID);
                        if (c.Rad != RadCoveka.Putnik || s.Mesto.Krece != c.Mesto.Krece || s.Mesto.OdID != c.Mesto.OdID) yield return gde + "nije na lokomotivi kojom putuje";
                    }
                    else if (u != null)
                    {
                        VoznjaAuta v = plan.Voznje.FirstOrDefault(q => q.RB == u.VoznjaRB);
                        StanjeAuta a = v == null ? null : x.Automobili.First(q => q.Voznja == v || q.Kljuc == (v.VoziloID ?? -(v.VlasnikID ?? v.RB)));
                        if (c.Rad != RadCoveka.Putuje || a != null && (a.Mesto.OdID != c.Mesto.OdID || a.Mesto.DoID != c.Mesto.DoID)) yield return gde + "nije u automobilu kojim putuje";
                    }
                    else if (c.Mesto.Krece || c.Rad == RadCoveka.Vozi || c.Rad == RadCoveka.Putuje || c.Rad == RadCoveka.Putnik) yield return gde + "kreće se bez zadatka";
                }
                foreach (StanjeAuta a in x.Automobili)
                {
                    VoznjaAuta v = plan.Voznje.FirstOrDefault(q => (q.VoziloID ?? -(q.VlasnikID ?? q.RB)) == a.Kljuc && q.Polazak <= t && q.Dolazak > t);
                    if (v != a.Voznja || v == null && a.Mesto.Krece) yield return t.ToString("dd. HH:mm") + " auto " + a.Oznaka + ": druga vožnja";
                }
            }
        }

        // Pređeni deo puta po km mora da odgovara proteklom delu vremena.
        private static IEnumerable<string> Put(ZadatakPlana z, MestoUTrenutku m, DateTime t)
        {
            if (z.OdID == z.DoID) { if (m.Krece || m.OdID != z.OdID) yield return "nije u st. " + z.OdID; yield break; }
            if (!m.Krece) { yield return "stoji, a vozi se " + z.OdID + "-" + z.DoID; yield break; }
            if (z.Deonice.Count == 0) yield break;
            DeonicaRute d = z.Deonice[m.Deonica];
            if (d.OdID != m.OdID || d.DoID != m.DoID) yield return "deonica se ne slaže";
            double km = z.Deonice.Take(m.Deonica).Sum(q => (double)q.Km) + (double)d.Km * m.Deo, ukupno = z.Deonice.Sum(q => (double)q.Km), treba = ukupno * (t - z.Polazak).TotalMinutes / (z.Dolazak - z.Polazak).TotalMinutes;
            if (Math.Abs(km - treba) > 0.1) yield return "prešla " + km.ToString("0.0") + " km, a treba " + treba.ToString("0.0");
        }
    }
}
