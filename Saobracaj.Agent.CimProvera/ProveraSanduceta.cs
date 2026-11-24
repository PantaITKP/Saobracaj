using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Saobracaj.Agent.CimProvera.Mail;

namespace Saobracaj.Agent.CimProvera
{
    /// <summary>
    /// v3.2 (PROMPT_v3.2 tačka 7): provera sandučeta pre uključivanja – SAMO ČITANJE. Folderi (INBOX i folder poslatih koji agent čita) se
    /// otvaraju sa FolderAccess.ReadOnly (EXAMINE), ne menja se nijedan flag, ništa se ne briše i ne šalje (komanda je u BezSlanja – SMTP se ne
    /// inicijalizuje). Po folderu: broj poruka, UIDVALIDITY i da li je isti kao zapisan (stanje.json agenta i arhiva\indeks.csv), UIDNEXT,
    /// za INBOX i da li je UIDNEXT posle poslednjeg arhiviranog/obrađenog UID-a (899 → prvi novi mail dobija UID ≥ 900).
    /// Prvi red izlaza je tačno „SPREMNO ZA UKLJUČIVANJE: DA“ ili „SPREMNO ZA UKLJUČIVANJE: NE“, zatim razlozi.
    /// Komanda: <c>--proveri-sanduce</c> (pod servisnim nalogom: Proveri-Sanduce.ps1 preko fajla komanda.zahtev i zadatka arhiviranja).
    /// </summary>
    internal static class ProveraSanduceta
    {
        public const string Komanda = "--proveri-sanduce";
        public const string ImeIzlaza = "provera_sanduceta.txt";
        public const string Spremno = "SPREMNO ZA UKLJUČIVANJE: ";

        /// <summary>Stanje jednog foldera na serveru i ono što je agent o njemu zapisao.</summary>
        internal sealed class Folder
        {
            public string Ime = "";
            public bool Dolazni;
            /// <summary>Folder nije otvoren (greška IMAP-a) – ostala polja ne važe.</summary>
            public string Greska;
            public int Poruka;
            public long UidValidity;
            /// <summary>UIDNEXT sa servera; null = server ga nije dao.</summary>
            public long? UidNext;
            /// <summary>UID-ovi poruka koje su sada na serveru (SEARCH ALL, samo čitanje).</summary>
            public List<long> Uidovi = new List<long>();
            /// <summary>stanje.json (agenti@…|folder): UIDVALIDITY i poslednji obrađen UID; 0 = nije zapisano.</summary>
            public long UidValidityStanje, PoslednjiUidStanje;
            /// <summary>arhiva: UIDVALIDITY poslednjeg reda indeks.csv za folder (bez redova: arhiva\&lt;folder&gt;\uidvalidity.txt); 0 = nema arhive.</summary>
            public long UidValidityArhive;
            /// <summary>arhiva: poslednji arhiviran UID sa UIDVALIDITY-jem servera (0 = nema).</summary>
            public long PoslednjiUidArhive;
            /// <summary>stanje.json: nulta tačka (samo INBOX), ako je za isti UIDVALIDITY.</summary>
            public long NultaTackaUid;
        }

        /// <summary>
        /// Prag za INBOX: prvi novi mail mora dobiti UID veći od svega što je već arhivirano ili obrađeno (nulta tačka 899 → 900).
        /// 0 = prag ne može da se odredi (nema arhive ni stanja).
        /// </summary>
        internal static long Prag(Folder f) => Math.Max(Math.Max(f.PoslednjiUidArhive, f.PoslednjiUidStanje), f.NultaTackaUid) is var m && m > 0 ? m + 1 : 0;

        private static string Uv(long v) => v == 0 ? "nije zapisan" : v.ToString(CultureInfo.InvariantCulture);

        /// <summary>
        /// Ocena (bez IMAP-a, za testove): redovi izlaza – prvi je „SPREMNO ZA UKLJUČIVANJE: DA|NE“, zatim razlozi („  - …“), zatim
        /// pojedinosti po folderu. <paramref name="greskaVeze"/> = sanduče nije pročitano (prijava, mreža).
        /// </summary>
        internal static List<string> Oceni(string nalog, IList<Folder> folderi, string greskaVeze, DateTimeOffset sada, out bool spreman)
        {
            var razlozi = new List<string>();
            var detalji = new List<string>();
            if (greskaVeze != null) razlozi.Add("sanduče " + nalog + " nije pročitano: " + greskaVeze);
            if (greskaVeze == null && !folderi.Any(x => x.Dolazni)) razlozi.Add("dolazni folder (INBOX) nije pročitan");
            foreach (var f in folderi)
            {
                if (f.Greska != null)
                {
                    razlozi.Add(f.Ime + ": folder nije otvoren – " + f.Greska);
                    detalji.Add(f.Ime + ": GREŠKA – " + f.Greska);
                    continue;
                }
                // UIDVALIDITY: mora biti isti kao u stanju agenta i u arhivi (bar jedno od ta dva mora postojati)
                if (f.UidValidityStanje == 0 && f.UidValidityArhive == 0)
                    razlozi.Add(f.Ime + ": UIDVALIDITY " + f.UidValidity + " nije zapisan ni u stanju agenta (stanje.json) ni u arhivi – nema sa čim da se uporedi");
                if (f.UidValidityStanje != 0 && f.UidValidityStanje != f.UidValidity)
                    razlozi.Add(f.Ime + ": UIDVALIDITY se promenio – u stanju agenta " + f.UidValidityStanje + ", na serveru " + f.UidValidity
                                + " (folder je obrisan i napravljen ponovo); agent ovaj folder ne bi obrađivao – javiti Claude-u");
                if (f.UidValidityArhive != 0 && f.UidValidityArhive != f.UidValidity)
                    razlozi.Add(f.Ime + ": UIDVALIDITY se promenio – u arhivi " + f.UidValidityArhive + ", na serveru " + f.UidValidity + " – javiti Claude-u");
                string Isto(long zapisan) => zapisan == 0 ? "nije zapisan" : zapisan + (zapisan == f.UidValidity ? " (isto)" : " (RAZLIKUJE SE)");
                var red = f.Ime + ": poruka " + f.Poruka + "; UIDVALIDITY " + f.UidValidity + " – u stanju agenta " + Isto(f.UidValidityStanje) + ", u arhivi " + Isto(f.UidValidityArhive)
                          + "; UIDNEXT " + (f.UidNext.HasValue ? f.UidNext.Value.ToString(CultureInfo.InvariantCulture) : "nepoznat");
                if (f.Dolazni)
                {
                    var prag = Prag(f);
                    if (prag == 0) razlozi.Add(f.Ime + ": nema poslednjeg arhiviranog ni obrađenog UID-a (arhiva\\indeks.csv, stanje.json) – prag za UIDNEXT ne može da se odredi");
                    else if (!f.UidNext.HasValue) razlozi.Add(f.Ime + ": server nije dao UIDNEXT – ne može da se proveri da novi mail dobija UID ≥ " + prag);
                    else if (f.UidNext.Value < prag)
                        razlozi.Add(f.Ime + ": UIDNEXT " + f.UidNext.Value + " je manji od " + prag + " – novi mail bi dobio UID koji je već arhiviran ili obrađen (nulta tačka " + (prag - 1) + ")");
                    if (prag > 0)
                    {
                        red += " – prvi novi mail dobija UID " + (f.UidNext.HasValue ? f.UidNext.Value.ToString(CultureInfo.InvariantCulture) : "?") + ", treba ≥ " + prag
                               + " (poslednji arhiviran UID " + Uv(f.PoslednjiUidArhive) + ", obrađen " + Uv(f.PoslednjiUidStanje) + "): "
                               + (f.UidNext.HasValue && f.UidNext.Value >= prag ? "da" : "NE");
                        var stare = f.Uidovi.Count(u => u < prag);
                        var nove = f.Uidovi.Count(u => u >= prag);
                        red += Environment.NewLine + "    u folderu: " + stare + " poruka sa UID ≤ " + (prag - 1) + (stare > 0 ? " (već u arhivi; brisanje je na korisniku)" : "")
                               + ", " + nove + " poruka sa UID ≥ " + prag + (nove > 0 ? " (stigle posle poslednjeg arhiviranja – arhiviraju se pri uključivanju)" : "");
                        // UID-ovi od praga do UIDNEXT−1 kojih nema ni na serveru ni u arhivi: stigli posle poslednjeg arhiviranja i obrisani (nisu sačuvani)
                        var nedostaje = f.UidNext.HasValue && f.UidNext.Value > prag ? (f.UidNext.Value - prag) - nove : 0;
                        if (nedostaje > 0)
                            red += Environment.NewLine + "    PAŽNJA: " + nedostaje + " UID-ova između " + prag + " i " + (f.UidNext.Value - 1)
                                   + " nema ni na serveru ni u arhivi (stigli posle poslednjeg arhiviranja i obrisani?) – javiti Claude-u";
                    }
                }
                detalji.Add(red);
            }
            spreman = razlozi.Count == 0;
            var izlaz = new List<string> { Spremno + (spreman ? "DA" : "NE") };
            if (!spreman) { izlaz.Add("Razlozi:"); izlaz.AddRange(razlozi.Select(x => "  - " + x)); }
            izlaz.Add("Provera sandučeta " + nalog + " – " + sada.ToString("yyyy-MM-dd HH:mm zzz", CultureInfo.InvariantCulture)
                      + " (samo čitanje: folderi otvoreni ReadOnly, flagovi se ne menjaju, ništa se ne briše i ne šalje)");
            izlaz.AddRange(detalji);
            return izlaz;
        }

        /// <summary>Zapisane vrednosti za folder (stanje.json i arhiva) – bez IMAP-a.</summary>
        internal static void Zapisano(Folder f, Stanje stanje, string nalog, List<ZapisArhive> indeks, Arhiva arhiva)
        {
            if (stanje.Folderi.TryGetValue(Stanje.KljucSanduceta(nalog, f.Ime), out var fs))
            {
                f.UidValidityStanje = fs.UidValidity;
                f.PoslednjiUidStanje = fs.UidValidity == f.UidValidity ? fs.PoslednjiUid : 0;
            }
            var redovi = (indeks ?? new List<ZapisArhive>()).Where(z => string.Equals(z.Folder, f.Ime, StringComparison.OrdinalIgnoreCase)).ToList();
            f.UidValidityArhive = redovi.Count > 0 ? redovi[redovi.Count - 1].UidValidity : arhiva?.PrvaUidValidity(f.Ime) ?? 0;
            f.PoslednjiUidArhive = redovi.Where(z => z.UidValidity == f.UidValidity).Select(z => z.Uid).DefaultIfEmpty(0).Max();
            if (f.Dolazni && stanje.NultaTackaUidValidity == f.UidValidity && string.Equals(stanje.NultaTackaNalog, nalog, StringComparison.OrdinalIgnoreCase))
                f.NultaTackaUid = stanje.NultaTackaUid;
        }

        /// <summary>Folder na serveru – samo čitanje (EXAMINE, SEARCH ALL, STATUS); flagovi se ne menjaju.</summary>
        private static Folder ProcitajFolder(MailKit.IMailFolder f, bool dolazni)
        {
            var r = new Folder { Ime = f.FullName, Dolazni = dolazni };
            f.Open(MailKit.FolderAccess.ReadOnly);
            r.Poruka = f.Count;
            r.UidValidity = f.UidValidity;
            r.UidNext = f.UidNext?.Id;
            r.Uidovi = f.Count == 0 ? new List<long>() : f.Search(MailKit.Search.SearchQuery.All).Select(u => (long)u.Id).OrderBy(u => u).ToList();
            if (!r.UidNext.HasValue)
                try
                {
                    // server nije dao UIDNEXT pri EXAMINE: folder se zatvara (EXAMINE – ništa se ne briše) i čita STATUS
                    f.Close(false);
                    f.Status(MailKit.StatusItems.UidNext);
                    r.UidNext = f.UidNext?.Id;
                }
                catch { }
            return r;
        }

        /// <summary>Komanda --proveri-sanduce: izlaz na konzolu i u provera_sanduceta.txt pored exe-a. Kod 0 = provera urađena (DA ili NE), 1 = sanduče nije pročitano.</summary>
        internal static int Pokreni(AgentConfig cfg, Log log)
        {
            var stanje = Stanje.Ucitaj(cfg.StanjeFolder);
            var arhiva = new Arhiva(Program.ArhivaKoren(cfg));
            List<ZapisArhive> indeks;
            try { indeks = arhiva.Procitaj(); }
            catch (Exception ex) { indeks = new List<ZapisArhive>(); log.Upozorenje("Provera sandučeta: indeks arhive nije pročitan: " + ex.Message); }
            var folderi = new List<Folder>();
            string greska = null;
            try
            {
                using (var s = new Sanduce(cfg))
                {
                    s.Povezi();
                    folderi.Add(ProcitajFolder(s.Dolazni(), true));
                    if (cfg.CitajOdlazne)
                        try { folderi.Add(ProcitajFolder(s.Odlazni(), false)); }
                        catch (Exception ex) { folderi.Add(new Folder { Ime = string.IsNullOrEmpty(cfg.OdlazniFolder) ? "folder poslatih" : cfg.OdlazniFolder, Greska = ex.Message }); }
                }
            }
            catch (Exception ex) { greska = ex.GetType().Name + ": " + ex.Message; }
            foreach (var f in folderi.Where(x => x.Greska == null)) Zapisano(f, stanje, cfg.Nalog, indeks, arhiva);
            var redovi = Oceni(cfg.Nalog, folderi, greska, DateTimeOffset.Now, out var spreman);
            foreach (var r in redovi) Console.WriteLine(r);
            try { File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ImeIzlaza), string.Join(Environment.NewLine, redovi) + Environment.NewLine, new UTF8Encoding(false)); }
            catch (Exception ex) { log.Upozorenje("Provera sandučeta: " + ImeIzlaza + " nije upisan: " + ex.Message); }
            log.Info("Provera sandučeta (samo čitanje): " + string.Join(" | ", redovi));
            return greska == null ? 0 : 1;
        }
    }

    /// <summary>
    /// v3.2 (tačka 7, tačka 2): promena UIDVALIDITY foldera. Agent tada folder NE obrađuje ispočetka i NE preskače poruke tiho: prolaz za taj folder
    /// staje, ide INTERNO upozorenje (postojeći mehanizam Upozori → Slanje.Posalji, prekidač) i red u logu da treba ponovo pokrenuti Ukljuci-TestRezim.ps1.
    /// Stanje foldera (UIDVALIDITY, poslednji UID) se ne menja – novu nultu tačku postavlja Ukljuci-TestRezim.ps1 (nulta-tacka-arhiva).
    /// </summary>
    internal static class PromenaUidValidity
    {
        internal enum Odluka
        {
            /// <summary>Folder još nema zapisan UIDVALIDITY (novo sanduče, posle reseta) – zapisuje se i čita se od nulte tačke / ImportOd.</summary>
            Prvi,
            /// <summary>Isti UIDVALIDITY – obrada ide dalje od poslednjeg UID-a.</summary>
            Isti,
            /// <summary>UIDVALIDITY se promenio – folder se ne obrađuje dok se ponovo ne pokrene Ukljuci-TestRezim.ps1.</summary>
            Promenjen,
        }

        internal static Odluka Odluci(long zapisan, long naServeru) => zapisan == 0 ? Odluka.Prvi : zapisan == naServeru ? Odluka.Isti : Odluka.Promenjen;

        /// <summary>Tekst za log i INTERNO upozorenje (bez sadržaja poruka).</summary>
        internal static string Poruka(string nalog, string folder, long zapisan, long naServeru, long poslednjiUid) =>
            "UIDVALIDITY foldera " + folder + " (" + nalog + ") se promenio: zapisano " + zapisan + ", na serveru " + naServeru + ". "
            + "Agent ovaj folder NE obrađuje – ni ispočetka ni preskakanjem poruka (poslednji obrađen UID " + poslednjiUid + " važi za stari UIDVALIDITY); "
            + "poruke ostaju u sandučetu, a zadatak arhiviranja ih i dalje arhivira (novi podfolder arhive). "
            + "Potrebno: Iskljuci-Hitno.ps1, pa ponovo Ukljuci-TestRezim.ps1 (arhiviranje i nova nulta tačka za novi UIDVALIDITY). "
            + "Do tada se folder preskače u svakom prolazu.";
    }
}
