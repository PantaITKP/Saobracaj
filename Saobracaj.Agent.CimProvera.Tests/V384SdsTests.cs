using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Prilozi;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Agent.CimProvera.Pravila;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.8.4 (B): bezbednosni listovi (SDS). Osnova: BorsodChem HCl i BASF hipohlorit (prompt\primeri_SDS) i posao 7284; ostali jezici su VEŠTAČKI primeri.</summary>
    [TestClass, TestCategory("V384")]
    public class V384SdsTests
    {
        private static string Odeljci(string rec, params (int n, string t)[] posebno) =>
            string.Join("\n", Enumerable.Range(1, 16).Select(n => (rec == "" ? n + ". " : rec + " " + n + ": ") + "Naslov odeljka" + (posebno.Any(x => x.n == n) ? "\n" + posebno.First(x => x.n == n).t : "")));

        private const string Hcl1 = "SAFETY DATA SHEET (SDS)\nHYDROCHLORIC ACID SOLUTION\nCompilation:  30.11.2010\nRevision number: 4\nRevision:     28.12.2022\nVersion:      5.0\nSECTION 1 Identification of the substance/mixture and of the company/undertaking\n"
            + "1.1. Product identifier\nSubstance name:               HYDROGEN CHLORIDE\nProduct name:                 HYDROCHLORIC ACID SOLUTION\n1.3. Details of the supplier of the safety data sheet\nCompany identification:\nBorsodChem Zrt.\nH-3700 Kazincbarcika\n";
        private static readonly string Hcl2 = string.Join("\n", Enumerable.Range(2, 12).Select(n => "SECTION " + n + " Odeljak")) + "\nSECTION 14 Transport information\nLand transport (ADR/RID/GGVSE)\nSea transport (IMDG-Code/GGVSee)\n14.1. UN-number or ID number:             1789\n"
            + "14.2. UN proper shipping name:            HYDROCHLORIC ACID\n14.3. Transport hazard class(es):         8\nClassification code:                      C1\n14.4. Packing group:                      II\nHazard label: 8\nSECTION 15 Regulatory information\nSECTION 16 Other information";

        private const string Basf1 = "Safety data sheet\nPage: 1/14\nBASF Safety data sheet according to the United Nations' Globally Harmonized System (UN GHS)\nDate / Revised: 16.11.2026    Version: 4.0\nProduct: Sodium hypochlorite\n(ID no. 30042344/SDS_GEN_00/EN)\n"
            + "Date of print 16.11.2026\n1. Identification\nProduct identifier\nSodium hypochlorite\nDetails of the supplier of the safety data sheet\nCompany:\nBASF SE\n67056 Ludwigshafen\n2. Hazards Identification";
        private static readonly string Basf2 = string.Join("\n", Enumerable.Range(3, 11).Select(n => n + ". Heading of section")) + "\n14. Transport Information\nLand transport\nADR                           UN1791\nHYPOCHLORITE SOLUTION\nTransport hazard class(es):   8, EHSM\nPacking group:                III\n"
            + "RID                           UN1791\nHYPOCHLORITE SOLUTION\nTransport hazard class(es):   8, EHSM\nPacking group:                II\nInland waterway transport\nADN\nUN number or ID number: UN1791\nSea transport\nIMDG                          UN 1791\n15. Regulatory Information\n16. Other information";

        [TestMethod]
        public void B2_dva_prava_primera()
        {
            var h = SdsCitac.Izdvoji(new[] { Hcl1, Hcl2 }).Single();
            Assert.AreEqual((0, 1), (h.od, h.@do));
            Assert.AreEqual("1789|8|II|5.0|2022-12-28|en", string.Join("|", h.sds.Un, h.sds.Klasa, h.sds.GrupaPakovanja, h.sds.Verzija, h.sds.Revizija, h.sds.Jezik), "revizija, ne „Compilation“");
            Assert.AreEqual("HYDROCHLORIC ACID SOLUTION", h.sds.Proizvod); Assert.AreEqual("BorsodChem Zrt.", h.sds.Dobavljac); Assert.IsTrue(h.sds.Siguran);
            var b = SdsCitac.Izdvoji(new[] { Basf1, Basf2 }).Single().sds;
            Assert.AreEqual("1791|8|II|4.0|2026-11-16", string.Join("|", b.Un, b.Klasa, b.GrupaPakovanja, b.Verzija, b.Revizija), "red RID, ne ADR");
            Assert.AreEqual("Sodium hypochlorite", b.Proizvod); Assert.AreEqual("BASF SE", b.Dobavljac); Assert.IsTrue(b.Siguran);
        }

        [TestMethod]
        public void B1_svaki_jezik()   // veštački primeri
        {
            foreach (var (jez, naslov, rec, o1, o14) in new[]
            {
                ("en", "MATERIAL SAFETY DATA SHEET", "SECTION", "Trade name: Methanol\nSupplier: Chem Ltd\nRevision date: 01.02.2025\nVersion 2.1", "14.1 UN number: UN 1230\n14.3 Transport hazard class(es): 3\n14.4 Packing group: II"),
                ("sr", "BEZBEDNOSNI LIST", "ODELJAK", "Trgovačko ime: Metanol\nDobavljač: Hemija d.o.o.\nDatum revizije: 01.02.2025\nVerzija: 2.1", "14.1 UN broj: 1230\n14.3 Klasa opasnosti u transportu: 3\n14.4 Ambalažna grupa: II"),
                ("sr", "БЕЗБЕДНОСНИ ЛИСТ", "ОДЕЉАК", "Трговачко име: Метанол\nДобављач: Хемија д.о.о.\nДатум ревизије: 01.02.2025\nВерзија: 2.1", "14.1 УН број: 1230\n14.3 Класа опасности у транспорту: 3\n14.4 Амбалажна група: II"),
                ("sr", "SIGURNOSNO-TEHNIČKI LIST", "ODJELJAK", "Trgovačko ime: Metanol\nDobavljač: Kemija d.o.o.\nDatum revizije: 01.02.2025\nVerzija: 2.1", "14.1 UN broj: 1230\n14.3 Razred, klasa opasnosti: 3\n14.4 Skupina pakiranja: II"),
                ("de", "SICHERHEITSDATENBLATT", "ABSCHNITT", "Handelsname: Methanol\nHersteller/Lieferant: Chemie GmbH\nÜberarbeitet am: 01.02.2025\nVersion: 2,1", "14.1 UN-Nummer: UN 1230\n14.3 Transportgefahrenklassen: 3\n14.4 Verpackungsgruppe: II"),
                ("pl", "KARTA CHARAKTERYSTYKI", "SEKCJA", "Nazwa handlowa: Metanol\nDostawca: Chemia Sp. z o.o.\nData aktualizacji: 01.02.2025\nWersja: 2.1", "14.1 Numer UN: 1230\n14.3 Klasa zagrożenia w transporcie: 3\n14.4 Grupa pakowania: II"),
                ("hu", "BIZTONSÁGI ADATLAP", "SZAKASZ", "Terméknév: Metanol\nSzállító: Vegyi Kft.\nFelülvizsgálat dátuma: 2025.02.01\nVerzió: 2.1", "14.1 UN-szám: 1230\n14.3 Szállítási veszélyességi osztály(ok): 3\n14.4 Csomagolási csoport: II"),
                ("ro", "FIȘĂ CU DATE DE SECURITATE", "SECȚIUNEA", "Denumirea comercială: Metanol\nFurnizor: Chimie SRL\nData reviziei: 01.02.2025\nVersiunea: 2.1", "14.1 Numărul ONU: 1230\n14.3 Clasa de pericol pentru transport: 3\n14.4 Grupul de ambalare: II"),
                ("bg", "ИНФОРМАЦИОНЕН ЛИСТ ЗА БЕЗОПАСНОСТ", "РАЗДЕЛ", "Търговско име: Метанол\nДоставчик: Химия ООД\nДата на ревизия: 01.02.2025\nВерсия: 2.1", "14.1 Номер по списъка на ООН: 1230\n14.3 Клас на опасност при транспортиране: 3\n14.4 Опаковъчна група: II"),
                ("it", "SCHEDA DI SICUREZZA", "SEZIONE", "Nome commerciale: Metanolo\nFornitore: Chimica Srl\nData di revisione: 01.02.2025\nVersione: 2.1", "14.1 Numero ONU: 1230\n14.3 Classi di pericolo connesso al trasporto: 3\n14.4 Gruppo d'imballaggio: II"),
                ("tr", "GÜVENLİK BİLGİ FORMU", "BÖLÜM", "Ticari adı: Metanol\nTedarikçi: Kimya A.Ş.\nRevizyon tarihi: 01.02.2025\nVersiyon: 2.1", "14.1 UN numarası: 1230\n14.3 Taşımacılık zararlılık sınıfı: 3\n14.4 Ambalaj grubu: II"),
            })
            {
                var x = SdsCitac.Izdvoji(new[] { naslov + "\n" + Odeljci(rec, (1, o1), (14, o14)) });
                Assert.AreEqual(1, x.Count, naslov);
                var s = x[0].sds;
                Assert.AreEqual("1230|3|II|2.1|2025-02-01|" + jez, string.Join("|", s.Un, s.Klasa, s.GrupaPakovanja, s.Verzija, s.Revizija, s.Jezik), naslov);
                Assert.IsTrue(s.Siguran && s.Odeljaka == 16 && s.Proizvod.Length > 0 && s.Dobavljac.Length > 0, naslov + ": " + s.Opis());
            }
        }

        [TestMethod]
        public void B1_pominjanje_nije_SDS_i_vise_SDS_u_jednom_PDF_u()
        {
            Assert.AreEqual(0, SdsCitac.Izdvoji(new[] { "CERTIFICATE OF ANALYSIS\nProduct: Caustic soda\nSafety data sheet of the product, vers. 3.1\n1. Appearance\n2. NaOH 49,25 %" }).Count, "sertifikat UID 3603");
            Assert.AreEqual(0, SdsCitac.Izdvoji(new[] { "GENERAL CONDITIONS OF SALE\n1. Scope\n2. Delivery\nThe seller provides the safety data sheet (SDS).\n3. Price\n4. Payment" }).Count, "opšti uslovi UID 984");
            var d = SdsCitac.Izdvoji(new[] { "CIM Frachtbrief\n1 Absender", Hcl1, Hcl2, Basf1, Basf2, "CIM Frachtbrief\n1 Absender" });
            Assert.AreEqual("1-2:1789 3-4:1791", string.Join(" ", d.Select(x => x.od + "-" + x.@do + ":" + x.sds.Un)), "SDS u istom PDF-u sa CIM-om");
        }

        [TestMethod]
        public void B2_pravi_fajlovi()
        {
            var folder = @"S:\Agenti\CimProvera\prompt\primeri_SDS";
            if (!Directory.Exists(folder)) Assert.Inconclusive("nema foldera primera");
            var cfg = RegresijaTests.Cfg(Path.Combine(Path.GetTempPath(), "sds_" + Guid.NewGuid().ToString("N"))); cfg.CitanjeApi = false; cfg.Konekcija = null;
            using (var c = new LokalniCitac(cfg, null, PravilaSkup.Ucitaj(cfg.PravilaFolder, cfg.PravilaFajl, cfg.StanjeFolder, null).Kp))
            {
                var un = Directory.GetFiles(folder, "*.pdf").OrderBy(x => x).SelectMany(f => Prilozi.Raspakivanje.Raspakuj(Path.GetFileName(f), File.ReadAllBytes(f), new List<string>())).SelectMany(p => c.Klasifikuj(p, c.Strane(p)).Dokumenti).ToList();
                Console.WriteLine(string.Join("\n", un.Select(x => x.Tip + " " + x.Opis)));
                Assert.IsTrue(un.All(x => x.Tip == TipDokumenta.Sds), string.Join(", ", un.Select(x => x.Tip)));
                CollectionAssert.AreEquivalent(new[] { "1789|8|II|5.0|2022-12-28", "1791|8|II|4.0|2026-11-16" }, un.Select(x => string.Join("|", x.Sds.Un, x.Sds.Klasa, x.Sds.GrupaPakovanja, x.Sds.Verzija, x.Sds.Revizija)).ToArray());
            }
        }

        // ---------------------------------------------------------------- provera po vozu

        private static CimList List(string r62, string un, string naziv, string nhm, int kola, int od, bool prazna = false)
        {
            var c = new CimList { Obrazac = "CIM" };
            c.R1 = new Model.Strana { Status = StatusRubrike.Popunjeno, Naziv = "BorsodChem Zrt.", Tekst = "BorsodChem Zrt.", Pouzdanost = 1 };
            c.R21 = new NaznacenjeRobe { Status = StatusRubrike.Popunjeno, Tekst = (prazna ? "LEER, letzte Ladung 80, UN " : "80, UN ") + un + " " + naziv + ", 8, II", UnBrojevi = { un }, Pouzdanost = 1 };
            c.R23 = new TekstRubrika { Status = StatusRubrike.Popunjeno, Tekst = "X", Pouzdanost = 1 };
            c.R24 = new ListaRubrika { Status = StatusRubrike.Popunjeno, Tekst = nhm, Stavke = { new SifraTekst { Sifra = nhm } }, Pouzdanost = 1 };
            c.R18 = new ListaRubrika { Status = StatusRubrike.Popunjeno, Stavke = Enumerable.Range(od, kola).Select(i => new SifraTekst { Tekst = V384Tests.Kolo(i) }).ToList(), Pouzdanost = 1 };
            c.R62 = new Identifikacija { Zemlja = "55", Stanica = "12420-6", Preduzece = "2155", Broj = r62 };
            return c;
        }
        private static RezultatProvere Mail(params object[] sadrzaj)
        {
            var r = new RezultatProvere(); int i = 0;
            foreach (var x in sadrzaj)
                if (x is CimList c) { var d = new Dokument { Tip = TipDokumenta.Cim, Fajl = "cim" + ++i + ".pdf", Cim = { c } }; r.Dokumenti.Add(d); r.Listovi.Add(new RezultatLista { Cim = c, Dokument = d, Oznaka = d.Fajl }); }
                else if (x is SdsPodaci s) r.Dokumenti.Add(new Dokument { Tip = TipDokumenta.Sds, Fajl = "sds" + s.Un + ".pdf", Sds = s });
                else r.Dokumenti.Add((Dokument)x);
            return r;
        }
        private static SdsPodaci Sds(string un, string proizvod = "", string dob = "BorsodChem Zrt.") => new SdsPodaci { Un = un, Proizvod = proizvod, Dobavljac = dob, Pouzdanost = 0.95, Odeljaka = 16 };
        private static MailZaDosije M(int uid, string prethodni = "") => new MailZaDosije { Oznaka = "UID " + uid, MessageId = "m" + uid, Posiljalac = "a@borsodchem.eu", Naslov = "CIM", Vreme = new DateTime(2026, 12, 10).AddHours(uid), Prethodni = prethodni.Length > 0 ? new List<string> { prethodni } : new List<string>() };
        [TestMethod]
        public void B3_list_upucuje_na_spisak_u_istom_PDF_u()
        {
            // UID 4025: r21 „Siehe Wagenliste (22 Wg)“, roba je na stranama „Kocsijegyzék / Wagenliste“ istog PDF-a; stari list (3 kola) zamenjen sa dva nova (2 + 1)
            Dokument Spisak(string fajl, int od, int n)
            {
                var sp = new SpisakKola { Kola = Enumerable.Range(od, n).Select(i => new KolaNaSpisku { Broj = V384Tests.Kolo(i), Nhm = "281512" }).ToList() };
                LokalniCitac.RidSaSpiska(sp, Enumerable.Range(1, n).SelectMany(i => new[] { i + ".)  80, UN 1824 Nátrium-hidroxid oldat, 8, II", " 80, UN 1824 NATRIUMHYDROXIDLÖSUNG, 8, II" }));
                Assert.IsTrue(sp.Kola.All(k => k.KemlerUn == "80/1824"));
                return new Dokument { Tip = TipDokumenta.SpisakKola, Fajl = fajl, Spisak = { sp } };
            }
            var bz = new CimList { R21 = new NaznacenjeRobe { Tekst = "Siehe Wagenliste" }, RidSpiska = "80, UN 1824 NATRIUMHYDROXIDLÖSUNG, 8, II" };
            Assert.AreEqual("80/1824", Baza.PosaoIzDokumenata.RidBroj(bz)); StringAssert.Contains(Baza.PosaoIzDokumenata.RidOpis(bz), "UN 1824");
            CimList Bez(string r62) { var c = List(r62, "1824", "", "281512", 0, 1); c.R21.Tekst = "Siehe Wagenliste (3 Wg) Netto: 584.234 KG NAOH: 49,25-49,5 %"; c.R21.UnBrojevi.Clear(); return c; }
            var r = Mail(Bez("0001"), Bez("0002"), Bez("0003"), Spisak("cim1.pdf", 1, 3), Spisak("cim2.pdf", 1, 2), Spisak("cim3.pdf", 3, 1));
            var v = SdsProvera.Proveri(r, null, null, M(1), null, false).Voz;
            Assert.AreEqual("0 od 1", v.Stanje()); Assert.AreEqual(3, v.Roba[0].Kola); Assert.AreEqual("", v.Roba[0].Nesigurno);
            StringAssert.Contains(Zahtevi(r).Single(), "Za robu Nátrium-hidroxid oldat, UN 1824, NHM 281512");
        }

        [TestMethod]
        public void OM_obrazac_trazi_SDS_samo_za_kola_sa_neto_masom()
        {
            var d = new Dokument { Fajl = "om.xlsx", Om = new ObrazacOm() };
            d.Om.Kola.Add(new KolaOm { Broj = "338078184144", Rid = "268/1005" });
            Assert.AreEqual(0, SdsProvera.RobaSaSpiska(new[] { d }, new string[0]).Count, "prazna neočišćena kola");
            d.Om.Kola.Add(new KolaOm { Broj = "338078184145", Rid = "268/1005", NetoT = 44.55 });
            Assert.AreEqual(1, SdsProvera.RobaSaSpiska(new[] { d }, new string[0]).Single().Kola);
            Assert.AreEqual(44.55, ObrazacOmCitac.IzTeksta("1 3380 7818 414-4 268/1005 44,55").Kola.Single().NetoT);
            Assert.IsNull(ObrazacOmCitac.IzTeksta("1 3380 7818 414-4 268/1005").Kola.Single().NetoT);
        }

        [TestMethod, TestCategory("V385")]
        public void A1_za_SDS_vazi_UN_sa_lista_istih_kola()   // CIM UID 5723 UN 1077, zahtev za OM UID 5742 UN 1007 (drugi mail, bez iste niti)
        {
            var st = Stanje();
            var list = SdsProvera.Proveri(Mail(List("0001", "1077", "Propilen", "290122", 3, 1)), null, st, M(1), null, false);
            Assert.AreEqual(3, list.Voz.Kola.Count); SdsProvera.Zapamti(st, list, "UID 1", true);
            var om = new Dokument { Fajl = "om.xlsx", Om = new ObrazacOm() };
            foreach (var k in list.Voz.Kola) om.Om.Kola.Add(new KolaOm { Broj = k, Rid = "23/1007", NetoT = 44.6 });
            var r = Mail(om);
            var i = SdsProvera.Proveri(r, null, st, M(2), null, false);
            Assert.IsFalse(Int(r).Contains("1007")); Assert.AreEqual("1077", i.Voz.Roba.Single().Un);
        }

        private static List<string> Zahtevi(RezultatProvere r) => r.Listovi.SelectMany(l => l.Nalazi).Where(n => n.Pravilo == SdsProvera.Pravilo && !n.SamoInterno).Select(n => n.Tekst).ToList();
        private static string Int(RezultatProvere r) => string.Join("\n", r.Listovi.SelectMany(l => l.Nalazi).Where(n => n.SamoInterno).Select(n => n.Tekst));
        private static SdsStanje Stanje() => SdsStanje.Ucitaj(Path.Combine(Path.GetTempPath(), "sds_" + Guid.NewGuid().ToString("N")));

        [TestMethod]
        public void B3_posao_7284_cetiri_robe_dva_SDS_a()
        {
            var r = Mail(List("0001", "1824", "Nátrium-hidroxid oldat", "2815120000", 15, 1), List("0002", "1824", "Nátrium-hidroxid oldat", "281512", 7, 16), List("0003", "1789", "Hydrochloric acid", "280610", 6, 30),
                         List("0004", "2031", "Nitric acid", "280800", 1, 40), List("0005", "1791", "Hypochlorite solution", "282890", 1, 41), Sds("1789", "HYDROCHLORIC ACID SOLUTION"), Sds("1791", "Sodium hypochlorite", "BASF SE"));
            var i = SdsProvera.Proveri(r, null, Stanje(), M(4025), null, false);
            Assert.AreEqual("2 od 4", i.Voz.Stanje());
            var z = Zahtevi(r);
            Assert.AreEqual(2, z.Count, "jedan red po robi, bez obzira na broj kola i listova");
            StringAssert.Contains(z[0], "Za robu Nátrium-hidroxid oldat, UN 1824, NHM 281512 nije dostavljen bezbednosni list (SDS). Molimo da ga pošaljete.");
            StringAssert.Contains(z[1], "UN 2031, NHM 280800");
            StringAssert.Contains(Int(r), "dobavljač BASF SE nije pošiljalac iz r1");
            Assert.AreEqual(22, i.Voz.Roba.First(x => x.Un == "1824").Kola);
            // zahtev menja izveštaj: ispravan list → izveštaj pošiljaocu samo sa ovim zahtevom
            Assert.AreEqual(Izvestaj.VrstaIzvestaja.Posiljaocu, Izvestaj.Odluci(r, null, false, true, false, false, Rezim.Test, false).Vrsta);
            Motor.Dedupliciraj(r); Assert.AreEqual(2, Zahtevi(r).Count, "redovi se ne spajaju");
        }

        [TestMethod]
        public void B3_isti_UN_sa_dva_NHM_i_pogresan_UN()
        {
            var r = Mail(List("0001", "1993", "Solvent naphtha", "270750", 3, 1), List("0002", "1993", "Pyrolysis oil", "270799", 3, 10), Sds("1993", "Pyrolysis oil"));
            Assert.AreEqual("1 od 2", SdsProvera.Proveri(r, null, null, M(1), null, false).Voz.Stanje());
            StringAssert.Contains(Zahtevi(r).Single(), "NHM 270750", "SDS pripada robi istog naziva");
            Assert.AreEqual("0 od 1", SdsProvera.Proveri(Mail(List("0001", "1077", "Propilena", "290122", 3, 1), List("0002", "1077", "Propilena", "2901", 3, 10)), null, null, M(1), null, false).Voz.Stanje(), "skraćen NHM je ista roba");
            r = Mail(List("0001", "1202", "Diesel fuel", "271019", 3, 1), Sds("1203", "Petrol"));
            Assert.AreEqual("0 od 1", SdsProvera.Proveri(r, null, null, M(1), null, true).Voz.Stanje());
            StringAssert.Contains(Zahtevi(r).Single(), "Received SDS is for UN 1203; UN 1202 is needed.");
            Assert.AreEqual("0 od 1", SdsProvera.Proveri(Mail(List("0001", "1202", "Diesel", "271019", 3, 1), new SdsPodaci { Un = "1202", Pouzdanost = 0.5 }), null, null, M(1), null, false).Voz.Stanje(), "nesiguran SDS ne pokriva");
        }

        [TestMethod]
        public void B6_B7_SDS_u_kasnijem_mailu_i_zahtev_jednom()
        {
            var st = Stanje();
            var r1 = Mail(List("0001", "1202", "Diesel fuel", "271019", 3, 1), List("0002", "1203", "Petrol", "271012", 3, 10));
            var i1 = SdsProvera.Proveri(r1, null, st, M(1), null, false); Assert.AreEqual(2, Zahtevi(r1).Count);
            SdsProvera.Zapamti(st, i1, "UID 1", true);
            var r2 = Mail(List("0001", "1202", "Diesel fuel", "271019", 3, 1), List("0002", "1203", "Petrol", "271012", 3, 10));
            var i2 = SdsProvera.Proveri(r2, null, st, M(2), null, false);
            Assert.AreEqual(0, Zahtevi(r2).Count, "isti voz – zahtev samo jednom"); StringAssert.Contains(Int(r2), "već traženo od pošiljaoca (UID 1)");
            SdsProvera.Zapamti(st, i2, "UID 2", true);
            var r3 = Mail(Sds("1202", "Diesel"), Sds("1203", "Petrol"));
            var i3 = SdsProvera.Proveri(r3, null, st, M(3, "m1"), null, false);
            StringAssert.Contains(string.Join("\n", i3.Interno), "SDS kompletan: 2 od 2");
            SdsProvera.Zapamti(st, i3, "UID 3", false);
            Assert.AreEqual(1, st.Vozovi.Count); Assert.AreEqual(0, SdsProvera.Sazetak(st, new DateTime(2026, 12, 11)).Count);
            // drugi voz iste robe – traži se ponovo
            var r4 = Mail(List("0009", "1202", "Diesel fuel", "271019", 3, 100));
            SdsProvera.Proveri(r4, null, st, M(4), null, false); Assert.AreEqual(1, Zahtevi(r4).Count, "svaki voz, i kada je ista roba ranije vožena");
        }

        [TestMethod]
        public void B8_posao_i_pravac_za_tabelu()
        {
            var k = new[] { "1", "2", "3", "4" };
            (int, int, string, decimal)[] G(int j, int g, decimal n, params string[] kk) => kk.Select(x => (j, g, x, n)).ToArray();
            Assert.AreEqual((10, 1), Baza.UpisUBazu.PosaoSds(k, G(10, 1, 50, k).Concat(G(10, 2, 0, k))), "puna u dolasku, prazna u povratku");
            Assert.AreEqual((12, 2), Baza.UpisUBazu.PosaoSds(k, G(10, 2, 50, k).Concat(G(12, 2, 50, k))), "noviji obrt");
            Assert.AreEqual((0, 0), Baza.UpisUBazu.PosaoSds(k, G(10, 1, 50, "1", "7", "8", "9")), "jedna zajednicka kola nisu isti voz");
            Assert.AreEqual((0, 0), Baza.UpisUBazu.PosaoSds(new string[0], G(10, 1, 50, k)));
            Assert.AreEqual("1 od 2 – NEDOSTAJE 1", Saobracaj.Common.TmpJobsUpiti.SdsStanje(1, 2));
            Assert.AreEqual("2 od 2", Saobracaj.Common.TmpJobsUpiti.SdsStanje(2, 2));
            Assert.AreEqual("", Saobracaj.Common.TmpJobsUpiti.SdsStanje(0, 0));
        }

        [TestMethod]
        public void B4_prazna_neociscena_cisterna()
        {
            var st = Stanje();
            var r = Mail(List("0001", "1202", "Diesel fuel", "992210", 3, 1, prazna: true));
            var i = SdsProvera.Proveri(r, null, st, M(1), null, false);
            Assert.IsNull(i.Voz); Assert.AreEqual(0, Zahtevi(r).Count); StringAssert.Contains(Int(r), "pun dolazak istih kola nije nađen");
            SdsProvera.Zapamti(st, SdsProvera.Proveri(Mail(List("0002", "1202", "Diesel fuel", "271019", 3, 1), Sds("1202", "Diesel")), null, st, M(2), null, false), "UID 2", true);
            r = Mail(List("0003", "1202", "Diesel fuel", "992210", 3, 1, prazna: true));
            SdsProvera.Proveri(r, null, st, M(30 * 24), null, false);
            Assert.AreEqual(0, Zahtevi(r).Count); StringAssert.Contains(Int(r), "važi SDS dolaska (UID 2, 1 od 1)");
        }

        [TestMethod]
        public void B7_samo_interno()
        {
            var kp = Mail(List("0001", "1202", "Diesel fuel", "271019", 3, 1)); kp.Listovi[0].KpRezim = true;
            SdsProvera.Proveri(kp, null, null, M(1), null, false); Assert.AreEqual(0, Zahtevi(kp).Count, "KP list"); StringAssert.Contains(Int(kp), "SDS nedostaje");
            var nas = Mail(List("0001", "1202", "Diesel fuel", "271019", 3, 1)); nas.InterniPosiljalac = true;
            SdsProvera.Proveri(nas, null, null, M(1), null, false); Assert.AreEqual(0, Zahtevi(nas).Count, "pošiljalac iz KP");
            var bezNhm = Mail(List("0001", "1202", "Diesel fuel", "", 3, 1));
            SdsProvera.Proveri(bezNhm, null, null, M(1), null, false); Assert.AreEqual(0, Zahtevi(bezNhm).Count); StringAssert.Contains(Int(bezNhm), "NHM nije pročitan");
            var sken = List("0001", "1202", "Diesel fuel", "271019", 3, 1); sken.R21.Pouzdanost = 0.6; var rs = Mail(sken);
            SdsProvera.Proveri(rs, null, null, M(1), null, false); Assert.AreEqual(0, Zahtevi(rs).Count, "nesigurno pročitan UN");
            var bezRid = List("0001", "", "Wheat", "100199", 3, 1); bezRid.R21 = new NaznacenjeRobe { Status = StatusRubrike.Popunjeno, Tekst = "Wheat" }; bezRid.R23 = new TekstRubrika();
            var spisak = new Dokument { Tip = TipDokumenta.SpisakKola, Fajl = "cit23.xlsx", Spisak = { new SpisakKola { Kola = { new KolaNaSpisku { Broj = V384Tests.Kolo(1), Nhm = "271019", KemlerUn = "30/1202" } } } } };
            var rb = Mail(bezRid, spisak); SdsProvera.Proveri(rb, null, null, M(1), null, false);
            Assert.AreEqual(0, Zahtevi(rb).Count); StringAssert.Contains(Int(rb), "RID poznat samo sa spiska kola");
            var nista = Mail(bezRid); Assert.IsNull(SdsProvera.Proveri(nista, null, null, M(1), null, false).Voz); Assert.AreEqual("", Int(nista), "voz bez RID robe");
        }
    }
}
