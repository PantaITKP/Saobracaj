using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Agent.CimProvera.Pravila;
using Saobracaj.Agent.CimProvera.Radionica;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>
    /// v3.3.0 (PROMPT_v3.3.0, prvi dan na pravom saobraćaju 30.11.): A – dosije po sadržaju (opšti naslovi), B – CIT 7 (znaci veze, čekajući), D – poljski spisak
    /// i tekst PDF-a, E – spiskovi različitih vozova, F – vozila na sopstvenim točkovima, MRN, G – K501, H – Niš (ŽS …), prazna kola, I – događaji.
    /// </summary>
    [TestClass]
    public class V330Tests
    {
        private const string Prilozi = @"C:\Users\Stefan\Desktop\Testiranje\_Provera_3.3\_prilozi\";

        // ------------------------------------------------------------------------------------------- A

        [TestMethod]
        public void A_opsti_naslovi()
        {
            foreach (var n in new[] { "Najava voza", "RE: Status najave", "Dokumentacija", "instrukcije", "CIM instrukcije", "Slike", "", "RE:", "voy 2025", "CIM" })
                Assert.IsTrue(Dosije.OpstiNaslov(Dosije.Naslov(n)), n);
            Assert.IsFalse(Dosije.OpstiNaslov(Dosije.Naslov("Dokumentacija za voz 279 Zrenjanin F")));
            Assert.IsFalse(Dosije.OpstiNaslov(Dosije.Naslov("UPDATE / Gdynia Port - Surcin (Serbia) loaded train SURC 015")));
        }

        [TestMethod]
        public void A_brojevi_vozova_iz_imena_fajla()
        {
            CollectionAssert.AreEquivalent(new[] { "144" }, Dosije.Vozovi("144.1.E-KP-08-26-CIT7.3.pdf").ToList());
            CollectionAssert.AreEquivalent(new[] { "144" }, Dosije.Vozovi("Poggio Rusco - Subotica from the train no. ex144 (CFI, SŽ, HŽ, KP).xlsx").ToList());
            CollectionAssert.AreEquivalent(new[] { "130" }, Dosije.Vozovi("CUV for the train no. ex130 Poggio Rusco - Subotica_singed.pdf").ToList());
            Assert.IsTrue(Dosije.Vozovi("1.CUV_144_1_.pdf").Contains("144"));
            Assert.IsTrue(Dosije.Vozovi("San Martino di Lupari - Prigrevica from the train no. ex 268 (EVM, SŽ, HŽC, KP).xlsx").Contains("268"));
            Assert.AreEqual(0, Dosije.Vozovi("Najava voza 30.11.2026").Count, "datum nije voz");
        }

        private static Dokument List(string fajl, string r62Broj, string r1, string r4, string r16, string r10)
        {
            var c = new CimList();
            c.R62.Zemlja = r62Broj.Length > 0 ? "83" : ""; c.R62.Stanica = r62Broj.Length > 0 ? "053082" : ""; c.R62.Preduzece = r62Broj.Length > 0 ? "2183" : ""; c.R62.Broj = r62Broj;
            c.R1.Naziv = r1; c.R1.Tekst = r1; c.R4.Naziv = r4; c.R4.Tekst = r4; c.R16.Tekst = r16; c.R16.Mesto = r16; c.R10.Tekst = r10; c.R10.Stanica = r10;
            return new Dokument { Tip = TipDokumenta.Cim, Fajl = fajl, Cim = { c }, Izvor = "tekst" };
        }

        [TestMethod]
        public void A_opsti_naslov_ne_spaja_razlicite_vozove()
        {
            var d = new Dosije();
            var t0 = new DateTime(2026, 11, 30, 13, 25, 0);
            var m1 = new MailZaDosije { Oznaka = "UID 1624", Naslov = "Najava voza", Vreme = t0 };
            var docs1 = new List<Dokument> { List("1.CUV_144_1_.pdf", "", "BORSARI", "KONZUL", "POGGIO RUSCO", "SUBOTICA") };
            d.Zapamti(null, m1, docs1, null);
            // UID 1633 – drugi voz (ex130), isti opšti naslov „Najava voza“
            var m2 = new MailZaDosije { Oznaka = "UID 1633", Naslov = "Najava voza", Vreme = t0.AddMinutes(10) };
            var p = d.Nadji(m2, new List<Dokument> { List("CUV for the train no. ex130 Poggio Rusco - Subotica_singed.pdf", "02527", "X", "GEBI", "POGGIO RUSCO", "SUBOTICA") }, out var razlog);
            Assert.IsNull(p, "opšti naslov sam ne spaja – " + razlog);
        }

        [TestMethod]
        public void A_overena_verzija_samo_uz_isti_r62_ili_iste_strane()
        {
            var zapis = new Dosije.ListZapis { R62 = "830530822183025270", Posiljalac = "x", Primalac = "gebi", Otpravna = "poggio rusco", Uputna = "subotica", BrojKola = 28 };
            var gdynia = List("CIM+MRN+INVOICE 260712-13.pdf", "", "NTA SPOLKA Z O.O.", "MILSPED DOO BEOGRAD", "GDYNIA PORT-ZMPG", "SURCIN SERBIA").Cim[0];
            Assert.IsFalse(Dosije.IstiListPoSadrzaju(zapis, gdynia, out var z), z);
            var drugiR62 = List("a.pdf", "99999", "x", "gebi", "poggio rusco", "subotica").Cim[0];
            Assert.IsFalse(Dosije.IstiListPoSadrzaju(zapis, drugiR62, out _), "različit r62");
        }

        // ------------------------------------------------------------------------------------------- B

        [TestMethod]
        public void B_r8_bez_cifre_nije_znak_veze_cit7()
        {
            var z = new Cit7Zahtev { Tekst = "POGGIO RUSCO … Box 10 PRIGREVICA", Posiljalac = "BORSARI E. & C. S.R.L., Via di Mezzo", Primalac = "KONZUL D.O.O., Novi Sad" };
            var vagoni2 = new ZapisLista { Fajl = "VAGONI2.pdf", R8 = "POGGIO RUSCO", R1 = "jjzo 1jE", R4 = "02173300363" };
            var osnov = new List<string>();
            Assert.AreEqual(0, Cit7Provera.Bodovi(z, vagoni2, osnov, new List<ZapisLista> { vagoni2 }, "144.1.E-KP-08-26-CIT7.3.pdf"));
            var cuv144 = new ZapisLista { Fajl = "1.CUV_144_1_.pdf", R1 = "BORSARI E. & C. S.R.L., Nonantola", R4 = "KONZUL D.O.O., Stevana Musića 1" };
            osnov.Clear();
            Assert.IsTrue(Cit7Provera.Bodovi(z, cuv144, osnov, new List<ZapisLista> { cuv144 }, "144.1.E-KP-08-26-CIT7.3.pdf") >= 100, string.Join(", ", osnov));
        }

        [TestMethod]
        public void B_cit7_r62_sa_brojem_a_list_bez_broja()
        {
            var z = new Cit7Zahtev { Zemlja = "83", Stanica = "032003", Preduzece = "2287", Broj = "000467" };
            var cuv = new ZapisLista { Fajl = "doc..pdf", Zemlja = "83", Stanica = "032003", Preduzece = "2287", Broj = "" };
            var osnov = new List<string>();
            Assert.IsTrue(Cit7Provera.Bodovi(z, cuv, osnov, new List<ZapisLista> { cuv }, "doc..pdf") >= 60, "1608: CIT 7 Box 10 Sombor za CUV Portogruaro bez broja otpravljanja");
        }

        [TestMethod]
        public void B_drugi_broj_voza_je_suprotan_znak()
        {
            var z = new Cit7Zahtev { Posiljalac = "BORSARI", Primalac = "KONZUL" };
            Assert.IsTrue(Cit7Provera.SuprotanZnak(z, new ZapisLista { Fajl = "CUV for the train no. ex130.pdf" }, "144.1.E-KP-08-26-CIT7.3.pdf"));
            Assert.IsFalse(Cit7Provera.SuprotanZnak(z, new ZapisLista { Fajl = "1.CUV_144_1_.pdf" }, "144.1.E-KP-08-26-CIT7.3.pdf"));
        }

        // ------------------------------------------------------------------------------------------- D

        private const string Wykaz = "51 600361 2151 558643 12 24 10:46 5860061966 NTA SPÓŁKA Z O.O.\n1 2151 2469450 0 2 26928 15000 41928 4szt.NTA Gdynia gr:28,9 Papier\n"
                                     + "2 2151 2469148 0 2 26824 14750 41574 4szt.NTA Gdynia gr:28,9 Papier\nOSI: Ładownych: 70 MASA PRZESYŁKI: Netto: 953248 0 Razem: 70 Tara: 522450 0 Brutto: 1475698 0";

        [TestMethod]
        public void D_poljski_wykaz_wagonow()
        {
            var k = LokalniCitac.WykazWagonow(Wykaz);
            Assert.AreEqual(2, k.Count);
            Assert.AreEqual("215124694500", k[0].Broj);
            Assert.AreEqual(26928, k[0].NetoKg); Assert.AreEqual(15000, k[0].TaraKg); Assert.AreEqual(41928, k[0].BrutoKg);
            Assert.AreEqual(0, LokalniCitac.WykazWagonow("1 2151 2469450 1 2 26928 15000 41928").Count, "pogrešna kontrolna cifra");
            Assert.IsTrue(LokalniCitac.KolaSaMasama("21 51 2469 450-0  26928 15000 41928\n21 51 2469 148-0 26824 14750 41574\n21 51 2469 216-5 27400 15000 42400") >= 3);
        }

        [TestMethod]
        public void D_ucitan_ceo_pdf_1647()
        {
            var f = Prilozi + @"1647\CIM+MRN+INVOICE   260712-13.pdf";
            if (!File.Exists(f)) Assert.Inconclusive("nema " + f);
            var strane = PdfStrane.Procitaj(File.ReadAllBytes(f), null, 60);
            Assert.AreEqual(120, strane.Count, "tekst sa svih strana");
            var kola = strane.Take(9).SelectMany(s => LokalniCitac.WykazWagonow(s.Tekst)).Select(k => k.Broj).Distinct().ToList();
            Assert.AreEqual(35, kola.Count);
        }

        // ------------------------------------------------------------------------------------------- F

        [TestMethod]
        public void F_vozilo_na_sopstvenim_tockovima()
        {
            Assert.IsTrue(PosaoIzDokumenata.VoziloKaoRoba("8603", ""));
            Assert.IsTrue(PosaoIzDokumenata.VoziloKaoRoba("", "Elektromotorni voz EMU 02/03 na sopstvenim točkovima"));
            Assert.IsFalse(PosaoIzDokumenata.VoziloKaoRoba("2701", "ugalj"));
            Assert.AreEqual(310370, PosaoIzDokumenata.MasaVozila("270,370 / 40,000 / 310,370", 270370, null, null));
            Assert.AreEqual(270370, PosaoIzDokumenata.MasaVozila("270,370", 270370, null, null));
        }

        [TestMethod]
        public void F_mrn_iz_r99()
        {
            var c = new CimList(); c.R99.Tekst = "MRN 26SI000123456789A1 / izvoz";
            Assert.IsTrue(UpisUBazu.MrnLista(c).Contains("26SI000123456789A1"));
        }

        // ------------------------------------------------------------------------------------------- G – K501

        private static List<K501Blok> Blokovi1592() => new List<K501Blok>
        {
            new K501Blok { Tekst = "HBIS GROUP Serbia Iron & Steel d.o.o.\nBulevar Mihajla Pupina 6,\n11000 Beograd, Srbija\nOn behalf: ERMEWA", X = 0.15, Y = 0.10 },
            new K501Blok { Tekst = "Radinac", X = 0.49, Y = 0.11 },
            new K501Blok { Tekst = "IND. .kol. HBIS", X = 0.50, Y = 0.135 },
            new K501Blok { Tekst = "TATRAVAGONKA – BRATSTVO D.O.O. SUBOTICA", X = 0.15, Y = 0.17 },
            new K501Blok { Tekst = "Bikovacki put 2, 24000 Subotica, Srbija", X = 0.15, Y = 0.196 },
            new K501Blok { Tekst = "PRAZNA ‘P’ KOLA NHM-9922.", X = 0.14, Y = 0.25 },
            new K501Blok { Tekst = "KP UIC 3212", X = 0.14, Y = 0.28 },
            new K501Blok { Tekst = "Spisak kola, 14 Shims prazno.", X = 0.52, Y = 0.28 },
            new K501Blok { Tekst = "Industrijski kolosek TVB", X = 0.5, Y = 0.305 },
            new K501Blok { Tekst = "SUBOTICA", X = 0.14, Y = 0.39 },
            new K501Blok { Tekst = "14", X = 0.14, Y = 0.5 }, new K501Blok { Tekst = "Shimns", X = 0.18, Y = 0.5 },
            new K501Blok { Tekst = "PRAZNA ‘P’ PRIVATNA ZELEZNICKIH KOLA-", X = 0.29, Y = 0.5 }, new K501Blok { Tekst = "TARA:", X = 0.69, Y = 0.5 },
            new K501Blok { Tekst = "(VAGON) KAO PREVOZNO SREDSTVO", X = 0.3, Y = 0.527 }, new K501Blok { Tekst = "302,62", X = 0.69, Y = 0.527 },
            new K501Blok { Tekst = "NHM 9922.00,", X = 0.3, Y = 0.555 }, new K501Blok { Tekst = "SPISAK KOLA CIT-23 uz tovarni list", X = 0.32, Y = 0.583 },
            new K501Blok { Tekst = "302.62", X = 0.7, Y = 0.61 }, new K501Blok { Tekst = "KP 3212", X = 0.17, Y = 0.665 },
        };

        [TestMethod]
        public void G_k501_rtf_1592()
        {
            var bl = Blokovi1592();
            Assert.IsNotNull(K501Citac.Znaci("K501-14_Shimns_HBIS_Radinac_TVB_SU-08.12.2026..rtf", bl));
            var c = K501Citac.Procitaj(bl, "K501-14.rtf", out var opis);
            Assert.IsNotNull(c, string.Join("; ", opis));
            StringAssert.StartsWith(c.R1.Naziv, "HBIS GROUP");
            StringAssert.StartsWith(c.R4.Naziv, "TATRAVAGONKA");
            Assert.AreEqual("Radinac", c.R16.Mesto);
            Assert.AreEqual("SUBOTICA", c.R10.Stanica);
            Assert.AreEqual("9922", c.R24.Stavke[0].Sifra.Substring(0, 4));
            Assert.AreEqual("302620", c.R25.Tara);
            var n = K501Provera.Proveri(c, false);
            Assert.IsTrue(n.Any(x => x.Pravilo == "K27" && x.Tezina == Tezina.Greska), "KP UIC 3212 je prevoznik, ne platilac");
        }

        [TestMethod]
        public void G_k501_excel_1650()
        {
            var bl = new List<K501Blok>
            {
                new K501Blok { Tekst = "Platilac prevoznih troškova\nEurologSystem d.o.o Beograd.\n\nPrevoznik Kombinovani prevoz.", X = 0.1, Y = 0.6 },
                new K501Blok { Tekst = "Tagnpps 338707625293       20 320 kg", X = 0.1, Y = 0.7 },
                new K501Blok { Tekst = "EurologSystem doo\nKralja Milana 4/IV,\n11000 Beograd\nPIB 104029718", X = 0.1, Y = 0.1 },
                new K501Blok { Tekst = "Vrbas", X = 0.1, Y = 0.45 },
                new K501Blok { Tekst = " prazan privatni \"P\" vagon", X = 0.3, Y = 0.7 },
                new K501Blok { Tekst = "Novi Sad ranžirna", X = 0.6, Y = 0.1 },
                new K501Blok { Tekst = "Sunoko d.o.o.\nBulevar Oslobođenja 60,\n21000 Novi Sad\nPIB 103921820", X = 0.1, Y = 0.2 },
                new K501Blok { Tekst = "9922", X = 0.8, Y = 0.7 },
                new K501Blok { Tekst = "30.11.2026", X = 0.8, Y = 0.9 },
            };
            Assert.IsNotNull(K501Citac.Znaci("instrukcije prazn P vagon NS ranžirna - Vrbas 338707625293.xls", bl));
            var c = K501Citac.Procitaj(bl, "x.xls", out var opis);
            Assert.AreEqual("Novi Sad ranžirna", c.R16.Mesto, string.Join("; ", opis));
            Assert.AreEqual("Vrbas", c.R10.Stanica);
            StringAssert.StartsWith(c.R1.Naziv, "EurologSystem");
            StringAssert.StartsWith(c.R4.Naziv, "Sunoko");
            Assert.AreEqual(1, c.R18.Stavke.Count);
            Assert.AreEqual("20320", c.R25.Tara);
            StringAssert.StartsWith(K501Provera.Platilac(c.R7.Tekst), "EurologSystem");
            Assert.IsFalse(K501Provera.Proveri(c, false).Any(x => x.Pravilo == "K27"));
        }

        [TestMethod]
        public void G_k501_okviri_pravog_xls()
        {
            var f = Prilozi + @"1650\instrukcije prazn P vagon NS ranžirna - Vrbas 338707625293.xls";
            if (!File.Exists(f)) Assert.Inconclusive("nema " + f);
            var bl = K501Citac.OkviriExcela(File.ReadAllBytes(f));
            Assert.IsTrue(bl.Count >= 8);
            var c = K501Citac.Procitaj(bl, f, out var opis);
            Assert.IsNotNull(c);
            Assert.AreEqual("Vrbas", c.R10.Stanica, string.Join("; ", opis));
            StringAssert.Contains(c.R16.Mesto, "Novi Sad");
        }

        [TestMethod]
        public void G_k27_strana_stanica()
        {
            var c = new CimList { Sablon = K501Citac.Sablon };
            c.R7.Tekst = "Platilac prevoznih troškova: Eurolog d.o.o."; c.R16.Mesto = "Kelebia"; c.R16.SifraStanice = "55 12740-7"; c.R10.Stanica = "Subotica";
            Assert.IsTrue(K501Provera.Proveri(c, false).Any(x => x.Pravilo == "KSRB" && x.Tezina == Tezina.Greska));
        }

        // ------------------------------------------------------------------------------------------- H

        [TestMethod]
        public void H1_stanica_u_zagradi()
        {
            Assert.AreEqual("NIŠ RANŽIRNA", PosaoIzDokumenata.StanicaUZagradi("MBOX TERMINALS, NIS (ŽS NIŠ RANŽIRNA)"));
            Assert.IsNull(PosaoIzDokumenata.StanicaUZagradi("Bar (Montenegro)"));
        }

        // ------------------------------------------------------------------------------------------- I

        private static readonly DateTimeOffset Dan = new DateTimeOffset(2026, 11, 30, 12, 43, 0, TimeSpan.FromHours(1));

        [TestMethod]
        public void I_neizvestan_polazak_nije_dogadjaj_1485()
        {
            var d = IzvlacenjeDogadjaja.Izvuci("Re: Lukavac02 (NHM 2836)", "The train driver scheduled for tomorrow evening's departure has gone on sick leave.\n\nWe will revise the plan tomorrow morning and inform you during the course of the morning regarding the handover.",
                new DateTimeOffset(2026, 11, 29, 23, 59, 0, TimeSpan.FromHours(1)), "trainhungary.hu");
            Assert.IsFalse(d.Any(x => x.Tip == "POLAZAK" || x.Tip == "ETA" || x.Tip == "ETD"), string.Join(", ", d.Select(x => x.Tip + " " + x.VremeTekst)));
        }

        [TestMethod]
        public void I_eta_bez_vremena_nije_dogadjaj()
        {
            Assert.IsFalse(IzvlacenjeDogadjaja.Izvuci("x", "ETA Slovakia.", Dan, "epcargo.cz").Any(x => x.Tip == "ETA"));
            Assert.IsFalse(IzvlacenjeDogadjaja.Izvuci("x", "The train will arrive today.", Dan, "x.com").Any(x => x.Tip == "ETA"));
            Assert.IsTrue(IzvlacenjeDogadjaja.Izvuci("x", "ETA Subotica 01.12.2026 at 14:00.", Dan, "x.com").Any(x => x.Tip == "ETA"));
        }

        [TestMethod]
        public void I_ocekivano_vreme_prijema_1608()
        {
            var d = IzvlacenjeDogadjaja.Izvuci("voy 2025", "Očekivano vreme prijema 03.12.2026 u 15:30.", Dan, "kprevoz.co.rs");
            var eta = d.FirstOrDefault(x => x.Tip == "ETA");
            Assert.IsNotNull(eta, string.Join(", ", d.Select(x => x.Tip)));
            Assert.AreEqual(new DateTime(2026, 12, 3, 15, 30, 0), eta.Vreme.Value.DateTime);
        }

        [TestMethod]
        public void I_zona_bez_izricite_je_cet()
        {
            Assert.AreEqual("CET", IzvlacenjeDogadjaja.Zona("ETA 02.12 14:00", "cfr.ro", "ro"));
            Assert.AreEqual("EET", IzvlacenjeDogadjaja.Zona("ETA 02.12 14:00 EET", "cfr.ro", "ro"));
        }
    }
}
