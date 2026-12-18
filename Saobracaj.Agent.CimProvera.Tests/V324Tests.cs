using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Agent.CimProvera.Pravila;
using Saobracaj.Agent.CimProvera.Prilozi;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>
    /// v3.2.4 (PROMPT_v3.2.4): A – rani spisak kola bez neto mase (ID 1650 Carpinis → Busca), B – CIT 7 u istom mailu sa listovima (UID 904),
    /// D – kola odlučuju, E – prekid veze sa sandučetom, F – strane „liči na CIM/CUV“ preko API-ja, I – isti spisak dvaput (1692).
    /// </summary>
    [TestClass]
    public class V324Tests
    {
        private static PravilaSkup pravila;
        private string koren;

        [ClassInitialize]
        public static void Init(TestContext _)
        {
            var put = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "pravila", "cim_validation_rules.json");
            pravila = PravilaSkup.IzTeksta(File.ReadAllText(put), put);
        }

        [TestInitialize]
        public void Pocetak() { koren = Path.Combine(Path.GetTempPath(), "cimprovera-v324-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(koren); }

        [TestCleanup]
        public void Kraj() { if (Directory.Exists(koren)) Directory.Delete(koren, true); }

        private static Poklapanje Pk() => new Poklapanje(UpisUBazuTests.Sif());

        /// <summary>Ispravan UIC broj kola (12 cifara) iz prvih 11 cifara.</summary>
        private static string Uic(string p11)
        {
            for (var d = 0; d <= 9; d++) if (BrojKolaUic.KontrolnaIspravna(p11 + d)) return p11 + d;
            throw new InvalidOperationException(p11);
        }

        /// <summary>12 cifara sa POGREŠNOM UIC kontrolnom cifrom.</summary>
        private static string Neispravan(string p11)
        {
            for (var d = 0; d <= 9; d++) if (!BrojKolaUic.KontrolnaIspravna(p11 + d)) return p11 + d;
            throw new InvalidOperationException(p11);
        }

        // ------------------------------------------------------------------------------------------- A

        [TestMethod]
        public void A1_kolona_NHM_bez_sifre_u_zaglavlju_i_cetvorocifren_NHM_po_kolima()
        {
            // CIT 23 Carpinis (xlsm): kolona „NHM code“, po kolima „2710“; neto prazno (spisak pre utovara)
            var redovi = new List<string[]>
            {
                new[] { "CIT 23 – Wagon list" }, new[] { "Train nr.", "BIO1" },
                new[] { "No", "Wagon number", "Axles", "Tare weight [kg]", "Net loaded weight [kg]", "Gross weight [kg]", "NHM code" },
                new[] { "1", Uic("33845874001"), "4", "23500", "", "23500", "2710" },
                new[] { "2", Uic("33845874002"), "4", "23700", "", "23700", "2710" },
            };
            var s = ExcelCitac.AnalizaRedova(redovi, pravila.Kp, "CIT23.xlsm", "excel", "Excel").First(x => x.Tip == TipDokumenta.SpisakKola).Spisak[0];
            Assert.AreEqual(2, s.Kola.Count);
            StringAssert.StartsWith(s.Kola[0].Nhm, "2710", "NHM po kolima iz kolone „NHM code“");
            Assert.IsFalse(s.Kola.Any(k => k.Prazna), "bruto = tara ne znači prazna kola");
        }

        [TestMethod]
        public void A1_recenica_uputstva_nije_oznaka_praznih_kola()
        {
            var s = new SpisakKola();
            s.Kola.Add(new KolaNaSpisku { Broj = Uic("33845874001"), TaraKg = 23500, BrutoKg = 23500 });
            s.Kola.Add(new KolaNaSpisku { Broj = Uic("33845874002"), TaraKg = 23700, BrutoKg = 23700 });
            // list „Parametri“: rečenica uputstva sa „empty wagons“
            var redovi = new List<string[]> { new[] { "Note: the weighing of the empty wagons is not permitted at the loading station, use the tare from the wagon." } };
            ExcelCitac.PraznaPoZaglavlju(redovi, s);
            Assert.IsFalse(s.Kola.Any(k => k.Prazna));
            Assert.AreEqual("", s.NhmZaglavlje);
            // natpis (kratka ćelija) i dalje označava prazna kola (Zmajevo – Kelebia: „Ware | empty wagons | 9922“)
            ExcelCitac.PraznaPoZaglavlju(new List<string[]> { new[] { "Ware", "empty wagons" } }, s);
            Assert.IsTrue(s.Kola.All(k => k.Prazna));
            Assert.AreEqual("992200", s.NhmZaglavlje);
        }

        [TestMethod]
        public void A2_spisak_bez_neto_mase_neto_i_bruto_NULL_tara_sa_spiska()
        {
            var s = new SpisakKola { NhmZaglavlje = "271000" };
            s.Kola.Add(new KolaNaSpisku { Broj = Uic("33845874001"), TaraKg = 23500, BrutoKg = 23500 });
            s.Kola.Add(new KolaNaSpisku { Broj = Uic("33845874002"), TaraKg = 23700, BrutoKg = 23700 });
            var p = PosaoIzDokumenata.IzSpiska(s, Pk(), "", "CIT23.xlsm");
            Assert.IsFalse(p.V.ContainsKey("Neto1"), "neto se ne upisuje (ni 0)");
            Assert.IsFalse(p.V.ContainsKey("Bruto1"), "bruto = tara se ne upisuje");
            Assert.AreEqual(47.2m, p.V["Tara1"]);
            Assert.IsTrue(p.Interno.Any(x => x.Contains("bez neto mase") && x.Contains("pre utovara")), string.Join(" | ", p.Interno));
            Assert.IsFalse(p.Prazna);
            // posao je po tovarnom listu prazan (Lukavac, NHM 9922) – nije „spisak pre utovara“
            Assert.IsFalse(PosaoIzDokumenata.IzSpiska(s, Pk(), "992200", "").Interno.Any(x => x.Contains("bez neto mase")));
            // „tara“ 51 t po kolima nije tara kola (Prahovo 05: 924,4 t za 18 kola je neto) – nije „spisak pre utovara“
            var pr = new SpisakKola();
            for (var i = 0; i < 18; i++) pr.Kola.Add(new KolaNaSpisku { Broj = "3384587401" + i.ToString("00"), TaraKg = 51355 });
            Assert.IsFalse(PosaoIzDokumenata.IzSpiska(pr, Pk(), "", "").Interno.Any(x => x.Contains("bez neto mase")));
            // kasnija verzija spiska sa netom popunjava neto i bruto
            s.Kola[0].NetoKg = 60000; s.Kola[0].BrutoKg = 83500; s.Kola[1].NetoKg = 60100; s.Kola[1].BrutoKg = 83800;
            var p2 = PosaoIzDokumenata.IzSpiska(s, Pk(), "", "CIT23 v2.xlsm");
            Assert.AreEqual(120.1m, p2.V["Neto1"]);
            Assert.AreEqual(167.3m, p2.V["Bruto1"]);
            Assert.IsFalse(p2.Interno.Any(x => x.Contains("bez neto mase")));
        }

        [TestMethod]
        public void A2_neto_sa_drugog_spiska_i_bruto_tara_ranog_CIT23_daju_bruto_neto_plus_tara()
        {
            // ID 1650 (krug J): stavke – neto po kolima iz K200/Bio1, tara i bruto = tara iz CIT23 pre utovara; red „Ukupno“ CIT23: tara = bruto 570,08 t
            var s = new SpisakKola { UkupnoTaraKg = 47200, UkupnoBrutoKg = 47200 };
            s.Kola.Add(new KolaNaSpisku { Broj = Uic("33845874001"), TaraKg = 23500, NetoKg = 57000, BrutoKg = 23500, Nhm = "100100" });
            s.Kola.Add(new KolaNaSpisku { Broj = Uic("33845874002"), TaraKg = 23700, NetoKg = 57300, BrutoKg = 23700, Nhm = "100100" });
            var p = PosaoIzDokumenata.IzSpiska(s, Pk(), "100100", "");
            Assert.IsFalse(p.SpisakNeuskladjen, string.Join(" | ", p.Napomene));
            Assert.AreEqual(114.3m, p.V["Neto1"]);
            Assert.AreEqual(47.2m, p.V["Tara1"]);
            Assert.AreEqual(161.5m, p.V["Bruto1"]);
        }

        [TestMethod]
        public void A4_broj_voza_Train_nr_iz_bilo_koje_rubrike()
        {
            Assert.AreEqual("BIO1", PosaoIzDokumenata.BrojVozaIzR7("Train nr. BIO1"));
            Assert.AreEqual("264F", PosaoIzDokumenata.BrojVozaIzR7("Train number 264F"));
            Assert.AreEqual("264F", PosaoIzDokumenata.BrojVozaIzR7("Train no: 264F"));
            Assert.IsNull(PosaoIzDokumenata.BrojVozaIzR7("Train nr. ABC"), "oznaka bez cifre nije broj voza");
        }

        [TestMethod]
        public void A5_dokument_bez_brojeva_kola_nije_spisak()
        {
            // dokument bez ijednog ispravnog broja kola → ostalo; K200.pdf sa kolima i spisak jednih kola (UID 280) ostaju spiskovi
            var bio = new Dokument { Tip = TipDokumenta.SpisakKola, Fajl = "Bio1.pdf", Opis = "spisak kola" };
            bio.Spisak.Add(new SpisakKola { Kola = { new KolaNaSpisku { Broj = Neispravan("12345678901") }, new KolaNaSpisku { Broj = Neispravan("98765432109") } } });
            var k200 = new Dokument { Tip = TipDokumenta.SpisakKola, Fajl = "K200.pdf", Opis = "spisak kola" };
            k200.Spisak.Add(new SpisakKola { Kola = { new KolaNaSpisku { Broj = Uic("33845874001") }, new KolaNaSpisku { Broj = Uic("33845874002") } } });
            var jedna = new Dokument { Tip = TipDokumenta.SpisakKola, Fajl = "20261118101943.pdf", Opis = "spisak kola" };
            jedna.Spisak.Add(new SpisakKola { Kola = { new KolaNaSpisku { Broj = Uic("33845874003") } } });
            var r = new RezultatPriloga { Dokumenti = { bio, k200, jedna } };
            LokalniCitac.NijeSpisakBezKola(r);
            Assert.AreEqual(TipDokumenta.Ostalo, bio.Tip);
            Assert.AreEqual(0, bio.Spisak.Count);
            StringAssert.StartsWith(bio.Opis, "nije spisak kola");
            Assert.AreEqual(TipDokumenta.SpisakKola, k200.Tip);
            Assert.AreEqual(1, k200.Spisak.Count);
            Assert.AreEqual(TipDokumenta.SpisakKola, jedna.Tip, "spisak jednih kola (CIM za jedan vagon) ostaje spisak");
        }

        // ------------------------------------------------------------------------------------------- B

        private static Cit7Zahtev Cit7UputnaBusca() => new Cit7Zahtev
        {
            MestoIzdavanja = "Busca", StanicaIzdavanja = "83 13013-4 Italy",
            Izmene = { new Cit7Izmena { Rubrika = "10", Vrednost = "Cuneo" }, new Cit7Izmena { Rubrika = "12", Vrednost = "83 13020-9" } },
        };

        [TestMethod]
        public void B_CIT7_bez_r62_vezan_po_starim_vrednostima_i_broju_voza()
        {
            // UID 904: CIT 7 i dva lista u istom mailu, r62 prazno na svima
            var a = new ZapisLista { Fajl = "CIM 263E.pdf", R10 = "Busca", R12 = "83 13013-4" };
            var b = new ZapisLista { Fajl = "CIM 270F.pdf", R10 = "Torino Orbassano", R12 = "83 07005-8" };
            var (v, osnov) = Cit7Provera.PoStarimVrednostima(Cit7UputnaBusca(), new List<ZapisLista> { a, b }, "CIT7 263E.pdf");
            Assert.AreSame(a, v);
            Assert.IsTrue(osnov.Any(x => x.Contains("stara r10")), string.Join(", ", osnov));
            Assert.IsTrue(osnov.Any(x => x.Contains("broj voza 263")), string.Join(", ", osnov));
        }

        [TestMethod]
        public void B_CIT7_broj_voza_razlicit_ili_dva_kandidata_nema_veze()
        {
            var a = new ZapisLista { Fajl = "CIM 263E.pdf", R10 = "Busca", R12 = "83 13013-4" };
            Assert.IsNull(Cit7Provera.PoStarimVrednostima(Cit7UputnaBusca(), new List<ZapisLista> { a }, "CIT7 270F.pdf").veza, "broj voza se ne poklapa");
            var a2 = new ZapisLista { Fajl = "CIM drugi.pdf", R10 = "Busca", R12 = "83 13013-4" };
            var a3 = new ZapisLista { Fajl = "CIM treci.pdf", R10 = "Busca", R12 = "83 13013-4" };
            Assert.IsNull(Cit7Provera.PoStarimVrednostima(Cit7UputnaBusca(), new List<ZapisLista> { a2, a3 }, "CIT7.pdf").veza, "dva jednaka kandidata – nepovezan");
            var c = new ZapisLista { Fajl = "CIM 263E.pdf", R10 = "Torino", R12 = "83 07005-8" };
            Assert.IsNull(Cit7Provera.PoStarimVrednostima(Cit7UputnaBusca(), new List<ZapisLista> { c }, "CIT7 263E.pdf").veza, "stara uputna se ne slaže sa listom");
        }

        // ------------------------------------------------------------------------------------------- D

        [TestMethod]
        public void D_kola_odlucuju_kada_su_poznata_za_obe_grupe()
        {
            Assert.AreEqual("isti", UpisUBazu.OdlukaPoKolima(20, 20, 0.8));
            Assert.AreEqual("deljenje", UpisUBazu.OdlukaPoKolima(20, 20, 0.79));
            Assert.AreEqual("deljenje", UpisUBazu.OdlukaPoKolima(20, 20, 0.2));
            Assert.AreEqual("razliciti", UpisUBazu.OdlukaPoKolima(20, 20, 0.19));
            Assert.AreEqual("razliciti", UpisUBazu.OdlukaPoKolima(20, 20, 0));
            Assert.AreEqual("nepoznato", UpisUBazu.OdlukaPoKolima(0, 20, 0), "kola jedne grupe nisu poznata – odlučuju ostali znaci");
            Assert.AreEqual("nepoznato", UpisUBazu.OdlukaPoKolima(20, 0, 0));
            var a = Enumerable.Range(1, 10).Select(i => Uic("3384587400" + (i - 1))).ToList();
            Assert.AreEqual(1.0, UpisUBazu.UdeoIstihKola(a, a));
            Assert.AreEqual(0.1, UpisUBazu.UdeoIstihKola(a, a.Take(1).Concat(Enumerable.Range(0, 9).Select(i => Uic("3184665100" + i))).ToList()), 1e-9);
        }

        // ------------------------------------------------------------------------------------------- E

        [TestMethod]
        public void E_upozorenje_tek_posle_tri_neuspela_prolaza_i_jedno_obavestenje_o_oporavku()
        {
            var t0 = new DateTimeOffset(2026, 11, 26, 1, 47, 0, TimeSpan.FromHours(1));
            var (p, s1, _) = PrekidVeze.Neuspeh(null, t0, "Host nije dostupan");
            Assert.IsFalse(s1);
            var (p2, s2, t2) = PrekidVeze.Neuspeh(p, t0.AddMinutes(2), "Host nije dostupan");
            Assert.IsFalse(s2);
            StringAssert.Contains(t2, "upozorenje se šalje posle 3");
            var (p3, s3, t3) = PrekidVeze.Neuspeh(p2, t0.AddMinutes(4), "Host nije dostupan");
            Assert.IsTrue(s3, "treći uzastopni neuspeo prolaz – upozorenje");
            StringAssert.Contains(t3, PrekidVeze.Vreme(t0));
            p3.UpozorenjePoslato = true;
            var (p4, s4, _) = PrekidVeze.Neuspeh(p3, t0.AddMinutes(6), "Host nije dostupan");
            Assert.IsFalse(s4, "jedno upozorenje po prekidu");
            Assert.AreEqual(t0, p4.Od);
            var o = PrekidVeze.Oporavak(p4, t0.AddMinutes(28), 5);
            StringAssert.Contains(o, "ponovo radi");
            StringAssert.Contains(o, "Prekid od " + PrekidVeze.Vreme(t0) + " do " + PrekidVeze.Vreme(t0.AddMinutes(28)));
            StringAssert.Contains(o, "28 min");
            StringAssert.Contains(o, "Obrađeno posle prekida: 5 mailova");
            Assert.IsNull(PrekidVeze.Oporavak(null, t0, 0));
            // jedna greška DNS-a (08:19) – bez upozorenja
            Assert.IsFalse(PrekidVeze.Neuspeh(null, t0, "DNS").posaljiUpozorenje);
        }

        [TestMethod]
        public void E_prekid_u_stanju_i_dnevnom_sazetku()
        {
            var t0 = new DateTimeOffset(DateTime.Today.AddHours(1).AddMinutes(47));
            var (p, _, _) = PrekidVeze.Neuspeh(null, t0, "Host nije dostupan");
            p = PrekidVeze.Neuspeh(p, t0.AddMinutes(2), "Host nije dostupan").prekid;
            var st = new Stanje { PrekidSanduceta = p };
            var vracen = JsonConvert.DeserializeObject<Stanje>(JsonConvert.SerializeObject(st));
            Assert.AreEqual(2, vracen.PrekidSanduceta.Neuspelih, "prekid preživi kraj prolaza (--once)");
            var bez = DnevniSazetak.Sastavi(koren, DateTime.Today, "Test", "server", "3.2.4");
            StringAssert.Contains(bez, "PREKIDI VEZE SA SANDUČETOM: –");
            DnevniSazetak.ZapisiPrekid(koren, p, t0.AddMinutes(28), 5);
            var sa = DnevniSazetak.Sastavi(koren, DateTime.Today, "Test", "server", "3.2.4");
            StringAssert.Contains(sa, "PREKIDI VEZE SA SANDUČETOM:");
            StringAssert.Contains(sa, "01:47 – 02:15");
            StringAssert.Contains(sa, "obrađeno 5 mailova");
        }

        // ------------------------------------------------------------------------------------------- F

        [TestMethod]
        public void F_API_ostalo_sa_citatom_skida_rucnu_proveru_osim_kada_mail_pominje_CIM_ili_ima_list()
        {
            var s = new ApiOdbacenaStrana { Strana = 2, Vrsta = "transit declaration T1", Citat = "TRANSIT ACCOMPANYING DOCUMENT", Pouzdanost = 0.97,
                                            Napomena = "str. 2: liči na obrazac CIM/CUV (delimično pročitan natpis obrasca „frachtbrief“), a nije pročitana kao tovarni list – ručna provera" };
            List<(string, bool, ApiOdbacenaStrana)> L() => new List<(string, bool, ApiOdbacenaStrana)> { ("10412760.pdf", false, s) };
            // Zaduženje ID 1711: naslov ne pominje CIM, u mailu nema tovarnog lista → nije nepročitana, „nema CIM/CUV – bez odgovora“
            var i1 = new Ishod();
            Obrada.ApiOdbaceneStrane(L(), new List<Dokument>(), i1, "Zaduženje ID 1711 HROM3908 - LKWA9039086 - IMPORT", "U prilogu dokumenta.", null);
            Assert.AreEqual(0, i1.NisuProcitani.Count);
            Assert.AreEqual(1, i1.ApiOdbacene.Count);
            StringAssert.Contains(i1.ApiOdbacene[0], "API: nije tovarni list – transit declaration T1 (0,97)");
            Assert.IsFalse(Obrada.MozdaCim(i1, "Zaduženje ID 1711 HROM3908", "U prilogu dokumenta."));
            // naslov pominje CIM → ručna provera ostaje (uz odluku API-ja)
            var i2 = new Ishod();
            Obrada.ApiOdbaceneStrane(L(), new List<Dokument>(), i2, "CIM za voz 264", "", null);
            Assert.AreEqual(1, i2.NisuProcitani.Count);
            StringAssert.Contains(i2.NisuProcitani[0], "liči na obrazac CIM/CUV");
            StringAssert.Contains(i2.NisuProcitani[0], "API: nije tovarni list");
            Assert.AreEqual(0, i2.ApiOdbacene.Count);
            Assert.IsTrue(Obrada.MozdaCim(i2, "CIM za voz 264", ""));
            // v3.6.0 A4 (odluka korisnika, namerna promena): u mailu je tovarni list, a carinska strana (T1) ima API ≥ 0,95 → ne ide na ručnu proveru
            var i3 = new Ishod();
            Obrada.ApiOdbaceneStrane(L(), new List<Dokument> { new Dokument { Tip = TipDokumenta.Cim, Fajl = "a.pdf" } }, i3, "Zaduženje ID 1711", "", null);
            Assert.AreEqual(0, i3.NisuProcitani.Count);
            Assert.AreEqual(1, i3.ApiOdbacene.Count);
            // ispod 0,95 uz list ostaje ručna provera (kopija ili poleđina)
            s.Pouzdanost = 0.93;
            var i4 = new Ishod();
            Obrada.ApiOdbaceneStrane(L(), new List<Dokument> { new Dokument { Tip = TipDokumenta.Cim, Fajl = "a.pdf" } }, i4, "Zaduženje ID 1711", "", null);
            Assert.AreEqual(1, i4.NisuProcitani.Count);
            StringAssert.Contains(i4.NisuProcitani[0], "kopija ili poleđina");
        }

        [TestMethod]
        public void F_citat_vrste_mora_biti_na_strani_i_parsiranje_opisa()
        {
            Assert.IsTrue(LokalniCitac.CitatNaStrani("TRANSIT ACCOMPANYING DOCUMENT", "… TRANSIT ACCOMPANYING DOCUMENT  MRN 26HU… "));
            Assert.IsTrue(LokalniCitac.CitatNaStrani("Rechnung / Invoice", "RECHNUNG Nr. 4711"), "bar polovina reči");
            Assert.IsFalse(LokalniCitac.CitatNaStrani("Commercial invoice", "Frachtbrief Lettre de voiture"), "citat koga nema na strani");
            Assert.IsFalse(LokalniCitac.CitatNaStrani("", "INVOICE"), "bez citata – ručna provera ostaje");
            var a = CitanjeApi.Parsiraj("{\"vrsta\":\"ostalo\",\"pouzdanost_vrste\":0.97,\"opis_vrste\":\"transit declaration T1\",\"citat_vrste\":\"TRANSIT ACCOMPANYING DOCUMENT\",\"rubrike\":{}}");
            Assert.AreEqual("transit declaration T1", a.OpisVrste);
            Assert.AreEqual("TRANSIT ACCOMPANYING DOCUMENT", a.CitatVrste);
            Assert.IsTrue(CitanjeApi.IspravanOdgovor("{\"vrsta\":\"ostalo\",\"pouzdanost_vrste\":0.97,\"opis_vrste\":\"x\",\"citat_vrste\":\"y\"}", CitanjeApi.SistemVrsta));
            StringAssert.Contains(CitanjeApi.SistemVrsta, "opis_vrste");
            StringAssert.StartsWith(CitanjeApi.SistemVrsta, CitanjeApi.Sistem);
        }

        [TestMethod]
        public void F_dnevni_sazetak_strane_koje_je_API_odbacio()
        {
            var bez = DnevniSazetak.Sastavi(koren, DateTime.Today, "Test", "server", "3.2.4");
            StringAssert.Contains(bez, "STRANE KOJE JE API ODBACIO KAO NE-TOVARNI LIST: 0");
        }

        private static ApiRubrika R(string v, double p = 0.9, string citat = null) => new ApiRubrika { Vrednost = v, Citat = citat ?? v, Pouzdanost = p };

        [TestMethod]
        public void F_list_iz_rubrika_API_ja()
        {
            var a = new ApiStrana { Vrsta = "cim", PouzdanostVrste = 0.9 };
            a.Rubrike["1"] = R("ZADUŽENJE d.o.o.\nBulevar 1\n11000 Beograd, RS");
            a.Rubrike["4"] = R("Primalac SPA\nVia Roma 1\nRovigo, IT");
            a.Rubrike["21"] = R("Ugalj");
            a.Rubrike["62"] = R("72 16503 3212 12345");
            a.Rubrike["8"] = R("ID 1711", 0.9, "");            // bez citata – nije dokaz
            a.Rubrike["16"] = R("Niš 2026-11-25", 0.3);         // ispod praga
            var c = LokalniCitac.CimIzApi(a, "ZADUŽENJE ID 1711");
            Assert.IsNotNull(c);
            Assert.AreEqual("API", c.Sablon);
            Assert.AreEqual("CIM", c.Obrazac);
            Assert.AreEqual(0.5, c.PouzdanostStrane, "nalazi o sadržaju samo interni");
            Assert.IsTrue(c.R1.Popunjena);
            StringAssert.Contains(c.R1.Tekst, "ZADUŽENJE");
            Assert.IsFalse(c.R8.Popunjena, "rubrika bez citata se ne prihvata");
            Assert.IsFalse(c.R16.Popunjena, "rubrika ispod praga se ne prihvata");
            // bez strana (r1/r4) – nije list
            var b = new ApiStrana { Vrsta = "cim" };
            b.Rubrike["62"] = R("72 16503 3212 12345");
            Assert.IsNull(LokalniCitac.CimIzApi(b));
            Assert.IsNull(LokalniCitac.CimIzApi(null));
            var cuv = new ApiStrana { Vrsta = "cuv" };
            cuv.Rubrike["1"] = R("Pošiljalac"); cuv.Rubrike["29"] = R("Šid 2026-11-25");
            Assert.AreEqual("CUV", LokalniCitac.CimIzApi(cuv).Obrazac);
        }
    }
}
