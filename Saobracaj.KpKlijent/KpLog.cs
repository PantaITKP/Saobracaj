using System;
using System.Globalization;
using System.IO;

namespace Saobracaj.KpKlijent
{
    // Kratak log veze sa serverom: %LOCALAPPDATA%\Saobracaj\Logs\KpServer-yyyyMMdd.log.
    // Nikad ne upisuje lozinku ni tokene: pozivaoci šalju samo opis, status i naziv izuzetka.
    public static class KpLog
    {
        private static readonly object Brava = new object();

        public static string Folder
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Saobracaj", "Logs"); }
        }

        public static void Zapisi(string poruka)
        {
            try
            {
                lock (Brava)
                {
                    Directory.CreateDirectory(Folder);
                    string fajl = Path.Combine(Folder, "KpServer-" + DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + ".log");
                    File.AppendAllText(fajl, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "  " + poruka + Environment.NewLine);
                }
            }
            catch
            {
                // Log ne sme da obori rad Saobracaja.
            }
        }

        // Opis izuzetka bez poruka koje bi mogle da sadrže adrese sa tokenom (npr. ?access_token=).
        public static string Opis(Exception ex)
        {
            if (ex == null) return "";
            var agg = ex as AggregateException;
            if (agg != null && agg.InnerException != null) ex = agg.InnerException;
            string opis = ex.GetType().Name;
            if (ex.InnerException != null) opis += " / " + ex.InnerException.GetType().Name;
            return opis;
        }
    }
}
