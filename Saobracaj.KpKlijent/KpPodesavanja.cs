using System;
using System.Configuration;
using System.Globalization;

namespace Saobracaj.KpKlijent
{
    // Podešavanja iz App.config (appSettings); Lozinke.config pored exe-a ima prednost (tu se lokalno uključuje Enabled).
    public sealed class KpPodesavanja
    {
        public bool Ukljuceno { get; private set; }
        public string BaseUrl { get; private set; }
        public TimeSpan Timeout { get; private set; }

        public static KpPodesavanja Ucitaj()
        {
            var p = new KpPodesavanja { BaseUrl = "", Timeout = TimeSpan.FromSeconds(10) };
            try
            {
                var a = ConfigurationManager.AppSettings;
                bool ukljuceno;
                p.Ukljuceno = bool.TryParse((a["KpServer:Enabled"] ?? "").Trim(), out ukljuceno) && ukljuceno;
                p.BaseUrl = (a["KpServer:BaseUrl"] ?? "").Trim().TrimEnd('/');
                int sekundi;
                if (int.TryParse((a["KpServer:TimeoutSeconds"] ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out sekundi) && sekundi > 0 && sekundi <= 120)
                    p.Timeout = TimeSpan.FromSeconds(sekundi);
                Uri uri;
                if (p.Ukljuceno && !(Uri.TryCreate(p.BaseUrl, UriKind.Absolute, out uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)))
                {
                    KpLog.Zapisi("KpServer:BaseUrl nije ispravna adresa; veza sa serverom je iskljucena.");
                    p.Ukljuceno = false;
                }
            }
            catch (Exception ex)
            {
                KpLog.Zapisi("Podesavanja KpServer nisu procitana: " + ex.GetType().Name);
                p.Ukljuceno = false;
            }
            return p;
        }
    }
}
