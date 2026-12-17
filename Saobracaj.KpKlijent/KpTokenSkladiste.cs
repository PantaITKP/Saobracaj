using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Saobracaj.KpKlijent
{
    // Refresh token se čuva samo zaštićen DPAPI-jem (CurrentUser) u %LOCALAPPDATA%\Saobracaj\kp-token.bin.
    // Access token je samo u memoriji; lozinka se ne čuva nigde.
    public static class KpTokenSkladiste
    {
        private static readonly byte[] Entropija = Encoding.UTF8.GetBytes("Saobracaj.KpKlijent.kp-token.v1");

        private class Zapis
        {
            public string Korisnik { get; set; }
            public string RefreshToken { get; set; }
        }

        public static string Putanja
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Saobracaj", "kp-token.bin"); }
        }

        public static void Sacuvaj(string korisnik, string refreshToken)
        {
            byte[] cisto = JsonSerializer.SerializeToUtf8Bytes(new Zapis { Korisnik = korisnik, RefreshToken = refreshToken });
            byte[] zasticeno = ProtectedData.Protect(cisto, Entropija, DataProtectionScope.CurrentUser);
            Array.Clear(cisto, 0, cisto.Length);
            Directory.CreateDirectory(Path.GetDirectoryName(Putanja));
            string privremeni = Putanja + ".tmp";
            File.WriteAllBytes(privremeni, zasticeno);
            if (File.Exists(Putanja)) File.Replace(privremeni, Putanja, null);
            else File.Move(privremeni, Putanja);
        }

        // Vraća false ako nema sačuvanog tokena ili ne može da se otvori (drugi Windows korisnik, oštećen fajl).
        public static bool Ucitaj(out string korisnik, out string refreshToken)
        {
            korisnik = null;
            refreshToken = null;
            try
            {
                if (!File.Exists(Putanja)) return false;
                byte[] cisto = ProtectedData.Unprotect(File.ReadAllBytes(Putanja), Entropija, DataProtectionScope.CurrentUser);
                var z = JsonSerializer.Deserialize<Zapis>(cisto);
                Array.Clear(cisto, 0, cisto.Length);
                if (z == null || string.IsNullOrEmpty(z.RefreshToken)) return false;
                korisnik = z.Korisnik;
                refreshToken = z.RefreshToken;
                return true;
            }
            catch (Exception ex)
            {
                KpLog.Zapisi("Sacuvani token nije procitan (" + KpLog.Opis(ex) + "); brise se.");
                Obrisi();
                return false;
            }
        }

        public static void Obrisi()
        {
            try
            {
                if (File.Exists(Putanja)) File.Delete(Putanja);
            }
            catch (Exception ex)
            {
                KpLog.Zapisi("Sacuvani token nije obrisan: " + KpLog.Opis(ex));
            }
        }
    }
}
