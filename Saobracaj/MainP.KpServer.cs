using System;
using System.Drawing;
using Saobracaj.KpKlijent;
using Saobracaj.KpServer;
using Saobracaj.Tema;

namespace Saobracaj
{
    // Čet i obaveštenja iz servera kPrevozKP (dorada mobile 007). Sve je iza prekidača KpServer:Enabled:
    // kad je isključen, ovde se ništa ne dešava i glavni prozor je isti kao ranije.
    public partial class MainP
    {
        private KpIkonice kpIkonice;

        private void PoveziKpServer()
        {
            if (!KpSesija.Instanca.Ukljuceno) return;
            KpUgradjeniProzor.IkonaProzora = Icon;
            // Ikonice su u bočnom meniju, uz korisnika: vide se i na Dashboard-u i dok je otvorena forma.
            kpIkonice = new KpIkonice(bocniMeni);
            bocniMeni.Rasporedjen += (s, e) => RasporediKpIkonice();
            RasporediKpIkonice();
            FormClosed += (s, e) =>
            {
                kpIkonice.Dispose();
                KpSesija.Instanca.Zatvoren(this);
            };
        }

        private void RasporediKpIkonice()
        {
            if (kpIkonice == null) return;
            int d = KpIkonice.Velicina, r = KpIkonice.Razmak;
            int y = bocniMeni.VrhKorisnika;
            if (bocniMeni.PrikazujeTekst)
            {
                // Desno u redu korisnika (krug 36 px na y + 12).
                bocniMeni.RezervaKorisnika = 2 * d + r + Theme.Dp(8);
                kpIkonice.Postavi(new Point(bocniMeni.Width - Theme.Dp(14) - (2 * d + r), y + Theme.Dp(12)), false);
            }
            else
            {
                // Skupljen meni: jedna ispod druge, iznad linije korisnika.
                bocniMeni.RezervaKorisnika = 0;
                kpIkonice.Postavi(new Point((bocniMeni.Width - d) / 2, y - Theme.Dp(10) - (2 * d + r)), true);
            }
        }
    }
}
