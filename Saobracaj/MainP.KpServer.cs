using System;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.KpKlijent;
using Saobracaj.Planiranje.Podaci;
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
            // 009: klik na obaveštenje TurnusZahtev / OdsustvoZahtev otvara formu u Saobracaju (odluka se donosi ovde).
            KpWindowsObavestenja.OtvoriUSaobracaju = OtvoriObavestenjeUSaobracaju;
            // 012: „Otvori zahtev” u ugrađenim obaveštenjima (kp-open-request) otvara istu formu kao klik na Windows obaveštenje.
            KpUgradjeniProzor.OtvoriZahtev = OtvoriZahtevIzZvonceta;
            FormClosed += (s, e) =>
            {
                if (KpWindowsObavestenja.OtvoriUSaobracaju == (Func<int, string, bool>)OtvoriObavestenjeUSaobracaju)
                    KpWindowsObavestenja.OtvoriUSaobracaju = null;
                if (KpUgradjeniProzor.OtvoriZahtev == (Func<string, int, bool>)OtvoriZahtevIzZvonceta)
                    KpUgradjeniProzor.OtvoriZahtev = null;
                kpIkonice.Dispose();
                KpSesija.Instanca.Zatvoren(this);
            };
        }

        // 009: Planiranje → „Zahtevi zaposlenih” (samo uz KpServer:Enabled); stavka mora da postoji pre UcitajStavkeIzRibona.
        private void DodajZahteveZaposlenih()
        {
            if (!MobilniTurnus.Ukljuceno) return;
            var dugme = new ToolStripButton("Zahtevi zaposlenih") { DisplayStyle = ToolStripItemDisplayStyle.Text, Name = "tsbOPZahteviZaposlenih" };
            dugme.Click += (s, e) => OtvoriZahtevSmene(null);
            toolStripExOPPlaniranje.Items.Add(dugme);
        }

        private void OtvoriZahtevSmene(int? zahtevId)
        {
            var nova = new Saobracaj.Planiranje.Forme.frmZahteviZaposlenih(zahtevId);
            if (!nova.Pravo) { nova.Dispose(); return; }
            var forma = OtvoriUnutar(nova) as Saobracaj.Planiranje.Forme.frmZahteviZaposlenih;
            if (forma != null && forma != nova && zahtevId.HasValue) forma.Izaberi(zahtevId.Value);
        }

        // 023: i iz plana na Turnusima („Otvori zahtev“ na danu).
        internal void OtvoriZahtevOdsustva(int zahtevId)
        {
            var nova = new Mobile.frmSlobodniDani(Korisnik, zahtevId);
            if (!nova.Pravo) { nova.Dispose(); return; }
            var forma = OtvoriUnutar(nova) as Mobile.frmSlobodniDani;
            if (forma != null && forma != nova) forma.IzaberiZahtev(zahtevId);
        }

        // 012: kp-open-request { vrsta: "odsustvo" | "turnus", id } – forma za odlučivanje na tom zahtevu, ispred ugrađenog prozora.
        private bool OtvoriZahtevIzZvonceta(string vrsta, int zahtevId)
        {
            if (IsDisposed) return false;
            if (vrsta != "turnus" && vrsta != "odsustvo") return false;
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            if (vrsta == "turnus") OtvoriZahtevSmene(zahtevId);
            else OtvoriZahtevOdsustva(zahtevId);
            ZatvoriZvonceZaZahtev();
            return true;
        }

        // 012 (pitanje 2): prozor zvonceta se zatvara, a glavni prozor sa formom za odluku ostaje u prvom planu
        // (ponovno Activate posle zatvaranja, da fokus ne ode drugoj aplikaciji).
        private void ZatvoriZvonceZaZahtev()
        {
            KpUgradjeniProzor.Zatvori(KpVrstaProzora.Obavestenja);
            BeginInvoke(new Action(() =>
            {
                if (IsDisposed) return;
                if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                Activate();
            }));
        }

        // Putanja obaveštenja se čita iz dbo.Notifikacije (događaj notifications je ne nosi, ugovor 4.1); nepoznata putanja → ugrađeni prozor.
        private bool OtvoriObavestenjeUSaobracaju(int notifikacijaId, string vrsta)
        {
            if (vrsta != "turnuszahtev" && vrsta != "odsustvozahtev") return false;
            var _ = OtvoriObavestenjeAsync(notifikacijaId);
            return true;
        }

        private async Task OtvoriObavestenjeAsync(int notifikacijaId)
        {
            string putanja = null;
            try { putanja = await Task.Run(() => MobilniTurnus.PutanjaObavestenja(notifikacijaId)); }
            catch (Exception ex) { KpLog.Zapisi("Putanja obavestenja " + notifikacijaId + ": " + KpLog.Opis(ex)); }
            if (IsDisposed) return;
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            int? turnus = MobilniTurnus.IdIzPutanje(putanja, "turnus-zahtev"), odsustvo = MobilniTurnus.IdIzPutanje(putanja, "odsustvo-zahtev");
            if (turnus.HasValue) { OtvoriZahtevSmene(turnus); ZatvoriZvonceZaZahtev(); }
            else if (odsustvo.HasValue) { OtvoriZahtevOdsustva(odsustvo.Value); ZatvoriZvonceZaZahtev(); }
            else KpUgradjeniProzor.Otvori(KpVrstaProzora.Obavestenja, "notification=" + notifikacijaId, this);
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
