using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using Saobracaj.Agent.CimProvera.Citanje;

namespace Saobracaj.Agent.CimProvera.Tests
{
    /// <summary>
    /// v3.2 (PROMPT_v3.2 tačka 0): HTTP klijent za Claude API (bez NuGet paketa „Anthropic“) i unos ključa – testovi sa lažnim HTTP serverom
    /// na 127.0.0.1 (TcpListener, bez administratorskih prava). Pravi ključ se nikad ne koristi.
    /// </summary>
    [TestClass]
    public class V32ApiTests
    {
        private const string LazniKljuc = "sk-ant-api03-TESTTESTTESTTESTTESTTEST-xyz";

        /// <summary>Minimalni HTTP/1.1 server: beleži zahteve i vraća odgovore redom (status, telo, kašnjenje, zaglavlja).</summary>
        private sealed class LazniServer : IDisposable
        {
            public sealed class Zahtev { public string Metod, Putanja, Telo; public Dictionary<string, string> Zaglavlja = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); }
            private readonly TcpListener l;
            private readonly Queue<(int status, string telo, int kasnjenjeMs, string zaglavlja)> odgovori = new Queue<(int, string, int, string)>();
            public readonly List<Zahtev> Zahtevi = new List<Zahtev>();
            private readonly Thread nit;
            private volatile bool radi = true;
            public string Url => "http://127.0.0.1:" + ((IPEndPoint)l.LocalEndpoint).Port + "/v1/messages";

            public LazniServer(params (int status, string telo, int kasnjenjeMs, string zaglavlja)[] odg)
            {
                foreach (var o in odg) odgovori.Enqueue(o);
                l = new TcpListener(IPAddress.Loopback, 0); l.Start();
                nit = new Thread(Petlja) { IsBackground = true }; nit.Start();
            }

            private void Petlja()
            {
                while (radi)
                {
                    TcpClient c;
                    try { c = l.AcceptTcpClient(); } catch { return; }
                    ThreadPool.QueueUserWorkItem(_ => Obradi(c));
                }
            }

            private void Obradi(TcpClient c)
            {
                using (c)
                using (var s = c.GetStream())
                {
                    try
                    {
                        var z = new Zahtev();
                        var zaglavlje = new StringBuilder();
                        var b = new byte[1];
                        while (!zaglavlje.ToString().EndsWith("\r\n\r\n")) { if (s.Read(b, 0, 1) <= 0) return; zaglavlje.Append((char)b[0]); }
                        var linije = zaglavlje.ToString().Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
                        var prva = linije[0].Split(' '); z.Metod = prva[0]; z.Putanja = prva[1];
                        foreach (var x in linije.Skip(1)) { var i = x.IndexOf(':'); if (i > 0) z.Zaglavlja[x.Substring(0, i).Trim()] = x.Substring(i + 1).Trim(); }
                        var duzina = z.Zaglavlja.TryGetValue("Content-Length", out var cl) ? int.Parse(cl) : 0;
                        var telo = new byte[duzina]; var proc = 0;
                        while (proc < duzina) { var n = s.Read(telo, proc, duzina - proc); if (n <= 0) break; proc += n; }
                        z.Telo = Encoding.UTF8.GetString(telo, 0, proc);
                        (int status, string telo, int kasnjenjeMs, string zaglavlja) o;
                        lock (Zahtevi) { Zahtevi.Add(z); o = odgovori.Count > 0 ? odgovori.Dequeue() : (500, "{}", 0, ""); }
                        if (o.kasnjenjeMs > 0) Thread.Sleep(o.kasnjenjeMs);
                        var tb = Encoding.UTF8.GetBytes(o.telo ?? "");
                        var odg = "HTTP/1.1 " + o.status + " X\r\nContent-Type: application/json\r\nContent-Length: " + tb.Length + "\r\nConnection: close\r\n" + (o.zaglavlja ?? "") + "\r\n";
                        var hb = Encoding.ASCII.GetBytes(odg);
                        s.Write(hb, 0, hb.Length); s.Write(tb, 0, tb.Length); s.Flush();
                    }
                    catch { }
                }
            }

            public void Dispose() { radi = false; try { l.Stop(); } catch { } }
        }

        private static string Uspeh(string tekst, int ulaz = 1800, int izlaz = 250, int kesUpis = 1200, int kesCitanje = 0) =>
            new JObject
            {
                ["id"] = "msg_test", ["type"] = "message", ["role"] = "assistant", ["model"] = "claude-sonnet-5-5", ["stop_reason"] = "end_turn",
                ["content"] = new JArray { new JObject { ["type"] = "text", ["text"] = tekst } },
                ["usage"] = new JObject { ["input_tokens"] = ulaz, ["output_tokens"] = izlaz, ["cache_creation_input_tokens"] = kesUpis, ["cache_read_input_tokens"] = kesCitanje },
            }.ToString();

        private static string Greska(string tip, string poruka) => new JObject { ["type"] = "error", ["error"] = new JObject { ["type"] = tip, ["message"] = poruka } }.ToString();

        private static ApiKlijentHttp Klijent(LazniServer s, int timeoutS = 10) =>
            new ApiKlijentHttp(LazniKljuc, TimeSpan.FromSeconds(timeoutS), s.Url) { Pauza = (p, r) => TimeSpan.Zero };

        private static readonly byte[] Png = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4 };

        [TestMethod]
        public void Zahtev_zaglavlja_slika_base64_i_system_sa_cache_control()
        {
            using (var s = new LazniServer((200, Uspeh("{\"vrsta\":\"cim\"}"), 0, "")))
            using (var k = Klijent(s))
            {
                var o = k.Procitaj(Png, "SISTEM", "Strana 1", "claude-sonnet-5-5");
                Assert.AreEqual("{\"vrsta\":\"cim\"}", o.Tekst);
                Assert.AreEqual(1800, o.Ulaz); Assert.AreEqual(250, o.Izlaz); Assert.AreEqual(1200, o.KesUpis); Assert.AreEqual(0, o.KesCitanje);
                var z = s.Zahtevi.Single();
                Assert.AreEqual("POST", z.Metod); Assert.AreEqual("/v1/messages", z.Putanja);
                Assert.AreEqual(LazniKljuc, z.Zaglavlja["x-api-key"]);
                Assert.AreEqual("2023-06-01", z.Zaglavlja["anthropic-version"]);
                StringAssert.StartsWith(z.Zaglavlja["Content-Type"], "application/json");
                var t = JObject.Parse(z.Telo);
                Assert.AreEqual("claude-sonnet-5-5", (string)t["model"]);
                Assert.AreEqual(4096, (int)t["max_tokens"]);
                Assert.AreEqual("SISTEM", (string)t["system"][0]["text"]);
                Assert.AreEqual("ephemeral", (string)t["system"][0]["cache_control"]["type"], "system prompt se kešira");
                var slika = t["messages"][0]["content"][0];
                Assert.AreEqual("image", (string)slika["type"]);
                Assert.AreEqual("base64", (string)slika["source"]["type"]);
                Assert.AreEqual("image/png", (string)slika["source"]["media_type"]);
                Assert.AreEqual(Convert.ToBase64String(Png), (string)slika["source"]["data"]);
                Assert.AreEqual("Strana 1", (string)t["messages"][0]["content"][1]["text"]);
                Assert.IsFalse(z.Telo.Contains(LazniKljuc), "ključ samo u zaglavlju, nikad u telu");
            }
        }

        [TestMethod]
        public void Ponavljanje_na_429_i_5xx_najvise_dva_puta()
        {
            using (var s = new LazniServer((429, Greska("rate_limit_error", "slow down"), 0, "retry-after: 1\r\n"), (529, Greska("overloaded_error", "Overloaded"), 0, ""), (200, Uspeh("OK"), 0, "")))
            using (var k = Klijent(s))
            {
                var cekanja = new List<TimeSpan?>();
                k.Pauza = (p, r) => { cekanja.Add(r); return TimeSpan.Zero; };
                Assert.AreEqual("OK", k.Procitaj(Png, "S", "U", "m").Tekst);
                Assert.AreEqual(3, s.Zahtevi.Count);
                Assert.AreEqual(TimeSpan.FromSeconds(1), cekanja[0], "retry-after sa servera se poštuje");
            }
            using (var s = new LazniServer((500, "{}", 0, ""), (502, "{}", 0, ""), (503, Greska("api_error", "Internal"), 0, ""), (200, Uspeh("ne sme"), 0, "")))
            using (var k = Klijent(s))
            {
                var g = Assert.ThrowsException<ApiGreska>(() => k.Procitaj(Png, "S", "U", "m"));
                Assert.AreEqual(503, g.Status);
                Assert.AreEqual(3, s.Zahtevi.Count, "prvi pokušaj + 2 ponavljanja, pa lokalni OCR");
            }
        }

        [TestMethod]
        public void Greska_400_401_bez_ponavljanja_i_bez_kljuca_u_poruci()
        {
            // server (namerno) vraća ključ u poruci – klijent ga maskira
            using (var s = new LazniServer((401, Greska("authentication_error", "invalid x-api-key " + LazniKljuc), 0, "")))
            using (var k = Klijent(s))
            {
                var g = Assert.ThrowsException<ApiGreska>(() => k.Procitaj(Png, "S", "U", "m"));
                Assert.AreEqual(401, g.Status);
                Assert.AreEqual(1, s.Zahtevi.Count, "401 se ne ponavlja");
                StringAssert.Contains(g.Message, "HTTP 401");
                StringAssert.Contains(g.Message, "authentication_error");
                Assert.IsFalse(g.ToString().Contains(LazniKljuc), "ključ nikad u izuzetku");
                Assert.IsFalse(g.ToString().Contains("TESTTEST"), "ni deo ključa");
            }
            using (var s = new LazniServer((400, Greska("invalid_request_error", "model: not found"), 0, "")))
            using (var k = Klijent(s))
            {
                var g = Assert.ThrowsException<ApiGreska>(() => k.Procitaj(Png, "S", "U", "m"));
                Assert.AreEqual(1, s.Zahtevi.Count);
                StringAssert.Contains(g.Message, "model: not found");
            }
        }

        [TestMethod]
        public void Isteklo_vreme_ponavlja_pa_greska_bez_kljuca()
        {
            using (var s = new LazniServer((200, Uspeh("kasno"), 4000, ""), (200, Uspeh("kasno"), 4000, ""), (200, Uspeh("kasno"), 4000, "")))
            using (var k = Klijent(s, timeoutS: 1))
            {
                var g = Assert.ThrowsException<ApiGreska>(() => k.Procitaj(Png, "S", "U", "m"));
                Assert.AreEqual(0, g.Status);
                StringAssert.Contains(g.Message, "isteklo vreme");
                Assert.AreEqual(3, s.Zahtevi.Count);
                Assert.IsFalse(g.ToString().Contains(LazniKljuc));
            }
        }

        [TestMethod]
        public void Mrezna_greska_bez_kljuca()
        {
            // port na kome niko ne sluša
            var l = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0); l.Start(); var port = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop();
            using (var k = new ApiKlijentHttp(LazniKljuc, TimeSpan.FromSeconds(5), "http://127.0.0.1:" + port + "/v1/messages") { Pauza = (p, r) => TimeSpan.Zero })
            {
                var g = Assert.ThrowsException<ApiGreska>(() => k.Procitaj(Png, "S", "U", "m"));
                Assert.AreEqual(0, g.Status);
                Assert.AreEqual(3, k.Zahteva);
                Assert.IsFalse(g.ToString().Contains(LazniKljuc));
            }
        }

        [TestMethod]
        public void Probni_poziv_tekst_bez_dokumenta()
        {
            using (var s = new LazniServer((200, Uspeh("OK", 12, 2, 0, 0), 0, ""), (401, Greska("authentication_error", "invalid x-api-key"), 0, "")))
            using (var k = Klijent(s))
            {
                Assert.IsNull(k.Proba("claude-sonnet-5-5"));
                var t = JObject.Parse(s.Zahtevi[0].Telo);
                Assert.IsNull(t["system"]);
                Assert.AreEqual(16, (int)t["max_tokens"]);
                Assert.IsFalse(s.Zahtevi[0].Telo.Contains("\"image\""), "probni poziv ne šalje dokument");
                var g = k.Proba("claude-sonnet-5-5");
                StringAssert.StartsWith(g, "HTTP 401");
            }
        }

        [TestMethod]
        public void Unos_kljuca_DPAPI_u_fajl_i_ispis_bez_kljuca()
        {
            var d = Path.Combine(Path.GetTempPath(), "cimprovera-kljuc-" + Guid.NewGuid().ToString("N"));
            var f = Path.Combine(d, "ApiKljuc.dpapi");
            try
            {
                using (var s = new LazniServer((200, Uspeh("OK", 12, 2, 0, 0), 0, ""), (401, Greska("authentication_error", "invalid x-api-key"), 0, "")))
                {
                    var cfg = new AgentConfig { ApiUrl = s.Url };
                    var (linije, kod) = ApiKljucKomanda.Sacuvaj("  " + LazniKljuc + " ", f, k => ApiKljucKomanda.Proba(cfg, k));
                    CollectionAssert.AreEqual(new[] { "ključ sačuvan: da", "probni poziv: uspešan" }, linije);
                    Assert.AreEqual(0, kod);
                    Assert.AreEqual(LazniKljuc, s.Zahtevi[0].Zaglavlja["x-api-key"], "razmaci oko ključa se uklanjaju");
                    var sadrzaj = File.ReadAllText(f);
                    Assert.IsFalse(sadrzaj.Contains("sk-ant"), "fajl je DPAPI, ne otvoren tekst");
                    Assert.AreEqual(LazniKljuc, AgentConfig.Desifruj(sadrzaj), "dešifruje se pod istim korisnikom");

                    var (l2, k2) = ApiKljucKomanda.Sacuvaj(LazniKljuc, f, k => ApiKljucKomanda.Proba(cfg, k));
                    Assert.AreEqual(2, k2);
                    StringAssert.StartsWith(l2[1], "probni poziv: greška HTTP 401");
                    Assert.IsFalse(string.Join("\n", linije.Concat(l2)).Contains("TESTTEST"), "ispis nikad ne sadrži ključ");
                }
                var pre = File.ReadAllText(f);
                var (l3, k3) = ApiKljucKomanda.Sacuvaj("", f, k => throw new AssertFailedException("prazan unos ne sme da zove API"));
                Assert.AreEqual(1, k3); StringAssert.StartsWith(l3[0], "ključ sačuvan: ne");
                var (l4, k4) = ApiKljucKomanda.Sacuvaj("sk-ant-api03 sa razmakom u sredini xx", f, k => throw new AssertFailedException("neispravan oblik ne sme da zove API"));
                Assert.AreEqual(1, k4);
                Assert.AreEqual(pre, File.ReadAllText(f), "neispravan unos ne menja sačuvani ključ");
            }
            finally { if (Directory.Exists(d)) Directory.Delete(d, true); }
        }

        [TestMethod]
        public void Kljuc_korisnika_je_u_LOCALAPPDATA_pored_konekcije()
        {
            Assert.AreEqual(Path.GetDirectoryName(ProveraFoldera.KonekcijaKorisnika), Path.GetDirectoryName(AgentConfig.ApiKljucKorisnika));
            Assert.AreEqual("ApiKljuc.dpapi", Path.GetFileName(AgentConfig.ApiKljucKorisnika));
        }

        [TestMethod]
        public void CitanjeApi_preko_HTTP_klijenta_kes_i_brojac_kesa()
        {
            var st = Path.Combine(Path.GetTempPath(), "cimprovera-api32-" + Guid.NewGuid().ToString("N"));
            var odg = "{\"vrsta\":\"cim\",\"pouzdanost_vrste\":0.95,\"rubrike\":{\"r62\":{\"vrednost\":\"72 24003-6\",\"citat\":\"72 240036\",\"pouzdanost\":0.9}}}";
            try
            {
                using (var s = new LazniServer((200, Uspeh(odg, 1800, 250, 1200, 0), 0, ""), (500, "{}", 0, ""), (500, "{}", 0, ""), (500, "{}", 0, "")))
                using (var k = Klijent(s))
                {
                    var cfg = new AgentConfig { StanjeFolder = st, CitanjeApi = true, ApiKljuc = LazniKljuc, ApiDnevniLimitStrana = 10 };
                    var api = new CitanjeApi(cfg, null, k);
                    var a = api.Procitaj(Png, "str. 1");
                    Assert.AreEqual("cim", a.Vrsta); Assert.IsTrue(a.Rubrike["62"].ImaDokaz);
                    Assert.IsTrue(api.Procitaj(Png, "str. 1").IzKesa);
                    Assert.AreEqual(1, s.Zahtevi.Count, "ista strana – samo jedan poziv");
                    Assert.AreEqual((1200L, 0L), CitanjeApi.BrojacKesa(st, DateTime.Today));
                    Assert.IsNull(api.Procitaj(new byte[] { 0x89, 0x50, 9, 9 }, "str. 2"), "greška API-ja → lokalni OCR");
                    Assert.IsTrue(api.Interno.Any(x => x.Contains("lokalni OCR")));
                    Assert.IsFalse(string.Join("\n", api.Interno).Contains("TESTTEST"));
                }
            }
            finally { if (Directory.Exists(st)) Directory.Delete(st, true); }
        }

        // ------------------------------------------------------------------ odluke posle probe 0a (24.11.)

        private static ApiRubrika Ar(string v, double p = 0.95, string c = null) => new ApiRubrika { Vrednost = v, Citat = c ?? v, Pouzdanost = p };

        [TestMethod]
        public void Citat_jednak_vrednosti_kao_znak_jednakosti()
        {
            var s = CitanjeApi.Parsiraj("{\"vrsta\":\"cim\",\"rubrike\":{\"r9\":{\"vrednost\":\"1. Wagon list\",\"citat\":\"=\",\"pouzdanost\":0.95}}}");
            Assert.AreEqual("1. Wagon list", s.Rubrike["9"].Citat);
            Assert.IsTrue(s.Rubrike["9"].ImaDokaz);
            StringAssert.Contains(CitanjeApi.Sistem, "\"citat\":\"=\"");
        }

        [TestMethod]
        public void R62_Luhn_samo_za_potvrdjene_zemlje_i_poklapanje_sa_OCR_om()
        {
            var luhn = new[] { "72" };
            // 72 Srbija: Luhn važi (21001-3 Pančevo varoš, 25550-5)
            Assert.IsNull(CitanjeApi.Proveri("62", Ar("72 21001-3 3212 25999-8"), null, luhn, null).greska);
            Assert.IsNull(CitanjeApi.Proveri("62", Ar("72 25550-5 3212 16480-0"), null, luhn, null).greska);
            Assert.IsNotNull(CitanjeApi.Proveri("62", Ar("72 21001-9 3212 25999-8"), null, luhn, null).greska);
            // 53 Rumunija: Luhn se ne proverava (24512-9 tako piše na dokumentu); potvrda = iste cifre u OCR-u
            var ocr = new Model.Identifikacija { Zemlja = "53", Stanica = "245129", Broj = "001394", Status = Model.StatusRubrike.Popunjeno };
            var (g, p) = CitanjeApi.Proveri("62", Ar("53 24512-9 3154 00139-4"), ocr, luhn, kod => kod == "53245129");
            Assert.IsNull(g);
            CollectionAssert.Contains(p, CitanjeApi.PotvrdaOcr);
            CollectionAssert.Contains(p, CitanjeApi.PotvrdaStanica);
            Assert.IsFalse(p.Any(x => x.StartsWith("kontrolna")));
        }

        [TestMethod]
        public void R25_potvrda_zbirom_OCR_om_i_spiskom_kola()
        {
            var ocr = new Model.Masa { Tekst = "TARA 564.215\nNETO 1.637.963", Status = Model.StatusRubrike.Popunjeno, Pouzdanost = 0.6 };
            var (g, p) = CitanjeApi.Proveri("25", Ar("Tara 564.215\nNeto 1.637.963\nBruto 2.202.178", 0.6), ocr, new[] { "72" }, null);
            Assert.IsNull(g);
            CollectionAssert.Contains(p, CitanjeApi.PotvrdaZbir);
            CollectionAssert.Contains(p, CitanjeApi.PotvrdaOcr);
            Assert.IsNotNull(CitanjeApi.Proveri("25", Ar("Tara 564.215\nNeto 1.637.963\nBruto 2.302.178", 0.6), ocr, new[] { "72" }, null).greska);

            // kandidat 0,60 – potvrda spiskom kola iz drugog priloga istog maila
            var cim = new Model.CimList { ApiKandidati = { new Model.ApiKandidat { Rubrika = "25", Vrednost = "Tara 564.215\nNeto 1.637.963\nBruto 2.202.178", Pouzdanost = 0.6, Strana = 2 } } };
            var sp = new Model.SpisakKola { NetoKg = 1637963, TaraKg = 564215, BrutoKg = 2202178 };
            var dok = new List<Model.Dokument> { new Model.Dokument { Tip = Model.TipDokumenta.Cim, Cim = { cim } }, new Model.Dokument { Tip = Model.TipDokumenta.SpisakKola, Spisak = { sp } } };
            Obrada.PotvrdiApiKandidate(dok);
            CollectionAssert.Contains(cim.ApiRubrike, "25");
            Assert.IsTrue(cim.ApiNapomene.Any(x => x.StartsWith("API potvrđen") && x.Contains("spisak kola")));
            var (t, n, b, _) = Baza.PosaoIzDokumenata.Mase(cim);
            Assert.AreEqual(1637963, n.Value, 1); Assert.AreEqual(564215, t.Value, 1); Assert.AreEqual(2202178, b.Value, 1);

            // bez slaganja sa spiskom – ostaje OCR
            var cim2 = new Model.CimList { ApiKandidati = { new Model.ApiKandidat { Rubrika = "25", Vrednost = "Tara 564.215\nNeto 1.637.562\nBruto 2.201.777", Pouzdanost = 0.3 } } };
            Obrada.PotvrdiApiKandidate(new List<Model.Dokument> { new Model.Dokument { Tip = Model.TipDokumenta.Cim, Cim = { cim2 } }, new Model.Dokument { Tip = Model.TipDokumenta.SpisakKola, Spisak = { new Model.SpisakKola { NetoKg = 1607220 } } } });
            Assert.IsFalse(cim2.ApiRubrike.Contains("25"));
        }

        [TestMethod]
        public void Nepotpun_OCR_i_neslaganje_po_sadrzaju()
        {
            var (sadrzi, pok, _) = CitanjeApi.PoredjenjeTeksta("- Pancevo", "Pancevo Varos");
            Assert.IsTrue(sadrzi); Assert.IsTrue(pok < 0.7, "OCR pokriva " + pok);
            (sadrzi, pok, _) = CitanjeApi.PoredjenjeTeksta("Salve Regina 21\nCittadella 35013 Italy\non behalf of BORSARI EAC SRL",
                "AGRICER BARIN SRL Via Salve Regina 21,\nCittadella 35013 Italy\non behalf of BORSARI E&C SRL");
            Assert.IsTrue(sadrzi); Assert.IsTrue(pok < 0.85);
            var (s2, _, sl) = CitanjeApi.PoredjenjeTeksta("Rail Cargo Hungaria", "Budamar Logistics a.s.");
            Assert.IsFalse(s2); Assert.IsTrue(sl < 0.5);
        }

        [TestMethod]
        public void Nepouzdana_r25_ne_ide_u_posao()
        {
            var sum = new Model.CimList { R25 = new Model.Masa { Tekst = "Tara 164.21 y\nj 63j7.", Status = Model.StatusRubrike.Popunjeno, Pouzdanost = 0.69 } };
            var (t, n, b, o) = Baza.PosaoIzDokumenata.Mase(sum);
            StringAssert.Contains(Baza.PosaoIzDokumenata.NepouzdanaR25(sum, t, n, b, o), "nije pouzdano pročitana");
            var dobra = new Model.CimList { R25 = new Model.Masa { Tekst = "Netto 41 050", Status = Model.StatusRubrike.Popunjeno, Pouzdanost = 0.92 } };
            (t, n, b, o) = Baza.PosaoIzDokumenata.Mase(dobra);
            Assert.IsNull(Baza.PosaoIzDokumenata.NepouzdanaR25(dobra, t, n, b, o));
            var api = new Model.CimList { R25 = new Model.Masa { Tekst = "Tara 164.21", Status = Model.StatusRubrike.Popunjeno, Pouzdanost = 0.6 }, ApiRubrike = { "25" } };
            (t, n, b, o) = Baza.PosaoIzDokumenata.Mase(api);
            Assert.IsNull(Baza.PosaoIzDokumenata.NepouzdanaR25(api, t, n, b, o), "r25 iz API-ja je proverena");
        }

        [TestMethod]
        public void Broj_lista_kompleta_i_kljuc_r62()
        {
            var s = new Strana { Broj = 2 };
            for (int i = 0; i < 30; i++) s.Reci.Add(new Rec { T = "rec" + i, X0 = 0.1, X1 = 0.2, Y0 = 0.3 + i * 0.01, Y1 = 0.306 + i * 0.01, Pouzdanost = 0.9 });
            Assert.AreEqual(0, LokalniCitac.BrojListaKompleta(s));
            s.Reci.Add(new Rec { T = "2", X0 = 0.3, X1 = 0.32, Y0 = 0.11, Y1 = 0.13, Pouzdanost = 0.96 });
            Assert.AreEqual(0, LokalniCitac.BrojListaKompleta(s), "cifra pri vrhu (broj rubrike u krugu) nije broj lista");
            s.Reci.Add(new Rec { T = "7", X0 = 0.6, X1 = 0.63, Y0 = 0.95, Y1 = 0.98, Pouzdanost = 0.9 });
            Assert.AreEqual(0, LokalniCitac.BrojListaKompleta(s), "samo 1–6");
            s.Reci.Add(new Rec { T = "2", X0 = 0.45, X1 = 0.48, Y0 = 0.95, Y1 = 0.98, Pouzdanost = 0.9 });
            Assert.AreEqual(2, LokalniCitac.BrojListaKompleta(s), "velika cifra u dnu");
            // natpis lista ima prednost nad cifrom (009: „Извештај о приспећу/ Царина Empfangsschein/Zoll  3“)
            s.Reci.Add(new Rec { T = "Empfangsschein/Zoll", X0 = 0.27, X1 = 0.45, Y0 = 0.955, Y1 = 0.962, Pouzdanost = 0.9 });
            Assert.AreEqual(3, LokalniCitac.BrojListaKompleta(s));
            var r62 = CitanjeApi.R62IzTeksta("72 25550-5 3212 16480-0");
            Assert.AreEqual("72|255505|3212|164800", LokalniCitac.KljucR62(r62));
            Assert.IsNull(LokalniCitac.KljucR62(CitanjeApi.R62IzTeksta("72 25550-5")), "nepotpuna r62 nije ključ kompleta");
        }

        [TestMethod]
        public void Provera_rubrike_iz_API_ja_pre_zamene_OCR_a()
        {
            ApiRubrika R(string v, string c = null) => new ApiRubrika { Vrednost = v, Citat = c ?? v, Pouzdanost = 0.95 };
            Assert.IsNull(CitanjeApi.ProveraRubrike("62", R("72 24003-6 3212 16140-0")));
            StringAssert.Contains(CitanjeApi.ProveraRubrike("62", R("72 24003-5 3212 16140-0")), "kontrolna cifra stanice");
            StringAssert.Contains(CitanjeApi.ProveraRubrike("62", R("72 24003-6", "")), "bez citata");
            Assert.IsNull(CitanjeApi.ProveraRubrike("25", R("Netto 1 166 525\nTara 700 620\nBrutto 1 867 145")));
            StringAssert.Contains(CitanjeApi.ProveraRubrike("25", R("Netto 1 166 525\nTara 700 620\nBrutto 1 967 145")), "bruto");
            StringAssert.Contains(CitanjeApi.ProveraRubrike("18", R("33 84 0764 340-5")), "kontrolnu cifru");
        }

        [TestMethod]
        public void Napomene_API_ja_su_interne()
        {
            var cim = new Model.CimList { ApiNapomene = { "Rubrike pročitane preko Claude API-ja (claude-sonnet-5-5, str. 2): r25, r62." } };
            var r = new Pravila.RezultatProvere();
            r.Listovi.Add(new Pravila.RezultatLista { Cim = cim, Oznaka = "list 1" });
            Obrada.NapomeneApi(r); Obrada.NapomeneApi(r);
            var n = r.Listovi[0].Nalazi.Single();
            Assert.AreEqual("INFO-API", n.Pravilo);
            Assert.IsTrue(n.SamoInterno, "nikad pošiljaocu");
        }

        [TestMethod]
        public void Config_model_i_API_podrazumevano_iskljucen()
        {
            var cfg = AgentConfig.Ucitaj(new System.Collections.Specialized.NameValueCollection());
            Assert.AreEqual("claude-sonnet-5-5", cfg.ApiModel);
            Assert.IsFalse(cfg.CitanjeApi);
            Assert.IsNull(cfg.ApiKljuc, "isključen API ne učitava ključ");
            Assert.AreEqual(120, cfg.ApiTimeoutSekundi);
            var put = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Saobracaj.Agent.CimProvera.exe.config");
            if (File.Exists(put)) Assert.IsFalse(File.ReadAllText(put).Contains("sk-ant"), "ključ nikad u config-u");
        }
    }
}
