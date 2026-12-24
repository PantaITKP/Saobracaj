using System;
using System.Collections.Generic;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Saobracaj.KpKlijent
{
    public enum KpStanje
    {
        Iskljuceno,   // KpServer:Enabled = false ili korisnik odjavljen
        Povezivanje,  // prijava ili povezivanje u toku
        Povezano,     // token važi i brojevi su tačni
        Nedostupno    // server ne odgovara ili je odbio prijavu: ikonice sive, Saobracaj radi normalno
    }

    // Jedna sesija prema serveru kPrevozKP po pokretanju Saobracaja. Sve radi u pozadini: nijedna greška servera
    // ne prikazuje prozor i ne blokira rad (integracija-saobracaj.md, poglavlje 6).
    public sealed partial class KpSesija
    {
        public static readonly KpSesija Instanca = new KpSesija();

        private static readonly TimeSpan ObnoviPre = TimeSpan.FromMinutes(2);
        private static readonly TimeSpan PauzaNedostupan = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan PauzaPovezan = TimeSpan.FromSeconds(60);

        private readonly object brava = new object();
        private readonly SemaphoreSlim obnova = new SemaphoreSlim(1, 1);
        private readonly HashSet<object> vlasnici = new HashSet<object>();
        private KpPodesavanja podesavanja;
        private KpApi api;
        private SynchronizationContext ui;
        private CancellationTokenSource prekid;
        private Task petlja;
        private bool izlazPrijavljen;

        // Podaci tekuće prijave u Saobracaj: samo u memoriji, za ponovni login ako refresh vrati 401 (ugovor 2.2).
        private string korisnikPrijave;
        private string lozinka;
        private bool odbijenaPrijava;

        private string accessToken;
        private DateTimeOffset accessIstice;
        private string refreshToken;

        public KpStanje Stanje { get; private set; }
        public int ChatNeprocitano { get; private set; }
        public int ObavestenjaNeprocitano { get; private set; }
        public KpKorisnik Korisnik { get; private set; }
        public string OpisStanja { get; private set; }

        // Promena stanja ili brojeva; okida se na UI niti (SynchronizationContext iz Pokreni).
        public event EventHandler Promenjeno;

        // Posle odjave: UI zatvara ugrađene prozore, briše kolačiće WebView2 i Windows obaveštenja.
        public event EventHandler Odjavljeno;

        private KpSesija()
        {
            Stanje = KpStanje.Iskljuceno;
            OpisStanja = "";
        }

        public KpPodesavanja Podesavanja
        {
            get
            {
                lock (brava)
                {
                    if (podesavanja == null) podesavanja = KpPodesavanja.Ucitaj();
                    return podesavanja;
                }
            }
        }

        public bool Ukljuceno { get { return Podesavanja.Ukljuceno; } }

        // 021: server je odbio nalog (401/403) – nije u pitanju veza, pa nema ponovnih pokušaja do sledeće prijave u Saobracaj.
        public bool PrijavaOdbijena { get { return odbijenaPrijava; } }

        public bool Aktivna { get { lock (brava) return prekid != null; } }

        public string PrijavljeniKorisnik
        {
            get { var k = Korisnik; return k != null && !string.IsNullOrEmpty(k.Username) ? k.Username : korisnikPrijave; }
        }

        // Poziva se na UI niti posle uspešne prijave u Saobracaj. vlasnik = glavni prozor (MainP):
        // odjava sa servera ide kad se zatvori poslednji vlasnik.
        public void Pokreni(string korisnik, string lozinkaPrijave, object vlasnik)
        {
            if (!Ukljuceno) return;
            korisnik = (korisnik ?? "").Trim();
            if (korisnik.Length == 0) return;
            bool drugiKorisnik;
            lock (brava)
            {
                if (vlasnik != null) vlasnici.Add(vlasnik);
                if (prekid != null && string.Equals(korisnikPrijave, korisnik, StringComparison.OrdinalIgnoreCase)) return;
                drugiKorisnik = prekid != null;
            }
            if (drugiKorisnik) OdjaviSinhrono();

            // Windows obaveštenja: klik otvara ugrađeni prozor; obaveštenja ranije sesije se uklanjaju.
            KpWindowsObavestenja.Pripremi();
            KpWindowsObavestenja.UkloniSve();

            lock (brava)
            {
                ui = SynchronizationContext.Current;
                korisnikPrijave = korisnik;
                lozinka = lozinkaPrijave ?? "";
                odbijenaPrijava = false;
                if (api == null) api = new KpApi(Podesavanja);
                prekid = new CancellationTokenSource();
                CancellationToken ct = prekid.Token;
                if (!izlazPrijavljen)
                {
                    izlazPrijavljen = true;
                    Application.ApplicationExit += (s, e) => OdjaviSinhrono();
                }
                PostaviStanje(KpStanje.Povezivanje, "Povezivanje sa serverom…");
                petlja = Task.Run(() => PetljaAsync(ct));
            }
        }

        // Glavni prozor je zatvoren; kad nema više vlasnika, odjava sa servera (ugovor 2.3).
        public void Zatvoren(object vlasnik)
        {
            bool poslednji;
            lock (brava)
            {
                vlasnici.Remove(vlasnik);
                poslednji = vlasnici.Count == 0 && prekid != null;
            }
            if (poslednji) OdjaviSinhrono();
        }

        // Odjava sa najviše 3 s čekanja (pri zatvaranju Saobracaja); greška servera se samo zapiše.
        public void OdjaviSinhrono()
        {
            try { Task.Run(() => OdjaviAsync()).Wait(TimeSpan.FromSeconds(3)); }
            catch (Exception ex) { KpLog.Zapisi("Odjava: " + KpLog.Opis(ex)); }
        }

        public async Task OdjaviAsync()
        {
            CancellationTokenSource p;
            string rt;
            lock (brava)
            {
                p = prekid;
                prekid = null;
                rt = refreshToken;
                refreshToken = null;
                accessToken = null;
                lozinka = null;
                korisnikPrijave = null;
                Korisnik = null;
                ChatNeprocitano = 0;
                ObavestenjaNeprocitano = 0;
            }
            if (p == null) return;
            p.Cancel();
            await ZaustaviDogadjajeAsync().ConfigureAwait(false);
            if (rt != null && api != null)
            {
                var o = await api.OdjavaAsync(rt).ConfigureAwait(false);
                KpLog.Zapisi("Odjava sa servera: " + o.Opis);
            }
            KpTokenSkladiste.Obrisi();
            PostaviStanje(KpStanje.Iskljuceno, "");
            NaUi(KpUgradjeniProzor.ZatvoriSve);
            Javi(Odjavljeno);
        }

        private async Task PetljaAsync(CancellationToken ct)
        {
            bool stariOdjavljen = false;
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    if (!stariOdjavljen)
                    {
                        stariOdjavljen = true;
                        await OdjaviSacuvaniAsync().ConfigureAwait(false);
                    }
                    string token = await VazeciTokenAsync(null).ConfigureAwait(false);
                    if (ct.IsCancellationRequested) break;
                    if (token != null)
                    {
                        bool dogadjaji = await PoveziDogadjajeAsync(ct).ConfigureAwait(false);
                        if (!dogadjaji || Stanje != KpStanje.Povezano)
                            await OsveziBrojeveAsync().ConfigureAwait(false);
                    }
                }
                catch (Exception ex)
                {
                    if (!ct.IsCancellationRequested)
                    {
                        KpLog.Zapisi("Veza sa serverom: " + KpLog.Opis(ex));
                        PostaviStanje(KpStanje.Nedostupno, "Server nije dostupan");
                    }
                }
                if (odbijenaPrijava) break;
                try { await Task.Delay(Stanje == KpStanje.Povezano ? PauzaPovezan : PauzaNedostupan, ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { break; }
            }
        }

        // Refresh token iz ranijeg pokretanja (npr. posle pada programa) se opoziva, da sesije ne ostaju na serveru.
        private async Task OdjaviSacuvaniAsync()
        {
            string k, rt;
            if (!KpTokenSkladiste.Ucitaj(out k, out rt)) return;
            var o = await api.OdjavaAsync(rt).ConfigureAwait(false);
            if (!o.Nedostupan) KpTokenSkladiste.Obrisi();
        }

        // Važeći access token: obnavlja ga kad ističe za manje od 2 minuta ili kad je poziv sa tokenom "neispravan" vratio 401.
        // Obnova radi samo jedna nit istovremeno (ugovor 2.2). Vraća null ako server nije dostupan ili je odbio prijavu.
        public async Task<string> VazeciTokenAsync(string neispravan)
        {
            await obnova.WaitAsync().ConfigureAwait(false);
            try
            {
                string at, rt, k, l;
                DateTimeOffset istice;
                lock (brava)
                {
                    if (prekid == null) return null;
                    at = accessToken; istice = accessIstice; rt = refreshToken; k = korisnikPrijave; l = lozinka;
                }
                if (at != null && at != neispravan && istice - DateTimeOffset.UtcNow > ObnoviPre) return at;

                if (rt != null)
                {
                    var o = await api.ObnoviAsync(rt).ConfigureAwait(false);
                    if (o.Uspeh && o.Podaci != null && !string.IsNullOrEmpty(o.Podaci.AccessToken))
                    {
                        PostaviTokene(o.Podaci);
                        return o.Podaci.AccessToken;
                    }
                    if (o.Nedostupan)
                    {
                        PostaviStanje(KpStanje.Nedostupno, "Server nije dostupan");
                        return null;
                    }
                    KpLog.Zapisi("Obnova tokena: " + o.Opis + "; ponovna prijava.");
                    lock (brava) { refreshToken = null; accessToken = null; }
                    KpTokenSkladiste.Obrisi();
                }

                if (odbijenaPrijava || string.IsNullOrEmpty(k) || l == null) return null;
                var p = await api.PrijavaAsync(k, l).ConfigureAwait(false);
                if (p.Uspeh && p.Podaci != null && !string.IsNullOrEmpty(p.Podaci.AccessToken))
                {
                    PostaviTokene(p.Podaci);
                    KpLog.Zapisi("Prijava na server: " + k + " (" + (p.Podaci.User != null ? p.Podaci.User.Role : "") + ")");
                    return p.Podaci.AccessToken;
                }
                if (p.Status == HttpStatusCode.Unauthorized || p.Status == HttpStatusCode.Forbidden)
                {
                    // Pogrešni podaci ili korisnik bez zaposlenog: bez novih pokušaja do sledeće prijave u Saobracaj.
                    odbijenaPrijava = true;
                    lock (brava) lozinka = null;
                    KpLog.Zapisi("Prijava na server odbijena za " + k + ": " + p.Opis);
                    // 021: korisnik je u Saobracaj već ušao ovom lozinkom, pa 401 („Pogrešno korisničko ime ili lozinka“) najčešće znači
                    // nalog bez zaposlenog (Korisnici.DeSifra prazno: server ga čita kroz JOIN sa Delavci i ne nalazi).
                    PostaviStanje(KpStanje.Nedostupno, p.Status == HttpStatusCode.Unauthorized || string.IsNullOrEmpty(p.Poruka)
                        ? "Server nije prihvatio ovaj nalog. Proverite da li je korisnik povezan sa zaposlenim."
                        : p.Poruka);
                    return null;
                }
                if (Stanje != KpStanje.Nedostupno) KpLog.Zapisi("Prijava na server: " + p.Opis);
                PostaviStanje(KpStanje.Nedostupno, (int)p.Status == 429 ? p.Poruka : "Server nije dostupan");
                return null;
            }
            finally
            {
                obnova.Release();
            }
        }

        private void PostaviTokene(KpTokeni t)
        {
            lock (brava)
            {
                if (prekid == null)
                {
                    // Odgovor je stigao posle odjave: taj token se ne čuva, nego odmah opoziva.
                    KpApi a = api;
                    string rt = t.RefreshToken;
                    if (a != null && rt != null) Task.Run(() => a.OdjavaAsync(rt));
                    return;
                }
                accessToken = t.AccessToken;
                accessIstice = t.AccessTokenExpiresAt;
                refreshToken = t.RefreshToken;
                if (t.User != null) Korisnik = t.User;
            }
            try { KpTokenSkladiste.Sacuvaj(PrijavljeniKorisnik, t.RefreshToken); }
            catch (Exception ex) { KpLog.Zapisi("Token nije sacuvan (DPAPI): " + KpLog.Opis(ex)); }
        }

        // Poziv sa tokenom; na 401 jednom obnovi token i ponovi (ugovor 2.2).
        internal async Task<KpOdgovor<T>> SaTokenomAsync<T>(Func<string, Task<KpOdgovor<T>>> poziv)
        {
            string token = await VazeciTokenAsync(null).ConfigureAwait(false);
            // 021: stanje i razlog je već postavio VazeciTokenAsync; Status 0 bi ga prepisao sa „Server nije dostupan“.
            if (token == null) return new KpOdgovor<T> { Status = HttpStatusCode.Unauthorized, Poruka = "nema tokena" };
            var o = await poziv(token).ConfigureAwait(false);
            if (o.Status != HttpStatusCode.Unauthorized) return o;
            token = await VazeciTokenAsync(token).ConfigureAwait(false);
            if (token == null) return o;
            return await poziv(token).ConfigureAwait(false);
        }

        public async Task OsveziBrojeveAsync()
        {
            if (!Aktivna) return;
            var o = await SaTokenomAsync(t => api.BrojeviAsync(t)).ConfigureAwait(false);
            if (o.Uspeh && o.Podaci != null)
            {
                PostaviBrojeve(o.Podaci.ChatUnread, o.Podaci.NotificationsUnread);
                UskladiObavestenjaSaBrojevima(o.Podaci.ChatUnread, o.Podaci.NotificationsUnread);
                // Kružići su u boji samo dok radi i veza sa hubom (ugovor 4.3: dok nema veze, ikonice su sive).
                if (HubPovezan) PostaviStanje(KpStanje.Povezano, "");
                else PostaviStanje(KpStanje.Nedostupno, "Povezivanje sa serverom…");
            }
            else if (o.Nedostupan)
            {
                if (Stanje != KpStanje.Nedostupno) KpLog.Zapisi("Brojevi: " + o.Opis);
                PostaviStanje(KpStanje.Nedostupno, "Server nije dostupan");
            }
            else
            {
                KpLog.Zapisi("Brojevi: " + o.Opis);
            }
        }

        internal void PostaviBrojeve(int? chat, int? obavestenja)
        {
            bool promena = false;
            lock (brava)
            {
                if (chat.HasValue && chat.Value != ChatNeprocitano) { ChatNeprocitano = Math.Max(0, chat.Value); promena = true; }
                if (obavestenja.HasValue && obavestenja.Value != ObavestenjaNeprocitano) { ObavestenjaNeprocitano = Math.Max(0, obavestenja.Value); promena = true; }
            }
            if (promena) Javi(Promenjeno);
        }

        internal void PostaviStanje(KpStanje stanje, string opis)
        {
            bool promena;
            lock (brava)
            {
                if (stanje != KpStanje.Iskljuceno && prekid == null) return;
                promena = Stanje != stanje || OpisStanja != (opis ?? "");
                Stanje = stanje;
                OpisStanja = opis ?? "";
            }
            if (promena) Javi(Promenjeno);
        }

        // Adresa ugrađene stranice preko jednokratnog koda (ugovor 3.1); kod se traži neposredno pre otvaranja.
        public async Task<string> AdresaUgradjeneAsync(string returnUrl)
        {
            if (!Aktivna) return null;
            var o = await SaTokenomAsync(t => api.WebSesijaAsync(t, returnUrl)).ConfigureAwait(false);
            if (o.Uspeh && o.Podaci != null && !string.IsNullOrEmpty(o.Podaci.Url))
                return Podesavanja.BaseUrl + (o.Podaci.Url.StartsWith("/") ? "" : "/") + o.Podaci.Url;
            KpLog.Zapisi("Jednokratni kod (" + returnUrl + "): " + o.Opis);
            if (o.Nedostupan) PostaviStanje(KpStanje.Nedostupno, "Server nije dostupan");
            return null;
        }

        internal KpApi Api { get { return api; } }

        internal void Javi(EventHandler dogadjaj)
        {
            if (dogadjaj == null) return;
            SynchronizationContext kontekst;
            lock (brava) kontekst = ui;
            if (kontekst != null)
                kontekst.Post(_ => { try { dogadjaj(this, EventArgs.Empty); } catch (Exception ex) { KpLog.Zapisi("UI dogadjaj: " + KpLog.Opis(ex)); } }, null);
            else
                try { dogadjaj(this, EventArgs.Empty); } catch (Exception ex) { KpLog.Zapisi("Dogadjaj: " + KpLog.Opis(ex)); }
        }

        internal void NaUi(Action akcija)
        {
            SynchronizationContext kontekst;
            lock (brava) kontekst = ui;
            SendOrPostCallback c = _ => { try { akcija(); } catch (Exception ex) { KpLog.Zapisi("UI: " + KpLog.Opis(ex)); } };
            if (kontekst != null) kontekst.Post(c, null); else c(null);
        }
    }
}
