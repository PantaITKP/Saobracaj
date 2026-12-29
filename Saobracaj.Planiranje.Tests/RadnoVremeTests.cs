using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Planiranje.TmpPlan;

namespace Saobracaj.Planiranje.Tests
{
    // Dorada v6, odeljak 1: radno vreme i odmor, u računu i u nezavisnoj proveri.
    [TestClass]
    public class RadnoVremeTests
    {
        private const int Ruma = 1, Beograd = 2, Nis = 3;

        private static DateTime T(double h) { return Svet.Sada.Date.AddHours(h); }

        private static Svet Mreza()
        {
            var s = new Svet().Pruga(1, false, 50, Ruma, Beograd, Nis);
            s.Lok(100, Svet.Serija(1, false, 2000), Ruma);
            return s.Put(Ruma, Beograd, 60, 50).Put(Beograd, Nis, 240, 150).Put(Ruma, Nis, 300, 195);
        }

        // ---------- plan za proveru: jedan čovek, vozovi i putovanja redom ----------

        private static PlanTmp Plan(Svet s) { return new PlanTmp { Od = Svet.Sada, Do = Svet.Sada.AddDays(2), Lokomotive = s.U.Lokomotive, Automobili = s.U.Automobili.Select(a => a.Kopija()).ToList() }; }

        private static MestoOsoblja Vozi(PlanTmp p, RadnikTmp r, int od, int doS, double a, double b, DateTime smenaOd, DateTime smenaDo)
        {
            int rb = p.Zadaci.Count + 1;
            var z = new ZadatakPlana { RB = rb, Vrsta = VrstaZadatka.Prevoz, OdID = od, DoID = doS, Polazak = T(a), Dolazak = T(b) };
            z.Lokomotive.Add(new LokNaZadatku { LokomotivaID = 100, Uloga = UlogaLok.Vucna });
            p.Zadaci.Add(z);
            var m = new MestoOsoblja { RB = rb, ZadatakRB = rb, LokomotivaID = 100, Uloga = PonudaOsoblja.UlogaMasinovodja, DeSifra = r.Osoba.DeSifra, Osoba = r.Osoba.Naziv, OJStanicaID = r.OJ, Od = z.Polazak, Do = z.Dolazak, StanicaOdID = od, StanicaDoID = doS, Izvor = r.Izvor, SmenaOd = smenaOd, SmenaDo = smenaDo };
            p.Osoblje.Add(m);
            return m;
        }

        private static void Autom(PlanTmp p, int sifra, string svrha, int od, int doS, double a, double b)
        {
            var v = new VoznjaAuta { RB = p.Voznje.Count + 1, VoziloID = 7, Oznaka = "BG-7" };
            v.Mesta.Add(new MestoVoznje { StanicaID = od, Dolazak = T(a), Polazak = T(a), VozacID = sifra });
            v.Mesta.Add(new MestoVoznje { StanicaID = doS, Dolazak = T(b), Polazak = T(b), Km = 60 });
            v.Putnici.Add(new PutnikVoznje { DeSifra = sifra, Osoba = "Radnik " + sifra, OdRB = 1, DoRB = 2 });
            p.Voznje.Add(v);
            p.Putovanja.Add(new PutovanjeOsobe { RB = p.Putovanja.Count + 1, DeSifra = sifra, Osoba = "Radnik " + sifra, Uloga = PonudaOsoblja.UlogaMasinovodja, Svrha = svrha, Nacin = NacinPuta.Auto, OdID = od, DoID = doS, Polazak = T(a), Dolazak = T(b), VoznjaRB = v.RB });
        }

        private static string Razlozi(PlanTmp p, Svet s, params string[] razlog) { return string.Join("; ", TmpProvera.Proveri(p, s.U).Where(x => x.Vrsta == VrstaProblema.Krsenje && razlog.Contains(x.Razlog)).Select(x => x.Razlog + ": " + x.Opis)); }

        // ---------- 1. odmor posle duge pauze ----------

        // Dva voza istog dežurstva; drugi je spreman posle 5 ili 11 h. Pauza od 8 h i više je odlazak kući, pa u istom dežurstvu više ne vozi.
        [TestMethod]
        public void Masinovodja_posle_pauze_kod_kuce_ima_12_h_odmora()
        {
            foreach (bool prevoz in new[] { false, true })
                foreach (double spremna in new[] { 5, 11 })
                {
                    Svet w = new Svet().Pruga(1, false, 50, Ruma, Beograd);
                    w.Lok(100, Svet.Serija(1, false, 2000), Ruma);
                    w.U.PostaviPeriod(48);
                    if (prevoz) { w.Put(Ruma, Beograd, 60, 50); w.Auto(1, Ruma); w.Auto(2, Beograd); }
                    w.Posao(1, Ruma, Beograd);
                    w.Posao(2, Beograd, Ruma).RaspolozivOd = Svet.Sada.AddHours(spremna);
                    RadnikTmp r = w.Masinovodja(10, Ruma, od: -2, doH: 40);
                    PlanTmp p = w.Plan();
                    string sta = (prevoz ? "sa prevozom, " : "") + spremna + " h: " + Svet.Opis(p);
                    Assert.AreEqual("", Svet.Krsenja(p), sta);
                    List<ZadatakPlana> z = Svet.Voznje(p, 100).Where(q => p.Osoblje.Any(m => m.ZadatakRB == q.RB && m.DeSifra == 10)).ToList();
                    for (int i = 1; i < z.Count; i++) { double pauza = (z[i].Polazak - z[i - 1].Dolazak).TotalHours; Assert.IsTrue(pauza < 8 || pauza >= 12, "pauza " + pauza.ToString("0.0") + " h, " + sta); }
                    Assert.AreEqual(spremna == 5 ? 2 : 1, p.Mere.Isplanirano, "posle duge pauze isto dežurstvo se ne nastavlja; " + sta);
                }
        }

        [TestMethod]
        public void Provera_hvata_kratak_odmor_posle_pauze_u_istoj_smeni()
        {
            foreach (double pauza in new[] { 7.5, 9, 12.5 })
            {
                Svet s = Mreza();
                RadnikTmp r = s.Masinovodja(1, Ruma, od: -1, doH: 30);
                PlanTmp p = Plan(s);
                Vozi(p, r, Ruma, Ruma, 8, 10, r.Od, r.Do); Vozi(p, r, Ruma, Beograd, 10 + pauza, 12 + pauza, r.Od, r.Do);
                Assert.AreEqual(pauza == 9, Razlozi(p, s, "odmor").Length > 0, "bez podataka o prevozu, pauza " + pauza + " h: " + Razlozi(p, s, "odmor"));
                // Sa prevozom pauza teče od dolaska u OJ; ovde je završio kod kuće.
                s.Auto(7, Beograd);
                p.Automobili = s.U.Automobili.Select(a => a.Kopija()).ToList();
                Autom(p, 1, SvrhaPuta.Povratak, Beograd, Ruma, 12.2 + pauza, 13.2 + pauza);
                Assert.AreEqual(pauza == 9, Razlozi(p, s, "odmor").Length > 0, "sa prevozom, pauza " + pauza + " h: " + Razlozi(p, s, "odmor"));
            }
        }

        // ---------- 2. na poziv i dežurstvo: 12 h od dolaska ----------

        [TestMethod]
        public void Dezurnom_i_na_poziv_12_h_tece_od_dolaska_u_stanicu()
        {
            foreach (string izvor in new[] { IzvorOsobe.NaPoziv, IzvorOsobe.Dezurstvo })
            {
                Svet s = Mreza();
                s.Auto(7, Ruma);
                RadnikTmp r = s.Masinovodja(1, Ruma, izvor);
                PlanTmp p = Plan(s);
                // Kao primer iz zahteva: dolazi 9:00, preuzima 13:00, završava 23:00 – od preuzimanja 10 h, a od dolaska 14 h.
                Autom(p, 1, SvrhaPuta.Dolazak, Ruma, Beograd, 8, 9);
                Vozi(p, r, Beograd, Nis, 13, 23, T(13), T(25));
                string k = Razlozi(p, s, "radno vreme");
                StringAssert.Contains(k, "od dolaska u st. S2", izvor);
                p.Voznje.Clear(); p.Putovanja.Clear();
                Autom(p, 1, SvrhaPuta.Dolazak, Ruma, Beograd, 11.5, 12.5);
                Assert.AreEqual("", Razlozi(p, s, "radno vreme"), izvor + ": od dolaska 10,5 h");
            }
        }

        [TestMethod]
        public void Racun_ne_dovodi_dezurnog_ranije_nego_sto_moze_da_radi()
        {
            // Jedini auto iz Rume kreće rano sa kolegom; dežurni sa njim bi od dolaska do kraja rada imao više od 12 h.
            Svet s = Mreza();
            RadnikTmp a = s.Masinovodja(1, Ruma), b = s.Masinovodja(2, Ruma, IzvorOsobe.NaPoziv);
            s.Auto(1, Ruma); s.Auto(2, Ruma);
            ResenjePrevoza r = new TmpPrevoz(s.U).Resi(new List<RadOsobe> { Rad(s, a, Beograd, 10, Ruma, 14), Rad(s, b, Beograd, 14, Nis, 24.5) }, new List<ZadatakPlana>(), null, 200);
            PutovanjeOsobe d = r.Putovanja.First(q => q.DeSifra == 2 && q.Svrha == SvrhaPuta.Dolazak);
            Assert.AreNotEqual(NacinPuta.Nema, d.Nacin);
            Assert.IsTrue((T(24.5) - d.Dolazak).TotalHours <= 12.001, "u Beogradu je od " + d.Dolazak);
            // Preuzimanje 15 min posle dolaska, a kraj 12 h posle preuzimanja: dolazak na vreme postoji i kad granica ne ostavlja ništa više.
            r = new TmpPrevoz(s.U).Resi(new List<RadOsobe> { Rad(s, b, Beograd, 14, Nis, 25.8) }, new List<ZadatakPlana>(), null, 200);
            d = r.Putovanja.First(q => q.DeSifra == 2 && q.Svrha == SvrhaPuta.Dolazak);
            Assert.IsTrue((T(25.8) - d.Dolazak).TotalHours <= 12.001 && d.Dolazak <= T(14).AddMinutes(-10), "u Beogradu je od " + d.Dolazak);
        }

        [TestMethod]
        public void Ceo_racun_sa_ljudima_na_poziv_postuje_12_h_od_dolaska()
        {
            var w = new Svet().Pruga(1, false, 60, 1, 2, 3, 4, 5);
            for (int a = 1; a <= 5; a++) for (int b = a + 1; b <= 5; b++) w.Put(a, b, 65 * (b - a), 50 * (b - a));
            w.Lok(100, Svet.Serija(1, false, 2000), 3);
            for (int i = 1; i < 5; i++) { w.Posao(i, i, i + 1); w.Posao(10 + i, i + 1, i); }
            w.Masinovodja(1, 2, IzvorOsobe.NaPoziv); w.Masinovodja(2, 4, IzvorOsobe.Dezurstvo);
            w.Auto(1, 2); w.Auto(2, 4);
            w.U.Parametri.Vrednosti["RACUN_MAX_S"] = 5;
            PlanTmp p = w.Plan();
            Assert.IsTrue(p.Mere.Isplanirano >= 2, Svet.Opis(p));
            Assert.AreEqual("", Svet.Krsenja(p), Svet.Opis(p));
            int dolazaka = 0;
            foreach (var g in p.Osoblje.Where(m => m.DeSifra.HasValue).GroupBy(m => m.DeSifra + "|" + m.SmenaOd))
            {
                MestoOsoblja prvi = g.OrderBy(m => m.Od).First();
                PutovanjeOsobe d = p.Putovanja.Where(q => q.DeSifra == prvi.DeSifra && q.Svrha == SvrhaPuta.Dolazak && q.Nacin != NacinPuta.Tu && q.Nacin != NacinPuta.Nema && q.Dolazak <= prvi.Od).OrderBy(q => q.Dolazak).LastOrDefault();
                if (d == null) continue;
                dolazaka++;
                double h = (g.Max(m => TmpPrikazPrevoza.Kraj(p, m)) - d.Dolazak).TotalHours;
                Assert.IsTrue(h < 13, "od dolaska do kraja " + h.ToString("0.0") + " h: " + Svet.Opis(p));
            }
            Assert.IsTrue(dolazaka > 0, "bar jedan dolazi iz OJ na lokomotivu: " + Svet.Opis(p));
        }

        // ---------- 3. redovni najviše 2 h pre preuzimanja ----------

        [TestMethod]
        public void Provera_hvata_redovnog_koji_dolazi_vise_od_2_h_ranije()
        {
            foreach (double dolazak in new[] { 9, 11.1 })
            {
                Svet s = Mreza();
                s.Auto(7, Ruma);
                RadnikTmp r = s.Masinovodja(1, Ruma);
                PlanTmp p = Plan(s);
                Autom(p, 1, SvrhaPuta.Dolazak, Ruma, Beograd, dolazak - 1, dolazak);
                MestoOsoblja m = Vozi(p, r, Beograd, Nis, 13, 16, r.Od, r.Do);
                Assert.AreEqual(dolazak < 11, Razlozi(p, s, TmpProveraPrevoza.Prerano).Length > 0, "dolazi u " + dolazak);
                s.U.Parametri.Vrednosti["DOLAZAK_PRE_PREUZIMANJA_MAX_H"] = 5;
                Assert.AreEqual("", Razlozi(p, s, TmpProveraPrevoza.Prerano), "granica je parametar");
                s.U.Parametri.Vrednosti.Remove("DOLAZAK_PRE_PREUZIMANJA_MAX_H");
                m.Izvor = IzvorOsobe.NaPoziv;
                Assert.AreEqual("", Razlozi(p, s, TmpProveraPrevoza.Prerano), "za rad na poziv važi 12 h od dolaska, a ne 2 h");
            }
        }

        [TestMethod]
        public void Ko_stanuje_u_mestu_preuzimanja_nema_prerani_dolazak()
        {
            Svet s = Mreza();
            RadnikTmp r = s.Masinovodja(1, Beograd);
            PlanTmp p = Plan(s);
            Vozi(p, r, Beograd, Nis, 13, 16, r.Od, r.Do);
            p.Putovanja.Add(new PutovanjeOsobe { DeSifra = 1, Osoba = "Radnik 1", Svrha = SvrhaPuta.Dolazak, Nacin = NacinPuta.Tu, OdID = Beograd, DoID = Beograd, Polazak = T(8), Dolazak = T(8) });
            Assert.AreEqual("", Razlozi(p, s, TmpProveraPrevoza.Prerano));
        }

        [TestMethod]
        public void Racun_ne_dovodi_redovnog_vise_od_2_h_ranije_ni_da_ustedi_automobil()
        {
            // Zajednički auto bi drugog doveo 5 h ranije; zato ide drugim. Kad preuzima sat posle prvog, idu zajedno.
            foreach (double drugi in new[] { 15, 11 })
            {
                Svet s = Mreza();
                RadnikTmp a = s.Masinovodja(1, Ruma), b = s.Masinovodja(2, Ruma);
                s.Auto(1, Ruma); s.Auto(2, Ruma);
                ResenjePrevoza r = new TmpPrevoz(s.U).Resi(new List<RadOsobe> { Rad(s, a, Beograd, 10, Beograd, 13), Rad(s, b, Beograd, drugi, Beograd, drugi + 2) }, new List<ZadatakPlana>(), null, 200);
                PutovanjeOsobe d = r.Putovanja.First(q => q.DeSifra == 2 && q.Svrha == SvrhaPuta.Dolazak), prvi = r.Putovanja.First(q => q.DeSifra == 1 && q.Svrha == SvrhaPuta.Dolazak);
                Assert.AreNotEqual(NacinPuta.Nema, d.Nacin);
                Assert.IsTrue((T(drugi) - d.Dolazak).TotalHours <= 2.001, "preuzima u " + drugi + ", dolazi " + d.Dolazak);
                Assert.AreEqual(drugi == 11, d.VoznjaRB == prvi.VoznjaRB, "zajedno samo kad je razlika mala");
            }
        }

        // ---------- 4. bez povratka ne kreće iz OJ ----------

        [TestMethod]
        public void Provera_hvata_novu_smenu_iz_OJ_posle_smene_bez_povratka()
        {
            Svet s = Mreza();
            RadnikTmp r = s.Masinovodja(1, Ruma);
            PlanTmp p = Plan(s);
            Vozi(p, r, Ruma, Beograd, 10, 12, r.Od, r.Do);
            p.Putovanja.Add(new PutovanjeOsobe { DeSifra = 1, Osoba = "Radnik 1", Svrha = SvrhaPuta.Povratak, Nacin = NacinPuta.Nema, OdID = Beograd, DoID = Ruma, Polazak = T(12.2), Dolazak = T(12.2) });
            MestoOsoblja m = Vozi(p, r, Ruma, Beograd, 32, 34, T(31), T(43));
            StringAssert.Contains(Razlozi(p, s, TmpProveraPrevoza.Ostao), "nema povratka iz st. S2");
            // Ako posle odmora nastavlja iz stanice u kojoj je ostao, to nije kršenje.
            m.StanicaOdID = p.Zadaci[1].OdID = Beograd; m.StanicaDoID = p.Zadaci[1].DoID = Nis;
            Assert.AreEqual("", Razlozi(p, s, TmpProveraPrevoza.Ostao));
        }

        [TestMethod]
        public void Racun_ko_nema_povratak_ne_dobija_novu_smenu_iz_OJ()
        {
            // Jedini čovek odveze voz u Niš do kraja smene. Ako nema čime da se vrati, sutra može da krene samo iz Niša.
            foreach (bool povratak in new[] { false, true })
            {
                Svet s = new Svet().Pruga(1, false, 160, Ruma, Beograd, Nis).Put(Ruma, Beograd, 60, 50).Put(Beograd, Nis, 240, 150).Put(Ruma, Nis, 300, 195);
                s.Lok(100, Svet.Serija(1, false, 2000), Ruma);
                s.Lok(101, Svet.Serija(1, false, 2000), Ruma);
                s.U.PostaviPeriod(48);
                s.Posao(1, Ruma, Nis);
                PrevozPosla sutra = s.Posao(2, Ruma, Beograd);
                sutra.RaspolozivOd = Svet.Sada.AddHours(26);
                RadnikTmp r = s.Masinovodja(1, Ruma, od: -1, doH: 11);
                r.Osoba.Auto = povratak;
                s.Osoblje().Radnici.Add(new RadnikTmp { Osoba = r.Osoba, OJ = Ruma, Izvor = r.Izvor, Od = r.Od.AddDays(1), Do = r.Do.AddDays(1) });
                if (povratak) s.Auto(1, Nis);
                PlanTmp p = s.Plan();
                Assert.AreEqual("", Svet.Krsenja(p), Svet.Opis(p));
                List<MestoOsoblja> rad = p.Osoblje.Where(m => m.DeSifra == 1).OrderBy(m => m.Od).ToList();
                Assert.AreEqual(Nis, rad.Last(m => m.Od < Svet.Sada.AddHours(12)).StanicaDoID, Svet.Opis(p));
                MestoOsoblja nova = rad.FirstOrDefault(m => m.Od > Svet.Sada.AddHours(12));
                if (povratak) Assert.AreEqual(Ruma, nova.StanicaOdID, Svet.Opis(p));
                else Assert.IsTrue(nova == null || nova.StanicaOdID == Nis, "bez povratka: " + Svet.Opis(p));
            }
        }

        // ---------- 5. „prvo dolazi“ ----------

        [TestMethod]
        public void Lokomotiva_van_stanice_prvo_dolazi_a_ne_ide_rezi_do_iste_stanice()
        {
            Svet s = Mreza();
            var p = new PlanTmp { Od = Svet.Sada, Do = Svet.Sada.AddDays(1), Lokomotive = s.U.Lokomotive };
            foreach (var x in new[] { Tuple.Create(Ruma, Ruma, 9.0, 9.5), Tuple.Create(Ruma, Beograd, 10.0, 11.0) })
            {
                var z = new ZadatakPlana { RB = p.Zadaci.Count + 1, Vrsta = VrstaZadatka.Rezi, OdID = x.Item1, DoID = x.Item2, Polazak = T(x.Item3), Dolazak = T(x.Item4) };
                z.Lokomotive.Add(new LokNaZadatku { LokomotivaID = 100, Uloga = UlogaLok.Vucna });
                p.Zadaci.Add(z);
            }
            string t = new TmpTekst(p, i => "S" + i, i => "S" + i, new OpcijeTeksta { Trajanja = false, Osoblje = false }).Pasusi()[0].Tekst;
            StringAssert.Contains(t, "prvo dolazi do S1");
            Assert.IsFalse(t.Contains("Iz S1 ide reži do S1") || t.Contains("ide reži do S1"), t);
            StringAssert.Contains(t, "Iz S1 ide reži do S2");
        }

        [TestMethod]
        public void Nalepljen_tekst_razume_i_nov_i_stari_oblik()
        {
            Func<string, string> citaj = t => string.Join(" ", OperatikaRasporedTests.Procitaj(Operatika(), t).Zadaci.Select(z => z.Vrsta + z.OdID + z.DoID));
            string treba = "REZI11 REZI13";
            Assert.AreEqual(treba, citaj("185.681 – lokomotiva prvo dolazi do #1. Iz #1 ide reži do #3."));
            Assert.AreEqual(treba, citaj("185.681 – Lokomotiva prvo dolazi do #1 (12 min, 08:00–08:12). Iz #1 ide reži do #3."));
            Assert.AreEqual(treba, citaj("185.681 – Iz #1 ide reži do #1. Iz #1 ide reži do #3."));
        }

        private static Svet Operatika()
        {
            var s = new Svet().Pruga(1, true, 30, 1, 2, 3);
            s.U.Izvor = IzvorPlana.Operatika;
            s.Lok(185681, Svet.Serija(1, true, 2000), 1);
            return s;
        }

        private static RadOsobe Rad(Svet s, RadnikTmp r, int od, double a, int doS, double b)
        {
            var o = new RadOsobe { R = r, Uloga = PonudaOsoblja.UlogaMasinovodja, Krece = s.U.KreceIzOJ(r) };
            o.Delovi.Add(new DeoRada { OdID = od, Od = T(a), DoID = doS, Do = T(b), Lok = 100 });
            return o;
        }
    }
}
