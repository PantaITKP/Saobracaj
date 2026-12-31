using System;
using System.Threading.Tasks;
using System.Windows.Forms;
using Saobracaj.Planiranje.Forme;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Tema;
using Saobracaj.Tema.Controls;

namespace Saobracaj
{
    // Kartice stanja na ekranu Transport (RAZVOJ_Transport_kartice.md): Jobs, Taskovi, Mapa mreže i Osoblje; na Pripremi (zahtev 006): CIM poslovi, CIM teretnice i CIM NT.
    // Brojevi se čitaju u pozadini, osvežavaju na 60 s dok se kartice modula vide i odmah po povratku na glavni prozor.
    public partial class MainP
    {
        private const int OsvezavanjeKarticaMs = 60000;
        // Povratak na glavni prozor češće od ovoga ne čita bazu ponovo.
        private static readonly TimeSpan NajmanjeIzmedjuOsvezavanja = TimeSpan.FromSeconds(10);

        private KarticaStanja karticaJobs, karticaTaskovi, karticaMapa, karticaOsoblje;
        private readonly Timer tajmerKartica = new Timer { Interval = OsvezavanjeKarticaMs };
        private PravaKartica pravaKartica;
        private bool karticeSeUcitavaju;
        private DateTime poslednjeOsvezavanje = DateTime.MinValue;

        // Kartice modula Priprema (zahtev 006): CIM poslovi, CIM teretnice i CIM NT; isti tajmer i ista pravila osvežavanja kao Transport.
        private const string SkupTransport = "Transport", SkupPriprema = "Priprema";
        private KarticaStanja karticaCimPoslovi, karticaCimTeretnice, karticaCimNt;
        private PravaPripreme pravaPripreme;

        private void DodajKarticePripreme()
        {
            karticaCimPoslovi = new KarticaStanja("CIM poslovi", Ikona.Dokument, "za prebacivanje", "sa greškom");
            karticaCimPoslovi.Click += (s, e) => Otvori(new frmTmpJobs(), "CIM poslovi");
            karticaCimPoslovi.KlikA += (s, e) => Otvori(new frmTmpJobs(FilterCimPoslova.ZaPrebacivanje), "CIM poslovi · za prebacivanje");
            karticaCimPoslovi.KlikB += (s, e) => Otvori(new frmTmpJobs(FilterCimPoslova.SaGreskom), "CIM poslovi · sa greškom");

            karticaCimTeretnice = new KarticaStanja("CIM teretnice", Ikona.Lista, "za prebacivanje", "upisane danas");
            karticaCimTeretnice.Click += (s, e) => Otvori(new frmTmpTeretnica(), "CIM teretnice");
            karticaCimTeretnice.KlikA += (s, e) => Otvori(new frmTmpTeretnica(FilterCimTeretnica.ZaPrebacivanje), "CIM teretnice · za prebacivanje");
            karticaCimTeretnice.KlikB += (s, e) => Otvori(new frmTmpTeretnica(FilterCimTeretnica.Danas), "CIM teretnice · danas");

            karticaCimNt = new KarticaStanja("CIM NT", Ikona.Stit, "sa razlikama", "primljene danas");
            karticaCimNt.Click += (s, e) => Otvori(new frmTmpNT(), "CIM NT");
            karticaCimNt.KlikA += (s, e) => Otvori(new frmTmpNT(FilterCimNT.Razlike), "CIM NT · razlike");
            karticaCimNt.KlikB += (s, e) => Otvori(new frmTmpNT(FilterCimNT.Danas), "CIM NT · danas");

            karticaCimPoslovi.Saveti("Poslovi agenta (izvor Agent) koji nisu u najavi ni u JOBS-u i nisu pripojeni drugom poslu – svi datumi upisa.",
                "Poslovi agenta (izvor Agent) sa oznakom „Ima greške“ – svi datumi upisa.");
            karticaCimTeretnice.Saveti("Teretnice agenta koje još nisu prebačene u teretnicu i nisu zamenjene novijom.", "Teretnice agenta upisane danas.");
            karticaCimNt.Saveti("Pošiljke sa statusom RAZLIKA ili PROVERITI, ili promenjene posle pregleda (filter „samo razlike“) – svi datumi.",
                "Pošiljke primljene ili izmenjene danas (filter „Izmenjeno od – do“ = danas, bez „samo razlike“).");

            foreach (KarticaStanja k in new[] { karticaCimPoslovi, karticaCimTeretnice, karticaCimNt })
                hero.DodajKarticu(k, SkupPriprema);
        }

        private string SkupModula => aktivniModul == transportModul ? SkupTransport : aktivniModul == pripremaModul && pripremaModul >= 0 ? SkupPriprema : null;

        private void DodajKarticeStanja()
        {
            karticaJobs = new KarticaStanja("Jobs", Ikona.Aktovka, "novih", "sa taskovima");
            karticaJobs.Click += (s, e) => Otvori(new frmOPJobs(), "Jobs");
            karticaJobs.KlikA += (s, e) => Otvori(new frmOPJobs(FilterJobsTaskova.BezTaskova), "Jobs · novi");
            karticaJobs.KlikB += (s, e) => Otvori(new frmOPJobs(FilterJobsTaskova.SaTaskovima), "Jobs · sa taskovima");

            karticaTaskovi = new KarticaStanja("Taskovi", Ikona.Klipbord, "danas", "otvorenih");
            karticaTaskovi.Click += (s, e) => Otvori(new frmOPTaskovi(), "Taskovi");
            karticaTaskovi.KlikA += (s, e) => Otvori(new frmOPTaskovi(FilterTaskova.Danas), "Taskovi · danas");
            karticaTaskovi.KlikB += (s, e) => Otvori(new frmOPTaskovi(FilterTaskova.Otvoreni), "Taskovi · otvoreni");
            karticaTaskovi.KlikC += (s, e) => Otvori(new frmOPTaskovi(FilterTaskova.Kasne), "Taskovi · kasne");

            karticaMapa = new KarticaStanja("Mapa mreže", Ikona.Pin, "zatvora danas", null);
            karticaMapa.Click += (s, e) => Otvori(frmOPStanice.NaMapi(), "Mapa mreže");
            karticaMapa.KlikA += (s, e) => Otvori(frmOPStanice.NaMapi(), "Mapa mreže");

            karticaOsoblje = new KarticaStanja("Osoblje", Ikona.Korisnik, "raspoređeno", "slobodno");
            karticaOsoblje.Click += (s, e) => Otvori(new frmOPDostupnost(), "Osoblje");
            karticaOsoblje.KlikA += (s, e) => Otvori(new frmOPDostupnost(StatusOsobe.Rasporedjen), "Osoblje · raspoređeno");
            karticaOsoblje.KlikB += (s, e) => Otvori(new frmOPDostupnost(StatusOsobe.Slobodan), "Osoblje · slobodno");
            karticaOsoblje.KlikC += (s, e) => Otvori(new frmOPDostupnost(StatusOsobe.Odsutan), "Osoblje · odsutno");

            karticaJobs.Saveti("Aktivni poslovi (nisu predati) bez ijednog taska.", "Aktivni poslovi sa bar jednim taskom koji nije storniran.");
            karticaTaskovi.Saveti("Otvoreni i lansirani taskovi čiji period (ETD – ETA) obuhvata današnji datum.",
                "Svi otvoreni i lansirani taskovi, bez obzira na datum.", "Otvoreni taskovi čiji je kraj (ETA) pre današnjeg datuma.");
            karticaMapa.Saveti("Telegrami sa zatvorom (cela pruga ili svi koloseci) koji su u toku ili još važe danas.", null);
            karticaOsoblje.Saveti("Aktivne osobe u planiranju koje upravo sada imaju poslat ili prihvaćen zadatak.",
                "Aktivne osobe u planiranju bez odsustva i slobodnog dana danas, koje sada nisu raspoređene.",
                "Aktivne osobe u planiranju sa odsustvom (godišnji, bolovanje, ostalo) ili slobodnim danom danas.");

            foreach (KarticaStanja k in new[] { karticaJobs, karticaTaskovi, karticaMapa, karticaOsoblje })
                hero.DodajKarticu(k, SkupTransport);
            DodajKarticePripreme();
            PrikaziCekanje();

            hero.OsveziKartice += (s, e) => { var _ = OsveziKartice(); };
            Shown += (s, e) => PrikaziKarticeZaModul();
            tajmerKartica.Tick += (s, e) => { if (KarticeVidljive) { var _ = OsveziKartice(); } };
            Activated += (s, e) =>
            {
                if (KarticeVidljive && DateTime.Now - poslednjeOsvezavanje >= NajmanjeIzmedjuOsvezavanja) { var _ = OsveziKartice(); }
            };
            Resize += (s, e) => PodesiTajmerKartica();
            Disposed += (s, e) => tajmerKartica.Dispose();
        }

        private bool KarticeVidljive => SkupModula != null && prikazanaForma == null && Visible && WindowState != FormWindowState.Minimized;

        // Poziva se pri promeni modula: tajmer radi samo dok se kartice modula (Transport, Priprema) vide, a povratak na modul odmah osvežava.
        private void PrikaziKarticeZaModul()
        {
            if (hero == null || karticaJobs == null) return;
            hero.PrikaziPrecice(SkupModula);
            PodesiTajmerKartica();
            if (KarticeVidljive && IsHandleCreated) { var _ = OsveziKartice(); }
        }

        private void PodesiTajmerKartica()
        {
            tajmerKartica.Enabled = KarticeVidljive;
        }

        private void Otvori(Saobracaj.Tema.BaseForm forma, string naziv)
        {
            bool pravo = forma is frmOPJobs j ? j.Pravo : forma is frmOPTaskovi t ? t.Pravo : forma is frmOPStanice m ? m.Pravo : forma is frmOPDostupnost d ? d.Pravo
                : forma is frmTmpJobs cp ? cp.Pravo : forma is frmTmpTeretnica ct ? ct.Pravo : forma is frmTmpNT cn && cn.Pravo;
            if (pravo) OtvoriUnutar(forma, naziv); else forma.Dispose();
        }

        private void PrikaziCekanje()
        {
            karticaJobs.Postavi(KarticaStanja.Ucitava, KarticaStanja.Ucitava, false, false);
            karticaTaskovi.Postavi(KarticaStanja.Ucitava, KarticaStanja.Ucitava, false, false);
            karticaMapa.Postavi(KarticaStanja.Ucitava, null, false, false);
            karticaOsoblje.Postavi(KarticaStanja.Ucitava, KarticaStanja.Ucitava, false, false);
            foreach (KarticaStanja k in new[] { karticaCimPoslovi, karticaCimTeretnice, karticaCimNt })
                k.Postavi(KarticaStanja.Ucitava, KarticaStanja.Ucitava, false, false);
        }

        // Čita samo kartice modula koji se vidi (Transport ili Priprema).
        private async Task OsveziKartice()
        {
            if (karticeSeUcitavaju || karticaJobs == null) return;
            karticeSeUcitavaju = true;
            poslednjeOsvezavanje = DateTime.Now;
            try
            {
                if (SkupModula == SkupPriprema) { await OsveziKarticePripreme(); return; }
                PravaKartica prava = pravaKartica;
                StanjeKartica stanje = null;
                try
                {
                    await Task.Run(() =>
                    {
                        // Prava se čitaju jednom po pokretanju programa; bez njih brojevi se ipak učitavaju.
                        if (prava == null)
                            try { prava = KarticeRepo.Prava(); }
                            catch (Exception) { }
                        stanje = KarticeRepo.Ucitaj();
                    });
                }
                catch (Exception) { }
                if (IsDisposed) return;
                if (prava != null) pravaKartica = prava;
                PrikaziStanje(stanje, pravaKartica);
            }
            finally
            {
                karticeSeUcitavaju = false;
            }
        }

        private async Task OsveziKarticePripreme()
        {
            PravaPripreme prava = pravaPripreme;
            StanjePripreme stanje = null;
            try
            {
                await Task.Run(() =>
                {
                    if (prava == null)
                        try { prava = KarticeRepo.PravaPripreme(); }
                        catch (Exception) { }
                    stanje = KarticeRepo.UcitajPripremu();
                });
            }
            catch (Exception) { }
            if (IsDisposed) return;
            if (prava != null) pravaPripreme = prava;
            karticaCimPoslovi.Omogucena = pravaPripreme == null || pravaPripreme.Poslovi;
            karticaCimTeretnice.Omogucena = pravaPripreme == null || pravaPripreme.Teretnice;
            karticaCimNt.Omogucena = pravaPripreme == null || pravaPripreme.NT;
            // posao sa greškom i NT razlika traže pažnju (isticanje broja), teretnice danas i NT danas su samo informacija
            karticaCimPoslovi.Postavi(Broj(stanje?.PosloviZaPrebacivanje), Broj(stanje?.PosloviSaGreskom), false, stanje?.PosloviSaGreskom > 0);
            karticaCimTeretnice.Postavi(Broj(stanje?.TeretniceZaPrebacivanje), Broj(stanje?.TeretniceDanas), false, false);
            karticaCimNt.Postavi(Broj(stanje?.NtRazlike), Broj(stanje?.NtDanas), stanje?.NtRazlike > 0, false);
            hero.PostaviAzurirano(stanje == null ? "Nije ažurirano" : "Ažurirano " + stanje.Sada.ToString("HH:mm"));
        }

        // Bez veze sa bazom brojevi su „–“, a kartice i dalje otvaraju forme (pravo proverava sama forma).
        private void PrikaziStanje(StanjeKartica s, PravaKartica prava)
        {
            karticaJobs.Omogucena = prava == null || prava.Jobs;
            karticaTaskovi.Omogucena = prava == null || prava.Taskovi;
            karticaMapa.Omogucena = prava == null || prava.Mapa;
            karticaOsoblje.Omogucena = prava == null || prava.Osoblje;

            karticaJobs.Postavi(Broj(s?.JobsNovi), Broj(s?.JobsSaTaskovima), s?.JobsNovi > 0, false);
            if (s?.JobsNovi > 0 && s.NajstarijiNovi.HasValue)
            {
                int dana = Math.Max(0, (int)(s.Sada.Date - s.NajstarijiNovi.Value.Date).TotalDays);
                karticaJobs.Saveti("Aktivni poslovi (nisu predati) bez ijednog taska. Najstariji: " + (dana == 0 ? "danas" : "pre " + dana + (dana == 1 ? " dan" : " dana")) + ".",
                    "Aktivni poslovi sa bar jednim taskom koji nije storniran.");
            }

            int kasni = s?.TaskoviKasni ?? 0;
            karticaTaskovi.Postavi(Broj(s?.TaskoviDanas), Broj(s?.TaskoviOtvoreni), false, false, kasni > 0 ? "kasni: " + kasni : null, true);

            // Zatvor nije greška u planu, pa se broj ne ističe; bez zatvora ispod broja piše „nema zatvora“.
            karticaMapa.OpisA = s?.ZatvoriDanas == 0 ? "nema zatvora" : "zatvora danas";
            karticaMapa.Postavi(Broj(s?.ZatvoriDanas), null, false, false);

            karticaOsoblje.Postavi(Broj(s?.OsobljeRasporedjeno), Broj(s?.OsobljeSlobodno), false, s?.OsobljeSlobodno == 0,
                s?.OsobljeOdsutno.HasValue == true ? "odsutno: " + s.OsobljeOdsutno.Value : null);

            hero.PostaviAzurirano(s == null ? "Nije ažurirano" : "Ažurirano " + s.Sada.ToString("HH:mm"));
        }

        private static string Broj(int? n)
        {
            return n.HasValue ? n.Value.ToString("#,##0") : KarticaStanja.Greska;
        }
    }
}
