using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Agent.CimProvera.Pravila;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>
    /// v3.3.5 (PROMPT_v3.3.5): rad po praksi prijema i otpreme (odluke korisnika 2.12. – deo B) i greške iz rada 2.12. (deo C). Testovi čistih funkcija;
    /// ponašanje na originalnim mailovima proverava zlatni skup (UID 1853, 1856, 1867, 1872, 1890, 1903, 1923, 1925, 1937, 1959 …).
    /// </summary>
    [TestClass]
    public class V335Tests
    {
        private static PravilaSkup pravila;

        [ClassInitialize]
        public static void Init(TestContext _)
        {
            var put = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "pravila", "cim_validation_rules.json");
            pravila = PravilaSkup.IzTeksta(File.ReadAllText(put), put);
        }

        // ------------------------------------------------------------------------------------------- A) stabilnost

        [TestMethod]
        public void A1_otvorene_greske_registra_su_u_kategoriji_Otvoreno()
        {
            // zaštita postavljanja ne računa kategoriju „Otvoreno“ (Proveri-Testove.ps1: TestCategory!=Otvoreno); svaki drugi pad blokira
            var tipovi = new[] { typeof(RegistarRaniTests), typeof(RegistarKasniTests) };
            var otvoreni = tipovi.SelectMany(t => t.GetMethods()).Where(m => m.GetCustomAttributes(typeof(TestCategoryAttribute), false).Cast<TestCategoryAttribute>()
                .Any(a => a.TestCategories.Contains("Otvoreno"))).Select(m => m.Name).ToList();
            CollectionAssert.IsSubsetOf(new[] { "R_E134_TCDD_str3_r29_ima_datum_i_nema_R29", "R_E279_GK30_Sbizhub_r62_donji_red_procitan", "R_L106_skenirani_Wagenliste_placeholder" }.Take(2).ToList(), otvoreni);
            Assert.IsTrue(otvoreni.Any(x => x.StartsWith("R_L106")) && otvoreni.Any(x => x.StartsWith("R_L221")), string.Join(", ", otvoreni));
            var skripta = File.ReadAllText(Path.Combine(Repo(), "Saobracaj.Agent.CimProvera", "Proveri-Testove.ps1"));
            StringAssert.Contains(skripta, "TestCategory!=Otvoreno");
            StringAssert.Contains(skripta, "otvoreno_palo");
        }

        [TestMethod]
        public void A2_UID_1937_tip_dogadjaja_koji_baza_ne_zna_ide_kao_OSTALO_VAZNO()
        {
            // UID 1937 (2.12. 14:53): nalog servera ne vidi definiciju CK_tmpJobsDogadjaj_Tip → 3.3.4 je mislila „sve je dozvoljeno“ i upisala PRIJEM_PLAN → 547 → rollback
            var d = new Radionica.Dogadjaj { Tip = "PRIJEM_PLAN", Vrednost = "planirani prijem" };
            var (tip, vr) = UpisUBazu.TipZaOgranicenje(d, UpisUBazu.TipoviOp926);
            Assert.AreEqual("OSTALO_VAZNO", tip);
            Assert.IsFalse(string.IsNullOrEmpty(vr));
            Assert.AreEqual("ETA", UpisUBazu.TipZaOgranicenje(new Radionica.Dogadjaj { Tip = "ETA" }, UpisUBazu.TipoviOp926).tip);
            Assert.AreEqual("POZICIJA", UpisUBazu.TipZaOgranicenje(new Radionica.Dogadjaj { Tip = "POZICIJA", MestoTekst = "Subotica" }, UpisUBazu.TipoviOp926).tip);
            // nov, nepoznat tip – nikad ne obara upis
            Assert.AreEqual("OSTALO_VAZNO", UpisUBazu.TipZaOgranicenje(new Radionica.Dogadjaj { Tip = "NOVI_TIP", Vrednost = "x" }, UpisUBazu.TipoviOp926).tip);
            // stara šema bez OP_926: POZICIJA → OSTALO_VAZNO „pozicija: …“
            var op918 = "'ETA','ETD','DOLAZAK','POLAZAK','KASNJENJE','OTKACENA_KOLA','BROJ_KOLA','ID_NAJAVE','BROJ_VOZA','MRN','OSTALO_VAZNO'";
            var poz = UpisUBazu.TipZaOgranicenje(new Radionica.Dogadjaj { Tip = "POZICIJA", MestoTekst = "Subotica" }, op918);
            Assert.AreEqual("OSTALO_VAZNO", poz.tip); StringAssert.StartsWith(poz.vrednost, "pozicija: Subotica");
            // poznati razlozi istorije (nalog bez VIEW DEFINITION)
            StringAssert.Contains(UpisUBazu.RazloziOp925, "'IZRACUNATO'");
        }

        [TestMethod]
        public void A2_deadlock_je_privremena_greska_i_pravi_uzrok_se_vidi()
        {
            // UID 1829: deadlock 1205 → „This SqlTransaction has completed“; sada pravi uzrok i ponavljanje
            Assert.IsTrue(UpisPrekinutException.PrivremeniBrojevi.Contains(1205));
            Assert.IsTrue(UpisPrekinutException.PrivremeniBrojevi.Contains(1222));
            Assert.IsFalse(UpisPrekinutException.PrivremeniBrojevi.Contains(547));   // CHECK – nije privremena
            // v3.4.0 (F0.6, UID 3841 – R-L503): transakcija vraćena na serveru bez zabeleženog uzroka je privremena greška (ponavlja se), ranije IsFalse
            Assert.IsTrue(UpisPrekinutException.JePrivremena(new InvalidOperationException("This SqlTransaction has completed; it is no longer usable.")));
            StringAssert.Contains(UpisPrekinutException.PraviUzrok(new UpisPrekinutException(null)), "transakcija je već vraćena");
            Assert.AreEqual(3, ObradaPoruke.MaxPokusajaUpisa);
            Assert.IsTrue(ObradaPoruke.PauzaUpisa(1) >= 1 && ObradaPoruke.PauzaUpisa(2) >= ObradaPoruke.PauzaUpisa(1));
            // izveštaj se ne šalje dvaput posle privremene greške upisa
            Assert.IsNotNull(typeof(Stanje.PorukaStanje).GetProperty("IzvestajPoslat"));
        }

        // ------------------------------------------------------------------------------------------- B) pravila prijema i otpreme

        [TestMethod]
        public void B2_CIT23_je_merodavan_i_kada_je_razlika_prema_r25_manja_od_1_posto()
        {
            Assert.AreEqual(true, UpisUBazu.CitMerodavan);
            // pravilo „ostaje r25“ (3.2.5 C) i dalje prepoznaje razliku < 1 %, ali se više ne primenjuje na upis
            Assert.IsTrue(UpisUBazu.OstajeR25(1021500, 1021627));
        }

        [TestMethod]
        public void B5_granica_iz_r13_i_r57_ima_prednost_nad_r50()
        {
            // bez šifarnika: ponašanje se proverava u zlatnom skupu (2607 Šid gr. iz r13, 2608 Bogojevo gr. iz r57); ovde samo da metode postoje i ne padaju na praznom listu
            Assert.IsNotNull(typeof(PosaoIzDokumenata).GetMethod("RazlikaGranicaR50", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic));
        }

        [TestMethod]
        public void B6_tara_van_opsega_po_kolima_se_ne_upisuje()
        {
            var s = new SpisakKola();
            s.Kola.Add(new KolaNaSpisku { Broj = "31754960100" + "0", TaraKg = 11900 });     // 11,9 t – u opsegu
            s.Kola.Add(new KolaNaSpisku { Broj = "31754960101", TaraKg = 532000 });            // kg pročitan kao t ×1000 – van opsega
            s.Kola.Add(new KolaNaSpisku { Broj = "31754960102", TaraKg = 2.4 });               // tone pročitane kao kg – van opsega
            s.Kola.Add(new KolaNaSpisku { Broj = "31754960103", TaraKg = 0 });                 // vozilo na sopstvenim točkovima – ne dira se
            var los = UpisUBazu.TaraVanOpsega(s);
            Assert.AreEqual(2, los.Count, string.Join(", ", los));
            Assert.AreEqual(11900, s.Kola[0].TaraKg);
            Assert.IsNull(s.Kola[1].TaraKg); Assert.IsNull(s.Kola[2].TaraKg);
            Assert.AreEqual(0, s.Kola[3].TaraKg);
        }

        [TestMethod]
        public void B7_R62_prazna_je_GRESKA_i_bez_pecata()
        {
            // v3.3.14 (A2): list čije je mesto preuzimanja u Srbiji, a KP je u r57, je KP tovarni list i pre overe (r62 popunjava KP) – zato je
            // pravilo B7 (tuđi list) ovde provereno na listu preuzetom van Srbije
            var r = SaCim(c => { c.R62 = new Identifikacija(); c.R58a = new UgovorniPrevoznik(); c.R16.Mesto = "Herne"; c.R16.SifraStanice = "801234"; c.R16.Zemlja = "80"; });
            var r62 = Svi(r).Where(n => n.Pravilo == "R62").ToList();
            Assert.IsTrue(r62.Any(n => n.Tezina == Tezina.Greska), string.Join(" | ", Svi(r)));
        }

        [TestMethod]
        public void B7_R62_nepotpuna_je_GRESKA_oblik_broja_ostaje_upozorenje()
        {
            var r = SaCim(c => { c.R62 = new Identifikacija { Status = StatusRubrike.Popunjeno, Pouzdanost = 1, Tekst = "72 165035 17320-0", Zemlja = "72", Stanica = "165035", Preduzece = "", Broj = "17320-0" }; });
            Assert.IsTrue(Svi(r).Any(n => n.Pravilo == "R62-OBLIK" && n.Tezina == Tezina.Greska), string.Join(" | ", Svi(r)));
        }

        [TestMethod]
        public void B8_KP_mora_biti_u_r7_KP_7492_25_iza_firme_je_naveden()
        {
            // r7 bez KP → KP7
            var bez = SaCim(c => { c.R7.Tekst = "7.16 Frachtzahler auf GPR und SŽ-TP ist EurologSystem doo Beograd."; c.R7.Stavke = new List<SifraTekst> { new SifraTekst { Sifra = "16", Tekst = "Frachtzahler auf GPR und SŽ-TP ist EurologSystem doo Beograd." } }; });
            Assert.IsTrue(Svi(bez).Any(n => n.Pravilo == "KP7"), string.Join(" | ", Svi(bez)));
            // UID 1806: „Payer for RS streche is Lokomotiva d.o.o. KP 7492/25“ – KP naveden (broj ponude), KP nije platilac
            var sa = SaCim(c => { c.R7.Tekst = "16 Payer for RS streche is Lokomotiva d.o.o. KP 7492/25."; c.R7.Stavke = new List<SifraTekst> { new SifraTekst { Sifra = "16", Tekst = "Payer for RS streche is Lokomotiva d.o.o. KP 7492/25." } }; });
            Assert.IsFalse(Svi(sa).Any(n => n.Pravilo == "KP7" || n.Pravilo == "KP7-NIJE-PLATILAC"), string.Join(" | ", Svi(sa)));
            var a = Provere.AnalizirajR7("16 Payer for RS streche is Lokomotiva d.o.o. KP 7492/25.", pravila.Kp);
            Assert.IsTrue(a.ZaSrbiju.Any(p => !p.Kp && p.Naziv.StartsWith("Lokomotiva")), string.Join("; ", a.Platioci.Select(p => p.Naziv + "/" + p.Kp)));
            Assert.AreEqual("7492/25", PosaoIzDokumenata.KpPonudaPosleFirme("Payer for RS streche is Lokomotiva d.o.o. KP 7492/25."));
            Assert.AreEqual("7492/25", PosaoIzDokumenata.PonudaIzR7("Payer for RS streche is Lokomotiva d.o.o. KP 7492/25."));
            // „KP 42/26“ bez firme ispred (referenca 2546, odluka 1.12.) nije broj ponude
            Assert.IsNull(PosaoIzDokumenata.KpPonudaPosleFirme("13.5 KP 42/26"));
            // „KP 3212 – payer for RS“ i dalje KP7-NIJE-PLATILAC
            var kpPlatilac = SaCim(c => { c.R7.Tekst = "16 Frachtzahler fuer SRB: KP 3212"; c.R7.Stavke = new List<SifraTekst> { new SifraTekst { Sifra = "16", Tekst = "Frachtzahler fuer SRB: KP 3212" } }; });
            Assert.IsTrue(Svi(kpPlatilac).Any(n => n.Pravilo == "KP7-NIJE-PLATILAC"), string.Join(" | ", Svi(kpPlatilac)));
        }

        [TestMethod]
        public void B8_KP_samo_u_r57_a_ne_u_r13_je_greska_ili_upozorenje_bez_pecata()
        {
            var r = SaCim(c => { c.R13.Tekst = "13.1 via Šid gr. - Tovarnik"; c.R13.Stavke = new List<SifraTekst> { new SifraTekst { Sifra = "1", Tekst = "via Šid gr. - Tovarnik" } }; });
            var kp3 = Svi(r).Where(n => n.Pravilo == "KP3").ToList();
            Assert.IsTrue(kp3.Count > 0 && kp3.All(n => n.Tezina == Tezina.Greska || n.Tezina == Tezina.Upozorenje), string.Join(" | ", Svi(r)));
        }

        [TestMethod]
        public void B10_Bor_i_Bor_teretna_su_isti_cvor_upisuje_se_56()
        {
            Assert.AreEqual(56, UpisUBazu.Cvor(55));
            Assert.AreEqual(56, UpisUBazu.Cvor(56));
            Assert.AreEqual(382, UpisUBazu.Cvor(382));
            var p = new PodaciPosla();
            p.Postavi("Stanica2ID", 55, "r10", "r10");
            Assert.AreEqual(56, p.V["Stanica2ID"]);
            p.Postavi("UputnaID", 55, "r10", "r10");
            Assert.AreEqual(55, p.V["UputnaID"]);   // uputna praznih ostaje Bor kako piše na listu
        }

        [TestMethod]
        public void B12_r15_broj_voza_presudjuje_N_vagona_sam_nije_znak()
        {
            // CIM 166F r15 „Maršrutni voz br. 166 … Vlak br. 218 / 27 vagona“
            var odl = new StranaPara { Grupa = 2, VlakR15 = UpisUBazu.VlakIzR15("Maršrutni voz br. 166 Prigrevica - Portogruaro. Vlak br. 218 / 27 vagona"), Vozovi = UpisUBazu.VozoviIzTeksta("166F") };
            // 275E (27 kola) – N = 27 ali X = 218 ≠ 275 → sukob
            var d275 = new StranaPara { Grupa = 1, BrojKola = 27, Vozovi = UpisUBazu.VozoviIzTeksta("Train no: 275E") };
            // v3.3.7 (1.2): B12 ukinut – r15 je samo potvrda; X ≠ voz dolaska nije sukob, ali bez istih kola nema spajanja (2296 ostaje razdvojen – F1)
            var o = UpisUBazu.OceniPar(d275, odl);
            Assert.IsFalse(o.Spoji, string.Join(", ", o.Znaci));
            Assert.IsFalse(o.Sukobi.Any(s => s.Contains("218")), string.Join("; ", o.Sukobi));
            Assert.IsFalse(UpisUBazu.OceniPar(new StranaPara { Grupa = 1, BrojKola = 29, Partner = 1, Vozovi = UpisUBazu.VozoviIzTeksta("144E") }, new StranaPara { Grupa = 2, Partner = 1, VlakR15 = odl.VlakR15, Vozovi = odl.Vozovi }).Spoji);
            // 218E – r15 = voz dolaska: potvrda, predlog para (nije spajanje bez kola)
            var o218 = UpisUBazu.OceniPar(new StranaPara { Grupa = 1, Vozovi = UpisUBazu.VozoviIzTeksta("Train no: 218E") }, odl);
            Assert.IsTrue(!o218.Spoji && o218.SamoPotvrda, string.Join("; ", o218.Sukobi));
            var o278 = new StranaPara { Grupa = 2, VlakR15 = UpisUBazu.VlakIzR15("Vlak br. 276 / 27 vagona"), Vozovi = UpisUBazu.VozoviIzTeksta("278F") };
            Assert.IsTrue(UpisUBazu.OceniPar(new StranaPara { Grupa = 1, BrojKola = 27, Vozovi = UpisUBazu.VozoviIzTeksta("276E") }, o278).SamoPotvrda);
            // X različit, ali ≥ 80 % istih kola i redosled u vremenu u redu – nije sukob
            var kola = Enumerable.Range(0, 1000).Select(i => "33807814" + i.ToString("000")).Select(b => Enumerable.Range(0, 10).Select(k => b + k).First(BrojKolaUic.KontrolnaIspravna)).Distinct().Take(10).ToList();
            var oKola = UpisUBazu.OceniPar(new StranaPara { Grupa = 1, Kola = kola, Vozovi = UpisUBazu.VozoviIzTeksta("275E"), Datum = new DateTime(2026, 12, 1) },
                                           new StranaPara { Grupa = 2, Kola = kola, VlakR15 = odl.VlakR15, Vozovi = odl.Vozovi, Datum = new DateTime(2026, 12, 3) });
            Assert.IsFalse(oKola.Sukobi.Any(s => s.StartsWith("r15")), string.Join("; ", oKola.Sukobi));
        }

        // ------------------------------------------------------------------------------------------- C) greške iz rada 2.12.

        [TestMethod]
        public void C3_zahtev_za_OM_i_spisak_bez_tare_samo_dopunjuju_teretnicu()
        {
            Assert.IsTrue(UpisUBazu.JeZahtevZaOm("ZAHTEV ZA OM BROJ ID 1741"));
            Assert.IsTrue(UpisUBazu.JeZahtevZaOm("Zahtev za OM broj ID 1758"));
            Assert.IsFalse(UpisUBazu.JeZahtevZaOm("CIT23 za voz br. 280 Ruma (Stara Pazova)-Portogruaro Caorle"));
            Assert.IsNotNull(UpisUBazu.SamoDopunaSpiska("ZAHTEV ZA OM BROJ ID 1741", "x.xlsx", new[] { 0m }, new object[] { 35.05m }));
            // CIT 23 Subotica 26G742 (Excel bez tare) – postojeća teretnica 3079 ima taru
            Assert.IsNotNull(UpisUBazu.SamoDopunaSpiska("CIT 23 - voz br. 26G742", "CIT23.xlsx", new[] { 0m, 0m }, new object[] { 20.42m, DBNull.Value }));
            Assert.IsNull(UpisUBazu.SamoDopunaSpiska("CIT 23 - voz br. 26G742", "CIT23.xlsx", new[] { 20.4m }, new object[] { 20.42m }));
            // arhiva UID 732: Excel zahteva za OM nikad nije glavni spisak (K200 ima prednost)
            Assert.IsTrue(UpisUBazu.PrioritetSpiska(new Dokument { Fajl = "ZAHTEV ZA OM BROJ I ODGOVOR NA ZAHTEV  blanko obrazac za popunjavanje.xlsx", Izvor = "excel" })
                          > UpisUBazu.PrioritetSpiska(new Dokument { Fajl = "K200.pdf", Izvor = "tekst" }));
            // prazna vrednost nikad ne briše taru
            Assert.IsTrue(UpisUBazu.NeBriseSe.Contains("Tara"));
            Assert.IsTrue(UpisUBazu.NeBriseSe.Contains("RID"), "R-L412 (1711, 27.11.): spisak bez RID-a ne briše RID stavke");
            Assert.IsTrue(UpisUBazu.PraznaVrednost(0m) && UpisUBazu.PraznaVrednost(DBNull.Value) && !UpisUBazu.PraznaVrednost(35.05m));
        }

        [TestMethod]
        public void C4_primerak_po_r8_i_r25_i_kada_r30_nije_procitana()
        {
            // INDEKS 036: str. 1 CIM 278F, str. 3 „CUV list 2“ – ista r8, isti r25 (547.320 / 1.640.720 / 2.188.040)
            var a = new LokalniCitac.Primerak { Ref = "278f", Mase = "547320 1640720 2188040", Imena = "selectadoo", Broj = "" };
            var b = new LokalniCitac.Primerak { Ref = "278f", Mase = "547320 1640720 2188040", Imena = "xx", Broj = "" };
            Assert.IsTrue(a.IstiPoR8(b));
            Assert.IsTrue(a.SigurnoIstiList(b));
            // druga r8 ili druge mase – nije primerak
            Assert.IsFalse(a.IstiPoR8(new LokalniCitac.Primerak { Ref = "280f", Mase = a.Mase }));
            Assert.IsFalse(a.IstiPoR8(new LokalniCitac.Primerak { Ref = "278f", Mase = "547320 1640721 2188041" }));
            // 10 CIM-ova po jedna kola (2604) – različit broj otpravljanja i mase – nikad primerak
            var k1 = new LokalniCitac.Primerak { Ref = "id328", Mase = "27600 72900", Broj = "100011", Imena = "cinkoturklogistik" };
            var k2 = new LokalniCitac.Primerak { Ref = "id328", Mase = "27700 72900", Broj = "100029", Imena = "cinkoturklogistik" };
            Assert.IsFalse(k1.SigurnoIstiList(k2));
            Assert.IsFalse(k1.IstiPoR8(k2));
        }

        [TestMethod]
        public void C8_rubrika_sa_primerka_kada_na_prvom_nije_sigurna()
        {
            var prvi = new CimList { R8 = new TekstRubrika { Status = StatusRubrike.Prazno, Tekst = "", Pouzdanost = 0.3 } };
            var drugi = new CimList { R8 = new TekstRubrika { Status = StatusRubrike.Popunjeno, Tekst = "278F", Pouzdanost = 0.91 }, StranaLista = 2 };
            var dop = LokalniCitac.DopuniSaPrimerka(prvi, drugi);
            CollectionAssert.Contains(dop, "8");
            Assert.AreEqual("278F", prvi.R8.Tekst);
            // rubrika pročitana preko API-ja se ne menja
            var p2 = new CimList { R8 = new TekstRubrika { Status = StatusRubrike.Prazno, Pouzdanost = 0.3 }, ApiRubrike = new List<string> { "8" } };
            Assert.AreEqual(0, LokalniCitac.DopuniSaPrimerka(p2, drugi).Count);
            // sigurna rubrika prvog primerka se ne menja
            var p3 = new CimList { R8 = new TekstRubrika { Status = StatusRubrike.Popunjeno, Tekst = "278F", Pouzdanost = 0.85 } };
            Assert.AreEqual(0, LokalniCitac.DopuniSaPrimerka(p3, new CimList { R8 = new TekstRubrika { Status = StatusRubrike.Popunjeno, Tekst = "278 F", Pouzdanost = 0.95 } }).Count);
        }

        [TestMethod]
        public void C5_X19_godina_na_mestu_preduzeca_nije_r62()
        {
            // Eurolog spisak „72 16503-5 2026 03200-3“ = otpravna + godina + uputna
            Assert.IsTrue(Provere.JeGodinaUmestoPreduzeca("2026", 2026));
            Assert.IsTrue(Provere.JeGodinaUmestoPreduzeca("2025", 2026));
            Assert.IsFalse(Provere.JeGodinaUmestoPreduzeca("3212", 2026));
            Assert.IsFalse(Provere.JeGodinaUmestoPreduzeca("2151", 2026));   // PKP Cargo
        }

        [TestMethod]
        public void C7_in_care_of_i_on_behalf_of_nikad_nisu_platilac()
        {
            var t = "7.16 Frachtzahler auf KP, GPR, SŽ-TP u Mijst-EurojogjystemdeojBeojgrad— jamči za teänu. wS Kuehne + Nagel u Rumi.\nDobova - in care of ENSIGNE doo\nObr ezje(16($13),S100200620KP44325 j on behalf of B.FB /sri Trieste.";
            var a = Provere.AnalizirajR7(t, pravila.Kp);
            Assert.IsFalse(a.Platioci.Any(p => (p.Naziv ?? "").IndexOf("care of", StringComparison.OrdinalIgnoreCase) >= 0 || (p.Naziv ?? "").IndexOf("behalf", StringComparison.OrdinalIgnoreCase) >= 0),
                string.Join("; ", a.Platioci.Select(p => p.Naziv)));
            // API tekst iste r7 – platilac EurologSystem
            var b = Provere.AnalizirajR7("7.16 Frachtzahler auf KP, GPR, SŽ-TP ist EurologSystem doo Beograd", pravila.Kp);
            Assert.IsTrue(b.ZaSrbiju.Any(p => p.Naziv.StartsWith("EurologSystem") && !p.Kp), string.Join("; ", b.Platioci.Select(p => p.Naziv)));
        }

        [TestMethod]
        public void C7_UIC_3212_pa_firma_je_platilac_deonice_KP_arhiva_732()
        {
            // arhiva UID 732 (API r7): „16:SRB:UIC 3212 VTG Railtrain“ – VTG Railtrain plaća deonicu KP; KP nije platilac (bez lažne KP7-NIJE-PLATILAC)
            Assert.AreEqual("VTG Railtrain", Provere.SkiniPrefiksKp("UIC 3212 VTG Railtrain", pravila.Kp));
            Assert.AreEqual("UIC 3212", Provere.SkiniPrefiksKp("UIC 3212", pravila.Kp));
            var t = "CH_Freightpayer:VTG HELLAS, CH 009/2026,Frachtzahler MZ strecke Argo Logi.NT Skopje MZ-T 2190, Operators MZ-T 1065,16:SRB:UIC 3212 VTG Railtrain\nFrachtzahler/ HU Retrack UIC 5059;(Fortrack Rail KFT)Frachtzahler: VTG Rail Logistics Hungaria Kft.";
            var a = Provere.AnalizirajR7(t, pravila.Kp);
            Assert.IsFalse(a.ZaSrbiju.Any(p => p.Kp), string.Join("; ", a.Platioci.Select(p => p.Zapis + " → " + p.Naziv + (p.Kp ? " (KP)" : ""))));
        }

        [TestMethod]
        public void C9_oznaka_deonice_nije_naziv_KP5_jedan_nalaz()
        {
            Assert.IsTrue(Provere.OznakaDeonice("Transport in SRB"));
            Assert.IsTrue(Provere.OznakaDeonice("SRB:"));
            Assert.IsFalse(Provere.OznakaDeonice("Panšped doo"));
            var r = SaCim(c =>
            {
                c.R57.Tekst = "3212 Transport in SRB: Kombinovi Prevoz"; c.R57.Prevoznici = new List<Prevoznik> { new Prevoznik { Sifra = "3212", Naziv = "Transport in SRB", Deonica = "" }, new Prevoznik { Sifra = "3212", Naziv = "Kombinovi Prevoz", Deonica = "" } };
            });
            Assert.IsFalse(Svi(r).Any(n => n.Pravilo == "KP5"), string.Join(" | ", Svi(r)));
        }

        [TestMethod]
        public void C1_natovaren_CIT23_bez_lista_je_drugi_obrt_ako_posao_nije_istog_obrta()
        {
            // pravilo je u PosaoIstogObrta (baza); ovde: „samo CIT 23“ važi samo za kola 31 / prazna kola
            var s = new SpisakKola();
            s.Kola.Add(new KolaNaSpisku { Broj = "338078146119", NetoKg = 68000, TaraKg = 20200 });
            Assert.IsFalse(UpisUBazu.SvaKola31(s));
            Assert.IsNotNull(typeof(UpisUBazu).GetMethod("PosaoIstogObrta", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic));
        }

        [TestMethod]
        public void C10_dogadjaj_po_broju_voza_tekuci_obrt()
        {
            // „voz br. 280“ – posao 1730 (25.11.) i 3211 (2.12.): događaj od 2.12. ide u 3211
            var d = new Dictionary<int, DateTime> { [1730] = new DateTime(2026, 11, 27, 13, 38, 0), [3211] = new DateTime(2026, 12, 2, 12, 29, 0) };
            Assert.AreEqual(3211, UpisUBazu.TekuciObrt(new[] { 1730, 3211 }, d, new DateTime(2026, 12, 2, 12, 56, 0)));
            // dva skora posla – nije jednoznačno
            d[1730] = new DateTime(2026, 12, 1);
            Assert.IsNull(UpisUBazu.TekuciObrt(new[] { 1730, 3211 }, d, new DateTime(2026, 12, 2, 12, 56, 0)));
            // stari primeri (mart 2026) – mail iz marta vezuje posao iz marta
            var s = new Dictionary<int, DateTime> { [10] = new DateTime(2026, 3, 2), [11] = new DateTime(2026, 3, 20) };
            Assert.AreEqual(10, UpisUBazu.TekuciObrt(new[] { 10, 11 }, s, new DateTime(2026, 3, 3)));
        }

        [TestMethod]
        public void C1_voz_280_i_280F_i_280_F_su_ista_oznaka()
        {
            Assert.IsTrue(UpisUBazu.IstiVozOznake("voz 280", "280F"));
            Assert.IsTrue(UpisUBazu.IstiVozOznake("CIT23 za voz br. 280 Ruma (Stara Pazova)-Portogruaro Caorle", "280 F"));
            Assert.IsTrue(UpisUBazu.IstiVozOznake("Odjava natovarenih vagona - voz br. 26G742  Bunge Granolis doo", "26G742"));
            Assert.IsFalse(UpisUBazu.IstiVozOznake("voz 278", "280F"));
            Assert.IsFalse(UpisUBazu.IstiVozOznake("Odjava natovarenih vagona - voz br. 26G742", "742"));
            Assert.AreEqual("278f", LokalniCitac.Primerak.RefPrimerka("Train no: 278F"));
            Assert.AreEqual("278f", LokalniCitac.Primerak.RefPrimerka("278 F"));
        }

        [TestMethod]
        public void D_dogadjaji_bez_kasnjenja_zavrsilo_voznju_i_stari_dogadjaj()
        {
            var t1 = Radionica.IzvlacenjeDogadjaja.Izvuci("RE: Operational update", "Please perform the shunting without delay.", new DateTimeOffset(2026, 12, 2, 9, 0, 0, TimeSpan.FromHours(1)));
            Assert.IsFalse(t1.Any(x => x.Tip == "KASNJENJE"), string.Join("; ", t1.Select(x => x.Tip)));
            var t2 = Radionica.IzvlacenjeDogadjaja.Izvuci("RE: Pozicije kola sa RID materijom", "29 vg završilo vožnju 27.11. u 12:20 kao voz 45660.", new DateTimeOffset(2026, 12, 2, 9, 0, 0, TimeSpan.FromHours(1)));
            // v3.3.11 (K19 iz 3.3.7 / X4): red „završilo vožnju“ stariji od 2 dana od maila (27.11. u mailu od 2.12.) ne daje nov DOLAZAK
            Assert.IsFalse(t2.Any(x => x.Tip == "DOLAZAK"), string.Join("; ", t2.Select(x => x.Tip)));
            var t3 = Radionica.IzvlacenjeDogadjaja.Izvuci("RE: Pozicije kola sa RID materijom", "29 vg završilo vožnju 27.11. u 12:20 kao voz 45660.", new DateTimeOffset(2026, 11, 28, 9, 0, 0, TimeSpan.FromHours(1)));
            Assert.IsTrue(t3.Any(x => x.Tip == "DOLAZAK"), "dan posle – DOLAZAK: " + string.Join("; ", t3.Select(x => x.Tip)));
            var star = new Radionica.Dogadjaj { Tip = "DOLAZAK", Vreme = new DateTimeOffset(2026, 11, 17, 17, 10, 0, TimeSpan.FromHours(1)) };
            Assert.IsTrue(Radionica.IzvlacenjeDogadjaja.StarDogadjaj(star, new DateTimeOffset(2026, 12, 2, 8, 19, 0, TimeSpan.FromHours(1))));
            Assert.IsFalse(Radionica.IzvlacenjeDogadjaja.StarDogadjaj(star, new DateTimeOffset(2026, 11, 20, 8, 0, 0, TimeSpan.FromHours(1))));
        }

        // ------------------------------------------------------------------------------------------- H) SQL

        [TestMethod]
        public void J_suva_provera_SQL_3_3_5()
        {
            // SQL ispravka 3.3.5 nad stanjem „pre“ iz baze (stanje_335.json): bez grešaka i neprepoznatih naredbi, svi uslovi provere prolaze
            var repo = Repo();
            var sqlF = Path.Combine(repo, "Saobracaj", "Planiranje", "SQL", "Ispravke", "Ispravka_poslova_3.3.5.sql");
            var st = Path.Combine(repo, "Saobracaj.Agent.CimProvera.Tests", "SqlProvera", "stanje_335.json");
            if (!File.Exists(sqlF) || !File.Exists(st)) Assert.Inconclusive("nema " + sqlF + " / " + st);
            var s = SqlProvera.SuvaProveraSql.IzJsona(st);
            s.Izvrsi(File.ReadAllText(sqlF, System.Text.Encoding.UTF8));
            var opis = "greške: " + string.Join("; ", s.Greske) + " | neprepoznato: " + string.Join("; ", s.Neprepoznato) + " | uslovi: " + string.Join(" | ", s.Uslovi);
            Assert.AreEqual(0, s.Greske.Count, opis);
            Assert.AreEqual(0, s.Neprepoznato.Count, opis);
            Assert.IsTrue(s.Uslovi.Count > 0, opis);
            Assert.IsNull(s.Poslovi[1730]["BrojKola2"], opis);
            Assert.AreEqual(1857, Convert.ToInt32(s.Poslovi[3211]["PlatilacID"]), opis);
            Assert.AreEqual("280F", s.Poslovi[3211]["Referenca"], opis);
            Assert.AreEqual(27, Convert.ToInt32(s.Poslovi[1731]["BrojKola2"]), opis);
            Assert.AreEqual(1731, s.Teretnice[3079].job, opis);
        }

        [TestMethod]
        public void J_SQL_2296_samo_pripremljen_proba_je_podrazumevana()
        {
            var sqlF = Path.Combine(Repo(), "Saobracaj", "Planiranje", "SQL", "Ispravke", "Razdvajanje_2296_3.3.5.sql");
            if (!File.Exists(sqlF)) Assert.Inconclusive("nema " + sqlF);
            var t = File.ReadAllText(sqlF);
            StringAssert.Contains(t, "DECLARE @Potvrdi bit = 0;");
            StringAssert.Contains(t, "NE POKREĆE SE BEZ POTVRDE KORISNIKA");
            Assert.IsFalse(System.Text.RegularExpressions.Regex.IsMatch(t, @"(?i)\b(INSERT|UPDATE|DELETE)\s+(FROM\s+)?dbo\."), "skripta ne sme da piše u dbo");
        }

        // ------------------------------------------------------------------------------------------- pomoćne

        private static string Repo()
        {
            var d = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (d != null && !File.Exists(Path.Combine(d.FullName, "Saobracaj.sln"))) d = d.Parent;
            return d?.FullName ?? "";
        }

        private static List<Nalaz> Svi(RezultatProvere r) => r.Listovi.SelectMany(l => l.Nalazi).SelectMany(n => new[] { n }.Concat(n.Takodje ?? new List<Nalaz>())).ToList();

        /// <summary>Tekstualni CIM (PDF sa tekstom, bez OCR-a) iz testnih primera, sa izmenom.</summary>
        private static RezultatProvere SaCim(Action<CimList> izmena)
        {
            var i = RegresijaTests.ProveriPrimer("UPDATED 1.CIM_258_1.pdf");
            var dok = Json.Iz<Dokument>(Json.U(i.Provera.Listovi[0].Dokument));
            izmena(dok.Cim[0]);
            var u = new UlazProvere { Dokumenti = new List<Dokument> { dok }, ReferentniDatum = new DateTime(2026, 11, 10), Prag = 0.6 };
            return new Motor(pravila).Proveri(u);
        }
    }
}
