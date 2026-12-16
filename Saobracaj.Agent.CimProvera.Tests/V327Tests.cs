using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MimeKit;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Agent.CimProvera.Pravila;
using Saobracaj.Agent.CimProvera.Radionica;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>
    /// v3.2.7 (PROMPT_v3.2.7, rad agenta 28–29.11.): A – udvostručen posao 1963 (isti list pod drugim ključem), B – događaji (molbe na srpskom, vreme ETA,
    /// očekivano ≠ dolazak, spreman ≠ polazak, naslov, potpis), C – Word domaći ŽS tovarni list, D – uputstvo za prevoz, E – dužina, INTERNO bez izmena, 1854.
    /// </summary>
    [TestClass]
    public class V327Tests
    {
        private const string UlazG2 = @"C:\Users\Stefan\Desktop\Testiranje\_Provera_3.2\_ulaz_3.2.7_G2\";

        // ------------------------------------------------------------------------------------------- A

        private static Dictionary<string, object> Posao(object kola, object neto, object tara, object bruto) =>
            new Dictionary<string, object> { ["BrojKola2"] = kola, ["Neto2"] = neto, ["Tara2"] = tara, ["Bruto2"] = bruto };

        [TestMethod]
        public void A_dvostruka_kola_uz_spisak_starog_broja_se_ne_upisuju()
        {
            // 1963: 27 → 54 kola, neto 1.526,82 → 3.053,64, tara 580,26 → 580,84, bruto 2.107,08 → 2.109,187; spisak (teretnica 1827) ima 27 kola
            var stari = Posao(27, 1526.820m, 580.260m, 2107.080m);
            var novi = Posao(54, 3053.640m, 580.840m, 2109.187m);
            var promene = new List<string> { "BrojKola2", "Neto2", "Tara2", "Bruto2" };
            var z = UpisUBazu.ZastitaKolaIMasa(stari, novi, promene, g => g == 2 ? 27 : (int?)null);
            CollectionAssert.AreEquivalent(promene, z.Select(x => x.kolona).ToList());
            StringAssert.Contains(z[0].zasto, "tačno dvostruko");
        }

        [TestMethod]
        public void A_mase_koje_se_ne_slazu_se_ne_upisuju()
        {
            var stari = Posao(27, 1526.820m, 580.260m, 2107.080m);
            // bez spiska: kola 54 se ne blokiraju zbog dvostrukog broja, ali mase se ne slažu (bruto 2.109,187 ≠ 3.053,64 + 580,84)
            var z = UpisUBazu.ZastitaKolaIMasa(stari, Posao(54, 3053.640m, 580.840m, 2109.187m), new List<string> { "BrojKola2", "Neto2", "Tara2", "Bruto2" }, g => null);
            CollectionAssert.AreEquivalent(new[] { "Neto2", "Tara2", "Bruto2" }, z.Select(x => x.kolona).ToList());
            StringAssert.Contains(z[0].zasto, "mase se ne slažu");
            // usklađene mase (razlika ≤ 0,5 t) i obična izmena kola – upisuje se
            Assert.AreEqual(0, UpisUBazu.ZastitaKolaIMasa(stari, Posao(28, 1580.000m, 601.000m, 2181.300m), new List<string> { "BrojKola2", "Neto2", "Tara2", "Bruto2" }, g => 27).Count);
            // promena samo jedne mase koja kvari zbir
            Assert.AreEqual(1, UpisUBazu.ZastitaKolaIMasa(stari, Posao(27, 1526.820m, 580.260m, 2200.000m), new List<string> { "Bruto2" }, g => 27).Count);
            Assert.AreEqual(0, UpisUBazu.ZastitaKolaIMasa(stari, Posao(27, 1526.820m, 580.260m, 2109.187m), new List<string> { "Bruto2" }, g => 27).Count, "2,1 t je ispod 0,5 % bruta");
        }

        // ------------------------------------------------------------------------------------------- B

        private static List<Dogadjaj> Iz(int uid)
        {
            var eml = UlazG2 + "UID_" + uid + ".eml";
            if (!File.Exists(eml)) Assert.Inconclusive("Nema testnog maila: " + eml);
            var m = MimeMessage.Load(eml);
            return IzvlacenjeDogadjaja.Izvuci(m.Subject, ObradaPoruke.TeloMaila(m), m.Date, (m.From.Mailboxes.FirstOrDefault()?.Address ?? "").Split('@').Last());
        }

        private static bool Vremenski(Dogadjaj d) => d.Tip == "ETA" || d.Tip == "ETD" || d.Tip == "DOLAZAK" || d.Tip == "POLAZAK";

        [TestMethod]
        public void B_molbe_na_srpskom_nisu_dogadjaj()
        {
            Assert.IsTrue(IzvlacenjeDogadjaja.PitanjeIliMolba("Zamolio bih za informaciju ETA Subotica"));
            Assert.IsTrue(IzvlacenjeDogadjaja.PitanjeIliMolba("Molim vas za ETA Dimitrovgrad čim budete znali."));
            Assert.IsTrue(IzvlacenjeDogadjaja.PitanjeIliMolba("Javite ETA Subotica."));
            Assert.IsTrue(IzvlacenjeDogadjaja.PitanjeIliMolba("Možete li poslati ETA"));
            Assert.IsTrue(IzvlacenjeDogadjaja.PitanjeIliMolba("Kérem az ETA-t Szabadkára"));
            Assert.IsTrue(IzvlacenjeDogadjaja.PitanjeIliMolba("Bitte um ETA Subotica"));
            Assert.IsTrue(IzvlacenjeDogadjaja.PitanjeIliMolba("We'll send an update later about the train regarding when we can hand it over in Subotica."));
            Assert.IsFalse(IzvlacenjeDogadjaja.PitanjeIliMolba("Prazan voz je stigao u Dimitrovgrad."));
            Assert.IsFalse(IzvlacenjeDogadjaja.PitanjeIliMolba("Please be informed that the train arrived at Subotica at 10:00."));
            // 1422 (pokvaren text/plain): bez ETA i bez broja voza iz potpisa
            var d = Iz(1422);
            Assert.IsFalse(d.Any(Vremenski), string.Join(" | ", d));
            Assert.IsFalse(d.Any(x => x.Tip == "BROJ_VOZA"), string.Join(" | ", d));
            d = Iz(1430);
            Assert.IsFalse(d.Any(x => x.Tip == "ETA"), string.Join(" | ", d));
            Assert.IsTrue(d.Any(x => x.Tip == "DOLAZAK" && x.MestoTekst == "Dimitrovgrad"), "„Prazan voz je stigao u Dimitrovgrad.“ ostaje: " + string.Join(" | ", d));
            Assert.IsFalse(Iz(1431).Any(Vremenski));
        }

        [TestMethod]
        public void B_vreme_ETA_iz_dela_recenice_sa_ETA()
        {
            var eta = Iz(1400).Single(x => x.Tip == "ETA");
            Assert.AreEqual("07:00", eta.VremeTekst);
            Assert.AreEqual("The drivers will be changed at approximately 05:00", IzvlacenjeDogadjaja.DeoRecenice("The drivers will be changed at approximately 05:00, and the ETA at Vrsac is around 07:00.", 5).Trim());
        }

        [TestMethod]
        public void B_ocekivano_spremno_i_naslov_nisu_dolazak_ni_polazak()
        {
            var d = Iz(1388);
            Assert.AreEqual(1, d.Count(x => x.Tip == "ETA"), string.Join(" | ", d));
            Assert.IsFalse(d.Any(x => x.Tip == "DOLAZAK"), string.Join(" | ", d));
            Assert.AreEqual(new DateTime(2026, 11, 29, 10, 0, 0), d.Single(x => x.Tip == "ETA").Vreme.Value.DateTime);
            Assert.IsFalse(Iz(1392).Any(Vremenski), "naslov „Arrival schedule in Constanta“");
            Assert.IsFalse(Iz(1393).Any(x => x.Tip == "POLAZAK"), "„ready for departure“");
        }

        [TestMethod]
        public void B_arrival_is_expected_je_ETA()
        {
            // krug „Re: Lukavac02 (NHM 2836)“ 14.11. 15:49 – u 3.2.6 DOLAZAK
            var d = IzvlacenjeDogadjaja.Izvuci("Re: Lukavac02 (NHM 2836)", "In this case, arrival in Subotica is expected tomorrow afternoon/evening.", new DateTimeOffset(2026, 11, 14, 15, 49, 0, TimeSpan.FromHours(1)), "cargo.ba");
            // v3.3.0 (I): „tomorrow afternoon/evening“ nema sat – nije ni ETA ni DOLAZAK
            Assert.IsFalse(d.Any(x => x.Tip == "ETA"), string.Join(" | ", d));
            Assert.IsFalse(d.Any(x => x.Tip == "DOLAZAK"), string.Join(" | ", d));
            var s = IzvlacenjeDogadjaja.Izvuci("Re: Lukavac02 (NHM 2836)", "In this case, arrival in Subotica is expected tomorrow at 16:00.", new DateTimeOffset(2026, 11, 14, 15, 49, 0, TimeSpan.FromHours(1)), "cargo.ba");
            Assert.IsTrue(s.Any(x => x.Tip == "ETA" && x.MestoTekst == "Subotica"), string.Join(" | ", s));
        }

        [TestMethod]
        public void B_broj_voza_nije_iz_adrese_ni_telefona()
        {
            Assert.IsTrue(IzvlacenjeDogadjaja.AdresaIliTelefon("M: +421 918 500 357"));
            Assert.IsTrue(IzvlacenjeDogadjaja.AdresaIliTelefon("BUDAMAR SOUTH s.r.o. | Horárska 12, 821 09 Bratislava, Slovak Republic"));
            Assert.IsTrue(IzvlacenjeDogadjaja.AdresaIliTelefon("E: krizov@budamarsouth.com"));
            Assert.IsFalse(IzvlacenjeDogadjaja.AdresaIliTelefon("Train 264E Subotica - Novi Sad"));
            Assert.IsFalse(IzvlacenjeDogadjaja.AdresaIliTelefon("kao voz 45660 Kelebija"));
        }

        // ------------------------------------------------------------------------------------------- C

        [TestMethod]
        public void C_Word_domaci_ZS_tovarni_list_po_sablonu()
        {
            // UID 1219 „LOKO CIM, BEOGRAD RANZ - SUBOTICA, PETROL 9922, 3 wg.docx“ – domaći ŽS tovarni list (ЗУТП) kao Word sa slikom obrasca
            var eml = UlazG2 + "UID_1219.eml";
            if (!File.Exists(eml)) Assert.Inconclusive("Nema testnog maila: " + eml);
            Prilozi.WordUPdf.UcitajKljuc();
            if (!Prilozi.WordUPdf.KljucUcitan) Assert.Inconclusive("Syncfusion ključ nije učitan (" + Prilozi.WordUPdf.StanjeKljuca + ")");
            var m = MimeMessage.Load(eml);
            var a = m.Attachments.OfType<MimePart>().First(x => (x.FileName ?? "").EndsWith(".docx", StringComparison.OrdinalIgnoreCase));
            byte[] b; using (var ms = new MemoryStream()) { a.Content.DecodeTo(ms); b = ms.ToArray(); }
            var i = ProveriLokalno(new[] { (a.FileName, b) }, "Jelena.Nikitovic@railcargo.com");
            var l = i.Provera.Listovi.Single(x => x.Cim != null);
            Assert.AreEqual("ZS-DOMACI", l.Cim.Sablon);
            StringAssert.Contains(l.Cim.R16.Tekst + l.Cim.R16.Mesto, "BEOGRAD RANZIRNA");
            StringAssert.Contains(l.Cim.R10.Tekst + l.Cim.R10.Stanica, "Subotica");
            StringAssert.Contains(l.Cim.R1.Tekst + l.Cim.R1.Naziv, "PETROL LPG");
            StringAssert.Contains(l.Cim.R4.Tekst + l.Cim.R4.Naziv, "Euro Gas");
            Assert.AreEqual(3, PosaoIzDokumenata.KolaIzLista(l.Cim).Count);
            StringAssert.Contains(l.Cim.R25.Tekst ?? "", "100.680");
        }

        [TestMethod]
        public void C_brojevi_kola_u_rasporedu_4_3_4_1()
        {
            var c = new CimList { R18 = new ListaRubrika { Status = StatusRubrike.Popunjeno, Tekst = "3784 781 3852-2 32.400 kg\n3387 791 6209-2 33.580 kg\n3387 791 6212-6 34.700 kg" } };
            CollectionAssert.AreEquivalent(new[] { "378478138522", "338779162092", "338779162126" }, PosaoIzDokumenata.KolaIzLista(c));
        }

        private static Ishod ProveriLokalno(IEnumerable<(string, byte[])> prilozi, string od)
        {
            var bd = AppDomain.CurrentDomain.BaseDirectory;
            var cfg = AgentConfig.Ucitaj();
            cfg.TessdataFolder = Path.Combine(bd, "tessdata"); cfg.SablonFajl = Path.Combine(bd, "sablon", "cim_sablon.json"); cfg.ObrasciFolder = Path.Combine(bd, "sablon", "obrasci");
            cfg.PravilaFolder = Path.Combine(bd, "pravila"); cfg.PravilaFajl = "cim_validation_rules.json"; cfg.StanjeFolder = Path.Combine(Path.GetTempPath(), "CimProveraTest", "stanje-v327");
            cfg.RezultatiFolder = ""; cfg.OcrJezici = "eng+deu+fra+srp_latn+srp"; cfg.OcrDodatniJezici = "hun+ita+ron+bul+slv+hrv";
            var pravila = PravilaSkup.Ucitaj(cfg.PravilaFolder, cfg.PravilaFajl, cfg.StanjeFolder, null);
            using (var c = new LokalniCitac(cfg, null, pravila.Kp))
                return new Obrada(pravila, c, null, cfg.PragPouzdanosti).Proveri(prilozi.ToArray(), od, false, new DateTime(2026, 11, 27), true);
        }

        // ------------------------------------------------------------------------------------------- D

        [TestMethod]
        public void D_uputstvo_za_prevoz()
        {
            const string k504 = "K-504 Popunjava pošiljatelj Teretni list CIM Vagonski list CUV 62 Identifikacija 16 MÁV Strecke: PSZ 77100113; ŽSR Strecke: 9009; Notfallnummer +421907701992";
            StringAssert.Contains(LokalniCitac.UputstvoZaPrevoz(k504, "K-504", "Transport instructions.pdf"), "uputstvo za prevoz");
            Assert.IsNotNull(LokalniCitac.UputstvoZaPrevoz("Instructions de transport – wagons vides", "Instructions de transport", "doc.pdf"));
            Assert.IsNotNull(LokalniCitac.UputstvoZaPrevoz("Uputstvo za prevoz praznih kola", "Uputstvo za prevoz", "a.pdf"));
            // pravi list: r62 ili brojevi kola – nije uputstvo i kada se fajl tako zove
            Assert.IsNull(LokalniCitac.UputstvoZaPrevoz("62 Identifikacija 72 16501 3212 123456", "", "Transport instructions.pdf"));
            Assert.IsNull(LokalniCitac.UputstvoZaPrevoz("wagon 33 87 7929 332-7", "", "Transport instructions.pdf"));
            Assert.IsNull(LokalniCitac.UputstvoZaPrevoz(k504, "K-504", "CIM 1060.pdf"));
            Assert.AreEqual("OSTALO", UpisUBazu.TipZaBazu(new[] { new Dokument { Tip = TipDokumenta.Uputstvo } }, "Transport instructions.pdf"));
        }

        // ------------------------------------------------------------------------------------------- E

        [TestMethod]
        public void E1_duzina_sa_spiska_ispod_1_posto_ostaje_prva()
        {
            // 2157: Duzina2 411,4 → 410 (SPISAK_KOLA)
            var r = UpisUBazu.DuzinaSaSpiska(new Dictionary<string, object> { ["Duzina2"] = 411.4m }, new Dictionary<string, object> { ["Duzina2"] = 410m }, 2);
            Assert.IsTrue(r.HasValue && r.Value.zadrzi, r?.tekst);
            r = UpisUBazu.DuzinaSaSpiska(new Dictionary<string, object> { ["Duzina2"] = 411.4m }, new Dictionary<string, object> { ["Duzina2"] = 380m }, 2);
            Assert.IsTrue(r.HasValue && !r.Value.zadrzi);
            StringAssert.Contains(r.Value.tekst, "veća od 1 %");
            Assert.IsNull(UpisUBazu.DuzinaSaSpiska(new Dictionary<string, object> { ["Duzina2"] = null }, new Dictionary<string, object> { ["Duzina2"] = 380m }, 2), "prazno – spisak popunjava");
        }

        [TestMethod]
        public void E2_bez_interne_poruke_kada_je_upis_istih_bez_izmena()
        {
            var iu = new IshodUpisa { IstihPoslova = 1 };
            iu.Interno.Add("r8 nije referenca: količinu težinu");
            Assert.IsTrue(ObradaPoruke.BezIzmena(iu));
            iu.Interno.Add("Posao 1963: grupa 2: broj kola 27 → 54 (tačno dvostruko) … – izmena nije upisana, ostaje ranija vrednost; proveriti.");
            Assert.IsFalse(ObradaPoruke.BezIzmena(iu), "odbijena izmena se javlja");
            Assert.IsFalse(ObradaPoruke.BezIzmena(new IshodUpisa { IzmenjenihPoslova = 1, Promene = { "posao 1: Neto1 1 → 2" } }));
            Assert.IsFalse(ObradaPoruke.BezIzmena(new IshodUpisa { NovihPoslova = 1 }));
        }

        [TestMethod]
        public void E4_Stanica2_iz_u_m_u_naslovu_i_kada_je_list_isti()
        {
            // odluka 29.11. (264F): „JCI i CIM  za voz 264 Sombor (u.m. Bukovački Salaši) - San Martin“ – Stanica2 = Bukovački salaši i kada je tovarni list isti
            var s = new Sifarnici();
            s.Stanice.Add(new StanicaZapis { Id = 311, Opis = "Sombor", Drzava = "SRB" });
            s.Stanice.Add(new StanicaZapis { Id = 67, Opis = "Bukovački salaši", Drzava = "SRB" });
            var pk = new Poklapanje(s.Pripremi());
            // v3.3.14 (B1, odluka korisnika 15.12. „Sid (U.M Kukujevci) → stanica je Sid“ – menja odluku 29.11.; potvrda za 264F je pitanje O1a):
            // utovarno mesto u zagradi iza naziva stanice nije Stanica2
            var r = PosaoIzDokumenata.Stanica2IzUm(pk, 311, "JCI i CIM  za voz 264 Sombor (u.m. Bukovački Salaši) - San Martin", "");
            Assert.IsFalse(r.HasValue);
            // samostalno „u.m. Bukovački Salaši“ (bez stanice ispred) i dalje daje utovarno mesto
            var r2 = PosaoIzDokumenata.Stanica2IzUm(pk, 311, "JCI i CIM za voz 264, u.m. Bukovački Salaši - San Martin", "");
            Assert.IsTrue(r2.HasValue);
            Assert.AreEqual(67, r2.Value.st.Id);
            // bez „u.m.“ (mesto u zagradi) – izuzetak ne važi; ni kada je u.m. ista stanica kao otpravna
            Assert.IsNull(PosaoIzDokumenata.Stanica2IzUm(pk, 311, "Dokumentacija za voz 264 Sombor (Bukovački Salaši)", ""));
            Assert.IsNull(PosaoIzDokumenata.Stanica2IzUm(pk, 67, "voz 264 (u.m. Bukovački Salaši)", ""));
        }

        [TestMethod]
        public void E3_ocr_sum_nije_broj_kola_serije()
        {
            // 1854 (UID 1087): kraj r21 „KRAJ POCHODZENIA TOWARU POLSKA / #   j   2   Lag)“ je dao 2 kola
            Assert.AreEqual(0, PosaoIzDokumenata.BrojKolaIzOpisa("KRAJ POCHODZENIA TOWARU POLSKA\n#   j   2   Lag)"));
            Assert.AreEqual(32, PosaoIzDokumenata.BrojKolaIzOpisa("32 Uagps"));
            Assert.AreEqual(20, PosaoIzDokumenata.BrojKolaIzOpisa("20 Res"));
        }
    }
}
