using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Pravila;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.3.11: K1 (#154 razmak tranzita), X1 (#151, #152), X2–X6, A5/A8, V, T (pragovi sigurnosti), R2 (PROMPT_v3.3.11.md).</summary>
    [TestClass]
    public partial class V3311Tests
    {
        /// <summary>T4 (UID 3291, posao 4934): „Industrijski kolosek luke Bar … MONTENEGRO“ → 27 Bar (MNE) 0,92 po pravilu tačne reči od 3 slova uz državu –
        /// sito „samo približno ime“ (0,95, B2) ga ne sme odbaciti; „GORNJI MILANOVAC“ → Milatovac (približno ime) se i dalje odbacuje.</summary>
        [TestMethod]
        public void T4_Bar_tacna_rec_uz_drzavu_prolazi_sito_priblizno_imena()
        {
            var s = new Baza.Sifarnici();
            s.Stanice.Add(new Baza.StanicaZapis { Id = 27, Opis = "Bar", Drzava = "MNE" });
            s.Stanice.Add(new Baza.StanicaZapis { Id = 225, Opis = "Niš", Drzava = "SRB" });
            s.Stanice.Add(new Baza.StanicaZapis { Id = 812, Opis = "Milatovac", Drzava = "SRB" });
            var pk = new Baza.Poklapanje(s.Pripremi());
            var st = pk.Stanica("Industrijski kolosek luke Bar BAR - MONTENEGRO - 5", zemlja: "MONTENEGRO");
            Assert.AreEqual(27, st.Id, st.ToString());
            Assert.AreEqual(Baza.Pogodak.OsnovTacnaRec, st.Osnov);
            var p = new PodaciPosla();
            Assert.AreEqual(27, PosaoIzDokumenata.BezPribliznogImena(st, "", "Uputna", "Industrijski kolosek luke Bar BAR - MONTENEGRO - 5", p).Id, string.Join(" | ", p.Interno));
            Assert.AreEqual(0, p.Interno.Count, string.Join(" | ", p.Interno));
            // približno ime (bez osnova tačne reči) – i dalje odbijeno
            var m = pk.Stanica("32300 GORNJI MILANOVAC SERBIA", zemlja: "SERBIA");
            Assert.AreNotEqual(Baza.Pogodak.OsnovTacnaRec, m.Osnov);
            Assert.IsNull(PosaoIzDokumenata.BezPribliznogImena(new Baza.Pogodak { Id = 812, Pouzdanost = 89 }, "", "Uputna", "32300 GORNJI MILANOVAC SERBIA", new PodaciPosla()).Id);
        }

        /// <summary>X2 (UID 3137 / 3366 Bulmarket PREDAVIZO .doc, srpsko-bugarski formular): natpisi na bugarskom ne smeju ostati u vrednosti
        /// („ОТПРАВНА ГАРА Povelyanovo“, „БРУТО ТОНА НА ВЛАКА 950“); težina bez „t“ i predaja „Voz će biti primljen dana: 13.12.2026. 00:40“ se čitaju.</summary>
        [TestMethod]
        public void X2_Bulmarket_najava_bugarski_natpisi()
        {
            string tekst = string.Join("\n",
                "Заявка за влак/Najava voza",
                "BROJ VOZA | НОМЕР  ВЛАК | 48008",
                "POŠILJALAC | ИЗПРАЩАЧ | AGROPOLYCHIM AD Povelyano BULGARIA",
                "OTPRAVNA STANICA | ОТПРАВНА ГАРА | PovelyanovoBULGARIA/52",
                "UPUTNA STANICA | ПОЛУЧАВАЩА ГАРА | Šabac",
                "TEŽINA VOZA | БРУТО ТОНА НА ВЛАКА | 950",
                "BROJ KOLA | БРОЙ ВАГОНИ | 12",
                "PREDVIĐENA PREDAJA DANA . U SATI | ПРЕДВИДЕНО ПРЕДАВАНЕ ДАТА | 13.12.2026",
                "1.Влака ще бъде приет на дата /Voz će biti primljen dana: 13.12.2026. 00:40");
            var opis = Citanje.NajavaVoza.Opis(tekst);
            Assert.IsFalse(System.Text.RegularExpressions.Regex.IsMatch(opis, @"\p{IsCyrillic}"), opis);
            var s = Citanje.NajavaPosla.IzOpisa(opis, "PREDAVIZO.doc");
            Assert.AreEqual("48008", s.Voz, opis);
            StringAssert.StartsWith(s.Od, "Povelyanovo", opis);
            Assert.AreEqual("Šabac", s.Do, opis);
            Assert.AreEqual(12, s.BrojKola, opis);
            Assert.AreEqual(950m, s.BrutoT, opis);
            Assert.AreEqual(new DateTime(2026, 12, 13, 0, 40, 0), s.Predaja, opis);
            Assert.IsFalse(s.PredajaBezSata, opis);
        }

        // ------------------------------------------------------------------------------------------- K1 / #154 – razmak tranzita

        [TestMethod]
        public void K1_2450_2451_razmak_418_dana_isti_mail_samo_predlog()
        {
            // 2450 (Vt 0033, dok. 08.10.2025) i 2451 (Vt 0072, dok. 30.11.2026) – oba iz istog maila 30.11.2026 (test starih primera, UID ~1698)
            var prim = new DateTime(2026, 11, 30, 10, 15, 0);
            var o = UpisUBazu.OdlukaTranzita(2450, prim, new DateTime(2025, 10, 8), 2451, prim, new DateTime(2026, 11, 30), null, null);
            Assert.IsFalse(o.spoji, "razmak 418 dana > 45 – samo predlog (odluka 12.12. 11:12; 14.12. 45 dana)");
            Assert.AreEqual(2450, o.prvi); Assert.AreEqual(2451, o.povratak);
            StringAssert.Contains(o.razlog, "418 dana");
            StringAssert.Contains(o.razlog, "45");
            StringAssert.Contains(o.napomena, "razmak 418 dana");
            StringAssert.Contains(o.napomena, "datumu dokumenta");
        }

        [TestMethod]
        public void K1_1866_3473_razmak_6_dana_spaja_uz_napomenu()
        {
            var o = UpisUBazu.OdlukaTranzita(1866, new DateTime(2026, 11, 27, 9, 0, 0), new DateTime(2026, 11, 27), 3473, new DateTime(2026, 12, 3, 14, 0, 0), new DateTime(2026, 12, 3), null, null);
            Assert.IsTrue(o.spoji); Assert.AreEqual(1866, o.prvi); Assert.AreEqual(3473, o.povratak);
            StringAssert.Contains(o.napomena, "razmak 6 dana – proveriti");
            StringAssert.Contains(o.napomena, "prijem");
        }

        [TestMethod]
        public void K1_granica_60_dana_iz_konfiguracije()
        {
            // v3.3.13 (C3, odluka 14.12.): granica 45 dana (ranije 60)
            var a = new DateTime(2026, 9, 1); var b60 = a.AddDays(45); var b61 = a.AddDays(46);
            Assert.IsTrue(UpisUBazu.OdlukaTranzita(1, a, a, 2, b60, b60, null, null).spoji, "45 dana – spaja");
            Assert.IsFalse(UpisUBazu.OdlukaTranzita(1, a, a, 2, b61, b61, null, null).spoji, "46 dana – predlog");
            var staro = PragoviSigurnosti.MaxRazmakTranzitaDana;
            try
            {
                PragoviSigurnosti.Ucitaj(new System.Collections.Specialized.NameValueCollection { { "MaxRazmakTranzitaDana", "90" } });
                Assert.AreEqual(90, PragoviSigurnosti.MaxRazmakTranzitaDana);
                Assert.IsTrue(UpisUBazu.OdlukaTranzita(1, a, a, 2, b61, b61, null, null).spoji, "granica iz konfiguracije");
            }
            finally { PragoviSigurnosti.MaxRazmakTranzitaDana = staro; }
        }

        [TestMethod]
        public void K1_prijem_i_datum_dokumenta_se_ne_slazu_predlog()
        {
            // posao 1 primljen ranije, ali njegov list je kasniji od lista posla 2 – redosled nije siguran
            var o = UpisUBazu.OdlukaTranzita(1, new DateTime(2026, 12, 1), new DateTime(2026, 12, 5), 2, new DateTime(2026, 12, 4), new DateTime(2026, 11, 28), null, null);
            Assert.IsFalse(o.spoji);
            StringAssert.Contains(o.razlog, "ne slaže");
        }

        /// <summary>
        /// code-review 3.3.11: evidencija izlaska se traži po istoj hronologiji po kojoj odluka spaja – isti datum lista, a prijem različitih dana
        /// (ranije: datum lista isti → evidencija se nije ni tražila, a odluka po prijemu je spajala).
        /// </summary>
        [TestMethod]
        public void K1_hronologija_za_evidenciju_ista_kao_za_odluku()
        {
            var h = UpisUBazu.HronologijaTranzita(new DateTime(2026, 12, 1), new DateTime(2026, 11, 30), new DateTime(2026, 12, 6), new DateTime(2026, 11, 30));
            Assert.AreEqual(new DateTime(2026, 12, 1), h.a, "različit prijem – hronologija po prijemu");
            Assert.AreEqual(new DateTime(2026, 12, 6), h.b);
            var h2 = UpisUBazu.HronologijaTranzita(new DateTime(2026, 12, 1, 8, 0, 0), new DateTime(2026, 11, 20), new DateTime(2026, 12, 1, 9, 0, 0), new DateTime(2026, 11, 25));
            Assert.AreEqual(new DateTime(2026, 11, 20), h2.a, "isti dan prijema – po datumu dokumenta");
            Assert.AreEqual(new DateTime(2026, 11, 25), h2.b);
            // evidencija izlaska (ev) mora da blokira spajanje i kada su datumi listova isti
            var o = UpisUBazu.OdlukaTranzita(1, new DateTime(2026, 12, 1), new DateTime(2026, 11, 30), 2, new DateTime(2026, 12, 6), new DateTime(2026, 11, 30), "kola su izašla 3.12. (dokument)", null);
            Assert.IsFalse(o.spoji);
        }

        /// <summary>code-review 3.3.11 (X2): težina iz opisa najave – tone sa „t“ ili bez jedinice, nikad kilogrami.</summary>
        [TestMethod]
        public void X2_tezina_najave_kg_nije_tona()
        {
            Assert.AreEqual(950m, Citanje.NajavaPosla.IzOpisa("najava voza 48008: Povelyanovo → Šabac, 12 kola, težina 950, dužina 200 m", "doc").BrutoT);
            Assert.AreEqual(156m, Citanje.NajavaPosla.IzOpisa("najava voza 48080: A → B, 5 kola, težina 156t, dužina 105 m", "doc").BrutoT);
            Assert.IsNull(Citanje.NajavaPosla.IzOpisa("najava voza 48080: A → B, 5 kola, težina 1.250.000 kg, dužina 105 m", "doc").BrutoT);
        }

        // ------------------------------------------------------------------------------------------- X1 / #151 / #152 – 4812 Lukavac#3 → Chop

        [TestMethod]
        public void X1_3180_SKM_procitan_kao_CUV_sa_robom_2836_nije_prazan()
        {
            // SKM str. 2 (UID 3180): obrazac nesigurno CUV, r21 „13 … kola tovarene sa kalcinirana soda NHM 2836“, r25 neto 688.875 kg
            var r21 = "13 kola tovarene sa kalcinirana soda NHM 2836";
            var o = PosaoIzDokumenata.PraznaKolaLista("CUV", "2836", 688875, 13, r21);
            Assert.IsFalse(o.prazna, "roba NHM 2836 i neto 688,875 t – kola nisu prazna (#151)");
            StringAssert.Contains(o.interno, "CUV");
            // samo neto (bez NHM) – takođe nisu prazna
            Assert.IsFalse(PosaoIzDokumenata.PraznaKolaLista("CUV", "", 688875, 13, "").prazna);
            // NHM 9922 – prazna; CUV bez robe i bez neta – prazna (dosadašnje ponašanje)
            Assert.IsTrue(PosaoIzDokumenata.PraznaKolaLista("CIM", "9922", null, 13, "").prazna);
            Assert.IsTrue(PosaoIzDokumenata.PraznaKolaLista("CUV", "", null, 20, "20 empty wagons").prazna);
            // Lukavac02: CUV sa OCR „neto 4,945 t“ za 26 kola (< 1 t po kolima) – neto nije smislen, kola su prazna
            Assert.IsTrue(PosaoIzDokumenata.PraznaKolaLista("CUV", "", 4945, 26, "").prazna);
            // CIM bez NHM 9922: r21 izričito „prazna“ (višejezično) – prazna; CIM sa robom – nisu
            Assert.IsTrue(PosaoIzDokumenata.PraznaKolaLista("CIM", "", null, 5, "5 leere Wagen").prazna);
            Assert.IsTrue(PosaoIzDokumenata.PraznaKolaLista("CIM", "", null, 5, "5 порожних вагонів").prazna);
            Assert.IsFalse(PosaoIzDokumenata.PraznaKolaLista("CIM", "2836", null, 5, "").prazna);
        }

        [TestMethod]
        public void X1_broj_kola_prema_zbiru_listova_voza_dva_lista_po_13()
        {
            // #152: dva lista istog voza po 13 kola, spisak 26 – nema upozorenja; jedan list 13, spisak 26 – upozorenje
            Assert.IsNull(UpisUBazu.NapomenaBrojaKola(new[] { 13, 13 }, 26));
            StringAssert.Contains(UpisUBazu.NapomenaBrojaKola(new[] { 13 }, 26), "(13)");
            StringAssert.Contains(UpisUBazu.NapomenaBrojaKola(new[] { 13, 13 }, 25), "zbir 2 lista");
            Assert.IsNull(UpisUBazu.NapomenaBrojaKola(new int[0], 26));
        }

        [TestMethod]
        public void X1_dva_lista_istog_ref_kljuca_bez_kola_sa_razlicitim_masama_su_dva_zapisa()
        {
            // UID 3180: EXA 23628 (686.370 / 302.280 / 988.650) i EXA 23629 (688.875 / 300.610 / 989.485) – r62 prazna, isti ref-ključ, kola nisu u r18
            var a = new ZapisTl { Kljuc = "ref:KP0482026|463|1413", Neto = 686370, Tara = 302280, Bruto = 988650, BrojKola = 13 };
            var b = new ZapisTl { Kljuc = "ref:KP0482026|463|1413", Neto = 688875, Tara = 300610, Bruto = 989485, BrojKola = 13 };
            Assert.AreEqual("|m:989485", UpisUBazu.DodatakKljucaDrugogLista(a, b), "različite mase – drugi list, poseban zapis (mase se sabiraju)");
            // kopija istog lista (iste mase) – isti zapis
            var c = new ZapisTl { Kljuc = a.Kljuc, Neto = 686370, Tara = 302280, Bruto = 988650, BrojKola = 13 };
            Assert.IsNull(UpisUBazu.DodatakKljucaDrugogLista(a, c));
            // bez masa – ne može se reći da je drugi list
            Assert.IsNull(UpisUBazu.DodatakKljucaDrugogLista(a, new ZapisTl { Kljuc = a.Kljuc, BrojKola = 13 }));
            // code-review 3.3.11: kopija sa pogrešno pročitanim bruto (OCR) – invarijanta ne važi ili se razlikuje samo jedna masa → isti list (mase se ne sabiraju)
            Assert.IsNull(UpisUBazu.DodatakKljucaDrugogLista(a, new ZapisTl { Kljuc = a.Kljuc, Neto = 686370, Tara = 302280, Bruto = 989650, BrojKola = 13 }));        }

        [TestMethod]
        public void K1_razmak_veci_od_granice_ne_vazi_za_par_dolazak_odlazak()
        {
            // par dolazak/odlazak (#26 ukinut 8.12.): razmak je samo napomena, nikad sukob
            var dol = new StranaPara { Id = 1, Grupa = 1, Datum = new DateTime(2026, 1, 1), Kola = new List<string> { "338746775664", "338746775698" }, BrojKola = 2 };
            var odl = new StranaPara { Id = 2, Grupa = 2, Datum = new DateTime(2026, 12, 1), Kola = new List<string> { "338746775664", "338746775698" }, BrojKola = 2 };
            var oc = UpisUBazu.OceniPar(dol, odl);
            Assert.IsFalse(oc.Sukobi.Any(s => s.Contains("razmak")), string.Join("; ", oc.Sukobi));
            Assert.IsTrue(oc.Napomene.Any(n => n.Contains("razmak 334 dana")), string.Join("; ", oc.Napomene));
        }

        /// <summary>R-L397 (zlatni skup 12.12. 14:21, voz 280 Otpravna 301 umesto 324): prvi pokušaj učitavanja šifarnika pao (SqlException – baza
        /// zauzeta), Lazy je zapamtio grešku za ceo proces i r62 iz API-ja je odbijen bez potvrde „stanica postoji“. Greška se ne sme pamtiti.</summary>
        [TestMethod]
        public void RL397_greska_ucitavanja_sifarnika_se_ne_pamti()
        {
            var t = new DateTime(2026, 12, 12, 14, 23, 31);
            var pokusaj = 0;
            var u = new UcitavanjeSaPonovom<string>(() => { pokusaj++; if (pokusaj == 1) throw new TimeoutException("baza zauzeta"); return "sifarnik"; },
                TimeSpan.FromSeconds(60), () => t);
            Assert.ThrowsException<TimeoutException>(() => u.Value);
            // u pauzi se baza ne zatrpava – nema novog pokušaja
            t = t.AddSeconds(20);
            Assert.ThrowsException<InvalidOperationException>(() => u.Value);
            Assert.AreEqual(1, u.Pokusaja);
            // posle pauze – novi pokušaj uspeva i pamti se
            t = t.AddSeconds(41);
            Assert.AreEqual("sifarnik", u.Value);
            Assert.AreEqual("sifarnik", u.Value);
            Assert.AreEqual(2, u.Pokusaja);
        }
    }
}
