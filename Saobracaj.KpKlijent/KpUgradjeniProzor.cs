using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Saobracaj.KpKlijent
{
    public enum KpVrstaProzora
    {
        Cet,
        Obavestenja
    }

    // Ugrađeni čet ili obaveštenja (WebView2, ugovor poglavlje 3). Jedan prozor po vrsti: ponovni klik ga samo aktivira.
    // Stranica se otvara preko jednokratnog koda koji se traži neposredno pre otvaranja (3.1).
    public sealed class KpUgradjeniProzor : Form
    {
        private static readonly Dictionary<KpVrstaProzora, KpUgradjeniProzor> Otvoreni = new Dictionary<KpVrstaProzora, KpUgradjeniProzor>();
        private static readonly TimeSpan RazmakObnove = TimeSpan.FromSeconds(30);
        private const string LinkWebView2 = "https://developer.microsoft.com/microsoft-edge/webview2/";

        private readonly KpVrstaProzora vrsta;
        private readonly Label poruka;
        private readonly LinkLabel link;
        private readonly Button ponovo;
        private WebView2 pregledac;
        private bool spreman;
        private bool ucitavanje;
        private string sledeciUpit;
        private DateTime poslednjaObnova = DateTime.MinValue;

        // 008 (ugovor 4.5): poslednji kp-chat-view stranice četa – otvorena konverzacija (malim slovima, null = lista)
        // i da li je stranica aktivna. Pamti se samo dok je prozor otvoren.
        private bool imaPogled;
        private string pogledKorisnik;
        private bool pogledAktivan;
        private bool? poslataAktivnost;

        public static Icon IkonaProzora { get; set; }

        // 012: „Otvori zahtev” na /embed/obavestenja (kp-open-request { vrsta: "odsustvo" | "turnus", id }).
        // Saobracaj otvara svoju formu za odlučivanje na tom zahtevu: (vrsta malim slovima, ID zahteva) → true = obrađeno.
        public static Func<string, int, bool> OtvoriZahtev;

        private KpUgradjeniProzor(KpVrstaProzora vrsta)
        {
            this.vrsta = vrsta;
            Text = vrsta == KpVrstaProzora.Cet ? "Čet" : "Obaveštenja";
            StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(900, 600);
            MinimumSize = new Size(420, 360);
            FormBorderStyle = FormBorderStyle.Sizable;
            ShowInTaskbar = true;
            BackColor = Color.White;
            if (IkonaProzora != null) Icon = IkonaProzora;

            poruka = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Segoe UI", 11f),
                ForeColor = Color.FromArgb(0x79, 0x1a, 0x28),
                Text = "Učitavanje…"
            };
            link = new LinkLabel { Dock = DockStyle.Bottom, Height = 40, TextAlign = ContentAlignment.MiddleCenter, Visible = false, Text = LinkWebView2 };
            link.LinkClicked += (s, e) => OtvoriUBrowseru(LinkWebView2);
            ponovo = new Button { Text = "Pokušaj ponovo", Dock = DockStyle.Bottom, Height = 36, Visible = false };
            ponovo.Click += (s, e) => { _ = UcitajAsync(sledeciUpit); };
            Controls.Add(poruka);
            Controls.Add(ponovo);
            Controls.Add(link);
            // Stranica označava pročitano tek kad ima fokus (document.hasFocus), pa fokus ide u WebView2 čim je prozor aktivan.
            Activated += (s, e) => { FokusUStranicu(); JaviAktivnost(); };
            // 008 (4.5): stranica za „aktivno” koristi kp-host-active, pa server (tihi push) i Saobracaj isto ocenjuju.
            Deactivate += (s, e) => JaviAktivnost(false, false);
            Resize += (s, e) => JaviAktivnost();
        }

        private bool AktivanProzor()
        {
            return !IsDisposed && Visible && WindowState != FormWindowState.Minimized && Form.ActiveForm == this
                && GetForegroundWindow() == Handle;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        // kp-host-active (3.2, 4.5): samo za čet, samo kad se vrednost promeni (i uvek posle kp-ready).
        private void JaviAktivnost(bool uvek = false, bool? vrednost = null)
        {
            if (vrsta != KpVrstaProzora.Cet || !spreman || pregledac == null || pregledac.CoreWebView2 == null) return;
            bool aktivan = vrednost ?? AktivanProzor();
            if (!uvek && poslataAktivnost == aktivan) return;
            try
            {
                pregledac.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "kp-host-active", active = aktivan }));
                poslataAktivnost = aktivan;
            }
            catch (Exception ex) { KpLog.Zapisi("kp-host-active: " + KpLog.Opis(ex)); }
        }

        // 008 (4.5): da li korisnik upravo gleda konverzaciju sa pošiljaocem – prozor četa je otvoren i aktivan, a poslednji
        // kp-chat-view ima user = pošiljalac i active = true. Tada nema Windows obaveštenja ni zvuka.
        // Stranica bez kp-chat-view (server pre 008): kao u 007, aktivan prozor četa = poruka se vidi.
        public static bool VidiKonverzaciju(string posiljalac)
        {
            KpUgradjeniProzor p;
            if (!Otvoreni.TryGetValue(KpVrstaProzora.Cet, out p) || !p.AktivanProzor()) return false;
            if (!p.imaPogled) return true;
            return p.pogledAktivan && !string.IsNullOrEmpty(p.pogledKorisnik)
                && string.Equals(p.pogledKorisnik.Trim(), (posiljalac ?? "").Trim(), StringComparison.OrdinalIgnoreCase);
        }

        private void FokusUStranicu()
        {
            try
            {
                if (pregledac != null && pregledac.Visible && !pregledac.IsDisposed) pregledac.Focus();
            }
            catch { }
        }

        public static string ReturnUrl(KpVrstaProzora vrsta, string upit)
        {
            string strana = vrsta == KpVrstaProzora.Cet ? "/embed/chat" : "/embed/obavestenja";
            return string.IsNullOrEmpty(upit) ? strana : strana + "?" + upit;
        }

        // Otvara (ili aktivira) prozor. upit: npr. "chat=pera.peric" ili "notification=72".
        public static void Otvori(KpVrstaProzora vrsta, string upit, IWin32Window vlasnik)
        {
            KpUgradjeniProzor p;
            if (Otvoreni.TryGetValue(vrsta, out p) && !p.IsDisposed)
            {
                if (p.WindowState == FormWindowState.Minimized) p.WindowState = FormWindowState.Normal;
                p.Show();
                p.Activate();
                if (!string.IsNullOrEmpty(upit)) p.OtvoriStavku(upit);
                return;
            }
            p = new KpUgradjeniProzor(vrsta);
            Otvoreni[vrsta] = p;
            p.FormClosed += (s, e) => { KpUgradjeniProzor x; if (Otvoreni.TryGetValue(vrsta, out x) && x == p) Otvoreni.Remove(vrsta); };
            p.Show();
            _ = p.PokreniAsync(upit);
        }

        public static bool JeOtvoren(KpVrstaProzora vrsta)
        {
            KpUgradjeniProzor p;
            return Otvoreni.TryGetValue(vrsta, out p) && !p.IsDisposed && p.Visible;
        }

        public static bool JeAktivan(KpVrstaProzora vrsta)
        {
            KpUgradjeniProzor p;
            return Otvoreni.TryGetValue(vrsta, out p) && !p.IsDisposed && p.Visible && Form.ActiveForm == p
                && p.WindowState != FormWindowState.Minimized;
        }

        // Posle odjave: brisanje kolačića (3.5) i zatvaranje svih ugrađenih prozora.
        public static void ZatvoriSve()
        {
            foreach (KpUgradjeniProzor p in new List<KpUgradjeniProzor>(Otvoreni.Values))
            {
                try
                {
                    if (p.spreman && p.pregledac != null && p.pregledac.CoreWebView2 != null)
                        p.pregledac.CoreWebView2.CookieManager.DeleteAllCookies();
                }
                catch (Exception ex) { KpLog.Zapisi("Brisanje kolacica: " + KpLog.Opis(ex)); }
                p.Close();
            }
            Otvoreni.Clear();
        }

        // 012 (pitanje 2): posle „Otvori zahtev” ili klika na Windows obaveštenje zahteva prozor zvonceta se zatvara sam,
        // a forma za odluku ostaje u prvom planu. Zatvaranje ide kroz BeginInvoke (poziv može doći iz WebMessageReceived tog prozora).
        public static void Zatvori(KpVrstaProzora vrsta)
        {
            KpUgradjeniProzor p;
            if (!Otvoreni.TryGetValue(vrsta, out p) || p.IsDisposed || !p.IsHandleCreated) return;
            p.BeginInvoke(new Action(() =>
            {
                if (p.IsDisposed) return;
                KpLog.Zapisi("Prozor " + (vrsta == KpVrstaProzora.Cet ? "ceta" : "obavestenja") + " zatvoren posle otvaranja zahteva.");
                p.Close();
            }));
        }

        // 012: posle odluke o zahtevu u Saobracaju – otvoren /embed/obavestenja osvežava listu (kp-refresh, 3.2).
        // Server pri učitavanju liste sam zatvara obaveštenje rešenog zahteva; Saobracaj ništa ne označava kao pročitano.
        public static void OsveziObavestenja()
        {
            KpUgradjeniProzor p;
            if (!Otvoreni.TryGetValue(KpVrstaProzora.Obavestenja, out p) || p.IsDisposed) return;
            if (!p.spreman || p.pregledac == null || p.pregledac.CoreWebView2 == null) return;
            try
            {
                p.pregledac.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "kp-refresh" }));
                KpLog.Zapisi("Obavestenja osvezena posle odluke (kp-refresh).");
            }
            catch (Exception ex) { KpLog.Zapisi("kp-refresh: " + KpLog.Opis(ex)); }
        }

        // 012: kp-open-request { type, vrsta, id, notificationId } – vrsta i id na vrhu poruke (kPrevozKP 012, kp-embed-notifications.js).
        // Rezerva: ugnježden objekat (data / payload / zahtev / request), ako se oblik u ugovoru promeni. id može biti broj ili tekst sa brojem.
        internal static bool CitajZahtev(JsonElement r, out string vrsta, out int id)
        {
            vrsta = null;
            id = 0;
            if (r.ValueKind != JsonValueKind.Object) return false;
            if (CitajZahtevIz(r, out vrsta, out id)) return true;
            foreach (string ime in new[] { "data", "payload", "zahtev", "request" })
            {
                JsonElement u;
                if (r.TryGetProperty(ime, out u) && u.ValueKind == JsonValueKind.Object && CitajZahtevIz(u, out vrsta, out id)) return true;
            }
            return false;
        }

        private static bool CitajZahtevIz(JsonElement r, out string vrsta, out int id)
        {
            id = 0;
            vrsta = (Tekst(r, "vrsta") ?? "").Trim().ToLowerInvariant();
            if (vrsta != "odsustvo" && vrsta != "turnus") return false;
            JsonElement v;
            if (!r.TryGetProperty("id", out v)) return false;
            if (v.ValueKind == JsonValueKind.Number) return v.TryGetInt32(out id) && id > 0;
            return v.ValueKind == JsonValueKind.String && int.TryParse(v.GetString().Trim(), out id) && id > 0;
        }

        // Klik na Windows obaveštenje dok je prozor otvoren: poruka stranici (3.2), bez novog koda.
        private void OtvoriStavku(string upit)
        {
            if (!spreman || pregledac == null || pregledac.CoreWebView2 == null) { sledeciUpit = upit; return; }
            string json = null;
            if (vrsta == KpVrstaProzora.Cet && upit.StartsWith("chat=", StringComparison.Ordinal))
                json = JsonSerializer.Serialize(new { type = "kp-open-chat", user = Uri.UnescapeDataString(upit.Substring(5)) });
            else if (vrsta == KpVrstaProzora.Obavestenja && upit.StartsWith("notification=", StringComparison.Ordinal))
            {
                int id;
                if (int.TryParse(upit.Substring(13), out id)) json = JsonSerializer.Serialize(new { type = "kp-open-notification", id = id });
            }
            if (json == null) return;
            try { pregledac.CoreWebView2.PostWebMessageAsJson(json); }
            catch (Exception ex) { KpLog.Zapisi("Poruka stranici: " + KpLog.Opis(ex)); }
        }

        private async Task PokreniAsync(string upit)
        {
            sledeciUpit = upit;
            string verzija = null;
            try { verzija = CoreWebView2Environment.GetAvailableBrowserVersionString(); }
            catch (WebView2RuntimeNotFoundException) { }
            catch (Exception ex) { KpLog.Zapisi("WebView2: " + KpLog.Opis(ex)); }
            if (string.IsNullOrEmpty(verzija))
            {
                KpLog.Zapisi("WebView2 Runtime nije instaliran.");
                PrikaziPoruku("Za čet i obaveštenja potreban je Microsoft Edge WebView2 Runtime.\r\nInstalirajte ga sa adrese ispod (bez administratorskih prava), pa ponovo otvorite prozor.", false);
                link.Visible = true;
                return;
            }

            try
            {
                string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Saobracaj", "WebView2");
                CoreWebView2Environment okruzenje = await CoreWebView2Environment.CreateAsync(null, folder);
                pregledac = new WebView2 { Dock = DockStyle.Fill, Visible = false };
                Controls.Add(pregledac);
                pregledac.BringToFront();
                await pregledac.EnsureCoreWebView2Async(okruzenje);
                if (IsDisposed) return;
                CoreWebView2 w = pregledac.CoreWebView2;
                // Ulaz je uvek preko novog jednokratnog koda, pa stari kolačić ne treba (i ne sme da pripadne drugom korisniku).
                w.CookieManager.DeleteAllCookies();
                w.Settings.AreDevToolsEnabled = false;
                w.Settings.IsStatusBarEnabled = false;
                w.Settings.AreDefaultContextMenusEnabled = true;
                w.NavigationStarting += NavigacijaPocinje;
                w.NewWindowRequested += NoviProzor;
                w.WebMessageReceived += PorukaStranice;
                w.NavigationCompleted += (s, e) =>
                {
                    if (e.IsSuccess && Form.ActiveForm == this) FokusUStranicu();
                    if (!e.IsSuccess && e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
                    {
                        KpLog.Zapisi("Ugradjena stranica nije ucitana: " + e.WebErrorStatus);
                        PrikaziPoruku("Server nije dostupan.", true);
                        KpSesija.Instanca.PostaviStanje(KpStanje.Nedostupno, "Server nije dostupan");
                    }
                };
                spreman = true;
            }
            catch (Exception ex)
            {
                KpLog.Zapisi("WebView2 nije pokrenut: " + KpLog.Opis(ex));
                PrikaziPoruku("Ugrađeni prikaz nije pokrenut (WebView2).", true);
                return;
            }
            await UcitajAsync(upit);
        }

        private async Task UcitajAsync(string upit)
        {
            if (!spreman || ucitavanje || IsDisposed) return;
            ucitavanje = true;
            try
            {
                PrikaziPoruku("Učitavanje…", false);
                string adresa = await KpSesija.Instanca.AdresaUgradjeneAsync(ReturnUrl(vrsta, upit));
                if (IsDisposed) return;
                if (adresa == null)
                {
                    // 021: odbijen nalog (bez zaposlenog) ne rešava ponovni pokušaj, pa ide razlog bez dugmeta.
                    KpSesija s = KpSesija.Instanca;
                    if (!s.Aktivna) PrikaziPoruku("Niste prijavljeni na server.", false);
                    else if (s.PrijavaOdbijena) PrikaziPoruku("Čet i obaveštenja nisu dostupni za ovaj nalog.\r\n" + s.OpisStanja + "\r\n\r\nSaobracaj radi normalno.", false);
                    else PrikaziPoruku("Server nije dostupan.\r\nSaobracaj radi normalno, samo bez četa i obaveštenja.", true);
                    return;
                }
                sledeciUpit = null;
                pregledac.Visible = true;
                pregledac.BringToFront();
                pregledac.CoreWebView2.Navigate(adresa);
            }
            catch (Exception ex)
            {
                KpLog.Zapisi("Otvaranje ugradjene stranice: " + KpLog.Opis(ex));
                PrikaziPoruku("Server nije dostupan.", true);
            }
            finally
            {
                ucitavanje = false;
            }
        }

        private void PrikaziPoruku(string tekst, bool dugme)
        {
            if (IsDisposed) return;
            poruka.Text = tekst;
            ponovo.Visible = dugme;
            if (pregledac != null) pregledac.Visible = false;
            poruka.BringToFront();
        }

        private bool NasaAdresa(string uri)
        {
            Uri a, baza;
            return Uri.TryCreate(uri, UriKind.Absolute, out a) && Uri.TryCreate(KpSesija.Instanca.Podesavanja.BaseUrl, UriKind.Absolute, out baza)
                && string.Equals(a.Scheme, baza.Scheme, StringComparison.OrdinalIgnoreCase)
                && string.Equals(a.Host, baza.Host, StringComparison.OrdinalIgnoreCase) && a.Port == baza.Port;
        }

        // Samo adrese servera (BaseUrl); ostale se otvaraju u podrazumevanom browseru (ugovor 6).
        private void NavigacijaPocinje(object sender, CoreWebView2NavigationStartingEventArgs e)
        {
            if (NasaAdresa(e.Uri)) return;
            e.Cancel = true;
            OtvoriUBrowseru(e.Uri);
        }

        // target=_blank („Otvori stranicu”) ide u podrazumevani browser (3.4).
        private void NoviProzor(object sender, CoreWebView2NewWindowRequestedEventArgs e)
        {
            e.Handled = true;
            OtvoriUBrowseru(e.Uri);
        }

        private static void OtvoriUBrowseru(string uri)
        {
            Uri a;
            if (!Uri.TryCreate(uri, UriKind.Absolute, out a) || (a.Scheme != Uri.UriSchemeHttp && a.Scheme != Uri.UriSchemeHttps)) return;
            try { Process.Start(new ProcessStartInfo(a.AbsoluteUri) { UseShellExecute = true }); }
            catch (Exception ex) { KpLog.Zapisi("Otvaranje u browseru: " + KpLog.Opis(ex)); }
        }

        private void PorukaStranice(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            try
            {
                using (JsonDocument d = JsonDocument.Parse(e.WebMessageAsJson))
                {
                    JsonElement r = d.RootElement;
                    if (r.ValueKind != JsonValueKind.Object) return;
                    string tip = Tekst(r, "type");
                    switch (tip)
                    {
                        case "kp-ready":
                            if (!string.IsNullOrEmpty(sledeciUpit)) { string u = sledeciUpit; sledeciUpit = null; OtvoriStavku(u); }
                            JaviAktivnost(true);
                            break;
                        case "kp-chat-view":
                            imaPogled = true;
                            pogledKorisnik = Tekst(r, "user");
                            JsonElement a;
                            pogledAktivan = r.TryGetProperty("active", out a) && a.ValueKind == JsonValueKind.True;
                            break;
                        case "kp-chat-unread":
                            KpSesija.Instanca.PostaviBrojeve(Broj(r, "total"), null);
                            break;
                        case "kp-notifications-unread":
                            KpSesija.Instanca.PostaviBrojeve(null, Broj(r, "unread"));
                            break;
                        case "kp-open-request":
                            {
                                string zv;
                                int zid;
                                if (!CitajZahtev(r, out zv, out zid)) { KpLog.Zapisi("kp-open-request bez ispravne vrste ili ID-ja."); break; }
                                KpLog.Zapisi("kp-open-request: " + zv + " #" + zid);
                                Func<string, int, bool> otvori = OtvoriZahtev;
                                if (otvori == null || !otvori(zv, zid)) KpLog.Zapisi("kp-open-request: forma nije otvorena (Saobracaj bez glavnog prozora).");
                                break;
                            }
                        case "kp-auth-expired":
                            // Najviše jednom u 30 s (zaštita od petlje, 3.3); inače ostaje stranica „Sesija je istekla”.
                            if (DateTime.UtcNow - poslednjaObnova < RazmakObnove)
                            {
                                KpSesija.Instanca.PostaviStanje(KpStanje.Nedostupno, "Sesija je istekla");
                                break;
                            }
                            poslednjaObnova = DateTime.UtcNow;
                            string povratak = Tekst(r, "returnUrl");
                            _ = UcitajPonovoAsync(povratak);
                            break;
                    }
                }
            }
            catch (Exception ex)
            {
                KpLog.Zapisi("Poruka sa stranice: " + KpLog.Opis(ex));
            }
        }

        private async Task UcitajPonovoAsync(string returnUrl)
        {
            if (string.IsNullOrEmpty(returnUrl) || !returnUrl.StartsWith("/embed/", StringComparison.Ordinal))
                returnUrl = ReturnUrl(vrsta, null);
            string adresa = await KpSesija.Instanca.AdresaUgradjeneAsync(returnUrl);
            if (IsDisposed || pregledac == null || pregledac.CoreWebView2 == null) return;
            if (adresa != null) pregledac.CoreWebView2.Navigate(adresa);
        }

        private static string Tekst(JsonElement r, string ime)
        {
            JsonElement v;
            return r.TryGetProperty(ime, out v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        }

        private static int? Broj(JsonElement r, string ime)
        {
            JsonElement v;
            int n;
            return r.TryGetProperty(ime, out v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out n) ? n : (int?)null;
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            try { if (pregledac != null) pregledac.Dispose(); }
            catch { }
        }
    }
}
