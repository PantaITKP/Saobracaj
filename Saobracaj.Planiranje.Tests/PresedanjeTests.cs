using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Planiranje.TmpPlan;

namespace Saobracaj.Planiranje.Tests
{
    // Dorada v7, odeljak 3: povratak i dolazak sa jednim presedanjem, kolega koji čeka i razlog za svakog ko ostane.
    [TestClass]
    public class PresedanjeTests
    {
        private const int Ruma = 1, Beograd = 2, NoviSad = 3, Subotica = 4;

        private static Svet Mreza()
        {
            var s = new Svet().Pruga(1, false, 50, Subotica, NoviSad, Beograd, Ruma);
            s.Lok(100, Svet.Serija(1, false, 2000), Ruma);
            return s.Put(Subotica, NoviSad, 100, 80).Put(NoviSad, Ruma, 60, 50).Put(Subotica, Ruma, 160, 130).Put(NoviSad, Beograd, 90, 70).Put(Subotica, Beograd, 190, 150).Put(Beograd, Ruma, 60, 50);
        }

        private static DateTime T(double h) { return Svet.Sada.AddHours(h); }

        private static RadnikTmp Bez(RadnikTmp r) { r.Osoba.Auto = false; return r; }

        private static RadOsobe Rad(Svet s, RadnikTmp r, int od, double odH, int doS, double doH, int lok)
        {
            var o = new RadOsobe { R = r, Uloga = PonudaOsoblja.UlogaMasinovodja, Krece = s.U.KreceIzOJ(r) };
            o.Delovi.Add(new DeoRada { OdID = od, Od = T(odH), DoID = doS, Do = T(doH), Lok = lok });
            return o;
        }

        private static ZadatakPlana Voz(Svet s, int lok, double od, double doH, params int[] put)
        {
            var z = new ZadatakPlana { RB = lok, Vrsta = VrstaZadatka.Prevoz, OdID = put[0], DoID = put[put.Length - 1], Polazak = T(od), Dolazak = T(doH) };
            for (int i = 1; i < put.Length; i++) z.Deonice.Add(new Modeli.DeonicaRute { RB = i, VezaID = s.Veza(put[i - 1], put[i]).ID, OdID = put[i - 1], DoID = put[i], Km = 50 });
            z.Lokomotive.Add(new LokNaZadatku { LokomotivaID = lok, Uloga = UlogaLok.Vucna, Vozac = 90 });
            return z;
        }

        private static ResenjePrevoza Resi(Svet s, List<ZadatakPlana> z, List<VoznjaAuta> zakljucane, params RadOsobe[] l) { return new TmpPrevoz(s.U).Resi(l.ToList(), z ?? new List<ZadatakPlana>(), zakljucane, 200); }

        private static List<PutovanjeOsobe> Put(ResenjePrevoza r, int sifra, string svrha) { return r.Putovanja.Where(p => p.DeSifra == sifra && p.Svrha == svrha).OrderBy(p => p.Polazak).ToList(); }

        private static string Opis(ResenjePrevoza r)
        {
            return string.Join("; ", r.Voznje.Select(v => v.Oznaka + " " + string.Join("-", v.Mesta.Select(m => m.StanicaID + "@" + m.Dolazak.ToString("HH:mm") + "/" + m.Polazak.ToString("HH:mm"))) + " [" + string.Join(",", v.Putnici.Select(p => p.DeSifra)) + "]"))
                + " | " + string.Join("; ", r.Putovanja.Select(p => p.DeSifra + " " + p.Svrha + " " + p.Nacin + " " + p.OdID + "-" + p.DoID + " " + p.Polazak.ToString("HH:mm") + "-" + p.Dolazak.ToString("HH:mm") + " " + p.Napomena));
        }

        private static void Preseda(ResenjePrevoza r, int sifra, string svrha, int gde, int cilj)
        {
            List<PutovanjeOsobe> p = Put(r, sifra, svrha);
            Assert.AreEqual(2, p.Count, Opis(r));
            Assert.AreEqual(gde, p[0].DoID, Opis(r));
            Assert.AreEqual(gde, p[1].OdID, Opis(r));
            Assert.AreEqual(cilj, p[1].DoID, Opis(r));
            double ceka = (p[1].Polazak - p[0].Dolazak).TotalMinutes;
            Assert.IsTrue(ceka >= (svrha == SvrhaPuta.Dolazak ? 30 : 0) && ceka <= 60, "čekanje " + ceka + " min: " + Opis(r));
            StringAssert.Contains(p[0].Napomena, "preseda u st. S" + gde);
        }

        // Kolega iz Novog Sada dovozi trećeg u Suboticu i vraća se; njegova smena ne dozvoljava put do Rume.
        private static ResenjePrevoza IzSubotice(Svet s, List<VoznjaAuta> zakljucane = null)
        {
            RadnikTmp a = s.Masinovodja(1, Ruma), b = s.Masinovodja(2, Ruma), c = Bez(s.Masinovodja(3, NoviSad));
            s.Masinovodja(4, NoviSad, "TURNUS", -2, 7.6);
            s.Auto(1, NoviSad); s.Auto(2, NoviSad);
            return Resi(s, null, zakljucane, Rad(s, a, Ruma, 1, Subotica, 5, 100), Rad(s, b, Ruma, 1, Subotica, 5, 101), Rad(s, c, Subotica, 5.7, NoviSad, 9, 102));
        }

        [TestMethod]
        public void Dvojica_iz_Subotice_autom_koji_prolazi_pa_autom_koji_stoji_usput()
        {
            ResenjePrevoza r = IzSubotice(Mreza());
            Assert.AreEqual(0, r.BezPovratka + r.BezDolaska, Opis(r));
            Preseda(r, 1, SvrhaPuta.Povratak, NoviSad, Ruma);
            Preseda(r, 2, SvrhaPuta.Povratak, NoviSad, Ruma);
            Assert.AreEqual(Put(r, 1, SvrhaPuta.Povratak)[1].VoznjaRB, Put(r, 2, SvrhaPuta.Povratak)[1].VoznjaRB, "dalje idu zajedno: " + Opis(r));
        }

        [TestMethod]
        public void Zakljucana_voznja_sa_prvim_delom_ostaje_a_drugi_se_trazi()
        {
            ResenjePrevoza r = IzSubotice(Mreza());
            VoznjaAuta v = r.Voznje.Single(q => q.RB == Put(r, 1, SvrhaPuta.Povratak)[0].VoznjaRB).Kopija();
            v.Zakljucana = true;
            r = IzSubotice(Mreza(), new List<VoznjaAuta> { v });
            Assert.IsTrue(r.Voznje.Any(q => q.Zakljucana && q.Polazak == v.Polazak && q.Mesta.Count == v.Mesta.Count), Opis(r));
            Assert.AreEqual(0, r.BezPovratka, Opis(r));
            Preseda(r, 1, SvrhaPuta.Povratak, NoviSad, Ruma);
        }

        [TestMethod]
        public void Nasim_vozom_pa_sluzbenim_autom()
        {
            Svet s = Mreza();
            RadnikTmp a = s.Masinovodja(1, Ruma);
            s.Auto(1, NoviSad);
            ResenjePrevoza r = Resi(s, new List<ZadatakPlana> { Voz(s, 101, 5.3, 7, Subotica, NoviSad) }, null, Rad(s, a, Ruma, 1, Subotica, 5, 100));
            Preseda(r, 1, SvrhaPuta.Povratak, NoviSad, Ruma);
            CollectionAssert.AreEqual(new[] { NacinPuta.Voz, NacinPuta.Auto }, Put(r, 1, SvrhaPuta.Povratak).Select(p => p.Nacin).ToArray(), Opis(r));
        }

        // Treći iz Subotice vozi auto do Novog Sada na posao, a odatle ide naš voz.
        private static ResenjePrevoza AutomPaVozom(double? voz)
        {
            Svet s = Mreza();
            RadnikTmp a = Bez(s.Masinovodja(1, Ruma)), c = s.Masinovodja(3, Subotica);
            s.Auto(1, Subotica);
            var z = new List<ZadatakPlana>();
            if (voz.HasValue) z.Add(Voz(s, 101, voz.Value, voz.Value + 1.5, NoviSad, Beograd, Ruma));
            return Resi(s, z, null, Rad(s, a, Ruma, 1, Subotica, 5, 100), Rad(s, c, NoviSad, 7, NoviSad, 9.5, 102));
        }

        [TestMethod]
        public void Sluzbenim_autom_pa_nasim_vozom()
        {
            ResenjePrevoza r = AutomPaVozom(7.2);
            Preseda(r, 1, SvrhaPuta.Povratak, NoviSad, Ruma);
            Assert.AreEqual(NacinPuta.Voz, Put(r, 1, SvrhaPuta.Povratak)[1].Nacin, Opis(r));
        }

        [TestMethod]
        public void Bez_drugog_dela_nema_ni_prvog()
        {
            // Voz posle više od sat čekanja, pa bez voza: ostaje u Subotici, uz razlog, a ne na pola puta.
            foreach (double? voz in new double?[] { 8.2, null })
            {
                ResenjePrevoza r = AutomPaVozom(voz);
                PutovanjeOsobe p = Put(r, 1, SvrhaPuta.Povratak).Single();
                Assert.AreEqual(NacinPuta.Nema, p.Nacin, Opis(r));
                Assert.AreEqual(1, r.BezPovratka, Opis(r));
                StringAssert.Contains(p.Napomena, "ne ide ka st. S1");
                Assert.IsFalse(r.Voznje.Any(v => v.Putnici.Any(q => q.DeSifra == 1 && v.DoID == NoviSad)), Opis(r));
            }
        }

        [TestMethod]
        public void Dolazak_sa_presedanjem_ima_rezervu()
        {
            // Naš voz iz Rume do Novog Sada, a dalje službenim autom koji tamo stoji.
            Svet s = Mreza();
            RadnikTmp a = s.Masinovodja(1, Ruma);
            s.Auto(1, NoviSad);
            ResenjePrevoza r = Resi(s, new List<ZadatakPlana> { Voz(s, 101, 1, 3, Ruma, Beograd, NoviSad) }, null, Rad(s, a, Subotica, 5.4, Subotica, 8, 100));
            if (r.Putovanja.All(p => p.Nacin != NacinPuta.Svoj)) Preseda(r, 1, SvrhaPuta.Dolazak, NoviSad, Subotica);
            Assert.AreEqual(0, r.BezDolaska, Opis(r));
            // Samo 20 minuta do poslednjeg polaska: na posao se tako ne ide.
            r = Resi(s, new List<ZadatakPlana> { Voz(s, 101, 1.5, 3.65, Ruma, Beograd, NoviSad) }, null, Rad(s, a, Subotica, 5.5, Subotica, 8, 100));
            Assert.IsTrue(Put(r, 1, SvrhaPuta.Dolazak).Count == 1, Opis(r));
        }

        private static ResenjePrevoza Ceka(double krajSmene, double cekaMin)
        {
            Svet s = Mreza();
            s.U.Parametri.Vrednosti["KOLEGA_CEKA_MAX_MIN"] = (decimal)cekaMin;
            RadnikTmp a = Bez(s.Masinovodja(1, NoviSad)), b = Bez(s.Masinovodja(2, NoviSad));
            s.Masinovodja(4, NoviSad, "TURNUS", -2, krajSmene);
            s.Auto(1, NoviSad);
            return Resi(s, null, null, Rad(s, a, NoviSad, 1, Subotica, 7.2, 100), Rad(s, b, Subotica, 5.7, NoviSad, 9, 102));
        }

        [TestMethod]
        public void Kolega_ceka_do_dva_sata_da_se_ne_vraca_prazan()
        {
            ResenjePrevoza r = Ceka(12, 120);
            Assert.AreEqual(0, r.BezPovratka, Opis(r));
            Assert.AreEqual(1, r.Voznje.Count, Opis(r));
            Assert.IsTrue(r.Voznje[0].Mesta.Any(m => (m.Polazak - m.Dolazak).TotalMinutes > 60), Opis(r));
            r = Ceka(12, 60);
            Assert.IsTrue(r.Voznje.SelectMany(v => v.Mesta).All(m => (m.Polazak - m.Dolazak).TotalMinutes <= 60.5), Opis(r));
        }

        [TestMethod]
        public void Kolega_kome_istice_smena_ne_ceka()
        {
            ResenjePrevoza r = Ceka(8.4, 120);
            PutovanjeOsobe p = Put(r, 1, SvrhaPuta.Povratak).Single();
            Assert.AreEqual(NacinPuta.Nema, p.Nacin, Opis(r));
            StringAssert.Contains(p.Napomena, "smen");
            Assert.IsTrue(r.Voznje.All(v => v.Dolazak <= T(8.4)), Opis(r));
        }

        // Popravka povratka: proba se da ga drugi smeni na svakom mestu poslednje smene, a raniju smenu ne dira.
        [TestMethod]
        public void Zabrane_za_povratak_su_samo_u_poslednjoj_smeni()
        {
            Svet s = Mreza();
            var z = new List<ZadatakPlana> { Voz(s, 101, 0, 2, Ruma, Beograd), Voz(s, 102, 12, 14, Ruma, Beograd), Voz(s, 102, 14.5, 16, Beograd, NoviSad, Subotica) };
            List<ZabranaVoznje> l = ZabranaVoznje.Skrati(z, 90).ToList();
            Assert.AreEqual(2, l.Count);
            Assert.IsTrue(l.All(q => q.LokomotivaID == 102 && !q.Vazi(90, 101, T(0)) && q.Vazi(90, 102, T(14.5)) && !q.Vazi(91, 102, T(14.5))));
            Assert.IsTrue(l[0].Vazi(90, 102, T(12)) && !l[1].Vazi(90, 102, T(12)), "drugom zabranom vozi do Beograda");
        }

        [TestMethod]
        public void Voz_ostaje_u_planu_i_kad_masinovodja_nema_povratak_uz_upozorenje()
        {
            Svet s = Mreza();
            s.U.Parametri.Vrednosti["RACUN_MAX_S"] = 10;
            Bez(s.Masinovodja(1, Ruma));
            s.Posao(1, Ruma, Subotica);
            PlanTmp p = s.Plan();
            Assert.AreEqual(1, p.Mere.Isplanirano, Svet.Opis(p));
            Assert.AreEqual(NacinPuta.Nema, p.Putovanja.Single(q => q.Svrha == SvrhaPuta.Povratak).Nacin);
            Assert.IsTrue(Svet.Vozovi(p, 1).Any(z => z.Upozorenja.Any(x => x.StartsWith("Nema povratka za mašinovođu Radnik 1"))), string.Join("; ", p.Zadaci.SelectMany(z => z.Upozorenja)));
        }

        // Dva prelaza između kojih se radi su dva puta; bez rada između su jedan put sa presedanjem.
        [TestMethod]
        public void Prelazi_izmedju_kojih_se_radi_nisu_presedanje()
        {
            var p = new PlanTmp { Od = T(0), Do = T(24) };
            var a = new PutovanjeOsobe { DeSifra = 1, Svrha = SvrhaPuta.Prelaz, Nacin = NacinPuta.Svoj, OdID = Ruma, DoID = Beograd, Polazak = T(1), Dolazak = T(2) };
            var b = new PutovanjeOsobe { DeSifra = 1, Svrha = SvrhaPuta.Prelaz, Nacin = NacinPuta.Svoj, OdID = Beograd, DoID = NoviSad, Polazak = T(2.8), Dolazak = T(4) };
            p.Putovanja.Add(a);
            p.Putovanja.Add(b);
            p.Osoblje.Add(new MestoOsoblja { DeSifra = 1, Od = T(4), Do = T(4.5), StanicaOdID = NoviSad, StanicaDoID = NoviSad });
            Assert.AreSame(b, TmpPrikazPrevoza.Nastavak(p, a));
            Assert.AreSame(a, TmpPrikazPrevoza.Prethodno(p, b));
            p.Osoblje.Add(new MestoOsoblja { DeSifra = 1, Od = T(2), Do = T(2.5), StanicaOdID = Beograd, StanicaDoID = Beograd });
            Assert.IsNull(TmpPrikazPrevoza.Nastavak(p, a));
            Assert.IsNull(TmpPrikazPrevoza.Prethodno(p, b));
        }
    }
}
