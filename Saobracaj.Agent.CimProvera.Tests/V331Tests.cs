using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Saobracaj.Agent.CimProvera.Baza;
using Saobracaj.Agent.CimProvera.Tests.SqlProvera;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>v3.3.1 (PROMPT_v3.3.1): ručna uputna i spajanje (A), suva provera SQL skripti (B), overeni sken/kopija (C), pošiljalac/primalac (D).</summary>
    [TestClass]
    public class V331Tests
    {
        private static string Testovi([CallerFilePath] string ovaj = "") => Path.GetDirectoryName(ovaj);
        private static string Repo => Path.GetDirectoryName(Testovi());
        private static string Ispravke => Path.Combine(Repo, "Saobracaj", "Planiranje", "SQL", "Ispravke");
        private static string Stanje330 => Path.Combine(Testovi(), "SqlProvera", "stanje_330.json");
        private static string Sql(string ime) => File.ReadAllText(Path.Combine(Ispravke, ime), Encoding.UTF8);

        // ------------------------------------------------------------------------------------------- A) ručna uputna i spajanje

        private static Dictionary<string, object> Posao(params object[] kv)
        {
            var d = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < kv.Length; i += 2) d[(string)kv[i]] = kv[i + 1];
            foreach (var k in new[] { "OtpravnaID", "UputnaID", "Stanica1ID", "Stanica2ID", "Stanica3ID", "PreuzimaOdID", "PredajeOperateruID", "PlatilacID", "BrojPonude", "Referenca",
                                      "PredajePartneruID", "KPTovarniList", "ImaGreske", "BrojKola1", "BrojKola2", "Neto2", "Tara2", "Bruto2" })
                if (!d.ContainsKey(k)) d[k] = null;
            return d;
        }

        private static string Opis(string k, object v) => v == null ? "(prazno)" : v.ToString();

        [TestMethod]
        public void A1_rucna_uputna_jednaka_Stanici2_postaje_uputna_odlaska()
        {
            // 2296: ručno UputnaID = Stanica2ID = Prigrevica (276); odlazak 166F Prigrevica → Portogruaro (1001)
            var k = Posao("ID", 2296, "OtpravnaID", 480, "UputnaID", 276, "Stanica2ID", 276, "StanjeGrupe1", "STIGLA", "StanjeGrupe2", "CEKA");
            var d = Posao("ID", 2297, "OtpravnaID", 276, "UputnaID", 1001, "Stanica2ID", 276, "Stanica3ID", 52, "BrojKola2", 29, "StanjeGrupe1", "CEKA", "StanjeGrupe2", "STIGLA");
            var poruke = new List<string>(); var nap = new Dictionary<string, string>();
            var plan = UpisUBazu.PlanSpajanja(k, d, 2, new HashSet<string> { "UputnaID", "Stanica2ID" }, Opis, poruke, nap);
            Assert.AreEqual(1001, plan["UputnaID"], "uputna posla = uputna odlaska");
            Assert.IsFalse(plan.ContainsKey("Stanica2ID"), "Stanica2 ostaje ručna");
            Assert.AreEqual(52, plan["Stanica3ID"]);
            Assert.AreEqual("STIGLA", plan["StanjeGrupe2"]);
            Assert.AreEqual(1, poruke.Count, string.Join(" | ", poruke));
            StringAssert.Contains(poruke[0], "uputna posla promenjena posle spajanja: 276 → 1001 (ručna vrednost je bila odredište dolaska)");
            Assert.IsTrue(nap.ContainsKey("UputnaID"), "napomena za istoriju PAR_GRUPA");
        }

        [TestMethod]
        public void A2_rucna_uputna_razlicita_od_Stanice2_ostaje_uz_predlog()
        {
            var k = Posao("ID", 1, "OtpravnaID", 480, "UputnaID", 311, "Stanica2ID", 276);
            var d = Posao("ID", 2, "OtpravnaID", 276, "UputnaID", 1001, "Stanica2ID", 276);
            var poruke = new List<string>();
            var plan = UpisUBazu.PlanSpajanja(k, d, 2, new HashSet<string> { "UputnaID" }, Opis, poruke, null);
            Assert.IsFalse(plan.ContainsKey("UputnaID"), "ručna uputna ≠ Stanica2 se ne dira");
            Assert.AreEqual(1, poruke.Count);
            StringAssert.Contains(poruke[0], "UputnaID je ručno 311 i ostaje; predlog: uputna odlaska 1001");
        }

        [TestMethod]
        public void A3_rucna_otpravna_jednaka_Stanici2_postaje_otpravna_dolaska()
        {
            // posao ima samo odlazak; korisnik je ručno upisao otpravnu = Stanica2 (polazište odlaska); pripaja se dolazak Poggio Rusco → Prigrevica
            var k = Posao("ID", 10, "OtpravnaID", 276, "UputnaID", 1001, "Stanica2ID", 276);
            var d = Posao("ID", 11, "OtpravnaID", 480, "UputnaID", 276, "Stanica1ID", 52, "Stanica2ID", 276);
            var poruke = new List<string>();
            var plan = UpisUBazu.PlanSpajanja(k, d, 1, new HashSet<string> { "OtpravnaID" }, Opis, poruke, new Dictionary<string, string>());
            Assert.AreEqual(480, plan["OtpravnaID"]);
            Assert.AreEqual(52, plan["Stanica1ID"]);
            StringAssert.Contains(poruke.Single(), "otpravna posla promenjena posle spajanja: 276 → 480 (ručna vrednost je bila polazište odlaska)");
            // ručna otpravna ≠ Stanica2 → ostaje
            var k2 = Posao("ID", 12, "OtpravnaID", 311, "UputnaID", 1001, "Stanica2ID", 276);
            Assert.IsFalse(UpisUBazu.PlanSpajanja(k2, d, 1, new HashSet<string> { "OtpravnaID" }, Opis, new List<string>(), null).ContainsKey("OtpravnaID"));
        }

        [TestMethod]
        public void A_pravilo_samo_za_uputnu_i_otpravnu_jednaku_Stanici2()
        {
            Assert.IsTrue(UpisUBazu.RucnaStranaSmePar("UputnaID", 276, 276));
            Assert.IsTrue(UpisUBazu.RucnaStranaSmePar("OtpravnaID", 276, 276));
            Assert.IsFalse(UpisUBazu.RucnaStranaSmePar("UputnaID", 311, 276));
            Assert.IsFalse(UpisUBazu.RucnaStranaSmePar("Stanica2ID", 276, 276), "Stanica2 se nikad ne menja spajanjem");
            Assert.IsFalse(UpisUBazu.RucnaStranaSmePar("UputnaID", 276, null));
            Assert.IsFalse(UpisUBazu.RucnaStranaSmePar("UputnaID", null, null));
        }

        // ------------------------------------------------------------------------------------------- B) suva provera SQL skripti

        private static SuvaProveraSql Ispravka(bool poAgentu = false, string sql = null)
        {
            var s = SuvaProveraSql.IzJsona(Stanje330);
            s.SpajanjePoAgentu = poAgentu;
            s.Izvrsi(sql ?? Sql("Ispravka_poslova_3.3.0.sql"));
            return s;
        }

        private static string Opis(SuvaProveraSql s) => "greške: " + string.Join("; ", s.Greske) + "\nneprepoznato: " + string.Join("; ", s.Neprepoznato) + "\n" + string.Join("\n", s.Dnevnik);

        [TestMethod]
        public void B1_repo_skripta_je_v2()
        {
            var repo = Sql("Ispravka_poslova_3.3.0.sql");
            StringAssert.Contains(repo, "v2 (Claude, 30.11. 19:45)");
            StringAssert.Contains(repo, "ID = 2299 AND OtpravnaID = 480 AND UputnaID = 1044");
            StringAssert.Contains(repo, "ID = 2296 AND UputnaID = 1001 AND Stanica2ID = 276");
            var v2 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Claude outputs", "Ispravka_poslova_3.3.0_v2.sql");
            if (File.Exists(v2))
            {
                string Telo(string t) => string.Join("\n", t.Replace("\r", "").Split('\n').Skip(1));
                Assert.AreEqual(Telo(File.ReadAllText(v2, Encoding.UTF8)), Telo(repo), "isti tekst kao v2 (osim prvog reda zaglavlja)");
            }
        }

        [TestMethod]
        public void B2_suva_provera_Ispravka_poslova_330_prolazi()
        {
            var s = Ispravka();
            Assert.AreEqual(0, s.Neprepoznato.Count, Opis(s));
            Assert.AreEqual(0, s.Greske.Count, Opis(s));
            Assert.IsTrue(s.Uslovi.Count >= 13, "proverenih uslova: " + s.Uslovi.Count);
            Assert.AreEqual(4, s.Spajanja.Count);
        }

        [TestMethod]
        public void B2_suva_provera_hvata_staru_proveru_2299()
        {
            var v1 = Sql("Ispravka_poslova_3.3.0.sql").Replace("ID = 2299 AND OtpravnaID = 480 AND UputnaID = 1044 AND", "ID = 2299 AND OtpravnaID = 480 AND UputnaID = 328 AND");
            var s = Ispravka(sql: v1);
            Assert.AreEqual(1, s.Greske.Count, Opis(s));
            StringAssert.StartsWith(s.Greske[0], "2299");
        }

        [TestMethod]
        public void B2_suva_provera_Novi_poslovi_330_prolazi_posle_ispravke()
        {
            var s = Ispravka();
            var uslovaIspravke = s.Uslovi.Count;
            s.Izvrsi(Sql("Novi_poslovi_3.3.0.sql"));
            // zapis suve provere (za izveštaj): <repo>\Saobracaj.Agent.CimProvera\TestResults\suva_provera_sql_330.txt
            var izl = Path.Combine(Repo, "Saobracaj.Agent.CimProvera", "TestResults");
            Directory.CreateDirectory(izl);
            File.WriteAllText(Path.Combine(izl, "suva_provera_sql_330.txt"),
                "Suva provera SQL skripti 3.3.0 (" + DateTime.Now.ToString("dd.MM.yyyy HH:mm") + ")\n"
                + "Ispravka_poslova_3.3.0.sql: uslova " + uslovaIspravke + "; Novi_poslovi_3.3.0.sql: uslova " + (s.Uslovi.Count - uslovaIspravke) + "\n"
                + "uslovi:\n  " + string.Join("\n  ", s.Uslovi) + "\n" + Opis(s) + "\n", new UTF8Encoding(false));
            Assert.AreEqual(0, s.Neprepoznato.Count, Opis(s));
            Assert.AreEqual(0, s.Greske.Count, Opis(s));
            CollectionAssert.AreEquivalent(new[] { 1592, 1647, 1650 }, s.Novi.Keys.ToList());
            Assert.AreEqual(35, s.Teretnice.Values.Where(t => t.job == s.Novi[1647]).Sum(t => t.stavki));
        }

        private static readonly string[] KoloneStanica = { "OtpravnaID", "UputnaID", "Stanica1ID", "Stanica2ID", "Stanica3ID", "StanjeGrupe1", "StanjeGrupe2" };
        private static readonly string[] KoloneGrupe = { "BrojKola1", "Neto1", "Tara1", "Bruto1", "BrojKola2", "Neto2", "Tara2", "Bruto2" };

        [TestMethod]
        public void B3_SQL_spajanje_isto_kao_agent_za_sva_cetiri_para()
        {
            var sqlS = Ispravka(false);
            var agentS = Ispravka(true);
            Assert.AreEqual(0, agentS.Greske.Count, "provera i sa spajanjem po agentu: " + Opis(agentS));
            var razlike = new List<string>();
            foreach (var (keep, drop, _) in sqlS.Spajanja)
            {
                Assert.IsFalse(sqlS.Poslovi.ContainsKey(drop) || agentS.Poslovi.ContainsKey(drop), "pripojeni posao " + drop + " je obrisan");
                foreach (var c in KoloneStanica.Concat(KoloneGrupe))
                    if (!SuvaProveraSql.Isto(sqlS.Poslovi[keep][c], agentS.Poslovi[keep][c]))
                        razlike.Add(keep + "." + c + ": SQL " + SuvaProveraSql.Tekst(sqlS.Poslovi[keep][c]) + ", agent " + SuvaProveraSql.Tekst(agentS.Poslovi[keep][c]));
            }
            Assert.AreEqual(0, razlike.Count, string.Join("\n", razlike));
            // uputna posla = uputna odlaska, otpravna = otpravna dolaska
            Assert.AreEqual(1044, sqlS.Poslovi[2299]["UputnaID"]);
            Assert.AreEqual(1001, agentS.Poslovi[2296]["UputnaID"], "A1: ručna uputna = Stanica2 → uputna odlaska već pri spajanju");
            Assert.AreEqual(276, agentS.Poslovi[2296]["Stanica2ID"]);
            Assert.AreEqual(1001, sqlS.Poslovi[2292]["OtpravnaID"], "2292: otpravna = otpravna dolaska (Portogruaro)");
        }

        // ------------------------------------------------------------------------------------------- C) overeni sken i kopija lista

        [TestMethod]
        public void C_MRN_sa_OCR_greskom_u_oznaci_zemlje()
        {
            // 4632_001.pdf r99: „26S1006044685633K7“ (OCR: I → 1); 4631_001.pdf: „T1-MRN 26S1006044685633K7“
            var m = UpisUBazu.MrnIzTeksta("270,370 j | 40,000 j | 310,370 | #8) | 26S1006044685633K7 | 26S1006044685636K4");
            CollectionAssert.AreEquivalent(new[] { "26SI006044685633K7", "26SI006044685636K4" }, m.ToList());
            CollectionAssert.AreEquivalent(new[] { "26RS045047C8UPQEJ0" }, UpisUBazu.MrnIzTeksta("MRN 26RS045047C8UPQEJ0").ToList());
            Assert.AreEqual(0, UpisUBazu.MrnIzTeksta("338407649205 123456789012345678").Count, "18 cifara nije MRN");
        }

        private static ZapisTl Tl2290() => new ZapisTl
        {
            Kljuc = "r62:79-443515-2179-150086", BrojKola = 7, Neto = 270370, Tara = 40000, Bruto = 310370,
            Kola = { "947244115038", "947244195022" },
            R1Znaci = UpisUBazu.ZnakoviStranke("Dragon Maritime d.o.o. za\nCRRC CHANGCHUN RAILWAY VEHICLES CO. LTD\nNO 2001CHANGKE ROAD, CHANGCHUN CITY\nJILIN PROVINCE, P.R CHINA"),
            R4Znaci = UpisUBazu.ZnakoviStranke("Nemanjina   11000"),
            Mrn = new List<string> { "26SI006044685633K7" },
        };

        [TestMethod]
        public void C_overeni_sken_1566_vezan_po_r25_i_stranama()
        {
            // 11302026Scan103031.pdf (UID 1566, API): bez r62, stanica, kola i MRN; r25 270,370 / 40,000 / 310,370; r1 Dragon Maritime / CRRC; r4 Ministarstvo, Nemanjina 22-26, 11000
            var p = new PodaciPosla { NetoKg = 270370, TaraKg = 40000, BrutoKg = 310370,
                R1Znaci = UpisUBazu.ZnakoviStranke("Dragon Maritime d.o.o. za\nCRRC CHANGCHUN RAILWAY VEHICLES CO LTD\nNO 2001CHANGKE ROAD, CHANGCHUN CITY"),
                R4Znaci = UpisUBazu.ZnakoviStranke("REPUBLIC OF SERSIA\nMINISTRY OF CONSTRUCTION,TRANSPORT AND INFRASTRUCTURE\nAd. 22-28 Nemanjina Str., 11000 Belgrade,\nSrbija") };
            var z = UpisUBazu.ZnaciVezeKopije(p, new string[0], new[] { Tl2290() });
            Assert.AreEqual(2, z.Count, string.Join(", ", z));
            Assert.IsTrue(z.Any(x => x.StartsWith("r25")) && z.Any(x => x.StartsWith("pošiljalac i primalac")), string.Join(", ", z));
            // pravi slučaj: zapis TL posla ima neto 270,37 t (prvi red r25), sken nosi i zbir – poređenje brojeva iz teksta r25
            var tl = Tl2290(); tl.Neto = 270370; tl.Bruto = 270370; tl.Tara = 0; tl.R25 = UpisUBazu.BrojeviR25("270,370\n40,000\n310,370");
            var sken = new PodaciPosla { NetoKg = 310370, BrutoKg = 310370, R1Znaci = p.R1Znaci, R4Znaci = p.R4Znaci, R25Brojevi = UpisUBazu.BrojeviR25("270,370\n40,000\n310,370") };
            CollectionAssert.AreEqual(new long[] { 270370, 40000, 310370 }, sken.R25Brojevi);
            Assert.AreEqual(2, UpisUBazu.ZnaciVezeKopije(sken, new string[0], new[] { tl }).Count);
            // samo masa (drugi pošiljalac) – jedan znak, nema veze
            var drugi = new PodaciPosla { NetoKg = 270370, R1Znaci = UpisUBazu.ZnakoviStranke("Holcim Srbija Beočin"), R4Znaci = p.R4Znaci };
            Assert.AreEqual(1, UpisUBazu.ZnaciVezeKopije(drugi, new string[0], new[] { Tl2290() }).Count);
        }

        [TestMethod]
        public void C_kopija_po_kolima_i_MRN_iz_drugog_lista_maila()
        {
            var p = new PodaciPosla { Kola = { "94 72 4411 503-8", "94 72 4419 502-2" } };
            var z = UpisUBazu.ZnaciVezeKopije(p, new[] { "26SI006044685633K7" }, new[] { Tl2290() });
            CollectionAssert.AreEqual(new[] { "kola 2/2", "MRN 26SI006044685633K7" }, z);
            // 1 od 2 kola (50 %) nije znak
            var p2 = new PodaciPosla { Kola = { "947244115038", "111111111111" } };
            Assert.AreEqual(0, UpisUBazu.ZnaciVezeKopije(p2, new string[0], new[] { Tl2290() }).Count);
        }

        [TestMethod]
        public void C_zapis_TL_cuva_znake_stranaka_i_MRN()
        {
            var z = Tl2290();
            var json = z.Json();
            StringAssert.Contains(json, "\"r1z\":\"dragon maritime crrc changchun");
            StringAssert.Contains(json, "\"mrn\":[\"26SI006044685633K7\"]");
            var stari = Newtonsoft.Json.JsonConvert.DeserializeObject<ZapisTl>("{\"k\":\"x\",\"bk\":3}");
            Assert.IsNull(stari.R1Znaci, "stari zapis bez r1z/r4z/mrn se čita");
            Assert.IsFalse(new ZapisTl().Json().Contains("r1z"), "prazno se ne upisuje");
        }

        // ------------------------------------------------------------------------------------------- F) forma tmpJobs – upiti (Saobracaj.Common.TmpJobsUpiti)

        [TestMethod]
        public void F_lista_i_kartica_Agent_sa_i_bez_kolona_OP_928()
        {
            var sa = Saobracaj.Common.TmpJobsUpiti.ListaJobs(true, true);
            var bez = Saobracaj.Common.TmpJobsUpiti.ListaJobs(true, false);
            foreach (var k in new[] { "[Pošiljalac 1]", "[Primalac 1]", "[Pošiljalac 2]", "[Primalac 2]", "j.PosiljalacID1", "j.PrimalacID2", "N'? ' + NULLIF(fps1.TekstIzDokumenta, N'')" })
            {
                StringAssert.Contains(sa, k);
                Assert.IsFalse(bez.Contains(k), "bez OP_928: " + k);
            }
            // filter „Samo sa praznim partnerom ili stanicom“ ne obuhvata nove kolone
            var filter = sa.Substring(sa.IndexOf("AND (@prazni = 0", StringComparison.Ordinal));
            Assert.IsFalse(filter.Contains("PosiljalacID") || filter.Contains("PrimalacID"), filter);
            var agentSa = Saobracaj.Common.TmpJobsUpiti.PodaciAgenta(true, true, true);
            var agentBez = Saobracaj.Common.TmpJobsUpiti.PodaciAgenta(true, true, false);
            StringAssert.Contains(agentSa, "N'Pošiljalac 1 / 2'"); StringAssert.Contains(agentSa, "N'Primalac 1 / 2'");
            Assert.IsFalse(agentBez.Contains("PosiljalacID") || agentBez.Contains("Pošiljalac 1 / 2"));
            CollectionAssert.IsSubsetOf(Saobracaj.Common.TmpJobsUpiti.KolonePartneraGrupa, Saobracaj.Common.TmpJobsUpiti.RucneKolone(true));
            Assert.IsFalse(Saobracaj.Common.TmpJobsUpiti.RucneKolone(false).Any(k => k.StartsWith("Posiljalac") || k.StartsWith("Primalac")));
            // upiti za proveru u bazi (SELECT, bez izmena): <repo>\Saobracaj.Agent.CimProvera\TestResults\forma_tmpJobs_*.sql
            var izl = Path.Combine(Repo, "Saobracaj.Agent.CimProvera", "TestResults");
            Directory.CreateDirectory(izl);
            const string par = "DECLARE @od datetime = '20261101', @do datetime = '20261202', @t nvarchar(100) = NULL, @t0 nvarchar(100) = N'', @prazni int = 0, @iz nvarchar(20) = N'Agent', @id int = 2296;\n";
            File.WriteAllText(Path.Combine(izl, "forma_tmpJobs_sa.sql"), par + sa + ";\n" + agentSa + ";\n", new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(izl, "forma_tmpJobs_bez.sql"), par + bez + ";\n" + agentBez + ";\n", new UTF8Encoding(false));
        }

        [TestMethod]
        public void F_rucna_izmena_upisuje_poreklo_RucnoIzmenjeno_i_istoriju_RUCNO()
        {
            var upd = Saobracaj.Common.TmpJobsUpiti.RucnoPosao(new[] { "PosiljalacID1", "PrimalacID2" });
            Assert.AreEqual("UPDATE planiranje.tmpJobs SET PosiljalacID1 = @v0, PrimalacID2 = @v1, Izmenio = @izm, Izmenjeno = SYSDATETIME() WHERE ID = @id AND RowVer = @rv", upd);
            StringAssert.Contains(Saobracaj.Common.TmpJobsUpiti.RucnoPoreklo, "RucnoIzmenjeno = 1");
            StringAssert.Contains(Saobracaj.Common.TmpJobsUpiti.RucnoPoreklo, "planiranje.tmpJobsPolje");
            StringAssert.Contains(Saobracaj.Common.TmpJobsUpiti.RucnoIstorija, "'RUCNO'");
            foreach (var s in new[] { upd, Saobracaj.Common.TmpJobsUpiti.RucnoPoreklo, Saobracaj.Common.TmpJobsUpiti.RucnoIstorija })
                Assert.IsFalse(s.Contains("dbo.") || s.Contains("Najava"), "ručni unos piše samo u planiranje.tmp*: " + s);
        }

        [TestMethod]
        public void B2_model_posle_jednak_stanju_u_bazi_posle_pokretanja()
        {
            // korisnik je 30.11. pokrenuo v2 i Novi_poslovi; stanje „posle“ (SELECT) mora biti isto što daje suvi proračun
            var s = Ispravka();
            s.Izvrsi(Sql("Novi_poslovi_3.3.0.sql"));
            var baza = SuvaProveraSql.IzJsona(Stanje330, "posle");
            var noviBaza = new Dictionary<int, int> { [1592] = 2407, [1647] = 2408, [1650] = 2409 };
            var razlike = new List<string>();
            foreach (var p in s.Poslovi.Values)
            {
                var id = Convert.ToInt32(p["ID"]);
                var idBaza = s.Novi.FirstOrDefault(x => x.Value == id) is var n && n.Value == id ? noviBaza[n.Key] : id;
                if (!baza.Poslovi.TryGetValue(idBaza, out var b)) { razlike.Add(idBaza + ": nema u bazi"); continue; }
                foreach (var c in KoloneStanica.Concat(KoloneGrupe))
                    if (p.ContainsKey(c) && b.ContainsKey(c) && !SuvaProveraSql.Isto(p[c], b[c]) && !(p[c] == null && b[c] is decimal dz && dz == 0m))
                        razlike.Add(idBaza + "." + c + ": model " + SuvaProveraSql.Tekst(p[c]) + ", baza " + SuvaProveraSql.Tekst(b[c]));
            }
            foreach (var id in new[] { 2293, 2294, 2297, 2300 }) Assert.IsFalse(baza.Poslovi.ContainsKey(id), id + " je obrisan u bazi");
            Assert.AreEqual(0, razlike.Count, string.Join("\n", razlike));
        }
    }
}
