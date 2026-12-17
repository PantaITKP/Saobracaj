using System;
using System.Collections.Concurrent;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.SignalR.Client;

namespace Saobracaj.KpKlijent
{
    // Događaji u realnom vremenu (ugovor poglavlje 4): hub /hubs/chat?fg=0, token iz AccessTokenProvider,
    // automatsko ponovno povezivanje; posle prekida se brojevi čitaju ponovo (4.3).
    public sealed partial class KpSesija
    {
        private HubConnection hub;
        private readonly ConcurrentDictionary<string, string> imena = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private bool HubPovezan
        {
            get { var h = hub; return h != null && h.State == HubConnectionState.Connected; }
        }

        // Vraća true dok je veza sa hubom uspostavljena; inače pokušava da je uspostavi (poziva se iz petlje na 30–60 s).
        private async Task<bool> PoveziDogadjajeAsync(CancellationToken ct)
        {
            HubConnection h;
            lock (brava)
            {
                if (hub == null) hub = NapraviHub();
                h = hub;
            }
            if (h.State == HubConnectionState.Connected) return true;
            if (h.State != HubConnectionState.Disconnected) return false; // automatsko ponovno povezivanje je u toku
            try
            {
                await h.StartAsync(ct).ConfigureAwait(false);
                KpLog.Zapisi("Veza sa hubom uspostavljena.");
                await OsveziBrojeveAsync().ConfigureAwait(false);
                return true;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                string opis = KpLog.Opis(ex);
                if ((ex.Message ?? "").Contains("401"))
                {
                    // Nevažeći token: obnova (2.2), pa sledeći pokušaj iz petlje.
                    string t;
                    lock (brava) t = accessToken;
                    await VazeciTokenAsync(t).ConfigureAwait(false);
                    opis += " 401";
                }
                if (Stanje != KpStanje.Nedostupno) KpLog.Zapisi("Veza sa hubom: " + opis);
                PostaviStanje(KpStanje.Nedostupno, "Server nije dostupan");
                return false;
            }
        }

        private HubConnection NapraviHub()
        {
            HubConnection h = new HubConnectionBuilder()
                .WithUrl(Podesavanja.BaseUrl + "/hubs/chat?fg=0", o => o.AccessTokenProvider = () => VazeciTokenAsync(null))
                .WithAutomaticReconnect(new[] { TimeSpan.Zero, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30) })
                .Build();

            h.On<JsonElement>("message", m => Bezbedno("message", () => NaPoruku(m)));
            h.On<JsonElement>("unread", u => Bezbedno("unread", () => PostaviBrojeve(Broj(u, "total"), null)));
            h.On<JsonElement>("notifications", n => Bezbedno("notifications", () => NaObavestenje(n)));
            h.On<JsonElement>("procitano", p => Bezbedno("procitano", () => NaProcitano(p)));

            h.Reconnecting += ex =>
            {
                PostaviStanje(KpStanje.Nedostupno, "Veza sa serverom je prekinuta");
                return Task.FromResult(0);
            };
            h.Reconnected += id =>
            {
                KpLog.Zapisi("Veza sa hubom ponovo uspostavljena.");
                return OsveziBrojeveAsync();
            };
            // Posle neuspelih automatskih pokušaja (ili kad server zatvori vezu zbog isteka tokena) petlja ponovo zove StartAsync.
            h.Closed += ex =>
            {
                if (Aktivna)
                {
                    KpLog.Zapisi("Veza sa hubom zatvorena" + (ex == null ? "" : ": " + KpLog.Opis(ex)));
                    PostaviStanje(KpStanje.Nedostupno, "Server nije dostupan");
                }
                return Task.FromResult(0);
            };
            return h;
        }

        private async Task ZaustaviDogadjajeAsync()
        {
            HubConnection h;
            lock (brava) { h = hub; hub = null; }
            if (h == null) return;
            try
            {
                using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2)))
                    await h.StopAsync(cts.Token).ConfigureAwait(false);
            }
            catch (Exception ex) { KpLog.Zapisi("Zatvaranje veze sa hubom: " + KpLog.Opis(ex)); }
            try { await h.DisposeAsync().ConfigureAwait(false); }
            catch { }
        }

        // „message” (4.1): Windows obaveštenje samo kad poruka nije od prijavljenog korisnika.
        private void NaPoruku(JsonElement m)
        {
            string od = Tekst(m, "from");
            string tekst = Tekst(m, "text") ?? "";
            string ja = PrijavljeniKorisnik;
            if (string.IsNullOrEmpty(od) || string.Equals(od, ja, StringComparison.OrdinalIgnoreCase)) return;
            _ = Task.Run(async () =>
            {
                string ime = await ImeKorisnikaAsync(od).ConfigureAwait(false);
                NaUi(() => KpWindowsObavestenja.Poruka(od, "Nova poruka od " + ime, Pocetak(tekst, 100)));
            });
        }

        // „notifications” (4.1): unread je uvek tačan broj; added je popunjen samo za novo obaveštenje.
        private void NaObavestenje(JsonElement n)
        {
            PostaviBrojeve(null, Broj(n, "unread"));
            JsonElement a;
            if (!n.TryGetProperty("added", out a) || a.ValueKind != JsonValueKind.Object) return;
            JsonElement procitano;
            if (a.TryGetProperty("read", out procitano) && procitano.ValueKind == JsonValueKind.True) return;
            int? id = Broj(a, "id");
            if (!id.HasValue) return;
            string naslov = Tekst(a, "title");
            if (string.IsNullOrWhiteSpace(naslov)) naslov = "Novo obaveštenje";
            string pregled = Tekst(a, "preview");
            if (string.IsNullOrWhiteSpace(pregled)) pregled = Pocetak(Tekst(a, "text") ?? "", 100);
            string vrsta = (Tekst(a, "kind") ?? "").ToLowerInvariant();
            // 009 (ugovor 10.5): turnus i zahtevi (turnuspromena, turnuszahtev, turnusodgovor, odsustvozahtev, odsustvoodgovor) su visokog prioriteta.
            bool vazno = vrsta == "naredba" || vrsta.StartsWith("turnus") || vrsta.StartsWith("odsustvo");
            int broj = id.Value;
            NaUi(() =>
            {
                KpWindowsObavestenja.Obavestenje(broj, naslov, pregled, vazno, vrsta);
                KpWindowsObavestenja.JaviStiglo(broj, vrsta);
            });
        }

        // „procitano” (ugovor 4.4): pročitano na jednom uređaju → Windows obaveštenje sa istom oznakom nestaje (i iz Centra obaveštenja).
        // Kružiće ne računa (unread / notifications su već stigli). Isti tag može da stigne više puta: uklanjanje nepostojećeg ne radi ništa.
        private void NaProcitano(JsonElement p)
        {
            string oznaka = OznakaProcitanog(p);
            if (string.IsNullOrEmpty(oznaka)) return;
            KpWindowsObavestenja.Ukloni(oznaka);
        }

        internal static string OznakaProcitanog(JsonElement p)
        {
            string oznaka = Tekst(p, "tag");
            if (!string.IsNullOrWhiteSpace(oznaka)) return oznaka.Trim();
            // Rezerva ako tag izostane: oznaka iz type + user / id (ista šema).
            string tip = Tekst(p, "type");
            if (tip == "chat")
            {
                string korisnik = Tekst(p, "user");
                return string.IsNullOrWhiteSpace(korisnik) ? null : KpWindowsObavestenja.OznakaCeta(korisnik);
            }
            if (tip == "obav")
            {
                int? id = Broj(p, "id");
                return id.HasValue ? KpWindowsObavestenja.OznakaObavestenja(id.Value) : null;
            }
            return null;
        }

        // Posle (ponovnog) povezivanja događaji iz vremena prekida nisu stigli (4.3): kad je broj 0, nema nepročitanih,
        // pa se uklanjaju sva obaveštenja te vrste.
        internal void UskladiObavestenjaSaBrojevima(int chat, int obavestenja)
        {
            if (chat == 0) KpWindowsObavestenja.UkloniVrstu(KpWindowsObavestenja.PrefiksCet);
            if (obavestenja == 0) KpWindowsObavestenja.UkloniVrstu(KpWindowsObavestenja.PrefiksObavestenja);
        }

        // Ime pošiljaoca: GET /api/chat/users/{username} (displayName), pamti se; bez odgovora korisničko ime.
        private async Task<string> ImeKorisnikaAsync(string korisnik)
        {
            string ime;
            if (imena.TryGetValue(korisnik, out ime)) return ime;
            try
            {
                var o = await SaTokenomAsync(t => api.KorisnikCetaAsync(t, korisnik)).ConfigureAwait(false);
                if (o.Uspeh && o.Podaci != null && !string.IsNullOrWhiteSpace(o.Podaci.DisplayName))
                {
                    imena[korisnik] = o.Podaci.DisplayName.Trim();
                    return imena[korisnik];
                }
            }
            catch (Exception ex) { KpLog.Zapisi("Ime korisnika ceta: " + KpLog.Opis(ex)); }
            return korisnik;
        }

        private static void Bezbedno(string dogadjaj, Action akcija)
        {
            try { akcija(); }
            catch (Exception ex) { KpLog.Zapisi("Dogadjaj " + dogadjaj + ": " + KpLog.Opis(ex)); }
        }

        internal static string Tekst(JsonElement r, string ime)
        {
            JsonElement v;
            return r.ValueKind == JsonValueKind.Object && r.TryGetProperty(ime, out v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        }

        internal static int? Broj(JsonElement r, string ime)
        {
            JsonElement v;
            int n;
            return r.ValueKind == JsonValueKind.Object && r.TryGetProperty(ime, out v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out n) ? n : (int?)null;
        }

        internal static string Pocetak(string tekst, int najvise)
        {
            tekst = (tekst ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            return tekst.Length <= najvise ? tekst : tekst.Substring(0, najvise - 1).TrimEnd() + "…";
        }
    }
}
