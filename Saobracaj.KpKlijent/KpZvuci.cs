using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using Microsoft.Win32;

namespace Saobracaj.KpKlijent
{
    public enum KpZvuk { Cet, Obavestenje }

    // KP zvuci (dorada 008): Windows obaveštenja nepakovane aplikacije ne mogu pouzdano da puste zvuk iz fajla,
    // pa se toast prikazuje bez sistemskog zvuka, a Saobracaj sam pušta mp3 (isti fajlovi kao web i mobilna aplikacija).
    //
    // Izbor plejera: System.Windows.Media.MediaPlayer (PresentationCore, deo .NET Framework-a – nema novih paketa).
    // SoundPlayer pušta samo .wav, a MCI (winmm) je zastareo i ne javlja greške. MediaPlayer se pravi i koristi samo na
    // UI niti Saobracaja (WinForms petlja poruka pokreće i WPF Dispatcher te niti); greška u puštanju samo ide u log.
    public static class KpZvuci
    {
        public const string FajlCet = "app-cet.mp3";
        public const string FajlObavestenje = "app-notifikacija.mp3";

        // Najviše jedan zvuk u 2 s (više poruka odjednom ne „mitralja”).
        public static readonly TimeSpan RazmakZvukova = TimeSpan.FromSeconds(2);

        private static MediaPlayer plejerCet, plejerObavestenje;
        private static DateTime poslednji = DateTime.MinValue;
        private static bool radi = true;

        // Poslednji razlog zašto zvuk nije pušten (za log i proveru).
        public static string PoslednjiRazlog { get; private set; }

        // Pušta zvuk ako sme: nije „Ne uznemiravaj” i prošlo je bar 2 s od prethodnog. Vraća true kad je pušten.
        public static bool Pusti(KpZvuk zvuk) { return Pusti(zvuk, DateTime.UtcNow); }

        internal static bool Pusti(KpZvuk zvuk, DateTime sada)
        {
            if (!radi) { PoslednjiRazlog = "zvuk nije dostupan"; return false; }
            string tiho = RazlogTisine();
            if (tiho != null) { PoslednjiRazlog = tiho; return false; }
            if (!SmeSada(sada)) { PoslednjiRazlog = "manje od 2 s od prethodnog zvuka"; return false; }
            try
            {
                var p = Plejer(zvuk);
                if (p == null) { PoslednjiRazlog = "nema fajla zvuka"; return false; }
                p.Stop();
                p.Position = TimeSpan.Zero;
                p.Play();
                poslednji = sada;
                PoslednjiRazlog = null;
                return true;
            }
            catch (Exception ex)
            {
                radi = false;
                PoslednjiRazlog = "greska plejera";
                KpLog.Zapisi("Zvuk nije pusten: " + KpLog.Opis(ex));
                return false;
            }
        }

        internal static bool SmeSada(DateTime sada)
        {
            return sada - poslednji >= RazmakZvukova || sada < poslednji;
        }

        private static MediaPlayer Plejer(KpZvuk zvuk)
        {
            if (zvuk == KpZvuk.Cet) return plejerCet ?? (plejerCet = Otvori(FajlCet));
            return plejerObavestenje ?? (plejerObavestenje = Otvori(FajlObavestenje));
        }

        private static MediaPlayer Otvori(string ime)
        {
            string put = PutanjaFajla(ime);
            if (!File.Exists(put))
            {
                KpLog.Zapisi("Nema fajla zvuka: " + ime);
                return null;
            }
            var p = new MediaPlayer();
            p.MediaFailed += (s, e) => KpLog.Zapisi("Zvuk " + ime + ": " + KpLog.Opis(e.ErrorException));
            p.Open(new Uri(put, UriKind.Absolute));
            return p;
        }

        // Fajlovi su pored exe-a, u folderu Zvuci (Copy to Output Directory biblioteke).
        public static string PutanjaFajla(string ime)
        {
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Zvuci", ime);
        }

        // ===== „Ne uznemiravaj” =====

        // Da li korisnik sada ne prima obaveštenja (Ne uznemiravaj / Focus assist, igra ili video preko celog ekrana,
        // prezentacija). Tada nema zvuka, a toast ide tiho u Centar obaveštenja.
        public static bool Tiho() { return RazlogTisine() != null; }

        public static string RazlogTisine()
        {
            string r = RazlogShell();
            if (r != null) return r;
            if (NeUznemiravajWnf()) return "ne uznemiravaj";
            if (NeUznemiravajRegistar()) return "ne uznemiravaj";
            return null;
        }

        [DllImport("shell32.dll")]
        private static extern int SHQueryUserNotificationState(out int stanje);

        // SHQueryUserNotificationState (dokumentovano): 1 zaključan ekran / drugi korisnik, 2 aplikacija preko celog ekrana,
        // 3 Direct3D preko celog ekrana (igra), 4 prezentacija, 5 prima obaveštenja, 6 „quiet time”, 7 Windows Store aplikacija.
        private static string RazlogShell()
        {
            try
            {
                int s;
                if (SHQueryUserNotificationState(out s) != 0) return null;
                switch (s)
                {
                    case 2: return "aplikacija preko celog ekrana";
                    case 3: return "igra preko celog ekrana";
                    case 4: return "prezentacija";
                    case 6: return "ne uznemiravaj";
                    default: return null;
                }
            }
            catch { return null; }
        }

        [DllImport("ntdll.dll")]
        private static extern int NtQueryWnfStateData(ref ulong ime, IntPtr tip, IntPtr opseg, out uint pecat, byte[] podaci, ref uint velicina);

        // Windows 10/11 ne javlja Focus assist / „Ne uznemiravaj” kroz SHQueryUserNotificationState. Aktivan profil se čita iz
        // stanja ljuske WNF_SHEL_QUIETHOURS_ACTIVE_PROFILE_CHANGED (0 = isključeno, 1 = samo prioritetna, 2 = samo alarmi).
        // Nije dokumentovano: svaka greška = „nije tiho”, uz rezervu iz registra ispod.
        private const ulong WnfTisina = 0x0D83063EA3BF1C75UL;

        private static bool NeUznemiravajWnf()
        {
            try
            {
                ulong ime = WnfTisina;
                uint pecat, velicina = 4;
                var b = new byte[4];
                if (NtQueryWnfStateData(ref ime, IntPtr.Zero, IntPtr.Zero, out pecat, b, ref velicina) != 0 || velicina < 4) return false;
                return BitConverter.ToInt32(b, 0) != 0;
            }
            catch { return false; }
        }

        // Windows 11: „Ne uznemiravaj” upisuje NOC_GLOBAL_SETTING_TOASTS_ENABLED = 0 (vrednost ne postoji ili je 1 kad je isključeno).
        private static bool NeUznemiravajRegistar()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Notifications\Settings"))
                {
                    object v = k == null ? null : k.GetValue("NOC_GLOBAL_SETTING_TOASTS_ENABLED");
                    return v is int && (int)v == 0;
                }
            }
            catch { return false; }
        }
    }
}
