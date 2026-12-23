using System;
using System.Collections.Generic;
using System.Configuration;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Saobracaj.Agent.CimProvera
{
    internal enum Rezim
    {
        /// <summary>Svi izveštaji idu samo na IzvestajAdresa (testiranje).</summary>
        Test,
        /// <summary>Dolazni: odgovor pošiljaocu; odlazni: obaveštenje pošiljaocu (sebi).</summary>
        Live,
    }

    /// <summary>
    /// Podešavanja iz App.config (Saobracaj.Agent.CimProvera.exe.config). Prijemna/odlazna adresa i režim se menjaju
    /// samo ovde, bez izmene koda. Tajne su šifrovane DPAPI-jem (komanda --zastiti) ili u promenljivim okruženja.
    /// </summary>
    internal sealed class AgentConfig
    {
        public const string AgentNaziv = "CimProvera";

        // Mail
        public string Nalog;               // sanduče koje agent čita (dolazni = INBOX, odlazni = Sent)
        public string Lozinka;
        public string ImapHost; public int ImapPort; public bool ImapSsl;
        public string SmtpHost; public int SmtpPort; public bool SmtpSsl;
        public string DolazniFolder;
        public string OdlazniFolder;       // prazno = poseban folder "Sent" sa servera
        public bool CitajOdlazne;
        public string PosiljalacIzvestaja; // From izveštaja (ključ From ili PosiljalacIzvestaja; podrazumevano = sanduče)
        public string ReplyTo;             // Reply-To izveštaja (ključ ReplyTo; podrazumevano = From)
        public Rezim Rezim;
        /// <summary>v3.0.5: vrednost ključa Rezim tačno kako piše u config-u (prekidač: samo „Test“ ili „Live“ dozvoljavaju slanje; bez ključa = Test).</summary>
        public string RezimTekst = "Test";
        /// <summary>
        /// v3.0.5: prekidač se proverava pri SVAKOM slanju – agent ponovo čita ključ Rezim iz exe.config (izmena važi odmah, bez restarta).
        /// Null (CimRadionica, testovi) = <see cref="RezimTekst"/>.
        /// </summary>
        public Func<string> RezimSada;
        /// <summary>v3.0.5: Live je dozvoljen samo uz odobren spisak pošiljalaca (adrese ili @domen; ključ OdobreniPosiljaoci).</summary>
        public List<string> OdobreniPosiljaoci = new List<string>();
        /// <summary>v3.0.5: dnevni sažetak na agenti@ – u prvom prolazu posle ovog sata, za prethodni dan (ključ DnevniSazetakSat; -1 = isključen).</summary>
        public int DnevniSazetakSat = 7;
        public string IzvestajAdresa;      // u režimu Test svi izveštaji idu ovde (ključ TestPrimalac ili IzvestajAdresa)
        public List<string> KopijaNa = new List<string>();
        /// <summary>v2.8.4 (10): adrese koje automatski prosleđuju poštu na agenti@ – ne idu u primaoce u Live režimu (ključ ProsledjivanjeNaAgenti).</summary>
        public List<string> ProsledjivanjeNaAgenti = new List<string>();
        public List<string> InterniDomeni = new List<string>();
        /// <summary>
        /// Registar R-L140 (UID 1498 „Dnevni meni“ restorana – 10 s OCR-a): pošiljaoci koji nikad ne šalju saobraćajne dokumente – cela adresa ili domen
        /// (ključ PreskociPosiljaoce, „,“ ili „;“). Mail se preskače pre čitanja priloga: bez OCR-a, događaja, odgovora i upisa.
        /// </summary>
        public List<string> PreskociPosiljaoce = new List<string> { "tajnizacin.rs" };
        public bool OdgovoriNaIspravanDolazni;
        public bool ObavestiIspravanOdlazni;
        public DateTime ImportOd;
        public string UpozorenjaNa;
        /// <summary>v3.8.1 (C2, odluke 2.12. t. 21 i 23.12.): adresa za INTERNO u Live režimu kada KopijaNa nije upisana u config servera.</summary>
        public const string InternoLive = "priprema@kprevoz.co.rs";
        /// <summary>
        /// v3.8.1 (C2): jedini izbor primalaca internih poruka. Test – samo IzvestajAdresa (agenti@); Live – KopijaNa (prazno = <see cref="InternoLive"/>)
        /// i UpozorenjaNa samo kada je posebna adresa (ne sanduče koje agent čita). Nikad adresa van internog domena.
        /// </summary>
        public List<string> PrimaociInterno()
        {
            if (Rezim == Rezim.Test) return new List<string> { IzvestajAdresa };
            var l = KopijaNa.Concat(new[] { UpozorenjaNa }).Where(x => !string.IsNullOrWhiteSpace(x) && JeInterni(x) && !string.Equals(x, Nalog, StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return l.Count > 0 ? l : new List<string> { InternoLive };
        }

        // Putanje
        public string PravilaFolder;
        public string PravilaFajl;
        public string SablonFajl;
        public string StanjeFolder;
        /// <summary>v3.0: keš čitanja (prazno = StanjeFolder\kes); CimRadionica koristi jedan keš za sve radne prostore.</summary>
        public string KesFolder;
        /// <summary>v3.8.1 (N64): radnika OCR-a za strane jednog priloga (2 = glavni tok + pomoćna nit, 1 = redom); ključ OcrRadnika.</summary>
        public int OcrRadnika = 2;
        /// <summary>v3.0 (tačka 5): arhiva sandučeta (.eml po UID-u + indeks.csv); prazno = bez arhive. Podrazumevano „arhiva“ pored exe-a.</summary>
        public string ArhivaFolder;
        /// <summary>v3.1 (tačka 4): folder analiza za pregled (Analiza\YYYY-MM-DD\NNN_vreme_naslov); „-“ = bez analiza. Podrazumevano „Analiza“ pored exe-a.</summary>
        public string AnalizaFolder;
        /// <summary>
        /// v3.1 (tačka 5): čitanje slabo čitljivih strana preko Claude API-ja. Podrazumevano ISKLJUČENO („CitanjeApi“ = „Iskljuceno“).
        /// Ključ samo iz ApiKljuc.dpapi (DPAPI pod nalogom agenta; Instaliraj.ps1 -PostaviApiKljuc) – nikad u config-u u otvorenom tekstu.
        /// </summary>
        public bool CitanjeApi;
        public string ApiKljuc;
        public string ApiModel = "claude-sonnet-5-5";
        /// <summary>Opciono: jeftiniji model samo za određivanje vrste strane (prazno = isti kao ApiModel).</summary>
        public string ApiModelVrsta = "";
        /// <summary>v3.8.0 (A8): opciono drugi model samo za API isečak rubrike (prazno = isti kao ApiModel); merenje i preko CIMPROVERA_API_MODEL_ISECAK.</summary>
        public string ApiModelIsecak = "";
        /// <summary>v3.8.0 (A8, korisnik 22.12.): jači model za isečak koji osnovni model ne pročita sigurno (prazno = isključeno; CIMPROVERA_API_MODEL_ISECAK_JACI).</summary>
        public string ApiModelIsecakJaci = "claude-opus-5-5";
        public int ApiDnevniLimitStrana = 300;
        /// <summary>v3.2: timeout jednog zahteva (s), najveći broj izlaznih tokena po strani, adresa API-ja (testovi: lažni server).</summary>
        public int ApiTimeoutSekundi = 120, ApiMaxTokena = 4096;   // v3.2.1 (tačka 7): odsečen odgovor se odmah ponavlja jednom sa 8 192 (CitanjeApi.MaxTokenaPonovo)
        public string ApiUrl = "";
        /// <summary>v3.2: folder brojača i dnevnika API-ja (prazno = StanjeFolder) i keša odgovora (prazno = StanjeFolder\api_kes). Provera foldera: izlaz\_API i keš korisnika.</summary>
        public string ApiFolder = "", ApiKesFolder = "";
        /// <summary>
        /// v3.3.4 (registar – testovi grešaka koje rešava API na skenu): API samo iz keša odgovora – bez ključa i bez slanja; promašaj keša ne beleži neuspeh
        /// ni brojač. Interno polje (ne čita se iz config-a) – samo za automatske testove.
        /// </summary>
        internal bool ApiSamoKes;
        /// <summary>v3.2.3 (B): koren foldera priloga po poslu (ključ PriloziFolder; „-“ = isključeno).</summary>
        public string PriloziFolder = "";
        public const string PodrazumevaniPriloziFolder = @"\\192.168.1.6\ai\Agent CIM";
        /// <summary>
        /// v3.2 (odluka 24.11., tačka 5): UIC zemlje za koje je kontrolna cifra stanice u r62 (Luhn na 5 cifara) potvrđena na podacima
        /// (ključ LuhnZemlje; podrazumevano 72 Srbija). Za ostale se API r62 prihvata samo kad se cifre poklapaju sa OCR-om.
        /// </summary>
        public List<string> LuhnZemlje = new List<string> { "72" };
        /// <summary>Cene po milionu tokena (USD) za procenu troška u dnevnom sažetku.</summary>
        public double ApiCenaUlaz = 2.0, ApiCenaIzlaz = 10.0;
        public string LogFolder;
        public int LogDana;

        // Lokalno čitanje (bez spoljnih servisa i ključeva)
        public string TessdataFolder;
        public string OcrJezici;
        /// <summary>Jezici za drugo čitanje strane kada obrazac pokazuje zemlju (hun, ita, ron, bul, slv, hrv).</summary>
        public string OcrDodatniJezici;
        public double OcrMinPouzdanostReci;
        public double PragPouzdanosti;
        public int MaxPokusaja;
        public int MaxPrilogMB;

        // Obrasci (šabloni) i pragovi poravnanja / mastila
        public string ObrasciFolder;
        public Citanje.PragoviPoravnanja PragPoravnanja = new Citanje.PragoviPoravnanja();
        /// <summary>Mastilo (udeo površine) u rubrici iznad kog rubrika bez pročitanog teksta nije prazna nego nečitljiva.</summary>
        public double PragMastila;
        /// <summary>Gustina mastila u kvadratiću iznad koje je polje označeno (X).</summary>
        public double PragOznake;
        /// <summary>Gustina mastila u kvadratiću ispod koje je polje prazno; između = nesigurno.</summary>
        public double PragPraznogPolja;
        /// <summary>U režimu Test: JSON sa pročitanim rubrikama i slika okvira za svaki list (prazno = ne čuva se).</summary>
        public string RezultatiFolder;
        /// <summary>Kratka potvrda pošiljaocu kada je dolazni CIM ispravan („tovarni list je ispravan“).</summary>
        public bool PotvrdaIspravnogDolaznog;
        /// <summary>Potpis u mailu sa izveštajem: ime (prazno = potpis počinje odeljenjem), telefon, odeljenje, e-mail.</summary>
        public string PotpisIme, PotpisTelefon, PotpisOdeljenje, PotpisEmail;

        // v2.9.0: upis u privremene tabele planiranje.tmp* (posle provere; greška ne menja proveru ni izveštaj)
        /// <summary>Upis poslova i teretnica u bazu (podrazumevano isključeno; na serveru true).</summary>
        public bool UpisUBazu;
        /// <summary>v3.0.3 (3.5, OP_919): izvor upisa u planiranje.tmp* – „Agent“ (podrazumevano) ili „Alat“ (CimRadionica).</summary>
        public string IzvorUpisa = "Agent";
        /// <summary>v3.3.9 (A, N1–N6): najava voza otvara / menja posao „iz najave – mail“ (podrazumevano uključeno; isključiti sa PosaoIzNajave = false).</summary>
        public bool PosaoIzNajave = true;
        /// <summary>v3.3.11 (A5/A8): nedeljni plan šatla otvara / menja poslove iz najave po vozu – PODRAZUMEVANO ISKLJUČENO (uključuje korisnik: PosaoIzPlana = true;
        /// za probu na laptopu i CIMPROVERA_POSAO_IZ_PLANA=1). Isključeno: plan ide u INTERNO „proveriti ručno“.</summary>
        public bool PosaoIzPlana;
        /// <summary>Konekcija za upis: samo Konekcija.dpapi (DPAPI pod servisnim nalogom) ili CIMPROVERA_KONEKCIJA (ručni test).</summary>
        public string Konekcija;

        public string Bazni => AppDomain.CurrentDomain.BaseDirectory;

        public static AgentConfig Ucitaj()
        {
            var cfg = Ucitaj(ConfigurationManager.AppSettings);
            // v3.0.5: prekidač – pri svakom slanju ključ Rezim se čita ponovo iz exe.config na disku
            cfg.RezimSada = () => { ConfigurationManager.RefreshSection("appSettings"); return ConfigurationManager.AppSettings["Rezim"]; };
            return cfg;
        }

        /// <summary>
        /// Podešavanja iz appSettings. Adrese nisu u kodu: CitajSanduce (ili Nalog) = sanduče koje se čita i nalog za IMAP/SMTP,
        /// From (ili PosiljalacIzvestaja), ReplyTo, TestPrimalac (ili IzvestajAdresa); prazno = isto kao sanduče.
        /// </summary>
        internal static AgentConfig Ucitaj(System.Collections.Specialized.NameValueCollection a)
        {
            string S(string k, string d) => string.IsNullOrWhiteSpace(a[k]) ? d : a[k].Trim();
            int I(string k, int d) => int.TryParse(a[k], NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : d;
            bool B(string k, bool d) => string.IsNullOrWhiteSpace(a[k]) ? d : string.Equals(a[k].Trim(), "true", StringComparison.OrdinalIgnoreCase);
            double D(string k, double d) => double.TryParse(a[k], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : d;
            List<string> L(string k, string d) => S(k, d).Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x.Length > 0).ToList();

            var cfg = new AgentConfig
            {
                Nalog = S("CitajSanduce", S("Nalog", "")),
                ImapHost = S("ImapHost", "mail.kprevoz.co.rs"),
                ImapPort = I("ImapPort", 993),
                ImapSsl = B("ImapSsl", true),
                SmtpHost = S("SmtpHost", "mail.kprevoz.co.rs"),
                SmtpPort = I("SmtpPort", 465),
                SmtpSsl = B("SmtpSsl", true),
                DolazniFolder = S("DolazniFolder", "INBOX"),
                OdlazniFolder = S("OdlazniFolder", ""),
                CitajOdlazne = B("CitajOdlazne", true),
                Rezim = string.Equals(S("Rezim", "Test"), "Live", StringComparison.OrdinalIgnoreCase) ? Rezim.Live : Rezim.Test,
                RezimTekst = a["Rezim"] == null ? "Test" : a["Rezim"].Trim(),   // ključa nema = podrazumevano Test; prazna vrednost = prekidač ne pušta
                OdobreniPosiljaoci = L("OdobreniPosiljaoci", ""),
                DnevniSazetakSat = I("DnevniSazetakSat", 7),
                InterniDomeni = L("InterniDomeni", "kprevoz.co.rs"),
                PreskociPosiljaoce = L("PreskociPosiljaoce", "tajnizacin.rs"),
                KopijaNa = L("KopijaNa", ""),
                ProsledjivanjeNaAgenti = L("ProsledjivanjeNaAgenti", ""),
                OdgovoriNaIspravanDolazni = B("OdgovoriNaIspravanDolazni", true),
                ObavestiIspravanOdlazni = B("ObavestiIspravanOdlazni", false),
                ImportOd = DateTime.ParseExact(S("ImportOd", DateTime.Today.ToString("yyyy-MM-dd")), "yyyy-MM-dd", CultureInfo.InvariantCulture),

                PravilaFolder = S("PravilaFolder", "pravila"),
                PravilaFajl = S("PravilaFajl", "cim_validation_rules.json"),
                SablonFajl = S("SablonFajl", @"sablon\cim_sablon.json"),
                StanjeFolder = S("StanjeFolder", "stanje"),
                LogFolder = S("LogFolder", "logs"),
                LogDana = I("LogDana", 90),

                TessdataFolder = S("TessdataFolder", "tessdata"),
                OcrJezici = S("OcrJezici", "eng+deu+fra+srp_latn+srp"),
                OcrDodatniJezici = S("OcrDodatniJezici", "hun+ita+ron+bul+slv+hrv"),
                OcrMinPouzdanostReci = double.TryParse(a["OcrMinPouzdanostReci"], NumberStyles.Float, CultureInfo.InvariantCulture, out var mp) ? mp : 0.3,
                PragPouzdanosti = double.TryParse(a["PragPouzdanosti"], NumberStyles.Float, CultureInfo.InvariantCulture, out var prag) ? prag : 0.6,
                MaxPokusaja = I("MaxPokusaja", 3),
                OcrRadnika = I("OcrRadnika", 2),
                MaxPrilogMB = I("MaxPrilogMB", 30),

                ObrasciFolder = S("ObrasciFolder", @"sablon\obrasci"),
                PragMastila = D("PragMastila", 0.004),
                PragOznake = D("PragOznake", 0.15),
                PragPraznogPolja = D("PragPraznogPolja", 0.05),
                RezultatiFolder = S("RezultatiFolder", @"testovi\rezultati"),
                PotvrdaIspravnogDolaznog = B("PotvrdaIspravnogDolaznog", false),
                PotpisIme = S("PotpisIme", ""),
                PotpisTelefon = S("PotpisTelefon", ""),
                PotpisOdeljenje = S("PotpisOdeljenje", "Priprema saobraćaja"),
                PotpisEmail = S("PotpisEmail", "priprema@kprevoz.co.rs"),
            };
            // v3.8.1 (C2): config servera ima prazan KopijaNa – u Live režimu INTERNO i puna kopija izveštaja idu na priprema@
            if (cfg.Rezim == Rezim.Live && cfg.KopijaNa.Count == 0) cfg.KopijaNa.Add(InternoLive);
            cfg.PragPoravnanja = new Citanje.PragoviPoravnanja
            {
                MinSidara = I("MinSidara", 12),
                MinPoTrecini = I("MinSidaraPoTrecini", 2),
                MaxOdstupanje = D("MaxOdstupanjePoravnanja", 0.006),
                MinUdeoTeksta = D("MinUdeoTekstualnihSidara", 0.8),
            };
            cfg.ObrasciFolder = Apsolutna(cfg.ObrasciFolder);
            if (cfg.RezultatiFolder.Length > 0) cfg.RezultatiFolder = Apsolutna(cfg.RezultatiFolder);
            cfg.PosiljalacIzvestaja = S("From", S("PosiljalacIzvestaja", cfg.Nalog));
            cfg.ReplyTo = S("ReplyTo", cfg.PosiljalacIzvestaja);
            cfg.IzvestajAdresa = S("TestPrimalac", S("IzvestajAdresa", cfg.Nalog));
            cfg.UpozorenjaNa = S("UpozorenjaNa", cfg.IzvestajAdresa);

            cfg.PravilaFolder = Apsolutna(cfg.PravilaFolder);
            cfg.SablonFajl = Apsolutna(cfg.SablonFajl);
            cfg.TessdataFolder = Apsolutna(cfg.TessdataFolder);
            cfg.StanjeFolder = Apsolutna(cfg.StanjeFolder);
            var arh = S("ArhivaFolder", "arhiva");
            cfg.ArhivaFolder = arh == "-" ? "" : Apsolutna(arh);
            var an = S("AnalizaFolder", "Analiza");
            cfg.AnalizaFolder = an == "-" ? "" : Apsolutna(an);
            // v3.1 (tačka 5): API za čitanje – samo „Ukljuceno“ uključuje; sve ostalo (i bez ključa) je isključeno
            cfg.CitanjeApi = string.Equals(S("CitanjeApi", "Iskljuceno"), "Ukljuceno", StringComparison.OrdinalIgnoreCase);
            cfg.ApiKljuc = cfg.CitanjeApi ? ApiKljucIzFajla() ?? Tajna("ApiKljuc", "CIMPROVERA_API_KLJUC") : null;
            cfg.ApiModel = S("ApiModel", cfg.ApiModel);
            cfg.ApiModelVrsta = S("ApiModelVrsta", "");
            cfg.ApiModelIsecak = S("ApiModelIsecak", Environment.GetEnvironmentVariable("CIMPROVERA_API_MODEL_ISECAK") ?? "");
            cfg.ApiModelIsecakJaci = S("ApiModelIsecakJaci", Environment.GetEnvironmentVariable("CIMPROVERA_API_MODEL_ISECAK_JACI") ?? cfg.ApiModelIsecakJaci);
            cfg.ApiDnevniLimitStrana = int.TryParse(S("ApiDnevniLimitStrana", "300"), out var lim) && lim >= 0 ? lim : 300;
            cfg.ApiTimeoutSekundi = Math.Max(10, I("ApiTimeoutSekundi", 120));
            cfg.ApiMaxTokena = Math.Max(256, I("ApiMaxTokena", 4096));
            cfg.ApiUrl = S("ApiUrl", "");
            cfg.LuhnZemlje = L("LuhnZemlje", "72");
            cfg.ApiCenaUlaz = double.TryParse(S("ApiCenaUlaz", "2"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var cu) ? cu : 2;
            cfg.ApiCenaIzlaz = double.TryParse(S("ApiCenaIzlaz", "10"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var ci) ? ci : 10;
            cfg.LogFolder = Apsolutna(cfg.LogFolder);

            cfg.Lozinka = Tajna("Lozinka", "CIMPROVERA_LOZINKA");
            cfg.UpisUBazu = B("UpisUBazu", false);
            cfg.IzvorUpisa = Baza.UpisUBazu.NormIzvor(S("IzvorUpisa", "Agent"));
            cfg.PosaoIzNajave = B("PosaoIzNajave", true);
            cfg.PosaoIzPlana = B("PosaoIzPlana", false) || Environment.GetEnvironmentVariable("CIMPROVERA_POSAO_IZ_PLANA") == "1";
            // v3.2.3 (B): prilozi po poslu – podrazumevano share na serveru; „-“ = isključeno. Provera i alat uvek zadaju svoj folder (RadniProstor.Konfiguracija).
            var pf = S("PriloziFolder", PodrazumevaniPriloziFolder);
            cfg.PriloziFolder = pf == "-" ? "" : pf;
            cfg.Konekcija = KonekcijaIz(Tajna("Konekcija", "CIMPROVERA_KONEKCIJA"), S("Konekcija", ""));
            // v3.3.11 (K1, T): pragovi sigurnosti i liste reči iz konfiguracije (podrazumevano odluke korisnika 12.12.)
            Pravila.PragoviSigurnosti.Ucitaj(a);
            return cfg;
        }

        /// <summary>
        /// Konekcija za upis samo iz Konekcija.dpapi (DPAPI pod servisnim nalogom, Instaliraj.ps1) ili promenljive CIMPROVERA_KONEKCIJA
        /// (ručni test). Connection string u otvorenom tekstu (ključ „Konekcija“) se ne koristi – null, upozorenje bez sadržaja konekcije.
        /// </summary>
        internal static string KonekcijaIz(string tajna, string otvoreno)
        {
            if (!string.IsNullOrWhiteSpace(otvoreno)) OtvorenaKonekcija = true;
            return string.IsNullOrWhiteSpace(tajna) ? null : tajna.Trim();
        }

        /// <summary>U config-u je connection string u otvorenom tekstu (ključ „Konekcija“) – ne koristi se.</summary>
        public static bool OtvorenaKonekcija;

        /// <summary>Relativna putanja se računa od foldera exe-a.</summary>
        public static string Apsolutna(string p) =>
            Path.IsPathRooted(p) ? p : Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, p));

        /// <summary>Registar R-L140: pošiljalac (adresa ili domen) je na listi PreskociPosiljaoce.</summary>
        public bool PreskociPosiljaoca(string adresa)
        {
            if (string.IsNullOrEmpty(adresa) || PreskociPosiljaoce == null) return false;
            var a = adresa.Trim();
            var domen = a.Contains("@") ? a.Substring(a.LastIndexOf('@') + 1) : a;
            return PreskociPosiljaoce.Any(x => string.Equals(x.Trim(), a, StringComparison.OrdinalIgnoreCase) || string.Equals(x.Trim().TrimStart('@'), domen, StringComparison.OrdinalIgnoreCase)
                                               || domen.EndsWith("." + x.Trim().TrimStart('@'), StringComparison.OrdinalIgnoreCase));
        }

        public bool JeInterni(string adresa)
        {
            if (string.IsNullOrEmpty(adresa)) return false;
            var at = adresa.LastIndexOf('@');
            var domen = at >= 0 ? adresa.Substring(at + 1) : adresa;
            return InterniDomeni.Any(d => string.Equals(d, domen.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Tajna iz appSettings "&lt;kljuc&gt;.dpapi" (šifrovano pod nalogom koji pokreće agent) ili iz promenljive okruženja.
        /// Vrednost u otvorenom tekstu u config-u se ne čita.
        /// </summary>
        public static string Tajna(string kljuc, string promenljiva)
        {
            var sifrovano = ConfigurationManager.AppSettings[kljuc + ".dpapi"];
            var izOkruzenja = Environment.GetEnvironmentVariable(promenljiva);
            if (!string.IsNullOrWhiteSpace(sifrovano))
            {
                try
                {
                    var bytes = ProtectedData.Unprotect(Convert.FromBase64String(sifrovano.Trim()), Entropija, Opseg);
                    return Encoding.UTF8.GetString(bytes);
                }
                catch (CryptographicException)
                {
                    // Šifrovano pod drugim nalogom, ili je servisnom nalogu u međuvremenu postavljena nova lozinka
                    // (Instaliraj.ps1) pa stari DPAPI ključ više ne važi: vrednost se tretira kao nepodešena.
                    NedesifrovaneTajne.Add(kljuc);
                }
            }
            return izOkruzenja;
        }

        /// <summary>v3.1 (tačka 5): ApiKljuc.dpapi pored exe-a (DPAPI pod nalogom agenta; pravi ga agent iz api_kljuc.zahtev – Instaliraj.ps1 -PostaviApiKljuc).</summary>
        public static string ApiKljucFajl => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ApiKljuc.dpapi");

        /// <summary>
        /// v3.2 (tačka 0.2): ključ korisnika na laptopu – %LOCALAPPDATA%\Saobracaj\CimProvera\ApiKljuc.dpapi (pored Konekcija.dpapi),
        /// DPAPI za trenutnog korisnika; pravi ga komanda --postavi-api-kljuc.
        /// </summary>
        public static string ApiKljucKorisnika => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Saobracaj", "CimProvera", "ApiKljuc.dpapi");

        /// <summary>Ključ iz ApiKljuc.dpapi pored exe-a (server), pa iz profila korisnika (laptop). null = nema ili ne može da se dešifruje pod ovim nalogom.</summary>
        internal static string ApiKljucIzFajla()
        {
            foreach (var f in new[] { ApiKljucFajl, ApiKljucKorisnika })
                try { if (File.Exists(f)) { var k = Desifruj(File.ReadAllText(f).Trim()); if (!string.IsNullOrEmpty(k)) return k; } } catch { }
            return null;
        }

        /// <summary>v3.2 (tačka 0.2): ključ → DPAPI (trenutni korisnik) u zadati fajl. Ključ se ne vraća i ne ispisuje.</summary>
        internal static void SacuvajApiKljuc(string kljuc, string fajl)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(fajl));
            File.WriteAllText(fajl, Zastiti(kljuc.Trim()), new UTF8Encoding(false));
        }

        /// <summary>
        /// v3.1 (tačka 5): jednokratni zahtev „api_kljuc.zahtev“ (Instaliraj.ps1 -PostaviApiKljuc; fajl čitaju samo administratori i servisni nalog) –
        /// agent ga, pokrenut pod servisnim nalogom, šifruje DPAPI-jem u ApiKljuc.dpapi i odmah briše. Ključ se nikad ne upisuje u log.
        /// Vraća opis ishoda (bez ključa) ili null kada zahteva nema.
        /// </summary>
        public static string PreuzmiZahtevApiKljuca(string stanjeFolder)
        {
            var kandidati = new[] { Path.Combine(Path.GetDirectoryName(stanjeFolder.TrimEnd('\\', '/')) ?? stanjeFolder, "api_kljuc.zahtev"), Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "api_kljuc.zahtev") };
            var f = kandidati.FirstOrDefault(File.Exists);
            if (f == null) return null;
            try
            {
                var k = File.ReadAllText(f).Trim();
                if (k.Length < 20) return "api_kljuc.zahtev je prazan ili prekratak – ključ nije upisan";
                File.WriteAllText(ApiKljucFajl, Zastiti(k), new UTF8Encoding(false));
                k = null;
                return "API ključ šifrovan (DPAPI, nalog " + Environment.UserName + ") u " + ApiKljucFajl;
            }
            finally { try { File.Delete(f); } catch { } }
        }

        /// <summary>Tajne iz config-a koje postoje, ali ne mogu da se dešifruju pod trenutnim nalogom.</summary>
        public static readonly List<string> NedesifrovaneTajne = new List<string>();

        /// <summary>DPAPI vrednost (base64, iz --zastiti) → tekst; null ako ne može da se dešifruje pod trenutnim nalogom.</summary>
        public static string Desifruj(string base64)
        {
            if (string.IsNullOrWhiteSpace(base64)) return null;
            try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(base64.Trim()), Entropija, Opseg)); }
            catch (CryptographicException) { return null; }
            catch (FormatException) { return null; }
        }

        public static string Zastiti(string vrednost) =>
            Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(vrednost), Entropija, Opseg));

        private static readonly byte[] Entropija = Encoding.UTF8.GetBytes("Saobracaj.Agent.CimProvera");

        private static DataProtectionScope Opseg =>
            string.Equals(ConfigurationManager.AppSettings["DpapiOpseg"], "LocalMachine", StringComparison.OrdinalIgnoreCase)
                ? DataProtectionScope.LocalMachine : DataProtectionScope.CurrentUser;
    }
}
