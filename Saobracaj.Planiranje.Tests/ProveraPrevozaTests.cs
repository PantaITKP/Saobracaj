using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Planiranje.TmpPlan;

namespace Saobracaj.Planiranje.Tests
{
    // Dorada v4, odeljak 9: ispravan plan prolazi, a svaka pojedinačna greška u prevozu se hvata.
    [TestClass]
    public class ProveraPrevozaTests
    {
        private const int Ruma = 1, Beograd = 2, Nis = 3;
        private Svet s;
        private PlanTmp p;

        private static DateTime T(int h, int m = 0) { return Svet.Sada.Date.AddHours(h).AddMinutes(m); }

        // Ruma–Beograd–Niš: 1 vozi do Beograda, 2 dolazi autom 7 iz Rume i preuzima, 1 se tim autom vraća, a 2 se iz Niša vraća autom 8.
        [TestInitialize]
        public void Pripremi()
        {
            s = new Svet().Pruga(1, false, 50, Ruma, Beograd, Nis);
            s.Lok(100, Svet.Serija(1, false, 2000), Ruma);
            s.Put(Ruma, Beograd, 60, 50).Put(Beograd, Nis, 240, 150).Put(Ruma, Nis, 300, 195);
            s.Masinovodja(1, Ruma); s.Masinovodja(2, Ruma);
            s.Auto(7, Ruma); s.Auto(8, Nis);
            p = new PlanTmp { Od = Svet.Sada, Do = Svet.Sada.AddDays(1), Lokomotive = s.U.Lokomotive, Automobili = s.U.Automobili.Select(a => a.Kopija()).ToList() };
            Voz(1, Ruma, Beograd, T(10), T(12)); Voz(2, Beograd, Nis, T(12, 10), T(15));
            Rad(1, 1, Ruma, Beograd); Rad(2, 2, Beograd, Nis);
            Voznja(7, 2, Ruma, T(11), Beograd, T(11, 55)); Voznja(7, 1, Beograd, T(12, 10), Ruma, T(13, 5)); Voznja(8, 2, Nis, T(15, 10), Ruma, T(18, 30));
            Put(2, SvrhaPuta.Dolazak, 1); Put(1, SvrhaPuta.Povratak, 2); Put(2, SvrhaPuta.Povratak, 3);
        }

        private void Voz(int rb, int od, int doS, DateTime a, DateTime b)
        {
            var z = new ZadatakPlana { RB = rb, Vrsta = VrstaZadatka.Prevoz, OdID = od, DoID = doS, Polazak = a, Dolazak = b };
            z.Deonice.Add(new DeonicaRute { RB = 1, VezaID = s.Veza(od, doS).ID, OdID = od, DoID = doS, Km = 50 });
            z.Lokomotive.Add(new LokNaZadatku { LokomotivaID = 100, Uloga = UlogaLok.Vucna });
            p.Zadaci.Add(z);
        }

        private void Rad(int rb, int sifra, int od, int doS)
        {
            ZadatakPlana z = p.Zadaci.First(q => q.RB == rb);
            p.Osoblje.Add(new MestoOsoblja { RB = rb, ZadatakRB = rb, LokomotivaID = 100, Uloga = PonudaOsoblja.UlogaMasinovodja, DeSifra = sifra, Osoba = "Radnik " + sifra, OJStanicaID = Ruma, Od = z.Polazak, Do = z.Dolazak, StanicaOdID = od, StanicaDoID = doS, Izvor = IzvorOsobe.Turnus, SmenaOd = T(7), SmenaDo = T(19) });
        }

        private VoznjaAuta Voznja(int? auto, int vozi, int od, DateTime a, int doS, DateTime b)
        {
            var v = new VoznjaAuta { RB = p.Voznje.Count + 1, VoziloID = auto, VlasnikID = auto.HasValue ? (int?)null : vozi, Oznaka = auto.HasValue ? "BG-" + auto : "svoj" };
            v.Mesta.Add(new MestoVoznje { StanicaID = od, Dolazak = a, Polazak = a, VozacID = vozi });
            v.Mesta.Add(new MestoVoznje { StanicaID = doS, Dolazak = b, Polazak = b, Km = 60 });
            v.Putnici.Add(new PutnikVoznje { DeSifra = vozi, Osoba = "Radnik " + vozi, OdRB = 1, DoRB = 2 });
            p.Voznje.Add(v);
            return v;
        }

        private void Put(int sifra, string svrha, int voznja)
        {
            VoznjaAuta v = p.Voznje[voznja - 1];
            p.Putovanja.Add(new PutovanjeOsobe { RB = p.Putovanja.Count + 1, DeSifra = sifra, Osoba = "Radnik " + sifra, Uloga = PonudaOsoblja.UlogaMasinovodja, Svrha = svrha, Nacin = v.VoziloID.HasValue ? NacinPuta.Auto : NacinPuta.Svoj, OdID = v.OdID, DoID = v.DoID, Polazak = v.Polazak, Dolazak = v.Dolazak, VoznjaRB = voznja });
        }

        private string Krsenja() { return string.Join("; ", TmpProveraPrevoza.Proveri(p, s.U).Select(x => x.Razlog + ": " + x.Opis)); }
        private void Hvata(string razlog) { Assert.IsTrue(TmpProveraPrevoza.Proveri(p, s.U).Any(x => x.Vrsta == VrstaProblema.Krsenje && x.Razlog == razlog), "nije uhvaćeno „" + razlog + "“: " + Krsenja()); }
        private void Pomeri(int voznja, double min) { VoznjaAuta v = p.Voznje[voznja - 1]; foreach (MestoVoznje m in v.Mesta) { m.Dolazak = m.Dolazak.AddMinutes(min); m.Polazak = m.Polazak.AddMinutes(min); } foreach (PutovanjeOsobe q in p.Putovanja.Where(q => q.VoznjaRB == voznja)) { q.Polazak = q.Polazak.AddMinutes(min); q.Dolazak = q.Dolazak.AddMinutes(min); } }

        [TestMethod]
        public void Ispravan_plan_nema_krsenja() { Assert.AreEqual("", Krsenja()); }

        // Dorada v7: iz Niša autom 8 do Beograda, a dalje autom 9.
        private void Preseda(int cekaMin)
        {
            s.Auto(9, Beograd);
            p.Automobili = s.U.Automobili.Select(q => q.Kopija()).ToList();
            p.Voznje.RemoveAt(2);
            p.Putovanja.RemoveAt(2);
            DateTime stize = T(17, 50), dalje = stize.AddMinutes(cekaMin);
            Voznja(8, 2, Nis, T(15, 10), Beograd, stize); Voznja(9, 2, Beograd, dalje, Ruma, dalje.AddMinutes(60));
            Put(2, SvrhaPuta.Povratak, 3); Put(2, SvrhaPuta.Povratak, 4);
        }

        [TestMethod]
        public void Presedanje_do_sat_vremena_je_ispravno() { Preseda(40); Assert.AreEqual("", Krsenja()); }

        [TestMethod]
        public void Presedanje_sa_duzim_cekanjem() { Preseda(80); Hvata(TmpProveraPrevoza.Presedanje); }

        [TestMethod]
        public void Presedanje_bez_drugog_dela() { Preseda(40); p.Voznje.RemoveAt(3); p.Putovanja.RemoveAt(3); Hvata(TmpProveraPrevoza.Presedanje); }

        [TestMethod]
        public void Dolazak_sa_presedanjem_trazi_rezervu()
        {
            // Drugi u Beograd stiže preko Niša bi bilo predugo; dovoljno je da put podelimo u istoj stanici preuzimanja sa 10 min čekanja.
            s.Auto(9, Beograd);
            p.Automobili = s.U.Automobili.Select(q => q.Kopija()).ToList();
            p.Voznje.RemoveRange(1, 2); p.Putovanja.Clear();
            p.Voznje[0].Mesta[0].Dolazak = p.Voznje[0].Mesta[0].Polazak = T(5); p.Voznje[0].Mesta[1].Dolazak = p.Voznje[0].Mesta[1].Polazak = T(6);
            Voznja(9, 2, Beograd, T(6, 10), Nis, T(9));
            Put(2, SvrhaPuta.Dolazak, 1); Put(2, SvrhaPuta.Dolazak, 2);
            Hvata(TmpProveraPrevoza.Presedanje);
            StringAssert.Contains(Krsenja(), "treba rezerva od 30");
        }

        [TestMethod]
        public void Kolega_ceka_duze_od_dva_sata()
        {
            VoznjaAuta v = Voznja(8, 2, Nis, T(19), Beograd, T(22));
            v.Mesta.Insert(1, new MestoVoznje { StanicaID = Beograd, Dolazak = T(21, 40), Polazak = T(23, 50), VozacID = 2 });
            v.Mesta[2].StanicaID = Ruma; v.Mesta[2].Dolazak = v.Mesta[2].Polazak = T(23, 50).AddHours(1); v.Putnici[0].DoRB = 3;
            Hvata(TmpProveraPrevoza.KolegaCeka);
        }

        [TestMethod]
        public void Tekst_i_dan_osobe_pokazuju_oba_dela()
        {
            Preseda(40);
            string t = new TmpTekst(p, x => "S" + x, x => "S" + x).Sve();
            StringAssert.Contains(t, "vraća se autom BG-8 do S2, dalje autom BG-9 do S1");
            List<StavkaDana> dan = TmpPrikazPrevoza.Dan(p, 2, x => "S" + x).Single().Stavke;
            Assert.IsTrue(dan.Any(q => q.Ceka && q.Sta.Contains("u st. S2") && q.Od == T(17, 50)), string.Join("; ", dan.Select(q => q.Sta)));
        }

        [TestMethod]
        public void Vise_od_pet_ljudi_u_autu()
        {
            for (int i = 11; i <= 15; i++) p.Voznje[0].Putnici.Add(new PutnikVoznje { DeSifra = i, OdRB = 1, DoRB = 2 });
            Hvata(TmpProveraPrevoza.Mesta);
        }

        [TestMethod]
        public void Vozac_bez_dozvole() { s.U.Osoblje.Kontekst.Osobe.First(o => o.DeSifra == 2).Auto = false; Hvata(TmpProveraPrevoza.Vozac); }

        [TestMethod]
        public void Vozac_koji_nije_u_autu() { p.Voznje[0].Mesta[0].VozacID = 1; Hvata(TmpProveraPrevoza.Vozac); }

        [TestMethod]
        public void Auto_nije_tamo_odakle_krece() { p.Automobili[0].StanicaID = Nis; Hvata(TmpProveraPrevoza.AutoNijeTu); }

        [TestMethod]
        public void Auto_krece_pre_nego_sto_je_stigao() { Pomeri(2, -20); Hvata(TmpProveraPrevoza.AutoNijeTu); }

        [TestMethod]
        public void Auto_krece_pre_nego_sto_je_slobodan() { p.Automobili[0].SlobodanOd = T(11, 30); Hvata(TmpProveraPrevoza.AutoNijeTu); }

        [TestMethod]
        public void Vreme_puta_krace_od_matrice() { p.Voznje[2].Mesta[1].Dolazak = p.Putovanja[2].Dolazak = T(18); Hvata(TmpProveraPrevoza.Prebrzo); }

        [TestMethod]
        public void Dolazak_bez_10_minuta_za_primopredaju() { Pomeri(1, 8); Hvata(TmpProveraPrevoza.Kasni); }

        // Nalaz sa pravih podataka: ko je na stanici pregledao voz odmah ulazi na njega; to nije prelazak na drugu lokomotivu.
        [TestMethod]
        public void Posle_pregleda_u_stanici_odmah_ulazi_na_voz()
        {
            Pomeri(1, -60);
            p.Osoblje.Add(new MestoOsoblja { RB = 3, ZadatakRB = 2, Uloga = "PREGLEDAC_PRIJEM", DeSifra = 2, Osoba = "Radnik 2", OJStanicaID = Ruma, Od = T(11, 10), Do = T(12, 10), StanicaOdID = Beograd, StanicaDoID = Beograd, Izvor = IzvorOsobe.Turnus });
            Assert.AreEqual("", Krsenja());
            // Ni kad je pre pregleda došao drugom lokomotivom.
            p.Voznje.RemoveAt(0); p.Putovanja.RemoveAt(0);
            Voz(3, Ruma, Beograd, T(8), T(10)); p.Zadaci[2].Lokomotive[0].LokomotivaID = 101;
            Rad(3, 2, Ruma, Beograd); p.Osoblje.Last().LokomotivaID = 101;
            p.Automobili[0].StanicaID = Beograd;
            Assert.AreEqual("", Krsenja());
        }

        [TestMethod]
        public void Kratak_odmor_od_dolaska_u_OJ()
        {
            Voz(3, Ruma, Beograd, T(29), T(31)); Rad(3, 2, Ruma, Beograd);       // kod kuće je u 18:30, a u 05:00 opet kreće
            Hvata("odmor");
        }

        // Odmor teče od dolaska u OJ, a na sledeću smenu se ne kreće dok traje prethodna (nalaz sa pravih podataka, 19:00).
        // Radnik iz Rume u 14:00 završava u Nišu i kući stiže posle 17:15, pa pre 05:15 ne može ponovo da krene.
        private List<ZadatakPlana> DveSmene(double drugaH, out Svet w, out TmpLjudi ljudi, out TmpMreza mreza)
        {
            w = new Svet().Pruga(1, false, 50, Ruma, Beograd, Nis);
            w.Lok(100, Svet.Serija(1, false, 2000), Ruma); w.Lok(101, Svet.Serija(1, false, 2000), Ruma);
            w.Put(Ruma, Beograd, 60, 50).Put(Beograd, Nis, 240, 150).Put(Ruma, Nis, 300, 195);
            w.Masinovodja(1, Ruma, od: 0, doH: 8);
            RadnikTmp r = w.Osoblje().Radnici[0];
            w.Osoblje().Radnici.Add(new RadnikTmp { Osoba = r.Osoba, OJ = Ruma, Izvor = r.Izvor, Od = T(26), Do = T(48) });
            TmpPlaner pl = w.Planer();
            mreza = pl.Mreza;
            ljudi = new TmpLjudi(w.U, mreza);
            p.Zadaci.Clear();
            Voz(1, Beograd, Nis, T(11), T(14)); Voz(2, Ruma, Beograd, T(0).AddHours(drugaH), T(2).AddHours(drugaH));
            p.Zadaci[1].Lokomotive[0].LokomotivaID = 101;
            foreach (ZadatakPlana z in p.Zadaci) z.Lokomotive[0].Vozac = 1;
            return p.Zadaci;
        }

        [TestMethod]
        public void Odmor_masinovodje_tece_od_dolaska_u_OJ()
        {
            Svet w; TmpLjudi ljudi; TmpMreza mreza;
            List<ZadatakPlana> z = DveSmene(28, out w, out ljudi, out mreza);       // 14 h posle vožnje, a 10,5 h posle dolaska kući
            Assert.IsNull(new TmpPosada(w.U, mreza, ljudi, w.U.Lokomotive).Smene(1, z));
            z = DveSmene(31, out w, out ljudi, out mreza);
            Assert.IsNotNull(new TmpPosada(w.U, mreza, ljudi, w.U.Lokomotive).Smene(1, z));
        }

        // Dnevna smena 07–19: lokomotivu 100 u 18:20 preuzima noćna, pa dnevni sme da odveze još jedan voz. U 16:00 ne sme da je ostavi.
        [TestMethod]
        public void Posle_predaje_narednoj_smeni_redovni_sme_na_drugu_lokomotivu()
        {
            foreach (bool propisno in new[] { true, false })
            {
                var w = new Svet().Pruga(1, false, 20, Ruma, Beograd, Nis);
                w.Lok(100, Svet.Serija(1, false, 2000), Ruma); w.Lok(101, Svet.Serija(1, false, 2000), Beograd);
                w.Masinovodja(1, Ruma, od: -1, doH: 11); w.Masinovodja(2, Beograd, od: 11, doH: 23);
                TmpPlaner pl = w.Planer();
                p = new PlanTmp { Od = Svet.Sada, Do = Svet.Sada.AddDays(1), Lokomotive = w.U.Lokomotive };
                s = w;
                Voz(1, Ruma, Beograd, T(14), T(15)); Voz(2, Beograd, Nis, propisno ? T(18, 20) : T(16), propisno ? T(19, 20) : T(17)); Voz(3, Beograd, Nis, T(18, 30), T(19, 10));
                p.Zadaci[2].Lokomotive[0].LokomotivaID = 101;
                p.Zadaci[0].Lokomotive[0].Vozac = p.Zadaci[2].Lokomotive[0].Vozac = 1; p.Zadaci[1].Lokomotive[0].Vozac = 2;
                Assert.AreEqual(propisno, new TmpPosada(w.U, pl.Mreza, new TmpLjudi(w.U, pl.Mreza), w.U.Lokomotive).Smene(1, p.Zadaci) != null);
                Rad(1, 1, Ruma, Beograd); Rad(2, 2, Beograd, Nis); Rad(3, 1, Beograd, Nis);
                p.Osoblje[1].SmenaOd = T(19); p.Osoblje[1].SmenaDo = T(31); p.Osoblje[2].LokomotivaID = 101;
                Assert.AreEqual(!propisno, TmpProvera.Proveri(p, w.U).Any(x => x.Razlog == "prelazak redovnog"), Svet.Opis(p));
            }
        }

        [TestMethod]
        public void Prevoz_na_drugu_smenu_krece_tek_posle_odmora_u_OJ()
        {
            Svet w; TmpLjudi ljudi; TmpMreza mreza;
            List<ZadatakPlana> z = DveSmene(36, out w, out ljudi, out mreza);
            List<RadOsobe> r = TmpPrevozPlana.Masinovodje(z, w.U, ljudi);
            Assert.AreEqual(2, r.Count);
            Assert.IsTrue(r[0].Vrati.HasValue && r[0].Vrati.Value >= T(17, 25), "kući do " + r[0].Vrati);
            Assert.IsTrue(r[1].Krece >= r[0].Vrati.Value.AddHours(12) && r[1].Krece <= T(36), "kreće " + r[1].Krece + ", kući do " + r[0].Vrati);
        }

        [TestMethod]
        public void Prelaz_na_drugu_lokomotivu_u_istoj_stanici_trazi_10_minuta()
        {
            s.Lok(101, Svet.Serija(1, false, 2000), Beograd);
            p.Osoblje[1].DeSifra = 1; p.Osoblje[1].LokomotivaID = 101; p.Osoblje[1].Od = T(12, 5);
            Hvata(TmpProveraPrevoza.Kasni);
        }

        [TestMethod]
        public void Isti_covek_u_autu_i_na_lokomotivi()
        {
            p.Voznje[0].Putnici.Add(new PutnikVoznje { DeSifra = 1, Osoba = "Radnik 1", OdRB = 1, DoRB = 2 });
            Hvata(TmpProveraPrevoza.DvaMesta);
        }

        [TestMethod]
        public void Krece_iz_stanice_u_kojoj_nije() { p.Voznje.RemoveAt(0); p.Putovanja.RemoveAt(0); Hvata(TmpProveraPrevoza.DvaMesta); }

        [TestMethod]
        public void Masinovodja_bez_prevoza()
        {
            p.Voznje.RemoveAt(0);
            p.Putovanja[0].Nacin = NacinPuta.Nema; p.Putovanja[0].VoznjaRB = null;
            Hvata(TmpPrevozPlana.BezPrevoza);
        }

        [TestMethod]
        public void Bez_povratka_je_upozorenje_a_ne_krsenje()
        {
            p.Voznje.RemoveAt(2);
            p.Putovanja[2].Nacin = NacinPuta.Nema; p.Putovanja[2].VoznjaRB = null;
            Assert.AreEqual("", Krsenja());
        }

        [TestMethod]
        public void Svoj_auto_bez_povratka_po_njega()
        {
            p.Voznje[0].VoziloID = null; p.Voznje[0].VlasnikID = 2; p.Putovanja[0].Nacin = NacinPuta.Svoj;
            p.Automobili[0].StanicaID = Beograd;
            Hvata(TmpProveraPrevoza.SvojAuto);
        }

        // Ko u prethodnoj smeni nije imao povratak već ima upozorenje; gde mu je posle automobil ne zna se.
        [TestMethod]
        public void Posle_smene_bez_povratka_ne_prati_se_svoj_auto()
        {
            Voznja(null, 2, Ruma, T(40), Beograd, T(41)); Voznja(null, 2, Beograd, T(50), Ruma, T(51)); Voznja(null, 2, Ruma, T(8), Beograd, T(9));
            Hvata(TmpProveraPrevoza.SvojAuto);
            p.Putovanja.Add(new PutovanjeOsobe { DeSifra = 2, Svrha = SvrhaPuta.Povratak, Nacin = NacinPuta.Nema, OdID = Nis, DoID = Ruma, Polazak = T(18), Dolazak = T(18) });
            Assert.IsFalse(TmpProveraPrevoza.Proveri(p, s.U).Any(x => x.Razlog == TmpProveraPrevoza.SvojAuto));
        }

        [TestMethod]
        public void Iskljucen_auto_nema_voznji() { s.U.Automobili[0].Iskljucen = true; Hvata(TmpProveraPrevoza.Iskljucen); }

        [TestMethod]
        public void Putnik_na_lokomotivi_koja_tuda_ne_prolazi()
        {
            p.Voznje.RemoveAt(2);
            PutovanjeOsobe q = p.Putovanja[2];
            q.Nacin = NacinPuta.Voz; q.LokomotivaID = 100; q.VoznjaRB = null;
            Hvata(TmpProveraPrevoza.Putnik);
        }

        // Dvoje silazi u Beogradu za vreme stajanja od 5 min, a dvoje tada ulazi.
        [TestMethod]
        public void Ko_silazi_dok_drugi_ulazi_ne_broji_se_u_kabini()
        {
            for (int i = 11; i <= 14; i++) p.Putovanja.Add(new PutovanjeOsobe { DeSifra = i, Osoba = "Radnik " + i, Svrha = SvrhaPuta.Povratak, Nacin = NacinPuta.Voz, LokomotivaID = 100, OdID = i < 13 ? Ruma : Beograd, DoID = i < 13 ? Beograd : Nis, Polazak = i < 13 ? T(10) : T(12, 10), Dolazak = i < 13 ? T(12, 15) : T(15) });
            Assert.AreEqual("", Krsenja());
        }

        [TestMethod]
        public void U_kabini_najvise_dva_putnika()
        {
            for (int i = 11; i <= 13; i++) p.Putovanja.Add(new PutovanjeOsobe { DeSifra = i, Osoba = "Radnik " + i, Svrha = SvrhaPuta.Povratak, Nacin = NacinPuta.Voz, LokomotivaID = 100, OdID = Beograd, DoID = Nis, Polazak = T(12, 10), Dolazak = T(15) });
            Hvata(TmpProveraPrevoza.Putnik);
        }

        [TestMethod]
        public void Provera_celog_plana_ukljucuje_prevoz() { s.U.Automobili[0].Iskljucen = true; Assert.IsTrue(TmpProvera.Proveri(p, s.U).Any(x => x.Razlog == TmpProveraPrevoza.Iskljucen)); }
    }
}
