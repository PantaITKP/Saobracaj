using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Saobracaj.Agent.CimProvera.Baza
{
    /// <summary>
    /// v3.3.4 (B): jedna strana para – dolazak (grupa 1) ili odlazak (grupa 2), bilo da je to voz iz tekućeg maila ili posao iz baze.
    /// </summary>
    internal sealed class StranaPara
    {
        public int? Id;
        /// <summary>1 = dolazak, 2 = odlazak.</summary>
        public int Grupa;
        public List<string> Kola = new List<string>();
        /// <summary>Broj kola grupe (iz lista ili posla) kada brojevi kola nisu poznati.</summary>
        public int BrojKola;
        /// <summary>Dolazak: primalac (r4 / CIT 7 Box 4); odlazak: pošiljalac (r1).</summary>
        public int? Partner;
        public string Ponuda = "";
        /// <summary>ID najave iz naslova („ID 313“) – isti ID je jak znak, različit je neutralan.</summary>
        public HashSet<string> Ids = new HashSet<string>();
        /// <summary>Ključevi oznake voza (<see cref="UpisUBazu.KljuceviPara(string)"/>).</summary>
        public HashSet<string> Oznake = new HashSet<string>();
        /// <summary>Brojevi voza sa oznakom prazan/pun („279E“, „288F“) ili bez nje („269“).</summary>
        public HashSet<string> Vozovi = new HashSet<string>();
        /// <summary>Odlazak: r15 „Vlak br. 281 / 30 vagona“ – natovaren voz je nastao od praznog voza tog broja (broj, broj kola).</summary>
        public List<(string broj, int kola)> VlakR15 = new List<(string, int)>();
        /// <summary>Datum dokumenta grupe (dolazak: najkasniji, odlazak: najraniji).</summary>
        public DateTime? Datum;
        /// <summary>v3.3.14 (B2, O4 15.12.): datum dolaska po poslednjem dokumentu grupe (spisak drugog dela voza) – za razmak dana; null = isto kao Datum.</summary>
        public DateTime? DatumPoslednji;
        /// <summary>v3.3.4 (B3): dolazak „NNNE“ za koji već postoji posao sa odlaskom „NNNF“ – povratak praznih (sledeći obrt); null = nije.</summary>
        public string PovratakVoza;
        /// <summary>v3.6.0 (A16 N43): referenca posla / lista (dolazak – „Budamar Coal 15“).</summary>
        public string Referenca = "";
        /// <summary>v3.6.0 (A16 N43): odlazak – oznake „ex &lt;voz&gt;“ iz r8 („ex Budamar Coal 21“): imenuju dolazak kome povratak pripada.</summary>
        public List<string> Ex = new List<string>();
    }

    /// <summary>v3.3.4 (B): ocena para – znaci i sukobi po istim pravilima u oba prolaza (za vreme upisa i posle upisa maila).
    /// v3.3.7 (pravilo para 1.1.1, odluka 8.12.): odlučuju ista kola (≥ 80 %) uz istu Stanica2; oznaka voza, referenca, ID najave i r15 su samo potvrda
    /// (ne spajaju sami i ne razdvajaju par). Kada kola nisu poznata, nema spajanja – samo predlog para + INTERNO.</summary>
    internal sealed class OcenaPara
    {
        public List<string> Znaci = new List<string>();
        public List<string> Sukobi = new List<string>();
        /// <summary>v3.3.7: znaci koji su samo potvrda (oznaka voza, ID najave, r15, ista prepiska) – ne odlučuju.</summary>
        public List<string> Potvrde = new List<string>();
        /// <summary>v3.3.7 (1.2): napomene uz spajanje (npr. razmak dolaska i odlaska veći od prozora šatla – „razmak N dana – proveriti“).</summary>
        public List<string> Napomene = new List<string>();
        /// <summary>„isti“, „deljenje“, „razliciti“, „nepoznato“ (<see cref="UpisUBazu.OdlukaPoKolima"/>).</summary>
        public string OdlukaKola = "nepoznato";
        public double Udeo = -1;
        public string OpisKola = "";
        /// <summary>v3.3.7: jak znak = samo ista kola (≥ 80 %) – 1.1.1.</summary>
        public bool Jak;
        /// <summary>v3.3.7: odlučujući znak bez kola – partner (primalac dolaska = pošiljalac odlaska) ili ista ponuda, kada kola jedne strane nisu poznata.</summary>
        public bool OdlucujeBezKola;
        /// <summary>v3.3.7 (1.1.1 „poklapanje vagona &gt; 80 %“): spaja samo ista kola; partner, ponuda, oznaka, ID i r15 bez poznatih kola su predlog (INTERNO).</summary>
        public bool Spoji => Sukobi.Count == 0 && OdlukaKola != "deljenje" && OdlukaKola != "razliciti" && Jak;
        /// <summary>v3.3.7: ima samo potvrde (oznaka, ID, r15, prepiska) bez kola i bez sukoba – predlog para + INTERNO, ne spajanje.</summary>
        public bool SamoPotvrda => !Spoji && Sukobi.Count == 0 && OdlukaKola != "deljenje" && OdlukaKola != "razliciti" && Znaci.Count > 0;
    }

    internal sealed partial class UpisUBazu
    {
        /// <summary>
        /// v3.3.4 (B1–B4), v3.3.7 (pravilo para 1.1.1, korisnik 8.12.): jedna funkcija ocene para dolazak + odlazak oko iste Stanice2 (Stanicu2 proverava pozivalac).
        /// Odlučuju ista kola (≥ 80 %); kada kola jedne strane nisu poznata, partner, ponuda i potvrde daju samo predlog para (INTERNO).
        /// Oznaka voza, ID najave, r15 „Vlak br. X / N vagona“ i ista prepiska su samo potvrda – ne spajaju sami i ne razdvajaju par (ukinuto B12 i
        /// „različita oznaka imenovanog voza“). Sukobi: kola pretežno različita ili delimično ista (deljenje); dolazak istih kola posle odlaska (sledeći
        /// obrt – evidencija u vremenu); povratak istog voza „279E“ posle „279F“ samo kada datumi nisu poznati; povratak praznih bez istih kola.
        /// Razmak dolaska i odlaska veći od prozora šatla nije sukob – napomena „razmak N dana – proveriti“ (1.2).
        /// Čista funkcija (bez baze) – koriste je ParGrupa (za vreme upisa) i ProveriParove (posle upisa maila, noćna provera).
        /// </summary>
        internal static OcenaPara OceniPar(StranaPara dol, StranaPara odl, bool istaPrepiska = false, Func<int, string> nazivPartnera = null)
        {
            var o = new OcenaPara();
            var kd = dol.Kola.Select(BrojKolaUic.Cifre).Where(x => x.Length > 0).Distinct().ToList();
            var ko = odl.Kola.Select(BrojKolaUic.Cifre).Where(x => x.Length > 0).Distinct().ToList();
            if (kd.Count > 0 && ko.Count > 0)
            {
                o.Udeo = UdeoIstihKola(kd, ko);
                var isti = (int)Math.Round(o.Udeo * Math.Min(kd.Count, ko.Count));
                o.OpisKola = isti + "/" + Math.Min(kd.Count, ko.Count) + " kola";
                // v3.3.7 (zlatni skup 9.12.: ex268 27 kola + CUV Vrbas – Slavonski Brod 1 kolo spojeni – „1/1 kola“): kada je jedna strana manja od
                // polovine druge, udeo se računa prema većoj strani (CUV jednih kola nije odlazak voza od 27 kola)
                var veca = Math.Max(kd.Count, ko.Count);
                if (Math.Min(kd.Count, ko.Count) * 2 < veca)
                {
                    o.Udeo = (double)isti / veca;
                    o.OpisKola = isti + "/" + veca + " kola";
                }
            }
            o.OdlukaKola = OdlukaPoKolima(kd.Count, ko.Count, Math.Max(0, o.Udeo));
            if (o.Udeo >= 0.8) { o.Znaci.Add(o.OpisKola); o.Jak = true; }
            // v3.3.7 (K28): partner se navodi samo kada je stvarno isti (oba poznata)
            if (dol.Partner.HasValue && odl.Partner.HasValue && dol.Partner == odl.Partner)
            {
                o.Znaci.Add("primalac dolaska = pošiljalac odlaska (" + (nazivPartnera?.Invoke(dol.Partner.Value) ?? dol.Partner.Value.ToString(CultureInfo.InvariantCulture)) + ")");
                o.OdlucujeBezKola = true;
            }
            if (dol.Ponuda.Length > 0 && dol.Ponuda == odl.Ponuda) { o.Znaci.Add("ponuda " + dol.Ponuda); o.OdlucujeBezKola = true; }
            // 1.1.1: isti ID najave, ista oznaka voza, r15 i prepiska su samo potvrda (različit ID je neutralan)
            void Potvrda(string z) { o.Znaci.Add(z); o.Potvrde.Add(z); }
            if (dol.Ids.Overlaps(odl.Ids)) Potvrda("ID najave " + string.Join("/", dol.Ids.Intersect(odl.Ids)) + " (potvrda)");
            var zajednicki = dol.Oznake.Intersect(odl.Oznake).ToList();
            if (zajednicki.Count > 0) Potvrda("oznaka voza " + zajednicki[0].Replace("|", "-").Replace("#", " ") + " (potvrda)");
            if (istaPrepiska) Potvrda("ista prepiska (potvrda)");

            // r15 odlaska „Vlak br. 281 / 30 vagona“ – natovaren voz je nastao od praznog voza tog broja: samo potvrda (1.2 – B12 ukinut, nikad sukob)
            var vozoviDol = new HashSet<string>(dol.Vozovi.Select(OsnovaVoza).Where(x => x.Length > 0));
            foreach (var oz in dol.Oznake) if (oz.Split('#') is var dd && dd.Length == 2 && Regex.IsMatch(dd[1], @"^\d{2,5}[EF]?$")) vozoviDol.Add(OsnovaVoza(dd[1]));
            foreach (var (broj, n) in odl.VlakR15)
                if (vozoviDol.Contains(OsnovaVoza(broj))) Potvrda("r15 odlaska: vlak br. " + broj + (n > 0 ? " / " + n + " vagona" : "") + " = voz dolaska (potvrda)");

            var oba = dol.Datum.HasValue && odl.Datum.HasValue;
            // B3 (šatl, 279E posle 279F): dolazak koji je povratak praznih posle već upisanog odlaska istog voza – bez istih kola nema para
            if (dol.PovratakVoza != null && !o.Jak)
                o.Sukobi.Add("dolazak " + dol.PovratakVoza + " je povratak praznih posle odlaska istog voza – za par su potrebna ista kola");
            // B3: dolazak „279E“ i odlazak „279F“ istog broja – samo kada datumi nisu poznati (sa datumima odlučuje redosled u vremenu)
            if (!oba)
                foreach (var vd in dol.Vozovi)
                    foreach (var vo in odl.Vozovi)
                        if (vd.EndsWith("E", StringComparison.Ordinal) && vo.EndsWith("F", StringComparison.Ordinal) && OsnovaVoza(vd) == OsnovaVoza(vo) && OsnovaVoza(vd).Length > 0)
                            o.Sukobi.Add("dolazak " + vd + " je povratak praznog voza posle odlaska " + vo + " – početak sledećeg obrta, ne grupa 1 tog posla");
            // 1.1.1 (evidencija u vremenu): dolazak istih kola koji stiže POSLE odlaska je početak sledećeg obrta
            if (oba && dol.Datum.Value.Date > odl.Datum.Value.Date && (o.Udeo >= 0.8 || o.Udeo < 0))
                o.Sukobi.Add("dolazak (" + dol.Datum.Value.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) + ") je posle odlaska (" + odl.Datum.Value.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) + ") – početak sledećeg obrta");
            // 1.2: prozori šatla više ne razdvajaju par – samo napomena
            // v3.3.14 (B2, O4): razmak se računa od poslednjeg dokumenta dolaska (voz u više delova)
            var dolRaz = (dol.DatumPoslednji ?? dol.Datum)?.Date;
            if (oba && dolRaz.HasValue && (odl.Datum.Value.Date - dolRaz.Value).TotalDays > ObrtDrugiDana)
                o.Napomene.Add("razmak " + (odl.Datum.Value.Date - dolRaz.Value).TotalDays.ToString("0", CultureInfo.InvariantCulture) + " dana između dolaska i odlaska – proveriti");
            if (o.OdlukaKola == "razliciti" && o.Znaci.Count > 0) o.Sukobi.Add("kola " + o.OpisKola + " – kola odlučuju (različiti poslovi)");
            // v3.6.0 (A16 N43 – 4217 „ex Budamar Coal 21“ → grupa 2 posla 3480 „Budamar Coal 15“, razmak 13 dana): oznaka „ex <voz>“ odlaska imenuje dolazak;
            // kada se ne slaže sa referencom dolaska, par se ne pravi automatski
            if (ExNeSlaze(odl.Ex, dol.Referenca) is string ex) o.Sukobi.Add(ex);
            // v3.6.0 (A16 N43): razmak veći od 7 dana – automatski par samo uz skoro sva ista kola (≥ 95 %); inače predlog + INTERNO.
            // Odluka 8.12. (#26 ukinut, K1) i potvrđeni parovi 1851 (8 dana) i 1931/4543 (13 dana) ostaju: tada je razmak napomena + INTERNO pri spajanju.
            if (oba && dolRaz.HasValue && (odl.Datum.Value.Date - dolRaz.Value).TotalDays > MaxRazmakParaDana && o.Udeo >= 0 && o.Udeo < MinUdeoKolaZaRazmak)
                o.Sukobi.Add("razmak " + (odl.Datum.Value.Date - dolRaz.Value).TotalDays.ToString("0", CultureInfo.InvariantCulture) + " dana > " + MaxRazmakParaDana
                    + " između dolaska i odlaska, a ista kola " + o.OpisKola + " (< 95 %) – nema automatskog para (v3.6.0 N43), proveriti");
            return o;
        }

        /// <summary>v3.6.0 (A16 N43): napomena posla sa oznakom „ex &lt;voz&gt;“ lista (čita je noćna provera para).</summary>
        internal const string PrefiksExVoza = "ex voza: ";

        /// <summary>v3.6.0 (A16 N43): oznake „ex voza: X“ iz napomene posla.</summary>
        internal static List<string> ExIzNapomene(string napomena) =>
            Regex.Matches(napomena ?? "", Regex.Escape(PrefiksExVoza) + @"(?<v>[^;\r\n]{1,40})").Cast<Match>().Select(x => x.Groups["v"].Value.Trim()).Distinct().ToList();

        /// <summary>v3.6.0 (A16 N43): najveći razmak dolaska i odlaska za automatski par (dana).</summary>
        internal const int MaxRazmakParaDana = 7;

        /// <summary>v3.6.0 (A16 N43): udeo istih kola uz koji razmak veći od <see cref="MaxRazmakParaDana"/> ostaje napomena (odluka 8.12., K1).</summary>
        internal const double MinUdeoKolaZaRazmak = 0.95;

        /// <summary>v3.6.0 (A16 N43): „ex Budamar Coal 21“ iz r8 → „Budamar Coal 21“; null kada r8 nema „ex“. Čista funkcija.</summary>
        internal static string ExIzR8(string r8)
        {
            // code-review 3.6.0: „ex“ mora biti posebna reč („EXPORT 2026“ nije „ex PORT 2026“)
            var m = Regex.Match(r8 ?? "", @"(?i)(?<![\p{L}\d])ex(?:\.\s*|\s+|(?=\d))(?<v>[\p{L}][\p{L}\- ]{0,30}?\s*\d{1,5}[EF]?|\d{2,5}[EF]?)(?![\d])");
            return m.Success ? Regex.Replace(m.Groups["v"].Value, @"\s+", " ").Trim() : null;
        }

        /// <summary>(reč, broj) oznake: „Budamar Coal 15“ → („COAL“, „15“), „279E“ → („“, „279“). Broj null kada ga nema.</summary>
        private static (string rec, string broj) DeloviOznake(string t)
        {
            var u = Slicnost.Osnovno(t ?? "").ToUpperInvariant();
            var m = Regex.Match(u, @"(?:(?<rec>[A-Z]{2,})[\s\-]*)?0*(?<b>\d{1,5})[EF]?\s*\.?\s*$");
            if (!m.Success) return ("", null);
            return (m.Groups["rec"].Value, m.Groups["b"].Value);
        }

        /// <summary>
        /// v3.6.0 (A16 N43): sukob kada oznaka „ex X“ odlaska i referenca dolaska imaju broj (i istu reč, ako je obe imaju), a brojevi se razlikuju; null = nema sukoba
        /// ili nije poznato. Čista funkcija.
        /// </summary>
        internal static string ExNeSlaze(IEnumerable<string> ex, string referencaDolaska)
        {
            // code-review 3.6.0: referenca ugovora/ponude („KP 42/26“, „RC 10/2026“) nije oznaka voza – nema poređenja
            if (Regex.IsMatch(referencaDolaska ?? "", @"\d\s*/\s*\d|(?i)^\s*(KP|RC|ponud)")) return null;
            var (rr, rb) = DeloviOznake(referencaDolaska);
            if (rb == null) return null;
            foreach (var e in (ex ?? Enumerable.Empty<string>()).Where(x => !string.IsNullOrWhiteSpace(x)))
            {
                var (er, eb) = DeloviOznake(e);
                if (eb == null) continue;
                if (er.Length > 0 && rr.Length > 0 && er != rr) continue;
                if (eb == rb) return null;
                return "odlazak „ex " + e + "“ imenuje drugi dolazak (referenca dolaska „" + referencaDolaska + "“) – nema automatskog para (v3.6.0 N43)";
            }
            return null;
        }

        /// <summary>v3.3.4 (B3): voz „NNNE“ iz zadatih brojeva za koji postoji drugi posao čija referenca je „NNNF“ (odlazak istog voza) – povratak praznih.</summary>
        private string PovratakVoza(IEnumerable<string> vozovi, int? osim)
        {
            foreach (var v in vozovi.Where(x => x.EndsWith("E", StringComparison.Ordinal)))
            {
                var f = OsnovaVoza(v) + "F";
                foreach (var r in Kolona("SELECT ISNULL(Referenca, '') FROM planiranje.tmpJobs WHERE Referenca LIKE @r AND ID <> @o" + Iz() + Aktivan(), "@r", "%" + OsnovaVoza(v) + "F%", "@o", osim ?? -1))
                    if (VozoviIzTeksta(r).Contains(f)) return v;
            }
            return null;
        }

        /// <summary>Imenovana oznaka voza za sukob: slovni deo nije VOZ/REF i broj nema oznaku prazan/pun (E/F).</summary>
        private static bool ImenovanaOznaka(string k)
        {
            var d = k.Split('#');
            if (d.Length != 2) return false;
            if (d[0] == "VOZ" || d[0] == "REF") return false;
            return !Regex.IsMatch(d[1], @"^\d+[EF]$");
        }

        /// <summary>
        /// v3.4.0 (A15, odluka korisnika 16.12. t. 11: „f oznaka punog, a e ili bez oznake prazan voz … izuzeci mogući“): status voza po oznaci – „pun“ (F),
        /// „prazan“ (E ili broj bez oznake), null kada tekst nije broj voza („SAD-HER 89“, „Coal 16“). Čista funkcija.
        /// </summary>
        internal static string StatusOznakeVoza(string oznaka)
        {
            var m = Regex.Match(NormOznaka(oznaka), @"^0*(\d{2,5})([EF])?$");
            if (!m.Success) return null;
            return m.Groups[2].Value == "F" ? "pun" : "prazan";
        }

        /// <summary>v3.4.0 (A15): oznaka voza iz tekstova (r8 / referenca, ime fajla) – prva sa oznakom E/F, inače prvi broj voza bez oznake; „“ kada je nema.</summary>
        internal static string OznakaVozaIzTeksta(IEnumerable<string> tekstovi)
        {
            // tekst koji je samo broj voza („287“, „287F“ – referenca posla, broj sa spiska) i brojevi iz teksta („Train no. 300F“)
            var sve = (tekstovi ?? Enumerable.Empty<string>()).SelectMany(t => Regex.IsMatch(t ?? "", @"^\s*\d{2,5}\s?[EFef]?\s*$")
                ? new[] { NormOznaka(t).TrimStart('0') } : VozoviIzTeksta(t).AsEnumerable()).ToList();
            return sve.FirstOrDefault(x => x.EndsWith("E", StringComparison.Ordinal) || x.EndsWith("F", StringComparison.Ordinal)) ?? sve.FirstOrDefault() ?? "";
        }

        /// <summary>
        /// v3.4.0 (A15): INTERNO kada status iz dokumenta (NHM 9921/9922 / prazna kola ili neto) protivreči oznaci voza; null kada se slažu ili nije poznato.
        /// Upis se ne menja. Čista funkcija.
        /// </summary>
        internal static string ProtivrecnostOznakeVoza(string oznaka, bool? dokumentPun, string osnov = null)
        {
            var st = StatusOznakeVoza(oznaka);
            if (st == null || !dokumentPun.HasValue) return null;
            var dok = dokumentPun.Value ? "pun" : "prazan";
            if (st == dok) return null;
            var n = NormOznaka(oznaka).TrimStart('0');
            var pravilo = n.EndsWith("F", StringComparison.Ordinal) ? "F = pun voz" : n.EndsWith("E", StringComparison.Ordinal) ? "E = prazan voz" : "bez oznake = prazan voz";
            return "oznaka voza " + n + " (" + pravilo + "), a dokument kaže " + dok + " voz" + (string.IsNullOrEmpty(osnov) ? "" : " (" + osnov + ")")
                   + " – upis nije menjan, proveriti (odluka 16.12. t. 11, A15).";
        }

        /// <summary>
        /// v3.4.0 (A15): C12 predlog „287“ ↔ „287F“ – različiti statusi po oznaci (bez oznake = prazan, F = pun) daju predlog samo kada dokument (spisak) kaže
        /// pun voz, a posao je F. Isti status ili oznaka koja nije broj voza – predlog ostaje kao do sada. Čista funkcija.
        /// </summary>
        internal static bool PredlogPoOznaciDozvoljen(string oznakaDokumenta, string oznakaPosla, bool? dokumentPun)
        {
            var a = StatusOznakeVoza(oznakaDokumenta); var b = StatusOznakeVoza(oznakaPosla);
            if (a == null || b == null || a == b) return true;
            return dokumentPun == true && b == "pun";
        }

        /// <summary>„279E“ → „279“, „0288F“ → „288“, „ex279“ → „279“.</summary>
        internal static string OsnovaVoza(string v)
        {
            var m = Regex.Match((v ?? "").ToUpperInvariant(), @"(\d{2,5})[EF]?$");
            return m.Success ? m.Groups[1].Value.TrimStart('0') : "";
        }

        /// <summary>
        /// v3.3.4 (B3): brojevi vozova iz reference i teksta („Train no: 279E“, „279F“, „288F“, „train no. 269“, „ex279“ – ex je voz iz kog su kola).
        /// </summary>
        internal static HashSet<string> VozoviIzTeksta(string tekst, bool saEx = false)
        {
            var t = Slicnost.Osnovno(tekst ?? "").ToUpperInvariant();
            var rez = new HashSet<string>(StringComparer.Ordinal);
            foreach (Match m in Regex.Matches(t, @"(?<![0-9])(\d{2,4})\s?([EF])(?![A-Z0-9])")) rez.Add(m.Groups[1].Value.TrimStart('0') + m.Groups[2].Value);
            foreach (Match m in Regex.Matches(t, @"(?<![A-Z0-9])(?:TRAIN|ZUG|VOZ|VOZA|VLAK|TRENO)\s*(?:NO|NR|BR|BROJ|N)?[\s.:#°]*(\d{2,4})([EF])?(?![\dA-Z/])"))
                rez.Add(m.Groups[1].Value.TrimStart('0') + m.Groups[2].Value);
            if (saEx) foreach (Match m in Regex.Matches(t, @"(?<![A-Z0-9])EX\s?(\d{2,4})(?![\d])")) rez.Add(m.Groups[1].Value.TrimStart('0'));
            return rez;
        }

        /// <summary>
        /// v3.3.4 (B4): r15 „Maršrutni voz br. 288 … Vlak br. 281 / 30 vagona“, „Vlak 136 / 27 vagona“ – (broj praznog voza, broj kola).
        /// </summary>
        internal static List<(string broj, int kola)> VlakIzR15(string r15)
        {
            var rez = new List<(string, int)>();
            var t = (r15 ?? "").ToUpperInvariant();
            foreach (Match m in Regex.Matches(t, @"(?<![A-ZŠĐČĆŽ])(?:VLAK|VOZ|TRAIN|ZUG)\s*(?:BR|NO|NR|BROJ)?[\s.:#]*(\d{2,5})\s*[/,;-]?\s*(\d{1,3})\s*(?:VAGON|VAG|KOLA|WAG|WG)"))
                rez.Add((m.Groups[1].Value.TrimStart('0'), int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture)));
            return rez;
        }
    }
}
