using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Planiranje.TmpPlan;

namespace Saobracaj.Planiranje.Tests
{
    // Dorada v5, odeljci 3.2–3.4: isti voz iz dva pasusa, veza sa najavama, početne stanice i redosled.
    [TestClass]
    public class OperatikaSklapanjeTests
    {
        private static int St(string n) { return OperatikaTekstTests.St(n); }

        private static readonly string[] Loks = { "185681", "185691", "441513", "646001", "6470050", "647001", "647101", "647102", "647103", "647104", "648110", "648200", "648201", "667002" };
        private static int Lok(string b) { return Array.FindIndex(Loks, x => x.StartsWith(b)) + 1; }

        private static SifarnikOperatike Sif(params NajavaTmp[] najave)
        {
            var u = new SifarnikOperatike { Stanice = OperatikaTekstTests.Spisak(), Najave = najave.ToList() };
            for (int i = 0; i < Loks.Length; i++) u.Lokomotive.Add(new LokomotivaPlana { ID = i + 1, Broj = Loks[i], IzvorPozicije = "GPS" });
            foreach (StanicaTeksta s in u.Stanice) u.StaniceNajava[s.ID] = new StanicaNajave { ID = s.ID, Naziv = s.Naziv, Drzava = "SRB", PlanID = s.ID, PlanDrzava = "SRB" };
            return u;
        }

        // Sve stanice na jednoj pruzi, 100 km jedna od druge, redom kojim su navedene.
        private static void Pruga(SifarnikOperatike u, params string[] redom)
        {
            u.Km = (a, b) => { int i = Array.IndexOf(redom, OperatikaTekstTests.Nazivi[a - 1]), j = Array.IndexOf(redom, OperatikaTekstTests.Nazivi[b - 1]); return i < 0 || j < 0 ? (decimal?)null : 100 * Math.Abs(i - j); };
        }

        private static NajavaTmp Naj(int id, string od, string doS, int kola, string serija, bool tov, int status = 1)
        {
            return new NajavaTmp { ID = id, Status = status, StatusOpis = status == 7 ? "Predato" : status == 8 ? "Otkazano" : "Najava", Otpravna = St(od), Uputna = St(doS), BrojKola = kola, Serija = serija, Bruto = kola * (tov ? 80 : 22), Neto = kola * (tov ? 58 : 0), Tovareno = tov, Duzina = kola * 14, ImaNhm = true, ImaPlatioca = true, Primanje = Svet.Sada.AddHours(-1), StvarnaPredaja = status == 7 ? Svet.Sada.AddDays(-20) : (DateTime?)null };
        }

        private static PregledOperatike P(string tekst, SifarnikOperatike u, params IspravkaTeksta[] isp) { return TmpOperatika.Procitaj(tekst, Svet.Sada, u, isp); }
        private static List<PorukaTeksta> Trazi(PregledOperatike r) { return r.Zadaci.SelectMany(z => z.Poruke).Where(p => p.Trazi).ToList(); }

        private static string Zadatak(ZadatakTeksta z)
        {
            Func<int?, string> st = id => id.HasValue ? OperatikaTekstTests.Nazivi[id.Value - 1] : "?";
            return z.Vrsta + " " + st(z.OdID) + "-" + st(z.DoID) + " " + string.Join("+", z.Lokomotive.Select(l => Loks[l.LokomotivaID - 1].Substring(0, 6) + (l.Uloga == UlogaLok.Vucna ? "" : l.Uloga == UlogaLok.Druga ? "/2" : "/p"))) + " " + string.Join(",", z.Vozovi.Select(v => v.Oznaka));
        }

        [TestMethod]
        public void Isti_voz_iz_dva_pasusa_je_jedan_zadatak()
        {
            PregledOperatike r = P("185.691 – Iz Rume prevlači 32 Ea tov. (ID 1583) + lok. 647-001 do Šida.\n\n647.001 – Iz Rume je lok. 185-691 zajedno sa 32 Ea tov. (ID 1583) prevlači do Šida. Iz Šida ide reži do Rume.", Sif());
            Assert.AreEqual("PREVOZ Ruma-Šid 185691+647001/p 1583\nREZI Šid-Ruma 647001 ", string.Join("\n", r.Zadaci.Select(Zadatak)));
            Assert.AreEqual(2, r.Red[Lok("647001")].Count);
            Assert.IsNotNull(r.Zadaci[0].Drugi);
        }

        [TestMethod]
        public void Kratak_broj_najave_u_januaru_je_nova_godina()
        {
            NajavaTmp[] n = { Naj(270001, "Ruma", "Šid", 20, "Ea", true), Naj(260001, "Ruma", "Šid", 20, "Ea", true), Naj(261623, "Ruma", "Šid", 20, "Ea", true) };
            foreach (var p in new Dictionary<string, int> { { "001", 270001 }, { "0001", 270001 }, { "270001", 270001 }, { "260001", 260001 }, { "1623", 261623 } })
                Assert.AreEqual(p.Value, P("185.691 – Iz Rume prevlači 20 Ea tov. (ID " + p.Key + ") do Šida.", Sif(n)).Vozovi.Single().Najava.ID, p.Key);
        }

        [TestMethod]
        public void Kratak_broj_oko_nove_godine_trazi_tekucu_pa_prethodnu()
        {
            Func<DateTime, string, NajavaTmp[], VozTeksta> voz = (kad, broj, n) => TmpOperatika.Procitaj("185.691 – Iz Rume prevlači 20 Ea tov. (ID " + broj + ") do Šida.", kad, Sif(n), null).Vozovi.Single();
            NajavaTmp nova = Naj(270001, "Ruma", "Šid", 20, "Ea", true), stara = Naj(260001, "Ruma", "Šid", 20, "Ea", true), decembar = Naj(261880, "Ruma", "Šid", 20, "Ea", true), lane = Naj(251880, "Ruma", "Šid", 20, "Ea", true);
            foreach (DateTime kad in new[] { new DateTime(2026, 12, 31, 19, 0, 0), new DateTime(2027, 1, 1, 7, 0, 0) })
            {
                Assert.AreEqual(270001, voz(kad, "0001", new[] { stara, nova }).Najava.ID, kad.ToString());
                Assert.AreEqual(260001, voz(kad, "0001", new[] { stara }).Najava.ID, kad.ToString());
                VozTeksta v = voz(kad, "1880", new[] { lane, decembar });
                Assert.AreEqual(261880, v.Najava.ID, kad.ToString());
                CollectionAssert.AreEquivalent(new[] { 251880, 261880 }, v.IsteCifre.Select(q => q.ID).ToList(), "sve sa istim ciframa ostaju u ponudi");
            }
            // Starija od prethodne godine se ne uzima sama, ali se nudi.
            VozTeksta samoStara = voz(new DateTime(2027, 1, 1, 7, 0, 0), "1880", new[] { lane });
            Assert.IsNull(samoStara.Najava);
            Assert.AreEqual(251880, samoStara.IsteCifre.Single().ID);
        }

        [TestMethod]
        public void Neslaganje_dva_pasusa_trazi_izbor_i_vazi_izabrano()
        {
            string tekst = "647.001 – Iz Rume zajedno sa lok. 441-513 prevlači 24 Za praz. (ID 1621) do Šida.\n\n441.513 – Iz Rume zajedno sa lok. 647-001 prevlači 25 Za praz. (ID 1621) do Subotice.";
            PregledOperatike r = P(tekst, Sif());
            Assert.AreEqual(1, r.Zadaci.Count, string.Join("\n", r.Zadaci.Select(Zadatak)));
            List<PorukaTeksta> p = Trazi(r).Where(x => x.Tekst.StartsWith("Pasusi se ne slažu")).ToList();
            Assert.AreEqual(2, p.Count);
            Assert.IsTrue(p.All(x => x.Drugo != null && x.Izbori.Count == 2));
            Assert.AreEqual(24, r.Zadaci[0].BrojKola);
            r = P(tekst, Sif(), p.Select(x => x.Izbori[1].Ispravka).ToArray());
            Assert.AreEqual(25, r.Zadaci[0].BrojKola);
            Assert.AreEqual(St("Subotica"), r.Zadaci[0].DoID);
            Assert.AreEqual(0, Trazi(r).Count(x => x.Tekst.StartsWith("Pasusi se ne slažu")), "potvrđeno se ne pita ponovo");
        }

        [TestMethod]
        public void Voz_kog_nema_u_pasusu_druge_lokomotive_trazi_izbor()
        {
            string tekst = "647.001 – Iz Rume zajedno sa lok. 441-513 prevlači 24 Za praz. (ID 1621) do Šida.\n\n441.513 – Iz Rume ide reži do Subotice.";
            PregledOperatike r = P(tekst, Sif());
            PorukaTeksta p = Trazi(r).Single(x => x.Tekst.StartsWith("U pasusu lokomotive 441.513 nema"));
            r = P(tekst, Sif(), p.Izbori[1].Ispravka);
            Assert.AreEqual(1, r.Zadaci[0].Lokomotive.Count);
        }

        [TestMethod]
        public void Cetiri_cifre_vode_do_najave()
        {
            foreach (string broj in new[] { "1001", "261001" })
                Assert.AreEqual(261001, P("185.691 – Iz Rume prevlači 20 Ea tov. (ID " + broj + ") do Šida.", Sif(Naj(261001, "Ruma", "Šid", 20, "Ea", true))).Vozovi.Single().Najava.ID);
            foreach (string broj in new[] { "0007", "7" }) Assert.AreEqual(260007, P("185.691 – Iz Rume prevlači 20 Ea tov. (ID " + broj + ") do Šida.", Sif(Naj(260007, "Ruma", "Šid", 20, "Ea", true))).Vozovi.Single().Najava.ID, "vodeće nule");
            PregledOperatike r = P("185.691 – Iz Rume prevlači 20 Ea tov. (ID 1001) do Šida.", Sif(Naj(261001, "Ruma", "Šid", 20, "Ea", true)));
            Assert.AreEqual("", string.Join("; ", Trazi(r).Select(p => p.Tekst)));
            Assert.AreEqual(1600m, r.Vozovi[0].Prevoz.BrutoT);
            CollectionAssert.AreEqual(new[] { 1001 }, TmpOperatika.Brojevi("185.691 – Iz Rume prevlači 20 Ea tov. (ID 1001) do Šida.", null));
        }

        [TestMethod]
        public void Iste_cifre_u_dve_godine_uzimaju_noviju_a_pun_broj_stariju()
        {
            NajavaTmp stara = Naj(251001, "Ruma", "Šid", 20, "Ea", true, 7), nova = Naj(261001, "Ruma", "Šid", 20, "Ea", true);
            PregledOperatike r = P("185.691 – Iz Rume prevlači 20 Ea tov. (ID 1001) do Šida. Iz Šida prevlači 20 Ea tov. (ID 251001) do Rume.", Sif(stara, nova));
            CollectionAssert.AreEqual(new[] { 261001, 251001 }, r.Vozovi.Select(v => v.Najava.ID).ToList());
            CollectionAssert.AreEqual(new[] { "261001", "251001" }, r.Vozovi.Select(v => v.Prevoz.Oznaka).ToList(), "iste cifre dva puta u planu: ceo broj");
            Assert.IsTrue(Trazi(r).Any(p => p.Tekst.Contains("najava je predata")));
        }

        [TestMethod]
        public void Najava_koja_se_ne_slaze_se_nudi_uz_ostale_sa_istim_ciframa()
        {
            NajavaTmp stara = Naj(251001, "Ruma", "Šid", 20, "Ea", true), nova = Naj(261001, "Prahovo", "Bor", 30, "Za", false);
            SifarnikOperatike u = Sif(stara, nova);
            Pruga(u, "Šid", "Ruma", "Mladenovac", "Bor", "Prahovo");
            string tekst = "185.691 – Iz Rume prevlači 20 Ea tov. (ID 1001) do Šida.";
            PorukaTeksta p = Trazi(P(tekst, u)).Single();
            foreach (string s in new[] { "261001", "stanice", "broj kola", "serija", "prazna" }) StringAssert.Contains(p.Tekst, s);
            IzborTeksta druga = p.Izbori.Single(i => i.Ispravka.Vrednost == "251001");
            StringAssert.Contains(druga.Naziv, "slaže se");
            PregledOperatike r = P(tekst, u, druga.Ispravka);
            Assert.AreEqual(251001, r.Vozovi.Single().Najava.ID);
            Assert.AreEqual(0, Trazi(r).Count);
            Assert.AreEqual(0, Trazi(P(tekst, u, p.Izbori[0].Ispravka)).Count, "„važi tekst“ se pamti");
        }

        [TestMethod]
        public void Deo_puta_najave_je_u_redu()
        {
            SifarnikOperatike u = Sif(Naj(261001, "Šid", "Prahovo", 20, "Ea", true));
            Pruga(u, "Šid", "Ruma", "Mladenovac", "Bor", "Prahovo");
            Assert.AreEqual(0, Trazi(P("185.691 – Iz Rume prevlači 20 Ea tov. (ID 1001) do Mladenovca.", u)).Count);
        }

        [TestMethod]
        public void Nepostojeca_najava_ostaje_sa_podacima_iz_teksta()
        {
            PregledOperatike r = P("185.691 – Iz Rume prevlači 20 Ea tov. (ID 1001) do Šida.", Sif());
            StringAssert.Contains(Trazi(r).Single().Tekst, "ne postoji");
            PrevozPosla x = r.Vozovi.Single().Prevoz;
            Assert.IsTrue(x.JobID < 0);
            Assert.AreEqual("20 Ea True 1001 OPERATIKA", x.BrojKola + " " + x.Serija + " " + x.Tovareno + " " + x.Oznaka + " " + x.Izvor);
            Assert.IsNull(x.BrutoT);
        }

        [TestMethod]
        public void Prva_stanica_je_tamo_gde_su_kola_a_lokomotiva_sa_drugog_mesta_prvo_ide_rezi()
        {
            SifarnikOperatike u = Sif(Naj(261001, "Šid", "Prahovo", 20, "Ea", true));
            Pruga(u, "Šid", "Ruma", "Mladenovac", "Bor", "Prahovo");
            u.Lokomotive[Lok("185691") - 1].StanicaID = St("Ruma");
            string tekst = "185.691 – prevlači 20 Ea tov. (ID 1001) do Mladenovca.\n\n441.513 – prevlači 20 Ea tov. (ID 1001) do Prahova.";
            PregledOperatike r = P(tekst, u);
            Assert.AreEqual("PREVOZ Šid-Mladenovac 185691 1001\nPREVOZ Mladenovac-Prahovo 441513 1001", string.Join("\n", r.Zadaci.Select(Zadatak)));
            PorukaTeksta p = Trazi(r).Single();
            StringAssert.Contains(p.Tekst, "Prvo ide reži, 100 km");
            r = P(tekst, u, p.Izbori[1].Ispravka);
            Assert.AreEqual(St("Ruma"), r.Zadaci[0].OdID);
            Assert.AreEqual(0, Trazi(r).Count);
            // Lokomotiva bez pozicije, a prvi zadatak bez stanice.
            StringAssert.Contains(Trazi(P("667.002 – ide reži do Rume.", Sif())).Single().Tekst, "Nije poznato odakle");
        }

        [TestMethod]
        public void Rasprema_odredjuje_najraniji_polazak_sledeceg_zadatka()
        {
            PregledOperatike r = P("647.104 – raspremljena u st. Ruma do sutra u 06h. Iz Rume ide reži do Šida gde se rasprema na poziv. Iz Šida ide reži do Rume.", Sif());
            Assert.AreEqual(Svet.Sada.Date.AddDays(1).AddHours(6), r.Zadaci[1].Najranije);
            Assert.IsFalse(r.Zadaci[1].NaPoziv);
            Assert.IsTrue(r.Zadaci[3].NaPoziv);
            Assert.IsNull(r.Zadaci[3].Najranije);
        }

        [TestMethod]
        public void Zadaci_koji_se_cekaju_u_krug_su_sukob_sa_recenicama()
        {
            string tekst = "185.691 – Iz Rume prevlači 20 Ea tov. (ID 1001) do Šida. Iz Šida ide reži do Bora. Iz Bora prevlači 10 Za praz. (ID 1002) do Prahova.\n\n441.513 – Iz Bogojeva prevlači 10 Za praz. (ID 1002) do Bora. Iz Bora ide reži do Rume.";
            Assert.AreEqual(0, P(tekst, Sif()).Sukobi.Count, "voz 1002 čeka drugu lokomotivu");
            tekst = "185.691 – Iz Bora prevlači 10 Za praz. (ID 1002) do Prahova. Iz Prahova ide reži do Rume. Iz Rume prevlači 20 Ea tov. (ID 1001) do Šida.\n\n441.513 – Iz Šida prevlači 20 Ea tov. (ID 1001) do Subotice. Iz Subotice ide reži do Bogojeva. Iz Bogojeva prevlači 10 Za praz. (ID 1002) do Bora.";
            PregledOperatike r = P(tekst, Sif());
            string s = r.Sukobi.Single();
            foreach (string deo in new[] { "185.691", "441.513", "(ID 1001) do Subotice", "(ID 1002) do Prahova" }) StringAssert.Contains(s, deo);
            Assert.AreEqual(r.Zadaci.Count, r.Redom.Count, "nijedan zadatak ne nestaje");
        }

        [TestMethod]
        public void Kola_koja_nisu_u_polaznoj_stanici_su_sukob()
        {
            PregledOperatike r = P("185.691 – Iz Rume prevlači 20 Ea tov. (ID 1001) do Šida.\n\n441.513 – Iz Bora prevlači 20 Ea tov. (ID 1001) do Prahova.", Sif());
            StringAssert.Contains(r.Sukobi.Single(), "nisu u st. Bor");
        }

        [TestMethod]
        public void Neprepoznato_se_ispravi_ili_oznaci_kao_napomena()
        {
            string tekst = "185.691 – ide reži do Nigdine. Zovi Miku.";
            PregledOperatike r = P(tekst, Sif());
            Assert.AreEqual(0, r.Zadaci.Count);
            Assert.AreEqual(2, r.Neprepoznato.Count);
            List<StavkaTeksta> n = r.Neprepoznato.Keys.ToList();
            r = P(tekst, Sif(), new IspravkaTeksta { Vrsta = VrstaIspravke.Stavka, Kljuc = n[0].Kljuc, Vrednost = "Iz #" + St("Ruma") + " ide reži do #" + St("Šid") + "." }, new IspravkaTeksta { Vrsta = VrstaIspravke.Napomena, Kljuc = n[1].Kljuc });
            Assert.AreEqual("REZI Ruma-Šid 185691 ", Zadatak(r.Zadaci.Single()));
            Assert.AreEqual(0, r.Neprepoznato.Count);
            Assert.AreEqual(StanjeStavke.Napomena, r.Pasusi[0].Stavke[1].Stanje);
        }

        [TestMethod]
        public void Jedan_naziv_u_vise_mesta_bira_se_jednom()
        {
            string tekst = "441.513 – Iz Rume prevlači 25 Za praz. (ID 1621) do Ralje/Mladenovca. Iz Ralje/Mladenovca prevlači 25 Za praz. (ID 1621) do Crvenog Krsta.";
            PregledOperatike r = P(tekst, Sif(Naj(261621, "Ruma", "Crveni Krst", 25, "Za", false)));
            Assert.AreEqual(St("Ralja"), r.Zadaci[1].OdID);
            IzborTeksta i = Trazi(r)[0].Izbori.Single(x => x.Ispravka.Vrednost == St("Mladenovac").ToString());
            Assert.IsFalse(i.Ispravka.Pamti, "dva mesta u nazivu važe samo za ovaj plan");
            r = P(tekst, Sif(Naj(261621, "Ruma", "Crveni Krst", 25, "Za", false)), i.Ispravka);
            Assert.AreEqual(St("Mladenovac"), r.Zadaci[0].DoID);
            Assert.AreEqual(St("Mladenovac"), r.Zadaci[1].OdID);
            Assert.AreEqual(0, Trazi(r).Count);
        }

        [TestMethod]
        public void Ceo_primer_bez_najava_se_sklapa_bez_gubitka()
        {
            PregledOperatike r = P(OperatikaTekstTests.Primer, Sif());
            int stavki = r.Stavke.Count(x => x.Vrsta != null), spojeno = r.Zadaci.Count(z => z.Drugi != null);
            Assert.AreEqual(stavki, r.Zadaci.Count + spojeno);
            Assert.AreEqual(3, spojeno, "1583, 1621 i 1608");
            Assert.AreEqual(r.Zadaci.Count, r.Redom.Count);
            Assert.AreEqual(0, r.Neprepoznato.Count);
            Assert.AreEqual("", string.Join("\n", r.Sukobi), "kasniji deo puta istog voza nije njegov početak");
            foreach (string s in r.Sukobi) Console.WriteLine(s);
            foreach (ZadatakTeksta z in r.Zadaci) { Console.WriteLine(z.RB + ". " + Zadatak(z) + (z.Najranije.HasValue ? " od " + z.Najranije.Value.ToString("dd. HH:mm") : "")); foreach (PorukaTeksta p in z.Poruke.Where(q => !q.Tekst.Contains("ne postoji"))) Console.WriteLine("     " + (p.Trazi ? "? " : "i ") + p.Tekst); }
        }

        // ---------- pravi planovi iz Planera (dorada v7, odeljak 2) ----------

        [TestMethod]
        public void Nepoznat_naziv_utovara_se_predlaze_iz_najave_i_ostaje_za_proveru()
        {
            string tekst = "667.002 – ide reži do HIP-a. Iz HIP-a prevlači 23 Za tov. (ID 1853) do Rume.";
            Func<NajavaTmp, PregledOperatike> c = n => P(tekst, Sif(n));
            PregledOperatike r = c(Naj(261853, "Pančevo Vojlovica", "Subotica", 23, "Za", true));
            Assert.AreEqual("PREVOZ Pančevo Vojlovica-Ruma 667002 1853", Zadatak(r.Zadaci[1]));
            Assert.AreEqual(St("Pančevo Vojlovica"), r.Zadaci[0].DoID);
            Assert.AreEqual(0, r.Neprepoznato.Count);
            foreach (ZadatakTeksta z in r.Zadaci) Assert.AreEqual(StanjeStavke.Proveriti, z.Stanje);
            IzborTeksta i = Trazi(r).Single(p => p.Tekst.Contains("po najavi 261853") && r.Zadaci[1].Poruke.Contains(p)).Izbori.Single();
            Assert.IsTrue(i.Ispravka.Pamti);
            r = P(tekst, Sif(Naj(261853, "Pančevo Vojlovica", "Subotica", 23, "Za", true)), i.Ispravka);
            Assert.AreEqual(0, Trazi(r).Count(p => p.Tekst.Contains("HIP")));
            // Bez dobrog dokaza ostaje neprepoznato.
            Assert.AreEqual(2, c(Naj(261853, "Pančevo Vojlovica", "Subotica", 23, "Za", false)).Neprepoznato.Count, "prazna najava");
            Assert.AreEqual(2, c(Naj(261853, "Pančevo Vojlovica", "Subotica", 23, "Za", true, 8)).Neprepoznato.Count, "otkazana");
            Assert.AreEqual(2, c(Naj(261853, "Pančevo Vojlovica", "Subotica", 23, "Za", true, 5)).Neprepoznato.Count, "voz je već u putu");
            Assert.AreEqual(2, c(Naj(261853, "Ruma", "Subotica", 23, "Za", true)).Neprepoznato.Count, "ide baš u početnu stanicu najave");
            Assert.AreEqual(1, P("667.002 – Iz Šida prevlači 23 Za tov. (ID 1853) do HIP-a.", Sif(Naj(261853, "Šid", "Pančevo Vojlovica", 23, "Za", true))).Neprepoznato.Count, "odredište može da bude i usput");
            Assert.AreEqual(1, P("667.002 – Iz Pančevo Vojlovice prevlači 23 Za tov. (ID 1853) do Rume.\n\n647.001 – Iz HIP-a prevlači 23 Za tov. (ID 1853) do Šida.", Sif(Naj(261853, "Pančevo Vojlovica", "Subotica", 23, "Za", true))).Neprepoznato.Count, "početna stanica je već napisana drugde");
        }

        [TestMethod]
        public void Voz_sa_tri_lokomotive_je_jedan_zadatak_iz_tri_pasusa()
        {
            string t = "zajedno sa lok. {0} i lok. {1} prevlači 33 Ea tov. (ID 1771) do Zaječara.";
            string tekst = "647.001 – Iz Crvenog Krsta " + string.Format(t, "647-104", "648-200") + "\n\n647.104 – Iz Crvenog Krsta " + string.Format(t, "647-001", "648-200") + "\n\n648.200 – ide reži do Crvenog Krsta. Iz Crvenog Krsta " + string.Format(t, "647-001", "647-104") + " Iz Zaječara ide reži do Bora.";
            PregledOperatike r = P(tekst, Sif());
            Assert.AreEqual(3, r.Zadaci.Count, string.Join("\n", r.Zadaci.Select(Zadatak)));
            ZadatakTeksta z = r.Zadaci.Single(q => q.Vrsta == VrstaZadatka.Prevoz);
            Assert.AreEqual(3, r.Stavke.Count(z.Ima));
            Assert.AreEqual(0, z.Poruke.Count(p => p.Tekst.Contains("nema ovog voza")));
            CollectionAssert.AreEqual(new[] { "REZI", "PREVOZ", "REZI" }, r.Red[Lok("648200")].Select(q => q.Vrsta).ToList());
            foreach (StavkaTeksta x in r.Stavke.Where(z.Ima)) Assert.AreEqual(z.Stanje, x.Stanje, "svaki pasus nosi stanje istog zadatka");
        }

        [TestMethod]
        public void Lokomotiva_koju_pominje_samo_drugi_pasus_trazi_proveru()
        {
            PregledOperatike r = P("647.101 – Iz Zaječara zajedno sa lok. 648-200 prevlači 23 Za praz. (ID 1600) do Crvenog Krsta.\n\n647.103 – Iz Rume ide reži do Šida.\n\n648.200 – Iz Zaječara zajedno sa lok. 647-103 prevlači 23 Za praz. (ID 1600) do Crvenog Krsta.", Sif());
            PorukaTeksta p = Trazi(r).Single(q => q.Tekst.StartsWith("U pasusu lokomotive 647.103 nema"));
            r = P("647.101 – Iz Zaječara zajedno sa lok. 648-200 prevlači 23 Za praz. (ID 1600) do Crvenog Krsta.\n\n647.103 – Iz Rume ide reži do Šida.\n\n648.200 – Iz Zaječara zajedno sa lok. 647-103 prevlači 23 Za praz. (ID 1600) do Crvenog Krsta.", Sif(), p.Izbori[1].Ispravka);
            CollectionAssert.AreEquivalent(new[] { Lok("647101"), Lok("648200") }, r.Zadaci[0].Lokomotive.Select(l => l.LokomotivaID).ToList());
        }

        [TestMethod]
        public void Kola_postavljena_manevrom_su_pocetak_voza_a_voz_ceka_manevru()
        {
            SifarnikOperatike u = Sif(Naj(261806, "Subotica gr.", "Prahovo", 20, "Ea", true), Naj(261772, "Subotica gr.", "Valjevo", 4, "Za", true));
            Pruga(u, "Subotica gr.", "Novi Sad ranžirna", "Beograd ranžirna A", "Valjevo", "Prahovo");
            string voz = "185.691 – prevlači 20 Ea tov. (ID 1806) + 4 Za tov. (ID 1772) do Beograd ranžirne.\n\n";
            PregledOperatike r = P(voz + "648.110 – u st. Novi Sad ranžirna radi postavku 20 Ea tov. (ID 1806) + 4 Za tov. (ID 1772) na elektrificirani kolosek.", u);
            Assert.AreEqual(St("Novi Sad ranžirna"), r.Zadaci[0].OdID);
            Assert.AreEqual(VrstaZadatka.Manevra, r.Redom[0].Vrsta, "prvo postavka");
            // Manevra u stanici u koju voz tek dolazi, ili samo dela kola, nije početak.
            Assert.AreEqual(St("Subotica gr."), P(voz + "648.110 – u st. Beograd ranžirna radi izvlačenje 20 Ea tov. (ID 1806) + 4 Za tov. (ID 1772) na 1. kolosek.", u).Zadaci[0].OdID);
            Assert.AreEqual(St("Subotica gr."), P(voz + "648.110 – u st. Novi Sad ranžirna radi postavku 4 Za tov. (ID 1772) na 1. kolosek.", u).Zadaci[0].OdID);
        }

        [TestMethod]
        public void Voz_u_putu_pocinje_tamo_gde_mu_je_lokomotiva()
        {
            string tekst = "185.691 – prevlači 33 Ea tov. (ID 1771) do Mladenovca.";
            Func<int, string, string, PregledOperatike> c = (status, gps, izvor) =>
            {
                SifarnikOperatike u = Sif(Naj(261771, "Šid", "Prahovo", 33, "Ea", true, status));
                Pruga(u, "Bogojevo", "Šid", "Ruma", "Mladenovac", "Bor", "Prahovo");
                LokomotivaPlana l = u.Lokomotive[Lok("185691") - 1];
                l.StanicaID = St(gps); l.IzvorPozicije = izvor; l.VremePozicije = Svet.Sada.AddMinutes(-20);
                return P(tekst, u);
            };
            PregledOperatike r = c(5, "Ruma", "GPS");
            Assert.AreEqual(St("Ruma"), r.Zadaci[0].OdID);
            Assert.AreEqual(0, Trazi(r).Count, string.Join("; ", Trazi(r).Select(p => p.Tekst)));
            StringAssert.Contains(r.Zadaci[0].Poruke.Single(p => p.Tekst.Contains("u putu")).Izbori.Single().Naziv, "Šid");
            foreach (PregledOperatike q in new[] { c(1, "Ruma", "GPS"), c(5, "Bogojevo", "GPS"), c(5, "Prahovo", "GPS"), c(5, "Ruma", "MATICNA") })
            {
                Assert.AreEqual(St("Šid"), q.Zadaci[0].OdID);
                StringAssert.Contains(Trazi(q).Single().Tekst, "Prvo ide reži");
            }
        }

        [TestMethod]
        public void Druga_serija_ne_trazi_potvrdu_kad_se_sve_ostalo_slaze()
        {
            SifarnikOperatike u = Sif(Naj(261001, "Šid", "Prahovo", 20, "Ta", true));
            Pruga(u, "Šid", "Ruma", "Mladenovac", "Bor", "Prahovo");
            PregledOperatike r = P("185.691 – Iz Rume prevlači 20 Ea tov. (ID 1001) do Mladenovca.", u);
            Assert.AreEqual(0, Trazi(r).Count);
            Assert.IsTrue(r.Zadaci[0].Poruke.Any(p => p.Tekst.Contains("serija")), "razlika i dalje piše");
            foreach (string tekst in new[] { "Iz Rume prevlači 21 Ea tov. (ID 1001) do Mladenovca", "Iz Rume prevlači 20 Ea praz. (ID 1001) do Mladenovca", "Iz Rume prevlači Ea tov. (ID 1001) do Mladenovca" })
                Assert.AreEqual(1, Trazi(P("185.691 – " + tekst + ".", u)).Count, tekst);
        }

        [TestMethod]
        public void Obilazan_put_iste_najave_ne_trazi_potvrdu_dok_se_priblizava_cilju()
        {
            SifarnikOperatike u = Sif(Naj(261771, "Subotica gr.", "Bor", 33, "Ea", true));
            // Pravo 400 km, a preko Mladenovca i Crvenog Krsta 560.
            var km = new Dictionary<string, decimal> { { "Subotica gr.|Bor", 400 }, { "Mladenovac|Subotica gr.", 260 }, { "Crveni Krst|Mladenovac", 153 }, { "Bor|Crveni Krst", 146 }, { "Bor|Mladenovac", 185 }, { "Crveni Krst|Subotica gr.", 413 } };
            u.Km = (a, b) => { string x = OperatikaTekstTests.Nazivi[a - 1], y = OperatikaTekstTests.Nazivi[b - 1]; decimal d; return a == b ? 0 : km.TryGetValue(x + "|" + y, out d) || km.TryGetValue(y + "|" + x, out d) ? d : (decimal?)null; };
            PregledOperatike r = P("185.691 – Iz Mladenovca prevlači 33 Ea tov. (ID 1771) do Crvenog Krsta.", u);
            Assert.AreEqual(0, Trazi(r).Count, string.Join("; ", Trazi(r).Select(p => p.Tekst)));
            Assert.IsTrue(r.Zadaci[0].Poruke.Any(p => p.Tekst.Contains("stanice")));
            Assert.AreEqual(1, Trazi(P("185.691 – Iz Crvenog Krsta prevlači 33 Ea tov. (ID 1771) do Mladenovca.", u)).Count, "udaljava se");
            Assert.AreEqual(1, Trazi(P("185.691 – Iz Mladenovca prevlači 30 Ea tov. (ID 1771) do Crvenog Krsta.", u)).Count, "drugi broj kola");
        }

        [TestMethod]
        public void Manevra_kola_koja_su_vec_predata_u_toj_stanici_je_u_redu()
        {
            NajavaTmp n = Naj(261820, "Subotica gr.", "Surčin", 23, "Ha", true, 7);
            n.StvarnaPredaja = Svet.Sada.AddDays(-2);
            string tekst = "667.002 – u st. {0} radi istovar x Ha tov. (ID 1820) na IK „Milšped“.";
            PregledOperatike r = P(string.Format(tekst, "Surčin"), Sif(n));
            Assert.AreEqual(0, Trazi(r).Count, string.Join("; ", Trazi(r).Select(p => p.Tekst)));
            Assert.IsTrue(r.Zadaci[0].Poruke.Any(p => p.Tekst.Contains("najava je predata")));
            Assert.AreEqual(1, Trazi(P(string.Format(tekst, "Ruma"), Sif(n))).Count, "druga stanica");
            n.StvarnaPredaja = Svet.Sada.AddDays(-90);
            Assert.AreEqual(1, Trazi(P(string.Format(tekst, "Surčin"), Sif(n))).Count, "davno predata");
            Assert.AreEqual(1, Trazi(P(string.Format(tekst, "Surčin"), Sif(Naj(261820, "Subotica gr.", "Surčin", 23, "Ha", true, 8)))).Count, "otkazana");
        }

        [TestMethod]
        public void Raspustanje_se_potvrdi_jednom()
        {
            string tekst = "185.691 – Iz Rume prevlači 20 Ea tov. (ID 1806) + 4 Za tov. (ID 1772) do Beograd ranžirne (20 Ea tov. ID 1806, raspustiti na 3. kolosek, park A).";
            PregledOperatike r = P(tekst, Sif());
            Assert.AreEqual("MANEVRA Beograd ranžirna A-Beograd ranžirna A 185691 1806", Zadatak(r.Zadaci[1]));
            PorukaTeksta p = Trazi(r).Single(q => q.Tekst.StartsWith("Raspuštanje"));
            Assert.AreEqual(0, Trazi(P(tekst, Sif(), p.Izbori[0].Ispravka)).Count(q => q.Tekst.StartsWith("Raspuštanje")));
        }

        [TestMethod]
        public void Nepoznata_via_ne_izbacuje_voz()
        {
            PregledOperatike r = P("667.002 – Iz Rume prevlači 23 Za tov. (ID 1853) do Šida (Via Nigdina).", Sif());
            Assert.AreEqual("PREVOZ Ruma-Šid 667002 1853", Zadatak(r.Zadaci.Single()));
            Assert.IsNull(r.Zadaci[0].ViaID);
            Assert.IsTrue(Trazi(r).Any(p => p.Tekst.Contains("Nigdina") && p.Tekst.Contains("put voza bira program")));
        }

        [TestMethod]
        public void Naziv_kraci_od_sifarnika_je_predlog_a_ne_pogodak()
        {
            PregledOperatike r = P("667.002 – Iz Rume ide reži do Aleksandrova.", Sif());
            StringAssert.Contains(Trazi(r).Single().Tekst, "naziv duži");
            Assert.AreEqual(St("Aleksandrovo predgrađe"), r.Zadaci[0].DoID);
        }

        [TestMethod]
        public void Zadatak_iza_neprepoznate_voznje_ne_ostaje_cutke_u_prethodnoj_stanici()
        {
            PregledOperatike r = P("667.100 – Iz Rume ide reži do Nigdine gde će da radi postavku 7 La tov. (ID 1887) na 1. kolosek.\n\n667.002 – Iz Šida ide reži do Rume. Iz Nigdine prevlači 23 Za tov. (ID 1853) do Mladenovca gde se rasprema. Iz Mladenovca ide reži do Rume.", Lok667());
            Assert.IsTrue(r.Zadaci[0].Poruke.Any(p => p.Trazi && p.Tekst.StartsWith("Vožnja ispred ovog zadatka")));
            ZadatakTeksta z = r.Zadaci.Single(q => q.Vrsta == VrstaZadatka.Rasprema);
            Assert.AreEqual(St("Mladenovac"), z.OdID);
            Assert.AreEqual(StanjeStavke.Proveriti, z.Stanje);
            Assert.AreEqual(1, r.Zadaci.Count(q => q.Izvor.Pasus == 2 && q.Poruke.Any(p => p.Tekst.StartsWith("Vožnja ispred"))));
        }

        private static SifarnikOperatike Lok667() { SifarnikOperatike u = Sif(); u.Lokomotive.Add(new LokomotivaPlana { ID = 99, Broj = "667100", IzvorPozicije = "GPS", StanicaID = St("Ruma") }); return u; }
    }
}
