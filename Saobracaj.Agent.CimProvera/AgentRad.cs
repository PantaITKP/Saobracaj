using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MailKit;
using MimeKit;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Agent.CimProvera.Mail;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Agent.CimProvera.Pravila;
using Saobracaj.Agent.CimProvera.Prilozi;
using Saobracaj.Common.Text;

namespace Saobracaj.Agent.CimProvera
{
    /// <summary>
    /// Jedan prolaz kroz sanduče: INBOX (dolazni) i Sent (odlazni). Svaki novi mail se obrađuje tačno jednom:
    /// prilozi se otvaraju jedan po jedan; ako nijedan nije CIM/CUV, mail se preskače. Ako jeste, šalje se izveštaj.
    /// </summary>
    internal sealed class AgentRad
    {
        private readonly AgentConfig cfg;
        private readonly Log log;
        private readonly bool dryRun;
        private ObradaPoruke obradaPoruke;

        public AgentRad(AgentConfig cfg, Log log, bool dryRun)
        {
            this.cfg = cfg; this.log = log; this.dryRun = dryRun; Izvestaj.Potpis = PotpisIzvestaja.Iz(cfg);
            Saobracaj.Common.Text.TekstUtil.UpozorenjeNormalizacije = t => log?.Upozorenje("    " + t);
        }

        public int Pokreni()
        {
            var stanje = Stanje.Ucitaj(cfg.StanjeFolder);
            // ključ je ponovo ispravan: sledeći kvar ključa se opet javlja
            if (WordUPdf.KljucUcitan) stanje.Upozorenja.Remove("syncfusion-kljuc");
            File.WriteAllText(Path.Combine(cfg.StanjeFolder, "heartbeat.txt"), DateTimeOffset.Now.ToString("o"));
            // v3.0.5: prekidač – hitno isključivanje (fajl SLANJE_ZAUSTAVLJENO) ili režim koji nije Test / Live sa odobrenim spiskom:
            // prolaz se ne izvršava (pošta se ne čita, ništa se ne šalje i ne upisuje); poruke čekaju sledeći ispravan prolaz
            var blokada = Prekidac.RazlogBlokade(cfg);
            if (blokada != null)
            {
                log.Greska("INTERNO: prolaz se ne izvršava – " + blokada + ". Pošta se ne čita, ništa se ne šalje i ne upisuje.");
                return 1;
            }
            if (!dryRun) Slanje.ZapisSlanja = (m, ok, razlog) => DnevniSazetak.ZapisiSlanje(cfg.StanjeFolder, DateTime.Now, m, ok, razlog);
            PravilaSkup pravila;
            try { pravila = PravilaSkup.Ucitaj(cfg.PravilaFolder, cfg.PravilaFajl, cfg.StanjeFolder, log); }
            catch (Exception ex) { log.Greska("Pravila nisu učitana", ex); Upozori(stanje, "pravila", "Pravila nisu učitana: " + ex.Message); return 1; }

            using var citac = new LokalniCitac(cfg, log, pravila.Kp);
            var obrada = new Obrada(pravila, citac, log, cfg.PragPouzdanosti) { RanijiListovi = () => IstorijaListova.Ucitaj(cfg.StanjeFolder), CekajuciCit7Izvor = () => CekajuciCit7.Ucitaj(cfg.StanjeFolder) };
            // v3.0: tok obrade poruke je u jezgru (ObradaPoruke) – isti za agenta, CimRadionica i ponovnu obradu
            obradaPoruke = new ObradaPoruke(cfg, log, obrada, pravila, stanje, dryRun) { UpozoriSpolja = (k, t, h) => Upozori(stanje, k, t, h) };
            int obradjeno = 0;
            try
            {
                log.Info("Program " + VerzijaPrograma + ", pravila " + pravila.Verzija + ".");
                // v3.1 (tačka 5): čitanje preko API-ja – u logu samo da li je uključeno i da li je ključ učitan (nikad ključ ni sadržaj)
                log.Info("Čitanje preko API-ja: " + (cfg.CitanjeApi ? "uključeno (" + cfg.ApiModel + ", limit " + cfg.ApiDnevniLimitStrana + " strana/dan), ključ učitan: " + (string.IsNullOrEmpty(cfg.ApiKljuc) ? "ne" : "da") + ", klijent: HttpClient" : "isključeno") + ".");
                DnevniSazetak.CenaApiUlaz = cfg.ApiCenaUlaz; DnevniSazetak.CenaApiIzlaz = cfg.ApiCenaIzlaz; DnevniSazetak.LimitApiStrana = cfg.ApiDnevniLimitStrana;
                // v3.2.1 (tačka 7): u kešu API-ja samo odgovori ispravnog oblika – neispravni zapisi se brišu na početku prolaza
                if (cfg.CitanjeApi)
                {
                    var kesApi = string.IsNullOrEmpty(cfg.ApiKesFolder) ? System.IO.Path.Combine(cfg.StanjeFolder, "api_kes") : cfg.ApiKesFolder;
                    var obrisano = Saobracaj.Agent.CimProvera.Citanje.CitanjeApi.OcistiKes(kesApi);
                    if (obrisano > 0) log.Info("API keš: obrisano neispravnih zapisa " + obrisano + ".");
                }
                if (stanje.NultaTackaNalog != null)
                    log.Info("Nulta tačka: vreme reseta " + (stanje.NultaTacka.HasValue ? stanje.NultaTacka.Value.ToString("dd.MM.yyyy HH:mm:ss zzz") : "–") + ", UID " + (stanje.NultaTackaUid > 0 ? stanje.NultaTackaUid + " (" + stanje.NultaTackaNalog + ", UIDVALIDITY " + stanje.NultaTackaUidValidity + ")" : "još nije zapisan (zapisuje se u ovom krugu)") + " – obrađuju se samo poruke primljene posle reseta.");
                log.Info("Sanduče: " + cfg.Nalog + " (From " + cfg.PosiljalacIzvestaja + ", Reply-To " + cfg.ReplyTo + (cfg.Rezim == Rezim.Test ? ", test primalac " + cfg.IzvestajAdresa : "") + ", režim " + cfg.Rezim + ")");
                log.Info("Prekidač: " + (Prekidac.Vazeci(cfg, out _) == Rezim.Test ? "režim Test – slanje isključivo na " + Slanje.TestnaAdresa
                         : "režim Live – spoljni primaoci samo sa odobrenog spiska (" + cfg.OdobreniPosiljaoci.Count + ")") + "; upis u bazu " + (cfg.UpisUBazu ? "Izvor = " + cfg.IzvorUpisa : "isključen") + ".");
                using (var s = new Sanduce(cfg))
                {
                    s.Povezi();
                    var folderi = new List<(IMailFolder f, bool odlazni)> { (s.Dolazni(), false) };
                    if (cfg.CitajOdlazne) folderi.Add((s.Odlazni(), true));
                    var indeks = IndeksPrvihIzvestaja(s, stanje);
                    foreach (var (f, odlazni) in folderi)
                        obradjeno += ObradiFolder(f, odlazni, obrada, pravila, stanje, s, indeks);
                }
            }
            catch (Exception ex)
            {
                log.Greska("Rad sa sandučetom " + cfg.Nalog + " nije uspeo", ex);
                // v3.2.4 (E): upozorenje tek posle 3 uzastopna neuspela prolaza (≈ 6 min), jednom po prekidu; vremena lokalna
                var (prekid, posalji, tekstPrekida) = PrekidVeze.Neuspeh(stanje.PrekidSanduceta, DateTimeOffset.Now, ex.Message);
                stanje.PrekidSanduceta = prekid;
                log.Upozorenje(tekstPrekida);
                if (posalji && Upozori(stanje, "imap", "Agent ne može da pročita sanduče " + cfg.Nalog + ". " + tekstPrekida, 1)) prekid.UpozorenjePoslato = true;
                // v3.3.7 (K12): mail ide preko istog servera – upozorenje i drugim kanalom (fajl UPOZORENJE_<datum>.txt u korenu agenta, Windows event log)
                if (posalji && !prekid.VanMailaZapisano && !dryRun)
                    try
                    {
                        var f = PrekidVeze.ZapisiVanMaila(KorenAgenta(), "Agent ne može da pročita sanduče " + cfg.Nalog + ". " + tekstPrekida, DateTimeOffset.Now, log.Upozorenje);
                        prekid.VanMailaZapisano = true;
                        log.Upozorenje("Upozorenje zapisano u " + f + ".");
                    }
                    catch (Exception ex2) { log.Upozorenje("Upozorenje van maila nije zapisano: " + ex2.Message); }
                if (!dryRun) stanje.Sacuvaj();
                return 1;
            }
            // v3.2.4 (E): veza se vratila – zapis prekida za dnevni sažetak i (ako je upozorenje poslato) kratko obaveštenje
            if (stanje.PrekidSanduceta is PrekidVeze bio)
            {
                var sada = DateTimeOffset.Now;
                var tekstOporavka = PrekidVeze.Oporavak(bio, sada, obradjeno);
                log.Info(tekstOporavka);
                if (!dryRun) try { DnevniSazetak.ZapisiPrekid(cfg.StanjeFolder, bio, sada, obradjeno); } catch (Exception ex) { log.Upozorenje("Prekid veze nije upisan u dnevnik: " + ex.Message); }
                // v3.3.7 (K12): obaveštenje o oporavku i kada upozorenje mailom nije prošlo (prekid od najmanje 3 prolaza), uz red u fajlu upozorenja
                if (bio.UpozorenjePoslato || bio.Neuspelih >= PrekidVeze.PragProlaza) Upozori(stanje, "imap-ponovo-radi", tekstOporavka, 0);
                if (bio.VanMailaZapisano && !dryRun)
                    try { PrekidVeze.ZapisiVanMaila(KorenAgenta(), tekstOporavka, sada, log.Upozorenje); } catch (Exception ex2) { log.Upozorenje("Oporavak nije zapisan u fajl upozorenja: " + ex2.Message); }
                stanje.PrekidSanduceta = null;
            }
            // v3.2.4 (H): uz dnevni INDEKS – poslovi agenta (Izvor = 'Agent') otvoreni ili menjani danas, isti format kao poslovi_provera.json
            if (!dryRun && obradjeno > 0 && cfg.UpisUBazu && !string.IsNullOrEmpty(cfg.Konekcija) && !string.IsNullOrEmpty(cfg.AnalizaFolder))
                try
                {
                    var dan = DateTime.Today;
                    var fajl = Path.Combine(cfg.AnalizaFolder, dan.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), "poslovi_agent.json");
                    Baza.SnimakPoslova.Sacuvaj(Baza.SnimakPoslova.Napravi(cfg.Konekcija, cfg.IzvorUpisa, dan), fajl);
                }
                catch (Exception ex) { log.Upozorenje("poslovi_agent.json nije upisan: " + ex.Message); }
            DnevnaListaSifarnika(stanje);
            DnevniSazetakAkoTreba(stanje);
            if (!dryRun) stanje.Sacuvaj();
            // v3.4.0 (A10/N24): obrađeno = svi završeni mailovi (i bez izveštaja); posebno broj poslatih izveštaja
            log.Info(KrajProlaza(obradjeno, izvestajaUKrugu, citac.BrojOcrStrana));
            return 0;
        }

        /// <summary>
        /// Režim Test: indeks prvih izveštaja (stanje\prvi_izvestaji.json). Posle reseta se sastavlja jednom, iz rezervne
        /// kopije stanja, logova i izveštaja agenta u sandučetu (samo čitanje). U režimu Live poređenja nema.
        /// </summary>
        private IndeksPrvih IndeksPrvihIzvestaja(Sanduce s, Stanje stanje)
        {
            if (cfg.Rezim != Rezim.Test) return null;
            if (stanje.PrviIzvestajiIzgraditi && !dryRun)
            {
                try
                {
                    var fold = new List<IMailFolder> { s.Dolazni() };
                    try { fold.Add(s.Odlazni()); } catch (Exception ex) { log.Upozorenje("Prvi izveštaji: folder poslatih nije dostupan: " + ex.Message); }
                    var ind = Poredjenje.Izgradi(cfg, stanje, fold, log);
                    ind.Sacuvaj(cfg.StanjeFolder);
                    stanje.PrviIzvestajiIzgraditi = false;
                    stanje.Sacuvaj();
                }
                catch (Exception ex) { log.Greska("Prvi izveštaji nisu sastavljeni (pokušava se u sledećem prolazu)", ex); }
            }
            return IndeksPrvih.Ucitaj(cfg.StanjeFolder);
        }

        /// <summary>Odeljak poređenja sa prvim izveštajem za iste fajlove (null kada nema prvog izveštaja).</summary>
        private string Poredi(IndeksPrvih indeks, Sanduce s, IMailFolder f, IEnumerable<string> fajlovi, RezultatProvere r, PravilaSkup pravila, bool en,
            string sadaOpis, long uid)
        {
            if (indeks == null) return null;
            try
            {
                var prvi = indeks.Za(fajlovi);
                if (prvi.Count == 0) return null;
                var lista = new List<Poredjenje.PrviZaFajl>();
                foreach (var (p, fl) in prvi)
                {
                    List<Poredjenje.Stavka> st = null;
                    try { st = Poredjenje.StavkePrvog(p, ime => s.Folder(ime)); }
                    catch (Exception ex) { log.Upozorenje("    prvi izveštaj (UID " + p.IzvestajUid + ") nije pročitan: " + ex.Message); }
                    lista.Add(new Poredjenje.PrviZaFajl { Prvi = p, Fajlovi = fl, StavkePre = st });
                }
                if (!f.IsOpen) f.Open(FolderAccess.ReadOnly);
                var imaR = r != null && r.ImaTovarniList;
                var tekst = Poredjenje.Tekst(lista, sadaOpis, imaR ? r.BrojGresaka : (int?)null, imaR ? r.BrojUpozorenja : (int?)null,
                    r?.Listovi.SelectMany(l => l.Nalazi).Select(n => n.Pravilo).Distinct(), imaR ? Izvestaj.TekstZaPoredjenje(r, en) : null, out var zaLog);
                log.Info("  UID " + uid + ": poređenje sa prvim izveštajem – " + zaLog);
                return tekst;
            }
            catch (Exception ex)
            {
                if (!f.IsOpen) f.Open(FolderAccess.ReadOnly);
                log.Upozorenje("  UID " + uid + ": poređenje sa prvim izveštajem nije uspelo: " + ex.Message);
                return null;
            }
        }


        private static string Regex(string s) => System.Text.RegularExpressions.Regex.Replace(s ?? "", @"\s+", " ").Trim();

        /// <summary>Verzija programa (csproj &lt;Version&gt;), npr. „2.8.1“.</summary>
        /// <summary>v3.8.1 (C1): folder poslednjeg zlatnog skupa na serveru – &lt;koren agenta&gt;\Merenje\zlatni (isto kao --merenje).</summary>
        internal static string ZlatniMerenja(AgentConfig cfg) => Path.Combine(Path.GetDirectoryName((cfg.StanjeFolder ?? "stanje").TrimEnd('\\', '/')) ?? AppDomain.CurrentDomain.BaseDirectory, "Merenje", "zlatni");

        internal static string VerzijaPrograma
        {
            get
            {
                var v = typeof(AgentRad).Assembly.GetName().Version;
                return v == null ? "?" : v.Major + "." + v.Minor + "." + v.Build;
            }
        }


        /// <summary>v3.4.0 (A10/N24): broj izveštaja poslatih u ovom prolazu (svi folderi).</summary>
        private int izvestajaUKrugu;

        /// <summary>v3.4.0 (A10/N24): red loga na kraju prolaza – „Kraj: obrađeno N poruka (izveštaj za M); OCR strana K.“ (početak reda čitaju skripte i F0.6).</summary>
        internal static string KrajProlaza(int obradjeno, int izvestaja, int ocrStrana) =>
            "Kraj: obrađeno " + obradjeno + " poruka" + (obradjeno > 0 ? " (izveštaj za " + izvestaja + ")" : "") + "; OCR strana " + ocrStrana + ".";

        private int ObradiFolder(IMailFolder f, bool odlazni, Obrada obrada, PravilaSkup pravila, Stanje stanje, Sanduce sanduce, IndeksPrvih indeks)
        {
            f.Open(FolderAccess.ReadOnly);
            // stanje po sanduču (v2.7.1): „agenti@…|INBOX“ – zapisi drugog sanduča (npr. ranije stefan.obradovic@) se ne koriste
            var fs = stanje.FolderSanduceta(cfg.Nalog, f.FullName, DateTimeOffset.Now);
            // v3.2 (PROMPT_v3.2 tačka 7): promena UIDVALIDITY (folder obrisan i napravljen ponovo) – folder se NE čita ispočetka (ranije: od nulte
            // tačke / ImportOd) i poruke se NE preskaču tiho: prolaz za ovaj folder staje, INTERNO upozorenje (jednom u 24 h) i red u logu da treba
            // ponovo pokrenuti Ukljuci-TestRezim.ps1. Stanje foldera se ne menja – novu nultu tačku postavlja nulta-tacka-arhiva.
            switch (PromenaUidValidity.Odluci(fs.UidValidity, f.UidValidity))
            {
                case PromenaUidValidity.Odluka.Promenjen:
                    var tekst = PromenaUidValidity.Poruka(cfg.Nalog, f.FullName, fs.UidValidity, f.UidValidity, fs.PoslednjiUid);
                    log.Greska("INTERNO: " + tekst);
                    Upozori(stanje, "uidvalidity-" + f.FullName, tekst, 24);
                    return 0;
                case PromenaUidValidity.Odluka.Prvi:
                    fs.UidValidity = f.UidValidity;
                    fs.PoslednjiUid = 0;
                    break;
            }
            // v2.8.2 (posle reset-potpun): nulta tačka po UID-u – ako je reset nije mogao da zapiše (lozinka samo za nalog zadatka),
            // zapisuje se sada: najveći UID poruka koje su stigle PRE vremena reseta; poruke sa tim i manjim UID-om se ne obrađuju
            if (!odlazni && stanje.NultaTacka.HasValue && stanje.NultaTackaUid == 0 && fs.PoslednjiUid == 0
                && stanje.NultaTackaNalog != null && string.Equals(stanje.NultaTackaNalog, cfg.Nalog, StringComparison.OrdinalIgnoreCase))
            {
                var svi = f.Search(MailKit.Search.SearchQuery.All).OrderBy(u => u.Id).ToList();
                var poslednji = svi.Skip(Math.Max(0, svi.Count - 300)).ToList();
                var noviji = new HashSet<uint>();
                if (poslednji.Count > 0)
                    foreach (var x in f.Fetch(poslednji, new FetchRequest(MessageSummaryItems.InternalDate)))
                        if (x.InternalDate.HasValue && x.InternalDate.Value >= stanje.NultaTacka.Value) noviji.Add(x.UniqueId.Id);
                var maxStari = svi.Where(u => !noviji.Contains(u.Id)).Select(u => (long)u.Id).DefaultIfEmpty(0).Max();
                fs.UidValidity = f.UidValidity; fs.PoslednjiUid = maxStari;
                stanje.NultaTackaUid = maxStari; stanje.NultaTackaUidValidity = f.UidValidity; stanje.NultaTackaNalog = cfg.Nalog;
                if (!dryRun) stanje.Sacuvaj();
                log.Info("Nulta tačka zapisana: vreme reseta " + stanje.NultaTacka.Value.ToString("dd.MM.yyyy HH:mm:ss zzz") + ", UID " + maxStari + " (" + cfg.Nalog + " / " + f.FullName + ", UIDVALIDITY " + f.UidValidity
                         + ") = najveći UID poruka primljenih pre reseta (INTERNALDATE); te poruke se ne obrađuju, a svaki mail primljen posle reseta se obrađuje (" + noviji.Count + " već čeka).");
            }
            var nulta = new[] { stanje.NultaTacka, fs.NultaTacka }.Where(x => x.HasValue).Select(x => x.Value).DefaultIfEmpty().Max() is var nt && nt != default(DateTimeOffset) ? nt : (DateTimeOffset?)null;
            var od0 = nulta.HasValue && nulta.Value.LocalDateTime > cfg.ImportOd ? nulta.Value.LocalDateTime : cfg.ImportOd;
            var uids = Sanduce.Nove(f, fs.PoslednjiUid, od0);
            if (nulta.HasValue && fs.PoslednjiUid == 0 && uids.Count > 0)
            {
                // Posle reseta: poruke koje su stigle pre nulte tačke se ne obrađuju (ni ne preuzimaju).
                var datumi = f.Fetch(uids, new FetchRequest(MessageSummaryItems.InternalDate | MessageSummaryItems.Envelope))
                    .ToDictionary(x => x.UniqueId, x => x.InternalDate ?? x.Envelope?.Date);
                var stare = new HashSet<UniqueId>(uids.Where(u => !datumi.TryGetValue(u, out var d) || d == null || d.Value < nulta.Value));
                foreach (var u in uids) { if (!stare.Contains(u)) break; fs.PoslednjiUid = u.Id; }
                if (stare.Count > 0) log.Info(f.FullName + ": " + stare.Count + " poruka pre nulte tačke (" + nulta.Value.ToString("dd.MM.yyyy HH:mm:ss") + ") se ne obrađuje.");
                uids = uids.Where(u => !stare.Contains(u)).ToList();
            }
            log.Info(f.FullName + " (" + (odlazni ? "odlazni" : "dolazni") + "): novih poruka " + uids.Count);
            if (uids.Count == 0) return 0;

            // sažeci (zaglavlje, imena priloga) bez preuzimanja celih poruka: za log pre obrade i za već obrađene poruke
            var sazeci = new Dictionary<UniqueId, IMessageSummary>();
            try
            {
                foreach (var x in f.Fetch(uids, new FetchRequest(MessageSummaryItems.UniqueId | MessageSummaryItems.Envelope | MessageSummaryItems.BodyStructure)))
                    sazeci[x.UniqueId] = x;
            }
            catch (Exception ex) { log.Upozorenje(f.FullName + ": zaglavlja poruka nisu preuzeta (" + ex.Message + ") – Message-ID se čita iz poruke."); }
            var red = new List<RedPoruka.Stavka>();
            foreach (var u in uids)
            {
                sazeci.TryGetValue(u, out var sz);
                var mid = TekstUtil.Ocisti(sz?.Envelope?.MessageId ?? "").Trim().Trim('<', '>');
                if (mid.Length == 0 && sz == null)
                    try { mid = f.GetMessage(u).MessageId ?? ""; } catch { }
                List<string> imena;
                // v3.3.6 (Q4, UID 2469): prosleđena poruka (message/rfc822) bez imena – naslov poruke + „.eml“ (kao pri raspakivanju), ne „(bez imena)“
                try { imena = sz?.Attachments?.Select(a => TekstUtil.Ocisti(a.FileName ?? a.ContentType?.Name
                          ?? (a is MailKit.BodyPartMessage bm ? (bm.Envelope?.Subject ?? "poruka") + ".eml" : "(bez imena)"))).ToList() ?? new List<string>(); }
                catch { imena = new List<string>(); }
                // v2.8.3: procena trajanja (PDF/slike i veličina) – teški mail ide na kraj kruga
                int pdfSlika = 0; long bajtova = 0;
                try
                {
                    foreach (var a in sz?.Attachments ?? Enumerable.Empty<BodyPartBasic>())
                    {
                        var ime = (a.FileName ?? a.ContentType?.Name ?? "").ToLowerInvariant();
                        var vrsta = (a.ContentType?.MimeType ?? "").ToLowerInvariant();
                        if (vrsta.Contains("pdf") || vrsta.StartsWith("image/") || System.Text.RegularExpressions.Regex.IsMatch(ime, @"\.(pdf|jpe?g|png|tiff?)$"))
                        { pdfSlika++; bajtova += (long)a.Octets; }
                    }
                }
                catch { }
                red.Add(new RedPoruka.Stavka
                {
                    Uid = u.Id, Folder = f.FullName, MessageId = mid,
                    Kljuc = Stanje.KljucPoruke(cfg.Nalog, mid.Length > 0 ? mid : f.FullName + "/" + f.UidValidity + "/" + u.Id),
                    Od = sz?.Envelope?.From?.Mailboxes.FirstOrDefault()?.Address ?? "",
                    Naslov = Regex(TekstUtil.Ocisti(sz?.Envelope?.Subject)),
                    Prilozi = imena, PdfSlika = pdfSlika, Bajtova = bajtova,
                });
            }
            var q = new RedPoruka(stanje, fs, cfg.MaxPokusaja, log, dryRun)
            {
                // v3.3.8 (E4 / AU5): započet, a nezavršen mail – INTERNO odmah (jednom po pokušaju), sledeći krug ga ponavlja
                PosleprekidaUToku = (s, ps) => Upozori(stanje, "prekid-" + s.Kljuc + "-" + ps.Pokusaja,
                    "Obrada prekinuta: mail UID " + s.Uid + " (" + s.Folder + ") od " + s.Od + ", naslov „" + s.Naslov + "“" + Environment.NewLine
                    + "Razlog: " + ps.PoslednjaGreska + Environment.NewLine
                    + "Agent ga ponavlja u ovom krugu (pokušaj " + (ps.Pokusaja + 1) + " od " + cfg.MaxPokusaja + "). Pošiljaocu nije ništa poslato.", 24 * 365),
                // jednom po poruci, interno (u test režimu agenti@), nikad pošiljaocu
                PosleZadnjegPokusaja = (s, ps) =>
                {
                    // v3.3.6 (B, R-L216 ponovo – UID 1973): mail koji je pao ili je posle 3 pokušaja na ručnoj proveri mora da bude u INDEKS-u, SAŽETKU i dnevnom sažetku
                    NeobradjenPosleZadnjeg(s, ps);
                    Upozori(stanje, "poruka-" + s.Kljuc,
                    "Mail UID " + s.Uid + " (" + s.Folder + ") od " + s.Od + ", naslov „" + s.Naslov + "“, Message-ID " + s.MessageId + Environment.NewLine
                    + "nije obrađen posle " + ps.Pokusaja + " pokušaja. Status: greška – ručna provera; agent ga više ne pokušava. Pošiljaocu nije ništa poslato." + Environment.NewLine
                    + "Prilozi: " + (s.Prilozi.Count == 0 ? "nema" : string.Join(", ", s.Prilozi)) + Environment.NewLine
                    + "Greška: " + ps.PoslednjaGreska, 24 * 365);
                },
            };
            var n = q.Obradi(red, (s, ps) => ObradiPoruku(f, s, ps, odlazni, pravila, sanduce, indeks));
            izvestajaUKrugu += q.Izvestaja;
            return n;
        }

        /// <summary>v3.3.6 (B): neobrađen mail posle poslednjeg pokušaja (pad procesa ili greška) → red u INDEKS-u („nije obrađeno – pad procesa /
        /// ručna provera“), brojač u SAŽETKU i dnevni sažetak (UID, naslov, pošiljalac, prilog pri padu).</summary>
        private void NeobradjenPosleZadnjeg(RedPoruka.Stavka s, Stanje.PorukaStanje ps)
        {
            if (dryRun) return;
            var ulaz = JezgroNeobradjen(s);
            var greska = "nije obrađeno – " + (ps.PoslednjaGreska != null && ps.PoslednjaGreska.Contains("proces agenta je pao") ? "pad procesa" : "greška obrade")
                         + " / ručna provera (posle " + ps.Pokusaja + " pokušaja): " + ps.PoslednjaGreska;
            try { DnevniSazetak.ZapisiPoruku(cfg.StanjeFolder, DateTime.Now, ulaz, null, greska); } catch (Exception ex) { log.Upozorenje("  UID " + s.Uid + ": dnevnik nije upisan: " + ex.Message); }
            if (!string.IsNullOrEmpty(cfg.AnalizaFolder))
                try { Radionica.Analiza.NapisiNeobradjenAgent(cfg.AnalizaFolder, ulaz, greska); }
                catch (Exception ex) { log.Upozorenje("  UID " + s.Uid + ": analiza neobrađenog maila nije upisana: " + ex.Message); }
        }

        internal static UlaznaPoruka JezgroNeobradjen(RedPoruka.Stavka s)
        {
            var m = new MimeKit.MimeMessage { Subject = s.Naslov ?? "" };
            try { if (!string.IsNullOrEmpty(s.Od)) m.From.Add(MimeKit.MailboxAddress.Parse(s.Od)); } catch { }
            if (!string.IsNullOrEmpty(s.MessageId)) try { m.MessageId = s.MessageId.Trim('<', '>'); } catch { }
            return new UlaznaPoruka { Poruka = m, Uid = s.Uid, Folder = s.Folder, Kljuc = s.Kljuc, Izvor = "imap" };
        }

        /// <summary>v3.0: poruka iz IMAP foldera (samo čitanje) → tok obrade u jezgru; poređenje sa prvim izveštajem (Test) ostaje u agentu.</summary>
        private Korak ObradiPoruku(IMailFolder f, RedPoruka.Stavka s, Stanje.PorukaStanje ps, bool odlazni, PravilaSkup pravila, Sanduce sanduce, IndeksPrvih indeks)
        {
            var uid = new UniqueId(f.UidValidity, (uint)s.Uid);
            if (!f.IsOpen) f.Open(FolderAccess.ReadOnly);
            var m = f.GetMessage(uid);
            // v3.0 (tačka 5): svaka nova poruka ide i u arhivu (samo dopisivanje; greška arhive ne zaustavlja obradu)
            if (!dryRun && !string.IsNullOrEmpty(cfg.ArhivaFolder))
                try { new Arhiva(cfg.ArhivaFolder).Sacuvaj(f.FullName, f.UidValidity, uid.Id, m, t => log.Upozorenje(t)); }
                catch (Exception ex) { log.Upozorenje("  UID " + uid.Id + ": poruka nije upisana u arhivu: " + ex.Message); }
            obradaPoruke.Poredi = (fajlovi, r, en, opis) => Poredi(indeks, sanduce, f, fajlovi, r, pravila, en, opis, uid.Id);
            var ulaz = new UlaznaPoruka { Poruka = m, Uid = uid.Id, Folder = f.FullName, Kljuc = s.Kljuc, Odlazni = odlazni, Izvor = "imap" };
            RezultatObrade rez;
            try { rez = obradaPoruke.Obradi(ulaz, ps); }
            catch (Exception ex)
            {
                // v3.0.5: dnevnik za dnevni sažetak (greška obrade); izuzetak ide dalje kao i ranije (RedPoruka – ponovni pokušaj)
                if (!dryRun) try { DnevniSazetak.ZapisiPoruku(cfg.StanjeFolder, DateTime.Now, ulaz, null, ex.GetType().Name + ": " + ex.Message); } catch { }
                // registar R-L216 (UID 1719): neobrađen mail se vidi i u dnevnom INDEKS-u / SAŽETKU analize („Nisu obrađeni“)
                if (!dryRun && !string.IsNullOrEmpty(cfg.AnalizaFolder))
                    try { Radionica.Analiza.NapisiNeobradjenAgent(cfg.AnalizaFolder, ulaz, ex.GetType().Name + ": " + ex.Message); }
                    catch (Exception ex2) { log.Upozorenje("  UID " + uid.Id + ": analiza neobrađenog maila nije upisana: " + ex2.Message); }
                throw;
            }
            if (!dryRun) try { DnevniSazetak.ZapisiPoruku(cfg.StanjeFolder, DateTime.Now, ulaz, rez); } catch (Exception ex) { log.Upozorenje("  UID " + uid.Id + ": dnevnik nije upisan: " + ex.Message); }
            // v3.1 (tačka 4): analiza za pregled (zamena za CimRadionicu) – ANALIZA.md, rezultat.json, PRIMER, slike strana, odgovor; dnevni INDEKS/SAŽETAK
            if (!dryRun && !string.IsNullOrEmpty(cfg.AnalizaFolder) && rez.Korak != Korak.PrivremenaGreska)
                try
                {
                    var eml = string.IsNullOrEmpty(cfg.ArhivaFolder) ? null : new Arhiva(cfg.ArhivaFolder).Putanja(f.FullName, f.UidValidity, uid.Id);
                    var folder = Radionica.AgentAnaliza.Zapisi(cfg.AnalizaFolder, ulaz, rez, pravila, cfg.UpisUBazu, eml);
                    log.Info("  UID " + uid.Id + ": analiza → " + folder);
                }
                catch (Exception ex) { log.Upozorenje("  UID " + uid.Id + ": analiza za pregled nije upisana: " + ex.Message); }
            return rez.Korak;
        }

        /// <summary>
        /// Interno upozorenje (UpozorenjaNa; prazno = IzvestajAdresa, u test režimu agenti@), istim nalogom i lozinkom kao
        /// izveštaji (Slanje.Posalji). Isto upozorenje najviše jednom na <paramref name="sati"/> sati; neuspelo slanje se
        /// ponavlja posle 10 minuta i svaki ishod se vidi u logu.
        /// </summary>
        /// <summary>
        /// v2.9.1 (5.3): partneri koje treba dopuniti u šifarniku (nije nađen u Partnerji / nema UIC / nema oznaku Prevoznik) – skupljaju se
        /// u stanje\za_sifarnik.txt i šalju interno najviše jednom dnevno; SRB kodovi stanica bez šifre → sifarnici\predlog_kodova_stanica.csv.
        /// </summary>
        private void DnevnaListaSifarnika(Stanje stanje)
        {
            var upis = obradaPoruke?.Upis;
            if (dryRun || upis == null) return;
            try
            {
                Baza.UpisUBazu.SacuvajPredlogKodova(upis.KodoviBezSifre, Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "sifarnici", "predlog_kodova_stanica.csv"));
                var put = Path.Combine(cfg.StanjeFolder, "za_sifarnik.txt");
                var sve = new SortedSet<string>(File.Exists(put) ? File.ReadAllLines(put, System.Text.Encoding.UTF8) : new string[0], StringComparer.Ordinal);
                sve.UnionWith(upis.ZaSifarnik);
                if (sve.Count == 0) return;
                File.WriteAllLines(put, sve, System.Text.Encoding.UTF8);
                if (!stanje.SmeUpozorenje("sifarnik-dnevno", 24)) return;
                if (Upozori(stanje, "sifarnik-dnevno", "Šifarnik partnera (dbo.Partnerji) – predlog za dopunu (interno, jednom dnevno):" + Environment.NewLine
                        + string.Join(Environment.NewLine, sve.Select(x => "- " + x)) + Environment.NewLine + Environment.NewLine + "Agent šifarnik ne menja.", 24))
                    File.Delete(put);
            }
            catch (Exception ex) { log.Upozorenje("Lista za šifarnik nije sačuvana: " + ex.Message); }
        }

        /// <summary>
        /// v3.0.5: dnevni sažetak na agenti@ – u prvom prolazu posle DnevniSazetakSat, za svaki dan od poslednjeg poslatog do juče (najviše 7).
        /// Neuspelo slanje se ponavlja posle 10 minuta; blokirano prekidačem se ne označava kao poslato.
        /// </summary>
        private void DnevniSazetakAkoTreba(Stanje stanje)
        {
            if (dryRun) return;
            try
            {
                var dani = DnevniSazetak.ZaSlanje(cfg.StanjeFolder, DateTime.Now, cfg.DnevniSazetakSat);
                if (dani.Count == 0 || !stanje.SmeUpozorenje("dnevni-sazetak-pokusaj", 1)) return;
                // v3.3.0 (C1): jednom dnevno (pre sažetka) – provera parova za sve otvorene poslove agenta sa jednom grupom
                if (cfg.UpisUBazu && !string.IsNullOrEmpty(cfg.Konekcija) && stanje.SmeUpozorenje("nocna-parovi", 20))
                    try
                    {
                        var up = new Baza.UpisUBazu(cfg.Konekcija, log, null) { Izvor = cfg.IzvorUpisa, FolderStanja = cfg.StanjeFolder, PriloziFolder = cfg.PriloziFolder };
                        var iu = up.ProveriSveParove();
                        // v3.3.8 (A5): ceo tekst svakog spajanja i predloga – jedan izvor (isti spisak u logu i u dnevnom sažetku), bez odsecanja
                        var detalji = iu.SpajanjaParova.Select(x => "SPOJENO " + x).Concat(iu.Interno).Distinct().ToList();
                        log.Info("Noćna provera parova: spojeno " + iu.SpojenihParova + ", predloga para " + iu.PredloziPara + (detalji.Count > 0 ? " – " + string.Join("; ", detalji) : ""));
                        DnevniSazetak.ZapisiParove(cfg.StanjeFolder, DateTime.Now, iu.SpojenihParova, iu.PredloziPara, null, detalji);
                        stanje.ZapisiUpozorenje("nocna-parovi", true, 20);
                    }
                    catch (Exception ex) { log.Upozorenje("Noćna provera parova nije urađena: " + ex.Message); DnevniSazetak.ZapisiParove(cfg.StanjeFolder, DateTime.Now, 0, 0, ex.Message); }
                foreach (var dan in dani)
                {
                    var rezim = Prekidac.Vazeci(cfg, out _)?.ToString() ?? cfg.RezimTekst;
                    List<string> bezPosla = null;
                    try { if (cfg.UpisUBazu && !string.IsNullOrEmpty(cfg.Konekcija)) bezPosla = DnevniSazetak.SpiskoviBezPosla(cfg.Konekcija, dan); }
                    catch (Exception ex) { log.Upozorenje("Spiskovi bez posla (7 dana) nisu pročitani: " + ex.Message); }
                    var tekst = DnevniSazetak.Sastavi(cfg.StanjeFolder, dan, rezim, Environment.MachineName, VerzijaPrograma, bezPosla);
                    // v3.8.1 (C1): i uslovi za Live po danu (M7 iz Analize, lažne greške iz poslednjeg zlatnog skupa u <koren agenta>\Merenje\zlatni)
                    // v3.4.0 (F0.1): blok TAČNOST (M1–M6, M10; dan sažetka / od početka) – samo čitanje; greška merenja ne sprečava slanje sažetka
                    try { tekst += Environment.NewLine + Merenje.BlokTacnost(cfg.Konekcija, cfg.LogFolder, dan, VerzijaPrograma, cfg.AnalizaFolder, Merenje.PoslednjiZlatni(new[] { ZlatniMerenja(cfg) })); }
                    catch (Exception ex)
                    {
                        tekst += Environment.NewLine + "TAČNOST: merenje nije urađeno (" + ex.GetType().Name + ": " + ex.Message + ")." + Environment.NewLine;
                        log.Upozorenje("Blok TAČNOST nije izračunat: " + ex.Message);
                    }
                    var m = Slanje.Nova(cfg, new[] { Slanje.TestnaAdresa }, null, "[CimProvera] Dnevni sažetak " + dan.ToString("dd.MM.yyyy."), tekst);
                    m.Headers.Replace(Slanje.ZaglavljeVrste, "dnevni-sazetak");
                    if (!Slanje.Posalji(cfg, m)) { stanje.ZapisiUpozorenje("dnevni-sazetak-pokusaj", false, 1); return; }
                    DnevniSazetak.OznaciPoslato(cfg.StanjeFolder, dan);
                    log.Info("Dnevni sažetak za " + dan.ToString("dd.MM.yyyy.") + " poslat na " + Slanje.TestnaAdresa + ".");
                }
            }
            catch (Exception ex)
            {
                stanje.ZapisiUpozorenje("dnevni-sazetak-pokusaj", false, 1);
                log.Greska("Dnevni sažetak nije poslat (ponovni pokušaj za 10 min): " + ex.Message);
            }
        }

        /// <summary>v3.3.7 (K12): koren agenta (S:\Agenti\CimProvera) – roditelj foldera stanja.</summary>
        private string KorenAgenta() => Path.GetDirectoryName((cfg.StanjeFolder ?? "stanje").TrimEnd('\\', '/')) ?? ".";

        private bool Upozori(Stanje stanje, string kljuc, string tekst, int sati = 6)
        {
            if (dryRun) return false;
            if (string.IsNullOrEmpty(cfg.UpozorenjaNa)) { log.Upozorenje("Upozorenje „" + kljuc + "“ nema primaoca (UpozorenjaNa/IzvestajAdresa)."); return false; }
            if (!stanje.SmeUpozorenje(kljuc, sati))
            {
                // v3.2.4 (E): posle neuspelog slanja stanje čuva pomereno vreme (ponovni pokušaj za 10 min) – prikazuje se sledeći dozvoljeni pokušaj, lokalno
                var u = stanje.Upozorenja[kljuc];
                var sledeci = (u.Kind == DateTimeKind.Utc ? u.ToLocalTime() : u).AddHours(sati);
                log.Info("Upozorenje „" + kljuc + "“ se ne šalje ponovo – sledeći pokušaj najranije u " + sledeci.ToString("dd.MM. HH:mm") + " (najviše jednom na " + sati + " h).");
                return false;
            }
            try
            {
                if (!Slanje.Posalji(cfg, Slanje.Nova(cfg, new[] { cfg.UpozorenjaNa }, null, "[CimProvera] Upozorenje: " + kljuc, tekst
                    + Environment.NewLine + Environment.NewLine + "Server: " + Environment.MachineName + ", " + DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm zzz"))))
                {
                    stanje.ZapisiUpozorenje(kljuc, false, sati);   // v3.0.5: prekidač nije pustio – INTERNO je već u logu
                    return false;
                }
                stanje.ZapisiUpozorenje(kljuc, true, sati);
                log.Info("Upozorenje „" + kljuc + "“ poslato na " + cfg.UpozorenjaNa + ".");
                return true;
            }
            catch (Exception ex)
            {
                stanje.ZapisiUpozorenje(kljuc, false, sati);
                log.Greska("Upozorenje „" + kljuc + "“ nije poslato mailom (ponovni pokušaj za 10 min): " + ex.Message);
                return false;
            }
        }
    }
}
