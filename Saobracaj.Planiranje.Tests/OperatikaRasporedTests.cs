using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.TmpPlan;

namespace Saobracaj.Planiranje.Tests
{
    // Dorada v5, odeljci 3.4 i 3.5: šta je iz teksta ostaje, a program računa vremena, put i mašinovođe.
    [TestClass]
    public class OperatikaRasporedTests
    {
        private const int A = 185681, B = 185691, D = 647001;

        private static Svet Mreza(params int[] stanicaLok)
        {
            var s = new Svet().Pruga(1, true, 30, 1, 2, 3, 4, 5);
            s.U.Izvor = IzvorPlana.Operatika;
            s.U.Parametri.Vrednosti["RACUN_MAX_S"] = 3;
            s.Lok(A, Svet.Serija(1, true, 2000), stanicaLok.Length > 0 ? stanicaLok[0] : 1);
            s.Lok(B, Svet.Serija(1, true, 2000), stanicaLok.Length > 1 ? stanicaLok[1] : 1);
            s.Lok(D, Svet.Serija(2, false, 1000), stanicaLok.Length > 2 ? stanicaLok[2] : 1);
            return s;
        }

        private static NajavaTmp Naj(int id, int od, int doS, decimal bruto) { return new NajavaTmp { ID = id, Status = 1, StatusOpis = "Najava", Otpravna = od, Uputna = doS, BrojKola = 20, Serija = "Ea", Bruto = bruto, Neto = bruto / 2, Tovareno = true, Duzina = 280, ImaNhm = true, ImaPlatioca = true, Primanje = Svet.Sada.AddHours(-2) }; }

        internal static PregledOperatike Procitaj(Svet s, string tekst, params NajavaTmp[] najave)
        {
            var u = new SifarnikOperatike { Lokomotive = s.U.Lokomotive, Najave = najave.ToList(), Parametri = s.U.Parametri };
            foreach (KeyValuePair<int, string> x in s.U.Kontekst.NaziviStanica) { u.Stanice.Add(new StanicaTeksta { ID = x.Key, Naziv = x.Value, UMrezi = true }); u.StaniceNajava[x.Key] = new StanicaNajave { ID = x.Key, Naziv = x.Value, Drzava = "SRB", PlanID = x.Key }; }
            PregledOperatike r = TmpOperatika.Procitaj(tekst, Svet.Sada, u);
            s.U.PostaviTekst(r);
            return r;
        }

        private static PlanTmp Plan(Svet s, string tekst, params NajavaTmp[] najave) { PregledOperatike r = Procitaj(s, tekst, najave); return s.Planer().IzTeksta(r, null); }
        private static string Red(PlanTmp p, int lok) { return string.Join(" ", p.ZaLok(lok).Where(z => !z.Stajanje).Select(z => z.Vrsta.Substring(0, 1) + z.OdID + z.DoID)); }
        private static string Program(PlanTmp p) { return string.Join("; ", p.Problemi.Where(x => x.Vrsta == VrstaProblema.Krsenje && !TmpRasporedTeksta.Upozorenje(x)).Select(x => x.Razlog + ": " + x.Opis)); }
        private static string IzTeksta(PlanTmp p) { return string.Join("; ", p.Problemi.Where(TmpRasporedTeksta.Upozorenje).Select(x => x.Razlog)); }

        [TestMethod]
        public void Redosled_i_lokomotive_ostaju_iz_teksta()
        {
            Svet s = Mreza();
            for (int i = 1; i < 6; i++) s.Masinovodja(i, 1, od: -1, doH: 24);
            PlanTmp p = Plan(s, "185.681 – Iz #1 prevlači 20 Ea tov. (ID 1001) do #3. Iz #3 ide reži do #2. Iz #2 prevlači 20 Ea tov. (ID 1002) do #5.\n\n185.691 – ide reži do #4.", Naj(261001, 1, 3, 800), Naj(261002, 2, 5, 800));
            Assert.AreEqual("P13 R32 P25", Red(p, A), Svet.Opis(p));
            Assert.AreEqual("R14", Red(p, B));
            Assert.AreEqual("", Program(p));
            Assert.AreEqual("", IzTeksta(p));
            ZbirOperatike z = TmpRasporedTeksta.Zbir(p);
            Assert.AreEqual("4 4 0", z.Zadataka + " " + z.Pokriveno + " " + z.Ceka);
            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, p.ZaLok(A).Where(q => !q.Stajanje).Select(q => q.TekstRB.Value).ToList(), "rečenica ostaje i uz reži koji se planira zajedno sa vozom");
            Assert.AreEqual(p.Zadaci.Where(q => !q.Stajanje).Max(q => q.Dolazak), p.Do, "period je do kraja poslednjeg zadatka");
        }

        [TestMethod]
        public void Druga_lokomotiva_ceka_kola_koja_prva_dovozi()
        {
            Svet s = Mreza(1, 3);
            PlanTmp p = Plan(s, "185.691 – Iz #3 prevlači 20 Ea tov. (ID 1001) do #5.\n\n185.681 – Iz #1 prevlači 20 Ea tov. (ID 1001) do #3.", Naj(261001, 1, 5, 800));
            List<ZadatakPlana> v = Svet.Vozovi(p, 261001);
            Assert.AreEqual("13 35", string.Join(" ", v.Select(z => z.OdID + "" + z.DoID)));
            Assert.IsTrue(v[1].Polazak >= v[0].Dolazak);
            Assert.AreEqual("", Svet.Krsenja(p));
        }

        [TestMethod]
        public void Voz_koji_se_deli_nema_laznih_upozorenja()
        {
            Svet s = Mreza(1, 3, 3);
            PlanTmp p = Plan(s, "185.681 – Iz #1 prevlači 20 Ea tov. (ID 1001) do #3.\n\n185.691 – Iz #3 prevlači 12 Ea tov. (ID 1001) do #5.\n\n647.001 – Iz #3 prevlači 8 Ea tov. (ID 1001) do #4.", Naj(261001, 1, 5, 800));
            Assert.AreEqual("", Svet.Krsenja(p));
            ZadatakPlana prvi = p.ZaLok(A).First(z => z.Voznja), b = p.ZaLok(B).First(z => z.Voznja), d = p.ZaLok(D).First(z => z.Voznja);
            Assert.IsTrue(b.Polazak >= prvi.Dolazak && d.Polazak >= prvi.Dolazak && d.Polazak < b.Dolazak, "delovi idu nezavisno");
            Assert.AreEqual(480m, b.MasaT, "masa je srazmerna broju kola");
        }

        [TestMethod]
        public void Najranije_vreme_i_na_poziv()
        {
            Svet s = Mreza();
            PlanTmp p = Plan(s, "185.681 – raspremljena u st. #1 do 20h. Iz #1 ide reži do #2.\n\n185.691 – raspremljena u st. #1 na poziv. Iz #1 ide reži do #2 gde se rasprema do sutra u 06h.");
            Assert.AreEqual(Svet.Sada.Date.AddHours(20), Svet.Voznje(p, A).Single().Polazak);
            Assert.AreEqual(Svet.Sada, Svet.Voznje(p, B).Single().Polazak, "na poziv bez vremena: najranije moguće");
            Assert.IsTrue(Svet.Voznje(p, B).Single().NaPoziv);
            Assert.AreEqual(VrstaZadatka.Rasprema, p.ZaLok(A).First().Vrsta);
            Assert.AreEqual(Svet.Sada.Date.AddDays(1).AddHours(6), p.Do);
        }

        [TestMethod]
        public void Pretezak_voz_ostaje_uz_upozorenje_iz_teksta()
        {
            Svet s = Mreza();
            PlanTmp p = Plan(s, "647.001 – Iz #1 prevlači 20 Ea tov. (ID 1001) do #5.", Naj(261001, 1, 5, 1500));
            Assert.AreEqual("P15", Red(p, D));
            Assert.AreEqual("iz teksta: masa", IzTeksta(p));
            Assert.AreEqual("", Program(p));
        }

        [TestMethod]
        public void Elektricna_van_mreze_ostaje_uz_upozorenje()
        {
            Svet s = Mreza().Pruga(2, false, 20, 5, 6);
            PlanTmp p = Plan(s, "185.681 – Iz #1 ide reži do #6.");
            Assert.AreEqual("R16", Red(p, A));
            Assert.AreEqual("iz teksta: van kontaktne mreže", IzTeksta(p));
        }

        [TestMethod]
        public void Iskljucena_i_zauzeta_lokomotiva()
        {
            Svet s = Mreza();
            s.U.Lokomotive[0].Iskljuci("Test", Svet.Sada, null);
            s.U.Lokomotive[1].Zauzece.Add(new Interval { Od = Svet.Sada.AddHours(-1), Do = Svet.Sada.AddHours(5), Opis = "servis" });
            PlanTmp p = Plan(s, "185.681 – Iz #1 ide reži do #2.\n\n185.691 – Iz #1 ide reži do #2.");
            Assert.AreEqual("iz teksta: isključena lokomotiva", IzTeksta(p));
            Assert.AreEqual(Svet.Sada.AddHours(5), Svet.Voznje(p, B).Single().Polazak, "čeka kraj servisa");
        }

        [TestMethod]
        public void Via_je_obavezan()
        {
            Svet s = Mreza().Pruga(2, true, 40, 1, 7, 5);
            foreach (string t in new[] { "prevlači 20 Ea tov. (ID 1001)", "ide reži" })
            {
                PlanTmp p = Plan(s, "185.681 – Iz #1 " + t + " do #5 (Via #7).", Naj(261001, 1, 5, 800));
                ZadatakPlana z = Svet.Voznje(p, A).Single();
                Assert.IsTrue(z.Deonice.Any(d => d.DoID == 7));
                Assert.AreEqual(7, z.ViaID);
                p = Plan(s, "185.681 – Iz #1 " + t + " do #5 (Via #3).", Naj(261001, 1, 5, 800));
                Assert.IsTrue(Svet.Voznje(p, A).Single().Deonice.Any(d => d.DoID == 3));
            }
        }

        [TestMethod]
        public void Carina_je_stajanje_posle_dolaska()
        {
            Svet s = Mreza();
            PlanTmp p = Plan(s, "185.681 – Iz #1 prevlači 20 Ea tov. (ID 1001) do #3. Iz #3, nakon završetka carinskih formalnosti prevlači 20 Ea tov. (ID 1001) do #5.", Naj(261001, 1, 5, 800));
            List<ZadatakPlana> v = Svet.Vozovi(p, 261001);
            Assert.AreEqual(180, (v[1].Polazak - v[0].Dolazak).TotalMinutes, 0.5);
        }

        [TestMethod]
        public void Zadatak_bez_masinovodje_ostaje_a_sledeci_zavisi_od_njega()
        {
            Svet s = Mreza();
            s.Masinovodja(1, 1, od: -1, doH: 4, bezSerije: 1);
            PlanTmp p = Plan(s, "185.681 – Iz #1 prevlači 20 Ea tov. (ID 1001) do #3. Iz #3 ide reži do #1.\n\n647.001 – Iz #1 ide reži do #2.", Naj(261001, 1, 3, 800));
            Assert.AreEqual("P13 R31", Red(p, A));
            ZbirOperatike z = TmpRasporedTeksta.Zbir(p);
            Assert.AreEqual("3 1 2", z.Zadataka + " " + z.Pokriveno + " " + z.Ceka);
            Assert.AreEqual("", Program(p));
            Assert.IsTrue(p.ZaLok(A).Last(q => q.Voznja).Upozorenja.Any(x => x.StartsWith("Zavisi od zadatka")));
            Assert.AreEqual(RazlogNeisplaniranog.CekaMasinovodju, p.Problemi.Single(x => x.Vrsta == VrstaProblema.Neisplaniran).Razlog);
        }

        [TestMethod]
        public void Preko_48_h_ostaje_u_spisku_sa_razlogom()
        {
            Svet s = Mreza();
            PlanTmp p = Plan(s, "185.681 – raspremljena u st. #1 do 25.12. u 08h. Iz #1 prevlači 20 Ea tov. (ID 1001) do #3.\n\n185.691 – Iz #1 ide reži do #2.", Naj(261001, 1, 3, 800));
            Assert.AreEqual(0, Svet.Vozovi(p, 261001).Count);
            StringAssert.Contains(p.Operatika.Tekst, "1001");
            Assert.IsTrue(p.Problemi.Any(x => x.Razlog == "izostavljeno iz teksta" && x.Opis.Contains("ID 1001") && x.Opis.Contains("48 h")));
            Assert.AreEqual("van 48 h", p.Problemi.Single(x => x.Vrsta == VrstaProblema.Neisplaniran).Razlog);
        }

        private static string Tekst(PlanTmp p, Svet s, bool osoblje = true) { return new TmpTekst(p, id => s.U.Kontekst.Naziv(id), id => s.U.Kontekst.Naziv(id), new OpcijeTeksta { Osoblje = osoblje, Trajanja = osoblje, Vremena = osoblje }).Sve(); }

        // Tekst plana, nalepljen nazad, daje iste lokomotive, vozove i redosled; rečenice o osoblju se preskaču.
        [TestMethod]
        public void Tekst_plana_nalepljen_nazad_daje_iste_zadatke()
        {
            Svet s = Mreza(1, 3, 3);
            for (int i = 1; i < 6; i++) s.Masinovodja(i, 1, od: -1, doH: 24);
            string tekst = "647.001 – raspremljena u st. S3 do 14h na poziv. Iz S3 prevlači 20 Ea tov. (ID 1001) do S4 gde se rasprema do sutra u 06h.\n\n185.681 – prevlači 20 Ea tov. (ID 1001) do S2. Iz S2, nakon završetka carinskih formalnosti prevlači 20 Ea tov. (ID 1001) do S3. Iz S3 ide reži do S1 gde se rasprema.\n\n185.691 – ide reži do S5 gde se rasprema.";
            NajavaTmp n = Naj(261001, 1, 4, 800);
            PlanTmp p = Plan(s, tekst, n);
            string t1 = Tekst(p, s, false);
            Assert.AreEqual(tekst.Replace("\n", Environment.NewLine), t1);
            string saOsobljem = Tekst(p, s);
            StringAssert.Contains(saOsobljem, "dolazi Radnik");
            PregledOperatike r = Procitaj(s, saOsobljem, n);
            Assert.AreEqual(0, r.Neprepoznato.Count, string.Join(" | ", r.Neprepoznato.Keys.Select(x => x.Tekst)));
            Assert.AreEqual("647001 185681 185691", string.Join(" ", r.Lokomotive));
            Assert.AreEqual(t1, Tekst(s.Planer().IzTeksta(r, null), s, false));
        }

        [TestMethod]
        public void Manevra_ceka_kola_i_odlazak_ceka_manevru()
        {
            Svet s = Mreza(1, 3, 3);
            PlanTmp p = Plan(s, "185.681 – Iz #1 prevlači 20 Ea tov. (ID 1001) do #3.\n\n647.001 – u st. #3 radi istovar 20 Ea tov. (ID 1001) na IK „Luka“.", Naj(261001, 1, 3, 800));
            ZadatakPlana v = Svet.Vozovi(p, 261001).Single(), m = p.Zadaci.Single(z => z.Vrsta == VrstaZadatka.Manevra);
            Assert.IsTrue(m.Polazak >= v.Dolazak, Svet.Opis(p));
            StringAssert.Contains(m.ManevraOpis, "Luka");
        }

        [TestMethod]
        public void Posle_rucne_izmene_redosled_i_recenice_ostaju()
        {
            Svet s = Mreza();
            PregledOperatike r = Procitaj(s, "185.681 – raspremljena u st. #1 do 12h. Iz #1 prevlači 20 Ea tov. (ID 1001) do #3. Iz #3 ide reži do #2.", Naj(261001, 1, 3, 800));
            TmpPlaner planer = s.Planer();
            PlanTmp p = planer.IzTeksta(r, null);
            string pre = Svet.Opis(p);
            planer.Preracunaj(p);
            Assert.AreEqual(pre, Svet.Opis(p));
            CollectionAssert.AreEqual(new int?[] { 2, 3 }, p.ZaLok(A).Where(z => z.Voznja).Select(z => z.TekstRB).ToList());
        }

        [TestMethod]
        public void Ostalo_osoblje_se_preskace_i_kad_je_stanica_skracena()
        {
            Svet s = Mreza();
            PregledOperatike r = Procitaj(s, "185.681 – Iz #1 prevlači 20 Ea tov. (ID 1001) do #3.\nOstalo osoblje: st. Šid gr. – NEDOSTAJE pregledač kola (prijem), manevrista, vozovođa; st. Zemun – pregledač kola (predaja) SABO ALEKSANDAR.", Naj(261001, 1, 3, 800));
            Assert.AreEqual("", string.Join(" | ", r.Neprepoznato.Keys.Select(x => x.Tekst)));
            Assert.AreEqual(1, r.Zadaci.Count);
        }

        [TestMethod]
        public void Zadatak_bez_masinovodje_ne_ceka_do_kraja_perioda()
        {
            // Jedini mašinovođa počinje tek posle dva dana: zadatak čeka mašinovođu u planu, umesto da ispadne iz njega.
            Svet s = Mreza();
            s.Masinovodja(1, 1, od: 46, doH: 58);
            PlanTmp p = Plan(s, "185.681 – Iz #1 prevlači 20 Ea tov. (ID 1001) do #5. Iz #5 ide reži do #1.", Naj(261001, 1, 5, 800));
            ZbirOperatike z = TmpRasporedTeksta.Zbir(p);
            Assert.AreEqual(z.Zadataka, z.UPlanu, Svet.Opis(p));
        }

        [TestMethod]
        public void Podeljen_voz_iz_teksta_programa_ostaje_podeljen()
        {
            Svet s = Mreza(1, 1);
            for (int i = 1; i < 6; i++) s.Masinovodja(i, 1, od: -1, doH: 24);
            PregledOperatike r = Procitaj(s, "185.681 – prevlači 12 Ea tov. (ID 1001, deo 1/2) do #3. Iz #3 prevlači 12 Ea tov. (ID 1001, deo 1/2) do #5.\n\n185.691 – prevlači 8 Ea tov. (ID 1001, deo 2/2) do #5.", Naj(261001, 1, 5, 800));
            Assert.AreEqual("", string.Join(" | ", r.Zadaci.SelectMany(z => z.Poruke).Where(x => x.Trazi).Select(x => x.Tekst)));
            Assert.AreEqual("13 35 15", string.Join(" ", r.Zadaci.Select(z => z.OdID + "" + z.DoID)), "kola drugog dela su i dalje u početnoj stanici");
            PlanTmp p = s.Planer().IzTeksta(r, null);
            Assert.AreEqual("", Svet.Krsenja(p));
            Assert.AreEqual("1/2 2/2", string.Join(" ", Svet.Vozovi(p, 261001).Select(z => z.Poslovi[0].Deo + "/" + z.Poslovi[0].Delova).Distinct().OrderBy(x => x)));
            StringAssert.Contains(Tekst(p, s, false), "(ID 1001, deo 2/2)");
        }

        [TestMethod]
        public void Zbir_ne_zavisi_od_podataka_kojih_u_bazi_nema()
        {
            Svet s = Mreza();
            for (int i = 1; i < 6; i++) s.Masinovodja(i, 1, od: -1, doH: 24);
            PlanTmp p = Plan(s, "185.681 – Iz #1 prevlači 20 Ea tov. (ID 1001) do #3.", Naj(261001, 1, 3, 800));
            string pre = TmpRasporedTeksta.Zbir(p).Opis();
            // Posle čitanja iz baze mašinovođa postoji samo u spisku osoblja.
            foreach (LokNaZadatku l in p.Zadaci.SelectMany(z => z.Lokomotive)) l.Vozac = null;
            Assert.AreEqual(pre, TmpRasporedTeksta.Zbir(p).Opis());
        }

        // Lokomotiva čeka od početka, a čovek stiže kasnije: zabrana važi za vreme kad je stvarno preuzima.
        [TestMethod]
        public void Ko_bi_prekrsio_pravilo_ne_preuzima_tu_lokomotivu()
        {
            Svet s = Mreza();
            s.Masinovodja(1, 1, od: 4, doH: 16);
            PregledOperatike r = Procitaj(s, "185.681 – Iz #1 prevlači 20 Ea tov. (ID 1001) do #3.\n\n185.691 – Iz #1 ide reži do #2.", Naj(261001, 1, 3, 800));
            TmpPlaner pl = s.Planer();
            var ljudi = new TmpLjudi(s.U, pl.Mreza);
            var raspored = new TmpRasporedTeksta(r, null, s.U, pl.Mreza, pl.Moc, ljudi);
            PlanTmp p = raspored.Napravi(1, null, null)[0];
            LokNaZadatku vozi = Svet.Voznje(p, A).First().Lokomotive[0];
            Assert.AreEqual(1, vozi.Vozac, Svet.Opis(p));
            DateTime preuzima = Svet.Voznje(p, A).First().Polazak;
            Assert.IsTrue(preuzima >= Svet.Sada.AddHours(2));
            ljudi.Zabrane.Add(new ZabranaVoznje { DeSifra = 1, LokomotivaID = A, Od = preuzima.AddMinutes(-30), Do = Svet.Sada.AddHours(48) });
            p = raspored.Ponovi(p, 0);
            Assert.IsTrue(Svet.Voznje(p, A).All(z => z.Lokomotive.All(l => l.Vozac != 1)), Svet.Opis(p));
            Assert.AreEqual(1, Svet.Voznje(p, B).First().Lokomotive[0].Vozac, "na drugoj lokomotivi sme");
        }

        [TestMethod]
        public void Rucno_izmenjen_zadatak_ostaje_uz_svoju_recenicu()
        {
            Svet s = Mreza();
            PregledOperatike r = Procitaj(s, "185.681 – Iz #1 prevlači 20 Ea tov. (ID 1001) do #3. Iz #3 ide reži do #2 na poziv.", Naj(261001, 1, 3, 800));
            TmpPlaner planer = s.Planer();
            PlanTmp p = planer.IzTeksta(r, null);
            UnosZadatka n = TmpIzmene.Unos(Svet.Vozovi(p, 261001).Single());
            n.Polazak = n.Polazak.AddHours(3);
            IshodIzmene i = new TmpIzmene(planer).Upisi(p, n);
            Assert.IsNull(i.Greska);
            planer.Preracunaj(p);
            ZadatakPlana v = Svet.Vozovi(p, 261001).Single();
            Assert.AreEqual(1, v.TekstRB);
            Assert.AreEqual(n.Polazak, v.Polazak);
            Assert.AreEqual("P13 R32", Red(p, A));
            Assert.AreEqual(2, TmpRasporedTeksta.Zbir(p).UPlanu);
            Assert.IsTrue(p.Do >= p.Zadaci.Where(z => !z.Stajanje).Max(z => z.Dolazak), "period se produžava sa zadacima");
        }
    }
}
