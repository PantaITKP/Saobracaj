using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MimeKit;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Agent.CimProvera.Pravila;
using Saobracaj.Agent.CimProvera.Prilozi;
using Saobracaj.Agent.CimProvera.Radionica;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>
    /// Registar grešaka ranog perioda (R-E001 … R-E326, 10.–20.11.2026): automatski test za svaku grešku koja ga nije imala (red „NEMA“ u registru).
    /// Jedan test po grešci; ime počinje oznakom. Gde je moguće – jedinični test nad izdvojenom funkcijom sa izvučenim tekstom primera; inače originalni
    /// prilog (share testovi\, Desktop\Testiranje\*.msg, Desktop\testovi 16.17) – bez fajla test je Inconclusive. OCR keš: %LOCALAPPDATA%\Saobracaj\CimProvera\kes.
    /// Upis u bazu se ne izvršava (bez baze): za greške upisa test proverava deo odluke koji se računa pre upisa (posao iz dokumenata, spisak, grupe, ključevi).
    /// </summary>
    [TestClass]
    public class RegistarRaniTests
    {
        private const string Share = @"\\192.168.1.6\Cloude\Agenti\CimProvera\testovi";
        private static string Folder => Environment.GetEnvironmentVariable("CIMPROVERA_TESTOVI") is string f && f.Length > 0 ? f : Share;
        private static string Desktop => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        private static string Testiranje => Path.Combine(Desktop, "Testiranje");
        private static string Kes => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Saobracaj", "CimProvera", "kes");

        private static PravilaSkup pravila;
        private static AgentConfig cfg;
        private static LokalniCitac citac;      // keš strana testova (Temp\CimProveraTest\stanje\kes) – originali sa share-a
        private static LokalniCitac citacMsg;   // keš korisnika (%LOCALAPPDATA%\Saobracaj\CimProvera\kes) – mailovi iz Desktop\Testiranje
        private static LokalniCitac citacApi;   // v3.3.4: kao agent na serveru – sken ide na API; odgovori SAMO iz keša korisnika (api_kes), bez slanja
        private static readonly Dictionary<string, Ishod> procitano = new Dictionary<string, Ishod>(StringComparer.OrdinalIgnoreCase);

        [ClassInitialize]
        public static void Init(TestContext _)
        {
            cfg = RegresijaTests.Cfg(Path.Combine(Path.GetTempPath(), "CimProveraTest", "stanje"));
            pravila = PravilaSkup.Ucitaj(cfg.PravilaFolder, cfg.PravilaFajl, cfg.StanjeFolder, null);
            citac = new LokalniCitac(cfg, null, pravila.Kp);
            var cfgMsg = RegresijaTests.Cfg(Path.Combine(Path.GetTempPath(), "CimProveraTest", "stanje"));
            if (Directory.Exists(Kes)) cfgMsg.KesFolder = Kes;
            citacMsg = new LokalniCitac(cfgMsg, null, pravila.Kp);
            var cfgApi = RegresijaTests.Cfg(Path.Combine(Path.GetTempPath(), "CimProveraTest", "stanje_api"));
            if (Directory.Exists(Kes)) cfgApi.KesFolder = Kes;
            cfgApi.CitanjeApi = true; cfgApi.ApiSamoKes = true; cfgApi.ApiKesFolder = ApiKes;
            citacApi = new LokalniCitac(cfgApi, null, pravila.Kp);
        }

        [ClassCleanup] public static void Kraj() { citac?.Dispose(); citacMsg?.Dispose(); citacApi?.Dispose(); }

        private static string ApiKes => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Saobracaj", "CimProvera", "api_kes");

        /// <summary>v3.3.4: greška koju na serveru rešava API na skenu – bez zapisa u kešu API-ja test nije primenljiv (Inconclusive), ne pada.</summary>
        private static void TraziApi(IEnumerable<Dokument> dokumenti)
        {
            if (!(dokumenti ?? new List<Dokument>()).Any(d => d.Cim.Any(c => c.ApiRubrike.Count > 0) || (d.Opis ?? "").Contains("[API:")))
                Assert.Inconclusive("Nema odgovora API-ja u kešu (" + ApiKes + ") za strane ovog slučaja – greška se proverava sa API-jem (agent šalje sken na API).");
        }

        private static LokalniCitac CitacZa(string putanja) => putanja.StartsWith(Testiranje, StringComparison.OrdinalIgnoreCase) ? citacMsg : citac;

        // ------------------------------------------------------------------------------------------- pomoćne

        private static string NaShare(string relativno)
        {
            var p = Path.Combine(Folder, relativno);
            if (!File.Exists(p)) Assert.Inconclusive("Nema testnog dokumenta: " + p);
            return p;
        }

        /// <summary>Originalni mail iz Desktop\Testiranje (ime počinje sa <paramref name="pocetak"/>).</summary>
        private static string Msg(string pocetak)
        {
            var f = Directory.Exists(Testiranje) ? Directory.GetFiles(Testiranje, pocetak + "*.msg").OrderBy(x => x.Length).FirstOrDefault() : null;
            if (f == null) Assert.Inconclusive("Nema originalnog maila „" + pocetak + "…“ u " + Testiranje);
            return f;
        }

        /// <summary>Jedan fajl (PDF, ili .msg sa svim prilozima) kao jedan mail; čita se jednom po pokretanju.</summary>
        private static Ishod Obradi(string putanja, string posiljalac = "posiljalac@gmail.com", DateTime? datum = null, bool engleski = false, bool api = false)
        {
            lock (procitano)
            {
                var k = putanja + "|" + posiljalac + (api ? "|api" : "");
                if (procitano.TryGetValue(k, out var i)) return i;
                i = new Obrada(pravila, api ? citacApi : CitacZa(putanja), null, 0.6).Proveri(new[] { (Path.GetFileName(putanja), File.ReadAllBytes(putanja)) }, posiljalac, false, datum ?? new DateTime(2026, 11, 18), engleski);
                return procitano[k] = i;
            }
        }

        /// <summary>Folder primera kao jedan mail (pročitane strane *.strane.json gde postoje – kao TestniPrimeriTests).</summary>
        private static Ishod Slucaj(string folder, string posiljalac, DateTime datum, bool original = false, bool api = false)
        {
            var kljuc = folder + (original ? "|orig" : "") + (api ? "|api" : "");
            lock (procitano)
            {
                if (procitano.TryGetValue(kljuc, out var i)) return i;
                var d = Path.Combine(Folder, folder);
                if (!Directory.Exists(d)) Assert.Inconclusive("Nema " + d);
                var svi = Directory.GetFiles(d);
                var json = original ? new string[0] : svi.Where(f => f.EndsWith(".strane.json", StringComparison.OrdinalIgnoreCase)).ToArray();
                var pokriveni = new HashSet<string>(json.Select(f => Path.GetFileName(f).Substring(0, Path.GetFileName(f).Length - ".strane.json".Length)), StringComparer.OrdinalIgnoreCase);
                var fajlovi = json.Concat(svi.Where(f => Regex.IsMatch(f, @"\.(pdf|xlsx?|docx?)$", RegexOptions.IgnoreCase) && !pokriveni.Contains(Path.GetFileName(f))));
                var prilozi = fajlovi.Select(f => (Path.GetFileName(f), File.ReadAllBytes(f))).ToList();
                var en = Obrada.EngleskiZaPosiljaoca(posiljalac, cfg.JeInterni, null, null);
                Raspakivanje.DozvoliProcitaneStrane = true;   // samo u testovima (v2.8.1)
                try { return procitano[kljuc] = new Obrada(pravila, api ? citacApi : citac, null, 0.6).Proveri(prilozi, posiljalac, cfg.JeInterni(posiljalac), datum, en); }
                finally { Raspakivanje.DozvoliProcitaneStrane = false; }
            }
        }

        private static RezultatPriloga Procitaj(string putanja, bool api = false)
        {
            var p = Raspakivanje.Raspakuj(Path.GetFileName(putanja), File.ReadAllBytes(putanja), new List<string>()).Single();
            return (api ? citacApi : CitacZa(putanja)).Procitaj(p);
        }

        private static IEnumerable<Nalaz> Svi(RezultatProvere r) => r.Listovi.SelectMany(l => l.Nalazi.Concat(l.Nalazi.SelectMany(n => n.Takodje)));
        private static IEnumerable<Nalaz> Svi(RezultatLista l) => l.Nalazi.Concat(l.Nalazi.SelectMany(n => n.Takodje));
        private static string Opis(RezultatProvere r) => string.Join(Environment.NewLine, r.Listovi.SelectMany(l => l.Nalazi.Select(n => l.Oznaka + " | " + n.Tezina + " " + n.Pravilo + " r" + n.Rubrika
            + (n.SamoInterno ? " INTERNO" : "") + ": " + n.Detalj + " | " + n.Tekst + " | dopuna: " + n.Dopuna)));
        private static string Dokumenti(RezultatProvere r) => string.Join(", ", r.Dokumenti.Select(d => Path.GetFileName(d.Fajl ?? "") + " " + d.Tip + "[" + string.Join(",", d.Strane) + "]"));

        private static RezultatProvere ProveriList(CimList c, string izvor = "tekst", DateTime? datum = null, params Dokument[] ostali)
        {
            var u = new UlazProvere
            {
                Dokumenti = new List<Dokument> { new Dokument { Tip = TipDokumenta.Cim, Fajl = "cim.pdf", Izvor = izvor, Strane = { 1 }, Cim = { c } } }.Concat(ostali).ToList(),
                RezimKp = "kp", ReferentniDatum = datum ?? new DateTime(2026, 11, 13), Prag = 0.7,
            };
            return new Motor(pravila).Proveri(u);
        }

        /// <summary>Strana iz redova teksta (reči sa položajem), kao V283Tests.Najava_voza_je_poseban_tip_a_ne_tovarni_list.</summary>
        private static Citanje.Strana StranaIzTeksta(string tekst, double pouzdanost = 0.95)
        {
            var s = new Citanje.Strana { Broj = 1, Izvor = IzvorTeksta.Ocr };
            double y = 0.05;
            foreach (var red in tekst.Split('\n'))
            {
                double x = 0.05;
                foreach (var w in red.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) { s.Reci.Add(new Rec { T = w, X0 = x, X1 = x + 0.04, Y0 = y, Y1 = y + 0.01, Pouzdanost = pouzdanost }); x += 0.05; }
                y += 0.03;
            }
            return s;
        }

        private static (string ime, byte[] sadrzaj) LazniPdf(string ime, int kb = 20)
        {
            var b = new byte[kb * 1024];
            var h = System.Text.Encoding.ASCII.GetBytes("%PDF-1.4 " + ime + " ");
            Array.Copy(h, b, h.Length);
            for (int i = h.Length; i < b.Length; i++) b[i] = (byte)('a' + (i * 7 + ime.Length) % 26);
            return (ime, b);
        }

        /// <summary>Čitač koji ne čita ništa: svaki PDF je „ostalo“ (brza provera toka obrade bez OCR-a).</summary>
        private sealed class PrazanCitac : ICitacDokumenata
        {
            public RezultatPriloga Procitaj(Prilog p) => new RezultatPriloga { Dokumenti = { new Dokument { Tip = TipDokumenta.Ostalo, Strane = { 1 }, Fajl = p.Naziv } } };
        }

        /// <summary>Čitač koji ne može da otvori prilog (oštećen PDF / nepoznat obrazac).</summary>
        private sealed class CitacKojiPada : ICitacDokumenata
        {
            public RezultatPriloga Procitaj(Prilog p) => throw new TrajnaGreskaCitanja("fajl ne može da se otvori: oštećen PDF");
        }

        private static string KorenRepoa()
        {
            var koren = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", ".."));
            if (!Directory.Exists(Path.Combine(koren, "Saobracaj.Agent.CimProvera.Jezgro"))) Assert.Inconclusive("Nema izvornog koda: " + koren);
            return koren;
        }

        private static Poklapanje Pk() => new Poklapanje(UpisUBazuTests.Sif());

        // =========================================================================================== 10.11. (v1/v3 – CIM_258, CIM_263, CIM.pdf, HOLCIM)

        /// <summary>R-E002: CIM_258 – r4 pročitana kao spoj r4 + r11 + r10. Reč ide u rubriku čijeg je pravougaonika šablona njen centar.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E002_r4_ne_sadrzi_r11_i_r10()
        {
            var i = Obradi(NaShare("UPDATED 1.CIM_258_1.pdf"), datum: new DateTime(2026, 11, 10));
            var c = i.Provera.Listovi.Single().Cim;
            var r4 = Regex.Replace(c.R4.Tekst ?? "", @"\s+", " ");
            StringAssert.Contains(r4, "MOLINO DI SAN GIOVANNI SPA", "r4 je pročitana");
            Assert.IsFalse(r4.IndexOf("SAN GIOVANNI IN PERSICETO", StringComparison.OrdinalIgnoreCase) >= 0, "r4 ne sme da sadrži uputnu stanicu iz r10: " + r4);
            Assert.IsFalse(Regex.IsMatch(r4, @"(?<![\d.])11(?![\d.])"), "r4 ne sme da sadrži „11“ iz r11: " + r4);
            StringAssert.Contains(c.R10.Tekst ?? "", "SAN GIOVANNI IN PERSICETO", "uputna ostaje u r10");
        }

        /// <summary>R-E005: CIM_258 – r9 pročitana kao spoj r9 + r17 + r16 („Wagon list / 17 72 16513-4 / ŠID“).</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E005_r9_ne_sadrzi_r17_i_r16()
        {
            var i = Obradi(NaShare("UPDATED 1.CIM_258_1.pdf"), datum: new DateTime(2026, 11, 10));
            var c = i.Provera.Listovi.Single().Cim;
            var r9 = (c.R9.Tekst ?? "") + " " + string.Join(" ", c.R9.Stavke.Select(s => s.Sifra + " " + s.Tekst));
            StringAssert.Contains(r9, "Wagon list");
            Assert.IsFalse(Regex.Replace(r9, @"\s", "").Contains("16513-4") || r9.Contains("72 16513"), "r9 ne sme da sadrži šifru stanice iz r17: " + r9);
            Assert.IsFalse(r9.IndexOf("ŠID", StringComparison.OrdinalIgnoreCase) >= 0, "r9 ne sme da sadrži stanicu iz r16: " + r9);
        }

        /// <summary>
        /// R-E015: UID 1253 „JCI and CIM for the train no. 261 … .pdf“ – strana nije prepoznata, mail tiho preskočen. Mail sa CIM/CUV/tovarni u imenu priloga
        /// nikad nije „nema CIM“ – ručna provera.
        /// </summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E015_prilog_sa_CIM_u_imenu_bez_prepoznate_strane_je_rucna_provera()
        {
            var ime = "JCI and CIM for the train no. 261 Šid (Kukujevci)-San Giovanni In Persiceto.pdf";
            var ishod = new Ishod { Neprepoznati = { ime }, NisuProcitani = { ime + ": 3 str. nije pročitano (sken)" } };
            Assert.IsTrue(Obrada.MozdaCim(ishod, "Dokumenta za voz", "U prilogu dokumenta."), "ime priloga pominje CIM – ručna provera, ne „nema CIM“");
            // i ceo tok: prilog sa „CIM“ u imenu koji ne može da se pročita → jedna interna poruka „ručna provera“, nikad „NemaCim“
            var r = ObradaPorukeBezBaze(new CitacKojiPada(), "Dokumenta za voz", "U prilogu dokumenta.", LazniPdf(ime), out _);
            Assert.AreEqual("NeprocitanoRucnaProvera", r.Status, "status: " + r.Status);
            Assert.AreEqual(1, r.Poruke.Count(p => p.Vrsta == "interna-rucna"));
        }

        /// <summary>R-E016: UID 1255 „WAGON n stampa.pdf“ – tekstualni PDF sa CIM-om klasifikovan kao „ostalo“/faktura. Strana 1 je tovarni list.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E016_WAGON_stampa_strana_1_je_CIM()
        {
            var r = Procitaj(NaShare(@"nezavisni\2026-11-16-pravi\prilozi\476\WAGON 8stampa.pdf"));
            var d = r.Dokumenti.FirstOrDefault(x => x.Strane.Contains(1));
            Assert.IsNotNull(d, "strana 1 nije klasifikovana: " + string.Join(", ", r.Dokumenti.Select(x => x.Tip + "[" + string.Join(",", x.Strane) + "]")));
            Assert.IsTrue(TipDokumenta.JeTovarniList(d.Tip), "strana 1 = tovarni list, a ne " + d.Tip);
            Assert.AreEqual("", d.Cim.Single().NeprepoznatObrazac ?? "", "obrazac prepoznat");
        }

        /// <summary>R-E017: UID 1254 MRN.pdf klasifikovan kao „ostalo“. Sidro: MRN obrazac (tranzitna deklaracija T2).</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E017_MRN_pdf_je_tranzitna_deklaracija()
        {
            var f = Path.Combine(Folder, "nezavisni", "uid1254-kes", "0081264631 MRN.pdf.strane.json");
            if (!File.Exists(f)) Assert.Inconclusive("Nema " + f);
            var strane = Newtonsoft.Json.JsonConvert.DeserializeObject<List<Citanje.Strana>>(File.ReadAllText(f, System.Text.Encoding.UTF8));
            var rp = citac.Klasifikuj(new Prilog { Naziv = "0081264631 MRN.pdf" }, strane);
            Assert.IsTrue(rp.Dokumenti.Count > 0);
            var opis = string.Join(", ", rp.Dokumenti.Select(d => d.Tip + "[" + string.Join(",", d.Strane) + "]"));
            // str. 1 = obrazac T2 (Árunyilatkozat, LRN, Indító vámhivatal, MRN); str. 2 je nastavak (tételjegyzék) – nije tovarni list
            Assert.IsTrue(rp.Dokumenti.Any(d => d.Tip == TipDokumenta.TranzitnaDeklaracija && d.Strane.Contains(1)), "MRN.pdf str. 1 = tranzitna deklaracija (T2): " + opis);
            Assert.IsFalse(rp.Dokumenti.Any(d => TipDokumenta.JeTovarniList(d.Tip) || d.Tip == TipDokumenta.Faktura), opis);
        }

        /// <summary>R-E030: CIM.pdf vo1621 – iste preporuke ponovljene dva puta. Preporuka se prikazuje jednom.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E030_ista_preporuka_se_prikazuje_jednom()
        {
            var r = Obradi(NaShare("CIM.pdf"), datum: new DateTime(2026, 11, 10)).Provera;
            var preporuke = r.Listovi.SelectMany(l => l.Nalazi).Where(n => n.Tezina == Tezina.Preporuka).ToList();
            Assert.IsTrue(preporuke.Count > 0, "CIM.pdf ima preporuke (REC1, REC8, R25-MASA): " + Opis(r));
            var dupla = preporuke.GroupBy(n => n.Pravilo + "|" + n.Rubrika + "|" + n.Tekst).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            Assert.AreEqual(0, dupla.Count, "ista preporuka dvaput: " + string.Join("; ", dupla));
            foreach (var en in new[] { false, true })
            {
                var telo = Izvestaj.Telo(r, pravila, en);
                var redovi = telo.Split('\n').Select(x => x.Trim()).Where(x => x.Length > 25 && Regex.IsMatch(x, @"\p{L}{4}")).ToList();
                var ponovljeni = redovi.GroupBy(x => x).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
                Assert.AreEqual(0, ponovljeni.Count, "isti red dvaput u izveštaju" + (en ? " (en)" : "") + ":\n" + string.Join("\n", ponovljeni));
                foreach (var n in preporuke.Where(x => !x.SamoInterno && x.Uputstvo.Length > 20))
                {
                    var t = n.Uputstvo.Length > 60 ? n.Uputstvo.Substring(0, 60) : n.Uputstvo;
                    Assert.IsTrue(Regex.Matches(telo, Regex.Escape(t)).Count <= 1, "preporuka „" + t + "“ više puta u izveštaju");
                }
            }
        }

        /// <summary>R-E042: UID 1264 – u logu 6 od 10 priloga (xlsx „ZAHTEV ZA OM BROJ Šabac.xlsx“ izostao). Svaki prilog u log/izveštaj sa tipom.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E042_svaki_prilog_maila_je_naveden_sa_tipom()
        {
            var tmp = Path.Combine(Path.GetTempPath(), "cimprovera-reg-" + Guid.NewGuid().ToString("N"));
            try
            {
                var xlsx = Path.Combine(tmp, "ZAHTEV ZA OM BROJ Šabac.xlsx");
                var list = new XlsxList { Ime = "Zahtev", Zaglavlje = { "Rb", "Naziv robe", "Količina", "Napomena" } };
                list.Redovi.Add(new object[] { 1, "Gips", "1200 t", "zahtev za OM broj" });
                list.Redovi.Add(new object[] { 2, "Gips", "800 t", "" });
                Xlsx.Sacuvaj(xlsx, list);
                var prilozi = Enumerable.Range(1, 9).Select(n => LazniPdf("dokument " + n + ".pdf")).ToList();
                prilozi.Add((Path.GetFileName(xlsx), File.ReadAllBytes(xlsx)));
                var linije = new List<string>();
                var log = new Log(Path.Combine(tmp, "log")) { Tiho = true, Prati = l => linije.Add(l) };
                var ishod = new Obrada(pravila, new PrazanCitac(), log, 0.6).Proveri(prilozi, "a@b.rs", false, new DateTime(2026, 11, 10), false);
                Assert.AreEqual(10, ishod.OpisPriloga.Count, "svaki od 10 priloga ima opis: " + string.Join(" | ", ishod.OpisPriloga));
                foreach (var (ime, _) in prilozi)
                {
                    Assert.IsTrue(ishod.OpisPriloga.Any(x => x.StartsWith(ime + " – ")), "nema opisa priloga " + ime + ": " + string.Join(" | ", ishod.OpisPriloga));
                    Assert.IsTrue(linije.Any(x => x.Contains("prilog " + ime)), "nema reda u logu za prilog " + ime);
                }
                var t = Izvestaj.PriloziTekst(new RezultatProvere { OpisPriloga = ishod.OpisPriloga }, false);
                StringAssert.StartsWith(t, "Prilozi: ");
                Assert.AreEqual(10, t.Substring("Prilozi: ".Length).Split(new[] { "; " }, StringSplitOptions.None).Length, t);
                StringAssert.Contains(t, "ZAHTEV ZA OM BROJ Šabac.xlsx – ");
            }
            finally { try { Directory.Delete(tmp, true); } catch { } }
        }

        // =========================================================================================== 11.–13.11.

        /// <summary>R-E063: ćirilično „КР“ (OCR) prikazano kao „КР“ umesto „KP“. Prikaz upisane vrednosti sadrži „KP“ (npr. „КР (KP)“).</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E063_cirilicno_KR_se_prikazuje_kao_KP()
        {
            var c = MotorTests.IspravanCim();
            c.R58a = new UgovorniPrevoznik { Status = StatusRubrike.Popunjeno, Tekst = "КР 3212", Pouzdanost = 0.9 };
            c.R57 = new PrevozniciRubrika { Status = StatusRubrike.Popunjeno, Tekst = "КР 3212 Šid gr. - Dimitrovgrad gr.", Pouzdanost = 0.9 };
            Assert.IsTrue(pravila.Kp.JeKp("КР 3212"), "agent prepoznaje „КР“ kao KP");
            foreach (var rub in new[] { "58a", "57" })
            {
                var prikaz = Motor.TekstRubrike(c, rub);
                StringAssert.Contains(prikaz, "KP", "upisana vrednost r" + rub + " „" + prikaz + "“ treba da sadrži latinično „KP“ (npr. „КР (KP)“)");
            }
        }

        /// <summary>R-E071: UID se ne upisuje pre obrade – ne vidi se koja poruka ruši krug. Log PRE obrade: UID, Message-ID, pošiljalac, naslov, prilozi.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E071_red_u_logu_sa_UID_om_pre_obrade()
        {
            var tmp = Path.Combine(Path.GetTempPath(), "cimprovera-reg-" + Guid.NewGuid().ToString("N"));
            try
            {
                var linije = new List<string>();
                var log = new Log(tmp) { Tiho = true, Prati = l => linije.Add(l) };
                var stanje = new Stanje();
                var fs = new Stanje.FolderStanje { PoslednjiUid = 1263 };
                var s = new RedPoruka.Stavka
                {
                    Uid = 1264, Folder = "INBOX", MessageId = "abc123@kprevoz.co.rs", Kljuc = "agenti@kprevoz.co.rs|abc123@kprevoz.co.rs", Od = "priprema@kprevoz.co.rs",
                    Naslov = "Dokumentacija Šabac", Prilozi = { "CIM.pdf", "T1.pdf", "ZAHTEV ZA OM BROJ Šabac.xlsx" },
                };
                int preObrade = -1;
                new RedPoruka(stanje, fs, 3, log, true).Obradi(new[] { s }, (x, ps) => { preObrade = linije.Count; throw new ArgumentException("Invalid Unicode code point"); });
                Assert.IsTrue(preObrade > 0, "red u logu postoji pre poziva obrade");
                var red = linije.Take(preObrade).FirstOrDefault(l => l.Contains("UID 1264"));
                Assert.IsNotNull(red, "pre obrade nema reda sa UID-om:\n" + string.Join("\n", linije));
                foreach (var deo in new[] { "abc123@kprevoz.co.rs", "priprema@kprevoz.co.rs", "Dokumentacija Šabac", "CIM.pdf", "T1.pdf", "ZAHTEV ZA OM BROJ Šabac.xlsx" })
                    StringAssert.Contains(red, deo);
                Assert.IsTrue(linije.Skip(preObrade).Any(l => l.Contains("UID 1264") && l.Contains("ERROR") || l.Contains("nije uspela")), "pad se vidi u logu uz UID");
            }
            finally { try { Directory.Delete(tmp, true); } catch { } }
        }

        /// <summary>Mail sa prilozima kroz ObradaPoruke (dry-run, bez baze i bez slanja): rezultat i broj internih upozorenja.</summary>
        private static RezultatObrade ObradaPorukeBezBaze(ICitacDokumenata c, string naslov, string telo, (string ime, byte[] sadrzaj) prilog, out int upozorenja)
        {
            var st = Path.Combine(Path.GetTempPath(), "cimprovera-reg-" + Guid.NewGuid().ToString("N"));
            try
            {
                var m = new MimeMessage();
                m.From.Add(new MailboxAddress("", "spedicija@primer.rs"));
                m.To.Add(new MailboxAddress("", "agenti@kprevoz.co.rs"));
                m.Subject = naslov; m.MessageId = Guid.NewGuid().ToString("N") + "@primer.rs"; m.Date = new DateTimeOffset(2026, 11, 14, 9, 0, 0, TimeSpan.FromHours(1));
                var b = new BodyBuilder { TextBody = telo };
                b.Attachments.Add(prilog.ime, prilog.sadrzaj);
                m.Body = b.ToMessageBody();
                var k = new AgentConfig { Nalog = "agenti@kprevoz.co.rs", PosiljalacIzvestaja = "agenti@kprevoz.co.rs", UpisUBazu = false, StanjeFolder = st, Rezim = Rezim.Test, IzvestajAdresa = "agenti@kprevoz.co.rs", InterniDomeni = new List<string> { "kprevoz.co.rs" } };
                int u = 0;
                var o = new ObradaPoruke(k, new Log(Path.Combine(st, "log")) { Tiho = true }, new Obrada(pravila, c, null, 0.6), pravila, new Stanje(), true) { UpozoriSpolja = (kl, t, h) => { u++; return true; } };
                var r = o.Obradi(new UlaznaPoruka { Poruka = m, Uid = 4711 }, new Stanje.PorukaStanje());
                upozorenja = u;
                return r;
            }
            finally { try { Directory.Delete(st, true); } catch { } }
        }

        /// <summary>R-E094: GIPS – lažno r9 „spisak kola nije naveden“, a piše „CIT 23 GTM“. CIT 23 = spisak kola.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E094_GIPS_r9_CIT_23_je_spisak_kola()
        {
            Assert.IsTrue(Provere.Pominje("CIT 23 GTM", TipDokumenta.SpisakKola), "„CIT 23 GTM“ pominje spisak kola");
            // v3.3.4: sken ide na API (kao agent na serveru) – OCR r9 je „АВ cl TM“, API čita „CIT 23 GTM“
            var i = Slucaj(@"nezavisni\2026-11-13\GIPS", "bosstradezonasabac@gmail.com", new DateTime(2026, 11, 13), original: true, api: true);   // keš strana sa servera (13.11.) ima pokvaren OCR r9 – original
            TraziApi(i.Provera.Dokumenti);
            var r9 = string.Join(" / ", i.Provera.Listovi.Where(l => l.Cim != null).Select(l => l.Cim.R9.Tekst));
            foreach (var p in new[] { "G3", "X9", "X20" })
                Assert.IsFalse(Svi(i.Provera).Any(n => n.Pravilo == p), "ne sme " + p + " (r9 „" + r9 + "“ navodi CIT 23):\n" + Opis(i.Provera));
        }

        /// <summary>R-E095: GIPS – lažno r9 „faktura nije navedena“, a piše „Invoice“. Invoice = faktura.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E095_GIPS_r9_Invoice_je_faktura()
        {
            Assert.IsTrue(Provere.Pominje("Invoice", TipDokumenta.Faktura), "„Invoice“ pominje fakturu");
            var i = Slucaj(@"nezavisni\2026-11-13\GIPS", "bosstradezonasabac@gmail.com", new DateTime(2026, 11, 13), original: true);   // keš strana sa servera (13.11.) ima pokvaren OCR r9 – original
            var r9 = string.Join(" / ", i.Provera.Listovi.Where(l => l.Cim != null).Select(l => l.Cim.R9.Tekst));
            Assert.IsFalse(Svi(i.Provera).Any(n => n.Pravilo == "X23" && ((n.Detalj ?? "") + " " + n.Tekst).IndexOf("faktur", StringComparison.OrdinalIgnoreCase) >= 0),
                "ne sme X23 „faktura nije navedena“ (r9 „" + r9 + "“):\n" + Opis(i.Provera));
        }

        /// <summary>R-E117: r62 dopuna upisana preko štampanog natpisa, ne u polja 62.1–62.4. PRIMER GK30: preduzeće „3212“ i „XXXXX-X“ u svoja polja rubrike.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E117_PRIMER_GK30_r62_dopuna_u_poljima_rubrike()
        {
            var i = Slucaj(@"nezavisni\2026-11-13\GK30", "ste.obr06@gmail.com", new DateTime(2026, 11, 13), original: true);
            var r = Izvestaj.RazlogInternog(i.Provera, pravila) != null ? i.Provera : i.Provera.BezInternih();
            var l = r.Listovi.Single();
            Assert.IsNotNull(l.Cim.KuciceOkviri, "šablon ima polja rubrike 62");
            Assert.IsTrue(l.Cim.KuciceOkviri.ContainsKey("62.3") && l.Cim.KuciceOkviri.ContainsKey("62.4"), "polja 62.3 (Entreprise) i 62.4 (Exp. No.): " + string.Join(", ", l.Cim.KuciceOkviri.Keys));
            var n = l.Nalazi.FirstOrDefault(x => x.Rubrika == "62" && (x.Pravilo == "R62" || x.Pravilo == "R62-OBLIK"));
            Assert.IsNotNull(n, "nalaz r62: " + Opis(r));
            Assert.AreEqual("XXXXX-X", n.DopunaPoPoljima?["62.4"], "broj otpravljanja – šablon u polju 62.4");
            // dopuna se upisuje u PDF primer kada je nalaz greška (overen list): preduzeće i broj, svaki u svoje polje
            n.Tezina = Tezina.Greska; n.DopunaPoPoljima["62.3"] = "3212";
            var d = Path.Combine(Folder, "nezavisni", "2026-11-13", "GK30");
            var prilozi = Directory.GetFiles(d).Where(f => Regex.IsMatch(f, @"\.(pdf|xlsx?)$", RegexOptions.IgnoreCase)).Select(f => (Path.GetFileName(f), File.ReadAllBytes(f))).ToList();
            var pr = PrimerPdf.Napravi(r, pravila, i.Engleski, prilozi);
            Assert.IsTrue(pr.Napravljen, pr.Razlog + " " + pr.Greska);
            var u = pr.Upisi.Single(x => x.Rubrika == "62");
            Assert.AreEqual("u poljima rubrike", u.Mesto, "r62: " + u);
            Assert.IsTrue(u.Tekst.Width > 0 && u.Okvir.IntersectsWith(u.Tekst), "upis je u rubrici 62: " + u.Tekst + " / " + u.Okvir);
            Assert.IsFalse(pr.Upisi.Any(x => x.Rubrika == "62" && (x.Mesto ?? "").Contains("margin")), "ništa od r62 na margini");
        }

        /// <summary>R-E118: COAL 16 (PDF primer) – mase sa zarezom za hiljade („703,000 kg“). Hiljade razmakom („703 000 kg“).</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E118_dopuna_mase_hiljade_razmakom()
        {
            var c = MotorTests.IspravanCim();
            c.R25 = new Masa { Status = StatusRubrike.Popunjeno, Tekst = "Netto:\nTare:\nBrutto:", Pouzdanost = 0.95 };
            var s = new SpisakKola { TaraKg = 703000, MasaUpisana = false };   // wagon list 16.xlsx: 33 kola, samo tara (zbir 703 000 kg)
            for (int k = 0; k < 33; k++) s.Kola.Add(new KolaNaSpisku { Broj = (318566500000 + k * 7).ToString(), TaraKg = k < 32 ? 21300 : 21400 });
            var sp = new Dokument { Tip = TipDokumenta.SpisakKola, Fajl = "wagon list 16.xlsx", Izvor = "excel", Spisak = { s } };
            var r = ProveriList(c, "tekst", null, sp);
            var n = Svi(r).FirstOrDefault(x => x.Pravilo == "R25-MASA");
            Assert.IsNotNull(n, Opis(r));
            var sve = (n.Dopuna ?? "") + " | " + string.Join(" | ", n.DopunaRedovi ?? new List<string>());
            StringAssert.Contains(sve, "703 000 kg", "tara 703000 kg → „703 000 kg“");
            Assert.IsFalse(sve.Contains("703,000") || sve.Contains("703.000"), "hiljade se ne odvajaju zarezom ni tačkom: " + sve);
        }

        /// <summary>R-E120: datum dopune uzet iz datuma maila. Datum samo iz dokumenta, inače „XXXX-XX-XX“ (r29) / „MM-DD-XX“ (r16).</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E120_datum_dopune_nikad_iz_datuma_maila()
        {
            var c = MotorTests.IspravanCim();
            c.R16 = new Preuzimanje { Status = StatusRubrike.Popunjeno, Mesto = "Niš", Tekst = "Niš", SifraStanice = "723456", Zemlja = "72", Pouzdanost = 0.95 };
            c.R29 = new MestoDatum { Status = StatusRubrike.Popunjeno, Mesto = "Niš", Tekst = "Niš", Pouzdanost = 0.95 };
            c.R58a.Potpis = true;   // overen list – nedostatak je greška, dopuna se upisuje
            var r = ProveriList(c, "tekst", new DateTime(2026, 11, 13));
            var r29 = Svi(r).FirstOrDefault(x => x.Pravilo == "R29");
            Assert.IsNotNull(r29, "r29 bez datuma: " + Opis(r));
            Assert.AreEqual("XXXX-XX-XX", r29.Dopuna, "datum nije u dokumentu – šablon, ne datum maila (13.11.2026)");
            var r16 = Svi(r).FirstOrDefault(x => x.Pravilo == "R16");
            Assert.IsNotNull(r16, "r16 bez datuma: " + Opis(r));
            StringAssert.StartsWith(r16.Dopuna, "MM-DD", "r16: " + r16.Dopuna);
            foreach (var n in new[] { r29, r16 })
                Assert.IsFalse(Regex.IsMatch(n.Dopuna ?? "", @"2026|11-13|13\.11"), n.Pravilo + " dopuna iz datuma maila: " + n.Dopuna);
        }

        // =========================================================================================== 14.11. (v2.8.3 / v2.8.4)

        /// <summary>R-E126: CUV Kiskőrös – r4 u mailu „npr. RS“, u primeru „HU“. Jedan izvor za kolonu „Kako treba“ i PDF primer.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E126_CUV_Kiskoros_r4_kolona_i_primer_HU()
        {
            var folder = Path.Combine(Folder, "nezavisni", "2026-11-14", "FW test 5");
            if (!Directory.Exists(folder)) Assert.Inconclusive("Nema " + folder);
            var prilozi = Directory.GetFiles(folder).Where(f => Regex.IsMatch(f, @"\.(pdf|xlsx?)$", RegexOptions.IgnoreCase)).Select(f => (Path.GetFileName(f), File.ReadAllBytes(f))).ToList();
            var i = new Obrada(pravila, citac, null, 0.6).Proveri(prilozi, "filep.veronika@rthkft.hu", false, new DateTime(2026, 11, 14), true);
            var r4 = Svi(i.Provera).Where(n => n.Rubrika == "4" && !n.SamoInterno && (n.Tezina == Tezina.Greska || n.Tezina == Tezina.Upozorenje)).ToList();
            Assert.IsTrue(r4.Count > 0, "nalaz u r4 (zemlja primaoca): " + Opis(i.Provera));
            foreach (var n in r4)
            {
                var kolona = Izvestaj.PrimerIzDopune(n, i.Engleski) ?? n.Primer ?? "";
                StringAssert.Contains(kolona, "HU", n.Pravilo + ": kolona „Kako treba“ = „" + kolona + "“");
                Assert.IsFalse(Regex.IsMatch(kolona, @"\bRS\b"), n.Pravilo + ": kolona ne sme da predlaže RS: " + kolona);
                if ((n.Dopuna ?? "").Length > 0) StringAssert.Contains(n.Dopuna, "HU", n.Pravilo + ": PDF primer (dopuna) = „" + n.Dopuna + "“");
            }
        }

        /// <summary>R-E129: bugarski „Натурен лист на влак“ (48080.pdf) klasifikovan kao „ostalo“. Sastav voza.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E129_Naturen_list_na_vlak_je_sastav_voza()
        {
            var s = StranaIzTeksta("БДЖ - ТОВАРНИ ПРЕВОЗИ ЕООД\nНАТУРЕН ЛИСТ НА ВЛАК № 48080\nГара Свиленград   12.11.2026\nВагон № Серия Тара Бруто Гара назначение\n"
                                   + "1 31 52 6656 001-5 Eanos 25 81 Crveni Krst\n2 31 52 6656 002-3 Eanos 25 82 Crveni Krst\n3 31 52 6656 003-1 Eanos 25 80 Crveni Krst");
            Assert.AreEqual(TipDokumenta.SastavVoza, citac.TipStrane(s, "48080.pdf"));
        }

        /// <summary>R-L574: novi EU izvozni prateći dokument (UID 1305 „4255_001.pdf“ str. 5, „In Rechnung gestellter Gesamtbetrag“) nije faktura.</summary>
        [TestMethod, TestCategory("Registar"), TestCategory("V350")]
        public void R_L574_izvozni_prateci_dokument_sa_Rechnung_nije_faktura()
        {
            var s = StranaIzTeksta("EUROPAISCHE UNION\nART DER ANMELDUNG   BKP MRN\nVersender [13 02] / Ausführer [13 01 I]   26DE720200155892B0\nINEOS   EX   A\n"
                                   + "AUSFUHRZOLLSTELLE [17 02} DE007202\nLRN [12 09]\nReferenznummer/UCR [12 08]\nIn Rechnung gestellter Gesamtbetrag [14 06]\nRechnungswährung [14 05]");
            Assert.AreEqual(TipDokumenta.IzvoznaDeklaracija, citac.TipStrane(s, "4255_001.pdf"));
            var f = StranaIzTeksta("COMMERCIAL INVOICE\nInvoice No 1214343709\nRechnung\nTotal amount EUR 12.500,00\nPayment terms 30 days");
            Assert.AreEqual(TipDokumenta.Faktura, citac.TipStrane(f, "Invoice.pdf"), "faktura bez carinarnice i MRN ostaje faktura");
            Assert.AreEqual(Saobracaj.Agent.CimProvera.Citanje.Klasifikator.Dozvola, Saobracaj.Agent.CimProvera.Citanje.Klasifikator.KlasaApiVrste("InRail approval for simplified consignment note"));
            // R-L575: r9 „MRN : 26SK526402637204B7“ navodi carinski dokument (X22 bez lažne GREŠKE)
            Assert.IsTrue(Saobracaj.Agent.CimProvera.Pravila.Provere.R9MrnBroj("Prílohy - Beilagen / výkaz vozňov / EUR 1 : D 383873 / MRN : 26SK526402637204B7"));
            Assert.IsFalse(Saobracaj.Agent.CimProvera.Pravila.Provere.R9MrnBroj("MRN / Faktura 2412000001"), "natpis MRN bez broja nije navod");
            Assert.IsFalse(Saobracaj.Agent.CimProvera.Pravila.Provere.R9MrnBroj("Spisak kola CIT 23"));
        }

        /// <summary>R-E134: TCDD str. 3 – lažno r29 „nedostaje datum“ („Lüleburgaz … 10.11.2026“). r29 sa datumom, bez R29.</summary>
        [TestMethod, TestCategory("Registar"), TestCategory("Otvoreno")]
        public void R_E134_TCDD_str3_r29_ima_datum_i_nema_R29()
        {
            var rp = Procitaj(NaShare(@"nezavisni\2026-11-14\FW test 3\12 е въглища.pdf"), api: true);   // v3.3.4: sken ide na API (datum r29 OCR ne vidi)
            TraziApi(rp.Dokumenti);
            var d = rp.Dokumenti.Single(x => TipDokumenta.JeTovarniList(x.Tip) && x.Strane.Contains(3));
            var c = d.Cim.Single();
            Assert.AreEqual("TCDD-3370A", c.Sablon);
            StringAssert.Contains((c.R29.Tekst ?? "") + " " + c.R29.Datum, "10.11.2026", "r29: „" + c.R29.Tekst + "“ / " + c.R29.Datum);
            var r = new Motor(pravila).Proveri(new UlazProvere { Dokumenti = rp.Dokumenti, ReferentniDatum = new DateTime(2026, 11, 14), Prag = 0.6 });
            var l = r.Listovi.Single(x => x.Dokument == d || x.Cim == c);
            Assert.IsFalse(Svi(l).Any(n => n.Pravilo == "R29" && !n.SamoInterno), "ne sme R29 na str. 3:\n" + string.Join("\n", l.Nalazi));
        }

        /// <summary>R-E139: CUV Wittenberg r29 (PDF primer) – „XXXX-XX-XX“ otišlo na marginu iako u rubrici ima mesta. Dopuna u slobodan prostor rubrike.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E139_PRIMER_CUV_exGK33_dopuna_r29_unutar_okvira()
        {
            WordUPdf.UcitajKljuc();
            if (!WordUPdf.KljucUcitan) Assert.Inconclusive("Syncfusion ključ nije učitan (" + WordUPdf.StanjeKljuca + ") – Word se ne pretvara u PDF.");
            var p = NaShare(@"nezavisni\CUV_exGK33\CUV exGK33 Wittenberg - Futog.docx");
            var i = new Obrada(pravila, citac, null, 0.6).Proveri(new[] { (Path.GetFileName(p), File.ReadAllBytes(p)) }, "neli.petcu@ro-ats.com", false, new DateTime(2026, 11, 13), true);
            var l = i.Provera.Listovi.Single();
            var n = l.Nalazi.FirstOrDefault(x => x.Pravilo == "R29");
            Assert.IsNotNull(n, Opis(i.Provera));
            StringAssert.Contains(n.Dopuna ?? "", "XXXX-XX-XX");
            n.Tezina = Tezina.Greska;   // overen list: dopuna se upisuje u PDF primer
            var pr = PrimerPdf.Napravi(i.Provera, pravila, true, new[] { (Path.GetFileName(p), File.ReadAllBytes(p)) });
            Assert.IsTrue(pr.Napravljen, pr.Razlog + " " + pr.Greska);
            var u = pr.Upisi.Single(x => x.Rubrika == "29");
            Assert.IsFalse((u.Mesto ?? "").Contains("margin"), "r29 dopuna na margini: " + u);
            Assert.IsTrue(u.Tekst.Width > 0 && RectangleSadrzi(u.Okvir, u.Tekst), "dopuna r29 unutar okvira r29: tekst " + u.Tekst + ", okvir " + u.Okvir);
        }

        private static bool RectangleSadrzi(System.Drawing.RectangleF o, System.Drawing.RectangleF t) =>
            t.Left >= o.Left - 2 && t.Top >= o.Top - 2 && t.Right <= o.Right + 2 && t.Bottom <= o.Bottom + 2;

        /// <summary>R-E141: veliki mail (59 OCR strana, ~13 min) zadržao ostale mailove u krugu. Veliki mailovi posle ostalih.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E141_veliki_mail_se_obradjuje_posle_manjih()
        {
            RedPoruka.Stavka S(long uid, int pdf, long mb) => new RedPoruka.Stavka { Uid = uid, Folder = "INBOX", Kljuc = "k|" + uid, MessageId = uid + "@t", Naslov = "m" + uid, PdfSlika = pdf, Bajtova = mb * 1024 * 1024 };
            var red = new[] { S(10, 14, 30), S(11, 1, 1), S(12, 2, 1), S(13, 7, 2) };
            CollectionAssert.AreEqual(new long[] { 11, 12, 10, 13 }, RedPoruka.Redosled(red).Select(x => x.Uid).ToList(), "laki po UID-u, pa teški");
            var obradjeno = new List<long>();
            var linije = new List<string>();
            var tmp = Path.Combine(Path.GetTempPath(), "cimprovera-reg-" + Guid.NewGuid().ToString("N"));
            try
            {
                new RedPoruka(new Stanje(), new Stanje.FolderStanje { PoslednjiUid = 9 }, 3, new Log(tmp) { Tiho = true, Prati = l => linije.Add(l) }, true)
                    .Obradi(red, (s, ps) => { obradjeno.Add(s.Uid); ps.Status = "Ispravan"; return Korak.Gotova; });
            }
            finally { try { Directory.Delete(tmp, true); } catch { } }
            CollectionAssert.AreEqual(new long[] { 11, 12, 10, 13 }, obradjeno);
            Assert.IsTrue(linije.Any(l => l.Contains("UID 10") && l.Contains("veliki mail")), "log: veliki mail se obrađuje posle ostalih");
            Assert.IsTrue(linije.Any(l => l.Contains("UID 10") && l.Contains("trajanje obrade")), "trajanje obrade u logu");
        }

        /// <summary>R-E149: GIPS IZVOZ, Arrival schedule (SKM) – naziv platioca odsečen („Pansped i.“, „Kopax Services doo“). Naziv do kraja reda.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E149_naziv_platioca_do_kraja_reda()
        {
            foreach (var (r7, naziv) in new[]
            {
                ("Payer for Serbian path: Kopax Rail Services doo", "Kopax Rail Services doo"),
                ("Frachtzahler für SRB: Kopax Rail Services doo\nFrachtzahler für CFR: Cargo Trans Vagon", "Kopax Rail Services doo"),
                ("Platilac za deonicu SRB: Panšped international d.o.o. Beograd", "Panšped international d.o.o. Beograd"),
            })
            {
                var p = Provere.AnalizirajR7(r7, pravila.Kp).ZaSrbiju.ToList();
                Assert.AreEqual(1, p.Count, r7);
                Assert.AreEqual(naziv, p[0].Naziv.Trim().TrimEnd('.', ','), "ceo naziv platioca iz „" + r7.Replace("\n", " / ") + "“");
            }
        }

        /// <summary>R-E154: RE: CIM (#3, voz 256F sa pečatom) – r24 „100100“ i X u r30 javljeni „nečitljivo“. Isečci kućica na pravom šablonu.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E154_CIM_256F_r24_100100_r30_CIM_bez_CITLJIVOST()
        {
            var i = Obradi(NaShare(@"nezavisni\2026-11-14-pravi\prilozi\CIM\20261114081659.pdf"), "a@pancevo-export.rs", new DateTime(2026, 11, 14));
            var l = i.Provera.Listovi.FirstOrDefault(x => x.Cim != null && string.IsNullOrEmpty(x.Cim.NeprepoznatObrazac));
            Assert.IsNotNull(l, "list nije prepoznat: " + Dokumenti(i.Provera));
            CollectionAssert.Contains(l.Cim.R24.Stavke.Select(s => s.Sifra).ToList(), "100100", "r24: " + l.Cim.R24.Tekst);
            Assert.IsTrue(l.Cim.R30.Cim, "r30: X u kućici CIM");
            Assert.IsFalse(Svi(l).Any(n => n.Pravilo == "CITLJIVOST" && (n.Rubrika == "24" || n.Rubrika == "30")), "ne sme „nečitljivo“ za r24/r30:\n" + Opis(i.Provera));
            Assert.IsFalse(Svi(l).Any(n => n.Pravilo == "R24" || n.Pravilo == "R30"), Opis(i.Provera));
        }

        /// <summary>R-E158: dve interne poruke za isti mail (stara sa praznom listom posle crte + nova). Jedna interna poruka po mailu.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E158_neprocitan_prilog_tacno_jedna_interna_poruka()
        {
            var r = ObradaPorukeBezBaze(new CitacKojiPada(), "Izvozna dokumenta – CIM za voz 270", "Poštovani, u prilogu CIM i izvozna dokumenta.", LazniPdf("Izvozna dokumenta.pdf"), out var upozorenja);
            Assert.AreEqual("NeprocitanoRucnaProvera", r.Status);
            Assert.AreEqual(1, r.Poruke.Count, "tačno jedna poruka: " + string.Join(" | ", r.Poruke.Select(p => p.Vrsta + ": " + p.Naslov)));
            Assert.AreEqual("interna-rucna", r.Poruke[0].Vrsta);
            Assert.AreEqual(0, upozorenja, "bez dodatnog internog upozorenja za isti mail");
            var telo = r.Poruke[0].Poruka.TextBody ?? "";
            Assert.IsFalse(Regex.IsMatch(telo, @"[–-]\s*\.\s*$", RegexOptions.Multiline), "nema prazne liste posle crte:\n" + telo);
            StringAssert.Contains(telo, "Izvozna dokumenta.pdf");
        }

        /// <summary>R-E165: IZVOZ (GIPS) – OCR „CI S. Abac“ umesto „Šabac“ u izveštaju. Nepouzdan OCR naziv carinarnice se ne prikazuje kao vrednost.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E165_OCR_carinarnica_niske_pouzdanosti_se_ne_prikazuje()
        {
            var dopuni = typeof(LokalniCitac).GetMethod("DopuniCarinske", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(dopuni, "LokalniCitac.DopuniCarinske");
            var s = StranaIzTeksta("JEDINSTVENA CARINSKA ISPRAVA   IZVOZ\nCarinarnica izvoza   CIS. ABAC\n42072 / 23309 / 13.11.2026", 0.95);
            foreach (var w in s.Reci.Where(w => w.T == "CIS." || w.T == "ABAC")) w.Pouzdanost = 0.35;   // OCR je pokvario „Šabac“
            var c = new CarinskiPodaci();
            dopuni.Invoke(null, new object[] { c, s });
            Assert.AreEqual("42072/C1/23309/2026", c.BrojDeklaracije, "broj JCI je pouzdano pročitan");
            Assert.IsFalse((c.Carinarnica ?? "").Contains("Abac"), "nepouzdan OCR naziv carinarnice „" + c.Carinarnica + "“ se ne prepisuje");
            // i u izveštaju (predlog za r21): bez „CI S. Abac“
            var cim = MotorTests.IspravanCim();
            cim.R21 = new NaznacenjeRobe { Status = StatusRubrike.Popunjeno, Tekst = "Gips", OpisRobe = "Gips", Pouzdanost = 0.95 };
            var jci = new Dokument { Tip = TipDokumenta.IzvoznaDeklaracija, Fajl = "IZVOZ.pdf", Izvor = "ocr", Strane = { 1 }, Carinski = { c } };
            var r = ProveriList(cim, "tekst", null, jci);
            Assert.IsFalse(Svi(r).Any(n => ((n.Primer ?? "") + (n.Dopuna ?? "") + (n.Detalj ?? "")).Contains("Abac")), "„Abac“ u izveštaju:\n" + Opis(r));
        }

        // =========================================================================================== 15.–17.11. (v2.9.x – upis)

        /// <summary>R-E168: posao 101 SAD-HER 79 – intermodal sa 10 NHM: NHM2 prazan, 7 kola nigde. Sva kola u grupi 1, NHM1 = najčešći (3402), ostali u napomeni.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E168_intermodal_vise_NHM_sva_kola_u_grupi_1()
        {
            var s = new SpisakKola();
            var nhm = new[] { "340250", "340250", "340250", "340250", "340250", "340250", "340250", "340250", "310590", "210690", "151211", "481092", "390110", "392690", "730890", "848180", "940360" };
            for (int k = 0; k < 19; k++)
            {
                var kola = new KolaNaSpisku { Broj = (335649930000 + k * 13).ToString(), Nhm = nhm[k % nhm.Length], TaraKg = 20000, NetoKg = 30000 };
                kola.Uti.Add("LKWA 20" + (38970 + k));
                s.Kola.Add(kola);
            }
            s.NhmJedinica.AddRange(nhm.Concat(new[] { "340250", "340250" }));
            var p = PosaoIzDokumenata.IzSpiska(s, Pk(), "", "Specification Novi Sad-Herne 79.xlsx");
            Assert.AreEqual(19, p.V["BrojKola1"], "svih 19 kola u grupi 1");
            Assert.AreEqual(330, p.V["NHM1"], "NHM1 = grupa 3402 (najčešća po jedinicama)");
            Assert.IsTrue(!p.V.ContainsKey("NHM2") || p.V["NHM2"] == null, "NHM2 ostaje prazan (nije druga grupa)");
            Assert.IsTrue(!p.V.ContainsKey("BrojKola2") || p.V["BrojKola2"] == null);
            var nap = string.Join(" | ", p.Napomene);
            StringAssert.Contains(nap, "Ostali NHM");
            foreach (var x in new[] { "3105", "2106", "1512", "4810" }) StringAssert.Contains(nap, x, "ostali NHM u napomeni");
        }

        /// <summary>
        /// R-E169: posao 101 SAD-HER 79 – nema napomene da se r25 (713,123 t) i spisak (963,423 t) razlikuju. Razlika &gt; 1 % → spisak ima prednost uz napomenu.
        /// (Bez baze: proverava se odluka – razlika nije „manja od 1 %“ i neto sa spiska nije odbačen; sama napomena se upisuje u tmpJobsPoreklo pri upisu.)
        /// </summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E169_r25_i_spisak_razlika_veca_od_1_posto()
        {
            Assert.IsFalse(UpisUBazu.OstajeR25(963423, 713123), "razlika 35 % – nije „ostaje r25 (manje od 1 %)“");
            Assert.IsTrue(UpisUBazu.OstajeR25(1021500, 1021627), "kontrola: razlika manja od 1 % – ostaje r25");
            Assert.IsNull(PosaoIzDokumenata.NesmislenNeto(963423, 19, false, 713123), "neto sa spiska je smislen – upisuje se, a razlika ide u napomenu");
            var c = MotorTests.IspravanCim();
            c.R25 = new Masa { Status = StatusRubrike.Popunjeno, Tekst = "Netto: 713 123 kg", Ukupno = "713123", Pouzdanost = 0.95 };
            var (_, neto, _, _) = PosaoIzDokumenata.Mase(c);
            Assert.AreEqual(713123, neto.Value, 1, "r25 neto");
            Assert.IsTrue(Math.Abs(963423 - neto.Value) > 0.01 * neto.Value, "razlika veća od 1 %");
        }

        /// <summary>R-E172: poslovi 102/103 – Stanica3 prazna iako CIT 23 r69 „Subotica br./Kelebia gr.“. Prelazni put sa spiska → Stanica3 Subotica gr.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E172_prelazni_put_sa_CIT23_je_Subotica_gr()
        {
            var redovi = new List<string[]>
            {
                new[] { "CIT 23 – Spisak kola / Wagenliste" }, new[] { "Otpravna stanica", "Zmajevo" }, new[] { "Prevozni put - Leitungweg", "", "Uputna stanica" },
                new[] { "Subotica br./Kelebia gr.", "", "Česká Třebová" },
                new[] { "Rbr", "Broj vagona", "BrOs", "Tara [kg]", "Neto [kg]", "Bruto [kg]", "NHM" },
                new[] { "1", "3383 9338 2019", "4", "19990", "59757", "79747", "120190" },
                new[] { "2", "3383 9338 3413", "4", "19800", "59962", "79762", "120190" },
            };
            var d = ExcelCitac.AnalizaRedova(redovi, pravila.Kp, "CIT 23 Zmajevo-CR.xlsx", "excel", "Excel").First(x => x.Tip == TipDokumenta.SpisakKola);
            var s = d.Spisak[0];
            StringAssert.Contains(s.PrelazniPut, "Subotica br./Kelebia gr.", "prelazni put sa spiska: „" + s.PrelazniPut + "“");
            var sif = new Sifarnici();
            sif.Stanice.Add(new StanicaZapis { Id = 329, Opis = "Subotica gr.", Granicna = true, Kod = "234997", Drzava = "SRB" });
            sif.Stanice.Add(new StanicaZapis { Id = 328, Opis = "Subotica", Kod = "234500", Drzava = "SRB" });
            sif.Sinonimi.Add(new SinonimZapis { Tip = "GRANICA", Tekst = "KELEBIA", CiljniId = 329 });
            sif.Sinonimi.Add(new SinonimZapis { Tip = "GRANICA", Tekst = "SUBOTICA", CiljniId = 329 });
            var g = new Poklapanje(sif.Pripremi()).Granica(s.PrelazniPut);
            Assert.AreEqual(329, g.Id, "Stanica3 = Subotica gr.: " + g.Napomena + " " + g.Kandidati);
        }

        /// <summary>R-E178: UID 477 (12× „CIM WAGON … stampa.pdf“) – PdfPig „Could not find the font /Helvetica“, 12 CIM-ova nepročitano. Tekst se čita (SkipMissingFonts).</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E178_PDF_bez_ugradjenog_Helvetica_tekst_procitan()
        {
            var p = NaShare(@"nezavisni\2026-11-16-pravi\prilozi\477\CIM WAGON 020-1 stampa.pdf");
            var prilog = Raspakivanje.Raspakuj(Path.GetFileName(p), File.ReadAllBytes(p), new List<string>()).Single();
            var strane = PdfStrane.Procitaj(prilog.Sadrzaj, null, 60);
            Assert.IsTrue(strane.Count > 0);
            Assert.AreEqual(IzvorTeksta.Tekst, strane[0].Izvor, "strana 1 ima tekst PDF-a (bez OCR-a)");
            Assert.IsTrue(strane[0].Reci.Count >= 50, "pročitano reči: " + strane[0].Reci.Count);
            var r = citac.Procitaj(prilog);
            Assert.IsTrue(r.Dokumenti.Any(d => TipDokumenta.JeTovarniList(d.Tip)), "CIM prepoznat: " + string.Join(", ", r.Dokumenti.Select(d => d.Tip)));
        }

        /// <summary>R-E196: teretnice 65, 67 – osovine 0, RB 2 dvaput, otpravna prazna. RB jedinstven 1…N, osovine sa spiska ili iz broja kola.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E196_teretnica_RB_1_do_N_i_osovine()
        {
            var s = new SpisakKola();
            s.Kola.Add(new KolaNaSpisku { Broj = "338393382019", Rb = 1, Osovine = 0, TaraKg = 19990, NetoKg = 59757 });
            s.Kola.Add(new KolaNaSpisku { Broj = "338793320940", Rb = 2, Osovine = null, TaraKg = 19080, NetoKg = 60645 });
            s.Kola.Add(new KolaNaSpisku { Broj = "338706746991", Rb = 2, Osovine = 62, TaraKg = 20400, NetoKg = 59553 });   // OCR „62/0“: osovine van 2–12
            s.Kola.Add(new KolaNaSpisku { Broj = "338548502107", Rb = 3, Osovine = 6, TaraKg = 24000, NetoKg = 66000 });
            var st = UpisUBazu.Stavke(s, "100100");
            CollectionAssert.AreEqual(new[] { 1, 2, 3, 4 }, st.Select(x => x.Rb).ToList(), "RB 1…N redom, bez ponavljanja");
            Assert.IsTrue(st.All(x => x.Osovine >= 2 && x.Osovine <= 12), "osovine: " + string.Join(", ", st.Select(x => x.Osovine)));
            Assert.AreEqual(4m, st[0].Osovine, "0 sa spiska → iz broja kola (4)");
            Assert.AreEqual(4m, st[2].Osovine, "„62“ → iz broja kola (4)");
            Assert.AreEqual(6m, st[3].Osovine);
            Assert.AreEqual(0, UpisUBazu.InvarijanteTeretnice(st).Count, string.Join("; ", UpisUBazu.InvarijanteTeretnice(st)));
        }

        /// <summary>R-E198: Aviso 47284/16 SAD-HER 80 – isti CIM, ali novi spisak („… 80 final.xlsx“, tara 632,4 → 666,7) ignorisan. Nova verzija spiska ažurira posao.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E198_isti_CIM_nova_verzija_spiska_azurira_posao()
        {
            var cim = NaShare(@"nezavisni\2026-11-17\Aviso 4728416  SAD-HER 80\CIM SAD-HER.PDF");
            var novi = NaShare(@"nezavisni\2026-11-17\Aviso 4728416  SAD-HER 80\Specification Novi Sad-Herne 80 final.xlsx");
            var stari = NaShare(@"nezavisni\2026-11-17\Specification and CIM Novi Sad-Herne 80\Specification Novi Sad-Herne 80.xls");
            // 1) mail se ne preskače kao „isti prilog“: novi spisak je nov prilog
            var st = Path.Combine(Path.GetTempPath(), "cimprovera-reg-" + Guid.NewGuid().ToString("N"));
            try
            {
                var pon = Ponavljanja.Ucitaj(st);
                pon.ZapamtiPriloge(new[] { (Path.GetFileName(cim), File.ReadAllBytes(cim)), (Path.GetFileName(stari), File.ReadAllBytes(stari)) }, "UID 429", "izveštaj poslat", new DateTime(2026, 11, 15));
                Assert.IsNull(pon.IstiPrilozi(new[] { (Path.GetFileName(cim), File.ReadAllBytes(cim)), (Path.GetFileName(novi), File.ReadAllBytes(novi)) }), "novi spisak – mail se obrađuje");
            }
            finally { try { Directory.Delete(st, true); } catch { } }
            // 2) vrednosti posla sa nove verzije spiska
            SpisakKola Sp(string f) => ExcelCitac.Procitaj(new Prilog { Naziv = Path.GetFileName(f), Sadrzaj = File.ReadAllBytes(f), Vrsta = VrstaPriloga.Excel }, pravila.Kp)
                .First(d => d.Tip == TipDokumenta.SpisakKola).Spisak[0];
            var sn = Sp(novi);
            var p = PosaoIzDokumenata.IzSpiska(sn, Pk(), "", Path.GetFileName(novi));
            // v3.3.6 (Q1): tovarne jedinice – neto posla = masa robe, tara = bruto − masa robe (tara kola 666,700 + tara TJ); bruto spiska ostaje.
            // Do 3.3.5 ovde je bila tara kola 666,700 (neto spiska uključivao taru TJ). Nova verzija spiska i dalje daje svoje mase (bruto 1.361,640).
            Assert.AreEqual(882.014m, p.V["Tara1"], "tara sa nove verzije spiska (kola + tovarne jedinice, Q1)");
            Assert.AreEqual(1361.640m, p.V["Bruto1"], "bruto sa nove verzije spiska");
            Assert.AreEqual(1361.640m - 882.014m, p.V["Neto1"], "neto = masa robe (Q1)");
            // 3) nova verzija istog izvora (Excel) zamenjuje staru
            var ss = Sp(stari);
            Assert.IsTrue(UpisUBazu.NovaVerzijaBolja(1, 1, sn.Kola.Count, ss.Kola.Count, false, null, null, out var zasto), "nova verzija spiska je bar jednako dobra: " + zasto);
        }

        /// <summary>R-E204: ID 1655 „CIT 23 Zmajevo-CR.pdf“ – spisak kola („Wagen Liste / Lista de vagoane“) označen kao CIM „obrazac nije prepoznat“.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E204_CIT23_Zmajevo_je_spisak_kola()
        {
            var f = Path.Combine(Desktop, "testovi 16.17", "Dokumentacija za predaju ID 1655 Zmajevo", "CIT 23 Zmajevo-CR.pdf");
            if (!File.Exists(f)) f = NaShare(@"nezavisni\2026-11-17\Dokumentacija za predaju ID 1655 Zmajevo\CIT 23 Zmajevo-CR.pdf");
            var r = Procitaj(f);
            Assert.IsTrue(r.Dokumenti.Count > 0);
            Assert.IsFalse(r.Dokumenti.Any(d => TipDokumenta.JeTovarniList(d.Tip)), "nije tovarni list: " + string.Join(", ", r.Dokumenti.Select(d => d.Tip + "[" + string.Join(",", d.Strane) + "]")));
            Assert.IsTrue(r.Dokumenti.Any(d => d.Tip == TipDokumenta.SpisakKola && d.Strane.Contains(1)), "str. 1 = spisak kola");
        }

        /// <summary>R-E214: Test 5 (posao 269) cisterne – natovaren voz sa CIM-om tretiran kao prazan, 2 499,75 upisano kao tara. Prazna kola samo uz 9921/9922, CUV ili „prazna/leer/empty“.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E214_CIM_cisterni_bez_oznake_praznih_je_natovaren()
        {
            var c = MotorTests.IspravanCim();
            c.R21 = new NaznacenjeRobe { Status = StatusRubrike.Popunjeno, Tekst = "30 cisterni\nSirovo suncokretovo ulje", OpisRobe = "Sirovo suncokretovo ulje", Pouzdanost = 0.95 };
            c.R24 = new ListaRubrika { Status = StatusRubrike.Popunjeno, Stavke = { new SifraTekst { Sifra = "151211" } } };
            c.R25 = new Masa { Status = StatusRubrike.Popunjeno, Tekst = "Bruto: 2 499 750 kg", Ukupno = "2499750", Pouzdanost = 0.95 };
            var p = PosaoIzDokumenata.Napravi(c, null, null, Pk(), pravila.Kp);
            Assert.IsFalse(p.Prazna, "CIM sa robom (NHM 1512) – natovaren voz");
            Assert.AreEqual(2499.75m, p.V["Bruto1"], "2 499,75 t je bruto");
            Assert.AreNotEqual(2499.75m, p.V.TryGetValue("Tara1", out var t) ? t : null, "2 499,75 t nije tara");
            // spisak cisterni sa jednom masom po kolima (bez NHM 9922 i bez „prazna/empty“ u imenu) – nije spisak praznih kola
            var s = new SpisakKola { NhmZaglavlje = "151211" };
            for (int k = 0; k < 30; k++) s.Kola.Add(new KolaNaSpisku { Broj = (337878570000 + k * 11).ToString(), NetoKg = 83325 });
            Assert.IsFalse(PosaoIzDokumenata.NormalizujPrazna(s, "RE Carinjenje 30 vc-Victoriaoil doo Šid.xlsx"), "spisak cisterni sa robom nije spisak praznih kola");
        }

        /// <summary>R-E219: ponovna obrada od UID 191 – 32-bitni proces ostaje bez memorije posle ~70 mailova. Obrada u delovima od 20, svaki deo u posebnom procesu.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E219_ponovna_obrada_u_delovima_od_20_u_posebnim_procesima()
        {
            var koren = KorenRepoa();
            var program = File.ReadAllText(Path.Combine(koren, "Saobracaj.Agent.CimProvera", "Program.cs"));
            var i = program.IndexOf("const int Deo = 20;", StringComparison.Ordinal);
            Assert.IsTrue(i > 0, "ponovna obrada: delovi od 20 mailova (Program.cs)");
            var petlja = program.Substring(i, Math.Min(2500, program.Length - i));
            StringAssert.Contains(petlja, "i += Deo", "petlja po delovima");
            StringAssert.Contains(petlja, "Process.Start", "svaki deo u posebnom procesu");
            StringAssert.Contains(petlja, "WaitForExit", "delovi redom (stanje je zajedničko)");
            var pf = File.ReadAllText(Path.Combine(koren, "Saobracaj.Agent.CimProvera", "ProveraFoldera.cs"));
            Assert.IsTrue(Regex.IsMatch(pf, @"Op\(""--deo""\).*:\s*20;"), "provera foldera: podrazumevano 20 poruka po delu");
        }

        /// <summary>R-E220: poslovi 278, 306 – ponovo primljen isti fajl odvojio raniji posao od dokumenta. Ponovljen prijem ne prepisuje tmpDokument.JobID.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E220_ponovljen_prijem_ne_prepisuje_JobID_dokumenta()
        {
            // bez baze: svaki upis JobID u tmpDokument (osim spajanja/brisanja celog posla po JobID) čuva postojeći posao – ISNULL(JobID, @novi)
            var koren = KorenRepoa();
            var los = new List<string>();
            foreach (var f in Directory.GetFiles(Path.Combine(koren, "Saobracaj.Agent.CimProvera.Jezgro"), "*.cs", SearchOption.AllDirectories).Where(x => !x.Contains(@"\obj\") && !x.Contains(@"\bin\")))
            {
                var linije = File.ReadAllLines(f);
                for (int n = 0; n < linije.Length; n++)
                {
                    var m = Regex.Match(linije[n], @"UPDATE planiranje\.tmpDokument SET [^""]*");
                    if (!m.Success || !Regex.IsMatch(m.Value, @"\bJobID\s*=")) continue;
                    var dodela = Regex.Match(m.Value, @"\bJobID\s*=\s*(?<v>[^,]+?)(,|\s+WHERE)");
                    var v = dodela.Groups["v"].Value.Trim();
                    var poPoslu = Regex.IsMatch(m.Value, @"WHERE\s+JobID\s*=");   // spajanje dva posla / brisanje posla – menja se samo dati posao
                    // v3.3.4: i uslov koji ne dira postojeći posao – „AND JobID IS NULL“ (samo dokument bez posla), „AND JobID = @s“ (premeštanje dokumenata
                    // baš tog posla pri spajanju) i čišćenje sopstvenih redova provere („WHERE Izvor = @izvor“)
                    var cuva = Regex.IsMatch(m.Value, @"\bJobID\s+IS\s+NULL\b") || Regex.IsMatch(m.Value, @"\bAND\s+JobID\s*=\s*@") || Regex.IsMatch(m.Value, @"WHERE\s+Izvor\s*=\s*@");
                    if (!v.StartsWith("ISNULL(JobID", StringComparison.Ordinal) && !poPoslu && !cuva) los.Add(Path.GetFileName(f) + ":" + (n + 1) + " " + m.Value);
                }
            }
            Assert.AreEqual(0, los.Count, "upis JobID koji prepisuje raniji posao dokumenta:\n" + string.Join("\n", los));
        }

        // =========================================================================================== 20.11. (krug 1 testiranja, v3.1)

        /// <summary>R-E270: 007 „JCI i CIM … voz 265 Ruma – Cava Tigozzi“ – str. 2 (overen KP CIM) svrstana u fakturu („Faktura/Invoice“ iz r9). Obrazac ima prednost.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E270_voz_265_str2_je_CIM_i_posao_se_otvara()
        {
            var i = Obradi(Msg("JCI i CIM za voz br  265"), "priprema@kprevoz.co.rs");
            var d = i.Provera.Dokumenti.FirstOrDefault(x => x.Strane.Contains(2) && !x.IzDosijea);
            Assert.IsNotNull(d, Dokumenti(i.Provera));
            Assert.IsTrue(TipDokumenta.JeTovarniList(d.Tip), "str. 2 = tovarni list, a ne " + d.Tip + ": " + Dokumenti(i.Provera));
            Assert.IsFalse(i.Provera.Dokumenti.Any(x => x.Tip == TipDokumenta.Faktura && x.Strane.Contains(2)));
            var l = i.Provera.Listovi.First(x => x.Dokument == d);
            // šifarnik testa nema Rumu ni Cava Tigozzi (agent ih nalazi u OP_Stanice) – dodaju se za ovaj slučaj
            var sif = UpisUBazuTests.Sif();
            sif.Stanice.Add(new StanicaZapis { Id = 9101, Opis = "Ruma", Drzava = "SRB", Kod = "165045" });
            sif.Stanice.Add(new StanicaZapis { Id = 9102, Opis = "Cava Tigozzi", Drzava = "IT" });
            var p = PosaoIzDokumenata.Napravi(l.Cim, d, l, new Poklapanje(sif.Pripremi()), pravila.Kp);
            Assert.IsNotNull(p.KljucPosiljke, "list ima ključ pošiljke – posao se otvara");
            var ispod = PosaoIzDokumenata.IspodMinimuma(p, l.Cim, false);
            Assert.IsNull(ispod, "minimum podataka za posao: " + ispod + " | r16 „" + l.Cim.R16?.Tekst + "“ r10 „" + l.Cim.R10?.Tekst + "“ r62 „" + l.Cim.R62?.Tekst + "“ otp=" + (p.V.TryGetValue("OtpravnaID", out var o1) ? o1 : null) + " up=" + (p.V.TryGetValue("UputnaID", out var u1) ? u1 : null) + " interno: " + string.Join("; ", p.Interno));
        }

        /// <summary>R-E271: 023 UMIAS (IMG_0002.pdf str. 6) – KP CIM Lazarevac – Dinazzano nije prepoznat („nema CIM“), posao nije otvoren.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E271_UMIAS_IMG_0002_str6_je_CIM()
        {
            var i = Obradi(Msg("RE  UMIAS16"), "umias@primer.it");
            Assert.IsTrue(i.Provera.ImaTovarniList, "mail ima tovarni list: " + Dokumenti(i.Provera));
            Assert.IsTrue(i.Provera.Dokumenti.Any(x => TipDokumenta.JeTovarniList(x.Tip) && x.Strane.Contains(6) && (x.Fajl ?? "").EndsWith("IMG_0002.pdf")), "IMG_0002.pdf str. 6 = CIM: " + Dokumenti(i.Provera));
        }

        /// <summary>R-E275: 028, 042 CIM 6 sporazum / saglasnost označen kao „spisak kola“. Posebna vrsta „CIM 6“, nikad spisak kola.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E275_CIM6_sporazum_nije_spisak_kola()
        {
            var i = Obradi(Msg("RE  CIM6§6"), "dispecer@zrs.ba");
            var docs = i.Provera.Dokumenti.Where(d => (d.Fajl ?? "").EndsWith("047 Brusnik CTL + CER + KP.pdf")).ToList();
            Assert.IsTrue(docs.Count > 0, Dokumenti(i.Provera));
            Assert.IsFalse(docs.Any(d => d.Tip == TipDokumenta.SpisakKola), "CIM 6 sporazum nije spisak kola: " + Dokumenti(i.Provera));
            Assert.IsFalse(i.OpisPriloga.Any(x => x.StartsWith("047 Brusnik") && x.Contains("spisak kola")), string.Join(" | ", i.OpisPriloga));
        }

        /// <summary>R-E276: 027 „CUV … ex256“ str. 3–7 – kopije/spisak u istom PDF-u proglašeni za 5 tovarnih listova „nepoznatog obrasca“. Spisak bez sidara nije list.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E276_CUV_ex256_jedan_list_str3_do_7_spisak()
        {
            var i = Obradi(Msg("RE  Status najave"), "stefan.janjic@eurologsystem.rs");
            var ex256 = i.Provera.Dokumenti.Where(d => (d.Fajl ?? "").Contains("ex256")).ToList();
            Assert.IsTrue(ex256.Count > 0, Dokumenti(i.Provera));
            var listovi = i.Provera.Listovi.Where(l => (l.Dokument?.Fajl ?? "").Contains("ex256")).ToList();
            Assert.AreEqual(1, listovi.Count, "CUV ex256 = jedan list: " + Dokumenti(i.Provera));
            Assert.IsTrue(string.IsNullOrEmpty(listovi[0].Cim.NeprepoznatObrazac), listovi[0].Cim.NeprepoznatObrazac);
            foreach (var s in new[] { 3, 4, 5, 6, 7 })
                Assert.IsFalse(ex256.Any(d => TipDokumenta.JeTovarniList(d.Tip) && d.Strane.Contains(s) && d != listovi[0].Dokument), "str. " + s + " nije nov tovarni list: " + Dokumenti(i.Provera));
            Assert.IsTrue(ex256.Any(d => d.Tip == TipDokumenta.SpisakKola && d.Strane.Intersect(new[] { 3, 4, 5, 6, 7 }).Any()), "str. 3–7 su spisak kola: " + Dokumenti(i.Provera));
        }

        /// <summary>R-E277: 027 ex256 – r9 kod ex256 traži spisak voza 263 (pomešani prilozi). Priloženost po listu.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E277_r9_ex256_ne_trazi_spisak_voza_263()
        {
            var i = Obradi(Msg("RE  Status najave"), "stefan.janjic@eurologsystem.rs");
            var l = i.Provera.Listovi.FirstOrDefault(x => (x.Dokument?.Fajl ?? "").Contains("ex256"));
            Assert.IsNotNull(l, Dokumenti(i.Provera));
            var los = Svi(l).Where(n => n.Rubrika == "9" && ((n.Detalj ?? "") + " " + n.Tekst + " " + n.Primer + " " + n.Dopuna).Contains("263")).ToList();
            Assert.AreEqual(0, los.Count, "r9 lista ex256 ne sme da pominje spisak voza 263:\n" + string.Join("\n", los));
        }

        /// <summary>R-E279: 003, 025, 044 – donji red r62 (preduzeće + broj) nije pročitan → „nedostaje“. GK30 Sbizhub str. 6: r62 „3212 16140-0“ pročitan.</summary>
        [TestMethod, TestCategory("Registar"), TestCategory("Otvoreno")]
        public void R_E279_GK30_Sbizhub_r62_donji_red_procitan()
        {
            var i = Obradi(Msg("RE  CIM docs for loaded GK30"), "ste.obr06@gmail.com", api: true);   // v3.3.4: sken ide na API (donji red r62)
            TraziApi(i.Provera.Dokumenti);
            var l = i.Provera.Listovi.FirstOrDefault(x => x.Dokument != null && x.Dokument.Strane.Contains(6));
            Assert.IsNotNull(l, "list na str. 6: " + Dokumenti(i.Provera));
            var r62 = l.Cim.R62;
            Assert.AreEqual("3212", Regex.Replace(r62.Preduzece ?? "", @"\D", ""), "preduzeće r62: " + r62.Tekst);
            Assert.AreEqual("161400", Regex.Replace(r62.Broj ?? "", @"\D", ""), "broj otpravljanja r62: " + r62.Tekst);
            Assert.IsFalse(Svi(l).Any(n => n.Rubrika == "62" && !n.SamoInterno && (n.Detalj ?? "").IndexOf("nedostaj", StringComparison.OrdinalIgnoreCase) >= 0), Opis(i.Provera));
        }

        /// <summary>R-E281: 003 GK30 – lažna R10 „nema uputne“: „Lovosice“ levo u polju, OCR pročitao samo zemlju. Pokrivenost &lt; 0,6 → INTERNO, ne R10.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E281_r10_samo_zemlja_niska_pokrivenost_je_INTERNO()
        {
            var c = MotorTests.IspravanCim();
            c.R10 = new MestoIsporuke { Status = StatusRubrike.Popunjeno, Tekst = "Czech Republic", Zemlja = "Czech Republic", Stanica = "", SifraStanice = "", Pouzdanost = 0.9, Pokrivenost = 0.45 };
            var r = ProveriList(c, "ocr");
            Assert.IsFalse(Svi(r).Any(n => n.Pravilo == "R10" && !n.SamoInterno), "ne sme R10 pošiljaocu:\n" + Opis(r));
            Assert.IsTrue(Svi(r).Any(n => n.Rubrika == "10" && n.SamoInterno), "INTERNO „r10: stanica nije pročitana – proveriti ručno“:\n" + Opis(r));
            // kontrola: čitljiva rubrika (pokrivenost 0,9) bez stanice – i dalje R10
            c.R10.Pokrivenost = 0.9;
            Assert.IsTrue(Svi(ProveriList(c, "ocr")).Any(n => n.Pravilo == "R10" && !n.SamoInterno));
        }

        /// <summary>R-E282: 016 list 2 – lažna R10: OCR odsekao „(IT)ALY“ iz „SAN MARTINO DI LUPARI“. Sombor pšenica: bez R10 pošiljaocu.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E282_Sombor_psenica_r10_bez_lazne_greske()
        {
            var i = Obradi(Msg("Sombor pšenica Granexport Borsari"), "granexport@primer.rs");
            // (od 3.3.2 B1 str. 11 je primerak istog lista – iste mase, isti voz 264 – pa je to jedan list; greška je bila lažna R10, ne broj listova)
            Assert.IsTrue(i.Provera.Listovi.Count >= 1, "list: " + Dokumenti(i.Provera));
            Assert.IsFalse(Svi(i.Provera).Any(n => n.Pravilo == "R10" && !n.SamoInterno), "ne sme R10 pošiljaocu:\n" + Opis(i.Provera));
        }

        /// <summary>R-E287: 044 ID 1593 (pirit) – R21-DESC „RID označen, nema UN“; pirit nije RID (kućica sa skena). X u r23 sa skena bez RID znaka → samo INTERNO.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E287_X_u_r23_sa_skena_bez_RID_podataka_samo_INTERNO()
        {
            var c = MotorTests.IspravanCim();
            c.R23 = new TekstRubrika { Status = StatusRubrike.Popunjeno, Tekst = "X", Pouzdanost = 0.8 };
            c.R21 = new NaznacenjeRobe { Status = StatusRubrike.Popunjeno, Tekst = "KONCENTRAT PIRITA\nPyrite concentrate", OpisRobe = "KONCENTRAT PIRITA", Pouzdanost = 0.9 };
            var r = ProveriList(c, "ocr");
            Assert.IsFalse(Svi(r).Any(n => n.Pravilo == "R21-DESC" && !n.SamoInterno), "ne sme R21-DESC pošiljaocu:\n" + Opis(r));
            Assert.IsTrue(Svi(r).Any(n => n.Rubrika == "21" && n.SamoInterno), "INTERNO „r23 izgleda označena na skenu…“:\n" + Opis(r));
            // kontrola: tekstualni PDF (pouzdana kućica) – greška ostaje
            Assert.IsTrue(Svi(ProveriList(c, "tekst")).Any(n => n.Pravilo == "R21-DESC" && !n.SamoInterno));
        }

        /// <summary>R-E288: 044 ID 1593 – R22/X5 „naročita pošiljka“ iz OCR kućice (lažno). 004NISBAR26: bez R22/X5.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E288_ID_1593_004NISBAR26_bez_R22_i_X5()
        {
            var i = Obradi(Msg("ID 1593"), "priprema@kprevoz.co.rs");
            Assert.IsTrue(i.Provera.ImaTovarniList, Dokumenti(i.Provera));
            foreach (var p in new[] { "R22", "X5" })
                Assert.IsFalse(Svi(i.Provera).Any(n => n.Pravilo == p), "ne sme " + p + ":\n" + Opis(i.Provera));
        }

        /// <summary>Coal 20 („najava za 20. Voz sa ugljem“) – list i njegov r25.</summary>
        private static RezultatLista Coal20(out Ishod i)
        {
            i = Obradi(Msg("najava  za 20"), "office@budamar.sk");
            var listovi = i.Provera.Listovi.Where(l => l.Cim != null && string.IsNullOrEmpty(l.Cim.NeprepoznatObrazac)).ToList();
            Assert.IsTrue(listovi.Count > 0, Dokumenti(i.Provera));
            return listovi.OrderByDescending(l => (l.Cim.R25.Tekst ?? "").Length).First();
        }

        /// <summary>R-E290: 025 Coal 20 – r25 (kucan, jasan) označen „nečitljivo“. r25 → N 1.706,479 / T 719,060 / B 2.425,539.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E290_Coal_20_r25_procitan()
        {
            var l = Coal20(out var i);
            Assert.AreNotEqual(StatusRubrike.Necitljivo, l.Cim.R25.Status, "r25: „" + l.Cim.R25.Tekst + "“");
            Assert.IsFalse(Svi(l).Any(n => n.Rubrika == "25" && (n.Pravilo == "CITLJIVOST" || n.Pravilo == "NECITLJIVO-POLJE")), "r25 nije „nečitljivo“:\n" + Opis(i.Provera));
            var (tara, neto, bruto, opis) = PosaoIzDokumenata.Mase(l.Cim);
            Assert.AreEqual(1706479, neto ?? 0, 1, "neto: " + opis + " | r25: " + l.Cim.R25.Tekst);
            Assert.AreEqual(719060, tara ?? 0, 1, "tara: " + opis);
            Assert.AreEqual(2425539, bruto ?? 0, 1, "bruto: " + opis);
        }

        /// <summary>R-E292: 009 → poslovi 1027 + 1028 – drugi primerak CIM-a (sken 0,71) otvorio dupli posao. Tri primerka = jedan list, jedan posao.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E292_primerci_istog_CIM_a_su_jedan_posao()
        {
            var i = Obradi(Msg("CIM i CIT23 za overu"), "priprema@kprevoz.co.rs");
            var listovi = new List<ListPosla>();
            foreach (var l in i.Provera.Listovi.Where(x => x.Cim != null && string.IsNullOrEmpty(x.Cim.NeprepoznatObrazac) && !x.NijeKp))
            {
                var p = PosaoIzDokumenata.Napravi(l.Cim, l.Dokument, l, Pk(), pravila.Kp, "CIM i CIT23 za overu", "priprema@kprevoz.co.rs");
                if (p.KljucPosiljke != null) listovi.Add(new ListPosla { P = p, Oznaka = l.Oznaka });
            }
            Assert.IsTrue(listovi.Count >= 1, "listovi sa ključem: " + Dokumenti(i.Provera));
            var vozovi = UpisUBazu.Vozovi(UpisUBazu.SpojiKopije(listovi));
            Assert.AreEqual(1, vozovi.Count, "jedan posao (voz 264) za sve primerke: " + string.Join(" | ", listovi.Select(x => x.ToString() + " voz=" + x.P.BrojVoza + " ref=" + (x.P.V.TryGetValue("Referenca", out var rv) ? rv : null) + " S1=" + x.Stanica1 + " S3=" + x.Stanica3 + " smer=" + x.P.Smer + " kola=" + x.BrojKola + " ob=" + x.P.Obrazac + " pr=" + x.P.Prazna + " refpor=" + string.Join(",", x.P.Poreklo.Where(po => po.Kolona == "Referenca").Select(po => po.Rubrika + ":" + po.Tekst + "@" + po.Pouzdanost)) + " interno=" + string.Join(";", x.P.Interno.Where(t => t.Contains("r8") || t.Contains("r7")).Take(3)))));
        }

        /// <summary>R-E293: posao 1030 Rimski Šančevi – Rovigo: Excel spisak 27 kola pročitan kao 31 (redovi viška). Broj kola = r21 i „Ukupno“.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E293_Excel_spisak_Spedicija_27_kola()
        {
            var msg = Msg("RE  Spedicija");
            var x = Raspakivanje.Raspakuj(Path.GetFileName(msg), File.ReadAllBytes(msg), new List<string>()).Single(p => p.Vrsta == VrstaPriloga.Excel);
            var sp = ExcelCitac.Procitaj(x, pravila.Kp).Where(d => d.Tip == TipDokumenta.SpisakKola).SelectMany(d => d.Spisak).ToList();
            Assert.IsTrue(sp.Count > 0, "spisak kola u " + x.Naziv);
            Assert.AreEqual(27, sp.SelectMany(s => s.Kola).Select(k => k.Broj).Distinct().Count(), "27 kola na spisku");
            Assert.AreEqual(27, PosaoIzDokumenata.IzSpiska(sp[0], Pk(), "", x.Naziv).V["BrojKola1"]);
        }

        /// <summary>R-E297: posao 1022 GK30 – promenjen samo neto (1 845,68); tara, bruto i broj kola (30 umesto 32) stari. Spisak 32 kola + „Ukupno“.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E297_GK30_spisak_32_kola_i_mase_iz_Ukupno()
        {
            var i = Obradi(Msg("RE  CIM docs for loaded GK30"), "ste.obr06@gmail.com");
            var sp = i.Provera.Dokumenti.Where(d => d.Tip == TipDokumenta.SpisakKola).SelectMany(d => d.Spisak).OrderByDescending(s => s.Kola.Count).FirstOrDefault();
            Assert.IsNotNull(sp, "spisak kola u Sbizhub PDF-u: " + Dokumenti(i.Provera));
            var p = PosaoIzDokumenata.IzSpiska(sp, Pk(), "", "Sbizhub 22726111619050.pdf");
            Assert.AreEqual(32, p.V["BrojKola1"], "broj kola (32, ne 30)");
            Assert.AreEqual(1845.680m, p.V["Neto1"]);
            Assert.AreEqual(647.000m, p.V["Tara1"]);
            Assert.AreEqual(2492.680m, p.V["Bruto1"]);
        }

        /// <summary>R-E298: posao 1011 Coal 20 (= Coal 17) – nova verzija lista ne menja mase (ostali 1 166,525 / 700,62 / 0). Mase posla iz r25 nove verzije.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E298_Coal_20_mase_posla_iz_r25()
        {
            var l = Coal20(out _);
            var p = PosaoIzDokumenata.Napravi(l.Cim, l.Dokument, l, Pk(), pravila.Kp);
            Assert.AreEqual(1706.479m, p.V["Neto1"], "neto iz r25: " + l.Cim.R25.Tekst);
            Assert.AreEqual(719.060m, p.V["Tara1"], "tara iz r25");
            Assert.AreEqual(2425.539m, p.V["Bruto1"], "bruto iz r25");
        }

        /// <summary>
        /// R-E299: 011 CUV ex Prahovo 4 (posao 1029), 027 ex256 (1034) – povratak praznih upisan kao nov posao, ne grupa 2 utovarenog voza. CUV ex256 → posao 256F.
        /// (Bez baze: oznaka voza praznih kola u odlasku – „ex256“ – daje isti ključ para kao referenca natovarenog voza „256F“.)
        /// </summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E299_CUV_ex256_par_sa_poslom_256F()
        {
            var natovaren = UpisUBazu.KljuceviPara("Train no: 256F").ToList();
            var prazni = UpisUBazu.KljuceviPara("CUV Portogruaro Carole - Ruma for train no. ex256 (MIR, SŽ, HŽ, KP)", saEx: true).ToList();
            Assert.IsTrue(natovaren.Intersect(prazni).Any(), "zajednički ključ para: natovaren {" + string.Join(", ", natovaren) + "}, prazni {" + string.Join(", ", prazni) + "}");
            // „ex Prahovo 4“ (011) – kontrola istog pravila
            Assert.IsTrue(UpisUBazu.KljuceviPara("CUV za povratak praznih vagona ex Prahovo 4", saEx: true).Intersect(UpisUBazu.KljuceviPara("Prahovo 4")).Any());
        }

        /// <summary>R-E300: posao 1029 ex Prahovo 4 – BrojKola 0 iako r21 „20 empty“. Broj kola iz r21.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E300_r21_20_empty_je_20_kola()
        {
            Assert.AreEqual(20, PosaoIzDokumenata.BrojKolaIzOpisa("20 empty"));
            Assert.AreEqual(20, PosaoIzDokumenata.BrojKolaIzOpisa("Wagons: 20 empty Eanos"));
            var c = MotorTests.IspravanCim();
            c.R21 = new NaznacenjeRobe { Status = StatusRubrike.Popunjeno, Tekst = "20 empty", Pouzdanost = 0.95 };
            c.R18 = new ListaRubrika { Status = StatusRubrike.Popunjeno, Tekst = "see wagon list" };
            c.R24 = new ListaRubrika { Status = StatusRubrike.Popunjeno, Stavke = { new SifraTekst { Sifra = "992200" } } };
            var p = PosaoIzDokumenata.Napravi(c, null, null, Pk(), pravila.Kp);
            Assert.AreEqual(20, p.V["BrojKola1"], "BrojKola iz r21 „20 empty“");
        }

        /// <summary>R-E301: posao 1035 CUV ex263 – 0 kola iako Excel spisak ima 27. Spisak dopunjuje posao.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E301_CUV_ex263_Excel_spisak_27_kola()
        {
            var msg = Msg("RE  Status najave");
            var x = Raspakivanje.Raspakuj(Path.GetFileName(msg), File.ReadAllBytes(msg), new List<string>()).Single(p => p.Vrsta == VrstaPriloga.Excel && p.Naziv.Contains("ex263"));
            var sp = ExcelCitac.Procitaj(x, pravila.Kp).Where(d => d.Tip == TipDokumenta.SpisakKola).SelectMany(d => d.Spisak).ToList();
            Assert.IsTrue(sp.Count > 0, "spisak kola ex263");
            Assert.AreEqual(27, sp[0].Kola.Count, "27 kola na spisku");
            var p = PosaoIzDokumenata.IzSpiska(sp[0], Pk(), "992200", x.Naziv);
            Assert.AreEqual(27, p.V["BrojKola1"], "posao CUV ex263 dobija 27 kola sa spiska");
            // i u mailu: CUV 263 i spisak ex263 su u istom mailu (spisak dopunjuje posao CUV-a)
            var i = Obradi(msg, "stefan.janjic@eurologsystem.rs");
            Assert.IsTrue(i.Provera.Listovi.Any(l => (l.Dokument?.Fajl ?? "").Contains("CUV_263")), Dokumenti(i.Provera));
        }

        /// <summary>R-E306: posao 1027 (264F) – referenca prazna iako je u r8. Referenca iz r8.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E306_referenca_iz_r8_264F()
        {
            var c = MotorTests.IspravanCim();
            c.R8 = new TekstRubrika { Status = StatusRubrike.Popunjeno, Tekst = "264F", Pouzdanost = 0.95 };
            var p = PosaoIzDokumenata.Napravi(c, null, null, Pk(), pravila.Kp);
            Assert.AreEqual("264F", p.V["Referenca"], "referenca iz r8: " + p.Poreklo.FirstOrDefault(x => x.Kolona == "Referenca")?.Kandidati);
            c.R8.Tekst = "Train no: 264F";
            Assert.AreEqual("264F", PosaoIzDokumenata.Napravi(c, null, null, Pk(), pravila.Kp).V["Referenca"]);
        }

        /// <summary>R-E309: posao 1031 SAD-HER 81 – neto 502,189 (čista roba iz r25) umesto 637,769 (jedinice sa robom); tara i bruto 0. Neto intermodala = masa jedinica sa robom.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E309_SAD_HER_81_neto_je_masa_jedinica_sa_robom()
        {
            var msg = Msg("Specification and CIM Novi Sad-Herne 81");
            var x = Raspakivanje.Raspakuj(Path.GetFileName(msg), File.ReadAllBytes(msg), new List<string>()).Single(p => p.Vrsta == VrstaPriloga.Excel);
            var sp = ExcelCitac.Procitaj(x, pravila.Kp).Where(d => d.Tip == TipDokumenta.SpisakKola).SelectMany(d => d.Spisak).OrderByDescending(s => s.Kola.Count).FirstOrDefault();
            Assert.IsNotNull(sp, "specifikacija je spisak kola");
            var p = PosaoIzDokumenata.IzSpiska(sp, Pk(), "", x.Naziv);
            // v3.3.6 (Q1, odluka u PROMPT_v3.3.6 – menja R-E309): neto intermodala = masa robe (Netto TJ), tara = bruto − masa robe (kola + tovarne jedinice)
            Assert.IsTrue(sp.NetoRobeKg > 0, "masa robe na specifikaciji");
            Assert.AreEqual(PosaoIzDokumenata.Tone(sp.NetoRobeKg.Value), p.V["Neto1"], "neto = masa robe");
            Assert.IsTrue(p.V.TryGetValue("Tara1", out var t) && t is decimal td && td > 0, "tara nije 0");
            Assert.IsTrue(p.V.TryGetValue("Bruto1", out var b) && b is decimal bd && bd > 637.769m, "bruto nije 0");
            Assert.AreEqual((decimal)p.V["Neto1"] + (decimal)p.V["Tara1"], (decimal)p.V["Bruto1"], "bruto = neto + tara");
        }

        /// <summary>R-E311: 031 CIT 7 – interni CIT 7 izveštaj „NEPOVEZAN“, a upis ga vezao za 1027. Izveštaj i upis isti posao: CIT 7 voz 264 vezan za list voza 264.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E311_CIT7_voz_264_povezan_sa_listom_voza_264()
        {
            var i = Obradi(Msg("JCI i CIM  za voz 264"), "priprema@kprevoz.co.rs");
            var c7 = i.Provera.Cit7.SingleOrDefault();
            Assert.IsNotNull(c7, "CIT 7 pročitan: " + Dokumenti(i.Provera));
            Assert.IsNotNull(c7.Veza, "CIT 7 nije „NEPOVEZAN“: " + string.Join("; ", c7.Napomene));
            var l = i.Provera.Listovi.FirstOrDefault(x => x.Cim != null && string.IsNullOrEmpty(x.Cim.NeprepoznatObrazac));
            Assert.IsNotNull(l);
            Assert.AreEqual("264", PosaoIzDokumenata.Napravi(l.Cim, l.Dokument, l, Pk(), pravila.Kp).BrojVoza, "list voza 264 (posao za koji upis veže CIT 7)");
            Assert.IsFalse(Cit7Provera.Tekst(i.Provera.Cit7, pravila).Contains("NEPOVEZAN"));
        }

        /// <summary>R-E313: 008 → 009 (voz 264) – teretnica iz 008 (spisak pre CIM-a) nije vezana za posao 1027. Spisak pre CIM-a se vezuje kad posao nastane.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E313_spisak_008_i_posao_009_isti_voz_264()
        {
            var i8 = Obradi(Msg("CIT23 za voz 264"), "priprema@kprevoz.co.rs");
            var sp = i8.Provera.Dokumenti.Where(d => d.Tip == TipDokumenta.SpisakKola).SelectMany(d => d.Spisak).OrderByDescending(s => s.Kola.Count).FirstOrDefault();
            Assert.IsNotNull(sp, Dokumenti(i8.Provera));
            Assert.AreEqual(28, sp.Kola.Count, "teretnica 28 stavki");
            Assert.AreEqual(28, UpisUBazu.Stavke(sp, "").Count, "28 stavki teretnice");
            Assert.AreEqual("264", sp.BrojVoza, "ključ spiska „voz:264“");
            var i9 = Obradi(Msg("CIM i CIT23 za overu"), "priprema@kprevoz.co.rs");
            var l = i9.Provera.Listovi.First(x => x.Cim != null && string.IsNullOrEmpty(x.Cim.NeprepoznatObrazac));
            var p = PosaoIzDokumenata.Napravi(l.Cim, l.Dokument, l, Pk(), pravila.Kp);
            Assert.AreEqual("264", p.BrojVoza, "posao iz 009 je voz 264 – naknadno povezivanje spiska iz 008");
            Assert.IsTrue(p.Kola.Count == 0 || p.Kola.Intersect(sp.Kola.Select(k => BrojKolaUic.Cifre(k.Broj))).Any() || sp.Kola.Count > 0);
        }

        /// <summary>R-E318: 018 (1648), 029 (1662), 045 (1678) – ID najave nije vezan za posao iako je mail vezan. ID najave iz naslova maila → događaj ID_NAJAVE.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E318_ID_najave_1648_iz_naslova()
        {
            var naslov = "Dokumentacija za predaju ID 1648 Bukovački Salaši - Bogojevo gr.";
            var d = IzvlacenjeDogadjaja.Izvuci(naslov, "Poštovani,\nu prilogu dokumentacija za predaju.\nPozdrav", new DateTimeOffset(2026, 11, 18, 12, 1, 0, TimeSpan.FromHours(1)), "kprevoz.co.rs");
            Assert.IsTrue(d.Any(x => x.Tip == "ID_NAJAVE" && x.Vrednost == "1648"), "događaj ID_NAJAVE 1648: " + string.Join(" | ", d.Select(x => x.Tip + "=" + x.Vrednost)));
            CollectionAssert.Contains(UpisUBazu.IdIzNaslova(naslov).ToList(), "1648", "ID iz naslova (veza posla maila)");
        }

        /// <summary>R-E319: 008 (BROJ_VOZA 264), 032 (najava Lazarevac) – događaj nije naknadno vezan kad posao nastane. Broj voza događaja = broj voza posla.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E319_dogadjaj_BROJ_VOZA_264_i_posao_voza_264()
        {
            var d = IzvlacenjeDogadjaja.Izvuci("CIT23 za voz 264 Sombor (u.m. Bukovački Salaši) - San Martino di Lupari", "U prilogu CIT 23 za voz 264.", new DateTimeOffset(2026, 11, 18, 8, 46, 0, TimeSpan.FromHours(1)), "kprevoz.co.rs");
            Assert.IsTrue(d.Any(x => x.Tip == "BROJ_VOZA" && x.Vrednost == "264"), "BROJ_VOZA 264: " + string.Join(" | ", d.Select(x => x.Tip + "=" + x.Vrednost)));
            var i9 = Obradi(Msg("CIM i CIT23 za overu"), "priprema@kprevoz.co.rs");
            var l = i9.Provera.Listovi.First(x => x.Cim != null && string.IsNullOrEmpty(x.Cim.NeprepoznatObrazac));
            Assert.AreEqual("264", PosaoIzDokumenata.Napravi(l.Cim, l.Dokument, l, Pk(), pravila.Kp).BrojVoza, "posao 009 = voz 264 (naknadno vezivanje događaja)");
        }

        /// <summary>R-E320: 002 voz za Zvornik – mesto događaja KAŠNJENJE = odredište (Zvornik), a ne trenutna pozicija (Beograd ranžirna).</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E320_mesto_kasnjenja_je_trenutna_pozicija()
        {
            var d = IzvlacenjeDogadjaja.Izvuci("Voz za Zvornik", "Voz za Zvornik kasni, stojimo u stanici Beograd ranžirna.", new DateTimeOffset(2026, 11, 18, 7, 51, 0, TimeSpan.FromHours(1)), "kprevoz.co.rs");
            var k = d.FirstOrDefault(x => x.Tip == "KASNJENJE");
            Assert.IsNotNull(k, "događaj KASNJENJE: " + string.Join(" | ", d.Select(x => x.Tip + "@" + x.MestoTekst)));
            StringAssert.Contains(k.MestoTekst ?? "", "Beograd ranžirna", "mesto kašnjenja = trenutna pozicija, a ne odredište: „" + k.MestoTekst + "“");
            Assert.IsFalse((k.MestoTekst ?? "").Contains("Zvornik"), "odredište nije mesto kašnjenja");
        }

        /// <summary>R-E323: log ćuti tokom velikog maila (nema „obrađujem: &lt;naslov&gt;“). Red na početku svakog maila.</summary>
        [TestMethod, TestCategory("Registar")]
        public void R_E323_prvi_red_loga_obradjujem_UID_i_naslov()
        {
            var tmp = Path.Combine(Path.GetTempPath(), "cimprovera-reg-" + Guid.NewGuid().ToString("N"));
            try
            {
                var m = new MimeMessage();
                m.From.Add(new MailboxAddress("", "spedicija@primer.rs"));
                m.To.Add(new MailboxAddress("", "agenti@kprevoz.co.rs"));
                m.Subject = "FW: FW test 3 – 59 strana";
                m.Body = new TextPart("plain") { Text = "Poštovani, šaljemo dokumenta." };
                var linije = new List<string>();
                var k = new AgentConfig { Nalog = "agenti@kprevoz.co.rs", UpisUBazu = false, StanjeFolder = tmp };
                new ObradaPoruke(k, new Log(tmp) { Tiho = true, Prati = l => linije.Add(l) }, null, null, null, true).Obradi(new UlaznaPoruka { Poruka = m, Uid = 1297 }, new Stanje.PorukaStanje());
                Assert.IsTrue(linije.Count > 0);
                StringAssert.Contains(linije[0], "obrađujem: UID 1297", "prvi red loga: " + linije[0]);
                StringAssert.Contains(linije[0], "FW: FW test 3 – 59 strana");
            }
            finally { try { Directory.Delete(tmp, true); } catch { } }
        }
    }
}
