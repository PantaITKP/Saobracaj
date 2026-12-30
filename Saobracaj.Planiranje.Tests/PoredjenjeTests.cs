using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.TmpPlan;

namespace Saobracaj.Planiranje.Tests
{
    // „Uporedi sa planom operatike“: iste najave i lokomotive u oba plana, a program ne vidi raspored iz teksta.
    [TestClass]
    public class PoredjenjeTests
    {
        private const int A = 185681, B = 185691, D = 647001, X = 185700;

        // Pet stanica na 30 km; X je lokomotiva koje nema u tekstu.
        private static Svet Mreza(int a = 1, int b = 1, int d = 1, int x = 1)
        {
            var s = new Svet().Pruga(1, true, 30, 1, 2, 3, 4, 5);
            s.U.Izvor = IzvorPlana.Najava;
            s.U.Parametri.Vrednosti["RACUN_MAX_S"] = 2;
            s.Lok(A, Svet.Serija(1, true, 2000), a);
            s.Lok(B, Svet.Serija(1, true, 2000), b);
            s.Lok(D, Svet.Serija(2, false, 1000), d);
            s.Lok(X, Svet.Serija(1, true, 2000), x);
            for (int i = 1; i < 9; i++) s.Masinovodja(i, 1 + i % 5, od: -1, doH: 30);
            return s;
        }

        private static NajavaTmp Naj(int id, int od, int doS, int status = 1, decimal? bruto = 800) { return new NajavaTmp { ID = id, Status = status, StatusOpis = status == 5 ? "U putu" : status == 7 ? "Predato" : "Najava", Otpravna = od, Uputna = doS, BrojKola = 20, Serija = "Ea", Bruto = bruto, Neto = bruto / 2, Tovareno = true, Duzina = 280, ImaNhm = true, ImaPlatioca = true, Primanje = Svet.Sada.AddHours(-2) }; }

        private static TmpPoredjenje P(Svet s, string tekst, params NajavaTmp[] najave)
        {
            var u = new SifarnikOperatike { Lokomotive = s.U.Lokomotive, Najave = najave.ToList(), Parametri = s.U.Parametri };
            foreach (KeyValuePair<int, string> x in s.U.Kontekst.NaziviStanica) { u.Stanice.Add(new StanicaTeksta { ID = x.Key, Naziv = x.Value, UMrezi = true }); u.StaniceNajava[x.Key] = new StanicaNajave { ID = x.Key, Naziv = x.Value, Drzava = "SRB", PlanID = x.Key, PlanDrzava = "SRB" }; }
            s.U.StaniceNajava = new Dictionary<int, StanicaNajave>(u.StaniceNajava);
            s.U.Najave = najave.ToList();
            s.U.Kontekst.Graf = new Saobracaj.Planiranje.Pravila.Graf(s.U.Kontekst.Veze);
            u.Km = new TmpMreza(s.U.Kontekst, s.U.Trase, s.U.Vremena, s.U.Parametri).Km;
            return new TmpPoredjenje(TmpOperatika.Procitaj(tekst, Svet.Sada, u), null, s.U);
        }

        private static string Ulaze(IEnumerable<StavkaPoredjenja> l) { return string.Join(" ", l.Where(x => x.Ulazi).Select(x => x.ID)); }
        private static List<int> Vozi(PlanTmp p) { return p.Zadaci.Where(z => z.Vrsta == VrstaZadatka.Prevoz).SelectMany(z => z.Poslovi).Select(j => j.JobID).Distinct().OrderBy(x => x).ToList(); }
        private static RezultatPoredjenja Uporedi(TmpPoredjenje p) { p.Pripremi(); return new RezultatPoredjenja(p, p.RacunajCoveka(2), p.RacunajProgram(2), x => "S" + x); }

        private const string Dva = "185.681 – Iz #1 prevlači 20 Ea tov. (ID 1001) do #3.\n\n185.691 – Iz #2 prevlači 20 Ea tov. (ID 1002) do #5.";

        [TestMethod]
        public void Iz_teksta_se_izdvajaju_najave_i_lokomotive()
        {
            TmpPoredjenje p = P(Mreza(), Dva + "\n\n647.001 – u st. #4 radi izvlačenje 20 Ea tov. (ID 1003) sa IK”Test”.", Naj(261001, 1, 3), Naj(261002, 2, 5), Naj(261003, 4, 5), Naj(261004, 1, 5));
            Assert.AreEqual("261001 261002", Ulaze(p.Najave));
            Assert.AreEqual(A + " " + B + " " + D, Ulaze(p.Lokomotive));
            p.Pripremi();
            Assert.AreEqual(1, p.Manevre.Count);
            Assert.AreEqual(4, p.Manevre[0].StanicaID);
        }

        [TestMethod]
        public void Program_ne_koristi_nista_van_spiska()
        {
            Svet s = Mreza(a: 5, b: 5, x: 1);     // X je u stanici polaska, ali nije u tekstu
            RezultatPoredjenja r = Uporedi(P(s, Dva, Naj(261001, 1, 3), Naj(261002, 2, 5), Naj(261004, 1, 5)));
            CollectionAssert.AreEqual(new[] { 261001, 261002 }, Vozi(r.Program), Svet.Opis(r.Program));
            Assert.IsFalse(r.Program.Zadaci.Any(z => z.Uloga(X) != null), Svet.Opis(r.Program));
            Assert.IsFalse(r.Covek.Zadaci.Any(z => z.Uloga(X) != null));
        }

        [TestMethod]
        public void Program_ne_dobija_raspored_iz_teksta()
        {
            // Dva teksta sa istim najavama i lokomotivama, a obrnutim rasporedom: ulaz programa je isti.
            string obrnuto = "185.691 – Iz #1 prevlači 20 Ea tov. (ID 1001) do #3.\n\n185.681 – Iz #2 prevlači 20 Ea tov. (ID 1002) do #5.";
            Func<string, string> ulaz = tekst =>
            {
                TmpPoredjenje p = P(Mreza(), tekst, Naj(261001, 1, 3), Naj(261002, 2, 5));
                p.Pripremi();
                Assert.AreEqual(0, p.Program.Fiksni.Count + p.Program.FiksneVoznje.Count);
                Assert.AreEqual(IzvorPlana.Najava, p.Program.Izvor);
                return string.Join("; ", p.Program.Prevozi.OrderBy(x => x.JobID).Select(x => x.Kljuc + " " + x.OdID + "-" + x.DoID + " " + x.BrutoT + " " + x.RaspolozivOd)) + " | " + string.Join(" ", p.Program.Lokomotive.Where(l => l.UPlanu).Select(l => l.ID + "@" + l.StanicaID));
            };
            Assert.AreEqual(ulaz(Dva), ulaz(obrnuto));
        }

        [TestMethod]
        public void Voz_u_putu_krece_od_mesta_lokomotive()
        {
            // Najava je 1–5, a voz je već u stanici 3; čovek ga samo dovodi do kraja.
            Svet s = Mreza(a: 3);
            s.U.Lokomotive.Single(l => l.ID == A).VremePozicije = Svet.Sada.AddMinutes(-20);
            TmpPoredjenje p = P(s, "185.681 – prevlači 20 Ea tov. (ID 1001) do #5.", Naj(261001, 1, 5, 5));
            RezultatPoredjenja r = Uporedi(p);
            Assert.AreEqual("3-5", p.Program.Prevozi.Single().OdID + "-" + p.Program.Prevozi.Single().DoID);
            Assert.AreEqual(3, r.Covek.Zadaci.First(z => z.Vrsta == VrstaZadatka.Prevoz).OdID, Svet.Opis(r.Covek));
            Assert.AreEqual(3, r.Program.Zadaci.First(z => z.Vrsta == VrstaZadatka.Prevoz).OdID, Svet.Opis(r.Program));
        }

        [TestMethod]
        public void Predata_najava_je_izbacena_iz_oba_plana()
        {
            NajavaTmp predata = Naj(261001, 1, 3, 7);
            predata.StvarnaPredaja = Svet.Sada.AddHours(-1);
            TmpPoredjenje p = P(Mreza(), Dva, predata, Naj(261002, 2, 5));
            StavkaPoredjenja s = p.Najave.Single(x => x.ID == 261001);
            Assert.IsFalse(s.Ulazi || s.Moze);
            StringAssert.Contains(s.Razlog, "predata");
            RezultatPoredjenja r = Uporedi(p);
            CollectionAssert.AreEqual(new[] { 261002 }, Vozi(r.Covek), Svet.Opis(r.Covek));
            CollectionAssert.AreEqual(new[] { 261002 }, Vozi(r.Program));
            Assert.IsTrue(p.Odluke.Any(x => x.Contains("izostavljeno iz oba plana")), string.Join("\n", p.Odluke));
        }

        [TestMethod]
        public void Skinuta_kvacica_izbacuje_iz_oba_plana()
        {
            TmpPoredjenje p = P(Mreza(), Dva, Naj(261001, 1, 3), Naj(261002, 2, 5));
            p.Lokomotive.Single(x => x.ID == B).Ulazi = false;
            RezultatPoredjenja r = Uporedi(p);
            CollectionAssert.AreEqual(new[] { 261001 }, Vozi(r.Covek));
            CollectionAssert.AreEqual(new[] { 261001 }, Vozi(r.Program));
            foreach (PlanTmp x in new[] { r.Covek, r.Program }) Assert.IsFalse(x.Zadaci.Any(z => z.Uloga(B) != null), Svet.Opis(x));
        }

        [TestMethod]
        public void Isti_cilj_je_stanica_do_koje_covek_dovodi_najavu()
        {
            RezultatPoredjenja r = Uporedi(P(Mreza(), "185.681 – Iz #1 prevlači 20 Ea tov. (ID 1001) do #4.", Naj(261001, 1, 5)));
            CiljNajave c = r.Najave.Single().Cilj;
            Assert.AreEqual("4 5 True", c.CiljID + " " + c.UputnaID + " " + c.DrugiCilj);
            Assert.AreEqual(4, r.Program.Zadaci.Last(z => z.Vrsta == VrstaZadatka.Prevoz).DoID, "program ne vozi dalje od cilja");
            Assert.IsTrue(r.Najave[0].Program.Stize(r.Do) && r.Najave[0].Covek.Stize(r.Do), Svet.Opis(r.Program));
        }

        [TestMethod]
        public void Najava_bez_mase_ne_ulazi_dok_se_masa_ne_upise()
        {
            TmpPoredjenje p = P(Mreza(), Dva, Naj(261001, 1, 3, bruto: null), Naj(261002, 2, 5));
            StavkaPoredjenja s = p.Najave.Single(x => x.ID == 261001);
            Assert.IsTrue(!s.Ulazi && s.Moze, s.Razlog);
            RezultatPoredjenja r = Uporedi(p);
            CollectionAssert.AreEqual(new[] { 261002 }, Vozi(r.Covek));
            CollectionAssert.AreEqual(new[] { 261002 }, Vozi(r.Program));
        }

        [TestMethod]
        public void Iskljucene_lokomotive_su_iste_i_posle_poredjenja()
        {
            Svet s = Mreza();
            LokomotivaPlana a = s.U.Lokomotive.Single(x => x.ID == A);
            a.UPlanu = false; a.Iskljucena = true; a.Razlog = "isključena";
            decimal racun = s.U.Parametri.Vrednosti["RACUN_MAX_S"];
            int izuzetaka = s.U.Izuzeci.Count;
            RezultatPoredjenja r = Uporedi(P(s, Dva, Naj(261001, 1, 3), Naj(261002, 2, 5)));
            Assert.IsTrue(r.Covek.Lok(A).UPlanu && r.Program.Lok(A).UPlanu, "u poređenju se koristi u oba plana");
            Assert.IsTrue(!a.UPlanu && a.Iskljucena && a.Razlog == "isključena", "ulaz iz baze je isti kao pre");
            Assert.IsTrue(s.U.Lokomotive.Single(x => x.ID == X).UPlanu, "lokomotiva van spiska ostaje u drugim planovima");
            Assert.AreEqual(racun, s.U.Parametri.Vrednosti["RACUN_MAX_S"]);
            Assert.AreEqual(izuzetaka, s.U.Izuzeci.Count);
        }

        [TestMethod]
        public void Zbir_i_razlozi_se_slazu_sa_planovima()
        {
            // Čovek jednom lokomotivom vozi dva voza redom, program koristi i drugu koja stoji kod kola.
            Svet s = Mreza(a: 1, b: 4);
            RezultatPoredjenja r = Uporedi(P(s, "185.681 – Iz #1 prevlači 20 Ea tov. (ID 1001) do #3. Iz #3 ide reži do #4. Iz #4 prevlači 20 Ea tov. (ID 1002) do #5.\n\n185.691 – raspremljena u st. #4.", Naj(261001, 1, 3), Naj(261002, 4, 5)));
            Assert.AreEqual("2 2", r.ZbirCovek.Stize + " " + r.ZbirProgram.Stize, Svet.Opis(r.Program));
            Assert.AreEqual(30, r.ZbirCovek.ReziKm);
            Assert.AreEqual(0, r.ZbirProgram.ReziKm);
            RedNajave n = r.Najave.Single(x => x.Cilj.JobID == 261002);
            Assert.AreEqual(VrstaRazlike.Redosled, n.Vrsta, n.Razlog);
            Assert.IsNull(n.Potvrda);
            // Kad je voze lokomotive iz plana čoveka, reži se vraća, pa je razlog potvrđen.
            PlanTmp z = r.Ulaz.RacunajSaOdlukom(n, 2);
            Assert.AreEqual(A, z.Zadaci.Single(q => q.Poslovi.Any(j => j.JobID == 261002)).Vucna, Svet.Opis(z));
            StringAssert.Contains(r.Potvrdi(n, z), "Potvrđeno");
            Assert.AreEqual(0, r.Ulaz.Program.Fiksni.Count, "provera ne menja ulaz programa");
            n.Zasto = "dogovor | sa stanicom";
            string t = r.Izvestaj(null, null, "", "", "proba");
            StringAssert.Contains(t, "dogovor / sa stanicom");
            StringAssert.Contains(t, "| Reži, km | 30 | 0 |");
        }

        [TestMethod]
        public void Dodata_najava_i_kvacice_ostaju_posle_ponovnog_citanja()
        {
            Svet s = Mreza();
            NajavaTmp[] n = { Naj(261001, 1, 3), Naj(261002, 2, 5), Naj(261004, 1, 5), Naj(261005, 1, 5, 7) };
            TmpPoredjenje p = P(s, Dva, n);
            Assert.IsNull(p.DodajNajavu(261004));
            Assert.IsNotNull(p.DodajNajavu(261004), "već je u spisku");
            Assert.IsNotNull(p.DodajNajavu(261005), "predata");
            Assert.IsNotNull(p.DodajNajavu(269999), "ne postoji");
            p.DodajLokomotivu(X);
            p.Najave[0].Ulazi = false;
            TmpPoredjenje q = P(s, Dva, n);
            q.Preuzmi(p);
            Assert.AreEqual("261002 261004", Ulaze(q.Najave));
            RezultatPoredjenja r = Uporedi(q);
            CollectionAssert.AreEqual(new[] { 261002 }, Vozi(r.Covek));
            CollectionAssert.AreEqual(new[] { 261002, 261004 }, Vozi(r.Program), Svet.Opis(r.Program));
        }
    }
}
