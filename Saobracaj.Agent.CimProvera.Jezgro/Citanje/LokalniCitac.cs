using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Agent.CimProvera.Pravila;
using Saobracaj.Agent.CimProvera.Prilozi;
using Saobracaj.Common.Text;

namespace Saobracaj.Agent.CimProvera.Citanje
{
    /// <summary>Greška čitanja koja se ne ponavlja automatski (prilog ide na ručnu proveru).</summary>
    internal sealed class TrajnaGreskaCitanja : Exception
    {
        public TrajnaGreskaCitanja(string poruka, Exception inner = null) : base(poruka, inner) { }
    }

    /// <summary>Privremena greška (npr. fajl zauzet): mail se obrađuje ponovo u sledećem pokretanju.</summary>
    internal sealed class PrivremenaGreskaCitanja : Exception
    {
        public PrivremenaGreskaCitanja(string poruka, Exception inner = null) : base(poruka, inner) { }
    }

    internal interface ICitacDokumenata
    {
        RezultatPriloga Procitaj(Prilog p);
    }

    /// <summary>
    /// Lokalno čitanje priloga, bez spoljnih servisa i ključeva (isti princip kao TelegramiImport):
    /// PDF sa tekstom → PdfPig; sken i fotografija → Tesseract OCR na serveru. Svaka strana se klasifikuje po ključnim
    /// rečima; CIM/CUV strane se mapiraju na rubrike po rasporedu CIT obrasca (sablon\cim_sablon.json).
    /// </summary>
    internal sealed class LokalniCitac : ICitacDokumenata, IDisposable
    {
        /// <summary>Menja se kada se promeni logika čitanja – stari keš se tada ne koristi.</summary>
        /// <summary>v3.3.4 (E1, E2): sken tovarnog lista uvek ide na API, a kod neslaganja sa OCR-om važi API (posle provere). Testovi bez API-ja ne zavise od ovoga.</summary>
        public static bool ApiPrvoNaSkenu = true;

        public const string VerzijaCitaca = "L100";   // v3.8.5 (L100: B9 „Wagenliste für Güterzüge“, broj kola uz oznaku P, RID spisak); v3.8.4 (L98: RID sa spiska kola iz PDF-a; L95: „Br. Gew. / Nett. Gew.“ (VTG spisak, 7284); L94: C5 CIT 13/24, C8 fotografije; L93: K16, K18 mase po kolima; L92: A2 obrazac za OM, B SDS, K14, K15, K17); v3.8.3 (L91: B6 slike potpisa, B14 GIF; L90: B4 CIT 23 po imenu fajla i kolima); v3.8.2 (L89: konačna pravila klasa strana B5; L87: B2/B3/B4 dva saglasna čitanja i lažni X r23, B5 klase strana; L86: B11 strana od traka slike, B12/B14 spisak); v3.8.1 (L85: R-L661 isečak koji je samo početak teksta; L84: N61 „Wagenliste“ neto/tara, N66 dopuna samo sa sigurnog primerka, A7 r62 dva modela); v3.8.0 (L83: puna r62 prvog primerka se ne menja nepotpunim tekstom primerka – R-L649; L82: A8 za r62 jači model odlučuje samo punom r62 ili potvrdom – R-L648; L81: A8 isečak koji sonnet ne pročita sigurno čita i opus, bolji se prihvata – odluka korisnika 22.12.; L80: B4 T1/carinska strana posle 2 pune – brzo čitanje, R-L646; L79: A8 r62 od 0,30 uz invarijantu i drugo čitanje, nečitljivo i za čoveka; A6 tarifna oznaka T1 sa API-ja; B4 ključ lista po kolima; L78: A8 rub isečka 3 %). v3.7.0 (L77: A3 ne važi za carinsku/T1 stranu – Holcim_opet; L76: prateća strana skena čija prva strana nije list/spisak/CIT 7/najava – brzo čitanje, A3 / R-L622); v3.6.0 (L75: odobrenje po CIM čl. 6 § 6 nije „nepročitana strana koja liči na obrazac“ – R-L609; L74: kopija spiska po kolima nikad za stranu sa natpisom obrasca lista, kopija lista posle punog OCR-a samo u skenu sa 5+ strana – code-review; L73: označeno polje PDF obrasca u kućici CIM/CUV važi i bez izgleda polja na slici – A9, R-L601; L72: kopija lista iz tekstualnog priloga istog maila bez punog OCR-a i API-ja – A10; API isečak rubrike r62/r4/r7/r23 – A8; L71: spisak „Relevé des wagons / Опис на вагоните“ – N38; Frachtbrief bez kola sa platiocem i r62 je list, ne spisak – N39); v3.5.0 (L70: izvozni prateći dokument EU sa „Rechnung“ nije faktura, approval = dozvola – R-L574; L69: klasifikator – K200 po imenu, plan week, API ≥ 0,95, usklađivanje po dokumentu čitača, CMR – R-L573; L68: rubrika bez invarijante – API važi samo uz prag API-ja na skenu, R-L570; L67: saglasnost/consent = dozvola – R-L566; L66: sigurno ne-list strana i mala slika bez teksta nisu „sken niske pouzdanosti“ – R-L563; L65: OCR primerak se poredi i sa OCR otiskom lista pre API-ja – R-L561; L64: strana sa znacima samo dokumenata koji nisu list je sigurno „nije list“, izjava proizvođača = sertifikat – D3.1/M8; L63: masa spiska „21,80“ je nejasna, ne 21 kg – D3.5 / R-L557; L62: jedinstveni klasifikator strane – klasa, ocena i razlozi u rezultatu priloga; sigurna klasa sa naslovom u zaglavlju skida ručnu proveru „liči na obrazac“ – D3.1); v3.4.0 (L61: OCR spisak nepotpun prema broju kola iz imena fajla, broj kola „wagonów/Waggons/vagónov“ – A8 / R-L521; keš OCR-a po hešu slike – N23; L60: ime „MRN“ / T1 ne čini carinski obrazac pre ranijih pravila – R-L506; sam MRN samo uz brojeve kola – R-L507; L59: carinski obrazac (MRN, VDD, EX-A, tranzitna deklaracija, EUR.1) bez masa po kolima nije spisak kola – P2, UID 3882); v3.3.14 (L58: KOL-65 / K-200 kolona „Dokument“ nije NHM – C3, R-L446; L57: tekst ugovora nije tovarni list – A1, UID 3760); v3.3.13 (L55: Excel – list bez ijednog natpisa (samo brojevi kola) se ne sabira sa listom CIT 23 / Spisak kola istog fajla, B1 / UID 3645); v3.3.11 (L54: KOL-65 zemlja samo poznata šifra države (code-review); L53: CIT 23 sken u kg – mase u sledecem redu i bez razmaka za hiljade, R-L415; L52: isti list u dva obrasca – OCR šum ispred r62 nije deo identifikacije, R-L414; L51: Excel spisak sa kolonom „NHM“ – „Kod“ stanice nije NHM (GG060/061, VRNP 1274), KOL-65 izvozna/uvozna stanica (V12), FS distinta (V4), RID poslednjeg tereta praznih cisterni (#138); L50: CIT 23 u kg sa razmakom za hiljade i red zbira TOTAL WEIGHT – V10; spisak CIT 23 GTM / GLV-TC nije K501, serija K501 samo UIC oznaka – V12; L49: najava voza – bugarski natpisi srpsko-bugarskog formulara, predaja „Voz će biti primljen dana“, X2); v3.3.10 (L48: OpenDocument .odt se čita – content.xml → Word → PDF, S6); v3.3.9 (L47: opšta tabela kola preuzima NHM/RID/seriju ranije pročitanih istih kola – R-L382; L46: TabelaKola – tara u tonama samo uz red zbira i kao jedina vrednost reda, V14 / R-L377 / R-L378 / R-L381; keš priloga ima verziju u ključu); v3.3.8 (L45: ime fajla „Instrukcie“ ne čini uputstvo od obrasca CIM/CUV – R-L364; L44: instrukcija za CIM po imenu fajla – i „CIM instukció“ / „utasítás“ – je uputstvo, ne tovarni list – W1); v3.3.7 (L43: isti CUV u dva šablona u istom PDF-u je jedan list – K14; L42: „neto:1309.300,00“ je smislen token – K11; L41: strana fajla T1/T2/TAD/MRN/EAD nije spisak kola – V3; tara iz r18/r21 – K26); v3.3.6 (L40: oznaka obrasca „CIT 23“ nije broj kola, spisak drugog voza uz CUV jednih kola, CIT_23.xls i format ćelije sa doslovnim ciframa – broj kola); v3.3.5 (L39: natpis polja „(nazwa, …“ u r1/r4 nije naziv; L38: primerak prepoznat pre API-ja se ne šalje na API, slabe rubrike sa primerka, primerak po r8 + r25, r13/r57/r58a nisu „tuđa rubrika“, prioritetne rubrike – API ≥ 0,75); v3.3.4 (L37: API vrednost koja je OCR tekst druge rubrike ne zamenjuje OCR, r8 iz API-ja nije adresa; L36: API r7 koja je spisak priloga se ne prihvata; L35: pečat se ne traži van okvira r58a, r8 iz API-ja kada OCR r8 nema cifara; L34: API prvo na skenu lista i API ima prednost kod neslaganja, tabela kola – broj bez kontrolne cifre, kg/t, kolone koda; L33: oznaka KP iz primerka lista; L32): maska boje strane (plavi/ljubičasti otisak pečata u r58a), besmislen OCR rubrike ustupa API-ju, CIT 23 sa skena (kolone po zaglavlju, red zbira, NHM iz zaglavlja). L31 v3.3.2: teretnica stranog prevoznika (HŽ) je spisak, dva lista u PDF-u po masama r25 / primerci istog lista po sadržaju, brza carinska strana. L30 v3.3.0: tekst PDF-a ima prednost nad OCR-om, poljski spisak (Wykaz wagonów), strana sa kolima i masama je spisak, K501 (domaći list), RTF. L29 v3.2: listovi CIM kompleta (veliki broj lista + ista r62 = isti list), čitanje preko API-ja. L28 v3.1: obrazac CIM ima prednost nad pomenom spiska/fakture (40+ natpisa), strana sa više brojeva kola je spisak (ne CUV po imenu fajla), donji red r62 iz r29, Excel samo vidljivi listovi i redovi. L27 v3.0.4: pečat prevoznika u r58a (tri stanja i znak). L26 v3.0.3: kućica CIM/CUV – širi prozor kvadrata, „nesigurno“ bez okvira uz mastilo u okolini i uz ivicu strane. L25 v3.0.2: kućice sa X (nacrtan kvadrat uz šablon, X u kvadratu), mase po kolima (zaglavlje i ponovljena kolona spiska). L24 v3.0.1: mera čitljivosti polja (pokrivenost rečima), mastilo r58a, zemlje u svim oblicima. L23 v3.0 (e): opšti OCR kućice bez potvrde isečka ne dobija 0,85; pouzdanost delova r62. L22 v3.0 (0a.5): keš čuva reči i natpise po rubrikama; L21 v2.9.2: prelivanje r57, ponovni OCR r57/r58a, klasifikacija (Wagenliste, mreža obrasca); L20 v2.8.4: ciljani OCR – kućica van strane se preskače (ranije „Out of memory.“), L19: nastavak spiska kola CIT 23, orijentacija skena
        /// <summary>Menja se kada se promeni čitanje teksta strana (PDF tekst, OCR, slika strane) – tada se OCR ponavlja.</summary>
        public const string VerzijaTeksta = "L20";   // v3.7.0: A3 ne menja verziju teksta (u kešu je pun OCR, bolji od brzog čitanja; svež OCR gubi T1 tarifu u Holcim_opet – R-L628, otvoreno). v3.3.0: vidljiv tekst PDF-a ima prednost nad OCR-om, tekst sa svih strana (OCR do 60. strane). L19 v3.2: proba 180° za svaku nepouzdanu stranu (naopako skenirana strana). L18 v2.8.4: orijentacija skena ispod 0,75 (OSD + proba 90°/270°), crno-beli sken, FreeText anotacije

        private readonly AgentConfig cfg;
        private readonly Log log;
        private readonly CimSablon sablon;
        private readonly PraviloKp kp;
        private readonly Ocr ocr;
        private readonly string kesFolder;

        public int BrojOcrStrana { get; private set; }

        public LokalniCitac(AgentConfig cfg, Log log, PraviloKp kp)
        {
            this.cfg = cfg; this.log = log; this.kp = kp;
            sablon = CimSablon.Ucitaj(cfg.SablonFajl, cfg.ObrasciFolder, cfg.PragPoravnanja);
            if (Ocr.Dostupan(cfg.TessdataFolder, cfg.OcrJezici, out var razlog)) ocr = new Ocr(cfg.TessdataFolder, cfg.OcrJezici, cfg.OcrMinPouzdanostReci, cfg.OcrDodatniJezici);
            else log?.Upozorenje("OCR nije dostupan (" + razlog + ") – skenovi i fotografije se ne čitaju.");
            // v3.0: CimRadionica deli jedan keš za sve radne prostore (KesFolder); agent – stanje\kes kao ranije
            kesFolder = string.IsNullOrEmpty(cfg.KesFolder) ? Path.Combine(cfg.StanjeFolder, "kes") : cfg.KesFolder;
            // v3.4.0 (A10/N23, UID 3853): keš OCR-a po hešu slike strane – isti sken u drugom PDF-u (drugo ime fajla) se ne čita ponovo
            if (ocr != null) ocr.KesFolder = Path.Combine(kesFolder, "ocr");
            PdfStrane.OcrRadnika = cfg.OcrRadnika;
            // v3.2 (tačka 0a/3): čitanje slabo čitljivih strana preko Claude API-ja – samo kad je uključeno (CitanjeApi) i ključ učitan
            if (cfg.CitanjeApi && (cfg.ApiSamoKes || !string.IsNullOrEmpty(cfg.ApiKljuc)))
            {
                try { Api = new CitanjeApi(cfg, log, cfg.ApiSamoKes ? null : ApiKlijentHttp.Iz(cfg)); }
                catch (Exception ex) { log?.Upozorenje("API klijent nije napravljen (" + ex.GetType().Name + ") – lokalni OCR."); }
                if (!string.IsNullOrEmpty(cfg.Konekcija)) StanicaPostoji = StanicaIzBaze(cfg.Konekcija);
                if (!string.IsNullOrEmpty(cfg.Konekcija)) SadrziStanicu = NazivStaniceIzBaze(cfg.Konekcija);
            }
        }

        /// <summary>v3.2: čitanje preko Claude API-ja (null = isključeno).</summary>
        public CitanjeApi Api;

        /// <summary>
        /// v3.2 (odluka 24.11., tačka 3): šifra stanice (zemlja + stanica, cifre) postoji u planiranje.OP_Stanice – potvrda r62 iz API-ja.
        /// Agent i provera online: šifarnik iz baze (učitava se jednom, samo kad zatreba); provera offline: lokalna kopija. null = nema šifarnika.
        /// </summary>
        public Func<string, bool> StanicaPostoji;

        private Func<string, bool> NazivStaniceIzBaze(string konekcija)
        {
            var pk = new Baza.UcitavanjeSaPonovom<Baza.Poklapanje>(() => { using (var c = Baza.UpisUBazu.Otvori(konekcija)) return new Baza.Poklapanje(Baza.Sifarnici.Ucitaj(c, log)); }, TimeSpan.FromSeconds(60));
            return t =>
            {
                try { return (t ?? "").Split('\n').Select(x => x.Trim()).Where(x => x.Count(char.IsLetter) >= 3).Any(x => pk.Value.Stanica(x)?.Id > 0); }
                catch (Exception ex) { log?.Upozorenje("  šifarnik stanica nije učitan (" + ex.GetType().Name + ")"); return !OpisPuta(t); }
            };
        }

        private Func<string, bool> StanicaIzBaze(string konekcija)
        {
            // v3.3.11 (R-L397): greška učitavanja se ne pamti (Lazy je pamtio prvi SqlException za ceo proces) – ponovni pokušaj posle 60 s
            var pk = new Baza.UcitavanjeSaPonovom<Baza.Poklapanje>(() => { using (var c = Baza.UpisUBazu.Otvori(konekcija)) return new Baza.Poklapanje(Baza.Sifarnici.Ucitaj(c, log)); }, TimeSpan.FromSeconds(60));
            return kod => { try { return pk.Value.StaniceSaKodom(kod).Count > 0; } catch (Exception ex) { log?.Upozorenje("  šifarnik stanica nije učitan (" + ex.GetType().Name + ")"); return false; } };
        }

        /// <summary>
        /// v3.0: upis u keš preko privremenog fajla i premeštanja – više radnika CimRadionice (pred-čitanje) može istovremeno da pročita
        /// isti prilog; drugi upis istog ključa se preskače (sadržaj je isti), a čitalac nikad ne vidi polovično upisan fajl.
        /// </summary>
        internal static void UpisiAtomicno(string put, string sadrzaj)
        {
            var tmp = put + "." + System.Diagnostics.Process.GetCurrentProcess().Id + "." + Guid.NewGuid().ToString("N").Substring(0, 6) + ".tmp";
            File.WriteAllText(tmp, sadrzaj, Encoding.UTF8);
            try { if (File.Exists(put)) File.Delete(tmp); else File.Move(tmp, put); }
            catch (IOException) { try { File.Delete(tmp); } catch { } }
        }

        /// <summary>
        /// v3.2.4 (A5, PROMPT „dokument bez brojeva kola nije spisak“): dokument prepoznat kao spisak kola bez ijednog broja kola sa ispravnom UIC
        /// kontrolnom cifrom nije spisak (ostalo), ne pravi teretnicu i ne veže se za nju. Spisak jednih kola (CIM za jedan vagon + spisak, UID 280) ostaje.
        /// Obrasci železnice sa kolima (K-200, KOL-65) imaju brojeve kola i ostaju spiskovi.
        /// </summary>
        internal static void NijeSpisakBezKola(RezultatPriloga r)
        {
            foreach (var d in r?.Dokumenti ?? new List<Dokument>())
            {
                if (d.Tip != TipDokumenta.SpisakKola) continue;
                var ispravnih = d.Spisak.SelectMany(s => s.Kola).Select(k => Baza.BrojKolaUic.Cifre(k.Broj)).Where(b => b.Length == 12 && Baza.BrojKolaUic.KontrolnaIspravna(b)).Distinct().Count();
                if (ispravnih >= 1) continue;
                d.Opis = "nije spisak kola – " + ispravnih + " ispravan broj kola (bilo: " + d.Opis + ")";
                d.Tip = TipDokumenta.Ostalo;
                d.Spisak.Clear();
            }
        }

        public RezultatPriloga Procitaj(Prilog p)
        {
            return ProcitajSaKesom(p, KesRezultata(p));
        }

        /// <summary>v3.8.1 (N64): PDF prilozi maila od tekućeg nadalje – pomoćna OCR nit ih čita unapred dok glavni tok klasifikuje ili čeka API. Null = kraj maila.</summary>
        internal void PostaviSledece(IList<Prilog> odTekuceg)
        {
            if (ocr == null) return;
            if (odTekuceg == null) { if (ocr.KrajMaila() is string opis) log?.Info("  " + opis); return; }
            var l = odTekuceg.Where(x => x.Vrsta == VrstaPriloga.Pdf && x.Sadrzaj != null && x.Strane == null && x.Sadrzaj.Length <= cfg.MaxPrilogMB * 1024L * 1024L
                                         && !File.Exists(KesRezultata(x)) && !File.Exists(KesStrana(x))).Select(x => (x.Hes, x.Sadrzaj)).ToList();
            ocr.SledeciPdf = () => l;
        }

        private string KesStrana(Prilog p) => Path.Combine(kesFolder, p.Hes + "_strane_" + Prilog.Sha256(Encoding.UTF8.GetBytes(VerzijaTeksta + cfg.OcrJezici + "|" + cfg.OcrDodatniJezici + cfg.OcrMinPouzdanostReci)).Substring(0, 8) + ".json");

        private string KesRezultata(Prilog p) => Path.Combine(kesFolder, p.Hes + "_" + VerzijaCitaca + "_" + sablon.Hes + "_" + PodesavanjaKesa() + ".json");

        /// <summary>Ključ keša rezultata: verzija čitača, šabloni, OCR jezici i pragovi, MVID build-a, API i šifarnik stanica – svaka promena znači novo čitanje.</summary>
        internal string PodesavanjaKesa()
        {
            // (MVID: svaki novi build programa poništava keš rezultata – logika čitanja se menja sa kodom.)
            return Prilog.Sha256(Encoding.UTF8.GetBytes(string.Join("|", VerzijaTeksta, cfg.OcrJezici, cfg.OcrDodatniJezici, cfg.OcrMinPouzdanostReci,
                cfg.PragMastila, cfg.PragOznake, cfg.PragPraznogPolja, typeof(LokalniCitac).Assembly.ManifestModule.ModuleVersionId,
                // v3.2: rezultat sa API-jem i bez njega se ne mešaju u kešu (OCR strana se deli)
                Api != null ? "api:" + cfg.ApiModel : "",
                // v3.6.0 (R-L610, zlatni 3704 na 2b50c29): potvrda r62 iz API-ja zavisi od šifarnika stanica (baza) – rezultat čitanja bez baze (jedinični testovi)
                // ne sme da se meša sa rezultatom sa bazom (zlatni skup, server), inače kasniji proces uzme keš u kome API r62 nije potvrđena
                StanicaPostoji != null ? "stanice:baza" : "stanice:-"))).Substring(0, 8);
        }

        private RezultatPriloga ProcitajSaKesom(Prilog p, string kes)
        {
            if (File.Exists(kes))
            {
                try
                {
                    var r = Json.Iz<RezultatPriloga>(File.ReadAllText(kes, Encoding.UTF8));
                    foreach (var d in r.Dokumenti) d.Fajl = p.Naziv;
                    NijeSpisakBezKola(r);
                    // v3.2: okrenute strane – iscrtavanje u ovom procesu (analiza, PRIMER) okreće stranu kao pri OCR-u
                    foreach (var kv in r.Uglovi ?? new Dictionary<int, int>()) PdfCrtac.ZapamtiUgao(p.Sadrzaj, kv.Key, kv.Value);
                    log?.Info("  " + p.Naziv + ": iz keša (" + Opis(r) + ")");
                    return r;
                }
                catch { /* čita se ponovo */ }
            }
            if (p.Sadrzaj.Length > cfg.MaxPrilogMB * 1024L * 1024L)
                throw new TrajnaGreskaCitanja("Prilog je veći od " + cfg.MaxPrilogMB + " MB.");

            var t0 = DateTime.Now;
            var prePrekida = PdfStrane.NeprocitanoPosleRoka;
            var preMemorije = PdfStrane.NeprocitanoZbogMemorije;
            var pn = p.Naziv;
            var napredak0 = PdfStrane.Napredak;
            if (log != null) PdfStrane.Napredak = t => log.Info("    prilog " + Path.GetFileName(pn ?? "") + ": " + t);
            List<Strana> strane;
            Ocr.UzmiIstiKao();
            Ocr.TrenutniFajl = p.Naziv;
            try { strane = Strane(p); } finally { PdfStrane.Napredak = napredak0; }
            BrojOcrStrana += strane.Count(s => s.Izvor == IzvorTeksta.Ocr);
            var istiKao = Ocr.UzmiIstiKao();
            var rez = Klasifikuj(p, strane);
            // v3.5.0 (D3.3): strane preuzete iz keša OCR-a (ista slika u drugom mailu ili prilogu) – bez ponovnog OCR-a
            if (istiKao.Count > 0)
            {
                var opisIstih = istiKao.Count + " str. iz keša OCR-a – isti kao " + string.Join("; ", istiKao.Distinct().Take(3)) + " (bez ponovnog OCR-a)";
                rez.Napomena = ((rez.Napomena ?? "") + "; " + opisIstih).Trim(' ', ';');
                log?.Info("  " + p.Naziv + ": " + opisIstih);
            }
            foreach (var d in rez.Dokumenti) d.Fajl = p.Naziv;
            NijeSpisakBezKola(rez);
            foreach (var s in strane.Where(x => x.Ugao != 0)) rez.Uglovi[s.Broj] = s.Ugao;

            // v3.3.4 (I1): prilog čije strane nisu pročitane zbog roka obrade maila se ne pamti u kešu (sledeće čitanje je potpuno)
            if (PdfStrane.NeprocitanoPosleRoka > prePrekida || PdfStrane.RokIstekao)
            {
                rez.NeprocitaneStrane += PdfStrane.NeprocitanoPosleRoka - prePrekida;
                rez.Napomena = ((rez.Napomena ?? "") + "; obrada prekinuta posle " + PdfStrane.RokMinuta.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " min – " + (PdfStrane.NeprocitanoPosleRoka - prePrekida) + " str. nije pročitano").Trim(' ', ';');
            }
            // v3.3.6 (A2): prilog prekinut zbog nestanka memorije se ne pamti u kešu
            else if (PdfStrane.NeprocitanoZbogMemorije > preMemorije || PdfStrane.MemorijaPrekinuta)
            {
                rez.NeprocitaneStrane += PdfStrane.NeprocitanoZbogMemorije - preMemorije;
                rez.Napomena = ((rez.Napomena ?? "") + "; nestalo memorije (OutOfMemory) – " + (PdfStrane.NeprocitanoZbogMemorije - preMemorije) + " str. nije pročitano").Trim(' ', ';');
            }
            // v3.6.0 (A10): prilog sa stranama preskočenim kao kopija lista iz teksta istog maila se ne pamti u kešu (isti prilog u drugom mailu se čita ceo)
            else if (strane.Any(x => x.KopijaIzTeksta))
            {
                var nk = strane.Count(x => x.KopijaIzTeksta);
                rez.Napomena = ((rez.Napomena ?? "") + "; " + nk + " str. su kopije listova/spiskova iz tekstualnih priloga istog maila – bez punog OCR-a i API-ja (v3.6.0 A10)").Trim(' ', ';');
                log?.Info("  " + p.Naziv + ": " + nk + " str. kopija listova iz teksta – bez punog OCR-a i API-ja (v3.6.0 A10)");
            }
            else
                try { Directory.CreateDirectory(kesFolder); UpisiAtomicno(kes, Json.U(rez)); }
                catch (Exception ex) { log?.Upozorenje("Keš nije upisan: " + ex.Message); }
            log?.Info("  " + p.Naziv + ": " + strane.Count + " str. (" + string.Join(",", strane.Select(s => s.Izvor == IzvorTeksta.Ocr ? "ocr" : s.Izvor == IzvorTeksta.Tekst ? "tekst" : "-"))
                + ") za " + (int)(DateTime.Now - t0).TotalSeconds + " s – " + Opis(rez));
            return rez;
        }

        /// <summary>
        /// Strane priloga (tekst/OCR i slika strane). Keš teksta po stranama (OCR je spor): parser i šabloni mogu da se
        /// menjaju bez ponovnog OCR-a. uvekOcr: PDF strane se iscrtavaju i čitaju OCR-om i kada imaju tekst (bez keša).
        /// </summary>
        internal List<Strana> Strane(Prilog p, bool uvekOcr = false)
        {
            var strane = Strane0(p, uvekOcr);
            if (!uvekOcr && strane != null && p.Vrsta == VrstaPriloga.Pdf && p.Sadrzaj != null) NT.NtPdf.Zapamti(p.Sadrzaj, strane);   // v3.8.3 (B5)
            return strane;
        }

        private List<Strana> Strane0(Prilog p, bool uvekOcr)
        {
            if (p.Strane != null) return p.Strane;
            List<Strana> strane = null;
            var kesStrana = KesStrana(p);
            if (!uvekOcr && File.Exists(kesStrana))
                try { strane = Newtonsoft.Json.JsonConvert.DeserializeObject<List<Strana>>(File.ReadAllText(kesStrana, Encoding.UTF8)); } catch { strane = null; }
            // v3.8.2 (B11): keš pre 3.8.2 pamti praznu stranu bez napomene (trake slike nisu išle na OCR) – prilog se ponovo čita; od 3.8.2 prazna strana ima napomenu
            if (strane != null && p.Vrsta == VrstaPriloga.Pdf && ocr != null && strane.Any(s => s.Reci.Count == 0 && string.IsNullOrEmpty(s.Napomena))) strane = null;
            // v2.8.4 (2): ugao okrenute strane iz keša – iscrtavanja (raster, kućice, PDF primer) okreću stranu isto kao pri OCR-u
            if (strane != null)
            {
                foreach (var s in strane.Where(x => x.Ugao != 0)) PdfCrtac.ZapamtiUgao(p.Sadrzaj, s.Broj, s.Ugao);
                // v3.2.5 (E1): keš pre 3.2.5 čuva tekst FreeText anotacija sa fontom „AcroForm“ (kao polje obrasca) – ponovo se označava (bez OCR-a)
                if (p.Vrsta == VrstaPriloga.Pdf && strane.Any(s => s.Reci.Any(w => w.Font == "AcroForm"))) PdfStrane.OznaciFreeText(p.Sadrzaj, strane);
                // v3.3.3 (F1): keš strana pre 3.3.3 nema masku boje (otisak pečata) – raster se ponovo pravi iz slike strane (bez OCR-a, isti prag), keš se dopunjuje
                if (strane.Any(s => s.Slika != null && s.SlikaBoje == null))
                {
                    foreach (var s in strane.Where(x => x.Slika != null && x.SlikaBoje == null))
                        try { s.PostaviRaster(Raster.IzSlike(p.Vrsta == VrstaPriloga.Pdf ? PdfCrtac.StranaUPng(p.Sadrzaj, s.Broj, 150) : PdfCrtac.SlikaOkrenuta(p.Sadrzaj))); } catch { }
                    try { UpisiAtomicno(kesStrana, Newtonsoft.Json.JsonConvert.SerializeObject(strane)); } catch { }
                }
                return strane;
            }
            try
            {
                if (p.Vrsta == VrstaPriloga.Pdf) strane = PdfStrane.Procitaj(p.Sadrzaj, ocr, 60, uvekOcr, sablon.BrojSidara, TrebaSlika, p.IzWorda);
                else
                {
                    if (ocr == null) throw new TrajnaGreskaCitanja("fotografija/sken, a OCR nije instaliran (tessdata)");
                    var reci = ocr.Prepoznaj(p.Sadrzaj, out var nap);
                    strane = new List<Strana> { new Strana { Broj = 1, Reci = reci, Izvor = reci.Count > 0 ? IzvorTeksta.Ocr : IzvorTeksta.Nema, Napomena = nap, Ugao = ocr.PoslednjiUgao } };
                    PdfCrtac.ZapamtiUgao(p.Sadrzaj, 1, strane[0].Ugao);
                    if (TrebaSlika(reci)) strane[0].PostaviRaster(Raster.IzSlike(PdfCrtac.SlikaOkrenuta(p.Sadrzaj)));
                }
            }
            catch (TrajnaGreskaCitanja) { throw; }
            catch (IOException ex) { throw new PrivremenaGreskaCitanja("fajl nije dostupan: " + ex.Message, ex); }
            catch (Exception ex) { throw new TrajnaGreskaCitanja("fajl ne može da se otvori: " + ex.Message, ex); }
            // v3.3.4 (I1): strane nepročitane zbog roka obrade maila se ne pamte u kešu
            // v3.6.0 (A10): ni strane preskočene kao kopija lista iz teksta (zavise od ostalih priloga maila)
            if (!uvekOcr && !strane.Any(x => (x.Napomena ?? "").StartsWith("obrada prekinuta posle", StringComparison.Ordinal) || x.KopijaIzTeksta))
                try { Directory.CreateDirectory(kesFolder); UpisiAtomicno(kesStrana, Newtonsoft.Json.JsonConvert.SerializeObject(strane)); } catch { }
            return strane;
        }

        private static string Opis(RezultatPriloga r) =>
            string.Join(", ", r.Dokumenti.GroupBy(d => d.Tip).Select(g => g.Key + (g.Count() > 1 ? "×" + g.Count() : ""))) + (r.NeprocitaneStrane > 0 ? ", nepročitano str.: " + r.NeprocitaneStrane : "");

        // ------------------------------------------------------------------------------------------- klasifikacija

        private static readonly string[] CimKljucevi =
            { "frachtbrief cim", "lettre de voiture cim", "consignment note", "tovarni list", "товарни лист", "nakladni list", "wagenbrief cuv", "wagon note", "lettre wagon cuv", "колски лист", "kolski list",
              "fuvarlevel", "cim tasima belgesi", "list przewozowy", "scrisoare de trasura", "товарителница" };
        private static readonly string[] CimImena = { "cim", "cuv", "frachtbrief", "tovarni", "consignment", "nakladni" };
        private static readonly string[] SpisakImena = { "cit", "vykaz", "wagenliste", "spisak", "wagonlist", "wagon list", "o-v9", "ov9" };

        internal string TipStrane(Strana s, string fajl) => TipStrane(s, fajl, out _);

        /// <summary>Ime fajla nosi oznaku tovarnog lista (cim, cuv, frachtbrief…) kao celu reč.</summary>
        private static bool ImeFajlaCim(string fajl)
        {
            var ime = TekstUtil.Kljuc(Path.GetFileNameWithoutExtension(fajl ?? ""));
            return CimImena.Any(x => Regex.IsMatch(ime, @"(^|[^a-z0-9])" + Regex.Escape(x) + @"([^a-z]|$)"));
        }

        private static readonly Regex MrnUTekstu = new Regex(@"(?<![A-Z0-9])(\d{2})?[A-Z]{2}[A-Z0-9]{14}(?![A-Z0-9])", RegexOptions.Compiled);
        internal static readonly Regex JciBroj = new Regex(@"(?<!\d)(\d{5})\s*/\s*(?:C1\s*/\s*)?(\d{5})\s*/\s*(?:[0-3]?\d\.[01]?\d\.)?(20\d{2})(?!\d)", RegexOptions.Compiled);

        /// <summary>
        /// Vrsta strane po SADRŽAJU (natpisi dokumenta), pa po imenu fajla. razlog = natpisi po kojima je prepoznata (za log).
        /// Natpisi se traže i u obliku koji OCR daje kada ćirilicu pročita latiničnim slovima istog oblika ("JEQUHCTBEHA", "TPAH3MT").
        /// </summary>
        internal string TipStrane(Strana s, string fajl, out string razlog)
        {
            var t = " " + TekstUtil.Kljuc(s.Tekst) + " ";
            var ime = TekstUtil.Kljuc(Path.GetFileNameWithoutExtension(fajl ?? ""));
            var nadjeno = new List<string>();
            bool Ima(params string[] k)
            {
                var x = k.FirstOrDefault(y => t.Contains(TekstUtil.Kljuc(y)));
                if (x != null && !nadjeno.Contains(x)) nadjeno.Add(x);
                return x != null;
            }
            // cela reč (kratke oznake: lrn, ucr, tir…)
            bool Rec(params string[] k)
            {
                var x = k.FirstOrDefault(y => t.Contains(" " + TekstUtil.Kljuc(y) + " "));
                if (x != null && !nadjeno.Contains(x)) nadjeno.Add(x);
                return x != null;
            }
            // Kratke oznake (cim, cuv, t1, tad, ens, vdd…) samo kao cela reč: "HOLCIM" nije CIM. Duže (frachtbrief, wagenliste) i kao deo reči.
            bool ImeIma(params string[] k) => k.Any(x =>
            {
                var kx = TekstUtil.Kljuc(x);
                var da = Regex.IsMatch(ime, @"(^|[^a-z0-9])" + Regex.Escape(kx) + @"([^a-z]|$)") || (kx.Replace(" ", "").Length >= 6 && ime.Replace(" ", "").Contains(kx.Replace(" ", "")));
                if (da && !nadjeno.Contains("ime: " + x)) nadjeno.Add("ime: " + x);
                return da;
            });
            razlog = "";
            var tipStrane = TipStraneJezgro(s, fajl, nadjeno, Ima, Rec, ImeIma);
            razlog = string.Join(", ", nadjeno);
            return tipStrane;
        }

        /// <summary>Tekst zaglavlja strane (gornjih 9 %) – za G12 (informativni ispis, „Nem fuvarlevél“).</summary>
        private static string Zaglavlje(Strana s) => Zaglavlje(s, 0.09);

        private static string Zaglavlje(Strana s, double visina) => string.Join(" ", Raspored.Linije(s.Reci.Where(w => w.Cy < visina).ToList()).Select(l => l.Tekst));

        /// <summary>
        /// v3.2.6 (A): strana je CMR (drumski tovarni list) – vraća znake (za log) ili null. Znak CMR-a: „CMR“ kao reč („Destinataire du CMR“, „CMR
        /// Beförderungsdokument“), „Lettre de voiture internationale“, „Internationaler Frachtbrief“, Konvencija o ugovoru o međunarodnom drumskom
        /// prevozu robe, „Frachtführer“ (drumski prevoznik; CIM kaže „Beförderer“). Uslov: nijedna oznaka CIM-a – „CIM/CUV“ u zaglavlju strane, natpis
        /// „Frachtbrief CIM / Lettre de voiture CIM / Wagenbrief“, šifra stanice UIC sa kontrolnom cifrom (r12/r17/r62).
        /// </summary>
        /// <summary>
        /// v3.2.7 (D): strana je uputstvo za prevoz – naziv „Transport instructions / Instructions de transport / Transportanweisung / Uputstvo (upute) za prevoz“
        /// u imenu fajla ili u zaglavlju strane, a na strani nema r62 (zemlja, stanica, preduzeće, broj) ni broja kola (UIC). Vraća razlog ili null.
        /// </summary>
        internal static string UputstvoZaPrevoz(string tekst, string zaglavlje, string fajl)
        {
            var ime = TekstUtil.Kljuc(System.IO.Path.GetFileNameWithoutExtension(fajl ?? ""));
            var z = TekstUtil.Kljuc(zaglavlje ?? "");
            var natpis = new[] { "transport instruction", "transport instructions", "instructions de transport", "transportanweisung", "uputstvo za prevoz", "uputstva za prevoz", "upute za prijevoz", "uputa za prijevoz" }
                .FirstOrDefault(k => ime.Contains(k) || z.Contains(k));
            // v3.3.8 (W1): instrukcija za CIM (nalog za ispostavljanje tovarnog lista) – po imenu fajla ili zaglavlju
            // v3.3.8 (R-L364, arhiva 314 „CUV_Instrukcie_ Prahovo - Bratislava Pálenisko.pdf“ = popunjen obrazac CUV K-505): ime fajla nije dovoljno kada je strana obrazac tovarnog lista
            if (natpis == null && (Prilozi.ExcelCitac.InstrukcijaZaCim(z) || Prilozi.ExcelCitac.InstrukcijaZaCim(ime) && !ObrazacTovarnogLista(tekst))) natpis = "instrukcija za CIM";
            if (natpis == null) return null;
            if (Radionica.IzvlacenjeDogadjaja.KolaIzTeksta(tekst).Count > 0) return null;
            if (Regex.IsMatch(tekst ?? "", @"(?<!\d)\d{2}\s?\d{5}(?:\s?-\s?\d)?\s+\d{4}\s+\d{4,8}(?!\d)")) return null;   // r62: 72 16501 3212 123456
            return "uputstvo za prevoz („" + natpis + "“ u " + (ime.Contains(natpis) ? "imenu fajla" : "zaglavlju") + "; bez r62 i brojeva kola)";
        }

        private static readonly Regex UgovorClan = new Regex(@"(?im)^\s*(?:\d\s+)?(?:article|artikel|art\.|član|clan|članak|clanak|cikk|articolul|artykuł|artykul|articolo|článek|clanek|článok|clanok|madde|статья|член|чланак)\s*\d{1,2}\b", RegexOptions.Compiled);
        private static readonly Regex UgovorStav = new Regex(@"(?m)^\s*(?:\d\s+)?\d{1,2}\.\d{1,2}\.?\s+\p{L}", RegexOptions.Compiled);
        private static readonly string[] UgovorStrane =
        {
            "contractual parties", "contracting parties", "parties to this agreement", "parties to the agreement", "draft agreement", "this agreement", "this contract",
            "vertragsparteien", "vertragspartner", "dieser vertrag", "ugovorne strane", "ugovorne stranke", "ovaj ugovor", "ovog ugovora", "уговорне стране",
            "szerzodo felek", "jelen szerzodes", "partile contractante", "prezentul contract", "strony umowy", "niniejsza umowa", "zmluvne strany", "smluvni strany",
            "le parti contraenti", "il presente contratto", "договорные стороны", "настоящий договор", "sozlesme taraflari", "pogodbeni stranki", "договарящите страни",
        };

        /// <summary>
        /// v3.3.14 (A1, UID 3760): strana je tekst ugovora (Train Handover Agreement, Vertrag, ugovor …) – bar dva znaka od: naslov člana („Article 3“,
        /// „Član 4“), ugovorne strane / „draft agreement“, dva ili više numerisanih stavova („2.3 Contractual …“). Uslov: na strani nema sadržaja tovarnog
        /// lista (šifra stanice UIC sa kontrolnom cifrom, r62, broj kola). Vraća razlog ili null.
        /// </summary>
        internal static string UgovorZnaci(string tekst)
        {
            if (string.IsNullOrWhiteSpace(tekst)) return null;
            if (SifraStaniceUic.IsMatch(tekst) || Radionica.IzvlacenjeDogadjaja.KolaIzTeksta(tekst).Count > 0) return null;
            var t = " " + TekstUtil.Kljuc(tekst) + " ";
            var znaci = new List<string>();
            if (UgovorClan.IsMatch(tekst)) znaci.Add("naslov člana");
            var strane = UgovorStrane.FirstOrDefault(k => t.Contains(" " + TekstUtil.Kljuc(k) + " "));
            if (strane != null) znaci.Add("„" + strane + "“");
            var stavova = UgovorStav.Matches(tekst).Count;
            if (stavova >= 2) znaci.Add(stavova + " numerisana stava");
            return znaci.Count >= 2 ? "tekst ugovora (" + string.Join(", ", znaci) + ") – nije tovarni list" : null;
        }

        private static readonly System.Text.RegularExpressions.Regex CimClan6 = new System.Text.RegularExpressions.Regex(
            @"(?i)\bCIM\s*(?:§\s*)?(?:Art(?:\.|icle|ikel)?\s*)?6\s*(?:§|&|\.)\s*6\b|\bCIM\s*§\s*Art(?:\.|icle|ikel)?\s*6\b|\bArt(?:\.|icle|ikel)?\s*6\s*§\s*6\s*(?:of\s+|der\s+)?(?:the\s+)?CIM\b|\bCIM\s*6\s*§\s*6\b",
            System.Text.RegularExpressions.RegexOptions.Compiled);
        private static readonly System.Text.RegularExpressions.Regex OdobrenjeRec = new System.Text.RegularExpressions.Regex(
            @"(?i)\b(odobritev|odobrenj\w*|odobrit\w*|soglasj\w*|saglasnost\w*|zustimmung|genehmigung|approval|approved|consent|enged[ée]ly\w*|aprobare|souhlas\w*|s[úu]hlas\w*|zgod[ay]|autorizzazion\w*)\b",
            System.Text.RegularExpressions.RegexOptions.Compiled);

        /// <summary>
        /// v3.6.0 (A11, R-L602): dopis o odobrenju prevoza jednim tovarnim listom po CIM čl. 6 § 6 („ODOBRITEV PREVOZA Z ENIM TOVORNIM LISTOM CIM § Art. 6“,
        /// „approval ZRSM 1/27 according to CIM 6§6“) – pominjanje CIM člana 6 i reč odobrenja, bez sadržaja tovarnog lista (šifra stanice UIC, kola). Razlog ili null.
        /// </summary>
        internal static string OdobrenjeCimClan6(string tekst)
        {
            if (string.IsNullOrWhiteSpace(tekst)) return null;
            if (SifraStaniceUic.IsMatch(tekst) || Radionica.IzvlacenjeDogadjaja.KolaIzTeksta(tekst).Count > 0) return null;
            // pravi list sa „Zustimmung … CIM 6§6“ u r7 (šifra 16) ima naslov obrasca tovarnog lista – nije dopis o odobrenju
            // (uži skup od CimKljucevi: dopis kaže „with one consignment note“ / „z enim tovornim listom“)
            var kt = " " + TekstUtil.Kljuc(tekst) + " ";
            if (new[] { " frachtbrief cim ", " lettre de voiture cim ", " cim consignment note ", " consignment note cim ", " wagenbrief cuv ", " tovarni list cim ",
                        " cim fuvarlevel ", " cim tasima belgesi ", " list przewozowy cim ", " scrisoare de trasura cim " }.Any(k => kt.Contains(k))) return null;
            var cl = CimClan6.Match(tekst);
            if (!cl.Success) return null;
            var od = OdobrenjeRec.Matches(tekst).Cast<System.Text.RegularExpressions.Match>().FirstOrDefault(m => Math.Abs(m.Index - cl.Index) <= 200);
            return od != null ?"odobrenje prevoza jednim tovarnim listom („" + cl.Value.Trim() + "“, „" + od.Value + "“) – dozvola, nije tovarni list" : null;
        }

        /// <summary>v3.3.8 (R-L364): tekst strane nosi naslov obrasca tovarnog lista (Frachtbrief CIM, Wagenbrief CUV, tovarni list …).</summary>
        internal static bool ObrazacTovarnogLista(string tekst)
        {
            var t = TekstUtil.Kljuc(tekst ?? "");
            return CimKljucevi.Any(k => t.Contains(TekstUtil.Kljuc(k)));
        }

        internal static string CmrZnaci(string tekst, string zaglavlje)
        {
            var t = " " + TekstUtil.Kljuc(tekst ?? "") + " ";
            var z = " " + TekstUtil.Kljuc(zaglavlje ?? "") + " ";
            var znaci = new List<string>();
            // „CMR“ kao reč samo u zaglavlju strane ili u izrazu CMR-a – carinske deklaracije (EX/EAD, krug: „Zaduženje ID 1711 HROM3839“) navode „N730 CMR“ kao
            // prethodni dokument, a nisu CMR
            if (Regex.IsMatch(z, @" cmr ") || Regex.IsMatch(t, @" (du|des) cmr | cmr (beforderungsdokument|frachtbrief|consignment note)| (international consignment note|frachtbrief cmr|lettre de voiture cmr) ")) znaci.Add("CMR");
            foreach (var k in new[] { "lettre de voiture internationale", "internationaler frachtbrief", "transport international de marchandises par route", "miedzynarodowy samochodowy list przewozowy",
                                      "international carriage of goods by road", "medjunarodnom drumskom", "medunarodnom drumskom", "drumski tovarni list", "frachtfuhrer" })
                if (t.Contains(" " + k)) znaci.Add(k);
            if (znaci.Count == 0) return null;
            var cim = Regex.IsMatch(z, @" (cim|cuv) ") || new[] { "frachtbrief cim", "lettre de voiture cim", "consignment note cim", "wagenbrief", "lettre wagon", "cim tasima", "wagon note cuv" }.Any(k => t.Contains(" " + k))
                      || SifraStaniceUic.IsMatch(tekst ?? "");
            return cim ? null : "CMR – drumski tovarni list (" + string.Join(", ", znaci.Distinct()) + "; bez oznaka CIM-a)";
        }

        /// <summary>
        /// Odeljci „Rovat 7 / Feld 7“, „Rovat 13 / Feld 13“ (dodatni list, mađarski spisak kola) → rubrike 7 i 13 poslednjeg pročitanog
        /// tovarnog lista u istom fajlu. null kada nema takvog lista (obrazac nije prepoznat ili list ne postoji).
        /// </summary>
        private static List<string> DopuniRubrikeLista(RezultatPriloga rez, Strana s)
        {
            var list = rez.Dokumenti.LastOrDefault(x => TipDokumenta.JeTovarniList(x.Tip))?.Cim.LastOrDefault();
            if (list == null || !string.IsNullOrEmpty(list.NeprepoznatObrazac)) return null;
            return CimParser.DopuniIzDodatnogLista(list, s);
        }

        /// <summary>
        /// Nazivi primeraka CIM/CUV lista (polje „primerak“ u dnu obrasca) na jezicima CIT obrazaca: 1 Original, 2 Feuille de route,
        /// 3 Bulletin d'arrivée/Douane, 4 Duplicata, 5 Souche d'expédition (IT/FR/DE/HU/SR…).
        /// </summary>
        private static readonly (string kljuc, string naziv)[] PrimerakNazivi =
        {
            ("foglio di via", "Foglio di via / Feuille de route"), ("feuille de route", "Feuille de route"),
            ("bollettino d arrivo", "Bollettino d'arrivo / Bulletin d'arrivée"), ("bulletin d arrivee", "Bulletin d'arrivée"),
            ("duplicato", "Duplicato / Duplicata"), ("duplicata", "Duplicata"), ("matrice", "Matrice / Souche d'expédition"), ("souche", "Souche d'expédition"),
            ("frachtbriefdoppel", "Frachtbriefdoppel"), ("ankunftsschein", "Ankunftsschein"), ("versandschein", "Versandschein"), ("empfangsschein", "Empfangsschein"),
            ("menetlevel", "Menetlevél"), ("erkezesi ertesito", "Érkezési értesítő"), ("masodlat", "Másodlat"), ("feladasi szelveny", "Feladási szelvény"),
            ("izvestaj o prispecu", "Izveštaj o prispeću"), ("duplikat", "Duplikat"), ("primerak za otpravnu", "Primerak za otpravnu stanicu"),
            ("originale", "Originale / Original"), ("eredeti", "Eredeti"), ("original", "Original"),
        };

        /// <summary>
        /// v3.2 (odluka 24.11.): broj lista CIM kompleta – jedna cifra 1–6 štampana krupno (bar 1,5 % visine strane i 2,5 × srednja visina reči)
        /// u gornjoj ili donjoj petini strane („2 Frachtkarte / Товарна карта“). 0 = nema.
        /// </summary>
        internal static int BrojListaKompleta(Strana s)
        {
            if (s?.Reci == null || s.Reci.Count < 20) return 0;
            // 1) natpis lista u dnu obrasca (štampan, OCR ga čita pouzdano): 1 Original, 2 Frachtkarte, 3 Empfangsschein, 4 Duplikat, 5 Versandschein
            var dno = " " + TekstUtil.Kljuc(string.Join(" ", s.Reci.Where(w => w.Cy > 0.85).Select(w => w.T))) + " ";
            foreach (var (k, broj) in NatpisiListova) if (dno.Contains(" " + k)) return broj;
            // 2) velika cifra 1–6 u dnu strane (bar 1,5 % visine strane i 2,5 × srednja visina reči); pri vrhu je to često broj rubrike u krugu
            var visine = s.Reci.Select(w => w.Y1 - w.Y0).Where(h => h > 0).OrderBy(h => h).ToList();
            if (visine.Count == 0) return 0;
            var med = visine[visine.Count / 2];
            var kandidati = s.Reci.Where(w => Regex.IsMatch((w.T ?? "").Trim(), "^[1-6]$") && w.Cy > 0.85
                                              && w.Y1 - w.Y0 >= 0.015 && w.Y1 - w.Y0 >= 2.5 * med && w.Pouzdanost >= 0.5)
                .OrderByDescending(w => w.Y1 - w.Y0).ToList();
            return kandidati.Count == 0 ? 0 : kandidati[0].T.Trim()[0] - '0';
        }

        /// <summary>v3.2: natpisi listova CIM/CUV kompleta (CIT obrasci, više jezika) → broj lista.</summary>
        private static readonly (string kljuc, int broj)[] NatpisiListova =
        {
            ("frachtkarte", 2), ("feuille de route", 2), ("foglio di via", 2), ("tovarna karta", 2), ("товарна карта", 2), ("menetlevel", 2),
            ("empfangsschein", 3), ("ankunftsschein", 3), ("bulletin d arrivee", 3), ("bollettino d arrivo", 3), ("izvestaj o prispecu", 3), ("извештај о приспећу", 3), ("erkezesi ertesito", 3),
            ("frachtbriefdoppel", 4), ("duplicata", 4), ("duplicato", 4), ("duplikat", 4), ("masodlat", 4),
            ("versandschein", 5), ("souche", 5), ("matrice", 5), ("feladasi szelveny", 5),
            ("original", 1), ("originale", 1), ("оригинал", 1), ("eredeti", 1),
        };

        /// <summary>v3.2 (17.0c/1): r62 iz API-ja ispod 0,50 – čuva se samo za spajanje listova kompleta.</summary>
        internal const string KandidatR62Spajanje = "62-spajanje";

        /// <summary>
        /// v3.2 (17.0c/1): pouzdano pročitana ključna rubrika (r1, r4: OCR ≥ 0,85 ili API; r25: mase) na dva lista protivreči – lista se ne spajaju.
        /// null = nema protivrečnosti.
        /// </summary>
        internal static string ProtivrecnaKljucnaRubrika(CimList a, CimList b)
        {
            bool Pouzdana(CimList c, string id) => RubrikaLista(c, id) is Rubrika r && r.Status == StatusRubrike.Popunjeno && (r.Pouzdanost >= 0.85 || c.ApiRubrike.Contains(id));
            foreach (var id in new[] { "1", "4" })
                if (Pouzdana(a, id) && Pouzdana(b, id) && CitanjeApi.SlicnostTeksta(RubrikaLista(a, id).Tekst, RubrikaLista(b, id).Tekst) < 0.7)
                    return "r" + id + " se razlikuje („" + (RubrikaLista(a, id).Tekst ?? "").Replace("\n", " / ") + "“ / „" + (RubrikaLista(b, id).Tekst ?? "").Replace("\n", " / ") + "“)";
            if (Pouzdana(a, "25") && Pouzdana(b, "25"))
            {
                var (t1, n1, b1, _) = Baza.PosaoIzDokumenata.Mase(a); var (t2, n2, b2, _) = Baza.PosaoIzDokumenata.Mase(b);
                bool Razl(double? x, double? y) => x > 0 && y > 0 && Math.Abs(x.Value - y.Value) > 0.005 * Math.Max(x.Value, y.Value);
                if (Razl(t1, t2) || Razl(n1, n2) || Razl(b1, b2)) return "mase u r25 se razlikuju";
            }
            return null;
        }

        /// <summary>v3.2: potpuna r62 (sva četiri dela) kao niz cifara; null kada neki deo nedostaje ili je r62 nepouzdana za odluke.</summary>
        internal static string KljucR62(Identifikacija r)
        {
            if (r == null || r.NepouzdanaZaOdluke) return null;
            string D(string x) => Regex.Replace(x ?? "", @"\D", "");
            var z = D(r.Zemlja); var st = D(r.Stanica); var p = D(r.Preduzece); var b = D(r.Broj);
            return z.Length == 2 && st.Length >= 5 && p.Length == 4 && b.Length >= 5 ? z + "|" + st + "|" + p + "|" + b : null;
        }

        /// <summary>Naziv primerka sa strane (donji deo obrasca), ili null.</summary>
        internal static string NazivPrimerka(Strana s)
        {
            var dno = " " + TekstUtil.Kljuc(string.Join(" ", s.Reci.Where(w => w.Cy > 0.9).Select(w => w.T))) + " ";
            foreach (var (k, n) in PrimerakNazivi) if (dno.Contains(" " + TekstUtil.Kljuc(k))) return n;
            return null;
        }

        /// <summary>v3.8.4 (C5, N130 – UID 5569 „Draft CIT_13_authorisation-to-escort“ je otvorio posao 10205): naslov obrasca CIT 13 ili CIT 24. Opis za dnevnik ili null.</summary>
        internal static string PrateciObrazacCit(string zaglavlje)
        {
            var t = " " + Regex.Replace(TekstUtil.Kljuc(zaglavlje ?? ""), @"[^\p{L}\d]+", " ") + " ";
            if (Regex.IsMatch(t, @" authori[sz]ation to escort | gitimation pour convoyeur | legitimation pour convoyeur | begleiterausweis ")) return "CIT 13 – ovlašćenje za pratnju (nije tovarni list)";
            if (Regex.IsMatch(t, @" proof of delivery ") && t.Contains(" attestation de livraison ")) return "CIT 24 – potvrda o isporuci (nije tovarni list)";
            return null;
        }

        /// <summary>
        /// v3.8.2 (B5, N71): strana čiji tekst samo POMINJE tovarni list ili spisak: izjava („Declaration and confirmation … test drive“, „Izjavljujemo da …“) ili
        /// fusnote obrasca CIT 7 („Seul le destinataire est autorisé …“ bez natpisa CIT 7). Opis za dnevnik ili null.
        /// </summary>
        internal static string PominjanjeNijeObrazac(string tekst)
        {
            var t = " " + TekstUtil.Kljuc(tekst) + " ";
            if (t.Contains(" declaration and confirmation ") && Regex.IsMatch(t, @" we (?:have )?(?:acknowledge|taken note)")) return "izjava o vožnji vozila (pomen tovarnog lista nije natpis obrasca)";
            if (Regex.IsMatch(t, @" izjav(?:a|ljujemo|ljujem) ") && Regex.IsMatch(t, @" (?:postovani|izjavljujemo da|izjavljujem da) ") && t.Length < 1500) return "izjava pošiljaoca (pomen spiska nije naslov)";
            if (t.Contains(" seul le destinataire est autorise ") && !Regex.IsMatch(t, @" (?:ordre ulterieur|nachtragliche verfugung) ")) return "fusnote obrasca CIT 7 (naknadni nalog)";
            return null;
        }

        /// <summary>v2.9.2 (3a.8): broj oznaka sadržaja tovarnog lista u tekstu strane (normalizovan tekst sa razmacima na krajevima).</summary>
        internal static int SadrzajTovarnogLista(string t)
        {
            var n = 0;
            if (Regex.IsMatch(t, @" (frachtzahler|frachtzaler|frachwshler|payer|platilac|zahler) ")) n++;
            if (Regex.IsMatch(t, @" cim ?6 ")) n++;
            if (Regex.IsMatch(t, @" 13 ?[34] ")) n++;
            if (Regex.IsMatch(t, @" (cit ?23|list of wagons|wagenliste|spisak kola) ")) n++;
            if (Regex.IsMatch(t, @" (tara|netto|brutto|nhm) ")) n++;
            if (Regex.IsMatch(t, @" (absender|empfanger|consignor|consignee|posiljalac|primalac) ")) n++;
            return n;
        }

        /// <summary>v2.9.2 (3.1b): strana ima mrežu obrasca CIM/CUV – šablon je pouzdano poravnat (natpisi, brojevi rubrika i linije).</summary>
        private bool MrezaObrasca(Strana s)
        {
            try { return sablon.Rasporedi(s.Reci, s.Raster).Poravnato; }
            catch { return true; }   // u sumnji – kao ranije (obrazac), nikad „nema CIM-a“
        }

        // v3.6.0 (A16 N38, UID 4056 str. 3): bugarski spisak „Опис на вагоните / Relevé des wagons expédiés avec la lettre de voiture“
        private static readonly string[] SpisakNaslov = { "kocsijegyzek", "wagenliste", "wagen liste", "spisak kola", "списак кола", "wagon list", "liste des wagons", "lista de vagoane", "vykaz vozu",
                                                          "releve des wagons", "опис на вагоните", "opis na vagonite" };

        private static readonly string[] DodatniNaslov = { "potlap", "zusatzblatt", "erganzungsblatt", "ergaenzungsblatt", "dodatni list", "додатни лист", "additional sheet", "feuille complementaire" };

        private string TipStraneJezgro(Strana s, string fajl, List<string> nadjeno, Func<string[], bool> ima, Func<string[], bool> rec, Func<string[], bool> imeIma)
        {
            var t = " " + TekstUtil.Kljuc(s.Tekst) + " ";
            bool Ima(params string[] k) => ima(k);
            bool Rec(params string[] k) => rec(k);
            bool ImeIma(params string[] k) => imeIma(k);
            string Vrati(string tip) => tip;

            // v3.8.4 (A2, N113): zahtev / odgovor za OM broj po naslovu i natpisima obrasca (ćirilica i latinica)
            if (Prilozi.ObrazacOmCitac.JeObrazac(s.Tekst)) { nadjeno.Add("zahtev za OM broj (naslov i natpisi obrasca)"); return Vrati(TipDokumenta.ZahtevOm); }
            // v3.8.5 (B9, N157 – UID 5817 „RailitWagenlisteDE.pdf“): nemački spisak voza „Wagenliste für Güterzüge“
            if (WagenlisteGuterzug(s.Tekst).Count >= 2) { nadjeno.Add("Wagenliste für Güterzüge – spisak kola"); return Vrati(TipDokumenta.SpisakKola); }
            // v3.8.4 (C5, N130, UID 5569): CIT 13 (pratnja) i CIT 24 (potvrda o isporuci) imaju natpise kao CIM, a nisu tovarni list ni naknadni nalog
            if (PrateciObrazacCit(Zaglavlje(s, 0.25)) is string pc) { nadjeno.Add(pc); return Vrati(TipDokumenta.Ostalo); }
            // v3.2.6 (A, UID 1305 „4255_001.pdf“, INEOS „Lieferschein / CMR Beförderungsdokument“): CMR – drumski tovarni list – pre svih pravila CIM-a.
            // „Recipient of Consignment Note“ u zaglavlju CMR-a nije natpis obrasca CIM. CMR se ne proverava, ne ide na API i nikad ne otvara posao.
            if (CmrZnaci(s.Tekst, Zaglavlje(s, 0.15)) is string cmr) { nadjeno.Add(cmr); return Vrati(TipDokumenta.Cmr); }
            // v3.2.7 (D, UID 1060 „Transport instructions.pdf“, obrazac K-504 bez r62 i kola, r16 „MÁV Strecke … ŽSR Strecke … Notfallnummer“): uputstvo za prevoz
            if (UputstvoZaPrevoz(s.Tekst, Zaglavlje(s, 0.15), fajl) is string up) { nadjeno.Add(up); return Vrati(TipDokumenta.Uputstvo); }
            // v3.3.14 (A1, UID 3760 „KP - TMK-TRAIN Kft..docx“ – Train Handover Agreement): tekst ugovora (članovi, ugovorne strane, numerisani stavovi)
            // bez sadržaja tovarnog lista nije CIM, ni kada pominje „CIM consignment note“ i kada brojevi stavova (2.3, 3.1) liče na rubrike
            if (UgovorZnaci(s.Tekst) is string ugovor) { nadjeno.Add(ugovor); return Vrati(TipDokumenta.Ostalo); }
            // v3.6.0 (A11, R-L602, UID 1021/1047/3629 „CIM 6&6 04 27 SŽTP ŽS (KP) via HŽ (SŽ).docx“, „CIM 6.6 ZRSM 1_2027.doc“): odobrenje prevoza jednim
            // tovarnim listom po CIM čl. 6 § 6 (ODOBRITEV / Zustimmung / approval) je dozvola, ne tovarni list – ranije „obrazac nije prepoznat, ručna provera“
            if (OdobrenjeCimClan6(s.Tekst) is string odobrenje) { nadjeno.Add(odobrenje); return Vrati(TipDokumenta.Ostalo); }
            // v3.8.2 (B5, N71): rečenica koja samo pominje „consignment note“ / „CIT 23“ nije natpis obrasca ni naslov spiska
            // (3735 „Running Certificates“ str. 3 – izjava o probnoj vožnji; 1890 str. 4 – izjava „Prilog: Specifikacija CIT23“; 3180 str. 2 – fusnote obrasca CIT 7)
            if (PominjanjeNijeObrazac(s.Tekst) is string pominje && BrojKolaNaStrani(s.Tekst) == 0) { nadjeno.Add(pominje); return Vrati(TipDokumenta.Ostalo); }
            // v3.3.0 (F4, UID 1633 str. 8): „Allegato casella 57“ – tabela prevoznika („Cod. IF … Punto di sutura“) je prilog rubrici 57, ne tovarni list
            if (Ima("allegato casella 57", "allegato alla casella 57", "allegato casella n 57", "anlage zu feld 57", "annex to box 57", "prilog rubrici 57")
                || (Ima("punto di sutura") && Ima("cod if", "cod. if", "codice if")))
            { nadjeno.Add("prilog rubrici 57 (Allegato casella 57)"); return Vrati(TipDokumenta.Ostalo); }
            var spisakTekst = ExcelCitac.SpisakKljucevi.Any(k => t.Contains(TekstUtil.Kljuc(k)));
            var formaCim = CimKljucevi.Any(k => t.Contains(TekstUtil.Kljuc(k)));
            var sidara = sablon.BrojSidara(s.Reci);
            var naslovSpiska = Ima("spisak kola", "списак кола", "nachweisung", "wagenliste", "wagen liste", "wagon list", "liste des wagons", "lista de vagoane", "vykaz vozu",
                                   "releve des wagons", "опис на вагоните", "opis na vagonite");

            // v2.8.3: najava / otkaz voza („Najava voza / Train announcement / Zuganmeldung“, „BROJ VOZA / TRAIN NUMBER“) – poseban tip,
            // ne proverava se (natpisi POŠILJALAC/PRIMALAC/ROBA nisu dovoljni za tovarni list bez naslova obrasca)
            if (!formaCim && (Ima(NajavaVoza.Natpisi) || (Ima("broj voza") && Ima("train number"))))
            { nadjeno.Add("natpis najave voza"); return Vrati(TipDokumenta.Najava); }
            // Dodatni list (Pótlap / Zusatzblatt / Dodatni list) po NASLOVU na vrhu strane i odeljcima „Rovat 7 / Feld 7“ – nije drugi tovarni list.
            // (Prednja strana pominje „Siehe Zusatzblatt“ u r7/r20, ali ne u naslovu.)
            var naslov = " " + TekstUtil.Kljuc(string.Join(" ", s.Reci.Where(w => w.Cy < 0.06).Select(w => w.T))) + " ";
            if (DodatniNaslov.Any(k => naslov.Contains(TekstUtil.Kljuc(k))) && Regex.IsMatch(s.Tekst, @"(?im)^\s*(?:rovat|feld|rubrika|рубрика|box|case)\s*\d{1,2}\b"))
            { nadjeno.Add("naslov dodatnog lista"); return Vrati(TipDokumenta.DodatniList); }
            // Izveštaj o sastavu voza / tehnički spisak voza (MÁV VTK „vonatterhelési kimutatás“, Zugvorbereitung, Meldezettel):
            // nije prateći dokument pošiljke – ne proverava se, ne traži se u r9.
            if (!formaCim && Ima("vonatterhelesi kimutatas", "vonatterhelési kimutatás", "vonatosszeallitas", "vonatösszeállítás", "tehervonat vonatterhelesi", "zugvorbereitung", "meldezettel",
                // v2.8.3: bugarski „Натурен лист на влак“ (BDŽ / Ekspres servis) – sastav voza, ne tovarni list
                "натурен лист на влак", "naturen list na vlak"))
            { nadjeno.Add("izveštaj o sastavu voza"); return Vrati(TipDokumenta.SastavVoza); }
            // v3.4.0 (P2, UID 3882 „VDD.pdf“ – češki vývozní doprovodný doklad sa 29 brojeva kola i „29 vagon“, bez masa – upisan kao spisak kola 6712):
            // carinski obrazac (natpis izvozne / tranzitne deklaracije ili EUR.1, ili ime fajla VDD/EAD/EX-A/T1/TAD/MRN) bez masa po kolima nikad nije spisak kola
            if (!formaCim && KolaSaMasama(s.Tekst) < 3 && !ImeIma(SpisakImena) && !ImeIma(CimImena)
                && (Ima("druh prohlaseni", "vyvozce", "pruvodni osvedceni", "vystupni celni urad", "export accompanying document", "ausfuhrbegleitdokument", "izvozni prateci", "prateci izvozni",
                        "versandbegleitdokument", "transit accompanying document", "tranzitni prateci", "prateci tranzitni", "movement certificate", "warenverkehrsbescheinigung")
                    // samo imena IZVOZNIH obrazaca: „MRN.pdf“ / T1 fajlovi ostaju na ranijim pravilima (UID 1254 – snimak, R-L506)
                    || ImeIma("vdd", "ead", "ex-a", "ecs")))
            {
                nadjeno.Add("carinski obrazac bez masa po kolima – nije spisak kola");
                // v3.8.2 (B5, 3882 „EUR.pdf“): češki „Průvodní osvědčení EUR.1“
                if (Ima("movement certificate", "uverenje o kretanju robe", "warenverkehrsbescheinigung", "pruvodni osvedceni")) return Vrati(TipDokumenta.Eur1);
                var tranzit = Ima("transit accompanying document", "tranzitni prateci", "prateci tranzitni", "versandbegleitdokument");
                return Vrati(tranzit ? TipDokumenta.TranzitnaDeklaracija : TipDokumenta.IzvoznaDeklaracija);
            }
            // v3.6.0 (A16 N39, UID 4070 „exSDEE17 - Frachtbrief.pdf“ str. 1): Frachtbrief bez natpisa obrasca (tekst na praznom obrascu) – „gem. Wagenliste“ u r18/r21
            // i nijedan broj kola na strani, a ima platioca (r16 „Frachtzahler“) i sadržaj lista: tovarni list, ne spisak kola (spisak je strana sa kolima)
            if (ImeIma(CimImena) && !ImeIma(SpisakImena) && BrojKolaNaStrani(s.Tekst) == 0 && Regex.IsMatch(t, @" (frachtzahler|frachtzaler|payer|platilac|zahler) ")
                && SadrzajTovarnogLista(t) >= 2 && Regex.IsMatch(s.Tekst, @"(?<!\d)(?:\d[ \t]?){4}[ \t]+(?:\d[ \t]?){5}-?[ \t]?\d(?![ \t]?\d)"))   // r62: preduzeće + broj otpravljanja (i cifre u kućicama „3 8 4 0   0 1 7 9 1 2“)
            { nadjeno.Add("ime fajla tovarnog lista, platilac i broj otpravljanja, bez kola na strani – tovarni list (pomen spiska nije naslov)"); return Vrati(TipDokumenta.Cim); }
            // Spisak kola po NASLOVU na vrhu strane („Kocsijegyzék / Wagenliste“) – i kada ima mnogo natpisa polja kao obrazac
            if (SpisakNaslov.Any(k => naslov.Contains(TekstUtil.Kljuc(k))) && !CimKljucevi.Any(k => naslov.Contains(TekstUtil.Kljuc(k))))
            { nadjeno.Add("naslov spiska kola"); return Vrati(TipDokumenta.SpisakKola); }
            // v2.9.2 (3.1a): „Wagen Liste / Wagenliste / Lista de vagoane / CIT 23“ u naslovu je spisak kola i kada naslov pominje
            // Frachtbrief / tovarni list („Wagenliste zum Frachtbrief“, CIT 23 Zmajevo-CR.pdf, ID 1655) – osim pravog obrasca CIM/CUV sa
            // mnogo natpisa rubrika (r18 „siehe Wagenliste“ nije u naslovu)
            var naslovSire = " " + TekstUtil.Kljuc(string.Join(" ", s.Reci.Where(w => w.Cy < 0.12).Select(w => w.T))) + " ";
            if ((SpisakNaslov.Any(k => naslovSire.Contains(TekstUtil.Kljuc(k))) || Regex.IsMatch(naslovSire, @" cit\s?-?\s?23 ")) && sidara < 20)
            { nadjeno.Add("naslov spiska kola (i uz pomen tovarnog lista)"); return Vrati(TipDokumenta.SpisakKola); }
            // v2.8.4 (1): nastavak spiska kola CIT 23 (strana 2/2: zaglavlje kolona „Kola br. – Wagen Nr.“, „Code NHM“, „Tara kola“,
            // „Bruto masa“ i red zbirova „Σ“) – nikad tovarni list, ni kada ima 8 natpisa koji liče na rubrike
            if (!formaCim && sidara < 20 && NastavakSpiska(s.Tekst, out var opisNastavka)) { nadjeno.Add(opisNastavka); return Vrati(TipDokumenta.SpisakKola); }

            // v3.8.3 (B4, N96 – UID 5133 „CIT 23 CG061.pdf“: OCR „CIT 7“ umesto „CIT 23“ → 15 kola pročitano kao CIT 7): ime fajla CIT 23 i 5+ brojeva kola na strani
            if (!formaCim && sidara < 20 && Regex.IsMatch(System.IO.Path.GetFileName(fajl ?? ""), @"(?i)cit[ _-]?23(?!\d)") && BrojKolaNaStrani(s.Tekst) >= 5)
            { nadjeno.Add("ime fajla CIT 23 i " + BrojKolaNaStrani(s.Tekst) + " brojeva kola – spisak kola"); return Vrati(TipDokumenta.SpisakKola); }

            // CIT 7 – naknadni nalog / izmena ugovora o prevozu (Nachträgliche Verfügung): poseban dokument, nije CIM/CUV
            if (Ima("nachtragliche verfugung", "nachtraegliche verfuegung", "naknadni zahtev", "naknadni nalog", "накнадни захтев", "накнадни налог", "subsequent order", "ordre ulterieur", "modification of the contract of carriage")
                || (Rec("cit7") || Ima("cit 7 ")) && !formaCim)
            { nadjeno.Add("CIT 7 naknadni nalog"); return Vrati(TipDokumenta.Cit7); }

            // Sadržaj strane ima prednost nad imenom fajla ("JCI and CIM….pdf", "WAGON 11.pdf"): obrazac CIM/CUV se prepoznaje
            // po naslovu obrasca ili po velikom broju odštampanih naziva rubrika.
            if (formaCim && sidara >= 8) { nadjeno.Add(sidara + " naziva rubrika"); return Vrati(TipDokumenta.Cim); }
            // v2.9.2 (3.1b): bez naslova obrasca CIM se prepoznaje po mreži rubrika (šablon poravnat: natpisi, brojevi i linije na
            // očekivanim mestima), ne po rečima u tekstu – opšti uslovi prodaje (Imerys, str. 6 u 11162026Scan150312.pdf) imaju reči
            // „consignor / consignee / carrier“, ali ne i mrežu obrasca
            // v3.1 (3.0.6 tačka 2.1, UID 007 str. 2 – 40 natpisa, UID 023 str. 6 – 74 natpisa): „spisak kola / CIT 23 / Faktura“ iz r9 i r18
            // nije naslov – obrazac (40+ natpisa rubrika ili mreža rubrika) ima prednost nad ključnim rečima; strana sa obrascem se nikad ne
            // svrstava u fakturu ni spisak (pravi spisak sa naslovom ima manje od 20 natpisa – vidi gore)
            if (sidara >= 20)
            {
                if (sidara >= 40 || MrezaObrasca(s)) { nadjeno.Add(sidara + " naziva rubrika" + (naslovSpiska ? " (pomen spiska u rubrikama nije naslov)" : "")); return Vrati(TipDokumenta.Cim); }
                // v3.3.4 (registar R-L230, UID 1764 str. 3 – Cinkoturk lista „WAGON NO / WAGON DARA / KONTEYNER DARA / TOPLAM“ ispod koje su prepisane
                // rubrike „7. HANE … 57 HANE“): strana bez mreže obrasca sa 6+ brojeva kola i kolonama mase je spisak kola, ne „ostalo“
                if (!naslovSpiska && BrojKolaNaStrani(s.Tekst) >= 6 && Ima("tara", "dara", "eigenmasse", "wagon", "wagen", "vagon", "kola"))
                {
                    nadjeno.Add(BrojKolaNaStrani(s.Tekst) + " brojeva kola sa kolonama mase (uz " + sidara + " reči kao nazivi rubrika, bez mreže obrasca) – spisak kola");
                    return Vrati(TipDokumenta.SpisakKola);
                }
                if (!naslovSpiska)
                {
                    nadjeno.Add(sidara + " reči kao nazivi rubrika, bez mreže obrasca – nije tovarni list");
                    return Vrati(TipDokumenta.Ostalo);
                }
            }
            // Spisak kola (CIT 23) po naslovu – pre carinskih (spisak navodi i MRN / carinski dokument)
            if (naslovSpiska && Ima("cit-23", "cit 23", "cit23", "spisak kola", "списак кола", "wagenliste") && sidara < 20) return Vrati(TipDokumenta.SpisakKola);

            // Dozvola za prekogranično kretanje otpada (rešenje ministarstva) i dokument o kretanju otpada (Annex VII)
            if (Ima("upravljanju otpadom", "zastite zivotne sredine", "zivotne sredine", "ministarstvo zastite") && Ima("dozvol", "ao3bo", "resenje", "pewebe", "otpad", "ornan", "ormana", "izvoz"))
                return Vrati(TipDokumenta.DozvolaOtpad);
            if (Ima("resenje o izdavanju dozvole", "dozvola za izvoz", "dozvole za izvoz", "dozvol", "ao3bo") && Ima("otpad", "ornan", "ormana")) return Vrati(TipDokumenta.DozvolaOtpad);
            if (Ima("annex vii", "prilog vii", "anhang vii") && Ima("waste", "otpad", "abfall", "rifiuti", "information accompanying", "informacije koje prate")) return Vrati(TipDokumenta.AnnexVii);
            if (Ima("radiolosk", "radiometric", "radiometrijsk", "kontrola radioaktivnosti", "radioaktivnost", "radiological")) return Vrati(TipDokumenta.IzvestajRadioloski);
            // Overa javnog beležnika – nije carinski dokument (ni nastavak prethodnog)
            if (Ima("javni beleznik", "javnog beleznika", "javni belježnik", "bejekhhk", "notar", "potvrduje se da je ova kopija")) return Vrati(TipDokumenta.Ostalo);

            // JCI (jedinstvena carinska isprava): izvozna ako je "carinarnica izvoza" / "izvoz", inače ostali carinski dokument
            // (v2.8.4: i „Specifikacija prevoznih sredstava uz rubriku 18 jedinstvene carinske isprave“ – prilog JCI, pouzdano carinski dokument)
            var jci = Ima("jedinstvena carinska isprava", "jedinstvene carinske isprave", "specifikacija prevoznih sredstava", "carinarnica izvoza", "carinska isprava", "jequhctbeha", "liaphhcka", "ucnpaba")
                      || (Ima("deklaracija", "deklaracij") && JciBroj.IsMatch(s.Tekst));
            if (jci) return Vrati(Ima("izvoz", "export", "m3bo", "u3bo", "izvoza") ? TipDokumenta.IzvoznaDeklaracija : TipDokumenta.DrugaCarinska);
            // Tranzitna deklaracija (T1/TAD): natpis tranzitnog dokumenta I (MRN ili polja NCTS LRN + UCR/TIR)
            // MRN: (godina) + ISO šifra zemlje + 14 znakova sa bar 4 cifre – ne bilo koji niz velikih slova
            var mrn = MrnUTekstu.Matches(s.Tekst.ToUpperInvariant()).Cast<Match>().Any(m =>
            {
                var v = m.Value; var z = v.Length == 18 ? v.Substring(2, 2) : v.Substring(0, 2);
                return MrnZemlje.Contains(z) && v.Count(char.IsDigit) >= 6;
            });
            if (Ima("tranzitni prateci dokument", "transit accompanying document", "tranzitni prateci", "prateci tranzitni", "versandbegleitdokument", "tranzitnog", "tramzitn", "tpah3", "tpahsh", "tpahзит")
                && (mrn || (Rec("lrn") && Rec("ucr", "tir"))))
                return Vrati(TipDokumenta.TranzitnaDeklaracija);
            // EU tranzitna deklaracija na mađarskom/nemačkom („Árunyilatkozat … T2 … Indító vámhivatal“): odlazna carinarnica + T1/T2 + MRN ili LRN
            if (Ima("indito vamhivatal", "abgangsstelle", "office of departure", "polazna carinarnica") && Rec("t1", "t2", "t2l", "t2f") && (mrn || Rec("lrn")))
                return Vrati(TipDokumenta.TranzitnaDeklaracija);
            // Naslov nečitljiv na skenu (npr. ćirilica kroz OCR): sva tri NCTS polja (LRN, UCR, TIR) i odredišna carinska ispostava.
            if (Rec("lrn") && Rec("ucr") && Rec("tir") && Ima("odredisn", "одредишн", "office of destination", "bestimmungsstelle"))
                return Vrati(TipDokumenta.TranzitnaDeklaracija);

            // ---- v2.8: SADRŽAJ pre imena fajla. Ime fajla nikad ne određuje tip strane kada sadržaj daje jasan rezultat
            // („SET EXPORT TREN SARE.pdf“: str. 4 je CUV, str. 3 faktura, str. 6 EUR.1 – ne sve „izvozna deklaracija“).
            // Natpis obrasca CIM/CUV („Lettre de voiture CIM“, „Wagenbrief CUV“, „Tovarni list“…) i bar 2 natpisa rubrika (sken)
            if (formaCim && sidara >= 2 && !naslovSpiska) { nadjeno.Add("naslov obrasca, " + sidara + " naziva rubrika"); return Vrati(TipDokumenta.Cim); }
            // Natpisi rubrika bez naslova obrasca: kopija lista („Duplikat“, list 2/3, „Feuille …“) ili poleđina – ne faktura
            // („Frankaturrechnung“ je natpis rubrike 52, ne faktura)
            if (sidara >= 8 && !naslovSpiska) { nadjeno.Add(sidara + " naziva rubrika bez naslova – kopija ili poleđina lista"); return Vrati(TipDokumenta.KopijaLista); }
            // v2.9.2 (3a.8): ime fajla kaže CIM, a strana ima sadržaj tovarnog lista (platilac „Frachtzahler …“, „CIM 6: …“, 13.3 prevoznici,
            // „List of wagons CIT 23“, „Tara:“) – sken čiji natpisi obrasca nisu pročitani („CIM za voz br. 262 ….pdf“: crno-beli sken, 2 natpisa)
            // je tovarni list, ne faktura (r9 navodi „Faktura/invoice“)
            if (ImeIma(CimImena) && !naslovSpiska && SadrzajTovarnogLista(t) >= 3) { nadjeno.Add("ime fajla i sadržaj tovarnog lista"); return Vrati(TipDokumenta.Cim); }
            // v3.3.7 (V3, UID 2682 / posao 3703: „T1-1.pdf“, „T1-2.pdf“ – brojevi kola sa tranzitne deklaracije upisani kao stavke teretnice): strana fajla
            // tranzitne / izvozne deklaracije (T1, T2, TAD, MRN, NCTS) nikad nije spisak kola – kola sa nje služe samo kao potvrda
            if (sidara < 8 && !ImeIma(SpisakImena) && !ImeIma(CimImena) && ImeIma("t1", "t-1", "t2", "t-2", "tad", "ncts", "mrn", "tmrn"))
            { nadjeno.Add("ime fajla tranzitne deklaracije – nije spisak kola"); return Vrati(TipDokumenta.TranzitnaDeklaracija); }
            if (sidara < 8 && !ImeIma(SpisakImena) && !ImeIma(CimImena) && ImeIma("ead", "vdd", "ex-a", "ecs", "izvozna deklaracija", "export declaration", "ausfuhr"))
            { nadjeno.Add("ime fajla izvozne deklaracije – nije spisak kola"); return Vrati(TipDokumenta.IzvoznaDeklaracija); }
            // v3.3.0 (D3): spisak sa masama po kolima pre fakture (podnožje „…invoice…cim…“ nije faktura)
            if (sidara < 8 && (WykazWagonow(s.Tekst).Count >= 1 || (KolaSaMasama(s.Tekst) >= 3 && ImeIma("invoice", "faktura", "rechnung", "cim", "cuv")))) { nadjeno.Add("brojevi kola sa masama – spisak kola (ne faktura)"); return Vrati(TipDokumenta.SpisakKola); }
            // v3.5.0 (R-L574, UID 1305 „4255_001.pdf“ str. 5): izvozni prateći dokument po novom obrascu EU (podaci „[13 02]“, „Ausfuhrzollstelle“,
            // „Art der Anmeldung … EX A“) sa MRN-om je izvozna deklaracija i kada sadrži „In Rechnung gestellter Gesamtbetrag“ (nije faktura)
            if (sidara < 8 && mrn && Ima("ausfuhrzollstelle", "ausgangszollstelle", "art der anmeldung", "customs office of export", "customs office of exit", "carinarnica izvoza"))
            { nadjeno.Add("izvozni prateći dokument (carinarnica izvoza i MRN)"); return Vrati(TipDokumenta.IzvoznaDeklaracija); }
            // Faktura pre EUR.1: "Invoice / Purchase Contract / Total" je faktura i kada sadrži "EUR" i broj; reči samo kao cele reči
            var fakturaZnaci = new[] { "purchase contract", "shipment method", "payment terms", "total", "amount", "price" }.Count(x => t.Contains(" " + x));
            if (Rec("invoice", "inovice", "faktura", "rechnung", "facture", "factura", "proforma") || Ima("racun br", "commercial invoice") || fakturaZnaci >= 2)
            { if (fakturaZnaci >= 2) nadjeno.Add(fakturaZnaci + " oznaka fakture"); return Vrati(TipDokumenta.Faktura); }
            // EUR.1 samo po natpisu uverenja o kretanju robe (ne po "EUR" + "1" iz zaglavlja tabele)
            if (Ima("movement certificate", "uverenje o kretanju robe", "warenverkehrsbescheinigung", "certificat de circulation")) return Vrati(TipDokumenta.Eur1);
            if (Ima("export accompanying document", "izvozni prateci", "prateci izvozni", "ausfuhrbegleitdokument", "izvozna deklaracija", "export declaration"))
                return Vrati(TipDokumenta.IzvoznaDeklaracija);
            if (Ima("transit accompanying document", "tranzitni prateci", "prateci tranzitni", "versandbegleitdokument", "transit declaration") && mrn)
                return Vrati(TipDokumenta.TranzitnaDeklaracija);
            if (Ima("entry summary declaration", "jedinstvena carinska isprava")) return Vrati(TipDokumenta.DrugaCarinska);
            if (spisakTekst && Ima("wagenliste", "spisak kola", "wagon list", "списак кола", "liste des wagons", "cit 23", "cit23") && sidara < 20) return Vrati(TipDokumenta.SpisakKola);

            // v3.4.0 (P2, UID 3882 „VDD.pdf“ – češki vývozní doprovodný doklad sa 29 brojeva kola i „29 vagon“, bez masa – upisan kao spisak kola 6712):
            // strana carinskog obrasca (MRN ili natpis izvozne / tranzitne deklaracije, EUR.1) bez masa po kolima nikad nije spisak kola
            // (R-L507, UID 1305: sam MRN bez natpisa samo na strani sa brojevima kola – inače strana ostaje na ranijim pravilima: CMR, najava, ostalo)
            if (sidara < 8 && KolaSaMasama(s.Tekst) < 3 && ((mrn && BrojKolaNaStrani(s.Tekst) >= 3) || Ima("druh prohlaseni", "vyvozce", "vystupni celni urad", "export accompanying document", "ausfuhrbegleitdokument",
                    "izvozni prateci", "prateci izvozni", "versandbegleitdokument", "transit accompanying document", "movement certificate")))
            {
                nadjeno.Add("carinski obrazac (MRN / izvozna ili tranzitna deklaracija) bez masa po kolima – nije spisak kola");
                if (Ima("movement certificate", "uverenje o kretanju robe", "warenverkehrsbescheinigung")) return Vrati(TipDokumenta.Eur1);
                return Vrati(Ima("transit accompanying document", "tranzitni prateci", "prateci tranzitni", "versandbegleitdokument") ? TipDokumenta.TranzitnaDeklaracija : TipDokumenta.IzvoznaDeklaracija);
            }
            // v3.1 (3.0.6 tačka 2.4, UID 027 „CUV … ex256.pdf“ str. 3–7): strana bez natpisa obrasca sa više brojeva kola i kolonama spiska
            // („PROG. MARCATURA TIPO ASSI … TARA“, „TOTALE DISTINTA“) je spisak kola, ne nov tovarni list – i kada ime fajla kaže CUV/CIM
            var kolaNaStrani = BrojKolaNaStrani(s.Tekst);
            if (sidara < 8 && ((kolaNaStrani >= 3 && (spisakTekst || Ima("marcatura", "distinta"))) || (kolaNaStrani >= 6 && Ima("tara", "wagon", "wagen", "kola", "vagon", "peso", "netto", "masa"))))
            { nadjeno.Add(kolaNaStrani + " brojeva kola na strani – spisak kola"); return Vrati(TipDokumenta.SpisakKola); }

            // v3.3.0 (D3, UID 1647 str. 4–8 „faktura“ po imenu „CIM+MRN+INVOICE“): redovi „broj kola + mase po kolima“ (poljski Wykaz wagonów) su spisak kola
            // i kada se na strani ili u imenu fajla pominju „invoice“ ili „cim“ – sadržaj ima prednost nad imenom fajla
            if (sidara < 8 && WykazWagonow(s.Tekst).Count >= 1) { nadjeno.Add("redovi spiska kola sa masama (Wykaz wagonów)"); return Vrati(TipDokumenta.SpisakKola); }
            // v3.3.2 (E1): teretnica stranog prevoznika (HŽ) je spisak kola – ime fajla „Teretnica“ nije dovoljno za interni KP obrazac
            if (sidara < 8 && TeretnicaPrevoznika(s.Tekst).Count >= 2) { nadjeno.Add("teretnica prevoznika (broj kola, serija, osovine, dužina, tara, neto)"); return Vrati(TipDokumenta.SpisakKola); }
            if (sidara < 8 && KolaSaMasama(s.Tekst) >= 3 && ImeIma("invoice", "faktura", "rechnung", "cim", "cuv")) { nadjeno.Add("brojevi kola sa masama – spisak kola"); return Vrati(TipDokumenta.SpisakKola); }

            // ---- ime fajla: samo kada sadržaj strane nije dao rezultat
            var poImenu = ExcelCitac.TipPoImenu(fajl);
            // v3.3.8 (R-L364): „Instrukcie“ u imenu fajla ne čini uputstvo od obrasca CIM/CUV sa sidrima
            if (poImenu == TipDokumenta.Uputstvo && formaCim && sidara >= 8) poImenu = null;
            if (poImenu != null) { nadjeno.Add("ime fajla"); return Vrati(poImenu); }
            if (ImeIma("vdd", "ead", "izvoz", "export", "ex-a", "exa", "ecs")) return Vrati(TipDokumenta.IzvoznaDeklaracija);
            if (ImeIma("t1", "t-1", "tad", "t2", "ncts")) return Vrati(TipDokumenta.TranzitnaDeklaracija);
            if (ImeIma("ens", "jci")) return Vrati(TipDokumenta.DrugaCarinska);
            if (ImeIma("fv", "faktura", "invoice", "rechnung")) return Vrati(TipDokumenta.Faktura);
            if (ImeIma("eur1", "eur.1", "eur 1")) return Vrati(TipDokumenta.Eur1);

            if (ImeIma(SpisakImena) && !formaCim) return Vrati(TipDokumenta.SpisakKola);
            if (formaCim && sidara >= 8 && !(spisakTekst && sidara < 15 && !Ima("frachtbrief cim", "consignment note", "tovarni list", "товарни лист"))) return Vrati(TipDokumenta.Cim);
            if (spisakTekst && Ima("wagenliste", "spisak kola", "wagon list", "списак кола", "liste des wagons", "cit 23", "cit23") && sidara < 20 && !ImeIma(CimImena)) return Vrati(TipDokumenta.SpisakKola);
            if (ImeIma(CimImena) && s.Reci.Count >= 20) return Vrati(TipDokumenta.Cim); // elektronski ispis bez odštampanih naziva rubrika
            if (spisakTekst) return Vrati(TipDokumenta.SpisakKola);

            if (Ima("export accompanying document", "izvozni prateci", "prateci izvozni", "ausfuhrbegleitdokument", "izvozna deklaracija", "export declaration", "declaration d export")
                || ImeIma("vdd", "ead", "izvoz", "export", "ex-a", "exa")) return Vrati(TipDokumenta.IzvoznaDeklaracija);
            if ((Ima("transit accompanying document", "tranzitni prateci", "prateci tranzitni", "versandbegleitdokument", "transit declaration") && mrn)
                || ImeIma("t1", "t-1", "tad", "t2")) return Vrati(TipDokumenta.TranzitnaDeklaracija);
            if (Ima("entry summary declaration", "jedinstvena carinska", "customs declaration", "carinska deklaracija") || ImeIma("ens", "jci")) return Vrati(TipDokumenta.DrugaCarinska);
            if (Ima("certificate of origin", "uverenje o poreklu", "ursprungszeugnis")) return Vrati(TipDokumenta.UverenjeOPoreklu);
            if (Ima("dodatni list", "additional sheet", "zusatzblatt", "erganzungsblatt", "feuille complementaire") || ImeIma("dodatni")) return Vrati(TipDokumenta.DodatniList);
            if (Ima("certificate", "sertifikat", "zertifikat", "certifikat")) return Vrati(TipDokumenta.Sertifikat);
            if (Ima("k-200", "kol-65", "teretnica")) return Vrati(TipDokumenta.Interni);
            if (Ima("najava", "наява", "announcement")) return Vrati(TipDokumenta.Najava);
            nadjeno.Clear();
            return Vrati(TipDokumenta.Ostalo);
        }

        /// <summary>Reči natpisa obrasca koje OCR često delimično pokvari („Frachtbrlef“, „Wagenbnef“, „Fuvarleve!“).</summary>
        private static readonly string[] NatpisObrascaReci = { "frachtbrief", "wagenbrief", "fuvarlevel", "frachtbriefdoppel" };

        /// <summary>
        /// v2.8.4: strana liči na obrazac CIM/CUV – opis zašto (za napomenu ručne provere), ili null: bar 8 natpisa rubrika, delimično
        /// pročitan natpis obrasca (reč do 2 slova razlike), ili poznat šablon poravnat po okviru i brojevima rubrika (uz bar 3 natpisa).
        /// </summary>
        private string LiciNaObrazac(Strana s)
        {
            var sidara = sablon.BrojSidara(s.Reci);
            // v2.9.2 (3.1b): reči koje liče na natpise rubrika nisu dovoljne (opšti uslovi prodaje, carinske strane) – potreban je
            // natpis obrasca, mreža rubrika (šablon) ili vrlo mnogo natpisa
            if (sidara >= 40) return sidara + " natpisa rubrika";
            var t = " " + TekstUtil.Kljuc(s.Tekst) + " ";
            if (CimKljucevi.Any(k => t.Contains(" " + TekstUtil.Kljuc(k) + " "))) return "natpis obrasca";
            var natpis = Regex.Matches(t, @"\p{L}{8,}").Cast<Match>().Select(m => m.Value)
                .FirstOrDefault(w => NatpisObrascaReci.Any(k => Math.Abs(w.Length - k.Length) <= 2 && TekstUtil.Rastojanje(w, k) <= 2));
            if (natpis != null) return "delimično pročitan natpis obrasca „" + natpis + "“";
            if (sidara >= 3 && s.Raster != null && sablon.Rasporedi(s.Reci, s.Raster) is CimSablon.Rezultat pr && pr.Poravnato) return "okvir i brojevi rubrika obrasca " + pr.Obrazac.Id;
            return null;
        }

        /// <summary>Šifra stanice UIC sa kontrolnom cifrom: zemlja (2 cifre) + stanica (5 cifara) + „-k“ („72 16513-4“, „83 05319-9“).</summary>
        internal static readonly Regex SifraStaniceUic = new Regex(@"(?<![\d.,/])\d{2}\s?\d{5}\s?-\s?\d(?![\d.,/])");

        /// <summary>Broj različitih brojeva kola (12 cifara, „33 84 0764 340-6“, „3384 0764 340-6“) u tekstu strane.</summary>
        /// <summary>
        /// v3.3.0 (D2, UID 1647): red poljskog spiska kola „Wykaz wagonów“ (PKP Cargo): „rb 2151 2469450 0 osi neto tara bruto …“ – broj kola je 11 cifara
        /// (4 + 7) a kontrolna cifra u susednoj koloni („0“): 21 51 2469 450-0; mase su u kg (neto + tara = bruto).
        /// </summary>
        internal static readonly Regex WykazRed = new Regex(@"(?<![\d.,])(?<rb>\d{1,3})\s+(?<a>\d{4})\s+(?<b>\d{7})\s+(?<k>\d)\s+(?<os>\d{1,2})\s+(?<n>\d{1,6})\s+(?<t>\d{4,6})\s+(?<br>\d{4,6})(?![\d.,])", RegexOptions.Compiled);

        /// <summary>v3.3.0 (D2): kola sa spiska „Wykaz wagonów“ – samo redovi sa ispravnom kontrolnom cifrom i neto + tara = bruto (± 2 kg).</summary>
        internal static List<KolaNaSpisku> WykazWagonow(string tekst)
        {
            var rez = new List<KolaNaSpisku>();
            foreach (Match m in WykazRed.Matches(tekst ?? ""))
            {
                var broj = m.Groups["a"].Value + m.Groups["b"].Value + m.Groups["k"].Value;
                if (!Baza.BrojKolaUic.KontrolnaIspravna(broj)) continue;
                double n = double.Parse(m.Groups["n"].Value), t = double.Parse(m.Groups["t"].Value), b = double.Parse(m.Groups["br"].Value);
                if (Math.Abs(n + t - b) > 2 || t < 8000 || t > 45000) continue;
                if (rez.Any(x => x.Broj == broj)) continue;
                rez.Add(new KolaNaSpisku { Broj = broj, Rb = int.Parse(m.Groups["rb"].Value), Osovine = int.TryParse(m.Groups["os"].Value, out var os) ? os : (int?)null, NetoKg = n, TaraKg = t, BrutoKg = b, Prazna = n == 0 });
            }
            return rez;
        }

        /// <summary>
        /// v3.3.2 (E1, UID 1703 „Teretnica 47591.pdf“): teretnica stranog prevoznika (HŽ „T e r e t n i c a“, kolone Broj vagona / Slovna serija / br. os. /
        /// Duž (m) / Tara (t) / Neto (t)) – red „01  33 87 393 8011 5 Res  4  19.9  23.2  39.0 …“. Broj kola 2-2-3-4-1 (i drugi rasporedi razmaka), mase u t.
        /// </summary>
        internal static readonly Regex TeretnicaRed = new Regex(@"(?m)^\s*(?<rb>\d{1,3})\s+(?<b>(?:\d[ \-]?){11}\d)\s+(?<se>\p{L}{1,8})\s+(?<os>\d{1,2})\s+(?<du>\d{1,2}[.,]\d{1,2})\s+(?<t>\d{1,2}[.,]\d{1,3})\s+(?<n>\d{1,3}[.,]\d{1,3})(?![\d])", RegexOptions.Compiled);

        /// <summary>v3.3.11 (V12, UID 3080 Kol65.pdf): red KOL-65 / K-200 – „RB broj kola TOV|PRA zemlja izvozna-stanica zemlja uvozna-stanica dokument težina“.</summary>
        /// code-review 3.3.11: zemlja je samo poznata šifra države (ISO 2/3 slova) – reč naziva stanice od 2–3 slova („NOVI SAD“) nije granica kolone.
        private const string Kol65Zemlja = @"(?:RS|SRB|HU|HUN|BG|BGR|RO|ROU|TR|TUR|MK|MKD|BA|BIH|HR|HRV|SI|SVN|SK|SVK|CZ|CZE|AT|AUT|DE|DEU|IT|ITA|PL|POL|GR|GRC|ME|MNE|AL|ALB|UA|UKR|CH|CHE|FR|FRA|NL|NLD|BE|BEL)";
        private static readonly Regex Kol65Red = new Regex(@"(?m)^\s*\d{1,3}\s+\d{11}-?\d\s+(?:PRA|TOV)\s+(?<z1>" + Kol65Zemlja + @")\s+(?<s1>\S.*?)\s+(?<z2>" + Kol65Zemlja + @")\s+(?<s2>\S.*?)\s+\d{5,8}\s+\d{1,3}[.,]\d{1,3}\s*$", RegexOptions.Compiled);

        private static readonly Regex Kol65Dokument = new Regex(@"(?:P\s?R\s?A|T\s?O\s?V)\b.*?\s(?<dok>\d{5,8})(?:\s+\d{1,3}(?:[.,]\d{1,3})?){1,3}\s*$", RegexOptions.Compiled);

        /// <summary>
        /// v3.3.14 (C3, R-L446, UID 3609): red KOL-65 / K-200 „RB broj kola TOV|PRA … dokument težina“ – NHM kola koji je broj iz kolone „Dokument“
        /// (ili njegov početak: 178200 → 1782) se briše. Vraća broj ispravljenih kola.
        /// </summary>
        internal static int Kol65DokumentNijeNhm(IList<KolaNaSpisku> kola, IEnumerable<string> redovi)
        {
            if (kola == null || kola.Count == 0) return 0;
            var lista = (redovi ?? Enumerable.Empty<string>()).Where(r => !string.IsNullOrWhiteSpace(r)).ToList();
            var n = 0;
            foreach (var k in kola)
            {
                var nhm = Regex.Replace(k.Nhm ?? "", @"\D", "");
                var broj = Regex.Replace(k.Broj ?? "", @"\D", "");
                if (nhm.Length < 4 || broj.Length < 11) continue;
                foreach (var red in lista)
                {
                    if (!Regex.Replace(red, @"\D", "").Contains(broj.Substring(0, 11))) continue;
                    var m = Kol65Dokument.Match(red.Trim());
                    if (m.Success && m.Groups["dok"].Value.StartsWith(nhm, StringComparison.Ordinal)) { k.Nhm = ""; n++; }
                    break;
                }
            }
            return n;
        }

        /// <summary>
        /// v3.8.4 (B3, posao 7284 – UID 4025): list u r21 samo upućuje na spisak („Siehe Wagenliste“), a RID roba je u redovima spiska. Pamte se redovi sa UN brojem;
        /// kola dobijaju Kemler/UN samo kada ceo spisak ima jedan par i on stoji uz svaka kola. UN pročitan samo jednom na spisku sa više kola se ne uzima (OCR, zaglavlje).
        /// </summary>
        internal static void RidSaSpiska(SpisakKola sp, IEnumerable<string> redovi)
        {
            var nadjeni = redovi.SelectMany(t => Regex.Matches(t ?? "", @"(?<![\w.,/])(X?\d{2,3})\s*,?\s*UN\s*,?\s*(\d{4})(?!\d)").Cast<Match>()
                                .Select(m => new { par = m.Groups[1].Value + "/" + m.Groups[2].Value, un = m.Groups[2].Value, red = t.Substring(m.Index).Trim() })).ToList();
            var sigurni = nadjeni.GroupBy(x => x.un).Where(g => g.Count() >= 2 || sp.Kola.Count <= 1).ToList();
            if (sigurni.Count == 0) return;
            sp.RidTekst = string.Join("\n", sigurni.SelectMany(g => g.Select(x => x.red).Distinct().Take(2)));
            if (nadjeni.Select(x => x.par).Distinct().Count() == 1 && nadjeni.Count >= sp.Kola.Count)
                foreach (var k in sp.Kola.Where(k => string.IsNullOrEmpty(k.KemlerUn))) k.KemlerUn = nadjeni[0].par;
        }

        /// <summary>v3.3.11 (V12): izvozna (otpravna) i uvozna (uputna) stanica KOL-65 / K-200 – najčešći par u bar 2 reda kola; inače prazno.</summary>
        internal static (string otp, string up) Kol65Stanice(string tekst)
        {
            tekst = tekst ?? "";
            if (!Regex.IsMatch(tekst, @"(?i)izvozna\s+stanica\s+uvozna\s+stanica|\bKOL\s?-?\s?65\b|\bK\s?-?\s?200\b") || !Regex.IsMatch(tekst, @"(?i)izvozna\s+stanica")) return ("", "");
            var parovi = Kol65Red.Matches(tekst).Cast<Match>().Select(m => (Regex.Replace(m.Groups["s1"].Value, @"\s+", " ").Trim(), Regex.Replace(m.Groups["s2"].Value, @"\s+", " ").Trim()))
                .Where(p => p.Item1.Length >= 2 && p.Item2.Length >= 2).GroupBy(p => p).OrderByDescending(g => g.Count()).ToList();
            if (parovi.Count == 0 || parovi[0].Count() < 2) return ("", "");
            return parovi[0].Key;
        }

        /// <summary>v3.3.11 (V4, UID 2889 / posao 4052): red italijanske FS „distinta“ – PROG. MARCATURA TIPO ASSI LUNGHEZZA LIMITE TARA NETTO TOTALE (mase u t).</summary>
        internal static readonly Regex FsDistintaRed = new Regex(@"(?m)^\s*(?<rb>\d{1,3})\s+(?<b>\d{12})\s+(?<tip>[A-Z])\s+(?<os>\d{1,2})\s+(?<du>\d{1,2}(?:,\d{1,2})?)\s+(?<lim>\d+)\s+(?<t>\d{1,3}\.\d{3})\s+(?<n>\d{1,3}\.\d{3}|0)\s+(?<br>\d{1,3}\.\d{3})(?!\d)", RegexOptions.Compiled);

        /// <summary>
        /// v3.3.11 (V4): kola sa FS distinte (tekst PDF-a, zaglavlje se ponavlja pre svakih kola, NHM u posebnom redu ispod „MERCE CONT.“) – ispravna kontrolna cifra,
        /// tara 8–45 t, neto + tara = totale; red zbira „CARRI PESO DICHIARATO … TARA PESO LORDO“ je u kg („565080.0“).
        /// </summary>
        internal static List<KolaNaSpisku> FsDistinta(string tekst, out double? ukTaraKg, out double? ukBrutoKg)
        {
            ukTaraKg = null; ukBrutoKg = null;
            var rez = new List<KolaNaSpisku>();
            var t0 = tekst ?? "";
            if (t0.IndexOf("MARCATURA", StringComparison.OrdinalIgnoreCase) < 0 || t0.IndexOf("TARA", StringComparison.OrdinalIgnoreCase) < 0) return rez;
            double D(string v) => double.Parse(v.Replace(',', '.'), CultureInfo.InvariantCulture);
            var redovi = FsDistintaRed.Matches(t0).Cast<Match>().ToList();
            for (int i = 0; i < redovi.Count; i++)
            {
                var m = redovi[i];
                var broj = m.Groups["b"].Value;
                if (!Baza.BrojKolaUic.KontrolnaIspravna(broj) || rez.Any(x => x.Broj == broj)) continue;
                var ta = D(m.Groups["t"].Value) * 1000; var n = m.Groups["n"].Value == "0" ? 0 : D(m.Groups["n"].Value) * 1000; var br = D(m.Groups["br"].Value) * 1000;
                var os = int.Parse(m.Groups["os"].Value); var du = D(m.Groups["du"].Value);
                if (ta < 8000 || ta > 45000 || Math.Abs(ta + n - br) > 2 || os < 2 || os > 12) continue;
                var k = new KolaNaSpisku { Broj = broj, Rb = int.Parse(m.Groups["rb"].Value), Osovine = os, TaraKg = ta, NetoKg = n, BrutoKg = br, Prazna = n == 0, Natovarena = n > 0 };
                if (du >= 5 && du <= 50) { k.DuzinaM = du; k.DuzinaIzvor = "spisak"; }
                // NHM: prvi broj od 4–6 cifara posle reda kola (ispod „MERCE CONT.“), pre sledećih kola
                var kraj = i + 1 < redovi.Count ? redovi[i + 1].Index : t0.Length;
                var nhm = Regex.Match(t0.Substring(m.Index + m.Length, kraj - m.Index - m.Length), @"MERCE[^\n]*\n\s*(?<h>\d{4,6})(?!\d)");
                if (nhm.Success) k.Nhm = nhm.Groups["h"].Value;
                rez.Add(k);
            }
            var z = Regex.Match(t0, @"CARRI\s+PESO DICHIARATO[^\n]*\n\s*(?<c>\d+)\s+[\d.]+\s+[\d.]+\s+[\d.]+\s+(?<tara>\d+(?:\.\d)?)\s+(?<lordo>\d+(?:\.\d)?)(?!\d)");
            if (z.Success)
            {
                ukTaraKg = double.Parse(z.Groups["tara"].Value, CultureInfo.InvariantCulture);
                ukBrutoKg = double.Parse(z.Groups["lordo"].Value, CultureInfo.InvariantCulture);
            }
            return rez;
        }

        /// <summary>v3.3.2 (E1): kola sa teretnice stranog prevoznika – samo redovi sa ispravnom kontrolnom cifrom, tara 8–45 t, osovine 2–12, dužina 5–50 m.</summary>
        internal static List<KolaNaSpisku> TeretnicaPrevoznika(string tekst)
        {
            var rez = new List<KolaNaSpisku>();
            double D(string v) => double.Parse(v.Replace(',', '.'), CultureInfo.InvariantCulture);
            foreach (Match m in TeretnicaRed.Matches(tekst ?? ""))
            {
                var broj = Regex.Replace(m.Groups["b"].Value, @"\D", "");
                if (broj.Length != 12 || !Baza.BrojKolaUic.KontrolnaIspravna(broj) || rez.Any(x => x.Broj == broj)) continue;
                var os = int.Parse(m.Groups["os"].Value); var du = D(m.Groups["du"].Value); var t = D(m.Groups["t"].Value) * 1000; var n = D(m.Groups["n"].Value) * 1000;
                if (os < 2 || os > 12 || du < 5 || du > 50 || t < 8000 || t > 45000 || n > 100000) continue;
                rez.Add(new KolaNaSpisku { Broj = broj, Rb = int.Parse(m.Groups["rb"].Value), Serija = m.Groups["se"].Value, Osovine = os, DuzinaM = du, DuzinaIzvor = "spisak",
                    TaraKg = t, NetoKg = n, BrutoKg = t + n, Prazna = n == 0 });
            }
            return rez;
        }

        /// <summary>v3.3.3 (B): red CIT 23 – [RB] broj kola (12 cifara, razmaci/crtica) … [plombe 4 cifre …] tri mase u t sa tri decimale na kraju reda.</summary>
        internal static readonly Regex Cit23Red = new Regex(@"(?m)^\s*(?:(?<rb>\d{1,3})\s+)?(?<b>(?:\d[ \-]?){11}\d)(?![\d])(?<sred>.*?)(?<m1>\d{1,3}[.,]\d{3})\s+(?<m2>\d{1,3}[.,]\d{3})\s+(?<m3>\d{1,3}[.,]\d{3})\s*$", RegexOptions.Compiled);

        /// <summary>v3.3.11 (V10, UID 3049 „Prahovo br.2.pdf“): red CIT 23 sa masama u kg i razmakom za hiljade („51 900   22 900   74 800“).</summary>
        /// R-L415 (skan UID 3049/3288 str. 2): OCR stavlja broj kola u jedan red, a mase u sledeći, i ponekad izgubi razmak za hiljade („51950“) –
        /// mase smeju da budu u prvom sledećem redu (samo tri mase u tom redu), a broj sa razmakom ili bez njega (4–6 cifara).
        internal static readonly Regex Cit23RedKg = new Regex(@"(?m)^[ \t]*(?:(?<rb>\d{1,3})[ \t]+)?(?<b>(?:\d[ \-]?){11}\d)(?![\d])(?<sred>[^\n]*?)(?:\r?\n[ \t]*)?(?<!\d)(?<!\d )(?<m1>\d{1,3} ?\d{3})[ \t]+(?<m2>\d{1,3} ?\d{3})[ \t]+(?<m3>\d{1,3} ?\d{3})[ \t]*\r?$", RegexOptions.Compiled);

        /// <summary>
        /// v3.3.3 (B1–B3, UID 1726 CIT 23 „CIM ALRO 6.pdf“ str. 2): kola sa kucanog spiska CIT 23 – broj kola sa ispravnom kontrolnom cifrom i tri mase na kraju reda.
        /// Kolone po zaglavlju („Masa robe / Masse Lad.“ = neto, „Tara vagona / Tare Wg.“ = tara, „Bruto masa vag. / Brutto Wag.“ = bruto), uz proveru neto + tara = bruto
        /// (± 2 kg; inače se traži raspored koji je usklađen). Kolone plombi (3461, 3232 …) se nikad ne čitaju kao NHM ni kao mase. Red zbira (bez broja kola) važi samo
        /// kada je jednak zbiru kolona – i iznad tabele. NHM iz zaglavlja („NHM … 2818.20“) važi za sve redove.
        /// </summary>
        internal static List<KolaNaSpisku> Cit23Kola(string tekst, out (double? neto, double? tara, double? bruto) ukupno, out string nhmZaglavlja, out (double neto, double tara, double bruto)? zbirNejednak)
        {
            ukupno = (null, null, null); nhmZaglavlja = ""; zbirNejednak = null;
            var rez = new List<KolaNaSpisku>();
            var t = tekst ?? "";
            double T(string v) => double.Parse(v.Replace(',', '.'), CultureInfo.InvariantCulture) * 1000;
            // redosled kolona masa po zaglavlju (podrazumevano: neto, tara, bruto – CIT 23)
            int Poz(string rx) { var m = Regex.Match(t, rx, RegexOptions.IgnoreCase); return m.Success ? m.Index : -1; }
            var pN = Poz(@"masa robe|masse lad|ladungs|netto"); var pT = Poz(@"tara vagona|tare wg|(?<!\p{L})tara(?!\p{L})"); var pB = Poz(@"bruto masa|brutto wag|(?<!\p{L})brutt?o(?!\p{L})");
            var redosled = new[] { ("n", pN < 0 ? 0 : pN), ("t", pT < 0 ? 1 : pT), ("b", pB < 0 ? 2 : pB) }.OrderBy(x => x.Item2).Select(x => x.Item1).ToArray();
            var permutacije = new[] { new[] { 0, 1, 2 }, new[] { 1, 0, 2 }, new[] { 0, 2, 1 }, new[] { 2, 0, 1 }, new[] { 1, 2, 0 }, new[] { 2, 1, 0 } };
            (double n, double ta, double b)? Rasporedi(double[] v)
            {
                double M(string k) => v[Array.IndexOf(redosled, k)];
                if (Math.Abs(M("n") + M("t") - M("b")) <= 2) return (M("n"), M("t"), M("b"));
                // zaglavlje nije pročitano kako treba – raspored u kome je neto + tara = bruto i tara bar 8 t
                foreach (var pm in permutacije)
                    if (Math.Abs(v[pm[0]] + v[pm[1]] - v[pm[2]]) <= 2 && v[pm[1]] >= 8000) return (v[pm[0]], v[pm[1]], v[pm[2]]);
                return null;
            }
            foreach (Match m in Cit23Red.Matches(t))
            {
                var broj = Regex.Replace(m.Groups["b"].Value, @"\D", "");
                if (broj.Length != 12 || !Baza.BrojKolaUic.KontrolnaIspravna(broj) || rez.Any(x => x.Broj == broj)) continue;
                var r = Rasporedi(new[] { T(m.Groups["m1"].Value), T(m.Groups["m2"].Value), T(m.Groups["m3"].Value) });
                if (r == null) continue;
                var (n, ta, b) = r.Value;
                if (ta < 8000 || ta > 45000 || b > 130000) continue;
                rez.Add(new KolaNaSpisku { Broj = broj, Rb = int.TryParse(m.Groups["rb"].Value, out var rb) ? rb : rez.Count + 1, NetoKg = n, TaraKg = ta, BrutoKg = b, Prazna = n == 0 });
            }
            // v3.3.11 (V10): mase u kg sa razmakom za hiljade – vrednost je već u kg
            double Kg(string v) => double.Parse(Regex.Replace(v, @"\s", ""), CultureInfo.InvariantCulture);
            var kgRazmak = false;
            foreach (Match m in Cit23RedKg.Matches(t))
            {
                var broj = Regex.Replace(m.Groups["b"].Value, @"\D", "");
                if (broj.Length != 12 || !Baza.BrojKolaUic.KontrolnaIspravna(broj) || rez.Any(x => x.Broj == broj)) continue;
                var r = Rasporedi(new[] { Kg(m.Groups["m1"].Value), Kg(m.Groups["m2"].Value), Kg(m.Groups["m3"].Value) });
                if (r == null) continue;
                var (n, ta, b) = r.Value;
                if (ta < 8000 || ta > 45000 || b > 130000) continue;
                rez.Add(new KolaNaSpisku { Broj = broj, Rb = int.TryParse(m.Groups["rb"].Value, out var rb) ? rb : rez.Count + 1, NetoKg = n, TaraKg = ta, BrutoKg = b, Prazna = n == 0 });
                kgRazmak = true;
            }
            if (rez.Count == 0) return rez;
            // red zbira: tri mase bez broja kola (i iznad prvog reda – CIT 23 Zvornik Novi), usklađen sam sa sobom i bar 1,5× veći od mase jednih kola;
            // važi kao „Ukupno“ samo kada je jednak zbiru kolona (± 0,5 %), inače je znak nepotpunog spiska (B4)
            double sn = rez.Sum(k => k.NetoKg ?? 0), st = rez.Sum(k => k.TaraKg ?? 0), sb = rez.Sum(k => k.BrutoKg ?? 0);
            bool Isto(double a, double c) => Math.Abs(a - c) <= 0.005 * Math.Max(a, c);
            foreach (Match m in Regex.Matches(t, @"(?m)^[^\d\n]*(?<a>\d{1,4}[.,]\d{3})\s+(?<c>\d{1,4}[.,]\d{3})\s+(?<d>\d{1,4}[.,]\d{3})\s*$"))
            {
                var r = Rasporedi(new[] { T(m.Groups["a"].Value), T(m.Groups["c"].Value), T(m.Groups["d"].Value) });
                if (r == null || r.Value.b < 1.5 * rez.Max(k => k.BrutoKg ?? 0)) continue;
                if (Isto(r.Value.n, sn) && Isto(r.Value.ta, st) && Isto(r.Value.b, sb)) ukupno = (r.Value.n, r.Value.ta, r.Value.b);
                else zbirNejednak = (r.Value.n, r.Value.ta, r.Value.b);
                break;
            }
            // v3.3.11 (V10): red zbira u kg sa razmakom („TOTAL WEIGHT: 1 089 300   474 700   1 564 000“)
            if (kgRazmak && ukupno.neto == null && zbirNejednak == null)
                foreach (Match m in Regex.Matches(t, @"(?m)^[^\d\n]*(?<a>\d{1,3}(?: \d{3}){1,2})\s+(?<c>\d{1,3}(?: \d{3}){1,2})\s+(?<d>\d{1,3}(?: \d{3}){1,2})\s*$"))
                {
                    var r = Rasporedi(new[] { Kg(m.Groups["a"].Value), Kg(m.Groups["c"].Value), Kg(m.Groups["d"].Value) });
                    if (r == null || r.Value.b < 1.5 * rez.Max(k => k.BrutoKg ?? 0)) continue;
                    if (Isto(r.Value.n, sn) && Isto(r.Value.ta, st) && Isto(r.Value.b, sb)) ukupno = (r.Value.n, r.Value.ta, r.Value.b);
                    else zbirNejednak = (r.Value.n, r.Value.ta, r.Value.b);
                    break;
                }
            // NHM iz zaglavlja: „NHM“, pa u istom ili jednom od sledeća četiri reda (pre prvog reda kola) šifra „2818.20“ / „281820“
            var prviRed = Cit23Red.Match(t) is Match prvi && prvi.Success ? prvi.Index : Cit23RedKg.Match(t) is Match prviKg && prviKg.Success ? prviKg.Index : t.Length;
            var zaglavlje = t.Substring(0, Math.Max(0, prviRed));
            var nhm = Regex.Match(zaglavlje, @"NHM[^\n]*(?:\n[^\n]*){0,4}?(?<![\d.,])(?<h>\d{4}[.\s]?\d{2})(?![\d.,])");
            if (nhm.Success) nhmZaglavlja = Regex.Replace(nhm.Groups["h"].Value, @"\D", "");
            return rez;
        }

        /// <summary>v3.3.0 (D3): brojevi kola (ispravna kontrolna cifra) iza kojih u istom redu slede bar dve mase (4–6 cifara ili t sa decimalama).</summary>
        internal static int KolaSaMasama(string tekst)
        {
            var n = 0;
            foreach (var red in (tekst ?? "").Split('\n'))
                foreach (Match m in Regex.Matches(red, @"(?<![\d+/])(?:\d[ \-]?){11}\d(?!\d)"))
                {
                    if (!Baza.BrojKolaUic.KontrolnaIspravna(Regex.Replace(m.Value, @"\D", ""))) continue;
                    var ostatak = red.Substring(m.Index + m.Length);
                    if (Regex.Matches(ostatak, @"(?<![\d.,])(?:\d{4,6}|\d{1,3}[.,]\d{1,3})(?![\d])").Count >= 2) n++;
                }
            return n;
        }

        // v3.3.4 (registar R-L230, UID 1764 str. 3): razmak unutar broja kola nikad nije prelom reda – „3600⏎3175 4960 048-2“ (tara kontejnera iz reda iznad)
        // nije broj kola i ne sme da „pojede“ pravi broj
        internal static int BrojKolaNaStrani(string tekst) =>
            Regex.Matches(tekst ?? "", @"(?<!\d)\d{2}[ \t]?\d{2}[ \t]?\d{4}[ \t]?\d{3}[ \t]?-?[ \t]?\d(?!\d)").Cast<Match>().Select(m => Regex.Replace(m.Value, @"\D", "")).Distinct().Count();

        /// <summary>Zaglavlja kolona spiska kola CIT 23 (svaka grupa se broji jednom).</summary>
        private static readonly string[][] KoloneSpiska =
        {
            new[] { "wagen nr", "wagennr", "wagen nummer", "kola br", "wagon no", "wagon nr" },
            new[] { "nhm" },
            new[] { "tara", "eigenmasse", "eigengewicht" },
            new[] { "bruto", "brutto", "bruttomasse", "gross" },
            new[] { "lfd. nr", "lfd nr", "redni broj", "r. br" },
        };

        /// <summary>
        /// v2.8.4 (1): nastavak spiska kola CIT 23 – bar 3 grupe zaglavlja kolona („Wagen Nr“, „NHM“, „Tara/Eigenmasse“, „Bruto/Brutto“,
        /// „Lfd. Nr“) ili red zbirova „Σ 112 … 1.884.000 / 563.150 / 2.447.150“ uz bar 2 grupe zaglavlja.
        /// </summary>
        internal static bool NastavakSpiska(string tekst, out string opis)
        {
            opis = null;
            var t = " " + TekstUtil.Kljuc(tekst ?? "") + " ";
            var grupa = KoloneSpiska.Count(g => g.Any(k => t.Contains(k)));
            // red zbirova: „Σ“ (OCR/tekst: „S“, „∑“, „E“) pa broj kola i bar dve mase sa tačkama hiljada
            var zbir = Regex.IsMatch(tekst ?? "", @"(?m)^\s*[ΣS∑E]\s+\d{1,4}\s+\d{1,3}(?:[.,]\d{3})+(?:\s+\d{1,3}(?:[.,]\d{3})+){1,}");
            if (grupa >= 3) { opis = "nastavak spiska kola (" + grupa + " zaglavlja kolona CIT 23" + (zbir ? ", red zbirova Σ" : "") + ")"; return true; }
            if (zbir && grupa >= 2) { opis = "nastavak spiska kola (red zbirova Σ)"; return true; }
            return false;
        }

        /// <summary>Neprepoznata strana je nastavak carinske deklaracije samo ako i sama liči na carinski dokument (polja "[18 06]", MRN, specifikacija…).</summary>
        private static bool LiciNaCarinsku(Strana s)
        {
            var t = " " + TekstUtil.Kljuc(s.Tekst) + " ";
            return Regex.IsMatch(s.Tekst, @"\[\s?\d{2}\s?\d{2}\s?[\]\}\)]") || MrnUTekstu.IsMatch(s.Tekst.ToUpperInvariant())
                   || new[] { "deklarac", "carin", "specifikacij", "dodatni list", "customs", "zoll" }.Any(k => t.Contains(k));
        }

        // v3.8.0 (B4): identifikacija pošiljke (r62) u OCR tekstu strane – „75 08542-3 0075 00368-4“ (zemlja, stanica, preduzeće, broj otpravljanja)
        private static readonly Regex R62UTekstu = new Regex(@"(?<![\d-])(\d{2})[ \t]{1,3}(\d{5}[ \t]?-?[ \t]?\d)[ \t]{1,3}(\d{4})[ \t]{1,3}(\d{5}[ \t]?-?[ \t]?\d)(?![\d-])", RegexOptions.Compiled);
        private static readonly Regex BrojKolaUTekstu = new Regex(@"(?<![\d-])(?:\d[ -]?){11}\d(?![\d-])", RegexOptions.Compiled);
        private static readonly Regex ReciObrascaLista = new Regex(@"(?i)\b(CIM|CUV|Frachtbrief|Lettre de voiture|Lettera di vettura|Tovarni list|Товарителница|Товарни лист|Vagonski list|Wagenbrief|Consignment note|Hamule)\b", RegexOptions.Compiled);

        /// <summary>
        /// v3.8.0 (B4): strane skena koje idu na predčitanje – OCR strana sa rečima obrasca lista i r62 koja se nije pojavila na ranijoj strani (primerak iste r62
        /// se ne šalje, B1 2.12.); samo kada takvih strana ima bar 3 (sken više listova istog voza), inače prazno – ponašanje kao ranije.
        /// </summary>
        internal static List<int> StraneZaPredcitanje(IEnumerable<Strana> strane)
        {
            var kljucevi = new HashSet<string>(StringComparer.Ordinal);
            var l = new List<int>();
            // v3.8.1 (N64, 4466: str. 1, 8, 11, 16): strane lista bez čitljivog ključa – idu na predčitanje samo kada u skenu nema nijednog primerka (svaki ključ
            // je drugi list), inače ostaju za redovno čitanje kao do sada
            var bezKljuca = new List<int>();
            var imaPrimeraka = false;
            foreach (var s in strane ?? Enumerable.Empty<Strana>())
            {
                if (s == null || s.Izvor != IzvorTeksta.Ocr || s.KopijaIzTeksta || s.Reci.Count < 30) continue;
                var t = s.Tekst ?? "";
                if (!ReciObrascaLista.IsMatch(t)) continue;
                // ključ lista: r62 u jednom redu, inače prvi broj kola sa ispravnom UIC kontrolnom cifrom (TCDD obrazac 4466: r62 nije u jednom redu, list = jedna kola)
                var m = R62UTekstu.Match(t);
                var kljuc = m.Success ? "r62:" + Regex.Replace(m.Value, @"\D", "")
                    : BrojKolaUTekstu.Matches(t).Cast<Match>().Select(x => Regex.Replace(x.Value, @"\D", "")).FirstOrDefault(x => Baza.BrojKolaUic.KontrolnaIspravna(x)) is string k ? "kola:" + k : null;
                if (kljuc == null) { bezKljuca.Add(s.Broj); continue; }
                if (kljucevi.Add(kljuc)) l.Add(s.Broj); else imaPrimeraka = true;
            }
            // v3.8.1 (M10, 4552: tri skena po 17 strana, listovi čekaju API 20–25 s jedan za drugim): i sken sa dva različita lista
            if (l.Count < 2) return new List<int>();
            return imaPrimeraka || bezKljuca.Count > l.Count ? l : l.Concat(bezKljuca).OrderBy(x => x).ToList();
        }

        private void Predcitanje(Prilog p, List<Strana> strane)
        {
            if (Api == null || !ApiPrvoNaSkenu || p?.Sadrzaj == null || p.IzWorda || PdfStrane.RokIstekao) return;
            var brojevi = StraneZaPredcitanje(strane);
            if (brojevi.Count == 0) return;
            var sat = System.Diagnostics.Stopwatch.StartNew();
            var ime = Path.GetFileName(p.Naziv ?? "");
            var zahtevi = brojevi.Select(b => strane.First(x => x.Broj == b)).Select(s => ((Func<byte[]>)(() => SlikaZaApi(p, s)), ime + ", str. " + s.Broj)).ToList();
            var poslato = Api.Predcitaj(zahtevi, 5);
            log?.Info("  " + ime + ": predčitanje API-ja (B4) – " + brojevi.Count + " str. listova, poslato " + poslato + " (ostalo iz keša), " + (int)sat.Elapsed.TotalSeconds + " s");
        }

        internal RezultatPriloga Klasifikuj(Prilog p, List<Strana> strane)
        {
            var rez = new RezultatPriloga();
            var napomene = new List<string>();
            var primerci = new List<Primerak>();
            // v3.3.7 (K14): broj sidara šablona po kom je list pročitan – kod istog lista u dva obrasca važi čitanje sa više sidara
            var sidaraLista = new Dictionary<Dokument, int>();
            // v3.3.11 (R-L414, UID 3288): primerak strane pročitane po drugom obrascu (K14) → dokument istog lista; njegovi primerci (str. 9 kao kopija str. 5)
            // idu uz taj list i kada se po broju otpravljanja (OCR „06903“ ↔ „069035“) ne poklapaju sa prvom stranom lista
            var dokPrimerka = new Dictionary<Primerak, Dokument>();
            // v3.5.0 (R-L561, PRAHOVO08 str. 9): otisak lista po lokalnom OCR-u PRE API-ja – posle D3.4 API menja vrednosti prve strane, pa se
            // OCR-om pročitan primerak poredi i sa OCR otiskom (isti OCR na obe strane)
            var ocrPrimerci = new Dictionary<Primerak, Dokument>();
            int rb = 0;
            Dokument prethodni = null;
            string prethodniTip = null;
            var redoviSpiska = new List<Linija>();
            // v3.8.0 (B4): sken sa ≥ 3 različita lista – strane idu na API paralelno pre čitanja (rezultat ostaje isti, čitanje strane uzima odgovor iz keša)
            try { Predcitanje(p, strane); } catch (Exception ex) { PdfStrane.Oom(ex); }

            // v3.8.4 (B1, B2): bezbednosni listovi (SDS) – po naslovu i strukturi od 16 odeljaka; strane se ne čitaju kao drugi dokumenti (bez API-ja)
            var straneSds = new HashSet<int>();
            try
            {
                foreach (var (od, kraj, sds) in SdsCitac.Izdvoji(strane.Select(x => x.Tekst ?? "").ToList(), i => sablon.BrojSidara(strane[i].Reci) >= 20))
                {
                    var br = strane.Skip(od).Take(kraj - od + 1).Select(x => x.Broj).ToList();
                    foreach (var b in br)
                    {
                        straneSds.Add(b);
                        rez.Klase.Add(new KlasaStrane { Fajl = p.Naziv ?? "", Strana = b, Klasa = Klasifikator.Sds, Ocena = sds.Pouzdanost, Sigurna = sds.Odeljaka >= SdsCitac.MinOdeljaka, NijeListSigurno = true, Razlozi = { "naslov SDS-a i " + sds.Odeljaka + " od 16 odeljaka" } });
                    }
                    rez.Dokumenti.Add(new Dokument { Tip = TipDokumenta.Sds, Strane = br, Sds = sds, Izvor = p.IzWorda ? "word" : strane[od].Izvor == IzvorTeksta.Ocr ? "ocr" : "tekst", Opis = sds.Opis() });
                    rez.StraneOpis.Add("str." + br[0] + (br.Count > 1 ? "–" + br.Last() : "") + " sds (" + sds.Opis() + "; " + sds.Odeljaka + " odeljaka)");
                }
            }
            catch (Exception ex) { PdfStrane.Oom(ex); log?.Upozorenje("  SDS u prilogu " + p.Naziv + " nije pročitan: " + ex.Message); }

            foreach (var s in strane)
            {
                if (straneSds.Contains(s.Broj)) { prethodni = null; prethodniTip = null; continue; }
                if (!string.IsNullOrEmpty(s.Napomena)) napomene.Add("str. " + s.Broj + ": " + s.Napomena);
                if (s.Reci.Count < 5)
                {
                    rez.NeprocitaneStrane++;
                    napomene.Add("str. " + s.Broj + ": " + (s.Izvor == IzvorTeksta.Nema ? "bez teksta (sken koji OCR nije pročitao)" : "skoro prazna"));
                    prethodni = null; prethodniTip = null;
                    continue;
                }
                // v3.6.0 (A10): kopija lista / spiska koji je u mailu već pročitan iz teksta – zapisuje se, ne čita se kao list (bez API-ja, bez pravila)
                if (s.KopijaIzTeksta)
                {
                    rez.Dokumenti.Add(new Dokument { Tip = TipDokumenta.Ostalo, Strane = { s.Broj }, Izvor = "ocr", Opis = s.Napomena });
                    rez.StraneOpis.Add("str." + s.Broj + " kopija (tekstualni prilog istog maila, v3.6.0 A10)");
                    prethodni = null; prethodniTip = null;
                    continue;
                }
                var tip = TipStrane(s, p.Naziv, out var razlogTipa);
                // v3.3.11 (V10): tekst strane za dijagnozu (samo uz CIMPROVERA_DBG=1, %TEMP%)
                if (Environment.GetEnvironmentVariable("CIMPROVERA_DBG") == "1")
                    try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "cimdbg_tekst_" + Regex.Replace(p.Naziv ?? "", @"[^\w]", "_") + "_" + s.Broj + ".txt"), tip + "\n" + s.Tekst); } catch (IOException) { }
                // v2.8.4 (2): sken obrasca čiji natpisi rubrika nisu pročitani (svetlo zelena štampa; okrenut sken voza 258: „Vidi spisak
                // kola CIT 23“ i „Wagon list“ u r9 → po rečima „spisak kola“): ako se šablon CIM/CUV pouzdano poravna po okviru i
                // brojevima rubrika, strana je tovarni list. Samo kada tip nije utvrđen naslovom ili zaglavljem kolona i nema redova kola.
                // (uz to sadržaj obrasca: šifra stanice sa kontrolnom cifrom „72 16513-4“ iz r12/r17/r62 – tabela „Specifikacija prevoznih sredstava
                // uz rubriku 18 JCI“ ima linije i cifre koje liče na okvir i krugove, ali nema šifru stanice)
                if ((tip == TipDokumenta.SpisakKola || tip == TipDokumenta.Ostalo) && s.Izvor == IzvorTeksta.Ocr && s.Raster != null
                    && !razlogTipa.Contains("naslov spiska") && !razlogTipa.Contains("nastavak spiska") && BrojKolaNaStrani(s.Tekst) < 3
                    && (SifraStaniceUic.IsMatch(s.Tekst) || (rez.Dokumenti.LastOrDefault() is Dokument pd && TipDokumenta.JeTovarniList(pd.Tip) && pd.Strane.Contains(s.Broj - 1))))
                {
                    var pr = sablon.Rasporedi(s.Reci, s.Raster);
                    if (Environment.GetEnvironmentVariable("CIMPROVERA_DBG") == "1")
                    {
                        razlogTipa += " [šablon: " + pr.Poravnanje?.Obrazac + " " + (pr.Poravnato ? "poravnato" : pr.Poravnanje?.Razlog) + "; krugova " + s.Raster.Krugovi().Count + ", usp " + s.Raster.Uspravne.Count + ", vod " + s.Raster.Vodoravne.Count + ", ugao " + s.Ugao + "]";
                        try { File.WriteAllBytes(Path.Combine(Path.GetTempPath(), "cimdbg_" + Regex.Replace(p.Naziv ?? "", @"[^\w]", "_") + "_" + s.Broj + ".png"), s.Slika); } catch { }
                    }
                    if (pr.Poravnato)
                    {
                        razlogTipa = "obrazac " + pr.Obrazac.Id + " prepoznat po okviru i brojevima rubrika (" + pr.Sidara + " sidara; po rečima: " + (razlogTipa.Length > 0 ? razlogTipa : tip) + ")";
                        tip = TipDokumenta.Cim;
                    }
                }
                // v3.3.0 (G, UID 1592 K501 u RTF-u: „spisak kola, cit-23“ → 0 kola → ostalo): domaći tovarni list K501 (Word/RTF/PDF sa tekstom) – polja po sadržaju
                // i rasporedu; strana koju je šablon prepoznao kao CIM (ZS-DOMACI, UID 1219) ostaje kako jeste
                if (tip != TipDokumenta.Cim && s.Izvor != IzvorTeksta.Ocr && K501Citac.BlokoviStrane(s) is var blK && K501Citac.Znaci(p.Naziv, blK) is string znK
                    && K501Citac.Procitaj(blK, p.Naziv, out var opisK) is CimList k501)
                {
                    k501.RedniBroj = ++rb; k501.StranaLista = s.Broj;
                    rez.StraneOpis.Add("str." + s.Broj + " cim (K501 – domaći tovarni list: " + znK + ")");
                    napomene.Add("str. " + s.Broj + ": K501 – " + string.Join("; ", opisK));
                    rez.Dokumenti.Add(new Dokument { Tip = TipDokumenta.Cim, Strane = { s.Broj }, Cim = { k501 }, Izvor = p.IzWorda ? "word" : "tekst", Opis = "domaći tovarni list K501" });
                    rez.Klase.Add(new KlasaStrane { Fajl = p.Naziv ?? "", Strana = s.Broj, Klasa = Klasifikator.K501, Ocena = 1, Sigurna = true, Razlozi = { "K501: " + znK } });
                    prethodni = null; prethodniTip = null;
                    continue;
                }
                rez.StraneOpis.Add("str." + s.Broj + " " + tip + " (" + (razlogTipa.Length > 0 ? razlogTipa + "; " : "") + s.SrednjaPouzdanost.ToString("0.00") + ")");
                // v3.5.0 (D3.1): jedinstveni klasifikator – ocena po zbiru znakova (pravila čitača, sadržaj, sidra, r62, kola, naslov/ime samo slabo)
                var ulazKl = new Klasifikator.Ulaz
                {
                    Tekst = s.Tekst ?? "", Zaglavlje = Zaglavlje(s, 0.2), Fajl = p.Naziv ?? "", TipPravila = tip, RazlogPravila = razlogTipa, Sidara = sablon.BrojSidara(s.Reci), PouzdanostOcr = s.SrednjaPouzdanost,
                    Format = s.Izvor == IzvorTeksta.Ocr ? (p.Vrsta == VrstaPriloga.Pdf ? "sken" : "slika") : p.IzWorda ? "word" : "pdf-tekst",
                    // naslov maila se ne daje: rezultat priloga se kešira po sadržaju priloga (isti prilog u drugom mailu = ista klasa)
                };
                var klasaStrane = Klasifikator.Oceni(ulazKl);
                klasaStrane.Strana = s.Broj;
                rez.Klase.Add(klasaStrane);
                // sigurna klasa sadržaja koja nije tovarni list (ugovor, dozvola, faktura, carinski, EUR.1, sertifikat, ponuda, plan, najava, K-200)
                var sigurnoNijeList = Klasifikator.SigurnoNijeList(klasaStrane, ulazKl.Sidara);
                // v3.2 (tačka 3): strana nesigurne vrste (liči na obrazac, OCR < 0,75) – vrsta preko API-ja; tovarni list po API-ju → napomena za ručnu proveru
                // v3.2.4 (F, „Zaduženje ID 1711 HROM…“): i strana koja liči na obrazac CIM/CUV (natpisi rubrika, okvir i brojevi rubrika) i kada je OCR
                // pouzdaniji i naslov maila ne pominje CIM; API CIM/CUV ≥ 0,90 → list iz rubrika API-ja (sa citatom), umesto ručne provere
                CimList apiList = null;
                ApiOdbacenaStrana apiOdbacena = null;
                var nesigurnaVrsta = tip == TipDokumenta.Ostalo && s.Izvor == IzvorTeksta.Ocr && s.SrednjaPouzdanost < 0.75 && sablon.BrojSidara(s.Reci) >= 3;
                // (UID 909 IMG_20261117_0026.pdf: „kopija ili poleđina lista“ bez tovarnog lista ispred, bez CIM u imenu fajla i pouzdan sken – ispod postaje
                // „ostalo“ uz ručnu proveru; poleđina koja se pripaja listu ispred ne ide na API)
                var kopijaBezLista = tip == TipDokumenta.KopijaLista && !rez.Dokumenti.Any(d => TipDokumenta.JeTovarniList(d.Tip)) && !ImeFajlaCim(p.Naziv)
                                     && !(s.Izvor == IzvorTeksta.Ocr && s.SrednjaPouzdanost < 0.75);
                if (Api != null && (tip == TipDokumenta.Ostalo || kopijaBezLista) && (nesigurnaVrsta || LiciNaObrazac(s) != null))
                    apiList = ApiVrstaStrane(p, s, napomene, out apiOdbacena);
                if (apiOdbacena != null)
                {
                    // v3.5.0 (D3.1): ocena sa znakom API-ja (vrsta i sigurnost) – zamenjuje ocenu bez API-ja za ovu stranu
                    ulazKl.ApiVrsta = apiOdbacena.Vrsta; ulazKl.ApiSigurnost = apiOdbacena.Pouzdanost;
                    var saApi = Klasifikator.Oceni(ulazKl); saApi.Strana = s.Broj;
                    rez.Klase[rez.Klase.Count - 1] = klasaStrane = saApi;
                    apiOdbacena.Klasa = saApi.Klasa; apiOdbacena.KlasaSigurna = (saApi.Sigurna || saApi.NijeListSigurno) && Klasifikator.NisuList.Contains(saApi.Klasa);
                    sigurnoNijeList = Klasifikator.SigurnoNijeList(saApi, ulazKl.Sidara);
                }
                if (apiList != null)
                {
                    // v3.5.0 (D3.1): API je stranu pročitao kao tovarni list (≥ 0,90, citat sa strane) – to je znak klasifikatora
                    rez.Klase[rez.Klase.Count - 1] = new KlasaStrane { Fajl = p.Naziv ?? "", Strana = s.Broj, Klasa = apiList.Obrazac == "CUV" ? Klasifikator.Cuv : Klasifikator.Cim, Ocena = 0.9, Sigurna = true,
                        Razlozi = { "API: tovarni list " + apiList.Obrazac + " (strana liči na obrazac)" } };
                    apiList.RedniBroj = ++rb;
                    rez.Dokumenti.Add(new Dokument { Tip = apiList.Obrazac == "CUV" ? TipDokumenta.Cuv : TipDokumenta.Cim, Strane = { s.Broj }, Cim = { apiList }, Izvor = "api",
                        Opis = "tovarni list " + apiList.Obrazac + " – pročitan preko API-ja (strana liči na obrazac, nije poravnata po šablonu)" });
                    prethodni = null; prethodniTip = null;
                    continue;
                }
                // v2.8.4 (1): niska pouzdanost OCR-a blokira zaključak „nema CIM-a“ samo za stranu čiji tip nije utvrđen po sadržaju
                // (ostalo, ili samo po imenu fajla: „JCI and CIM….pdf“) – spisak kola prepoznat po natpisu „CIT 23“ nije skriveni tovarni list
                if (s.Izvor == IzvorTeksta.Ocr && s.SrednjaPouzdanost < 0.75 && !TipDokumenta.JeTovarniList(tip) && tip != TipDokumenta.KopijaLista
                    && (tip == TipDokumenta.Ostalo || razlogTipa.Length == 0 || razlogTipa.Contains("ime")) && apiOdbacena == null && !NiskaBezZnacajaZaList(klasaStrane, p)
                    && !SlikaPotpisa(p, s.Tekst, sablon.BrojSidara(s.Reci))) rez.NisaPouzdanost.Add(s.Broj);
                // (v2.8.4: samo nepouzdan sken – pouzdano pročitana strana bez natpisa obrasca nije tovarni list, tačka 1.2)
                if (tip == TipDokumenta.Ostalo && s.Izvor == IzvorTeksta.Ocr && s.SrednjaPouzdanost < 0.75 && sablon.BrojSidara(s.Reci) >= 3 && apiOdbacena != null)
                    apiOdbacena.Napomena = "str. " + s.Broj + ": liči na CIM/CUV obrazac, ali nije pouzdano pročitana (OCR pouzdanost " + s.SrednjaPouzdanost.ToString("0.00") + ")";
                else if (tip == TipDokumenta.Ostalo && s.Izvor == IzvorTeksta.Ocr && s.SrednjaPouzdanost < 0.75 && sablon.BrojSidara(s.Reci) >= 3 && sigurnoNijeList)
                    // v3.5.0 (D3.1): klasifikator je siguran da strana nije tovarni list (naslov klase u zaglavlju) – bez ručne provere
                    rez.StraneOpis[rez.StraneOpis.Count - 1] += " – klasifikator: " + klasaStrane.Opis() + " – nije tovarni list, bez ručne provere";
                else if (tip == TipDokumenta.Ostalo && s.Izvor == IzvorTeksta.Ocr && s.SrednjaPouzdanost < 0.75 && sablon.BrojSidara(s.Reci) >= 3
                         && OdobrenjeCimClan6(s.Tekst) == null)   // v3.6.0 (R-L609): odobrenje po čl. 6 § 6 (Word, UID 1021) – dozvola, nije nepročitan list
                {
                    // Liči na CIM/CUV obrazac, ali OCR nije pročitao dovoljno naziva rubrika – ne sme da se zaključi "nema CIM-a".
                    rez.NeprocitaneStrane++;
                    napomene.Add("str. " + s.Broj + ": liči na CIM/CUV obrazac, ali nije pouzdano pročitana (OCR pouzdanost " + s.SrednjaPouzdanost.ToString("0.00") + ")");
                }

                // Kopija ili poleđina lista (natpisi rubrika bez naslova obrasca): pripaja se poslednjem tovarnom listu u fajlu;
                // nije faktura i nije prilog u r9. Bez lista ispred – čita se kao tovarni list.
                if (tip == TipDokumenta.KopijaLista)
                {
                    var list = rez.Dokumenti.LastOrDefault(d => TipDokumenta.JeTovarniList(d.Tip));
                    if (list != null)
                    {
                        list.Strane.Add(s.Broj); list.Opis += "; str. " + s.Broj + " kopija/poleđina lista";
                        prethodni = null; prethodniTip = null;
                        continue;
                    }
                    // v2.8.4 (1): bez lista ispred – tovarni list je samo strana sa obeležjima obrasca (natpis „Frachtbrief / Lettre de voiture /
                    // Tovarni list / Consignment note / Wagenbrief“ i brojevi rubrika). Natpisi koji samo liče na rubrike (zaglavlje tabele,
                    // „Masse“, „NHM“) nisu „neprepoznat CIM“. Izuzeci (oprez – list se ne sme prevideti): ime fajla CIM/CUV ili nepouzdan sken.
                    var nepouzdanSken = s.Izvor == IzvorTeksta.Ocr && s.SrednjaPouzdanost < 0.75;
                    if (!ImeFajlaCim(p.Naziv) && !nepouzdanSken)
                    {
                        tip = TipDokumenta.Ostalo;
                        rez.StraneOpis[rez.StraneOpis.Count - 1] = "str." + s.Broj + " ostalo (" + razlogTipa + " – bez natpisa obrasca, nije tovarni list; " + s.SrednjaPouzdanost.ToString("0.00") + ")";
                    }
                    else tip = TipDokumenta.Cim;
                }

                // Poleđina lista (računski odseci, preslikan tekst prednje strane) nije novi list i ne proverava se.
                if (tip != TipDokumenta.Cim && sablon.Obrasci.Poledjina(s.Tekst) != null && rez.Dokumenti.Any(d => TipDokumenta.JeTovarniList(d.Tip)))
                {
                    DodajPoledjinu(rez, s, napomene, sablon.Obrasci.Poledjina(s.Tekst));
                    prethodni = null; prethodniTip = null;
                    continue;
                }

                if (tip == TipDokumenta.Cim)
                {
                    var raspored = Rasporedi(p, s);
                    var izvor = s.Izvor == IzvorTeksta.Ocr ? "ocr" : "tekst";
                    if (!raspored.Poravnato)
                    {
                        var pol = sablon.Obrasci.Poledjina(s.Tekst);
                        if (pol != null)
                        {
                            DodajPoledjinu(rez, s, napomene, pol);
                            prethodni = null; prethodniTip = null;
                            continue;
                        }
                        // Drugi primerak istog (neprepoznatog) lista: strana sa nazivom primerka iza neprepoznatog lista iz istog fajla – nije novi list.
                        var primerakNep = NazivPrimerka(s);
                        var poslednji = rez.Dokumenti.LastOrDefault();
                        // (samo primerci 2–5; „Original“ može biti prvi primerak sledećeg lista)
                        if (primerakNep != null && !primerakNep.StartsWith("Original") && primerakNep != "Eredeti" && poslednji != null && TipDokumenta.JeTovarniList(poslednji.Tip) && poslednji.Cim.Count == 1 && !string.IsNullOrEmpty(poslednji.Cim[0].NeprepoznatObrazac))
                        {
                            poslednji.Strane.Add(s.Broj); poslednji.Opis += "; str. " + s.Broj + " primerak „" + primerakNep + "“";
                            prethodni = null; prethodniTip = null;
                            continue;
                        }
                        // v3.3.0 (F1, UID 1566 – overeni sken CIM-a, „HU-RCH, 0 sidara“): kada šablon ne uspe, strana ide na čitanje preko API-ja (pravilo F);
                        // list iz rubrika API-ja se vezuje za posao po r62 / sadržaju kao i svaki drugi list
                        if (Api != null && !p.IzWorda)
                        {
                            var apiListF1 = ApiVrstaStrane(p, s, napomene, out var odbN, 0.75);
                            if (apiListF1 != null)
                            {
                                apiListF1.RedniBroj = ++rb; apiListF1.StranaLista = s.Broj; apiListF1.Sablon = "API";
                                rez.Dokumenti.Add(new Dokument { Tip = TipDokumenta.Cim, Strane = { s.Broj }, Cim = { apiListF1 }, Izvor = izvor, Opis = "tovarni list (pročitan preko API-ja – šablon " + (raspored.Poravnanje?.Obrazac ?? "?") + " nije poravnat)" });
                                prethodni = null; prethodniTip = null;
                                continue;
                            }
                            if (odbN != null && !rez.ApiOdbacene.Contains(odbN)) rez.ApiOdbacene.Add(odbN);
                        }
                        // Obrazac nije prepoznat ili poravnanje nije pouzdano: rubrike se ne proveravaju (ne nasumično) – ručna provera.
                        var opis = OpisNeprepoznatog(s, raspored);
                        var nep = new CimList { RedniBroj = ++rb, NeprepoznatObrazac = opis, Sablon = raspored.Poravnanje?.Obrazac ?? "", Zaglavlje = Zaglavlje(s) };
                        rez.Dokumenti.Add(new Dokument { Tip = TipDokumenta.Cim, Strane = { s.Broj }, Cim = { nep }, Izvor = izvor, Opis = "tovarni list – " + opis });
                        Zapisi(p.Naziv, s, raspored, nep);
                        prethodni = null; prethodniTip = null;
                        continue;
                    }
                    var cim = CimParser.Napravi(raspored, s, Pragovi);
                    // v3.3.5 (B1, odluka korisnika 2.12. – primerci CIM/CUV su identične kopije za različite adrese): strana koja je po lokalnom OCR-u SIGURNO
                    // primerak već pročitanog lista (isti broj otpravljanja, ili iste mase r25 uz istu r8 / isti sadržaj) se ne šalje na API i ne čita ponovo;
                    // sa nje se uzimaju samo rubrike koje na prvom primerku nisu pročitane sigurno (< 0,80) – ako su ovde bolje (C8: r8 prazan na skenu 067)
                    if (s.Izvor == IzvorTeksta.Ocr && (PrimerakPreApi(cim, primerci, rez) ?? PrimerakDrugogObrasca(cim, dokPrimerka) ?? PrimerakDrugogObrasca(cim, ocrPrimerci)) is Dokument dPre)
                    {
                        cim.StranaLista = s.Broj;
                        var dopuna = DopuniSaPrimerka(dPre.Cim[0], cim, SadrziStanicu);
                        dPre.Strane.Add(s.Broj); dPre.Opis += "; str. " + s.Broj + " primerak (bez API-ja" + (dopuna.Count > 0 ? ", dopunjeno r" + string.Join(", r", dopuna) : "") + ")";
                        if (Provere.KpPosiljka(cim, new List<Dokument>())) foreach (var c0 in dPre.Cim) c0.KpUPrimerku = true;
                        prethodni = null; continue;
                    }
                    // Nečitljive rubrike skena: ponovni OCR samo njihovog pravougaonika (veća rezolucija, srp/hrv/deu).
                    reciPonovljene = null;
                    if (PonoviNecitljive(p, s, raspored, cim) is CimSablon.Rezultat bolji) { raspored = bolji; cim = CimParser.Napravi(raspored, s, Pragovi); }
                    // v2.8.4 (3): r7 skena bez platioca za Srbiju (opšti OCR: „p / i / GPR, SŽ-TP ij is Beograd.“) – isečak r7 se ponovo čita
                    if (PonoviR7(p, s, raspored, cim) is CimSablon.Rezultat boljiR7) { raspored = boljiR7; cim = CimParser.Napravi(raspored, s, Pragovi); }
                    // v2.9.2 (2): r57 / r58a skena bez KP (OCR: „32 / 04 jKARPAT“ umesto „3212 KP / 3404 H-KÁRPÁT“; pečat „UIC CODE KP 3212“
                    // preko r58) – isečak se ponovo čita; novo čitanje se prihvata samo kada u njemu ima KP (naziv ili 3212)
                    if (kp != null)
                    {
                        if (PonoviRubriku(p, s, raspored, cim, "57", c0 => { var (n, u) = Provere.KpUR57(c0.R57, kp); return n || u; },
                                c0 => { var (n, u) = Provere.KpUR57(c0.R57, kp); return (n ? 1 : 0) + (u ? 1 : 0); }) is CimSablon.Rezultat bolji57)
                        { raspored = bolji57; cim = CimParser.Napravi(raspored, s, Pragovi); }
                        if (PonoviRubriku(p, s, raspored, cim, "58a", c0 => kp.JeKpSifra(c0.R58a.Sifra) || kp.JeKp(c0.R58a.Tekst), c0 => kp.JeKpSifra(c0.R58a.Sifra) || kp.JeKp(c0.R58a.Tekst) ? 1 : 0) is CimSablon.Rezultat bolji58)
                        { raspored = bolji58; cim = CimParser.Napravi(raspored, s, Pragovi); }
                    }
                    // v3.2: slabo čitljiva strana (OCR < 0,80 ili nečitljive rubrike) – rubrike preko Claude API-ja (sa citatom, posle provere)
                    List<string> apiRubrike = null, apiNapomene = null; List<ApiKandidat> apiKandidati = null;
                    Primerak primerakOcr = null;
                    if (s.Izvor == IzvorTeksta.Ocr) { primerakOcr = Primerak.Od(cim); primerakOcr.R62 = KljucR62(cim.R62); }
                    if (Api != null && PrimeniApi(p, s, raspored, cim, out apiRubrike, out apiNapomene, out apiKandidati) is CimList saApi) cim = saApi;
                    // Word → PDF: vrednosti su tekstualni sloj (bez OCR-a) – nema nečitljivih rubrika
                    // PDF sa poljima obrasca (AcroForm, npr. GK30): vrednosti su u poljima – štampane tačkice u r25 nisu nečitljiv upis
                    if (raspored.IzWorda || s.Reci.Any(w => w.Font == "AcroForm" || w.Font == Rec.FontFreeText)) CimParser.BezNecitljivih(cim);
                    // pouzdanost OCR-a strane: sken ispod 0,75 – nalazi o sadržaju rubrika postaju interne napomene (Motor, v2.8)
                    if (s.Izvor == IzvorTeksta.Ocr) cim.PouzdanostStrane = Math.Round(s.SrednjaPouzdanost, 2);
                    if (apiRubrike != null) cim.ApiRubrike = apiRubrike;
                    if (apiNapomene != null) cim.ApiNapomene = apiNapomene;
                    if (apiKandidati != null && apiKandidati.Count > 0) cim.ApiKandidati = apiKandidati;
                    cim.Sablon = raspored.Obrazac.Id;
                    cim.StranaLista = s.Broj;
                    foreach (var kv in raspored.Obrazac.Rubrike) if (raspored.NaStrani(kv.Value) is double[] ok) cim.Okviri[kv.Key] = ok.Select(v => Math.Round(v, 4)).ToArray();
                    // v2.8.2: kućice (62.1–62.4, 16, 12…) – PDF primer upisuje svaki deo u svoje polje
                    foreach (var kv in raspored.Obrazac.Kucice) if (raspored.NaStrani(kv.Value) is double[] ok) cim.KuciceOkviri[kv.Key] = ok.Select(v => Math.Round(v, 4)).ToArray();
                    cim.Zaglavlje = Zaglavlje(s);
                    // Prednja strana lista: ima pošiljaoca ili primaoca i bar jednu od rubrika 62/16/29 (prazan obrazac nema).
                    var imaPodataka = (cim.R1.Popunjena || cim.R4.Popunjena) && (cim.R62.Popunjena || cim.R16.Popunjena || cim.R29.Popunjena || cim.R21.Popunjena);
                    if (!imaPodataka) { prethodni = null; prethodniTip = null; continue; }
                    // Drugi primerak istog lista (original, duplikat…): OCR ga pročita sa malo drugačijim šumom, pa se poredi tolerantno.
                    var primerak = Primerak.Od(cim);
                    // v3.2 (odluka 24.11., 009): list CIM kompleta – veliki broj lista (1–6) na strani + ista potpuna r62 = drugi primerak ISTOG
                    // tovarnog lista (jedan list, jedan posao), i kada se imena i mase na primercima pročitaju različito
                    primerak.BrojLista = BrojListaKompleta(s);
                    primerak.R62 = KljucR62(cim.R62);
                    var istiKomplet = primerak.BrojLista > 0 && primerak.R62 != null
                        ? primerci.FirstOrDefault(x => x.BrojLista > 0 && x.BrojLista != primerak.BrojLista && x.R62 == primerak.R62) : null;
                    if (istiKomplet != null)
                    {
                        var dk = rez.Dokumenti.LastOrDefault(x => x.Cim.Any(c => KljucR62(c.R62) == primerak.R62));
                        if (dk != null)
                        {
                            // kao i ostali primerci: zapis samo u opisu dokumenta (analiza), bez nalaza
                            dk.Strane.Add(s.Broj); dk.Opis += "; str. " + s.Broj + " list " + primerak.BrojLista + " kompleta (ista r62)";
                            prethodni = null; continue;
                        }
                    }
                    // v3.2 (odluka 24.11., 17.0c/1): list kompleta čiju r62 API čita ispod 0,50 – SAMO za spajanje (vrednost se nikad ne upisuje):
                    // isti fajl, svih 18 cifara isto kao potvrđena r62 drugog lista, a pouzdano pročitane r1, r4, r25 ne protivreče
                    if (primerak.BrojLista > 0 && primerak.R62 == null && cim.ApiKandidati.FirstOrDefault(x => x.Rubrika == KandidatR62Spajanje) is ApiKandidat slab
                        && KljucR62(CitanjeApi.R62IzTeksta(slab.Vrednost)) is string kljucSlab && Regex.Replace(kljucSlab, @"\D", "").Length == 18)
                    {
                        var dk = rez.Dokumenti.LastOrDefault(x => x.Cim.Any(c => KljucR62(c.R62) == kljucSlab) && primerci.Any(pr => pr.R62 == kljucSlab && pr.BrojLista > 0 && pr.BrojLista != primerak.BrojLista));
                        var protiv = dk == null ? null : ProtivrecnaKljucnaRubrika(dk.Cim[0], cim);
                        if (dk != null && protiv == null)
                        {
                            dk.Strane.Add(s.Broj); dk.Opis += "; str. " + s.Broj + " list " + primerak.BrojLista + " kompleta (r62 iz API-ja " + slab.Pouzdanost.ToString("0.00", CultureInfo.InvariantCulture) + ", identična)";
                            foreach (var c0 in dk.Cim) c0.ApiNapomene.Add("List " + primerak.BrojLista + " (str. " + s.Broj + ") spojen po identičnoj r62 (pouzdanost " + slab.Pouzdanost.ToString("0.00", CultureInfo.InvariantCulture) + ") – vrednosti sa tog lista se ne upisuju.");
                            prethodni = null; continue;
                        }
                        if (dk != null) cim.ApiNapomene.Add("List " + primerak.BrojLista + " (str. " + s.Broj + ") ima istu r62 kao drugi list kompleta, ali nije spojen: " + protiv + ".");
                    }
                    // v2.8.3: strana sa nazivom primerka „Original“ je prvi primerak NOVOG lista (TCDD: 12 listova istog pošiljaoca i
                    // primaoca, r62/r18 na skenu nepouzdani) – nikad se ne pripaja prethodnom
                    // v3.3.7 (K14, UID 2205/2279 – „CUV Vrbas-Slavonski Brod for the wagon …pdf“): isti CUV pročitan po drugom šablonu (K-505 i CIT) u istom
                    // PDF-u – ista r57, r62 jednog je početak r62 drugog, bez drugih kola, masa i broja otpravljanja = jedan list i jedan posao
                    var drugiObrazac = rez.Dokumenti.LastOrDefault(x => TipDokumenta.JeTovarniList(x.Tip) && x.Cim.Count > 0 && sidaraLista.ContainsKey(x) && IstiListDrugiObrazac(x.Cim[0], cim));
                    if (drugiObrazac != null)
                    {
                        var stariSidara = sidaraLista[drugiObrazac];
                        if (raspored.Sidara >= stariSidara * 2)
                        {
                            var stari = drugiObrazac.Cim[0];
                            cim.RedniBroj = stari.RedniBroj;
                            drugiObrazac.Cim[0] = cim;
                            drugiObrazac.Tip = cim.Obrazac == "CUV" ? TipDokumenta.Cuv : TipDokumenta.Cim;
                            sidaraLista[drugiObrazac] = raspored.Sidara;
                            primerci.Add(primerak);
                            dokPrimerka[primerak] = drugiObrazac; if (primerakOcr != null && apiRubrike != null && apiRubrike.Count > 0) ocrPrimerci[primerakOcr] = drugiObrazac;
                            drugiObrazac.Strane.Add(s.Broj);
                            drugiObrazac.Opis += "; str. " + s.Broj + " isti list po šablonu " + raspored.Obrazac.Id + " (" + raspored.Sidara + " sidara) – merodavno čitanje umesto " + stari.Sablon + " (" + stariSidara + " sidara)";
                            Zapisi(p.Naziv, s, raspored, cim);
                        }
                        else
                        {
                            drugiObrazac.Strane.Add(s.Broj);
                            drugiObrazac.Opis += "; str. " + s.Broj + " isti list po šablonu " + raspored.Obrazac.Id + " (" + raspored.Sidara + " sidara, nije merodavno)";
                            primerci.Add(primerak);
                            dokPrimerka[primerak] = drugiObrazac; if (primerakOcr != null && apiRubrike != null && apiRubrike.Count > 0) ocrPrimerci[primerakOcr] = drugiObrazac;
                        }
                        prethodni = null; prethodniTip = null;
                        continue;
                    }
                    var np0 = NazivPrimerka(s);
                    // v3.3.2 (B1): „Original“ sledećeg primerka istog lista (isti sadržaj: imena, mase r25, stanice, broj) je isti list
                    // v3.3.5 (C4, INDEKS 036 str. 3 – „CUV list 2“ sa istom r8 278F, istim r25 i r7 kao CIM): ista r8 i iste mase r25 = primerak i kada kućica r30 nije pročitana
                    var isti = np0 != null && (np0.StartsWith("Original") || np0 == "Eredeti") ? primerci.FirstOrDefault(x => x.IstiSadrzaj(primerak) || x.IstiPoR8(primerak)) : primerci.FirstOrDefault(x => x.IstiList(primerak) || x.IstiPoR8(primerak));
                    if (isti != null)
                    {
                        // primerak („Foglio di via“, „Duplicata“, „Ankunftsschein“…): strana ide uz isti list
                        var dl = rez.Dokumenti.LastOrDefault(x => x.Cim.Any(c => Primerak.Od(c).IstiList(primerak) || Primerak.Od(c).IstiSadrzaj(primerak) || Primerak.Od(c).IstiPoR8(primerak)))
                                 ?? (dokPrimerka.TryGetValue(isti, out var dIsti) ? dIsti : null);
                        if (dl != null) { var dop = DopuniSaPrimerka(dl.Cim[0], cim, SadrziStanicu, Primerak.Od(dl.Cim[0]).SigurnoIstiList(primerak)); if (dop.Count > 0) dl.Opis += "; sa primerka str. " + s.Broj + " dopunjeno r" + string.Join(", r", dop); }
                        if (dl != null) { dl.Strane.Add(s.Broj); dl.Opis += "; str. " + s.Broj + " primerak" + (NazivPrimerka(s) is string np ? " „" + np + "“" : ""); }
                        // v3.3.3 (H, Lukavac02): primerak na kome OCR vidi Srbiju u putu (KP pošiljka) – list nije „nije KP“ ni kada glavna strana to ne pokazuje
                        if (dl != null && Provere.KpPosiljka(cim, new List<Dokument>())) foreach (var c0 in dl.Cim) c0.KpUPrimerku = true;
                        prethodni = null; continue;
                    }
                    primerci.Add(primerak);
                    cim.RedniBroj = ++rb;
                    var d = new Dokument
                    {
                        Tip = cim.Obrazac == "CUV" ? TipDokumenta.Cuv : TipDokumenta.Cim, Strane = { s.Broj }, Cim = { cim }, Izvor = izvor,
                        Opis = (cim.Obrazac == "CUV" ? "CUV" : "CIM") + " list " + rb + " (" + (p.IzWorda ? "Word pretvoren u PDF, podaci iz tekstualnih okvira" : s.Izvor == IzvorTeksta.Ocr ? "OCR, pouzdanost " + s.SrednjaPouzdanost.ToString("0.00") : "tekst iz PDF-a")
                               + ", obrazac " + raspored.Obrazac.Id + ", " + raspored.Sidara + " sidara)",
                    };
                    rez.Dokumenti.Add(d);
                    if (primerakOcr != null && apiRubrike != null && apiRubrike.Count > 0) ocrPrimerci[primerakOcr] = d;
                    sidaraLista[d] = raspored.Sidara;
                    Zapisi(p.Naziv, s, raspored, cim);
                    prethodni = null; prethodniTip = null;
                    continue;
                }

                if (tip == TipDokumenta.SpisakKola && prethodniTip == TipDokumenta.SpisakKola && prethodni != null)
                {
                    prethodni.Strane.Add(s.Broj);
                    redoviSpiska.AddRange(Raspored.Linije(s.Reci));
                    ZameniSpisak(prethodni, redoviSpiska, s);
                    ApiSpisak(p, s, prethodni, rez);
                    DopuniRubrikeLista(rez, s);
                    continue;
                }
                // Nastavak dokumenta (ista vrsta), ili neprepoznata strana odmah iza carinske deklaracije (druga strana T1/JCI, specifikacija).
                if (prethodni != null && ((tip == prethodniTip && tip != TipDokumenta.Ostalo) || (tip == TipDokumenta.Ostalo && TipDokumenta.JeCarinski(prethodniTip) && LiciNaCarinsku(s))))
                {
                    prethodni.Strane.Add(s.Broj);
                    if (prethodni.Carinski.Count > 0) DopuniCarinske(prethodni.Carinski[0], s);
                    if (prethodni.Tip == TipDokumenta.DozvolaOtpad && prethodni.Carinski.Count > 0) DopuniEwc(prethodni.Carinski[0], s);
                    if (prethodni.Incoterms.Length == 0) prethodni.Incoterms = Incoterms(s.Tekst);
                    continue;
                }

                // v2.8.4: „bez odgovora“ samo kada je sigurno – samostalna strana „ostalo“ koja liči na obrazac CIM/CUV (8+ natpisa rubrika,
                // delimično pročitan natpis obrasca, ili okvir i brojevi rubrika poznatog šablona), a nije pročitana kao tovarni list → ručna provera
                // v3.5.0 (D3.1): ne kada je klasifikator siguran da strana nije tovarni list (naslov klase u zaglavlju strane ili API)
                if (tip == TipDokumenta.Ostalo && !(s.Izvor == IzvorTeksta.Ocr && s.SrednjaPouzdanost < 0.75 && sablon.BrojSidara(s.Reci) >= 3)
                    && !sigurnoNijeList && OdobrenjeCimClan6(s.Tekst) == null && LiciNaObrazac(s) is string licnost)   // v3.6.0 (R-L609): odobrenje čl. 6 § 6 ima natpise rubrika, ali je dozvola
                {
                    var lici = "str. " + s.Broj + ": liči na obrazac CIM/CUV (" + licnost + "), a nije pročitana kao tovarni list – ručna provera";
                    // v3.2.4 (F, odluka 26.11.): API (≥ 0,90, sa citatom sa strane) kaže da strana nije tovarni list – ne računa se kao nepročitana;
                    // mail je vraća na ručnu proveru kada naslov/tekst pominje CIM/CUV ili u mailu postoji tovarni list (Obrada)
                    if (apiOdbacena != null) { if (apiOdbacena.Napomena.Length == 0) apiOdbacena.Napomena = lici; }
                    else { rez.NeprocitaneStrane++; napomene.Add(lici); }
                }
                if (apiOdbacena != null && !rez.ApiOdbacene.Contains(apiOdbacena))
                {
                    if (apiOdbacena.Napomena.Length == 0) apiOdbacena.Napomena = "str. " + s.Broj + ": liči na obrazac CIM/CUV, a nije pročitana kao tovarni list – ručna provera";
                    rez.ApiOdbacene.Add(apiOdbacena);
                    napomene.Add("str. " + s.Broj + ": " + apiOdbacena.Opis());
                }
                var dok = new Dokument { Tip = tip, Strane = { s.Broj }, Izvor = s.Izvor == IzvorTeksta.Ocr ? "ocr" : "tekst", Incoterms = Incoterms(s.Tekst) };
                switch (tip)
                {
                    case TipDokumenta.SpisakKola:
                        redoviSpiska = Raspored.Linije(s.Reci);
                        ZameniSpisak(dok, redoviSpiska, s);
                        ApiSpisak(p, s, dok, rez);
                        // mađarski „Kocsijegyzék“ nosi i odeljke „Rovat 7 / Feld 7“, „Rovat 13 / Feld 13“ (kao dodatni list)
                        if (DopuniRubrikeLista(rez, s) is List<string> sp && sp.Count > 0) dok.Opis += " (r" + string.Join(", r", sp) + " spojene sa listom)";
                        break;
                    case TipDokumenta.IzvoznaDeklaracija: case TipDokumenta.TranzitnaDeklaracija: case TipDokumenta.DrugaCarinska:
                        var c = new CarinskiPodaci(); DopuniCarinske(c, s); dok.Carinski.Add(c);
                        dok.Opis = c.Mrn.Count > 0 ? "MRN " + string.Join(", ", c.Mrn.Take(3)) : "";
                        break;
                    case TipDokumenta.DozvolaOtpad:
                        var co = new CarinskiPodaci(); DopuniEwc(co, s); dok.Carinski.Add(co);
                        break;
                    case TipDokumenta.ZahtevOm:
                        dok.Om = Prilozi.ObrazacOmCitac.IzTeksta(s.Tekst);
                        dok.Opis = dok.Om.Opis();
                        break;
                    case TipDokumenta.Uputstvo:
                        dok.Opis = razlogTipa.Length > 0 ? razlogTipa : "uputstvo za prevoz";
                        break;
                    case TipDokumenta.Cmr:
                        // v3.2.6 (A): CMR se ne proverava i ne otvara posao – samo opis (znaci iz TipStrane)
                        dok.Opis = razlogTipa.Length > 0 ? razlogTipa : "CMR – drumski tovarni list";
                        break;
                    case TipDokumenta.Najava:
                        // v2.8.3: najava voza se ne proverava; u log samo broj voza, stanice, broj kola, težina, dužina i ETA
                        dok.Opis = NajavaVoza.Opis(s.Tekst);
                        dok.TekstStrane = s.Tekst ?? "";   // v3.5.0 (A4.1): dopuna polja koja opis nema (Word najava sa kolonama razdvojenim razmacima)
                        if (rez.StraneOpis.Count > 0) rez.StraneOpis[rez.StraneOpis.Count - 1] += " – " + dok.Opis;
                        break;
                    case TipDokumenta.Cit7:
                        // v2.8.1: naknadni zahtev se čita (izmene, identifikacija, podnosilac) – proverava se uz tovarni list na koji se odnosi
                        dok.Cit7 = Cit7Citac.Procitaj(s);
                        dok.Opis = "CIT 7 – naknadni zahtev" + (dok.Cit7.Identifikacija.Length > 0 ? " za " + dok.Cit7.Identifikacija : "")
                                   + (dok.Cit7.Izmene.Count > 0 ? " (izmena r" + string.Join(", r", dok.Cit7.Izmene.Select(x => x.Rubrika)) + ")" : "");
                        break;
                    case TipDokumenta.DodatniList:
                        dok.DodatniList.Add(new DodatniListPodaci
                        {
                            BrojPosiljke = Regex.IsMatch(s.Tekst, @"\b\d{5}-?\d\b"),
                            DatumPreuzimanja = CimParser.NadjiDatum(s.Tekst, out _, out _).Length > 0,
                        });
                        // Odeljci „Rovat 7 / Feld 7“, „Rovat 13 / Feld 13“ dopunjuju rubrike prethodnog (pročitanog) tovarnog lista u istom fajlu.
                        var spojene = DopuniRubrikeLista(rez, s);
                        dok.Opis = spojene == null ? "dodatni list" : "dodatni list uz CIM list " + rez.Dokumenti.Last(x => TipDokumenta.JeTovarniList(x.Tip)).Cim.Last().RedniBroj
                                   + (spojene.Count > 0 ? " (r" + string.Join(", r", spojene) + " spojene sa listom)" : "");
                        break;
                }
                // Tabela MRN po kontejneru u PDF-u (npr. "TABELICA")
                if (tip == TipDokumenta.Ostalo && Regex.Matches(s.Tekst.ToUpperInvariant(), @"\b\d{2}[A-Z]{2}[A-Z0-9]{14}\b").Count >= 2)
                {
                    dok.Tip = TipDokumenta.TabelaMrn;
                    var c = new CarinskiPodaci(); DopuniCarinske(c, s); dok.Carinski.Add(c);
                }
                rez.Dokumenti.Add(dok);
                prethodni = dok; prethodniTip = dok.Tip;
            }
            DopuniMrnOcrom(p, rez);
            try { DopuniTarifeApijem(p, rez, strane); } catch (Exception ex) { PdfStrane.Oom(ex); }
            foreach (var d in rez.Dokumenti.Where(x => TipDokumenta.JeCarinski(x.Tip) && x.Carinski.Count > 0))
                d.Opis = d.Carinski[0].Mrn.Count > 0 ? "MRN " + string.Join(", ", d.Carinski[0].Mrn.Take(3)) : "";
            UskladiKlase(rez);
            if (rez.Dokumenti.Where(d => TipDokumenta.JeTovarniList(d.Tip)).SelectMany(d => d.Cim).ToList() is var jedini && jedini.Count == 1)
                jedini[0].RidSpiska = string.Join("\n", rez.Dokumenti.Where(d => d.Tip == TipDokumenta.SpisakKola).SelectMany(d => d.Spisak).Select(s => s.RidTekst).Where(t => !string.IsNullOrEmpty(t)).Distinct());
            rez.Napomena = string.Join("; ", napomene);
            return rez;
        }

        /// <summary>
        /// v3.5.0 (D3.1): strana koja je na kraju deo dokumenta (list, spisak, carinski…) dobija klasu tog dokumenta kada je ocena klasifikatora
        /// nesigurna ili se slaže; SIGURNA klasa koja nije tovarni list na strani tovarnog lista ostaje (sukob – meri ga M7 i vidi se u ANALIZA.md).
        /// </summary>
        internal static void UskladiKlase(RezultatPriloga rez)
        {
            foreach (var d in rez.Dokumenti)
            {
                var kd = Klasifikator.KlasaTipa(d.Tip, d.Opis ?? "");
                // v3.5.0 (S1, 1305 „4255_001.pdf“): poznata vrsta bez klase klasifikatora (CMR) – nesigurna klasa strane postaje OSTALO
                if (kd == Klasifikator.Ostalo && d.Tip != TipDokumenta.Cmr) continue;
                foreach (var k in rez.Klase.Where(x => d.Strane.Contains(x.Strana)))
                {
                    if (k.Klasa == kd) continue;
                    if (kd == Klasifikator.Ostalo && k.Sigurna) continue;
                    // obrazac KP K-200/KOL-65 je spisak kola uže klase – ostaje K200
                    if (k.Klasa == Klasifikator.K200 && kd == Klasifikator.Cit23) continue;
                    // v3.5.0 (S1, 3784/1608/2375 – strana 4 lista „faktura (ime: cim, invoice)“): klasa samo iz prve odluke čitača,
                    // koju je čitač posle ispravio (strana je deo lista), nije sukob – važi dokument čitača
                    var znaci = k.Razlozi.Where(r => !r.StartsWith("pismo:") && !r.StartsWith("druga:")).ToList();
                    var samoPravila = znaci.Count > 0 && znaci.All(r => r.StartsWith("pravila čitača:"));
                    if (Klasifikator.Listovi.Contains(kd) && k.Sigurna && Klasifikator.NisuList.Contains(k.Klasa) && !samoPravila)
                    { k.Razlozi.Add("SUKOB: čitač je stranu pročitao kao " + d.Tip); continue; }
                    if (k.Sigurna && k.Klasa != Klasifikator.Ostalo && !Klasifikator.Listovi.Contains(kd) && !samoPravila) continue;
                    k.Razlozi.Insert(0, "dokument čitača: " + d.Tip + " (ranije " + k.Klasa + " " + k.Ocena.ToString("0.00", CultureInfo.InvariantCulture) + ")");
                    k.Klasa = kd; k.Ocena = Math.Max(k.Ocena, Klasifikator.Prag); k.Sigurna = true;
                }
            }
        }

        /// <summary>
        /// EWC (indeksni) brojevi otpada iz dozvole: grupe "dd dd dd" sa poglavljem 01–20 ("12 01 01", "19 12 02"),
        /// ne tarifne oznake (7204 10) ni brojevi rešenja.
        /// </summary>
        private static void DopuniEwc(CarinskiPodaci c, Strana s)
        {
            foreach (Match m in Regex.Matches(s.Tekst, @"(?<![\d/.,])(\d{2}) (\d{2}) (\d{2})(\*?)(?![\d/.,])"))
            {
                var pogl = int.Parse(m.Groups[1].Value);
                if (pogl < 1 || pogl > 20 || m.Groups[2].Value == "00") continue;
                var ewc = m.Groups[1].Value + " " + m.Groups[2].Value + " " + m.Groups[3].Value + m.Groups[4].Value;
                if (!c.Ewc.Contains(ewc)) c.Ewc.Add(ewc);
            }
        }

        private static readonly HashSet<string> MrnZemlje = new HashSet<string>
        {
            "AT","BE","BG","HR","CY","CZ","DK","EE","FI","FR","DE","GR","HU","IE","IT","LV","LT","LU","MT","NL","PL","PT","RO","SK","SI","ES","SE",
            "RS","BA","ME","MK","AL","XK","TR","UA","MD","CH","NO","GB","XI","AD","SM","GE","BY","RU",
        };

        /// <summary>MRN: 2 cifre godine + ISO šifra zemlje + 14 znakova (npr. 26RS011096C97P8ZK5); "22HIR…" nije MRN.</summary>
        internal static bool JeMrn(string m) => Regex.IsMatch(m ?? "", @"^\d{2}[A-Z]{2}[A-Z0-9]{14}$") && MrnZemlje.Contains(m.Substring(2, 2));

        /// <summary>Uslov isporuke (Incoterms + mesto) iz teksta fakture / deklaracije, npr. "DAP Alesd".</summary>
        internal static string Incoterms(string tekst)
        {
            var m = Regex.Match(tekst ?? "", @"(?<![A-Za-z])(EXW|FCA|FAS|FOB|CFR|CIF|CPT|CIP|DAP|DPU|DDP|DAF|DDU)(?![A-Za-z])[\s|:,\-]*([A-Za-zĀ-žА-я][A-Za-zĀ-žА-я\-\.]{2,30})?");
            if (!m.Success) return "";
            var mesto = m.Groups[2].Value.Trim('.', '-');
            if (Regex.IsMatch(mesto, @"^(incoterms?|paritet|delivery|terms?)$", RegexOptions.IgnoreCase)) mesto = "";
            return (m.Groups[1].Value + " " + (mesto.Length > 0 ? char.ToUpperInvariant(mesto[0]) + mesto.Substring(1).ToLowerInvariant() : "")).Trim();
        }

        /// <summary>
        /// Carinska deklaracija bez ispravno pročitanog MRN (opšti OCR sa ćirilicom kvari latinične kodove): strana se
        /// čita još jednom samo velikim latiničnim slovima i ciframa i traži se MRN.
        /// </summary>
        /// <summary>
        /// v3.8.0 (A6, R-L628 – Holcim_opet: svež OCR T1 strane ne čita tarifnu oznaku 262190): carinska/T1 strana skena bez ijedne tarifne oznake – prva strana
        /// dokumenta ide na API sa uputstvom samo za tarifnu oznaku (polje 33 / Commodity code); prihvata se HS (6 cifara, poglavlje 1–97) sa citatom i
        /// pouzdanošću ≥ 0,70. Samo kada je u istom prilogu tovarni list (predlog NHM iz T1 ima smisla) i API čita sken.
        /// </summary>
        private void DopuniTarifeApijem(Prilog p, RezultatPriloga rez, List<Strana> strane)
        {
            if (Api == null || !ApiPrvoNaSkenu || p?.Sadrzaj == null || p.IzWorda || PdfStrane.RokIstekao || PdfStrane.MemorijaPrekinuta) return;
            if (!rez.Dokumenti.Any(x => TipDokumenta.JeTovarniList(x.Tip))) return;
            foreach (var d in rez.Dokumenti.Where(x => TipDokumenta.JeCarinski(x.Tip) && x.Carinski.Count > 0 && x.Carinski[0].Tarife.Count == 0 && x.Izvor == "ocr").Take(2))
            {
                var s = strane.FirstOrDefault(x => x.Broj == d.Strane.First());
                if (s == null || s.Izvor != IzvorTeksta.Ocr) continue;
                try
                {
                    var a = Api.Procitaj(SlikaZaApi(p, s), Path.GetFileName(p.Naziv ?? "") + ", str. " + s.Broj + " (tarifna oznaka)", CitanjeApi.SistemTarifa);
                    if (a == null || !a.Rubrike.TryGetValue("33", out var ar)) continue;
                    foreach (var hs in TarifeIzApija(ar))
                        if (!d.Carinski[0].Tarife.Contains(hs)) d.Carinski[0].Tarife.Add(hs);
                    if (d.Carinski[0].Tarife.Count > 0) log?.Info("  " + Path.GetFileName(p.Naziv ?? "") + " str. " + s.Broj + ": tarifna oznaka iz API-ja " + string.Join(", ", d.Carinski[0].Tarife) + " (v3.8.0 A6)");
                }
                catch (Exception ex) { PdfStrane.Oom(ex); log?.Upozorenje("tarifna oznaka (API) nije pročitana (str. " + s.Broj + "): " + ex.Message); }
            }
        }

        /// <summary>v3.8.0 (A6): tarifne oznake (HS, prvih 6 cifara) iz odgovora API-ja – samo uz citat, pouzdanost ≥ 0,70 i poglavlje 1–97.</summary>
        internal static List<string> TarifeIzApija(ApiRubrika ar)
        {
            var l = new List<string>();
            if (ar == null || !ar.ImaDokaz || ar.Pouzdanost < PragApiPrioritetne) return l;
            foreach (Match h in Regex.Matches(ar.Vrednost, @"(?<![\d.,/])(\d{4})\s?(\d{2})(?:\s?(\d{2}))?(?:\s?(\d{2}))?(?![\d.,/])"))
            {
                var hs = h.Groups[1].Value + h.Groups[2].Value;
                var pogl = int.Parse(hs.Substring(0, 2), CultureInfo.InvariantCulture);
                if (pogl >= 1 && pogl <= 97 && !l.Contains(hs)) l.Add(hs);
            }
            return l;
        }

        private void DopuniMrnOcrom(Prilog p, RezultatPriloga rez)
        {
            foreach (var d in rez.Dokumenti.Where(x => TipDokumenta.JeCarinski(x.Tip) && x.Carinski.Count > 0))
            {
                var c = d.Carinski[0];
                c.Mrn.RemoveAll(m => !JeMrn(m));
                if (c.Mrn.Count > 0 || ocr == null || p?.Sadrzaj == null || p.Vrsta != VrstaPriloga.Pdf || d.Izvor != "ocr") continue;
                foreach (var broj in d.Strane.Take(2))
                {
                    try
                    {
                        var t = Regex.Replace(ocr.Alfanum(PdfCrtac.StranaUPng(p.Sadrzaj, broj, 300)), @"\s+", " ");
                        foreach (Match m in Regex.Matches(t, @"\b\d{2}[A-Z]{2}[A-Z0-9]{14}\b"))
                            if (JeMrn(m.Value) && !c.Mrn.Contains(m.Value)) c.Mrn.Add(m.Value);
                    }
                    catch (Exception ex) { PdfStrane.Oom(ex); log?.Upozorenje("MRN OCR nije uspeo (str. " + broj + "): " + ex.Message); }
                }
            }
        }

        /// <summary>
        /// v3.3.5 (B1): dokument lista čiji je ova strana sigurno primerak (po lokalnom OCR-u, pre API-ja) ili null.
        /// </summary>
        /// <summary>v3.3.11 (R-L414): strana koja je sigurno primerak strane pročitane po drugom obrascu (K14) – dokument tog lista; inače null.</summary>
        private static Dokument PrimerakDrugogObrasca(CimList cim, Dictionary<Primerak, Dokument> dokPrimerka)
        {
            if (dokPrimerka.Count == 0) return null;
            var imaPodataka = (cim.R1.Popunjena || cim.R4.Popunjena) && (cim.R62.Popunjena || cim.R16.Popunjena || cim.R29.Popunjena || cim.R21.Popunjena);
            if (!imaPodataka) return null;
            var pr = Primerak.Od(cim);
            pr.R62 = KljucR62(cim.R62);
            return dokPrimerka.FirstOrDefault(x => x.Key.SigurnoIstiList(pr)).Value;
        }

        /// <summary>
        /// v3.5.0 (M8, R-L563 – arhiva: 16 mailova na ručnoj proveri samo zbog „image004.png“ i sl.): strana niske pouzdanosti nije znak skrivenog tovarnog lista
        /// kada je klasifikator sigurno svrstao u dokument koji nije list (faktura, carinski, EUR.1…), ili je mala slika gotovo bez teksta (potpis, logo:
        /// SLIKA, &lt; 15 reči, bez znakova obrazaca, fajl &lt; 100 KB).
        /// </summary>
        internal static bool NiskaBezZnacajaZaList(KlasaStrane k, Prilog p)
        {
            if (k == null) return false;
            if (Klasifikator.NisuList.Contains(k.Klasa) && (k.Sigurna || k.NijeListSigurno)) return true;
            if (k.Klasa != Klasifikator.Slika || !k.Sigurna || p == null) return false;
            return (p.Sadrzaj != null && p.Sadrzaj.Length < 100 * 1024) || SlikaIzTelaMaila(p.Naziv);
        }

        /// <summary>v3.5.0 (R-L563): ime koje Outlook/Thunderbird daje slici ugrađenoj u telo maila („image004.png“, „png-img-…“, „image.png“).</summary>
        /// <summary>v3.5.0 (R-L570): prag API-ja za rubriku bez invarijante (null kada OCR ili API ima invarijantu) – B4: prioritetne ≥ PragApiPrioritetne.</summary>
        internal static double? PragBezInvarijante(string id, bool ocrPrimenjiva, bool apiPrimenjiva, double ocrPouzdanost) =>
            ocrPrimenjiva || apiPrimenjiva ? (double?)null : PrioritetneRubrike.Contains(id) ? PragApiPrioritetne : ocrPouzdanost < 0.85 ? 0.75 : 0.85;

        /// <summary>
        /// v3.8.3 (B6, N83 – UID 4861, 4892, 4905 „image005.png“): mala slika iz tela maila (do 300 KB) bez broja kola i bez naziva rubrika je logo ili potpis – ne
        /// traži ručnu proveru. Veća slika iz tela maila (fotografija lista) i dalje je traži.
        /// </summary>
        internal static bool SlikaPotpisa(Prilog p, string tekst, int sidara) =>
            p != null && SlikaIzTelaMaila(p.Naziv) && p.Sadrzaj != null && p.Sadrzaj.Length < 300 * 1024 && sidara == 0
            && !Regex.Matches(tekst ?? "", @"(?<!\d)\d{2}[ \-]?\d{2}[ \-]?\d{3,4}[ \-]?\d{3,4}[ \-]?\d(?!\d)").Cast<Match>().Select(m => Baza.BrojKolaUic.Cifre(m.Value)).Any(x => x.Length == 12 && Baza.BrojKolaUic.KontrolnaIspravna(x));

        /// <summary>
        /// v3.8.5 (B8, N156 – UID 5895, 5896, 5898: slike iz potpisa vezale tuđ mail za posao 8868): sačuvan dokument koji je slika iz potpisa – OSTALO, a ime je iz
        /// tela maila ili je ista slika već stigla u drugom mailu. Takva slika ne vezuje mail za posao. Čista funkcija.
        /// </summary>
        internal static bool SlikaNijeVeza(string tip, string naziv, int brojPrijema) =>
            string.Equals(tip, "OSTALO", StringComparison.OrdinalIgnoreCase)
            && (SlikaIzTelaMaila(naziv) || brojPrijema > 1 && Regex.IsMatch(naziv ?? "", @"(?i)\.(?:png|jpe?g|gif|bmp)$"));

        internal static bool SlikaIzTelaMaila(string naziv) =>
            Regex.IsMatch(System.IO.Path.GetFileName((naziv ?? "").Replace('\\', '/').Split('/').Last()), @"(?i)^(?:image\d{0,4}|(?:png|jpe?g|gif)-img-[0-9a-f\-]+)\.(?:png|jpe?g|gif|bmp)$");

        private static Dokument PrimerakPreApi(CimList cim, List<Primerak> primerci, RezultatPriloga rez)
        {
            if (primerci.Count == 0) return null;
            var imaPodataka = (cim.R1.Popunjena || cim.R4.Popunjena) && (cim.R62.Popunjena || cim.R16.Popunjena || cim.R29.Popunjena || cim.R21.Popunjena);
            if (!imaPodataka) return null;
            var pr = Primerak.Od(cim);
            pr.R62 = KljucR62(cim.R62);
            if (!primerci.Any(x => x.SigurnoIstiList(pr))) return null;
            return rez.Dokumenti.LastOrDefault(x => TipDokumenta.JeTovarniList(x.Tip) && x.Cim.Count > 0 && string.IsNullOrEmpty(x.Cim[0].NeprepoznatObrazac) && x.Cim.Any(c => Primerak.Od(c).SigurnoIstiList(pr)));
        }

        /// <summary>v3.8.1 (N66): tekst je opis puta ili načina prevoza, ne naziv stanice.</summary>
        internal static bool OpisPuta(string t) => Regex.IsMatch(t ?? "", @"(?i)\b(barge|vessel|ship|POD|POL)\b|\bfrom\b[\s\S]*\bto\b|\bvon\b[\s\S]*\bnach\b|\bod\b[\s\S]*\bdo\b");

        /// <summary>v3.8.1 (N66): u nekom redu teksta je naziv ili šifra stanice iz OP_Stanice; null = šifarnik nije dostupan (offline).</summary>
        public Func<string, bool> SadrziStanicu;

        /// <summary>Broj cifara u tekstu r62 (puna identifikacija: zemlja 2 + stanica 5–6 + preduzeće 4 + broj 5–6 ≥ 16).</summary>
        internal static int CifaraR62(string t) => (t ?? "").Count(char.IsDigit);

        /// <summary>
        /// v3.3.5 (B1, C8): rubrike prvog primerka koje nisu pročitane sigurno (prazne ili &lt; 0,80) uzimaju se sa sledećeg primerka kada je tamo pročitana
        /// pouzdanije (bar 0,80); vraća spisak dopunjenih rubrika. Rubrike pročitane preko API-ja se ne menjaju.
        /// </summary>
        internal static List<string> DopuniSaPrimerka(CimList prvi, CimList drugi, Func<string, bool> jeStanica = null, bool sigurnoIsti = true)
        {
            var l = new List<string>();
            if (prvi == null || drugi == null || ReferenceEquals(prvi, drugi)) return l;
            // v3.8.1 (N66, A8 – Prahovo 20261114-145225, 20261116-110527): dopuna samo sa strane koja je SIGURNO primerak istog lista
            if (!sigurnoIsti) return l;
            foreach (var id in new[] { "1", "4", "7", "8", "10", "12", "13", "14", "16", "18", "21", "23", "24", "25", "29", "57", "58a", "62" })
            {
                if (prvi.ApiRubrike.Contains(id)) continue;
                var pp = typeof(CimList).GetProperty("R" + id);
                if (pp == null || !pp.CanWrite) continue;
                var a = pp.GetValue(prvi) as Rubrika; var b = pp.GetValue(drugi) as Rubrika;
                if (a == null || b == null || b.Status != StatusRubrike.Popunjeno || b.Pouzdanost < 0.80) continue;
                var slaba = a.Status != StatusRubrike.Popunjeno || a.Pouzdanost < 0.80;
                if (!slaba || b.Pouzdanost <= a.Pouzdanost) continue;
                // v3.8.0 (R-L649, arhiva v380c – voz 291): puna r62 prvog primerka (isečak potvrđen sa dva modela, 0,75) se ne menja
                // nepotpunim tekstom primerka („j 47 / 1“, 0,80 – OCR strane „Empfangsschein“)
                if (id == "62" && CifaraR62(a.Tekst) >= 16 && CifaraR62(b.Tekst) < 16) continue;
                // v3.8.1 (N66): r16 je stanica – opis puta („by barge from Bratislava to Prahovo, POD Prahovo“) nije
                if (id == "16" && (OpisPuta(b.Tekst) || jeStanica != null && !jeStanica(b.Tekst))) continue;
                pp.SetValue(prvi, b);
                prvi.ApiNapomene.Add("r" + id + " sa primerka (str. " + drugi.StranaLista + ", " + b.Pouzdanost.ToString("0.00", CultureInfo.InvariantCulture) + "): „" + (b.Tekst ?? "").Replace("\n", " / ") + "“ – na prvom primerku nije pročitana sigurno.");
                l.Add(id);
            }
            return l;
        }

        /// <summary>Otisak lista za prepoznavanje primeraka istog tovarnog lista u jednom PDF-u.</summary>
        /// <summary>
        /// v3.3.7 (K14): isti list pročitan po dva različita šablona (K-505 i CIT) – ista r57 (bar 15 slova i cifara), r62 jednog lista je početak r62
        /// drugog (bar zemlja i stanica), bez drugih kola, drugih masa i drugog broja otpravljanja.
        /// </summary>
        internal static bool IstiListDrugiObrazac(CimList a, CimList b)
        {
            if (a == null || b == null || string.Equals(a.Sablon ?? "", b.Sablon ?? "", StringComparison.OrdinalIgnoreCase)) return false;
            string K57(CimList c) => Regex.Replace(TekstUtil.Kljuc(c.R57?.Tekst ?? ""), @"[^a-z0-9]", "");
            var ka = K57(a); var kb = K57(b);
            // v3.3.11 (V10, UID 3288 PRAHOVO08): CIT r57 ima još redove puta („Bratislava Pálenisko - Rusovce …“) koje K-505 nije pročitao – jedna r57 je
            // početak druge (bar 15 slova i cifara)
            if (ka.Length < 15 || kb.Length < 15 || !(ka == kb || ka.StartsWith(kb, StringComparison.Ordinal) || kb.StartsWith(ka, StringComparison.Ordinal))) return false;
            // v3.3.11 (R-L414, UID 3288: K-505 r62 „[@2) ⏎ 56 120063 ⏎ 3080 06903“): cifre samo iz identifikacije pošiljke (zemlja, stanica, preduzeće,
            // broj) – OCR šum ispred r62 nije deo broja
            string D62(CimList c)
            {
                var t = c.R62?.Tekst ?? "";
                var m = Regex.Match(t, @"(?<!\d)(\d{2})\D{0,3}(\d{5,6}|\d{5}-\d)\D{0,3}(\d{4})\D{0,3}(\d{3,6}(?:-\d)?)(?!\d)");
                return Regex.Replace(m.Success ? m.Value : t, @"\D", "");
            }
            var da = D62(a); var db = D62(b);
            if (da.Length < 6 || db.Length < 6 || !(da.StartsWith(db) || db.StartsWith(da))) return false;
            var pa = Primerak.Od(a); var pb = Primerak.Od(b);
            if (pa.DrugaKola(pb) || pa.DrugeMase(pb)) return false;
            // v3.3.11 (V10, UID 3288: „069035“ i „06903“ – OCR je izgubio kontrolnu cifru): broj otpravljanja jednog je početak drugog = isti broj
            return !(pa.Broj.Length >= 5 && pb.Broj.Length >= 5 && pa.Broj != pb.Broj && !pa.Broj.StartsWith(pb.Broj, StringComparison.Ordinal) && !pb.Broj.StartsWith(pa.Broj, StringComparison.Ordinal));
        }

        internal sealed class Primerak
        {
            public string Imena;   // pošiljalac + primalac, samo slova
            public string Kola;    // cifre iz r18
            public string Broj;    // broj otpravljanja iz r62
            public int BrojLista;  // v3.2: veliki broj lista CIM kompleta (1–6), 0 = nije na strani
            public string R62;     // v3.2: potpuna r62 (zemlja + stanica + preduzeće + broj, samo cifre), null = nije potpuna

            /// <summary>v3.3.2 (B): brojevi iz r25 (samo cifre, ≥ 4) – mase lista; i stanice r16 + r10 (slova).</summary>
            public string Mase = "";
            public string Stanice = "";

            /// <summary>v3.3.5 (C4): r8 (referenca pošiljaoca) – slova i cifre, bez razmaka i bez natpisa („Train no: 278F“ = „278 F“ = „278F“).</summary>
            public string Ref = "";

            internal static string RefPrimerka(string r8)
            {
                var t = TekstUtil.Kljuc(r8 ?? "");
                t = Regex.Replace(t, @"(?<![a-z])(train|zug|voz|vlak|treno|no|nr|br|broj|ref|referenca|reference)(?![a-z])", " ");
                return Regex.Replace(t, @"[^a-z0-9]", "");
            }

            public static Primerak Od(CimList c) => new Primerak
            {
                Ref = RefPrimerka(c.R8?.Tekst),
                Imena = Regex.Replace(TekstUtil.Kljuc(c.R1.Naziv + " " + c.R1.Adresa + " " + c.R4.Naziv), @"[^a-z]", ""),
                Kola = Regex.Replace(c.R18.Tekst ?? "", @"\D", ""),
                Broj = Regex.Replace(c.R62.Broj ?? "", @"\D", ""),
                Mase = string.Join(" ", Regex.Matches(c.R25?.Tekst ?? "", @"\d[\d.,' ]*\d").Cast<Match>().Select(m => Regex.Replace(m.Value, @"\D", "")).Where(x => x.Length >= 4).Take(4)),
                Stanice = Regex.Replace(TekstUtil.Kljuc((c.R16?.Tekst ?? "") + " " + (c.R10?.Tekst ?? "")), @"[^a-z]", ""),
                KolaUic = KolaSaKontrolnom((c.R18?.Tekst ?? "") + " " + (c.R21?.Tekst ?? "")),
            };

            /// <summary>v3.3.4 (C3, UID 1766 – 10 CIM listova po jedna kola, susedni brojevi kola): brojevi kola sa ispravnom kontrolnom cifrom iz r18/r21.</summary>
            public HashSet<string> KolaUic = new HashSet<string>();

            internal static HashSet<string> KolaSaKontrolnom(string t) => new HashSet<string>(Regex.Matches(t ?? "", @"(?<!\d)(?:\d[ \-.]?){11}\d(?!\d)").Cast<Match>()
                .Select(m => Regex.Replace(m.Value, @"\D", "")).Where(x => x.Length == 12 && Baza.BrojKolaUic.KontrolnaIspravna(x)));

            /// <summary>v3.3.4 (C3): oba lista nose ispravne brojeve kola, a skupovi se razlikuju – različiti listovi (svaki list sa svojim kolima je poseban list).</summary>
            /// (OCR primeraka istog lista čita malo drugačiji skup kola – različiti su tek kada se preklapaju manje od polovine manjeg skupa)
            public bool DrugaKola(Primerak o) => KolaUic.Count > 0 && o.KolaUic.Count > 0 && KolaUic.Intersect(o.KolaUic).Count() * 2 < Math.Min(KolaUic.Count, o.KolaUic.Count);

            /// <summary>v3.3.2 (B2): mase r25 oba lista su pročitane i različite (Acte tren S2078: 752 600 / 738 250).</summary>
            public bool DrugeMase(Primerak o) => Mase.Length >= 4 && o.Mase.Length >= 4 && TekstUtil.Rastojanje(Mase, o.Mase) > 1;

            /// <summary>
            /// v3.3.2 (B1, Vp 0040: 5 primeraka istog lista): isti sadržaj – isti pošiljalac/primalac, iste mase r25, iste stanice r16/r10 i isti (ili nepročitan)
            /// broj otpravljanja. Važi i kada strana nosi naziv primerka „Original“ (brojna oznaka primerka potvrđuje isti list).
            /// </summary>
            public bool IstiSadrzaj(Primerak o)
            {
                if (Imena.Length < 8 || o.Imena.Length < 8 || Mase.Length < 4 || o.Mase.Length < 4) return false;
                if (DrugaKola(o)) return false;
                if (Mase != o.Mase) return false;
                if (Broj.Length >= 5 && o.Broj.Length >= 5 && Broj != o.Broj) return false;
                if (Stanice.Length >= 6 && o.Stanice.Length >= 6 && TekstUtil.Rastojanje(Stanice, o.Stanice) > Math.Max(Stanice.Length, o.Stanice.Length) * 0.3) return false;
                var a = Imena.Length > 60 ? Imena.Substring(0, 60) : Imena;
                var b = o.Imena.Length > 60 ? o.Imena.Substring(0, 60) : o.Imena;
                return TekstUtil.Rastojanje(a, b) <= Math.Max(a.Length, b.Length) * 0.25;
            }

            /// <summary>
            /// v3.3.5 (C4): ista r8 (bar 3 znaka, sa cifrom) i iste mase r25 (bar dve vrednosti), bez drugih kola i drugog broja otpravljanja – primerak istog lista
            /// i kada se kućica r30 (CIM/CUV) ili imena pročitaju različito.
            /// </summary>
            public bool IstiPoR8(Primerak o)
            {
                if (Ref.Length < 3 || !Regex.IsMatch(Ref, @"\d") || Ref != o.Ref) return false;
                if (Mase.Length < 9 || Mase != o.Mase || DrugaKola(o)) return false;
                return !(Broj.Length >= 5 && o.Broj.Length >= 5 && Broj != o.Broj);
            }

            /// <summary>
            /// v3.3.5 (B1): sigurno isti list već pre API-ja (lokalni OCR): isti broj otpravljanja (≥ 5 cifara) i isti list, ili iste mase r25 uz istu r8 /
            /// isti sadržaj; nikad uz druga kola ili druge mase (10 CIM-ova po jedna kola – 2604 – nisu primerci).
            /// </summary>
            public bool SigurnoIstiList(Primerak o)
            {
                if (DrugaKola(o) || DrugeMase(o)) return false;
                if (Broj.Length >= 5 && o.Broj.Length >= 5) return Broj == o.Broj && Mase.Length >= 4 && Mase == o.Mase && IstiList(o);
                return IstiPoR8(o) || (Mase.Length >= 9 && Mase == o.Mase && IstiSadrzaj(o));
            }

            public bool IstiList(Primerak o)
            {
                if (DrugaKola(o)) return false;
                if (Imena.Length < 8 || o.Imena.Length < 8) return Imena == o.Imena && Kola == o.Kola && Broj == o.Broj && !DrugeMase(o);
                // različita kola ili različit broj pošiljke (kada su pouzdano pročitani) = različiti listovi (npr. 14 listova TCDD)
                if (Kola.Length >= 10 && o.Kola.Length >= 10 && TekstUtil.Rastojanje(Kola, o.Kola) > 2) return false;
                if (Broj.Length >= 5 && o.Broj.Length >= 5 && TekstUtil.Rastojanje(Broj, o.Broj) > 1) return false;
                // v3.3.2 (B2, „Acte tren S2078.pdf“ str. 1 i 5: r62 …60615 i …60616, isti obrazac i stanice): različit broj otpravljanja uz različite mase r25
                // (ili potpuno pročitane, a različite r62) = drugi list i unutar istog PDF-a – ne „primerak“
                if (Broj.Length >= 5 && o.Broj.Length >= 5 && Broj != o.Broj && (DrugeMase(o) || (R62 != null && o.R62 != null && R62 != o.R62))) return false;
                if (DrugeMase(o) && Kola.Length >= 10 && o.Kola.Length >= 10 && Kola != o.Kola) return false;
                if (DrugeMase(o) && Broj != o.Broj) return false;
                var a = Imena.Length > 60 ? Imena.Substring(0, 60) : Imena;
                var b = o.Imena.Length > 60 ? o.Imena.Substring(0, 60) : o.Imena;
                return TekstUtil.Rastojanje(a, b) <= Math.Max(a.Length, b.Length) * 0.25;
            }
        }

        private static readonly Regex RedWagenliste = new Regex(@"(?m)^[ \t]*(?<rb>\d{1,3})[ \t]+(?<k>\d{2}-\d{2}-\d{4}[ ]?\d{3}-\d)[ \t]+(?:[A-Z]{1,2}[ \t]+)?(?<os>\d{1,2})[ \t]+(?<d>\d{2,3})[ \t]+(?<l>\d{1,3})[ \t]+(?<g>\d{1,3})(?=[ \t])(?:[^\r\n]*?[ \t](?<s>[A-Z][a-z]{1,6})(?=[ \t]))?", RegexOptions.Compiled);

        /// <summary>
        /// v3.8.5 (B9, N157): „Wagenliste für Güterzüge“ (RailIT) – „1 33-55-9305 069-3 B 4 144 0 25 … Uacs“: osovine, dužina preko odbojnika (LüP, dm), tovar i
        /// ukupna masa u celim tonama; tara = ukupno − tovar. Bez naslova obrasca ili sa neispravnim brojem kola nema rezultata. Čista funkcija.
        /// </summary>
        internal static List<KolaNaSpisku> WagenlisteGuterzug(string tekst)
        {
            var rez = new List<KolaNaSpisku>();
            if (!Regex.IsMatch(tekst ?? "", @"(?i)wagenliste\s+f\S{1,2}r\s+g\S{1,2}terz")) return rez;
            foreach (Match m in RedWagenliste.Matches(tekst.Replace("\r", "")))
            {
                var broj = Baza.BrojKolaUic.Cifre(m.Groups["k"].Value);
                if (!Baza.BrojKolaUic.KontrolnaIspravna(broj) || rez.Any(x => x.Broj == broj)) continue;
                double lad = int.Parse(m.Groups["l"].Value, CultureInfo.InvariantCulture) * 1000.0, uk = int.Parse(m.Groups["g"].Value, CultureInfo.InvariantCulture) * 1000.0;
                var k = new KolaNaSpisku { Broj = broj, Rb = int.Parse(m.Groups["rb"].Value, CultureInfo.InvariantCulture), Osovine = int.Parse(m.Groups["os"].Value, CultureInfo.InvariantCulture),
                    DuzinaM = int.Parse(m.Groups["d"].Value, CultureInfo.InvariantCulture) / 10.0, DuzinaIzvor = "spisak", Serija = m.Groups["s"].Value, Prazna = lad == 0, Natovarena = lad > 0 };
                if (uk - lad >= 8000 && uk - lad <= 45000) { k.NetoKg = lad; k.BrutoKg = uk; k.TaraKg = uk - lad; }
                rez.Add(k);
            }
            return rez;
        }

        private void ZameniSpisak(Dokument d, List<Linija> linije, Strana s)
        {
            var redovi = linije.Select(l => l.Celije.Select(c => Regex.IsMatch(c, @"^(\d\s+)+\d$") ? Regex.Replace(c, @"\s", "") : c).ToArray()).ToList();
            var izvor = s.Izvor == IzvorTeksta.Ocr ? "ocr" : "tekst";
            var docs = ExcelCitac.AnalizaRedova(redovi, kp, d.Fajl, izvor, s.Izvor == IzvorTeksta.Ocr ? "OCR" : "PDF", s.Izvor == IzvorTeksta.Ocr ? s.SrednjaPouzdanost : 0.95);
            var sp = docs.FirstOrDefault(x => x.Tip == TipDokumenta.SpisakKola)?.Spisak.FirstOrDefault() ?? new SpisakKola { KpNaveden = linije.Any(l => kp.JeKp(l.Tekst)) };
            // v3.3.0 (D2): poljski „Wykaz wagonów“ – broj kola u dve kolone + kontrolna cifra u trećoj, mase u kg; ima prednost kada tabela nije dala ista kola
            var wykaz = WykazWagonow(string.Join("\n", linije.Select(l => l.Tekst)));
            if (wykaz.Count > 0 && wykaz.Count >= sp.Kola.Count(k => Baza.BrojKolaUic.KontrolnaIspravna(Baza.BrojKolaUic.Cifre(k.Broj))))
            {
                sp.Kola = wykaz;
                sp.MasaUpisana = true;
                sp.NetoKg = wykaz.Sum(k => k.NetoKg ?? 0); sp.TaraKg = wykaz.Sum(k => k.TaraKg ?? 0); sp.BrutoKg = wykaz.Sum(k => k.BrutoKg ?? 0);
                var t0 = string.Join("\n", linije.Select(l => l.Tekst));
                double? Zbir(string natpis) { var mz = Regex.Match(t0, natpis + @"\s*:\s*(\d{4,8})(?!\d)", RegexOptions.IgnoreCase); return mz.Success ? double.Parse(mz.Groups[1].Value) : (double?)null; }
                sp.UkupnoNetoKg = Zbir("Netto") ?? sp.UkupnoNetoKg; sp.UkupnoTaraKg = Zbir("Tara") ?? sp.UkupnoTaraKg; sp.UkupnoBrutoKg = Zbir("Brutto") ?? sp.UkupnoBrutoKg;
            }
            // v3.3.2 (E1): teretnica stranog prevoznika (HŽ) – tekstualni izvor sa serijom, osovinama, dužinom i masama po kolima
            var terPrev = TeretnicaPrevoznika(string.Join("\n", linije.Select(l => l.Tekst)));
            if (terPrev.Count >= 2 && terPrev.Count >= sp.Kola.Count(k => Baza.BrojKolaUic.KontrolnaIspravna(Baza.BrojKolaUic.Cifre(k.Broj))))
            {
                sp.Kola = terPrev;
                sp.MasaUpisana = true;
                sp.NetoKg = terPrev.Sum(k => k.NetoKg ?? 0); sp.TaraKg = terPrev.Sum(k => k.TaraKg ?? 0); sp.BrutoKg = terPrev.Sum(k => k.BrutoKg ?? 0);
                sp.TeretnicaPrevoznika = true;
            }
            // v3.8.5 (B9): „Wagenliste für Güterzüge“
            var wg = WagenlisteGuterzug(s.Tekst);
            if (wg.Count >= 2 && wg.Count >= sp.Kola.Count(k => Baza.BrojKolaUic.KontrolnaIspravna(Baza.BrojKolaUic.Cifre(k.Broj))))
            {
                // poslednji redni broj obrasca: preskočen red (neispravan broj kola, prelom) znači nepotpun spisak
                sp.Kola = wg; sp.OcekivanoKola = Math.Max(wg.Max(k => k.Rb), wg.Count); sp.Nepotpun = sp.OcekivanoKola > wg.Count;
                sp.OpisNepotpunog = sp.Nepotpun ? "Wagenliste: pročitano " + wg.Count + " kola, poslednji RB " + sp.OcekivanoKola : "";
                sp.MasaUpisana = wg.Any(k => k.TaraKg.HasValue);
                if (wg.All(k => k.TaraKg.HasValue)) { sp.NetoKg = wg.Sum(k => k.NetoKg ?? 0); sp.TaraKg = wg.Sum(k => k.TaraKg ?? 0); sp.BrutoKg = wg.Sum(k => k.BrutoKg ?? 0); }
            }
            // v3.3.11 (V4, UID 2889 / posao 4052): FS distinta – kola, tara po kolima, NHM i red zbira u kg; ima prednost kada je pročitala bar isto ispravnih kola
            if (!sp.TeretnicaPrevoznika && wykaz.Count == 0)
            {
                var fs = FsDistinta(string.Join("\n", linije.Select(l => l.Tekst)), out var fsTara, out var fsBruto);
                if (fs.Count >= 2 && fs.Count >= sp.Kola.Count(k => Baza.BrojKolaUic.KontrolnaIspravna(Baza.BrojKolaUic.Cifre(k.Broj))))
                {
                    sp.Kola = fs;
                    sp.MasaUpisana = true;
                    sp.NetoKg = fs.Sum(k => k.NetoKg ?? 0); sp.TaraKg = fs.Sum(k => k.TaraKg ?? 0); sp.BrutoKg = fs.Sum(k => k.BrutoKg ?? 0);
                    // red zbira važi samo kada je jednak zbiru kola (± 0,5 %) – inače je deo distinte na drugoj strani
                    if (fsTara.HasValue && Math.Abs(fsTara.Value - sp.TaraKg.Value) <= 0.005 * fsTara.Value) sp.UkupnoTaraKg = fsTara;
                    if (fsBruto.HasValue && Math.Abs(fsBruto.Value - sp.BrutoKg.Value) <= 0.005 * fsBruto.Value) sp.UkupnoBrutoKg = fsBruto;
                    sp.TeretnicaPrevoznika = true;
                }
            }
            // v3.3.3 (B1–B3, UID 1726 CIT 23): kucani spisak CIT 23 sa skena – kolone masa po zaglavlju (neto + tara = bruto), plombe nisu NHM ni mase, red zbira samo
            // kada je zbir, NHM iz zaglavlja; ima prednost kada je pročitao bar isto ispravnih kola kao opšta analiza tabele
            if (!sp.TeretnicaPrevoznika && wykaz.Count == 0)
            {
                var tekstSpiska = string.Join("\n", linije.Select(l => l.Tekst));
                var cit = Cit23Kola(tekstSpiska, out var uk, out var nhmZ, out var zbirN);
                if (cit.Count >= 3 && cit.Count >= sp.Kola.Count(k => Baza.BrojKolaUic.KontrolnaIspravna(Baza.BrojKolaUic.Cifre(k.Broj))))
                {
                    sp.Kola = cit;
                    sp.MasaUpisana = true;
                    sp.NetoKg = cit.Sum(k => k.NetoKg ?? 0); sp.TaraKg = cit.Sum(k => k.TaraKg ?? 0); sp.BrutoKg = cit.Sum(k => k.BrutoKg ?? 0);
                    sp.UkupnoNetoKg = uk.neto; sp.UkupnoTaraKg = uk.tara; sp.UkupnoBrutoKg = uk.bruto;
                    if (nhmZ.Length >= 4) sp.NhmZaglavlje = nhmZ;
                    // (B4) potpunost: poslednji RB u tabeli i red zbira – nepotpun spisak sa skena ide na API za stranu, pa INTERNO
                    var poslednjiRb = Regex.Matches(tekstSpiska, @"(?m)^\s*(\d{1,3})\s+\d{2,4}\s?\S").Cast<Match>().Select(x => int.Parse(x.Groups[1].Value)).Where(x => x <= 200).DefaultIfEmpty(0).Max();
                    sp.OcekivanoKola = Math.Max(poslednjiRb, cit.Count); sp.ZbirNetoKg = zbirN?.neto;
                    if (zbirN != null || poslednjiRb > cit.Count)
                    {
                        sp.Nepotpun = true;
                        sp.OpisNepotpunog = "pročitano " + cit.Count + " kola" + (poslednjiRb > cit.Count ? ", poslednji RB u tabeli " + poslednjiRb : "")
                            + (zbirN != null ? ", red zbira (neto " + (zbirN.Value.neto / 1000).ToString("0.000", CultureInfo.InvariantCulture) + " t) ≠ zbir kolona" : "");
                    }
                }
            }
            // v3.3.4 (D1, D2, D4, C1): opšta tabela kola – broj kola bez kontrolne cifre (11 cifara, „Seznam vagonov“ UID 1772), mase u kg ili t, kolona koda
            // (NHM 9922, plombe) nije masa (UID 1779), red razlomljen u dva; ima prednost kada daje više ispravnih kola ili više masa; tabela koja se ne
            // zatvori (zbir ≠ red zbira, manje kola od poslednjeg RB) je nepotpuna → API za stranu
            if (!sp.TeretnicaPrevoznika && wykaz.Count == 0)
            {
                var tekstT = string.Join("\n", linije.Select(l => l.Tekst));
                var tab = TabelaKola.Procitaj(tekstT);
                // v3.8.2 (B14, UID 5002): mase u tonama na dve decimale – samo kada ni jedno ranije čitanje nema masu po kolima
                if (!tab.Kola.Concat(sp.Kola).Any(k => k.TaraKg.HasValue || k.NetoKg.HasValue || k.BrutoKg.HasValue) && TabelaKola.UTonama(tekstT) is TabelaKola.Rezultat tabT
                    && tabT.Kola.Count >= tab.Kola.Count) tab = tabT;
                if (TabelaImaPrednost(tab, sp.Kola))
                {
                    // v3.3.9 (R-L382, UID 1778 „CIT 23.pdf“: tabela sa tarom u tonama zamenila je kola spiska i izgubila NHM 9922 – spisak praznih kola dobio je
                    // VRNP natovarenog posla i zamenio njegovu teretnicu): opšta tabela ne čita NHM / RID / seriju – preuzimaju se sa ranije pročitanih istih kola
                    var ranija = sp.Kola.GroupBy(k => Baza.BrojKolaUic.Cifre(k.Broj)).ToDictionary(g => g.Key, g => g.First());
                    foreach (var tk in tab.Kola)
                        if (ranija.TryGetValue(Baza.BrojKolaUic.Cifre(tk.Broj), out var rk))
                        {
                            if (tk.Nhm.Length == 0) tk.Nhm = rk.Nhm;
                            if (tk.KemlerUn.Length == 0) tk.KemlerUn = rk.KemlerUn ?? "";
                            if (tk.Serija.Length == 0) tk.Serija = rk.Serija ?? "";
                            if ((tk.Uti == null || tk.Uti.Count == 0) && rk.Uti != null) tk.Uti = rk.Uti;
                            if ((tk.Mrn == null || tk.Mrn.Count == 0) && rk.Mrn != null) tk.Mrn = rk.Mrn;
                            tk.Rid |= rk.Rid;
                            if (rk.Prazna && !(tk.NetoKg > 0)) tk.Prazna = true;
                        }
                    sp.Kola = tab.Kola;
                    sp.MasaUpisana = tab.Kola.Any(k => k.TaraKg.HasValue);
                    sp.NetoKg = tab.Kola.Any(k => k.NetoKg.HasValue) ? tab.Kola.Sum(k => k.NetoKg ?? 0) : (double?)null;
                    sp.TaraKg = tab.Kola.Any(k => k.TaraKg.HasValue) ? tab.Kola.Sum(k => k.TaraKg ?? 0) : (double?)null;
                    sp.BrutoKg = tab.Kola.Any(k => k.BrutoKg.HasValue) ? tab.Kola.Sum(k => k.BrutoKg ?? 0) : (double?)null;
                    sp.UkupnoNetoKg = tab.UkupnoNeto ?? sp.UkupnoNetoKg; sp.UkupnoTaraKg = tab.UkupnoTara ?? sp.UkupnoTaraKg; sp.UkupnoBrutoKg = tab.UkupnoBruto ?? sp.UkupnoBrutoKg;
                    var poslednjiRbT = Regex.Matches(tekstT, @"(?m)^\s*(\d{1,3})[.,]?\s+\d{2}\s?\d{2}").Cast<Match>().Select(x => int.Parse(x.Groups[1].Value)).Where(x => x <= 200).DefaultIfEmpty(0).Max();
                    sp.OcekivanoKola = Math.Max(Math.Max(poslednjiRbT, tab.Kola.Count), tab.OcekivanoKola);
                    if (!tab.Zatvorena || poslednjiRbT > tab.Kola.Count) { sp.Nepotpun = true; sp.OpisNepotpunog = tab.Opis + (poslednjiRbT > tab.Kola.Count ? ", poslednji RB " + poslednjiRbT : ""); }
                }
            }
            // v3.3.4 (H1): stanice i prevozni put iz zaglavlja spiska (CIT 23 GTM, Seznam vagonov) kada ih opšta analiza nije dala
            {
                var (zOtp, zUp, zPut) = TabelaKola.Zaglavlje(string.Join("\n", linije.Select(l => l.Tekst)));
                if (string.IsNullOrEmpty(sp.OtpravnaTekst) && zOtp.Length > 0) sp.OtpravnaTekst = zOtp;
                if (string.IsNullOrEmpty(sp.UputnaTekst) && zUp.Length > 0) sp.UputnaTekst = zUp;
                // v3.3.11 (V12, UID 3080 Kol65.pdf): KOL-65 / K-200 – „izvozna stanica / uvozna stanica“ po redovima kola
                var (kOtp, kUp) = Kol65Stanice(string.Join("\n", linije.Select(l => l.Tekst)));
                if (string.IsNullOrEmpty(sp.OtpravnaTekst) && kOtp.Length > 0) sp.OtpravnaTekst = kOtp;
                if (string.IsNullOrEmpty(sp.UputnaTekst) && kUp.Length > 0) sp.UputnaTekst = kUp;
                if (string.IsNullOrEmpty(sp.PrelazniPut) && zPut.Length > 0) sp.PrelazniPut = zPut;
                // v3.3.14 (C3, R-L446 – UID 3609 K200/KOL-65): kolona „Dokument“ (178200) nije NHM – VRNP iz broja dokumenta se briše
                Kol65DokumentNijeNhm(sp.Kola, linije.Select(l => l.Tekst));
            }
            if (!sp.R62.Popunjena) sp.R62 = R62PoNatpisima(string.Join("\n", linije.Select(l => l.Tekst))) ?? R62SaSpiska(linije);
            if (!sp.R62.Popunjena || string.IsNullOrEmpty(sp.R62.Stanica) || string.IsNullOrEmpty(sp.R62.Broj))
                sp.R62 = R62PoObliku(string.Join("\n", linije.Select(l => l.Tekst)), kp.Uic) ?? sp.R62;
            sp.RidOznaka |= linije.Any(l => Regex.IsMatch(l.Tekst, @"\bRID\b[^\n]{0,20}\b[XxХх]\b"));
            RidSaSpiska(sp, linije.Select(l => l.Tekst));
            sp.Prevoznici = linije.Select(l => l.Tekst).Where(t => Regex.IsMatch(t, @"(?<!\d)\d{4}(?!\d)") && (kp.JeKp(t) || Regex.IsMatch(t, @"cargo|rail|prevoz|train|logistic", RegexOptions.IgnoreCase))).Take(10).ToList();
            sp.Datum = CimParser.NadjiDatum(string.Join("\n", linije.Select(l => l.Tekst)), out _, out _);
            sp.MasaUpisana |= ExcelCitac.MasaNaSpisku(linije.Select(l => l.Tekst));
            d.Spisak.Clear(); d.Spisak.Add(sp);
            d.Carinski.Clear();
            var mrn = docs.FirstOrDefault(x => x.Tip == TipDokumenta.TabelaMrn);
            if (mrn != null) d.Carinski.AddRange(mrn.Carinski);
            d.Opis = "spisak kola (" + (s.Izvor == IzvorTeksta.Ocr ? "OCR" : "PDF") + ", " + sp.Kola.Count + " kola" + (sp.R62.Popunjena ? ", r62 " + sp.R62.Tekst : "") + ")";
        }

        /// <summary>
        /// Opšta tabela kola ima prednost kada daje više ispravnih kola ili više masa. v3.8.1 (N61, 5812 „26IT5CY03IZ29524A8.pdf“ str. 15: 6 kola, zbir tabele se slaže,
        /// a opšta analiza dala 11 „kola“ iz cifara masa i bez ijedne mase): i kada su sva njena kola ispravna, red zbira se slaže, a ranije čitanje nema nijednu masu.
        /// </summary>
        internal static bool TabelaImaPrednost(TabelaKola.Rezultat tab, ICollection<KolaNaSpisku> ranije)
        {
            if (tab == null || tab.Kola.Count < 2) return false;
            int Isprav(IEnumerable<KolaNaSpisku> l) => l.Count(k => Baza.BrojKolaUic.KontrolnaIspravna(Baza.BrojKolaUic.Cifre(k.Broj)));
            int SaTarom(IEnumerable<KolaNaSpisku> l) => l.Count(k => k.TaraKg.HasValue);
            var ispravno = Isprav(ranije);
            return tab.Kola.Count > ispravno || (tab.Kola.Count == ispravno && SaTarom(tab.Kola) > SaTarom(ranije))
                || (tab.Zatvorena && tab.UkupnoTara.HasValue && Isprav(tab.Kola) == tab.Kola.Count && ranije.All(k => !k.TaraKg.HasValue && !k.NetoKg.HasValue && !k.BrutoKg.HasValue));
        }

        /// <summary>
        /// Identifikacija pošiljke po natpisima polja (mađarski/nemački spisak kola i dodatni list):
        /// „Versandbahnhof: 55 12740-7“, „Versand EVU: 2155“, „Versandnummer: 71166-3“. null ako nema sva tri.
        /// </summary>
        internal static Identifikacija R62PoNatpisima(string tekst)
        {
            var st = Regex.Match(tekst ?? "", @"(?:Versandbahnhof|gare expéditrice|otpravna stanica)\W{0,4}(\d{2})\s*[/ ]?\s*(\d{5}-?\d)(?!\d)", RegexOptions.IgnoreCase);
            var evu = Regex.Match(tekst ?? "", @"(?:Versand\s*EVU|EVU)\W{0,4}(\d{4})(?!\d)", RegexOptions.IgnoreCase);
            var br = Regex.Match(tekst ?? "", @"(?:Versandnummer|numéro d.expédition|broj otpravljanja)\W{0,4}(\d{5}-?\d)(?!\d)", RegexOptions.IgnoreCase);
            if (!st.Success || !evu.Success || !br.Success) return null;
            var r = new Identifikacija { Zemlja = st.Groups[1].Value, Stanica = st.Groups[2].Value, Preduzece = evu.Groups[1].Value, Broj = br.Groups[1].Value, Status = StatusRubrike.Popunjeno, Pouzdanost = 0.95 };
            r.Tekst = r.Zemlja + " " + r.Stanica + " " + r.Preduzece + " " + r.Broj;
            return r;
        }

        /// <summary>Identifikacija pošiljke na spisku kola: redovi sa ciframa posle oznake 62 / "Sendungs-Identifikation" / "Podaci o pošiljci".</summary>
        private static Identifikacija R62SaSpiska(List<Linija> linije)
        {
            var i = linije.FindIndex(l => Regex.IsMatch(TekstUtil.Kljuc(l.Tekst), @"sendungs|identifik|podaci o posiljci|identification|идентифик|drzava|otpravljanje|versand|otpremanje"));
            var r = new Identifikacija();
            if (i < 0) return r;
            var brojevni = linije.Skip(i + 1).Take(6)
                .Where(l => Regex.IsMatch(l.Tekst, @"\d") && !Regex.IsMatch(l.Tekst, @"\p{L}{4,}") || l.Celije.Count(c => Regex.IsMatch(c, @"^[\d\s\-]+$")) >= 2)
                .Take(2).ToList();
            if (brojevni.Count == 0) return r;
            var samoBrojevi = brojevni.Select(l =>
            {
                var cel = l.Celije.Where(c => Regex.IsMatch(c, @"^[\d\s\-]+$"));
                var nl = new Linija();
                nl.Reci.Add(new Rec { T = string.Join("   ", cel) });
                return nl;
            }).ToList();
            r.Status = StatusRubrike.Popunjeno;
            r.Pouzdanost = brojevni.SelectMany(l => l.Reci).Average(x => x.Pouzdanost);
            r.Tekst = string.Join(" / ", samoBrojevi.Select(l => l.Tekst));
            CimParser.PopuniR62(r, samoBrojevi);
            return r;
        }

        /// <summary>
        /// Identifikacija pošiljke sa spiska kola po obliku brojeva: zemlja + stanica ("72/16550-6", "72 16550-6"), šifra
        /// preduzeća uz KP/UIC ("KP 3212") i broj otpravljanja ("15690-0", različit od stanice). null ako nema stanice i broja.
        /// </summary>
        internal static Identifikacija R62PoObliku(string tekst, string uic)
        {
            var st = Regex.Match(tekst ?? "", @"(?<![\d/])(\d{2})\s*[/ ]\s*(\d{5}-\d)(?![\d])");
            if (!st.Success) return null;
            var broj = Regex.Matches(tekst, @"(?<![\d/])(\d{5}-\d)(?![\d])").Cast<Match>().Select(m => m.Groups[1].Value).FirstOrDefault(x => x != st.Groups[2].Value);
            if (broj == null) return null;
            var pred = Regex.Match(tekst, @"(?:KP|UIC)\W{0,3}(\d{4})(?!\d)|(?<!\d)(\d{4})\W{0,3}KP\b");
            var r = new Identifikacija { Zemlja = st.Groups[1].Value, Stanica = st.Groups[2].Value, Broj = broj, Status = StatusRubrike.Popunjeno, Pouzdanost = 0.8 };
            r.Preduzece = pred.Success ? pred.Groups[1].Value + pred.Groups[2].Value : "";
            r.Tekst = string.Join(" ", new[] { r.Zemlja, r.Stanica, r.Preduzece, r.Broj }.Where(x => x.Length > 0));
            return r;
        }

        /// <summary>
        /// v3.3.4 (registar R-E165): tekst sa OCR strane je sastavljen od bar jedne reči niske pouzdanosti (&lt; 0,60) – takav naziv (carinarnica) se ne prepisuje
        /// kao vrednost. Tekstualni PDF (bez OCR-a) je uvek pouzdan.
        /// </summary>
        internal static bool NepouzdaneReci(Strana s, string tekst)
        {
            if (s == null || s.Izvor != IzvorTeksta.Ocr || string.IsNullOrWhiteSpace(tekst)) return false;
            string K(string x) => Regex.Replace((x ?? "").ToUpperInvariant(), @"[^\p{L}\d]", "");
            foreach (var deo in Regex.Split(tekst, @"\s+").Select(K).Where(x => x.Length > 0))
            {
                var reci = s.Reci.Where(w => K(w.T) == deo).ToList();
                if (reci.Count > 0 && reci.All(w => w.Pouzdanost > 0 && w.Pouzdanost < 0.60)) return true;
            }
            return false;
        }

        private static void DopuniCarinske(CarinskiPodaci c, Strana s)
        {
            foreach (var l in Raspored.Linije(s.Reci))
            {
                var t = l.Tekst.ToUpperInvariant();
                var mrn = Regex.Matches(t, @"\b\d{2}[A-Z]{2}[A-Z0-9]{14}\b").Cast<Match>().Select(m => m.Value).ToList();
                var uti = Regex.Match(t, @"\b[A-Z]{3}[UJZ]\s?-?\d{6}\s?-?\d\b").Value;
                foreach (var m in mrn)
                {
                    if (!c.Mrn.Contains(m)) c.Mrn.Add(m);
                    if (uti.Length > 0) c.MrnPoUti.Add(new Mrn { Broj = m, Uz = Regex.Replace(uti, @"[\s-]", "") });
                }
                foreach (Match a in Regex.Matches(t, @"\b\d{2}[A-Z]{2}[A-Z0-9]{16,17}\b"))
                    if (t.Contains("ARC") && !c.Arc.Contains(a.Value)) c.Arc.Add(a.Value);
                // Tarifna oznaka robe: 6, 8 ili 10 cifara ("262190", "2621 90 00"); čuva se prvih 6 cifara (HS).
                if (!Regex.IsMatch(l.Tekst, @"\b(PIB|PDV|VAT|EORI|tel|fax|IBAN|account)\b", RegexOptions.IgnoreCase))
                    foreach (Match h in Regex.Matches(l.Tekst, @"(?<![\d.,/])(\d{4})\s?(\d{2})(?:\s?(\d{2}))?(?:\s?(\d{2}))?(?![\d.,/])"))
                    {
                        var hs = h.Groups[1].Value + h.Groups[2].Value;
                        var pogl = int.Parse(hs.Substring(0, 2));
                        if (pogl >= 1 && pogl <= 97 && !c.Tarife.Contains(hs)) c.Tarife.Add(hs);
                    }
                // Rok za podnošenje robe (tranzit): datum u redu sa "rok" / "[15 11" / "time limit"
                if (c.Rok.Length == 0 && Regex.IsMatch(l.Tekst, @"\brok\b|\bpox\b|\[15 11|time limit|frist|рок", RegexOptions.IgnoreCase))
                {
                    var dm = Regex.Match(l.Tekst, @"\b([0-3]?\d)[/.]([01]?\d)[/.](20\d{2})\b");
                    if (dm.Success) c.Rok = int.Parse(dm.Groups[1].Value).ToString("00") + "." + int.Parse(dm.Groups[2].Value).ToString("00") + "." + dm.Groups[3].Value;
                }
            }
            // MRN bez dve cifre godine ("RS011096C97P8ZK5" umesto "26RS011096C97P8ZK5"): dopuna godinom iz datuma na strani (predlog).
            if (!c.Mrn.Any(JeMrn))
            {
                var tekst = s.Tekst.ToUpperInvariant();
                var godina = Regex.Matches(tekst, @"\b[0-3]?\d[/.][01]?\d[/.]20(\d{2})\b").Cast<Match>().Select(m => m.Groups[1].Value).GroupBy(x => x).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault()
                             ?? (Regex.Match(c.Rok ?? "", @"20(\d{2})$") is var rg && rg.Success ? rg.Groups[1].Value : null);
                if (godina != null)
                    foreach (Match m in Regex.Matches(tekst, @"(?<![A-Z0-9])([A-Z]{2}\d{6}[A-Z0-9]{8})(?![A-Z0-9])"))
                    {
                        var kandidat = godina + m.Groups[1].Value;
                        if (JeMrn(kandidat) && Regex.Matches(kandidat, @"\d").Count >= 8 && !c.Mrn.Contains(kandidat)) c.Mrn.Add(kandidat);
                    }
            }
            // Broj izvozne deklaracije (JCI) "42072 / 23309 / 31.10.2026" → "42072/C1/23309/2026" i carinarnica ("CIS. MITROVICA" → "CI S. Mitrovica")
            if (c.BrojDeklaracije.Length == 0 && JciBroj.Match(s.Tekst) is var jb && jb.Success)
                c.BrojDeklaracije = jb.Groups[1].Value + "/C1/" + jb.Groups[2].Value + "/" + jb.Groups[3].Value;
            if (c.Carinarnica.Length == 0 && Regex.Match(s.Tekst, @"(?<![A-Za-z])C[IU]\s?([A-ZŠĐČĆŽ])\.?\s*([A-ZŠĐČĆŽ]{3,})") is var ca && ca.Success
                && !NepouzdaneReci(s, ca.Value))   // v3.3.4 (registar R-E165, GIPS „CI S. Abac“ umesto „Šabac“): nepouzdan OCR naziv carinarnice se ne predlaže
                c.Carinarnica = "CI " + ca.Groups[1].Value + ". " + ca.Groups[2].Value.Substring(0, 1) + ca.Groups[2].Value.Substring(1).ToLowerInvariant();
            // Polje "Sigurnost" [11 07]: jedna cifra ispod naziva polja.
            if (c.Sigurnost.Length == 0)
            {
                var naziv = s.Reci.FirstOrDefault(w => Regex.IsMatch(TekstUtil.Kljuc(w.T), @"^(sigurnost|security|curypnoc)"));
                if (naziv != null)
                {
                    var v = s.Reci.Where(w => Regex.IsMatch(w.T, @"^[0-4]$") && w.Cy > naziv.Cy + 0.004 && w.Cy < naziv.Cy + 0.03 && Math.Abs(w.Cx - naziv.Cx) < 0.06)
                        .OrderBy(w => w.Cy).FirstOrDefault();
                    if (v != null) c.Sigurnost = v.T;
                }
            }
        }

        /// <summary>Raspored reči po rubrikama za stranu (izbor obrasca, poravnanje) + ciljani OCR kućica na skenu.</summary>
        internal CimSablon.Rezultat Rasporedi(Prilog p, Strana s)
        {
            var r = sablon.Rasporedi(s.Reci, s.Raster);
            if (r.Poravnato) CiljaniOcr(p, s, r);
            return r;
        }

        /// <summary>
        /// Kućice iz šablona (mesec–dan–čas, NHM, r12, r62…) na skenu: isečak strane 300 dpi bez pregrada kućica, OCR samo
        /// cifara. Rezultat zamenjuje cifre opšteg OCR-a u toj kućici kada je pouzdan.
        /// </summary>
        private void CiljaniOcr(Prilog p, Strana s, CimSablon.Rezultat r)
        {
            // v3.3.6 (A2): posle nestanka memorije u prilogu nema ponovnog OCR-a (bio bi „Parameter is not valid“ / pad x86)
            if (PdfStrane.MemorijaPrekinuta) return;
            if (ocr == null || r.Obrazac == null || r.Obrazac.Kucice.Count == 0 || s.Izvor != IzvorTeksta.Ocr || p?.Sadrzaj == null) return;
            System.Drawing.Bitmap slika = null;
            try
            {
                slika = Slike.Ucitaj(p.Vrsta == VrstaPriloga.Pdf ? PdfCrtac.StranaUPng(p.Sadrzaj, s.Broj, 300) : PdfCrtac.SlikaOkrenuta(p.Sadrzaj));
                foreach (var kv in r.Obrazac.Kucice.OrderBy(k => k.Key, StringComparer.Ordinal))
                try
                {
                    var rub = Regex.Match(kv.Key, @"^\d+[ab]?").Value;
                    var o = r.NaStrani(kv.Value);
                    // v2.8.4: kućica preslikana van strane (ZIJIN C1-2298 str. 5, CIT: r62 donji red na y 1,02–1,03) – nema šta da se čita.
                    // Ranije je isečak van slike rušio GDI+ („Out of memory.“) i prekidao ciljani OCR svih ostalih kućica strane.
                    if (o == null || o[0] >= 1 || o[1] >= 1 || o[2] <= 0 || o[3] <= 0) continue;
                    bool Unutra(Rec w) => w.Cx >= o[0] && w.Cx <= o[2] && w.Cy >= o[1] && w.Cy <= o[3];
                    var postojece = r.Rubrika(rub).Where(Unutra).ToList();
                    var ocekivano = OcekivanoCifara(kv.Key);
                    var dbg = Environment.GetEnvironmentVariable("CIMPROVERA_ISECCI");
                    // dva isečka: osnovni i očišćen (proširen, bez isprekidanih pregrada i tačaka) – v2.8.1
                    var pokusaji = new List<(string t, double p, bool odg)>();
                    var cist = Slike.IsecakCifara(slika, o[0], o[1], o[2], o[3]);
                    // v2.8.4 (4.5): i zadebljan isečak (tanke, isprekidane cifre skena)
                    var debeo = Slike.IsecakCifara(slika, o[0], o[1], o[2], o[3], true);
                    foreach (var (vrsta, isecak, rec) in new[] { ("a", Slike.Isecak(slika, o[0], o[1], o[2], o[3], true), false), ("b", cist, false), ("c", cist, true), ("d", debeo, false), ("e", debeo, true) })
                    {
                        var (t0, p0) = ocr.Cifre(isecak, "0123456789-", rec);
                        if (!string.IsNullOrEmpty(dbg)) { Directory.CreateDirectory(dbg); File.WriteAllBytes(Path.Combine(dbg, Regex.Replace(p.Naziv, @"[^\w]", "_") + "_s" + s.Broj + "_k" + kv.Key + vrsta + "_" + Regex.Replace(t0 ?? "", @"\W", "") + "_" + (int)(p0 * 100) + ".png"), isecak); }
                        t0 = Regex.Replace(t0 ?? "", @"[^\d\- ]", "").Trim();
                        var n0 = t0.Count(char.IsDigit);
                        pokusaji.Add((t0, p0, ocekivano != null && ocekivano.Contains(n0) && Regex.IsMatch(t0, @"^[\d\-]+$")));
                    }
                    // i cifre opšteg OCR-a u kućici su jedan glas (kada imaju očekivan broj cifara)
                    var opste = string.Concat(postojece.OrderBy(w => w.X0).Select(w => Regex.Replace(w.T, @"[^\d]", "")));
                    if (ocekivano != null && ocekivano.Contains(opste.Length)) pokusaji.Add((opste, postojece.Average(w => w.Pouzdanost), true));
                    // glasanje: čitanje sa očekivanim brojem cifara koje daje više isečaka; nerešeno → veća pouzdanost
                    var odg = pokusaji.Where(x => x.odg).ToList();
                    var glasovi = odg.GroupBy(x => x.t).Select(g => (t: g.Key, n: g.Count(), p: g.Max(x => x.p))).OrderByDescending(g => g.n).ThenByDescending(g => g.p).ToList();
                    var izbor = glasovi.Count > 0 ? pokusaji.First(x => x.odg && x.t == glasovi[0].t) : pokusaji.OrderByDescending(x => x.p).First();
                    var t = izbor.t; var pouzd = glasovi.Count > 0 ? glasovi[0].p : izbor.p;
                    var cifara = t.Count(char.IsDigit);
                    var odgovara = izbor.odg;
                    if (cifara == 0 || (!odgovara && pouzd < 0.6)) continue;
                    // Tesseract sa ograničenim skupom znakova često ne daje pouzdanost – prihvata se kada broj cifara odgovara kućici.
                    // v2.8.1: kada isečci daju RAZLIČITE brojeve bez većine („498900“ / „158900“), čitanje nije pouzdano (≤ 0,5).
                    var vecina = glasovi.Count > 0 && glasovi[0].n >= 2;
                    // v2.8.4 (4.5): i jedno čitanje vrlo niske pouzdanosti kome drugi isečak protivreči („180100“ 0,12 uz „88“) – nije pouzdano
                    var sporno = (glasovi.Count > 1 && !vecina)
                                 || (!vecina && izbor.p < 0.3 && pokusaji.Any(x => x.t.Length > 0 && x.t != izbor.t && !izbor.t.Contains(x.t)));
                    // v3.0 (e, mail 782): jedini važeći glas je opšti OCR (nijedan isečak ga ne potvrđuje – rukom pisano „001784“ pročitano
                    // kao „007777“) – zadržava svoju pouzdanost, ne podiže se na 0,85 (inače postaje „siguran“ ključ r62)
                    var samoOpste = odg.Count > 0 && odg.All(x => x.t == opste) && !pokusaji.Take(5).Any(x => x.odg);
                    if (odgovara && !sporno && !samoOpste) pouzd = Math.Max(pouzd, vecina ? 0.9 : 0.85);
                    else if (sporno) pouzd = Math.Min(pouzd, 0.5);
                    // v2.8.4: sporno čitanje kućice ne zamenjuje cifre koje je opšti OCR već pročitao („2520“ u GIPS r24)
                    if (sporno && r.Rubrika(rub).Any(w => Regex.IsMatch(w.T ?? "", @"\d{2,}"))) continue;
                    if (cifara < postojece.Sum(w => w.T.Count(char.IsDigit)) && postojece.Average(w => w.Pouzdanost) >= pouzd) continue;
                    var nova = new Rec { T = t, X0 = o[0], Y0 = o[1], X1 = o[2], Y1 = o[3], Pouzdanost = Math.Round(pouzd, 2) };
                    if (!r.Rubrike.TryGetValue(rub, out var lista)) r.Rubrike[rub] = lista = new List<Rec>();
                    // u kućici ostaju samo slova (npr. naziv mesta); cifre daje ciljani OCR
                    lista.RemoveAll(w => Unutra(w) && !Regex.IsMatch(w.T, @"\p{L}{3,}"));
                    lista.Add(nova);
                    r.Dodela.Add((nova, rub, false));
                }
                // greška jedne kućice ne prekida ostale
                catch (Exception ex) { PdfStrane.Oom(ex); log?.Upozorenje("Ciljani OCR kućice " + kv.Key + " nije uspeo (str. " + s.Broj + "): " + ex.GetType().Name + ": " + ex.Message); }
            }
            catch (Exception ex) { PdfStrane.Oom(ex); log?.Upozorenje("Ciljani OCR kućica nije uspeo (str. " + s.Broj + "): " + ex.GetType().Name + ": " + ex.Message); }
            finally { slika?.Dispose(); }
        }

        /// <summary>v3.3.3 (C4): rubrike teksta (nazivi, stanice, prilozi, pečat) u kojima besmislen OCR ustupa mesto API-ju.</summary>
        private static readonly HashSet<string> RubrikeTekstaApi = new HashSet<string> { "1", "4", "10", "16", "18", "58a" };
        /// <summary>v3.3.3 (C2): pošiljalac, primalac, uputna i otpravna – API ≥ 0,70 kada OCR nije čitljiv.</summary>
        private static readonly HashSet<string> RubrikeImenaApi = new HashSet<string> { "1", "4", "10", "16" };

        /// <summary>Ćirilična slova koja OCR za latinicu čita kao slična latinična (ЗВОРНИК → 3BOPHHK, ЖРС → XPC).</summary>
        private static readonly Dictionary<char, string> CirilicaKaoLatinica = new Dictionary<char, string>
        {
            ['А'] = "A", ['В'] = "B", ['Е'] = "E", ['К'] = "K", ['М'] = "M", ['Н'] = "H", ['О'] = "O", ['Р'] = "P", ['С'] = "C", ['Т'] = "T", ['Х'] = "X", ['З'] = "3",
            ['И'] = "H", ['Л'] = "N", ['П'] = "N", ['Ж'] = "X", ['Б'] = "6", ['У'] = "Y", ['Ч'] = "Y", ['Ш'] = "W", ['Ц'] = "U", ['Ј'] = "J", ['Д'] = "A", ['Г'] = "r",
        };

        /// <summary>
        /// v3.3.3 (C4): OCR rubrike je besmislen u odnosu na API – razlog ili null. (1) API je ćirilica, a OCR je ista reč pročitana latiničnim slovima sličnog oblika
        /// („3BOPHHK HOBM“ = ЗВОРНИК НОВИ); (2) bar trećina reči OCR-a meša cifre i slova („6p.“, „3BOPHHK“, „j5-“) ili mala i velika slova usred reči („npeBo3“).
        /// </summary>
        internal static string OcrBesmislen(string ocr, string api)
        {
            ocr = (ocr ?? "").Trim(); api = (api ?? "").Trim();
            if (ocr.Length == 0 || api.Length == 0) return null;
            if (Regex.IsMatch(api, @"\p{IsCyrillic}"))
            {
                var lat = new string(api.ToUpperInvariant().SelectMany(ch => CirilicaKaoLatinica.TryGetValue(ch, out var l) ? l : ch.ToString()).ToArray());
                foreach (var w in Regex.Matches(ocr.ToUpperInvariant(), @"[\p{L}\d]{4,}").Cast<Match>().Select(m => m.Value))
                    if (Regex.Matches(lat, @"[\p{L}\d]{4,}").Cast<Match>().Any(m => Saobracaj.Common.Text.TekstUtil.Rastojanje(m.Value, w) <= Math.Max(1, w.Length / 4)))
                        return "ćirilica pročitana kao latinica";
            }
            var reci = Regex.Matches(ocr, @"[\p{L}\d][\p{L}\d.\-]*").Cast<Match>().Select(m => m.Value.Trim('.', '-')).Where(w => w.Length >= 2).ToList();
            if (reci.Count == 0) return null;
            var los = reci.Count(w => (Regex.IsMatch(w, @"\d") && Regex.IsMatch(w, @"\p{L}") && !Regex.IsMatch(w, @"^\d+(?:st|nd|rd|th|[a-zA-Z])$|^[A-Z]{1,4}\d+$|^\d+[A-Z]{1,3}$"))
                                     || Regex.IsMatch(w, @"\p{Ll}\p{Lu}")
                                     // „6p“ = ćirilično „бр“ (natpis „Кола бр.“, „Пошиљка бр.“) pročitano latinicom
                                     || w == "6p");
            return los * 3 >= reci.Count ? "reči od mešanih cifara i slova (" + los + " od " + reci.Count + ")" : null;
        }

        private static readonly string[] VazneRubrike = { "1", "4", "7", "9", "10", "13", "14", "16", "18", "20", "21", "24", "25", "29", "57", "58a", "62" };

        /// <summary>Lokalno čitanje rubrike je pouzdano (popunjeno, OCR ≥ 0,85; r62 bez nesigurnih cifara) – API ga ne menja, samo poredi.</summary>
        private static bool PouzdanoLokalno(string id, Rubrika lok) =>
            lok != null && lok.Status == StatusRubrike.Popunjeno && lok.Pouzdanost >= 0.85
            && !(id == "62" && lok is Identifikacija i && (i.NepouzdanoCitanje || i.NesigurniDelovi.Count > 0 || i.OcrSum));

        /// <summary>
        /// v3.2 (0a/3): strana tovarnog lista sa OCR &lt; 0,80 ili nečitljivom rubrikom ide na Claude API (slika strane, JPEG 200 dpi).
        /// Rubrika iz API-ja zamenjuje OCR samo kada: ima citat, API pouzdanost ≥ 0,80, prolazi proveru (kontrolne cifre, mase) i lokalno
        /// čitanje nije pouzdano (nečitljivo ili OCR &lt; 0,85). Pouzdano lokalno čitanje se ne menja – kad se razlikuje od API-ja → INTERNO.
        /// Prazna rubrika bez mastila se ne popunjava iz API-ja. Vraća novi list (rubrike ponovo raščlanjene) ili null; svaka strana ide u dnevnik.
        /// </summary>
        /// <summary>
        /// v3.3.4: rubrika (osim <paramref name="id"/>) čiji je OCR tekst na istoj strani isti kao vrednost API-ja (sličnost ≥ 0,60, bar 8 znakova) – API je
        /// pročitao drugo polje obrasca (r7 → sadržaj r9, r4 → sadržaj r7). null kada takve rubrike nema.
        /// </summary>
        internal static string TudjaRubrika(CimList c, string id, string api)
        {
            var a = Regex.Replace(api ?? "", @"\s+", " ").Trim();
            if (c == null || a.Length < 8) return null;
            foreach (var r in new[] { "1", "4", "7", "8", "9", "10", "12", "13", "16", "18", "21", "24", "25", "29", "57", "62" })
            {
                if (r == id) continue;
                // v3.3.5 (C6, INDEKS 054 – API r13 „13.3 3212 KP, 7853 GPR…“ i r58a „Kombinovani prevoz … UIC CODE KP 3212“ odbijeni kao „tuđa rubrika“): r13, r57
                // i r58a po prirodi nose iste prevoznike (KP 3212) – sličnost među njima nije znak da je API pročitao pogrešno polje
                if (SrodneRubrike.Contains(id) && SrodneRubrike.Contains(r)) continue;
                var t = Regex.Replace(Motor.RubrikaLista(c, r)?.Tekst ?? "", @"\s+", " ").Trim();
                if (t.Length >= 8 && CitanjeApi.SlicnostTeksta(t, a) >= 0.60) return r;
            }
            return null;
        }
        /// <summary>v3.3.5 (C6): rubrike koje nose iste prevoznike (r13 prevozni put, r57 prevoznici, r58a ugovorni prevoznik).</summary>
        private static readonly HashSet<string> SrodneRubrike = new HashSet<string> { "13", "57", "58a" };

        /// <summary>
        /// v3.3.5 (B4, odluka korisnika 2.12.): prioritetne rubrike prijema i otpreme (r1, r4, r7, r10, r13, r16, r18, r21, r23, r24, r57, r62) i pečat r58a –
        /// na skenu kod neslaganja OCR-a i API-ja važi API (citat, ≥ 0,75, provera bez greške, nije tekst druge rubrike), ne „zadržan OCR“.
        /// </summary>
        internal static readonly HashSet<string> PrioritetneRubrike = new HashSet<string> { "1", "4", "7", "10", "13", "16", "18", "21", "23", "24", "57", "62", "58a" };

        /// <summary>v3.3.5 (C6, INDEKS 054: API r7 „… ist EurologSystem doo Beograd“ 0,75 i r58a „Kombinovani prevoz … UIC CODE KP 3212“ 0,70 odbijeni): prag API-ja za prioritetne rubrike.</summary>
        internal const double PragApiPrioritetne = 0.70;

        /// <summary>v3.6.0 (A8): rubrike za koje se API isečak traži kada čitanje cele strane nije dovoljno (S2: r62 62 %, r4 79 %, r23 67 %, r7 87 %).</summary>
        internal static readonly HashSet<string> RubrikeIsecka = new HashSet<string> { "62", "4", "7", "23" };

        /// <summary>
        /// v3.6.0 (A8): isečak rubrike ide na API samo za sken, kada rubrika postoji u šablonu, ima sadržaj (OCR ili mastilo ili API vrednost), a API cele strane
        /// je nesiguran: r62 ispod 0,80 ili ne prolazi proveru (oblik, kontrolna cifra, stanica); r4/r7/r23 ispod praga prioritetnih rubrika (0,70).
        /// </summary>
        private bool TrebaIsecak(string id, ApiRubrika ar, Rubrika lok, Strana s, CimSablon.Rezultat r)
        {
            if (!RubrikeIsecka.Contains(id) || s.Izvor != IzvorTeksta.Ocr || Api == null || r?.Obrazac == null || !r.Obrazac.Rubrike.ContainsKey(id)) return false;
            var imaSadrzaj = (lok != null && lok.Status != StatusRubrike.Prazno) || (r.Mastilo(id) is double m && m > Pragovi.Mastilo) || !string.IsNullOrWhiteSpace(ar?.Vrednost);
            if (!imaSadrzaj) return false;
            return TrebaIsecakPoApi(id, ar?.Vrednost, ar?.Pouzdanost ?? 0, v => CitanjeApi.Invarijanta("62", v, cfg.LuhnZemlje, StanicaPostoji).Item2);
        }

        /// <summary>v3.6.0 (A8): r62 u kojoj je upisan samo broj otpravljanja („18663“, „17870-0“) – bez zemlje, stanice i preduzeća.</summary>
        internal static bool SamoBrojOtpravljanja(string v) => Regex.IsMatch((v ?? "").Trim(), @"^\d{4,6}(?:\s?-\s?\d)?$");

        /// <summary>v3.8.2 (B2, N67: 1726 „18663“, 2863 „18664“): dva čitanja daju isti broj otpravljanja, bar jedno ≥ 0,80.</summary>
        internal static bool IstiBrojOtpravljanja(ApiRubrika cela, ApiRubrika isecak)
        {
            if (cela == null || isecak == null || ReferenceEquals(cela, isecak) || !cela.ImaDokaz || !isecak.ImaDokaz) return false;
            string Cif(string x) => Regex.Replace(x ?? "", @"\D", "");
            return SamoBrojOtpravljanja(cela.Vrednost) && SamoBrojOtpravljanja(isecak.Vrednost) && Cif(cela.Vrednost) == Cif(isecak.Vrednost)
                && Math.Max(cela.Pouzdanost, isecak.Pouzdanost) >= CitanjeApi.PragApi;
        }

        /// <summary>v3.8.2 (B4, N69: 3617 str. 12): cela strana i isečak daju isti tekst (iste cifre, sličnost ≥ 0,90, bar 8 slova), oba ≥ 0,30.</summary>
        internal static bool IstoCitanje(ApiRubrika cela, ApiRubrika isecak)
        {
            if (cela == null || isecak == null || ReferenceEquals(cela, isecak) || !cela.ImaDokaz || !isecak.ImaDokaz) return false;
            if (Math.Min(cela.Pouzdanost, isecak.Pouzdanost) < PragR62Niski) return false;
            string Cif(string x) => Regex.Replace(x ?? "", @"\D", "");
            return Regex.Matches(cela.Vrednost ?? "", @"\p{L}").Count >= 8 && Cif(cela.Vrednost) == Cif(isecak.Vrednost)
                && CitanjeApi.SlicnostTeksta(cela.Vrednost, isecak.Vrednost) >= 0.90;
        }

        /// <summary>
        /// v3.8.2 (B3, N68: 2638 str. 8, 1700): X u r23 iz obrade slike, a API kaže da je kućica prazna (≥ 0,85). Skida se samo kada r21 nema nijedan RID znak
        /// (UN broj, RID, klasa, Kemler) – RID podaci posla dolaze iz r21, pa nijedan stvaran RID ne može da se izgubi.
        /// </summary>
        internal static bool LazniXr23(CimList c, ApiRubrika ar)
        {
            if (c?.R23 == null || !c.R23.Popunjena || ar == null || ar.Pouzdanost < 0.85) return false;
            if ((c.R21?.UnBrojevi?.Any(u => !string.IsNullOrWhiteSpace(u)) ?? false) || (c.R21?.RidKlase?.Count ?? 0) > 0) return false;
            var t = c.R21?.Tekst ?? "";
            if (Regex.Matches(t, @"\p{L}").Count < 4 || c.R21.Status == StatusRubrike.Necitljivo) return false;   // code-review 3.8.2: nepročitana r21 nije dokaz da nema RID-a
            return !Regex.IsMatch(t, @"(?i)(?<![A-Za-z])(?:RID|ADR|klas[ae]?\s*\d|class\s*\d|Kemler|UN\s*-?\s*\d{4}|\d{2,3}\s*/\s*\d{4})(?![A-Za-z])")
                && Pravila.RidPrepoznavac.Prepoznaj(t, false).Count == 0;
        }

        /// <summary>v3.6.0 (A8): odluka po odgovoru API-ja za celu stranu (bez slike) – za testove.</summary>
        internal static bool TrebaIsecakPoApi(string id, string vrednost, double pouzdanost, Func<string, bool> r62Prolazi)
        {
            if (id == "62") return pouzdanost < CitanjeApi.PragApi || string.IsNullOrWhiteSpace(vrednost) || !r62Prolazi(vrednost);
            return pouzdanost < PragApiPrioritetne;
        }

        /// <summary>v3.8.0 (A8, odluka u PROMPT_v3.8.0 A8): rub isečka 3 % strane (bilo 1 % – deo r62 van okvira šablona).</summary>
        internal const double RubIsecka = 0.03;

        /// <summary>v3.8.0 (A8): najniža pouzdanost r62 iz isečka koja se uopšte razmatra (samo uz invarijantu i potvrdu drugim čitanjem).</summary>
        internal const double PragR62Niski = 0.30;

        /// <summary>
        /// v3.8.0 (A8, odluka korisnika u PROMPT_v3.8.0): r62 iz isečka sa pouzdanošću 0,30–0,70 sme da se razmatra samo kada prolazi oblik (zemlja, stanica,
        /// preduzeće, broj), kontrolnu cifru stanice (zemlja iz LuhnZemlje – bez kontrolne cifre nema provere), stanicu u šifarniku i RICS ↔ država
        /// (država preduzeća iz RICS 2021 = država iz šifre zemlje). Potvrda drugim čitanjem se traži posebno (<see cref="IstaR62"/>).
        /// </summary>
        internal static bool R62NiskaPrihvatljiva(string v, ICollection<string> luhnZemlje, Func<string, bool> stanicaPostoji)
        {
            if (!CitanjeApi.Invarijanta("62", v, luhnZemlje, stanicaPostoji).prolazi) return false;
            var a = CitanjeApi.R62IzTeksta(v);
            string Cif(string x) => Regex.Replace(x ?? "", @"\D", "");
            var z = Cif(a.Zemlja); var st = Cif(a.Stanica); var pr = Cif(a.Preduzece);
            if (st.Length != 6 || !(luhnZemlje?.Contains(z) ?? false)) return false;
            var dz = Pravila.RicsKodovi.DrzavaUic(z); var dp = Pravila.RicsKodovi.DrzavaPreduzeca(pr);
            return dz != null && dp != null && string.Equals(dz, dp, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// v3.8.1 (R-L663, A7, „Prahovo br.2.pdf“ – 56 12006-3 3080 06903-5): cela r62 u propisanom obliku (zemlja, stanica 12345-6, preduzeće, broj
        /// 12345-6), sa ispravnom kontrolnom cifrom stanice i državom koja odgovara preduzeću (sva tri uslova odluke A7). Za zemlje iz LuhnZemlje važi stroža R62NiskaPrihvatljiva.
        /// </summary>
        internal static bool CelaR62UObliku(string v, ICollection<string> luhnZemlje)
        {
            var m = Regex.Match((v ?? "").Trim(), @"^(\d{2})\s+(\d{5})-?(\d)\s+(\d{4})\s+\d{5}-\d$");
            if (!m.Success || (luhnZemlje?.Contains(m.Groups[1].Value) ?? false)) return false;
            if (!Baza.PosaoIzDokumenata.KontrolnaStanice(m.Groups[2].Value, m.Groups[3].Value[0])) return false;
            var dz = Pravila.RicsKodovi.DrzavaUic(m.Groups[1].Value); var dp = Pravila.RicsKodovi.DrzavaPreduzeca(m.Groups[4].Value);
            return dz != null && dp != null && string.Equals(dz, dp, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>v3.8.0 (A8): dva čitanja r62 su ista kada su im sve cifre iste (razmaci i crtice se ne broje).</summary>
        internal static bool IstaR62(string a, string b)
        {
            var x = Regex.Replace(a ?? "", @"\D", ""); var y = Regex.Replace(b ?? "", @"\D", "");
            return x.Length >= 15 && x == y;
        }

        /// <summary>v3.8.0 (A8): „nečitljivo i za čoveka“ – rubrika ima mastilo, a ni isečak ni drugo čitanje (druga obrada) ne daju vrednost od bar 0,30.
        /// Takva rubrika se ne računa u cilj čitanja (S2) – navodi se posebno.</summary>
        internal static bool NecitljivoZaCoveka(ApiRubrika prvo, ApiRubrika drugo) =>
            (prvo == null || string.IsNullOrWhiteSpace(prvo.Vrednost) || prvo.Pouzdanost < PragR62Niski)
            && (drugo == null || string.IsNullOrWhiteSpace(drugo.Vrednost) || drugo.Pouzdanost < PragR62Niski);

        /// <summary>v3.8.0 (A8): druga obrada isečka – sivo, pojačan kontrast (drugo čitanje iste rubrike).</summary>
        private static System.Drawing.Bitmap SivaKontrast(System.Drawing.Bitmap izvor)
        {
            var b = new System.Drawing.Bitmap(izvor.Width, izvor.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
            const float k = 1.6f, t = (1f - k) / 2f;
            var m = new System.Drawing.Imaging.ColorMatrix(new[]
            {
                new[] { 0.299f * k, 0.299f * k, 0.299f * k, 0, 0 },
                new[] { 0.587f * k, 0.587f * k, 0.587f * k, 0, 0 },
                new[] { 0.114f * k, 0.114f * k, 0.114f * k, 0, 0 },
                new[] { 0f, 0, 0, 1, 0 },
                new[] { t, t, t, 0, 1 },
            });
            using (var g = System.Drawing.Graphics.FromImage(b))
            using (var ia = new System.Drawing.Imaging.ImageAttributes())
            {
                ia.SetColorMatrix(m);
                g.DrawImage(izvor, new System.Drawing.Rectangle(0, 0, b.Width, b.Height), 0, 0, izvor.Width, izvor.Height, System.Drawing.GraphicsUnit.Pixel, ia);
            }
            return b;
        }

        /// <summary>v3.6.0 (A8): API čita isečak jedne rubrike (300 dpi, rub 3 % strane od 3.8.0); null ako isečak ne može da se napravi ili API ne odgovori.</summary>
        /// <summary>
        /// v3.8.0 (A8, korisnik 22.12.: „za isečke koje ne možeš da pročitaš sa velikom sigurnošću koristeći sonnet, prebaci na opus pa uporedi rezultat i bolji
        /// prihvataj“): da li isečak treba pročitati i jačim modelom – bez dokaza, pouzdanost ispod praga prioritetne rubrike, ili r62 koja ne prolazi invarijantu.
        /// </summary>
        internal static bool TrebaJaciModel(string id, ApiRubrika ai, ICollection<string> luhnZemlje, Func<string, bool> stanicaPostoji) =>
            ai == null || !ai.ImaDokaz || ai.Pouzdanost < PragApiPrioritetne
            || id == "62" && !R62NiskaPrihvatljiva(ai.Vrednost, luhnZemlje, stanicaPostoji);

        /// <summary>
        /// v3.8.0 (A8): bolji od dva čitanja istog isečka (osnovni i jači model). r62: iste cifre oba modela = potvrda (pouzdanost najmanje prag prioritetne, uz
        /// oblik, kontrolnu cifru i RICS ↔ država); inače prednost ima čitanje koje prolazi invarijantu, pa veća pouzdanost. Ostale rubrike: dokaz, pa veća
        /// pouzdanost. Vraća izabrano čitanje i opis izbora (null kada nijedno nema dokaz). Čista funkcija.
        /// </summary>
        internal static (ApiRubrika izbor, string opis) BoljiIsecak(string id, ApiRubrika osnovni, ApiRubrika jaci, ICollection<string> luhnZemlje, Func<string, bool> stanicaPostoji)
        {
            bool Dokaz(ApiRubrika x) => x != null && x.ImaDokaz;
            if (!Dokaz(osnovni) && !Dokaz(jaci)) return (null, null);
            if (!Dokaz(jaci)) return (osnovni, "jači model bez vrednosti – ostaje osnovni");
            if (!Dokaz(osnovni)) return (jaci, "osnovni model bez vrednosti – jači model");
            if (id == "62")
            {
                var pun = R62NiskaPrihvatljiva(jaci.Vrednost, luhnZemlje, stanicaPostoji) ? jaci : R62NiskaPrihvatljiva(osnovni.Vrednost, luhnZemlje, stanicaPostoji) ? osnovni : null;
                if (pun != null && IstaR62(osnovni.Vrednost, jaci.Vrednost) && Math.Max(osnovni.Pouzdanost, jaci.Pouzdanost) >= PragR62Niski)
                    return (new ApiRubrika { Vrednost = pun.Vrednost, Citat = pun.Citat, Pouzdanost = Math.Max(PragApiPrioritetne, Math.Max(osnovni.Pouzdanost, jaci.Pouzdanost)) },
                            "oba modela daju iste cifre – potvrda");
                if (IstaR62(osnovni.Vrednost, jaci.Vrednost) && CelaR62UObliku(jaci.Vrednost, luhnZemlje) && Math.Max(osnovni.Pouzdanost, jaci.Pouzdanost) >= PragApiPrioritetne)
                    return (jaci, "oba modela daju istu celu r62 u propisanom obliku – potvrda");
                bool Pun(ApiRubrika x) => R62NiskaPrihvatljiva(x.Vrednost, luhnZemlje, stanicaPostoji);
                if (Pun(jaci) && !Pun(osnovni)) return (jaci, "samo jači model daje punu r62 (kontrolna cifra, RICS ↔ država)");
                if (Pun(osnovni) && !Pun(jaci)) return (osnovni, "samo osnovni model daje punu r62 (kontrolna cifra, RICS ↔ država)");
                // v3.8.0 (R-L648, arhiva v380c – voz 284): deo r62 („175500“) sa većom pouzdanošću jačeg modela prešao je prag i zamenio
                // čitanje cele strane → lažna GREŠKA R62-OBLIK. Za r62 jači model odlučuje samo punom r62 ili potvrdom istih cifara.
                return (osnovni, Pun(osnovni) ? "oba modela daju punu r62, a cifre se razlikuju – ostaje osnovni" : "nijedan model ne daje punu r62 – ostaje osnovni");
            }
            return jaci.Pouzdanost > osnovni.Pouzdanost ? (jaci, "jači model sa većom pouzdanošću") : (osnovni, "osnovni model sa većom ili istom pouzdanošću");
        }

        /// <summary>v3.8.1 (R-L661): kratak tekst je pravi početak dužeg (bar 10 slova i cifara, a duži ima bar još 5) – isečak je izgubio donje redove rubrike.</summary>
        internal static bool PocetakPunijeg(string kratak, string pun)
        {
            string K(string x) => Regex.Replace(TekstUtil.Kljuc(x ?? ""), @"[^\p{L}\p{Nd}]", "");
            var a = K(kratak); var b = K(pun);
            return a.Length >= 10 && b.Length >= a.Length + 5 && b.StartsWith(a, StringComparison.Ordinal);
        }

        private ApiRubrika ApiIsecak(Prilog p, Strana s, CimSablon.Rezultat r, string id, ref System.Drawing.Bitmap slika, Newtonsoft.Json.Linq.JObject zapis, bool drugaObrada = false, string model = null)
        {
            if (PdfStrane.MemorijaPrekinuta || p?.Sadrzaj == null) return null;
            try
            {
                var o = r.NaStrani(r.Obrazac.Rubrike[id]);
                if (o == null || o[0] >= 1 || o[1] >= 1 || o[2] <= 0 || o[3] <= 0) return null;
                if (slika == null) slika = Slike.Ucitaj(p.Vrsta == VrstaPriloga.Pdf ? PdfCrtac.StranaUPng(p.Sadrzaj, s.Broj, 300) : PdfCrtac.SlikaOkrenuta(p.Sadrzaj));
                int x0 = Math.Max(0, (int)((o[0] - RubIsecka) * slika.Width)), y0 = Math.Max(0, (int)((o[1] - RubIsecka) * slika.Height));
                int x1 = Math.Min(slika.Width, (int)Math.Ceiling((o[2] + RubIsecka) * slika.Width)), y1 = Math.Min(slika.Height, (int)Math.Ceiling((o[3] + RubIsecka) * slika.Height));
                if (x1 - x0 < 20 || y1 - y0 < 10) return null;
                byte[] png;
                using (var isecak = slika.Clone(new System.Drawing.Rectangle(x0, y0, x1 - x0, y1 - y0), System.Drawing.Imaging.PixelFormat.Format24bppRgb))
                using (var obradjen = drugaObrada ? SivaKontrast(isecak) : null)
                using (var ms = new MemoryStream()) { (obradjen ?? isecak).Save(ms, System.Drawing.Imaging.ImageFormat.Png); png = ms.ToArray(); }
                var mod = string.IsNullOrWhiteSpace(model) ? cfg.ApiModelIsecak : model;
                var a = Api.Procitaj(png, Path.GetFileName(p.Naziv ?? "") + ", str. " + s.Broj + " (isečak r" + id + (drugaObrada ? ", druga obrada" : "") + (string.IsNullOrWhiteSpace(model) ? "" : ", " + model) + ")", CitanjeApi.SistemIsecak(id), mod);
                var isecci = zapis["isecci"] as Newtonsoft.Json.Linq.JArray ?? (Newtonsoft.Json.Linq.JArray)(zapis["isecci"] = new Newtonsoft.Json.Linq.JArray());
                var modelZapis = string.IsNullOrWhiteSpace(mod) ? cfg.ApiModel : mod;
                if (a == null) { isecci.Add(new Newtonsoft.Json.Linq.JObject { ["r"] = id, ["druga_obrada"] = drugaObrada, ["model"] = modelZapis, ["greska"] = Api.PoslednjaGreska }); return null; }
                a.Rubrike.TryGetValue(id, out var ar);
                isecci.Add(new Newtonsoft.Json.Linq.JObject { ["r"] = id, ["druga_obrada"] = drugaObrada, ["model"] = modelZapis, ["iz_kesa"] = a.IzKesa, ["vrednost"] = ar?.Vrednost ?? "", ["pouzdanost"] = ar?.Pouzdanost ?? 0,
                    ["tokeni"] = new Newtonsoft.Json.Linq.JObject { ["ulaz"] = a.Ulaz, ["izlaz"] = a.Izlaz } });
                return ar;
            }
            catch (Exception ex) { PdfStrane.Oom(ex); return null; }
        }

        private CimList PrimeniApi(Prilog p, Strana s, CimSablon.Rezultat r, CimList c, out List<string> prihvacene, out List<string> napomene, out List<ApiKandidat> kandidati)
        {
            prihvacene = null; napomene = null; kandidati = new List<ApiKandidat>();
            if (Api == null || r?.Obrazac == null) return null;
            var ocrP = s.Izvor == IzvorTeksta.Ocr ? Math.Round(s.SrednjaPouzdanost, 2) : 1.0;
            var necitljive = CitanjeApi.TrazeneRubrike.Concat(VazneRubrike).Distinct()
                .Where(id => r.Obrazac.Rubrike.ContainsKey(id) && RubrikaLista(c, id)?.Status == StatusRubrike.Necitljivo).ToList();
            // v3.2 (tačka 3, UMIAS 347): r62 sa nesigurnim ciframa (ili OCR < 0,70) je označena kao nečitljiva (R62-NECITLJIVA) – i ona šalje stranu
            if (r.Obrazac.Rubrike.ContainsKey("62") && c.R62 != null && c.R62.Status == StatusRubrike.Popunjeno && !necitljive.Contains("62")
                && (c.R62.NepouzdanoCitanje || c.R62.NesigurniDelovi.Count > 0 || c.R62.Pouzdanost < 0.70)) necitljive.Add("62");
            // v3.3.3 (G1): r62 čija kontrolna cifra stanice ne prolazi proveru (Luhn, samo zemlje iz LuhnZemlje) – API za r62
            if (r.Obrazac.Rubrike.ContainsKey("62") && c.R62 != null && c.R62.Status == StatusRubrike.Popunjeno && !necitljive.Contains("62")
                && cfg.LuhnZemlje.Contains(Regex.Replace(c.R62.Zemlja ?? "", @"\D", "")) && Regex.Replace(c.R62.Stanica ?? "", @"\D", "") is string st62 && st62.Length == 6
                && !Baza.PosaoIzDokumenata.KontrolnaStanice(st62.Substring(0, 5), st62[5])) necitljive.Add("62");
            var zapis = new Newtonsoft.Json.Linq.JObject { ["prilog"] = p.Naziv, ["strana"] = s.Broj, ["tip"] = c.Obrazac == "CUV" ? TipDokumenta.Cuv : TipDokumenta.Cim, ["ocr"] = ocrP,
                ["necitljive"] = new Newtonsoft.Json.Linq.JArray(necitljive.Select(x => "r" + x)) };
            // v3.3.4 (E1, testovi 1.12.: API skoro neiskorišćen – 13 od 300 strana): sken tovarnog lista – API čita rubrike koje se upisuju uvek (OCR služi za
            // razvrstavanje i proveru); dnevni limit API-ja i keš odgovora ostaju
            var salji = s.Izvor == IzvorTeksta.Ocr && (ApiPrvoNaSkenu || CitanjeApi.TrebaPoslati(TipDokumenta.Cim, ocrP, false, necitljive.Count > 0));
            zapis["poslato"] = salji;
            zapis["razlog"] = s.Izvor != IzvorTeksta.Ocr ? "tekst iz PDF-a (nije sken)"
                : ocrP < CitanjeApi.PragOcr ? "OCR " + ocrP.ToString("0.00", CultureInfo.InvariantCulture) + " < 0,80" + (necitljive.Count > 0 ? "; nečitljive r" + string.Join(", r", necitljive) : "")
                : necitljive.Count > 0 ? "nečitljive rubrike: r" + string.Join(", r", necitljive) : "OCR ≥ 0,80 i nema nečitljivih rubrika";
            if (!salji) { Api.Zabelezi(zapis); return null; }

            ApiStrana a = null;
            try
            {
                var slika = SlikaZaApi(p, s);
                zapis["ugao"] = s.Ugao;
                // v3.2 (0a): kopija slike koja ide na API (za proveru orijentacije i čitanja) – pored dnevnika, samo kad je zadat ApiFolder (provera)
                if (!string.IsNullOrEmpty(cfg.ApiFolder))
                    try { var f = Path.Combine(cfg.ApiFolder, "api", "slike", Radionica.RadniProstor.BezbednoIme(Path.GetFileNameWithoutExtension(p.Naziv ?? "prilog"), 50) + "_str" + s.Broj + ".jpg"); Directory.CreateDirectory(Path.GetDirectoryName(f)); File.WriteAllBytes(f, slika); zapis["slika"] = Path.GetFileName(f); } catch { }
                a = Api.Procitaj(slika, Path.GetFileName(p.Naziv ?? "") + ", str. " + s.Broj);
            }
            catch (Exception ex) { PdfStrane.Oom(ex); Api.PoslednjaGreska = "slika strane nije napravljena (" + ex.GetType().Name + ")"; }
            if (a == null)
            {
                zapis["greska"] = Api.PoslednjaGreska;
                Api.Zabelezi(zapis);
                napomene = new List<string> { "Čitanje preko API-ja nije uspelo (str. " + s.Broj + ": " + Api.PoslednjaGreska + ") – korišćen lokalni OCR." };
                return null;
            }
            zapis["iz_kesa"] = a.IzKesa;
            zapis["vrsta_api"] = a.Vrsta; zapis["pouzdanost_vrste"] = a.PouzdanostVrste;
            zapis["tokeni"] = new Newtonsoft.Json.Linq.JObject { ["ulaz"] = a.Ulaz, ["izlaz"] = a.Izlaz, ["kes_upis"] = a.KesUpis, ["kes_citanje"] = a.KesCitanje };

            prihvacene = new List<string>(); napomene = new List<string>();
            var rubrike = new Newtonsoft.Json.Linq.JArray();
            var zamene = new Dictionary<string, ApiRubrika>();
            System.Drawing.Bitmap slikaIsecka = null; var skiniX23 = false;
            var izIsecka = new HashSet<string>();
            try {
            foreach (var id in CitanjeApi.TrazeneRubrike)
            {
                a.Rubrike.TryGetValue(id, out var ar);
                var lok = RubrikaLista(c, id);
                // v3.6.0 (A8): ključna rubrika skena (r62, r4, r7, r23) nesigurno pročitana sa cele strane – API čita isečak samo te rubrike (veća rezolucija)
                ApiRubrika ai = null; var potvrdjenaDvaModela = false;
                var cela = ar;   // v3.8.2 (B2, B4): čitanje cele strane, pre zamene isečkom
                if (TrebaIsecak(id, ar, lok, s, r))
                {
                    ai = ApiIsecak(p, s, r, id, ref slikaIsecka, zapis);
                    // v3.8.0 (A8, korisnik 22.12.): isečak koji osnovni model (sonnet) ne pročita sa velikom sigurnošću čita i jači model (opus); bolji se prihvata
                    var jaci = cfg.ApiModelIsecakJaci;
                    var osnovniModel = string.IsNullOrWhiteSpace(cfg.ApiModelIsecak) ? cfg.ApiModel : cfg.ApiModelIsecak;
                    if (!string.IsNullOrWhiteSpace(jaci) && !string.Equals(jaci, osnovniModel, StringComparison.OrdinalIgnoreCase)
                        && TrebaJaciModel(id, ai, cfg.LuhnZemlje, StanicaPostoji))
                    {
                        var ao = ApiIsecak(p, s, r, id, ref slikaIsecka, zapis, model: jaci);
                        var (izbor, opis) = BoljiIsecak(id, ai, ao, cfg.LuhnZemlje, StanicaPostoji);
                        if (opis != null)
                        {
                            string F(ApiRubrika x) => x != null && x.ImaDokaz ? "„" + x.Vrednost.Replace("\n", " / ") + "“ (" + x.Pouzdanost.ToString("0.00", CultureInfo.InvariantCulture) + ")" : "bez vrednosti";
                            napomene.Add("r" + id + ": isečak – osnovni model " + F(ai) + ", jači model (" + jaci + ") " + F(ao) + "; " + opis + " – v3.8.0 A8.");
                            zapis["isecak_jaci_r" + id] = opis;
                        }
                        potvrdjenaDvaModela = id == "62" && ai != null && ao != null && IstaR62(ai.Vrednost, ao.Vrednost);
                        ai = izbor ?? ai;
                    }
                }
                // v3.8.0 (A8, odluka korisnika): r62 iz isečka 0,30–0,70 samo uz invarijantu (oblik, kontrolna cifra, šifarnik, RICS ↔ država) i potvrdu
                // drugim čitanjem (druga obrada slike – sivo, kontrast) sa istim ciframa; bez vrednosti u oba čitanja = „nečitljivo i za čoveka“
                if (id == "62" && ai != null && ai.ImaDokaz && ai.Pouzdanost >= PragR62Niski && ai.Pouzdanost < PragApiPrioritetne
                    && R62NiskaPrihvatljiva(ai.Vrednost, cfg.LuhnZemlje, StanicaPostoji))
                {
                    var drugo = ApiIsecak(p, s, r, id, ref slikaIsecka, zapis, drugaObrada: true);
                    if (drugo != null && drugo.ImaDokaz && IstaR62(ai.Vrednost, drugo.Vrednost))
                    {
                        napomene.Add("r62: isečak „" + ai.Vrednost + "“ (" + ai.Pouzdanost.ToString("0.00", CultureInfo.InvariantCulture) + ") potvrđen drugim čitanjem (druga obrada slike, "
                            + drugo.Pouzdanost.ToString("0.00", CultureInfo.InvariantCulture) + "); prolazi oblik, kontrolnu cifru i RICS ↔ država – v3.8.0 A8.");
                        ai = new ApiRubrika { Vrednost = ai.Vrednost, Citat = ai.Citat, Pouzdanost = Math.Max(PragApiPrioritetne, drugo.Pouzdanost) };
                    }
                }
                else if (id == "62" && ai != null && (!ai.ImaDokaz || ai.Pouzdanost < PragR62Niski) && (lok?.Status != StatusRubrike.Popunjeno || (r.Mastilo(id) is double m62 && m62 > Pragovi.Mastilo)))
                {
                    var drugo = ApiIsecak(p, s, r, id, ref slikaIsecka, zapis, drugaObrada: true);
                    if (NecitljivoZaCoveka(ai, drugo))
                    {
                        zapis["necitljivo_za_coveka"] = new Newtonsoft.Json.Linq.JArray("r62");
                        napomene.Add("r62: nečitljivo i za čoveka – ni isečak ni drugo čitanje (druga obrada slike) ne daju vrednost (v3.8.0 A8; ne ulazi u cilj čitanja).");
                    }
                    else if (drugo != null && drugo.ImaDokaz && drugo.Pouzdanost > ai.Pouzdanost) ai = drugo;
                }
                var isecak = ai;
                // v3.8.1 (R-L661): isečak koji je samo početak teksta sa cele strane ne skraćuje rubriku (r4 bez reda „TURKEY“ → lažna GREŠKA R4)
                if (id != "62" && ai != null && ai.ImaDokaz && PocetakPunijeg(ai.Vrednost, ar?.Vrednost))
                {
                    if (ai.Pouzdanost > ar.Pouzdanost)
                    {
                        napomene.Add("r" + id + ": API isečak je samo početak teksta sa cele strane – ostaje pun tekst (isečak potvrđuje početak, " + ai.Pouzdanost.ToString("0.00", CultureInfo.InvariantCulture) + ") – v3.8.1.");
                        ar = new ApiRubrika { Vrednost = ar.Vrednost, Citat = string.IsNullOrWhiteSpace(ar.Citat) ? ar.Vrednost : ar.Citat, Pouzdanost = ai.Pouzdanost };
                    }
                    ai = null;
                }
                if (ai != null && ai.ImaDokaz
                    && (ai.Pouzdanost > (ar?.Pouzdanost ?? 0)
                        || id == "62" && CitanjeApi.Invarijanta("62", ai.Vrednost, cfg.LuhnZemlje, StanicaPostoji).Item2 && !CitanjeApi.Invarijanta("62", ar?.Vrednost, cfg.LuhnZemlje, StanicaPostoji).Item2))
                {
                    napomene.Add("r" + id + ": API isečak rubrike „" + ai.Vrednost.Replace("\n", " / ") + "“ (" + ai.Pouzdanost.ToString("0.00", CultureInfo.InvariantCulture) + ") umesto čitanja cele strane („"
                        + (ar?.Vrednost ?? "").Replace("\n", " / ") + "“, " + (ar?.Pouzdanost ?? 0).ToString("0.00", CultureInfo.InvariantCulture) + ") – v3.6.0 A8.");
                    ar = ai;
                    izIsecka.Add(id);
                }
                if (ar == null && lok == null) continue;
                if (id == "18" && ar != null && Baza.PosaoIzDokumenata.MaseR18IzOcr(ar.Vrednost, lok?.Tekst) is string r18Mase)
                    ar = new ApiRubrika { Vrednost = r18Mase, Citat = ar.Citat, Pouzdanost = ar.Pouzdanost };   // v3.8.4 (K17): API je izostavio tare
                string ishod;
                if (ar == null || (string.IsNullOrWhiteSpace(ar.Vrednost) && string.IsNullOrWhiteSpace(ar.Citat)))
                {
                    ishod = ar != null && ar.Pouzdanost >= 0.5 ? "API: prazno" : "API: nije pročitao";
                    if (id == "23" && LazniXr23(c, ar))
                    {
                        skiniX23 = true;
                        ishod = "skinut X: API kaže da je kućica RID prazna (" + ar.Pouzdanost.ToString("0.00", CultureInfo.InvariantCulture) + "), a r21 nema RID podataka";
                        napomene.Add("r23: obrada slike je videla X, a API kaže prazno (" + ar.Pouzdanost.ToString("0.00", CultureInfo.InvariantCulture) + ") i u r21 nema RID podataka – X se ne uzima, proveriti ručno (v3.8.2 B3).");
                    }
                }
                else if (!ar.ImaDokaz) ishod = "odbijeno: bez citata – nije dokaz";
                else if (!r.Obrazac.Rubrike.ContainsKey(id)) ishod = "odbijeno: rubrika nije u šablonu";
                else if (PouzdanoLokalno(id, lok))
                {
                    var (sadrzi, pokrivenost, slicnost) = CitanjeApi.PoredjenjeTeksta(lok.Tekst, ar.Citat);
                    string Cif(string x) => Regex.Replace(x ?? "", @"\D", "");
                    var a1 = Cif(ar.Vrednost); var l1 = Cif(lok.Tekst);
                    var cifreRazlicite = a1.Length >= 4 && l1.Length >= 4 && a1 != l1 && !l1.Contains(a1) && !a1.Contains(l1);
                    // v3.2 (odluka 24.11., tačka 4): nepotpun OCR – API ≥ 0,85, njegov citat sadrži OCR tekst, a OCR pokriva manje od 70 % citata → API
                    if (!cifreRazlicite && sadrzi && pokrivenost < 0.7 && ar.Pouzdanost >= 0.85 && CitanjeApi.Proveri(id, ar, lok, cfg.LuhnZemlje, StanicaPostoji).greska == null)
                    {
                        ishod = "prihvaćeno: OCR nepotpun (pokriva " + (pokrivenost * 100).ToString("0", CultureInfo.InvariantCulture) + " % citata)";
                        zamene[id] = ar;
                        napomene.Add("OCR nepotpun u r" + id + ": OCR „" + (lok.Tekst ?? "").Replace("\n", " / ") + "“ → API „" + ar.Vrednost.Replace("\n", " / ") + "“.");
                    }
                    // v3.3.3 (C4, UID 1726 r18 „D Kona 6p.“ / API „It. Wagenliste“, r58a „3BOPHHK HOBM“ / API „ЖРС / ЗВОРНИК НОВИ 6“): OCR je besmislen
                    // (ćirilica pročitana kao latinica, reči od mešanih cifara i slova) – važi API (≥ 0,85, bez greške provere)
                    else if (!cifreRazlicite && RubrikeTekstaApi.Contains(id) && ar.Pouzdanost >= 0.85 && OcrBesmislen(lok.Tekst, ar.Vrednost) is string zastoB
                             && CitanjeApi.Proveri(id, ar, lok, cfg.LuhnZemlje, StanicaPostoji).greska == null)
                    {
                        ishod = "prihvaćeno: OCR besmislen (" + zastoB + ")";
                        zamene[id] = ar;
                        napomene.Add("OCR besmislen u r" + id + " (" + zastoB + "): OCR „" + (lok.Tekst ?? "").Replace("\n", " / ") + "“ → API „" + ar.Vrednost.Replace("\n", " / ") + "“.");
                    }
                    // 17.0c/3: neslaganje samo kad se razlikuju cifre ili je sličnost normalizovanog teksta (edit-rastojanje) ispod 0,70
                    // v3.3.4 (E2, UID 1772 r16 „NOVI SAD RANŽIRN“ = sadržaj r10 – šablon pomeren; UID 1784 r10 „a3058115“ = šifra iz r12, r7 „EunologSystem“): kada se
                    // OCR i API razlikuju, na skenu važi API (≥ 0,85, citat, bez greške provere – kontrolna cifra, stanica u šifarniku, zbir); r62 zemlje bez
                    // provere kontrolne cifre i dalje samo uz poklapanje sa OCR-om
                    else if ((cifreRazlicite || CitanjeApi.SlicnostTeksta(lok.Tekst, ar.Vrednost) < 0.70) && ApiPrvoNaSkenu && s.Izvor == IzvorTeksta.Ocr
                             && ar.Pouzdanost >= (PrioritetneRubrike.Contains(id) ? PragApiPrioritetne : ocrP < 0.85 ? 0.75 : 0.85)
                             && CitanjeApi.Proveri(id, ar, lok, cfg.LuhnZemlje, StanicaPostoji) is var pr2 && pr2.greska == null
                             && !(id == "62" && !pr2.potvrde.Any(x => x.StartsWith("kontrolna")) && !pr2.potvrde.Contains(CitanjeApi.PotvrdaOcr))
                             // v3.3.4 (arhiva UID 94 r7 = r9, UID 285 r4 = r7, UID 2 r8 = adresa iz r4): API vrednost koja je OCR tekst DRUGE rubrike iste strane
                             // je pročitana sa pogrešnog mesta – ne zamenjuje OCR
                             && TudjaRubrika(c, id, ar.Vrednost) == null)
                    {
                        ishod = "prihvaćeno: na skenu važi API (OCR se razlikuje)";
                        zamene[id] = ar;
                        napomene.Add("API i lokalni OCR se razlikuju u r" + id + " – važi API „" + ar.Vrednost.Replace("\n", " / ") + "“ (" + ar.Pouzdanost.ToString("0.00", CultureInfo.InvariantCulture) + "), OCR je bio „" + (lok.Tekst ?? "").Replace("\n", " / ") + "“.");
                    }
                    // v3.3.4 (zlatni skup 1375, VAGONI2 str. 4: OCR r8 „Beograd. Frachtzahler u Zrenjanin fabrika…“ = tekst r7, API „Train no:279F“): OCR r8 bez
                    // ijedne cifre nije referenca – broj voza / oznaka iz API-ja (≥ 0,55, bez greške provere) važi
                    else if (id == "8" && s.Izvor == IzvorTeksta.Ocr && ar.Pouzdanost >= 0.55 && !Regex.IsMatch(lok.Tekst ?? "", @"\d")
                             && Regex.IsMatch(ar.Vrednost ?? "", @"(?i)^\s*(?:(?:train|zug|voz|vlak)\s*(?:no|nr|br|broj)?\.?\s*:?\s*)?[A-Z]{0,4}[ -]?\d{2,6}\s?[A-Z]?\s*$")
                             && CitanjeApi.Proveri(id, ar, lok, cfg.LuhnZemlje, StanicaPostoji).greska == null)
                    {
                        ishod = "prihvaćeno: OCR r8 bez cifara nije oznaka, API daje broj voza/oznaku";
                        zamene[id] = ar;
                        napomene.Add("OCR r8 „" + (lok.Tekst ?? "").Replace("\n", " / ") + "“ nije oznaka – važi API „" + ar.Vrednost.Replace("\n", " / ") + "“.");
                    }
                    else if (cifreRazlicite || CitanjeApi.SlicnostTeksta(lok.Tekst, ar.Vrednost) < 0.70)
                    {
                        // v3.5.0 (D3.4, potvrda – pravilo 3 ispravljeno, ostaje #107): izbor po invarijanti rubrike umesto „zadržan OCR, proveriti ručno“
                        //  2) prolazi samo jedan → taj, uz INTERNO „izabran API/OCR jer …“; 3) oba prolaze, a razlikuju se → API + INTERNO (bez GREŠKE pošiljaocu);
                        //  4) nijedan ne prolazi → OCR se ne koristi za nalaze (INTERNO), upis u bazu odbacuje vrednost po svojoj invarijanti
                        var (ocrPrim, ocrProlazi, ocrRazlog) = CitanjeApi.Invarijanta(id, lok.Tekst, cfg.LuhnZemlje, StanicaPostoji);
                        var (apiPrim, apiInv, apiRazlog) = CitanjeApi.Invarijanta(id, ar.Vrednost, cfg.LuhnZemlje, StanicaPostoji);
                        // v3.5.0 (R-L570, zlatni 1556/1566 CRRC: r4 OCR „Nemanjina 11000“ 0,96, API „67696“ 0,60 → upisan API, GREŠKA R4): rubrika bez invarijante
                        // (r1, r4, r7 …) – „oba prolaze“ ne znači ništa; API važi samo uz prag API-ja na skenu (B4: prioritetne ≥ 0,70), inače ostaje OCR uz INTERNO
                        if (PragBezInvarijante(id, ocrPrim, apiPrim, ocrP) is double pragBezInv && ar.Pouzdanost < pragBezInv)
                        { apiInv = false; apiRazlog = "rubrika bez provere, pouzdanost API-ja " + ar.Pouzdanost.ToString("0.00", CultureInfo.InvariantCulture) + " < " + pragBezInv.ToString("0.00", CultureInfo.InvariantCulture); }
                        var prA = CitanjeApi.Proveri(id, ar, lok, cfg.LuhnZemlje, StanicaPostoji);
                        var tudja = TudjaRubrika(c, id, ar.Vrednost);
                        var apiProlazi = apiInv && ar.Pouzdanost >= CitanjeApi.PragApiNajmanje && prA.greska == null && tudja == null && !(id == "62" && !ocrProlazi && !prA.potvrde.Any(x => x.StartsWith("kontrolna")) && !prA.potvrde.Contains(CitanjeApi.PotvrdaStanica));
                        var zasto = !apiInv ? apiRazlog : prA.greska ?? (tudja != null ? "tekst druge rubrike" : ar.Pouzdanost < CitanjeApi.PragApiNajmanje ? "pouzdanost " + ar.Pouzdanost.ToString("0.00", CultureInfo.InvariantCulture) : "nema potvrde");
                        string Vr(string x) => (x ?? "").Replace("\n", " / ");
                        if (apiProlazi && !ocrProlazi)
                        {
                            ishod = "prihvaćeno: API prolazi proveru (" + apiRazlog + "), OCR ne (" + ocrRazlog + ")";
                            zamene[id] = ar;
                            napomene.Add("r" + id + ": izabran API „" + Vr(ar.Vrednost) + "“ jer OCR „" + Vr(lok.Tekst) + "“ ne prolazi proveru (" + ocrRazlog + ").");
                        }
                        else if (!apiProlazi && ocrProlazi)
                        {
                            ishod = "zadržan OCR: OCR prolazi proveru, API ne (" + zasto + ")";
                            napomene.Add("r" + id + ": izabran OCR „" + Vr(lok.Tekst) + "“ jer API „" + Vr(ar.Vrednost) + "“ ne prolazi proveru (" + zasto + ").");
                        }
                        else if (apiProlazi)
                        {
                            ishod = "prihvaćeno uz INTERNO: OCR i API prolaze proveru, a razlikuju se – važi API (#107)";
                            zamene[id] = ar;
                            if (!c.SporneRubrike.Contains(id)) c.SporneRubrike.Add(id);
                            napomene.Add("OCR i API se razlikuju: r" + id + " OCR „" + Vr(lok.Tekst) + "“, API „" + Vr(ar.Vrednost) + "“ (" + ar.Pouzdanost.ToString("0.00", CultureInfo.InvariantCulture) + ") – upisan API, proveriti ručno (bez greške pošiljaocu).");
                        }
                        else
                        {
                            ishod = "nijedna vrednost ne prolazi proveru (OCR: " + ocrRazlog + "; API: " + zasto + ") – ručna provera";
                            if (!c.SporneRubrike.Contains(id)) c.SporneRubrike.Add(id);
                            napomene.Add("r" + id + ": ni OCR „" + Vr(lok.Tekst) + "“ (" + ocrRazlog + ") ni API „" + Vr(ar.Vrednost) + "“ (" + zasto + ") ne prolaze proveru – vrednost se ne koristi, ručna provera.");
                        }
                    }
                    else ishod = "OCR pouzdan – bez zamene";
                }
                // v3.8.2 (B2, N67): samo broj otpravljanja – cela strana i isečak daju iste cifre, bar jedno ≥ 0,80 (nepotpuna r62 ostaje GREŠKA R62)
                else if (id == "62" && IstiBrojOtpravljanja(cela, isecak))
                {
                    ishod = "prihvaćeno: r62 – cela strana i isečak daju isti broj otpravljanja";
                    zamene[id] = cela.Pouzdanost >= isecak.Pouzdanost ? cela : isecak;
                    napomene.Add("r62: cela strana i isečak daju isti broj otpravljanja „" + cela.Vrednost.Trim() + "“ (" + cela.Pouzdanost.ToString("0.00", CultureInfo.InvariantCulture) + " / " + isecak.Pouzdanost.ToString("0.00", CultureInfo.InvariantCulture) + ").");
                }
                // v3.8.2 (B4, N69): r4/r7 na bledom otisku – dva nezavisna čitanja (cela strana i isečak) sa istim tekstom su potvrda, uz INTERNO (bez GREŠKE pošiljaocu)
                else if ((id == "4" || id == "7") && ar.Pouzdanost < PragApiPrioritetne && IstoCitanje(cela, isecak)
                         && CitanjeApi.Proveri(id, ar, lok, cfg.LuhnZemlje, StanicaPostoji).greska == null && TudjaRubrika(c, id, ar.Vrednost) == null)
                {
                    ishod = "prihvaćeno uz INTERNO: cela strana i isečak daju isti tekst (" + cela.Pouzdanost.ToString("0.00", CultureInfo.InvariantCulture) + " / " + isecak.Pouzdanost.ToString("0.00", CultureInfo.InvariantCulture) + ")";
                    zamene[id] = new ApiRubrika { Vrednost = ar.Vrednost, Citat = ar.Citat, Pouzdanost = PragApiPrioritetne };
                    if (!c.SporneRubrike.Contains(id)) c.SporneRubrike.Add(id);
                    napomene.Add("r" + id + ": bled otisak – cela strana i isečak daju isti tekst „" + ar.Vrednost.Replace("\n", " / ") + "“, upisan, proveriti ručno (bez greške pošiljaocu).");
                }
                else if (ar.Pouzdanost < CitanjeApi.PragApiNajmanje)
                {
                    ishod = "odbijeno: pouzdanost API-ja " + ar.Pouzdanost.ToString("0.00", CultureInfo.InvariantCulture) + " < 0,50";
                    // 17.0c/1: r62 ispod 0,50 se čuva samo za spajanje lista kompleta (nikad za upis)
                    if (id == "62") { kandidati.Add(new ApiKandidat { Rubrika = KandidatR62Spajanje, Vrednost = ar.Vrednost, Citat = ar.Citat, Pouzdanost = ar.Pouzdanost, Strana = s.Broj }); ishod += " (sačuvano samo za spajanje lista kompleta)"; }
                }
                else if ((lok == null || lok.Status == StatusRubrike.Prazno) && !(r.Mastilo(id) is double ms && ms > Pragovi.Mastilo))
                    ishod = "odbijeno: lokalno prazna rubrika bez mastila";
                else
                {
                    var (greska, potvrde) = CitanjeApi.Proveri(id, ar, lok, cfg.LuhnZemlje, StanicaPostoji);
                    var visoka = ar.Pouzdanost >= CitanjeApi.PragApi;
                    // r62 zemlje van potvrđenog Luhn-a (odluka 24.11., tačka 5): prihvata se samo kada se cifre poklapaju sa OCR-om
                    var r62BezLuhna = id == "62" && !potvrde.Any(x => x.StartsWith("kontrolna")) && !potvrde.Contains(CitanjeApi.PotvrdaOcr);
                    if (greska != null)
                    {
                        ishod = "odbijeno: " + greska;
                        napomene.Add("API r" + id + " „" + ar.Vrednost.Replace("\n", " / ") + "“ nije prihvaćen: " + greska + " – zadržan OCR.");
                    }
                    // v3.6.0 (A8, zlatni 1726 / 2863 ŽRS „18663“): isečak r62 sa samo brojem otpravljanja (bez zemlje, stanice i preduzeća) ≥ 0,80 – to je ono što piše
                    // (nepotpuna r62 ostaje GREŠKA R62); kontrolna cifra zemlje tu nema šta da potvrdi
                    else if (r62BezLuhna && izIsecka.Contains(id) && SamoBrojOtpravljanja(ar.Vrednost) && ar.Pouzdanost >= CitanjeApi.PragApi)
                    { ishod = "prihvaćeno: isečak r62 – upisan samo broj otpravljanja (" + ar.Pouzdanost.ToString("0.00", CultureInfo.InvariantCulture) + ")"; zamene[id] = ar; }
                    else if (r62BezLuhna) ishod = "odbijeno: r62 – kontrolna cifra se za zemlju ne proverava, a cifre se ne poklapaju sa OCR-om";
                    else if (visoka) { ishod = "prihvaćeno"; zamene[id] = ar; if (potvrde.Count > 0) ishod += " (" + string.Join("; ", potvrde) + ")"; }
                    // pouzdanost 0,50–0,80 (odluka 24.11., tačka 3): samo uz nezavisnu potvrdu
                    // v3.8.1 (A7, odluka korisnika 23.12.): dva modela (sonnet + opus) koja daju istu CELU r62 su nezavisna potvrda i bez šifarnika stanica (offline)
                    else if (id == "62" && potvrdjenaDvaModela && izIsecka.Contains(id) && (R62NiskaPrihvatljiva(ar.Vrednost, cfg.LuhnZemlje, StanicaPostoji) || CelaR62UObliku(ar.Vrednost, cfg.LuhnZemlje)))
                    {
                        ishod = "prihvaćeno uz potvrdu: oba modela daju istu celu r62 (oblik, kontrolna cifra, RICS ↔ država)"; zamene[id] = ar;
                        napomene.Add("API potvrđen (r62, pouzdanost " + ar.Pouzdanost.ToString("0.00", CultureInfo.InvariantCulture) + "): oba modela daju istu celu r62.");
                    }
                    else if (id == "62" && potvrde.Contains(CitanjeApi.PotvrdaStanica) && potvrde.Count >= 2)
                    {
                        ishod = "prihvaćeno uz potvrdu: " + string.Join("; ", potvrde); zamene[id] = ar;
                        napomene.Add("API potvrđen (r62, pouzdanost " + ar.Pouzdanost.ToString("0.00", CultureInfo.InvariantCulture) + "): " + string.Join("; ", potvrde) + ".");
                    }
                    else if (id == "25" && potvrde.Contains(CitanjeApi.PotvrdaZbir) && potvrde.Contains(CitanjeApi.PotvrdaOcr))
                    {
                        ishod = "prihvaćeno uz potvrdu: " + string.Join("; ", potvrde); zamene[id] = ar;
                        napomene.Add("API potvrđen (r25, pouzdanost " + ar.Pouzdanost.ToString("0.00", CultureInfo.InvariantCulture) + "): " + string.Join("; ", potvrde) + ".");
                    }
                    else if (id == "25" && potvrde.Contains(CitanjeApi.PotvrdaZbir))
                    {
                        // potvrda spiskom kola dolazi kad su pročitani svi dokumenti maila (Obrada.PotvrdiApiKandidate)
                        ishod = "kandidat: bruto = neto + tara, čeka poređenje sa spiskom kola";
                        kandidati.Add(new ApiKandidat { Rubrika = id, Vrednost = ar.Vrednost, Citat = ar.Citat, Pouzdanost = ar.Pouzdanost, Strana = s.Broj });
                    }
                    // v3.3.3 (C2, UID 1726 r1 API „NOVA ALUMINA d.o.o.“ 0,75 / OCR „(nme un anpeca) …“ 0,68): pošiljalac, primalac, otpravna i uputna – OCR ispod praga
                    // čitljivosti (0,70), API ≥ 0,70 sa citatom: važi API (upis partnera/stanice i dalje traži pogodak u šifarniku)
                    else if (RubrikeImenaApi.Contains(id) && ar.Pouzdanost >= 0.70 && (lok == null || lok.Pouzdanost < 0.70 || lok.Status == StatusRubrike.Necitljivo || OcrBesmislen(lok.Tekst, ar.Vrednost) != null))
                    {
                        ishod = "prihvaćeno: OCR nečitljiv / besmislen, API " + ar.Pouzdanost.ToString("0.00", CultureInfo.InvariantCulture);
                        zamene[id] = ar;
                        napomene.Add("r" + id + ": OCR nečitljiv („" + (lok?.Tekst ?? "").Replace("\n", " / ") + "“) – važi API „" + ar.Vrednost.Replace("\n", " / ") + "“ (" + ar.Pouzdanost.ToString("0.00", CultureInfo.InvariantCulture) + ").");
                    }
                    // v3.3.4 (F4, UID 1784 r7 OCR „Fructdzahter au KP, HŽC, SZ-TP EunologSystem“ 0,70 / API „Fruchtzahler auf KP, HŽC, SŽ-TP und MIR ist EurologSystem“ 0,60):
                    // izjava o platiocu – nepouzdan OCR (≤ 0,75) ustupa API-ju (≥ 0,55) kada API citat jeste izjava o platiocu
                    else if (id == "7" && ApiPrvoNaSkenu && ar.Pouzdanost >= 0.55 && (lok == null || lok.Pouzdanost <= 0.75)
                             && Regex.IsMatch(ar.Citat ?? "", @"(?i)zahler|payer|platilac|pla[cč]nik|plac?anje|frankatur"))
                    {
                        ishod = "prihvaćeno: izjava o platiocu – OCR nepouzdan, API " + ar.Pouzdanost.ToString("0.00", CultureInfo.InvariantCulture);
                        zamene[id] = ar;
                        napomene.Add("r7: OCR nepouzdan („" + (lok?.Tekst ?? "").Replace("\n", " / ") + "“) – važi API „" + ar.Vrednost.Replace("\n", " / ") + "“ (" + ar.Pouzdanost.ToString("0.00", CultureInfo.InvariantCulture) + ").");
                    }
                    // v3.3.5 (B4, C6): prioritetna rubrika (r1, r4, r7, r10, r13, r16, r18, r21, r23, r24, r57, r62, r58a) na skenu – važi API ≥ 0,70 (citat, provera bez greške,
                    // nije tekst druge rubrike), ne nepouzdan OCR
                    else if (PrioritetneRubrike.Contains(id) && id != "62" && ApiPrvoNaSkenu && s.Izvor == IzvorTeksta.Ocr && ar.Pouzdanost >= PragApiPrioritetne && TudjaRubrika(c, id, ar.Vrednost) == null)
                    {
                        ishod = "prihvaćeno: prioritetna rubrika – na skenu važi API " + ar.Pouzdanost.ToString("0.00", CultureInfo.InvariantCulture);
                        zamene[id] = ar;
                        napomene.Add("r" + id + " (prioritetna rubrika): važi API „" + ar.Vrednost.Replace("\n", " / ") + "“ (" + ar.Pouzdanost.ToString("0.00", CultureInfo.InvariantCulture) + "), OCR je bio „" + (lok?.Tekst ?? "").Replace("\n", " / ") + "“.");
                    }
                    else ishod = "odbijeno: pouzdanost API-ja " + ar.Pouzdanost.ToString("0.00", CultureInfo.InvariantCulture) + " < 0,80 bez nezavisne potvrde" + (potvrde.Count > 0 ? " (samo: " + string.Join("; ", potvrde) + ")" : "");
                }
                rubrike.Add(new Newtonsoft.Json.Linq.JObject
                {
                    ["r"] = id, ["vrednost"] = ar?.Vrednost ?? "", ["citat"] = ar?.Citat ?? "", ["pouzdanost"] = ar?.Pouzdanost ?? 0,
                    ["ocr"] = lok?.Tekst ?? "", ["ocr_stanje"] = lok?.Status ?? "", ["ocr_pouzdanost"] = lok?.Pouzdanost ?? 0, ["ishod"] = ishod,
                });
            }
            } finally { slikaIsecka?.Dispose(); }
            zapis["rubrike"] = rubrike;
            if (skiniX23) c.R23 = new TekstRubrika { Status = StatusRubrike.Prazno, Tekst = "", Pouzdanost = 0.85 };
            if (zamene.Count == 0) { zapis["prihvaceno"] = new Newtonsoft.Json.Linq.JArray(); Api.Zabelezi(zapis); return null; }

            // zamena reči rubrike: jedan red vrednosti API-ja = jedna reč preko cele širine rubrike (parser rubrike radi kao sa OCR-om)
            foreach (var kv in zamene)
            {
                var o = r.NaStrani(r.Obrazac.Rubrike[kv.Key]);
                if (o == null) continue;
                var redovi = kv.Value.Vrednost.Replace("\r", "").Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
                if (!r.Rubrike.TryGetValue(kv.Key, out var lista)) r.Rubrike[kv.Key] = lista = new List<Rec>();
                lista.Clear();
                var h = (o[3] - o[1]) / (redovi.Count + 1);
                for (int i = 0; i < redovi.Count; i++)
                {
                    var y = o[1] + h * (i + 0.6);
                    var rec = new Rec { T = redovi[i], X0 = o[0] + 0.004, X1 = Math.Max(o[0] + 0.01, o[2] - 0.004), Y0 = y - Math.Min(0.004, h * 0.4), Y1 = y + Math.Min(0.004, h * 0.4), Pouzdanost = Math.Round(kv.Value.Pouzdanost, 2), Font = "API" };
                    lista.Add(rec);
                    r.Dodela.Add((rec, kv.Key, false));
                }
                prihvacene.Add(kv.Key);
            }
            zapis["prihvaceno"] = new Newtonsoft.Json.Linq.JArray(prihvacene.Select(x => "r" + x));
            Api.Zabelezi(zapis);
            var c2 = CimParser.Napravi(r, s, Pragovi);
            // v3.8.2: sporne rubrike (OCR ≠ API) su se gubile čim je prihvaćena bar jedna vrednost API-ja – GREŠKA pošiljaocu umesto INTERNO (#107)
            foreach (var x in c.SporneRubrike) if (!c2.SporneRubrike.Contains(x)) c2.SporneRubrike.Add(x);
            if (skiniX23) c2.R23 = c.R23;
            napomene.Insert(0, "Rubrike pročitane preko Claude API-ja (" + cfg.ApiModel + ", str. " + s.Broj + (a.IzKesa ? ", iz keša" : "") + "): r" + string.Join(", r", prihvacene) + ".");
            return c2;
        }

        /// <summary>v3.2 (tačka 3): kola koja je API pročitao po spisku (svim stranama) – ponovo se primenjuju posle svakog novog OCR raščlanjivanja spiska.</summary>
        private readonly Dictionary<Dokument, List<CitanjeApi.ApiKola>> apiKolaSpiska = new Dictionary<Dokument, List<CitanjeApi.ApiKola>>();

        private void SacuvajSlikuApi(Prilog p, Strana s, byte[] slika, Newtonsoft.Json.Linq.JObject zapis)
        {
            if (string.IsNullOrEmpty(cfg.ApiFolder)) return;
            try { var f = Path.Combine(cfg.ApiFolder, "api", "slike", Radionica.RadniProstor.BezbednoIme(Path.GetFileNameWithoutExtension(p.Naziv ?? "prilog"), 50) + "_str" + s.Broj + ".jpg"); Directory.CreateDirectory(Path.GetDirectoryName(f)); File.WriteAllBytes(f, slika); zapis["slika"] = Path.GetFileName(f); } catch { }
        }

        /// <summary>
        /// v3.2 (tačka 3): strana spiska kola sa OCR &lt; 0,80 → API (brojevi kola i mase po kolima). Broj kola se prihvata samo sa ispravnom
        /// kontrolnom cifrom UIC (nezavisna potvrda) i pouzdanošću ≥ 0,50; mase samo uz pouzdanost ≥ 0,80. Kola koja OCR nije pročitao se
        /// dodaju, mase koje OCR nema se dopunjuju; OCR broj sa neispravnom kontrolnom cifrom koji je OCR varijanta API broja se zamenjuje.
        /// </summary>
        /// <summary>
        /// v3.4.0 (A8, R-L447): očekivan broj kola spiska iz imena fajla („reexport docs_12wagons.pdf“, „CIT 23 za 28 vagona.xls“, „33 empty wagons“) kada je
        /// pročitano manje ispravnih kola, a razlika je mala (najviše 2 ili 10 %) – veća razlika znači da fajl nosi više spiskova / deo voza; 0 = nema.
        /// </summary>
        internal static int OcekivanoKolaIzImena(string naziv, int ispravnih)
        {
            var ime = Path.GetFileNameWithoutExtension((naziv ?? "").Split('/', '\\').Last());
            var n = Provere.BrojKolaUTekstu(ime);
            if (n <= 0 || ispravnih <= 0 || n <= ispravnih) return 0;
            return n - ispravnih <= Math.Max(2, n / 10) ? n : 0;
        }

        /// <summary>v3.8.4 (K16/K18): tovarni list istog fajla sa istim brojem kola kao spisak – njegove mase su zbir spiska; null kada takvog lista nema.</summary>
        private static CimList ListSpiska(RezultatPriloga rez, SpisakKola sp)
        {
            var kola = sp.Kola.Select(k => Baza.BrojKolaUic.Cifre(k.Broj)).Where(Baza.BrojKolaUic.KontrolnaIspravna).Distinct().Count();
            return rez?.Dokumenti.SelectMany(d => d.Cim).LastOrDefault(c => MaseSpiska.ZbirLista(c).Poznat && Math.Max(Provere.BrojKolaUTekstu(c.R18?.Tekst ?? ""), Provere.BrojKolaUTekstu(c.R21?.Tekst ?? "")) == kola);
        }

        private void ApiSpisak(Prilog p, Strana s, Dokument dok, RezultatPriloga rez)
        {
            if (dok?.Spisak == null || dok.Spisak.Count == 0) return;
            if (s.Izvor != IzvorTeksta.Ocr) { ApiSpisak(p, s, dok); return; }
            var zbir = MaseSpiska.ZbirLista(ListSpiska(rez, dok.Spisak[0]));
            MaseSpiska.Uskladi(dok.Spisak[0], zbir);
            // mase po kolima se ne slažu sa listom – spisak nije potpuno pročitan, stranu čita API
            if (zbir.Poznat && !MaseSpiska.Zatvoren(dok.Spisak[0], zbir) && !dok.Spisak[0].Nepotpun)
            { dok.Spisak[0].Nepotpun = true; dok.Spisak[0].OpisNepotpunog = "mase po kolima nisu jednake masama tovarnog lista"; }
            ApiSpisak(p, s, dok);
            var sp = dok.Spisak[0];
            if (!zbir.Poznat) zbir = MaseSpiska.ZbirLista(ListSpiska(rez, sp));   // API je dodao kola
            MaseSpiska.Uskladi(sp, zbir);
            if (apiKolaSpiska.TryGetValue(dok, out var sva) && sva.Count > 0)
                MaseSpiska.ZameniDrugimCitanjem(sp, sva.Where(k => k.Pouzdanost >= CitanjeApi.PragApiNajmanje).GroupBy(k => Baza.BrojKolaUic.Cifre(k.Broj)).ToDictionary(g => g.Key, g => (KgApi(g.First().Neto), KgApi(g.First().Tara), KgApi(g.First().Bruto))), zbir);
            if (!zbir.Poznat) return;
            if (MaseSpiska.Zatvoren(sp, zbir)) { sp.Nepotpun = false; sp.OpisNepotpunog = ""; sp.TaraKg = zbir.Tara; sp.NetoKg = zbir.Neto; sp.BrutoKg = zbir.Bruto; sp.MasaUpisana = true; }
            else { sp.Nepotpun = true; if ((sp.OpisNepotpunog ?? "").Length == 0) sp.OpisNepotpunog = "mase po kolima nisu jednake masama tovarnog lista"; }
        }

        private void ApiSpisak(Prilog p, Strana s, Dokument dok)
        {
            if (dok?.Spisak == null || dok.Spisak.Count == 0) return;
            // v3.4.0 (A8, R-L447 – UID 3131 „reexport docs_12wagons.pdf“, teretnica 4556: OCR spiska pročitao 11 od 12 kola, tabela bez RB-a i bez reda
            // zbira se „zatvorila“): broj kola iz imena fajla je očekivan broj kola spiska sa skena – manje pročitanih ispravnih kola = spisak nije potpun (API za stranu)
            if (s.Izvor == IzvorTeksta.Ocr)
            {
                var spIme = dok.Spisak[0];
                var ispravnih = spIme.Kola.Select(k => Baza.BrojKolaUic.Cifre(k.Broj)).Where(b => Baza.BrojKolaUic.KontrolnaIspravna(b)).Distinct().Count();
                var izImena = OcekivanoKolaIzImena(p.Naziv, ispravnih);
                if (izImena > spIme.OcekivanoKola)
                {
                    spIme.OcekivanoKola = izImena;
                    spIme.Nepotpun = true;
                    spIme.OpisNepotpunog = ((spIme.OpisNepotpunog ?? "").Length > 0 ? spIme.OpisNepotpunog + ", " : "") + "pročitano " + ispravnih + " kola, ime fajla navodi " + izImena;
                }
            }
            if (Api == null) return;
            if (!apiKolaSpiska.TryGetValue(dok, out var sva)) apiKolaSpiska[dok] = sva = new List<CitanjeApi.ApiKola>();
            // v3.3.3 (B4): i spisak sa skena koji nije potpun (manje kola od poslednjeg RB, red zbira ≠ zbir kolona) – API za tu stranu
            var nepotpun = dok.Spisak[0].Nepotpun;
            if (s.Izvor == IzvorTeksta.Ocr && (s.SrednjaPouzdanost < CitanjeApi.PragOcr || nepotpun))
            {
                var zapis = new Newtonsoft.Json.Linq.JObject { ["prilog"] = p.Naziv, ["strana"] = s.Broj, ["tip"] = TipDokumenta.SpisakKola, ["ocr"] = Math.Round(s.SrednjaPouzdanost, 2), ["poslato"] = true,
                    ["razlog"] = nepotpun ? "spisak kola nije potpun (" + dok.Spisak[0].OpisNepotpunog + ")" : "spisak kola, OCR " + s.SrednjaPouzdanost.ToString("0.00", CultureInfo.InvariantCulture) + " < 0,80" };
                ApiStrana a = null;
                try { var slika = SlikaZaApi(p, s); SacuvajSlikuApi(p, s, slika, zapis); a = Api.Procitaj(slika, Path.GetFileName(p.Naziv ?? "") + ", str. " + s.Broj + " (spisak kola)", CitanjeApi.SistemSpisak); }
                catch (Exception ex) { PdfStrane.Oom(ex); Api.PoslednjaGreska = "slika strane nije napravljena (" + ex.GetType().Name + ")"; }
                if (a == null) zapis["greska"] = Api.PoslednjaGreska;
                else
                {
                    zapis["iz_kesa"] = a.IzKesa; zapis["vrsta_api"] = a.Vrsta;
                    zapis["tokeni"] = new Newtonsoft.Json.Linq.JObject { ["ulaz"] = a.Ulaz, ["izlaz"] = a.Izlaz, ["kes_upis"] = a.KesUpis, ["kes_citanje"] = a.KesCitanje };
                    try
                    {
                        var (kola, _, _, _) = CitanjeApi.ParsirajSpisak(Api.PoslednjiOdgovor);
                        var redovi = new Newtonsoft.Json.Linq.JArray();
                        foreach (var k in kola)
                        {
                            // v3.3.4 (C1): spisak bez kontrolne cifre (11 cifara) – kontrolna cifra UIC se izračunava
                            var c11 = Baza.BrojKolaUic.Cifre(k.Broj);
                            if (c11.Length == 11) k.Broj = c11 + TabelaKola.KontrolnaCifra(c11);
                            var ok = k.Pouzdanost >= CitanjeApi.PragApiNajmanje && Baza.BrojKolaUic.KontrolnaIspravna(k.Broj);
                            redovi.Add(new Newtonsoft.Json.Linq.JObject { ["broj"] = k.Broj, ["tara"] = k.Tara, ["neto"] = k.Neto, ["bruto"] = k.Bruto, ["pouzdanost"] = k.Pouzdanost,
                                ["ishod"] = ok ? "prihvaćeno" : k.Pouzdanost < CitanjeApi.PragApiNajmanje ? "odbijeno: pouzdanost < 0,50" : "odbijeno: kontrolna cifra broja kola" });
                            if (ok && !sva.Any(x => Baza.BrojKolaUic.Cifre(x.Broj) == Baza.BrojKolaUic.Cifre(k.Broj))) sva.Add(k);
                        }
                        zapis["kola"] = redovi;
                    }
                    catch (Exception ex) { zapis["greska"] = "odgovor za spisak nije raščlanjen (" + ex.GetType().Name + ")"; }
                }
                var (dodato, dopunjeno, zamenjeno) = PrimeniApiKola(dok.Spisak[0], sva);
                zapis["prihvaceno"] = "dodato kola " + dodato + ", dopunjene mase " + dopunjeno + ", ispravljeni brojevi " + zamenjeno;
                Api.Zabelezi(zapis);
                if (dodato + dopunjeno + zamenjeno > 0) dok.Opis += " [API: +" + dodato + " kola, mase " + dopunjeno + ", ispravljeno " + zamenjeno + "]";
                // v3.3.3 (B4): posle API-ja spisak je potpun kada ima očekivan broj kola i (ako postoji red zbira) isti zbir neta
                var sp0 = dok.Spisak[0];
                if (sp0.Nepotpun && sp0.Kola.Count(k => Baza.BrojKolaUic.KontrolnaIspravna(Baza.BrojKolaUic.Cifre(k.Broj))) >= sp0.OcekivanoKola
                    && (sp0.ZbirNetoKg == null || Math.Abs(sp0.Kola.Sum(k => k.NetoKg ?? 0) - sp0.ZbirNetoKg.Value) <= 0.005 * sp0.ZbirNetoKg.Value))
                { sp0.Nepotpun = false; sp0.OpisNepotpunog = ""; }
            }
            else if (sva.Count > 0) PrimeniApiKola(dok.Spisak[0], sva);
        }

        private static double? KgApi(string x)
        {
            var t = Regex.Replace(x ?? "", @"[\s']", "");
            if (t.Length == 0) return null;
            if (t.Contains(",") && t.Contains(".")) t = t.LastIndexOf(',') > t.LastIndexOf('.') ? t.Replace(".", "").Replace(",", ".") : t.Replace(",", "");
            else t = t.Replace(",", ".");
            if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) || v <= 0) return null;
            return v < 300 ? v * 1000 : v;   // do 300 = tone
        }

        private static (int dodato, int dopunjeno, int zamenjeno) PrimeniApiKola(SpisakKola sp, List<CitanjeApi.ApiKola> api)
        {
            int dodato = 0, dopunjeno = 0, zamenjeno = 0;
            foreach (var k in api)
            {
                var c = Baza.BrojKolaUic.Cifre(k.Broj);
                var postoji = sp.Kola.FirstOrDefault(x => Baza.BrojKolaUic.Cifre(x.Broj) == c);
                if (postoji == null)
                {
                    // OCR varijanta (neispravna kontrolna cifra, ≤ 2 razlike) – zamenjuje se brojem iz API-ja
                    var varijanta = sp.Kola.FirstOrDefault(x => !Baza.BrojKolaUic.KontrolnaIspravna(x.Broj) && Baza.BrojKolaUic.Cifre(x.Broj).Length == c.Length && TekstUtil.Rastojanje(Baza.BrojKolaUic.Cifre(x.Broj), c) <= 2);
                    if (varijanta != null) { varijanta.Broj = c; postoji = varijanta; zamenjeno++; }
                    else { postoji = new KolaNaSpisku { Broj = c, Rb = sp.Kola.Count + 1, Nhm = k.Nhm ?? "" }; sp.Kola.Add(postoji); dodato++; }
                }
                if (k.Pouzdanost < CitanjeApi.PragApi) continue;
                var pre = (postoji.TaraKg.HasValue ? 1 : 0) + (postoji.NetoKg.HasValue ? 1 : 0) + (postoji.BrutoKg.HasValue ? 1 : 0);
                postoji.TaraKg = postoji.TaraKg ?? KgApi(k.Tara); postoji.NetoKg = postoji.NetoKg ?? KgApi(k.Neto); postoji.BrutoKg = postoji.BrutoKg ?? KgApi(k.Bruto);
                if ((postoji.TaraKg.HasValue ? 1 : 0) + (postoji.NetoKg.HasValue ? 1 : 0) + (postoji.BrutoKg.HasValue ? 1 : 0) > pre) dopunjeno++;
            }
            return (dodato, dopunjeno, zamenjeno);
        }

        /// <summary>
        /// v3.2 (tačka 3): strana nesigurne vrste (liči na obrazac CIM/CUV, OCR &lt; 0,75) – vrsta preko API-ja. API „cim/cuv“ sa ≥ 0,90 →
        /// napomena za ručnu proveru (strana se ne čita kao list – rubrike nisu poravnate po šablonu).
        /// </summary>
        private CimList ApiVrstaStrane(Prilog p, Strana s, List<string> napomene, out ApiOdbacenaStrana odbacena) => ApiVrstaStrane(p, s, napomene, out odbacena, 0.9);

        /// <summary>v3.3.0 (F1): <paramref name="pragVrste"/> – strana koju je sadržaj već prepoznao kao CIM/CUV, a šablon nije poravnat (overeni sken nepoznatog
        /// obrasca, UID 1566), prihvata API „cim/cuv“ od 0,75.</summary>
        private CimList ApiVrstaStrane(Prilog p, Strana s, List<string> napomene, out ApiOdbacenaStrana odbacena, double pragVrste)
        {
            odbacena = null;
            var zapis = new Newtonsoft.Json.Linq.JObject { ["prilog"] = p.Naziv, ["strana"] = s.Broj, ["tip"] = TipDokumenta.Ostalo, ["ocr"] = Math.Round(s.SrednjaPouzdanost, 2), ["poslato"] = true,
                ["razlog"] = "nesigurna vrsta strane (liči na obrazac CIM/CUV, " + (s.Izvor == IzvorTeksta.Ocr ? "OCR " + s.SrednjaPouzdanost.ToString("0.00", CultureInfo.InvariantCulture) : "tekst") + ")" };
            ApiStrana a = null;
            try { var slika = SlikaZaApi(p, s); SacuvajSlikuApi(p, s, slika, zapis); a = Api.Procitaj(slika, Path.GetFileName(p.Naziv ?? "") + ", str. " + s.Broj, CitanjeApi.SistemVrsta); }
            catch (Exception ex) { PdfStrane.Oom(ex); Api.PoslednjaGreska = "slika strane nije napravljena (" + ex.GetType().Name + ")"; }
            if (a == null) { zapis["greska"] = Api.PoslednjaGreska; Api.Zabelezi(zapis); return null; }
            zapis["iz_kesa"] = a.IzKesa; zapis["vrsta_api"] = a.Vrsta; zapis["pouzdanost_vrste"] = a.PouzdanostVrste;
            zapis["tokeni"] = new Newtonsoft.Json.Linq.JObject { ["ulaz"] = a.Ulaz, ["izlaz"] = a.Izlaz, ["kes_upis"] = a.KesUpis, ["kes_citanje"] = a.KesCitanje };
            CimList list = null;
            if ((a.Vrsta == "cim" || a.Vrsta == "cuv") && a.PouzdanostVrste >= pragVrste)
            {
                // v3.2.4 (F): list iz rubrika API-ja (samo rubrike sa citatom i pouzdanošću ≥ 0,80); nalazi o sadržaju su INTERNO (pouzdanost strane 0,5)
                list = CimIzApi(a, Zaglavlje(s));
                var r62 = a.Rubrike.TryGetValue("62", out var r) && r.ImaDokaz ? ", r62 „" + r.Vrednost + "“" : "";
                if (list != null)
                {
                    napomene.Add("str. " + s.Broj + ": API prepoznaje tovarni list " + a.Vrsta.ToUpperInvariant() + " (pouzdanost " + a.PouzdanostVrste.ToString("0.00", CultureInfo.InvariantCulture) + r62
                                 + ") – list pročitan preko API-ja (rubrike: r" + string.Join(", r", list.ApiRubrike) + "); nalazi o sadržaju su interni");
                    zapis["prihvaceno"] = new Newtonsoft.Json.Linq.JArray(list.ApiRubrike.Select(x => "r" + x));
                }
                else
                {
                    napomene.Add("str. " + s.Broj + ": API prepoznaje tovarni list " + a.Vrsta.ToUpperInvariant() + " (pouzdanost " + a.PouzdanostVrste.ToString("0.00", CultureInfo.InvariantCulture) + r62 + ") – ručna provera");
                    zapis["prihvaceno"] = "napomena: tovarni list po API-ju (premalo pročitanih rubrika)";
                }
            }
            // v3.2.4 (F, odluka 26.11.): API ≥ 0,90 „ostalo“ uz opis šta strana jeste i citat koji je zaista na strani → strana nije tovarni list
            else if (a.Vrsta == "ostalo" && a.PouzdanostVrste >= 0.9 && a.OpisVrste.Length > 0 && CitatNaStrani(a.CitatVrste, s.Tekst))
            {
                odbacena = new ApiOdbacenaStrana { Strana = s.Broj, Vrsta = a.OpisVrste, Citat = a.CitatVrste, Pouzdanost = Math.Round(a.PouzdanostVrste, 2) };
                zapis["opis_vrste"] = a.OpisVrste; zapis["citat_vrste"] = a.CitatVrste; zapis["prihvaceno"] = "nije tovarni list (" + a.OpisVrste + ")";
            }
            else if (a.Vrsta == "ostalo") { zapis["opis_vrste"] = a.OpisVrste; zapis["citat_vrste"] = a.CitatVrste; zapis["prihvaceno"] = "ručna provera (bez pouzdanog opisa ili citata sa strane)"; }
            Api.Zabelezi(zapis);
            return list;
        }

        /// <summary>v3.2.4 (F): citat API-ja je zaista na strani – bar polovina njegovih reči (≥ 3 slova) postoji u tekstu strane (OCR/tekst), bar jedna.</summary>
        internal static bool CitatNaStrani(string citat, string tekstStrane)
        {
            var reci = Regex.Matches(TekstUtil.Kljuc(citat ?? ""), @"\p{L}{3,}").Cast<Match>().Select(m => m.Value).Distinct().ToList();
            if (reci.Count == 0) return false;
            var t = " " + TekstUtil.Kljuc(tekstStrane ?? "") + " ";
            var ima = reci.Count(r => t.Contains(r));
            return ima >= 1 && ima * 2 >= reci.Count;
        }

        /// <summary>
        /// v3.2.4 (F): tovarni list iz rubrika API-ja za stranu koja nije poravnata po šablonu – samo rubrike sa citatom i pouzdanošću ≥ PragApi.
        /// Potrebne su strane (r1 ili r4) i bar jedna od r62/r16/r29/r21 (kao za prednju stranu lista); inače null (ručna provera).
        /// Pouzdanost strane 0,5: nalazi o sadržaju rubrika su interni (pošiljaocu ništa na osnovu samog API čitanja).
        /// </summary>
        internal static CimList CimIzApi(ApiStrana a, string zaglavlje = "")
        {
            if (a == null) return null;
            var c = new CimList { Obrazac = a.Vrsta == "cuv" ? "CUV" : "CIM", Sablon = "API", PouzdanostStrane = 0.5, Zaglavlje = zaglavlje ?? "" };
            var prihvacene = new List<string>();
            string V(string id) => a.Rubrike.TryGetValue(id, out var ar) && ar.ImaDokaz && ar.Pouzdanost >= CitanjeApi.PragApi ? ar.Vrednost.Replace("\r", "").Trim() : null;
            double P(string id) => a.Rubrike.TryGetValue(id, out var ar) ? Math.Round(ar.Pouzdanost, 2) : 0;
            void Osnova(Rubrika r, string id, string v) { r.Tekst = v; r.Status = StatusRubrike.Popunjeno; r.Pouzdanost = P(id); prihvacene.Add(id); }
            string[] Redovi(string v) => v.Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();
            foreach (var (id, st) in new[] { ("1", c.R1), ("4", c.R4) })
                if (V(id) is string v) { Osnova(st, id, v); var rd = Redovi(v); st.Naziv = rd.FirstOrDefault() ?? ""; st.Adresa = string.Join(", ", rd.Skip(1)); }
            foreach (var (id, lr) in new[] { ("7", c.R7), ("9", c.R9), ("13", c.R13), ("18", c.R18), ("24", c.R24) })
                if (V(id) is string v)
                {
                    Osnova(lr, id, v);
                    if (id == "24") foreach (Match m in Regex.Matches(v, @"(?<!\d)(\d{4}(?:\s?\d{2}){0,2})(?!\d)")) lr.Stavke.Add(new SifraTekst { Sifra = Regex.Replace(m.Value, @"\s", ""), Tekst = "" });
                    else if (id == "18") foreach (Match m in Regex.Matches(v, @"(?<!\d)(\d{2}\s?\d{2}\s?\d{4}\s?\d{3}-?\d)(?!\d)")) lr.Stavke.Add(new SifraTekst { Sifra = Regex.Replace(m.Value, @"\D", ""), Tekst = m.Value });
                    else foreach (var x in Redovi(v)) lr.Stavke.Add(new SifraTekst { Sifra = Regex.Match(x, @"^\d+(\.\d+)?").Value, Tekst = x });
                }
            foreach (var (id, tr) in new[] { ("8", c.R8), ("12", c.R12), ("14", c.R14), ("15", c.R15), ("20", c.R20) })
                if (V(id) is string v) Osnova(tr, id, v);
            if (V("10") is string v10) { Osnova(c.R10, "10", v10); c.R10.Stanica = Redovi(v10).FirstOrDefault() ?? ""; c.R10.SifraStanice = Regex.Match(V("12") ?? "", @"\d{2}\s?\d{5}-?\d").Value; }
            if (V("16") is string v16) { Osnova(c.R16, "16", v16); c.R16.Mesto = Redovi(v16).FirstOrDefault() ?? ""; c.R16.Datum = CimParser.NadjiDatum(v16, out _, out _) ?? ""; }
            if (V("21") is string v21) { Osnova(c.R21, "21", v21); c.R21.OpisRobe = v21; }
            if (V("25") is string v25) Osnova(c.R25, "25", v25);
            if (V("29") is string v29) { Osnova(c.R29, "29", v29); c.R29.Mesto = Redovi(v29).FirstOrDefault() ?? ""; c.R29.Datum = CimParser.NadjiDatum(v29, out _, out _) ?? ""; }
            if (V("57") is string v57)
            {
                Osnova(c.R57, "57", v57);
                foreach (var x in Redovi(v57))
                    if (Regex.Match(x, @"(?<!\d)(\d{4})(?!\d)\s*(.*)$") is Match m && m.Success) c.R57.Prevoznici.Add(new Prevoznik { Sifra = m.Groups[1].Value, Naziv = m.Groups[2].Value.Trim(), Deonica = "" });
            }
            if (V("62") is string v62 && Regex.Match(v62, @"(\d{2})\s*[-/ ]?\s*(\d{5,6}(?:-?\d)?)\s*[-/ ]?\s*(\d{4})\s*[-/ ]?\s*(\d{5,6}(?:-?\d)?)") is Match m62 && m62.Success)
            {
                Osnova(c.R62, "62", v62);
                c.R62.Zemlja = m62.Groups[1].Value; c.R62.Stanica = m62.Groups[2].Value; c.R62.Preduzece = m62.Groups[3].Value; c.R62.Broj = m62.Groups[4].Value;
                c.R62.NepouzdanaZaOdluke = P("62") < 0.9;
            }
            c.ApiRubrike = prihvacene;
            var imaStrane = c.R1.Popunjena || c.R4.Popunjena;
            var imaPodataka = c.R62.Popunjena || c.R16.Popunjena || c.R29.Popunjena || c.R21.Popunjena;
            return imaStrane && imaPodataka ? c : null;
        }

        /// <summary>Slika strane za API: JPEG 200 dpi (sken PDF-a) ili okrenuta fotografija; manje od 5 MB.</summary>
        /// <summary>
        /// v3.8.2 (A2, N72): vrsta fotografije koja se ne čita OCR-om – jedan mali poziv API-ja (najduža strana 1100 px, samo vrsta). Bez API-ja, posle roka maila
        /// ili ispod 0,80 = prazno (klasa ostaje po imenu fajla). Ne menja posao, teretnicu ni proveru – samo klasu strane.
        /// </summary>
        internal (string vrsta, double sigurnost) VrstaFotografije(Prilog f)
        {
            if (Api == null || !Api.Spreman || f?.Sadrzaj == null || PdfStrane.RokIstekao) return ("", 0);
            var zapis = new Newtonsoft.Json.Linq.JObject { ["prilog"] = f.Naziv, ["strana"] = 1, ["tip"] = "fotografija", ["poslato"] = true, ["razlog"] = "brzo razvrstavanje fotografije (A2, N72)" };
            try
            {
                var a = Api.Procitaj(CitanjeApi.SmanjiZaApi(f.Sadrzaj, 1100), Path.GetFileName(f.Naziv ?? "") + " (fotografija)", CitanjeApi.SistemFotografija);
                if (a == null) { zapis["greska"] = Api.PoslednjaGreska; Api.Zabelezi(zapis); return ("", 0); }
                zapis["iz_kesa"] = a.IzKesa; zapis["vrsta_api"] = a.OpisVrste; zapis["pouzdanost_vrste"] = a.PouzdanostVrste;
                Api.Zabelezi(zapis);
                return a.PouzdanostVrste >= CitanjeApi.PragApi ? (a.OpisVrste, a.PouzdanostVrste) : ("", 0);
            }
            catch (Exception ex) { PdfStrane.Oom(ex); log?.Upozorenje("  fotografija " + f.Naziv + " nije razvrstana: " + ex.GetType().Name); return ("", 0); }
        }

        private static byte[] SlikaZaApi(Prilog p, Strana s)
        {
            var png = p.Vrsta == VrstaPriloga.Pdf ? PdfCrtac.StranaUPng(p.Sadrzaj, s.Broj, 200) : PdfCrtac.SlikaOkrenuta(p.Sadrzaj);
            using (var b = Slike.Ucitaj(png))
            {
                var kodek = System.Drawing.Imaging.ImageCodecInfo.GetImageEncoders().First(x => x.FormatID == System.Drawing.Imaging.ImageFormat.Jpeg.Guid);
                foreach (var q in new long[] { 85, 70, 55 })
                    using (var ms = new MemoryStream())
                    using (var ep = new System.Drawing.Imaging.EncoderParameters(1))
                    {
                        ep.Param[0] = new System.Drawing.Imaging.EncoderParameter(System.Drawing.Imaging.Encoder.Quality, q);
                        b.Save(ms, kodek, ep);
                        if (ms.Length < 3_500_000 || q == 55) return ms.ToArray();
                    }
            }
            return png;
        }

        /// <summary>
        /// Nečitljive rubrike skena (šum, pečat preko teksta): pravougaonik rubrike se iscrta sa 400 dpi i ponovo čita OCR-om
        /// (srp_latn + hrv + deu), reči te rubrike se zamene novim i strana se ponovo rasporedi. null ako nema poboljšanja.
        /// </summary>
        private CimSablon.Rezultat PonoviNecitljive(Prilog p, Strana s, CimSablon.Rezultat r, CimList c)
        {
            // v3.3.6 (A2): posle nestanka memorije u prilogu nema ponovnog OCR-a (bio bi „Parameter is not valid“ / pad x86)
            if (PdfStrane.MemorijaPrekinuta) return null;
            if (ocr == null || s.Izvor != IzvorTeksta.Ocr || p?.Sadrzaj == null || r.Obrazac == null) return null;
            var ids = VazneRubrike.Where(id => r.Obrazac.Rubrike.ContainsKey(id) && RubrikaLista(c, id) is Rubrika rub && rub.Status == StatusRubrike.Necitljivo).ToList();
            if (ids.Count == 0) return null;
            try
            {
                var reci = s.Reci.ToList();
                using (var slika = Slike.Ucitaj(p.Vrsta == VrstaPriloga.Pdf ? PdfCrtac.StranaUPng(p.Sadrzaj, s.Broj, 400) : PdfCrtac.SlikaOkrenuta(p.Sadrzaj)))
                    foreach (var id in ids)
                    {
                        var o = r.NaStrani(r.Obrazac.Rubrike[id]);
                        int a = Math.Max(0, (int)(o[0] * slika.Width)), b = Math.Max(0, (int)(o[1] * slika.Height));
                        int w = Math.Min(slika.Width - a, (int)((o[2] - o[0]) * slika.Width)), h = Math.Min(slika.Height - b, (int)((o[3] - o[1]) * slika.Height));
                        if (w < 20 || h < 10) continue;
                        byte[] png;
                        using (var isecak = slika.Clone(new System.Drawing.Rectangle(a, b, w, h), System.Drawing.Imaging.PixelFormat.Format24bppRgb))
                        using (var ms = new MemoryStream()) { isecak.SetResolution(400, 400); isecak.Save(ms, System.Drawing.Imaging.ImageFormat.Png); png = ms.ToArray(); }
                        var nove = ocr.PrepoznajJezicima(png, "srp_latn+hrv+deu", 400)
                            .Select(x => new Rec { T = x.T, Pouzdanost = x.Pouzdanost, X0 = a / (double)slika.Width + x.X0 * w / slika.Width, X1 = a / (double)slika.Width + x.X1 * w / slika.Width,
                                                   Y0 = b / (double)slika.Height + x.Y0 * h / slika.Height, Y1 = b / (double)slika.Height + x.Y1 * h / slika.Height }).ToList();
                        if (nove.Count == 0) continue;
                        reci.RemoveAll(x => x.Cx >= o[0] && x.Cx <= o[2] && x.Cy >= o[1] && x.Cy <= o[3]);
                        reci.AddRange(nove);
                    }
                var r2 = sablon.Rasporedi(reci, s.Raster);
                if (!r2.Poravnato) return null;
                CiljaniOcr(p, s, r2);
                var c2 = CimParser.Napravi(r2, s, Pragovi);
                var bolje = ids.Count(id => RubrikaLista(c2, id)?.Status != StatusRubrike.Necitljivo);
                if (bolje > 0) reciPonovljene = reci;
                return bolje > 0 ? r2 : null;
            }
            catch (Exception ex) { PdfStrane.Oom(ex); log?.Upozorenje("Ponovni OCR rubrika nije uspeo (str. " + s.Broj + "): " + ex.Message); return null; }
        }

        /// <summary>
        /// v2.8.4 (3): r7 skena u kojoj analiza ne nalazi platioca za deonicu kroz Srbiju: pravougaonik r7 se iscrta sa 400 dpi i ponovo čita
        /// OCR-om (deu + srp_latn + eng). Novo čitanje se prihvata samo ako u njemu postoji platilac za Srbiju (ili nejasan zapis
        /// „SRB: KP 3212“) – inače ostaje prvo čitanje. null ako nema poboljšanja.
        /// </summary>
        /// <summary>Reči strane posle <see cref="PonoviNecitljive"/> (null ako nije bilo poboljšanja) – osnova za <see cref="PonoviR7"/>.</summary>
        private List<Rec> reciPonovljene;

        private CimSablon.Rezultat PonoviR7(Prilog p, Strana s, CimSablon.Rezultat r, CimList c)
        {
            // v3.3.6 (A2): posle nestanka memorije u prilogu nema ponovnog OCR-a (bio bi „Parameter is not valid“ / pad x86)
            if (PdfStrane.MemorijaPrekinuta) return null;
            if (ocr == null || s.Izvor != IzvorTeksta.Ocr || p?.Sadrzaj == null || r.Obrazac == null || !r.Obrazac.Rubrike.ContainsKey("7") || kp == null) return null;
            // naziv platioca je ceo kada se završava pravnim oblikom ili rečju od bar 3 slova („Pansped i“ je odsečen OCR-om)
            bool Ceo(string n) => Regex.IsMatch(n ?? "", @"(?i)(d\.?\s?o\.?\s?o\.?|a\.?\s?d\.?|gmbh|kft\.?|zrt\.?|s\.?r\.?l\.?|s\.?r\.?o\.?|a\.?\s?s\.?|spa|ltd\.?)$|\p{L}{3,}\.?$");
            bool Ima(string t) { var a = Provere.AnalizirajR7(t, kp); return a.ZaSrbiju.Any() || a.Nejasni.Count > 0; }
            bool ImaCeo(string t) { var a = Provere.AnalizirajR7(t, kp); return a.Nejasni.Count > 0 || a.ZaSrbiju.Any(x => Ceo(x.Naziv)); }
            var t0 = !string.IsNullOrWhiteSpace(c.R7.Tekst) ? c.R7.Tekst : string.Join("\n", c.R7.Stavke.Select(x => (x.Sifra + " " + x.Tekst).Trim()));
            if (ImaCeo(t0)) return null;
            var imaPrvo = Ima(t0);
            try
            {
                var o = r.NaStrani(r.Obrazac.Rubrike["7"]);
                byte[] png; int a, b, w, h, sw, sh;
                using (var slika = Slike.Ucitaj(p.Vrsta == VrstaPriloga.Pdf ? PdfCrtac.StranaUPng(p.Sadrzaj, s.Broj, 400) : PdfCrtac.SlikaOkrenuta(p.Sadrzaj)))
                {
                    sw = slika.Width; sh = slika.Height;
                    a = Math.Max(0, (int)(o[0] * sw)); b = Math.Max(0, (int)(o[1] * sh));
                    w = Math.Min(sw - a, (int)((o[2] - o[0]) * sw)); h = Math.Min(sh - b, (int)((o[3] - o[1]) * sh));
                    if (w < 20 || h < 10) return null;
                    using (var isecak = slika.Clone(new System.Drawing.Rectangle(a, b, w, h), System.Drawing.Imaging.PixelFormat.Format24bppRgb))
                    using (var ms = new MemoryStream()) { isecak.SetResolution(400, 400); isecak.Save(ms, System.Drawing.Imaging.ImageFormat.Png); png = ms.ToArray(); }
                }
                if (Environment.GetEnvironmentVariable("CIMPROVERA_DBG") == "1") try { File.WriteAllBytes(Path.Combine(Path.GetTempPath(), "cimdbg_r7_" + s.Broj + ".png"), png); } catch { }
                // dva načina čitanja isečka: retke reči (SparseText), pa blok redova (SingleBlock) – prihvata se prvo dovoljno
                foreach (var (nacin, citaj) in new (string, Func<List<Rec>>)[]
                {
                    ("isečak 400 dpi", () => ocr.PrepoznajJezicima(png, "deu+srp_latn+eng", 400)),
                    ("isečak 400 dpi, blok redova", () => ocr.PrepoznajBlok(png, "deu+srp_latn+eng", 400).Where(x => x.Pouzdanost >= 0.1).ToList()),
                })
                {
                    var nove = citaj().Select(x => new Rec { T = x.T, Pouzdanost = x.Pouzdanost, X0 = a / (double)sw + x.X0 * w / sw, X1 = a / (double)sw + x.X1 * w / sw,
                                                             Y0 = b / (double)sh + x.Y0 * h / sh, Y1 = b / (double)sh + x.Y1 * h / sh }).ToList();
                    if (nove.Count == 0) continue;
                    // v2.8.4: od reči posle ponovnog čitanja nečitljivih rubrika (inače se gubi poboljšanje r24 GIPS-a)
                    var reci = (reciPonovljene ?? s.Reci).ToList();
                    reci.RemoveAll(x => x.Cx >= o[0] && x.Cx <= o[2] && x.Cy >= o[1] && x.Cy <= o[3]);
                    reci.AddRange(nove);
                    var r2 = sablon.Rasporedi(reci, s.Raster);
                    if (!r2.Poravnato) continue;
                    CiljaniOcr(p, s, r2);
                    var c2 = CimParser.Napravi(r2, s, Pragovi);
                    var t2 = !string.IsNullOrWhiteSpace(c2.R7.Tekst) ? c2.R7.Tekst : string.Join("\n", c2.R7.Stavke.Select(x => (x.Sifra + " " + x.Tekst).Trim()));
                    if (Environment.GetEnvironmentVariable("CIMPROVERA_DBG") == "1") log?.Info("  [dbg] r7 ponovo (" + nacin + "): „" + t2.Replace("\n", " / ") + "“");
                    // novo čitanje se prihvata samo sa CELIM nazivom platioca (ili nejasnim „SRB: KP“) – ne „jujoyde doo Beograd i“
                    if (!ImaCeo(t2)) continue;
                    s.Napomena += (s.Napomena.Length > 0 ? "; " : "") + "r7 ponovo pročitana (" + nacin + ")";
                    reciPonovljene = reci;   // v2.9.2: osnova za ponovno čitanje r57/r58a (ne gubi se nova r7)
                    return r2;
                }
                return null;
            }
            catch (Exception ex) { PdfStrane.Oom(ex); log?.Upozorenje("Ponovni OCR r7 nije uspeo (str. " + s.Broj + "): " + ex.Message); return null; }
        }

        /// <summary>
        /// v2.9.2 (2): rubrika skena (r57, r58a) u kojoj prvo čitanje ne daje traženi podatak (KP) – pravougaonik rubrike (proširen naniže
        /// za red koji prelazi liniju) se iscrta sa 400 dpi i ponovo čita (deu + srp_latn + eng; retke reči, pa blok redova). Novo čitanje
        /// se prihvata samo kada je bolje po oceni (<paramref name="ocena"/>). null ako nema poboljšanja.
        /// </summary>
        private CimSablon.Rezultat PonoviRubriku(Prilog p, Strana s, CimSablon.Rezultat r, CimList c, string id, Func<CimList, bool> dovoljno, Func<CimList, int> ocena)
        {
            // v3.3.6 (A2): posle nestanka memorije u prilogu nema ponovnog OCR-a (bio bi „Parameter is not valid“ / pad x86)
            if (PdfStrane.MemorijaPrekinuta) return null;
            if (ocr == null || s.Izvor != IzvorTeksta.Ocr || p?.Sadrzaj == null || r.Obrazac == null || !r.Obrazac.Rubrike.ContainsKey(id)) return null;
            if (ocena(c) >= 2 || (id == "58a" && dovoljno(c))) return null;
            var pre = ocena(c);
            try
            {
                var o = r.NaStrani(r.Obrazac.Rubrike[id]);
                if (o == null) return null;
                var o3 = o[3];   // bez proširenja: red koji prelazi liniju pokriva CimSablon.PrelivanjeR57 (ispod r57 je na nekim obrascima r58a)
                byte[] png; int a, b, w, h, sw, sh;
                using (var slika = Slike.Ucitaj(p.Vrsta == VrstaPriloga.Pdf ? PdfCrtac.StranaUPng(p.Sadrzaj, s.Broj, 400) : PdfCrtac.SlikaOkrenuta(p.Sadrzaj)))
                {
                    sw = slika.Width; sh = slika.Height;
                    a = Math.Max(0, (int)(o[0] * sw)); b = Math.Max(0, (int)(o[1] * sh));
                    w = Math.Min(sw - a, (int)((o[2] - o[0]) * sw)); h = Math.Min(sh - b, (int)((o3 - o[1]) * sh));
                    if (w < 20 || h < 10) return null;
                    using (var isecak = slika.Clone(new System.Drawing.Rectangle(a, b, w, h), System.Drawing.Imaging.PixelFormat.Format24bppRgb))
                    using (var ms = new MemoryStream()) { isecak.SetResolution(400, 400); isecak.Save(ms, System.Drawing.Imaging.ImageFormat.Png); png = ms.ToArray(); }
                }
                foreach (var (nacin, citaj) in new (string, Func<List<Rec>>)[]
                {
                    ("isečak 400 dpi", () => ocr.PrepoznajJezicima(png, "deu+srp_latn+eng", 400)),
                    ("isečak 400 dpi, blok redova", () => ocr.PrepoznajBlok(png, "deu+srp_latn+eng", 400).Where(x => x.Pouzdanost >= 0.1).ToList()),
                })
                {
                    var nove = citaj().Select(x => new Rec { T = x.T, Pouzdanost = x.Pouzdanost, X0 = a / (double)sw + x.X0 * w / sw, X1 = a / (double)sw + x.X1 * w / sw,
                                                             Y0 = b / (double)sh + x.Y0 * h / sh, Y1 = b / (double)sh + x.Y1 * h / sh }).ToList();
                    if (nove.Count == 0) continue;
                    var reci = (reciPonovljene ?? s.Reci).ToList();
                    reci.RemoveAll(x => x.Cx >= o[0] && x.Cx <= o[2] && x.Cy >= o[1] && x.Cy <= o3);
                    reci.AddRange(nove);
                    var r2 = sablon.Rasporedi(reci, s.Raster);
                    if (!r2.Poravnato) continue;
                    CiljaniOcr(p, s, r2);
                    var c2 = CimParser.Napravi(r2, s, Pragovi);
                    if (Environment.GetEnvironmentVariable("CIMPROVERA_DBG") == "1") log?.Info("  [dbg] r" + id + " ponovo (" + nacin + "): „" + (Motor.RubrikaLista(c2, id)?.Tekst ?? "").Replace("\n", " / ") + "“");
                    if (!dovoljno(c2) || ocena(c2) <= pre || Motor.RubrikaLista(c2, id)?.Status == StatusRubrike.Necitljivo) continue;
                    s.Napomena += (s.Napomena.Length > 0 ? "; " : "") + "r" + id + " ponovo pročitana (" + nacin + ")";
                    reciPonovljene = reci;
                    return r2;
                }
                // r57: kolona prevozilaca (leva polovina) samo velikim slovima i ciframa – gusti redovi „3212 KP / 3404 H-KÁRPÁT“ koje opšti OCR
                // spoji u jedan („32 04 jKARPAT“); pročitani red sa KP se dodaje rubrici kao poseban red
                if (id == "57" && kp != null)
                {
                    byte[] pngL; int wl;
                    using (var slika = Slike.Ucitaj(p.Vrsta == VrstaPriloga.Pdf ? PdfCrtac.StranaUPng(p.Sadrzaj, s.Broj, 400) : PdfCrtac.SlikaOkrenuta(p.Sadrzaj)))
                    {
                        wl = Math.Max(20, w * 45 / 100);
                        using (var isecak = slika.Clone(new System.Drawing.Rectangle(a, b, wl, h), System.Drawing.Imaging.PixelFormat.Format24bppRgb))
                        using (var ms = new MemoryStream()) { isecak.SetResolution(400, 400); isecak.Save(ms, System.Drawing.Imaging.ImageFormat.Png); pngL = ms.ToArray(); }
                    }
                    var tekst = ocr.Alfanum(pngL) ?? "";
                    if (Environment.GetEnvironmentVariable("CIMPROVERA_DBG") == "1") log?.Info("  [dbg] r57 kolona prevozilaca: „" + tekst.Replace("\n", " / ") + "“");
                    var redovi = tekst.Split('\n').Select(x => Regex.Replace(x, @"\s+", " ").Trim()).Where(x => Regex.IsMatch(kp.OcrIspravka(x), @"(?<!\d)" + kp.Uic + @"(?!\d)") && Regex.IsMatch(x, @"\p{L}{2,}")).ToList();
                    if (redovi.Count == 0) return null;
                    var r2 = sablon.Rasporedi((reciPonovljene ?? s.Reci).ToList(), s.Raster);
                    if (!r2.Poravnato) return null;
                    CiljaniOcr(p, s, r2);
                    if (!r2.Rubrike.TryGetValue("57", out var l57)) r2.Rubrike["57"] = l57 = new List<Rec>();
                    var y = o[1] + 0.004;
                    foreach (var red in redovi)
                    {
                        var nova = new Rec { T = red, X0 = o[0] + 0.004, X1 = o[0] + 0.004 + (o[2] - o[0]) * 0.3, Y0 = y - 0.003, Y1 = y + 0.003, Pouzdanost = 0.8 };
                        l57.Add(nova); r2.Dodela.Add((nova, "57", false));
                        y += 0.007;
                    }
                    var c2 = CimParser.Napravi(r2, s, Pragovi);
                    if (!dovoljno(c2) || ocena(c2) <= pre) return null;
                    s.Napomena += (s.Napomena.Length > 0 ? "; " : "") + "r57 ponovo pročitana (kolona prevozilaca, velika slova i cifre)";
                    return r2;
                }
                return null;
            }
            catch (Exception ex) { PdfStrane.Oom(ex); log?.Upozorenje("Ponovni OCR r" + id + " nije uspeo (str. " + s.Broj + "): " + ex.Message); return null; }
        }

        /// <summary>Očekivan broj cifara u kućicama: 16 mesec–dan(–čas), 12 šifra stanice, 24 NHM, 62.1 zemlja, 62.2 stanica, 62.3 preduzeće, 62.4 broj otpravljanja.</summary>
        private static int[] OcekivanoCifara(string kucica)
        {
            switch (kucica)
            {
                case "16": return new[] { 4, 6 };
                case "12": case "17": return new[] { 7, 8 };
                case "24": return new[] { 4, 6, 8 };
                case "62.1": return new[] { 2 };
                case "62.2": return new[] { 5, 6 };
                case "62.3": return new[] { 4 };
                case "62.4": return new[] { 5, 6 };
                default: return null;
            }
        }

        internal CimParser.Pragovi Pragovi => new CimParser.Pragovi { Mastilo = cfg?.PragMastila ?? 0.004, Oznaka = cfg?.PragOznake ?? 0.15, PraznoPolje = cfg?.PragPraznogPolja ?? 0.05 };

        /// <summary>Strana se iscrtava (linije okvira, kućice) kada liči na tovarni list ili njegovu poleđinu.</summary>
        private bool TrebaSlika(List<Rec> reci)
        {
            if (sablon.BrojSidara(reci) >= 3) return true;
            var t = " " + TekstUtil.Kljuc(string.Join(" ", reci.Select(r => r.T))) + " ";
            return CimKljucevi.Any(k => t.Contains(TekstUtil.Kljuc(k))) || sablon.Obrasci.Poledjina(t) != null;
        }

        private static void DodajPoledjinu(RezultatPriloga rez, Strana s, List<string> napomene, string obrazac)
        {
            var list = rez.Dokumenti.LastOrDefault(d => TipDokumenta.JeTovarniList(d.Tip));
            if (list != null) { list.Strane.Add(s.Broj); list.Opis += "; str. " + s.Broj + " poleđina"; }
            else rez.Dokumenti.Add(new Dokument { Tip = TipDokumenta.Poledjina, Strane = { s.Broj }, Izvor = s.Izvor == IzvorTeksta.Ocr ? "ocr" : "tekst", Opis = "poleđina tovarnog lista" });
            napomene.Add("str. " + s.Broj + ": poleđina lista" + (string.IsNullOrEmpty(obrazac) ? "" : " (" + obrazac + ")") + " – računski odseci, ne proverava se kao prednja strana");
        }

        /// <summary>Koji je to dokument (po naslovu) i zašto obrazac nije prepoznat – za izveštaj („potreban je novi šablon“).</summary>
        private static string OpisNeprepoznatog(Strana s, CimSablon.Rezultat r)
        {
            var t = " " + TekstUtil.Kljuc(s.Tekst) + " ";
            string vrsta =
                t.Contains("fuvarlevel") ? "mađarski tovarni list (fuvarlevél)" :
                t.Contains("cd cargo") || t.Contains("ceske drahy") ? "elektronski CIM ČD Cargo" :
                t.Contains("tcdd") || t.Contains("cim tasima") ? "tovarni list TCDD" :
                // v2.8.3: „Wagenbrief CUV / kolski list“ je štampan na SVAKOM obrascu CIM/CUV – nije dokaz vrste; neprepoznat list je klasifikovan kao CIM
                "tovarni list CIM";
            var naj = r.Poravnanje;
            return vrsta + ": obrazac nije prepoznat – potreban je novi šablon, ručna provera"
                   + (naj == null ? "" : " (najbliži šablon " + naj.Obrazac + ", " + naj.Ukupno + " sidara" + (naj.Razlog.Length > 0 ? "; " + naj.Razlog : "") + ")");
        }

        /// <summary>Režim Test: JSON sa pročitanim rubrikama i slika okvira za svaki list u RezultatiFolder\yyyy-MM-dd.</summary>
        private void Zapisi(string fajl, Strana s, CimSablon.Rezultat r, CimList c)
        {
            if (cfg == null || cfg.Rezim != Rezim.Test || string.IsNullOrEmpty(cfg.RezultatiFolder)) return;
            try { Snimi(Path.Combine(cfg.RezultatiFolder, DateTime.Today.ToString("yyyy-MM-dd")), fajl, s, r, c); }
            catch (Exception ex) { log?.Upozorenje("Rezultat čitanja nije sačuvan (" + cfg.RezultatiFolder + "): " + ex.Message); }
        }

        /// <summary>Upisuje &lt;fajl&gt;_strN.json (obrazac, poravnanje, sidra, rubrike: vrednost, stanje, pouzdanost, strana, okvir, reči) i &lt;fajl&gt;_strN.png.</summary>
        internal static void Snimi(string folder, string fajl, Strana s, CimSablon.Rezultat r, CimList c)
        {
            Directory.CreateDirectory(folder);
            var ime = Regex.Replace(Path.GetFileNameWithoutExtension(fajl ?? "prilog"), @"[^\w\-\. ]", "_") + "_str" + s.Broj;
            var rubrike = new SortedDictionary<string, object>(StringComparer.Ordinal);
            if (r.Obrazac != null)
                foreach (var kv in r.Obrazac.Rubrike.OrderBy(k => k.Key, StringComparer.Ordinal))
                {
                    var rub = RubrikaLista(c, kv.Key);
                    var reci = r.Rubrika(kv.Key);
                    rubrike[kv.Key] = new
                    {
                        vrednost = rub?.Tekst ?? string.Join(" ", reci.Select(w => w.T)),
                        stanje = rub?.Status ?? (reci.Count > 0 ? StatusRubrike.Popunjeno : StatusRubrike.Prazno),
                        pouzdanost = rub?.Pouzdanost ?? (reci.Count > 0 ? Math.Round(reci.Average(w => w.Pouzdanost), 2) : 1),
                        strana = s.Broj,
                        okvir = r.NaStrani(kv.Value)?.Select(x => Math.Round(x, 4)).ToArray(),
                        mastilo = r.Mastilo(kv.Key) is double m ? Math.Round(m, 4) : (double?)null,
                        reci = reci.Select(w => new { t = w.T, x0 = Math.Round(w.X0, 4), y0 = Math.Round(w.Y0, 4), x1 = Math.Round(w.X1, 4), y1 = Math.Round(w.Y1, 4), p = Math.Round(w.Pouzdanost, 2) }),
                    };
                }
            var json = new
            {
                fajl, strana = s.Broj, izvor = s.Izvor.ToString(), verzija_citaca = VerzijaCitaca,
                obrazac = r.Obrazac?.Id, neprepoznat = c?.NeprepoznatObrazac,
                poravnanje = r.Poravnanje == null ? null : new
                {
                    opis = r.Poravnanje.Opis, x = r.Poravnanje.X, y = r.Poravnanje.Y, pouzdano = r.Poravnanje.Pouzdano,
                    sidra = r.Poravnanje.Parovi.Select(q => new { q.Vrsta, q.Oznaka, px = Math.Round(q.Px, 4), py = Math.Round(q.Py, 4), tx = double.IsNaN(q.Tx) ? (double?)null : Math.Round(q.Tx, 4), ty = double.IsNaN(q.Ty) ? (double?)null : Math.Round(q.Ty, 4), odstupanje = Math.Round(q.Odstupanje, 4) }),
                },
                probani_obrasci = r.Probe.Select(p => p.Opis),
                polja = r.Obrazac?.Polja.Keys.OrderBy(k => k, StringComparer.Ordinal).ToDictionary(k => k, k => new { stanje = r.Polje(k), gustina = r.Gustina(k) is double g ? Math.Round(g, 3) : (double?)null }),
                rubrike,
                van_rubrika = r.Dodela.Where(d => d.rubrika == null && !d.naziv).Select(d => new { t = d.rec.T, x = Math.Round(d.rec.Cx, 4), y = Math.Round(d.rec.Cy, 4) }),
            };
            File.WriteAllText(Path.Combine(folder, ime + ".json"), Newtonsoft.Json.JsonConvert.SerializeObject(json, Newtonsoft.Json.Formatting.Indented), new UTF8Encoding(false));
            if (s.Raster != null)
                File.WriteAllBytes(Path.Combine(folder, ime + ".png"), Slike.Okviri(s.Raster, r.Obrazac, r.Poravnanje ?? new Poravnanje(), r.Dodela, fajl + " – str. " + s.Broj + (r.Obrazac != null ? " – obrazac " + r.Obrazac.Id : "")));
        }

        /// <summary>Rubrika lista po broju ("1" → R1, "58a" → R58a, "30cim" → R30).</summary>
        internal static Rubrika RubrikaLista(CimList c, string id)
        {
            if (c == null) return null;
            var m = Regex.Match(id ?? "", @"^(\d+[ab]?)");
            if (!m.Success) return null;
            var p = typeof(CimList).GetProperty("R" + m.Groups[1].Value, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
            return p?.GetValue(c) as Rubrika;
        }

        /// <summary>Komanda "sablon-nacrt": nacrt šablona novog obrasca iz jedne strane uzorka (JSON + slika za proveru).</summary>
        public (Newtonsoft.Json.Linq.JObject json, byte[] png, List<string> napomene) NacrtSablona(Prilog p, int brojStrane, string id, string naziv, bool uvekOcr, Newtonsoft.Json.Linq.JObject mapa)
        {
            p = KaoPdf(p);   // v3.2.7 (C): uzorak može biti i Word (.docx) – pretvara se u PDF kao u radu
            var strane = Strane(p, uvekOcr);
            var s = strane.FirstOrDefault(x => x.Broj == brojStrane) ?? throw new ArgumentException("nema strane " + brojStrane);
            if (s.Raster == null) s.PostaviRaster(Raster.IzSlike(p.Vrsta == VrstaPriloga.Pdf ? PdfCrtac.StranaUPng(p.Sadrzaj, brojStrane, 150) : PdfCrtac.SlikaOkrenuta(p.Sadrzaj)));
            var napomene = new List<string>();
            var json = SablonNacrt.Napravi(s, sablon, id, naziv, p.Naziv + ", str. " + brojStrane, mapa, napomene);
            byte[] png;
            if (mapa == null) png = Slike.Nacrt(s.Raster, s.Raster.Celije(), s.Raster.Kvadratici(), s.Raster.Krugovi());
            else
            {
                var obrazac = ObrazacSablon.IzJson(json);
                var potpisi = sablon.PotpisiNaziva(s.Reci);
                png = Slike.Okviri(s.Raster, obrazac, new Poravnanje { Obrazac = obrazac.Id }, s.Reci.Select(w => (w, obrazac.RubrikaZa(w.Cx, w.Cy), sablon.JeNaziv(w, potpisi))), "ŠABLON " + obrazac.Id + " – " + p.Naziv + " str. " + brojStrane);
            }
            return (json, png, napomene);
        }

        /// <summary>Komanda "slike": za svaku CIM stranu priloga upisuje JSON i sliku okvira u folder (bez obzira na režim).</summary>
        public List<string> SnimiSlike(Prilog p, string folder, bool uvekOcr = false)
        {
            var poruke = new List<string>();
            p = KaoPdf(p);
            var strane = Strane(p, uvekOcr);
            var rez = Klasifikuj(p, strane);
            foreach (var d in rez.Dokumenti.Where(x => TipDokumenta.JeTovarniList(x.Tip)))
            {
                var s = strane.First(x => x.Broj == d.Strane[0]);
                var r = Rasporedi(p, s);
                Snimi(folder, p.Naziv, s, r, d.Cim.FirstOrDefault());
                poruke.Add(p.Naziv + " str. " + s.Broj + ": " + (r.Poravnanje?.Opis ?? "bez poravnanja") + (d.Cim.FirstOrDefault()?.NeprepoznatObrazac is string n && n.Length > 0 ? " → " + n : ""));
            }
            return poruke;
        }

        /// <summary>Tekst ćelije tabelarnog obrasca je natpis (rečnik natpisa šablona).</summary>
        internal bool JeNatpisCelije(string tekst) => sablon.JeNatpisCelije(tekst);

        /// <summary>
        /// Tovarni list CIM/CUV iz tabele (Excel list ili Word tabele): prvi list koji je tovarni list. Naslov obrasca bez
        /// dovoljno brojeva rubrika → list na ručnu proveru (obrazac nije pouzdano pročitan). Null kada tabela nije tovarni list.
        /// </summary>
        internal Dokument TovarniIzTabele(Prilog p, List<List<Prilozi.Celija>> listovi, string izvor)
        {
            string razlogNaslova = null;
            foreach (var cel in listovi.Where(x => x.Count > 0))
            {
                if (Prilozi.TabelarniCim.JeTovarniList(cel, out var razlog))
                {
                    var cim = Prilozi.TabelarniCim.Procitaj(cel, sablon.JeNatpisCelije, Pragovi, out var po);
                    cim.RedniBroj = 1;
                    var naziv = izvor == "word" ? "Word obrazac" : "Excel obrazac";
                    return new Dokument
                    {
                        Tip = cim.Obrazac == "CUV" ? TipDokumenta.Cuv : TipDokumenta.Cim, Strane = { 1 }, Cim = { cim }, Izvor = izvor, Fajl = p.Naziv,
                        Opis = "tovarni list " + cim.Obrazac + " (" + naziv + ", čitano iz ćelija; " + razlog + "; rubrika sa vrednošću " + po.Count + ")",
                    };
                }
                if (razlog.StartsWith("naslov")) razlogNaslova = razlog;
            }
            if (razlogNaslova == null) return null;
            var nep = new CimList { RedniBroj = 1, NeprepoznatObrazac = (izvor == "word" ? "Word" : "Excel") + " obrazac tovarnog lista nije pouzdano pročitan (" + razlogNaslova + ")", Sablon = "TABELA" };
            return new Dokument { Tip = TipDokumenta.Cim, Strane = { 1 }, Cim = { nep }, Izvor = izvor, Fajl = p.Naziv, Opis = "tovarni list – " + nep.NeprepoznatObrazac };
        }

        /// <summary>Dijagnostika (komanda "rubrike"): za svaku stranu vrsta, izvor teksta, poravnanje i tekst svake rubrike.</summary>
        public string Dijagnostika(Prilog p, bool uvekOcr = false)
        {
            p = KaoPdf(p);
            return Dijagnostika(Strane(p, uvekOcr), p.Naziv, p);
        }

        /// <summary>Word prilog → PDF prilog (Syncfusion) za dijagnostičke komande; ostali prilozi ostaju isti.</summary>
        internal static Prilog KaoPdf(Prilog p)
        {
            if (p.Vrsta != VrstaPriloga.Word) return p;
            var pdf = Prilozi.WordUPdf.Pretvori(p, out var razlog, out _);
            if (pdf == null) throw new TrajnaGreskaCitanja(razlog);
            return new Prilog { Naziv = p.Naziv, Sadrzaj = pdf, Vrsta = VrstaPriloga.Pdf, MediaType = "application/pdf", IzWorda = true };
        }

        /// <summary>Dijagnostika nad već pročitanim stranama (npr. iz keša sa servera, komanda "iz-kesa").</summary>
        public string Dijagnostika(List<Strana> strane, string naziv, Prilog izvor = null)
        {
            var sb = new StringBuilder();
            var p = izvor ?? new Prilog { Naziv = naziv };
            foreach (var s in strane)
            {
                var tip = TipStrane(s, p.Naziv, out var razlogTipa);
                sb.AppendLine("===== strana " + s.Broj + ": " + tip + (razlogTipa.Length > 0 ? " (" + razlogTipa + ")" : "") + ", izvor " + s.Izvor + ", reči " + s.Reci.Count + ", pouzdanost " + s.SrednjaPouzdanost.ToString("0.00")
                              + ", sidara " + sablon.BrojSidara(s.Reci) + (s.Napomena.Length > 0 ? ", " + s.Napomena : ""));
                if (tip != TipDokumenta.Cim)
                {
                    foreach (var l in Raspored.Linije(s.Reci).Take(40)) sb.AppendLine("   | " + l.Tekst);
                    continue;
                }
                var r = Rasporedi(p, s);
                foreach (var pr in r.Probe) sb.AppendLine("   obrazac " + pr.Opis);
                if (r.Poravnanje != null)
                    sb.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture, "   izabran: {0}, x = {1:0.0000}·x {2:+0.0000;-0.0000}·y {3:+0.0000;-0.0000}, y = {4:+0.0000;-0.0000}·x {5:0.0000}·y {6:+0.0000;-0.0000}",
                        r.Poravnato ? r.Obrazac.Id : "NIJEDAN (ručna provera)", r.Poravnanje.X[0], r.Poravnanje.X[1], r.Poravnanje.X[2], r.Poravnanje.Y[0], r.Poravnanje.Y[1], r.Poravnanje.Y[2]));
                if (r.SkriveniPodaci.Count > 0) sb.AppendLine("   skriveni tekst Word okvira (ne vidi se na strani, ne čita se): " + string.Join(" ", r.SkriveniPodaci.Select(x => x.ToString())));
                if (!r.Poravnato) continue;
                foreach (var kv in r.Rubrike.OrderBy(k => Regex.Match(k.Key, @"\d+").Success ? int.Parse(Regex.Match(k.Key, @"\d+").Value) : 0).ThenBy(k => k.Key, StringComparer.Ordinal))
                    sb.AppendLine("   r" + kv.Key.PadRight(6) + " " + string.Join(" / ", Raspored.Linije(kv.Value).Select(l => l.Tekst)));
                foreach (var pid in r.Obrazac.Polja.Keys.OrderBy(k => k, StringComparer.Ordinal))
                    sb.AppendLine("   □" + pid.PadRight(8) + " " + r.Polje(pid, Pragovi.Oznaka, Pragovi.PraznoPolje) + " (gustina " + (r.Gustina(pid) ?? 0).ToString("0.000") + ")");
                var c = CimParser.Napravi(r, s, Pragovi);
                sb.AppendLine("   → r16 datum=" + c.R16.Datum + " čas=" + c.R16.Cas + " mesto=" + c.R16.Mesto + " | r29 " + c.R29.Mesto + " " + c.R29.Datum
                              + " | r30 CIM=" + c.R30.Cim + " CUV=" + c.R30.Cuv + " | r62 " + c.R62.Zemlja + "/" + c.R62.Stanica + "/" + c.R62.Preduzece + "/" + c.R62.Broj
                              + " | r24 " + string.Join(",", c.R24.Stavke.Select(x => x.Sifra)) + " | r57 " + string.Join("; ", c.R57.Prevoznici.Select(x => x.Sifra + " [" + x.Deonica + "] " + x.StatusPrevoznika)));
            }
            return sb.ToString();
        }

        public void Dispose() => ocr?.Dispose();
    }
}
