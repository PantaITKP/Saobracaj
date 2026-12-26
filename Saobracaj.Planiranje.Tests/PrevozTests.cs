using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Planiranje.TmpPlan;

namespace Saobracaj.Planiranje.Tests
{
    // Dorada v4, odeljak 3: kako svako stiže, prelazi i vraća se. Primeri su iz zahteva korisnika.
    [TestClass]
    public class PrevozTests
    {
        private const int Ruma = 1, Beograd = 2, Nis = 3, Krsna = 4, Karavukovo = 5, Sid = 6;

        private static Svet Mreza()
        {
            var s = new Svet().Pruga(1, false, 50, Ruma, Beograd, Krsna, Nis);
            s.Lok(100, Svet.Serija(1, false, 2000), Ruma);
            return s.Put(Ruma, Beograd, 60, 50).Put(Beograd, Nis, 240, 150).Put(Ruma, Nis, 300, 195).Put(Beograd, Krsna, 60, 50).Put(Krsna, Nis, 180, 120).Put(Ruma, Krsna, 120, 95).Put(Karavukovo, Ruma, 80, 70).Put(Karavukovo, Beograd, 140, 115).Put(Sid, Ruma, 40, 35).Put(Karavukovo, Sid, 60, 50);
        }

        private static DateTime T(double h) { return Svet.Sada.AddHours(h); }

        private static RadOsobe Rad(Svet s, RadnikTmp r, params object[] d)
        {
            var o = new RadOsobe { R = r, Uloga = PonudaOsoblja.UlogaMasinovodja, Krece = s.U.KreceIzOJ(r) };
            for (int i = 0; i < d.Length; i += 4) o.Delovi.Add(new DeoRada { OdID = (int)d[i], Od = T(Convert.ToDouble(d[i + 1])), DoID = (int)d[i + 2], Do = T(Convert.ToDouble(d[i + 3])), Lok = 100 + i });
            return o;
        }

        private static ResenjePrevoza Resi(Svet s, List<ZadatakPlana> z, params RadOsobe[] l) { return new TmpPrevoz(s.U).Resi(l.ToList(), z ?? new List<ZadatakPlana>(), null, 200); }

        private static PutovanjeOsobe Put(ResenjePrevoza r, int sifra, string svrha) { return r.Putovanja.First(p => p.DeSifra == sifra && p.Svrha == svrha); }

        private static string Opis(ResenjePrevoza r)
        {
            return string.Join("; ", r.Voznje.Select(v => v.Oznaka + " " + string.Join("-", v.Mesta.Select(m => m.StanicaID + "@" + m.Polazak.ToString("HH:mm"))) + " [" + string.Join(",", v.Putnici.Select(p => p.DeSifra)) + "]")) + " | " + string.Join("; ", r.Putovanja.Select(p => p.DeSifra + " " + p.Svrha + " " + p.Nacin + " " + p.OdID + "-" + p.DoID + " " + p.Dolazak.ToString("HH:mm")));
        }

        private static ZadatakPlana Voz(Svet s, int rb, int lok, int vozac, double od, double doH, params int[] put)
        {
            var z = new ZadatakPlana { RB = rb, Vrsta = VrstaZadatka.Prevoz, OdID = put[0], DoID = put[put.Length - 1], Polazak = T(od), Dolazak = T(doH) };
            for (int i = 1; i < put.Length; i++) z.Deonice.Add(new Modeli.DeonicaRute { RB = i, VezaID = s.Veza(put[i - 1], put[i]).ID, OdID = put[i - 1], DoID = put[i], Km = 50 });
            z.Lokomotive.Add(new LokNaZadatku { LokomotivaID = lok, Uloga = UlogaLok.Vucna, Vozac = vozac });
            return z;
        }

        [TestMethod]
        public void Stara_posada_se_vraca_autom_kojim_je_dosla_nova()
        {
            // Voz Ruma–Beograd–Niš: prvi preuzima u Rumi, drugi u Beogradu dolazi autom iz Rume, a prvi se tim autom vraća u Rumu.
            Svet s = Mreza();
            RadnikTmp a = s.Masinovodja(1, Ruma), b = s.Masinovodja(2, Ruma, "TURNUS", 0, 12);
            s.Auto(1, Ruma);
            ResenjePrevoza r = Resi(s, null, Rad(s, a, Ruma, 1, Beograd, 5), Rad(s, b, Beograd, 5.5, Ruma, 10));
            Assert.AreEqual(NacinPuta.Auto, Put(r, 1, SvrhaPuta.Povratak).Nacin, Opis(r));
            Assert.AreEqual(0, r.BezPovratka, Opis(r));
            Assert.AreEqual(NacinPuta.Auto, Put(r, 2, SvrhaPuta.Dolazak).Nacin, Opis(r));
            Assert.AreEqual(T(5.5).AddMinutes(-10), Put(r, 2, SvrhaPuta.Dolazak).Dolazak, "10 min za primopredaju");
            Assert.AreEqual(1, r.Automobila);
        }

        [TestMethod]
        public void Posada_voza_se_vraca_vozom_kao_putnik()
        {
            // Mala Krsna–Ruma: kraj smene u Krsni, a naša lokomotiva posle 40 min ide za Rumu.
            Svet s = Mreza();
            RadnikTmp a = s.Masinovodja(1, Ruma), b = s.Masinovodja(2, Krsna);
            s.Auto(1, Krsna);
            var z = new List<ZadatakPlana> { Voz(s, 1, 100, 1, 1, 5, Ruma, Beograd, Krsna), Voz(s, 2, 101, 2, 5.7, 9, Krsna, Beograd, Ruma) };
            ResenjePrevoza r = Resi(s, z, Rad(s, a, Ruma, 1, Krsna, 5));
            PutovanjeOsobe p = Put(r, 1, SvrhaPuta.Povratak);
            Assert.AreEqual(NacinPuta.Voz, p.Nacin, Opis(r));
            Assert.AreEqual(101, p.LokomotivaID);
            Assert.AreEqual(T(9), p.Dolazak);
            Assert.AreEqual(0, r.Automobila);
        }

        [TestMethod]
        public void Voz_koji_ide_kasnije_od_sat_vremena_se_ne_ceka()
        {
            Svet s = Mreza();
            RadnikTmp a = s.Masinovodja(1, Ruma);
            s.Auto(1, Krsna);
            ResenjePrevoza r = Resi(s, new List<ZadatakPlana> { Voz(s, 2, 101, 2, 6.5, 9, Krsna, Beograd, Ruma) }, Rad(s, a, Ruma, 1, Krsna, 5));
            Assert.AreEqual(NacinPuta.Auto, Put(r, 1, SvrhaPuta.Povratak).Nacin, Opis(r));
        }

        [TestMethod]
        public void U_kabini_su_najvise_dva_putnika()
        {
            Svet s = Mreza();
            var ljudi = new List<RadOsobe>();
            for (int i = 1; i <= 3; i++) ljudi.Add(Rad(s, s.Masinovodja(i, Ruma), Ruma, 1, Krsna, 5));
            ResenjePrevoza r = Resi(s, new List<ZadatakPlana> { Voz(s, 2, 101, 9, 5.5, 9, Krsna, Beograd, Ruma) }, ljudi.ToArray());
            Assert.AreEqual(2, r.Putovanja.Count(p => p.Nacin == NacinPuta.Voz), Opis(r));
        }

        [TestMethod]
        public void Dvoje_iz_istog_mesta_idu_jednim_autom_i_na_razlicite_lokomotive()
        {
            // Dvoje iz Karavukova: jedan silazi u Rumi, a drugi preuzima volan i nastavlja do Beograda.
            Svet s = Mreza();
            RadnikTmp a = s.Masinovodja(1, Karavukovo), b = s.Masinovodja(2, Karavukovo);
            s.Auto(1, Karavukovo);
            s.Auto(2, Karavukovo);
            ResenjePrevoza r = Resi(s, null, Rad(s, a, Ruma, 3, Karavukovo, 8), Rad(s, b, Beograd, 4.5, Karavukovo, 9));
            Assert.AreEqual(1, r.Automobila, Opis(r));
            VoznjaAuta v = r.Voznje.Single();
            CollectionAssert.AreEqual(new[] { Karavukovo, Ruma, Beograd }, v.Mesta.Select(m => m.StanicaID).ToArray(), Opis(r));
            Assert.AreEqual(2, v.Mesta[1].VozacID, "posle Rume vozi drugi");
            Assert.AreEqual(Beograd, v.DoID, "auto ostaje gde ga je poslednji ostavio");
            Assert.AreEqual(v.RB, Put(r, 1, SvrhaPuta.Dolazak).VoznjaRB);
        }

        [TestMethod]
        public void Usput_se_pokupi_kolega_ako_skretanje_nije_preko_30_minuta()
        {
            Svet s = Mreza();
            RadnikTmp a = s.Masinovodja(1, Karavukovo), b = s.Masinovodja(2, Sid);
            s.Auto(1, Karavukovo);
            s.Auto(2, Sid);
            ResenjePrevoza r = Resi(s, null, Rad(s, a, Ruma, 3, Karavukovo, 8), Rad(s, b, Ruma, 3, Sid, 8));
            Assert.AreEqual(1, r.Automobila, Opis(r));
            s.U.Parametri.Vrednosti["AUTO_SKRETANJE_MAX_MIN"] = 10;
            r = Resi(s, null, Rad(s, a, Ruma, 3, Karavukovo, 8), Rad(s, b, Ruma, 3, Sid, 8));
            Assert.AreEqual(2, r.Automobila, Opis(r));
        }

        [TestMethod]
        public void Niko_se_ne_vozi_okolo_vise_od_30_minuta()
        {
            // Jedini auto je u Beogradu: preko Krsne bi čovek za Rumu išao 3 h umesto jednog sata, pa ne može obojici.
            Svet s = Mreza();
            RadnikTmp a = s.Masinovodja(1, Ruma), b = s.Masinovodja(2, Krsna);
            s.Auto(1, Beograd);
            ResenjePrevoza r = Resi(s, null, Rad(s, a, Ruma, 0, Beograd, 5), Rad(s, b, Krsna, 0, Beograd, 5));
            Assert.AreEqual(1, r.BezPovratka, Opis(r));
            // Čeka se i usput: voz drugog čoveka stiže u Rumu tek posle dva sata.
            s = Mreza();
            a = s.Masinovodja(1, Ruma); b = s.Masinovodja(2, Ruma);
            s.Auto(1, Krsna);
            r = Resi(s, null, Rad(s, a, Ruma, 0, Krsna, 5), Rad(s, b, Ruma, 0, Beograd, 8.5));
            foreach (PutovanjeOsobe p in r.Putovanja.Where(q => q.Svrha == SvrhaPuta.Povratak && q.Nacin == NacinPuta.Auto && q.DeSifra == 1)) Assert.IsTrue((p.Dolazak - p.Polazak).TotalMinutes <= 120 * 1.2 + 30, Opis(r));
        }

        [TestMethod]
        public void U_autu_je_najvise_pet_ljudi_a_vozi_samo_ko_ima_dozvolu()
        {
            Svet s = Mreza();
            var ljudi = new List<RadOsobe>();
            for (int i = 1; i <= 6; i++) { RadnikTmp r0 = s.Masinovodja(i, Ruma); r0.Osoba.Auto = i == 1 || i == 6; ljudi.Add(Rad(s, r0, Beograd, 3, Ruma, 8)); }
            s.Auto(1, Ruma);
            s.Auto(2, Ruma);
            ResenjePrevoza r = Resi(s, null, ljudi.ToArray());
            Assert.AreEqual(0, r.BezDolaska, Opis(r));
            Assert.AreEqual(2, r.Automobila, Opis(r));
            Assert.IsTrue(r.Voznje.All(v => v.Putnici.Count <= 5 && (v.Mesta[0].VozacID == 1 || v.Mesta[0].VozacID == 6)), Opis(r));
        }

        [TestMethod]
        public void Bez_dozvole_i_bez_kolege_nema_prevoza()
        {
            Svet s = Mreza();
            RadnikTmp a = s.Masinovodja(1, Ruma);
            a.Osoba.Auto = false;
            s.Auto(1, Ruma);
            Assert.AreEqual(1, Resi(s, null, Rad(s, a, Beograd, 3, Beograd, 8)).BezDolaska);
            // Slobodan kolega iz iste OJ ga odveze i vrati automobil.
            s.Masinovodja(2, Ruma);
            ResenjePrevoza r = Resi(s, null, Rad(s, a, Beograd, 3, Beograd, 8));
            Assert.AreEqual(0, r.BezDolaska + r.BezPovratka, Opis(r));
            Assert.AreEqual(NacinPuta.Kolega, Put(r, 1, SvrhaPuta.Dolazak).Nacin);
            Assert.IsTrue(r.Voznje.All(v => v.OdID == Ruma && v.DoID == Ruma && v.Mesta[0].VozacID == 2), Opis(r));
            Assert.IsTrue(r.Putovanja.Any(p => p.DeSifra == 2 && p.Svrha == SvrhaPuta.Vozi));
        }

        // Nalaz sa pravih podataka: vratio se službenim, a svoj automobil ostavio na poslu.
        [TestMethod]
        public void Ko_zavrsi_kod_svog_auta_vraca_se_njime()
        {
            Svet s = Mreza();
            RadnikTmp a = s.Masinovodja(1, Ruma), b = s.Masinovodja(2, Ruma);
            s.Auto(1, Beograd);
            ResenjePrevoza r = Resi(s, null, Rad(s, a, Beograd, 3, Beograd, 8), Rad(s, b, Ruma, 1, Beograd, 8));
            Assert.AreEqual(NacinPuta.Svoj, Put(r, 1, SvrhaPuta.Dolazak).Nacin, Opis(r));
            Assert.AreEqual(NacinPuta.Svoj, Put(r, 1, SvrhaPuta.Povratak).Nacin, Opis(r));
        }

        [TestMethod]
        public void Svojim_autom_je_predlog_a_plan_ga_vraca_po_auto()
        {
            // Službenog auta u Rumi nema. Ide svojim do Beograda, radi do Niša, a iz Niša ga vozi službeni auto koji tamo stoji.
            Svet s = Mreza();
            RadnikTmp a = s.Masinovodja(1, Ruma);
            s.Auto(1, Nis);
            ResenjePrevoza r = Resi(s, null, Rad(s, a, Beograd, 3, Nis, 7));
            Assert.AreEqual(NacinPuta.Svoj, Put(r, 1, SvrhaPuta.Dolazak).Nacin, Opis(r));
            StringAssert.Contains(Put(r, 1, SvrhaPuta.Dolazak).Napomena, "vraća se po njega u st. S2");
            List<PutovanjeOsobe> nazad = r.Putovanja.Where(p => p.Svrha == SvrhaPuta.Povratak).ToList();
            CollectionAssert.AreEqual(new[] { Beograd, Ruma }, nazad.Select(p => p.DoID).ToArray(), Opis(r));
            Assert.AreEqual(NacinPuta.Svoj, nazad[1].Nacin);
            Assert.AreEqual(0, r.BezPovratka);
        }

        // Nalaz sa pravih podataka (48 h): do svog auta je stigao na vreme, a kući kasnije, pa mu je odmor bio kraći od 12 h.
        [TestMethod]
        public void Rok_za_povratak_racuna_i_voznju_svojim_autom_do_kuce()
        {
            // Posle rada u Nišu službenim autom 2,5 h do Beograda, pa svojim još 50 min do Rume.
            Svet s = Mreza();
            RadnikTmp a = s.Masinovodja(1, Ruma);
            s.Auto(1, Nis);
            RadOsobe o = Rad(s, a, Beograd, 3, Nis, 7);
            o.Vrati = T(10.2);
            ResenjePrevoza r = Resi(s, null, o);
            Assert.IsTrue(r.Putovanja.Where(p => p.Svrha == SvrhaPuta.Povratak).All(p => p.Dolazak <= o.Vrati.Value), Opis(r));
        }

        [TestMethod]
        public void Auto_je_slobodan_tek_kad_poslednji_predje_na_lokomotivu()
        {
            // Auto stiže u Beograd u 10:50, prvi preuzima u 11:00; drugi, koji je tu od 10:00, kreće tim autom najranije u 11:00.
            Svet s = Mreza();
            RadnikTmp a = s.Masinovodja(1, Ruma), b = s.Masinovodja(2, Ruma);
            s.Auto(1, Ruma);
            ResenjePrevoza r = Resi(s, null, Rad(s, a, Beograd, 3, Ruma, 8), Rad(s, b, Ruma, 0.5, Beograd, 2));
            PutovanjeOsobe p = Put(r, 2, SvrhaPuta.Povratak);
            Assert.AreEqual(NacinPuta.Auto, p.Nacin, Opis(r));
            Assert.AreEqual(T(3), p.Polazak, Opis(r));
        }

        [TestMethod]
        public void Plan_ima_prevoz_za_svakog_a_ko_ga_nema_ne_dobija_lokomotivu()
        {
            // Mašinovođa bez dozvole je u Rumi, a lokomotiva u Beogradu; nema ni auta ni voza, pa voz čeka.
            Svet s = new Svet().Pruga(1, false, 50, Ruma, Beograd, Krsna).Put(Ruma, Beograd, 60, 50).Put(Beograd, Krsna, 60, 50).Put(Ruma, Krsna, 120, 95);
            s.Lok(100, Svet.Serija(1, false, 2000), Beograd);
            s.Posao(1, Beograd, Krsna);
            s.Masinovodja(1, Ruma).Osoba.Auto = false;
            PlanTmp p = s.Plan();
            Assert.AreEqual(0, p.Mere.Isplanirano, Svet.Opis(p));
            Assert.AreEqual(0, p.Mere.BezDolaska);
            StringAssert.Contains(p.Problemi.First(x => x.JobID == 1).Opis, "nema prevoza");
            // Sa službenim autom i drugim mašinovođom koji ima dozvolu voz ide, a on se istim autom vraća ako mu je usput, inače piše upozorenje.
            s.Masinovodja(2, Ruma);
            s.Auto(1, Ruma);
            p = s.Plan();
            Assert.AreEqual(1, p.Mere.Isplanirano, Svet.Opis(p));
            Assert.AreEqual(1, p.Voznje.Count(v => v.VoziloID == 1 && v.OdID == Ruma), Svet.Opis(p));
            Assert.AreEqual(p.Putovanja.Count(x => x.Nacin == NacinPuta.Nema), p.Problemi.Count(x => x.Razlog == "nema povratka"));
        }

        [TestMethod]
        public void Rad_i_put_preko_14_sati_daje_upozorenje()
        {
            Svet s = Mreza();
            var p = new PlanTmp { Od = T(0) };
            p.Putovanja.Add(new PutovanjeOsobe { DeSifra = 1, Osoba = "A", Uloga = PonudaOsoblja.UlogaMasinovodja, Svrha = SvrhaPuta.Dolazak, Nacin = NacinPuta.Auto, Polazak = T(0), Dolazak = T(1) });
            p.Putovanja.Add(new PutovanjeOsobe { DeSifra = 1, Osoba = "A", Uloga = PonudaOsoblja.UlogaMasinovodja, Svrha = SvrhaPuta.Povratak, Nacin = NacinPuta.Auto, Polazak = T(13), Dolazak = T(14) });
            Assert.AreEqual(0, TmpPrevozPlana.Upozorenja(p, s.U).Count());
            p.Putovanja[1].Dolazak = T(14.5);
            Assert.AreEqual(TmpPrevozPlana.PredugRad, TmpPrevozPlana.Upozorenja(p, s.U).Single().Razlog);
        }

        [TestMethod]
        public void Pretraga_je_najvise_dva_posto_gora_od_potpune()
        {
            var slucaj = new Random(7);
            for (int k = 0; k < 8; k++)
            {
                Svet s = Mreza();
                int[] st = { Ruma, Beograd, Krsna, Nis, Karavukovo, Sid };
                s.Put(Sid, Beograd, 100, 85).Put(Sid, Krsna, 160, 130).Put(Sid, Nis, 340, 230).Put(Karavukovo, Krsna, 200, 160).Put(Karavukovo, Nis, 380, 260);
                for (int a = 1; a <= 3; a++) s.Auto(a, st[slucaj.Next(6)]);
                var ljudi = new List<RadOsobe>();
                for (int i = 1; i <= 3; i++)
                {
                    double od = 3 + slucaj.Next(5);
                    ljudi.Add(Rad(s, s.Masinovodja(i, st[new[] { 0, 1, 4, 5 }[slucaj.Next(4)]]), st[slucaj.Next(3)], od, st[slucaj.Next(4)], od + 3));
                }
                ResenjePrevoza r = Resi(s, null, ljudi.ToArray()), p = new TmpPrevoz(s.U).ResiPotpuno(ljudi, new List<ZadatakPlana>());
                Assert.IsTrue(r.Cena <= p.Cena * 1.02 + 1e-6, "primer " + k + ": " + r.Cena.ToString("0") + " prema " + p.Cena.ToString("0") + " | " + Opis(r) + " || " + Opis(p));
            }
        }
    }
}
