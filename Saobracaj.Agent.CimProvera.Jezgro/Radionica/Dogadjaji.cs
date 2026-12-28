using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Saobracaj.Agent.CimProvera.Radionica
{
    /// <summary>
    /// v3.0 (2.10, faza 1): događaj iz teksta maila – ETA, ETD, dolazak, polazak, kašnjenje, otkačena kola, broj kola, ID najave, broj voza,
    /// MRN, ostalo važno. Upisuje se u planiranje.tmpJobsDogadjaj (OP_918), u Napomenu jedan red i u istoriju; polja posla se NE menjaju.
    /// </summary>
    internal sealed class Dogadjaj
    {
        public string Tip = "";
        public int? MestoID;
        public string MestoTekst = "";
        /// <summary>Vreme događaja (sa zonom); null kada je u rečenici samo datum bez vremena ili nijedno.</summary>
        public DateTimeOffset? Vreme;
        /// <summary>Vreme kako piše u rečenici („18/morning“, „17.11. 12:00“, „sutra ujutru“).</summary>
        public string VremeTekst = "";
        /// <summary>„CET“, „EET“, „TRT“, „UTC“ – izričito u tekstu ili po pošiljaocu/jeziku.</summary>
        public string VremenskaZona = "";
        public string Vrednost = "";
        public string Recenica = "";
        public string Jezik = "";
        public int Pouzdanost;
        /// <summary>Izraz koji je prepoznat (za rečnik izraza po jezicima).</summary>
        public string Izraz = "";
        /// <summary>v3.0: BROJ_KOLA je raspon ili razlomak („4,5 vagona“, „3-4 wagons“) – vrednost je tekst, nije broj kola posla.</summary>
        public bool Raspon;
        /// <summary>v3.4.0 (A10, N22 – UID 3855/3856): BROJ_VOZA iz mail-pitanja („Moze li CIM za danasnji SAD-HER 93?“) – služi za vezu i INTERNO, ne upisuje se kao događaj voza.</summary>
        public bool IzPitanja;
        /// <summary>v3.0.1 (5): posao za koji je događaj vezan („512“; više poslova maila – „512, 517“); prazno = nevezan.</summary>
        public string Posao = "";
        /// <summary>v3.0.1 (5): kako je vezan („posao maila“, „nit (In-Reply-To/References)“, „ID najave 1657“, „broj voza 268F“, „relacija + datum“).</summary>
        public string Veza = "";
        /// <summary>v3.0.1 (5): nevezan događaj – kandidati („posao 517: ista nit; posao 521: relacija“), za ručnu odluku.</summary>
        public List<string> Kandidati = new List<string>();
        public override string ToString() => Tip + " " + (VremeTekst.Length > 0 ? VremeTekst + " " : "") + (MestoTekst.Length > 0 ? "@" + MestoTekst + " " : "") + Vrednost + " [" + Jezik + ", " + Pouzdanost + "]";
    }

    internal static class IzvlacenjeDogadjaja
    {
        // v3.2.5 (A1, A2): KOLA_ISKLJUCENA (kola odbijena / isključiti iz voza, broj kola u Vrednost) i POZICIJA (trenutna stanica voza iz KP obrasca
        // „Status najave“) – u bazi traže OP_926 (prošireno ograničenje tipa); bez njega se upisuju kao OTKACENA_KOLA / OSTALO_VAZNO (UpisUBazu)
        // v3.2.5 (odluka korisnika 27.11.): BROJ_AVIZE – broj avize („Aviso: 45695/14“) je posebna vrednost, nije broj voza; služi za vezivanje (OP_926)
        // v3.3.4 (registar R-L130, R-L136): OTKAZ_VOZA i PRIJEM_PLAN – ograničenje tipa u bazi ih (još) ne dozvoljava; UpisUBazu.TipZaBazu ih tada upisuje
        // kao OSTALO_VAZNO sa opisom („otkaz voza“, „planirani prijem“) – šema se ne menja
        public static readonly string[] Tipovi = { "ETA", "ETD", "DOLAZAK", "POLAZAK", "KASNJENJE", "OTKACENA_KOLA", "KOLA_ISKLJUCENA", "BROJ_KOLA", "ID_NAJAVE", "BROJ_VOZA", "BROJ_AVIZE", "MRN", "POZICIJA", "OTKAZ_VOZA", "PRIJEM_PLAN", "OSTALO_VAZNO" };

        internal const string OpisOtkaza = "otkaz voza";
        internal const string OpisPrijema = "planirani prijem";

        // v3.2.5: „Aviso: 45695/14“, „ARR - Aviso: 46837/13“, „ARR: 45695/14“, „Aviso 46836/15“ → „45695/14“
        private static readonly Regex BrojAvize = new Regex(@"(?i)(?<![\p{L}])(?:ARR\s*[-–]?\s*)?(?:Avis[oe]|ARR)\s*[:#]?\s*(?:br\.?|no\.?|nr\.?)?\s*(?<b>\d{4,6})\s*/\s*(?<d>\d{1,2})(?![\d/])", RegexOptions.Compiled);

        /// <summary>v3.2.5: brojevi avize iz teksta („45695/14“).</summary>
        internal static List<string> BrojeviAvize(string t) =>
            BrojAvize.Matches(t ?? "").Cast<Match>().Select(m => m.Groups["b"].Value + "/" + m.Groups["d"].Value).Distinct().ToList();

        /// <summary>Početni rečnik izraza (sr, en, de, hu, ro, bg, tr) po tipu događaja – proširuje se iz arhive (rečnik sa brojem pojavljivanja).</summary>
        internal static readonly (string tip, string jezik, string izraz)[] Recnik =
        {
            // v3.2.5 (A1, UID 1134/1137 „We plan to hand over an empty train to you at Subotica station on 28.11.2026 at around 10 pm“): predaja voza KP-u = ETA
            ("ETA", "en", @"\bhand(?:ing)? (?:it |the train |them )?over\b"), ("ETA", "en", @"\bhandover\b"),
            ("ETA", "sr", @"\bpreda(?:ti|jemo|ćemo|cemo|je|ju)\b.{0,40}\b(?:voz|kola|vagon)"), ("ETA", "de", @"\b[üu]bergeben\b|\b[ÜU]bergabe\b"), ("ETA", "hu", @"\b[áa]tad(?:ni|juk|ja|[áa]s)\b"),
            ("ETA", "en", @"\bETA\b"), ("ETA", "en", @"expected (time of )?arrival"),
            // v3.2.7 (B3, krug: „arrival in Subotica is expected tomorrow afternoon/evening“, „dolazak se očekuje“): očekivani dolazak je ETA
            ("ETA", "en", @"\barrival\b.{0,50}\b(?:is |are )?expected\b"), ("ETA", "sr", @"\bdolazak\b.{0,40}\bo[čc]ekuje\b"), ("ETA", "en", @"estimated (time of )?arrival"), ("ETA", "en", @"will arrive"), ("ETA", "en", @"arriving"),
            // registar R-L132 (UID 1480 „The train is expected to arrive on 30.11.2026 at around 12:00“, 1473 „SAD-HER 85 is due to arrive at Rajka at 22:45“)
            ("ETA", "en", @"\b(?:expected|due|scheduled|planned) to arrive\b"),
            ("ETA", "sr", @"o[čc]ekivan[io]? vreme (prijema|dolaska|predaje|primopredaje)"), ("ETA", "sr", @"predvi[đd]en[io]? vreme (prijema|dolaska|predaje)"),
            ("ETA", "sr", @"o[čc]ekivan[io]? dolazak"), ("ETA", "sr", @"o[čc]ekuje se (dolazak|da stigne)"), ("ETA", "sr", @"sti[žz]e"), ("ETA", "sr", @"trebalo bi da stigne"),
            ("ETA", "de", @"voraussichtliche? Ankunft"), ("ETA", "de", @"Ankunft voraussichtlich"), ("ETA", "de", @"wird .{0,30}ankommen"),
            ("ETA", "hu", @"v[áa]rhat[óo] [ée]rkez[ée]s"), ("ETA", "hu", @"[ée]rkezik"),
            ("ETA", "ro", @"sosire estimat[ăa]"), ("ETA", "ro", @"ora estimat[ăa] de sosire"), ("ETA", "ro", @"va sosi"),
            ("ETA", "bg", @"очаквано пристигане"), ("ETA", "bg", @"ще пристигне"),
            ("ETA", "tr", @"tahmini var[ıi][şs]"), ("ETA", "tr", @"varacak"),
            ("ETD", "en", @"\bETD\b"), ("ETD", "en", @"expected (time of )?departure"), ("ETD", "en", @"will (depart|leave)"),
            ("ETD", "sr", @"o[čc]ekivan[io]? polazak"), ("ETD", "sr", @"kre[ćc]e"), ("ETD", "sr", @"polazi"),
            ("ETD", "de", @"voraussichtliche? Abfahrt"), ("ETD", "de", @"f[äa]hrt .{0,20}ab"),
            ("ETD", "hu", @"v[áa]rhat[óo] indul[áa]s"), ("ETD", "hu", @"indul\b"),
            ("ETD", "ro", @"plecare estimat[ăa]"), ("ETD", "ro", @"va pleca"),
            ("ETD", "bg", @"очаквано заминаване"), ("ETD", "bg", @"ще тръгне"),
            ("ETD", "tr", @"tahmini kalk[ıi][şs]"), ("ETD", "tr", @"hareket edecek"),
            ("DOLAZAK", "en", @"(has |have )?arrived"), ("DOLAZAK", "en", @"\barrival\b"),
            ("DOLAZAK", "sr", @"\bsti(gao|gla|glo|gli)\b"), ("DOLAZAK", "sr", @"\bzavr[šs]i(o|la|lo|li)\s+vo[žz]nju\b"), ("DOLAZAK", "sr", @"\bdolazak\b"), ("DOLAZAK", "sr", @"prispe(o|la|lo|li)"),
            ("DOLAZAK", "de", @"\bangekommen\b"), ("DOLAZAK", "de", @"\bAnkunft\b"), ("DOLAZAK", "de", @"eingetroffen"),
            ("DOLAZAK", "hu", @"meg[ée]rkezett"), ("DOLAZAK", "hu", @"\b[ée]rkez[ée]s\b"),
            ("DOLAZAK", "ro", @"a sosit"), ("DOLAZAK", "ro", @"\bsosire\b"),
            ("DOLAZAK", "bg", @"пристигна"), ("DOLAZAK", "bg", @"пристигане"),
            ("DOLAZAK", "tr", @"\bgeldi\b"), ("DOLAZAK", "tr", @"var[ıi][şs]\b"), ("DOLAZAK", "tr", @"ula[şs]t[ıi]"),
            ("POLAZAK", "en", @"\bdeparted\b"), ("POLAZAK", "en", @"\bleft\b"), ("POLAZAK", "en", @"\bdeparture\b"), ("POLAZAK", "en", @"dispatched"),
            ("POLAZAK", "sr", @"\bkrenu(o|la|lo|li)\b"), ("POLAZAK", "sr", @"oti[šs]a?(o|la|lo|li)\b"), ("POLAZAK", "sr", @"otpremljen[aio]?\b"), ("POLAZAK", "sr", @"\bpolazak\b"),
            ("POLAZAK", "de", @"abgefahren"), ("POLAZAK", "de", @"\bAbfahrt\b"), ("POLAZAK", "de", @"abgeschickt"),
            ("POLAZAK", "hu", @"elindult"), ("POLAZAK", "hu", @"\bindul[áa]s\b"),
            ("POLAZAK", "ro", @"a plecat"), ("POLAZAK", "ro", @"\bplecare\b"),
            ("POLAZAK", "bg", @"тръгна"), ("POLAZAK", "bg", @"замина"),
            ("POLAZAK", "tr", @"hareket etti"), ("POLAZAK", "tr", @"\bkalk[ıi][şs]\b"), ("POLAZAK", "tr", @"yola [çc][ıi]kt[ıi]"),
            ("KASNJENJE", "en", @"(?<!\bwithout\s|\bno\s|\bany\s)\bdelay(ed)?\b"), ("KASNJENJE", "en", @"(?<!\b(?:informed|notified|told|advised|reported|answered|replied|responded|received|sent)\s+)\blate\b(?!\s+(?:repl(?:y|ay|ies)|response|answer|feedback|notice|notification|information|info)\b)"),
            ("KASNJENJE", "sr", @"ka[šs]njenje"), ("KASNJENJE", "sr", @"\bkasni\b"), ("KASNJENJE", "sr", @"zaka[šs]n(io|ela|elo|eli)"),
            ("KASNJENJE", "de", @"Versp[äa]tung"), ("KASNJENJE", "de", @"versp[äa]tet"),
            ("KASNJENJE", "hu", @"k[ée]s[ée]s"), ("KASNJENJE", "hu", @"k[ée]sik"),
            ("KASNJENJE", "ro", @"[îi]nt[âa]rziere"), ("KASNJENJE", "ro", @"[îi]nt[âa]rzie"),
            ("KASNJENJE", "bg", @"закъснение"), ("KASNJENJE", "bg", @"закъснява"),
            ("KASNJENJE", "tr", @"gecikme"), ("KASNJENJE", "tr", @"gecikti"),
            // v3.6.0 (A12): italijanski, poljski, češki, slovački – samo izrazi koji nisu reči drugih jezika rečnika
            ("ETA", "it", @"\barrivo previsto\b|\bprevisto (?:in )?arrivo\b|\barriver[àa]\b"), ("DOLAZAK", "it", @"\b(?:è|e'|sono) arrivat[oaie]\b"),
            ("POLAZAK", "it", @"\b(?:è|e'|sono) partit[oaie]\b"), ("KASNJENJE", "it", @"\b(?:in )?ritardo\b"),
            ("ETA", "pl", @"\b(?:planowany|przewidywany) przyjazd\b|\bprzyjedzie\b|\bdotrze\b"), ("DOLAZAK", "pl", @"\b(?:przyjecha[łl]|dotar[łl]|przyby[łl])\b"),
            ("POLAZAK", "pl", @"\b(?:odjecha[łl]|wyjecha[łl]|odprawiony)\b"), ("KASNJENJE", "pl", @"\bop[óo][źz]nieni\w*|\bop[óo][źz]nion\w*"),
            ("ETA", "cs", @"\bp[řr]edpokl[áa]dan[ýy] p[řr][íi]jezd\b|\bp[řr]ijede\b|\bdoraz[íi]\b"), ("ETA", "sk", @"\bpredpoklad[aá]n[ýy] pr[íi]chod\b|\bpríde\b"),
            ("DOLAZAK", "cs", @"\bp[řr]ijel\b|\bdorazil\b"), ("DOLAZAK", "sk", @"\bpri[šs]iel\b"),
            // „odjel“ (češki „otišao“) se ne uzima – hrvatski „odjel“ (odeljenje) je u potpisu
            ("POLAZAK", "cs", @"\bvlak odjel\b"), ("POLAZAK", "sk", @"\bodi[šs]iel\b"),
            ("KASNJENJE", "cs", @"\bzpo[žz]d[ěe]n\w*"), ("KASNJENJE", "sk", @"\bme[šs]kani\w*|\bme[šs]k[áa]\b"),
            // registar R-L218 (UID 1717 „383 216 loco is broken down in Kiskunhalas“): kvar lokomotive / voza je kašnjenje (mesto iz rečenice)
            ("KASNJENJE", "en", @"\bbroken[ -]?down\b|\bbreakdown\b"), ("KASNJENJE", "sr", @"\bkvar(?:a|u|om)?\b|\bpokvari(?:o|la|li|lo)\b"),
            ("KASNJENJE", "de", @"\bausgefallen\b|\bLokschaden\b"), ("KASNJENJE", "hu", @"\bmeghib[áa]sod\w*"),
            ("OTKACENA_KOLA", "en", @"(wagon|car)s? .{0,40}(detached|uncoupled|set out|removed from the train)"), ("OTKACENA_KOLA", "en", @"\b(detached|uncoupled)\b"),
            ("OTKACENA_KOLA", "sr", @"otka[čc]en[aio]?\b"), ("OTKACENA_KOLA", "sr", @"isklju[čc]en[aio]? iz (voza|sastava)"), ("OTKACENA_KOLA", "sr", @"izba[čc]en[aio]? iz (voza|sastava)"),
            ("OTKACENA_KOLA", "de", @"ausgesetzt"), ("OTKACENA_KOLA", "de", @"abgeh[äa]ngt"), ("OTKACENA_KOLA", "de", @"ausgereiht"),
            ("OTKACENA_KOLA", "hu", @"kisorozva"), ("OTKACENA_KOLA", "hu", @"lekapcsol"),
            ("OTKACENA_KOLA", "ro", @"deta[șs]at"), ("OTKACENA_KOLA", "ro", @"decuplat"),
            ("OTKACENA_KOLA", "bg", @"откачен"), ("OTKACENA_KOLA", "bg", @"извадени от влака"),
            ("OTKACENA_KOLA", "tr", @"ayr[ıi]ld[ıi]"), ("OTKACENA_KOLA", "tr", @"[çc][ıi]kar[ıi]ld[ıi]"),
            // v3.2.5 (A1, UID 1131 FORTRACK „we can't take over this wagon 33 87 7929 332-7. Please shunt out this wagon from the train.“): kola odbijena /
            // treba ih isključiti iz voza – broj kola (UIC, ispravna kontrolna cifra) ide u Vrednost (KolaIzTeksta)
            ("KOLA_ISKLJUCENA", "en", @"\b(?:can ?not|can't|cannot|won't|will not|unable to|could not|couldn't)\s+(?:take over|accept|receive|take)\b.{0,30}\b(?:wagons?|cars?)\b"),
            ("KOLA_ISKLJUCENA", "en", @"\bshunt(?:ed|ing)? (?:out|off)\b(?!\s+(?:the\s+|whole\s+|complete\s+|entire\s+)*train)"), ("KOLA_ISKLJUCENA", "en", @"\b(?:reject(?:ed)?|refuse[ds]?)\b.{0,30}\b(?:wagons?|cars?)\b"),
            ("KOLA_ISKLJUCENA", "sr", @"\bne (?:možemo|mozemo|može|moze|mogu|primamo|preuzimamo)\b.{0,20}\b(?:preuz|primi|prim)\w*.{0,30}\b(?:kola|vagon\w*)\b"),
            ("KOLA_ISKLJUCENA", "sr", @"\bisklju[čc]i(?:ti|te|mo)\b.{0,30}\b(?:kola|vagon\w*)\b"), ("KOLA_ISKLJUCENA", "sr", @"\bodbijen[aio]?\b.{0,20}\b(?:kola|vagon\w*)\b"),
            ("KOLA_ISKLJUCENA", "de", @"\b(?:nicht|kein\w*)\b.{0,20}\b(?:übernehmen|ubernehmen|annehmen)\b"), ("KOLA_ISKLJUCENA", "de", @"\baussetzen\b"),
            ("KOLA_ISKLJUCENA", "hu", @"\bnem tudjuk [áa]tvenni\b"), ("KOLA_ISKLJUCENA", "hu", @"\bki kell sorozni\b"),
            // v3.3.10 (E2, #146, UID 3120 „Please send wagon number 35804956988-4 to TVB for repairs.“ + priloženi GATX „damage to wagons“): oštećena kola /
            // slanje u radionicu = kola isključena (sa brojem kola); molba je ovde dozvoljena (Radionica)
            ("KOLA_ISKLJUCENA", "en", @"\bsend\b.{0,60}\bto\b.{0,30}\b(?:workshop|repairs?)\b|\bdamaged?\s+(?:to\s+)?(?:the\s+)?wagons?\b"),
            ("KOLA_ISKLJUCENA", "sr", @"\bo[šs]te[ćc]en\w*\s+(?:kola|vagon\w*)\b|\buputiti\b.{0,40}\bradionic\w*|\bisklju[čc]en\w*\s+iz\s+saobra[ćc]aja\b"),
            ("KOLA_ISKLJUCENA", "de", @"\bin die Werkstatt\b|\bbesch[äa]digt\w*\s+Wagen\b"),
            // v3.3.4 (registar R-L130, UID 1475 „HER-SAD 87 train - actually is cancelled, train will be replanned.“): otkaz voza je poseban tip (uz OSTALO_VAZNO
            // iste rečenice); u bazi bez proširenog ograničenja tipa se upisuje kao OSTALO_VAZNO „otkaz voza“ (UpisUBazu.TipZaBazu)
            ("OTKAZ_VOZA", "en", @"\b(?:train|block ?train)\b.{0,40}\bcancel(?:l?ed)\b|\bcancel(?:l?ed|lation of)\b.{0,20}\btrain\b"),
            ("OTKAZ_VOZA", "sr", @"\b(?:voz|vlak)\b.{0,40}\botkazan\b|\botkaz(?:ivanje)? voza\b"), ("OTKAZ_VOZA", "de", @"\bZug\b.{0,40}\b(?:storniert|abgesagt|f[äa]llt aus)\b"),
            ("OTKAZ_VOZA", "hu", @"\bvonat\b.{0,40}\b(?:t[öo]r[öo]lve|t[öo]r[öo]lt[ée]k)\b"),
            // v3.3.4 (registar R-L136, UID 1477 „This train we can accept 30.11.2026. at 02:00.“): planirani prijem voza (KP prima voz) sa vremenom
            ("PRIJEM_PLAN", "en", @"\b(?:we|KP) can (?:accept|receive|take over)\b(?!.{0,30}\b(?:wagons?|cars?)\b)"), ("PRIJEM_PLAN", "en", @"\b(?:will be|can be) (?:accepted|taken over)\b"),
            ("PRIJEM_PLAN", "sr", @"\bmo[žz]emo (?:da )?prim(?:imo|iti)\b.{0,30}\b(?:voz|vlak)\b|\b(?:voz|vlak)\b.{0,30}\bmo[žz]emo (?:da )?prim(?:imo|iti)\b"),
            ("OSTALO_VAZNO", "en", @"\burgent\b"), ("OSTALO_VAZNO", "en", @"\bcancel(l?ed)?\b"), ("OSTALO_VAZNO", "en", @"\bdamaged?\b"),
            ("OSTALO_VAZNO", "sr", @"\bhitno\b"), ("OSTALO_VAZNO", "sr", @"\botkaz(ana|an|ivanje)?\b"), ("OSTALO_VAZNO", "sr", @"\bo[šs]te[ćc]en[aio]?\b"), ("OSTALO_VAZNO", "sr", @"\bstorn"),
            ("OSTALO_VAZNO", "de", @"\bdringend\b"), ("OSTALO_VAZNO", "de", @"\bstorniert\b"), ("OSTALO_VAZNO", "de", @"besch[äa]digt"),
            ("OSTALO_VAZNO", "hu", @"s[üu]rg[őo]s"), ("OSTALO_VAZNO", "hu", @"t[öo]r[öo]lve"), ("OSTALO_VAZNO", "hu", @"s[ée]r[üu]lt"),
            ("OSTALO_VAZNO", "ro", @"\burgent\b"), ("OSTALO_VAZNO", "ro", @"anulat"), ("OSTALO_VAZNO", "ro", @"deteriorat"),
            ("OSTALO_VAZNO", "bg", @"спешно"), ("OSTALO_VAZNO", "bg", @"отменен"),
            ("OSTALO_VAZNO", "tr", @"\bacil\b"), ("OSTALO_VAZNO", "tr", @"iptal"), ("OSTALO_VAZNO", "tr", @"hasarl[ıi]"),
        };

        private static readonly Regex Mrn = new Regex(@"(?<![A-Z0-9])(\d{2}[A-Z]{2}[A-Z0-9]{12}[0-9A-Z]{2})(?![A-Z0-9])", RegexOptions.Compiled);
        // v3.0 (odluka 18.11.): „4,5 vagona“ / „3-4 wagons“ je raspon ili razlomak – broj kola nije siguran (vrednost kao tekst, niska pouzdanost)
        // v3.2 (tačka 14): broj ispred kog je broj i razmak („4992 120-7 kocsi“) je deo broja kola, ne broj kola
        private static readonly Regex BrojKola = new Regex(@"(?i)(?<![\d,.\-–])(?<!\d\s)(\d{1,3}(?:\s*[,.]\s*\d{1,2}|\s*[-–]\s*\d{1,3})?)\s*(?:x\s*)?(?:wagons?|kola\b|vagon[aie]?\b|vagoane|vagonlar?|Wagen\b|kocsi\b|kocsik|вагона?|wgs?\.?)(?!\w)", RegexOptions.Compiled);
        // v3.0 (odluka 18.11.): oznaka voza („HER-SAD 81“, „SAD-HER 79“, „LDC8“) – njen broj nikad nije kašnjenje
        private static readonly Regex OznakaVozaSaBrojem = new Regex(@"\b[A-Z]{2,6}[-_ ][A-Z]{2,6}\s*\d{1,4}\b|\b[A-Z]{2,6}\d{1,4}\b", RegexOptions.Compiled);
        // v3.0 (odluka 18.11.): ugrađene slike („[cid:image001.png@01DC…]“, „image002.jpg“, „[image: logo.png]“) se izbacuju pre analize
        private static readonly Regex Slike = new Regex(@"(?i)\[\s*(?:cid|image)\s*:[^\]]*\]|\bcid:\S+|\[image\d*\]|\b[\w\-.]{1,60}\.(?:png|jpe?g|gif|bmp|tiff?)(?:@[\w.]+)?\b", RegexOptions.Compiled);
        // v3.0 (odluka 18.11.): disclaimer iz potpisa (poverljivost, pogrešan primalac) nije OSTALO_VAZNO – rečenica se ne analizira
        private static readonly Regex Disclaimer = new Regex(@"(?i)\b(confidential|intended (solely )?for|intended recipient|disclaimer|if you (have )?received this|privileged|do not (copy|disclose|distribute)|"
            + @"c[íi]mzett|bizalmas|amennyiben ezt a lev[ée]l|t[öo]r[öo]lje|vertraulich|Empf[äa]nger|irrt[üu]mlich|poverljiv|namenjen[ao]? isklju[čc]ivo|ovla[šs][ćc]en[io]? primal|confiden[țt]ial|destinatar)", RegexOptions.Compiled);
        // v3.0 (odluka korisnika 18.11.): ID najave samo iz oblika „ID nnnn“ – „Aviso: 46836/15“ je broj avize/voza, ne ID najave
        private static readonly Regex IdNajave = new Regex(@"(?<![\p{L}\d])ID\s*[:#.]?\s*(\d{3,5})(?![\d/])", RegexOptions.Compiled);
        // v3.2.5 (A3, UID 1139 „… of train: 27.11.2026.“ → „27“; ranije „26“, „06“, „05“): broj voza samo uz oznaku (Train no./nr., Zug Nr., voz br., vlak,
        // najava) ili kao prepoznat obrazac oznake (264E, 26G605, HER-SAD86, 26VISU005, SBGT26_SRB04, 006BARNIS26); nikad broj iza kog sledi datum ili vreme.
        // Reč bez oznake („Zug 49689“, „voz 45660“) daje broj voza samo kada broj ima 3–6 cifara i nije godina.
        private static readonly Regex BrojVozaNatpis = new Regex(@"(?i)(?<![\p{L}])(?:(?:train|voz|Zug|tren|vonat|влак)\s*(?:no|nr|br|broj|number|nummer|n°|nº|#|č|sz)\.?|vlak(?:\s*(?:br|broj|č)\.?)?|najav[aeu](?:\s+voza)?(?:\s*(?:br|broj)\.?)?)\s*[:.]?\s*(?<v>[A-Z0-9][A-Z0-9\-/]{0,14}[A-Z0-9]|\d)(?![\p{L}\d])", RegexOptions.Compiled);
        private static readonly Regex BrojVozaAvize = new Regex(@"(?i)(?<![\d.,])(?<v>\d{5}\s?\d{3})(?=\s+(?:(?:empty|loaded|full|block)\s+)?train\b)", RegexOptions.Compiled);
        private static readonly Regex BrojVozaRec = new Regex(@"(?i)(?<![\p{L}])(?:train|voz|Zug|tren|vonat|влак)\s+(?<v>\d{3,6}[A-Z]?)(?![\p{L}\d])", RegexOptions.Compiled);
        private static readonly Regex ObrazacOznakeVoza = new Regex(@"(?<![\p{L}\d])(?<v>[A-Z]{2,6}\d{1,4}[_\-][A-Z0-9]{2,10}|\d{2}[A-Z]{3,6}\d{3}|\d{3}[A-Z]{3,6}\d{2}|\d{2}[A-Z]\d{3}|\d{3}[A-GIJN-SU-Z]|[A-Z]{3}-[A-Z]{3}\s?\d{1,3})(?![\p{L}\d])", RegexOptions.Compiled);

        /// <summary>v3.2.5 (A3): brojevi voza iz rečenice – (vrednost, izraz, pouzdanost); bez datuma i vremena („27“ iz „27.11.2026.“).</summary>
        internal static List<(string v, string izraz, int p)> BrojeviVoza(string rec)
        {
            var l = new List<(string v, string izraz, int p)>();
            bool DatumIliVreme(Match m) => Regex.IsMatch(rec.Substring(m.Groups["v"].Index + m.Groups["v"].Length), @"^\s?[./:,]\s?\d") || Regex.IsMatch(m.Groups["v"].Value, @"^(19|20)\d{2}$");
            void Dodaj(string v, string izraz, int p) { v = v.Trim('-', '/', '_'); if (Regex.IsMatch(v, @"\d") && !l.Any(x => x.v == v)) l.Add((v, izraz, p)); }
            foreach (Match m in BrojVozaNatpis.Matches(rec)) if (!DatumIliVreme(m)) Dodaj(m.Groups["v"].Value, rec.Substring(m.Index, m.Groups["v"].Index - m.Index).Trim(' ', ':', '.'), 85);
            foreach (Match m in BrojVozaRec.Matches(rec)) if (!DatumIliVreme(m)) Dodaj(m.Groups["v"].Value, rec.Substring(m.Index, m.Groups["v"].Index - m.Index).Trim(), 80);
            foreach (Match m in ObrazacOznakeVoza.Matches(rec)) if (!DatumIliVreme(m)) Dodaj(Regex.Replace(m.Groups["v"].Value, @"\s+", ""), "oznaka voza", 75);
            // v3.3.11 (X6, UID 3315 / 3317 DB aviso „56535 010 empty train Slatina-Stamora Moravita“): broj voza 5 + 3 cifre ispred „(empty|loaded) train“
            foreach (Match m in BrojVozaAvize.Matches(rec)) Dodaj(Regex.Replace(m.Groups["v"].Value, @"\s+", ""), "broj voza (aviza)", 75);
            return l;
        }

        /// <summary>v3.2.5 (A1): brojevi kola (UIC, 12 cifara sa ispravnom kontrolnom cifrom) iz teksta, u obliku teretnice („33877929332-7“).</summary>
        internal static List<string> KolaIzTeksta(string t)
        {
            var l = new List<string>();
            foreach (Match m in Regex.Matches(t ?? "", @"(?<![\d+/])(?:\d[ \-]?){11}\d(?!\d)"))
                if (Baza.BrojKolaUic.KontrolnaIspravna(m.Value) && Baza.BrojKolaUic.ZaTeretnicu(m.Value) is string k && !l.Contains(k)) l.Add(k);
            return l;
        }

        /// <summary>v3.2.7 (B3): očekivano / procenjeno vreme – ETA/ETD, nikad DOLAZAK/POLAZAK.</summary>
        private static readonly Regex Ocekivano = new Regex(@"(?i)\b(?:expected|estimated|planned|v[áa]rhat[óo]\w*|predvi[đd]en\w*|o[čc]ekivan\w*|o[čc]ekuje\w*|voraussichtlich\w*|estimat[ăa]|очаквано|tahmini)\b", RegexOptions.Compiled);

        /// <summary>
        /// v3.3.6 (D2, UID 2004 „ETA Subotica 03.12. 23:00. After arrival we can take over …“): dolazak kao uslov ili u budućem vremenu („after/upon arrival“,
        /// „will arrive“, „posle/po dolasku“, „kad stigne“, „nach Ankunft“, „érkezés után“, „după sosire“) nikad nije DOLAZAK.
        /// </summary>
        internal static readonly Regex BuduciDolazak = new Regex(@"(?i)\b(?:after|upon|on|before|until|till|prior to)\s+(?:the\s+)?(?:its\s+|their\s+)?arrival\b|\b(?:will|shall|should|would|is going to|are going to)\s+(?:be\s+)?arriv\w*|\bwill have arrived\b"
            + @"|\b(?:posle|nakon|po|pre|do|prije|poslije)\s+(?:njegovog\s+|njihovog\s+)?(?:dolaska|prispe[ćc]a|dolasku)\b|\bkad(?:a)?\s+(?:voz\s+|vlak\s+)?stign?e\b|\bsti[ćc]i\s+[ćc]e\b|\b[ćc]e\s+sti[ćc]i\b"
            + @"|\bnach\s+(?:der\s+)?Ankunft\b|\bvor\s+(?:der\s+)?Ankunft\b|\bwird\s+\w*\s*(?:ankommen|eintreffen)\b|\b[ée]rkez[ée]s\s+ut[áa]n\b|\bmeg\s*fog\s+[ée]rkezni\b|\bdup[ăa]\s+sosire\b|\bva\s+sosi\b|\bvar[ıi][şs]tan sonra\b", RegexOptions.Compiled);

        /// <summary>v3.2.7 (B4): spreman za polazak (nije krenuo).</summary>
        private static readonly Regex SpremanZaPolazak = new Regex(@"(?i)\bready (?:for|to) (?:departure|depart|leave|go)\b|\bspreman\w* za (?:polazak|otpremu|odlazak)\b|\babfahrbereit\b|\bindul[áa]sra k[ée]sz\b", RegexOptions.Compiled);

        /// <summary>v3.3.10 (E4, #147, UID 3117 „Vlak drugog operatera koji je stigao u Tovarnik …“): rečenica o tuđem vozu nije događaj našeg posla.</summary>
        /// <summary>v3.3.13 (D8, UID 3516 „Our loco is in Stamora Moravita and wait for your arrival …“, UID 3530 „The locomotive PSP will arrive in Vrsac
        /// around 10:00“): rečenica čiji je subjekat lokomotiva govori o lokomotivi (tuđa vuča, dolazak po voz), ne o vozu – nije ETA/ETD/DOLAZAK/POLAZAK.</summary>
        internal static readonly Regex LokomotivaSubjekat = new Regex(@"^\W*(?:(?i:our|the|their|your|a|naša|nasa|unsere?|die)\s+)?(?:\p{Lu}{2,6}\s+)?(?i:loco(?:motive)?s?|lokomotiv\w*|Lok|mozdony\w*|locomotiv[ae]?)\b(?!\s*(?:no|nr|br|number|broj)\b)", RegexOptions.Compiled);

        internal static readonly Regex TudjiVoz = new Regex(@"(?i)\b(?:vlak|voz)\w*\s+(?:drugog|drugih|drugi|drugoga)\s+operater\w*|\b(?:other|another)\s+operator'?s?\s+train\b|\btrain\s+of\s+(?:an)?other\s+operator\b|\b(?:anderer|fremder)\s+Zug\b|\bZug\s+eines\s+anderen\b", RegexOptions.Compiled);

        /// <summary>v3.3.10 (E2): rečenica o oštećenju / radionici – molba („please send … to the workshop“) je ovde vest, ne pitanje.</summary>
        private static readonly Regex RadionicaRec = new Regex(@"(?i)\b(?:workshop|repairs?|radionic\w*|Werkstatt|TVB|damage\w*|o[šs]te[ćc]en\w*|besch[äa]digt\w*)\b", RegexOptions.Compiled);

        /// <summary>v3.3.10 (E5, UID 3123 „can you please confirm take over in Subotica, 13.12 at 02:00 AM“): predložena predaja – ETA koja traži potvrdu.</summary>
        private static readonly Regex PredlozenaPredaja = new Regex(@"(?i)\bconfirm\s+(?:the\s+)?take\s?-?over\b|\bconfirm\s+(?:the\s+)?hand\s?-?over\b|\bpotvrdi\w*\s+(?:preuzimanje|primopredaj\w*|prijem)\b|\bbest[äa]tig\w*\b.{0,30}\b[ÜU]bernahme\b", RegexOptions.Compiled);
        internal const string OpisPredlozenePredaje = "predložena predaja – traži potvrdu";
        internal const string BezSata = "bez sata";

        /// <summary>v3.3.10 (B6, UID 3114 „56535 010 empty train … is in Piatra Olt“): trenutna pozicija voza („is in X“, „je u X“, „se află în X“).</summary>
        private static readonly Regex PozicijaVoza = new Regex(@"\b(?i:train|vlak|voz|Zug|wagons?|tren(?:ul)?)\b[^.?!\r\n]{0,80}?\b(?i:(?:is|are)\s+(?:now\s+|currently\s+|still\s+)?(?:in|at)|je\s+(?:trenutno\s+|sada\s+|jo[šs]\s+)?u|se\s+afl[ăa]\s+[îi]n|befindet\s+sich\s+in)\s+(?<m>\p{Lu}[\p{L}\-]+(?:\s+\p{Lu}[\p{L}\-]+)?)", RegexOptions.Compiled);

        /// <summary>
        /// v3.3.10 (B6, „ETA Vrsac: 12.12.2026 night“): ETA/ETD sa jednim datumom (ne raspon „19/20.11.“) i delom dana bez sata → „12.12.2026 noć“ (bez
        /// izmišljenog sata); null kada nije takav ili je datum pre dana maila.
        /// </summary>
        internal static string DatumIDeoDana(string rec, DateTimeOffset datumMaila)
        {
            var t = rec ?? "";
            // v3.3.11 (X3, #153, UID 3322 „ETD Stamora M : 14.12.2026/evening“): datum iza kog je „/deo dana“ je datum (raspon „19/20.11.“ nije); deo dana na više jezika
            var dat = Regex.Matches(t, @"(?<![\d/.])(\d{1,2})\.(\d{1,2})\.(\d{4})?(?!\d)(?!/\d)").Cast<Match>().ToList();
            if (dat.Count != 1) return null;
            var deo = DeoDanaRx.Matches(t).Cast<Match>().ToList();
            if (deo.Count != 1) return null;
            int d = int.Parse(dat[0].Groups[1].Value), m = int.Parse(dat[0].Groups[2].Value);
            var g = dat[0].Groups[3].Success ? int.Parse(dat[0].Groups[3].Value) : (datumMaila == DateTimeOffset.MinValue ? DateTime.Today.Year : datumMaila.Year);
            if (d < 1 || d > 31 || m < 1 || m > 12 || d > DateTime.DaysInMonth(g, m)) return null;
            var datum = new DateTime(g, m, d);
            if (datumMaila != DateTimeOffset.MinValue && datum < datumMaila.Date) return null;
            var naziv = deo[0].Groups["noc"].Success ? "noć" : deo[0].Groups["vece"].Success ? "veče" : deo[0].Groups["pop"].Success ? "popodne" : "jutro";
            return datum.ToString("dd.MM.yyyy", System.Globalization.CultureInfo.InvariantCulture) + " " + naziv;
        }

        /// <summary>v3.3.11 (#153): deo dana bez sata – en, sr, de, hu, ro, it, bg, ru, uk, sk, cs, pl, tr („evening“, „uveče“, „abends“, „este“, „seara“, „sera“, „вечером“, „akşam“…).
        /// code-review: dvoznačne reči (rum. „este“ = je, it. „sera“, pol. „jutro“ = sutra, „rano“/„früh“ = rano) važe samo odmah iza datuma ili „/“ („14.12.2026/este“).</summary>
        internal static readonly Regex DeoDanaRx = new Regex(@"(?i)(?<![\p{L}])(?:"
            + @"(?<noc>night|no[ćc]\w*|noc[iu]|nachts|[ée]jjel|noaptea|notte|нощта|ночью|вночі|v\s+noci|w\s+nocy|gece)"
            + @"|(?<vece>evening|uve[čc]e|ve[čc]e|ve[čc]er|abends|seara|вечерта|вечером|увечері|wieczorem|ak[şs]am|(?<=[/\d.][ \t]?)(?:este|sera))"
            + @"|(?<pop>afternoon|popodne|nachmittags|d[ée]lut[áa]n|dup[ăa]-?amiaza|pomeriggio|следобед|днём|днем|вдень|odpoledne|po\s+po[łl]udniu|[öo][ğg]leden\s+sonra)"
            + @"|(?<jut>morning|ujutr[ou]|morgens|vormittags|reggel|diminea[țt]a|mattina|сутринта|утром|вранці|dopoledne|sabah|(?<=[/\d.][ \t]?)(?:jutro|fr[üu]h|r[áa]no)))(?![\p{L}])", RegexOptions.Compiled);

        /// <summary>
        /// v3.3.11 (X3, #153, UID 3322 „ETD Vrsac : 13.12.2026 ;“): ETA/ETD sa tačno jednim datumom, bez sata i bez dela dana → „13.12.2026“ (datum bez sata);
        /// null kada je datum pre dana maila ili rečenica ima deo dana.
        /// </summary>
        internal static string DatumBezSata(string rec, DateTimeOffset datumMaila)
        {
            var t = rec ?? "";
            var dat = Regex.Matches(t, @"(?<![\d/.])(\d{1,2})\.(\d{1,2})\.(\d{4})?(?!\d)(?!/\d)").Cast<Match>().ToList();
            if (dat.Count != 1 || DeoDanaRx.IsMatch(t)) return null;
            int d = int.Parse(dat[0].Groups[1].Value), m = int.Parse(dat[0].Groups[2].Value);
            var g = dat[0].Groups[3].Success ? int.Parse(dat[0].Groups[3].Value) : (datumMaila == DateTimeOffset.MinValue ? DateTime.Today.Year : datumMaila.Year);
            if (d < 1 || d > 31 || m < 1 || m > 12 || d > DateTime.DaysInMonth(g, m)) return null;
            var datum = new DateTime(g, m, d);
            if (datumMaila != DateTimeOffset.MinValue && datum < datumMaila.Date) return null;
            return datum.ToString("dd.MM.yyyy", System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// v3.3.11 (X4, UID 3313 „… detached along the route of a previous HERSAD mid November“): rečenica o ranijem vozu / ranijem mesecu je istorija –
        /// nije događaj (najviše OSTALO_VAZNO).
        /// </summary>
        internal static bool IstorijskaRecenica(string rec, DateTimeOffset datumMaila)
        {
            var t = rec ?? "";
            if (StarDatumURecenici(t, datumMaila)) return true;
            if (Regex.IsMatch(t, @"(?i)\b(?:previous|prior|earlier|last)\s+(?:train|HER-?SAD|SAD-?HER|shipment|run|rotation|transport|block\s?train)\b|\bprethodn\w*\s+(?:voz|vlak)\w*|\bvorherigen?\s+Zug\b")) return true;
            if (datumMaila == DateTimeOffset.MinValue) return false;
            var mm = Regex.Match(t, @"(?i)\b(?:mid|early|late|end of|beginning of|start of|sredinom|po[čc]etkom|krajem|Mitte|Anfang|Ende)[\s-]+(?<m>jan\w*|feb\w*|mar\w*|apr\w*|ma[yij]\w*|jun\w*|jul\w*|aug\w*|avg\w*|sep\w*|o[ck]t\w*|nov\w*|de[cz]\w*)\b");
            if (!mm.Success) return false;
            var kl = mm.Groups["m"].Value.ToLowerInvariant();
            string[] p = { "jan", "feb", "mar", "apr", "ma", "jun", "jul", "a", "sep", "o", "nov", "de" };
            int mesec = 0;
            for (int i = 0; i < p.Length; i++) if (kl.StartsWith(p[i]) && !(p[i] == "ma" && kl.StartsWith("mar")) && !(p[i] == "a" && kl.StartsWith("apr"))) { mesec = i + 1; break; }
            return mesec > 0 && mesec != datumMaila.Month;
        }

        /// <summary>v3.3.10 (E6, #147, UID 3124 „29 vg završilo vožnju 27.11. u 12:20 kao voz 45660“ u tabeli od 11.12.): rečenica sa datumom više od 2 dana
        /// pre maila je istorija – nije izvor broja voza.</summary>
        internal static bool StarDatumURecenici(string rec, DateTimeOffset datumMaila)
        {
            if (datumMaila == DateTimeOffset.MinValue) return false;
            foreach (Match k in Regex.Matches(rec ?? "", @"(?<![\d/.])(\d{1,2})\.(\d{1,2})\.(\d{4})?(?![\d/])"))
            {
                int d = int.Parse(k.Groups[1].Value), m = int.Parse(k.Groups[2].Value);
                if (d < 1 || d > 31 || m < 1 || m > 12) continue;
                var g = k.Groups[3].Success ? int.Parse(k.Groups[3].Value) : (m > datumMaila.Month + 1 ? datumMaila.Year - 1 : datumMaila.Year);
                if (d > DateTime.DaysInMonth(g, m)) continue;
                if (new DateTime(g, m, d) < datumMaila.Date.AddDays(-2)) return true;
            }
            return false;
        }

        /// <summary>v3.2.7 (B5): rečenica je adresa, telefon ili e-pošta (potpis) – nije izvor broja voza.</summary>
        internal static bool AdresaIliTelefon(string rec) =>
            Regex.IsMatch(rec ?? "", @"(?i)\+\s?\d{2,3}[\s\d()/\-]{6,}|\b(?:tel|phone|mob|mobile|fax|gsm|m|t|f|e)\s*[.:]\s*[+\d(]|[\w.\-]+@[\w\-]+\.\w|\b\d{3}\s\d{2}\s+\p{Lu}\p{Ll}{2,}");

        /// <summary>v3.2.7 (B2): deo rečenice oko položaja <paramref name="i"/> – granice su zarez, tačka-zarez i veznici „and / but / however / a / ali“.</summary>
        internal static string DeoRecenice(string rec, int i)
        {
            var granice = Regex.Matches(rec ?? "", @"\s*[,;]\s*(?:(?:and|but|however|while|a|ali|i|und|aber|és|de)\b)?|\s+(?:and|but|however|whereas|ali|und|aber)\s+|\s+/\s+", RegexOptions.IgnoreCase).Cast<Match>().ToList();
            var od = granice.Where(g => g.Index + g.Length <= i).Select(g => g.Index + g.Length).DefaultIfEmpty(0).Max();
            var @do = granice.Where(g => g.Index > i).Select(g => g.Index).DefaultIfEmpty(rec.Length).Min();
            return rec.Substring(od, Math.Max(0, @do - od));
        }

        /// <summary>v3.3.5 (nacrt t. 11): vremenski događaj čije je vreme više od 10 dana pre maila – istorija, ne beleži se.</summary>
        internal static bool StarDogadjaj(Dogadjaj d, DateTimeOffset datumMaila) =>
            (d.Tip == "ETA" || d.Tip == "ETD" || d.Tip == "DOLAZAK" || d.Tip == "POLAZAK") && d.Vreme.HasValue && datumMaila > DateTimeOffset.MinValue
            && d.Vreme.Value < datumMaila.AddDays(-10);

        /// <summary>v3.2.5 (A4, UID 1144 „please send us an ETA Subotica.“): pitanje ili molba za podatak nije događaj (ETA, ETD, dolazak, polazak).</summary>
        /// <summary>v3.3.14 (D5, R-L466): rečenica koja počinje sa ETA/ETD, ima sat i završava se upitnikom, a bez upitnika nije molba – izjava sa nesigurnošću.</summary>
        internal static bool UpitnikIzjave(string rec)
        {
            var t = (rec ?? "").Trim();
            if (!t.EndsWith("?", StringComparison.Ordinal) || !Regex.IsMatch(t, @"(?i)^\s*ET[AD]\b")) return false;
            var bez = t.TrimEnd('?', ' ', '\t') + ".";
            return Regex.IsMatch(bez, @"\b\d{1,2}[:.]\d{2}\b") && !PitanjeIliMolba(bez) && !Regex.IsMatch(bez, @"(?i)\b(?:when|what|kada|wann|mikor|c[âa]nd)\b");
        }

        /// <summary>v3.3.14 (D5): mesto dolaska iz rečenice („… your arrival with loaded train from Zvornik Novi in Vrsac“), null ako ga nema.</summary>
        internal static string MestoDolaska(string rec)
        {
            var m = Regex.Match(rec ?? "", @"(?i:\b(?:arrival|arrive|dolazak|dolaska|Ankunft|[ée]rkez\w*)\b)[^.?!]{0,80}?\b(?i:in|at|to|u|na|nach)\s+(?<m>\p{Lu}[\p{L}\-]+)");
            if (!m.Success || Regex.IsMatch(m.Groups["m"].Value, @"^(?:The|We|I|KP|ETA|ETD)$")) return null;
            var x = m.Groups["m"].Value;
            return NaziviMesta.TryGetValue(x, out var n) ? n : x;
        }

        internal static bool PitanjeIliMolba(string rec)
        {
            var t = (rec ?? "").Trim();
            if (t.EndsWith("?", StringComparison.Ordinal)) return true;
            // registar R-L219 (UID 1727 „we kindly ask you to arrive as early as possible to catch the departure window in Romania, otherwise …“): molba i uslov
            if (Regex.IsMatch(t, @"(?i)\b(?:(?:we\s+)?(?:kindly\s+|would\s+)?ask\s+(?:you|that)\b|as\s+(?:early|soon)\s+as\s+possible\b|otherwise\b|kind\s+reminder\b)")) return true;
            // v3.2.7 (B1, UID 1422 „Zamolio bih za informaciju ETA Subotica“, 1430 „Molim vas za ETA Dimitrovgrad čim budete znali“, 1431 „We'll send an update
            // later … when we can hand it over“): molba na srpskom/hrvatskom, mađarskom i nemačkom i najava da će podatak tek stići
            if (Regex.IsMatch(t, @"(?i)\b(?:molim(?:o)?(?:\s+vas)?\s+za|(?:za)?moli(?:o|la|li)\s+bi(?:h|smo)?|javite|javi(?:te)?\s+nam|mo[žz]ete\s+li|mo[žz]e\s+li|da\s+li\s+(?:znate|mo[žz]ete|imate|je\s+poznato)|k[ée]r(?:em|j[üu]k)\b.{0,40}\bET[AD]|bitte\s+um|bitten\s+um|please\s+(?:send|advise|let|inform|confirm|provide)|kindly\s+(?:send|advise|inform)|(?:we|i)(?:'ll|\s+will)\s+(?:send|inform|let\s+you\s+know|update|advise)|send\s+(?:you\s+)?an\s+update)\b")) return true;
            return Regex.IsMatch(t, @"(?i)\b(?:please|pls|kindly|could you|can you|would you|molim\w*|bitte|k[ée]rj[üu]k|k[ée]rem|v[ăa] rug[ăa]m|l[üu]tfen)\b.{0,60}\b(?:send|give|provide|inform|share|let us know|advise|confirm|tell|dostav\w*|javi\w*|po[šs]alj\w*|potvrdi\w*|mitteil\w*|senden|schicken|geben|best[äa]tig\w*|k[üu]ld\w*|adj(?:a|on|ák))\b");
        }

        // v3.2.5 (A2, UID 1139 „RE: Status najave_ex Prahovo 4“): KP obrazac „Status najave“ – polja „srpski / engleski: vrednost“
        private static readonly (string polje, Regex r)[] PoljaKpObrasca =
        {
            ("ID_NAJAVE", new Regex(@"(?im)^[ \t]*Najava\s+broj\s*/\s*Train designation[^:\r\n]*:[ \t]*(?<v>[^\r\n]*)")),
            ("IZ", new Regex(@"(?im)^[ \t]*IZ\s*/\s*Departure station[^:\r\n]*:[ \t]*(?<v>[^\r\n]*)")),
            ("DO", new Regex(@"(?im)^[ \t]*DO\s*/\s*Arrival station[^:\r\n]*:[ \t]*(?<v>[^\r\n]*)")),
            ("STATUS", new Regex(@"(?im)^[ \t]*Status\s*/\s*Status of train[^:\r\n]*:[ \t]*(?<v>[^\r\n]*)")),
            ("POZICIJA", new Regex(@"(?im)^[ \t]*Trenutna stanica\s*/\s*Current position[^:\r\n]*:[ \t]*(?<v>[^\r\n]*)")),
            ("BROJ_KOLA", new Regex(@"(?im)^[ \t]*Broj kola\s*/\s*Number of wagons[^:\r\n]*:[ \t]*(?<v>[^\r\n]*)")),
            ("ETA", new Regex(@"(?im)^[ \t]*(?:Predvi[đd]eno primanje|ETA)\s*/\s*Estimated time of (?:arrival|hand ?over)[^:\r\n]*:[ \t]*(?<v>[^\r\n]*)")),
            // v3.2.5 (krug G3, 16.11. „RE: Status najave_Prahovo 4“): stvarno primanje voza = DOLAZAK (stvarno vreme)
            ("STVARNO", new Regex(@"(?im)^[ \t]*Stvarno primanje\s*/\s*Actual time[^:\r\n]*:[ \t]*(?<v>[^\r\n]*)")),
            ("ZADATAK", new Regex(@"(?im)^[ \t]*Zadatak[^/\r\n]*/\s*Additional information[^:\r\n]*:[ \t]*(?<v>[^\r\n]*)")),
        };

        /// <summary>
        /// v3.2.5 (A2): KP obrazac „Status najave“ (bar 3 polja) čita se po poljima: ID najave, broj kola, predviđeno primanje (ETA), trenutna stanica
        /// (POZICIJA). „IZ / DO“ je relacija voza (u Vrednost pozicije), ne POLAZAK/DOLAZAK; iz predviđenog vremena se ne pravi DOLAZAK. Vraća događaje
        /// i tekst bez redova obrasca (ostatak se čita kao i do sada); null kada tekst nije obrazac.
        /// </summary>
        internal static (List<Dogadjaj> dog, string ostatak)? KpObrazac(string tekst, DateTimeOffset datumMaila, Func<string, int?> stanica)
        {
            var nadjeno = PoljaKpObrasca.Select(x => (x.polje, m: x.r.Match(tekst ?? ""))).Where(x => x.m.Success).ToList();
            if (nadjeno.Count < 3) return null;
            string V(string p) => nadjeno.Where(x => x.polje == p).Select(x => x.m.Groups["v"].Value.Trim()).FirstOrDefault() ?? "";
            string R(string p) => nadjeno.Where(x => x.polje == p).Select(x => Regex.Replace(x.m.Value, @"\s+", " ").Trim()).FirstOrDefault() ?? "";
            int? Id(string m) { if (m.Length == 0 || stanica == null) return null; try { return stanica(m); } catch { return null; } }
            var rez = new List<Dogadjaj>();
            if (Regex.Match(V("ID_NAJAVE"), @"^\D{0,3}(\d{3,8})\b") is Match mi && mi.Success)
                rez.Add(new Dogadjaj { Tip = "ID_NAJAVE", Vrednost = mi.Groups[1].Value, Jezik = "sr", Izraz = "Najava broj (KP obrazac)", Recenica = R("ID_NAJAVE"), Pouzdanost = 95 });
            if (Regex.Match(V("BROJ_KOLA"), @"^(\d{1,3})\b(?![.,]\d)") is Match mk && mk.Success && int.Parse(mk.Groups[1].Value) is int n && n > 0 && n <= 120)
                rez.Add(new Dogadjaj { Tip = "BROJ_KOLA", Vrednost = n.ToString(), Jezik = "sr", Izraz = "Broj kola (KP obrazac)", Recenica = R("BROJ_KOLA"), Pouzdanost = 95 });
            if (V("ETA").Length > 0)
            {
                var (vr, vt) = Vreme(V("ETA"), datumMaila, "CET");
                if (vt.Length > 0)
                    rez.Add(new Dogadjaj { Tip = "ETA", Vreme = vr, VremeTekst = vt, VremenskaZona = "CET", Jezik = "sr", Izraz = "Predviđeno primanje (KP obrazac)", Recenica = R("ETA"), Pouzdanost = 90 });
            }
            if (V("STVARNO").Length > 0)
            {
                var (vrS, vtS) = Vreme(V("STVARNO"), datumMaila, "CET");
                if (vtS.Length > 0)
                    rez.Add(new Dogadjaj { Tip = "DOLAZAK", Vreme = vrS, VremeTekst = vtS, VremenskaZona = "CET", Jezik = "sr", Izraz = "Stvarno primanje (KP obrazac)", Recenica = R("STVARNO"), Pouzdanost = 90 });
            }
            var poz = V("POZICIJA");
            if (poz.Length > 0 && Regex.IsMatch(poz, @"\p{L}{2,}"))
            {
                var mesto = NaziviMesta.TryGetValue(poz, out var x) ? x : poz;
                var relacija = V("IZ").Length > 0 || V("DO").Length > 0 ? "relacija " + V("IZ") + " → " + V("DO") : "";
                rez.Add(new Dogadjaj { Tip = "POZICIJA", MestoTekst = PodaciPosla0(mesto), MestoID = Id(mesto), Vrednost = relacija.Trim(), Jezik = "sr", Izraz = "Trenutna stanica (KP obrazac)", Recenica = R("POZICIJA"), Pouzdanost = 90 });
            }
            var ostatak = tekst;
            foreach (var (_, m) in nadjeno) ostatak = ostatak.Replace(m.Value, "");
            return (rez, ostatak);
        }

        private static string PodaciPosla0(string s) => (s ?? "").Length <= 200 ? s ?? "" : s.Substring(0, 200);

        /// <summary>
        /// v3.2.5 (A7, UID 1124 „Reminder: De-activation Request for ( priprema@kprevoz.co.rs )“, support@webmail.com, dugme „Cancel Request Now“): mail koji
        /// nije saobraćajni – bar dva znaka (nalog/lozinka; deaktivacija/potvrda naloga; dugme ili link za potvrdu), a nijedne reči o vozu, kolima, stanici ni
        /// dokumentu. Vraća znake (razlog) ili null. Agent nikad ne otvara linkove iz maila – ovo se odlučuje samo po tekstu.
        /// </summary>
        internal static string SumnjivMail(string naslov, string telo) => SumnjivMail(naslov, telo, null);

        /// <summary>
        /// v3.2.6 (C, UID 1269 „Reminder: Please Confirm to Continue®“, From support@kprevoz.co.rs, Return-Path admin@mobile-jiuyouapp.com): lažni pošiljalac iz
        /// našeg domena (<paramref name="lazniReturnPath"/> = tuđi Return-Path) je sam po sebi znak – uz još jedan znak mail je sumnjiv i kada pominje voz/kola;
        /// sam, bez ijedne reči o saobraćaju, takođe.
        /// </summary>
        internal static string SumnjivMail(string naslov, string telo, string lazniReturnPath) => SumnjivMail(naslov, telo, lazniReturnPath, null);

        /// <summary>
        /// v3.3.6 (C, UID 1976 „[ Kprevoz ]: Email address confirmation for priprema@kprevoz.co.rs“ i 2005 „Re: Fwd: Shipping Advice … Kindly find attached“
        /// bez priloga): znaci iz zaglavlja i strukture maila (<see cref="ZnaciPoruke"/>) – naša adresa/domen u naslovu tuđeg pošiljaoca, „attached“ bez
        /// pravog priloga, „Re:/Fwd:“ bez veze ka prethodnoj poruci od spoljnog pošiljaoca.
        /// </summary>
        internal static string SumnjivMail(string naslov, string telo, string lazniReturnPath, IList<string> dodatniZnaci)
        {
            var t = (naslov ?? "") + "\n" + (telo ?? "");
            var znaci = new List<string>();
            var lazan = !string.IsNullOrEmpty(lazniReturnPath);
            if (lazan) znaci.Add("lažni pošiljalac iz našeg domena (Return-Path " + lazniReturnPath + ")");
            if (dodatniZnaci != null) znaci.AddRange(dodatniZnaci);
            if (Regex.IsMatch(t, @"(?i)\b(?:account|accounts|nalog\w*|konto|fi[óo]k\w*|password|lozink\w*|passwort|jelsz[óo]\w*|credentials?|mailbox|webmail|e-?mail account)\b")) znaci.Add("nalog/lozinka");
            if (Regex.IsMatch(t, @"(?i)\b(?:de-?activat\w*|deaktiv\w*|terminat\w* (?:of )?your (?:account|mailbox)|suspend\w* (?:your )?(?:account|mailbox)|verify your (?:account|email|identity|mailbox)|confirm your (?:account|email|identity|password)|re-?validat\w*|password (?:expir\w*|reset)|expir\w* password|unusual sign-?in|mailbox (?:is )?full|storage (?:is )?full|upgrade your mailbox|quota)\b")) znaci.Add("deaktivacija/potvrda naloga");
            // v3.3.6 (C, UID 1976 „Email address confirmation“ / „Confirm Your Email Here“): potvrda e-mail adrese (višejezično), kada nije već znak naloga
            else if (Regex.IsMatch(t, @"(?i)\b(?:(?:confirm|verify|validate|potvrdi\w*|best[äa]tig\w*)\s+(?:your\s+|vašu\s+|svoju\s+|ihre\s+)?(?:e-?mail|adres\w*)|(?:e-?mail|email address)\s+(?:address\s+)?(?:confirmation|verification|validation|potvrd\w*|best[äa]tigung))\b"))
                znaci.Add("potvrda e-mail adrese");
            if (Regex.IsMatch(t, @"(?i)\b(?:click here|click below|cancel request|(?:use )?(?:the )?(?:below )?button|button below|klikni\w*|verify now|confirm now|log ?in now|sign ?in now|keep (?:my )?(?:account|password|mailbox))\b")) znaci.Add("dugme/link za potvrdu");
            if (znaci.Count < (lazan ? 1 : 2)) return null;
            if (lazan && znaci.Count >= 2) return string.Join(", ", znaci);
            var saobracaj = Regex.IsMatch(t, @"(?i)\b(?:voz|vozovi|voza|train|trains|zug|vonat|vlak|wagon\w*|vagon\w*|kola|kocsi\w*|wagen|stanic\w*|station|bahnhof|[áa]llom[áa]s|CIM|CUV|tovarn\w*|teretnic\w*|consignment|frachtbrief|spisak|najav\w*|aviso|ETA|ETD|NHM|RID|prevoz robe|utovar|istovar)\b");
            return saobracaj ? null : string.Join(", ", znaci);
        }

        /// <summary>
        /// v3.3.6 (C): znaci phishing-a iz zaglavlja i strukture maila spoljnog pošiljaoca (interni pošiljalac – nijedan): naša adresa u naslovu
        /// („… for priprema@kprevoz.co.rs“), „attached / u prilogu / im Anhang“ bez pravog priloga (samo slika u telu), „Re:/Fwd:“ bez In-Reply-To i References.
        /// </summary>
        internal static List<string> ZnaciPoruke(string naslov, string telo, string od, bool imaInReplyTo, int pravihPriloga, Func<string, bool> jeInterni)
        {
            var z = new List<string>();
            if (string.IsNullOrEmpty(od) || (jeInterni?.Invoke(od) ?? false)) return z;
            naslov = naslov ?? "";
            foreach (Match a in Regex.Matches(naslov, @"[\w.+\-]+@[\w\-]+(?:\.[\w\-]+)+"))
                if (jeInterni?.Invoke(a.Value) ?? false) { z.Add("naša adresa u naslovu spoljnog pošiljaoca (" + a.Value + ")"); break; }
            if (pravihPriloga == 0 && Regex.IsMatch(naslov + "\n" + (telo ?? ""), @"(?i)\b(?:find attached|attached (?:is|are|please|file|document)|see attached|please find (?:the )?attach\w*|kindly find|u prilogu|im anhang|anbei|mellékelten|csatol\w*|în atașament|in allegato)\b"))
                z.Add("najavljen prilog, a mail nema prilog");
            if (!imaInReplyTo && Regex.IsMatch(naslov, @"(?i)^\s*(?:re|fw|fwd|aw|wg|odg|vs|sv)\s*:"))
                z.Add("„Re:/Fwd:“ bez veze sa prethodnom porukom");
            return z;
        }

        /// <summary>
        /// v3.3.13 (D3 / Z5, UID 3518): znaci phishing-a iz zaglavlja – ime pošiljaoca bez ijedne reči iz adrese (ime „Barbara Brkić“, adresa varga.zoltan1@faferi.hu),
        /// prazno To/Cc (samo BCC), zahtev za ponudu (RFQ / „zahtjev za ponudu“ / „request for quotation“) sa prilogom .xls/.xlsm/.html/.htm/.shtml/.svg.
        /// </summary>
        internal static List<string> ZnaciZaglavljaPhishing(string ime, string adresa, int primalaca, string naslov, IEnumerable<string> prilozi)
        {
            var z = new List<string>();
            string N(string x) => Saobracaj.Common.Text.TekstUtil.Kljuc(x ?? "");
            var reciImena = Regex.Matches(N(ime), @"[a-z]{3,}").Cast<Match>().Select(x => x.Value).Where(x => x != "info" && x != "office").ToList();
            var adr = N(adresa);
            if (reciImena.Count >= 2 && !reciImena.Any(r => adr.Contains(r) || adr.Contains(r.Substring(0, Math.Min(4, r.Length))))) z.Add("ime pošiljaoca („" + ime + "“) ne odgovara adresi " + adresa);
            if (primalaca == 0) z.Add("prazno To/Cc (samo skriveni primaoci)");
            var p = (prilozi ?? Enumerable.Empty<string>()).Where(x => !string.IsNullOrEmpty(x)).ToList();
            if (Regex.IsMatch(naslov ?? "", @"(?i)\bRFQ\w*|zahtj?ev\w* za ponud\w*|request for (?:quotation|quote|offer)|anfrage|aj[áa]nlatk[ée]r") && p.Any(x => Regex.IsMatch(x, @"(?i)\.(xls|xlsm|html?|shtml|svg)$")))
                z.Add("zahtev za ponudu sa prilogom " + string.Join(", ", p.Where(x => Regex.IsMatch(x, @"(?i)\.(xls|xlsm|html?|shtml|svg)$"))));
            return z;
        }

        /// <summary>v3.2.6 (C): adresa iz zaglavlja Return-Path (envelope pošiljalac) – prvo zaglavlje; prazno kada ga nema (poslate poruke, lokalni fajl).</summary>
        internal static string ReturnPath(MimeKit.MimeMessage m)
        {
            var h = m?.Headers?[MimeKit.HeaderId.ReturnPath] ?? "";
            var x = Regex.Match(h, @"<([^<>\s]*)>");
            var a = (x.Success ? x.Groups[1].Value : h).Trim();
            return a.Contains("@") ? a : "";
        }

        /// <summary>v3.2.6 (C): poznate sistemske adrese našeg domena (obaveštenja servera) – izuzetak važi i bez Return-Path-a.</summary>
        internal static readonly string[] SistemskeAdrese = { "cpanel", "mailer-daemon", "postmaster" };

        /// <summary>
        /// v3.2.6 (C): izuzetak „pošiljalac iz našeg domena nije phishing“ – samo kada je i Return-Path iz našeg domena, ili za poznatu sistemsku adresu
        /// (cpanel@) bez Return-Path-a. Lažni pošiljalac (From naš domen, Return-Path tuđi) nikad nije izuzet. Vraća (izuzet, tuđi Return-Path ili null).
        /// </summary>
        internal static (bool izuzet, string lazniReturnPath) SopstveniDomen(string from, string returnPath, Func<string, bool> jeInterni)
        {
            if (string.IsNullOrEmpty(from) || !jeInterni(from)) return (false, null);
            if (!string.IsNullOrEmpty(returnPath)) return jeInterni(returnPath) ? (true, null) : (false, returnPath);
            var lokal = from.Substring(0, Math.Max(0, from.IndexOf('@'))).ToLowerInvariant();
            return (SistemskeAdrese.Contains(lokal), null);
        }

        /// <summary>
        /// Registar R-L219 (UID 1727 ferestrail: citat ispod „Da: … / Inviato: …“ dao POLAZAK i KAŠNJENJE): citat prethodne poruke sa zaglavljem na drugim
        /// jezicima (it, de, fr, sr, hu, nl, sv/da/no, es) se odseca pre čitanja događaja.
        /// </summary>
        /// <summary>
        /// v3.4.0 (A10, N21 – UID 3855 dpworld „DISCLAIMER: This email and any files transmitted … The sender shall not be liable …“ → OSTALO_VAZNO 65, R-L514):
        /// početak pravne napomene / disclaimer bloka potpisa (više jezika). Blok počinje oznakom („DISCLAIMER:“, „CONFIDENTIALITY NOTICE:“) ili rečenicom
        /// „Ova poruka / This e-mail / Diese E-Mail …“ koja u istom pasusu govori o poverljivosti ili primaocu.
        /// Code-review 3.4.0: obične reči kao naslov reda („Avvertenza:“, „Nyilatkozat:“) nisu oznaka napomene – inače bi odsekle događaje ispod.
        /// </summary>
        private static readonly Regex PravnaNapomena = new Regex(
            @"(?im)^[ \t>*_]*(?:legal\s+)?(?:disclaimer|confidentiality(?:\s+notice)?|confidential(?:ity)?\s+(?:notice|note|warning)|haftungsausschluss|vertraulichkeitshinweis|izjava\s+o\s+odricanju(?:\s+odgovornosti)?|odricanje\s+od\s+odgovornosti|napomena\s+o\s+poverljivosti|jogi\s+nyilatkozat|aviz\s+de\s+confiden[tț]ialitate|avviso\s+di\s+riservatezza)\b[ \t*_]*[:\-–]"
            + @"|(?:^|(?<=[.!?]\s))(?:This|The\s+information\s+(?:contained\s+)?in\s+this|Diese|Die\s+in\s+dieser|Ova|Ovaj|Ez\s+az?|Acest|Aceast[aă]|Questo|Questa|Tato|Táto|Ta|Niniejsza)\s+(?:e-?mail(?:-?nachricht)?|message|communication|transmission|nachricht|poruka|e-?po[šs]ta|elektronska\s+poruka|mejl|üzenet|levél|mesaj(?:ul)?|messaggio|zpráva|správa|wiadomo[śs][ćc])\b"
            + @"(?:(?!\n[ \t]*\n)[\s\S]){0,250}?\b(?:confidential|privileged|intended\s+(?:solely\s+|only\s+)?(?:for|recipient)|addressee|vertraulich\w*|Empf[äa]nger|Adressat|poverljiv\w*|povjerljiv\w*|namenjen\w*\s+isklju[čc]ivo|namijenjen\w*\s+isklju[čc]ivo|bizalmas|c[íi]mzett|confiden[țt]ial\w*|destinatar\w*|riservat\w*|destinatari\w*|d[ůu]v[ěe]rn\w*|d[ôo]vern\w*|poufn\w*)"
            + @"|^[ \t]*All\s+business\s+is\s+conducted\s+subject\s+to\b", RegexOptions.Compiled);

        /// <summary>
        /// v3.4.0 (A6/N22): zaglavlje citirane poruke – „From:/Von:/Od:/De:/Da:/Feladó: …“ (i jedan red ispod – prelomljena adresa), pa „Sent:/Gesendet:/
        /// Poslato:/Date: …“. Za razliku od <see cref="BezCitata"/> uključuje i engleski „From:“ (BezCitata se ne menja – čitanje događaja ostaje isto).
        /// </summary>
        internal static readonly Regex ZaglavljeCitata = new Regex(
            @"(?im)^[ \t>]*\*?(?:From|Da|De|Von|Od|Feladó|Felado|Från|Fra|Van|Mittente|Expéditeur|Expediteur|Remitente|Šalje|Salje)\*?[ \t]*:[^\n]*\n(?:[^\n]*\n)?[ \t>]*\*?(?:Inviato|Gesendet|Envoyé|Envoye|Poslano|Poslato|Elküldve|Elkuldve|Skickat|Sendt|Verzonden|Enviado|Data|Datum|Dátum|Sent|Date)\*?[ \t]*:",
            RegexOptions.Compiled);

        /// <summary>v3.4.0 (A10, N21): tekst bez pravne napomene / disclaimer bloka (od početka bloka do kraja). Čista funkcija.</summary>
        internal static string BezPravneNapomene(string t)
        {
            t = t ?? "";
            var m = PravnaNapomena.Match(t);
            return m.Success ? t.Substring(0, m.Index).TrimEnd() + (m.Index > 0 ? "\n" : "") : t;
        }

        internal static string BezCitata(string telo)
        {
            var t = telo ?? "";
            var m = Regex.Match(t, @"(?im)^[ \t>]*\*?(?:Da|De|Von|Od|Feladó|Felado|Från|Fra|Van|Mittente|Expéditeur|Expediteur|Remitente)\*?\s*:[^\n]*\r?\n(?:[^\n]*\r?\n)?[ \t>]*\*?(?:Inviato|Gesendet|Envoyé|Envoye|Poslano|Poslato|Elküldve|Elkuldve|Skickat|Sendt|Verzonden|Enviado|Data|Datum|Dátum|Sent|Date)\*?\s*:");
            return m.Success ? t.Substring(0, m.Index) : t;
        }

        /// <summary>
        /// Događaji iz novog dela poruke (naslov + telo bez citata i potpisa). <paramref name="domen"/> – domen pošiljaoca (vremenska zona
        /// kada nije izričito navedena); <paramref name="stanica"/> – opciono: naziv mesta → ID stanice iz šifarnika.
        /// </summary>
        public static List<Dogadjaj> Izvuci(string naslov, string telo, DateTimeOffset datumMaila, string domen = "", Func<string, int?> stanica = null)
        {
            // v3.4.0 (A10, N21): pravna napomena potpisa se odseca pre čitanja događaja (OSTALO_VAZNO nikad iz disclaimera)
            var nov = Slike.Replace(Obrada.TekstPosiljaoca(naslov ?? "", BezPravneNapomene(BezCitata(telo))), " ");
            var rez = new List<Dogadjaj>();
            // v3.2.5 (A2): KP obrazac „Status najave“ – polja se čitaju po polju, a redovi obrasca se ne čitaju kao rečenice (IZ/DO nije POLAZAK/DOLAZAK)
            if (KpObrazac(nov, datumMaila, stanica) is var kpo && kpo.HasValue) { rez.AddRange(kpo.Value.dog); nov = kpo.Value.ostatak; }
            var jezikMaila = Jezik(nov, domen);
            // v3.2.7 (B4, UID 1392 „Arrival schedule in Constanta“): naslov maila sam po sebi ne daje DOLAZAK ni POLAZAK
            var naslovCist = Regex.Replace(Regex.Replace(naslov ?? "", @"^\s*((re|fw|fwd|aw|wg|tr|odg|sv)\s*:\s*)+", "", RegexOptions.IgnoreCase), @"\s+", " ").Trim();
            var prethodna = "";
            foreach (var rec in Recenice(nov))
            {
                var prethodnaRec = prethodna; prethodna = rec;
                if (Disclaimer.IsMatch(rec)) continue;
                // v3.3.10 (E4, #147): tuđi voz („vlak drugog operatera“, „other operator's train“) nije događaj našeg posla
                if (TudjiVoz.IsMatch(rec)) continue;
                var pitanje = PitanjeIliMolba(rec);
                // v3.3.14 (D5, N8 – UID 3836 „ETA remain 16.12.2026 08:00 ?“): izjava sa ETA i satom koja se završava upitnikom nije pitanje za podatak –
                // upitnik samo smanjuje pouzdanost (R-L466)
                var upitnik = pitanje && UpitnikIzjave(rec);
                if (upitnik) pitanje = false;
                var lokomotiva = LokomotivaSubjekat.IsMatch(rec);
                var izNaslova = naslovCist.Length > 0 && naslovCist.IndexOf(Regex.Replace(rec, @"\s+", " ").Trim(), StringComparison.OrdinalIgnoreCase) >= 0;
                // v3.2.7 (B3, UID 1388 „The expected arrival time … at Subotica“): očekivani dolazak/polazak je ETA/ETD, nikad DOLAZAK/POLAZAK
                var ocekivano = Ocekivano.IsMatch(rec);
                // v3.2.7 (B4, UID 1393 „the train is ready for departure at Kelebia; however …“): spreman za polazak nije POLAZAK
                var spreman = SpremanZaPolazak.IsMatch(rec);
                // kratka rečenica („MRN 26RS…“, „ETA Subotica 18/morning“) – jezik celog novog dela poruke
                var jezik = Regex.Matches(rec, @"\p{L}{3,}").Count < 4 ? jezikMaila : Jezik(rec, domen);
                var zona = Zona(rec, domen, jezik);
                var (vreme, vremeTekst) = Vreme(rec, datumMaila, zona);
                var mesto = Mesto(rec);
                int? mestoId = null;
                if (mesto.Length > 0 && stanica != null) try { mestoId = stanica(mesto); } catch { }
                var nadjeni = new HashSet<string>();
                foreach (var (tip, jez, izraz) in Recnik)
                {
                    if (nadjeni.Contains(tip)) continue;
                    var m = Regex.Match(rec, izraz, RegexOptions.IgnoreCase);
                    if (!m.Success) continue;
                    // v3.3.11 (X4): rečenica o ranijem vozu / mesecu – samo OSTALO_VAZNO (i otkaz), ne događaj voza
                    if (tip != "OSTALO_VAZNO" && tip != "OTKAZ_VOZA" && IstorijskaRecenica(rec, datumMaila)) continue;
                    // vremenski tipovi bez vremena ili mesta su slabi (pouzdanost niža); „ETA/ETD“ bez vremena se ipak beleži
                    // v3.3.4 (registar R-L136): planirani prijem nosi vreme kao ETA
                    var vremenski = tip == "ETA" || tip == "ETD" || tip == "DOLAZAK" || tip == "POLAZAK" || tip == "PRIJEM_PLAN";
                    if (vremenski && vremeTekst.Length == 0 && mesto.Length == 0 && tip != "ETA" && tip != "ETD") continue;
                    // v3.2.5 (A4): pitanje ili molba („please send us an ETA Subotica“, „When will be shunt out?“) nije vremenski događaj
                    if (vremenski && pitanje) continue;
                    // v3.3.13 (D8): lokomotiva kao subjekat – nije vremenski događaj voza (dolazak tuđe lokomotive se beleži kao OSTALO_VAZNO, ispod)
                    if (vremenski && lokomotiva) continue;
                    // registar R-L219: ni kašnjenje iz molbe/uslova („… otherwise the start of the loading will be delayed“) nije događaj
                    if (tip == "KASNJENJE" && pitanje) continue;
                    if ((tip == "DOLAZAK" || tip == "POLAZAK") && (ocekivano || izNaslova)) continue;
                    if (tip == "POLAZAK" && spreman) continue;
                    // v3.3.6 (D2): dolazak kao uslov / u budućem vremenu nije DOLAZAK (ETA iz iste rečenice ostaje)
                    if (tip == "DOLAZAK" && BuduciDolazak.IsMatch(rec)) continue;
                    // v3.3.6 (K5b, UID 2095/2099/2100 „urgent“ u naslovu): OSTALO_VAZNO samo iz naslova, bez vremena i mesta, nije događaj
                    if (tip == "OSTALO_VAZNO" && izNaslova && vremeTekst.Length == 0 && mesto.Length == 0) continue;
                    // v3.2.6 (D, UID 1281 „Can they shunting out the train at 12:00?“): isključenje kola samo iz rečenice sa brojem kola (UIC, ispravna kontrolna
                    // cifra) koja nije pitanje
                    // v3.3.10 (E2): molba za slanje kola u radionicu / oštećena kola je vest (nije pitanje za podatak)
                    if (tip == "KOLA_ISKLJUCENA" && ((pitanje && !RadionicaRec.IsMatch(rec)) || rec.Contains("?") || KolaIzTeksta(rec).Count == 0)) continue;
                    // v3.2.5 (A1): predaja voza („hand over … at Subotica … at around 10 pm“) je ETA samo uz vreme ili mesto
                    if (tip == "ETA" && !Regex.IsMatch(m.Value, @"(?i)\bETA\b|arriv|Ankunft|[ée]rkez|dolaz|sti[žz]|sosi|varı|varacak|пристиг|przyjazd|przyjedzie|dotrze|p[řr][íi]jezd|p[řr]ijede|pr[íi]chod|príde|doraz") && vremeTekst.Length == 0 && mesto.Length == 0) continue;
                    nadjeni.Add(tip);
                    // v3.2.7 (B2, UID 1400 „drivers will be changed at approximately 05:00, and the ETA at Vrsac is around 07:00“): vreme ETA/ETD iz dela rečenice
                    // u kome je izraz (deo između zareza / „and“ / „however“…), kada taj deo ima svoje vreme
                    var (vremeD, vremeTekstD) = (vreme, vremeTekst);
                    var (mestoD, mestoIdD) = (mesto, mestoId);
                    if (tip == "ETA" || tip == "ETD")
                    {
                        var deo = DeoRecenice(rec, m.Index);
                        // v3.3.13 (D8): deo bez sata ne preuzima vreme rečenice koja ima sat („… Szabadka 2026.11.20.-án / 10:00“ – „ / “ deli datum i sat)
                        if (deo.Length < rec.Length && Vreme(deo, datumMaila, zona) is var vd && vd.Item2.Length > 0 && (ImaSat(vd.Item2) || !ImaSat(vremeTekst))) (vremeD, vremeTekstD) = vd;
                        // v3.3.13 (D8, UID 3519 „ETD Herne 14.12. 15:00 / ETA Decin 15.12. 05:00“): mesto iz istog dela rečenice – ETA ne preuzima mesto ETD-a
                        if (deo.Length < rec.Length && Mesto(deo) is var md && md.Length > 0 && md != mesto)
                        {
                            mestoD = md; mestoIdD = null;
                            if (stanica != null) try { mestoIdD = stanica(md); } catch { }
                        }
                        // v3.3.14 (D5, UID 3836 „… wait for your arrival with loaded train from Zvornik Novi in Vrsac. ETA remain 16.12.2026 08:00 ?“): ETA bez
                        // mesta preuzima mesto dolaska iz prethodne rečenice („arrival … in Vrsac“)
                        if (mestoD.Length == 0 && MestoDolaska(prethodnaRec) is string mpr)
                        {
                            mestoD = mpr; mestoIdD = null;
                            if (stanica != null) try { mestoIdD = stanica(mpr); } catch { }
                        }
                    }
                    rez.Add(new Dogadjaj
                    {
                        Tip = tip, Jezik = jezik, Izraz = m.Value.Trim(), Recenica = Skrati(rec, 500), MestoTekst = mestoD, MestoID = mestoIdD,
                        Vreme = vremenski ? vremeD : null, VremeTekst = vremenski || tip == "KASNJENJE" ? vremeTekstD : "", VremenskaZona = vremenski && vremeTekstD.Length > 0 ? zona : "",
                        // v3.3.4 (registar R-L130/R-L136): opis novih tipova u vrednosti (u bazi bez proširenog ograničenja tipa idu kao OSTALO_VAZNO)
                        Vrednost = tip == "KASNJENJE" ? Kasnjenje(rec) : tip == "OTKAZ_VOZA" ? OpisOtkaza : tip == "PRIJEM_PLAN" ? OpisPrijema : "",
                        Pouzdanost = Math.Max(0, Pouzdanost(tip, jez == jezik, vremeTekst.Length > 0, mestoD.Length > 0) - (upitnik ? 15 : 0)),
                    });
                }
                // v3.3.10 (E4, UID 3115 „Vlak je spreman za polazak od 20:40h iz Tovarnika.“): spreman za polazak = OSTALO_VAZNO (status), nije POLAZAK
                if (spreman && !pitanje && !rez.Any(x => x.Tip == "OSTALO_VAZNO" && x.Recenica == Skrati(rec, 500)))
                    rez.Add(new Dogadjaj { Tip = "OSTALO_VAZNO", Vrednost = "spreman za polazak" + (vremeTekst.Length > 0 ? " od " + vremeTekst : "") + (mesto.Length > 0 ? " (" + mesto + ")" : ""),
                        Jezik = jezik, Izraz = SpremanZaPolazak.Match(rec).Value, Recenica = Skrati(rec, 500), MestoTekst = mesto, MestoID = mestoId, VremeTekst = vremeTekst, Pouzdanost = 70 });
                // v3.3.13 (D8, UID 3530): dolazak lokomotive sa vremenom je vest (OSTALO_VAZNO), ne ETA voza; „naša lokomotiva čeka“ bez vremena nije događaj
                if (lokomotiva && !pitanje && vremeTekst.Length > 0 && Regex.IsMatch(rec, @"(?i)\b(?:arriv\w*|dolaz\w*|sti[žz]\w*|ankomm\w*|kommt|sosi\w*|[ée]rkez\w*)\b")
                    && !rez.Any(x => x.Tip == "OSTALO_VAZNO" && x.Recenica == Skrati(rec, 500)))
                    rez.Add(new Dogadjaj { Tip = "OSTALO_VAZNO", Vrednost = "dolazak lokomotive" + (mesto.Length > 0 ? " u " + mesto : "") + " " + vremeTekst + " (nije ETA voza)",
                        Jezik = jezik, Izraz = LokomotivaSubjekat.Match(rec).Value.Trim(), Recenica = Skrati(rec, 500), MestoTekst = mesto, MestoID = mestoId, VremeTekst = vremeTekst, Pouzdanost = 60 });
                // v3.3.10 (E5, UID 3123): „can you please confirm take over in Subotica, 13.12 at 02:00 AM“ – predložena predaja (ETA, pouzdanost 50, traži
                // potvrdu; ne menja polje ETA posla – UpisUBazu.EtaMenjaPosao), i kada je rečenica molba
                if (PredlozenaPredaja.IsMatch(rec) && vremeTekst.Length > 0 && !rez.Any(x => x.Tip == "ETA" && x.Recenica == Skrati(rec, 500)))
                    rez.Add(new Dogadjaj { Tip = "ETA", Vrednost = OpisPredlozenePredaje, Jezik = jezik, Izraz = PredlozenaPredaja.Match(rec).Value, Recenica = Skrati(rec, 500),
                        MestoTekst = mesto, MestoID = mestoId, Vreme = vreme, VremeTekst = vremeTekst, VremenskaZona = zona, Pouzdanost = 50 });
                // v3.3.10 (B6, UID 3114/3116 „… empty train … is in Piatra Olt / Craiova“): pozicija voza (strana stanica nije ETA – #145)
                if (!pitanje && !lokomotiva && PozicijaVoza.Match(rec) is var pz && pz.Success && !rez.Any(x => x.Tip == "POZICIJA" && x.Recenica == Skrati(rec, 500)))
                {
                    var mp = pz.Groups["m"].Value.Trim();
                    int? mpId = null;
                    if (stanica != null) try { mpId = stanica(mp); } catch { }
                    rez.Add(new Dogadjaj { Tip = "POZICIJA", Vrednost = mp, Jezik = jezik, Izraz = pz.Value, Recenica = Skrati(rec, 500), MestoTekst = mp, MestoID = mpId, Pouzdanost = 70 });
                }
                foreach (Match m in BrojKola.Matches(rec))
                {
                    var izrazKola = Regex.Replace(m.Value, @"[\d,.\-–]+\s*", "").Trim();
                    // v3.2 (provera 24.11., tačka 14): broj kola je uvek ceo broj – „4,5 vagona“ (izmena utovara), „3-4 wagons“ i delovi broja kola
                    // („93 85 4992 120-7 kocsi“) se ne upisuju kao BROJ_KOLA (rečenica ostaje u istoriji maila)
                    if (Regex.IsMatch(m.Groups[1].Value, @"[,.\-–]")) continue;
                    if (int.TryParse(m.Groups[1].Value, out var n) && n > 0 && n <= 120)
                    { rez.Add(new Dogadjaj { Tip = "BROJ_KOLA", Vrednost = n.ToString(), Jezik = jezik, Izraz = izrazKola, Recenica = Skrati(rec, 500), MestoTekst = mesto, MestoID = mestoId, Pouzdanost = 80 }); break; }
                }
                foreach (Match m in IdNajave.Matches(rec))
                    rez.Add(new Dogadjaj { Tip = "ID_NAJAVE", Vrednost = m.Groups[1].Value, Jezik = jezik, Izraz = Regex.Replace(m.Value, @"\d+", "").Trim(' ', ':', '.', '#'), Recenica = Skrati(rec, 500), Pouzdanost = 85 });
                foreach (var a in BrojeviAvize(rec))
                    if (!rez.Any(x => x.Tip == "BROJ_AVIZE" && x.Vrednost == a))
                        rez.Add(new Dogadjaj { Tip = "BROJ_AVIZE", Vrednost = a, Jezik = jezik, Izraz = "Aviso", Recenica = Skrati(rec, 500), Pouzdanost = 90 });
                // v3.2.7 (B5, UID 1422 potpis „M: +421 918 500 357 / E: krizov@…“ → „357E“): broj voza se ne uzima iz adrese, telefona ni e-pošte
                // registar R-L131 (UID 1473 „Could you please let me know the number of the locomotive on the HER-SAD 87 train?“): broj voza iz pitanja/molbe se ne upisuje
                // v3.3.10 (E6, #147): ni iz istorijskog reda (datum > 2 dana pre maila: „završilo vožnju 27.11. … kao voz 45660“ u mailu od 11.12.)
                foreach (var (v, izraz, p) in AdresaIliTelefon(rec) || pitanje || StarDatumURecenici(rec, datumMaila) ? new List<(string, string, int)>() : BrojeviVoza(rec))
                    if (!rez.Any(x => x.Tip == "BROJ_VOZA" && x.Vrednost == v))
                        rez.Add(new Dogadjaj { Tip = "BROJ_VOZA", Vrednost = v, Jezik = jezik, Izraz = izraz, Recenica = Skrati(rec, 500), Pouzdanost = p });
                foreach (Match m in Mrn.Matches(rec.ToUpperInvariant()))
                    if (Regex.IsMatch(m.Value, @"\d{2}[A-Z]{2}") && Regex.Matches(m.Value, @"\d").Count >= 4)
                        rez.Add(new Dogadjaj { Tip = "MRN", Vrednost = m.Value, Jezik = jezik, Izraz = "MRN", Recenica = Skrati(rec, 500), Pouzdanost = 90 });
            }
            // v3.2.5 (A1): KOLA_ISKLJUCENA – jedan događaj po broju kola iz rečenice
            // v3.2.6 (D): samo iz rečenice sa brojem kola – nema više broja „iz celog maila“ ni događaja bez vrednosti
            var iskljucena = rez.Where(x => x.Tip == "KOLA_ISKLJUCENA").ToList();
            if (iskljucena.Count > 0)
            {
                rez.RemoveAll(x => x.Tip == "KOLA_ISKLJUCENA");
                var poKolima = new List<Dogadjaj>();
                foreach (var d in iskljucena)
                    foreach (var k in KolaIzTeksta(d.Recenica))
                        if (!poKolima.Any(x => x.Vrednost == k)) { d.Pouzdanost = Math.Max(d.Pouzdanost, 85); poKolima.Add(Kopija(d, k)); }
                rez.AddRange(poKolima);
            }
            // registar R-L129 (UID 1448 „we detached one wagon number is 35 56 4993 178-9“): otkačena kola nose broj kola (UIC, ispravna kontrolna cifra) iz
            // rečenice – jedan događaj po broju kola; bez broja događaj ostaje kao i do sada. Broj u zapisu broja kola („35 56 4993 178-9“) sa neispravnom
            // kontrolnom cifrom se ipak beleži (pouzdanost najviše 60) – kola su u rečenici izričito navedena
            List<string> OtkacenaKola(string rec)
            {
                var l = KolaIzTeksta(rec);
                if (l.Count > 0) return l;
                return Regex.Matches(rec ?? "", @"(?<![\d+/])\d{2} ?\d{2} ?\d{4} ?\d{3}[ \-]?\d(?!\d)").Cast<Match>()
                    .Select(m => Regex.Replace(m.Value, @"\D", "")).Select(c => c.Substring(0, 11) + "-" + c.Substring(11)).Distinct().ToList();
            }
            foreach (var d in rez.Where(x => x.Tip == "OTKACENA_KOLA" && string.IsNullOrEmpty(x.Vrednost) && OtkacenaKola(x.Recenica).Count > 0).ToList())
            {
                var i0 = rez.IndexOf(d);
                rez.RemoveAt(i0);
                var ispravna = KolaIzTeksta(d.Recenica).Count > 0;
                rez.InsertRange(i0, OtkacenaKola(d.Recenica).Select(k => { var x = Kopija(d, k); if (!ispravna) x.Pouzdanost = Math.Min(x.Pouzdanost, 60); return x; }));
            }
            // registar R-L135 (UID 1485 „The train driver … has gone on sick leave. We will revise the plan …“): neizvestan / otkazan polazak nije POLAZAK ni ETA
            // (v3.3.0 I), ali se vest ne gubi – jedan OSTALO_VAZNO po mailu, kada ta rečenica već nema OSTALO_VAZNO / KASNJENJE
            var neizvesni = rez.Where(d => (d.Tip == "POLAZAK" || d.Tip == "ETA" || d.Tip == "ETD") && Neizvesno.IsMatch(d.Recenica ?? "")).ToList();
            if (neizvesni.Count > 0 && !rez.Any(x => (x.Tip == "OSTALO_VAZNO" || x.Tip == "KASNJENJE") && neizvesni.Any(n => n.Recenica == x.Recenica)))
            {
                var n0 = neizvesni[0];
                rez.Add(new Dogadjaj { Tip = "OSTALO_VAZNO", Vrednost = "neizvestan polazak / plan", Recenica = n0.Recenica, Jezik = n0.Jezik, Izraz = Neizvesno.Match(n0.Recenica ?? "").Value,
                    MestoTekst = n0.MestoTekst, MestoID = n0.MestoID, Pouzdanost = 70 });
            }
            // v3.3.0 (I): vremenski događaji bez sata nisu događaj (ETA/ETD; DOLAZAK/POLAZAK samo sa „danas/today“), neizvestan ili otkazan polazak
            // („train driver … sick leave … revise the plan“) nije POLAZAK ni ETA, a ETA u prošlosti (pre vremena maila) se ne upisuje
            // v3.3.10 (B6, „ETA Vrsac: 12.12.2026 night“): ETA/ETD sa jednim datumom i delom dana bez sata ostaje kao datum + deo dana (bez vremena, pouzdanost
            // ≤ 50 – ne menja polje ETA posla)
            foreach (var d in rez.Where(x => (x.Tip == "ETA" || x.Tip == "ETD") && string.IsNullOrEmpty(x.Vrednost) && !ImaSat(x.VremeTekst) && !Neizvesno.IsMatch(x.Recenica ?? "")))
                if (DatumIDeoDana(d.Recenica, datumMaila) is string dd)
                { d.Vreme = null; d.Vrednost = dd + " – " + BezSata; d.Pouzdanost = Math.Min(d.Pouzdanost, 50); }
                // v3.3.11 (X3, #153): datum bez sata za stanicu iz šifarnika (naša stanica) ostaje događaj – bez sata, pouzdanost ≤ 50 (ne menja posao)
                else if (d.MestoID.HasValue && DatumBezSata(d.Recenica, datumMaila) is string db)
                { d.Vreme = null; d.Vrednost = db + " – " + BezSata; d.Pouzdanost = Math.Min(d.Pouzdanost, 50); }
            rez.RemoveAll(d => BezVremenaIliNeizvesno(d, datumMaila));
            // v3.3.5 (nacrt t. 11, UID 1848 „Arrived Alesd 17:10 / 17.11.2026“ u mailu od 2.12.): stari događaj (više od 10 dana pre maila) se ne beleži
            rez.RemoveAll(d => StarDogadjaj(d, datumMaila));
            // v3.3.4 (registar R-L130): OSTALO_VAZNO iste rečenice kao OTKAZ_VOZA nosi isti opis – u bazi (oba kao OSTALO_VAZNO „otkaz voza“) je jedan red
            foreach (var o in rez.Where(x => x.Tip == "OSTALO_VAZNO" && string.IsNullOrEmpty(x.Vrednost) && rez.Any(y => y.Tip == "OTKAZ_VOZA" && y.Recenica == x.Recenica)))
                o.Vrednost = OpisOtkaza;
            // isti tip + ista vrednost + isto vreme iz više rečenica → jednom (prvi)
            var spojeni = SpojiIsteVesti(rez.GroupBy(d => d.Tip + "|" + d.Vrednost + "|" + d.VremeTekst + "|" + d.MestoTekst).Select(g => g.First()).ToList());
            // v3.3.6 (D3, UID 1981 „naša lokomotiva je stigla u Tovarnik“): DOLAZAK u prošlom vremenu bez vremena u rečenici → vreme maila
            foreach (var d in spojeni) DolazakUVremeMaila(d, datumMaila);
            OznaciBrojVozaIzPitanja(spojeni, naslovCist, nov, telo);
            return spojeni;
        }

        /// <summary>
        /// v3.4.0 (A10, N22 – UID 3855 „CIM za SAD-HER 93“ / „Moze li CIM za danasnji SAD-HER 93?“, 3856 „Re: …“ + „Dodajem koleginicu“, R-L516): BROJ_VOZA
        /// iz naslova je pitanje kada isti broj voza nosi rečenica-pitanje novog dela poruke ili poruke na koju se odgovara (prvi citat), a nijedna izjava
        /// novog dela ga ne pominje – označava se <see cref="Dogadjaj.IzPitanja"/> (veza i INTERNO da, upis događaja ne).
        /// </summary>
        internal static void OznaciBrojVozaIzPitanja(List<Dogadjaj> dog, string naslovCist, string nov, string telo)
        {
            var vozovi = dog.Where(d => d.Tip == "BROJ_VOZA" && !string.IsNullOrEmpty(d.Vrednost)).ToList();
            if (vozovi.Count == 0) return;
            // samo mail-pitanje (nema drugih vesti): odgovor prevoznika sa ETA na pitanje KP-a zadržava broj voza (veza sledećih mailova – K5e)
            if (dog.Any(d => d.Tip != "BROJ_VOZA")) return;
            string Nz(string x) => Regex.Replace((x ?? "").ToUpperInvariant(), "[^A-Z0-9]", "");
            var pitanja = new HashSet<string>(StringComparer.Ordinal); var izjave = new HashSet<string>(StringComparer.Ordinal);
            void Dodaj(IEnumerable<string> recenice, bool samoPitanja)
            {
                foreach (var rec in recenice)
                {
                    if (naslovCist.Length > 0 && naslovCist.IndexOf(Regex.Replace(rec, @"\s+", " ").Trim(), StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    var pit = PitanjeIliMolba(rec);
                    if (samoPitanja && !pit) continue;
                    // pitanje: oznaka iz rečenice bez upitnika (BrojeviVoza ne čita pitanja); izjava: kao pri čitanju
                    foreach (var (v, _, _) in BrojeviVoza(pit ? rec.TrimEnd('?', ' ') : rec)) (pit ? pitanja : izjave).Add(Nz(v));
                }
            }
            Dodaj(Recenice(nov), false);
            // prva citirana poruka (odgovor na pitanje: „Re: CIM za SAD-HER 93“ + „Dodajem koleginicu“): telo ispod zaglavlja citata do sledećeg citata
            var t = (telo ?? "").Replace("\r\n", "\n");
            var z = ZaglavljeCitata.Match(t);
            if (z.Success)
            {
                var citat = t.Substring(z.Index);
                var prazan = Regex.Match(citat, @"\n[ \t>]*\n");
                if (prazan.Success)
                {
                    var telo1 = citat.Substring(prazan.Index + 1);
                    var dalje = ZaglavljeCitata.Match(telo1);
                    Dodaj(Recenice(BezPravneNapomene(dalje.Success ? telo1.Substring(0, dalje.Index) : telo1)).Take(40), true);
                }
            }
            foreach (var d in vozovi)
                if (pitanja.Contains(Nz(d.Vrednost)) && !izjave.Contains(Nz(d.Vrednost))) d.IzPitanja = true;
        }

        /// <summary>
        /// v3.2.6 (E, UID 1270 DOLAZAK iz mađarske i engleske rečenice, UID 1276 POLAZAK Rajka sa vremenom i bez): u istom mailu vremenski događaji istog tipa,
        /// mesta i dana su jedan događaj – ostaje onaj sa vremenom i najvećom pouzdanošću. Događaj bez vremena se spaja sa događajem istog tipa i mesta koji
        /// ima vreme. Redosled ostalih događaja se ne menja.
        /// </summary>
        /// <summary>v3.2.6 (E): oznake sa cifrom iz rečenice (broj avize, voza, oznaka voza: „44288/26“, „SAD-HER83“), bez datuma i vremena.</summary>
        internal static HashSet<string> OznakeSaCifrom(string rec)
        {
            var s = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var t = Regex.Replace(rec ?? "", @"\b\d{1,4}[.:]\d{1,2}(?:[.:]\d{2,4})?\.?\S*", " ");      // datumi i vremena („11.27-én“, „21:40“, „15.11.2026.“)
            foreach (Match m in Regex.Matches(Regex.Replace(t, @"(?<=\b\p{Lu}{2,})[\s\-]+(?=\d)", ""), @"[\p{L}\d/]*\d[\p{L}\d/]*"))
                if (m.Value.Length >= 4 && !Regex.IsMatch(m.Value, @"^(19|20)\d{2}$")) s.Add(m.Value);
            return s;
        }

        /// <summary>Izričito vreme (sat): „14:00“, „15.30 h“, „10 pm“, „u 7 časova“, „um 8 Uhr“.</summary>
        internal static bool ImaSat(string vremeTekst) =>
            Regex.IsMatch(vremeTekst ?? "", @"(?i)\b\d{1,2}[:h]\d{2}\b|\b\d{1,2}\.\d{2}\s*(h|č|cas|sati|uhr|óra)|\b\d{1,2}\s*(am|pm|h|č|časova|casova|sati|uhr|óra|óráig|kor)\b|\b\d{1,2}:\d{2}\b(?![.\d])|\b\d{1,2}\.\d{2}\b(?![.\d])(?!\s*/)(?!\s*(?:evening|morning|afternoon|night|abends|morgens|nachmittags|nachts|seara|sera|este|reggel|mattina|uve[čc]e|ve[čc]e|ujutr|popodne|no[ćc]|вечер|сутрин|ak[şs]am|sabah|wieczorem|rano)\b)");

        private static readonly Regex Neizvesno = new Regex(@"(?i)\b(sick leave|on sick|bolovanj\w*|cancel\w*|otkaz\w*|revise the plan|postpon\w*|odlo[žz]\w*|not possible|nije mogu[ćc]\w*|nem lehet|storn\w*|delayed indefinitely|uncertain|neizvesn\w*)\b", RegexOptions.Compiled);

        /// <summary>v3.3.0 (I): događaj se ne upisuje – vremenski bez sata, iz neizvesne/otkazane rečenice, ili ETA pre vremena maila.</summary>
        internal static bool BezVremenaIliNeizvesno(Dogadjaj d, DateTimeOffset datumMaila)
        {
            // v3.3.4 (registar R-L136): planirani prijem samo sa satom i ne iz neizvesne/otkazane rečenice
            if (d.Tip == "PRIJEM_PLAN") return Neizvesno.IsMatch(d.Recenica ?? "") || !ImaSat(d.VremeTekst);
            var vremenski = d.Tip == "ETA" || d.Tip == "ETD" || d.Tip == "DOLAZAK" || d.Tip == "POLAZAK";
            if (!vremenski) return false;
            if ((d.Tip == "POLAZAK" || d.Tip == "ETA" || d.Tip == "ETD") && Neizvesno.IsMatch(d.Recenica ?? "")) return true;
            var sat = ImaSat(d.VremeTekst);
            if ((d.Tip == "ETA" || d.Tip == "ETD") && !sat) return !(d.Vreme == null && (d.Vrednost ?? "").EndsWith(BezSata, StringComparison.Ordinal));
            if ((d.Tip == "DOLAZAK" || d.Tip == "POLAZAK") && !sat && Regex.IsMatch(d.VremeTekst ?? "", @"(?i)\b(today|danas|tonight|ve[čc]eras|heute|ma|azi|bugün|tomorrow|sutra|morgen)\b")) return true;
            if (d.Tip == "ETA" && d.Vreme.HasValue && datumMaila != DateTimeOffset.MinValue && d.Vreme.Value < datumMaila.AddHours(-1)) return true;
            return false;
        }

        /// <summary>v3.3.6 (D3): oznaka vremena DOLASKA preuzetog iz vremena maila (rečenica ga nema).</summary>
        public const string VremeMaila = "(vreme maila)";

        /// <summary>v3.3.6 (D3): DOLAZAK sa mestom, bez vremena u rečenici (prošlo vreme: „stigla je“, „arrived“) dobija vreme maila (Europe/Belgrade).</summary>
        internal static void DolazakUVremeMaila(Dogadjaj d, DateTimeOffset datumMaila)
        {
            if (d.Tip != "DOLAZAK" || d.Vreme.HasValue || datumMaila == DateTimeOffset.MinValue) return;
            if (!string.IsNullOrWhiteSpace(d.VremeTekst) || string.IsNullOrWhiteSpace(d.MestoTekst)) return;
            d.Vreme = datumMaila;
            d.VremeTekst = VremeMaila;
            d.VremenskaZona = "";
            d.Pouzdanost = Math.Min(d.Pouzdanost, 70);
        }

        internal static List<Dogadjaj> SpojiIsteVesti(List<Dogadjaj> l)
        {
            bool Vremenski(Dogadjaj d) => d.Tip == "ETA" || d.Tip == "ETD" || d.Tip == "DOLAZAK" || d.Tip == "POLAZAK";
            string Mesto(Dogadjaj d) => d.MestoID.HasValue ? "#" + d.MestoID.Value : Saobracaj.Common.Text.TekstUtil.Kljuc(d.MestoTekst ?? "");
            // ista vest u dva reda (UID 1270: „… 21:40-kor megérkezett“ / „Rajka állomásra.“ i „arrived at Rajka station on the 27th“ / „at 21:40.“): događaj sa
            // vremenom bez mesta dobija mesto drugog događaja istog tipa – samo kada u mailu za taj tip postoji tačno jedno mesto
            foreach (var t in l.Where(Vremenski).GroupBy(d => d.Tip))
            {
                var mesta = t.Where(d => Mesto(d).Length > 0).GroupBy(Mesto).ToList();
                // samo dopuna: jedno mesto, i nijedan događaj sa tim mestom nema svoje vreme
                if (mesta.Count != 1 || mesta[0].Any(d => d.Vreme.HasValue)) continue;
                var izvor = mesta[0].OrderByDescending(d => d.Pouzdanost).First();
                // ista vest: rečenice dele oznaku sa cifrom („44288/26“, „SAD-HER 83“) – krug: DOLAZAK „Stvarno primanje … 03:00“ ne dobija mesto iz rečenice
                // „Original EUR 1 za voz za Prahovo je stigao“
                foreach (var d in t.Where(d => Mesto(d).Length == 0 && d.Vreme.HasValue && OznakeSaCifrom(d.Recenica).Overlaps(OznakeSaCifrom(izvor.Recenica))))
                {
                    d.MestoTekst = izvor.MestoTekst; d.MestoID = izvor.MestoID;
                    d.Pouzdanost = Math.Max(d.Pouzdanost, izvor.Pouzdanost);
                }
            }
            var izbaci = new HashSet<Dogadjaj>();
            foreach (var g in l.Where(Vremenski).GroupBy(d => d.Tip + "|" + Mesto(d)))
            {
                var saVremenom = g.Where(d => d.Vreme.HasValue).ToList();
                foreach (var dan in saVremenom.GroupBy(d => d.Vreme.Value.Date))
                {
                    var najbolji = dan.OrderByDescending(d => d.Pouzdanost).First();
                    foreach (var d in dan) if (d != najbolji) izbaci.Add(d);
                }
                var bez = g.Where(d => !d.Vreme.HasValue).ToList();
                if (saVremenom.Count > 0) foreach (var d in bez) izbaci.Add(d);
                else foreach (var d in bez.OrderByDescending(d => d.Pouzdanost).Skip(1)) izbaci.Add(d);
            }
            return izbaci.Count == 0 ? l : l.Where(d => !izbaci.Contains(d)).ToList();
        }

        /// <summary>v3.0: vrednost kašnjenja („3 sata“, „24 delay“) – broj iz oznake voza („HER-SAD 81“) nikad; jedinica kao cela reč.</summary>
        internal static string Kasnjenje(string rec)
        {
            var t = OznakaVozaSaBrojem.Replace(rec ?? "", " ");
            var m = Regex.Match(t, @"(?i)(?<![\d.,/:])(\d{1,3})\s*(h|sat[ai]?|hours?|Stunden?|óra|ore|часа|saat|min(?:utes?|uta)?)\b");
            if (m.Success) return m.Value.Trim();
            m = Regex.Match(t, @"(?i)(?<![\d.,/:])(\d{1,3})\s*(?:\w+\s+)?(delay|ka[šs]njenj\w*|Versp[äa]tung|k[ée]s[ée]s|[îi]nt[âa]rziere|gecikme)");
            return m.Success ? m.Groups[1].Value : "";
        }

        private static int Pouzdanost(string tip, bool istiJezik, bool imaVreme, bool imaMesto)
        {
            var p = 55;
            if (istiJezik) p += 10;
            if (imaVreme) p += 15;
            if (imaMesto) p += 10;
            if (tip == "ETA" || tip == "ETD") p += 5;
            return Math.Min(95, p);
        }

        private static Dogadjaj Kopija(Dogadjaj d, string vrednost) => new Dogadjaj
        {
            Tip = d.Tip, MestoID = d.MestoID, MestoTekst = d.MestoTekst, Vreme = d.Vreme, VremeTekst = d.VremeTekst, VremenskaZona = d.VremenskaZona, Vrednost = vrednost,
            Recenica = d.Recenica, Jezik = d.Jezik, Pouzdanost = d.Pouzdanost, Izraz = d.Izraz, Raspon = d.Raspon,
        };

        private static string Skrati(string s, int n) => s.Length <= n ? s : s.Substring(0, n - 1) + "…";

        /// <summary>Rečenice: redovi, pa unutar reda po „. “ / „! “ / „? “ ispred velikog slova; bez praznih i bez redova samo sa potpisom/telefonom.</summary>
        internal static IEnumerable<string> Recenice(string tekst)
        {
            var sve = new List<string>();
            var redovi = (tekst ?? "").Replace("\r", "").Split('\n').Select(x => Regex.Replace(x, @"\s+", " ").Trim()).ToList();
            // registar R-L128 (UID 1483 „… Rajka állomásra 2026.⏎11.29-én kb. 22:10“, „… Rajka station on 29⏎November 2026 at approximately 22:10“, 1448 „… to
            // Rajka in⏎29.11.2026 at 23:00“): tekst prelomljen na ~76 znakova – dug red koji se ne završava znakom kraja rečenice (ili se završava godinom „2026.“)
            // nastavlja se u sledećem redu koji počinje datumom/vremenom ili nazivom meseca (ne nabrajanjem „2. …“)
            for (int i = 0; i + 1 < redovi.Count; i++)
            {
                var a = redovi[i]; var b = redovi[i + 1];
                if (a.Length < 40 || b.Length == 0 || Regex.IsMatch(a, @"[!?:;,]$") || (a.EndsWith(".") && !Regex.IsMatch(a, @"\b(?:19|20)\d{2}\.$"))) continue;
                if (!Regex.IsMatch(b, @"^(?:\d|" + MeseciRegex + @"\b)", RegexOptions.IgnoreCase) || Regex.IsMatch(b, @"^\d{1,2}[.)]\s")) continue;
                redovi[i] = a + " " + b; redovi.RemoveAt(i + 1); i--;
            }
            foreach (var r in redovi)
            {
                if (r.Length < 1) continue;
                // v3.1 (3.0.6 tačka 5.1, UID 005 „ETA Subotica: 18.11.2026. 10:00“, 021 „on 20.11.2026 at approx. 22:00“): posle datuma ili skraćenice
                // („2026.“, „approx.“, „ca.“) rečenica se ne prekida ispred vremena/broja – deli se samo ispred velikog slova, ili ispred broja kada
                // prethodna reč nije broj ni skraćenica
                foreach (var d in Regex.Split(r, @"(?<=[.!?])\s+(?=\p{Lu})|(?<=[^\d\s.!?]{3}[.!?])(?<!(?:approx|appr|ca|cca|oko|kb|etwa|circa|at|um|u|on|am)[.!?])\s+(?=\d)"))
                    sve.Add(d.Trim());
            }
            // v3.1 (5.1, UID 036 „… érkezési ideje Szabadka⏎2026.11.20.-án / 10:00“): red koji je samo datum/vreme pripada prethodnoj rečenici
            for (int i = 0; i < sve.Count; i++)
            {
                if (sve[i].Length == 0) continue;
                if (i + 1 < sve.Count && Regex.IsMatch(sve[i + 1], @"^(?:(?:\d{1,4}[./\-]\s?){1,3}\S{0,4}\s*(?:/\s*)?)?(?:\d{1,2}[:h.]\d{2})?\s*(?:h|Uhr|óra|CET|EET)?\.?$") && Regex.IsMatch(sve[i + 1], @"\d"))
                { sve[i] = sve[i] + " " + sve[i + 1]; sve[i + 1] = ""; }
                if (sve[i].Trim().Length >= 3) yield return sve[i].Trim();
            }
        }

        /// <summary>Jezik rečenice (sr, en, de, hu, ro, bg, tr) – po pismu, dijakriticima i rečima.</summary>
        internal static string Jezik(string t, string domen = null)
        {
            if (Regex.IsMatch(t, @"[Ѐ-ӿ]")) return Regex.IsMatch(t, @"[ђћџљњЂЋЏЉЊ]|\b(вагона|воз|станица|у прилогу)\b", RegexOptions.IgnoreCase) ? "sr" : "bg";
            // v3.0 (odluka 18.11.): turski samo po turskim slovima ili rečima; „vagon“ / „tren“ su i srpski / rumunski. Srpski bez dijakritika
            // („Zavrsio kao voz 45660“, „29 vagona“) nije tr; pošiljalac .rs ili KP daje prednost sr
            var srpskiPosiljalac = Regex.IsMatch(domen ?? "", @"(?i)(\.rs$|kprevoz)");
            var turskaSlova = Regex.IsMatch(t, @"[ığşİĞŞ]");
            var turski = turskaSlova || Regex.IsMatch(t, @"(?i)\b(ve|bir|için|vagonlar[ıi]?|treni|saygılarımla|tarihinde)\b");
            if (turski && !(srpskiPosiljalac && !turskaSlova)) return "tr";
            if (srpskiPosiljalac && Regex.IsMatch(t, @"(?i)\b(voz|vagona?|kola|zavr[šs]i[oa]|zavr[šs]en|sati?|danas|sutra|stigao|stigla|prispel[ao]|utovar|istovar|kao|za|od|preostal\w*)\b")
                && !Regex.IsMatch(t, @"(?i)\b(the|and|is|are|we|you|please|train|wagons?|arrival|der|die|und)\b")) return "sr";
            // v3.6.0 (A12, arhiva: „Our train must not be dispatched from Kiskőrös station …“ = hu): ő/ű samo iz imena mesta u engleskoj rečenici nije mađarski
            var engleskiReci = Regex.Matches(t, @"(?i)\b(the|is|are|must|not|be|from|until|we|our|need|train|station|will|has|have|please|with)\b").Count;
            if (Regex.IsMatch(t, @"(?i)\b(és|vonat|kocsi|érkez|indul|üdvözlettel|holnap|megérkezett|állomás\w*)\b")
                || Regex.IsMatch(t, @"[őűŐŰ]") && engleskiReci < 2) return "hu";
            // v3.6.0 (A12): poljski, češki, slovački, italijanski – po slovima i rečima (pre srpskog: č/š/ž su i češki/slovački)
            if (Regex.IsMatch(t, @"[łąęśźżńŁĄĘŚŹŻ]") || Regex.IsMatch(t, @"(?i)\b(pociąg\w*|wagon[óo]w|przyjazd|jutro|dzisiaj|pozdrawiam)\b")) return "pl";
            if (Regex.IsMatch(t, @"[ěůřĚŮŘ]") || Regex.IsMatch(t, @"(?i)\b(příjezd|vozů|zítra|s pozdravem)\b")) return "cs";
            if (Regex.IsMatch(t, @"[ľĺŕôĽĹŔÔ]") || Regex.IsMatch(t, @"(?i)\b(príchod|vozňov|zajtra|s pozdravom)\b")) return "sk";
            if (Regex.IsMatch(t, @"[șțăâîȘȚĂÂÎ]") || Regex.IsMatch(t, @"(?i)\b(și|trenul|vagoane|sosire|plecare|mâine|azi)\b")) return "ro";
            if (Regex.IsMatch(t, @"[ßäöü]") && Regex.IsMatch(t, @"(?i)\b(der|die|das|und|Zug|Wagen|Ankunft|morgen|heute)\b") || Regex.IsMatch(t, @"(?i)\b(Ankunft|Abfahrt|Wagen|Zug|Verspätung)\b")) return "de";
            if (Regex.IsMatch(t, @"[čćšžđČĆŠŽĐ]") || Obrada.JeSrpskiTekst(t)) return "sr";
            if (Regex.IsMatch(t, @"(?i)\b(treno|carri|vagoni|arrivo|partenza|domani|oggi|cordiali saluti|ritardo|della|il)\b")
                && Regex.Matches(t, @"(?i)\b(il|la|di|del|della|che|per|alle|sono|è)\b").Count >= 2) return "it";
            return "en";
        }

        /// <summary>
        /// Vremenska zona: izričito u tekstu (CET/CEST/EET/EEST/UTC/GMT/TRT/„lokalno“), inače po domenu pošiljaoca (.ro .bg .tr .ua) ili jeziku
        /// (ro, bg, tr) – RO, BG, UA = EET (UTC+2/+3), TR = TRT (UTC+3), ostalo CET (UTC+1/+2).
        /// </summary>
        internal static string Zona(string t, string domen, string jezik)
        {
            var m = Regex.Match(t, @"\b(CEST|CET|EEST|EET|UTC|GMT|TRT|MSK)\b");
            if (m.Success) return m.Value == "GMT" ? "UTC" : m.Value.Replace("CEST", "CET").Replace("EEST", "EET");
            // v3.3.0 (I, UID 1668 „02.12 14:00“ → +03:00): zona po domenu ili jeziku se ne pretpostavlja – bez izričite zone važi CET/CEST (Europe/Belgrade)
            return "CET";
        }

        /// <summary>Pomak zone u datom trenutku (letnje računanje: poslednja nedelja marta – poslednja nedelja oktobra; TR uvek +3).</summary>
        internal static TimeSpan Pomak(string zona, DateTime lokalno)
        {
            bool Leto()
            {
                DateTime Poslednja(int mesec) { var d = new DateTime(lokalno.Year, mesec, DateTime.DaysInMonth(lokalno.Year, mesec)); while (d.DayOfWeek != DayOfWeek.Sunday) d = d.AddDays(-1); return d; }
                return lokalno >= Poslednja(3) && lokalno < Poslednja(10);
            }
            switch (zona)
            {
                case "UTC": return TimeSpan.Zero;
                case "TRT": case "MSK": return TimeSpan.FromHours(3);
                case "EET": return TimeSpan.FromHours(Leto() ? 3 : 2);
                default: return TimeSpan.FromHours(Leto() ? 2 : 1);
            }
        }

        private static readonly (string rec, int dana)[] Relativni =
        {
            ("danas", 0), ("today", 0), ("heute", 0), ("ma", 0), ("azi", 0), ("днес", 0), ("bugün", 0), ("tonight", 0), ("večeras", 0), ("vecheras", 0),
            ("sutra", 1), ("tomorrow", 1), ("morgen", 1), ("holnap", 1), ("mâine", 1), ("maine", 1), ("утре", 1), ("yarın", 1), ("yarin", 1),
            ("prekosutra", 2), ("übermorgen", 2), ("holnapután", 2), ("poimâine", 2), ("вдругиден", 2),
            ("juče", -1), ("juce", -1), ("yesterday", -1), ("gestern", -1), ("tegnap", -1), ("ieri", -1), ("вчера", -1), ("dün", -1),
        };

        private static readonly (string rec, int sat)[] DelDana =
        {
            ("morning", 8), ("ujutru", 8), ("ujutro", 8), ("jutro", 8), ("vormittag", 9), ("früh", 7), ("reggel", 8), ("dimineața", 8), ("dimineata", 8), ("сутринта", 8), ("sabah", 8),
            ("noon", 12), ("podne", 12), ("mittag", 12), ("délben", 12), ("prânz", 12), ("обед", 12), ("öğle", 12),
            ("afternoon", 15), ("popodne", 15), ("nachmittag", 15), ("délután", 15), ("după-amiaza", 15), ("следобед", 15), ("öğleden sonra", 15),
            ("evening", 19), ("uveče", 19), ("uvece", 19), ("večeras", 19), ("abend", 19), ("este", 19), ("seara", 19), ("вечерта", 19), ("akşam", 19),
            ("night", 23), ("noću", 23), ("nacht", 23), ("éjjel", 23), ("noaptea", 23), ("нощта", 23), ("gece", 23),
        };

        /// <summary>v3.8.4 (C9, N107): dan u nedelji uz predlog („on Sunday“, „u nedelju“, „am Sonntag“) – puni nazivi; „nedelja“ kao „sedmica“ (ove nedelje, 52. nedelja) se ne uzima.</summary>
        private static readonly (string rx, DayOfWeek dan)[] DaniUNedelji =
        {
            ("monday|ponedeljak|ponedjeljak|montag|hétfőn?|luni|понеделник|pazartesi", DayOfWeek.Monday), ("tuesday|utorak|dienstag|kedden|marți|marti|вторник|salı", DayOfWeek.Tuesday),
            ("wednesday|sredu|srijedu|mittwoch|szerdán|miercuri|сряда|çarşamba", DayOfWeek.Wednesday), ("thursday|četvrtak|cetvrtak|donnerstag|csütörtökön|четвъртък|perşembe", DayOfWeek.Thursday),
            ("friday|petak|freitag|pénteken|vineri|петък", DayOfWeek.Friday), ("saturday|subotu|samstag|sonnabend|szombaton|sâmbătă|sambata|събота", DayOfWeek.Saturday),
            ("sunday|nedelju|nedjelju|sonntag|vasárnap|duminică|duminica|неделя", DayOfWeek.Sunday),
        };

        /// <summary>v3.8.4 (C9, N107, UID 5133 „will arrive on Sunday at 14:00h“, mail od petka 25.12.): prvi takav dan od dana maila (isti dan = danas). Čista funkcija; null bez dana.</summary>
        internal static (DateTime datum, string rec)? DanUNedelji(string t, DateTime datumMaila)
        {
            if (Regex.IsMatch(t ?? "", @"(?i)\b(?:last|past|prošl\w+|prosl\w+|letzte\w*|until|till|do)\s+(?:" + string.Join("|", DaniUNedelji.Select(x => x.rx)) + @")\b")) return null;
            var nadjeni = DaniUNedelji.Select(x => (x.dan, m: Regex.Match(t ?? "", @"(?i)(?<!\p{L})(?:" + x.rx + @")(?!\p{L})"))).Where(x => x.m.Success).ToList();
            if (nadjeni.Count != 1) return null;   // „Saturday or Sunday“ – nije određeno
            var napred = ((int)nadjeni[0].dan - (int)datumMaila.DayOfWeek + 7) % 7;
            // pregled koda 3.8.4: događaj koji se već desio („arrived on Sunday“, mail od ponedeljka) – poslednji takav dan, ne sledeći
            var proslo = Regex.IsMatch(t, @"(?i)(?<!\p{L})(?:arrived|departed|left|started|stigao|stigla|stiglo|prispe\w+|krenuo|krenula|krenulo|otišao|otišla|pošao|pošla|angekommen|abgefahren|megérkezett|elindult|a sosit|a plecat|пристигна|тръгна)(?!\p{L})")
                         && !Regex.IsMatch(t, @"(?i)(?<!\p{L})(?:ETA|ETD|will|expected|očekuj\w*|ocekuj\w*|wird)(?!\p{L})");
            return (datumMaila.Date.AddDays(proslo && napred > 0 ? napred - 7 : napred), nadjeni[0].m.Value);
        }

        /// <summary>
        /// Vreme iz rečenice: „17.11.2026 12:00“, „17.11. 12:00“, „2026-11-17 12:00“, „16.11 12.00“, „12:00h“, „12h“, „18/morning“,
        /// relativno („sutra ujutru“, „tomorrow 10:00“, „in 2 hours“, „za 3 sata“). Godina i mesec iz datuma maila kada nisu navedeni.
        /// Vraća vreme u zoni (sa pomakom) i tekst kako piše; (null, "") kada vremena nema.
        /// </summary>
        // v3.0 (c): nazivi meseci – tačni oblici (en, de, sr, hu, tr) i skraćenice; „Mail 15“ nije maj
        private static readonly string[][] Meseci =
        {
            new[] { "january", "jan", "januar", "januara", "jänner", "január", "ocak" },
            new[] { "february", "feb", "februar", "februara", "február", "şubat", "subat" },
            new[] { "march", "mar", "märz", "marz", "mart", "marta", "március", "marcius" },
            new[] { "april", "apr", "aprila", "április", "aprilis", "nisan" },
            new[] { "may", "mai", "maj", "maja", "május", "majus", "mayıs", "mayis" },
            new[] { "june", "jun", "juni", "juna", "június", "junius", "haziran" },
            new[] { "july", "jul", "juli", "jula", "július", "julius", "temmuz" },
            new[] { "august", "aug", "avgust", "avgusta", "augusztus", "ağustos", "agustos" },
            new[] { "september", "sep", "sept", "septembar", "septembra", "szeptember", "eylül", "eylul" },
            new[] { "october", "oct", "okt", "oktober", "oktobar", "oktobra", "október", "ekim" },
            new[] { "november", "nov", "novembar", "novembra", "kasım", "kasim" },
            new[] { "december", "dec", "dez", "dezember", "decembar", "decembra", "aralık", "aralik" },
        };
        private static readonly string MeseciRegex = "(?:" + string.Join("|", Meseci.SelectMany(x => x).Distinct().OrderByDescending(x => x.Length).Select(Regex.Escape)) + ")";
        private static int Mesec(string rec)
        {
            var r = (rec ?? "").Trim('.').ToLowerInvariant();
            for (int i = 0; i < Meseci.Length; i++) if (Meseci[i].Contains(r)) return i + 1;
            return 0;
        }

        internal static (DateTimeOffset? vreme, string tekst) Vreme(string t, DateTimeOffset datumMaila, string zona)
        {
            var baza = datumMaila == DateTimeOffset.MinValue ? DateTime.Now : datumMaila.LocalDateTime;
            int? dan = null, mesec = null, godina = null, sat = null, minut = null;
            var delovi = new List<string>();
            var m = Regex.Match(t, @"(?<!\d)(20\d{2})-(\d{1,2})-(\d{1,2})(?!\d)");
            // v3.0 (c): mađarski „2026.11.15.-én“ / „2026. 11. 15.“ (godina.mesec.dan., uz nastavak -án/-én/-i)
            Match mh = m.Success ? m : Regex.Match(t, @"(?<!\d)(20\d{2})\.\s*(\d{1,2})\.\s*(\d{1,2})\.?(?:\s*-\s*?\p{L}{1,3}\b)?");
            // v3.0 (c): naziv meseca – „15 November 2026“, „November 15, 2026“, „15. novembra“, „15. Nov.“
            Match mn = m.Success || mh.Success ? Match.Empty : Regex.Match(t, @"(?i)(?<![\p{L}\d])(\d{1,2})(?:st|nd|rd|th|\.)?\s+(" + MeseciRegex + @")\.?(?:,?\s+(20\d{2}))?(?!\p{L})");
            Match mn2 = m.Success || mh.Success || mn.Success ? Match.Empty : Regex.Match(t, @"(?i)(?<!\p{L})(" + MeseciRegex + @")\.?\s+(\d{1,2})(?:st|nd|rd|th)?(?:,?\s+(20\d{2}))?(?!\d)");
            if (m.Success) { godina = int.Parse(m.Groups[1].Value); mesec = int.Parse(m.Groups[2].Value); dan = int.Parse(m.Groups[3].Value); delovi.Add(m.Value); }
            else if (mh.Success && int.Parse(mh.Groups[2].Value) is int mh1 && mh1 >= 1 && mh1 <= 12 && int.Parse(mh.Groups[3].Value) is int dh && dh >= 1 && dh <= 31)
            { m = mh; godina = int.Parse(mh.Groups[1].Value); mesec = mh1; dan = dh; delovi.Add(mh.Value.Trim()); }
            else if (mn.Success && int.Parse(mn.Groups[1].Value) is int dn1 && dn1 >= 1 && dn1 <= 31)
            { m = mn; dan = dn1; mesec = Mesec(mn.Groups[2].Value); if (mn.Groups[3].Success) godina = int.Parse(mn.Groups[3].Value); delovi.Add(mn.Value.Trim()); }
            else if (mn2.Success && int.Parse(mn2.Groups[2].Value) is int dn2 && dn2 >= 1 && dn2 <= 31)
            { m = mn2; dan = dn2; mesec = Mesec(mn2.Groups[1].Value); if (mn2.Groups[3].Success) godina = int.Parse(mn2.Groups[3].Value); delovi.Add(mn2.Value.Trim()); }
            else
            {
                // v3.0 (odluka 18.11.): „17/12:30“ = dan 17. (tekući mesec) u 12:30 – broj ispred „hh:mm“ nikad nije mesec
                var dv = Regex.Match(t, @"(?<![\d./:])(\d{1,2})\s*/\s*([01]?\d|2[0-3]):([0-5]\d)(?!\d)");
                if (dv.Success && int.Parse(dv.Groups[1].Value) is int d0 && d0 >= 1 && d0 <= 31)
                {
                    dan = d0; sat = int.Parse(dv.Groups[2].Value); minut = int.Parse(dv.Groups[3].Value); delovi.Add(dv.Value.Trim());
                    m = Match.Empty;
                }
                else
                {
                    // v3.1 (3.0.6 tačka 5.3, UID 017 „19/20.11.2026 evening / night“): raspon dana „19/20.11.“ – početak raspona je prvi dan (19.11.)
                    var rd = Regex.Match(t, @"(?<![\d.:/])(\d{1,2})\s*/\s*(\d{1,2})\.(\d{1,2})\.?(?:(20\d{2})\.?)?(?![\d])");
                    if (rd.Success && int.Parse(rd.Groups[1].Value) is int ra && int.Parse(rd.Groups[2].Value) is int rb && ra >= 1 && ra <= 31 && rb == ra + 1 && int.Parse(rd.Groups[3].Value) is int rm && rm >= 1 && rm <= 12)
                    {
                        m = rd; dan = ra; mesec = rm; if (rd.Groups[4].Success) godina = int.Parse(rd.Groups[4].Value);
                        delovi.Add(rd.Value.Trim() + " (raspon)");
                    }
                    else
                    // v3.0 (odluka 18.11.): prvi VAŽEĆI datum – „12:00/15.11.2026“: „00/15“ (deo vremena) nije datum, datum je posle kose crte
                    foreach (Match k in Regex.Matches(t, @"(?<![\d.:])(\d{1,2})[./](\d{1,2})(?:[./](20\d{2}|\d{2}))?\.?(?![\d/]|:\d)"))
                    {
                        if (!(int.Parse(k.Groups[1].Value) is int d && int.Parse(k.Groups[2].Value) is int mm && d >= 1 && d <= 31 && mm >= 1 && mm <= 12)) continue;
                        if (Regex.IsMatch(t.Substring(k.Index + k.Length), @"^\s*(%|kg|t\b|m\b)")) continue;
                        m = k; dan = d; mesec = mm;
                        if (k.Groups[3].Success) godina = k.Groups[3].Value.Length == 2 ? 2000 + int.Parse(k.Groups[3].Value) : int.Parse(k.Groups[3].Value);
                        delovi.Add(k.Value.TrimEnd('.'));
                        break;
                    }
                }
            }
            // vreme: 12:00, 12.00 posle datuma, 12h, 12:00h, „at 14“
            var posleDatuma = m.Success ? t.Substring(m.Index + m.Length) : t;
            if (sat != null) posleDatuma = "";
            // v3.2.5 (A1, UID 1134 „on 28.11.2026 at around 10 pm“): 12-časovni zapis sa am/pm
            var ap = Regex.Match(posleDatuma, @"(?i)(?<![\d.,:])(1[0-2]|0?[1-9])(?:[:.]([0-5]\d))?\s*([ap])\.?\s?m\b\.?");
            if (ap.Success && sat == null)
            {
                sat = int.Parse(ap.Groups[1].Value) % 12 + (char.ToLowerInvariant(ap.Groups[3].Value[0]) == 'p' ? 12 : 0);
                minut = ap.Groups[2].Success ? int.Parse(ap.Groups[2].Value) : 0;
                delovi.Add(ap.Value.Trim());
            }
            var v = Regex.Match(posleDatuma, @"(?<![\d.,])([01]?\d|2[0-3])[:h]([0-5]\d)\s*(h|č|ч|Uhr|óra)?(?![\d])", RegexOptions.IgnoreCase);
            if (!v.Success && m.Success) v = Regex.Match(posleDatuma, @"^\s*(?:u|at|um|в|saat|ora|la)?\s*([01]?\d|2[0-3])\.([0-5]\d)(?!\d)", RegexOptions.IgnoreCase);
            if (!v.Success) v = Regex.Match(t, @"(?<![\d.,]|\d:)([01]?\d|2[0-3])[:h]([0-5]\d)(?![\d])", RegexOptions.IgnoreCase);
            if (!v.Success) v = Regex.Match(t, @"(?<![\d.,:])([01]?\d|2[0-3])\s*(?:h|Uhr|óra|ч|часа)\b", RegexOptions.IgnoreCase);
            if (v.Success && sat == null) { sat = int.Parse(v.Groups[1].Value); minut = v.Groups.Count > 2 && v.Groups[2].Success && Regex.IsMatch(v.Groups[2].Value, @"^\d+$") ? int.Parse(v.Groups[2].Value) : 0; delovi.Add(v.Value.Trim()); }
            // „18/morning“, „18. ujutru“
            var dd = Regex.Match(t, @"(?<![\d./])(\d{1,2})\s*[/.]?\s*(" + string.Join("|", DelDana.Select(x => Regex.Escape(x.rec))) + @")\b", RegexOptions.IgnoreCase);
            if (dd.Success && dan == null && int.Parse(dd.Groups[1].Value) is int d2 && d2 >= 1 && d2 <= 31) { dan = d2; delovi.Add(dd.Value); }
            var deo = DelDana.FirstOrDefault(x => Regex.IsMatch(t, @"(?<!\p{L})" + Regex.Escape(x.rec) + @"(?!\p{L})", RegexOptions.IgnoreCase));
            if (sat == null && deo.rec != null) { sat = deo.sat; minut = 0; if (!delovi.Any(x => x.IndexOf(deo.rec, StringComparison.OrdinalIgnoreCase) >= 0)) delovi.Add(deo.rec); }
            var rel = Relativni.FirstOrDefault(x => Regex.IsMatch(t, @"(?<!\p{L})" + Regex.Escape(x.rec) + @"(?!\p{L})", RegexOptions.IgnoreCase));
            if (dan == null && rel.rec != null) { var d3 = baza.Date.AddDays(rel.dana); dan = d3.Day; mesec = d3.Month; godina = d3.Year; delovi.Insert(0, rel.rec); }
            if (dan == null && DanUNedelji(t, baza) is var dun && dun.HasValue) { dan = dun.Value.datum.Day; mesec = dun.Value.datum.Month; godina = dun.Value.datum.Year; delovi.Insert(0, dun.Value.rec); }
            var za = Regex.Match(t, @"(?i)\b(?:in|za|nach|în|след|sonra)\s+(\d{1,2})\s*(h|sat[ai]?|hours?|Stunden?|óra|ore|часа|saat)\b");
            if (dan == null && sat == null && za.Success) { var x = baza.AddHours(int.Parse(za.Groups[1].Value)); dan = x.Day; mesec = x.Month; godina = x.Year; sat = x.Hour; minut = x.Minute; delovi.Add(za.Value); }
            if (dan == null && sat == null) return (null, "");
            var g = godina ?? baza.Year; var mes = mesec ?? baza.Month; var dn = dan ?? baza.Day;
            // samo dan („18/morning“) – mesec maila; ako je dan pre datuma maila za više od 15 dana – sledeći mesec
            if (mesec == null && dan != null && dn < baza.Day - 15) { var s = new DateTime(baza.Year, baza.Month, 1).AddMonths(1); g = s.Year; mes = s.Month; }
            if (godina == null && mesec != null && new DateTime(g, mes, Math.Min(dn, DateTime.DaysInMonth(g, mes))) < baza.Date.AddMonths(-6)) g++;
            DateTime lok;
            try { lok = new DateTime(g, mes, Math.Min(dn, DateTime.DaysInMonth(g, mes)), sat ?? 0, minut ?? 0, 0); } catch { return (null, string.Join(" ", delovi)); }
            return (sat == null ? new DateTimeOffset(lok, Pomak(zona, lok)) : new DateTimeOffset(lok, Pomak(zona, lok)), string.Join(" ", delovi.Distinct()).Trim());
        }

        /// <summary>Mesto: reč(i) posle predloga (u/na/in/at/nach/bei/în/la/в/до) ili ispred „gr.“/„station“; inače poznata granična mesta.</summary>
        /// <summary>v3.1 (3.0.6 tačka 5.2): mađarski i nemački nazivi mesta → naziv u šifarniku („Szabadka“ → Subotica, „Hidasnémeti“, „Rajka“).</summary>
        internal static readonly Dictionary<string, string> NaziviMesta = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Szabadka"] = "Subotica", ["Maria-Theresiopel"] = "Subotica", ["Újvidék"] = "Novi Sad", ["Ujvidek"] = "Novi Sad", ["Neusatz"] = "Novi Sad",
            ["Belgrád"] = "Beograd", ["Belgrad"] = "Beograd", ["Nagybecskerek"] = "Zrenjanin", ["Versec"] = "Vršac", ["Werschetz"] = "Vršac",
            ["Hidasnemeti"] = "Hidasnémeti", ["Hidasnémeti"] = "Hidasnémeti", ["Rajka"] = "Rajka", ["Kelebija"] = "Kelebia", ["Kelebia"] = "Kelebia",
        };

        internal static string Mesto(string t)
        {
            var mz = Mesto0(t);
            return NaziviMesta.TryGetValue(mz, out var x) ? x : mz;
        }

        // v3.3.4 (registar R-E320, „Voz za Zvornik kasni, stojimo u stanici Beograd ranžirna.“): trenutna pozicija voza („stojimo u …“, „is standing at …“)
        // ima prednost nad odredištem i ostalim mestima u rečenici; naziv stanice sme da ima nastavak malim slovom („ranžirna“, „teretna“)
        private static readonly Regex TrenutnaPozicija = new Regex(@"(?i:\b(?:stojimo|stoji|stoje|nalazimo se|nalazi se|trenutno (?:smo|je|su)|is standing|are standing|is stopped|is waiting|are waiting|currently(?: standing)?|steht|stehen)\b)\s+"
            + @"(?:(?i:u|na|in|at|im|bei|kod)\s+)?(?:(?i:stanici|station|kolodvoru|Bahnhof|állomáson)\s+)?(?<m>\p{Lu}[\p{L}\-]+(?:\s+(?:ranžirna|ranzirna|teretna|putnička|putnicka|glavna|varoš|varos|gr\.|granica|\p{Lu}[\p{L}\-]+))?)", RegexOptions.Compiled);

        private static string Mesto0(string t)
        {
            var mp = TrenutnaPozicija.Match(t ?? "");
            if (mp.Success) return mp.Groups["m"].Value.Trim();
            // v3.0 (odluka 18.11.): „Arrival station of train: Prahovo“, „Stanica: Subotica“ – mesto je posle dvotačke
            var md = Regex.Match(t, @"(?i)\b(?:station|stanica|stanice|Bahnhof|állomás|gara|place|mesto)\b[^:\n]{0,40}:\s*(?<m>\p{L}[\p{L}\-]+(?:\s+(?:gr\.|granica|\p{Lu}[\p{L}\-]+))?)");
            if (md.Success && char.IsUpper(md.Groups["m"].Value[0])) return md.Groups["m"].Value.Trim();
            // registar R-L137 (UID 1504 „ETD Radinac: 01.12.2026. 02:00“): mesto odmah iza ETA/ETD, ispred datuma/vremena
            // v3.3.6 (K5d, UID 2059 „ETD Niš ranžirna: 03.12. 20:00“): stanica od dve reči (nastavak malim slovom: ranžirna, teretna…)
            var me = Regex.Match(t, @"\bET[AD]\s*(?<m>\p{Lu}[\p{L}\-]+(?:\s+(?:gr\.|ranžirna|ranzirna|teretna|putnička|putnicka|glavna|varoš|varos|\p{Lu}[\p{L}\-]+))?)\s*[:\-–]?\s*\d");
            if (me.Success && !Regex.IsMatch(me.Groups["m"].Value, @"^(?:CET|CEST|EET|UTC|GMT|TRT|ETA|ETD|ID)$")) return me.Groups["m"].Value.Trim();
            var m = Regex.Match(t, @"(?:\b(?:u|na|in|at|to|nach|bei|ab|în|la|в|до|on)\s+)(?<m>\p{Lu}[\p{L}\-]+(?:\s+(?:gr\.|granica|border|Grenze|ranžirna|ranzirna|teretna|putnička|putnicka|glavna|varoš|varos|\p{Lu}[\p{L}\-]+))?)");
            if (m.Success && !Regex.IsMatch(m.Groups["m"].Value, @"^(Monday|Tuesday|Wednesday|Thursday|Friday|Saturday|Sunday|January|February|March|April|May|June|July|August|September|October|November|December|ETA|ETD|CET|UTC|The|We|I|KP|RS|SRB|ID)$")) return m.Groups["m"].Value.Trim();
            m = Regex.Match(t, @"(?<m>\b\p{Lu}[\p{L}\-]+)\s+(?:gr\.|granica|border|station|stanica|Bahnhof|állomás)", RegexOptions.IgnoreCase);
            if (m.Success) return m.Groups["m"].Value.Trim();
            // v3.3.6 (D4, UID 1992 „574663 Stamora M – Carpinis … Arrived Carpinis 21:54/02.12.“): mesto odmah iza „Arrived“ ima prednost nad relacijom
            m = Regex.Match(t, @"\b(?i:arrived|angekommen in|a sosit (?:la|în))\s+(?<m>\p{Lu}[\p{L}\-]+)(?=\s*[\d,.;(]|\s*$)");
            if (m.Success) return m.Groups["m"].Value.Trim();
            // v3.3.6 (D4): mesto van naše mreže (RO) se upisuje kao tekst – događaj bez mesta se ne upisuje
            m = Regex.Match(t, @"(?i)\b(Szabadka|Hidasn[ée]meti|Rajka|Subotica|Kelebija|Kelebia|Šid|Sid|Tovarnik|Dimitrovgrad|Dragoman|Vršac|Vrsac|Stamora Moravita|Stamora|Carpini[sș]|Busca|Preševo|Presevo|Tabanovci|Zvornik|Brasina|Prijepolje|Bogojevo|Erdut|Constanta|Constanța|Kapikule|Svilengrad|Kalotina|Zmajevo|Prahovo|Bor|Vreoci|Novi Sad|Beograd|Ruma|Futog)\b");
            return m.Success ? m.Value : "";
        }

        /// <summary>Rečnik izraza po jeziku i tipu iz skupa mailova: (jezik, tip, izraz) → broj pojavljivanja (2.10 – početni rečnik iz arhive).</summary>
        public static List<(string jezik, string tip, string izraz, int broj)> RecnikIz(IEnumerable<Dogadjaj> dogadjaji) =>
            dogadjaji.GroupBy(d => (d.Jezik, d.Tip, izraz: d.Izraz.ToLowerInvariant())).Select(g => (g.Key.Jezik, g.Key.Tip, g.Key.izraz, g.Count()))
                .OrderBy(x => x.Item1, StringComparer.Ordinal).ThenBy(x => x.Item2, StringComparer.Ordinal).ThenByDescending(x => x.Item4).ToList();
    }
}
