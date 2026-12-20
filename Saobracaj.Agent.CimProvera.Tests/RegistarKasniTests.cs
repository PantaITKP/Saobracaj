using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MimeKit;
using Newtonsoft.Json.Linq;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Agent.CimProvera.Pravila;
using Saobracaj.Agent.CimProvera.Prilozi;
using Saobracaj.Agent.CimProvera.Radionica;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>
    /// Registar grešaka kasnog perioda (verzije 3.2–3.3.3, redovi R-L… bez automatskog testa): jedan test po redu registra. Test proverava ISPRAVNO
    /// ponašanje iz reda (ulaz → očekivano) – i za greške koje još nisu ispravljene ili čekaju odluku (takav test pada dok se greška ne ispravi).
    /// Pravila koja se izvršavaju samo nad bazom (UpisUBazu / ParoviPoslova sa SQL-om) proveravaju se do granice baze, pa su Inconclusive.
    /// Originali mailova: kopija arhive (Testiranje\_Provera_3.4\ulaz_arhiva\UID_n.eml); bez fajla test je Inconclusive.
    /// </summary>
    [TestClass]
    public class RegistarKasniTests
    {
        private static PravilaSkup pravila;
        private const string Arhiva = @"C:\Users\Stefan\Desktop\Testiranje\_Provera_3.4\ulaz_arhiva\";
        private const string Prilozi33 = @"C:\Users\Stefan\Desktop\Testiranje\_Provera_3.3\_prilozi\";

        [ClassInitialize]
        public static void Init(TestContext _)
        {
            var put = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "pravila", "cim_validation_rules.json");
            pravila = PravilaSkup.IzTeksta(File.ReadAllText(put), put);
        }

        // =========================================================================================== pomoćne

        private static MimeMessage Mail(int uid)
        {
            var f = Arhiva + "UID_" + uid + ".eml";
            if (!File.Exists(f)) Assert.Inconclusive("Nema maila: " + f);
            return MimeMessage.Load(f);
        }

        private static string Domen(MimeMessage m)
        {
            var od = m.From.Mailboxes.FirstOrDefault()?.Address ?? "";
            return od.Contains("@") ? od.Substring(od.LastIndexOf('@') + 1) : "";
        }

        /// <summary>Događaji maila kao u agentu (ObradaPoruke: naslov, telo bez citata, datum, domen pošiljaoca, šifarnik stanica).</summary>
        private static List<Dogadjaj> Dog(int uid, Poklapanje pk = null)
        {
            var m = Mail(uid);
            return IzvlacenjeDogadjaja.Izvuci(m.Subject, ObradaPoruke.TeloMaila(m), m.Date, Domen(m), pk == null ? null : Stanica(pk));
        }

        private static Func<string, int?> Stanica(Poklapanje pk) => n => { var p = pk.Stanica(n); return p.Pouzdanost >= 85 ? p.Id : null; };

        private static string Opis(IEnumerable<Dogadjaj> d) => string.Join(" | ", d.Select(x => x + (x.Vreme.HasValue ? " {" + x.Vreme.Value.ToString("dd.MM.yyyy HH:mm zzz") + "}" : "")));

        private static DateTime? Lokalno(Dogadjaj d) => d.Vreme?.DateTime;

        /// <summary>Šifarnik iz UpisUBazuTests + stanice i partneri iz redova registra.</summary>
        private static Sifarnici Sif()
        {
            var s = UpisUBazuTests.Sif();
            void St(int id, string opis, string drz, bool gr = false, string kod = "") => s.Stanice.Add(new StanicaZapis { Id = id, Opis = opis, Drzava = drz, Granicna = gr, Kod = kod });
            St(600, "Šabac", "SRB"); St(601, "Visonta", "HU"); St(602, "Lazarevac", "SRB"); St(603, "Dinazzano Scalo", "");
            St(604, "Prijepolje gr.", "SRB", true); St(605, "Prijepolje teretna", "SRB"); St(27, "Bar", "MNE"); St(606, "Niš ranžirna", "SRB");
            St(607, "Crveni Krst", "SRB"); St(608, "Kapikule", "TR", true); St(609, "Radinac", "SRB"); St(610, "Kiskunhalas", "HU"); St(611, "Rajka", "HU");
            St(612, "Lukavac", "BA"); St(613, "Zvornik Novi", "BA"); St(614, "Brasina gr.", "SRB", true); St(615, "Bukowno", "PL"); St(616, "Lyshchitsy", "BY");
            s.Stanice.First(x => x.Id == 118).Granicna = true;   // Dimitrovgrad gr.
            s.Partneri.Add(new PartnerZapis { PaSifra = 4001, PaNaziv = "LQA DOO", PaDoNaziv = "LQA d.o.o. Beograd", Drzava = "SRB" });
            s.Nhm.Add(new NhmZapis { Id = 400, Kod8 = "39260000", Nivo = 4, Naziv = "Ostali proizvodi od plastike" });
            s.Nhm.Add(new NhmZapis { Id = 401, Kod8 = "12010000", Nivo = 4, Naziv = "Soja" });
            return s.Pripremi();
        }

        private static Poklapanje Pk() => new Poklapanje(Sif());

        private static T F<T>(T r, string tekst, double pouzdanost = 0.95) where T : Rubrika
        {
            r.Status = StatusRubrike.Popunjeno; r.Pouzdanost = pouzdanost; r.Tekst = tekst ?? "";
            return r;
        }

        /// <summary>Tovarni list sa otpravnom, uputnom i prevozom (r57 kao tekst „UIC NAZIV DEONICA“ po redu).</summary>
        private static CimList List(string otp, string up, params string[] r57)
        {
            var c = new CimList();
            c.R1 = F(new Model.Strana { Naziv = "Pošiljalac doo" }, "Pošiljalac doo");
            c.R4 = F(new Model.Strana { Naziv = "Primalac doo" }, "Primalac doo");
            c.R16 = F(new Preuzimanje { Mesto = otp }, otp);
            c.R10 = F(new MestoIsporuke { Stanica = up }, up);
            c.R57 = F(new PrevozniciRubrika(), string.Join("\n", r57));
            foreach (var x in r57)
            {
                var d = x.Split(new[] { ' ' }, 3);
                c.R57.Prevoznici.Add(new Model.Prevoznik { Sifra = d[0], Naziv = d.Length > 1 ? d[1] : "", Deonica = d.Length > 2 ? d[2] : "" });
            }
            return c;
        }

        private static PodaciPosla Napravi(CimList c, Poklapanje pk = null, string naslov = null, string fajl = "cim.pdf") =>
            PosaoIzDokumenata.Napravi(c, new Dokument { Fajl = fajl }, null, pk ?? Pk(), pravila.Kp, naslov);

        private static string Poreklo(PodaciPosla p, string kolona) =>
            p.Poreklo.FirstOrDefault(x => x.Kolona == kolona) is PoljePorekla po ? po.Tekst + " | kandidati: " + po.Kandidati : "(nema porekla)";

        private static IEnumerable<Nalaz> Svi(RezultatProvere r) => r.Listovi.SelectMany(l => l.Nalazi.Concat(l.Nalazi.SelectMany(n => n.Takodje)));

        private static AgentConfig Cfg(string stanje)
        {
            Directory.CreateDirectory(stanje);
            var cfg = RegresijaTests.Cfg(stanje);
            cfg.CitanjeApi = false; cfg.ApiKljuc = null;   // nikad mreža iz testa
            cfg.Konekcija = null; cfg.UpisUBazu = false;   // nikad baza iz testa
            return cfg;
        }

        /// <summary>v3.3.4: greška koju na serveru rešava API na skenu – bez zapisa u kešu API-ja test nije primenljiv (Inconclusive), ne pada.</summary>
        private static void TraziApi(IEnumerable<Dokument> dokumenti)
        {
            if (!(dokumenti ?? new List<Dokument>()).Any(d => d.Cim.Any(c => c.ApiRubrike.Count > 0) || (d.Opis ?? "").Contains("[API:")))
                Assert.Inconclusive("Nema odgovora API-ja u kešu korisnika za strane ovog slučaja – greška se proverava sa API-jem (agent šalje sken na API).");
        }

        private static string NovoStanje() => Path.Combine(Path.GetTempPath(), "CimProveraTest", "registar-kasni-" + Guid.NewGuid().ToString("N"));

        private static List<(string ime, byte[] sadrzaj)> PriloziMaila(MimeMessage m, Func<string, bool> uzmi = null) =>
            Raspakivanje.PriloziMaila(m).Where(p => uzmi == null || uzmi(p.ime)).ToList();

        /// <summary>Provera priloga kao u agentu (lokalni OCR, bez API-ja i baze).</summary>
        private static Ishod Proveri(IEnumerable<(string ime, byte[] sadrzaj)> prilozi, string od, DateTime dan, string naslov = null, string telo = null, bool api = false)
        {
            var cfg = Cfg(NovoStanje());
            // v3.3.4: kao agent na serveru – sken ide na API; odgovori SAMO iz keša korisnika (api_kes), nikad mreža (ApiSamoKes, bez ključa)
            if (api)
            {
                cfg.CitanjeApi = true; cfg.ApiSamoKes = true;
                cfg.ApiKesFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Saobracaj", "CimProvera", "api_kes");
                var kes = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Saobracaj", "CimProvera", "kes");
                if (Directory.Exists(kes)) cfg.KesFolder = kes;
            }
            var pr = PravilaSkup.Ucitaj(cfg.PravilaFolder, cfg.PravilaFajl, cfg.StanjeFolder, null);
            using (var c = new LokalniCitac(cfg, null, pr.Kp))
            {
                var o = new Obrada(pr, c, null, cfg.PragPouzdanosti) { NaslovMaila = naslov, TeloMaila = telo };
                return o.Proveri(prilozi.ToList(), od, false, dan, false);
            }
        }

        /// <summary>Stanje poruke poslednje obrade (<see cref="ObradiMail"/>) – razlog privremene greške.</summary>
        private static Stanje.PorukaStanje PoslednjeStanje;

        /// <summary>Ceo tok obrade maila (ObradaPoruke) bez baze, API-ja i slanja – poruke se samo pripremaju.</summary>
        private static RezultatObrade ObradiMail(int uid)
        {
            var m = Mail(uid);
            var cfg = Cfg(NovoStanje());
            var pr = PravilaSkup.Ucitaj(cfg.PravilaFolder, cfg.PravilaFajl, cfg.StanjeFolder, null);
            var transport = Saobracaj.Agent.CimProvera.Mail.Slanje.Transport; var samo = Saobracaj.Agent.CimProvera.Mail.Slanje.SamoPriprema;
            Saobracaj.Agent.CimProvera.Mail.Slanje.Transport = (c, x) => { }; Saobracaj.Agent.CimProvera.Mail.Slanje.SamoPriprema = true;
            try
            {
                using (var c = new LokalniCitac(cfg, null, pr.Kp))
                {
                    var o = new ObradaPoruke(cfg, new Log(null) { Tiho = true }, new Obrada(pr, c, null, cfg.PragPouzdanosti), pr, Stanje.Ucitaj(cfg.StanjeFolder), false);
                    PoslednjeStanje = new Stanje.PorukaStanje();
                    return o.Obradi(new UlaznaPoruka { Poruka = m, Uid = uid, Folder = "INBOX", Kljuc = "INBOX/" + uid, Izvor = "eml" }, PoslednjeStanje);
                }
            }
            finally { Saobracaj.Agent.CimProvera.Mail.Slanje.Transport = transport; Saobracaj.Agent.CimProvera.Mail.Slanje.SamoPriprema = samo; }
        }

        private static void ZahtevaWord()
        {
            WordUPdf.UcitajKljuc();
            if (!WordUPdf.KljucUcitan) Assert.Inconclusive("Syncfusion licencni ključ nije učitan (" + WordUPdf.StanjeKljuca + ") – Word prilog se ne pretvara u PDF.");
        }

        private static void DugiTest(string opis)
        {
            if (Environment.GetEnvironmentVariable("CIMPROVERA_DUGI_TESTOVI") != "1")
                Assert.Inconclusive("Merenje trajanja pune obrade (" + opis + ") traje više minuta – pokreće se samo uz CIMPROVERA_DUGI_TESTOVI=1.");
        }

        private static void SamoBaza(string gde) =>
            Assert.Inconclusive("Pravilo se izvršava samo nad bazom (" + gde + ") – jedinični ulaz bez baze ne postoji; proveren je deo do baze.");

        // =========================================================================================== 3.2 (24.11.)

        [TestMethod]
        public void R_L002_neto_je_bruto_minus_tara_kada_su_obe_poznate()
        {
            // 1044 voz 265 Ruma (test mail 007): neto 0,001 t uz bruto 2.487 i taru 627 → neto = bruto − tara = 1.860
            var c = List("Ruma", "Cava Tigozzi", "3212 KP Ruma-Šid", "2183 MIR Šid-Cava Tigozzi");
            c.R25 = F(new Masa(), "Neto: 1 kg\nTara: 627 000 kg\nBruto: 2 487 000 kg");
            c.R21 = F(new NaznacenjeRobe(), "30 kola kukuruz");
            var p = Napravi(c);
            Assert.AreEqual(2487.000m, p.V["Bruto1"], Poreklo(p, "Bruto1"));
            Assert.AreEqual(627.000m, p.V["Tara1"], Poreklo(p, "Tara1"));
            Assert.AreEqual(1860.000m, p.V["Neto1"], Poreklo(p, "Neto1"));
        }

        [TestMethod]
        public void R_L003_broj_kola_iz_r21_ili_spiska_nikad_0()
        {
            // 1044 voz 265: upisano 0 kola iako su kola na spisku i u r21 → BrojKola1 30
            var c = List("Ruma", "Cava Tigozzi", "3212 KP Ruma-Šid");
            c.R18 = F(new ListaRubrika(), "vidi spisak kola / see wagon list");
            c.R21 = F(new NaznacenjeRobe(), "KUKURUZ U ZRNU, 30 KOLA / 30 WAGONS");
            Assert.AreEqual(30, Napravi(c).V["BrojKola1"]);
            var s = new SpisakKola();
            for (int i = 0; i < 30; i++) s.Kola.Add(new KolaNaSpisku { Broj = "3387939" + (10000 + i), TaraKg = 20000, NetoKg = 60000 });
            Assert.AreEqual(30, PosaoIzDokumenata.IzSpiska(s, Pk(), "100500", "spisak.xlsx").V["BrojKola1"]);
        }

        [TestMethod]
        public void R_L004_platilac_iz_OCR_iskvarene_r7_ili_INTERNO_kandidat()
        {
            // 1044/1504, 1049/1050/1507: r7 OCR „EurclogSystem … Frachtzanter“ → platilac EurologSystem (1857) ili kandidat
            var c = List("Zvornik Novi", "Bukowno", "3212 KP Brasina gr.-Subotica gr.");
            c.R7 = F(new ListaRubrika(), "Frachtzanter fur Strecke SRB: EurclogSystem doo Beograd", 0.7);
            var p = Napravi(c);
            var po = p.Poreklo.First(x => x.Kolona == "PlatilacID");
            Assert.IsTrue(Equals(p.V["PlatilacID"], 1857) || (po.Kandidati ?? "").Contains("1857") || p.Interno.Any(x => x.Contains("1857")),
                "PlatilacID " + p.V["PlatilacID"] + " | " + Poreklo(p, "PlatilacID") + " | INTERNO: " + string.Join("; ", p.Interno));
        }

        [TestMethod]
        public void R_L006_jedan_voz_jedan_posao_Zvornik_Bukowno()
        {
            // 1049 + 1050 (047): ista pošiljka (6 kola, 326,15 / 151,6 / 477,75) – original sa r62 i kopija bez pouzdane r62 su jedan list, jedan voz
            ListPosla L(string kljuc, int dok)
            {
                var p = new PodaciPosla { KljucPosiljke = kljuc, NetoKg = 326150, TaraKg = 151600, BrutoKg = 477750, Obrazac = "CIM" };
                p.V["Stanica1ID"] = 614; p.V["Stanica3ID"] = 328; p.V["OtpravnaID"] = 613; p.V["UputnaID"] = 615; p.V["BrojKola1"] = 6;
                p.Kola = Enumerable.Range(0, 6).Select(i => "33554956" + (1000 + i)).ToList();
                return new ListPosla { P = p, DokId = dok, Oznaka = kljuc };
            }
            var listovi = UpisUBazu.SpojiKopije(new List<ListPosla> { L("r62:72-16509-3212-001234", 1), L("sadrzaj:abc", 2) });
            Assert.AreEqual(1, listovi.Count, "original i kopija su isti list");
            Assert.AreEqual(1, UpisUBazu.Vozovi(listovi).Count, "jedan voz = jedan posao");
        }

        [TestMethod]
        public void R_L009_Stanica3_strana_stanica_nije_izlazna_granica()
        {
            // 1052 UMIAS 347: Stanica3 = Dinazzano Scalo (strana stanica) → granična stanica u Srbiji ili prazno uz INTERNO
            var c = List("Lazarevac", "Dinazzano Scalo", "3212 KP LAZAREVAC-DINAZZANO SCALO");
            var p = Napravi(c);
            var s3 = p.V.TryGetValue("Stanica3ID", out var v) ? v as int? : null;
            Assert.AreNotEqual(603, s3, "Dinazzano Scalo nije granica u Srbiji: " + Poreklo(p, "Stanica3ID"));
            if (s3 == null) Assert.IsTrue(p.Interno.Any(x => x.Contains("Izlazna granica")), string.Join("; ", p.Interno));
            else Assert.IsTrue(new[] { 381, 328, 118, 93, 604, 614 }.Contains(s3.Value), "Stanica3 " + s3 + " nije granična stanica u Srbiji");
        }

        [TestMethod]
        public void R_L013_NHM_iz_r24()
        {
            // 1060 gips Šabac – Visonta (035): NHM prazan → NHM grupe iz r24
            var c = List("Šabac", "Visonta", "3212 KP ŠABAC-SUBOTICA GR.", "2155 RCH KELEBIA-VISONTA");
            c.R24 = F(new ListaRubrika { Stavke = { new SifraTekst { Sifra = "25201000" } } }, "25201000");
            c.R21 = F(new NaznacenjeRobe { OpisRobe = "GIPS" }, "GIPS / GYPSUM");
            var p = Napravi(c);
            Assert.AreEqual(93, p.V["NHM1"], Poreklo(p, "NHM1"));
        }

        [TestMethod]
        public void R_L014_Stanica3_Subotica_gr_iz_prevoznog_puta()
        {
            // 1060/1512 gips Šabac – Visonta: r57 bez deonice, prevozni put „Šabac – Subotica gr. – Kelebia – Visonta“ → Stanica3 = Subotica gr. (328)
            var c = List("Šabac", "Visonta", "3212 KP", "2155 RCH");
            c.R50 = F(new TekstRubrika(), "Šabac - Subotica gr. - Kelebia - Visonta");
            var p = Napravi(c);
            Assert.AreEqual(328, p.V["Stanica3ID"], Poreklo(p, "Stanica3ID") + " | INTERNO: " + string.Join("; ", p.Interno));
        }

        [TestMethod]
        public void R_L015_intermodal_bez_NHM_najcesci_NHM_sa_spiska()
        {
            // 1061/1062 HER-SAD 83/82 (036): Excel CIM bez NHM-a → NHM1 = najčešći NHM sa spiska (po tovarnim jedinicama)
            var s = new SpisakKola { NhmJedinica = { "392690", "392690", "392690", "870899" } };
            for (int i = 0; i < 3; i++) s.Kola.Add(new KolaNaSpisku { Broj = "3380495" + (6000 + i), Uti = { "LKWA 05096" + i }, TaraKg = 26000, NetoKg = 30000 });
            var p = PosaoIzDokumenata.IzSpiska(s, Pk(), "", "Wagenliste.xls");
            Assert.AreEqual(400, p.V["NHM1"], Poreklo(p, "NHM1"));
        }

        [TestMethod]
        public void R_L017_izlazna_granica_mora_biti_granicni_prelaz()
        {
            // 1064/1516 Niš – Bar (044): „Prijepolje gr.“ spojen sa „Prijepolje teretna“ → Stanica3 Prijepolje gr. kada je u šifarniku granični prelaz, inače INTERNO
            var c = List("Niš ranžirna", "Bar", "3212 KP NIŠ RANŽIRNA-PRIJEPOLJE GR.", "2266 ZPCG BIJELO POLJE-BAR");
            var p = Napravi(c);
            Assert.AreEqual(604, p.V["Stanica3ID"], Poreklo(p, "Stanica3ID"));
            // šifarnik bez graničnog prelaza (samo „Prijepolje teretna“): Stanica3 prazna + INTERNO, nikad teretna stanica
            var s = Sif(); s.Stanice.RemoveAll(x => x.Id == 604); s.Pripremi();
            var p2 = Napravi(List("Niš ranžirna", "Bar", "3212 KP NIŠ RANŽIRNA-PRIJEPOLJE GR.", "2266 ZPCG BIJELO POLJE-BAR"), new Poklapanje(s));
            var s3 = p2.V.TryGetValue("Stanica3ID", out var v) ? v as int? : null;
            Assert.AreNotEqual(605, s3, "Prijepolje teretna nije granični prelaz: " + Poreklo(p2, "Stanica3ID"));
            if (s3 == null) Assert.IsTrue(p2.Interno.Any(x => x.Contains("granica")), string.Join("; ", p2.Interno));
        }

        [TestMethod]
        public void R_L018_Stanica1_iz_prevoznog_puta_i_kola_iz_CIM()
        {
            // 1065/1517 (047): Stanica1 prazna i 0 kola → Stanica1 iz prevoznog puta (r13 „VIA ŠID/TOVARNIK“), kola iz CIM-a (r18)
            var c = List("Lyshchitsy", "Sremska Mitrovica", "3212 KP");
            c.R13 = F(new ListaRubrika(), "13.4 VIA TOVARNIK/ŠID GR.");
            var kola = new[] { "31 51 6650 008-1", "31 51 6650 012-3", "31 51 6650 029-7" }.Where(k => BrojKolaUic.KontrolnaIspravna(k)).ToList();
            if (kola.Count == 0) kola = new[] { "33 87 7929 332-7" }.ToList();
            c.R18 = F(new ListaRubrika(), string.Join("\n", kola));
            foreach (var k in kola) c.R18.Stavke.Add(new SifraTekst { Tekst = k });
            var p = Napravi(c);
            Assert.AreEqual(381, p.V["Stanica1ID"], Poreklo(p, "Stanica1ID"));
            Assert.AreEqual(kola.Count, p.V["BrojKola1"], Poreklo(p, "BrojKola1"));
        }

        [TestMethod]
        public void R_L026_spisak_praznih_uz_natovaren_voz_nije_grupa_1()
        {
            // 1500 Zmajevo: spisak praznih kola upisan kao grupa 1 (0 / 728,26 / 728,26) umesto soje → grupa 1 soja 27 kola, neto 1.342,55
            var soja = new SpisakKola(); var prazna = new SpisakKola();
            for (int i = 0; i < 27; i++)
            {
                soja.Kola.Add(new KolaNaSpisku { Broj = "3387665" + (1000 + i), TaraKg = 26972, NetoKg = 49724 });
                prazna.Kola.Add(new KolaNaSpisku { Broj = "3387665" + (1000 + i), TaraKg = 26972 });
            }
            Assert.AreEqual(true, UpisUBazu.Natovaren(soja));
            Assert.AreNotEqual(true, UpisUBazu.Natovaren(prazna), "spisak bez neta (samo tara) nije natovaren voz");
            var zSoja = new ZapisTl { Kljuc = "r62:soja", Smer = 1, Nhm4 = "1201", BrojKola = 27, Neto = 1342550, Tara = 728260, Bruto = 2070810 };
            var zPrazna = new ZapisTl { Kljuc = "spisak:prazna", Prazna = true, BrojKola = 27, Neto = 0, Tara = 728260, Bruto = 728260 };
            var g = UpisUBazu.Grupe(new[] { zSoja, zPrazna });
            CollectionAssert.AreEqual(new[] { zSoja }, g[0], "grupa 1 = soja");
            Assert.AreEqual(1342550, g[0].Sum(z => z.Neto ?? 0));
        }

        [TestMethod]
        public void R_L028_BROJ_KOLA_samo_ceo_broj()
        {
            // događaji, prvi krug 3.2: BROJ_KOLA „1,5“, „5,5“, „4,5“, „120-7“
            var d = IzvlacenjeDogadjaja.Izvuci("Info", "Kašnjenje je 1,5 h. Izmena utovara: 4,5 vagona. Kola 93 85 4992 120-7 kocsi otkačena. 5,5 wagons more.",
                new DateTimeOffset(2026, 11, 24, 10, 0, 0, TimeSpan.FromHours(1)), "kprevoz.co.rs");
            Assert.IsFalse(d.Any(x => x.Tip == "BROJ_KOLA" && !x.Raspon), Opis(d));
            Assert.IsFalse(d.Any(x => x.Tip == "BROJ_KOLA" && !Regex.IsMatch(x.Vrednost, @"^\d+$")), Opis(d));
        }

        [TestMethod]
        public void R_L029_mesto_dogadjaja_dobija_ID_stanice()
        {
            // događaji, prvi krug 3.2: MestoID NULL (i za Suboticu) → „DOLAZAK Subotica“ dobija ID stanice
            var pk = Pk();
            var d = IzvlacenjeDogadjaja.Izvuci("Info", "The train arrived at Subotica at 10:30.", new DateTimeOffset(2026, 11, 24, 11, 0, 0, TimeSpan.FromHours(1)), "crw.sk", Stanica(pk));
            var dol = d.FirstOrDefault(x => x.Tip == "DOLAZAK");
            Assert.IsNotNull(dol, Opis(d));
            Assert.IsTrue(dol.MestoID == 327 || dol.MestoID == 328, "MestoID " + dol.MestoID + " (" + dol.MestoTekst + ")");
        }

        [TestMethod]
        public void R_L030_prepiska_sa_vise_vozova_nije_znak_para()
        {
            // Eurolog „RE: Status najave“ (ex256 / 272F): opšti naslov sam nije oznaka voza (prerekvizit); znak „ista prepiska“ se odlučuje u ParGrupa nad bazom
            Assert.AreEqual(0, UpisUBazu.KljuceviPara("RE: Status najave").Count(), "opšti naslov nema ključ para");
            var k256 = UpisUBazu.KljuceviPara("CUV ex256").ToList(); var k272 = UpisUBazu.KljuceviPara("CIM 272F").ToList();
            Assert.IsFalse(k256.Intersect(k272).Any(), "256 i 272F nisu isti voz");
            SamoBaza("UpisUBazu.ParGrupa – „visevozna“ prepiska iz tmpDokument/tmpJobs");
        }

        [TestMethod]
        public void R_L034_ista_granicna_stanica_na_oba_kraja_se_ne_prepisuje()
        {
            // 1468 TIK: list 9 loše pročitan – uputna Kapikule i Stanica3 Dimitrovgrad gr. (ista granica na oba kraja) → uputna Crveni Krst, Stanica3 prazna
            var c = List("Kapikule", "Crveni Krst", "3212 KP DIMITROVGRAD GR.-DIMITROVGRAD GR.", "1076 TCDD KAPIKULE-SVILENGRAD");
            var p = Napravi(c);
            Assert.AreEqual(607, p.V["UputnaID"], Poreklo(p, "UputnaID"));
            Assert.IsNull(p.V.TryGetValue("Stanica3ID", out var s3) ? s3 : null, Poreklo(p, "Stanica3ID"));
        }

        [TestMethod]
        public void R_L039_tara_iz_neuskladjenog_spiska_kada_je_potpun()
        {
            // 1592/1644 SAD-HER 81 grupa 2: Tara NULL iako je spisak potpun (595,6 t) → tara po kolima ostaje, neto/bruto sa spiska ne
            var s = new SpisakKola { UkupnoBrutoKg = 1200000 };
            for (int i = 0; i < 20; i++) s.Kola.Add(new KolaNaSpisku { Broj = "3356499" + (3000 + i), TaraKg = 29780, NetoKg = 25000 });
            var p = PosaoIzDokumenata.IzSpiska(s, Pk(), "", "Specification Novi Sad-Herne 81.xls");
            Assert.AreEqual(595.600m, p.V["Tara1"], Poreklo(p, "Tara1") + " | " + string.Join("; ", p.Napomene));
        }

        [TestMethod]
        public void R_L043_nepoznata_masa_je_NULL_nikad_0()
        {
            // 1571, 1589, 1614 – prazna kola bez tare: Tara/Bruto NULL, Neto 0 (OP_924)
            var p = new PodaciPosla { Prazna = true, Obrazac = "CUV" };
            var z = ZapisTl.Iz(new ListPosla { P = p });
            Assert.IsNull(z.Tara, "tara nije na dokumentu");
            Assert.IsNull(z.Bruto, "bruto nije na dokumentu");
            Assert.AreEqual(0d, z.Neto, "prazna kola – neto 0");
            var ps = PosaoIzDokumenata.IzSpiska(new SpisakKola { Kola = { new KolaNaSpisku { Broj = "338779293327", Prazna = true } } }, Pk(), "992200", "x");
            Assert.IsNull(ps.V.TryGetValue("Tara1", out var t1) ? t1 : null, "spisak praznih bez tare: Tara1 " + t1);
            Assert.IsNull(ps.V.TryGetValue("Bruto1", out var b1) ? b1 : null, "spisak praznih bez tare: Bruto1 " + b1);
        }

        [TestMethod]
        public void R_L047_treca_masa_se_racuna()
        {
            // 1644/1698 SAD-HER 81 grupa 2: neto i tara poznati, bruto prazan → bruto 1.097,789 (izračunato)
            var c = List("Novi Sad", "Herne", "3212 KP NOVI SAD-SUBOTICA GR.");
            c.R25 = F(new Masa(), "Neto: 502 189 kg\nTara: 595 600 kg");
            var p = Napravi(c);
            Assert.AreEqual(1097.789m, p.V["Bruto1"], Poreklo(p, "Bruto1"));
            StringAssert.Contains(Poreklo(p, "Bruto1"), "izračunat");
        }

        [TestMethod]
        public void R_L048_isti_skup_kola_u_istoj_grupi_je_nova_verzija()
        {
            // 1692/1811 005NISBAR26: dva aktivna spiska istih 18 kola → jedna aktivna teretnica (stari spisak zamenjen)
            var a = new SpisakKola(); var b = new SpisakKola();
            for (int i = 0; i < 18; i++) { a.Kola.Add(new KolaNaSpisku { Broj = "3387393" + (8000 + i) }); b.Kola.Add(new KolaNaSpisku { Broj = "3387393" + (8000 + i) }); }
            Assert.AreEqual(1.0, UpisUBazu.Preklapanje(a, b), 1e-9);
            SamoBaza("UpisUBazu.UpisiTeretnicu – zamena aktivne teretnice istih kola");
        }

        [TestMethod]
        public void R_L055_CIT7_menja_posao_lista_iz_istog_maila()
        {
            // UID 904: CIT 7 vezan za 264E, a izmene upisane u stari posao 264F (ista kola) → izmene na posao 264E iz istog maila
            var m = Mail(904);
            Assert.IsTrue(UpisUBazu.KljuceviPara("264E").Any() && !UpisUBazu.KljuceviPara("264E").Intersect(UpisUBazu.KljuceviPara("264F")).Any(), "264E i 264F nisu isti voz");
            SamoBaza("UpisUBazu.PrimeniCit7 – izbor posla po poslovima maila / kolima (" + m.Subject + ")");
        }

        [TestMethod]
        public void R_L063_sledeci_pokusaj_upozorenja_po_lokalnom_vremenu()
        {
            // log 26.11.: „poslednji pokušaj 00:57“ u 01:49 (pomereno vreme) → „sledeći pokušaj najranije u HH:mm“ po lokalnom vremenu, i posle čuvanja stanja
            var folder = NovoStanje(); Directory.CreateDirectory(folder);
            var st = Stanje.Ucitaj(folder);
            var sada = DateTime.Now;
            st.ZapisiUpozorenje("imap", false, 6, sada);   // neuspelo slanje – ponovni pokušaj za 10 min
            st.Sacuvaj();
            st = Stanje.Ucitaj(folder);                     // stanje sa diska (JSON)
            var redovi = new List<string>();
            var log = new Log(null) { Tiho = true, Prati = x => redovi.Add(x) };
            var cfg = Cfg(folder); cfg.UpozorenjaNa = "agenti@kprevoz.co.rs";
            var agent = new AgentRad(cfg, log, false);
            var mt = typeof(AgentRad).GetMethod("Upozori", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(mt, "AgentRad.Upozori");
            var poslato = (bool)mt.Invoke(agent, new object[] { st, "imap", "Veza sa sandučetom ne radi", 6 });
            Assert.IsFalse(poslato);
            var red = redovi.FirstOrDefault(x => x.Contains("sledeći pokušaj najranije u"));
            Assert.IsNotNull(red, string.Join("\n", redovi));
            StringAssert.Contains(red, sada.AddMinutes(10).ToString("dd.MM. HH:mm"), "lokalno vreme sledećeg pokušaja");
        }

        [TestMethod]
        public void R_L064_isti_spisak_druga_roba_samo_kada_su_oba_puna_ili_oba_prazna()
        {
            // Zmajevo (krug J 3.2.4, UID 175 + 176): pravilo „isti spisak, roba pročitana drugačije“ zamenilo pun spisak praznim i otvorilo lažan posao
            var pun = new SpisakKola(); var prazan = new SpisakKola();
            for (int i = 0; i < 27; i++)
            {
                pun.Kola.Add(new KolaNaSpisku { Broj = "3387665" + (1000 + i), TaraKg = 26972, NetoKg = 49724 });
                prazan.Kola.Add(new KolaNaSpisku { Broj = "3387665" + (1000 + i), TaraKg = 26972, Prazna = true });
            }
            Assert.AreEqual(1.0, UpisUBazu.Preklapanje(pun, prazan), 1e-9);
            Assert.AreNotEqual(UpisUBazu.Natovaren(pun), UpisUBazu.Natovaren(prazan), "pun i prazan spisak nisu iste vrste – pravilo ne važi");
            SamoBaza("UpisUBazu.UpisiTeretnicu – „isti spisak (… roba pročitana drugačije)“, uslov obaIstaVrsta");
        }

        [TestMethod]
        public void R_L066_napomena_pre_utovara_samo_za_natovarena_kola()
        {
            // 1802 Lukavac (CUV praznih), 1818 Coal 17/20: lažno INTERNO „spisak bez neto mase – verovatno pre utovara“
            var prazni = new SpisakKola();
            for (int i = 0; i < 26; i++) prazni.Kola.Add(new KolaNaSpisku { Broj = "3387665" + (2000 + i), TaraKg = 23800 });
            var p = PosaoIzDokumenata.IzSpiska(prazni, Pk(), "992200", "Lukavac CUV spisak.pdf");
            Assert.IsFalse(p.Interno.Any(x => x.Contains("pre utovara")), "CUV praznih: " + string.Join("; ", p.Interno));
            var coal = new SpisakKola();
            for (int i = 0; i < 20; i++) coal.Kola.Add(new KolaNaSpisku { Broj = "3156663" + (2000 + i), TaraKg = 23800, NetoKg = 66000, BrutoKg = 89800 });
            Assert.IsFalse(PosaoIzDokumenata.IzSpiska(coal, Pk(), "270112", "Coal 20.xlsx").Interno.Any(x => x.Contains("pre utovara")), "ispravan spisak sa netom");
        }

        [TestMethod]
        public void R_L067_satl_dolazak_i_povratak_dva_posla_par_u_napomeni()
        {
            // HER-SAD86 + SAD-HER 83 (0/18 istih kola): predlog b – dva posla, „par“ u napomeni, bez INTERNO „posao treba razdvojiti“ (čeka odluku A2)
            Assert.AreEqual("razliciti", UpisUBazu.OdlukaPoKolima(18, 18, 0.0), "0/18 istih kola – različiti poslovi");
            Assert.IsTrue(UpisUBazu.KljuceviPara("HER-SAD 86").Intersect(UpisUBazu.KljuceviPara("SAD-HER 86")).Any(), "uparena oznaka šatla");
            SamoBaza("UpisUBazu.ParGrupa / UpisiTeretnicu – napomena „par“ i INTERNO „treba razdvojiti“ (odluka A2 čeka)");
        }

        [TestMethod]
        public void R_L073_jedan_voz_Lukavac02_jedan_posao_i_sa_laznim_referencama()
        {
            // 1735 + 1736 (UID 992): reference iz teksta izjave („količinu težinu …“) dale dva posla → jedan posao, 26 kola
            PodaciPosla P(string r8)
            {
                var c = List("Lukavac", "Subotica", "3212 KP SUBOTICA GR.-SUBOTICA");
                c.R8 = F(new TekstRubrika(), r8);
                c.R1 = F(new Model.Strana { Naziv = "SISECAM SODA LUKAVAC d.o.o." }, "SISECAM SODA LUKAVAC d.o.o.");
                c.R21 = F(new NaznacenjeRobe(), "13 ŽELJEZNIČKIH KOLA (VAGONA)");
                var p = Napravi(c);
                p.V["Stanica1ID"] = 328; p.V["Stanica3ID"] = 327;
                return p;
            }
            var a = P("količinu težinu"); var b = P("količinu i težinu rohe Cargo Logistics-BH d. 0.0");
            Assert.IsNull(a.V["Referenca"]); Assert.IsNull(b.V["Referenca"]);
            a.KljucPosiljke = "sadrzaj:part1"; b.KljucPosiljke = "sadrzaj:part2";
            var v = UpisUBazu.Vozovi(new List<ListPosla> { new ListPosla { P = a, DokId = 1 }, new ListPosla { P = b, DokId = 2 } });
            Assert.AreEqual(1, v.Count, "jedan voz = jedan posao");
        }

        [TestMethod]
        public void R_L089_primerci_bez_punog_citanja_UID_1090_ispod_10_min()
        {
            // UID 1090 (ID 1666): primerci istog lista punim OCR-om – 21 min 34 s → < 10 min
            DugiTest("UID 1090");
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var r = ObradiMail(1090);
            Assert.IsTrue(sw.Elapsed.TotalMinutes < 10, "trajanje " + sw.Elapsed);
            Assert.IsNotNull(r.Provera);
        }

        [TestMethod]
        public void R_L090_kljuc_lista_ne_zavisi_od_OCR_teksta_masine()
        {
            // 1734: ključ „sadrzaj:<heš>“ zavisi od OCR teksta (laptop 02ca…, server 73d9…) – isti list sa dva OCR čitanja → isti ključ
            CimList L(string r21, string r1)
            {
                var c = List("Miskolc", "Sindos", "2155 RCH MISKOLC-KELEBIA", "3212 KP SUBOTICA GR.-PREŠEVO GR.");
                c.R1 = F(new Model.Strana { Naziv = "FORTRACK Kft." }, r1);
                c.R8 = F(new TekstRubrika(), "");
                c.R8.Status = StatusRubrike.Prazno;
                c.R21 = F(new NaznacenjeRobe(), r21);
                c.R25 = F(new Masa { Tara = "326050" }, "Tara 326 050 kg");
                return c;
            }
            var a = L("PRAZNA KOLA NHM 9922 / 20 WAGONS", "FORTRACK Kft. 3527 Miskolc");
            var b = L("PRAZNA K0LA NHM 9922 / 2O WAGONS", "FORTRACK Kft, 3527 Miskoic");
            var ka = PosaoIzDokumenata.Kljuc(a, null, 9001, 621); var kb = PosaoIzDokumenata.Kljuc(b, null, 9001, 621);
            Assert.IsNotNull(ka);
            Assert.AreEqual(ka, kb, "isti list, dva OCR čitanja");
        }

        [TestMethod]
        public void R_L094_dogadjaji_HER_SAD86_po_referenci_ne_po_niti()
        {
            // UID 1307 (…1315): „… on HER-SAD 86“ vezano za lažni posao 2001 preko niti → za posao HER-SAD86 po referenci
            var d = Dog(1307);
            Assert.IsTrue(d.Any(x => x.Tip == "BROJ_VOZA" && UpisUBazu.NormOznaka(x.Vrednost) == "HERSAD86"), Opis(d));
            SamoBaza("UpisDogadjaja.PosaoZaDogadjaje / PrednostOznake – posao ispod minimuma vs. referenca");
        }

        [TestMethod]
        public void R_L104_BorsodChem_kola_sa_spiska_ZAHTEV_ZA_OM()
        {
            // 1865 BorsodChem tranzit (ID 1726): 27 kola sa spiska „ZAHTEV ZA OM BROJ“ nisu u tovarnom listu – kola i tara po odluci korisnika (docx E4, F4)
            Assert.Inconclusive("Čeka odluku korisnika (otvorena_pitanja E4 / OTVORENA_PITANJA_01.12 F4) – očekivani ishod nije određen.");
        }

        [TestMethod, TestCategory("Otvoreno")]
        public void R_L106_skenirani_Wykaz_wagonow_28_kola_UID_1087()
        {
            // 1854 (UID 1087): skenirani Wykaz wagonów (28 kola) nije pročitan → grupa 1: 28 kola, 1.119,6 / 626,25 / 1.745,85
            var m = Mail(1087);
            var i = Proveri(PriloziMaila(m, x => x.EndsWith("Scan162920.pdf", StringComparison.OrdinalIgnoreCase)), "priprema@kprevoz.co.rs", new DateTime(2026, 11, 28), m.Subject, api: true);
            TraziApi(i.Provera.Dokumenti);
            var kola = i.Provera.Dokumenti.Where(x => x.Tip == TipDokumenta.SpisakKola).SelectMany(x => x.Spisak).SelectMany(s => s.Kola).Select(k => k.Broj).Distinct().ToList();
            Assert.AreEqual(28, kola.Count, "kola sa spiska: " + kola.Count + "; dokumenti: " + Izvestaj.Dokumenti(i.Provera.Dokumenti));
            var sp = i.Provera.Dokumenti.Where(x => x.Tip == TipDokumenta.SpisakKola).SelectMany(x => x.Spisak).ToList();
            Assert.AreEqual(1119600, sp.Sum(s => s.Kola.Sum(k => k.NetoKg ?? 0)), 1000);
            Assert.AreEqual(626250, sp.Sum(s => s.Kola.Sum(k => k.TaraKg ?? 0)), 1000);
        }

        [TestMethod]
        public void R_L601_A9_kucica_CIM_polje_obrasca_bez_laznog_R30_UID_3735()
        {
            // v3.6.0 (A9): CIM Koper – Zemun (PDF obrazac): CheckBox1 = Yes u kućici CIM, a slika strane nema izgled polja → R30 „polje CIM nije označeno“
            var f = @"C:\Users\Stefan\Desktop\Testiranje\_Arhiva_350\v350g\deo_03474_03776\ulaz\UID_3735.eml";
            if (!File.Exists(f)) Assert.Inconclusive("Nema maila: " + f);
            var m = MimeMessage.Load(f);
            var i = Proveri(PriloziMaila(m, x => x.StartsWith("CIM_Koper", StringComparison.OrdinalIgnoreCase)), "priprema@kprevoz.co.rs", new DateTime(2026, 12, 15), m.Subject);
            var nal = Svi(i.Provera).ToList();
            Assert.IsFalse(nal.Any(n => n.Pravilo == "R30"), string.Join(" | ", nal.Select(n => n.Pravilo + " " + n.Tezina)));
            var c = i.Provera.Listovi.First(l => l.Cim != null).Cim;
            Assert.IsTrue(c.R30.Cim, "r30: " + c.R30.Tekst + " / " + c.R30.Status);
        }

        [TestMethod]
        public void R_L610_kes_rezultata_razlikuje_citanje_sa_i_bez_sifarnika_stanica()
        {
            // v3.6.0 (R-L610, zlatni skup 2b50c29, 3704 Vreoci → Ravenna): jedinični testovi (bez baze – API r62 se ne potvrđuje po OP_Stanice) upisali su keš
            // rezultata priloga sa istim ključem koji je zatim koristio zlatni skup (sa bazom) → r62 sa API-ja nije prihvaćena, posao bez ključa r62
            var cfg = Cfg(NovoStanje());
            var pr = PravilaSkup.Ucitaj(cfg.PravilaFolder, cfg.PravilaFajl, cfg.StanjeFolder, null);
            using (var c = new LokalniCitac(cfg, null, pr.Kp))
            {
                c.StanicaPostoji = null;
                var bez = c.PodesavanjaKesa();
                c.StanicaPostoji = k => true;
                var sa = c.PodesavanjaKesa();
                Assert.AreNotEqual(bez, sa, "ključ keša mora zavisiti od šifarnika stanica");
            }
        }

        [TestMethod]
        public void R_L609_A11_Word_odobrenje_CIM_clan_6_nije_neprocitan_prilog_UID_1021()
        {
            // v3.6.0 (R-L609, arhiva v360b): „CIM 6&6 04 27 SŽTP ŽS (KP) via HŽ (SŽ).docx“ („ODOBRITEV … CIM § Art. 6“) prepoznat kao odobrenje (A11), ali strana
            // „liči na obrazac“ (Versandbahnhof, Absender) brojana kao nepročitana → „Word prilog … nije prepoznat – ručna provera“
            WordUPdf.UcitajKljuc();
            if (!WordUPdf.KljucUcitan) Assert.Inconclusive("Syncfusion licencni ključ nije učitan (" + WordUPdf.StanjeKljuca + ") – Word prilog se ne pretvara u PDF.");
            var r = ObradiMail(1021);
            Assert.AreNotEqual("NeprocitanoRucnaProvera", r.Status, "odluka: " + r.Odluka);
            Assert.IsFalse(r.Poruke.Any(p => (p.Vrsta ?? "").Contains("rucn")), "poruke: " + string.Join(", ", r.Poruke.Select(p => p.Vrsta)) + ", odluka: " + r.Odluka);
        }

        [TestMethod]
        public void R_L601_A9_kucica_CIM_na_skenu_bez_laznog_R30_UID_1766()
        {
            // v3.6.0 (A9): sken 26 str. (T1, 9 CIM listova „CIM Consignment Note ⊠“, faktura, EUR.1, spisak) – kućica CIM prekrižena na svakom listu,
            // 3.5.0 dao R30 (samo INTERNO) „polje CIM nije označeno“
            var m = Mail(1766);
            var i = Proveri(PriloziMaila(m, x => x.EndsWith("no title179.pdf", StringComparison.OrdinalIgnoreCase)), "priprema@kprevoz.co.rs", new DateTime(2026, 12, 1), m.Subject, api: true);
            var nal = Svi(i.Provera).ToList();
            var r30 = i.Provera.Listovi.Where(l => l.Cim != null).Select(l => l.Cim.R30.Tekst + "/" + l.Cim.R30.Status).ToList();
            Assert.IsFalse(nal.Any(n => n.Pravilo == "R30"), "r30 listova: " + string.Join(", ", r30) + " | " + string.Join(" | ", nal.Where(n => n.Pravilo == "R30").Select(n => n.Tekst + " " + n.Detalj)));
        }

        [TestMethod]
        public void R_L278a_PKP_tekst_PDF_natpis_polja_nazwa_nije_naziv_UID_1805()
        {
            // 3.3.5 (nacrt t. 7): r1 „(nazwa, — / PL NTA SPÓŁKA Z O.O. …“ – natpis polja nije naziv, „PL“ je zemlja; bez lažne GREŠKE R1
            var m = Mail(1805);
            var i = Proveri(PriloziMaila(m, x => x.IndexOf("CIM", StringComparison.OrdinalIgnoreCase) >= 0), "priprema@kprevoz.co.rs", new DateTime(2026, 12, 1), m.Subject);
            var nal = Svi(i.Provera).ToList();
            Assert.IsFalse(nal.Any(n => n.Pravilo == "R1" && n.Tezina == Tezina.Greska), string.Join(" | ", nal.Select(n => n.Pravilo + " " + n.Tezina)));
            var c = i.Provera.Listovi.First(l => l.Cim != null).Cim;
            StringAssert.StartsWith(c.R1.Naziv, "NTA");
            Assert.AreEqual("PL", c.R1.SifraZemlje);
        }

        [TestMethod]
        public void R_L278_PKP_tekst_PDF_r7_i_NHM_sa_spiska_UID_1805()
        {
            // 3.3.5 OTVORENO (nacrt t. 7): r7 tekst-PDF-a PKP („16 Frachtzahler für HU+RS Strecken ist Firma Rail&Sea Logistics GmbH … KP RS 3212“) se ne razlaže
            // (lažna KP7-PLATILAC), NHM 4810923000 sa spiska (str. 3–9) se ne čita (lažne R21/R24 – r18 „wg. wykazu wagonowego / siehe Wagenliste“)
            var m = Mail(1805);
            var i = Proveri(PriloziMaila(m, x => x.IndexOf("CIM", StringComparison.OrdinalIgnoreCase) >= 0), "priprema@kprevoz.co.rs", new DateTime(2026, 12, 1), m.Subject);
            var gr = Svi(i.Provera).Where(n => n.Tezina == Tezina.Greska && (n.Pravilo == "KP7-PLATILAC" || n.Pravilo == "R21" || n.Pravilo == "R24")).Select(n => n.Pravilo).ToList();
            // 3.3.6 (E1): R21/R24 uz r18 „wg. wykazu wagonowego“ i nepročitan spisak su samo INTERNO; 3.3.7 (K-R278): r7 sa tekstom koji nije razložen – INTERNO
            Assert.AreEqual(0, gr.Count, string.Join(", ", gr));
        }

        [TestMethod]
        public void R_L278b_R21_R24_uz_nepročitan_spisak_samo_INTERNO_UID_1805()
        {
            // 3.3.6 (E1): r18 upućuje na spisak kola, a spisak sa robom nije pročitan → R21/R24 nisu GREŠKA pošiljaocu
            var m = Mail(1805);
            var i = Proveri(PriloziMaila(m, x => x.IndexOf("CIM", StringComparison.OrdinalIgnoreCase) >= 0), "priprema@kprevoz.co.rs", new DateTime(2026, 12, 1), m.Subject);
            var gr = Svi(i.Provera).Where(n => n.Tezina == Tezina.Greska && (n.Pravilo == "R21" || n.Pravilo == "R24")).Select(n => n.Pravilo).ToList();
            Assert.AreEqual(0, gr.Count, string.Join(", ", gr) + " | " + Izvestaj.Dokumenti(i.Provera.Dokumenti) + " | spiskovi: "
                + string.Join("; ", i.Provera.Dokumenti.Where(d => d.Tip == TipDokumenta.SpisakKola).Select(d => d.Fajl + " izvor=" + d.Izvor + " kola=" + d.Spisak.Sum(s => s.Kola.Count) + " nhm=" + d.Spisak.Sum(s => s.Kola.Count(k => !string.IsNullOrEmpty(k.Nhm)))))
                + " | r18=" + Svi(i.Provera).Where(n => n.Pravilo == "R24").Select(n => n.Tekst).FirstOrDefault());
            Assert.IsTrue(Provere.UpucujeNaSpisak("wg. wykazu wagonowego"));
            Assert.IsTrue(Provere.UpucujeNaSpisak("siehe Wagenliste"));
            Assert.IsFalse(Provere.UpucujeNaSpisak("33 80 4970 123-4"));
        }

        [TestMethod]
        public void R_L120_domaci_list_bez_CIM_pravila_UID_1219()
        {
            // UID 1219 domaći ŽS list u Wordu proveravan po pravilima CIM-a (R1, R4-ISO, KP…) → samo K-pravila, bez R1/R4
            ZahtevaWord();
            var m = Mail(1219);
            var i = Proveri(PriloziMaila(m, x => x.EndsWith(".docx", StringComparison.OrdinalIgnoreCase)), "Jelena.Nikitovic@railcargo.com", new DateTime(2026, 11, 27), m.Subject);
            var nal = Svi(i.Provera).ToList();
            Assert.IsTrue(i.Provera.Listovi.Any(l => l.Cim != null), "domaći list nije pročitan: " + Izvestaj.Dokumenti(i.Provera.Dokumenti));
            var cim = nal.Where(n => Regex.IsMatch(n.Pravilo ?? "", @"^R(1|4)(\b|-)")).Select(n => n.Pravilo).Distinct().ToList();
            Assert.AreEqual(0, cim.Count, "CIM pravila na domaćem listu: " + string.Join(", ", cim));
        }

        [TestMethod]
        public void R_L124_Industrijski_kolosek_luke_Bar_preko_sinonima()
        {
            // Niš → Bar: „Industrijski kolosek luke Bar“ (0,92) → stanica 27 Bar preko sinonima (Sinonim_Bar_3.2.6.sql)
            var s = Sif();
            s.Sinonimi.Add(new SinonimZapis { Tip = "STANICA", Tekst = "INDUSTRIJSKI KOLOSEK LUKE BAR", CiljniId = 27 });
            s.Pripremi();
            var c = List("Niš ranžirna", "Industrijski kolosek luke Bar", "3212 KP NIŠ RANŽIRNA-PRIJEPOLJE GR.");
            var p = Napravi(c, new Poklapanje(s));
            Assert.AreEqual(27, p.V["UputnaID"], Poreklo(p, "UputnaID"));
        }

        [TestMethod]
        public void R_L125_tara_praznih_kola_nije_neto()
        {
            // 1856 grupa 2 (8 listova po kolima): „WAGON 21 CUV“ tara 27,6 t upisana kao neto → kod praznih kola r25 je tara
            var p = new PodaciPosla { Prazna = true, Obrazac = "CUV", NetoKg = 27600 };
            var z = ZapisTl.Iz(new ListPosla { P = p });
            Assert.AreEqual(27600d, z.Tara); Assert.AreEqual(27600d, z.Bruto); Assert.AreEqual(0d, z.Neto);
        }

        [TestMethod]
        public void R_L126_CIM_na_fotografiji_UID_1451_rucna_provera_ili_posao()
        {
            // UID 1451 (ID 1738 Slatina → Zvornik Novi): CIM na fotografiji nije pročitan, nije poslat na API ni na ručnu proveru → INTERNO ručna provera
            var r = ObradiMail(1451);
            var procitan = r.Provera?.Listovi.Any(l => l.Cim != null && string.IsNullOrEmpty(l.Cim.NeprepoznatObrazac)) ?? false;
            var rucna = r.Status == "NeprocitanoRucnaProvera" || r.Poruke.Any(p => (p.Vrsta ?? "").Contains("rucn"));
            Assert.IsTrue(procitan || rucna, "status " + r.Status + ", poruke: " + string.Join(", ", r.Poruke.Select(p => p.Vrsta)) + ", odluka: " + r.Odluka
                                             + ", dokumenti: " + (r.Provera == null ? "–" : Izvestaj.Dokumenti(r.Provera.Dokumenti)));
        }

        [TestMethod]
        public void R_L127_relativno_vreme_od_vremena_maila()
        {
            // UID 1449 (poslat 11:16): „Lokomotiva stiže za 1h u stanicu Šid“ upisano kao ETA 01:00 → ETA 12:16 ili bez događaja
            var d = Dog(1449);
            var eta = d.Where(x => x.Tip == "ETA").ToList();
            Assert.IsFalse(eta.Any(x => Lokalno(x)?.Hour == 1 && Lokalno(x)?.Minute == 0), Opis(d));
            foreach (var e in eta) Assert.AreEqual(new DateTime(2026, 11, 29, 12, 16, 0), Lokalno(e), Opis(d));
        }

        [TestMethod]
        public void R_L128_prelomljena_recenica_DOLAZAK_Rajka_sa_vremenom()
        {
            // UID 1483: „… Rajka állomásra 2026.⏎11.29-én kb. 22:10“ → DOLAZAK Rajka 29.11. 22:10
            var d = Dog(1483);
            Assert.IsTrue(d.Any(x => x.Tip == "DOLAZAK" && (x.MestoTekst ?? "").IndexOf("Rajka", StringComparison.OrdinalIgnoreCase) >= 0
                                     && Lokalno(x) == new DateTime(2026, 11, 29, 22, 10, 0)), Opis(d));
        }

        [TestMethod]
        public void R_L129_OTKACENA_KOLA_sa_brojem_kola()
        {
            // UID 1448: „we detached one wagon number is 35 56 4993 178-9“ → OTKACENA_KOLA, Vrednost 355649931789
            var d = Dog(1448);
            Assert.IsTrue(d.Any(x => (x.Tip == "OTKACENA_KOLA" || x.Tip == "KOLA_ISKLJUCENA") && BrojKolaUic.Cifre(x.Vrednost) == "355649931789"), Opis(d));
        }

        [TestMethod]
        public void R_L130_otkaz_voza_je_poseban_dogadjaj_drugog_voza()
        {
            // UID 1475: „HER-SAD 87 train - actually is cancelled“ upisano kao OSTALO_VAZNO i vezano za SAD-HER 85 iz naslova → otkaz (poseban tip) voza HER-SAD 87
            var d = Dog(1475);
            Assert.IsTrue(d.Any(x => x.Tip.StartsWith("OTKAZ", StringComparison.Ordinal)), "otkaz nije poseban tip: " + Opis(d));
            Assert.IsTrue(d.Any(x => x.Tip == "BROJ_VOZA" && UpisUBazu.NormOznaka(x.Vrednost) == "HERSAD87"), "voz iz rečenice: " + Opis(d));
        }

        [TestMethod]
        public void R_L131_broj_voza_iz_pitanja_se_ne_upisuje()
        {
            // UID 1473: „Could you please let me know the number of the locomotive on the HER-SAD 87 train?“ → bez BROJ_VOZA HER-SAD87
            var d = Dog(1473);
            Assert.IsFalse(d.Any(x => x.Tip == "BROJ_VOZA" && UpisUBazu.NormOznaka(x.Vrednost) == "HERSAD87"), Opis(d));
        }

        [TestMethod]
        public void R_L132_is_due_to_arrive_i_expected_to_arrive_su_ETA()
        {
            // UID 1480 „The train is expected to arrive on 30.11.2026 at around 12:00“, UID 1473 „SAD-HER 85 is due to arrive at Rajka at 22:45“
            var d1 = Dog(1480);
            Assert.IsTrue(d1.Any(x => x.Tip == "ETA" && Lokalno(x) == new DateTime(2026, 11, 30, 12, 0, 0)), "1480: " + Opis(d1));
            var d2 = Dog(1473);
            Assert.IsTrue(d2.Any(x => x.Tip == "ETA" && Lokalno(x) == new DateTime(2026, 11, 29, 22, 45, 0) && (x.MestoTekst ?? "").Contains("Rajka")), "1473: " + Opis(d2));
        }

        [TestMethod]
        public void R_L133_ETA_iz_Word_najave_UID_1502()
        {
            // UID 1502 Word najava Zemun – Ljubljana Zalog: „*ETA ŠID: 02.12.2026. 14:00“ → ETA Šid 02.12. 14:00, bez posla
            ZahtevaWord();
            var r = ObradiMail(1502);
            Assert.IsTrue(r.Dogadjaji.Any(x => x.Tip == "ETA" && Lokalno(x) == new DateTime(2026, 12, 2, 14, 0, 0)), Opis(r.Dogadjaji) + " | dokumenti: " + (r.Provera == null ? "–" : Izvestaj.Dokumenti(r.Provera.Dokumenti)));
        }

        [TestMethod]
        public void R_L135_kasnjenje_zbog_bolovanja_masinovodje()
        {
            // UID 1485 Lukavac02: polazak doveden u pitanje (bolovanje) – KASNJENJE/OSTALO_VAZNO, a ne ništa
            var d = Dog(1485);
            Assert.IsTrue(d.Any(x => x.Tip == "KASNJENJE" || x.Tip == "OSTALO_VAZNO"), Opis(d));
        }

        [TestMethod]
        public void R_L136_planirani_prijem_je_dogadjaj()
        {
            // UID 1477: „This train we can accept 30.11.2026. at 02:00.“ → PRIJEM_PLAN 30.11. 02:00 (HER-SAD 86)
            var d = Dog(1477);
            Assert.IsTrue(d.Any(x => (x.Tip == "PRIJEM_PLAN" || x.Tip == "PREDAJA") && Lokalno(x) == new DateTime(2026, 11, 30, 2, 0, 0)), Opis(d));
        }

        [TestMethod]
        public void R_L137_ETD_sa_mestom_Radinac()
        {
            // UID 1504: „ETD Radinac: 01.12.2026. 02:00.“ upisano bez mesta → ETD Radinac 01.12. 02:00
            var d = Dog(1504, Pk());
            Assert.IsTrue(d.Any(x => x.Tip == "ETD" && (x.MestoTekst ?? "").Contains("Radinac") && Lokalno(x) == new DateTime(2026, 12, 1, 2, 0, 0)), Opis(d));
        }

        [TestMethod]
        public void R_L138_platilac_Payer_for_RS()
        {
            // 2231 (UID 1454): PlatilacID NULL iako r7 kaže „Payer for RS: LQA d.o.o.“ → platilac LQA ili INTERNO kandidat
            var a = Provere.AnalizirajR7("Payer for RS: LQA d.o.o.", pravila.Kp);
            Assert.IsTrue(a.ZaSrbiju.Any(x => !x.Kp && x.Naziv.StartsWith("LQA", StringComparison.OrdinalIgnoreCase)), "platioci: " + string.Join("; ", a.Platioci.Select(x => x.Naziv + " (" + x.Zapis + ")")));
            var c = List("Novi Sad", "Pančevo Glavna", "3212 KP NOVI SAD-PANČEVO GLAVNA");
            c.R7 = F(new ListaRubrika(), "Payer for RS: LQA d.o.o.");
            var p = Napravi(c);
            Assert.AreEqual(4001, p.V["PlatilacID"], Poreklo(p, "PlatilacID"));
        }

        [TestMethod]
        public void R_L139_nepriloženi_spisak_jedan_nalaz()
        {
            // 2231 (UID 1454), 2403 (UID 1691): G6, X26 i R18-SPISAK za istu stvar → jedan nalaz o nepriloženom spisku
            var c = MotorTests.IspravanCim();
            c.R9 = F(new ListaRubrika { Stavke = { new SifraTekst { Sifra = "", Tekst = "Spisak kola / Wagon list" } } }, "Spisak kola / Wagon list");
            c.R18 = F(new ListaRubrika { Stavke = { new SifraTekst { Tekst = "vidi spisak kola / see wagon list" } } }, "vidi spisak kola / see wagon list");
            var r = new Motor(pravila).Proveri(new UlazProvere
            {
                Dokumenti = new List<Dokument> { new Dokument { Tip = TipDokumenta.Cim, Fajl = "CUV_CELULOZA.PDF", Izvor = "tekst", Strane = { 1 }, Cim = { c } } },
                RezimKp = "kp", ReferentniDatum = new DateTime(2026, 11, 29), Prag = 0.7,
            });
            var glavni = r.Listovi.SelectMany(l => l.Nalazi).Where(n => n.Pravilo == "X26" || n.Pravilo == "R18-SPISAK").ToList();
            Assert.AreEqual(1, glavni.Count, "nalazi o nepriloženom spisku: " + string.Join("; ", r.Listovi.SelectMany(l => l.Nalazi).Select(n => n.Pravilo + " r" + n.Rubrika)));
        }

        [TestMethod]
        public void R_L140_mail_restorana_bez_OCR_a()
        {
            // UID 1498 „Dnevni meni“ (tajnizacin.rs) obrađivan 10 s sa OCR-om → pošiljalac sa liste za preskakanje, bez čitanja priloga
            var r = ObradiMail(1498);
            Assert.IsNull(r.Ishod, "prilog je čitan (" + (r.Trajanje.TryGetValue("provera", out var t) ? t.ToString("0.0") + " s" : "?") + "), status " + r.Status);
        }

        [TestMethod]
        public void R_L143_dosije_ne_ide_preko_dana_bez_znaka_iz_sadrzaja()
        {
            // UID 1617, 1620, 1650 „Status najave“ povukli po 7 dokumenata iz UID 904, 922 (25.–26.11.)
            var d = new Dosije();
            var c1 = new CimList(); c1.R1.Naziv = "EUROLOGSYSTEM"; c1.R4.Naziv = "AGROGLOBE"; c1.R16.Mesto = "SOMBOR"; c1.R10.Stanica = "SAN MARTINO DI LUPARI";
            d.Zapamti(null, new MailZaDosije { Oznaka = "UID 904", Naslov = "RE: Status najave", Vreme = new DateTime(2026, 11, 25, 9, 0, 0) },
                new List<Dokument> { new Dokument { Tip = TipDokumenta.Cim, Fajl = "264E.pdf", Cim = { c1 }, Izvor = "tekst" } }, null);
            var c2 = new CimList(); c2.R1.Naziv = "SUNOKO"; c2.R4.Naziv = "BORSARI"; c2.R16.Mesto = "VRBAS"; c2.R10.Stanica = "POGGIO RUSCO";
            var p = d.Nadji(new MailZaDosije { Oznaka = "UID 1617", Naslov = "RE: Status najave", Vreme = new DateTime(2026, 11, 30, 10, 0, 0) },
                new List<Dokument> { new Dokument { Tip = TipDokumenta.Cim, Fajl = "ex268.pdf", Cim = { c2 }, Izvor = "tekst" } }, out var razlog);
            Assert.IsNull(p, "dosije preko dana bez znaka iz sadržaja: " + razlog);
        }

        [TestMethod]
        public void R_L146_tekst_PDF_a_ima_prednost_nad_OCR_om_UID_1647()
        {
            // UID 1647 str. 1: strana sa tekstom u PDF-u išla na OCR, r1 i r4 „nečitljivi“ → r1 NTA Spółka, r4 Milsped iz teksta PDF-a
            var f = Prilozi33 + @"1647\CIM+MRN+INVOICE   260712-13.pdf";
            if (!File.Exists(f)) Assert.Inconclusive("nema " + f);
            var i = Proveri(new[] { (Path.GetFileName(f), File.ReadAllBytes(f)) }, "teodora.novakovic@kprevoz.co.rs", new DateTime(2026, 11, 30), "Najava voza");
            var l = i.Provera.Listovi.FirstOrDefault(x => x.Cim != null);
            Assert.IsNotNull(l, Izvestaj.Dokumenti(i.Provera.Dokumenti));
            StringAssert.Contains((l.Cim.R1.Naziv + " " + l.Cim.R1.Tekst).ToUpperInvariant(), "NTA");
            StringAssert.Contains((l.Cim.R4.Naziv + " " + l.Cim.R4.Tekst).ToUpperInvariant(), "MILSPED");
        }

        [TestMethod]
        public void R_L154_prazna_polja_posla_iz_teretnice()
        {
            // 1852 i 1853: posle prenosa teretnica (27 i 30 kola) BrojKola1 i mase prazni → prazni BrojKola/Tara/Dužina iz teretnice
            var s = new SpisakKola();
            for (int i = 0; i < 27; i++) s.Kola.Add(new KolaNaSpisku { Broj = "3387665" + (3000 + i), TaraKg = 24000, Prazna = true, DuzinaM = 15.66 });
            var p = PosaoIzDokumenata.IzSpiska(s, Pk(), "992200", "teretnica");
            Assert.AreEqual(27, p.V["BrojKola1"]); Assert.AreEqual(648.000m, p.V["Tara1"]);
            SamoBaza("UpisUBazu.PosaoIzTeretnice – dopuna praznih kolona posla posle prenosa teretnice");
        }

        [TestMethod]
        public void R_L157_jedna_kola_domaceg_lista_teretnica_sa_jednom_stavkom()
        {
            // 2409 (UID 1650): jedna kola K501 lista bez spiska → teretnica sa jednom stavkom (33870762529-3, tara 20,32)
            var f = Prilozi33 + @"1650\instrukcije prazn P vagon NS ranžirna - Vrbas 338707625293.xls";
            if (!File.Exists(f)) Assert.Inconclusive("nema " + f);
            var c = K501Citac.Procitaj(K501Citac.OkviriExcela(File.ReadAllBytes(f)), f, out var opis);
            Assert.IsNotNull(c, string.Join("; ", opis));
            var p = Napravi(c);
            CollectionAssert.AreEqual(new[] { "338707625293" }, p.Kola.Select(BrojKolaUic.Cifre).ToList(), "jedna kola iz lista");
            Assert.AreEqual(20320d, p.TaraKg);
            SamoBaza("UpisUBazu (A7) – teretnica sa jednom stavkom iz tovarnog lista");
        }

        [TestMethod]
        public void R_L161_prilog_rubrici_57_nije_tovarni_list_UID_1633()
        {
            // UID 1633 str. 8 „Allegato casella 57“ (tabela prevoznika) proglašen CIM-om nepoznatog obrasca → „prilog rubrici 57“, bez ručne provere
            var f = Prilozi33 + @"1633\CUV for the train no. ex130 Poggio Rusco - Subotica_singed.pdf";
            if (!File.Exists(f)) Assert.Inconclusive("nema " + f);
            var i = Proveri(new[] { (Path.GetFileName(f), File.ReadAllBytes(f)) }, "teodora.novakovic@kprevoz.co.rs", new DateTime(2026, 11, 30), "Najava voza");
            var neprep = i.Provera.Listovi.Where(l => l.Cim != null && !string.IsNullOrEmpty(l.Cim.NeprepoznatObrazac)).ToList();
            Assert.AreEqual(0, neprep.Count, "nepoznat obrazac: " + string.Join("; ", neprep.Select(l => "str. " + l.Cim.StranaLista + " " + l.Cim.NeprepoznatObrazac)));
            Assert.IsFalse(i.Provera.Dokumenti.Any(d => TipDokumenta.JeTovarniList(d.Tip) && d.Strane.Contains(8)), "str. 8 je tovarni list: " + Izvestaj.Dokumenti(i.Provera.Dokumenti));
        }

        [TestMethod]
        public void R_L166_DOLAZAK_danas_bez_sata_nije_dogadjaj()
        {
            // UID 1573: DOLAZAK „danas“ upisan sa 00:00
            var d = IzvlacenjeDogadjaja.Izvuci("Info", "Voz je stigao danas u Novi Sad.", new DateTimeOffset(2026, 11, 30, 11, 2, 0, TimeSpan.FromHours(1)), "kprevoz.co.rs");
            Assert.IsFalse(d.Any(x => x.Tip == "DOLAZAK" && x.Vreme.HasValue && x.Vreme.Value.TimeOfDay == TimeSpan.Zero), Opis(d));
        }

        [TestMethod]
        public void R_L168_nov_posao_bez_izmena_bez_INTERNO_Azuriran_posao()
        {
            // 30.11.: „Ažuriran posao“ slat i za nov posao sa „0 izmena“
            Assert.IsTrue(ObradaPoruke.NovBezIzmena(new IshodUpisa { NovihPoslova = 1 }));
            Assert.IsFalse(ObradaPoruke.NovBezIzmena(new IshodUpisa { NovihPoslova = 1, Interno = { "Predlog para: posao 2292" } }), "bitno INTERNO se šalje");
        }

        [TestMethod]
        public void R_L169_podnozje_izvestaja_verzija_programa_i_pravila()
        {
            // izveštaj pošiljaocu: „verzija pravila 3.1“ dok radi program 3.2.7 → obe verzije u podnožju
            var r = new Motor(pravila).Proveri(new UlazProvere
            {
                Dokumenti = new List<Dokument> { new Dokument { Tip = TipDokumenta.Cim, Fajl = "cim.pdf", Izvor = "tekst", Strane = { 1 }, Cim = { MotorTests.IspravanCim() } } },
                RezimKp = "kp", ReferentniDatum = new DateTime(2026, 11, 30), Prag = 0.7,
            });
            var t = Izvestaj.Telo(r, pravila, false);
            var program = Izvestaj.ProgramKratko();
            Assert.IsTrue(program.Length > 0, "verzija programa nije poznata");
            StringAssert.Contains(t, "CimProvera " + program);
            StringAssert.Contains(t, "pravila " + pravila.Verzija);
        }

        [TestMethod]
        public void R_L174_CUV_CUV_ista_kola_tara_iz_druge_grupe()
        {
            // 2292 grupa 1 Portogruaro → Sombor: tara i bruto prazni, ista kola u grupi 2 imaju taru 574,68 → Tara1 = Bruto1 = 574,68 (IZRACUNATO)
            var k = Enumerable.Range(0, 20).Select(i => "3387665" + (4000 + i)).ToList();
            Assert.IsTrue(UpisUBazu.UdeoIstihKola(k, k.Take(18).ToList()) >= 0.8);
            SamoBaza("UpisUBazu.TaraIzDrugeGrupe (CUV-CUV, ≥ 80 % istih kola)");
        }

        [TestMethod]
        public void R_L178_bez_lazne_X19_sa_natpisa_rubrika_UID_1698()
        {
            // 2450 (CIT 23): r62 spiska pročitana kao „62 / 44“ (oznake rubrika) → bez nalaza X19
            var m = Mail(1698);
            var i = Proveri(PriloziMaila(m, x => x.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) || x.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)), "stefan.obradovic@kprevoz.co.rs", new DateTime(2026, 11, 30), m.Subject);
            var x19 = Svi(i.Provera).Where(n => n.Pravilo == "X19").ToList();
            Assert.AreEqual(0, x19.Count, string.Join("; ", x19.Select(n => n.Detalj + " " + n.Tekst)));
        }

        [TestMethod]
        public void R_L179_PDF_sa_tekstom_nije_sken_UID_1698()
        {
            // 2450 (CUV PDF sa tekstom): „nije pouzdano pročitan“, CITLJIVOST r16 → bez upozorenja čitljivosti pošiljaocu
            var m = Mail(1698);
            var i = Proveri(PriloziMaila(m, x => x.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) || x.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)), "stefan.obradovic@kprevoz.co.rs", new DateTime(2026, 11, 30), m.Subject);
            var cit = Svi(i.Provera).Where(n => n.Pravilo == "CITLJIVOST" && !n.SamoInterno).ToList();
            Assert.AreEqual(0, cit.Count, string.Join("; ", cit.Select(n => "r" + n.Rubrika + " " + n.Tekst)));
        }

        [TestMethod]
        public void R_L192_skripta_3_3_2_proverava_BrojKola1_2452()
        {
            // 2452 (posle SQL 3.3.2): u bazi BrojKola1 i dalje 36 – deo „provera“ skripte mora da traži BrojKola1 = 18 (greška bi se videla posle COMMIT-a)
            var repo = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", ".."));
            var sqlF = Path.Combine(repo, "Saobracaj", "Planiranje", "SQL", "Ispravke", "Ispravka_poslova_3.3.2.sql");
            var st = Path.Combine(repo, "Saobracaj.Agent.CimProvera.Tests", "SqlProvera", "stanje_332.json");
            if (!File.Exists(sqlF) || !File.Exists(st)) Assert.Inconclusive("nema " + sqlF + " / " + st);
            var s = SqlProvera.SuvaProveraSql.IzJsona(st);
            s.Izvrsi(File.ReadAllText(sqlF, System.Text.Encoding.UTF8));
            Assert.AreEqual(18, s.Poslovi[2452]["BrojKola1"]);
            Assert.IsTrue(s.Uslovi.Any(u => u.StartsWith("2452:") && u.Contains("18 kola")), "uslovi provere: " + string.Join(" | ", s.Uslovi));
        }

        [TestMethod]
        public void R_L199_dvostruki_broj_kola_INTERNO()
        {
            // 2452: grupa 1 (36 kola) uz 18 istih kola grupe 2 – INTERNO „broj kola grupe 1 sumnjiv (2× spisak)“
            SamoBaza("UpisUBazu – invarijanta „broj kola ≠ stavki aktivne teretnice“ (L3) nad tmpTeretnicaStavke");
        }

        [TestMethod]
        public void R_L201_obrada_1703_ispod_5_min()
        {
            // 2452 Vp 0040 (UID 1703): 12 min 58 s, posle 3.3.2 7 min 35 s → < 5 min bez gubitka podataka
            DugiTest("UID 1703");
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var r = ObradiMail(1703);
            Assert.IsTrue(sw.Elapsed.TotalMinutes < 5, "trajanje " + sw.Elapsed);
            Assert.IsTrue(r.Provera?.Listovi.Any(l => l.Cim != null) ?? false);
        }

        [TestMethod]
        public void R_L215_nedozvoljeni_znaci_u_naslovu_prilozene_poruke_UID_1719()
        {
            // UID 1719: obrada pala 3/3 sa „Illegal characters in path“ (naslov priložene poruke sa „-->“) → obrađen bez izuzetka
            Mail(1719);
            RezultatObrade r = null;
            try { r = ObradiMail(1719); }
            catch (Exception ex) { Assert.Fail("izuzetak: " + ex.GetType().Name + ": " + ex.Message + " | " + ex.StackTrace); }
            // prilozi su pročitani (provera je urađena); privremena greška sme da bude samo slanje izveštaja u test okruženju, nikad putanja
            Assert.IsNotNull(r.Provera, r.Status + " " + PoslednjeStanje?.PoslednjaGreska);
            Assert.IsFalse((PoslednjeStanje?.PoslednjaGreska ?? "").Contains("Illegal characters"), PoslednjeStanje?.PoslednjaGreska);
            Assert.IsTrue(r.Korak != Korak.PrivremenaGreska || (PoslednjeStanje?.PoslednjaGreska ?? "").StartsWith("izveštaj nije poslat"), r.Korak + ": " + PoslednjeStanje?.PoslednjaGreska);
        }

        [TestMethod]
        public void R_L216_neobradjen_mail_u_INDEKS_u_i_SAZETKU()
        {
            // UID 1719: neobrađen mail nije u INDEKS-u, a SAZETAK kaže „0 neobrađenih“ → izuzetak pri obradi daje red u INDEKS-u i brojač u SAZETAK-u
            var koren = NovoStanje();
            var m = Mail(1719);
            var folder = Analiza.NapisiNeobradjenAgent(koren, new UlaznaPoruka { Poruka = m, Uid = 1719, Folder = "INBOX", Izvor = "imap" }, "ArgumentException: Illegal characters in path.", new DateTime(2026, 12, 1));
            var dan = Path.GetDirectoryName(folder);
            var indeks = File.ReadAllText(Path.Combine(dan, "INDEKS.md"));
            StringAssert.Contains(indeks, m.Subject.Trim());
            StringAssert.Contains(File.ReadAllText(Path.Combine(dan, "SAZETAK.md")), "Nisu obrađeni (greška okruženja): 1");
            // isti mail ponovo (sledeći pokušaj) – isti folder, i dalje jedan red
            Assert.AreEqual(folder, Analiza.NapisiNeobradjenAgent(koren, new UlaznaPoruka { Poruka = m, Uid = 1719, Folder = "INBOX", Izvor = "imap" }, "ArgumentException", new DateTime(2026, 12, 1)));
        }

        [TestMethod]
        public void R_L217_ETA_predaje_iz_HZ_najave_UID_1732()
        {
            // UID 1732 HŽ „Kopija Nova najava KP.xlsx“: najava bez događaja → ETA predaje Šid gr. 05.12. 23:30
            var m = Mail(1732);
            var x = PriloziMaila(m, n => n.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)).FirstOrDefault();
            if (x.ime == null) Assert.Inconclusive("nema xlsx priloga");
            var docs = ExcelCitac.Procitaj(new Prilog { Naziv = x.ime, Sadrzaj = x.sadrzaj }, pravila.Kp);
            var n0 = docs.FirstOrDefault(d => d.Tip == TipDokumenta.Najava);
            Assert.IsNotNull(n0, Izvestaj.Dokumenti(docs));
            var pk = Pk();
            var ev = NajavaVoza.PredajaIzNajave(n0.TekstNajave, s => { var p = pk.Stanica(s); return (p.Pouzdanost >= 85 ? p.Id : null, s); });
            Assert.IsNotNull(ev, "najava bez događaja predaje; tekst najave: „" + n0.TekstNajave + "“");
            Assert.AreEqual(new DateTime(2026, 12, 5, 23, 30, 0), Lokalno(ev));
            Assert.AreEqual(381, ev.MestoID, ev.MestoTekst);
        }

        [TestMethod]
        public void R_L218_kvar_lokomotive_je_dogadjaj()
        {
            // UID 1717: „383 216 loco is broken down in Kiskunhalas“ → KASNJENJE/KVAR Kiskunhalas
            var d = Dog(1717);
            Assert.IsTrue(d.Any(x => (x.Tip == "KASNJENJE" || x.Tip.Contains("KVAR")) && (x.MestoTekst ?? "").Contains("Kiskunhalas")), Opis(d));
        }

        [TestMethod]
        public void R_L219_molba_sa_uslovom_nije_dogadjaj()
        {
            // UID 1727 (ferestrail): „arrive as early as possible … otherwise …“ dalo POLAZAK i KAŠNJENJE → bez događaja
            var d = Dog(1727);
            Assert.IsFalse(d.Any(x => x.Tip == "POLAZAK" || x.Tip == "KASNJENJE" || x.Tip == "DOLAZAK" || x.Tip == "ETA" || x.Tip == "ETD"), Opis(d));
        }

        [TestMethod]
        public void R_L220_ETA_mesto_nije_rec_i_datum_pre_maila_nije_ETA()
        {
            // UID 1681 (ROT/026/26): ETA sa mestom „the“ i ETA Vršac 05.09.2026 (pre datuma maila)
            var m = Mail(1681);
            var d = Dog(1681);
            Assert.IsFalse(d.Any(x => x.Tip == "ETA" && string.Equals((x.MestoTekst ?? "").Trim(), "the", StringComparison.OrdinalIgnoreCase)), Opis(d));
            Assert.IsFalse(d.Any(x => x.Tip == "ETA" && x.Vreme.HasValue && x.Vreme.Value < m.Date.AddHours(-1)), Opis(d));
            foreach (var e in d.Where(x => x.Tip == "ETA" && Lokalno(x)?.Date == new DateTime(2026, 12, 7)))
                Assert.IsTrue(Regex.IsMatch(e.MestoTekst ?? "", "(?i)tovarnik|[sš]id"), Opis(d));
        }

        [TestMethod]
        public void A657_sken_r9_nepouzdana_bez_GRESKE_X9_X20_UID_1556()
        {
            // ponovna obrada arhive 3.3.4 (UID 1556 „RE: Slike“, 4632_001.pdf): r9 OCR „19 H“ (0,82, API je nije pročitao) → GREŠKA X9/X20 pošiljaocu; E3: samo INTERNO
            var m = Mail(1556);
            var i = Proveri(PriloziMaila(m), "posiljalac@primer.rs", new DateTime(2026, 11, 30), m.Subject, api: true);
            var l = i.Provera.Listovi.FirstOrDefault(x => x.Dokument != null && (x.Dokument.Fajl ?? "").EndsWith("4632_001.pdf", StringComparison.OrdinalIgnoreCase));
            Assert.IsNotNull(l, Izvestaj.Dokumenti(i.Provera.Dokumenti));
            var los = l.Nalazi.Where(n => (n.Pravilo == "X9" || n.Pravilo == "X20") && n.Tezina == Tezina.Greska && !n.SamoInterno).ToList();
            var r9 = Motor.RubrikaLista(l.Cim, "9");
            Assert.AreEqual(0, los.Count, "r9 „" + r9?.Tekst + "“ " + r9?.Pouzdanost + " status " + r9?.Status + ", API: " + string.Join(",", l.Cim.ApiRubrike) + ", izvor " + l.Dokument.Izvor
                + ", nalazi: " + string.Join("; ", los.Select(n => n.Pravilo + " r" + n.Rubrika + " " + n.Tezina)));
        }

        [TestMethod, TestCategory("Otvoreno")]
        public void R_L221_spisak_iz_TAD_str_2_UID_1691()
        {
            // 2403 (UID 1691): str. 2 TAD-a (CIT 23) „nije spisak – 0 kola“, lažni R18-SPISAK/X26 → spisak iz TAD str. 2, bez R18-SPISAK/X26
            var m = Mail(1691);
            var i = Proveri(PriloziMaila(m, x => !x.StartsWith("SKM_C251i26110200010", StringComparison.OrdinalIgnoreCase)), "priprema@kprevoz.co.rs", new DateTime(2026, 11, 30), m.Subject, api: true);
            TraziApi(i.Provera.Dokumenti);
            var kola = i.Provera.Dokumenti.Where(x => x.Tip == TipDokumenta.SpisakKola).SelectMany(x => x.Spisak).Sum(s => s.Kola.Count);
            Assert.IsTrue(kola > 0, "spisak nije pročitan: " + Izvestaj.Dokumenti(i.Provera.Dokumenti));
            var laz = Svi(i.Provera).Where(n => n.Pravilo == "R18-SPISAK" || n.Pravilo == "X26").ToList();
            Assert.AreEqual(0, laz.Count, string.Join("; ", laz.Select(n => n.Pravilo + " " + n.Tekst)));
        }

        [TestMethod]
        public void R_L222_teretnica_po_ID_najave()
        {
            // teretnica 2155 „ZAHTEV ZA OM ID 1628“ (UID 1578) nije vezana za 2403 („Zaduzenje ID 1628“, UID 1691) → vezivanje po ID-u najave
            CollectionAssert.AreEqual(new[] { "1628" }, UpisUBazu.IdIzNaslova("ZAHTEV ZA OM ID 1628").ToList());
            CollectionAssert.AreEqual(new[] { "1628" }, UpisUBazu.IdIzNaslova("Zaduzenje ID 1628 djubrivo").ToList());
            SamoBaza("UpisUBazu.PoveziSpisak / PoveziNepovezane – nepovezana teretnica po ID-u najave");
        }

        [TestMethod]
        public void R_L223_UID_1691_sertifikati_brzim_citanjem_ispod_3_min()
        {
            // UID 1691: 8 min 57 s (48 strana sertifikata punim OCR-om) → < 3 min
            DugiTest("UID 1691");
            var sw = System.Diagnostics.Stopwatch.StartNew();
            ObradiMail(1691);
            Assert.IsTrue(sw.Elapsed.TotalMinutes < 3, "trajanje " + sw.Elapsed);
        }

        [TestMethod]
        public void R_L224_prenos_priloga_loguje_UID_izvornog_maila()
        {
            // UID 1694: premeštanje priloga GG056 u folder posla 1734 logovano pod nevezanim UID-om
            SamoBaza("UpisUBazu.SinhronizujPriloge / PopunjavanjePriloga – zapis prenosa sa UID-om iz tmpDokument");
        }

        [TestMethod]
        public void R_L225_dokument_maila_vezan_za_posao_dogadjaja()
        {
            // UID 1711 (J001_44288…PDF, SASTAV_VOZA): događaji vezani za 1858, a dokument bez posla → tmpDokument.JobID = 1858
            var d = Dog(1711);
            Assert.IsTrue(d.Any(x => x.Tip == "BROJ_VOZA" || x.Tip == "BROJ_AVIZE"), Opis(d));
            SamoBaza("UpisUBazu.UpisiDokument / UpisiDogadjaje – JobID dokumenta iz posla događaja");
        }

        [TestMethod]
        public void R_L226_dnevni_sazetak_navodi_sve_verzije_dana()
        {
            // dnevni sažetak 30.11. (UID 1714): podnožje „program 3.3.2“, a radile su 3.2.7, 3.3.0 i 3.3.1
            var st = NovoStanje(); Directory.CreateDirectory(st);
            var dan = new DateTime(2026, 11, 30);
            var redovi = new[] { ("3.2.7", 900), ("3.3.0", 1600), ("3.3.1", 1650) }.Select(x => new JObject
            {
                ["tip"] = "poruka", ["vreme"] = dan.AddHours(x.Item2 / 100.0).ToString("yyyy-MM-dd HH:mm:ss"), ["folder"] = "INBOX", ["uid"] = x.Item2, ["odlazni"] = false,
                ["od"] = "x@y.rs", ["naslov"] = "m" + x.Item2, ["korak"] = "Gotova", ["status"] = "Izvestaj", ["odluka"] = "", ["poruke"] = new JArray(), ["nalazi"] = new JArray(),
                ["verzija"] = x.Item1, ["program"] = x.Item1,
            }.ToString(Newtonsoft.Json.Formatting.None));
            Directory.CreateDirectory(Path.GetDirectoryName(DnevniSazetak.Fajl(st, dan)));
            File.WriteAllLines(DnevniSazetak.Fajl(st, dan), redovi);
            var s = DnevniSazetak.Sastavi(st, dan, "Test", "KPSRV-NOVI", "3.3.2");
            foreach (var v in new[] { "3.2.7", "3.3.0", "3.3.1" }) StringAssert.Contains(s, v, "verzija koja je radila tog dana");
        }

        [TestMethod]
        public void R_L227_intermodal_neto_masa_robe_u_napomeni()
        {
            // 1858 HER-SAD86, 1676 SAD-HER 86: neto je masa tovarnih jedinica; predlog a (čeka odluku B2) – masa robe u napomeni
            var s = new SpisakKola { NetoRobeKg = 559588 };
            for (int i = 0; i < 18; i++) s.Kola.Add(new KolaNaSpisku { Broj = "3356499" + (5000 + i), Uti = { "LKWA 0" + (509600 + i) }, TaraKg = 26000, NetoKg = 44710 });
            var p = PosaoIzDokumenata.IzSpiska(s, Pk(), "", "Specification Novi Sad-Herne 86.xls");
            // v3.3.6 (Q1 – menja R-L227 predlog a): neto = masa robe; neto TJ (804,780) − masa robe ide u taru; bruto = 18 × (26 + 44,71) t
            Assert.AreEqual(559.588m, p.V["Neto1"], "neto = masa robe");
            Assert.AreEqual(1272.780m, p.V["Bruto1"], "bruto = tara kola + neto TJ");
            Assert.AreEqual(1272.780m - 559.588m, p.V["Tara1"], "tara = bruto − masa robe");
            Assert.IsTrue(p.Napomene.Concat(p.Poreklo.Select(x => x.Tekst)).Any(x => x.Contains("559,588") || x.Contains("559.588")), "masa robe u napomeni: " + string.Join("; ", p.Napomene));
        }

        [TestMethod]
        public void R_L228_Bor_i_Bor_teretna_isti_par()
        {
            // Bor (55) / Bor teretna (56): parovi odbijeni samo zbog Stanice2 (55 ≠ 56) – predlog 56 + sinonim (čeka odluku C1)
            Assert.Inconclusive("Čeka odluku korisnika (otvorena_pitanja B1 / OTVORENA_PITANJA_01.12 C1) – pravilo para je u UpisUBazu.ParGrupa nad bazom.");
        }

        [TestMethod]
        public void R_L259_dosije_jaki_znaci_imaju_prednost()
        {
            // razvoj 3.3.0: broj voza jednog dosijea imao prednost nad r8 drugog dosijea → mail ide u dosije sa istim r8
            var d = new Dosije();
            CimList L(string r8, string r1) { var c = new CimList(); c.R8.Tekst = r8; c.R8.Status = StatusRubrike.Popunjeno; c.R1.Naziv = r1; c.R4.Naziv = "GEBI"; c.R16.Mesto = "POGGIO RUSCO"; c.R10.Stanica = "SUBOTICA"; return c; }
            var t0 = new DateTime(2026, 11, 30, 10, 0, 0);
            d.Zapamti(null, new MailZaDosije { Oznaka = "UID 1", Naslov = "Voz 144", Vreme = t0 }, new List<Dokument> { new Dokument { Tip = TipDokumenta.Cim, Fajl = "1.CUV_144_1_.pdf", Cim = { L("REF-A1", "BORSARI") }, Izvor = "tekst" } }, null);
            d.Zapamti(null, new MailZaDosije { Oznaka = "UID 2", Naslov = "Dokumentacija", Vreme = t0.AddMinutes(5) }, new List<Dokument> { new Dokument { Tip = TipDokumenta.Cim, Fajl = "list.pdf", Cim = { L("REF-B2", "BORSARI") }, Izvor = "tekst" } }, null);
            var p = d.Nadji(new MailZaDosije { Oznaka = "UID 3", Naslov = "Voz 144", Vreme = t0.AddMinutes(20) },
                new List<Dokument> { new Dokument { Tip = TipDokumenta.Cim, Fajl = "nova.pdf", Cim = { L("REF-B2", "BORSARI") }, Izvor = "tekst" } }, out var razlog);
            Assert.IsNotNull(p, razlog);
            Assert.IsTrue(p.Mailovi.Contains("UID 2"), "mail ide u dosije sa istim r8 (UID 2), ne po broju voza (UID 1): " + string.Join(", ", p.Mailovi) + " – " + razlog);
        }
    }
}
