using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Planiranje.TmpPlan;

namespace Saobracaj.Planiranje.Tests
{
    // Dorada v4, odeljak 6: kako se prevoz osoblja vidi u tekstu, po automobilu i po osobi, i ručne izmene vožnji.
    [TestClass]
    public class PrikazPrevozaTests
    {
        private const int Ruma = 1, Beograd = 2, Nis = 3;
        private static readonly string[] St = { "", "Ruma", "Beograd Centar", "Niš" };

        private static DateTime T(int h, int m = 0) { return Svet.Sada.Date.AddHours(h).AddMinutes(m); }

        private static MestoOsoblja Rad(int rb, int sifra, string ime, int od, int doS, DateTime t1, DateTime t2, int? menja)
        {
            return new MestoOsoblja { RB = rb, ZadatakRB = rb, LokomotivaID = 100, Uloga = PonudaOsoblja.UlogaMasinovodja, DeSifra = sifra, Osoba = ime, OJStanicaID = Ruma, Od = t1, Do = t2, StanicaOdID = od, StanicaDoID = doS, MenjaRB = menja, Izvor = "TURNUS", SmenaOd = T(7), SmenaDo = T(19) };
        }

        private static ZadatakPlana Voz(int rb, int od, int doS, DateTime t1, DateTime t2)
        {
            var z = new ZadatakPlana { RB = rb, Vrsta = VrstaZadatka.Prevoz, OdID = od, DoID = doS, Polazak = t1, Dolazak = t2 };
            z.Lokomotive.Add(new LokNaZadatku { LokomotivaID = 100, Uloga = UlogaLok.Vucna });
            z.Poslovi.Add(new JobNaZadatku { JobID = 1584, Grupa = 1, BrojKola = 18, Serija = "Ea", Tovareno = true });
            return z;
        }

        private static VoznjaAuta Voznja(int rb, string oznaka, params object[] m)
        {
            var v = new VoznjaAuta { RB = rb, VoziloID = 7, Oznaka = oznaka };
            for (int i = 0; i < m.Length; i += 4) v.Mesta.Add(new MestoVoznje { StanicaID = (int)m[i], Dolazak = (DateTime)m[i + 1], Polazak = (DateTime)m[i + 2], VozacID = (int?)m[i + 3], Km = i == 0 ? 0 : 60 });
            return v;
        }

        private static PutnikVoznje Putnik(int sifra, string ime, int od, int doRb) { return new PutnikVoznje { DeSifra = sifra, Osoba = ime, OdRB = od, DoRB = doRb }; }

        private static PutovanjeOsobe Put(int rb, int sifra, string ime, string svrha, string nacin, int od, int doS, DateTime t1, DateTime t2, int? voznja, int zadatak)
        {
            return new PutovanjeOsobe { RB = rb, DeSifra = sifra, Osoba = ime, Uloga = PonudaOsoblja.UlogaMasinovodja, Svrha = svrha, Nacin = nacin, OdID = od, DoID = doS, Polazak = t1, Dolazak = t2, VoznjaRB = voznja, ZadatakRB = zadatak };
        }

        // Ruma–Beograd–Niš: Petrović vozi do Beograda, Jovanović dolazi autom iz Rume i njime se Petrović vraća.
        private static PlanTmp Primer()
        {
            var p = new PlanTmp { Od = T(8), Do = T(32) };
            p.Lokomotive.Add(new LokomotivaPlana { ID = 100, Broj = "185681", StanicaID = Ruma });
            p.Automobili.Add(new AutoPlana { ID = 7, Oznaka = "M/Ruma-RV (BG-1620-RV)", StanicaID = Ruma });
            p.Zadaci.Add(Voz(1, Ruma, Beograd, T(14), T(18, 20)));
            p.Zadaci.Add(Voz(2, Beograd, Nis, T(18, 30), T(23)));
            p.Osoblje.Add(Rad(1, 1, "PETROVIĆ", Ruma, Beograd, T(14), T(18, 20), null));
            p.Osoblje.Add(Rad(2, 2, "JOVANOVIĆ", Beograd, Nis, T(18, 30), T(23), 1));
            VoznjaAuta v = Voznja(1, "BG-1620-RV", Ruma, T(17), T(17), 2, Beograd, T(18, 20), T(18, 30), 1, Ruma, T(19, 30), T(19, 30), null);
            v.Putnici.Add(Putnik(2, "JOVANOVIĆ", 1, 2));
            v.Putnici.Add(Putnik(1, "PETROVIĆ", 2, 3));
            p.Voznje.Add(v);
            p.Putovanja.Add(Put(1, 1, "PETROVIĆ", SvrhaPuta.Dolazak, NacinPuta.Tu, Ruma, Ruma, T(14), T(14), null, 1));
            p.Putovanja.Add(Put(2, 2, "JOVANOVIĆ", SvrhaPuta.Dolazak, NacinPuta.Auto, Ruma, Beograd, T(17), T(18, 20), 1, 2));
            p.Putovanja.Add(Put(3, 1, "PETROVIĆ", SvrhaPuta.Povratak, NacinPuta.Auto, Beograd, Ruma, T(18, 30), T(19, 30), 1, 1));
            p.Putovanja.Add(Put(4, 2, "JOVANOVIĆ", SvrhaPuta.Povratak, NacinPuta.Nema, Nis, Ruma, T(23, 10), T(23, 10), null, 2));
            return p;
        }

        private static List<PasusPlana> Tekst(PlanTmp p) { return new TmpTekst(p, i => St[i], i => TmpGenitiv.Od(St[i]), new OpcijeTeksta { Trajanja = false }).Pasusi(); }

        [TestMethod]
        public void Tekst_kaze_kako_ko_dolazi_i_kako_se_vraca()
        {
            string t = Tekst(Primer())[0].Tekst;
            StringAssert.Contains(t, "Na lok. dolazi PETROVIĆ (OJ Ruma, 07–19h) u st. Ruma u 14:00.");
            StringAssert.Contains(t, "U st. Beograd Centar u 18:30 smena osoblja: silazi PETROVIĆ, preuzima JOVANOVIĆ (OJ Ruma, 07–19h, produžena smena 240 min), dolazi istim autom (BG-1620-RV) kojim se PETROVIĆ vraća do Rume.");
            StringAssert.Contains(t, "U st. Niš u 23:00 silazi JOVANOVIĆ, NEMA POVRATKA do Rume.");
        }

        [TestMethod]
        public void Dolazak_autom_je_u_recenici_o_dolasku()
        {
            PlanTmp p = Primer();
            PutovanjeOsobe d = p.Putovanja[0];
            d.Nacin = NacinPuta.Auto; d.OdID = Beograd; d.VoznjaRB = 1; d.Dolazak = T(13, 50);
            StringAssert.Contains(Tekst(p)[0].Tekst, "Na lok. dolazi PETROVIĆ (OJ Ruma, 07–19h) u st. Ruma autom BG-1620-RV u 14:00.");
            d.Dolazak = T(13);
            StringAssert.Contains(Tekst(p)[0].Tekst, "u st. Ruma autom BG-1620-RV u 13:00, preuzima u 14:00.");
            d.Nacin = NacinPuta.Voz; d.VoznjaRB = null; d.LokomotivaID = 100; d.Dolazak = T(13, 50);
            StringAssert.Contains(Tekst(p)[0].Tekst, "u st. Ruma našim vozom (lok. 185-681) u 14:00.");
        }

        [TestMethod]
        public void Posle_lokomotiva_je_prevoz_po_automobilima()
        {
            List<PasusPlana> l = Tekst(Primer());
            Assert.AreEqual(3, l.Count);
            Assert.AreEqual("Prevoz osoblja, BG-1620-RV – 17:00 Ruma – 19:30 Ruma: vozi JOVANOVIĆ; u st. Beograd Centar u 18:20 izlazi JOVANOVIĆ, ulazi PETROVIĆ, dalje vozi PETROVIĆ. Ostaje u st. Ruma.", l[1].Tekst);
            Assert.AreEqual("Prevoz osoblja, bez prevoza – JOVANOVIĆ, povratak iz st. Niš do Rume od 23:10.", l[2].Tekst);
            Assert.AreEqual(2, l[1].Komadi[1].ZadatakRB, "klik na vožnju vodi na zadatak putnika");
        }

        [TestMethod]
        public void Verzija_iz_v3_nema_podataka_o_prevozu_pa_je_tekst_stari()
        {
            PlanTmp p = Primer();
            p.Voznje.Clear(); p.Putovanja.Clear(); p.Automobili.Clear();
            List<PasusPlana> l = Tekst(p);
            Assert.AreEqual(1, l.Count);
            StringAssert.Contains(l[0].Tekst, "smena osoblja: silazi PETROVIĆ, preuzima JOVANOVIĆ (OJ Ruma, 07–19h, produžena smena 240 min).");
            Assert.IsFalse(l[0].Tekst.Contains("vraća"));
            Assert.AreEqual(1, TmpPrikazPrevoza.Dan(p, 2, i => St[i]).Count);
        }

        [TestMethod]
        public void Red_voznje_za_tabelu()
        {
            PlanTmp p = Primer();
            VoznjaAuta v = p.Voznje[0];
            Assert.AreEqual("dolazak i povratak", TmpPrikazPrevoza.Svrha(p, v));
            Assert.AreEqual("JOVANOVIĆ, PETROVIĆ", TmpPrikazPrevoza.Vozaci(v));
            Assert.AreEqual("", TmpPrikazPrevoza.Putnici(v));
            Assert.AreEqual("Beograd Centar 18:20 (izlazi JOVANOVIĆ, ulazi PETROVIĆ)", TmpPrikazPrevoza.Preko(v, i => St[i]));
            Assert.AreEqual("Ruma", TmpPrikazPrevoza.Ostaje(p, v, i => St[i]));
            p.Putovanja.RemoveAll(x => x.VoznjaRB == 1);
            Assert.AreEqual("vraćanje auta", TmpPrikazPrevoza.Svrha(p, v));
        }

        [TestMethod]
        public void Dan_osobe_je_ceo_od_polaska_iz_OJ_do_povratka()
        {
            List<DanOsobe> d = TmpPrikazPrevoza.Dan(Primer(), 1, i => St[i]);
            Assert.AreEqual(1, d.Count);
            CollectionAssert.AreEqual(new[] { "14:00–18:20 mašinovođa, lok. 185.681: prevoz Ruma – Beograd Centar, posao 1584/1", "18:20–18:30 predaja i čekanje u st. Beograd Centar", "18:30–19:30 povratak Beograd Centar – Ruma, službenim autom BG-1620-RV" },
                d[0].Stavke.Select(q => q.Od.ToString("HH:mm") + "–" + q.Do.ToString("HH:mm") + " " + q.Sta).ToArray(), string.Join("\n", d[0].Stavke.Select(q => q.Sta)));
            Assert.AreEqual(5.5, d[0].Sati, 0.01);
            DanOsobe j = TmpPrikazPrevoza.Dan(Primer(), 2, i => St[i]).Single();
            Assert.IsTrue(j.Stavke.Last().Upozorenje, "nema povratka");
            Assert.AreEqual(T(17), j.Od);
        }

        // ---------- ručne izmene ----------

        private static Svet Mreza()
        {
            var s = new Svet().Pruga(1, false, 50, Ruma, Beograd, 4, Nis);
            s.Lok(100, Svet.Serija(1, false, 2000), Ruma);
            return s.Put(Ruma, Beograd, 60, 50).Put(Beograd, Nis, 240, 150).Put(Ruma, Nis, 300, 195).Put(Beograd, 4, 60, 50).Put(4, Nis, 180, 120).Put(Ruma, 4, 120, 95);
        }

        // Voz 200 km od Beograda do Niša, a mašinovođe i automobili su u Rumi.
        private static PlanTmp Plan(out TmpPlaner pl, int automobila = 2, Action<Svet> jos = null)
        {
            Svet s = Mreza();
            s.U.Lokomotive[0].StanicaID = Beograd;
            s.Posao(1, Beograd, Nis);
            s.Masinovodja(1, Ruma);
            for (int i = 1; i <= automobila; i++) s.Auto(i, Ruma);
            if (jos != null) jos(s);
            pl = s.Planer();
            PlanTmp p = pl.Napravi();
            Assert.IsTrue(p.Voznje.Any(v => v.VoziloID.HasValue), Svet.Opis(p));
            return p;
        }

        private static UnosVoznje Unos(PlanTmp p, VoznjaAuta v) { return TmpIzmenePrevoza.Unos(p, v); }

        [TestMethod]
        public void Promena_automobila_ostaje_posle_preracuna()
        {
            TmpPlaner pl;
            PlanTmp p = Plan(out pl);
            VoznjaAuta v = p.Voznje.First(q => q.VoziloID.HasValue);
            int drugi = v.VoziloID == 1 ? 2 : 1;
            UnosVoznje n = Unos(p, v);
            n.VoziloID = drugi;
            Assert.IsNull(new TmpIzmenePrevoza(pl).Upisi(p, n).Greska);
            pl.Preracunaj(p);
            VoznjaAuta nova = p.Voznje.First(q => q.VoziloID.HasValue);
            Assert.AreEqual(drugi, nova.VoziloID);
            Assert.IsTrue(nova.Rucno);
            PutovanjeOsobe d = p.Putovanja.First(q => q.Svrha == SvrhaPuta.Dolazak);
            Assert.AreEqual(nova.RB, d.VoznjaRB, "čovek dolazi baš tom vožnjom");
            Assert.AreEqual(1, p.Voznje.Count(q => q.OdID == Ruma && q.VoziloID.HasValue && q.Putnici.Any(w => w.DeSifra == 1)), "nije dodata još jedna vožnja");
        }

        [TestMethod]
        public void Automobil_koji_tada_nije_tu_se_odbija()
        {
            TmpPlaner pl;
            PlanTmp p = Plan(out pl, 1, s => s.Auto(9, Nis));
            VoznjaAuta v = p.Voznje.First(q => q.VoziloID == 1);
            UnosVoznje n = Unos(p, v);
            n.VoziloID = 9;
            StringAssert.Contains(new TmpIzmenePrevoza(pl).Upisi(p, n).Greska, "S3");
        }

        [TestMethod]
        public void Kolega_moze_da_vozi_i_vraca_automobil()
        {
            TmpPlaner pl;
            PlanTmp p = Plan(out pl, 1, s => { RadnikTmp r = s.Masinovodja(5, Ruma); r.Osoba.Masinovodja = false; });
            VoznjaAuta v = p.Voznje.First(q => q.VoziloID == 1);
            UnosVoznje n = Unos(p, v);
            n.VozacID = 5;
            IshodIzmene r2 = new TmpIzmenePrevoza(pl).Upisi(p, n);
            Assert.IsNull(r2.Greska, r2.Greska);
            pl.Preracunaj(p);
            VoznjaAuta nova = p.Voznje.First(q => q.Rucno);
            Assert.AreEqual(5, nova.Mesta[0].VozacID);
            Assert.AreEqual(Ruma, nova.DoID, "kolega vraća auto");
            Assert.IsTrue(p.Putovanja.Any(q => q.DeSifra == 5 && q.Svrha == SvrhaPuta.Vozi));
        }

        [TestMethod]
        public void Vozac_bez_dozvole_i_sesti_putnik_se_odbijaju()
        {
            TmpPlaner pl;
            PlanTmp p = Plan(out pl, 1, s => { RadnikTmp r = s.Masinovodja(5, Ruma); r.Osoba.Auto = false; });
            VoznjaAuta v = p.Voznje.First(q => q.VoziloID == 1);
            UnosVoznje n = Unos(p, v);
            n.VozacID = 5;
            StringAssert.Contains(new TmpIzmenePrevoza(pl).Upisi(p, n).Greska, "nema dozvolu");
            n = Unos(p, v);
            for (int i = 10; i < 16; i++)
            {
                p.Putovanja.Add(new PutovanjeOsobe { RB = 100 + i, DeSifra = i, Osoba = "R" + i, Svrha = SvrhaPuta.Dolazak, Nacin = NacinPuta.Nema, OdID = v.OdID, DoID = v.DoID, Polazak = v.Polazak, Dolazak = v.Dolazak, Rok = v.Dolazak.AddHours(1) });
                n.Putovanja.Add(100 + i);
            }
            StringAssert.Contains(new TmpIzmenePrevoza(pl).Upisi(p, n).Greska, "5");
        }

        [TestMethod]
        public void Zakljucana_voznja_koja_vise_nikome_ne_treba_izlazi_uz_upozorenje()
        {
            TmpPlaner pl;
            PlanTmp p = Plan(out pl, 1);
            VoznjaAuta v = p.Voznje.First(q => q.VoziloID == 1);
            Assert.IsNull(new TmpIzmenePrevoza(pl).Zakljucaj(p, v.RB, true).Greska);
            Assert.IsNull(new TmpIzmene(pl).Izostavi(p, 1, 1).Greska);
            pl.Ulaz.Izuzeci.Add(new IzuzetakPlana { Vrsta = "POSAO", JobID = 1, Grupa = 1 });
            pl.Preracunaj(p);
            Assert.AreEqual(0, p.Voznje.Count);
            Assert.IsTrue(p.Problemi.Any(q => q.Razlog == TmpPrevozPlana.Odbacena), Svet.Opis(p));
        }

        [TestMethod]
        public void Zakljucana_voznja_ostaje_u_novoj_verziji()
        {
            TmpPlaner pl;
            PlanTmp p = Plan(out pl);
            VoznjaAuta v = p.Voznje.First(q => q.VoziloID.HasValue);
            UnosVoznje n = Unos(p, v);
            n.VoziloID = v.VoziloID == 1 ? 2 : 1;
            Assert.IsNull(new TmpIzmenePrevoza(pl).Upisi(p, n).Greska);
            pl.Preracunaj(p);
            pl.Ulaz.FiksneVoznje = TmpIzmenePrevoza.Fiksne(p, pl.Ulaz);
            PlanTmp novi = new TmpPlaner(pl.Ulaz).Napravi();
            Assert.AreEqual(n.VoziloID, novi.Voznje.First(q => q.VoziloID.HasValue).VoziloID, Svet.Opis(novi));
        }

        [TestMethod]
        public void Mesto_smene_se_pomera_u_drugu_stanicu_na_putu()
        {
            // Dva mašinovođe na jednom vozu Ruma–Niš; smena se sa Beograda prebacuje u stanicu 4.
            Svet s = Mreza();
            s.Posao(1, Ruma, Nis);
            s.Masinovodja(1, Ruma);
            s.Masinovodja(2, Ruma);
            s.Auto(1, Ruma);
            TmpPlaner pl = s.Planer();
            var i = new TmpIzmene(pl);
            var p = new PlanTmp { Od = Svet.Sada, Do = Svet.Sada.AddDays(1), Lokomotive = s.U.Lokomotive.Select(l => l.Kopija()).ToList() };
            Assert.IsNull(i.Upisi(p, new UnosZadatka { Prevoz = "1/1", LokomotivaID = 100, OdID = Ruma, DoID = Beograd, Polazak = Svet.Sada.AddHours(1), MasinovodjaID = 1 }).Greska);
            Assert.IsNull(i.Upisi(p, new UnosZadatka { Prevoz = "1/1", LokomotivaID = 100, OdID = Beograd, DoID = Nis, Polazak = Svet.Sada.AddHours(3), MasinovodjaID = 2 }).Greska);
            pl.Preracunaj(p);
            ZadatakPlana drugi = Svet.Vozovi(p, 1)[1];
            CollectionAssert.AreEqual(new[] { Beograd, 4 }, i.MestaSmene(p, drugi.RB).Select(q => q.Key).ToArray());
            IshodIzmene r = i.MestoSmene(p, drugi.RB, 4);
            Assert.IsNull(r.Greska, r.Greska);
            pl.Preracunaj(p);
            List<ZadatakPlana> v = Svet.Vozovi(p, 1);
            Assert.AreEqual(2, v.Count, Svet.Opis(p));
            Assert.AreEqual(4, v[0].DoID);
            Assert.AreEqual(4, v[1].OdID);
            Func<ZadatakPlana, int?> ko = z => p.Osoblje.First(o => o.ZadatakRB == z.RB && o.Uloga == PonudaOsoblja.UlogaMasinovodja).DeSifra;
            Assert.AreEqual(1, ko(v[0]));
            Assert.AreEqual(2, ko(v[1]));
            StringAssert.Contains(i.MestoSmene(p, v[1].RB, 99).Greska, "nije na putu");
        }
    }
}
