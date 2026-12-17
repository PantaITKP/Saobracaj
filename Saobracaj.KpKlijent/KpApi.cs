using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace Saobracaj.KpKlijent
{
    // Pozivi REST dela ugovora (integracija-saobracaj.md, poglavlja 2 i 3.1). Svaki poziv ima timeout iz podešavanja.
    // Mrežna greška ili timeout se vraćaju kao Status = 0 (server nedostupan), bez izuzetka.
    public sealed class KpApi : IDisposable
    {
        internal static readonly JsonSerializerOptions Json = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true
        };

        private readonly HttpClient http;

        public KpApi(KpPodesavanja podesavanja)
        {
            http = new HttpClient { BaseAddress = new Uri(podesavanja.BaseUrl + "/"), Timeout = podesavanja.Timeout };
            http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        }

        public static string Uredjaj
        {
            get
            {
                string verzija = "";
                try
                {
                    var asm = System.Reflection.Assembly.GetEntryAssembly();
                    if (asm != null) verzija = asm.GetName().Version.ToString();
                }
                catch { }
                string opis = Environment.MachineName + ", Saobracaj " + verzija;
                return opis.Length > 200 ? opis.Substring(0, 200) : opis;
            }
        }

        public Task<KpOdgovor<KpTokeni>> PrijavaAsync(string korisnik, string lozinka)
        {
            return PosaljiAsync<KpTokeni>(HttpMethod.Post, "api/desktop/auth/login", null,
                new { username = korisnik, password = lozinka, device = Uredjaj });
        }

        public Task<KpOdgovor<KpTokeni>> ObnoviAsync(string refreshToken)
        {
            return PosaljiAsync<KpTokeni>(HttpMethod.Post, "api/desktop/auth/refresh", null,
                new { refreshToken = refreshToken, device = Uredjaj });
        }

        public Task<KpOdgovor<object>> OdjavaAsync(string refreshToken)
        {
            return PosaljiAsync<object>(HttpMethod.Post, "api/desktop/auth/logout", null, new { refreshToken = refreshToken });
        }

        public Task<KpOdgovor<KpBrojevi>> BrojeviAsync(string accessToken)
        {
            return PosaljiAsync<KpBrojevi>(HttpMethod.Get, "api/desktop/counts", accessToken, null);
        }

        public Task<KpOdgovor<KpWebSesija>> WebSesijaAsync(string accessToken, string returnUrl)
        {
            return PosaljiAsync<KpWebSesija>(HttpMethod.Post, "api/desktop/auth/web-session", accessToken, new { returnUrl = returnUrl });
        }

        public Task<KpOdgovor<KpKorisnikCeta>> KorisnikCetaAsync(string accessToken, string korisnik)
        {
            return PosaljiAsync<KpKorisnikCeta>(HttpMethod.Get, "api/chat/users/" + Uri.EscapeDataString(korisnik), accessToken, null);
        }

        private async Task<KpOdgovor<T>> PosaljiAsync<T>(HttpMethod metod, string putanja, string accessToken, object telo) where T : class
        {
            var odgovor = new KpOdgovor<T>();
            try
            {
                using (var zahtev = new HttpRequestMessage(metod, putanja))
                {
                    if (accessToken != null)
                        zahtev.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
                    if (telo != null)
                        zahtev.Content = new StringContent(JsonSerializer.Serialize(telo, Json), Encoding.UTF8, "application/json");
                    using (HttpResponseMessage r = await http.SendAsync(zahtev).ConfigureAwait(false))
                    {
                        odgovor.Status = r.StatusCode;
                        string tekst = r.Content == null ? "" : await r.Content.ReadAsStringAsync().ConfigureAwait(false);
                        if (r.IsSuccessStatusCode)
                        {
                            if (typeof(T) != typeof(object) && !string.IsNullOrWhiteSpace(tekst))
                                odgovor.Podaci = JsonSerializer.Deserialize<T>(tekst, Json);
                        }
                        else
                        {
                            odgovor.Poruka = PorukaGreske(tekst);
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException || ex is OperationCanceledException || ex is WebException || ex is JsonException)
            {
                odgovor.Status = 0;
                odgovor.Greska = KpLog.Opis(ex);
            }
            return odgovor;
        }

        private static string PorukaGreske(string tekst)
        {
            try
            {
                using (JsonDocument d = JsonDocument.Parse(tekst))
                {
                    JsonElement m;
                    if (d.RootElement.ValueKind == JsonValueKind.Object && d.RootElement.TryGetProperty("message", out m) && m.ValueKind == JsonValueKind.String)
                        return m.GetString();
                }
            }
            catch { }
            return "";
        }

        public void Dispose()
        {
            http.Dispose();
        }
    }

    public sealed class KpOdgovor<T>
    {
        public HttpStatusCode Status { get; set; }
        public T Podaci { get; set; }
        public string Poruka { get; set; }
        public string Greska { get; set; }
        public bool Uspeh { get { return (int)Status >= 200 && (int)Status < 300; } }
        public bool Nedostupan { get { return Status == 0 || (int)Status >= 500; } }

        // Za log: status i poruka servera (poruke servera nikad ne sadrže lozinku ni token).
        public string Opis
        {
            get { return Status == 0 ? "server nedostupan (" + Greska + ")" : ((int)Status).ToString() + (string.IsNullOrEmpty(Poruka) ? "" : " " + Poruka); }
        }
    }

    public sealed class KpTokeni
    {
        public string AccessToken { get; set; }
        public DateTimeOffset AccessTokenExpiresAt { get; set; }
        public string RefreshToken { get; set; }
        public DateTimeOffset RefreshTokenExpiresAt { get; set; }
        public KpKorisnik User { get; set; }
    }

    public sealed class KpKorisnik
    {
        public string Username { get; set; }
        public int EmployeeId { get; set; }
        public string FullName { get; set; }
        public string FirstName { get; set; }
        public string Role { get; set; }
    }

    public sealed class KpBrojevi
    {
        public int ChatUnread { get; set; }
        public int NotificationsUnread { get; set; }
    }

    public sealed class KpWebSesija
    {
        public string Code { get; set; }
        public string Url { get; set; }
    }

    public sealed class KpKorisnikCeta
    {
        public string Username { get; set; }
        public string DisplayName { get; set; }
        public bool Online { get; set; }
    }
}
