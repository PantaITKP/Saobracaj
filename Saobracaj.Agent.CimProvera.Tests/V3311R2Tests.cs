using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MimeKit;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Agent.CimProvera.Pravila;
using Saobracaj.Agent.CimProvera.Radionica;
using Saobracaj.Common;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>
    /// v3.3.11 (PRAVILA_PROVERA_3.3.11, drugi krug): automatski dokaz za pravila koja su do sada bila „delimično“ (kod bez testa):
    /// #29, #34, #51, #80, #84, #86, #111, #112, #119, #120, #126, #131, #133, #134. Bez baze (šifarnici u memoriji, privremeni folder za stanje).
    /// Testovi sa kategorijom „Otvoreno“ opisuju ono što kod još ne radi (ne menja se kod proizvodnje).
    /// </summary>
    [TestClass]
    public class V3311R2Tests
    {
        private static PravilaSkup pravila;

        [ClassInitialize]
        public static void Init(TestContext _)
        {
            var put = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "pravila", "cim_validation_rules.json");
            pravila = PravilaSkup.IzTeksta(File.ReadAllText(put), put);
        }

        // ------------------------------------------------------------------------------------------- pomoćno

        private static CimList List(string otp, string otpSifra, string up, string upSifra, string r13, string[] r57)
        {
            var c = new CimList();
            c.R16 = new Preuzimanje { Status = StatusRubrike.Popunjeno, Mesto = otp, SifraStanice = otpSifra, Tekst = otp };
            c.R10 = new MestoIsporuke { Status = StatusRubrike.Popunjeno, Stanica = up, SifraStanice = upSifra, Tekst = up };
            c.R13 = new ListaRubrika { Status = StatusRubrike.Popunjeno, Tekst = r13 };
            c.R57 = new PrevozniciRubrika { Status = StatusRubrike.Popunjeno, Tekst = string.Join("\n", r57) };
            foreach (var x in r57) { var d = x.Split(new[] { ' ' }, 3); c.R57.Prevoznici.Add(new Model.Prevoznik { Sifra = d[0], Naziv = d[1], Deonica = d.Length > 2 ? d[2] : "" }); }
            c.R1 = new Model.Strana { Status = StatusRubrike.Popunjeno, Naziv = "Pošiljalac doo" };
            c.R4 = new Model.Strana { Status = StatusRubrike.Popunjeno, Naziv = "Primalac doo" };
            c.R8 = new TekstRubrika { Status = StatusRubrike.Popunjeno, Tekst = "Train no: 999" };
            c.R62 = new Identifikacija { Zemlja = "72", Stanica = "16509", Preduzece = "3212", Broj = "16150-0", Status = StatusRubrike.Popunjeno };
            return c;
        }

        private static RezultatProvere ProveriCim(CimList c, string izvor, DateTime referentni) =>
            new Motor(pravila).Proveri(new UlazProvere
            {
                Dokumenti = new List<Dokument> { new Dokument { Tip = TipDokumenta.Cim, Fajl = "cim.pdf", Izvor = izvor, Strane = { 1 }, Cim = { c } } },
                RezimKp = "kp", ReferentniDatum = referentni, Prag = 0.7,
            });

        private static string Opis(IEnumerable<Nalaz> n) => string.Join(" | ", n.Select(x => x.Pravilo + " r" + x.Rubrika + " " + x.Tezina + (x.SamoInterno ? " (INTERNO)" : "") + ": " + x.Tekst));

        // ------------------------------------------------------------------------------------------- #29 posao sa najavom / ručnim izmenama ostaje

        /// <summary>
        /// #29: posao sa NajavaID ili ručnim izmenama je posao koji ostaje (keep), drugi mu se pripaja (PlanSpajanja). Plan spajanja ne sme da dira
        /// NajavaID posla koji ostaje, ni njegova ručno menjana polja; prazna zajednička polja se popunjavaju iz pripojenog posla, grupa postaje STIGLA.
        /// Napomena: sam izbor „koji ostaje“ (ostaje = zaštićen ? … ) je u <c>ProveriParove</c> i čita bazu – ovde se proverava čisti deo (plan kolona).
        /// </summary>
        [TestMethod]
        public void A_par_sa_NajavaID_zadrzava_posao_sa_najavom_kao_keep()
        {
            var keep = new Dictionary<string, object>
            {
                ["ID"] = 4100, ["NajavaID1"] = 9001, ["NajavaID2"] = null, ["Stanica2ID"] = 246, ["PlatilacID"] = 1580, ["BrojPonude"] = null,
                ["OtpravnaID"] = 441, ["UputnaID"] = 246, ["BrojKola1"] = 20, ["BrojKola2"] = null, ["Neto2"] = null, ["Bruto2"] = null, ["Stanica3ID"] = null,
                ["PosiljalacID2"] = null, ["PrimalacID2"] = null,
            };
            var drop = new Dictionary<string, object>
            {
                ["ID"] = 4101, ["NajavaID1"] = null, ["NajavaID2"] = 9555, ["Stanica2ID"] = 246, ["PlatilacID"] = 2669, ["BrojPonude"] = "15/26",
                ["OtpravnaID"] = 246, ["UputnaID"] = 9001, ["BrojKola1"] = null, ["BrojKola2"] = 20, ["Neto2"] = 1200.5m, ["Bruto2"] = 1650.5m, ["Stanica3ID"] = 381,
                ["PosiljalacID2"] = 2669, ["PrimalacID2"] = 2233,
            };
            var poruke = new List<string>();
            var plan = UpisUBazu.PlanSpajanja(keep, drop, 2, new HashSet<string> { "PlatilacID" }, (c, v) => Convert.ToString(v), poruke, new Dictionary<string, string>());
            var opis = string.Join(", ", plan.Select(kv => kv.Key + "=" + kv.Value));
            Assert.IsFalse(plan.ContainsKey("NajavaID1") || plan.ContainsKey("NajavaID2"), "NajavaID posla koji ostaje se nikad ne menja spajanjem: " + opis);
            Assert.IsFalse(plan.ContainsKey("PlatilacID"), "ručno menjan platilac posla koji ostaje se ne dira: " + opis);
            Assert.AreEqual("15/26", plan["BrojPonude"], "prazno zajedničko polje se popunjava iz pripojenog posla");
            Assert.AreEqual(20, plan["BrojKola2"]); Assert.AreEqual(1650.5m, plan["Bruto2"]); Assert.AreEqual(381, plan["Stanica3ID"]);
            Assert.AreEqual(9001, plan["UputnaID"], "uputna odlaska prelazi na posao koji ostaje");
            Assert.AreEqual("STIGLA", plan["StanjeGrupe2"]);
            Assert.IsFalse(plan.ContainsKey("OtpravnaID") || plan.ContainsKey("BrojKola1"), "grupa 1 posla koji ostaje se ne dira: " + opis);
            // kontrola: bez ručne izmene platilac nije zaštićen, ali ni tada nije prazan – zajednička kolona se popunjava samo kada je prazna
            var plan2 = UpisUBazu.PlanSpajanja(keep, drop, 2, new HashSet<string>(), (c, v) => Convert.ToString(v), new List<string>(), null);
            Assert.IsFalse(plan2.ContainsKey("PlatilacID"), "platilac posla koji ostaje (1580) ostaje i bez ručne izmene – nije prazan");
        }

        // ------------------------------------------------------------------------------------------- #34 CIT 7 čeka svoj list

        /// <summary>#34: CIT 7 bez veze ide u stanje\cit7_cekaju.json; kada u kasnijem mailu stigne list (ista r62), vezuje se i uklanja iz čekajućih; stariji od 30 dana ispada.</summary>
        [TestMethod]
        public void Cit7_bez_veze_ide_u_cekajuce_i_vezuje_se_kada_stigne_list()
        {
            var folder = Path.Combine(Path.GetTempPath(), "V3311R2_cit7_" + Guid.NewGuid().ToString("N"));
            try
            {
                // 1) mail 1: samo CIT 7 (r62 80 101287 3127 12345-6), lista nema – čeka
                var z = new Cit7Zahtev { Zemlja = "80", Stanica = "101287", Preduzece = "3127", Broj = "12345-6", Posiljalac = "Pošiljalac GmbH", Primalac = "Primalac doo",
                    Izmene = { new Cit7Izmena { Rubrika = "4", Vrednost = "GRANEXPORT D.O.O., Pančevo" } } };
                var r1 = new RezultatProvere { Dokumenti = { new Dokument { Tip = TipDokumenta.Cit7, Fajl = "CIT7.pdf", Izvor = "tekst", Cit7 = z } } };
                var c1 = Cit7Provera.Proveri(r1, new List<ZapisLista>(), new DateTime(2026, 12, 10), "mail 1").Single();
                Assert.IsNull(c1.Veza, "nema lista – CIT 7 nije vezan");
                c1.Ceka = true;   // upis (UpisVoza) označava nevezan CIT 7 kao čekajući
                var (dod, ukl) = CekajuciCit7.Azuriraj(folder, new[] { c1 }, r1, "UID 100", DateTime.Now);
                Assert.AreEqual((1, 0), (dod, ukl));
                Assert.IsTrue(File.Exists(Path.Combine(folder, CekajuciCit7.ImeFajla)), "stanje\\cit7_cekaju.json");
                var cekaju = CekajuciCit7.Ucitaj(folder);
                Assert.AreEqual(1, cekaju.Count);
                Assert.AreEqual("12345-6", cekaju[0].Z.Broj);
                // isti CIT 7 istog maila se ne dodaje dvaput
                Assert.AreEqual((0, 0), CekajuciCit7.Azuriraj(folder, new[] { c1 }, r1, "UID 100", DateTime.Now));

                // 2) mail 2: stiže tovarni list sa istom r62 – čekajući CIT 7 se vezuje za njega
                var cim = new CimList { R62 = new Identifikacija { Zemlja = "80", Stanica = "101287", Preduzece = "3127", Broj = "12345-6", Status = StatusRubrike.Popunjeno } };
                var dok = new Dokument { Tip = TipDokumenta.Cim, Fajl = "CIM_HER-SAD.pdf", Izvor = "tekst", Cim = { cim } };
                var r2 = new RezultatProvere { Dokumenti = { dok }, Listovi = { new RezultatLista { Dokument = dok, Cim = cim } } };
                var c2 = Cit7Provera.Proveri(r2, new List<ZapisLista>(), new DateTime(2026, 12, 12), "mail 2", cekaju).Single();
                Assert.AreEqual("UID 100", c2.CekajuciIzMaila);
                Assert.IsNotNull(c2.Veza);
                Assert.AreEqual("CIM_HER-SAD.pdf", c2.Veza.Fajl);
                Assert.IsTrue(c2.Osnov.Any(x => x.Contains("identifikacija r62")), string.Join(", ", c2.Osnov));
                Assert.IsTrue(c2.Napomene.Any(x => x.StartsWith("Čekajući CIT 7 iz UID 100")), string.Join(" | ", c2.Napomene));
                // primenjen na posao → uklanja se iz čekajućih
                c2.PrimenjenNaPosao = 4050;
                Assert.AreEqual((0, 1), CekajuciCit7.Azuriraj(folder, new[] { c2 }, r2, "UID 101", DateTime.Now));
                Assert.AreEqual(0, CekajuciCit7.Ucitaj(folder).Count);

                // kontrola: list druge r62 ne vezuje čekajući CIT 7
                var drugi = new CimList { R62 = new Identifikacija { Zemlja = "80", Stanica = "101287", Preduzece = "3127", Broj = "99999-1", Status = StatusRubrike.Popunjeno } };
                var dok3 = new Dokument { Tip = TipDokumenta.Cim, Fajl = "CIM_drugi.pdf", Izvor = "tekst", Cim = { drugi } };
                var r3 = new RezultatProvere { Dokumenti = { dok3 }, Listovi = { new RezultatLista { Dokument = dok3, Cim = drugi } } };
                Assert.AreEqual(0, Cit7Provera.Proveri(r3, new List<ZapisLista>(), new DateTime(2026, 12, 12), "mail 3", cekaju).Count, "druga r62 – CIT 7 i dalje čeka");

                // 30 dana: pri čuvanju ispada CIT 7 stariji od 30 dana
                CekajuciCit7.Sacuvaj(folder, new List<CekajuciCit7>
                {
                    new CekajuciCit7 { Fajl = "star.pdf", IzMaila = "UID 1", Vreme = DateTime.Now.AddDays(-31), Z = z },
                    new CekajuciCit7 { Fajl = "nov.pdf", IzMaila = "UID 2", Vreme = DateTime.Now.AddDays(-29), Z = z },
                });
                CollectionAssert.AreEqual(new[] { "nov.pdf" }, CekajuciCit7.Ucitaj(folder).Select(x => x.Fajl).ToArray());
            }
            finally { try { Directory.Delete(folder, true); } catch { } }
        }

        /// <summary>#34 (PROMPT 3.3.11 R2): CIT 7 koji 30 dana nije našao svoj list ne nestaje tiho – uklanja se iz čekajućih uz INTERNO poruku.</summary>
        [TestMethod, TestCategory("V3311")]
        public void R2_34_CIT7_posle_30_dana_bez_lista_daje_INTERNO()
        {
            var folder = Path.Combine(Path.GetTempPath(), "cit7_istekli_" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(folder);
                var sada = new DateTime(2026, 12, 12, 16, 0, 0);
                var z = new Cit7Zahtev();
                File.WriteAllText(Path.Combine(folder, CekajuciCit7.ImeFajla), Newtonsoft.Json.JsonConvert.SerializeObject(new List<CekajuciCit7>
                {
                    new CekajuciCit7 { Fajl = "star.pdf", IzMaila = "UID 1", Vreme = sada.AddDays(-31), Z = z },
                    new CekajuciCit7 { Fajl = "nov.pdf", IzMaila = "UID 2", Vreme = sada.AddDays(-29), Z = z },
                }));
                var poruke = CekajuciCit7.UkloniIstekle(folder, sada);
                Assert.AreEqual(1, poruke.Count, string.Join(" | ", poruke));
                StringAssert.Contains(poruke[0], "star.pdf");
                StringAssert.Contains(poruke[0], "30 dana");
                CollectionAssert.AreEqual(new[] { "nov.pdf" }, CekajuciCit7.Ucitaj(folder).Select(x => x.Fajl).ToArray());
                Assert.AreEqual(0, CekajuciCit7.UkloniIstekle(folder, sada).Count, "drugi put nema poruke");
            }
            finally { try { Directory.Delete(folder, true); } catch { } }
        }

        // ------------------------------------------------------------------------------------------- #51 r25 u tonama

        /// <summary>#51 (Word 8.12., AU7): r25 u tonama („Netto: 1.098,500 t“, „1627,580 t“) se prepoznaje (kg) i poredi sa CIT 23 (0,5 % / red veličine).</summary>
        [TestMethod]
        public void E_r25_u_tonama_prepoznat_i_uporedjen_sa_CIT23()
        {
            Assert.AreEqual(1627580d, PosaoIzDokumenata.Kg("1627,580 t"));
            Assert.AreEqual(1627580d, PosaoIzDokumenata.Kg("1.627,580 tona"));
            Assert.AreEqual(1627580d, PosaoIzDokumenata.Kg("1 627 580 kg"), "kontrola: kg ostaje kg");
            Assert.AreEqual(62.5d * 1000, PosaoIzDokumenata.Kg("62,5"), "masa ispod 200 sa decimalom je u tonama");

            var c = new CimList { R25 = new Masa { Status = StatusRubrike.Popunjeno, Pouzdanost = 0.95, Tekst = "Netto: 1.098,500 t\nTara: 560,250 t\nBrutto: 1.658,750 t" } };
            var (tara, neto, bruto, opis) = PosaoIzDokumenata.Mase(c);
            Assert.AreEqual(1098500d, neto, opis); Assert.AreEqual(560250d, tara, opis); Assert.AreEqual(1658750d, bruto, opis);
            Assert.AreEqual(1098.5m, PosaoIzDokumenata.Tone(neto.Value), "posao i teretnica u t");

            // poređenje sa CIT 23 (spisak u kg): ista masa → nema INTERNO; razlika > 0,5 % → INTERNO (upisuje se CIT 23)
            Assert.IsFalse(UpisUBazu.RazlikaMaseInterno(1098500, neto.Value), "CIT 23 = r25 u tonama");
            Assert.IsTrue(UpisUBazu.RazlikaMaseInterno(1110000, neto.Value), "1,05 % razlike → INTERNO");
            Assert.IsNull(UpisUBazu.RedVelicineR25(1098500, neto.Value), "tone su prepoznate – nije „drugi red veličine“");
            // kontrola: r25 „1098,5“ bez jedinice pročitan kao kg bio bi drugi red veličine od CIT 23
            StringAssert.Contains(UpisUBazu.RedVelicineR25(1098500, 1098.5), "red veličine");
        }

        // ------------------------------------------------------------------------------------------- #80 platilac nije u Partnerji

        /// <summary>#80 (3.3.6 E5): platilac iz r7 koga nema u Partnerji → PlatilacID NULL, tekst u poreklu i INTERNO „Platilac nije upisan“.</summary>
        [TestMethod]
        public void E5_platilac_nije_u_Partnerji_NULL_i_INTERNO()
        {
            var pk = new Poklapanje(UpisUBazuTests.Sif());
            var c = List("Herne", "80 12345-6", "Novi Sad", "72 11111-1", "13.3 2143 GYSEV, 3212 KP", new[] { "2143 GYSEV HEGYESHALOM-KELEBIA", "3212 KP SUBOTICA-NOVI SAD" });
            c.R7 = new ListaRubrika { Status = StatusRubrike.Popunjeno, Tekst = "Frachtzahler für SRB ist Nepoznata Spedicija Novak GmbH" };
            var p = PosaoIzDokumenata.Napravi(c, null, null, pk, pravila.Kp);
            Assert.IsNull(p.V["PlatilacID"]);
            StringAssert.Contains(p.Poreklo.First(x => x.Kolona == "PlatilacID").Tekst, "Nepoznata Spedicija Novak");
            Assert.IsTrue(p.Interno.Any(x => x.StartsWith("Platilac nije upisan") && x.Contains("Nepoznata Spedicija Novak") && (x.Contains("nije pronađen u šifarniku") || x.Contains("upisati ručno"))), string.Join(" | ", p.Interno));
            // kontrola: poznat platilac (Budamar Logistics 1580) – upisan, bez INTERNO
            c.R7 = new ListaRubrika { Status = StatusRubrike.Popunjeno, Tekst = "Frachtzahler strecke DE+CZ+SK+HU+SRB ist Budamar Logistics a.s" };
            var p2 = PosaoIzDokumenata.Napravi(c, null, null, pk, pravila.Kp);
            Assert.AreEqual(1580, p2.V["PlatilacID"]);
            Assert.IsFalse(p2.Interno.Any(x => x.StartsWith("Platilac nije upisan")), string.Join(" | ", p2.Interno));
        }

        // ------------------------------------------------------------------------------------------- #84 sinonimi partnera

        private static Sifarnici SifSinonimi(bool saSinonimima)
        {
            var s = new Sifarnici();
            s.Partneri.Add(new PartnerZapis { PaSifra = 3366, PaNaziv = "LUKA NOVI SAD A.D.", PaDoNaziv = "Akcionarsko društvo Luka Novi Sad", Drzava = "SRB", PaKraj = "NOVI SAD" });
            s.Partneri.Add(new PartnerZapis { PaSifra = 1670, PaNaziv = "KAZINCBARCIKA VEGYIPARI ZRT.", PaDoNaziv = "", Drzava = "HU", PaKraj = "KAZINCBARCIKA" });
            s.Partneri.Add(new PartnerZapis { PaSifra = 1969, PaNaziv = "PANŠPED DOO", PaDoNaziv = "PANŠPED DOO", Drzava = "SRB", Prevoznik = true });
            if (saSinonimima)
            {
                // kao u planiranje.tmpSinonimi (SQL K15, 3.3.7)
                s.Sinonimi.Add(new SinonimZapis { Tip = "PARTNER", Tekst = "DP WORLD", CiljniId = 3366 });
                s.Sinonimi.Add(new SinonimZapis { Tip = "PARTNER", Tekst = "BORSODCHEM", CiljniId = 1670 });
            }
            return s.Pripremi();
        }

        /// <summary>#84 (Word 8.12.): sinonim DP World → 3366 i Borsodchem → 1670 iz tmpSinonimi važi u Poklapanje.Partner (i uz dodatke naziva).</summary>
        [TestMethod]
        public void Sinonimi_DP_World_3366_Borsodchem_1670()
        {
            var pk = new Poklapanje(SifSinonimi(true));
            foreach (var (tekst, id) in new[] { ("DP World Novi Sad", 3366), ("DP WORLD NOVI SAD A.D.", 3366), ("dp world", 3366), ("BorsodChem Zrt.", 1670), ("BORSODCHEM ZRT, Kazincbarcika, Bolyai tér 1", 1670) })
            {
                var p = pk.Partner(tekst);
                Assert.AreEqual(id, p.Id, tekst + ": " + p + " | " + p.Kandidati);
                Assert.AreEqual(100, p.Pouzdanost, tekst);
                StringAssert.Contains(p.Napomena, "sinonim", tekst);
            }
            // kontrola: bez sinonima ovi nazivi ne daju 3366 / 1670 (sinonim je jedini osnov)
            var bez = new Poklapanje(SifSinonimi(false));
            Assert.AreNotEqual(3366, bez.Partner("DP World Novi Sad").Id);
            Assert.AreNotEqual(1670, bez.Partner("BorsodChem Zrt.").Id);
        }

        // ------------------------------------------------------------------------------------------- #86 nesiguran r7 / NHM → samo INTERNO

        /// <summary>
        /// #86 (R-L278, Word 8.12., 1.1.3): GREŠKA pošiljaocu zasnovana na rubrici skena pročitanoj ispod 90 % (bez API-ja) je samo INTERNO (ručna provera);
        /// ista rubrika pročitana pouzdano (≥ 0,90) ili preko API-ja ostaje GREŠKA. r7 bez KP (KP7) i nepoznat NHM u r24.
        /// </summary>
        [TestMethod]
        public void R_L278_nesiguran_r7_i_NHM_ispod_90_samo_INTERNO_ne_GRESKA()
        {
            CimList R7BezKp(double pouzd)
            {
                var c = MotorTests.IspravanCim();
                c.R7 = new ListaRubrika { Status = StatusRubrike.Popunjeno, Tekst = "16 Platilac za deonicu SRB: Lokomotiva d.o.o.", Pouzdanost = pouzd,
                    Stavke = { new SifraTekst { Sifra = "16", Tekst = "Platilac za deonicu SRB: Lokomotiva d.o.o." } } };
                return c;
            }
            bool GreskaPosiljaocu(RezultatProvere r, string rubrika) => MotorTests.Svi(r).Any(n => n.Rubrika == rubrika && (n.Tezina == Tezina.Greska || n.Tezina == Tezina.Upozorenje) && !n.SamoInterno);
            var dan = new DateTime(2026, 12, 12);

            // kontrola: pouzdano pročitana r7 bez KP – GREŠKA ide pošiljaocu
            var pouzdano = ProveriCim(R7BezKp(0.95), "tekst", dan);   // tekst PDF-a (na skenu KP7 ide pošiljaocu samo uz API – C4 iz 3.3.10)
            Assert.IsTrue(GreskaPosiljaocu(pouzdano, "7"), "kontrola (0,95): " + Opis(MotorTests.Svi(pouzdano)));
            // r7 sa skena 0,85 – samo INTERNO, list na ručnu proveru
            var nesigurno = ProveriCim(R7BezKp(0.85), "ocr", dan);
            Assert.IsFalse(GreskaPosiljaocu(nesigurno, "7"), "0,85: " + Opis(MotorTests.Svi(nesigurno)));
            Assert.IsTrue(MotorTests.Svi(nesigurno).Any(n => n.Rubrika == "7" && n.SamoInterno), Opis(MotorTests.Svi(nesigurno)));
            // (ručna provera nije uslov pravila #86 – KP7 sa skena je od 3.3.10 C4 samo INTERNO)
            // ista r7 potvrđena preko API-ja – GREŠKA
            var api = R7BezKp(0.85); api.ApiRubrike.Add("7");
            Assert.IsTrue(GreskaPosiljaocu(ProveriCim(api, "ocr", dan), "7"), "API potvrdio r7");

            // NHM (r24) – nepostojeća šifra
            CimList Nhm(double pouzd)
            {
                var c = MotorTests.IspravanCim();
                c.R24 = new ListaRubrika { Status = StatusRubrike.Popunjeno, Tekst = "12", Pouzdanost = pouzd, Stavke = { new SifraTekst { Sifra = "12" } } };
                return c;
            }
            var nhmPouzdano = ProveriCim(Nhm(0.95), "ocr", dan);
            Assert.IsTrue(GreskaPosiljaocu(nhmPouzdano, "24"), "kontrola NHM (0,95): " + Opis(MotorTests.Svi(nhmPouzdano)));
            var nhmNesigurno = ProveriCim(Nhm(0.85), "ocr", dan);
            Assert.IsFalse(GreskaPosiljaocu(nhmNesigurno, "24"), "NHM 0,85: " + Opis(MotorTests.Svi(nhmNesigurno)));
        }

        // ------------------------------------------------------------------------------------------- #111 Venezia GMI ≠ Venezia Marghera Scalo

        private static Sifarnici SifVenezia()
        {
            var s = new Sifarnici();
            s.Stanice.Add(new StanicaZapis { Id = 1386, Opis = "Venezia GMI", Drzava = "IT" });
            s.Stanice.Add(new StanicaZapis { Id = 564, Opis = "Venezia Marghera Scalo", Drzava = "IT" });
            s.Stanice.Add(new StanicaZapis { Id = 380, Opis = "Šid", Drzava = "SRB", Kod = "165167" });
            return s.Pripremi();
        }

        /// <summary>#111 (7.12.): Venezia GMI (1386) i Venezia Marghera Scalo (564) su različite stanice – nijedan naziv ne vodi na drugu.</summary>
        [TestMethod]
        public void Stanice_GMI_1386_i_Marghera_564_nisu_sinonimi()
        {
            var pk = new Poklapanje(SifVenezia());
            foreach (var (tekst, ocekivano, nije) in new[]
            {
                ("Venezia GMI", 1386, 564), ("VENEZIA G.M.I.", 1386, 564), ("Venezia Marghera Scalo", 564, 1386), ("VENEZIA MARGHERA SCALO", 564, 1386),
            })
            {
                var p = pk.Stanica(tekst, null, "IT");
                Assert.AreEqual(ocekivano, p.Id, tekst + ": " + p + " | " + p.Kandidati);
                Assert.AreNotEqual(nije, p.Id, tekst);
            }
            // „Venezia“ samo – nije sigurno nijedna od dve (ne bira se GMI ni Marghera po delu naziva)
            var v = pk.Stanica("Venezia", null, "IT");
            Assert.IsFalse(v.Id.HasValue && v.Pouzdanost >= 90, "samo „Venezia“: " + v + " | " + v.Kandidati);
        }

        // ------------------------------------------------------------------------------------------- #112 granična stanica kao Stanica2

        /// <summary>#112 (9.12., posao 4050): roba se isporučuje do granice (uputna Dimitrovgrad gr.) – Stanica2 dolaska je granična stanica i ostaje.</summary>
        [TestMethod]
        public void Stanica2_Dimitrovgrad_gr_posao_4050_ostaje()
        {
            var sif = UpisUBazuTests.Sif();
            sif.Stanice.Add(new StanicaZapis { Id = 9500, Opis = "Dragoman", Drzava = "BG", Kod = "520000" });
            sif.Stanice.First(x => x.Id == 118).Granicna = true;
            var pk = new Poklapanje(sif.Pripremi());
            Assert.AreEqual(118, pk.Stanica("Dimitrovgrad gr.").Id, "Dimitrovgrad gr. (118), ne Dimitrovgrad (117)");

            // čisto pravilo smera: dolazak – Stanica2 = uputna, i kada je uputna granična stanica
            var p = new PodaciPosla();
            PosaoIzDokumenata.PrimeniSmer(p, false, true, new Baza.Pogodak { Id = 9500, Pouzdanost = 100 }, new Baza.Pogodak { Id = 118, Pouzdanost = 100, Tekst = "Dimitrovgrad gr." }, null, "CIM_4050.pdf");
            Assert.AreEqual("DOLAZAK", p.VrstaLista);
            Assert.AreEqual(118, p.V["Stanica2ID"]);

            // ceo list: Dragoman (BG) → Dimitrovgrad gr. (roba se isporučuje na granici)
            var c = List("Dragoman", "52 00000-0", "Dimitrovgrad gr.", "", "13.3 3212 KP", new[] { "3212 KP DIMITROVGRAD GR.-DIMITROVGRAD GR." });
            c.R62 = new Identifikacija { Zemlja = "52", Stanica = "000000", Preduzece = "3212", Broj = "40500-1", Status = StatusRubrike.Popunjeno };
            var pl = PosaoIzDokumenata.Napravi(c, null, null, pk, pravila.Kp);
            var po = string.Join(" | ", pl.Poreklo.Where(x => x.Kolona.StartsWith("Stanica") || x.Kolona == "UputnaID").Select(x => x.Kolona + "=" + x.Vrednost + " (" + x.Tekst + ")"));
            Assert.AreEqual(118, pl.V["UputnaID"], po);
            Assert.AreEqual(118, pl.V["Stanica2ID"], "granična stanica ostaje Stanica2: " + po);
        }

        // ------------------------------------------------------------------------------------------- #119 ETA po pravcu

        /// <summary>
        /// #119 (K2, 1.1.7/1.1.8): ETA menja polje posla samo za stanicu mreže Srbije i pouzdanost ≥ 60 (EtaMenjaPosao); vreme se upisuje po srpskom vremenu
        /// (SrpskoVreme), pa isti trenutak iz drugog maila sa drugom zonom nije izmena, a noviji drugačiji trenutak jeste.
        /// Napomena: izbor kolone ETA1/ETA2 (grupa maila; bez grupe – mesto = Stanica3 → pravac 2) i UPDATE su u privatnoj <c>EtaPravca</c> (baza) – vidi izveštaj.
        /// </summary>
        [TestMethod]
        public void K2_EtaPravca_dolazak_ETA1_odlazak_ETA2_noviji_mail_azurira()
        {
            string Drzava(int id) => id == 328 ? "SRB" : id == 445 ? "HU" : "";
            Assert.IsTrue(UpisUBazu.EtaMenjaPosao(328, Drzava, 85), "Subotica gr. – mreža Srbije");
            Assert.IsFalse(UpisUBazu.EtaMenjaPosao(445, Drzava, 85), "Kelebia – strana stanica");
            Assert.IsFalse(UpisUBazu.EtaMenjaPosao(null, Drzava, 85), "bez mesta");
            Assert.IsFalse(UpisUBazu.EtaMenjaPosao(328, Drzava, 55), "predložena predaja / niska pouzdanost");

            var cet = UpisUBazu.SrpskoVreme(new DateTimeOffset(2026, 12, 13, 10, 0, 0, TimeSpan.FromHours(1)));
            var utc = UpisUBazu.SrpskoVreme(new DateTimeOffset(2026, 12, 13, 9, 0, 0, TimeSpan.Zero));
            var trt = UpisUBazu.SrpskoVreme(new DateTimeOffset(2026, 12, 13, 12, 0, 0, TimeSpan.FromHours(3)));
            Assert.AreEqual(new DateTime(2026, 12, 13, 10, 0, 0), cet);
            Assert.AreEqual(cet, utc, "isti trenutak u UTC – nije izmena");
            Assert.AreEqual(cet, trt, "isti trenutak u TRT – nije izmena");
            var leto = UpisUBazu.SrpskoVreme(new DateTimeOffset(2026, 7, 1, 8, 0, 0, TimeSpan.Zero));
            Assert.AreEqual(new DateTime(2026, 7, 1, 10, 0, 0), leto, "letnje vreme (CEST)");
            var novije = UpisUBazu.SrpskoVreme(new DateTimeOffset(2026, 12, 13, 14, 30, 0, TimeSpan.FromHours(1)));
            Assert.AreNotEqual(cet, novije, "noviji mail sa drugim vremenom menja ETA");
        }

        // ------------------------------------------------------------------------------------------- #120 vreme događaja iz najave / mail

        /// <summary>
        /// #120 (J3, 1.1.9): vreme događaja dolazi iz najave (formular, „*ETA ŠID: …“, „Predviđeni datum i vrijeme predaje“) ili iz bilo kog vremena u tekstu maila;
        /// noviji mail daje novo vreme istog događaja (staro → novo). Čist deo: izvlačenje vremena iz najave i iz teksta oba maila.
        /// Napomena: upis „staro → novo“ u tmpJobsIstorija je u <c>EtaPravca</c> (baza).
        /// </summary>
        [TestMethod]
        public void J3_novi_mail_menja_vreme_dogadjaja_istorija_staro_novo()
        {
            (int? id, string naziv) St(string n) => n.Trim().Equals("Šid gr.", StringComparison.OrdinalIgnoreCase) ? (381, "Šid gr.") : ((int?)null, (string)null);
            var najava = NajavaVoza.EtaIzNajave("Najava voza Zemun – Ljubljana Zalog\n*ETA ŠID: 02.12.2026. 14:00", St);
            Assert.IsNotNull(najava);
            Assert.AreEqual(new DateTime(2026, 12, 2, 14, 0, 0), najava.Vreme.Value.DateTime);
            Assert.AreEqual(381, najava.MestoID, "Šid → Šid gr.");
            var predaja = NajavaVoza.PredajaIzNajave("Predviđeni datum i vrijeme predaje | 03.12.2026. u 03:00 h\nKolodvor primopredaje | Tovarnik / Šid", St);
            Assert.IsNotNull(predaja);
            Assert.AreEqual(new DateTime(2026, 12, 3, 3, 0, 0), predaja.Vreme.Value.DateTime);

            int? Stanica(string n) => n.StartsWith("Subotica", StringComparison.OrdinalIgnoreCase) ? 328 : (int?)null;
            var stari = IzvlacenjeDogadjaja.Izvuci("Voz 284", "ETA Subotica: 14.12.2026 17:00\r\n", new DateTimeOffset(2026, 12, 12, 7, 0, 0, TimeSpan.FromHours(1)), "", Stanica)
                .Single(x => x.Tip == "ETA");
            var novi = IzvlacenjeDogadjaja.Izvuci("RE: Voz 284", "New ETA Subotica: 15.12.2026 09:30\r\n", new DateTimeOffset(2026, 12, 13, 8, 0, 0, TimeSpan.FromHours(1)), "", Stanica)
                .Single(x => x.Tip == "ETA");
            Assert.IsTrue(stari.Vreme.HasValue && novi.Vreme.HasValue);
            var s = UpisUBazu.SrpskoVreme(stari.Vreme.Value); var n2 = UpisUBazu.SrpskoVreme(novi.Vreme.Value);
            Assert.AreEqual(new DateTime(2026, 12, 14, 17, 0, 0), s);
            Assert.AreEqual(new DateTime(2026, 12, 15, 9, 30, 0), n2);
            Assert.AreNotEqual(s, n2, "noviji mail menja vreme događaja");
            Assert.AreEqual(stari.MestoID, novi.MestoID, "isto mesto (isti događaj)");
        }

        // ------------------------------------------------------------------------------------------- #126 napomena korisnika se ne prenosi u najavu

        /// <summary>
        /// #126 (J11, 1.1.12): ručna napomena pravca (tmpJobs.NapomenaKorisnika1/2) se ne prenosi u najavu – model posla za „Prebaci u najavu“ je nema,
        /// a predlog najave ima samo komentar sa ID posla i praznu NapomenaPriprema.
        /// </summary>
        [TestMethod]
        public void Napomena_korisnika_se_ne_prenosi_u_najavu()
        {
            var poljaModela = typeof(TmpPosaoZaNajavu).GetFields().Select(f => f.Name).Concat(typeof(TmpPosaoZaNajavu).GetProperties().Select(x => x.Name)).ToList();
            Assert.IsFalse(poljaModela.Any(x => x.IndexOf("NapomenaKorisnika", StringComparison.OrdinalIgnoreCase) >= 0), "model posla za najavu nema napomenu korisnika: " + string.Join(", ", poljaModela));
            CollectionAssert.AreEqual(new[] { "NapomenaKorisnika1", "NapomenaKorisnika2" }, TmpJobsUpiti.KoloneNapomeneKorisnika, "kolone postoje samo za prikaz na formi");

            var s = new SifarnikNajave();
            s.Stanice.Add(new StanicaNajave(424, "Nema")); s.Stanice.Add(new StanicaNajave(230, "Novi Sad Ranžirna")); s.Stanice.Add(new StanicaNajave(328, "Subotica gr."));
            s.OpStanice[231] = new OpStanicaNajave { ID = 231, Naziv = "Novi Sad ranžirna", IzvorniID = 230 };
            s.OpStanice[329] = new OpStanicaNajave { ID = 329, Naziv = "Subotica gr.", IzvorniID = 328 };
            var p = new TmpPosaoZaNajavu
            {
                ID = 4050, Referenca = "HER-SAD95", VrstaPosla = "NEPOTPUN", StanjeGrupe1 = "STIGLA", StanjeGrupe2 = "CEKA", Izvor = "Agent",
                UputnaID = 231, Stanica1ID = 329, Stanica2ID = 231, BrojKola1 = 19, Bruto1 = 1691.127m, Neto1 = 1021.627m, Tara1 = 669.5m,
            };
            p.Listovi.Add(new TmpListZaNajavu { Obrazac = "CIM", Prazna = false, Smer = 1, VrstaLista = "DOLAZAK" });
            var n = NajavaIzTmp.Predlog(p, 1, s, "test");
            Assert.AreEqual("", n.NapomenaPriprema ?? "");
            Assert.AreEqual(NajavaIzTmp.PrefiksKomentara + "4050, grupa 1, ref. HER-SAD95", n.Komentar, "komentar je samo oznaka posla – bez napomene korisnika");
        }

        // ------------------------------------------------------------------------------------------- #131 INTERNO u Live → priprema@

        private static NameValueCollection AppConfigAgenta()
        {
            var put = Path.Combine(V336Tests.Repo(), "Saobracaj.Agent.CimProvera", "App.config");
            var x = XDocument.Load(put);
            var a = new NameValueCollection();
            foreach (var e in x.Descendants("appSettings").Elements("add"))
                a[(string)e.Attribute("key")] = (string)e.Attribute("value");
            return a;
        }

        /// <summary>#131 (2.12., B14): INTERNO u Live režimu ide na priprema@kprevoz.co.rs (KopijaNa iz App.config agenta), u Test samo na agenti@; nikad pošiljaocu.</summary>
        [TestMethod]
        public void Live_INTERNO_ide_na_priprema()
        {
            var app = AppConfigAgenta();
            Assert.AreEqual("priprema@kprevoz.co.rs", app["KopijaNa"], "App.config: KopijaNa");
            Assert.AreEqual("Test", app["Rezim"], "server ostaje u Test režimu (granica 1)");
            // samo ključevi adresa i režima iz App.config (bez lozinke / API-ja)
            AgentConfig Cfg(string rezim) => AgentConfig.Ucitaj(new NameValueCollection
            {
                ["CitajSanduce"] = "agenti@kprevoz.co.rs", ["TestPrimalac"] = app["TestPrimalac"], ["KopijaNa"] = app["KopijaNa"], ["UpozorenjaNa"] = app["UpozorenjaNa"], ["Rezim"] = rezim,
            });
            var m = new MimeMessage(); m.From.Add(MailboxAddress.Parse("posiljalac@firma.de")); m.To.Add(MailboxAddress.Parse("agenti@kprevoz.co.rs")); m.Subject = "CIM 4050";
            var ishod = new Ishod { Neprepoznati = { "CIM 4050.pdf" } };
            var (naslovL, _, live) = ObradaPoruke.InternaRucnaProvera(Cfg("Live"), m, ishod);
            CollectionAssert.Contains(live, "priprema@kprevoz.co.rs", string.Join(", ", live));
            CollectionAssert.DoesNotContain(live, "posiljalac@firma.de");
            StringAssert.StartsWith(naslovL, "[INTERNO]");
            var (_, teloT, test) = ObradaPoruke.InternaRucnaProvera(Cfg("Test"), m, ishod);
            CollectionAssert.AreEqual(new[] { "agenti@kprevoz.co.rs" }, test.ToArray(), "Test: samo agenti@");
            StringAssert.StartsWith(teloT, "[TEST]");
        }

        // ------------------------------------------------------------------------------------------- #133 stari primeri

        /// <summary>#133 (granica 9): list iz 2025. se obrađuje kao nov – datum nije razlog za nalaz ni za nespajanje para.</summary>
        [TestMethod]
        public void List_iz_2025_se_obradjuje_i_spaja_kao_novi()
        {
            // provera lista: datum 2025 (mail 12.12.2026) ne daje grešku ni upozorenje
            var c = MotorTests.IspravanCim();
            c.R16.Datum = "2025-03-05"; c.R29.Datum = "2025-03-05";
            var r = ProveriCim(c, "tekst", new DateTime(2026, 12, 12));
            var bitni = MotorTests.Svi(r).Where(n => n.Tezina != Tezina.Info).ToList();
            Assert.AreEqual(0, bitni.Count, "list iz 2025: " + Opis(bitni));
            Assert.IsTrue(r.Ispravan);

            // par dolazak/odlazak iz 2025 sa istim kolima – jedan posao (kao i 2026)
            var kola = V337Tests.Kola("3380764", 20);
            var o = UpisUBazu.OceniPar(new StranaPara { Id = 1, Grupa = 1, Kola = kola, BrojKola = 20, Datum = new DateTime(2025, 3, 5) },
                                       new StranaPara { Id = 2, Grupa = 2, Kola = kola, BrojKola = 20, Datum = new DateTime(2025, 3, 7) });
            Assert.IsTrue(o.Spoji, "2025: znaci " + string.Join(", ", o.Znaci) + " | sukobi " + string.Join("; ", o.Sukobi));
            Assert.IsFalse(o.Sukobi.Concat(o.Napomene).Any(x => x.Contains("2025") || x.IndexOf("star", StringComparison.OrdinalIgnoreCase) >= 0), string.Join("; ", o.Sukobi.Concat(o.Napomene)));
            var o26 = UpisUBazu.OceniPar(new StranaPara { Id = 1, Grupa = 1, Kola = kola, BrojKola = 20, Datum = new DateTime(2026, 12, 5) },
                                         new StranaPara { Id = 2, Grupa = 2, Kola = kola, BrojKola = 20, Datum = new DateTime(2026, 12, 7) });
            Assert.AreEqual(o26.Spoji, o.Spoji); Assert.AreEqual(o26.OpisKola, o.OpisKola);
        }

        // ------------------------------------------------------------------------------------------- #134 jezici

        /// <summary>#134 (5.12.): natpisi najave i instrukcije – srpska ćirilica, bugarski, rumunski, mađarski (uz engleski/nemački) se prepoznaju.</summary>
        [TestMethod]
        public void Jezici_natpisi_najave_i_instrukcija_sr_cir_hu_ro_bg_tr()
        {
            // naslov najave
            Assert.IsTrue(NajavaPosla.MozdaNajava("Најава воза 48080"), "sr-Cyrl");
            Assert.IsTrue(NajavaPosla.MozdaNajava("Наява на влак 48080"), "bg");
            Assert.IsTrue(NajavaPosla.MozdaNajava("Avizare tren 48080"), "ro");
            Assert.IsTrue(NajavaPosla.MozdaNajava("Najava voza 48080"), "sr-Latn");
            Assert.IsFalse(NajavaPosla.MozdaNajava("Instrukcije za CIM"), "instrukcije nisu najava");
            // instrukcija za utovar
            Assert.IsTrue(NajavaPosla.JeInstrukcijaZaUtovar("Rakodási utasítás – 20 kocsi"), "hu");
            Assert.IsTrue(NajavaPosla.JeInstrukcijaZaUtovar("Instrucțiuni de încărcare"), "ro");
            Assert.IsTrue(NajavaPosla.JeInstrukcijaZaUtovar("Verladeanweisung"), "de");
            // natpisi polja najave – mađarski i rumunski
            var hu = NajavaPosla.IzTeksta("Vonatszám: 48080\nFeladási állomás: Budapest Ferencváros\nRendeltetési állomás: Novi Sad\nKocsik száma: 20", "hu");
            Assert.AreEqual("48080", hu.Voz, hu.Opis()); StringAssert.Contains(hu.Od, "Budapest"); StringAssert.Contains(hu.Do, "Novi Sad"); Assert.AreEqual(20, hu.BrojKola);
            var ro = NajavaPosla.IzTeksta("Numar tren: 48081\nStatie de expeditie: Curtici\nStatie de destinatie: Pancevo\nNumar de vagoane: 18", "ro");
            Assert.AreEqual("48081", ro.Voz, ro.Opis()); StringAssert.Contains(ro.Od, "Curtici"); StringAssert.Contains(ro.Do, "Pancevo"); Assert.AreEqual(18, ro.BrojKola);
            // bugarski formular (najava voza – NajavaVoza.Procitaj)
            var bg = NajavaVoza.Procitaj("НОМЕР ВЛАК 48082\nОТПРАВНА ГАРА Драгоман\nПОЛУЧАВАЩА ГАРА Димитровград\nБРОЙ ВАГОНИ 22");
            Assert.AreEqual("48082", bg["voz"]); Assert.AreEqual("22", bg["kola"]);
        }

        /// <summary>
        /// #134 (3.3.11): mađarski i turski naslov najave, turski / srpski ćirilični / bugarski natpisi polja i instrukcije se prepoznaju; najava na
        /// nepodržanom pismu (grčko …) daje INTERNO (NajavaPosla.NepodrzanJezik), a srpski / mađarski tekst ne.
        /// </summary>
        [TestMethod]
        public void Jezici_hu_tr_naslov_i_natpisi_cir_bg_tr_nepodrzan_jezik_INTERNO()
        {
            var nedostaje = new List<string>();
            if (!NajavaPosla.MozdaNajava("Vonat előjelzés 48080")) nedostaje.Add("hu naslov „Vonat előjelzés“");
            if (!NajavaPosla.MozdaNajava("Tren ihbarı 48080")) nedostaje.Add("tr naslov „Tren ihbarı“");
            if (!NajavaPosla.JeInstrukcijaZaUtovar("Yükleme talimatı")) nedostaje.Add("tr instrukcija „Yükleme talimatı“");
            if (!NajavaPosla.JeInstrukcijaZaUtovar("Инструкције за утовар")) nedostaje.Add("sr-Cyrl instrukcija „Инструкције за утовар“");
            if (NajavaPosla.IzTeksta("Tren numarası: 48083", "tr").Voz != "48083") nedostaje.Add("tr natpis „Tren numarası“");
            if (NajavaPosla.IzTeksta("Број воза: 48084", "sr").Voz != "48084") nedostaje.Add("sr-Cyrl natpis „Број воза“");
            if (NajavaPosla.IzTeksta("Номер на влака: 48085", "bg").Voz != "48085") nedostaje.Add("bg natpis „Номер на влака“");
            // nepodržan jezik → INTERNO: nema funkcije koja to prijavljuje (traži se npr. NajavaPosla.NepodrzanJezik(tekst) → poruka za INTERNO)
            if (typeof(NajavaPosla).GetMethods(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)
                    .All(x => x.Name.IndexOf("Jezik", StringComparison.OrdinalIgnoreCase) < 0))
                nedostaje.Add("provera „nepodržan jezik → INTERNO“ ne postoji");
            if (NajavaPosla.NepodrzanJezik("Αναγγελία αμαξοστοιχίας 48086: σταθμός αναχώρησης Θεσσαλονίκη, βαγόνια 20") == null) nedostaje.Add("grčka najava nije prijavljena");
            if (NajavaPosla.NepodrzanJezik("Najava voza 48080: otpravna stanica Budapest Ferencváros, uputna Novi Sad, 20 kola") != null) nedostaje.Add("srpska najava prijavljena kao nepodržana");
            if (NajavaPosla.NepodrzanJezik("Вонат: Број воза 48084, отправна станица Суботица, 20 кола") != null) nedostaje.Add("ćirilica prijavljena kao nepodržana");
            Assert.AreEqual(0, nedostaje.Count, "nedostaje: " + string.Join("; ", nedostaje));
        }
    }
}
