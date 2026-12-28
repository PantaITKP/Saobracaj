using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Agent.CimProvera.Pravila;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>
    /// Rules engine nad ručno napravljenim podacima: polazni CIM je ispravan (nijedno pravilo se ne javlja), a svaki test
    /// kvari jednu stvar i proverava da se javi tačno očekivano pravilo. Za svako implementirano pravilo postoji prolaz
    /// (Ispravan_list_nema_nalaza + Prolaz_*) i pad (Pad_*).
    /// </summary>
    [TestClass]
    public partial class MotorTests
    {
        private static PravilaSkup pravila;
        private static readonly DateTime Danas = new DateTime(2026, 11, 10);

        [ClassInitialize]
        public static void Init(TestContext _)
        {
            var put = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "pravila", "cim_validation_rules.json");
            pravila = PravilaSkup.IzTeksta(File.ReadAllText(put), put);
        }

        // ------------------------------------------------------------------------------------------- scenario

        internal sealed class Scenario
        {
            public CimList C = IspravanCim();
            public List<Dokument> Ostali = new List<Dokument>();
            public string Rezim = "kp";
            public bool Interni;
            public DateTime Datum = Danas;
            public string IzvorCim = "tekst";
            public string Fajl = "cim.pdf";
        }

        private static T F<T>(T r, string tekst = null) where T : Rubrika
        {
            r.Status = StatusRubrike.Popunjeno;
            r.Pouzdanost = 0.95;
            r.Tekst = tekst ?? (string.IsNullOrEmpty(r.Tekst) ? "x" : r.Tekst);
            return r;
        }

        internal static CimList IspravanCim()
        {
            var c = new CimList { Obrazac = "CIM", JeziciPopunjavanja = { "sr", "en" } };
            c.R1 = F(new Strana { Naziv = "Pošiljalac d.o.o.", Adresa = "Ulica 1, 18000 Niš", SifraZemlje = "RS", Potpis = true, Telefon = "+381 18 123456" });
            c.R4 = F(new Strana { Naziv = "Primalac AD", Adresa = "Ulica 2, 1000 Sofija", SifraZemlje = "BG", Email = "a@b.bg" });
            c.R7 = F(new ListaRubrika { Stavke = { new SifraTekst { Sifra = "16", Tekst = "Platilac za deonicu SRB: Lokomotiva d.o.o. Ponuda KP br. 15/26" } } }, "16 Platilac za deonicu SRB: Lokomotiva d.o.o.; Ponuda KP br. 15/26");
            c.R8 = F(new TekstRubrika(), "004NISBAR26");
            c.R10 = F(new MestoIsporuke { Stanica = "Dimitrovgrad gr.", SifraStanice = "721234", Zemlja = "72" });
            c.R12 = F(new TekstRubrika(), "721234");
            c.R13 = F(new ListaRubrika { Stavke = { new SifraTekst { Sifra = "3", Tekst = "KP - Kombinovani prevoz d.o.o., UIC 3212, Niš - Dimitrovgrad gr., 1" } } });
            c.R14 = F(new TekstRubrika(), "1 12345");
            c.R16 = F(new Preuzimanje { Mesto = "Niš", SifraStanice = "723456", Zemlja = "72", Datum = "2026-11-05", Cas = "14" });
            c.R18 = F(new ListaRubrika { Stavke = { new SifraTekst { Tekst = "31 78 6656 001-5" } } });
            c.R20 = F(new TekstRubrika(), "DAP Dimitrovgrad");
            c.R21 = F(new NaznacenjeRobe { OpisRobe = "Ugalj", Plombe = true });
            c.R24 = F(new ListaRubrika { Stavke = { new SifraTekst { Sifra = "270111" } } });
            c.R25 = F(new Masa { Pojedinacne = { "60000" }, Ukupno = "60000" });
            c.R29 = F(new MestoDatum { Mesto = "Niš", Datum = "2026-11-05" });
            c.R30 = F(new OznakaDokumenta { Cim = true });
            c.R49 = F(new TekstRubrika(), "12");
            c.R50 = F(new TekstRubrika(), "723456 - 721234");
            c.R57 = F(new PrevozniciRubrika { Prevoznici = { new Prevoznik { Sifra = "3212", Naziv = "KP - Kombinovani prevoz d.o.o., UIC 3212", Deonica = "723456 - 721234", StatusPrevoznika = "1" } } });
            c.R58a = F(new UgovorniPrevoznik { Sifra = "3212", Naziv = "Kombinovani prevoz d.o.o.", Adresa = "Beograd", Potpis = true }, "3212 Kombinovani prevoz d.o.o., UIC 3212, Beograd");
            c.R62 = F(new Identifikacija { Zemlja = "72", Stanica = "723456", Preduzece = "3212", Broj = "12345-6" });
            return c;
        }

        internal static RezultatProvere Proveri(Scenario s)
        {
            var u = new UlazProvere
            {
                Dokumenti = new List<Dokument> { new Dokument { Tip = TipDokumenta.Cim, Fajl = s.Fajl, Izvor = s.IzvorCim, Strane = { 1 }, Cim = { s.C } } }.Concat(s.Ostali).ToList(),
                RezimKp = s.Rezim, InterniPosiljalac = s.Interni, ReferentniDatum = s.Datum, Prag = 0.7,
            };
            return new Motor(pravila).Proveri(u);
        }

        internal static IEnumerable<Nalaz> Svi(RezultatProvere r) => r.Listovi.SelectMany(l => l.Nalazi.Concat(l.Nalazi.SelectMany(n => n.Takodje)));
        private static bool Ima(RezultatProvere r, string id) => Svi(r).Any(n => n.Pravilo == id);
        private static Nalaz Prvi(RezultatProvere r, string id) => Svi(r).First(n => n.Pravilo == id);

        private static Dokument Spisak(params KolaNaSpisku[] kola)
        {
            var s = new SpisakKola { KpNaveden = true, R62 = F(new Identifikacija { Zemlja = "72", Stanica = "723456", Preduzece = "3212", Broj = "12345-6" }) };
            s.Kola.AddRange(kola);
            return new Dokument { Tip = TipDokumenta.SpisakKola, Fajl = "spisak.xlsx", Izvor = "excel", Spisak = { s } };
        }

        private static KolaNaSpisku Kola(string broj, string nhm = "270111", bool prazna = false) => new KolaNaSpisku { Broj = broj, Nhm = nhm, Prazna = prazna };

        private static void DvaKola(Scenario s)
        {
            s.C.R18.Stavke = new List<SifraTekst> { new SifraTekst { Tekst = "317866560015" }, new SifraTekst { Tekst = "317866560023" } };
        }

        // ------------------------------------------------------------------------------------------- prolaz

        [TestMethod]
        public void Ispravan_list_nema_nalaza()
        {
            var r = Proveri(new Scenario());
            var svi = Svi(r).Where(n => n.Tezina != Tezina.Info).ToList();
            Assert.AreEqual(0, svi.Count, "Ispravan list ne sme imati nalaze, a ima: " + string.Join(" | ", svi));
            Assert.IsTrue(r.Ispravan);
            // jedina informacija: platilac za deonicu kroz Srbiju
            Assert.AreEqual("Platilac za deonicu kroz Srbiju: Lokomotiva d.o.o.", Prvi(r, "KP7-INFO").Tekst);
        }

        [TestMethod]
        public void Sva_pravila_iz_json_a_sa_tezinom_su_implementirana_osim_poznatih()
        {
            var ni = Motor.NijeImplementirano(pravila);
            var poznato = new[] { "G7", "G10", "R19", "R21-PIECES", "R21-PACK", "R21-HS", "R21-SEALS", "R21-ARC", "R21-EXPORT", "R21-CPC", "X18", "REC5" };
            CollectionAssert.AreEquivalent(poznato, ni, "Nova pravila u JSON-u bez implementacije: " + string.Join(", ", ni.Except(poznato)));
        }

        [DataTestMethod]
        // v2.8: R58A i R62 važe za svaki list (test 2026-11-13), KP2 kada je r62 = 3212 – od spoljnog se ne traže samo R49 i R50
        [DataRow("R49")] [DataRow("R50")] [DataRow("KP2")]
        public void Prolaz_rubrike_prevoznika_se_ne_traze_od_spoljnog_posiljaoca(string id)
        {
            var s = new Scenario { Rezim = "spoljni" };
            s.C.R49 = new TekstRubrika(); s.C.R50 = new TekstRubrika(); s.C.R57 = F(new PrevozniciRubrika { Prevoznici = { new Prevoznik { Sifra = "3212" } } });
            s.C.R58a = new UgovorniPrevoznik(); s.C.R62 = new Identifikacija();
            // v2.8.4 (odluka 2026-11-14): r49/r50 popunjava prevoznik – nalaz postoji samo u INTERNO, ne ide pošiljaocu
            var r = Proveri(s);
            Assert.IsFalse(Svi(r).Any(n => n.Pravilo == id && !n.SamoInterno), id);
            Assert.IsFalse(Ima(r.BezInternih(), id), id);
        }

        [TestMethod]
        public void Prolaz_auto_rezim_kp_po_r62_3212()
        {
            var s = new Scenario { Rezim = "auto" };
            s.C.R58a = new UgovorniPrevoznik();
            // v2.8: r62 = 3212 → r58a proverava KP2 (3212 ili KP); inače R58A – i za spoljnog pošiljaoca
            Assert.IsTrue(Ima(Proveri(s), "KP2") && !Ima(Proveri(s), "R58A"), "r62 = 3212 → KP2");
            s.C.R62.Preduzece = "2154";
            Assert.IsTrue(Ima(Proveri(s), "R58A") && !Ima(Proveri(s), "KP2"), "r62 ≠ 3212 → R58A (v2.8 važi i za spoljnog pošiljaoca)");
        }

        [TestMethod] public void Prolaz_R14_bilo_koji_broj() { foreach (var t in new[] { "1 264410", "KP 2026", "ŽRS 264410.02" }) { var s = new Scenario(); s.C.R14.Tekst = t; Assert.IsFalse(Ima(Proveri(s), "R14"), t); } }
        [TestMethod] public void Prolaz_R20_INCO_sa_mestom_na_putu() { var s = new Scenario(); s.C.R20.Tekst = "DAP Dimitrovgrad gr."; var r = Proveri(s); Assert.IsFalse(Ima(r, "R20-INCO")); Assert.IsFalse(Ima(r, "R20-RUTA")); }
        [TestMethod] public void Prolaz_G3_vise_kola_sa_spiskom_u_r9_i_r18()
        {
            var s = new Scenario(); DvaKola(s);
            s.C.R9 = F(new ListaRubrika { Stavke = { new SifraTekst { Sifra = "271", Tekst = "Spisak kola" } } });
            s.C.R18.Stavke.Add(new SifraTekst { Tekst = "po spisku kola" });
            s.Ostali.Add(Spisak(Kola("317866560015"), Kola("317866560023")));
            var r = Proveri(s);
            Assert.IsFalse(Ima(r, "G3")); Assert.IsFalse(Ima(r, "X9")); Assert.IsFalse(Ima(r, "X20")); Assert.IsFalse(Ima(r, "G2"));
        }
        [TestMethod] public void Prolaz_X22_carinski_u_r9()
        {
            var s = new Scenario();
            s.Ostali.Add(new Dokument { Tip = TipDokumenta.IzvoznaDeklaracija, Fajl = "VDD.pdf" });
            s.C.R9 = F(new ListaRubrika { Stavke = { new SifraTekst { Sifra = "830", Tekst = "Izvozna deklaracija (VDD)" } } });
            s.C.R21.Mrn.Add(new Mrn { Prefiks = "E MRN", Broj = "26RS000000000001A1" });
            var r = Proveri(s);
            Assert.IsFalse(Ima(r, "X22")); Assert.IsFalse(Ima(r, "R21-MRN")); Assert.IsFalse(Ima(r, "X4")); Assert.IsFalse(Ima(r, "R9"));
        }
        [TestMethod] public void Prolaz_X22_carinski_u_r7_sifra_10()
        {
            var s = new Scenario();
            s.Ostali.Add(new Dokument { Tip = TipDokumenta.TranzitnaDeklaracija, Fajl = "T1.pdf" });
            s.C.R7.Stavke.Add(new SifraTekst { Sifra = "10", Tekst = "T1 dostupan kod carinarnice Niš" });
            Assert.IsFalse(Ima(Proveri(s), "X22"));
        }
        [TestMethod] public void Prolaz_X19_spisak_odgovara_r62() { var s = new Scenario(); s.Ostali.Add(Spisak(Kola("317866560015"))); Assert.IsFalse(Ima(Proveri(s), "X19")); }
        [TestMethod] public void Prolaz_X13_zbir_sa_tarom() { var s = new Scenario(); s.C.R25.Pojedinacne = new List<string> { "30000", "28000" }; s.C.R25.Tara = "2000"; s.C.R25.Ukupno = "60.000"; Assert.IsFalse(Ima(Proveri(s), "X13")); }
        [TestMethod] public void Prolaz_X25_datum_danas() { var s = new Scenario(); s.C.R29.Datum = "2026-11-10"; s.C.R16.Datum = "2026-11-10"; Assert.IsFalse(Ima(Proveri(s), "X25")); }
        [TestMethod] public void Prolaz_KP1_kp_u_r57_sa_deonicom()
        {
            var s = new Scenario(); s.C.R62.Preduzece = "2154"; s.C.R58a.Sifra = "2154"; s.C.R58a.Naziv = "SŽ Cargo";
            Assert.IsFalse(Ima(Proveri(s), "KP1"));
        }

        // ------------------------------------------------------------------------------------------- pad

        private static readonly Dictionary<string, Action<Scenario>> Kvarovi = new Dictionary<string, Action<Scenario>>
        {
            ["G1"] = s => s.C.JeziciPopunjavanja = new List<string> { "sr" },
            ["G3"] = DvaKola,
            ["G4"] = s => s.Ostali.Add(new Dokument { Tip = TipDokumenta.DodatniList, Fajl = "dodatni.pdf", DodatniList = { new DodatniListPodaci { BrojPosiljke = true, DatumPreuzimanja = true } } }),
            ["G5"] = s => s.C.R7.Stavke.Add(new SifraTekst { Tekst = "Platilac za deonicu u Srbiji je X" }),
            ["G6"] = s => s.C.R9 = F(new ListaRubrika { Stavke = { new SifraTekst { Tekst = "Faktura" } } }),
            ["G9"] = s => s.C.ElektronskiIspis = true,
            ["R1"] = s => s.C.R1.SifraZemlje = "",
            ["R1-VAT"] = s => { s.C.R1.SifraZemlje = "HU"; s.C.R4.SifraZemlje = "AT"; },
            ["R4"] = s => s.C.R4 = new Strana(),
            ["R4-VAT"] = s => { s.C.R1.SifraZemlje = "HU"; s.C.R4.SifraZemlje = "AT"; },
            ["R7"] = s => s.C.R7.Stavke.Add(new SifraTekst { Sifra = "5", Tekst = "" }),
            ["R9"] = s => s.Ostali.Add(new Dokument { Tip = TipDokumenta.IzvoznaDeklaracija, Fajl = "VDD.pdf" }),
            ["R10"] = s => s.C.R10.Stanica = "",
            ["R12"] = s => { s.C.R12 = new TekstRubrika(); s.C.R10.SifraStanice = ""; },
            ["R14"] = s => s.C.R14 = new TekstRubrika(),
            ["R16"] = s => { s.C.R16.Datum = ""; s.C.ElektronskiIspis = true; s.C.NapomenaIspisa = true; },   // v3.0.1: overen list (ispis e-CIM) – greška
            ["R20"] = s => s.C.R20 = new TekstRubrika(),
            ["R20-INCO"] = s => s.C.R20.Tekst = "DAP",
            ["R20-RUTA"] = s => s.C.R20.Tekst = "DAP Curtici Gr",
            ["R20-INCO-ZASTARELO"] = s => s.C.R20.Tekst = "X D A F 711",
            ["R21-MRN99"] = s => { s.C.R21.Mrn.Clear(); s.C.R99 = F(new TekstRubrika(), "T2@26HU4110004THDTAK8"); },
            ["G12"] = s => s.C.Zaglavlje = "Küldemény adatok információ / Nem fuvarlevél",
            ["X30"] = s => { s.Fajl = "LDV Busca - Carpinis_31 wgs.pdf"; s.C.R21.Tekst = "Nr. 30 empty private wagons NHM 9922"; },
            ["R21"] = s => s.C.R21 = new NaznacenjeRobe(),
            ["R22"] = s => s.C.R22 = F(new TekstRubrika(), "X"),
            ["R23"] = s => s.C.R23 = F(new TekstRubrika(), "Y"),
            ["R24"] = s => s.C.R24.Stavke = new List<SifraTekst> { new SifraTekst { Sifra = "252" } },
            ["R24-NHM6"] = s => s.C.R24.Stavke = new List<SifraTekst> { new SifraTekst { Sifra = "2520" } },
            ["R18-SPISAK"] = s => s.C.R18 = F(new ListaRubrika { Stavke = { new SifraTekst { Tekst = "po spisku kola" } } }, "po spisku kola"),
            ["R25-MASA"] = s => { s.C.R25 = new Masa(); s.C.ElektronskiIspis = true; s.C.NapomenaIspisa = true; },   // v3.2.4 (G): overen list – greška (radna verzija: upozorenje)
            ["R26"] = s => s.C.R26 = F(new Iznos { Vrednost = "100", Valuta = "XXX" }, "100 XXX"),
            ["R27"] = s => s.C.R27 = F(new Iznos { Vrednost = "100", Valuta = "" }, "100"),
            ["R28"] = s => s.C.R28 = F(new Iznos { Vrednost = "250", Valuta = "" }, "250"),
            ["R29"] = s => { s.C.R29.Mesto = ""; s.C.ElektronskiIspis = true; s.C.NapomenaIspisa = true; },   // v3.0.2: overen list – greška (radna verzija: upozorenje)
            ["R30"] = s => s.C.R30.Cim = false,
            ["R49"] = s => s.C.R49 = new TekstRubrika(),
            ["R50"] = s => s.C.R50 = new TekstRubrika(),
            ["R58A"] = s => { s.C.R58a = F(new UgovorniPrevoznik(), "- / -"); s.C.R62.Preduzece = "2154"; },   // r62 = 3212 → KP2
            // v3.1 (odluka 1.1): R62 (greška) samo za PRAZNU rubriku na overenom listu; nepotpuna rubrika je R62-OBLIK (upozorenje)
            ["R62"] = s => { s.C.R62 = new Identifikacija(); s.C.ElektronskiIspis = true; s.C.NapomenaIspisa = true; s.C.R16 = F(new Preuzimanje { Mesto = "Herne", SifraStanice = "801234", Zemlja = "80", Datum = "2026-11-05", Cas = "14" }); },   // v3.3.14 (A2): tuđi list (preuzet van Srbije) – na listu preuzetom u Srbiji uz KP u r57 r62 popunjava KP
            // v3.3.5 (B7): nepotpuna r62 je GREŠKA (R62-OBLIK sa težinom „error“); upozorenje iz JSON-a ostaje samo za oblik broja (bez crtice pred kontrolnom cifrom)
            ["R62-OBLIK"] = s => { s.C.R62.Broj = "161400"; },
            ["R21-DESC"] = s => { s.C.R21.ZaostaliTekstSablona = true; s.C.R21.ZaostaliTekst = "XXXX naziv robe"; },
            ["R21-UTI"] = s => s.C.R21.Uti.Add(new Uti { Tip = "22G1" }),
            ["R21-IMDG"] = s => { s.C.R23 = F(new TekstRubrika(), "X"); s.C.R21.UnBrojevi.Add("1203"); s.C.PomorskaDeonica = true; },
            ["R21-MRN"] = s => s.Ostali.Add(new Dokument { Tip = TipDokumenta.TranzitnaDeklaracija, Fajl = "T1.pdf" }),
            ["R21-EWC"] = s => s.C.R7.Stavke.Add(new SifraTekst { Sifra = "26", Tekst = "Izjava o otpadu" }),
            ["R21-CUV"] = s => s.Ostali.Add(Spisak(Kola("317866560015"), Kola("317866560023", "992100", true))),
            ["X1"] = s => s.C.R21.UnBrojevi.Add("1203"),
            ["X2"] = s => s.C.R23 = F(new TekstRubrika(), "X"),
            ["X3"] = s => { s.C.R23 = F(new TekstRubrika(), "X"); s.C.R21.UnBrojevi.Add("1203"); s.C.PomorskaDeonica = true; },
            ["X4"] = s => s.C.R21.Mrn.Add(new Mrn { Prefiks = "E MRN", Broj = "26RS000000000001A1" }),
            ["X5"] = s => s.C.R22 = F(new TekstRubrika(), "X"),
            ["X6"] = s => s.C.R7.Stavke.Add(new SifraTekst { Sifra = "26", Tekst = "Izjava o otpadu" }),
            ["X7"] = s => s.C.R7.Stavke.Add(new SifraTekst { Sifra = "3", Tekst = "" }),
            ["X8"] = s => s.C.R7.Stavke.Add(new SifraTekst { Sifra = "42", Tekst = "" }),
            ["X9"] = DvaKola,
            ["X11"] = s => s.Ostali.Add(Spisak(Kola("317866560015"), Kola("317866560023", "992100", true))),
            ["X12"] = s => s.C.R26 = F(new Iznos { Vrednost = "100", Valuta = "XXX" }, "100 XXX"),
            ["X13"] = s => { s.C.R25.Pojedinacne = new List<string> { "30000", "20000" }; s.C.R25.Ukupno = "60000"; },
            ["X14"] = s => s.C.R29.Datum = "2026-11-06",
            ["X16"] = s => { s.C.R1.SifraZemlje = "HU"; s.C.R4.SifraZemlje = "AT"; },
            ["X17"] = s => s.C.R26 = F(new Iznos { Vrednost = "100", Valuta = "HRK" }, "100 HRK"),
            ["X19"] = s => { var d = Spisak(Kola("317866560015")); d.Spisak[0].R62.Preduzece = "3121"; s.Ostali.Add(d); },
            ["X20"] = s => { DvaKola(s); s.C.R9 = F(new ListaRubrika { Stavke = { new SifraTekst { Sifra = "380", Tekst = "Faktura" } } }, "380 Faktura"); s.Ostali.Add(Spisak(Kola("317866560015"), Kola("317866560023"))); },
            // v3.0 (2.9.3): X21 = različita opasna roba po kolima, a spisak bez RID podataka po kolima
            ["X21"] = s => { s.C.R23 = F(new TekstRubrika(), "X"); s.C.R21.UnBrojevi.AddRange(new[] { "1005", "1203" }); s.Ostali.Add(Spisak(Kola("317866560015", "281410"), Kola("317866560023", "271012"))); },
            ["X22"] = s => { s.C.R9 = F(new ListaRubrika { Stavke = { new SifraTekst { Sifra = "380", Tekst = "Faktura" } } }, "380 Faktura"); s.Ostali.Add(new Dokument { Tip = TipDokumenta.TranzitnaDeklaracija, Fajl = "T1.pdf" }); },
            ["X26"] = s => { s.C.R9 = F(new ListaRubrika { Stavke = { new SifraTekst { Sifra = "271", Tekst = "Wagon list" } } }, "271 Wagon list"); s.C.ElektronskiIspis = true; s.C.NapomenaIspisa = true; },   // v3.2.4 (G): overen list – greška
            ["X27"] = s => { s.C.R9 = F(new ListaRubrika { Stavke = { new SifraTekst { Sifra = "380", Tekst = "Faktura/Invoice" } } }, "380 Faktura/Invoice"); },
            ["X28"] = s => { s.C.R20 = F(new TekstRubrika(), "Franko prevoznina"); s.Ostali.Add(new Dokument { Tip = TipDokumenta.Faktura, Fajl = "faktura.pdf", Incoterms = "DAP Alesd" }); },
            ["X29"] = s => { var d = Spisak(Kola("317866560015", "262")); s.Ostali.Add(d); },
            ["X29-NHM6"] = s => { var d = Spisak(Kola("317866560015", "2620")); s.Ostali.Add(d); },
            ["R1-ISO"] = s => { s.C.R1.SifraZemlje = ""; s.C.R1.NazivZemlje = "srbija"; s.C.R1.Tekst = "Pošiljalac d.o.o.\nBulevar 12\n11000 Beograd, Srbija"; },
            ["R4-ISO"] = s => { s.C.R4.SifraZemlje = ""; s.C.R4.NazivZemlje = "italy"; s.C.R4.Tekst = "Primalac SPA\nVia Roma 1\n45100 Rovigo, Italy"; },
            ["X23"] = s => s.Ostali.Add(new Dokument { Tip = TipDokumenta.Eur1, Fajl = "EUR1.pdf" }),
            ["X24"] = s => s.Ostali.Add(new Dokument { Tip = TipDokumenta.TabelaMrn, Fajl = "TABELICA.xlsx", Carinski = { new CarinskiPodaci { Mrn = { "26RS000000000009A9" }, MrnPoUti = { new Mrn { Broj = "26RS000000000009A9", Uz = "MSCU1234567" } } } } }),
            ["X25"] = s => { s.C.R29.Datum = "2026-11-16"; s.C.R16.Datum = "2026-11-16"; },
            ["KP57"] = s => { Inostrani(s); BezKpUR7iR13(s.C); s.C.R62.Preduzece = "2154"; s.C.R58a.Sifra = "2154"; s.C.R58a.Naziv = "SŽ Cargo"; s.C.R58a.Tekst = "2154 SŽ Cargo"; s.C.R57.Prevoznici.Clear(); s.C.R57.Tekst = "2154 SŽ Cargo"; },
            ["KP2"] = s => s.C.R58a = F(new UgovorniPrevoznik { Sifra = "2154", Naziv = "VTG Railtrain" }, "2154 VTG Railtrain"),
            ["KP3"] = s => { s.C.R13.Stavke[0].Tekst = "SŽ Cargo, Niš - Dimitrovgrad"; BezKpVanR13(s); s.C.ElektronskiIspis = true; s.C.NapomenaIspisa = true; },   // v3.3.5 (B8): KP nije u r13 – greška na overenom listu (radna verzija: upozorenje)
            ["KP7"] = s => { s.C.R7 = F(new ListaRubrika { Stavke = { new SifraTekst { Sifra = "16", Tekst = "Platilac za deonicu SRB: Lokomotiva d.o.o." } } }, "16 Platilac za deonicu SRB: Lokomotiva d.o.o."); s.C.ElektronskiIspis = true; s.C.NapomenaIspisa = true; },   // v3.3.5 (B8): r7 bez KP – greška na overenom listu
            ["KP7-PLATILAC"] = s => s.C.R7 = F(new ListaRubrika { Stavke = { new SifraTekst { Sifra = "16", Tekst = "Frachtzahler HU: Kombinovani prevoz" } } }, "16 Frachtzahler HU: Kombinovani prevoz"),
            ["KP7-NIJE-PLATILAC"] = s => s.C.R7 = F(new ListaRubrika { Stavke = { new SifraTekst { Sifra = "16", Tekst = "Frachtzahler SRB: Kombinovani prevoz" } } }, "16 Frachtzahler SRB: Kombinovani prevoz"),
            ["KP7-NEJASNO"] = s => s.C.R7 = F(new ListaRubrika { Stavke = { new SifraTekst { Sifra = "16", Tekst = "IŽS: KP 3212" } } }, "16. IŽS: KP 3212"),
            ["KP7-INFO"] = s => { },
            ["KP5"] = s => s.C.R57.Prevoznici[0].Naziv = "VTG Railtrain",
            ["REC1"] = s => s.C.R8 = new TekstRubrika(),
            ["REC7"] = s => s.C.KvalitetSkena = "los",
            ["REC8"] = s => s.C.R1.Telefon = "",
        };

        [TestMethod]
        public void REC4_r57_preporuka_je_uklonjena_ostaje_samo_KP57()
        {
            // v2.8.3: preporuka za r57 (REC4) se ne javlja ni kada je deonica upisana; pravilo KP57 ostaje
            var s = new Scenario();
            s.C.R57.Prevoznici[0].Deonica = "Niš - Dimitrovgrad";
            Assert.IsFalse(Ima(Proveri(s), "REC4"));
            Assert.IsFalse(Ima(Proveri(new Scenario()), "REC4"));
            Assert.IsTrue(pravila.PoId.ContainsKey("KP57"));
        }

        public static IEnumerable<object[]> SvaPravila => Kvarovi.Keys.Select(k => new object[] { k });

        /// <summary>v3.0.2: polazak iz inostranstva (Herne, DE) – KP nije prvi prevoznik, pa se KP57 primenjuje.</summary>
        internal static void Inostrani(Scenario s)
        {
            s.C.R16 = F(new Preuzimanje { Mesto = "Herne", SifraStanice = "801234", Zemlja = "80", Datum = "2026-11-05", Cas = "14" });
            s.C.R62.Zemlja = "80"; s.C.R62.Stanica = "801234";
        }

        /// <summary>v3.0.2: KP nije naveden ni u r57, r58a, r7 ni kao izdavalac (r62) – KP3 je greška.</summary>
        internal static void BezKpVanR13(Scenario s)
        {
            s.C.R57 = F(new PrevozniciRubrika { Prevoznici = { new Prevoznik { Sifra = "2154", Naziv = "SŽ Cargo", Deonica = "Niš - Dimitrovgrad", StatusPrevoznika = "1" } } }, "2154 SŽ Cargo Niš - Dimitrovgrad 1");
            s.C.R58a = F(new UgovorniPrevoznik { Sifra = "2154", Naziv = "SŽ Cargo", Adresa = "Beograd", Potpis = true }, "2154 SŽ Cargo, Beograd");
            s.C.R62.Preduzece = "2154";
            s.C.R7 = F(new ListaRubrika { Stavke = { new SifraTekst { Sifra = "16", Tekst = "Platilac za deonicu SRB: Lokomotiva d.o.o." } } }, "16 Platilac za deonicu SRB: Lokomotiva d.o.o.");
        }

        /// <summary>v3.0.2 (3): KP nije ni u r7 ni u r13 – samoprovera nema gde da ga nađe, KP57 ostaje greška.</summary>
        internal static void BezKpUR7iR13(CimList c)
        {
            c.R7 = F(new ListaRubrika { Stavke = { new SifraTekst { Sifra = "16", Tekst = "Platilac za deonicu SRB: Lokomotiva d.o.o." } } }, "16 Platilac za deonicu SRB: Lokomotiva d.o.o.");
            c.R13 = F(new ListaRubrika { Stavke = { new SifraTekst { Sifra = "3", Tekst = "SŽ Cargo 2154, Niš - Dimitrovgrad gr." } } }, "3. SŽ Cargo 2154, Niš - Dimitrovgrad gr.");
        }

        [DataTestMethod]
        [DynamicData(nameof(SvaPravila))]
        public void Pad_pravilo_se_javlja(string id)
        {
            var s = new Scenario();
            Kvarovi[id](s);
            var r = Proveri(s);
            // v3.2.4 (G): datum u budućnosti prijavljuje R29 (jedan nalaz, uz pravilo pečata) – X25 samo kada R29 nije u pravilima
            if (id == "X25") { Assert.IsTrue(Svi(r).Any(n => n.Kljuc == "r29-buducnost" && n.Pravilo == "R29"), string.Join(" | ", Svi(r))); Assert.IsFalse(Ima(r, "X25")); return; }
            Assert.IsTrue(Ima(r, id), id + " se nije javilo. Nalazi: " + string.Join(" | ", Svi(r)));
            var def = pravila.PoId[id];
            var ocekivano = def.Tezina;
            Assert.AreEqual(ocekivano, Prvi(r, id).TezinaPravila, "težina mora biti iz JSON-a");
        }

        [DataTestMethod]
        [DynamicData(nameof(SvaPravila))]
        public void Prolaz_pravilo_se_ne_javlja_na_ispravnom_listu(string id)
        {
            if (pravila.PoId[id].Tezina == Tezina.Info) return; // informacija (npr. platilac za SRB) postoji i na ispravnom listu
            Assert.IsFalse(Ima(Proveri(new Scenario()), id));
        }

        [TestMethod]
        public void Svako_implementirano_pravilo_ima_test_pada()
        {
            // v3.8.4 (B): SDS-NEDOSTAJE je pravilo na nivou voza (SdsProvera) – testovi pada su u V384SdsTests
            var bezTesta = Provere.Sve.Keys.Where(k => !Kvarovi.ContainsKey(k) && k != SdsProvera.Pravilo).ToList();
            Assert.AreEqual(0, bezTesta.Count, "Pravila bez testa pada: " + string.Join(", ", bezTesta));
        }

        // ------------------------------------------------------------------------------------------- posebni slučajevi

        [TestMethod]
        public void Kucice_r16_i_polje_r30_po_mastilu()
        {
            // kućice mesec–dan–čas sa mastilom koje se ne čita i nesigurno polje CIM → upozorenje o čitljivosti
            var s = new Scenario { IzvorCim = "ocr" }; s.C.R30.Cim = false; s.C.R30.Status = StatusRubrike.Necitljivo; s.C.R30.Pouzdanost = 0.4;
            s.C.R16.Datum = ""; s.C.R16.Cas = ""; s.C.R16.KuciceStanje = StatusRubrike.Necitljivo;
            var r = Proveri(s);
            Assert.IsFalse(Ima(r, "R30")); Assert.IsFalse(Ima(r, "R16"));
            var c = string.Join(" | ", Svi(r));
            StringAssert.Contains(c, "Rubrika 16 nije");
            // v3.0.3 (1.1): nesigurna kućica r30 – samo INTERNO, ne „pošaljite čitljiviji dokument“
            Assert.IsTrue(Svi(r).Any(n => n.Pravilo == "CITLJIVOST" && n.Rubrika == "30" && n.SamoInterno), c);
            Assert.IsFalse(c.Contains("Rubrika 30 nije"), c);
            // prazne kućice i prazno polje (bez mastila) → greške, i na skenu
            var t = new Scenario { IzvorCim = "ocr" }; t.C.R30.Cim = false; t.C.R16.Datum = ""; t.C.R16.Cas = ""; t.C.R16.KuciceStanje = StatusRubrike.Prazno;
            var rt = Proveri(t);
            Assert.IsTrue(Ima(rt, "R30")); Assert.IsTrue(Ima(rt, "R16"));
        }

        [TestMethod]
        public void R57_bez_statusa_i_deonice_nije_greska()
        {
            var s = new Scenario { Rezim = "spoljni" };
            s.C.R57.Prevoznici = new List<Prevoznik> { new Prevoznik { Sifra = "3212", Naziv = "KP" }, new Prevoznik { Sifra = "2179", Naziv = "SŽ" } };
            s.C.R57.Tekst = "3212 KP\n2179 SŽ";
            var r = Proveri(s);
            Assert.AreEqual(0, r.Listovi[0].Nalazi.Count(n => n.Rubrika == "57"), string.Join(" | ", Svi(r)));
        }

        // ------------------------------------------------------------------------------------------- r7: platilac za Srbiju (v2.7)

        private static RezultatProvere SaR7(string r7)
        {
            var s = new Scenario(); s.C.R7 = F(new ListaRubrika { Stavke = { new SifraTekst { Sifra = "16", Tekst = r7 } } }, r7);
            return Proveri(s);
        }

        private static string Kp7(RezultatProvere r) => string.Join(",", new[] { "KP7-PLATILAC", "KP7-NIJE-PLATILAC", "KP7-NEJASNO" }.Where(id => Ima(r, id)));

        [DataTestMethod]
        [DataRow("KP UIC 3212")] [DataRow("KP-UIC 3212")] [DataRow("KPUIC3212")] [DataRow("UIC 3212")] [DataRow("3212 KP")] [DataRow("IŽS: KP 3212")]
        [DataRow("Kombinovani Prevoz d.o.o.")] [DataRow("K-prevoz")] [DataRow("КП")] [DataRow("Комбиновани превоз")] [DataRow("3Z12 KP")] [DataRow("K P 32l2")]
        public void KP7_kp_kao_platilac_za_srbiju_u_svim_oblicima_je_greska(string oblik)
        {
            Assert.AreEqual("KP7-NIJE-PLATILAC", Kp7(SaR7("16. Frachtzahler für RS ist " + oblik)), oblik);
        }

        [DataTestMethod]
        [DataRow("16. Platilac za deonicu SRB: Lokomotiva d.o.o.", "Lokomotiva d.o.o")]
        [DataRow("16. Payer SRB/HR/SI/IT is Lokomotiva doo. Export in S.Mitrovica", "Lokomotiva doo")]
        [DataRow("16. Frachtzahler auf EVM, SŽTP, HŽC und KP ist EurologSystem", "EurologSystem")]
        [DataRow("16. Frachtzahler fuer SRB: VTG Rail Logistics Austria GmbH", "VTG Rail Logistics Austria GmbH")]
        [DataRow("16. Frachtzahler fuer: SRB: VTG Rail\nLogistics Austria Gmbh", "VTG Rail Logistics Austria Gmbh")]
        [DataRow("16. Költségviselő SRB: Lokomotiva d.o.o.", "Lokomotiva d.o.o")]
        [DataRow("16. Platilac za Kombinovani prevoz: MBOX", "MBOX")]
        [DataRow("16. Frachtzahler: Budamar", "Budamar")]
        [DataRow("16. Frachtzahler HU: Kombinovani prevoz d.o.o.; Frachtzahler SRB: Lokomotiva d.o.o.", "Lokomotiva d.o.o")]
        [DataRow("16. Payer for MK/GR is KP 3212, payer for SRB is MBOX", "MBOX")]
        // test 2026-11-13 (v2.8): GK30, 55 16261, 1.CUV_257_1, 11132026Scan122207 (i OCR), CIM COAL 16, GIPS
        [DataRow("Budamar (KP+H-KARP +Lokorail) ADVANCED TRANSPORT SOLUTIONS (ATS)\nPayer fo KP: Budamar South, s.r.o.", "Budamar South, s.r.o")]
        [DataRow("7.16 Payer for HU: Budamar Logistics, a.s.; SRB: Budamar South, s.r.o.", "Budamar South, s.r.o")]
        [DataRow("7.16 Payer for HU: Budamar Logistics, a.s., SRB: Budamar South, s.r.o.", "Budamar South, s.r.o")]
        [DataRow("7.16 Frachtzahler auf CFI ist Borsari E&C srl. Frachtzahler auf SŽ-TP, HŽC und KP\nist EurologSystem doo Beograd. CIM 6: CFI/26, SŽ-TP/26, HŽ/26, KP/26.", "EurologSystem doo Beograd")]
        [DataRow("7.16 Frachtzahler auf KP, HŽ Cargo und SŽ-TP ist EurologSystem d.o.o. Beograd", "EurologSystem d.o.o. Beograd")]
        [DataRow("7 16 Frachjzahjler auf KP. HZ Cargo SZ-TP ist EurologSystem jo. Beograd", "EurologSystem jo")]
        [DataRow("- Payer for Serbian path: Kopax Rail Services doo\n- Import customs clearance: Vršac", "Kopax Rail Services doo")]
        [DataRow("Payer on IŽS: Panšped doo\n16. ES-5026; Frachtzahler auf MÁV Strecke: Rail Cargo Logistics - Hungaria Kft.", "Panšped doo")]
        [DataRow("Payer on IZS: Pansped i\nES-5026; MAV Cargo Logistics - Hungaria (ZF0060012).", "Pansped i")]
        [DataRow("16. Payer for the Serbian section: Lokomotiva d.o.o.", "Lokomotiva d.o.o")]
        public void KP7_platilac_za_srbiju_pronadjen_bez_greske(string r7, string platilac)
        {
            var r = SaR7(r7);
            Assert.AreEqual("", Kp7(r), r7 + " | " + string.Join(" | ", Svi(r)));
            Assert.AreEqual("Platilac za deonicu kroz Srbiju: " + platilac + ".", Prvi(r, "KP7-INFO").Tekst, r7);
        }

        [DataTestMethod]
        [DataRow("16. Frachtzahler RS: Kombinovani Prevoz d.o.o., UIC 3212", "KP7-NIJE-PLATILAC")]
        [DataRow("16. Frachtzahler: Kombinovani prevoz", "KP7-NIJE-PLATILAC")]
        [DataRow("16. Payer for HU/SRB: KP", "KP7-NIJE-PLATILAC")]
        [DataRow("16. Frachtzahler HU: Kombinovani prevoz", "KP7-PLATILAC")]
        [DataRow("16: Payer for SZ is Ferest Rail,\nCIM 6§6: EVM 3832, KP 3212", "KP7-PLATILAC")]
        [DataRow("16. Beförderer strecke SRB KP 3212", "KP7-PLATILAC")]
        [DataRow("16. Prevoznik za deonicu SRB: KP", "KP7-PLATILAC")]
        [DataRow("16.IŽS: KP 3212; BDZ:BMRC 3057", "KP7-NEJASNO")]
        public void KP7_nalazi(string r7, string ocekivano)
        {
            var r = SaR7(r7);
            Assert.AreEqual(ocekivano, Kp7(r), r7 + " | " + string.Join(" | ", Svi(r)));
            Assert.IsFalse(Ima(r, "KP7-INFO"), "bez informacije kada platilac za Srbiju nije ispravno naveden");
        }

        [TestMethod]
        public void G5_oblik_r7_nikad_nije_greska_samo_upozorenje()
        {
            // test 2026-11-13: GK30 i GIPS – platilac je naveden, nema šifre „16.“ → samo upozorenje (v2.8)
            var s = new Scenario();
            s.C.R7 = F(new ListaRubrika { Stavke = { new SifraTekst { Sifra = "", Tekst = "Payer on IŽS: Panšped doo" } } }, "Payer on IŽS: Panšped doo");
            var r = Proveri(s);
            Assert.IsFalse(Svi(r).Any(n => n.Rubrika == "7" && n.Tezina == Tezina.Greska), string.Join(" | ", Svi(r)));
            Assert.AreEqual(Tezina.Upozorenje, Prvi(r, "G5").Tezina);
            StringAssert.Contains(Prvi(r, "G5").Tekst, "16. Platilac za deonicu SRB");
            Assert.AreEqual("Platilac za deonicu kroz Srbiju: Panšped doo.", Prvi(r, "KP7-INFO").Tekst);
        }

        [TestMethod]
        public void KP7_prazna_r7_je_greska_platilac()
        {
            var s = new Scenario(); s.C.R7 = new ListaRubrika();
            Assert.AreEqual("KP7-PLATILAC", Kp7(Proveri(s)));
        }

        [TestMethod]
        public void KP3_kp_bilo_gde_u_r13_bez_tacke_i_deonice()
        {
            foreach (var t in new[] { "3. SRB: KP UIC 3212", "KP 3212", "5. EVM 3832, KP 3212, PSP RO 3414", "Kombinovani prevoz" })
            {
                var s = new Scenario(); s.C.R13 = F(new ListaRubrika(), t);
                var r = Proveri(s);
                Assert.IsFalse(Ima(r, "KP3"), t); Assert.IsFalse(Ima(r, "G5"), t);
            }
            var bez = new Scenario(); bez.C.R13 = F(new ListaRubrika(), "1. via Šid gr.; 3. HŽC 2178");
            // v3.0.2 (odluka 19.11.): KP je u r57/r58a – upozorenje „navesti KP i u rubrici 13“; KP nigde – greška
            var u = Prvi(Proveri(bez), "KP3");
            Assert.AreEqual(Tezina.Upozorenje, u.Tezina);
            StringAssert.Contains(u.Tekst, "navesti KP i u rubrici 13");
            BezKpVanR13(bez);
            // v3.3.5 (B8): KP3 je GREŠKA na overenom listu (pravilo pečata – radna verzija bez pečata: upozorenje)
            Assert.AreEqual(Tezina.Upozorenje, Prvi(Proveri(bez), "KP3").Tezina);
            bez.C.ElektronskiIspis = true; bez.C.NapomenaIspisa = true;
            Assert.AreEqual(Tezina.Greska, Prvi(Proveri(bez), "KP3").Tezina);
        }

        [TestMethod]
        public void R58A_dovoljna_sifra_ili_naziv()
        {
            foreach (var (sifra, tekst) in new[] { ("3212", "3212"), ("", "Kombinovani prevoz"), ("3832", "3832 EVM"), ("", "EVM Rail") })
            {
                var s = new Scenario(); s.C.R58a = F(new UgovorniPrevoznik { Sifra = sifra }, tekst);
                var r = Proveri(s);
                Assert.IsFalse(Ima(r, "R58A"), tekst);
            }
            var kp = new Scenario(); kp.C.R58a = F(new UgovorniPrevoznik { Sifra = "3212" }, "3212");
            Assert.IsFalse(Ima(Proveri(kp), "KP2"), "KP2: 3212 je dovoljno, adresa i potpis se ne traže");
        }

        [TestMethod]
        public void R24_cetiri_cifre_je_preporuka_sa_sifrom_iz_T1()
        {
            var s = new Scenario(); s.C.R24.Stavke = new List<SifraTekst> { new SifraTekst { Sifra = "2620" } };
            s.Ostali.Add(new Dokument { Tip = TipDokumenta.TranzitnaDeklaracija, Fajl = "T1.pdf", Carinski = { new CarinskiPodaci { Tarife = { "262190" } } } });
            s.C.R9 = F(new ListaRubrika { Stavke = { new SifraTekst { Sifra = "820", Tekst = "T1" } } }, "820 T1");
            var r = Proveri(s);
            Assert.IsFalse(Ima(r, "R24"));
            var n = Prvi(r, "R24-NHM6");
            Assert.AreEqual(Tezina.Preporuka, n.Tezina);
            StringAssert.Contains(n.Tekst, "poželjno je upisati NHM šifru sa 6 cifara (u T1: 262190)");
            Assert.AreEqual("262190", n.Primer);
            var p = new Scenario(); p.C.R24.Stavke = new List<SifraTekst> { new SifraTekst { Sifra = "9922" } };
            Assert.AreEqual("992200", Prvi(Proveri(p), "R24-NHM6").Primer);
        }

        // ------------------------------------------------------------------------------------------- R25-MASA (v2.7.1)

        private static string R25Nalaz(Action<Scenario> izmena)
        {
            var s = new Scenario(); s.C.R25 = new Masa(); izmena(s);
            var n = Svi(Proveri(s)).Where(x => x.Rubrika == "25").ToList();
            return string.Join(",", n.Select(x => x.Pravilo + ":" + x.Tezina));
        }

        [TestMethod] public void R25_tovarena_kola_prazna_r25_greska() { Assert.AreEqual("R25-MASA:error", R25Nalaz(s => { s.C.ElektronskiIspis = true; s.C.NapomenaIspisa = true; })); Assert.AreEqual("R25-MASA:error", R25Nalaz(s => { }), "v3.3.7 (1.1.3): prazna r25 je GREŠKA i na radnoj verziji bez pečata (ranije v3.2.4 G – upozorenje)"); }
        [TestMethod] public void R25_nhm_9922_samo_preporuka() => Assert.AreEqual("R25-MASA:recommendation", R25Nalaz(s => s.C.R24.Stavke = new List<SifraTekst> { new SifraTekst { Sifra = "99 22" } }));
        [TestMethod] public void R25_cuv_u_r30_samo_preporuka() => Assert.AreEqual("R25-MASA:recommendation", R25Nalaz(s => { s.C.R30.Cim = false; s.C.R30.Cuv = true; s.C.Obrazac = "CUV"; }));
        [TestMethod] public void R25_r21_prazna_kola_samo_preporuka() => Assert.AreEqual("R25-MASA:recommendation", R25Nalaz(s => s.C.R21.Tekst = "20 prazna kola, serija Eanos"));

        [TestMethod]
        public void R25_masa_na_prilozenom_spisku_bez_nalaza()
        {
            Assert.AreEqual("", R25Nalaz(s =>
            {
                s.C.R25 = F(new Masa(), "po spisku kola");
                var d = Spisak(Kola("317866560015")); d.Spisak[0].MasaUpisana = true; s.Ostali.Add(d);
                s.C.R9 = F(new ListaRubrika { Stavke = { new SifraTekst { Sifra = "271", Tekst = "Spisak kola" } } }, "271 Spisak kola");
            }));
        }

        [TestMethod]
        public void R25_spisak_naveden_a_nije_prilozen_greska() { Assert.AreEqual("R25-MASA:error", R25Nalaz(s => { s.C.R25 = F(new Masa(), "po spisku kola"); s.C.ElektronskiIspis = true; s.C.NapomenaIspisa = true; })); Assert.AreEqual("R25-MASA:warning", R25Nalaz(s => s.C.R25 = F(new Masa(), "po spisku kola"))); }

        [TestMethod]
        public void R25_prazna_kola_poruka_i_primer()
        {
            var s = new Scenario(); s.C.R25 = new Masa(); s.C.R24.Stavke = new List<SifraTekst> { new SifraTekst { Sifra = "9922" } };
            var n = Prvi(Proveri(s), "R25-MASA");
            StringAssert.StartsWith(n.Tekst, "Rubrika 25: poželjno je upisati masu (taru) praznih kola.");
            Assert.AreEqual("Tara: 24 500 kg", n.Primer);
            Assert.AreEqual(0, Proveri(s).BrojGresaka + Proveri(s).BrojUpozorenja - Svi(Proveri(s)).Count(x => x.Tezina != Tezina.Preporuka && x.Tezina != Tezina.Info && x.Rubrika != "25"), "r25 prazna kola nije greška ni upozorenje");
        }

        [TestMethod]
        public void R25_necitljiva_je_upozorenje_citljivosti()
        {
            var s = new Scenario { IzvorCim = "ocr" }; s.C.R25 = F(new Masa(), "~~"); s.C.R25.Pouzdanost = 0.3;
            var r = Proveri(s);
            Assert.IsFalse(Ima(r, "R25-MASA"));
            Assert.IsTrue(Svi(r).Any(n => n.Pravilo == "CITLJIVOST" && n.Rubrika == "25" && n.Tezina == Tezina.Upozorenje));
        }

        // ------------------------------------------------------------------------------------------- A2: jedan nalaz = jedan red

        [TestMethod]
        public void Razlicita_pravila_iste_rubrike_su_posebni_redovi()
        {
            var s = new Scenario(); s.C.R23 = F(new TekstRubrika(), "X"); s.C.R21.UnBrojevi.Add("1203");
            s.C.R7 = F(new ListaRubrika { Stavke = { new SifraTekst { Sifra = "16", Tekst = "IŽS: KP 3212" } } }, "16.IŽS: KP 3212");
            var r = Proveri(s);
            var r7 = r.Listovi[0].Nalazi.Where(n => n.Rubrika == "7").ToList();
            CollectionAssert.AreEquivalent(new[] { "X2", "KP7-NEJASNO" }, r7.Select(n => n.Pravilo).ToList(), string.Join(" | ", r7));
            Assert.IsTrue(r7.All(n => n.Takodje.Count == 0));
            var telo = Izvestaj.Telo(r, pravila, false);
            Assert.AreEqual(2, telo.Split('\n').Count(l => l.StartsWith("") && l.Contains("Rubrika 7 – Izjave pošiljaoca")), telo);
        }

        [TestMethod]
        public void Nazivi_r26_r28_upozorenja_r27_greska()
        {
            var s = new Scenario(); s.C.R26 = F(new Iznos { Vrednost = "100", Valuta = "XXX" }, "100 XXX"); s.C.R27 = F(new Iznos { Vrednost = "100", Valuta = "" }, "100"); s.C.R28 = F(new Iznos { Vrednost = "250,50", Valuta = "" }, "250,50");
            var r = Proveri(s);
            Assert.AreEqual(Tezina.Upozorenje, r.Listovi[0].Nalazi.First(n => n.Rubrika == "26").Tezina);
            Assert.AreEqual(Tezina.Upozorenje, r.Listovi[0].Nalazi.First(n => n.Rubrika == "28").Tezina);
            Assert.AreEqual(Tezina.Greska, r.Listovi[0].Nalazi.First(n => n.Rubrika == "27").Tezina);
        }

        [TestMethod]
        public void KP57_samo_sifra_3212_je_dovoljna_a_3212_u_duzem_broju_nije()
        {
            // v3.0.2 (2.4): KP57 važi samo kada KP nije prvi prevoznik ni izdavalac – polazak iz inostranstva
            var s = new Scenario(); Inostrani(s); s.C.R57 = F(new PrevozniciRubrika { Prevoznici = { new Prevoznik { Sifra = "3212", Deonica = "Šid - Dobova", StatusPrevoznika = "1" } } }, "3212   Šid - Dobova   1");
            s.C.R58a = new UgovorniPrevoznik(); s.C.R62.Preduzece = "2154";
            // v2.9.2 (odluka 17.11.): samo UIC 3212 bez naziva – upozorenje „dopisati naziv“, nikad greška
            Assert.IsFalse(Svi(Proveri(s)).Any(n => n.Pravilo == "KP57" && n.Tezina == Tezina.Greska));
            StringAssert.Contains(Prvi(Proveri(s), "KP57").Tekst, "dopisati naziv");
            var t = new Scenario(); Inostrani(t); t.C.R57 = F(new PrevozniciRubrika { Prevoznici = { new Prevoznik { Sifra = "2179", Naziv = "SŽ", Deonica = "tel. 0113212555" } } }, "2179 SŽ tel. 0113212555");
            t.C.R58a = new UgovorniPrevoznik(); t.C.R62.Preduzece = "2154";
            Assert.IsTrue(Ima(Proveri(t), "KP57"));
        }

        [TestMethod]
        public void Tezina_iz_json_a()
        {
            var s = new Scenario(); s.C.R16.Datum = ""; s.C.R20 = new TekstRubrika(); s.C.ElektronskiIspis = true; s.C.NapomenaIspisa = true;   // v3.0.1: overen list (ispis e-CIM) – R16 greška
            var r = Proveri(s);
            Assert.AreEqual(Tezina.Greska, Prvi(r, "R16").Tezina);
            Assert.AreEqual(Tezina.Upozorenje, Prvi(r, "R20").Tezina);
        }

        [TestMethod]
        public void Preklapanje_prikazuje_prvo_pojavljivanje_ostala_kao_referenca()
        {
            var s = new Scenario(); DvaKola(s);
            var r = Proveri(s);
            var nalazi = r.Listovi[0].Nalazi;
            var spisak = nalazi.Single(n => n.Kljuc == "spisak-r9");
            Assert.AreEqual("G3", spisak.Pravilo, "prvo pojavljivanje po redu grupa");
            CollectionAssert.IsSubsetOf(new[] { "X9", "X20" }, spisak.Takodje.Select(t => t.Pravilo).ToList());
            Assert.AreEqual(1, nalazi.Count(n => n.Pravilo == "X9" || n.Pravilo == "G3"), "isti problem se ne ponavlja kao posebna stavka");
        }

        [TestMethod]
        public void R29_buducnost_i_X25_jedna_stavka()
        {
            var s = new Scenario(); s.C.R29.Datum = "2026-11-16"; s.C.R16.Datum = "2026-11-16";
            var r = Proveri(s);
            var n = r.Listovi[0].Nalazi.Single(x => x.Kljuc == "r29-buducnost");
            Assert.AreEqual("R29", n.Pravilo);
            // v3.2.4 (G): R29 i X25 su jedan nalaz (X25 se ne prijavljuje uz R29); digitalni list bez pečata – upozorenje
            Assert.IsFalse(Ima(r, "X25"));
            Assert.AreEqual(Tezina.Upozorenje, n.Tezina);
            StringAssert.Contains(n.Tekst, "Posle overe (pečat prevoznika) ovo će se smatrati greškom.");
        }

        [TestMethod]
        public void X14_redosled_datuma_je_upozorenje_ne_greska_R29()
        {
            var s = new Scenario(); s.C.R29.Datum = "2026-11-06";
            var r = Proveri(s);
            Assert.AreEqual(Tezina.Upozorenje, Prvi(r, "X14").Tezina);
            Assert.IsFalse(Ima(r, "R29"));
        }

        [TestMethod]
        public void Necitljiva_rubrika_je_upozorenje_a_ne_greska_posiljaoca()
        {
            var s = new Scenario { IzvorCim = "ocr" };
            s.C.R16.Status = StatusRubrike.Necitljivo; s.C.R16.Datum = "";
            var r = Proveri(s);
            Assert.IsFalse(Ima(r, "R16"), "nečitljivo ≠ greška pošiljaoca");
            var n = Prvi(r, "CITLJIVOST");
            Assert.AreEqual(Tezina.Upozorenje, n.Tezina);
            StringAssert.Contains(n.Tekst, "16");
            Assert.IsTrue(r.ZaRucnuProveru);
            // v3.3.2 (E4): PDF sa tekstom nije sken – nerazložena rubrika je samo INTERNO napomena, bez ručne provere
            var d = new Scenario();
            d.C.R16.Status = StatusRubrike.Necitljivo; d.C.R16.Datum = "";
            var rd = Proveri(d);
            var nd = Prvi(rd, "CITLJIVOST");
            Assert.AreEqual(Tezina.Info, nd.Tezina);
            Assert.IsTrue(nd.SamoInterno);
            Assert.IsFalse(rd.ZaRucnuProveru);
        }

        [TestMethod]
        public void Niska_pouzdanost_je_necitljivo()
        {
            var s = new Scenario(); s.C.R29.Mesto = ""; s.C.R29.Pouzdanost = 0.4;
            var r = Proveri(s);
            Assert.IsFalse(Ima(r, "R29"));
            Assert.IsTrue(Ima(r, "CITLJIVOST"));
        }

        [TestMethod]
        public void Prazno_nije_necitljivo()
        {
            var s = new Scenario(); s.C.R29 = new MestoDatum();
            var r = Proveri(s);
            Assert.IsTrue(Ima(r, "R29"));
            Assert.IsFalse(Ima(r, "CITLJIVOST"));
        }

        /// <summary>v3.3.11 (D5 / E7): prazna r29 na skenu koju API nije pročitao – samo INTERNO, ne GREŠKA pošiljaocu; pročitana preko API-ja – GREŠKA kao do sada.</summary>
        [TestMethod]
        public void D5_prazna_r29_na_nepouzdanom_skenu_samo_interno()
        {
            // D5 / E7 (3.3.7: UID 423, 668): prazna r29 na NEPOUZDANOM skenu (strana ispod Motor.PragSkena) – ne GREŠKA pošiljaocu, nego INTERNO red
            // „Nepouzdano pročitane rubrike … 29 – proveriti ručno“
            var s = new Scenario { IzvorCim = "ocr" }; s.C.PouzdanostStrane = 0.70; s.C.R29 = new MestoDatum();
            var r = Proveri(s);
            Assert.IsFalse(Svi(r).Any(x => x.Pravilo == "R29" && !x.SamoInterno), "nema GREŠKE R29 pošiljaocu");
            var n = Svi(r).Where(x => x.Pravilo == "NEPOUZDANO-OCR").ToList();
            Assert.AreEqual(1, n.Count);
            Assert.IsTrue(n[0].SamoInterno);
            StringAssert.Contains(n[0].Tekst, "29");
            // pouzdan sken: prazna obavezna rubrika je GREŠKA (1.1.3, 8.12.) – Holcim_opet, Cim_vo1621
            var a = new Scenario { IzvorCim = "ocr" }; a.C.PouzdanostStrane = 0.86; a.C.R29 = new MestoDatum();
            Assert.IsTrue(Svi(Proveri(a)).Any(x => x.Pravilo == "R29" && x.Tezina == Tezina.Greska && !x.SamoInterno), "prazna r29 na pouzdanom skenu – GREŠKA");
        }

        [TestMethod]
        public void Engleska_poruka()
        {
            var s = new Scenario(); s.C.R16.Datum = "";
            var u = new UlazProvere { Dokumenti = { new Dokument { Tip = TipDokumenta.Cim, Fajl = "a.pdf", Cim = { s.C } } }, RezimKp = "kp", ReferentniDatum = Danas, Engleski = true };
            var r = new Motor(pravila).Proveri(u);
            StringAssert.StartsWith(Prvi(r, "R16").Tekst, "Box 16");
        }

        [TestMethod]
        public void Vise_listova_isti_nalaz_jednom_u_poruci()
        {
            var a = IspravanCim(); a.R29.Datum = ""; a.RedniBroj = 1;
            var b = IspravanCim(); b.R29.Datum = ""; b.RedniBroj = 2; b.R62.Broj = "15890-0";   // v2.9.1: različita r62 – dva lista (ista r62 = kopija)
            var u = new UlazProvere { Dokumenti = { new Dokument { Tip = TipDokumenta.Cim, Fajl = "TCDD.pdf", Cim = { a, b } } }, RezimKp = "kp", ReferentniDatum = Danas };
            var r = new Motor(pravila).Proveri(u);
            Assert.AreEqual(2, r.Listovi.Count);
            var telo = Izvestaj.Telo(r, pravila, false);
            Assert.AreEqual(1, telo.Split('\n').Count(l => l.Contains("Rubrika 29 –")), telo);
            // v2.8: nalazi grupisani po listu – isti nalaz za sve listove ide pod podnaslov „Svi tovarni listovi“
            StringAssert.Contains(telo, "— Svi tovarni listovi —");
            StringAssert.Contains(Izvestaj.Html(r, pravila, false), "Svi tovarni listovi");
        }

        [TestMethod]
        public void V291_Kopije_istog_lista_provera_jednom()
        {
            // „WAGON 1 stampa.pdf“ str. 1–5: original, faktura, list prijema… sa istom r62 – jedan tovarni list u proveri i izveštaju
            var a = IspravanCim(); a.RedniBroj = 1;
            var b = IspravanCim(); b.RedniBroj = 2;
            var c = IspravanCim(); c.RedniBroj = 3;
            var u = new UlazProvere { Dokumenti = { new Dokument { Tip = TipDokumenta.Cim, Fajl = "WAGON 1 stampa.pdf", Cim = { a, b, c } } }, RezimKp = "kp", ReferentniDatum = Danas };
            var r = new Motor(pravila).Proveri(u);
            Assert.AreEqual(1, r.Listovi.Count);
            Assert.AreEqual(2, r.KopijeListova.Count, "kopije ostaju za upis (najbolje pročitano polje)");
            StringAssert.Contains(r.Listovi[0].Oznaka, "(+2 kopije)");
        }

        [TestMethod]
        public void Vise_listova_iz_istog_fajla_grupisano_po_listu_sa_r62_i_stranama()
        {
            // test 2026-11-13 (Scan130104): dva lista u istom PDF-u, kao dva dokumenta – svaki dobija svoj podnaslov
            var a = IspravanCim(); a.R29.Datum = ""; a.RedniBroj = 1;
            var b = IspravanCim(); b.R16.Datum = ""; b.RedniBroj = 2; b.R62.Broj = "15890-0";
            var u = new UlazProvere
            {
                Dokumenti = { new Dokument { Tip = TipDokumenta.Cim, Fajl = "Scan.pdf", Strane = { 1, 2, 3 }, Cim = { a } }, new Dokument { Tip = TipDokumenta.Cim, Fajl = "Scan.pdf", Strane = { 4, 5 }, Cim = { b } } },
                RezimKp = "kp", ReferentniDatum = Danas,
            };
            var r = new Motor(pravila).Proveri(u);
            CollectionAssert.AreEqual(new[] { "Scan.pdf – list 1", "Scan.pdf – list 2" }, r.Listovi.Select(l => l.Oznaka).ToArray());
            var telo = Izvestaj.Telo(r, pravila, false);
            StringAssert.Contains(telo, "— Tovarni list 1: 72 72345-6 3212 12345-6 (Scan.pdf, str. 1–3) —");
            StringAssert.Contains(telo, "— Tovarni list 2: 72 72345-6 3212 15890-0 (Scan.pdf, str. 4–5) —");
            Assert.IsTrue(telo.IndexOf("Tovarni list 1:") < telo.IndexOf("Rubrika 29 –") && telo.IndexOf("Rubrika 29 –") < telo.IndexOf("Tovarni list 2:"), telo);
        }

        [TestMethod]
        public void Naslov_po_sablonu()
        {
            var s = new Scenario(); s.C.R16.Datum = ""; s.C.R20 = new TekstRubrika(); s.C.ElektronskiIspis = true; s.C.NapomenaIspisa = true;   // v3.0.1: overen list (ispis e-CIM) – R16 greška
            var r = Proveri(s);
            // v2.8: list koji je izdao KP (r62, preduzeće 3212) – interni izveštaj
            Assert.AreEqual("[INTERNO] KP tovarni list – Tovarni list CIM 72 72345-6 3212 12345-6 (004NISBAR26) – potrebne ispravke", Izvestaj.Naslov(r, pravila, false), string.Join(" | ", Svi(r)));
            Assert.AreEqual(Izvestaj.RazlogKp, Izvestaj.RazlogInternog(r, pravila));
            var samoUpoz = new Scenario(); samoUpoz.C.R20 = new TekstRubrika();
            Assert.AreEqual("[INTERNO] KP tovarni list – Tovarni list CIM 72 72345-6 3212 12345-6 (004NISBAR26) – napomene", Izvestaj.Naslov(Proveri(samoUpoz), pravila, false));
            Assert.AreEqual("[INTERNO] KP tovarni list – Tovarni list CIM 72 72345-6 3212 12345-6 (004NISBAR26) – ispravan", Izvestaj.Naslov(Proveri(new Scenario()), pravila, false));
            var bezRef = new Scenario(); bezRef.C.R8 = new TekstRubrika(); bezRef.C.R16.Datum = ""; bezRef.C.ElektronskiIspis = true; bezRef.C.NapomenaIspisa = true;
            Assert.AreEqual("[INTERNO] KP tovarni list – Tovarni list CIM 72 72345-6 3212 12345-6 – potrebne ispravke", Izvestaj.Naslov(Proveri(bezRef), pravila, false), "bez reference nema zagrade");
            Assert.AreEqual("[INTERNO] KP tovarni list – Consignment note CIM 72 72345-6 3212 12345-6 (004NISBAR26) – corrections required", Izvestaj.Naslov(r, pravila, true));
        }

        [TestMethod]
        public void Mail_sa_tabelama_zahvalnicom_informacijom_i_potpisom()
        {
            var s = new Scenario(); s.C.R16.Datum = ""; s.C.R14 = new TekstRubrika(); s.C.ElektronskiIspis = true; s.C.NapomenaIspisa = true; s.C.R24.Stavke = new List<SifraTekst> { new SifraTekst { Sifra = "2620" } };
            var r = Proveri(s);
            var telo = Izvestaj.Telo(r, pravila, false);
            StringAssert.StartsWith(telo, "Poštovani,");
            StringAssert.Contains(telo, "zahvaljujemo na dostavljenoj dokumentaciji za pošiljku Niš – Dimitrovgrad gr (NHM 2620, referenca 004NISBAR26).");
            StringAssert.Contains(telo, "POTREBNE ISPRAVKE\r\n1. Rubrika 16 – Preuzimanje na prevoz\r\n   Šta nije u redu: ");
            StringAssert.Contains(telo, "Nedostaje: datum.");
            StringAssert.Contains(telo, "   Kako treba da izgleda (primer): ");
            StringAssert.Contains(telo, "NAPOMENE (molimo proverite)");
            StringAssert.Contains(telo, "Rubrika 14 – Broj sporazuma ili tarife");
            StringAssert.Contains(telo, "Rubrika 24 – NHM šifra");
            StringAssert.Contains(telo, "Platilac za deonicu kroz Srbiju: Lokomotiva d.o.o.");
            StringAssert.Contains(telo, "S poštovanjem,\r\n\r\nPriprema saobraćaja\r\nKombinovani prevoz d.o.o.\r\nJug Bogdanova 28, 18400 Prokuplje\r\npriprema@kprevoz.co.rs");
            Assert.IsFalse(System.Text.RegularExpressions.Regex.IsMatch(telo, @"\[(Ime|ime|Name|Telefon)[^\]]*\]"), "bez placeholdera");
            var html = Izvestaj.Html(r, pravila, false);
            foreach (var k in new[] { "<table", ">Rb.<", ">Rubrika<", ">Šta nije u redu<", ">Kako treba da izgleda (primer)<", "POTREBNE ISPRAVKE", "NAPOMENE (molimo proverite)", "16 – Preuzimanje na prevoz", "background-color:#d9d9d9", "border:1px solid", "Arial" })
                StringAssert.Contains(html, k.Replace("Š", System.Net.WebUtility.HtmlEncode("Š")), k);
            Assert.IsFalse(html.Contains("class=") || html.Contains("<img") || html.Contains("<script"), "bez CSS klasa, slika i skripti");
            Assert.IsFalse(html.Contains("[R16]") || html.Contains(">Pravilo<"), "šifre pravila se ne prikazuju");
            // engleski: iste tabele sa engleskim kolonama
            var en = Izvestaj.Html(r, pravila, true);
            foreach (var k in new[] { ">No.<", ">Box<", ">Issue<", ">Correct entry (example)<" }) StringAssert.Contains(en, k);
        }

        [TestMethod]
        public void Potpis_iz_podesavanja()
        {
            var stari = Izvestaj.Potpis;
            try
            {
                Izvestaj.Potpis = new PotpisIzvestaja { Ime = "Petar Petrović", Telefon = "+381 27 123 456" };
                var telo = Izvestaj.Telo(Proveri(new Scenario()), pravila, false);
                StringAssert.Contains(telo, "S poštovanjem,\r\n\r\nPetar Petrović\r\nPriprema saobraćaja\r\nTel. +381 27 123 456\r\nKombinovani prevoz d.o.o.");
            }
            finally { Izvestaj.Potpis = stari; }
        }

        [TestMethod]
        public void Nema_tovarnog_lista()
        {
            var u = new UlazProvere { Dokumenti = { new Dokument { Tip = TipDokumenta.SpisakKola, Spisak = { new SpisakKola() } } } };
            var r = new Motor(pravila).Proveri(u);
            Assert.IsFalse(r.ImaTovarniList);
            StringAssert.Contains(Izvestaj.NemaTovarnogLista(pravila, false), "nije pronađen tovarni list");
        }
    }
}
