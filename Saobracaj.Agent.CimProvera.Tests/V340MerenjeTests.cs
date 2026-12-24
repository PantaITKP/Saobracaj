using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>
    /// v3.4.0 (Faza 0, F0.1): komanda --merenje – računanje iz linija loga (prosek, p95, najduži, ERROR/WARN po danu), rezultati.jsonl (M7, M8),
    /// pokazatelji iz baze nad podacima u memoriji (M3, M4, M5, M9), formatiranje MERENJE_*.md i bloka TAČNOST, zaštita „samo čitanje“. Bez baze.
    /// </summary>
    [TestClass]
    public class V340MerenjeTests
    {
        private static readonly DateTime Juce = new DateTime(2026, 12, 15);

        [TestMethod, TestCategory("V340")]
        public void M10_prosek_p95_najduzi_i_ERROR_WARN_po_danu_iz_linija_loga()
        {
            var linije = new List<string>
            {
                "\uFEFF2026-12-14 00:01:01 +01:00 INFO  Program 3.3.12, pravila 3.1.",
                "2026-12-14 00:17:04 +01:00 INFO    UID 1: trajanje obrade 2 s",
                "2026-12-14 01:00:00 +01:00 WARN    UID 2: prilozi nisu pročitani",
                "2026-12-14 01:10:00 +01:00 INFO    UID 2: trajanje obrade 1 min 30 s",
                "2026-12-15 02:00:00 +01:00 ERROR Rad sa sandučetom nije uspeo",
                "   at System.Net.Sockets ... ERROR u steku se ne broji",
                "2026-12-15 02:10:00 +01:00 INFO    UID 3: trajanje obrade 12 min 5 s (duže od 10 min)",
                "2026-12-15 02:20:00 +01:00 INFO    UID 4: trajanje obrade 10 s",
                "2026-12-15 02:30:00 +01:00 INFO    UID 5: trajanje obrade 0 s",
            };
            var (obrade, dani) = Merenje.ParsirajLog(linije);
            Assert.AreEqual(5, obrade.Count);
            CollectionAssert.AreEqual(new[] { 2.0, 90, 725, 10, 0 }, obrade.Select(x => x.Sekundi).ToArray());
            Assert.AreEqual(2, dani.Count);
            Assert.AreEqual(1, dani[0].Warn); Assert.AreEqual(0, dani[0].Error); Assert.AreEqual(2, dani[0].Mailova);
            Assert.AreEqual(1, dani[1].Error, "red steka (bez datuma) se ne broji kao ERROR");

            var m10 = Merenje.IzLoga(obrade, dani, Juce);
            double? Od(string n) => m10.Vrednosti.Single(v => v.Naziv == n).OdPocetka;
            double? Ju(string n) => m10.Vrednosti.Single(v => v.Naziv == n).Juce;
            Assert.AreEqual(5, Od("obrađenih mailova (trajanje u logu)"));
            Assert.AreEqual(3, Ju("obrađenih mailova (trajanje u logu)"));
            Assert.AreEqual(165.4, Od("prosek"));                 // (2 + 90 + 725 + 10 + 0) / 5
            Assert.AreEqual(245.0, Ju("prosek"));                 // (725 + 10 + 0) / 3
            Assert.AreEqual(725, Od("p95")); Assert.AreEqual(725, Od("najduži mail"));
            Assert.AreEqual(1, Od("ERROR")); Assert.AreEqual(1, Ju("ERROR")); Assert.AreEqual(1, Od("WARN")); Assert.AreEqual(0, Ju("WARN"));
            Assert.IsTrue(m10.Primeri.Any(x => x.Contains("UID 3") && x.Contains("725 s")));
        }

        [TestMethod, TestCategory("V340")]
        public void Percentil_najblizi_rang()
        {
            var v = Enumerable.Range(1, 100).Select(x => (double)x).ToList();
            Assert.AreEqual(95, Merenje.Percentil(v, 0.95));
            Assert.AreEqual(100, Merenje.Percentil(v, 1.0));
            Assert.AreEqual(7, Merenje.Percentil(new[] { 7.0 }, 0.95));
            Assert.AreEqual(10, Merenje.Percentil(new[] { 10.0, 1, 5 }, 0.95));
            Assert.AreEqual(0, Merenje.Percentil(new double[0], 0.95));
        }

        private static string Red(long uid, string status, string[] odgovori, JObject klas = null, JObject provera = null)
        {
            var o = new JObject
            {
                ["poruka"] = new JObject { ["folder"] = "INBOX", ["uid"] = uid, ["naslov"] = "mail " + uid },
                ["status"] = status,
                ["odgovor"] = new JArray(odgovori.Select(x => new JObject { ["vrsta"] = x })),
            };
            if (klas != null) o["klasifikacija"] = klas;
            if (provera != null) o["provera"] = provera;
            return o.ToString(Newtonsoft.Json.Formatting.None);
        }

        [TestMethod, TestCategory("V340")]
        public void M7_M8_iz_rezultati_jsonl_poslednji_zapis_po_mailu_i_razlog_rucne_provere()
        {
            var dan1 = new[]
            {
                Red(1, "Greske", new[] { "izvestaj" }),
                Red(2, "Preskoceno", new string[0]),
                "",
                "{ neispravan red",
                Red(3, "NeprocitanoRucnaProvera", new[] { "interna-rucna" }, new JObject { ["nisu_procitani"] = new JArray("a.pdf: str. 1: liči na obrazac CIM/CUV") }),
            };
            var dan2 = new[]
            {
                Red(4, "Greske+RucnaProvera", new[] { "interni" }, new JObject { ["nisu_procitani"] = new JArray(), ["niska_pouzdanost"] = new JArray() },
                    new JObject { ["listovi"] = new JArray(new JObject { ["rucna_provera"] = true }) }),
                Red(5, "NeprocitanoBezCim", new string[0], new JObject { ["nisu_procitani"] = new JArray("x.pdf: 2 str. nije pročitano") }),
                Red(6, "Ispravan", new[] { "azurirano" }),
                Red(1, "Greske", new[] { "izvestaj" }),   // ponovljen zapis istog maila – broji se jednom (poslednji)
            };
            var mailovi = Merenje.ParsirajRezultate("2026-12-14", dan1).Concat(Merenje.ParsirajRezultate("2026-12-15", dan2)).ToList();
            Assert.AreEqual(7, mailovi.Count, "prazan i neispravan red se preskaču");
            var r = Merenje.IzRezultata(mailovi, Juce);
            var m7 = r.Single(x => x.Oznaka == "M7"); var m8 = r.Single(x => x.Oznaka == "M8");
            double? V(MerenjePokazatelj p, string n, bool juce = false) { var v = p.Vrednosti.Single(x => x.Naziv == n); return juce ? v.Juce : v.OdPocetka; }
            Assert.AreEqual(5, V(m7, "mailova (bez sopstvenih)"));
            Assert.AreEqual(1, V(m7, "izveštaj pošiljaocu (vrsta izvestaj)"));
            Assert.AreEqual(1, V(m7, "izveštaj pošiljaocu (vrsta izvestaj)", true), "UID 1 je poslednji put zapisan juče");
            Assert.AreEqual(1, V(m7, "ažurirani izveštaj (vrsta azurirano)"));
            // v3.5.0 (D3.1/M7): meri se iz klasifikatora; zapisi bez klasa (pre 3.5.0) se ne broje, nego se navode posebno
            Assert.AreEqual(0, V(m7, "izveštaj na dokumentu koji nije tovarni list"));
            Assert.AreEqual(1, V(m7, "izveštaj bez podataka klasifikatora (pre 3.5.0)"), "UID 1 (izvestaj); UID 6 (azurirano) je interno – v3.8.2 B1");
            Assert.AreEqual(3, V(m8, "mailova sa ručnom proverom"));
            Assert.AreEqual(2, V(m8, "mailova sa ručnom proverom", true));
            var razlozi = m8.Tabela.ToDictionary(x => x[0], x => x[1]);
            Assert.AreEqual("1", razlozi["obrazac liči na CIM/CUV, a nije pročitan kao list (naslov)"]);
            Assert.AreEqual("1", razlozi["nepročitan prilog"]);
            Assert.AreEqual("1", razlozi["sken niske pouzdanosti"]);
            Assert.IsNull(Merenje.RazlogRucne(JObject.Parse(Red(9, "Ispravan", new[] { "izvestaj" }))));
        }

        private static Merenje.Podaci Baza()
        {
            var p = new Merenje.Podaci();
            Merenje.Posao J(int id, string vrsta, int st2, DateTime kreirano, string s1 = "STIGLA", string s2 = "CEKA")
            { var j = new Merenje.Posao { Id = id, Vrsta = vrsta, Stanica2 = st2, Kreirano = kreirano, Stanje1 = s1, Stanje2 = s2 }; p.Poslovi.Add(j); return j; }
            void K(int job, int g, DateTime d, params string[] kola) { foreach (var k in kola) p.Stavke.Add(new Merenje.Stavka { JobId = job, Grupa = g, Kola = k, Neto = 20, Tara = 22, Datum = d }); }
            var d0 = new DateTime(2026, 12, 1);
            // 1: dolazak (NEPOTPUN), 2: odlazak istih kola iste Stanica2 (Bor 55 = 56) → kandidat za M3
            var j1 = J(1, "NEPOTPUN", 56, d0); j1.BrojKola[1] = 3; j1.Neto[1] = 60; j1.Tara[1] = 66;
            K(1, 1, d0, "1", "2", "3");
            var j2 = J(2, "NEPOTPUN", 55, Juce, "CEKA", "STIGLA"); j2.BrojKola[2] = 4; j2.Neto[2] = 80; j2.Tara[2] = 90;   // 4 stavke, tara 88 ≠ 90 (> 0,5 %)
            K(2, 2, Juce, "1", "2", "3", "9");
            // 3: duplikat posla 1 (ista grupa, ista kola, 10 dana kasnije) → M9; 4: pripojen – ne broji se
            var j3 = J(3, "CIM-CIM", 70, d0.AddDays(10)); j3.BrojKola[1] = 2;    // 3 stavke ≠ 2
            K(3, 1, d0.AddDays(10), "1", "2", "3");
            var j4 = J(4, "NEPOTPUN", 56, d0, "PRIPOJEN", "PRIPOJEN"); K(4, 1, d0, "1", "2", "3");
            // 5: ista kola 60 dana kasnije – nije duplikat (razmak > 45)
            J(5, "CIM-CIM", 80, d0.AddDays(60)); K(5, 1, d0.AddDays(60), "1", "2", "3");
            p.Polja.Add(new Merenje.Polje { JobId = 1, Kolona = "PlatilacID", Rucno = true });
            p.Polja.Add(new Merenje.Polje { JobId = 1, Kolona = "UputnaID", Prazno = true });
            p.Polja.Add(new Merenje.Polje { JobId = 2, Kolona = "PlatilacID" });
            p.Polja.Add(new Merenje.Polje { JobId = 99, Kolona = "PlatilacID", Rucno = true });   // probni posao (nije u spisku) – ne broji se
            p.Polja.Add(new Merenje.Polje { JobId = 1, Kolona = "TL:ref:279F/143/480" });                // ključ teretnice nije polje – ne broji se
            p.Dogadjaji.Add(new Merenje.Dogadjaj { JobId = 1, Tip = "ETA", Kreirano = Juce.AddHours(3) });
            p.Dogadjaji.Add(new Merenje.Dogadjaj { JobId = null, Tip = "ETA", Kreirano = d0 });
            p.Istorija.Add(new Merenje.Istorija { JobId = 1, Razlog = "RUCNO", Vreme = Juce });
            j3.Izmenio = "Ispravka 3.3.7"; j3.Izmenjeno = Juce;
            p.Istorija.Add(new Merenje.Istorija { JobId = 1, Razlog = "PAR_GRUPA", Napomena = "ispravka 08.12. (Claude/Code): grupa 2", Vreme = Juce });
            return p;
        }

        [TestMethod, TestCategory("V340")]
        public void Pokazatelji_iz_baze_nad_podacima_u_memoriji()
        {
            var r = Merenje.IzBaze(Baza(), Juce);
            double? V(string m, string n, bool juce = false) { var v = r.Single(x => x.Oznaka == m).Vrednosti.Single(x => x.Naziv == n); return juce ? v.Juce : v.OdPocetka; }
            Assert.AreEqual(3, V("M1", "polja ukupno"));
            Assert.AreEqual(1, V("M1", "ručno izmenjeno"));
            Assert.AreEqual(50.0, V("M1", "ručno izmenjeno (% upisanih)"));
            Assert.AreEqual(1, V("M1", "ručne izmene u istoriji (RUCNO)", true));
            Assert.AreEqual(1, V("M2", "poslednja izmena = SQL ispravka"));
            CollectionAssert.AreEqual(new[] { "(bez verzije)", "3.3.7" }, r.Single(x => x.Oznaka == "M2").Tabela.Select(x => x[0]).ToArray(), "datum „08.12.“ nije verzija");
            Assert.AreEqual(2, V("M3", "NEPOTPUN"), "pripojen posao 4 se ne broji");
            Assert.AreEqual(2, V("M3", "od toga sa kandidatom"), "1 ↔ 2 (Bor 55 = 56)");
            Assert.AreEqual(1, V("M3", "NEPOTPUN", true));
            Assert.AreEqual(2, V("M4", "broj stavki ≠ BrojKola"), "posao 3 (3 ≠ 2) i posao 5 (3 ≠ prazno); pripojen posao 4 se ne broji");
            Assert.AreEqual(1, V("M4", "masa ≠ zbir stavki (> 0,5 %)"), "posao 2: tara 90 / stavke 88");
            Assert.AreEqual(3, V("M5", "kola u 2+ aktivna posla"));
            Assert.AreEqual(1, V("M9", "parova duplikata"), "1 i 3 (razmak 10 dana); 5 je 60 dana kasnije");
            Assert.AreEqual(2, V("M6", "događaja ukupno")); Assert.AreEqual(1, V("M6", "vezani za posao", true));
        }

        [TestMethod, TestCategory("V340")]
        public void Markdown_i_JSON_isti_oblik_i_blok_TACNOST()
        {
            var r = new RezultatMerenja { Vreme = "2026-12-16 10:00:00 +01:00", Program = "3.4.0", Server = "TEST", Koren = @"C:\x", Juce = "2026-12-15" };
            r.Pokazatelji.AddRange(Merenje.IzBaze(Baza(), Juce));
            r.Pokazatelji.Add(Merenje.IzZlatnog(null));
            var md = Merenje.Markdown(r);
            StringAssert.StartsWith(md, "# MERENJE – agent CimProvera");
            StringAssert.Contains(md, "| # | pokazatelj | ceo period (od 25.11.) | novi (od 2026-12-23 04:14) | juče |");
            StringAssert.Contains(md, "| M1 | ručno izmenjeno (% upisanih) | 50.0 % |");
            StringAssert.Contains(md, "## M1 – polja upisana / prazna / ručno izmenjena");
            StringAssert.Contains(md, "| polje | ukupno | upisano | prazno | prazno po pravilu | prazno bez razloga (%) | ručno | % ručno |");
            StringAssert.Contains(md, "| M11 | uslov za Live");
            StringAssert.Contains(md, "nema podataka (zlatni skup segmenata)");
            Assert.AreEqual("–", Merenje.Broj(null, "broj")); Assert.AreEqual("12.5 s", Merenje.Broj(12.5, "s")); Assert.AreEqual("3", Merenje.Broj(3, "broj"));

            var t = Merenje.TekstTacnost(r);
            StringAssert.StartsWith(t, "TAČNOST (merenje 2026-12-15; vrednost: juče / novi od 2026-12-23 04:14 / ceo period):");
            StringAssert.Contains(t, "  M1 ");
            Assert.IsFalse(t.Contains("M9") || t.Contains("M11"), "blok TAČNOST ima samo M1–M6 i M10");

            var dir = Path.Combine(Path.GetTempPath(), "v340merenje_" + Guid.NewGuid().ToString("N"));
            try
            {
                var f = Merenje.Snimi(r, dir, new DateTime(2026, 12, 16));
                Assert.AreEqual(Path.Combine(dir, "MERENJE_2026-12-16.md"), f);
                var j = JObject.Parse(File.ReadAllText(Path.ChangeExtension(f, ".json")));
                Assert.AreEqual(8, ((JArray)j["pokazatelji"]).Count);
                foreach (var p in (JArray)j["pokazatelji"])
                    foreach (var k in new[] { "oznaka", "naziv", "izvor", "nema_podataka", "napomena", "vrednosti", "kolone", "tabela", "primeri" }) Assert.IsNotNull(p[k], k);
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        [TestMethod, TestCategory("V340")]
        public void M11_zlatni_skup_iz_JSON_i_tabele()
        {
            var dir = Path.Combine(Path.GetTempPath(), "v340zlatni_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                File.WriteAllText(Path.Combine(dir, "zlatni_skup_tabela.csv"), "\"Stavka\";\"Polje\";\"Ocekivano\";\"Dobijeno\";\"Ishod\"\r\n"
                    + "\"a\";\"nalaz KP7\";\"nema\";\"1 nalaza (mail 1, listova 1)\";\"PALO\"\r\n"
                    + "\"b\";\"nalaz R62\";\"error\";\"1 nalaza\";\"OK\"\r\n"
                    + "\"c\";\"nalaz R16\";\"error\";\"0 nalaza\";\"PALO\"\r\n"
                    + "\"d\";\"UputnaID\";\"12\";\"12\";\"OK\"\r\n");
                var json = Path.Combine(dir, "zlatni.json");
                File.WriteAllText(json, "\uFEFF{ \"vreme\": \"2026-12-16 01:00:00\", \"build\": \"3.4.0+x\", \"stavki\": 4, \"palo\": 2, \"prosao\": false, \"izlaz\": " + Newtonsoft.Json.JsonConvert.ToString(dir) + " }");
                var m = Merenje.IzZlatnog(json);
                Assert.IsFalse(m.NemaPodataka);
                double? V(string n) => m.Vrednosti.Single(x => x.Naziv == n).OdPocetka;
                Assert.AreEqual(50.0, V("prošlo (%)"));
                Assert.AreEqual(1, V("lažne greške (nalaz koji ne sme da postoji, a postoji)"));
                Assert.AreEqual(50.0, V("očekivane greške pronađene (%)"));
                Assert.IsTrue(Merenje.IzZlatnog(Path.Combine(dir, "nema.json")).NemaPodataka);
                CollectionAssert.AreEqual(new[] { "x;y", "a\"b", "" }, Merenje.CsvRed("\"x;y\";\"a\"\"b\";").ToArray());
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        [TestMethod, TestCategory("V340")]
        public void M11_segmenti_F03_tabela_po_segmentu()
        {
            var dir = Path.Combine(Path.GetTempPath(), "v340seg_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var json = Path.Combine(dir, "zlatni.json");
                File.WriteAllText(json, "{ \"vreme\": \"2026-12-16 20:00:00\", \"build\": \"3.4.0+x\", \"stavki\": 10, \"palo\": 0, \"prosao\": true, \"izlaz\": \"\", \"segmenti\": ["
                    + "{ \"segment\": \"S1\", \"stavki\": 20, \"potvrdjeno\": 15, \"provera\": 20, \"palo\": 2, \"palo_potvrdjeno\": 1, \"prolaz_procenat\": 90.0 },"
                    + "{ \"segment\": \"S7\", \"stavki\": 21, \"potvrdjeno\": 21, \"provera\": 30, \"palo\": 0, \"palo_potvrdjeno\": 0, \"prolaz_procenat\": 100.0 } ] }");
                var m = Merenje.IzZlatnog(json);
                Assert.AreEqual(2, m.Tabela.Count);
                CollectionAssert.AreEqual(new[] { "S1", "20", "15", "20", "2", "1", "90.0" }, m.Tabela[0].ToArray());
                Assert.AreEqual(96.0, m.Vrednosti.Single(x => x.Naziv == "segmenti: prošlo (%)").OdPocetka);
                StringAssert.Contains(m.Napomena, "F0.3");
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        [TestMethod, TestCategory("V340")]
        public void Merenje_sme_samo_da_cita()
        {
            foreach (var u in Merenje.Upiti) Assert.IsTrue(Merenje.SamoCitanje(u), u);
            Assert.IsFalse(Merenje.SamoCitanje("UPDATE planiranje.tmpJobs SET Izmenio = 'x'"));
            Assert.IsFalse(Merenje.SamoCitanje("SELECT 1; DELETE FROM planiranje.tmpJobs"));
            Assert.IsFalse(Merenje.SamoCitanje("SELECT * INTO planiranje.x FROM planiranje.tmpJobs"));
            // kod merenja ne sadrži naredbe izmene
            var izvor = Path.Combine(Koren(), "Saobracaj.Agent.CimProvera.Jezgro", "Merenje", "Merenje.cs");
            if (File.Exists(izvor))
                Assert.IsFalse(System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(izvor), @"""\s*(INSERT|UPDATE|DELETE|MERGE)\s"), "Merenje.cs ne sme imati INSERT/UPDATE/DELETE");
        }

        private static string Koren()
        {
            var d = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (d != null && !File.Exists(Path.Combine(d.FullName, "Saobracaj.sln"))) d = d.Parent;
            return d?.FullName ?? "";
        }
    }
}
