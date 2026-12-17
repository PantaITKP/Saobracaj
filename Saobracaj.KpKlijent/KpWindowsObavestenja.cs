using System;
using System.Windows.Forms;
using Microsoft.Toolkit.Uwp.Notifications;

namespace Saobracaj.KpKlijent
{
    // Prava Windows 10/11 obaveštenja (toast, ostaju u Centru obaveštenja). Saobracaj je nepakovana WinForms aplikacija:
    // ToastNotificationManagerCompat sam upisuje AUMID i COM aktivator u HKCU (bez administratorskih prava i bez prečice).
    // Svako obaveštenje ima oznaku (tag) i grupu, da bi moglo da se ukloni kad se pročita na drugom uređaju.
    public static class KpWindowsObavestenja
    {
        // Jedna grupa za sve, kao u primeru ugovora (4.4); vrsta se raspoznaje po prefiksu oznake.
        public const string Grupa = "kp";
        public const string PrefiksCet = "chat:";
        public const string PrefiksObavestenja = "obav:";

        private static bool pripremljeno;
        private static bool radi = true;

        // 009: Saobracaj sam obrađuje klik na obaveštenja čija se odluka donosi u njemu (TurnusZahtev, OdsustvoZahtev):
        // (ID obaveštenja, vrsta malim slovima) → true = obrađeno, ugrađeni prozor obaveštenja se ne otvara.
        public static Func<int, string, bool> OtvoriUSaobracaju;

        // 009: stiglo je novo obaveštenje (ID, vrsta malim slovima), na UI niti – npr. forma zahteva osvežava spisak.
        public static event Action<int, string> ObavestenjeStiglo;

        internal static void JaviStiglo(int id, string vrsta)
        {
            Action<int, string> h = ObavestenjeStiglo;
            if (h == null) return;
            try { h(id, vrsta ?? ""); }
            catch (Exception ex) { KpLog.Zapisi("Obrada novog obavestenja: " + KpLog.Opis(ex)); }
        }

        // Oznaka po ugovoru (4.4): chat:<pošiljalac malim slovima, bez razmaka na krajevima> i obav:<ID>. Windows dozvoljava 64 znaka.
        public static string OznakaCeta(string posiljalac) { return Skrati(PrefiksCet + (posiljalac ?? "").Trim().ToLowerInvariant()); }
        public static string OznakaObavestenja(int id) { return Skrati(PrefiksObavestenja + id); }

        private static string Skrati(string s) { return s.Length <= 64 ? s : s.Substring(0, 64); }

        // Poziva se jednom, na UI niti, pre prvog obaveštenja: klik na obaveštenje otvara ugrađeni prozor.
        public static void Pripremi()
        {
            if (pripremljeno) return;
            pripremljeno = true;
            try
            {
                ToastNotificationManagerCompat.OnActivated += e =>
                {
                    ToastArguments a;
                    try { a = ToastArguments.Parse(e.Argument); }
                    catch { return; }
                    KpSesija.Instanca.NaUi(() => Aktiviran(a));
                };
            }
            catch (Exception ex)
            {
                radi = false;
                KpLog.Zapisi("Windows obavestenja nisu dostupna: " + KpLog.Opis(ex));
            }
        }

        private static void Aktiviran(ToastArguments a)
        {
            string vrsta;
            if (!a.TryGetValue("vrsta", out vrsta)) return;
            if (!KpSesija.Instanca.Aktivna) return;
            string vrednost;
            if (vrsta == "chat" && a.TryGetValue("user", out vrednost))
                KpUgradjeniProzor.Otvori(KpVrstaProzora.Cet, "chat=" + Uri.EscapeDataString(vrednost), null);
            else if (vrsta == "obav" && a.TryGetValue("id", out vrednost))
            {
                string kind;
                int id;
                if (!a.TryGetValue("kind", out kind)) kind = "";
                Func<int, string, bool> saobracaj = OtvoriUSaobracaju;
                if (saobracaj != null && int.TryParse(vrednost, out id))
                {
                    try { if (saobracaj(id, kind)) return; }
                    catch (Exception ex) { KpLog.Zapisi("Otvaranje obavestenja u Saobracaju: " + KpLog.Opis(ex)); }
                }
                KpUgradjeniProzor.Otvori(KpVrstaProzora.Obavestenja, "notification=" + vrednost, null);
            }
        }

        // Nova poruka u četu: „Nova poruka od Ime Prezime”, ispod početak poruke; klik otvara konverzaciju.
        public static void Poruka(string sagovornik, string naslov, string tekst)
        {
            if (!radi) return;
            // 008 (ugovor 4.5): konverzacija sa pošiljaocem je otvorena u aktivnom prozoru četa – poruka se vidi,
            // nema obaveštenja ni zvuka. Druga konverzacija ili prozor van fokusa: obaveštenje i zvuk normalno.
            if (KpUgradjeniProzor.VidiKonverzaciju(sagovornik))
            {
                KpLog.Zapisi("Poruka od " + OznakaCeta(sagovornik) + " se vidi u otvorenom cetu: bez obavestenja i zvuka.");
                return;
            }
            Prikazi(new ToastContentBuilder()
                    .AddArgument("vrsta", "chat")
                    .AddArgument("user", sagovornik)
                    .AddText(naslov)
                    .AddText(tekst),
                OznakaCeta(sagovornik), Grupa, KpZvuk.Cet);
        }

        // Novo obaveštenje: naslov po vrsti („Novo saopštenje”, „Nova naredba”, „Novi turnus”), ispod početak teksta.
        // Naredba i Turnus ostaju na ekranu dok ih korisnik ne zatvori (predlog ugovora 4.1).
        public static void Obavestenje(int id, string naslov, string tekst, bool vazno, string kind = null)
        {
            if (!radi) return;
            var b = new ToastContentBuilder()
                .AddArgument("vrsta", "obav")
                .AddArgument("id", id)
                .AddArgument("kind", kind ?? "")
                .AddText(naslov)
                .AddText(tekst);
            if (vazno)
            {
                b.SetToastScenario(ToastScenario.Reminder);
                b.AddButton(new ToastButton().SetContent("Otvori").AddArgument("vrsta", "obav").AddArgument("id", id).AddArgument("kind", kind ?? ""));
                b.AddButton(new ToastButtonDismiss("Zatvori"));
            }
            Prikazi(b, OznakaObavestenja(id), Grupa, KpZvuk.Obavestenje);
        }

        // 008: toast uvek bez sistemskog zvuka (i „važni” Naredba/Turnus); zvuk pušta Saobracaj sam (KpZvuci),
        // najviše jedan u 2 s. Uz „Ne uznemiravaj” (igra/prezentacija preko celog ekrana) nema zvuka, a toast ide tiho
        // u Centar obaveštenja (SuppressPopup).
        private static void Prikazi(ToastContentBuilder b, string oznaka, string grupa, KpZvuk zvuk)
        {
            bool tiho = KpZvuci.Tiho();
            try
            {
                Pripremi();
                b.AddAudio(new ToastAudio { Silent = true });
                b.Show(t =>
                {
                    t.Tag = oznaka;
                    t.Group = grupa;
                    if (tiho) t.SuppressPopup = true;
                });
            }
            catch (Exception ex)
            {
                KpLog.Zapisi("Windows obavestenje nije prikazano: " + KpLog.Opis(ex));
                return;
            }
            bool pusten = !tiho && KpZvuci.Pusti(zvuk);
            KpLog.Zapisi("Windows obavestenje " + oznaka + (tiho ? " tiho (" + KpZvuci.RazlogTisine() + ")"
                : pusten ? ", zvuk " + (zvuk == KpZvuk.Cet ? KpZvuci.FajlCet : KpZvuci.FajlObavestenje)
                : ", bez zvuka (" + KpZvuci.PoslednjiRazlog + ")") + ".");
        }

        // Pročitano na drugom uređaju (ugovor 4.4): ukloni obaveštenje sa tom oznakom, i iz Centra obaveštenja.
        // Bezbedno za ponavljanje: ako takvog obaveštenja nema, ništa se ne dešava.
        public static void Ukloni(string oznaka)
        {
            if (!radi || string.IsNullOrEmpty(oznaka)) return;
            oznaka = Skrati(oznaka.Trim());
            try
            {
                int pre = Broj(oznaka);
                if (pre == 0) return;
                ToastNotificationManagerCompat.History.Remove(oznaka, Grupa);
                KpLog.Zapisi("Procitano na drugom uredjaju: " + oznaka + " uklonjeno (bilo " + pre + ", ostalo " + Broj(oznaka) + ").");
            }
            catch (Exception ex) { KpLog.Zapisi("Uklanjanje Windows obavestenja: " + KpLog.Opis(ex)); }
        }

        // Broj prikazanih obaveštenja ove aplikacije sa datom oznakom (u Centru obaveštenja).
        public static int Broj(string oznaka)
        {
            int n = 0;
            foreach (var t in ToastNotificationManagerCompat.History.GetHistory())
                if (string.Equals(t.Tag, oznaka, StringComparison.Ordinal)) n++;
            return n;
        }

        // Posle ponovnog povezivanja (4.3): kad je broj 0, uklanjaju se sva obaveštenja te vrste (chat: ili obav:).
        public static void UkloniVrstu(string prefiks)
        {
            if (!radi) return;
            try
            {
                foreach (var t in ToastNotificationManagerCompat.History.GetHistory())
                    if (t.Tag != null && t.Tag.StartsWith(prefiks, StringComparison.Ordinal))
                        ToastNotificationManagerCompat.History.Remove(t.Tag, string.IsNullOrEmpty(t.Group) ? Grupa : t.Group);
            }
            catch (Exception ex) { KpLog.Zapisi("Uklanjanje obavestenja vrste " + prefiks + ": " + KpLog.Opis(ex)); }
        }

        // Nova sesija (drugi korisnik ili novo pokretanje): obaveštenja ranije sesije se uklanjaju.
        public static void UkloniSve()
        {
            if (!radi) return;
            try { ToastNotificationManagerCompat.History.Clear(); }
            catch (Exception ex) { KpLog.Zapisi("Brisanje Windows obavestenja: " + KpLog.Opis(ex)); }
        }
    }
}
