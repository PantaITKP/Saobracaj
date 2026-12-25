using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Newtonsoft.Json.Linq;

namespace Saobracaj.Agent.CimProvera.Citanje
{
    /// <summary>Odgovor API-ja: tekst modela i tokeni (ulaz, izlaz, upis u keš, čitanje iz keša).</summary>
    internal sealed class ApiOdgovor
    {
        public string Tekst = "";
        public int Ulaz, Izlaz, KesUpis, KesCitanje;
        public string StopReason = "";
    }

    /// <summary>
    /// Greška API-ja: HTTP kod i poruka BEZ ključa (ključ se maskira i kada ga server vrati u poruci).
    /// Status 0 = mrežna greška ili isteklo vreme.
    /// </summary>
    internal sealed class ApiGreska : Exception
    {
        public int Status { get; }
        public ApiGreska(int status, string poruka) : base(poruka) { Status = status; }
    }

    /// <summary>
    /// v3.2 (PROMPT_v3.2 tačka 0.1): klijent za Claude Messages API preko <see cref="HttpClient"/>, bez NuGet paketa „Anthropic“
    /// (vuče System.Text.Json 10 i Microsoft.Extensions.AI – previše za .NET 4.6.2 x86).
    /// - POST https://api.anthropic.com/v1/messages; zaglavlja x-api-key, anthropic-version: 2023-06-01, content-type: application/json;
    /// - slika strane kao base64 „image“ blok; system prompt sa cache_control (prompt caching);
    /// - TLS 1.2 eksplicitno; timeout; najviše 2 ponavljanja na 429/5xx (i mrežnu grešku / isteklo vreme), pa izuzetak → lokalni OCR;
    /// - ključ se nikad ne upisuje u log ni u izuzetak (<see cref="Maskiraj"/>).
    /// </summary>
    internal sealed class ApiKlijentHttp : IApiKlijent, IDisposable
    {
        public const string PodrazumevaniUrl = "https://api.anthropic.com/v1/messages";
        public const string Verzija = "2023-06-01";

        private readonly string kljuc;
        private readonly string url;
        private readonly HttpClient http;
        public int MaxTokena = 4096;
        public int MaxPonavljanja = 2;
        /// <summary>Pauza pre ponavljanja (pokušaj 1, 2; retry-after sa servera ako ga ima). Testovi je postavljaju na nulu.</summary>
        public Func<int, TimeSpan?, TimeSpan> Pauza = (pokusaj, retryAfter) =>
            retryAfter.HasValue && retryAfter.Value > TimeSpan.Zero ? (retryAfter.Value > TimeSpan.FromSeconds(30) ? TimeSpan.FromSeconds(30) : retryAfter.Value) : TimeSpan.FromSeconds(pokusaj == 1 ? 2 : 6);
        /// <summary>Broj HTTP zahteva (za testove i brojač).</summary>
        public int Zahteva { get; private set; }

        public ApiKlijentHttp(string kljuc, TimeSpan timeout, string url = null)
        {
            if (string.IsNullOrWhiteSpace(kljuc)) throw new ArgumentException("API ključ nije podešen.");
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            this.kljuc = kljuc.Trim();
            this.url = string.IsNullOrWhiteSpace(url) ? PodrazumevaniUrl : url;
            http = new HttpClient { Timeout = timeout };
        }

        public static ApiKlijentHttp Iz(AgentConfig cfg) =>
            new ApiKlijentHttp(cfg.ApiKljuc, TimeSpan.FromSeconds(cfg.ApiTimeoutSekundi), cfg.ApiUrl) { MaxTokena = cfg.ApiMaxTokena };

        public void Dispose() => http.Dispose();

        /// <summary>Čitanje strane: slika (PNG) + uputstvo; sistemsko uputstvo se kešira.</summary>
        public ApiOdgovor Procitaj(byte[] png, string sistem, string uputstvo, string model)
        {
            var sadrzaj = new JArray
            {
                new JObject { ["type"] = "image", ["source"] = new JObject { ["type"] = "base64", ["media_type"] = MediaTip(png), ["data"] = Convert.ToBase64String(png) } },
                new JObject { ["type"] = "text", ["text"] = uputstvo ?? "" },
            };
            return Posalji(Telo(model, sistem, sadrzaj, MaxTokena));
        }

        /// <summary>Probni poziv bez dokumenta: kratak tekstualni upit. Vraća null kad je uspešan, inače opis greške (HTTP kod i poruka, bez ključa).</summary>
        public string Proba(string model)
        {
            try
            {
                var o = Posalji(Telo(model, null, new JArray { new JObject { ["type"] = "text", ["text"] = "Odgovori samo: OK" } }, 16));
                return o.Ulaz > 0 || o.Tekst.Length > 0 ? null : "odgovor bez sadržaja";
            }
            catch (ApiGreska g) { return g.Message; }
        }

        internal static JObject Telo(string model, string sistem, JArray sadrzaj, int maxTokena)
        {
            var t = new JObject
            {
                ["model"] = model,
                ["max_tokens"] = maxTokena,
                ["messages"] = new JArray { new JObject { ["role"] = "user", ["content"] = sadrzaj } },
            };
            if (!string.IsNullOrEmpty(sistem))
                t["system"] = new JArray { new JObject { ["type"] = "text", ["text"] = sistem, ["cache_control"] = new JObject { ["type"] = "ephemeral" } } };
            return t;
        }

        /// <summary>v3.8.3 (B14, UID 5201): tip slike po sadržaju fajla, ne po ekstenziji – GIF poslat kao image/png vraća grešku 400.</summary>
        internal static string MediaTip(byte[] b)
        {
            if (b != null && b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8) return "image/jpeg";
            if (b != null && b.Length > 5 && b[0] == 'G' && b[1] == 'I' && b[2] == 'F' && b[3] == '8') return "image/gif";
            if (b != null && b.Length > 11 && b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F' && b[8] == 'W' && b[9] == 'E' && b[10] == 'B' && b[11] == 'P') return "image/webp";
            return "image/png";
        }

        private ApiOdgovor Posalji(JObject telo)
        {
            var json = telo.ToString(Newtonsoft.Json.Formatting.None);
            for (var pokusaj = 0; ; pokusaj++)
            {
                int status; string odgovor; TimeSpan? retryAfter = null;
                try
                {
                    using (var zahtev = new HttpRequestMessage(HttpMethod.Post, url))
                    {
                        zahtev.Headers.TryAddWithoutValidation("x-api-key", kljuc);
                        zahtev.Headers.TryAddWithoutValidation("anthropic-version", Verzija);
                        zahtev.Content = new StringContent(json, Encoding.UTF8, "application/json");
                        Zahteva++;
                        using (var r = http.SendAsync(zahtev).GetAwaiter().GetResult())
                        {
                            status = (int)r.StatusCode;
                            odgovor = r.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                            if (r.Headers.RetryAfter?.Delta != null) retryAfter = r.Headers.RetryAfter.Delta;
                            else if (r.Headers.RetryAfter?.Date != null) retryAfter = r.Headers.RetryAfter.Date.Value - DateTimeOffset.UtcNow;
                        }
                    }
                }
                catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException || ex is WebException)   // TaskCanceledException = isteklo vreme
                {
                    var opis = ex is OperationCanceledException ? "isteklo vreme (" + (int)http.Timeout.TotalSeconds + " s)" : "mrežna greška: " + Maskiraj(Unutrasnja(ex));
                    if (pokusaj < MaxPonavljanja) { Cekaj(pokusaj + 1, null); continue; }
                    throw new ApiGreska(0, opis);
                }

                if (status >= 200 && status < 300) return Parsiraj(odgovor);
                if ((status == 429 || status >= 500) && pokusaj < MaxPonavljanja) { Cekaj(pokusaj + 1, retryAfter); continue; }
                throw new ApiGreska(status, "HTTP " + status + " " + Maskiraj(PorukaGreske(odgovor)));
            }
        }

        private void Cekaj(int pokusaj, TimeSpan? retryAfter)
        {
            var p = Pauza(pokusaj, retryAfter);
            if (p > TimeSpan.Zero) Thread.Sleep(p);
        }

        private static string Unutrasnja(Exception ex)
        {
            var e = ex; while (e.InnerException != null) e = e.InnerException;
            return e.Message;
        }

        internal static ApiOdgovor Parsiraj(string odgovor)
        {
            JObject o;
            try { o = JObject.Parse(odgovor ?? ""); }
            catch (Exception) { throw new ApiGreska(200, "odgovor API-ja nije JSON"); }
            var tekst = string.Concat((o["content"] as JArray ?? new JArray()).Where(c => (string)c["type"] == "text").Select(c => (string)c["text"] ?? ""));
            var u = o["usage"] as JObject ?? new JObject();
            var r = new ApiOdgovor
            {
                Tekst = tekst,
                StopReason = (string)o["stop_reason"] ?? "",
                Ulaz = (int?)u["input_tokens"] ?? 0,
                Izlaz = (int?)u["output_tokens"] ?? 0,
                KesUpis = (int?)u["cache_creation_input_tokens"] ?? 0,
                KesCitanje = (int?)u["cache_read_input_tokens"] ?? 0,
            };
            if (r.StopReason == "refusal") throw new ApiGreska(200, "model je odbio zahtev (stop_reason refusal)");
            return r;
        }

        /// <summary>Poruka iz tela greške ({"type":"error","error":{"type":…,"message":…}}), bez celog tela.</summary>
        internal static string PorukaGreske(string telo)
        {
            try
            {
                var e = JObject.Parse(telo ?? "")["error"] as JObject;
                if (e != null) return ((string)e["type"] + ": " + (string)e["message"]).Trim(' ', ':');
            }
            catch (Exception) { }
            var t = Regex.Replace(telo ?? "", @"\s+", " ").Trim();
            return t.Length > 200 ? t.Substring(0, 200) + "…" : t;
        }

        /// <summary>Ključ se nikad ne pojavljuje u poruci: tačan ključ i sve što liči na Anthropic ključ (sk-ant-…) se maskira.</summary>
        internal string Maskiraj(string s)
        {
            if (string.IsNullOrEmpty(s)) return s ?? "";
            if (kljuc.Length > 0) s = s.Replace(kljuc, "***");
            return Regex.Replace(s, @"sk-ant-[A-Za-z0-9_\-]+", "sk-ant-***");
        }
    }
}
