using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using MimeKit;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Agent.CimProvera.Mail;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Agent.CimProvera.Pravila;
using Saobracaj.Agent.CimProvera.Prilozi;
using Saobracaj.Common.Text;

namespace Saobracaj.Agent.CimProvera
{
    /// <summary>Ishod obrade jedne poruke.</summary>
    internal enum Korak
    {
        /// <summary>Poruka je završena bez izveštaja (preskočena, bez priloga, nema CIM-a, obaveštenje…).</summary>
        Gotova,
        /// <summary>Poruka je proverena i izveštaj je poslat.</summary>
        Obradjena,
        /// <summary>Privremena greška: poruka se ponovo pokušava u sledećem pokretanju (najviše MaxPokusaja puta).</summary>
        PrivremenaGreska,
    }

    /// <summary>
    /// v3.0: ulaz jedne poruke, nezavisan od izvora – IMAP (agent), .eml/.msg/folder/.zip (CimRadionica), arhiva (ponovna obrada).
    /// </summary>
    internal sealed class UlaznaPoruka
    {
        public MimeMessage Poruka;
        public long Uid;
        public string Folder = "INBOX";
        /// <summary>Ključ poruke u stanju (sanduče + Message-ID).</summary>
        public string Kljuc = "";
        public bool Odlazni;
        /// <summary>„imap“, „arhiva“, „eml“, „msg“, „folder“, „zip“.</summary>
        public string Izvor = "imap";
    }

    /// <summary>Poruka koju je obrada pripremila (agent je šalje; CimRadionica je samo čuva – nikad ne šalje).</summary>
    internal sealed class PripremljenaPoruka
    {
        /// <summary>izvestaj, interni, kopija, cit7, interna-rucna, azurirano, poredjenje, upozorenje.</summary>
        public string Vrsta = "";
        public MimeMessage Poruka;
        /// <summary>Režim Test: primaoci u Live režimu („Odgovori svima“) iz zaglavlja X-CimProvera-Live-Primaoci.</summary>
        public string LivePrimaoci;
        public string Naslov => Poruka?.Subject ?? "";
        public List<string> Za => PrimaociLive.Adrese(Poruka?.To);
        public List<string> Cc => PrimaociLive.Adrese(Poruka?.Cc);
        public string Telo => Poruka?.TextBody ?? "";
        public string Html => Poruka?.HtmlBody ?? "";
        public List<string> Prilozi => Poruka?.Attachments.Select(a => a.ContentDisposition?.FileName ?? a.ContentType?.Name ?? "").ToList() ?? new List<string>();
    }

    /// <summary>v3.0: rezultat obrade jedne poruke (za log, rezultat.json, Excel i ANALIZA.md).</summary>
    internal sealed class RezultatObrade
    {
        public Korak Korak;
        public string Status = "";
        /// <summary>Odluka o odgovoru u jednoj rečenici (log agenta).</summary>
        public string Odluka = "";
        public Ishod Ishod;
        public RezultatProvere Provera => Ishod?.Provera;
        public bool Engleski;
        public List<(string ime, byte[] sadrzaj)> Prilozi = new List<(string, byte[])>();
        public List<PripremljenaPoruka> Poruke = new List<PripremljenaPoruka>();
        public PrimerRezultat Primer;
        public Baza.IshodUpisa Upis;
        /// <summary>v3.0 (2.10): događaji iz novog dela poruke (isti spisak ide u upis i u rezultat.json).</summary>
        public List<Radionica.Dogadjaj> Dogadjaji = new List<Radionica.Dogadjaj>();
        /// <summary>Trajanje faza (s): citanje (provera sa čitanjem), upis, ukupno.</summary>
        public Dictionary<string, double> Trajanje = new Dictionary<string, double>();
        public string Greska;
        /// <summary>v3.0.5: greška upisa u planiranje.tmp* (rollback) – za dnevni sažetak.</summary>
        public string GreskaUpisa;
        /// <summary>v3.2.5 (A7): mail nije saobraćajni – sumnjiv (phishing); razlog (znaci). Null kada nije.</summary>
        public string Sumnjiv;
    }

    /// <summary>
    /// v3.0: tok obrade jedne poruke – isti za agenta, CimRadionica i ponovnu obradu. Odluke (ponavljanja, dosije, provera, odgovor,
    /// PRIMER, upis) su u jezgru; ljuska daje ulaz (UlaznaPoruka), transport za slanje (Slanje.Transport – agent SMTP, alat nikad),
    /// upozorenja i poređenje sa prvim izveštajima (samo agent, režim Test).
    /// </summary>
    internal sealed class ObradaPoruke
    {
        private readonly AgentConfig cfg;
        private readonly Log log;
        private readonly bool dryRun;
        private readonly Obrada obrada;
        private readonly PravilaSkup pravila;
        private readonly Stanje stanje;
        /// <summary>Režim Test: odeljak poređenja koji se dodaje izveštaju tekuće poruke.</summary>
        private string dodatak;
        /// <summary>Prilozi poruke koja se obrađuje (podloga za PDF primer).</summary>
        private List<(string ime, byte[] sadrzaj)> trenutniPrilozi = new List<(string, byte[])>();
        private bool poslatDodatak;
        private RezultatObrade rez = new RezultatObrade();

        /// <summary>Interno upozorenje (ključ, tekst, najviše jednom na N sati) – agent ga šalje mailom; alat ga samo beleži.</summary>
        public Func<string, string, int, bool> UpozoriSpolja;
        /// <summary>Režim Test (agent): poređenje sa prvim izveštajem za iste fajlove; null kada ga nema.</summary>
        public Func<IEnumerable<string>, RezultatProvere, bool, string, string> Poredi;
        /// <summary>v2.9.0: jedan upis po prolazu (šifarnici se učitavaju jednom).</summary>
        public Baza.UpisUBazu Upis;
        /// <summary>v3.0 (2.10): mesto događaja → ID stanice (opciono; šifarnik).</summary>
        public Func<string, int?> StanicaPoNazivu;

        public ObradaPoruke(AgentConfig cfg, Log log, Obrada obrada, PravilaSkup pravila, Stanje stanje, bool dryRun)
        {
            this.cfg = cfg; this.log = log; this.obrada = obrada; this.pravila = pravila; this.stanje = stanje; this.dryRun = dryRun;
            // v3.2 (provera 24.11., tačka 14): mesto događaja („Subotica“, „Futog“) → ID iz planiranje.OP_Stanice i u radu sa bazom (agent,
            // provera online) – ranije samo offline, pa je MestoID bio NULL i kada stanica postoji. Šifarnik se učitava jednom, kad zatreba.
            if (!string.IsNullOrEmpty(cfg?.Konekcija))
            {
                // v3.3.11 (R-L397): greška učitavanja se ne pamti za ceo proces – ponovni pokušaj posle 60 s
                var pk = new Baza.UcitavanjeSaPonovom<Baza.Poklapanje>(() => { using (var c = Baza.UpisUBazu.Otvori(cfg.Konekcija)) return new Baza.Poklapanje(Baza.Sifarnici.Ucitaj(c, log)); }, TimeSpan.FromSeconds(60));
                StanicaPoNazivu = naziv =>
                {
                    // v3.3.14 (D1, R-L464): mesto iz slobodnog teksta samo uz siguran naziv („Rajka“ nije „Rajac“)
                    try { var p = pk.Value.Stanica(naziv); return p.Pouzdanost >= 85 && p.Id.HasValue && Baza.Poklapanje.SigurnoMestoDogadjaja(naziv, pk.Value.NazivStanice(p.Id.Value), p.Pouzdanost) ? p.Id : null; }
                    catch (Exception ex) { log?.Upozorenje("  šifarnik stanica za događaje nije učitan (" + ex.GetType().Name + ")"); return null; }
                };
            }
        }

        /// <summary>Obrada jedne poruke; status i broj pokušaja se vode u <paramref name="ps"/> (stanje poruke).</summary>
        public RezultatObrade Obradi(UlaznaPoruka u, Stanje.PorukaStanje ps)
        {
            rez = new RezultatObrade();
            var sw = Stopwatch.StartNew();
            // v3.1 (3.0.6 tačka 6.3): red na početku svakog maila – vidi se i dok traje obrada velikog maila
            try { log.Info("obrađujem: UID " + u.Uid + " „" + (u.Poruka?.Subject ?? "") + "“ (" + (u.Poruka?.From.Mailboxes.FirstOrDefault()?.Address ?? "") + ")"); } catch { }
            upisPrivremeno = false;
            try
            {
                rez.Korak = ObradiPoruku(u, ps);
                // v3.3.5 (A2): upis nije uspeo ni posle ponavljanja zbog privremene greške (deadlock, istek) – mail ide u sledeći prolaz;
                // izveštaj koji je već poslat se ne šalje ponovo (ps.IzvestajPoslat)
                if (upisPrivremeno && (rez.Korak == Korak.Gotova || rez.Korak == Korak.Obradjena))
                {
                    ps.PoslednjaGreska = "upis u bazu – privremena greška: " + rez.GreskaUpisa;
                    rez.Korak = Korak.PrivremenaGreska;
                }
                // NT1 deo 2 (E): kontrola NT iza prekidača NTKontrola – posle postojeće obrade; greška = WARN, odluka o mailu se ne menja
                if (rez.Korak != Korak.PrivremenaGreska && ps.Status != StatusSumnjiv && ps.Status != StatusPreskocenPosiljalac)
                    NT.NtKontrola.PosleObrade(cfg, log, u, dryRun);
            }
            finally
            {
                NT.NtPdf.ObrisiProcitane();   // v3.8.3 (B5)
                rez.Status = ps.Status ?? "";
                rez.Trajanje["ukupno"] = sw.Elapsed.TotalSeconds;
            }
            return rez;
        }

        /// <summary>v3.2.5 (A7): status maila koji nije saobraćajni (phishing).</summary>
        public const string StatusSumnjiv = "Sumnjiv";

        /// <summary>Registar R-L140: pošiljalac sa liste PreskociPosiljaoce (prilozi se ne čitaju).</summary>
        public const string StatusPreskocenPosiljalac = "PreskocenPosiljalac";

        private bool Upozori(string kljuc, string tekst, int sati = 6) => UpozoriSpolja?.Invoke(kljuc, tekst, sati) ?? false;

        /// <summary>Beleži pripremljenu poruku (za alat, rezultat.json i ANALIZA.md).</summary>
        private void Zabelezi(string vrsta, MimeMessage poruka, PrimerRezultat primer = null, string live = null)
        {
            rez.Poruke.Add(new PripremljenaPoruka { Vrsta = vrsta, Poruka = poruka, LivePrimaoci = live ?? (poruka.Headers[PrimaociLive.ZaglavljeLive]) });
        }

        /// <summary>Slanje kroz zaštitu režima Test i transport ljuske (agent: SMTP; CimRadionica: samo čuvanje).</summary>
        private void Posalji(string vrsta, MimeMessage poruka)
        {
            if (vrsta != null) Zabelezi(vrsta, poruka);
            Slanje.Posalji(cfg, poruka);
        }

        private static string Regex(string s) => System.Text.RegularExpressions.Regex.Replace(s ?? "", @"\s+", " ").Trim();

        /// <summary>Test: lista primalaca u Live režimu za zaglavlje test maila (X-CimProvera-Live-Primaoci).</summary>
        private string testLive;

        /// <summary>Telo maila kao običan tekst (TextBody, inače HtmlBody bez oznaka; citat u HTML-u – blockquote – se izbacuje).</summary>
        /// <summary>
        /// v3.2.6 / v3.3.6 (C): phishing – lažni pošiljalac iz našeg domena, tekst (nalog, potvrda, dugme) i znaci zaglavlja i strukture (UID 1976 / 2005: naša
        /// adresa u naslovu, „attached“ bez priloga, „Re:“ bez veze). Neispravna adresa u From („admin@…com]“) → Return-Path. Vraća razlog ili null.
        /// </summary>
        internal static string SumnjivaPoruka(MimeMessage m, Func<string, bool> jeInterni, out string od, out string lazniRp)
        {
            od = m.From.Mailboxes.FirstOrDefault()?.Address ?? "";
            var rp = Radionica.IzvlacenjeDogadjaja.ReturnPath(m);
            var (izuzet, lazni) = Radionica.IzvlacenjeDogadjaja.SopstveniDomen(od, rp, jeInterni);
            lazniRp = lazni;
            if (izuzet) return null;
            var odZnaci = System.Text.RegularExpressions.Regex.IsMatch(od, @"^[\w.+\-]+@[\w\-]+(?:\.[\w\-]+)+$") ? od : (rp.Length > 0 ? rp : od);
            // v3.3.13 (D3 / Z5, UID 3518 „RFQ81746963 ZAHTJEV ZA PONUDU“, From „Barbara Brkić“ <varga.zoltan1@faferi.hu>, bez To, prilog RFQ-….xls): znaci zaglavlja
            // spoljnog pošiljaoca – bar dva znaka = sumnjiv (prilog se ne otvara), i kada tekst pominje prevoz
            if (!jeInterni(od))
            {
                var ime = m.From.Mailboxes.FirstOrDefault()?.Name ?? "";
                // code-review 3.3.13: „undisclosed-recipients:;“ je grupa bez članova (broje se stvarni primaoci); zahtev za ponudu sa prilogom je obavezan znak –
                // ime ≠ adresa i BCC sami (odeljenje, distribucija) nikad ne zaustavljaju CIM partnera
                var zz = Radionica.IzvlacenjeDogadjaja.ZnaciZaglavljaPhishing(ime, od, m.To.Mailboxes.Count() + m.Cc.Mailboxes.Count(), m.Subject, m.Attachments.Select(a => a.ContentDisposition?.FileName ?? a.ContentType?.Name ?? ""));
                if (zz.Count >= 2 && zz.Any(x => x.StartsWith("zahtev za ponudu", StringComparison.Ordinal))) return string.Join(", ", zz);
            }
            var telo = TeloMaila(m);
            var znaci = Radionica.IzvlacenjeDogadjaja.ZnaciPoruke(m.Subject, telo, odZnaci,
                !string.IsNullOrEmpty(m.InReplyTo) || m.References.Count > 0, m.Attachments.Count(), jeInterni);
            return Radionica.IzvlacenjeDogadjaja.SumnjivMail(m.Subject, telo, lazni, znaci);
        }

        /// <summary>v3.3.10 (E2, #146): priloženi mailovi (message/rfc822) – naslov i telo (prvi nivo).</summary>
        internal static IEnumerable<(string naslov, string telo, DateTimeOffset? datum)> PrilozeniMailovi(MimeMessage m)
        {
            var vidjeni = new HashSet<MimeMessage>();
            foreach (var mp in m.Attachments.OfType<MessagePart>().Concat(m.BodyParts.OfType<MessagePart>()))
                if (mp.Message != null && vidjeni.Add(mp.Message))
                {
                    string telo;
                    try { telo = TeloMaila(mp.Message); } catch { continue; }
                    yield return (mp.Message.Subject ?? "", telo ?? "", mp.Message.Date == DateTimeOffset.MinValue ? (DateTimeOffset?)null : mp.Message.Date);
                }
        }

        /// <summary>
        /// v3.3.10 (E2, code-review): događaj iz priloženog (obično starijeg) maila – broj voza i ID najave se ne uzimaju (drugi obrt), svi ostali imaju
        /// pouzdanost najviše 55 (ne menjaju posao, samo se beleže). Vraća null kada se događaj ne uzima.
        /// </summary>
        internal static Radionica.Dogadjaj DogadjajPrilozenog(Radionica.Dogadjaj d)
        {
            if (d == null || d.Tip == "BROJ_VOZA" || d.Tip == "ID_NAJAVE") return null;
            d.Pouzdanost = Math.Min(d.Pouzdanost, 55);
            d.Recenica = "[priloženi mail] " + d.Recenica;
            return d;
        }

        internal static string TeloMaila(MimeMessage m)
        {
            // v3.2.7 (B5, UID 1422): text/plain koji je klijent pokvario (redovi slepljeni, ostale oznake „<div>“, „<br>“) – čita se HTML deo
            var pokvaren = !string.IsNullOrWhiteSpace(m.TextBody) && !string.IsNullOrWhiteSpace(m.HtmlBody) && System.Text.RegularExpressions.Regex.IsMatch(m.TextBody, @"(?i)<\s*/?\s*(div|br|span)\b[^>@]*>|<!--\s*originalMessage");
            if (!string.IsNullOrWhiteSpace(m.TextBody) && !pokvaren) return TekstUtil.Ocisti(m.TextBody);
            var h = m.HtmlBody ?? "";
            h = System.Text.RegularExpressions.Regex.Replace(h, @"<(blockquote|style|script|head)\b.*?</\1>", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Singleline);
            h = System.Text.RegularExpressions.Regex.Replace(h, @"<br\s*/?>|</p>|</div>|</tr>", "\n", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            h = System.Text.RegularExpressions.Regex.Replace(h, @"<[^>]+>", "");
            return TekstUtil.Ocisti(System.Net.WebUtility.HtmlDecode(h));
        }

        /// <summary>Znakovi van osnovne ravni (emoji…) u tekstu, za log: „U+1F642, U+1F44D“ (bez ostalog sadržaja).</summary>
        internal static string ZnakoviVanBmp(string s, int max = 5)
        {
            var l = new List<string>();
            s = s ?? "";
            for (int i = 0; i < s.Length && l.Count < max; i++)
                if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
                {
                    var k = "U+" + char.ConvertToUtf32(s[i], s[i + 1]).ToString("X");
                    if (!l.Contains(k)) l.Add(k);
                    i++;
                }
            return string.Join(", ", l);
        }

        private Korak ObradiPoruku(UlaznaPoruka u, Stanje.PorukaStanje ps)
        {
            var uid = (Id: u.Uid, Folder: u.Folder);
            var kljuc = u.Kljuc;
            var odlazni = u.Odlazni;
            var m = u.Poruka;
            try
            {
                var od1 = m.From.Mailboxes.FirstOrDefault()?.Address ?? "";
                var domen1 = od1.Contains("@") ? od1.Substring(od1.LastIndexOf('@') + 1) : "";
                var dog = Radionica.IzvlacenjeDogadjaja.Izvuci(m.Subject, TeloMaila(m), m.Date, domen1, StanicaPoNazivu);
                // v3.3.10 (E2, #146, UID 3120): priloženi mail (message/rfc822) se čita kao mail – naslov i telo; vremenski događaji iz njega imaju pouzdanost
                // najviše 55 (ne menjaju polje ETA posla – priloženi mail je obično stariji)
                foreach (var (pn, pt, pd) in PrilozeniMailovi(m))
                    foreach (var d0 in Radionica.IzvlacenjeDogadjaja.Izvuci(pn, pt, pd ?? m.Date, "", StanicaPoNazivu))
                        if (!dog.Any(x => x.Tip == d0.Tip && x.Vrednost == d0.Vrednost && x.VremeTekst == d0.VremeTekst) && DogadjajPrilozenog(d0) is Radionica.Dogadjaj d)
                            dog.Add(d);
                rez.Dogadjaji = dog;
            }
            catch (Exception ex) { log?.Upozorenje("  događaji iz teksta maila nisu izdvojeni: " + ex.Message); }
            {
                var razlog = Slanje.RazlogPreskakanja(m, cfg, !odlazni);
                var sopstvena = razlog != null && razlog.StartsWith("sopstveni");
                // v3.2.5 (A7, UID 1124 „De-activation Request for priprema@“): mail koji nije saobraćajni (nalog, lozinka, dugme za potvrdu, bez reči o vozu,
                // kolima, stanici ni dokumentu) – nema događaja, nema upisa, nema odgovora; ide u dnevni sažetak („Sumnjivi mailovi (phishing)“). Linkovi se
                // nikad ne otvaraju (agent ne preuzima ništa sa adresa iz maila).
                // pošiljalac iz sopstvenog domena (cpanel@kprevoz.co.rs – „mailbox almost full“, krug G3) nije phishing
                // v3.2.6 (C, UID 1269 From support@kprevoz.co.rs, Return-Path admin@mobile-jiuyouapp.com): izuzetak samo uz Return-Path iz našeg domena (ili cpanel@
                // bez Return-Path-a); lažni pošiljalac iz našeg domena je sam po sebi znak phishing-a. Provera je pre „bez priloga“ (i za mailove bez priloga) i
                // pre preskakanja automatskih poruka (UID 663 „no-reply@kprevoz.co.rs“, Return-Path support@zn-ch-ng28.com) – samo sopstvene poruke agenta se ne proveravaju.
                string sumnjiv = null;
                if (!sopstvena)
                {
                    sumnjiv = SumnjivaPoruka(m, cfg.JeInterni, out var odS, out var lazniRp);
                    if (lazniRp != null) log.Upozorenje("  UID " + uid.Id + ": pošiljalac " + odS + " je iz našeg domena, a Return-Path je " + lazniRp + " – lažni pošiljalac.");
                }
                if (razlog != null && sumnjiv == null)
                {
                    log.Info("  UID " + uid.Id + ": " + (sopstvena ? razlog + " – preskočeno" : "preskočeno – " + razlog));
                    // v3.2.5 (A6): sopstvene poruke agenta (izveštaji, INTERNO, sažetak) i automatske poruke ne daju događaje – ni u bazi ni u brojačima
                    rez.Dogadjaji.Clear();
                    ps.Status = "Preskoceno"; return Korak.Gotova;
                }
                if (sumnjiv != null)
                {
                    rez.Dogadjaji.Clear(); rez.Sumnjiv = sumnjiv;
                    log.Info("  UID " + uid.Id + ": nije saobraćajni mail – sumnjiv (phishing): " + sumnjiv + " – bez događaja i bez odgovora.");
                    ps.Status = StatusSumnjiv; return Korak.Gotova;
                }
                // registar R-L140 (UID 1498 „Dnevni meni“ restorana obrađivan 10 s sa OCR-om): pošiljalac sa liste PreskociPosiljaoce – bez čitanja priloga,
                // događaja, odgovora i upisa
                var odP = m.From.Mailboxes.FirstOrDefault()?.Address ?? "";
                if (!odlazni && cfg.PreskociPosiljaoca(odP))
                {
                    log.Info("  UID " + uid.Id + ": pošiljalac " + odP + " je na listi PreskociPosiljaoce – preskočeno (prilozi se ne čitaju).");
                    rez.Dogadjaji.Clear();
                    ps.Status = StatusPreskocenPosiljalac; return Korak.Gotova;
                }
                var prilozi = Raspakivanje.PriloziMaila(m).ToList();
                trenutniPrilozi = prilozi; rez.Prilozi = prilozi;
                if (prilozi.Count == 0)
                {
                    log.Info("  UID " + uid.Id + ": mail nema priloga – preskočeno (BezPriloga).");
                    // v3.0.1 (5): događaji iz teksta maila bez dokumenata se upisuju i vezuju za posao (nit, ID najave, voz, relacija)
                    // v3.3.9 (A, N1): i najava u tekstu maila (bez priloga) ide na upis – posao iz najave
                    if (rez.Dogadjaji.Count > 0 || (cfg.PosaoIzNajave && Citanje.NajavaPosla.MozdaNajava(m.Subject))) UpisiUBazu(m, uid.Id, u.Folder, null, prilozi, null);
                    ps.Status = "BezPriloga"; return Korak.Gotova;
                }
                // v3.0.1 (4.1): mail sa samo slikama iz potpisa (logo, baner) nema dokumenata – bez odgovora; slike ne učestvuju u ponavljanju
                if (prilozi.All(p => Raspakivanje.Ukras(p.ime, p.sadrzaj) != null))
                {
                    log.Info("  UID " + uid.Id + ": samo slike iz potpisa (" + prilozi.Count + ") – nema dokumenata, bez odgovora.");
                    if (rez.Dogadjaji.Count > 0 || (cfg.PosaoIzNajave && Citanje.NajavaPosla.MozdaNajava(m.Subject))) UpisiUBazu(m, uid.Id, u.Folder, null, new List<(string, byte[])>(), null);
                    ps.Status = "SamoPotpis"; return Korak.Gotova;
                }
                ps.HesPriloga = Prilog.Sha256(prilozi.SelectMany(p => p.sadrzaj).ToArray()).Substring(0, 16);
                // v2.8.4 (6.1): isti prilog (isti heš) koji je već proveren se ne proverava ponovo – novi mail dobija istu odluku;
                // ako je prvi rezultat već poslat, ništa se ne šalje ponovo
                var ponavljanja = Ponavljanja.Ucitaj(cfg.StanjeFolder);
                var oznaka = "UID " + uid.Id;
                void Zapamti(string ishodTxt, RezultatProvere rr, bool prijavljeno)
                {
                    if (dryRun) return;
                    // v3.3.5 (A2): prvo upis; posle privremene greške upisa prilozi se ne pamte („isti prilog“), da sledeći prolaz ponovi ceo upis
                    var iu = UpisiUBazu(m, uid.Id, u.Folder, rr, prilozi, obrada.PoslednjaPosiljka);
                    if (upisPrivremeno) return;
                    try
                    {
                        ponavljanja.ZapamtiPriloge(prilozi, oznaka, ishodTxt, DateTime.Now);
                        if (prijavljeno && rr != null) ponavljanja.ZapamtiListove(rr, oznaka, DateTime.Now);
                        ponavljanja.Sacuvaj();
                        obrada.ZapamtiUDosije(rr);
                        // v3.8.4 (B7): isti zahtev za SDS ide jednom – beleži se samo kada je izveštaj zaista otišao pošiljaocu
                        if (rr != null) Pravila.SdsProvera.Zapamti(obrada.Sds, rez.Ishod?.Sds, oznaka, prijavljeno && Izvestaj.RazlogInternog(rr, pravila) == null);
                    }
                    catch (Exception ex) { log.Upozorenje("  UID " + uid.Id + ": " + Ponavljanja.Ime + " nije upisan: " + ex.Message); }
                    // v2.9.0: upis u privremene tabele – posle provere i izveštaja; greška ne menja ni jedno ni drugo (v3.3.5: upis je na početku)
                    // v3.3.11 (R2 #34): CIT 7 koji 30 dana čeka svoj list – INTERNO (ranije je tiho ispadao) – pre dopune čekajućih, koja bi ih uklonila bez poruke
                    if (iu != null)
                        try { iu.Interno.AddRange(CekajuciCit7.UkloniIstekle(cfg.StanjeFolder, DateTime.Now)); }
                        catch (Exception ex) { log.Upozorenje("  UID " + uid.Id + ": " + CekajuciCit7.ImeFajla + " (istekli) – " + ex.Message); }
                    // v3.3.0 (B3): CIT 7 bez posla čeka svoj list; primenjeni čekajući se uklanjaju
                    if (iu != null && rr != null && rr.Cit7.Count > 0)
                        try
                        {
                            var (dod, ukl) = CekajuciCit7.Azuriraj(cfg.StanjeFolder, rr.Cit7, rr, oznaka, m.Date == DateTimeOffset.MinValue ? DateTime.Now : m.Date.LocalDateTime);
                            if (dod + ukl > 0) log.Info("  UID " + uid.Id + ": čekajući CIT 7 – dodato " + dod + ", primenjeno i uklonjeno " + ukl + ".");
                        }
                        catch (Exception ex) { log.Upozorenje("  UID " + uid.Id + ": " + CekajuciCit7.ImeFajla + " nije upisan: " + ex.Message); }
                    // v2.9.2 (3.3): mail bez novog izveštaja (isti tovarni list, nova verzija spiska) koji je ažurirao posao – u režimu Test
                    // kratka interna poruka šta je ažurirano (pošiljaocu ništa)
                    // v3.0 (0a.1): INTERNO napomena upisa („spisak (28 kola) ≠ tovarni list (30 kola) – proveriti“) ide i uz poslat izveštaj
                    // v3.8.4 (B7): SDS u mailu bez tovarnog lista – samo INTERNO („SDS kompletan: 2 od 2“)
                    if (iu != null && rez.Ishod?.Sds != null) foreach (var t in rez.Ishod.Sds.Interno) if (!iu.Interno.Contains(t)) iu.Interno.Add(t);
                    if (iu != null && ((!prijavljeno && iu.Promene.Count > 0) || iu.Interno.Count > 0)) PosaljiInternoAzurirano(m, iu);
                }
                var istiPrilog = ponavljanja.IstiPrilozi(prilozi);
                if (istiPrilog != null)
                {
                    log.Info("  UID " + uid.Id + ": isti prilog kao " + istiPrilog.Oznaka + " (" + istiPrilog.Vreme.ToString("dd.MM. HH:mm") + ", " + istiPrilog.Ishod + ") – već obrađeno; ništa se ne šalje.");
                    // v2.9.1 (5.7): prijem se ipak beleži u tmpDokument, a tekst maila ide u Napomenu posla
                    var iu0 = UpisiUBazu(m, uid.Id, u.Folder, null, prilozi, null);
                    if (iu0 != null && iu0.Promene.Count > 0) PosaljiInternoAzurirano(m, iu0);
                    ps.Status = "IstiPrilog"; return Korak.Gotova;
                }

                var od = m.From.Mailboxes.FirstOrDefault()?.Address ?? "";
                var jeOdlazni = odlazni || string.Equals(od, cfg.Nalog, StringComparison.OrdinalIgnoreCase);
                // naslov i telo mogu imati neispravan Unicode (usamljeni surogat) – čiste se pre bilo kakve normalizacije
                var tekstMaila = (m.Subject ?? "") + " " + (m.TextBody ?? m.HtmlBody ?? "");
                var neispravnih = TekstUtil.BrojNeispravnih(tekstMaila);
                if (neispravnih > 0) log.Upozorenje("  UID " + uid.Id + ": naslov/telo maila ima " + neispravnih + " neispravnih Unicode znakova (usamljeni surogat) – zamenjeni znakom U+FFFD.");
                var vanBmp = ZnakoviVanBmp(tekstMaila);
                if (vanBmp.Length > 0) log.Info("  UID " + uid.Id + ": naslov/telo sadrži znakove van osnovne ravni (emoji i sl.): " + vanBmp);
                // v2.8: jezik po pošiljaocu (interni i .rs/.ba/.me/.hr/.si → srpski), ne po citiranom tekstu maila;
                // v2.8.1: opšti domeni (gmail.com…) – po tekstu koji je pošiljalac sam napisao (bez citata i potpisa)
                var en = Obrada.EngleskiZaPosiljaoca(od, cfg.JeInterni, m.Subject, TeloMaila(m));
                var datum = m.Date == DateTimeOffset.MinValue ? DateTime.Now : m.Date.LocalDateTime;
                log.Info("  UID " + uid.Id + " " + kljuc + ": " + prilozi.Count + " priloga, od " + od + (jeOdlazni ? " (odlazni)" : ""));

                Ishod ishod;
                obrada.NaslovMaila = m.Subject;
                obrada.TeloMaila = TeloMaila(m);
                Citanje.Ocr.TrenutnaPoruka = "UID " + uid.Id;   // v3.5.0 (D3.3): poreklo strane u kešu OCR-a
                // v2.8.4 (8): dosije pošiljke (stanje\posiljke.json): nit, naslov, ključ lista, r8, kola
                obrada.Dosije = Dosije.Ucitaj(cfg.StanjeFolder);
                obrada.Sds = Pravila.SdsStanje.Ucitaj(cfg.StanjeFolder);
                obrada.MailDosijea = new MailZaDosije
                {
                    Oznaka = oznaka, MessageId = m.MessageId ?? "", Naslov = m.Subject ?? "", Posiljalac = od, Vreme = datum, Telo = TeloMaila(m),
                    Prethodni = m.References.Concat(string.IsNullOrEmpty(m.InReplyTo) ? new string[0] : new[] { m.InReplyTo }).Distinct().ToList(),
                };
                var pocetakProvere = DateTime.Now;
                // v3.0.3: grupe NHM iz tarife (tmpNHM) pre prve provere – vrsta dokumenta ne računa nepostojeću šifru (OCR šum) kao znak
                if (Pravila.Provere.NhmGrupe == null && cfg.UpisUBazu && !dryRun && !string.IsNullOrEmpty(cfg.Konekcija))
                    try { Upis = Upis ?? new Baza.UpisUBazu(cfg.Konekcija, log, pravila.Kp) { Izvor = cfg.IzvorUpisa, FolderStanja = cfg.StanjeFolder, PriloziFolder = cfg.PriloziFolder, PosaoIzNajave = cfg.PosaoIzNajave, PosaoIzPlana = cfg.PosaoIzPlana }; Upis.UcitajSifarnike(); }
                    catch (Exception ex) { log.Upozorenje("Šifarnici nisu učitani pre provere (NHM tarifa): " + ex.Message); }
                // v3.3.6 (A3): bezbedni režim – prilog pri kom je proces pao u ranijem pokušaju se preskače; prilog koji se čita upisuje se u stanje pre OCR-a
                obrada.PreskociPriloge = new HashSet<string>(ps?.PriloziPad ?? new List<string>());
                obrada.PrePriloga = ime =>
                {
                    if (ps == null) return;
                    ps.PrilogUToku = ime;
                    if (!dryRun && stanje?.Putanja != null) try { stanje.Sacuvaj(); } catch (Exception ex) { log.Upozorenje("  stanje pre priloga nije upisano: " + ex.Message); }
                };
                try { ishod = obrada.Proveri(prilozi, od, InterniMail(m), datum, en); }
                catch (Exception ex)
                {
                    log.Greska("  UID " + uid.Id + ": obrada nije uspela", ex);
                    ishod = new Ishod { PrivremenaGreska = true, NisuProcitani = { ex.Message } };
                }
                finally { obrada.PrePriloga = null; if (ps != null) ps.PrilogUToku = null; }
                rez.Ishod = ishod; rez.Engleski = en;
                rez.Trajanje["provera"] = (DateTime.Now - pocetakProvere).TotalSeconds;
                if (WordUPdf.NedostajaoKljuc && !WordUPdf.KljucUcitan)
                {
                    // jedno interno obaveštenje (dok se ključ ne podesi); Word prilog je već na ručnoj proveri
                    Upozori("syncfusion-kljuc", "Word prilog u mailu „" + m.Subject + "“ od " + od + " nije pretvoren u PDF: Syncfusion licencni ključ nije učitan ("
                        + WordUPdf.StanjeKljuca + "). Prilog ide na ručnu proveru. Pokrenite Instaliraj.ps1 i unesite Syncfusion ključ.", 24 * 365);
                    WordUPdf.NedostajaoKljuc = false;
                }
                foreach (var x in ishod.Preskoceno) log.Info("    preskočen prilog: " + x);
                // Režim Test: poređenje sa prvim izveštajem za iste fajlove (prilozi i fajlovi iz ZIP-a).
                string Por(RezultatProvere rr, string opis) => Poredi?.Invoke(prilozi.Select(p => p.ime).Concat(rr?.Dokumenti.Select(d => d.Fajl) ?? Enumerable.Empty<string>()), rr, en, opis);

                if (ishod.PrivremenaGreska)
                {
                    // ponovni pokušaj / ručna provera posle MaxPokusaja: RedPoruka
                    ps.PoslednjaGreska = string.Join("; ", ishod.NisuProcitani);
                    return Korak.PrivremenaGreska;
                }

                var r = ishod.Provera;
                // v3.3.2 (E2): planirana predaja iz najave partnera (Excel) – događaj ETA za posao maila
                try
                {
                    // registar R-L133 (UID 1502 Word najava „*ETA ŠID: 02.12.2026. 14:00“): i formular najave voza KP (Word/PDF – podaci u opisu dokumenta) daje ETA
                    foreach (var dn in r.Dokumenti.Where(d => d.Tip == TipDokumenta.Najava))
                    {
                        Func<string, (int?, string)> st = x => (StanicaPoNazivu?.Invoke(x), x);
                        var ev = (!string.IsNullOrEmpty(dn.TekstNajave) ? NajavaVoza.PredajaIzNajave(dn.TekstNajave, st) : null)
                                 ?? NajavaVoza.EtaIzNajave(!string.IsNullOrEmpty(dn.TekstNajave) ? dn.TekstNajave : dn.Opis, st);
                        if (ev != null) { ev.Recenica = "najava " + System.IO.Path.GetFileName(dn.Fajl ?? "") + ": " + ev.Recenica; rez.Dogadjaji.Add(ev); }
                    }
                }
                catch (Exception ex) { log.Upozorenje("  događaj iz najave nije izdvojen: " + ex.Message); }
                // v2.8.1: CIT 7 – interni izveštaj (veza sa listom, izmene, upozorenja); pošiljaocu ništa
                r.Cit7.RemoveAll(c => c.SamoPoVozu && !c.PrimenjenNaPosao.HasValue);   // v3.4.0 (P3): pokušaj čekajućeg CIT 7 po broju voza bez posla – bez izveštaja
                if (r.Cit7.Count > 0 && !ps.Cit7Poslat)
                    try { PosaljiCit7(m, r); if (!dryRun) ps.Cit7Poslat = true; }
                    catch (Exception ex) { log.Greska("  UID " + uid.Id + ": interni izveštaj o CIT 7 nije poslat: " + ex.Message); }
                // v2.8.1: istorija obrađenih listova (za CIT 7 koji stigne kasnije, bez lista u mailu)
                if (r.ImaTovarniList && !dryRun)
                    try { IstorijaListova.Dodaj(cfg.StanjeFolder, r.Listovi.Where(l => l.Cim != null && string.IsNullOrEmpty(l.Cim.NeprepoznatObrazac)).Select(l => IstorijaListova.Iz(l, r.Dokumenti, datum, Regex(m.Subject)))); }
                    catch (Exception ex) { log.Upozorenje("  UID " + uid.Id + ": istorija listova nije upisana: " + ex.Message); }
                // v3.8.0 (C2): vrstu odgovora određuje samo Izvestaj.Odluci (isti redosled kao do 3.7.0); grane ispod samo izvršavaju odluku
                var neprocitani = ishod.NisuProcitani.Count > 0 || ishod.Neprepoznati.Count > 0 || ishod.NisaPouzdanost.Count > 0;
                var istiList = r.ImaTovarniList && !r.SamoNijeKp ? ponavljanja.IstiListovi(r) : null;
                var odluka = Izvestaj.Odluci(r, pravila, neprocitani, r.ImaTovarniList || !neprocitani || Obrada.MozdaCim(ishod, m.Subject, TeloMaila(m)),
                    istiList != null, ps.Pokusaja < cfg.MaxPokusaja - 1, cfg.Rezim, InterniMail(m));
                if (odluka.Vrsta == Izvestaj.VrstaIzvestaja.BezOdgovoraNeprocitano)
                {
                    // v2.9.2 (3.2): nepročitan prilog, a ni strana ne liči na CIM/CUV ni mail ne pominje CIM, CUV, tovarni list, teretnicu
                    // ili Frachtbrief („Spisak za dan 17.11.“ – rukom pisana lista, „za NT-ove“, „Sporna dokumentacija“) – samo log i tmpDokument
                    log.Info("  UID " + uid.Id + ": prilozi nisu pročitani (" + string.Join("; ", ishod.NisuProcitani.Concat(ishod.Neprepoznati).Concat(ishod.NisaPouzdanost)) + "), a mail ne pominje CIM/CUV/tovarni list – bez interne poruke.");
                    ps.Status = odluka.Status;
                    Zapamti("prilozi nisu pročitani – mail ne pominje CIM, bez poruke", r, false);
                    return Korak.Gotova;
                }
                if (odluka.Vrsta == Izvestaj.VrstaIzvestaja.InternoNeprocitano)
                {
                    // Ne sme se zaključiti "nema CIM-a" ako neki prilog nije ni pročitan ni prepoznat: samo interna poruka, ne pošiljaocu.
                    log.Upozorenje("  UID " + uid.Id + ": prilozi nisu pročitani/prepoznati, ne može da se utvrdi da li mail sadrži CIM – ručna provera.");
                    ps.Status = odluka.Status;
                    // v2.8.4 (6.3): jedna interna poruka po mailu – staro upozorenje „Mail … prilozi nisu pročitani – . Ne može da se utvrdi…“ uklonjeno
                    try { PosaljiInternoRucnaProvera(m, ishod, en); }
                    catch (Exception ex) { log.Greska("  UID " + uid.Id + ": interna poruka nije poslata: " + ex.Message); }
                    PosaljiPoredjenje(m, Por(r, "prilozi nisu pročitani"), "prilozi nisu pročitani");
                    Zapamti("prilozi nisu pročitani – interna ručna provera", r, false);
                    return Korak.Gotova;
                }
                if (odluka.Vrsta == Izvestaj.VrstaIzvestaja.BezOdgovoraNemaLista)
                {
                    // v2.8.4 (1): mail bez tovarnog lista (samo spisak kola, carinski dokumenti, najava, sastav voza) ne dobija nikakav
                    // odgovor, ni interni – samo red u logu. (Ranije: obaveštenje „samo spisak kola“.)
                    log.Info("  UID " + uid.Id + ": " + Izvestaj.LogBezTovarnogLista(r.Dokumenti));
                    ps.Status = odluka.Status;
                    Zapamti("nema CIM/CUV – bez odgovora", r, false);
                    return Korak.Gotova;
                }
                // v3.1 (3.0.6 tačka 2.3, UID 021): nijedan list nije KP pošiljka (prevozni put bez Srbije) – bez odgovora, bez posla i bez događaja
                if (odluka.Vrsta == Izvestaj.VrstaIzvestaja.BezOdgovoraNijeKp)
                {
                    log.Info("  UID " + uid.Id + ": " + Izvestaj.OpisListova(r, false) + " – nije KP pošiljka (prevozni put bez 72 / SRB / KP) – bez odgovora, bez posla.");
                    ps.Status = odluka.Status;
                    Zapamti("nije KP pošiljka – bez odgovora", r, false);
                    return Korak.Gotova;
                }
                // v2.8.4 (6.2): isti tovarni list (ista r62, ili pošiljalac + r8 + relacija) sa nepromenjenim rubrikama je već prijavljen
                if (odluka.Vrsta == Izvestaj.VrstaIzvestaja.BezOdgovoraIstiList)
                {
                    log.Info("  UID " + uid.Id + ": " + Izvestaj.OpisListova(r, false) + " – isti tovarni list kao " + istiList.Oznaka + " (" + istiList.Vreme.ToString("dd.MM. HH:mm")
                        + "), sadržaj rubrika nepromenjen – već prijavljeno, bez novog izveštaja.");
                    ps.Status = odluka.Status;
                    // v3.2.7 (A, UID 1356 → posao 1963 udvostručen): isti list, nepromenjen sadržaj – upis samo beleži prijem, posao se ne menja
                    istiListZaUpis = istiList.Oznaka;
                    try { Zapamti("isti tovarni list kao " + istiList.Oznaka + " – bez novog izveštaja", r, false); }
                    finally { istiListZaUpis = null; }
                    return Korak.Gotova;
                }

                // v2.9.2 (1): broj ponude nije proveren (baza nedostupna) – ništa se ne šalje, ponavlja se u sledećem prolazu; posle
                // poslednjeg pokušaja izveštaj ide samo INTERNO (list je na ručnoj proveri)
                if (odluka.Vrsta == Izvestaj.VrstaIzvestaja.PonoviKasnije)
                {
                    log.Upozorenje("  UID " + uid.Id + ": ponuda nije proverena – baza nedostupna; ponovo u sledećem prolazu.");
                    Upozori("ponuda-baza", "Broj ponude iz tovarnog lista nije proveren u dbo.Ponudba (baza nedostupna ili nalog svc_cimprovera nema pravo čitanja – pokrenuti OP_913_tmp_Prava.sql). Mailovi sa brojem ponude se ponavljaju u sledećem prolazu.", 24);
                    ps.PoslednjaGreska = "ponuda nije proverena – baza nedostupna";
                    return Korak.PrivremenaGreska;
                }
                ps.Greske = r.BrojGresaka; ps.Upozorenja = r.BrojUpozorenja;
                ps.Status = odluka.Status;
                log.Info("  UID " + uid.Id + ": " + Izvestaj.OpisListova(r, false) + ", grešaka " + r.BrojGresaka + ", upozorenja " + r.BrojUpozorenja
                    + (r.ZaRucnuProveru ? ", RUČNA PROVERA" : "") + ". Nalazi: " + string.Join(" ", r.Listovi.SelectMany(l => l.Nalazi).Select(x => x.Pravilo).Distinct()));

                dodatak = Por(r, null);
                poslatDodatak = false;
                // v3.3.5 (A2): ponovljen prolaz posle privremene greške upisa – izveštaj je već poslat, ne šalje se drugi put
                if (ps.IzvestajPoslat) { log.Info("  UID " + uid.Id + ": izveštaj je poslat u ranijem pokušaju – ponavlja se samo upis u bazu."); dodatak = null; Zapamti("izveštaj poslat (ranije)", r, true); return Korak.Obradjena; }
                try { PosaljiIzvestaj(m, r, en, jeOdlazni, ishod.NisuProcitani, odluka); ps.IzvestajPoslat = true; }
                catch (Exception ex)
                {
                    log.Greska("  UID " + uid.Id + ": izveštaj nije poslat", ex);
                    ps.PoslednjaGreska = "izveštaj nije poslat: " + ex.Message;
                    dodatak = null;
                    return Korak.PrivremenaGreska;
                }
                if (dodatak != null && !poslatDodatak) PosaljiPoredjenje(m, dodatak, "izveštaj nije poslat (" + Izvestaj.OpisListova(r, false) + ", grešaka " + r.BrojGresaka + ", upozorenja " + r.BrojUpozorenja + ")");
                dodatak = null;
                Zapamti((Izvestaj.RazlogInternog(r, pravila) != null ? "interni izveštaj" : "izveštaj") + " poslat", r, true);
                return Korak.Obradjena;
            }
        }

        /// <summary>v3.2.7 (A): oznaka ranijeg maila sa istim tovarnim listom (status IstiList) za tekući upis; null = obična obrada.</summary>
        private string istiListZaUpis;

        /// <summary>v3.3.5 (A2): broj pokušaja upisa posle privremene greške i pauza pre ponavljanja (s).</summary>
        internal const int MaxPokusajaUpisa = 3;
        internal static int PauzaUpisa(int pokusaj) => pokusaj == 1 ? 2 : 5;
        private bool upisPrivremeno;

        private Baza.IshodUpisa UpisiUBazu(MimeMessage m, long uid, string folder, RezultatProvere r, List<(string ime, byte[] sadrzaj)> prilozi, Dosije.Posiljka dosije)
        {
            if (!cfg.UpisUBazu || dryRun) return null;   // r == null: ponovljeni mail (isti prilozi) – samo prijem i Napomena
            if (string.IsNullOrEmpty(cfg.Konekcija))
            {
                log.Upozorenje("  UID " + uid + ": upis u bazu je uključen, ali konekcija nije podešena" + (AgentConfig.OtvorenaKonekcija ? " (ključ Konekcija u otvorenom tekstu se ne koristi – samo Konekcija.dpapi)" : "") + " – preskočeno.");
                Upozori("upis-baza", "Upis u bazu (UpisUBazu = true) nije podešen: nema konekcije (Konekcija / Konekcija.dpapi / CIMPROVERA_KONEKCIJA). Provera i izveštaji rade normalno.", 24);
                return null;
            }
            // v3.3.5 (A2, UID 1829 deadlock): privremena greška (deadlock 1205, istek) – cela transakcija se ponavlja do 3 puta sa pauzom;
            // svaki put nova transakcija (stara se nikad ne koristi posle rollback-a). Ako ne uspe ni tada – mail ide u sledeći prolaz.
            for (int pokusaj = 1; ; pokusaj++)
            {
                try
                {
                    Upis = Upis ?? new Baza.UpisUBazu(cfg.Konekcija, log, pravila.Kp) { Izvor = cfg.IzvorUpisa, FolderStanja = cfg.StanjeFolder, PriloziFolder = cfg.PriloziFolder, PosaoIzNajave = cfg.PosaoIzNajave, PosaoIzPlana = cfg.PosaoIzPlana };
                    var ishod = Upis.Upisi(new Baza.MailZaUpis
                    {
                        MessageId = m.MessageId ?? "", Uid = uid, Sanduce = cfg.Nalog + "|" + folder, Posiljalac = m.From.Mailboxes.FirstOrDefault()?.Address ?? "",
                        Prethodni = new[] { m.InReplyTo }.Concat(m.References ?? Enumerable.Empty<string>()).Where(x => !string.IsNullOrWhiteSpace(x)).ToList(),
                        Naslov = m.Subject ?? "", Primljeno = m.Date == DateTimeOffset.MinValue ? DateTime.Now : m.Date.LocalDateTime, Telo = TeloMaila(m),
                        Prilozi = prilozi, Provera = r, Dosije = dosije, Dogadjaji = rez.Dogadjaji, IstiListKao = istiListZaUpis,
                        Klase = rez.Ishod?.Klase ?? new List<KlasaStrane>(), Sds = r == null ? null : rez.Ishod?.Sds?.Voz,
                    });
                    log.Info("  UID " + uid + ": upis u bazu – " + ishod + (pokusaj > 1 ? " (uspeo u " + pokusaj + ". pokušaju)" : ""));
                    rez.Upis = ishod;
                    return ishod;
                }
                catch (Exception ex)
                {
                    var uzrok = Baza.UpisPrekinutException.PraviUzrok(ex);
                    var privremena = Baza.UpisPrekinutException.JePrivremena(ex);
                    if (privremena && pokusaj < MaxPokusajaUpisa)
                    {
                        log.Upozorenje("  UID " + uid + ": upis u bazu – " + uzrok + "; rollback, ponovni pokušaj " + (pokusaj + 1) + "/" + MaxPokusajaUpisa + " za " + PauzaUpisa(pokusaj) + " s.");
                        System.Threading.Thread.Sleep(PauzaUpisa(pokusaj) * 1000);
                        continue;
                    }
                    log.Greska("  UID " + uid + ": upis u bazu nije uspeo (rollback) – " + uzrok + (privremena ? " – privremena greška, mail ide u sledeći prolaz" : " – provera i izveštaj nisu promenjeni"), ex);
                    rez.GreskaUpisa = uzrok;
                    if (privremena) upisPrivremeno = true;
                    Upozori("upis-baza", "Upis u privremene tabele (planiranje.tmp*) nije uspeo za mail UID " + uid + " „" + m.Subject + "“: " + uzrok + Environment.NewLine
                        + (privremena ? "Privremena greška posle " + pokusaj + " pokušaja – mail se ponovo upisuje u sledećem prolazu (izveštaj se ne šalje ponovo)."
                                      : "Transakcija je vraćena (rollback). Provera i izveštaj su poslati normalno. Detalji su u logu."), 6);
                    return null;
                }
            }
        }

        /// <summary>
        /// v2.9.0: upis obrađenog maila u planiranje.tmp* (UpisUBazu = true). Jedan mail = jedna transakcija; greška → rollback, log i
        /// jedno interno obaveštenje (najviše jednom na 6 h). Provera i izveštaj su već završeni i ne menjaju se.
        /// </summary>
        /// <summary>v2.9.2 (3.3): kratka interna poruka (samo režim Test) – mail bez novog izveštaja je ažurirao posao (nova verzija spiska kola).</summary>
        /// <summary>v3.2.7 (E2): upis je samo „isti posao“ – bez izmena, bez novog i izmenjenog posla.</summary>
        internal static bool BezIzmena(Baza.IshodUpisa iu) => iu != null && iu.Promene.Count == 0 && iu.NovihPoslova == 0 && iu.IzmenjenihPoslova == 0 && iu.IstihPoslova > 0
                                                              // zaštita iz 3.2.7 (A) – odbijena izmena kola/masa se uvek javlja
                                                              && !iu.Interno.Any(BitnoInterno);

        /// <summary>
        /// v3.3.0 (J1): INTERNO koje se javlja i bez izmena posla – zaustavljen upis (invarijanta / zaštita), spajanje ili predlog para, drugi tovarni list,
        /// čekajući CIT 7. Napomene o partneru koji nije u šifarniku i slično ostaju u analizi, bez posebnog maila.
        /// </summary>
        /// v3.3.7 (K29, UID 2656 Konzul: 2 kola odbačena zbog kontrolne cifre, „Ukupno“ 28, teretnica 26 – „bez bitnog INTERNO“): odbačena kola i razlika broja kola
        /// spiska i teretnice / posla, razlika masa CIT 23 ↔ r25 > 0,5 % (1.1.2) i nepotpun CIT 23 su bitni – interna poruka se šalje.
        /// <summary>v3.3.9 (B4, UID 2955 / 2964 – 3703: „Par 3703 + 2610 nije spojen … 0/21 kola“ u svakom mailu): nespojen par / predlog para ide samo u noćnu proveru i dnevni sažetak.</summary>
        internal static bool PorukaNespojenogPara(string x) =>
            x != null && System.Text.RegularExpressions.Regex.IsMatch(x, @"^(Par poslova \d+ \+ \d+.*nije spojen|Predlog para \d+ \+ \d+|Posao \d+: više kandidata za par)");

        internal static bool BitnoInterno(string x) =>
            x != null && !PorukaNespojenogPara(x) && System.Text.RegularExpressions.Regex.IsMatch(x, @"izmena nije upisana|nije upisan u posao|drugi tovarni list|pripojen|spojen|Predlog para|čeka tovarni list|čekajući CIT 7|nije sabran|nije primenjen|više kandidata"
                + @"|kontrolna cifra UIC|nije broj kola|≠ stavki|invarijanta|razlikuju za više od 0,5 %|CIT 23 nepotpun|nepotpun spisak|nedostaju na spisku|čeka CIT 23|Ukupno na spisku ne odgovara"
                // v3.3.8 (W5, W1, B1, B2): teretnica bez posla (odluka 1.12. – uvek uz INTERNO), prilog nije sačuvan u folder posla, instrukcija za CIM,
                // partner po najbližem nazivu, početna teretnica nije upisana
                + @"|spisak bez posla|upisan bez posla|nije u folderu posla|nije dostupan|Instrukcija za CIM|najbližem nazivu|početna teretnica iz r18/r21 nije upisana|zamenio je početnu teretnicu|^SDS (?!nedostaje)|^HITNO");

        /// <summary>v3.8.5 (A1): poruke „HITNO – …“ su uvek na vrhu.</summary>
        internal static IEnumerable<string> HitnoPrvo(IEnumerable<string> interno)
        {
            var l = interno.ToList();
            return l.Where(x => x.StartsWith("HITNO", StringComparison.Ordinal)).Concat(l.Where(x => !x.StartsWith("HITNO", StringComparison.Ordinal)));
        }

        /// <summary>v3.3.0 (J1): nov posao bez izmena i bez bitnog INTERNO („0 izmena“) – interni mail „Ažuriran posao“ se ne šalje.</summary>
        /// v3.3.9 (B4): i izmenjen posao bez ijedne upisane izmene („Ažuriran posao (0 izmena)“) – šalje se samo uz izmenu ili bitno INTERNO.
        internal static bool NovBezIzmena(Baza.IshodUpisa iu) => iu != null && iu.Promene.Count == 0 && !iu.Interno.Any(BitnoInterno);

        private void PosaljiInternoAzurirano(MimeMessage m, Baza.IshodUpisa iu)
        {
            // v3.8.1 (C2): i u Live režimu – na priprema@ (do 3.8.0 INTERNO o izmeni posla se u Live nije slao nikome); priprema bez slanja (alat, provera) – bez poruke
            if (dryRun || cfg.Rezim != Rezim.Test && Slanje.SamoPriprema) return;
            // v3.2.7 (E2, UID 1429 → 1735 „istih 1“): upis bez ijedne izmene i bez novog posla nije „ažuriran posao“ – nema interne poruke
            if (BezIzmena(iu)) { log.Info("  interna poruka o ažuriranom poslu se ne šalje – upis „istih " + iu.IstihPoslova + "“ bez izmena."); return; }
            if (NovBezIzmena(iu)) { log.Info("  interna poruka o ažuriranom poslu se ne šalje – " + (iu.NovihPoslova > 0 ? "nov posao" : "upis") + " bez izmena i bez bitnog INTERNO (" + iu.Interno.Count + " napomena u analizi)."); return; }
            try
            {
                var od = m.From.Mailboxes.FirstOrDefault()?.Address ?? "";
                var hitno = iu.Interno.Where(x => x.StartsWith("HITNO", StringComparison.Ordinal)).Distinct().ToList();
                var telo = (hitno.Count > 0 ? string.Join(Environment.NewLine, hitno) + Environment.NewLine + Environment.NewLine : "") + "INTERNO – " + (iu.Promene.Count > 0 ? "ažuriran posao" : "upis posla") + " (pošiljaocu ništa). Mail „" + m.Subject + "“ (" + od + ", " + m.Date.LocalDateTime.ToString("dd.MM. HH:mm") + ")"
                           + (iu.Promene.Count > 0 ? ": nova verzija priloga je ažurirala posao:" + Environment.NewLine + string.Join(Environment.NewLine, iu.Promene.Take(30).Select(x => "  - " + x)) : ".")
                           + (iu.Interno.Any(x => !PorukaNespojenogPara(x)) ? Environment.NewLine + Environment.NewLine + "INTERNO: " + string.Join("; ", iu.Interno.Where(x => !PorukaNespojenogPara(x) && !hitno.Contains(x)).Distinct()) : "")
                           + (iu.Napomene.Count > 0 ? Environment.NewLine + Environment.NewLine + "Napomene: " + string.Join("; ", iu.Napomene.Distinct().Take(10)) : "");
                Posalji("azurirano", Slanje.Nova(cfg, cfg.PrimaociInterno(), null, (hitno.Count > 0 ? "[INTERNO] HITNO – RID u zahtevu za OM broj – " : "[INTERNO] Ažuriran posao – ") + m.Subject, telo));
                log.Info("  interna poruka o ažuriranom poslu poslata (" + iu.Promene.Count + " izmena).");
            }
            catch (Exception ex) { log.Greska("  interna poruka o ažuriranom poslu nije poslata: " + ex.Message); }
        }

        private void PosaljiIzvestaj(MimeMessage m, RezultatProvere r, bool en, bool odlazni, List<string> nisuProcitani, Izvestaj.OdlukaIzvestaja odluka = null)
        {
            // Nalazi "samo interno" (npr. r49 koju popunjava KP kao prevoznik) ne idu spoljnom pošiljaocu: on dobija izveštaj
            // bez njih, a puni izveštaj ide kao interna kopija (KopijaNa). U režimu Test sve ide na IzvestajAdresa.
            var od0 = m.From.Mailboxes.FirstOrDefault()?.Address ?? "";
            // v2.8: list koji je izdao KP (r62 = 3212) ili list na ručnoj proveri → samo interni izveštaj, nikad pošiljaocu
            // v3.8.0 (C2): ista odluka kao u ObradaPoruke (Izvestaj.Odluci) – ovde se ne računa druga
            if (odluka == null) odluka = Izvestaj.Odluci(r, pravila, false, true, false, false, cfg.Rezim, InterniMail(m));
            var razlog = odluka.Vrsta == Izvestaj.VrstaIzvestaja.Interni ? odluka.RazlogInternog : null;
            if (razlog != null) { PosaljiInterniIzvestaj(m, r, nisuProcitani, razlog); return; }
            // v2.8.3: Live – nalazi „samo interno“ (npr. R49, r8, kontakt) nikad u mailu ni u PDF primeru za pošiljaoca (puni izveštaj samo KopijaNa);
            // Test – mail ide na test adresu sa internim odeljkom na dnu („INTERNO (ne ide pošiljaocu)“). PDF primer ih nikad nema.
            if (!odlazni && odluka.PosebnaInternaKopija)
            {
                PosaljiIzvestaj(m, r.BezInternih(), en, false, nisuProcitani, bezKopije: true);
                if (cfg.Rezim == Rezim.Live && cfg.KopijaNa.Count > 0) PosaljiInterno(m, r, en, nisuProcitani);
                return;
            }
            PosaljiIzvestaj(m, r, en, odlazni, nisuProcitani, false);
        }

        /// <summary>Interni izveštaj (KP tovarni list ili ručna provera): Test – IzvestajAdresa; Live – KopijaNa i UpozorenjaNa. Uvek na srpskom.</summary>
        private void PosaljiInterniIzvestaj(MimeMessage m, RezultatProvere r, List<string> nisuProcitani, string razlog)
        {
            var od = m.From.Mailboxes.FirstOrDefault()?.Address ?? "";
            var primaoci = cfg.PrimaociInterno();
            if (primaoci.Count == 0) { log.Upozorenje("    interni izveštaj nema primaoca (KopijaNa/UpozorenjaNa)."); return; }
            var naslov = Izvestaj.Naslov(r, pravila, false);
            // v2.8.3: kratak interni uvod – nije pismo pošiljaocu (bez „Poštovani“, zahvalnice i potpisa)
            var uvod = (cfg.Rezim == Rezim.Test ? "[TEST] " : "") + Izvestaj.UvodInternogKratak(razlog, r, od, m.Subject, m.Date.LocalDateTime);
            var primer = r.BrojGresaka + r.BrojUpozorenja > 0 ? NapraviPrimer(r, false) : null;
            var telo = Izvestaj.Telo(r, pravila, false, uvod, nisuProcitani, Izvestaj.PasusPrimera(primer, false, true), interni: true);
            var html = Izvestaj.Html(r, pravila, false, uvod, nisuProcitani, Izvestaj.PasusPrimera(primer, false, true), interni: true);
            var poruka = Slanje.Nova(cfg, primaoci, null, naslov, telo, odgovorNa: m, html: html);
            // v2.8.4 (10.3): interni izveštaj nikad ne ide spoljnim adresama – u Live samo KopijaNa / UpozorenjaNa
            if (cfg.Rezim == Rezim.Test) poruka.Headers.Add(PrimaociLive.ZaglavljeLive, "samo interno (" + string.Join(", ", cfg.KopijaNa.Concat(new[] { cfg.UpozorenjaNa }).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase)) + ")");
            if (primer?.Napravljen == true) Slanje.DodajPrilog(poruka, primer.Ime, primer.Pdf);
            Zabelezi("interni", poruka, primer);
            if (dryRun) { log.Info("    [dry-run] interni izveštaj za " + string.Join(", ", primaoci) + ": " + naslov); Console.WriteLine(telo); return; }
            Posalji(null, poruka);
            log.Info("    interni izveštaj (" + (razlog == Izvestaj.RazlogKp ? "KP tovarni list, r62 = 3212" : razlog == Izvestaj.RazlogNas ? "mail od KP" : razlog == Izvestaj.RazlogBezGresaka ? "bez grešaka – samo napomene" : razlog == Izvestaj.RazlogBezIspravki ? "isti list, bez ispravki" : "ručna provera") + ") poslat na " + string.Join(", ", primaoci) + ": " + naslov);
        }

        /// <summary>v2.8.1: interni izveštaj o CIT 7 (Test – IzvestajAdresa; Live – KopijaNa i UpozorenjaNa). Uvek na srpskom, nikad pošiljaocu.</summary>
        private void PosaljiCit7(MimeMessage m, RezultatProvere r)
        {
            var od = m.From.Mailboxes.FirstOrDefault()?.Address ?? "";
            var primaoci = cfg.PrimaociInterno();
            if (primaoci.Count == 0) { log.Upozorenje("    interni izveštaj o CIT 7 nema primaoca (KopijaNa/UpozorenjaNa)."); return; }
            var naslov = Cit7Provera.Naslov(r.Cit7, m.Subject);
            var uvod = (cfg.Rezim == Rezim.Test ? "[TEST] " : "") + "Interni izveštaj – ne ide pošiljaocu (" + od + "). Mail „" + m.Subject + "“, " + m.Date.LocalDateTime.ToString("dd.MM.yyyy HH:mm") + ".";
            var poruka = Slanje.Nova(cfg, primaoci, null, naslov, Cit7Provera.Tekst(r.Cit7, pravila, uvod), odgovorNa: m, html: Cit7Provera.Html(r.Cit7, pravila, uvod));
            Zabelezi("cit7", poruka);
            if (dryRun) { log.Info("    [dry-run] interni izveštaj o CIT 7 za " + string.Join(", ", primaoci) + ": " + naslov); return; }
            Posalji(null, poruka);
            log.Info("    interni izveštaj o CIT 7 poslat na " + string.Join(", ", primaoci) + ": " + naslov + " (" + string.Join("; ", r.Cit7.Select(c => (c.Veza != null ? "veza " + System.IO.Path.GetFileName(c.Veza.Fajl) : "list nije pronađen") + ", upozorenja " + c.Upozorenja.Count)) + ")");
        }

        /// <summary>Puni izveštaj (sa nalazima "samo interno") za KopijaNa, bez odgovora pošiljaocu.</summary>
        private void PosaljiInterno(MimeMessage m, RezultatProvere r, bool en, List<string> nisuProcitani)
        {
            var naslov = "[INTERNO] " + Izvestaj.Naslov(r, pravila, en);
            var uvod = "Interna kopija za KP: izveštaj za mail „" + m.Subject + "“ od " + (m.From.Mailboxes.FirstOrDefault()?.Address ?? "") + ". Nalazi u odeljku „INTERNO (ne ide pošiljaocu)“ nisu poslati pošiljaocu.";
            var primaoci = cfg.PrimaociInterno();   // code-review 3.8.1: puni izveštaj sa internim nalazima samo internim adresama
            var poruka = Slanje.Nova(cfg, primaoci, null, naslov, Izvestaj.Telo(r, pravila, en, uvod, nisuProcitani), odgovorNa: m, html: Izvestaj.Html(r, pravila, en, uvod, nisuProcitani));
            Zabelezi("kopija", poruka);
            if (dryRun) { log.Info("    [dry-run] interna kopija za " + string.Join(", ", primaoci) + ": " + naslov); return; }
            Posalji(null, poruka);
            log.Info("    interna kopija poslata na " + string.Join(", ", primaoci) + ": " + naslov);
        }

        /// <summary>
        /// PDF primer ispravnog lista (B2). Greška pri pravljenju ne zaustavlja slanje: mail ide bez priloga, greška u log.
        /// Režim Test: kopija u RezultatiFolder\yyyy-MM-dd pored JSON-a i slika okvira.
        /// </summary>
        private PrimerRezultat NapraviPrimer(RezultatProvere r, bool en)
        {
            PrimerRezultat pr;
            try { pr = PrimerPdf.Napravi(r, pravila, en, trenutniPrilozi); }
            catch (Exception ex) { pr = new PrimerRezultat { Razlog = "greska", Greska = ex.Message }; }
            if (pr.Napravljen)
            {
                log.Info("    PDF primer " + pr.Ime + " (" + pr.Pdf.Length / 1024 + " KB, " + string.Join("; ", pr.PoListu.Select(x => x.ispravki + " ispravki, " + x.napomena + " napomena")) + ")");
                if (cfg.Rezim == Rezim.Test && !string.IsNullOrEmpty(cfg.RezultatiFolder))
                    try
                    {
                        var dir = System.IO.Path.Combine(cfg.RezultatiFolder, DateTime.Today.ToString("yyyy-MM-dd"));
                        System.IO.Directory.CreateDirectory(dir);
                        System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, pr.Ime), pr.Pdf);
                    }
                    catch (Exception ex) { log.Upozorenje("    kopija PDF primera nije sačuvana: " + ex.Message); }
            }
            // v3.6.0 A15: prevelik primer (> 5 MB i posle smanjenja) nije greška programa – WARN, mail ide bez priloga
            else if (pr.Razlog == "prevelik") log.Upozorenje("    PDF primer nije priložen (prevelik): " + pr.Greska + " – mail ide bez priloga.");
            else if (pr.Razlog == "greska" || pr.Razlog == "bez_podloge") log.Greska("    PDF primer nije napravljen (" + pr.Razlog + "): " + pr.Greska + " – mail ide bez priloga.");
            else log.Info("    PDF primer se ne prilaže: " + pr.Razlog);
            rez.Primer = pr;
            return pr;
        }

        /// <summary>v3.8.4 (K9): mail je od KP-a, osim u režimu Live kada je prosleđen spoljni mail – izveštaj tada ide prvobitnom pošiljaocu. Režim Test je nepromenjen.</summary>
        private bool InterniMail(MimeMessage m) =>
            cfg.JeInterni(m.From.Mailboxes.FirstOrDefault()?.Address ?? "") && !(cfg.Rezim == Rezim.Live && PrimaociLive.Prvobitni(m) != null);

        private void PosaljiIzvestaj(MimeMessage m, RezultatProvere r, bool en, bool odlazni, List<string> nisuProcitani, bool bezKopije)
        {
            var imaNalaza = r.BrojGresaka + r.BrojUpozorenja > 0;
            if (odlazni && !imaNalaza && !cfg.ObavestiIspravanOdlazni) { log.Info("    odlazni CIM je ispravan – obaveštenje se ne šalje."); return; }
            if (!odlazni && !imaNalaza && !cfg.OdgovoriNaIspravanDolazni) return;

            var od = m.From.Mailboxes.FirstOrDefault()?.Address ?? "";
            var za = string.Join(", ", m.To.Mailboxes.Select(x => x.Address));
            var datum = m.Date.LocalDateTime.ToString("dd.MM.yyyy HH:mm");
            var naslov = Izvestaj.Naslov(r, pravila, en);
            string uvod = null;
            List<string> primaoci = new List<string>(), kopija = new List<string>();
            if (odlazni)
            {
                uvod = (en ? "The mail „" : "Mail „") + m.Subject + (en ? "“ that you sent on " : "“ koji ste poslali ") + datum + (en ? " to " : " na ") + za
                       + (r.BrojGresaka > 0 ? (en ? " contains a consignment note with errors:" : " sadrži tovarni list sa greškama:") : ":");
                primaoci = new List<string> { cfg.Nalog };
            }
            PrimaociLive live = null;
            if (!odlazni)
            {
                uvod = null; // pismo pošiljaocu počinje zahvalnicom (Izvestaj.Telo)
                // v2.8.4 (10): Live – „Odgovori svima“ (From + To + Cc, bez agenti@ i prosleđivanja), naslov „RE: … – CIM provera: …“, ista nit
                live = PrimaociLive.Iz(m, cfg);
                primaoci = live.To;
                kopija = new List<string>();   // v3.8.4 (K9): bez kopije drugima; interna kopija ide posebnom porukom
                naslov = PrimaociLive.Naslov(m.Subject, en, r.BrojGresaka > 0);
                if (live.SamoInterno && cfg.Rezim == Rezim.Live)
                {
                    log.Info("    " + live.Napomena + " – izveštaj samo interno.");
                    // bezKopije: pozivalac (izveštaj sa internim nalazima) sam šalje punu internu kopiju – bez dvostruke kopije
                    if (cfg.KopijaNa.Count > 0 && !bezKopije) PosaljiInterno(m, r, en, nisuProcitani);
                    return;
                }
            }
            if (cfg.Rezim == Rezim.Test)
            {
                var liveOpis = odlazni ? string.Join(", ", primaoci.Concat(kopija)) : live.Opis() + (cfg.KopijaNa.Count > 0 && !bezKopije ? " (uz KopijaNa)" : "");
                uvod = "[TEST] U Live režimu išlo bi na: " + liveOpis + (odlazni ? "" : "; naslov: „" + naslov + "“") + "." + Environment.NewLine
                       + (odlazni ? "Odlazni" : "Dolazni") + " mail od " + od + " za " + za + ", " + datum + ". Naslov primljenog maila: „" + m.Subject + "“."
                       + (uvod != null ? Environment.NewLine + Environment.NewLine + uvod : "");
                testLive = liveOpis;
                primaoci = new List<string> { cfg.IzvestajAdresa };
                kopija = new List<string>();
                naslov = Izvestaj.Naslov(r, pravila, en);
            }
            var primer = imaNalaza ? NapraviPrimer(r, en) : null;
            var telo = Izvestaj.Telo(r, pravila, en, uvod, nisuProcitani, Izvestaj.PasusPrimera(primer, en));
            var html = Izvestaj.Html(r, pravila, en, uvod, nisuProcitani, Izvestaj.PasusPrimera(primer, en));
            // Opcija: ispravan dolazni CIM → samo kratka potvrda (podrazumevano isključeno).
            if (!odlazni && !imaNalaza && cfg.PotvrdaIspravnogDolaznog)
            {
                var ident = Izvestaj.Identifikacija(r, en);
                telo = (ident.Length > 0 ? ident + Environment.NewLine : "") + uvod + Environment.NewLine + Environment.NewLine + (en ? "The consignment note is correct." : "Tovarni list je ispravan.");
                html = "<div style=\"font-family:Segoe UI,Arial,sans-serif;font-size:13px\">" + System.Net.WebUtility.HtmlEncode(telo).Replace("\n", "<br>") + "</div>";
            }
            if (dodatak != null && cfg.Rezim == Rezim.Test)
            {
                var i = telo.LastIndexOf(Environment.NewLine + "--" + Environment.NewLine, StringComparison.Ordinal);
                telo = i >= 0 ? telo.Substring(0, i) + Environment.NewLine + dodatak + telo.Substring(i) : telo + Environment.NewLine + dodatak;
                var j = html.LastIndexOf("</div>", StringComparison.Ordinal);
                var blok = "<pre style=\"font-family:Consolas,monospace;font-size:12px;background:#f6f6f6;border:1px solid #ddd;padding:8px;white-space:pre-wrap\">"
                           + System.Net.WebUtility.HtmlEncode(dodatak) + "</pre>";
                html = j >= 0 ? html.Substring(0, j) + blok + html.Substring(j) : html + blok;
                poslatDodatak = true;
            }
            var poruka = Slanje.Nova(cfg, primaoci, kopija, naslov, telo, odgovorNa: m, html: html);
            if (testLive != null) poruka.Headers.Add(PrimaociLive.ZaglavljeLive, testLive);
            var testLive0 = testLive;
            testLive = null;
            if (primer?.Napravljen == true) Slanje.DodajPrilog(poruka, primer.Ime, primer.Pdf);
            Zabelezi("izvestaj", poruka, primer, testLive0);
            if (dryRun)
            {
                log.Info("    [dry-run] izveštaj za " + string.Join(", ", primaoci) + ": " + naslov);
                Console.WriteLine(Environment.NewLine + "=== " + naslov + " ===" + Environment.NewLine + telo);
                return;
            }
            Posalji(null, poruka);
            log.Info("    izveštaj poslat na " + string.Join(", ", primaoci.Concat(kopija)) + ": " + naslov);
            if (!odlazni && cfg.Rezim == Rezim.Live && !bezKopije && cfg.KopijaNa.Count > 0) PosaljiInterno(m, r, en, nisuProcitani);
        }

        /// <summary>
        /// Interna poruka (2.3): tovarni list nije nađen, a neki prilog nije pročitan ili prepoznat – „proverite ručno“.
        /// Ide samo internom primaocu (Test: TestPrimalac; Live: KopijaNa i UpozorenjaNa), nikad pošiljaocu.
        /// </summary>
        internal static (string naslov, string telo, List<string> primaoci) InternaRucnaProvera(AgentConfig cfg, MimeMessage m, Ishod ishod)
        {
            var od = m.From.Mailboxes.FirstOrDefault()?.Address ?? "";
            var neprepoznati = ishod.Neprepoznati.Concat(ishod.NisuProcitani.Concat(ishod.NisaPouzdanost).Select(x => x.Split(':')[0])).Select(x => System.IO.Path.GetFileName(x.Split('/').Last())).Distinct().ToList();
            var primaoci = cfg.PrimaociInterno();
            var naslov = "[INTERNO] Ručna provera – " + System.Text.RegularExpressions.Regex.Replace(m.Subject ?? "", @"\s+", " ").Trim();
            var sb = new System.Text.StringBuilder();
            if (cfg.Rezim == Rezim.Test) sb.AppendLine("[TEST] Interna poruka – ne ide pošiljaocu (" + od + ").").AppendLine();
            sb.AppendLine("Mail „" + m.Subject + "“ od " + od + ", " + m.Date.LocalDateTime.ToString("dd.MM.yyyy HH:mm") + ".").AppendLine();
            sb.AppendLine("Tovarni list nije automatski prepoznat. " + (neprepoznati.Count == 1 ? "Prilog " + neprepoznati[0] + " nije mogao da se pročita" : "Prilozi " + string.Join(", ", neprepoznati) + " nisu mogli da se pročitaju") + " – proverite ručno.");
            if (ishod.NisuProcitani.Count + ishod.NisaPouzdanost.Count > 0) sb.AppendLine("Razlog: " + string.Join("; ", ishod.NisuProcitani.Concat(ishod.NisaPouzdanost)) + ".");
            if (ishod.OpisPriloga.Count > 0) sb.AppendLine().AppendLine(Izvestaj.PriloziTekst(new RezultatProvere { OpisPriloga = ishod.OpisPriloga }, false));
            return (naslov, sb.ToString(), primaoci);
        }

        private void PosaljiInternoRucnaProvera(MimeMessage m, Ishod ishod, bool en)
        {
            var (naslov, telo, primaoci) = InternaRucnaProvera(cfg, m, ishod);
            if (primaoci.Count == 0) { log.Upozorenje("    interna poruka „proverite ručno“ nema primaoca (KopijaNa/UpozorenjaNa)."); return; }
            var poruka = Slanje.Nova(cfg, primaoci, null, naslov, telo, odgovorNa: m);
            Zabelezi("interna-rucna", poruka);
            if (dryRun) { log.Info("    [dry-run] interna poruka za " + string.Join(", ", primaoci) + ": " + naslov); Console.WriteLine(telo); return; }
            Posalji(null, poruka);
            log.Info("    interna poruka poslata na " + string.Join(", ", primaoci) + ": " + naslov);
        }

        /// <summary>Režim Test: poređenje kao poseban mail kada za novi mail nema izveštaja (npr. tovarni list sada nije pronađen).</summary>
        private void PosaljiPoredjenje(MimeMessage m, string tekst, string opis)
        {
            if (tekst == null || cfg.Rezim != Rezim.Test) return;
            var od = m.From.Mailboxes.FirstOrDefault()?.Address ?? "";
            var naslov = "[TEST] Poređenje – " + Regex(m.Subject) + " – " + opis;
            var telo = "[TEST] Mail od " + od + ", " + m.Date.LocalDateTime.ToString("dd.MM.yyyy HH:mm") + ": " + opis + "." + Environment.NewLine + Environment.NewLine + tekst;
            var poruka = Slanje.Nova(cfg, new[] { cfg.IzvestajAdresa }, null, naslov, telo, odgovorNa: m);
            poruka.Headers.Replace(Slanje.ZaglavljeVrste, "poredjenje");
            Zabelezi("poredjenje", poruka);
            if (dryRun) { log.Info("    [dry-run] poređenje: " + naslov); Console.WriteLine(telo); return; }
            try { Posalji(null, poruka); log.Info("    poređenje poslato na " + cfg.IzvestajAdresa + ": " + naslov); }
            catch (Exception ex) { log.Greska("    poređenje nije poslato: " + ex.Message); }
        }
    }
}
