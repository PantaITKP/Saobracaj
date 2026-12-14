using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Citanje;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.3.9: A (posao iz najave, N1–N6), V1/F6 (isti list po masama), B1 (#136 drugi spisak istog voza).</summary>
    public partial class V339Tests
    {
        // Excel obrazac KP → HŽ (UID 2829, „Najava voza Prigrevica - Revere.xlsx“, 9.12.) – tekst kako ga daje ExcelCitac.TekstNajave
        private const string Najava2829 =
@"Pošiljatelj / Sender: | Primatelj / Recipient:
KOMBINOVANI PREVOZ | HŽ CARGO
Broj dokumenta / Document number: xxxxxx
Datum i vrijeme / Date and time: 09.12.2026.
Predmet / Subject:
PROMJENA PODATAKA / train data change
broj vlaka / train number
sudjeljujući prijevoznici/ participating carriers | KP – HŽ – SŽ – INR
otpremni kolodvor / source station | Prigrevica
otpremna država država / source country | RS
uputni kolodvor / destination station | Revere
uputna država / destination country | IT
primatelj / recipient | PRETI MANGIMI S.R.L.
prijevozni put / route | Bogojevo/Erdut
vrsta vlaka / train type | Kompletni / Complete train
bruto težina vlaka / gross train weight (t) | 2200
dužina vlaka / train lenght (m) | 415
broj vagona / number of wagons | 28
vlasnik vagona / ownership of wagons | P
NHM / goods | 1001
predviđeni datum i vrijeme predaje / planned handover date and time | 10.12.2026. 13:00
kolodvor primopredaje / handover station | Erdut
odgovorna osoba prijevoznika / responsible person of the carrier | Jovana Zdravković
vlak će biti primljen / train will be accepted (YES or NO opcija)
datum, sat i broj vlaka / date, time and train number";

        // HŽ → KP (UID 2851, odgovor „Poggio Rusco - Zrenjanin.xlsx“): dolazak u Srbiju, odgovor sledećeg prevoznika
        private const string Najava2851 =
@"Predmet / Subject:
NAJAVA VLAKA / train announcement
otpremni kolodvor / source station | Poggio Rusco
otpremna država država / source country | IT
uputni kolodvor / destination station | Zrenjanin
uputna država / destination country | RS
prijevozni put / route | Dob./S.Marof Gr. - Erdut Gr./Bogojevo
bruto težina vlaka / gross train weight (t) | 600
broj vagona / number of wagons | 27
NHM / goods | 99220000
predviđeni datum i vrijeme predaje / planned handover date and time | 14.12.2026. 12:00
kolodvor primopredaje / handover station | Erdut GR./Bogojevo
datum, sat i broj vlaka / date, time and train number | 11.12.2026. 12:00";

        [TestMethod, TestCategory("V339")]
        public void A_N2_Excel_najava_Prigrevica_Revere_UID_2829_polja()
        {
            var s = NajavaPosla.IzTeksta(Najava2829, "Najava voza Prigrevica - Revere.xlsx");
            Assert.AreEqual("Prigrevica", s.Od);
            Assert.AreEqual("Revere", s.Do);
            Assert.AreEqual("RS", s.OdDrzava);
            Assert.AreEqual("IT", s.DoDrzava);
            Assert.AreEqual(28, s.BrojKola);
            Assert.AreEqual(2200m, s.BrutoT);
            Assert.AreEqual(415m, s.DuzinaM);
            Assert.AreEqual("1001", s.Nhm);
            Assert.AreEqual(new DateTime(2026, 12, 10, 13, 0, 0), s.Predaja);
            Assert.IsFalse(s.PredajaBezSata);
            Assert.AreEqual("Erdut", s.MestoPredaje);
            Assert.AreEqual("Bogojevo/Erdut", s.Put);
            Assert.AreEqual("PRETI MANGIMI S.R.L.", s.Primalac);
            Assert.AreEqual("", s.Voz, "prazan broj vlaka se ne izmišlja");
            Assert.IsTrue(s.Izmena, "PROMJENA PODATAKA = izmena najave");
            Assert.IsFalse(s.Otkaz);
            Assert.AreEqual("", s.OdgovorSledeceg, "prazan odgovor sledećeg prevoznika");
        }

        [TestMethod, TestCategory("V339")]
        public void A_N2_Excel_najava_dolazak_Zrenjanin_i_odgovor_sledeceg_UID_2851()
        {
            var s = NajavaPosla.IzTeksta(Najava2851, "Poggio Rusco - Zrenjanin.xlsx");
            Assert.AreEqual("Poggio Rusco", s.Od);
            Assert.AreEqual("Zrenjanin", s.Do);
            Assert.AreEqual(27, s.BrojKola);
            Assert.AreEqual("99220000", s.Nhm);
            Assert.AreEqual(new DateTime(2026, 12, 14, 12, 0, 0), s.Predaja);
            Assert.AreEqual("11.12.2026. 12:00", s.OdgovorSledeceg);
            Assert.IsFalse(s.Izmena);
            CollectionAssert.Contains(NajavaPosla.DeloviPuta(s.MestoPredaje).ToList(), "Bogojevo");
        }

        [TestMethod, TestCategory("V339")]
        public void A_N4_dva_datuma_predaje_u_celiji_vazi_poslednji_UID_2804()
        {
            var t = "predviđeni datum i vrijeme predaje / planned handover date and time | 07.12.2026. 12:00\n10.12.2026. 10:00\nkolodvor primopredaje / handover station | Erdut";
            var s = NajavaPosla.IzTeksta(t, "kašnjenje Najava voza Futog - Venezia GMI.xlsx");
            Assert.AreEqual(new DateTime(2026, 12, 10, 10, 0, 0), s.Predaja);
            Assert.AreEqual("Erdut", s.MestoPredaje);
        }

        [TestMethod, TestCategory("V339")]
        public void A_N4_otkaz_najave_HZ_i_visejezicno()
        {
            Assert.IsTrue(NajavaPosla.JeOtkaz("Kp Poggio Rusco - Vrbas u 12.00 - otkaz najave.xlsx"));
            Assert.IsTrue(NajavaPosla.JeOtkaz("Train cancellation 48080"));
            Assert.IsTrue(NajavaPosla.JeOtkaz("Zugkündigung 47112"));
            Assert.IsFalse(NajavaPosla.JeOtkaz("Najava voza Prigrevica - Revere"));
        }

        [TestMethod, TestCategory("V339")]
        public void A_N1_prepoznavanje_najave_po_naslovu_visejezicno()
        {
            Assert.IsTrue(NajavaPosla.MozdaNajava("Najava voza Prigrevica - Revere"));
            Assert.IsTrue(NajavaPosla.MozdaNajava("TRAIN ANNOUNCEMENT - 26X616 - KP/LTE - Subotica"));
            Assert.IsTrue(NajavaPosla.MozdaNajava("PRE ANNOUNCEMENT; CG058+CG059 empty back"));
            Assert.IsTrue(NajavaPosla.MozdaNajava("Aviso: 45681/05 lkw walter HER-SAD 89"));
            Assert.IsTrue(NajavaPosla.MozdaNajava("Avizare tren Curtici - Vrsac"), "rumunski");
            Assert.IsTrue(NajavaPosla.MozdaNajava("Zugankündigung Wels - Novi Sad"), "nemački");
            Assert.IsFalse(NajavaPosla.MozdaNajava("RE: Status najave"));
            Assert.IsFalse(NajavaPosla.MozdaNajava("CIM instrukcije Smederevo - Eperjeske"));
        }

        [TestMethod, TestCategory("V339")]
        public void A_N1_najava_na_engleskom_u_tekstu_maila()
        {
            var t = "Dear colleagues,\nTrain number: 47215\nStation of departure: Curtici\nStation of destination: Novi Sad\nNumber of wagons: 22\nETA: 12.12.2026 06:30\n";
            var s = NajavaPosla.IzTeksta(t, "tekst maila");
            Assert.AreEqual("47215", s.Voz);
            Assert.AreEqual("Curtici", s.Od);
            Assert.AreEqual("Novi Sad", s.Do);
            Assert.AreEqual(22, s.BrojKola);
            Assert.AreEqual(new DateTime(2026, 12, 12, 6, 30, 0), s.Predaja);
        }

        [TestMethod, TestCategory("V339")]
        public void A_N1_formular_najave_iz_opisa_dokumenta()
        {
            var s = NajavaPosla.IzOpisa("najava voza 48080: Lüleburgaz - 3510445 → Crveni Krst, 5 kola, težina 156t, dužina 105 m, ETA 15.11.2026 02:40 (ne proverava se)", "Najava.docx");
            Assert.AreEqual("48080", s.Voz);
            Assert.AreEqual("Crveni Krst", s.Do);
            Assert.AreEqual(5, s.BrojKola);
            Assert.AreEqual(156m, s.BrutoT);
            Assert.AreEqual(105m, s.DuzinaM);
            Assert.AreEqual(new DateTime(2026, 11, 15, 2, 40, 0), s.Predaja);
        }

        [TestMethod, TestCategory("V339")]
        public void A_relacija_iz_naslova_i_imena_fajla()
        {
            Assert.AreEqual(("Prigrevica", "Revere"), UpisUBazu.RelacijaIzNaslova("Najava voza Prigrevica - Revere "));
            Assert.AreEqual(("Prigrevica", "Revere"), UpisUBazu.RelacijaIzNaslova("KP  Prigrevica - Revere  13.00.xlsx"));
            Assert.AreEqual(("Vrbas", "Poggio Rusco"), UpisUBazu.RelacijaIzNaslova("Najava voza Vrbas - Poggio Rusco "));
            Assert.AreEqual(("Novo Mesto", "Novi Sad"), UpisUBazu.RelacijaIzNaslova("FW: Najava vlaka Novo Mesto – Novi Sad; ponedeljek 21.12.2026"));
            Assert.AreEqual(("Poggio Rusco", "Vrbas"), UpisUBazu.RelacijaIzNaslova("Kp Poggio Rusco - Vrbas u 12.00 - otkaz najave.xlsx"));
            Assert.AreEqual(("", ""), UpisUBazu.RelacijaIzNaslova("RE: Status najave"));
        }

        private static string Drzava(int id) => id < 1000 ? "SRB" : "IT";

        [TestMethod, TestCategory("V339")]
        public void A_N2_smer_odlazak_dolazak_tranzit_i_minimum()
        {
            var s = new StavkaNajave { Od = "Prigrevica", Do = "Revere", BrojKola = 28 };
            var o = UpisUBazu.SmerNajave(s, 276, 1400, 105, Drzava);
            Assert.AreEqual(2, o.Grupa); Assert.AreEqual(276, o.Stanica2); Assert.AreEqual(105, o.Stanica3); Assert.AreEqual("NEPOTPUN", o.Vrsta); Assert.AreEqual("", o.Zasto);
            o = UpisUBazu.SmerNajave(new StavkaNajave { Od = "Poggio Rusco", Do = "Zrenjanin", Predaja = new DateTime(2026, 12, 14) }, 1500, 88, 105, Drzava);
            Assert.AreEqual(1, o.Grupa); Assert.AreEqual(88, o.Stanica2); Assert.AreEqual(105, o.Stanica1);
            o = UpisUBazu.SmerNajave(new StavkaNajave { Od = "Carpinis", Do = "Busca", BrojKola = 28 }, 1600, 1700, 120, Drzava);
            Assert.AreEqual("TRANZIT", o.Vrsta); Assert.AreEqual(120, o.Stanica3);
            o = UpisUBazu.SmerNajave(new StavkaNajave { Od = "Carpinis", Do = "Busca", BrojKola = 28 }, 1600, 1700, null, Drzava);
            StringAssert.Contains(o.Zasto, "nema stanice ni granice u Srbiji");
            o = UpisUBazu.SmerNajave(new StavkaNajave { Od = "Prigrevica", Do = "Revere" }, 276, 1400, null, Drzava);
            StringAssert.Contains(o.Zasto, "nema datuma, broja voza ni broja kola");
        }

        [TestMethod, TestCategory("V339")]
        public void A_N3_N4_izbor_posla_najave_bez_duplikata()
        {
            var o = new UpisUBazu.OdlukaNajave { Grupa = 2, Vrsta = "NEPOTPUN", Stanica2 = 276, Otpravna = 276, Uputna = 1400 };
            var s = new StavkaNajave { Od = "Prigrevica", Do = "Revere", BrojKola = 28 };
            var d = new DateTime(2026, 12, 10, 13, 0, 0);
            Func<int?, int?> cvor = x => x;
            // nema kandidata → nov posao
            Assert.IsNull(UpisUBazu.IzaberiPosaoNajave(o, s, d, new List<UpisUBazu.KandidatNajave>(), cvor).id);
            // izmena najave: posao iz najave iste relacije, ETA ±3 dana → isti posao
            var naj = new UpisUBazu.KandidatNajave { Id = 10, IzNajave = true, Stanica2 = 276, Otpravna = 276, Uputna = 1400, Datum = d.AddHours(-2) };
            var r = UpisUBazu.IzaberiPosaoNajave(o, s, d, new[] { naj }, cvor);
            Assert.AreEqual(10, r.id); Assert.IsTrue(r.izNajave);
            // najava za voz koji već ima posao iz dokumenta (isti obrt) → bez novog posla
            var dok = new UpisUBazu.KandidatNajave { Id = 20, IzNajave = false, Stanica2 = 276, Otpravna = 276, Uputna = 1400, Datum = d.AddDays(-1), Voz = "291F" };
            r = UpisUBazu.IzaberiPosaoNajave(o, s, d, new[] { dok }, cvor);
            Assert.AreEqual(20, r.id); Assert.IsFalse(r.izNajave);
            // drugi obrt (8 dana kasnije) i druga uputna nisu kandidati
            var star = new UpisUBazu.KandidatNajave { Id = 30, IzNajave = true, Stanica2 = 276, Otpravna = 276, Uputna = 1400, Datum = d.AddDays(-8) };
            var drugaUp = new UpisUBazu.KandidatNajave { Id = 31, IzNajave = true, Stanica2 = 276, Otpravna = 276, Uputna = 1401, Datum = d };
            Assert.IsNull(UpisUBazu.IzaberiPosaoNajave(o, s, d, new[] { star, drugaUp }, cvor).id);
            // ista nit maila ima prednost
            var nit = new UpisUBazu.KandidatNajave { Id = 40, IzNajave = true, Prepiska = true, Stanica2 = 276, Otpravna = 276, Uputna = 1400, Datum = d.AddDays(-10) };
            Assert.AreEqual(40, UpisUBazu.IzaberiPosaoNajave(o, s, d, new[] { naj, nit }, cvor).id);
            // dva posla iz najave → bez izbora (INTERNO)
            var naj2 = new UpisUBazu.KandidatNajave { Id = 11, IzNajave = true, Stanica2 = 276, Otpravna = 276, Uputna = 1400, Datum = d };
            r = UpisUBazu.IzaberiPosaoNajave(o, s, d, new[] { naj, naj2 }, cvor);
            Assert.IsNull(r.id); StringAssert.Contains(r.opis, "više poslova");
            // drugi broj voza nije isti posao
            var drugiVoz = new UpisUBazu.KandidatNajave { Id = 50, IzNajave = true, Stanica2 = 276, Otpravna = 276, Uputna = 1400, Datum = d, Voz = "288" };
            Assert.IsNull(UpisUBazu.IzaberiPosaoNajave(o, new StavkaNajave { Voz = "279", BrojKola = 28 }, d, new[] { drugiVoz }, cvor).id);
        }

        [TestMethod, TestCategory("V339")]
        public void A_N4_izmena_najave_HZ_bez_reci_najava_UID_2915_je_obrazac_najave()
        {
            Assert.IsTrue(UpisUBazu.ObrazacNajave(Najava2829), "PROMJENA PODATAKA / train data change + natpisi stanica");
            Assert.IsTrue(UpisUBazu.ObrazacNajave(Najava2851));
            Assert.IsFalse(UpisUBazu.ObrazacNajave("CIT 23 | Wagon | Tara\n1 | 338407643380 | 23500"));
        }

        [TestMethod, TestCategory("V339")]
        public void A_nedeljni_plan_se_prepoznaje_i_ne_otvara_poslove()
        {
            Assert.IsTrue(UpisUBazu.NedeljniPlan("UPDATE WEEK 51-53 - PLAN - LKW Walter Novi Sad - Herne"));
            Assert.IsTrue(UpisUBazu.NedeljniPlan("UPDATE WEEK 49-50"));
            Assert.IsFalse(UpisUBazu.NedeljniPlan("Najava voza Prigrevica - Revere"));
        }

        // ------------------------------------------------------------------------------------------- V1 / F6: isti list po masama (voz 291)

        private static ZapisTl Z291(string kljuc, string r8) => new ZapisTl { Kljuc = kljuc, Obrazac = "CIM", Nhm4 = "1001", BrojKola = 0, Neto = 1660.803, Tara = 570.280, Bruto = 2231.083, Ref = r8, Smer = 2, VrstaLista = "ODLAZAK" };

        [TestMethod, TestCategory("V339")]
        public void V1_F6_voz_291_sken_sa_r8_7_i_CIM_291F_su_isti_list_po_masama()
        {
            var a = Z291("ref:7|276|400", "7"); var b = Z291("ref:291F|276|400", "291F");
            Assert.IsTrue(UpisUBazu.IstiListPoMasama(a, b));
            // drugi neto – drugi list
            var c = Z291("ref:291F|276|400", "291F"); c.Neto = 1640.1; c.Bruto = 2210.38;
            Assert.IsFalse(UpisUBazu.IstiListPoMasama(a, c));
            // prazna kola se ovako ne porede (isti prazan sastav u više obrta)
            var p1 = Z291("ref:280E|1|2", "280E"); p1.Prazna = true; var p2 = Z291("ref:280E|1|2", "280E"); p2.Prazna = true;
            Assert.IsFalse(UpisUBazu.IstiListPoMasama(p1, p2));
            // drugi datum – drugi list
            var d1 = Z291("ref:7|276|400", "7"); d1.Datum = "2026-12-03"; var d2 = Z291("ref:291F|276|400", "291F"); d2.Datum = "2026-12-10";
            Assert.IsFalse(UpisUBazu.IstiListPoMasama(d1, d2));
            // dva lista sa pouzdanom r62 se ne spajaju po masama
            Assert.IsFalse(UpisUBazu.IstiListPoMasama(Z291("r62:72-27601-1", ""), Z291("r62:72-27601-2", "")));
        }

        [TestMethod, TestCategory("V339")]
        public void V15_UID_3041_CUV_dva_prazna_kola_Sl_Brod_i_CIM_voza_291_Revere_nisu_isti_voz()
        {
            var cuv = List("r62:72-255026-3212-176701", 276, 2, otp: 276, up: 979, brojKola: 2, obrazac: "CUV", prazna: true);
            var cim = List("ref:291F|276|400", 276, 2, otp: 276, up: 400, brojKola: 28, nhm4: "1001", brojVoza: "291F");
            Assert.IsTrue(UpisUBazu.PrazanIPunDrugaRelacija(cuv, cim));
            var vozovi = UpisUBazu.Vozovi(new List<ListPosla> { cim, cuv });
            Assert.AreEqual(2, vozovi.Count, "prazan CUV za Sl. Brod i pun CIM za Revere – dva voza");
            // GG058 / GG059: oba prazna, različita uputna – i dalje jedan voz (pravilo #72)
            var g58 = List("r62:73-1-2-000058", 11, 2, otp: 11, up: 1801, brojKola: 15, obrazac: "CIM", prazna: true, brojVoza: "46960");
            var g59 = List("r62:73-1-2-000059", 11, 2, otp: 11, up: 1802, brojKola: 15, obrazac: "CIM", prazna: true, brojVoza: "46960");
            Assert.IsFalse(UpisUBazu.PrazanIPunDrugaRelacija(g58, g59));
        }

        // ------------------------------------------------------------------------------------------- B1 (#136): drugi spisak istog voza

        [TestMethod, TestCategory("V339")]
        public void B1_136_GG058_i_GG059_drugi_spisak_istog_voza_dopunjuje_jednu_teretnicu()
        {
            var t = Enumerable.Range(0, 15).Select(i => "3384" + i.ToString("D8")).ToList();
            var sp = Enumerable.Range(100, 15).Select(i => "3384" + i.ToString("D8")).ToList();
            StringAssert.Contains(UpisUBazu.OdlukaDrugogSpiska(t, sp, 30, false), "pravilo #136");
            // ista kola – nova verzija spiska, ne drugi deo
            Assert.IsNull(UpisUBazu.OdlukaDrugogSpiska(t, t.Take(10).ToList(), 30, false));
            // zbir veći od broja kola grupe – nije deo istog voza
            Assert.IsNull(UpisUBazu.OdlukaDrugogSpiska(t, sp, 20, false));
            // broj kola grupe nepoznat – konzervativno ne
            Assert.IsNull(UpisUBazu.OdlukaDrugogSpiska(t, sp, null, false));
            // početna teretnica iz r18/r21 se menja spiskom (B1 3.3.8), ne dopunjuje
            Assert.IsNull(UpisUBazu.OdlukaDrugogSpiska(t, sp, 30, true));
        }

        [TestMethod, TestCategory("V339")]
        public void B2_1933_UID_2968_prazan_spisak_24_kola_ide_u_grupu_2_a_ne_u_grupu_1()
        {
            // grupa 1: natovaren dolazak 24 kola (tara 600 t); grupa 2: CUV 24 prazna kola, tara 829,85 t (UID 2652)
            var g1 = new List<ZapisTl> { new ZapisTl { Kljuc = "r62:x", BrojKola = 24, Tara = 600000, Neto = 1500000, Bruto = 2100000, Smer = 1 } };
            var g2 = new List<ZapisTl> { new ZapisTl { Kljuc = "r62:y", BrojKola = 24, Tara = 829850, Neto = 0, Bruto = 829850, Prazna = true, Smer = 2 } };
            Assert.AreEqual(2, UpisUBazu.GrupaSpiskaPoZnacima(g1, g2, 24, 829850, true));
            // ništa ne odgovara tačno jednoj grupi – 0 (teretnica bez grupe + INTERNO), nikad grupa 1 po podrazumevanju
            var h1 = new List<ZapisTl> { new ZapisTl { BrojKola = 20, Tara = 500000 } };
            var h2 = new List<ZapisTl> { new ZapisTl { BrojKola = 20, Tara = 500000 } };
            Assert.AreEqual(0, UpisUBazu.GrupaSpiskaPoZnacima(h1, h2, 24, 829850, false));
            Assert.AreEqual(0, UpisUBazu.GrupaSpiskaPoZnacima(h1, h2, 20, 500000, false), "obe grupe iste – nije određeno");
        }

        [TestMethod, TestCategory("V339")]
        public void B4_UID_2955_nespojen_par_bez_izmena_ne_salje_azuriran_posao()
        {
            var iu = new IshodUpisa { IzmenjenihPoslova = 1, Interno = { "Par poslova 3703 + 2610 nije spojen – ista Stanica2, ali kola se ne slažu (0/21 kola) (Stanica2 Šid)." } };
            Assert.IsTrue(ObradaPoruke.NovBezIzmena(iu), "0 izmena + samo nespojen par – ne šalje se");
            Assert.IsTrue(ObradaPoruke.PorukaNespojenogPara(iu.Interno[0]));
            Assert.IsFalse(ObradaPoruke.BitnoInterno(iu.Interno[0]));
            Assert.IsTrue(ObradaPoruke.BitnoInterno(UpisUBazu.PorukaTranzitPar(3748, 3747, 100)), "predlog para tranzita ostaje bitan (otvorena odluka)");
            iu.Promene.Add("posao 3703: Neto2 1 → 2");
            Assert.IsFalse(ObradaPoruke.NovBezIzmena(iu), "sa izmenom se šalje");
        }

        // ------------------------------------------------------------------------------------------- V2: r62 po kolima → Dokument; V3: RID na stavkama

        [TestMethod, TestCategory("V339")]
        public void V2_4048_cetiri_CIM_a_broj_otpravljanja_po_kolima()
        {
            var z = new[]
            {
                new ZapisTl { Kljuc = "r62:55-176990-5059-091201", Kola = { "378078680196" } },
                new ZapisTl { Kljuc = "r62:55-176990-5059-091202", Kola = { "378078677135" } },
                new ZapisTl { Kljuc = "r62:55-176990-5059-091203", Kola = { "378078677234" } },
                new ZapisTl { Kljuc = "r62:55-176990-5059-091204", Kola = { "378078677259" } },
                new ZapisTl { Kljuc = "ref:291F|276|400", Kola = { "318078000001" } },   // bez pouzdane r62 – ne upisuje se
            };
            var d = UpisUBazu.DokumentiPoKolima(z).ToDictionary(x => x.kola, x => x.broj);
            Assert.AreEqual(4, d.Count);
            Assert.AreEqual("091201", d["378078680196"]);
            Assert.AreEqual("091204", d["378078677259"]);
            // ista kola na dva lista – ne zna se koji broj
            var dv = UpisUBazu.DokumentiPoKolima(new[] { new ZapisTl { Kljuc = "r62:55-1-2-000001", Kola = { "K1" } }, new ZapisTl { Kljuc = "r62:55-1-2-000002", Kola = { "K1" } } });
            Assert.AreEqual(0, dv.Count);
        }

        [TestMethod, TestCategory("V339")]
        public void V3_RID_na_stavkama_po_listu_i_za_celu_grupu()
        {
            var z = new List<ZapisTl>
            {
                new ZapisTl { Kljuc = "r62:a", Rid = "X886/1831", Nhm4 = "2815", Smer = 1, Kola = { "378078680196" } },
                new ZapisTl { Kljuc = "r62:b", Rid = "X886/1831", Nhm4 = "2815", Smer = 1, Kola = { "378078677135" } },
            };
            Assert.AreEqual(2, UpisUBazu.RidPoKolima(z).Count);
            Assert.AreEqual("X886/1831", UpisUBazu.RidCeleGrupe(z, "X886/1831"));
            // 3698: jedan RID grupe (85/2031), listovi bez RID-a, jedan NHM → sva kola
            var z2 = new List<ZapisTl> { new ZapisTl { Kljuc = "r62:c", Nhm4 = "3102", Smer = 1 } };
            Assert.AreEqual("85/2031", UpisUBazu.RidCeleGrupe(z2, "85/2031"));
            // dva NHM-a u grupi – RID grupe se ne širi na sva kola
            z2.Add(new ZapisTl { Kljuc = "r62:d", Nhm4 = "1001", Smer = 1 });
            Assert.IsNull(UpisUBazu.RidCeleGrupe(z2, "85/2031"));
            // list sa drugim RID-om – ne
            Assert.IsNull(UpisUBazu.RidCeleGrupe(new[] { new ZapisTl { Rid = "80/1824", Nhm4 = "2815" } }, "X886/1831"));
            Assert.IsNull(UpisUBazu.RidCeleGrupe(z, ""));
        }

        [TestMethod, TestCategory("V339")]
        public void V14_UID_3102_CIT23_KP_tara_u_tonama_23_3_po_kolima()
        {
            var t = "Spisak kola Prilog - Anlage 4 GLV - TC 23 GTM - CIT\nKola br. - Wagen Nr. Roba NHM Masa Tara kola Eigenmasse des Wagens (Tara) Bruto masa\n"
                  + "1 37805946192-1 9922 23,3\n2 37805931175-3 9922 23,3\n3 37805931042-5 9922 23,3\n4 37805931192-8 9922 23,3\nUkupno 0,00 93,20 0,00\n";
            var r = TabelaKola.Procitaj(t);
            Assert.AreEqual(4, r.Kola.Count);
            Assert.IsTrue(r.Kola.All(k => k.TaraKg == 23300 && k.Prazna && !k.NetoKg.HasValue && !k.BrutoKg.HasValue), "samo tara i prazna – neto 0 / bruto = tara daje spisak praznih kola (R-L381, UID 1778)");
            Assert.AreEqual(93200, r.UkupnoTara);
            Assert.IsTrue(r.Zatvorena);
            // bez kolone tare u zaglavlju – vrednosti 8–45 nisu tara
            var bez = TabelaKola.Procitaj(t.Replace("Tara kola Eigenmasse des Wagens (Tara)", "Primedba"));
            Assert.IsTrue(bez.Kola.All(k => !k.TaraKg.HasValue));
        }

        [TestMethod, TestCategory("V339")]
        public void R_L377_tara_u_tonama_bez_reda_zbira_ne_zatvara_tabelu_GG054_947()
        {
            // zlatni skup 11.12. (947 GG054): OCR je pročitao 13 od 15 kola sa tarom u tonama – bez potvrde reda zbira tabela nije zatvorena (ide na API)
            var t = "Spisak kola\nKola br. Roba NHM Tara kola\n1 37805946192-1 9922 23,3\n2 37805931175-3 9922 23,3\n3 37805931042-5 9922 23,3\n4 37805931192-8 9922 23,3\n";
            var r = TabelaKola.Procitaj(t);
            Assert.AreEqual(4, r.Kola.Count);
            Assert.IsTrue(r.Kola.All(k => k.TaraKg == 23300));
            Assert.IsFalse(r.Zatvorena, "tara u tonama bez reda zbira – nepotpuno, API");
            // red zbira se ne slaže (kola nedostaju) – ne zatvara
            var r2 = TabelaKola.Procitaj(t + "Ukupno 0,00 140,00 0,00\n");
            Assert.IsFalse(r2.Zatvorena);
        }

        [TestMethod, TestCategory("V339")]
        public void R_L378_natovaren_spisak_u_tonama_nije_spisak_praznih_kola_UID_1766()
        {
            // zlatni skup 11.12. (1764+1766, „2.TRAIN CAPACITY-1.xlsx“): neto 84,21 i tara 34,8 u tonama – tara nije jedina vrednost reda, kola nisu prazna
            var t = "Spisak kola\nKola br. Neto Tara\n1 37805946192-1 84,21 34,8\n2 37805931175-3 84,21 34,9\n3 37805931042-5 84,7 34,75\nUkupno 253,12 104,45\n";
            var r = TabelaKola.Procitaj(t);
            Assert.IsFalse(r.Kola.Any(k => k.Prazna), "natovarena kola ne smeju postati prazna sa tarom iz kolone neta/tare");
        }

        [TestMethod, TestCategory("V339")]
        public void R_L382_tabela_kola_ne_gubi_NHM_9922_spisak_praznih_ostaje_grupa_2_UID_1778()
        {
            // zlatni skup 11.12. (1772+1778): tabela sa tarom u tonama zamenila je kola spiska bez NHM – VRNP 7019 natovarenog posla, „isti spisak“ zamenio teretnicu grupe 1
            var kod = System.IO.File.ReadAllText(System.IO.Path.Combine(KorenRepoa(), "Saobracaj.Agent.CimProvera.Jezgro", "Citanje", "LokalniCitac.cs"));
            StringAssert.Contains(kod, "if (tk.Nhm.Length == 0) tk.Nhm = rk.Nhm;");
            Assert.IsTrue(int.Parse(LokalniCitac.VerzijaCitaca.Substring(1)) >= 48, "promena čitanja traži novu verziju čitača (keš priloga) – najmanje L48, sada " + LokalniCitac.VerzijaCitaca);
            // prazna kola sa NHM 9922 – VRNP 9922, ne NHM natovarenog posla
            var s = new Model.SpisakKola();
            s.Kola.Add(new Model.KolaNaSpisku { Broj = "317927722221", Nhm = "9922", Prazna = true, TaraKg = 26300 });
            Assert.AreEqual("9922", UpisUBazu.Stavke(s, "7019")[0].Vrnp);
        }

        [TestMethod, TestCategory("V339")]
        public void R_L380_teretnica_bez_stavki_nije_stara_verzija_po_kljucu_GG058()
        {
            // zlatni skup 11.12.: teretnica 4649 (voz:46960) ispražnjena spajanjem dva spiska (#136) bila je „stara verzija“ spiska GG058 – GG058 i GG059 dva posla
            var kod = System.IO.File.ReadAllText(System.IO.Path.Combine(KorenRepoa(), "Saobracaj.Agent.CimProvera.Jezgro", "Baza", "UpisUBazu.cs"));
            StringAssert.Contains(kod, "AND EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke s0 WHERE s0.BrojTeretnice = t0.ID) ORDER BY ID DESC");
        }

        [TestMethod, TestCategory("V339")]
        public void R_L379_kljuc_po_broju_voza_284F_nesiguran_razmak_nije_drugi_obrt_UID_1617()
        {
            // zlatni skup 11.12. (1617 284F + 2169…2212): ključ ref:284F|231|480, razmak 4 dana (nesigurno, P20) – isti posao kao u 3.3.6 K8;
            // voz 291 (04.12. / 10.12., 6 dana) ostaje drugi obrt
            var kod = System.IO.File.ReadAllText(System.IO.Path.Combine(KorenRepoa(), "Saobracaj.Agent.CimProvera.Jezgro", "Baza", "UpisVoza.cs"));
            StringAssert.Contains(kod, "!JakaVeza(veza) && !noviPosloviMaila.Contains(id.Value) && DrugiObrt(");
            StringAssert.Contains(kod, "&& !(veza.StartsWith(\"ključ ref:\", StringComparison.Ordinal) && drugiObrt.Contains(\"nesigurno\"))");
            Assert.AreEqual(3, UpisUBazu.ObrtIstiDana);
            Assert.AreEqual(4, UpisUBazu.ObrtDrugiDana);
        }

        [TestMethod, TestCategory("V339")]
        public void V13_UID_3090_AM03_LOADING_INSTRUCTIONS_je_najava_ne_tovarni_list()
        {
            Assert.IsTrue(NajavaPosla.JeInstrukcijaZaUtovar("AM03 LOADING INSTRUCTIONS"));
            Assert.IsTrue(NajavaPosla.JeInstrukcijaZaUtovar("Verladeanweisung Zug 12"));
            Assert.IsTrue(NajavaPosla.JeInstrukcijaZaUtovar("istruzioni di carico treno"));
            Assert.IsTrue(NajavaPosla.JeInstrukcijaZaUtovar("Instrucțiuni de încărcare"));
            Assert.IsFalse(NajavaPosla.JeInstrukcijaZaUtovar("Najava voza Prigrevica - Revere"));
            Assert.IsFalse(NajavaPosla.MozdaNajava("AM03 LOADING INSTRUCTIONS"), "instrukcija nije „najava“ po naslovu – posebna grana (V13)");
            var telo = "Dears,\n\nPlease be advise about loading specification:\n\nbuyer: Konzul d.o.o.;\nseller: AMEROPA IT;\ngoods: wheat;\nloading date: 17/12;\nloading station: Sid;\n"
                     + "wagons: 26 SZ RIV - high capacity (max. 90 brutto class D);\nnet weight: 1705 tons;\nmax. gross weight: 2240 tons;\n\nWagonlist will follow soon.";
            var s = NajavaPosla.IzTeksta(telo, "instrukcija za utovar (tekst maila)", 2026);
            Assert.AreEqual("Sid", s.Od);
            Assert.AreEqual(26, s.BrojKola);
            Assert.AreEqual(2240m, s.BrutoT);
            Assert.AreEqual(new DateTime(2026, 12, 17), s.Predaja);
            Assert.IsTrue(s.PredajaBezSata && s.DatumUtovara);
            // Šid u Srbiji, bez uputne → odlazak (grupa 2), Stanica2 = Šid
            var o = UpisUBazu.SmerNajave(s, 600, null, null, id => id == 600 ? "SRB" : "HR");
            Assert.AreEqual("", o.Zasto);
            Assert.AreEqual(2, o.Grupa);
            Assert.AreEqual(600, o.Stanica2);
        }

        [TestMethod, TestCategory("V339")]
        public void V5_GG058_GG059_dva_CUV_bez_broja_voza_spisak_voza_46960_jedan_voz()
        {
            // UID 10.12. 08:00 „Aviso za Hellas Shuttle GG0058+GG059“: dva CUV-a praznih cisterni (Thriassio / Sindos → Kazincbarcika), r62 nečitljiva,
            // kola samo na CIT 23 (str. 2 istog PDF-a); Excel spiskovi iz dosijea nose voz 46960
            var g58 = List("sadrzaj:gg058", null, 1, otp: 1048, up: 412, brojKola: 15, obrazac: "CUV", prazna: true);
            var g59 = List("sadrzaj:gg059", null, 1, otp: 1051, up: 412, brojKola: 15, obrazac: "CUV", prazna: true);
            g58.P.V["Stanica1ID"] = 274; g58.P.V["Stanica3ID"] = 329; g59.P.V["Stanica1ID"] = 274; g59.P.V["Stanica3ID"] = 329;
            g58.Fajl = @"C:\x\cit23&cim1 gg58.pdf"; g59.Fajl = @"C:\x\cit23&cim1 gg59.pdf";
            Assert.AreEqual(2, UpisUBazu.Vozovi(new List<ListPosla> { g58, g59 }).Count, "bez broja voza – dva CUV-a ostaju dva voza (Srem ex256 / 263E)");
            List<string> K(int od) => Enumerable.Range(od, 15).Select(i => "3380" + i.ToString("00000000")).ToList();
            var spiskovi = new List<(string, List<string>, string)>
            {
                (@"C:\x\cit23&cim1 gg58.pdf", K(100), ""), (@"C:\x\cit23&cim1 gg59.pdf", K(200), ""),
                (@"C:\x\GG058_empty.xls", K(100), "46960"), (@"C:\x\GG059empty.xls", K(200), "46960"),
            };
            UpisUBazu.BrojVozaSaSpiska(new List<ListPosla> { g58, g59 }, spiskovi);
            Assert.AreEqual("46960", g58.P.BrojVoza);
            Assert.AreEqual("46960", g59.P.BrojVoza);
            Assert.AreEqual(1, UpisUBazu.Vozovi(new List<ListPosla> { g58, g59 }).Count, "isti voz 46960 – jedan posao (#141)");
            // ista kola na spiskovima dva različita voza → broj voza se ne dodeljuje
            var g60 = List("sadrzaj:gg060", null, 1, otp: 1048, up: 412, brojKola: 15, obrazac: "CUV", prazna: true);
            g60.Fajl = @"C:\x\gg60.pdf";
            UpisUBazu.BrojVozaSaSpiska(new List<ListPosla> { g60 }, new List<(string, List<string>, string)> { (g60.Fajl, K(300), ""), ("a.xls", K(300), "46960"), ("b.xls", K(300), "46962") });
            Assert.AreEqual("", g60.P.BrojVoza);
        }
    }
}
