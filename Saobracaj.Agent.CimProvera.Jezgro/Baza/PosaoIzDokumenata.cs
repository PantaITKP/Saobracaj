using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Agent.CimProvera.Pravila;
using Saobracaj.Agent.CimProvera.Prilozi;

namespace Saobracaj.Agent.CimProvera.Baza
{
    /// <summary>Poreklo jedne vrednosti (red u planiranje.tmpJobsPolje).</summary>
    internal sealed class PoljePorekla
    {
        public string Kolona = "";
        public object Vrednost;
        public string Tekst = "";
        public string Rubrika = "";
        public int Pouzdanost = 100;
        public string Kandidati = "";
        /// <summary>Fajl dokumenta iz kog je vrednost (za DokumentID).</summary>
        public string Fajl = "";
    }

    /// <summary>Vrednosti posla (kolone planiranje.tmpJobs) sa poreklom, izvedene iz tovarnog lista i/ili spiska kola.</summary>
    internal sealed class PodaciPosla
    {
        public readonly Dictionary<string, object> V = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        public readonly List<PoljePorekla> Poreklo = new List<PoljePorekla>();
        /// <summary>Napomene za istoriju (npr. „Broj kola u r21 (26) ne odgovara spisku kola (28)“).</summary>
        public readonly List<string> Napomene = new List<string>();
        public string KljucPosiljke;
        public string BrojVoza = "";
        /// <summary>v3.6.0 (A16 N43): „ex &lt;voz&gt;“ iz r8 lista povratka („ex Budamar Coal 21“) – imenuje dolazak; upisuje se i u napomenu posla („ex voza: …“).</summary>
        public string ExVoza = "";
        /// <summary>v3.3.4 (B4): r15 „Vlak br. 281 / 30 vagona“ – prazan voz od kog je nastao natovaren (broj, broj kola).</summary>
        public List<(string broj, int kola)> VlakR15 = new List<(string, int)>();
        /// <summary>12-cifreni brojevi kola iz tovarnog lista (r18/r21) – za povezivanje spiska.</summary>
        public List<string> Kola = new List<string>();
        /// <summary>r62 za stavke teretnice (Dokument = broj otpravljanja).</summary>
        public string BrojOtpravljanja = "";
        // v2.9.1: podaci lista za spajanje kopija i vozova (jedan voz = jedan posao)
        public string Obrazac = "";
        /// <summary>Pošiljalac (r1) i primalac (r4), normalizovani nazivi.</summary>
        public string Posiljalac = "", Primalac = "";
        /// <summary>v3.3.1 (C): značajne reči r1 / r4 (veza overene verzije i kopije bez r62) i MRN iz r99/r9.</summary>
        public string R1Znaci = "", R4Znaci = "";
        public List<string> Mrn = new List<string>();
        /// <summary>v3.3.1 (C): svi brojevi iz r25 (samo cifre, ≥ 1000; npr. „270,370 / 40,000 / 310,370“ → 270370, 40000, 310370) – znak r25 kopije lista.</summary>
        public List<long> R25Brojevi = new List<long>();
        public bool Polazi, Zavrsava;
        /// <summary>Prazna kola (CUV, NHM 9921/9922).</summary>
        public bool Prazna;
        /// <summary>NHM grupa (4 cifre) lista.</summary>
        public string Nhm4 = "";
        /// <summary>Ostale NHM grupe u istom listu („3105 ×5, 2106 ×5“).</summary>
        public string OstaliNhm = "";
        /// <summary>Mase lista u kg (null = nije navedeno).</summary>
        public double? NetoKg, TaraKg, BrutoKg;
        /// <summary>Grupe sa spiska (NHM, prazna, brojevi kola) – za raspodelu teretnice po grupama posla.</summary>
        public List<(string nhm, bool prazna, List<string> kola)> Grupe = new List<(string, bool, List<string>)>();
        /// <summary>v3.0.1 (3.2): mase spiska nisu usklađene same sa sobom – nisu upisane (važe mase iz tovarnog lista).</summary>
        public bool SpisakNeuskladjen;
        /// <summary>v3.1: interne napomene upisa (INTERNO u izveštaju i ANALIZA.md), npr. „uputna stanica … nije u šifarniku“.</summary>
        public List<string> Interno = new List<string>();
        /// <summary>
        /// v3.1 (3.0.6 tačke 4.3 i 4.5): spisak nije potpun – nekim (natovarenim) kolima fali tara ili neto, ili zbir stavki ≠ red „Ukupno“
        /// (redovi nisu svi pročitani). Kada je r25 usklađen sam sa sobom, važe sve tri mase iz r25 i broj kola iz tovarnog lista.
        /// </summary>
        public bool SpisakNepotpun;
        public string OpisNepotpunog = "";
        /// <summary>v3.0.1 (3.5): veza iz dosijea (raniji mail sa istim listom, „UID 46“) i da li je ovo overena verzija već upisanog lista.</summary>
        public string DosijeVeza;
        public bool OverenaVerzija;
        /// <summary>v3.0.2 (4): CIT 18 – otkačena kola (napomena uz posao originalne pošiljke).</summary>
        public bool Cit18;
        /// <summary>
        /// v3.2 (tačka 2): grupa posla po smeru – 1 = dolazak (Stanica1 → Stanica2), tranzit ili domaći; 2 = odlazak (Stanica2 → Stanica3).
        /// VrstaLista: DOLAZAK, ODLAZAK, TRANZIT, DOMACI.
        /// </summary>
        public int Smer = 1;
        public string VrstaLista = "";
        /// <summary>v3.2 (2.3): datum iz dokumenta (r29, pa r16) – grupa 2 mora da kreće posle grupe 1.</summary>
        public DateTime? Datum;

        public void Postavi(string kolona, object v, string tekst, string rubrika, int pouzdanost = 100, string kandidati = "", string fajl = "")
        {
            // v3.3.5 (B10, odluka korisnika 2.12.): Bor (55) i Bor teretna (56) su za Stanica2 isti čvor – kola uđu prazna u Bor, a puna odlaze iz Bor teretne;
            // upisuje se Bor teretna (56). Uputna/otpravna ostaju kako piše na listu.
            if (string.Equals(kolona, "Stanica2ID", StringComparison.OrdinalIgnoreCase) && v is int s2 && s2 == UpisUBazu.BorStanica)
            { v = UpisUBazu.BorTeretna; tekst = (tekst ?? "") + " (Bor → Bor teretna, isti čvor)"; }
            V[kolona] = v;
            Poreklo.RemoveAll(x => string.Equals(x.Kolona, kolona, StringComparison.OrdinalIgnoreCase));
            Poreklo.Add(new PoljePorekla { Kolona = kolona, Vrednost = v, Tekst = Skrati(tekst, 1000), Rubrika = rubrika, Pouzdanost = Math.Max(0, Math.Min(100, pouzdanost)), Kandidati = Skrati(kandidati, 1000), Fajl = fajl });
        }

        public void Postavi(string kolona, Pogodak p, string rubrika, string fajl)
        {
            var tekst = p.Tekst + (p.Napomena.Length > 0 ? " [" + p.Napomena + "]" : "");
            Postavi(kolona, p.Id, tekst, rubrika, p.Id.HasValue ? p.Pouzdanost : 0, p.Kandidati, fajl);
        }

        internal static string Skrati(string s, int n) => string.IsNullOrEmpty(s) ? "" : s.Length <= n ? s : s.Substring(0, n - 1) + "…";
    }

    /// <summary>Jedan prevoznik iz r13/r57/r58a sa deonicom.</summary>
    internal sealed class PrevoznikNaPutu
    {
        public string Uic = ""; public string Naziv = ""; public string Deonica = "";
        public string Od => Delovi().od; public string Do => Delovi().@do;
        private (string od, string @do) Delovi()
        {
            var d = Regex.Replace(Deonica ?? "", @"\s+", " ").Trim();
            // „PANČEVO GLAVNA (U.M. PANČEVO VAROŠ)-ŠID/TOVARNIK“ – crtica van zagrada
            var bez = Regex.Replace(d, @"\([^)]*\)?", m => new string('_', m.Length));
            var i = bez.LastIndexOf('-');
            if (i < 0) i = bez.LastIndexOf('–');
            return i <= 0 ? (d, "") : (d.Substring(0, i).Trim(), d.Substring(i + 1).Trim());
        }
        public override string ToString() => Uic + " " + Naziv + " [" + Deonica + "]";
    }

    /// <summary>
    /// v2.9.0: tovarni list CIM/CUV (+ spisak kola) → vrednosti posla (tačka 3.1). Bez baze: šifre daje <see cref="Poklapanje"/>.
    /// Deonica KP: iz r13 (13.3 redosled prevoznika, 13.4 granični prelazi) i r57 (deonice); KP = 3212. Kada voz polazi iz Srbije,
    /// PreuzimaOd = pošiljalac i Stanica1 = otpravna; kada se završava u Srbiji, PredajeOperateru = primalac i Stanica3 = uputna;
    /// na predaji između prevoznika upisuje se granična stanica „X gr.“ (kada postoji).
    /// </summary>
    internal static class PosaoIzDokumenata
    {
        /// <summary>
        /// v3.2 (provera 24.11., tačka 12): r58a (ugovorni prevoznik) je KP – šifra 3212 (u polju šifre ili u tekstu) ili naziv KP – i pročitana
        /// je pouzdano (popunjena, pouzdanost ≥ 0,85; API vrednost prihvaćena po pravilima 17.0a ima istu pouzdanost).
        /// </summary>
        /// <summary>
        /// v3.2.1 (tačka 6): UIC šifra platioca iz r7 – „UIC 3154“ / „UIC3154“ u nazivu ili zapisu, pa samostalan četvorocifren broj u nazivu („INRAIL 3128“).
        /// Nikad UIC KP-a (3212). Prazno ako nema.
        /// </summary>
        internal static string UicPlatioca(string naziv, string zapis, string kpUic)
        {
            foreach (var t in new[] { naziv, zapis })
            {
                foreach (Match m in Regex.Matches(t ?? "", @"(?i)\bUIC\s*[:#.]?\s*(\d{4})(?!\d)"))
                    if (m.Groups[1].Value != kpUic) return m.Groups[1].Value;
            }
            foreach (Match m in Regex.Matches(naziv ?? "", @"(?<![\d/.\-])(\d{4})(?![\d/.\-])"))
                if (m.Groups[1].Value != kpUic && !Regex.IsMatch(m.Groups[1].Value, @"^(19|20)\d{2}$")) return m.Groups[1].Value;
            return "";
        }

        internal static bool KpPoR58a(UgovorniPrevoznik r58, PraviloKp kp, string kpUic)
        {
            if (r58 == null || r58.Status != StatusRubrike.Popunjeno || r58.Pouzdanost < 0.85) return false;
            if (Regex.Replace(r58.Sifra ?? "", @"\D", "") == kpUic) return true;
            var t = string.Join(" ", new[] { r58.Sifra, r58.Naziv, r58.Tekst }.Where(x => !string.IsNullOrWhiteSpace(x)));
            if (Regex.IsMatch(kp?.OcrIspravka(t) ?? t, @"(?<!\d)" + Regex.Escape(kpUic) + @"(?!\d)")) return true;
            return kp != null && kp.PominjeNaziv(t);
        }

        public static readonly string[] Kolone =
        {
            "PlatilacID", "OrganizatorID", "TipPrevozaID", "OtpravnaID", "UputnaID", "Status", "PreuzimaOdID", "PredajeOperateruID", "Stanica1ID", "Stanica2ID", "Stanica3ID", "ETD",
            "NHM1", "Bruto1", "BrojKola1", "Duzina1", "Neto1", "RIDBroj1", "OMBroj1", "NHM2", "Bruto2", "BrojKola2", "Duzina2", "Neto2", "RIDBroj2", "OMBroj2",
            "SerijaKola1", "SerijaKola2", "KljucPosiljke", "Referenca", "BrojPonude", "ImaGreske", "KPTovarniList", "PredajePartneruID", "Tara1", "Tara2",
            // v3.2 (tačka 2.2, OP_922)
            "VrstaPosla", "StanjeGrupe1", "StanjeGrupe2",
            // v3.3.0 (H3, OP_928): pošiljalac (r1) i primalac (r4) po grupi – Partnerji.PaSifra
            "PosiljalacID1", "PosiljalacID2", "PrimalacID1", "PrimalacID2",
            // v3.3.14.1 (B1/B2, OP_932): utovarno mesto po pravcu
            "UtovarnoMesto1ID", "UtovarnoMesto2ID", "UtovarnoMesto1Tekst", "UtovarnoMesto2Tekst",
        };

        /// <summary>v3.3.14.1 (OP_932): kolone utovarnog mesta po pravcu – bez njih u bazi se ne upisuju.</summary>
        public static readonly string[] KoloneUtovarnogMesta = { "UtovarnoMesto1ID", "UtovarnoMesto2ID", "UtovarnoMesto1Tekst", "UtovarnoMesto2Tekst" };

        /// <summary>v3.3.0 (H3): kolone pošiljaoca i primaoca po grupi (OP_928) – bez njih u bazi se ne upisuju.</summary>
        public static readonly string[] KolonePartnera = { "PosiljalacID1", "PosiljalacID2", "PrimalacID1", "PrimalacID2" };

        /// <summary>Kolone koje spisak kola menja (prednost nad zbirnim podacima tovarnog lista).</summary>
        public static readonly string[] KoloneSpiska =
            { "NHM1", "Bruto1", "BrojKola1", "Duzina1", "Neto1", "Tara1", "OMBroj1", "SerijaKola1", "NHM2", "Bruto2", "BrojKola2", "Duzina2", "Neto2", "Tara2", "OMBroj2", "SerijaKola2" };

        private static string T(Rubrika r) => r == null ? "" : Regex.Replace(r.Tekst ?? "", @"[ \t]+", " ").Trim();

        /// <summary>
        /// v3.2 (tačka 2.1): smer lista i stanice grupe. Dolazak/odlazak praznu stranu ostavljaju NULL (popunjava je druga grupa, nije greška).
        /// Stanica2 dolaska je uputna, odlaska utovarno mesto (st2) ili otpravna; tranzit i domaći nemaju Stanicu2.
        /// </summary>
        internal static void PrimeniSmer(PodaciPosla p, bool polazi, bool zavrsava, Pogodak otp, Pogodak up, Pogodak st2, string fajl)
        {
            PoljePorekla Po(string k) => p.Poreklo.FirstOrDefault(x => x.Kolona == k);
            void Prazno(string k, string zasto) { p.Postavi(k, null, zasto, "grupa", 100, "", fajl); }
            if (!polazi && zavrsava)
            {
                p.Smer = 1; p.VrstaLista = "DOLAZAK";
                if (st2 != null && st2.Id.HasValue) { /* v3.4.0 (A14): samo „u.m. Y“ – Stanica2 = Y već upisana */ }
                else if (up?.Id != null) p.Postavi("Stanica2ID", up, "r10/r12 (dolazak: uputna stanica = Stanica2)", fajl);
                Prazno("Stanica3ID", "dolazak (grupa 1) – Stanica3 je iz grupe 2 (odlazak)");
            }
            else if (polazi && !zavrsava)
            {
                p.Smer = 2; p.VrstaLista = "ODLAZAK";
                if (st2 != null && st2.Id.HasValue) { /* utovarno mesto (u.m.) već upisano kao Stanica2 */ }
                else if (otp?.Id != null) p.Postavi("Stanica2ID", otp, "r16 (odlazak: otpravna stanica = Stanica2)", fajl);
                Prazno("Stanica1ID", "odlazak (grupa 2) – Stanica1 je iz grupe 1 (dolazak)");
            }
            else if (!polazi && !zavrsava)
            {
                p.Smer = 1; p.VrstaLista = "TRANZIT";
                if (Po("Stanica2ID")?.Vrednost == null) p.V["Stanica2ID"] = null;
            }
            else
            {
                p.Smer = 1; p.VrstaLista = "DOMACI";
                // domaći: Stanica1 = otpravna, Stanica3 = uputna (već tako), Stanica2 samo utovarno mesto
            }
        }

        /// <summary>
        /// v3.2.3 (A3): da li je oznaka broj ponude iz tabele ponuda KP (dbo.Ponudba.PonStPon – ceo broj). Oznaka koja nije ceo broj (broj ugovora
        /// „42-0003-26“) nikad nije ponuda KP. Vraća stanje i razlog za INTERNO.
        /// </summary>
        internal static (Ponude.Stanje stanje, string zasto) PonudaUTabeli(string oznaka)
        {
            var t = (oznaka ?? "").Trim();
            if (!Regex.IsMatch(t, @"^\d{1,6}$") || !int.TryParse(t, out var n) || n <= 0)
                return (Ponude.Stanje.NijeNadjena, "nije broj ponude KP (nije ceo broj – verovatno broj ugovora ili druga oznaka)");
            var r = Ponude.Nadji(n);
            switch (r.Stanje)
            {
                case Ponude.Stanje.Nadjena: return (r.Stanje, "");
                case Ponude.Stanje.NijeNadjena: return (r.Stanje, "nije u tabeli ponuda KP");
                default: return (r.Stanje, "nije proveren – tabela ponuda nedostupna");
            }
        }

        /// <summary>v3.2.3 (A1): stanica je pročitana (pouzdanost ≥ 85) i u Srbiji.</summary>
        internal static bool PouzdanoUSrbiji(Poklapanje pk, Pogodak st) =>
            st != null && st.Id.HasValue && st.Pouzdanost >= 85 && pk.DrzavaStanice(st.Id.Value) == "SRB";

        /// <summary>
        /// v3.2.3 (A1): smer po prevoznom putu (r57/r13) – put počinje van Srbije (deonica KP počinje graničnim prelazom, postoji prevoznik pre KP-a,
        /// ili prvi prevoznik nije srpski) / završava se van Srbije (deonica KP se završava graničnim prelazom, postoji prevoznik posle KP-a, ili
        /// poslednji prevoznik nije srpski).
        /// </summary>
        private static (bool dolazak, bool odlazak) SmerPoPutu(Poklapanje pk, List<PrevoznikNaPutu> put, int iKp, Pogodak kodOd, Pogodak kodDo)
        {
            bool Strani(PrevoznikNaPutu x) { var z = DrzaveDeonice(pk, x); return z != null && z.Length > 0 && !z.Contains("SRB"); }
            var pocinjeVan = (kodOd?.Id != null && pk.JeGranicna(kodOd.Id.Value)) || iKp > 0 || (put.Count > 0 && Strani(put[0]));
            var zavrsavaVan = (kodDo?.Id != null && pk.JeGranicna(kodDo.Id.Value)) || (iKp >= 0 && iKp + 1 < put.Count) || (put.Count > 0 && Strani(put[put.Count - 1]));
            return (pocinjeVan, zavrsavaVan);
        }

        /// <summary>
        /// v3.2.3 (A1): vrsta lista kada otpravna i uputna izgledaju kao srpske. DOMACI samo kada su obe pouzdano u Srbiji; inače odlučuje prevozni put
        /// (počinje van Srbije → dolazak, završava se van → odlazak, oba → tranzit). Nepouzdana stanica bez dokaza sa puta: domaći + INTERNO.
        /// Vraća vrstu i INTERNO napomenu (null kada nema šta da se proveri).
        /// </summary>
        internal static (string vrsta, string napomena) DomaciIliSmer(bool otpravnaPouzdana, bool uputnaPouzdana, bool putPocinjeVan, bool putZavrsavaVan)
        {
            if (otpravnaPouzdana && uputnaPouzdana) return ("DOMACI", null);
            var dolazak = !otpravnaPouzdana && putPocinjeVan;
            var odlazak = !uputnaPouzdana && putZavrsavaVan;
            if (dolazak && odlazak) return ("TRANZIT", "Otpravna i uputna nisu pouzdano pročitane, a prevozni put počinje i završava se van Srbije – posao je tranzit, ne domaći; proveriti");
            if (dolazak) return ("DOLAZAK", "Otpravna nije pouzdano pročitana, a prevozni put počinje van Srbije – posao je dolazak, ne domaći; proveriti");
            if (odlazak) return ("ODLAZAK", "Uputna nije pouzdano pročitana, a prevozni put se završava van Srbije – posao je odlazak, ne domaći; proveriti");
            return ("DOMACI", (otpravnaPouzdana ? "Uputna" : uputnaPouzdana ? "Otpravna" : "Otpravna i uputna") + " nije pouzdano pročitana (domaći posao po šifri/zemlji, bez dokaza sa prevoznog puta) – proveriti vrstu posla");
        }

        /// <summary>v3.2 (2.3): datum dokumenta – r29 (mesto i datum ispostavljanja), pa r16 (preuzimanje). null = nije pročitan.</summary>
        internal static DateTime? DatumDokumenta(CimList c)
        {
            foreach (var t in new[] { c.R29?.Datum, c.R16?.Datum })
                if (DateTime.TryParseExact(t ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && d.Year > 2000) return d;
            return null;
        }

        /// <summary>
        /// v3.2 (tačka 1): broj kola iz opisa robe / kola kada nema reči „kola/wagons“: „32 Uagps“ (broj + serija kola UIC), „20 empty x CD Cargo
        /// railway owned wagon“, „18 praz.“, „24 leere Wagen“. 0 = nije nađeno.
        /// </summary>
        /// <summary>v3.3.7 (K5, UID 2638): u redu „Ukupno“ su neto i tara zamenjeni u odnosu na zbir stavki (± 0,5 %).</summary>
        internal static bool UkupnoZamenjeno(double? ukNetoKg, double? ukTaraKg, double? zbirNetoKg, double? zbirTaraKg, int brojKola = 0)
        {
            if (!(ukNetoKg > 0 && ukTaraKg > 0 && zbirNetoKg > 0 && zbirTaraKg > 0)) return false;
            bool Isto(double a, double b, double t = 0.005) => Math.Abs(a - b) <= t * Math.Max(a, b);
            if (!Isto(ukNetoKg.Value, ukTaraKg.Value) && Isto(ukNetoKg.Value, zbirTaraKg.Value) && Isto(ukTaraKg.Value, zbirNetoKg.Value)) return true;
            // v3.3.14 (D7, UID 3805 Selecta, OCR – R-L468): „Ukupno: tara 975,225 t, neto 302,680 t“ za 15 kola – tara od 65 t po kolima je nemoguća (8–45 t),
            // a zamenjene vrednosti su zbir stavki uz OCR razliku cifara (do 2 %): kolone reda „Ukupno“ su zamenjene
            return brojKola > 0 && ukTaraKg.Value / brojKola > 45000 && ukNetoKg.Value / brojKola <= 45000
                   && Isto(ukNetoKg.Value, zbirTaraKg.Value, 0.02) && Isto(ukTaraKg.Value, zbirNetoKg.Value, 0.02);
        }

        /// <summary>v3.3.7 (K5): red „Ukupno“ ima sve tri mase, a bruto ≠ neto + tara (± 0,5 %).</summary>
        internal static bool UkupnoNedosledno(double? netoKg, double? taraKg, double? brutoKg) =>
            netoKg > 0 && taraKg > 0 && brutoKg > 0 && Math.Abs(brutoKg.Value - (netoKg.Value + taraKg.Value)) > 0.005 * brutoKg.Value;

        /// <summary>v3.8.3 (B4, R-L693): broj kola iz reda zbira r21 („Total 15 Tara: 325.019 kgs“, „Total Wagons: 15 Tara: 321.950 kgs“); 0 kada takvog reda nema.</summary>
        internal static int UkupnoKolaR21(string t)
        {
            var m = Regex.Match(t ?? "", @"(?i)\b(?:total|ukupno|gesamt|insgesamt)(?:\s+(?:wag+ons?|wagen|kola|vagona))?\s*:?\s+(\d{1,2})\s+(?:tara|tare)\b\s*:?\s*\d");
            return m.Success ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
        }

        internal static int BrojKolaIzOpisa(string t)
        {
            t = Provere.BezOznakePrivatnih(t);
            var m = Regex.Match(t ?? "", @"(?<![\d.,/])(\d{1,3})\s*(?:x\s*)?(?:(?<serija>[EFGHIKLORSTUZ][a-z]{1,6})\b(?<!\b(?:Ton|Tons|Total|Type|Tara|Tare)\b)(?![).])|empty\b|leer\w*|prazn\w*|praz\.)", RegexOptions.None);
            if (!m.Success && Regex.Match(t ?? "", @"(?i)(?<![\d.,/])(\d{1,3})\s+(?:empty|leer\w*|prazn\w*)\b") is var m2 && m2.Success) m = m2;
            // v3.2.5 (D, Lukavac02 part1: OCR r21 „13   SA VIŠE   2 OSOVINE … / 13   BELADENE   MIT MEHR   2“ – reč „kola/Waggons“ nije pročitana):
            // broj ispred „beladene/loaded/natovarenih/tovarenih/željezničkih“ na početku reda je broj kola
            if (!m.Success && Regex.Match(t ?? "", @"(?im)(?:^|[/\n])\s*(\d{1,3})\s+(?:beladen\w*|loaded|natovaren\w*|tovaren\w*|[žz]eljezni[čc]k\w*|[žz]elezni[čc]k\w*)\b") is var m4 && m4.Success) m = m4;
            // v3.2.1 (tačka 3, voz 4 Světec → Prahovo): „Počet vagónů / Rechnung des Waggons: 20“, „Anzahl der Wagen: 20“, „Number of wagons: 20“, „Broj kola: 20“
            if (!m.Success && Regex.Match(t ?? "", @"(?i)(?:po[čc]et\s+vag[óo]n\w*|anzahl\s+(?:der\s+)?wagen|rech\w*\s+des\s+wag+ons?|number\s+of\s+wagons|broj\s+(?:kola|vagona)|liczba\s+wagon\w*)[^\d\n]{0,30}?(\d{1,3})(?![\d.,])") is var m3 && m3.Success) m = m3;
            // v3.3.7 (V2 – 3708 r21 „28 SZ RIV“; K26 – 1933 r21 „24 / WAGON … TARA WEIGHT“): broj + (oznaka) + režim kola RIV/PPW, broj + „/ WAGON(S) / Wagen / vagona / kola“.
            // K3a (3482): oznaka dokumenta (CIT 23, CIT-7, K200, Kol65, CIM …) nikad nije broj kola – „CIT-23 wagon list“ nije 23 kola
            if (!m.Success && Regex.Match(t ?? "", @"(?<![\d.,/])(?<!(?:CIT|CIM|CUV|K|Kol|KOL|kol|No|Nr|br)[\s\-.]{0,2})(\d{1,3})\s+(?:[A-Z]{1,6}\s+)?(?:RIV|PPW|RIC)\b") is var m5 && m5.Success) m = m5;
            if (!m.Success && Regex.Match(t ?? "", @"(?i)(?<![\d.,/])(?<!(?:CIT|CIM|CUV|K|Kol|No|Nr|br)[\s\-.]{0,2})(\d{1,3})\s*(?:/\s*|x\s*)?(?:wagons?|wagen|waggons?|vagon\w*|vagón\w*|kola|kol\.)(?!\s*(?:list|liste|lista|spisak|nr\b|no\b))") is var m6 && m6.Success) m = m6;
            return m.Success && int.TryParse(m.Groups[1].Value, out var n) && n > 0 && n < 200 ? n : 0;
        }

        /// <summary>v3.2 (tačka 1, GK30 „32 Uagps“ → U): slovna oznaka serije kola upisana u r21/r18 – prvo slovo (kategorija UIC); prazno = nije upisana.</summary>
        internal static string SerijaIzOpisa(string t)
        {
            var m = Regex.Match(t ?? "", @"(?<![\d.,/])\d{1,3}\s*(?<s>[EFGHIKLORSTUZ][a-z]{2,6})\b");
            return m.Success && !Regex.IsMatch(m.Groups["s"].Value, "^(Ton|Tons|Total|Type|Tara|Tare)$") ? m.Groups["s"].Value.Substring(0, 1) : "";
        }

        /// <summary>
        /// v3.3.3 (C1): krajevi prevoznog puta – r57 relacije („Zvornik Novi - Zvornik Novi gr.“ … „Stamora Moravita gr. - Slatina“): prva stanica prve i poslednja
        /// stanica poslednje relacije; bez relacija u r57 – prva stanica iz r50, pa iz r13 („1. Zvornik Novi/Brasina - Vršac/…“; poslednja se tada ne uzima).
        /// </summary>
        internal static (string prva, string poslednja, string izvor) KrajeviPuta(CimList c)
        {
            List<(string od, string doo)> Relacije(string t) => (t ?? "").Replace("\r", "").Split('\n')
                .Select(x => Regex.Match(x.Trim(), @"^(?:\d+\.\s*)?(?<a>\p{L}[\p{L}\s.]{1,40}?)\s+[-–]\s+(?<b>\p{L}[\p{L}\s.]{1,40}?)\s*$"))
                .Where(m => m.Success).Select(m => (m.Groups["a"].Value.Trim(), m.Groups["b"].Value.Trim())).ToList();
            var r57 = Relacije(T(c.R57));
            if (r57.Count > 0) return (r57[0].od, r57[r57.Count - 1].doo, "r57");
            foreach (var (rub, t) in new[] { ("r50", Motor.RubrikaLista(c, "50")?.Tekst), ("r13", T(c.R13)) })
            {
                var m = Regex.Match(t ?? "", @"^\s*(?:\d+\.\s*)?(?<a>\p{L}[\p{L}\s.]{2,40}?)\s*[/\-–]", RegexOptions.Multiline);
                if (m.Success) return (m.Groups["a"].Value.Trim(), null, rub);
            }
            return (null, null, "");
        }

        /// <summary>
        /// v3.3.3 (E1): broj pošiljke KP iz r7 u nizu brojeva pošiljke po prevoziocima („CIM 6: ŽRS 89/26, KP 42/26, DBC RO 26/26“ → „KP 42/26“). Traži se bar još
        /// jedan prevozilac sa brojem istog oblika (n/godina) – samo „KP 42/26“ bez drugih nije dovoljno (može biti ponuda ili druga oznaka). null = nema.
        /// </summary>
        internal static string BrojPosiljkeKp(string r7)
        {
            foreach (var red in Regex.Split(r7 ?? "", @"\r?\n"))
            {
                var brojevi = Regex.Matches(red, @"(?<![\p{L}\d])(?<p>[\p{L}]{2,5}(?:\s[A-Z]{2})?)\s*:?\s*(?<b>\d{1,5}\s?/\s?\d{2,4})(?![\d/])").Cast<Match>().ToList();
                var kp = brojevi.FirstOrDefault(m => m.Groups["p"].Value == "KP");
                if (kp != null && brojevi.Count >= 2) return "KP " + Regex.Replace(kp.Groups["b"].Value, @"\s", "");
            }
            return null;
        }

        /// <summary>v3.2 (17.0c/2): broj voza iz r7 – „Train no: 264F“, „Train No. 264F“, „Voz br. 264“, „Zug Nr. 264“ (oznaka sa bar jednom cifrom).</summary>
        internal static string BrojVozaIzR7(string r7)
        {
            // v3.2.4 (A4): i „Train nr.“ / „Train number“
            var m = Regex.Match(r7 ?? "", @"(?i)\b(?:train\s*(?:no|nr|number)\.?|voz\s*br\.?|zug\s*-?\s*nr\.?)\s*[:#]?\s*(?<v>[A-Z0-9][A-Z0-9\-/]{0,14})(?![\p{L}\d])");
            var v = m.Success ? m.Groups["v"].Value.Trim('-', '/') : "";
            return Regex.IsMatch(v, @"\d") ? v : null;
        }

        /// <summary>v3.2.6 (B2): najniža ocena poklapanja imena stanice kada dokument nema šifru stanice (r12/r17/r62).</summary>
        internal const int PragImenaBezSifre = 95;

        /// <summary>
        /// v3.2.6 (B2, posao 2001: „32300 GORNJI MILANOVAC“ → Milatovac): stanica nađena samo po približnom imenu (ocena ispod 0,95; sinonim i tačan naziv
        /// su 1,00), a dokument nema šifru stanice – ne prihvata se (Gornji Milanovac nije železnička stanica). Kandidati idu u INTERNO.
        /// </summary>
        internal static Pogodak BezPribliznogImena(Pogodak st, string sifra, string naziv, string tekst, PodaciPosla p)
        {
            if (st == null || !st.Id.HasValue || st.Pouzdanost >= PragImenaBezSifre || Regex.Replace(sifra ?? "", @"\D", "").Length >= 5) return st;
            // v3.3.11 (T4, UID 3291 „Industrijski kolosek luke Bar … MONTENEGRO“ → 27 Bar 0,92): tačna reč uz državu iz dokumenta nije približno ime
            if (st.Osnov == Pogodak.OsnovTacnaRec || st.Osnov == Pogodak.OsnovPraviloReci) return st;
            var kand = st.Kandidati.Length > 0 ? st.Kandidati : st.Id.ToString();
            p?.Interno.Add(naziv + " stanica „" + PodaciPosla.Skrati(Regex.Replace(tekst ?? "", @"\s+", " ").Trim(), 80) + "“ nađena samo po približnom imenu ("
                           + (st.Pouzdanost / 100.0).ToString("0.00", CultureInfo.InvariantCulture) + ", bez šifre stanice) – nije upisana; kandidati: " + kand + " – proveriti.");
            return new Pogodak { Tekst = st.Tekst, Pouzdanost = st.Pouzdanost, Kandidati = kand, Napomena = "samo približno ime (" + st.Pouzdanost + " < " + PragImenaBezSifre + "), bez šifre stanice – nije prihvaćeno" };
        }

        /// <summary>
        /// v3.2.6 (B1, poslovi 1936 „samo uputna Subotica“ i 2001 „samo uputna Milatovac“): minimum za otvaranje posla – bar jedno od: otpravna I uputna
        /// prepoznate u OP_Stanice; r62 (potpuna i pouzdana); broj kola ili spisak kola (u listu ili u istom mailu); šifra stanice r12/r17. Vraća null kada
        /// je minimum ispunjen, inače razlog za INTERNO („premalo podataka za posao – ručna provera …“).
        /// </summary>
        internal static string IspodMinimuma(PodaciPosla p, CimList c, bool spisakUMailu)
        {
            bool Ima(string k) => p.V.TryGetValue(k, out var v) && v != null;
            if (Ima("OtpravnaID") && Ima("UputnaID")) return null;
            if (Citanje.LokalniCitac.KljucR62(c?.R62) != null) return null;
            if (p.Kola.Count > 0 || (p.V.TryGetValue("BrojKola1", out var bk) && bk is int n && n > 0) || spisakUMailu) return null;
            string Cif(string x) => Regex.Replace(x ?? "", @"\D", "");
            if (Cif(c?.R16?.SifraStanice).Length >= 5 || Cif(c?.R10?.SifraStanice).Length >= 5 || Cif(T(c?.R12)).Length >= 5) return null;
            var ima = new List<string>();
            if (Ima("OtpravnaID")) ima.Add("otpravna"); if (Ima("UputnaID")) ima.Add("uputna");
            if (Ima("PlatilacID")) ima.Add("platilac"); if (p.NetoKg > 0 || p.BrutoKg > 0 || p.TaraKg > 0) ima.Add("mase");
            return "premalo podataka za posao – ručna provera (nema otpravne i uputne iz šifarnika, r62, broja ni spiska kola, ni šifre stanice r12/r17"
                   + (ima.Count > 0 ? "; ima samo: " + string.Join(", ", ima) : "") + ")";
        }

        public static PodaciPosla Napravi(CimList c, Dokument d, RezultatLista l, Poklapanje pk, PraviloKp kp, string naslovMaila = null, string posiljalacMaila = null)
        {
            var p = new PodaciPosla();
            var fajl = d?.Fajl ?? "";
            foreach (var k in new[] { "OrganizatorID", "TipPrevozaID", "Status", "Stanica2ID", "ETD" }) p.V[k] = null;
            p.Obrazac = c.Obrazac ?? "";
            p.DosijeVeza = l?.DosijeVeza; p.OverenaVerzija = l?.OverenaVerzija ?? false;
            p.Cit18 = (l?.Cit18 ?? false) || Provere.JeCit18(fajl, c.Zaglavlje);

            // r8, r14 (i „KP Ponuda 8957“ u r7), r62 – samo vrednosti koje liče na oznaku (v2.9.1, tačka 5.8)
            var r8 = T(c.R8);
            var ref8 = BezNatpisaVoza(Oznaka(r8));
            if (UpisUBazu.ExIzR8(r8) is string exV) { p.ExVoza = exV; p.Napomene.Add(UpisUBazu.PrefiksExVoza + exV); }
            // v3.0.1 (3.8/3.9): referenca nije PIB / matični broj stranke (r1–r6), natpis obrasca („Рефернним“) ni OCR šum
            var razlogRef = ref8 == null ? null : NijeReferenca(ref8, r8, c);
            // v3.2.5 (B, 1734 „empty“, 1735/1736 tekst izjave iz r7): referenca mora imati cifru, ne sme biti obična reč ni rečenica – INTERNO
            if (razlogRef == null && ref8 != null && NijeOznakaReference(ref8) is string razlogB)
            {
                razlogRef = razlogB;
                p.Interno.Add("r8 nije referenca: " + PodaciPosla.Skrati(Regex.Replace(r8, @"\s+", " ").Trim(), 120));
            }
            if (razlogRef != null) ref8 = null;
            // v3.3.4 (G3, UID 1779 r8 OCR „j ex VIT/01 5/26, 26X122“): r8 sa skena važi samo kada ju je pročitao API ili je pouzdana (≥ 0,90) – OCR smeće nije referenca
            // (zlatni skup 1643: „Train no: 141F“ sa 0,89 je čist broj voza sa natpisom – ostaje od 0,80; registar R-E292: r8 „264F“ sa skena 0,7–0,9 je referenca –
            // prag za ostali OCR tekst r8 bez API-ja je 0,70; OCR smeće (1779 „j ex VIT/…“) odbija pravilo male početne reči)
            var cistBrojVoza = (Regex.IsMatch(r8 ?? "", @"(?i)^\s*(?:train|zug|voz|vlak)\s*(?:no|nr|br|broj)?\.?\s*:?\s*\d{2,5}\s?[EF]?\s*$") && (c.R8?.Pouzdanost ?? 0) >= 0.80)
                               || (Regex.IsMatch(r8 ?? "", @"^\s*\d{2,5}\s?[EF]\s*$") && (c.R8?.Pouzdanost ?? 0) >= 0.50);   // registar R-E292: „264F“ (0,68)
            if (ref8 != null && (Regex.IsMatch(r8 ?? "", @"^\s*\p{Ll}\s") || (c.PouzdanostStrane > 0 && !c.ApiRubrike.Contains("8") && (c.R8?.Pouzdanost ?? 0) < 0.70 && !cistBrojVoza)))
            { p.Interno.Add("r8 sa skena nije pouzdano pročitana („" + PodaciPosla.Skrati(r8, 80) + "“, " + (c.R8?.Pouzdanost ?? 0).ToString("0.00", CultureInfo.InvariantCulture) + ") – referenca nije upisana."); ref8 = null; }
            // v3.3.4 (G3, UID 1784 r8 „Train no: 54F, ref. 23G124“): referenca je broj voza, „ref. …“ ide u napomenu
            if (ref8 != null && Regex.Match(r8 ?? "", @"(?i)(?:train|zug|voz|vlak)\s*(?:no|nr|br)?\.?\s*:?\s*(?<v>\d{1,5}[A-Z]?)\b\s*[,;]\s*ref\.?\s*:?\s*(?<r>[\w/\-]+)") is Match mt && mt.Success)
            { ref8 = mt.Groups["v"].Value; p.Napomene.Add("r8: ref. " + mt.Groups["r"].Value); }
            // v3.3.4 (G2, UID 1772: r8 „po ponudbi Kes št. RC 10/2026“ – OCR je deo r7 smestio u r8): broj ponude KP nikad nije referenca
            if (ref8 != null && PonudaIzR7(r8) != null) { p.Interno.Add("r8 „" + PodaciPosla.Skrati(r8, 80) + "“ je broj ponude KP, ne referenca."); ref8 = null; }
            ref8 = OcrNula(ref8);
            // v3.3.3 (E1, UID 1726 r7 „CIM 6: ŽRS 89/26, KP 42/26, DBC RO 26/26“): broj pošiljke kod svakog prevozioca – referenca posla je deo za KP;
            // r8 ima prednost, a deo iz r7 tada ide u napomenu
            var kpBroj = BrojPosiljkeKp(T(c.R7));
            if (kpBroj != null && ref8 == null) { ref8 = kpBroj; r8 = "r7: " + kpBroj; }
            else if (kpBroj != null && !string.Equals(ref8, kpBroj, StringComparison.OrdinalIgnoreCase)) p.Interno.Add("r7 navodi broj pošiljke KP „" + kpBroj + "“ – referenca je iz r8 („" + ref8 + "“).");
            // v3.2 (odluka 17.0c/2, 009/010 voz 264): r8 prazna – broj voza iz r7 („Train no: 264F“, „Voz br.“, „Zug Nr.“, „Train No.“)
            if (ref8 == null && BrojVozaIzR7(c.R7?.Tekst) is string vozR7) { ref8 = vozR7; r8 = "r7: " + vozR7; }
            // v3.2.4 (A4, ID 1650: „Train nr. BIO1“ u r21): r8 i r7 bez broja voza – „Train nr./Train no./Zug Nr./Voz br.“ iz bilo koje rubrike lista
            if (ref8 == null)
                foreach (var (rub, txt) in new[] { ("r21", T(c.R21)), ("r13", T(c.R13)), ("r18", T(c.R18)), ("r20", T(c.R20)), ("r9", T(c.R9)), ("r14", T(c.R14)) })
                    if (BrojVozaIzR7(txt) is string vozR) { ref8 = vozR; r8 = rub + ": " + vozR; break; }
            // v3.1 (3.0.6 tačka 4.10, UID 036 HER-SAD 82): bez reference u r8 – broj otpravljanja sa slovima iz r62 („HER-SAD82“), pa oznaka voza iz naslova maila
            if (ref8 == null && Regex.IsMatch(c.R62?.Broj ?? "", @"\p{L}") && Regex.IsMatch(c.R62.Broj, @"\d") && Oznaka(c.R62.Broj) is string r62Ref)
            { ref8 = r62Ref; r8 = "r62: " + c.R62.Broj; }
            if (ref8 == null && OznakaVozaIzTeksta(naslovMaila) is string izNaslova) { ref8 = izNaslova; r8 = "naslov maila: " + naslovMaila; }
            // v3.6.0 (C3): pa oznaka voza iz imena fajla lista („CIM_SAD-HER 94.pdf“, „CUV 288F.pdf“) – isto pravilo kao naslov maila
            if (ref8 == null && OznakaVozaIzTeksta(System.IO.Path.GetFileNameWithoutExtension(fajl ?? "")) is string izFajla) { ref8 = izFajla; r8 = "ime fajla: " + System.IO.Path.GetFileName(fajl ?? ""); }
            // v3.3.5 (C1): „280 F“ i „280F“ su ista oznaka voza – upisuje se bez razmaka
            if (ref8 != null && Regex.IsMatch(ref8.Trim(), @"^\d{2,5}\s+[EF]$")) ref8 = Regex.Replace(ref8.Trim(), @"\s+", "");
            // v3.6.0 (C3, M1 „Referenca prazno bez razloga“): kada reference nema nigde, razlog se zapisuje (r8 prazna, r7 / naslov / ime fajla bez oznake voza)
            var razlogPrazne = ref8 != null ? "" : r8.Length > 0 ? (razlogRef ?? "ne liči na oznaku") + " – nije upisano"
                : "nema reference: r8 prazna, r7, r62, naslov maila i ime fajla bez oznake voza – nije upisano";
            p.Postavi("Referenca", ref8, r8, "r8", ref8 == null ? 0 : (int)Math.Round(100 * Math.Min(1, c.R8?.Pouzdanost ?? 1)), razlogPrazne, fajl);
            var r14 = T(c.R14);
            // v3.0.1 (3.9): broj ponude je ceo broj (ponuda KP) ili obrazac stranog ugovora sa crticama („42-0003-26“); ništa drugo
            var ponuda = JeBrojPonude(Oznaka(r14)) ? Oznaka(r14) : null;
            var r7 = !string.IsNullOrWhiteSpace(c.R7?.Tekst) ? c.R7.Tekst : string.Join("\n", (c.R7?.Stavke ?? new List<SifraTekst>()).Select(x => (x.Sifra + " " + x.Tekst).Trim()));
            var ponuda7 = ponuda == null ? PonudaIzR7(r7) ?? PonudaIzR7(T(c.R8)) : null;
            if (!JeBrojPonude(ponuda7) && !(ponuda7 != null && ponuda7 == KpPonudaPosleFirme(r7))) ponuda7 = null;
            if (ponuda != null) p.Postavi("BrojPonude", ponuda, r14, "r14", (int)Math.Round(100 * Math.Min(1, c.R14.Pouzdanost)), "", fajl);
            else if (ponuda7 != null) p.Postavi("BrojPonude", ponuda7, PodaciPosla.Skrati(r7, 300), "r7", 85, "", fajl);
            else p.Postavi("BrojPonude", null, r14, "r14", 0, r14.Length > 0 ? "ne liči na oznaku – nije upisano" : "", fajl);
            var kpUic = kp?.Uic ?? "3212";
            var r62Tekst = string.Join(" ", new[] { c.R62?.Zemlja, c.R62?.Stanica, c.R62?.Preduzece, c.R62?.Broj }.Where(x => !string.IsNullOrEmpty(x)));
            // v3.2 (provera 24.11., tačka 12, UMIAS): KP tovarni list i po r58a – ugovorni prevoznik 3212 / KP, pročitan pouzdano (OCR ili API ≥ 0,85),
            // kada r62 nije pouzdana (ili preduzeće u r62 nije pročitano). Pouzdana r62 odlučuje sama. Šta je odlučilo – u poreklu (r62 / r58a).
            var r62Pouzdana = !(c.R62?.NepouzdanaZaOdluke ?? false) && Regex.Replace(c.R62?.Preduzece ?? "", @"\D", "").Length > 0;
            var kpPoR62 = Regex.Replace(c.R62?.Preduzece ?? "", @"\D", "") == kpUic && !(c.R62?.NepouzdanaZaOdluke ?? false);
            var kpPoR58 = !kpPoR62 && !r62Pouzdana && KpPoR58a(c.R58a, kp, kpUic);
            if (kpPoR58)
            {
                var t58 = Regex.Replace(string.Join(" ", new[] { c.R58a.Sifra, c.R58a.Naziv, c.R58a.Tekst }.Where(x => !string.IsNullOrWhiteSpace(x))), @"\s+", " ").Trim();
                p.Postavi("KPTovarniList", true, PodaciPosla.Skrati("r58a (ugovorni prevoznik): " + t58 + "; r62 nije pouzdana (" + r62Tekst + ")", 400), "r58a", (int)Math.Round(100 * Math.Min(1, c.R58a.Pouzdanost)), "", fajl);
                p.Napomene.Add("KP tovarni list po r58a (ugovorni prevoznik " + kpUic + ") – r62 nije pouzdana");
            }
            else p.Postavi("KPTovarniList", kpPoR62, r62Tekst, "r62", (c.R62?.NepouzdanaZaOdluke ?? false) ? 50 : 100, "", fajl);
            var greske = l?.Nalazi.Where(n => n.Tezina == Tezina.Greska).Select(n => n.Pravilo + " r" + n.Rubrika).Distinct().ToList() ?? new List<string>();
            p.Postavi("ImaGreske", greske.Count > 0, greske.Count == 0 ? "bez grešaka" : string.Join(", ", greske), "provera", 100, "", fajl);
            // v3.3.4 (registar R-E313/R-E319, 009 voz 264: r8 „264F“ bez natpisa „Train no“): broj voza iz upisane reference (kao UpisUBazu po Referenci)
            // ima prednost nad r15 i naslovom maila
            p.BrojVoza = new[] { ExcelCitac.BrojVoza(r8), ExcelCitac.BrojVozaIzReference(ref8 ?? ""), ExcelCitac.BrojVoza(T(c.R15)), ExcelCitac.BrojVoza(naslovMaila ?? "") }
                .FirstOrDefault(x => x.Length > 0) ?? "";
            p.VlakR15 = UpisUBazu.VlakIzR15(T(c.R15) + "\n" + r8);
            p.BrojOtpravljanja = Regex.Replace(c.R62?.Broj ?? "", @"\D", "");
            p.Posiljalac = Slicnost.Partner(c.R1?.Naziv); p.Primalac = Slicnost.Partner(c.R4?.Naziv);
            p.R1Znaci = UpisUBazu.ZnakoviStranke(Motor.RubrikaLista(c, "1")?.Tekst ?? c.R1?.Naziv);
            p.R4Znaci = UpisUBazu.ZnakoviStranke(Motor.RubrikaLista(c, "4")?.Tekst ?? c.R4?.Naziv);
            p.Mrn = UpisUBazu.MrnLista(c).Take(3).ToList();
            p.R25Brojevi = UpisUBazu.BrojeviR25(Motor.RubrikaLista(c, "25")?.Tekst);

            // stanice: otpravna (r16/r17; šifra iz r16, inače iz r62 – zemlja + stanica), uputna (r10/r12)
            var otpTekst = !string.IsNullOrWhiteSpace(c.R16?.Mesto) ? c.R16.Mesto + (T(c.R16).Length > 0 && T(c.R16) != c.R16.Mesto ? "\n" + T(c.R16) : "") : T(c.R16);
            var otpSifra = c.R16?.SifraStanice ?? "";
            var r62Stanica = Regex.Replace(c.R62?.Zemlja ?? "", @"\D", "").Length == 2 && Regex.Replace(c.R62?.Stanica ?? "", @"\D", "").Length >= 5 && !(c.R62?.NepouzdanaZaOdluke ?? false)
                ? Regex.Replace(c.R62.Zemlja, @"\D", "") + Regex.Replace(c.R62.Stanica, @"\D", "") : "";
            var otp = pk.Stanica(otpTekst, otpSifra.Length > 0 ? otpSifra : r62Stanica.Length > 0 ? r62Stanica : null, c.R16?.Zemlja);
            // v3.3.0 (H1, 2147 „MBOX TERMINALS, NIS (ŽS NIŠ RANŽIRNA)“ → Niš): naziv ŽS stanice u zagradi ima prednost nad imenom mesta
            if (otpSifra.Length == 0 && StanicaUZagradi(otpTekst) is string zsO && pk.Stanica(zsO, null, c.R16?.Zemlja) is Pogodak pzO && pzO.Id.HasValue && pzO.Pouzdanost >= 90 && pzO.Id != otp.Id)
            { pzO.Napomena = (pzO.Napomena + "; naziv ŽS stanice u zagradi „" + zsO + "“ ima prednost nad imenom").Trim(' ', ';'); otp = pzO; }
            if (!otp.Id.HasValue && otpSifra.Length > 0 && r62Stanica.Length > 0) otp = pk.Stanica(otpTekst, r62Stanica, c.R16?.Zemlja);
            // v3.2 (odluka 24.11., tačka 6, PANC009): šifra stanice iz potvrđene r62 ima prednost nad tekstom r16 („- Pancevo“ → Pančevo glavna,
            // a r62 72 21001-3 = Pančevo varoš). Samo kada r16 nema svoju šifru i šifra iz r62 vodi na tačno jednu stanicu.
            if (otpSifra.Length == 0 && r62Stanica.Length > 0 && pk.StaniceSaKodom(r62Stanica) is List<int> po62 && po62.Count == 1 && otp.Id != po62[0])
            {
                var bilo = otp.Id.HasValue ? " (po tekstu r16 bi bila stanica " + otp.Id + ")" : "";
                // r16 je pouzdano našla DRUGU stanicu po nazivu – sukob se ne prihvata tiho
                if (otp.Id.HasValue && otp.Pouzdanost >= 90)
                    p.Interno.Add("Otpravna po šifri iz r62 (" + r62Stanica + " → stanica " + po62[0] + "), a r16 „" + PodaciPosla.Skrati(Regex.Replace(otpTekst ?? "", @"\s+", " ").Trim(), 60)
                                  + "“ ukazuje na stanicu " + otp.Id + " – proveriti r16 i r62.");
                otp = new Pogodak { Id = po62[0], Pouzdanost = 95, Tekst = otpTekst, Napomena = "šifra stanice " + r62Stanica + " iz r62 ima prednost nad r16" + bilo };
            }
            var sifraOtp = otpSifra.Length > 0 ? otpSifra : r62Stanica;
            if (sifraOtp.Length > 0 && pk.StaniceSaKodom(sifraOtp) is List<int> isti && isti.Count > 1 && !string.IsNullOrWhiteSpace(c.R29?.Mesto))
            {
                var po29 = pk.Stanica(c.R29.Mesto);
                if (po29.Id.HasValue && isti.Contains(po29.Id.Value) && po29.Id != otp.Id)
                { po29.Napomena = "šifra " + sifraOtp + " pripada stanicama " + string.Join(", ", isti) + " – izabrana po mestu ispostavljanja (r29)"; po29.Pouzdanost = Math.Min(85, po29.Pouzdanost); otp = po29; }
            }
            // v3.2.6 (B2, posao 2001: „GORNJI MILANOVAC“ → Milatovac 0,89): stanica samo iz približnog imena (ispod 0,95) bez šifre stanice se ne prihvata
            otp = GlavnaStanicaPreUm(pk, otp, otpTekst, c.R16?.Zemlja, p, "Otpravna");
            otp = BezPribliznogImena(otp, sifraOtp, "Otpravna", otpTekst, p);
            p.Postavi("OtpravnaID", otp, otpSifra.Length == 0 && r62Stanica.Length > 0 ? "r16 / r62 (šifra stanice " + r62Stanica + ")" : "r16", fajl);
            var upTekst = !string.IsNullOrWhiteSpace(c.R10?.Stanica) ? c.R10.Stanica + "\n" + T(c.R10) : T(c.R10);
            // v3.8.5 (B7, 10965: u r10 pročitano „… I KP 13.1 Via Šid/Tovarnik- Savski Marof/Do KP, HEC, S2-TP, CFI“): prevozni put iz r13 nikad nije uputna stanica
            var r13UmestoR10 = TekstJePrevozniPut(upTekst);
            if (r13UmestoR10)
            {
                p.Interno.Add("U r10 je pročitan prevozni put iz r13 („" + PodaciPosla.Skrati(Regex.Replace(upTekst, @"\s+", " ").Trim(), 90) + "“) – uputna stanica nije uzeta iz njega (v3.8.5 B7).");
                upTekst = "";
            }
            var upSifra = !r13UmestoR10 && !string.IsNullOrWhiteSpace(c.R10?.SifraStanice) ? c.R10.SifraStanice : TekstJePrevozniPut(T(c.R12)) ? "" : T(c.R12);
            var up = pk.Stanica(upTekst, upSifra, c.R10?.Zemlja);
            if (string.IsNullOrWhiteSpace(upSifra) && StanicaUZagradi(upTekst) is string zsU && pk.Stanica(zsU, null, c.R10?.Zemlja) is Pogodak pzU && pzU.Id.HasValue && pzU.Pouzdanost >= 90 && pzU.Id != up.Id)
            { pzU.Napomena = (pzU.Napomena + "; naziv ŽS stanice u zagradi „" + zsU + "“ ima prednost nad imenom").Trim(' ', ';'); up = pzU; }
            up = GlavnaStanicaPreUm(pk, up, upTekst, c.R10?.Zemlja, p, "Uputna");
            up = BezPribliznogImena(up, Regex.IsMatch(upSifra ?? "", @"\d{5}") ? upSifra : "", "Uputna", upTekst, p);
            p.Postavi("UputnaID", up, "r10/r12", fajl);
            // v3.3.3 (C1, UID 1726: r16 „npeBo3 Mjeceu…“, r10/r12 nečitljivi): rezervni izvor je prevozni put – r57 (prva i poslednja relacija), za otpravnu i r50/r13;
            // stanica mora biti pouzdano nađena (≥ 0,90) i ne sme biti granična (kraj relacije „… gr.“ nije otpravna ni uputna)
            if (!otp.Id.HasValue || !up.Id.HasValue)
            {
                var (prva, poslednja, izvorPuta) = KrajeviPuta(c);
                Pogodak Rez(string naziv, string zemlja) => string.IsNullOrWhiteSpace(naziv) ? null
                    : pk.Stanica(naziv, null, zemlja) is Pogodak x && x.Id.HasValue && x.Pouzdanost >= 90 && !pk.JeGranicna(x.Id.Value) ? x : null;
                if (!otp.Id.HasValue && Rez(prva, c.R16?.Zemlja) is Pogodak po)
                {
                    po.Napomena = (po.Napomena + "; rezervni izvor: prva stanica prevoznog puta (" + izvorPuta + ") – r16 nije dala stanicu").Trim(' ', ';');
                    otp = po; p.Postavi("OtpravnaID", otp, izvorPuta + " (prevozni put; r16 nije dala stanicu)", fajl);
                }
                if (!up.Id.HasValue && izvorPuta == "r57" && Rez(poslednja, c.R10?.Zemlja) is Pogodak pu)
                {
                    pu.Napomena = (pu.Napomena + "; rezervni izvor: poslednja stanica prevoznog puta (r57) – r10/r12 nisu dale stanicu").Trim(' ', ';');
                    up = pu; p.Postavi("UputnaID", up, "r57 (prevozni put; r10/r12 nisu dale stanicu)", fajl);
                }
            }
            // v3.3.4 (F1, UID 1784 – srpski dvojezični obrazac: r10 „RAVENNA (Setramar terminal)“ pročitana kao „a3058115“, API r10 prazno): rezervna uputna je grad
            // primaoca iz r4 („Ravenna 48123 Italy“) kada je to stanica van Srbije (tačan naziv, ≥ 0,95, nije granična); INTERNO
            if (!up.Id.HasValue)
            {
                var r4t = Motor.RubrikaLista(c, "4")?.Tekst ?? ((c.R4?.Naziv ?? "") + "\n" + (c.R4?.Adresa ?? ""));
                foreach (Match mg in Regex.Matches(r4t ?? "", @"(?:\b\d{4,6}\s+(?<g>\p{L}[\p{L}\-]{2,})|(?<g>\p{L}[\p{L}\-]{2,})\s+\d{4,6}\b)"))
                    if (pk.Stanica(mg.Groups["g"].Value) is Pogodak pg && pg.Id.HasValue && pg.Pouzdanost >= 95 && !pk.JeGranicna(pg.Id.Value) && pk.DrzavaStanice(pg.Id.Value) != "SRB")
                    {
                        pg.Napomena = (pg.Napomena + "; rezervni izvor: grad primaoca iz r4 („" + mg.Groups["g"].Value + "“) – r10/r12 nisu dale stanicu").Trim(' ', ';');
                        up = pg; p.Postavi("UputnaID", up, "r4 (grad primaoca; r10/r12 nisu dale stanicu)", fajl);
                        p.Interno.Add("Uputna stanica nije pročitana iz r10/r12 – uzet grad primaoca iz r4: " + mg.Groups["g"].Value + " (stanica " + pg.Id + ") – proveriti.");
                        break;
                    }
            }
            // v3.3.4 (F3, UID 1772 – slovenački obrazac CIM: r16 pročitana kao sadržaj r10 „NOVI SAD RANŽIRN“, posao „DOMACI 231 → 231“): otpravna = uputna je
            // pogrešno pročitan list – otpravna iz šifre stanice r62 (i kada r62 nije pouzdana, ako vodi na tačno jednu stanicu), pa iz mesta r29; INTERNO
            // (arhiva UID 53, K501 Beograd ranž. → Beograd ranž.: na domaćem listu ista stanica je moguća – pravilo važi samo za CIM/CUV; bez zamene otpravna ostaje)
            if (otp.Id.HasValue && up.Id.HasValue && otp.Id == up.Id && !Pravila.K501Provera.JeK501(c))
            {
                var kod62 = Regex.Replace(c.R62?.Zemlja ?? "", @"\D", "") + Regex.Replace(c.R62?.Stanica ?? "", @"\D", "");
                Pogodak zamena = null; string zastoO = null;
                if (kod62.Length >= 7 && pk.StaniceSaKodom(kod62) is List<int> l62 && l62.Count == 1 && l62[0] != up.Id)
                { zamena = new Pogodak { Id = l62[0], Pouzdanost = 85, Tekst = otpTekst }; zastoO = "šifra stanice " + kod62 + " iz r62"; }
                else if (!string.IsNullOrWhiteSpace(c.R29?.Mesto) && pk.Stanica(c.R29.Mesto) is Pogodak p29 && p29.Id.HasValue && p29.Pouzdanost >= 85 && p29.Id != up.Id)
                { zamena = p29; zastoO = "mesto ispostavljanja r29 „" + c.R29.Mesto + "“"; }
                p.Interno.Add("Otpravna i uputna su ista stanica (" + up.Id + ") – r16 je verovatno pročitana sa mesta druge rubrike"
                              + (zamena != null ? "; otpravna je uzeta iz: " + zastoO + " (stanica " + zamena.Id + ")" : "; zamena nije nađena (r62, r29) – otpravna ostaje kako je pročitana") + " – proveriti.");
                if (zamena != null) { zamena.Napomena = (zamena.Napomena + "; r16 = r10 (" + up.Id + ") – otpravna iz: " + zastoO).Trim(' ', ';'); otp = zamena; p.Postavi("OtpravnaID", otp, zastoO + " (r16 = r10)", fajl); }
            }
            // v3.1 (3.0.6 tačka 4.12, 1040 – „BAR MONTENEGRO“): otpravna / uputna sa upisanim nazivom koja nije nađena u šifarniku – INTERNO napomena
            foreach (var (kol, st, txt) in new[] { ("otpravna", otp, otpTekst), ("uputna", up, upTekst) })
                if (!st.Id.HasValue && !string.IsNullOrWhiteSpace(txt) && !st.Napomena.StartsWith("samo približno ime", StringComparison.Ordinal))
                    p.Interno.Add(char.ToUpper(kol[0]) + kol.Substring(1) + " stanica „" + PodaciPosla.Skrati(Regex.Replace(txt, @"\s+", " ").Trim(), 80) + "“ nije u šifarniku (planiranje.OP_Stanice) – "
                                  + (st.Napomena.Length > 0 ? st.Napomena : "nije pronađena") + (st.Kandidati.Length > 0 ? "; kandidati: " + st.Kandidati : "") + " – proveriti.");

            var srb = new[] { "SRB" };
            bool USrbiji(Pogodak st, string sifra, string zemlja)
            {
                if (st.Id.HasValue) return pk.DrzavaStanice(st.Id.Value) == "SRB";
                return Poklapanje.Drzave(sifra).Contains("SRB") || Poklapanje.Drzave(zemlja).Contains("SRB");
            }
            var polazi = USrbiji(otp, otpSifra.Length > 0 ? otpSifra : r62Stanica, c.R16?.Zemlja);
            var zavrsava = USrbiji(up, upSifra, c.R10?.Zemlja);
            // v3.3.11 (D5 / K6 iz 3.3.7, 3700 „Šid (Kukujevci)“): nijedan kraj nije u Srbiji, a jedan kraj nije pročitan – srpska stanica koja nije granična iz naslova
            // maila znači da posao nije TRANZIT (nepročitani kraj je u Srbiji); uz INTERNO
            if (!polazi && !zavrsava && (!up.Id.HasValue || !otp.Id.HasValue) && SrpskaStanicaIzNaslova(pk, naslovMaila) is Pogodak sn)
            {
                var kraj = !up.Id.HasValue ? "uputna" : "otpravna";
                if (!up.Id.HasValue) zavrsava = true; else polazi = true;
                p.Interno.Add("Vrsta posla po stanici iz naslova maila („" + PodaciPosla.Skrati(naslovMaila, 80) + "“ → stanica " + sn.Id + "): stanica u Srbiji koja nije granična – posao nije TRANZIT; "
                              + kraj + " nije pročitana – proveriti.");
            }
            p.Polazi = polazi; p.Zavrsava = zavrsava;

            // prevoznici i deonica KP
            var put = Prevoznici(c);
            var iKp = put.FindIndex(x => x.Uic == kpUic);
            var pre = iKp > 0 ? put[iKp - 1] : null;
            var posle = iKp >= 0 && iKp + 1 < put.Count ? put[iKp + 1] : null;
            var opisPuta = string.Join(", ", put.Select(x => x.Uic + (x.Naziv.Length > 0 ? " " + x.Naziv : "")));
            string[] Zemlja(PrevoznikNaPutu x) => x == null ? null : DrzaveDeonice(pk, x);

            // PreuzimaOd / PredajeOperateru: iz lanca prevoznika na tovarnom listu (r57 i r13 13.3) – prevoznik pre KP-a, odnosno posle KP-a.
            // v2.9.1 (5.3): KP nije u r57 – voz polazi iz Srbije → PredajeOperateru = prevoznik prve strane deonice; voz se završava u Srbiji →
            // PreuzimaOd = prevoznik poslednje strane deonice, pa prevoznik sa spiska / pošiljalac maila (Prevoznik = 1); pouzdanost najviše 60
            Pogodak izvedenPre = null;
            if (pre == null && iKp < 0 && zavrsava && put.Count > 0 && SusedSrbije(pk, put[put.Count - 1]))
            {
                var x = put[put.Count - 1];
                var pg = pk.Partner(x.Naziv, x.Uic, Zemlja(x), "prevoznik"); pg.Pouzdanost = Math.Min(60, pg.Pouzdanost);
                pg.Napomena = (pg.Napomena + "; izvedeno: KP nije u r57, poslednji prevoznik pre Srbije").Trim(' ', ';');
                // partner iz šifarnika van susedne zemlje (PKP – PL) nije prevoznik koji predaje voz KP-u
                if (pg.Id.HasValue && pk.DrzavaPartnera(pg.Id.Value) is string dz && dz.Length > 0 && dz != "SRB" && !SusedneZemlje.Contains(dz)) pg = null;
                izvedenPre = pg;
            }
            if (pre != null) p.Postavi("PreuzimaOdID", pk.Partner(pre.Naziv, pre.Uic, Zemlja(pre), "prevoznik"), "r57/r13: " + pre, fajl);
            else if (izvedenPre != null) p.Postavi("PreuzimaOdID", izvedenPre, "r57 (izvedeno): " + put[put.Count - 1], fajl);
            else if (iKp < 0 && zavrsava && !string.IsNullOrEmpty(posiljalacMaila) && pk.PrevoznikPoDomenu(posiljalacMaila) is Pogodak pm && pm.Id.HasValue)
            {
                pm.Napomena += "; izvedeno: KP nije u r57, prevoznik nije naveden – pošiljalac maila";
                p.Postavi("PreuzimaOdID", pm, "pošiljalac maila (izvedeno)", fajl);
            }
            else p.Postavi("PreuzimaOdID", null, iKp < 0 ? "KP (3212) nije pronađen u lancu prevoznika r57/r13: " + opisPuta : "KP je prvi u lancu prevoznika (" + opisPuta + ")", "r57/r13", iKp < 0 ? 0 : 100, "", fajl);
            if (posle != null) p.Postavi("PredajeOperateruID", pk.Partner(posle.Naziv, posle.Uic, Zemlja(posle), "prevoznik"), "r57/r13: " + posle, fajl);
            else if (iKp < 0 && polazi && put.Count > 0 && SusedSrbije(pk, put[0]))
            {
                var x = put[0];
                var pg = pk.Partner(x.Naziv, x.Uic, Zemlja(x), "prevoznik"); pg.Pouzdanost = Math.Min(60, pg.Pouzdanost);
                pg.Napomena = (pg.Napomena + "; izvedeno: KP nije u r57, prvi prevoznik posle Srbije").Trim(' ', ';');
                p.Postavi("PredajeOperateruID", pg, "r57 (izvedeno): " + x, fajl);
            }
            else p.Postavi("PredajeOperateruID", null, iKp < 0 ? "KP (3212) nije pronađen u lancu prevoznika r57/r13: " + opisPuta : "KP je poslednji u lancu prevoznika (" + opisPuta + ")", "r57/r13", iKp < 0 ? 0 : 100, "", fajl);
            // v2.9.1 (2.1): KP poslednji u lancu (ili voz se završava u Srbiji, a KP nije u r57) → PredajePartneru = primalac iz r4
            var kpPoslednji = (iKp >= 0 && posle == null) || (iKp < 0 && zavrsava);
            if (kpPoslednji)
            {
                var pr = pk.Partner(((c.R4?.Naziv ?? "").Split('\n', ',', ';')[0]).Trim(), null, DrzaveStrane(c.R4), "primalac");
                pr.Tekst = PodaciPosla.Skrati(T(c.R4).Length > 0 ? T(c.R4) : c.R4?.Naziv, 400);
                p.Postavi("PredajePartneruID", pr, "r4 (KP poslednji u lancu)", fajl);
            }
            else p.Postavi("PredajePartneruID", null, "KP nije poslednji u lancu prevoznika (" + opisPuta + ")", "r4", 100, "", fajl);
            // v3.3.0 (H3, nacrt 3.2.8 3a): pošiljalac (r1) i primalac (r4) lista → PosiljalacID / PrimalacID grupe (u upisu: …1 ili …2), ista provera
            // partnera kao za platioca (sinonimi); nije pronađen → INTERNO
            PartnerStrane(p, c.R1, "PosiljalacID", "posiljalac", "pošiljalac (r1)", fajl, pk);
            PartnerStrane(p, c.R4, "PrimalacID", "primalac", "primalac (r4)", fajl, pk);

            // v2.9.1 (ispravka 16.11.): deonica KP iz šifara u r57 („3212 KP 72 0711 210013“ → 0711 Subotica gr. – 210013 Pančevo Varoš)
            var (kodOd, kodDo) = SifreDeonice(pk, iKp >= 0 ? put[iKp] : null);
            if (!zavrsava && kodDo != null && posle == null && iKp >= 0 && pk.DrzavaStanice(kodDo.Id.Value) == "SRB" && !pk.JeGranicna(kodDo.Id.Value))
            {
                // KP je poslednji, a deonica KP se završava u stanici u Srbiji: voz se završava u Srbiji (uputna nije pročitana)
                zavrsava = true; p.Zavrsava = true;
                if (!up.Id.HasValue) { up = kodDo; p.Postavi("UputnaID", kodDo, "r57 (kraj deonice KP, r10/r12 nečitljivi)", fajl); }
            }
            // v3.2.3 (A1, 1628 „Salz Sare Serbia 3“: otpravna nepročitana, Stanica1 Vršac gr. → bio DOMACI): domaći samo kada su otpravna i uputna
            // POUZDANO u Srbiji; inače prevozni put odlučuje – deonica KP počinje graničnim prelazom / prevoznik pre KP-a / prvi prevoznik van Srbije → dolazak,
            // a završava se graničnim prelazom / prevoznik posle KP-a / poslednji prevoznik van Srbije → odlazak
            if (polazi && zavrsava)
            {
                var (dolazakPoPutu, odlazakPoPutu) = SmerPoPutu(pk, put, iKp, kodOd, kodDo);
                var (vrsta, napomena) = DomaciIliSmer(PouzdanoUSrbiji(pk, otp), PouzdanoUSrbiji(pk, up), dolazakPoPutu, odlazakPoPutu);
                if (vrsta == "DOLAZAK" || vrsta == "TRANZIT") polazi = false;
                if (vrsta == "ODLAZAK" || vrsta == "TRANZIT") zavrsava = false;
                p.Polazi = polazi; p.Zavrsava = zavrsava;
                if (napomena != null) p.Interno.Add(napomena + " (prevozni put: " + (opisPuta.Length > 0 ? opisPuta : "–") + ").");
            }
            // Stanica1 (ulaz) / Stanica3 (izlaz): šifre deonice KP u r57, tekst r57/r13 i granični kodovi (tmpSinonimi GRANICA), pa zemlja
            // susednog prevoznika (pouzdanost 60); kada se ne može odrediti – NULL i kandidati
            if (polazi) p.Postavi("Stanica1ID", otp, "r16 (voz polazi iz Srbije)", fajl);
            else if (kodOd != null) p.Postavi("Stanica1ID", kodOd, "r57 (šifra početka deonice KP)", fajl);
            else
            {
                var tekstovi = new[] { pre?.Do, iKp >= 0 ? put[iKp].Od : null }.Concat(Prelazi(c)).Concat(new[] { T(c.R20), T(c.R13), T(c.R57), r7 }).ToList();
                var ulaz = TackaPredaje(pk, tekstovi.Take(tekstovi.Count - 3).Concat(new[] { T(c.R20) }), srb);
                // v3.3.4 (F3, UID 1772: r13 „1./DOBOVA Gr SAVSKI MAROF Gr/ŠID Gr“, r50 „0554 DOBOVA Gr 0501 TOVARNIK Gr“, r20 „Franko … Novi Sad“): Stanica1 je granični
                // prelaz iz prevoznog puta (r13 / r50) – franko mesto iz r20 koje nije granica ne potiskuje granicu iz puta
                if (!ulaz.Id.HasValue || !pk.JeGranicna(ulaz.Id.Value))
                {
                    var g = GranicaSrbijeIzPuta(pk, false, T(c.R13), Motor.RubrikaLista(c, "50")?.Tekst, T(c.R57));
                    if (g != null && g.Id.HasValue && pk.JeGranicna(g.Id.Value) && pk.DrzavaStanice(g.Id.Value) == "SRB") ulaz = g;
                }
                if (!ulaz.Id.HasValue || !pk.JeGranicna(ulaz.Id.Value)) ulaz = Granica(pk, tekstovi, Zemlja(pre ?? (iKp < 0 && put.Count > 0 ? put[put.Count - 1] : null)), ulaz);
                p.Postavi("Stanica1ID", NesigurnaTackaPredaje(pk, ulaz), "r57/r13 (preuzimanje od prethodnog prevoznika)", fajl);
            }
            // v3.3.14.1 (B2, korisnik 16.12.): „X (u.m. Y)“ – stanica pravca je X (otpravna / uputna), Y je utovarno mesto pravca (posebno polje, ne Stanica2).
            // Dolazak: r10 (uputna), odlazak: r16 (otpravna), domaći: r16 pa r10; uz to naslov maila i ime fajla.
            Pogodak st2 = null;
            {
                var izvUm = new List<(string, string)>();
                if (polazi) { izvUm.Add(("r16", T(c.R16))); izvUm.Add(("r16", c.R16?.Mesto)); }
                if (zavrsava) { izvUm.Add(("r10", T(c.R10))); izvUm.Add(("r10", c.R10?.Stanica)); }
                izvUm.Add(("naslov maila", naslovMaila)); izvUm.Add(("ime fajla", System.IO.Path.GetFileNameWithoutExtension(fajl)));
                if ((polazi || zavrsava) && UtovarnoMestoPravca(pk, new List<int?> { otp?.Id, up?.Id }, izvUm.ToArray()) is UtovarnoMestoNalaz um) st2 = PostaviUtovarnoMesto(p, um, fajl);   // v3.4.0 (A14): samo „u.m. Y“ → st2 = Y
            }
            if (zavrsava && kodDo != null && (!up.Id.HasValue || up.Id == kodDo.Id)) p.Postavi("Stanica3ID", kodDo, "r57 (šifra kraja deonice KP)", fajl);
            else if (zavrsava) p.Postavi("Stanica3ID", up, "r10/r12 (voz se završava u Srbiji)", fajl);
            else if (kodDo != null) p.Postavi("Stanica3ID", kodDo, "r57 (šifra kraja deonice KP)", fajl);
            else
            {
                var prelazi = Prelazi(c).ToList();
                var tekstovi = new[] { iKp >= 0 ? put[iKp].Do : null, posle?.Od }.Concat(polazi ? prelazi : prelazi.Skip(1)).Concat(new[] { T(c.R20) }).ToList();
                var izlaz = TackaPredaje(pk, tekstovi, srb);
                // v3.3.4 (F2, UID 1766/1784): izlazna granica iz prevoznog puta (r13 / r50 / r57) kada tačka predaje nije granični prelaz u Srbiji
                if ((!izlaz.Id.HasValue || !pk.JeGranicna(izlaz.Id.Value)) && GranicaSrbijeIzPuta(pk, true, T(c.R13), Motor.RubrikaLista(c, "50")?.Tekst, T(c.R57), T(c.R20)) is Pogodak gIz) izlaz = gIz;
                if (!izlaz.Id.HasValue || !pk.JeGranicna(izlaz.Id.Value))
                    izlaz = Granica(pk, tekstovi.Concat(new[] { T(c.R13), Motor.RubrikaLista(c, "50")?.Tekst, T(c.R57), r7 }.Where(x => x != null)), Zemlja(posle ?? (iKp < 0 && put.Count > 0 ? put[0] : null)), izlaz);
                p.Postavi("Stanica3ID", NesigurnaTackaPredaje(pk, izlaz), "r57/r13 (predaja sledećem prevozniku)", fajl);
            }

            // ista stanica na oba kraja deonice KP (granična stanica prepisana na drugi kraj – Drenik: 328 / 328) – deonica nije određena:
            // stanica koja nije iz otpravne/uputne ni iz šifre deonice → NULL i kandidati
            if (p.V["Stanica1ID"] is int s1 && p.V["Stanica3ID"] is int s3 && s1 == s3 && !(polazi && zavrsava))
            {
                var kol = zavrsava ? "Stanica1ID" : "Stanica3ID";
                var po = p.Poreklo.First(x => x.Kolona == kol);
                p.Postavi(kol, null, po.Tekst, po.Rubrika, 0, s1 + " " + "(ista stanica kao na drugom kraju deonice KP)" + (po.Kandidati.Length > 0 ? "; " + po.Kandidati : ""), fajl);
                p.Poreklo.First(x => x.Kolona == kol).Tekst = PodaciPosla.Skrati("deonica KP nije određena – Stanica1 i Stanica3 bi bile ista stanica (" + s1 + "); " + po.Tekst, 1000);
            }

            // v3.2 (tačka 2.1): grupa i stanice po smeru – posao je obrt kola oko Stanice2 (istovar/utovar u Srbiji)
            //   dolazak (otpravna van Srbije, uputna u Srbiji):  grupa 1, Stanica1 = ulazna granica, Stanica2 = uputna, Stanica3 = –
            //   odlazak (otpravna u Srbiji, uputna van Srbije):  grupa 2, Stanica1 = –, Stanica2 = otpravna (utovarno mesto ima prednost), Stanica3 = izlazna granica
            //   tranzit (obe van Srbije, put kroz Srbiju):         grupa 1, Stanica1 = ulazna, Stanica2 = –, Stanica3 = izlazna
            //   domaći (obe u Srbiji):                             grupa 1, Stanica1 = otpravna, Stanica2 = –, Stanica3 = uputna
            PrimeniSmer(p, polazi, zavrsava, otp, up, st2, fajl);
            ProveriGranice(p, pk, c, fajl);
            // v3.2: i posle provere granica – ista granična stanica na oba kraja tranzita (KP KELEBIA-SUBOTICA) se ne prepisuje na drugi kraj
            if (p.VrstaLista == "TRANZIT" && p.V.TryGetValue("Stanica1ID", out var g1v) && g1v is int gr1 && p.V.TryGetValue("Stanica3ID", out var g3v) && g3v is int gr3 && gr1 == gr3
                // v3.6.0 (C2, posao 1865 „Kelebia/Subotica gr- Presevo gr/Tabanovce“, naslov „Subotica gr. - Presevo gr.“): put navodi DVA prelaza u Srbiji, a ulazni je prvi –
                // izlazni je drugi (inače deonica ostaje neodređena, kao ranije)
                && !(DrugaGranicaPuta(pk, gr1, T(c.R13), Motor.RubrikaLista(c, "50")?.Tekst, T(c.R57), naslovMaila) is Pogodak drugaGr && PostaviDruguGranicu(p, drugaGr, gr1, fajl)))
            {
                var po3 = p.Poreklo.FirstOrDefault(x => x.Kolona == "Stanica3ID");
                p.Postavi("Stanica3ID", null, PodaciPosla.Skrati("deonica KP nije određena – Stanica1 i Stanica3 bi bile ista stanica (" + gr1 + "); " + (po3?.Tekst ?? ""), 1000), po3?.Rubrika ?? "r57/r13", 0,
                    gr1 + " (ista stanica kao na drugom kraju deonice KP)" + (po3 != null && po3.Kandidati.Length > 0 ? "; " + po3.Kandidati : ""), fajl);
            }
            p.Datum = DatumDokumenta(c);

            // platilac za deonicu KP: uvek firma iz dokumenta – iz r7 (zapis za srpsku deonicu ili ceo put; „for KP firma“ = firma plaća
            // deonicu KP); nikad iz najave ili ugovora (odluka 14.11.). Firma koja nije u Partnerji → NULL i kandidati.
            var a = kp == null ? null : Provere.AnalizirajR7(r7, kp);
            var pl = a?.ZaSrbiju.FirstOrDefault(x => !x.Kp);
            Pogodak ppR7 = null;
            if (pl != null)
            {
                var pp = pk.Partner(pl.Naziv, UicPlatioca(pl.Naziv, pl.Zapis, kp?.Uic ?? "3212"), null, "platilac"); pp.Tekst = PodaciPosla.Skrati(pl.Zapis, 400) + " → „" + pl.Naziv + "“";
                // v3.3.6 (E5a, UID 2070 / posao 3474): pronađeni partner je platilac DRUGE deonice iste r7 („für MAV strecke ist BUDAMAR LOGISTICS“) → ne upisuje se
                var drugeDeon = a.Platioci.Where(x => !x.PokrivaSrbiju && x.Naziv.Length > 0 && !Provere.IstiPartner(x.Naziv, pl.Naziv)).ToList();
                var sukobDeonice = pp.Id.HasValue ? drugeDeon.FirstOrDefault(x => pk.Partner(x.Naziv, null, null, "platilac")?.Id == pp.Id) : null;
                if (sukobDeonice != null)
                {
                    p.Postavi("PlatilacID", null, pp.Tekst, "r7", 0, "pronađeni partner " + pp.Id + " je platilac druge deonice („" + sukobDeonice.Naziv + "“) – nije upisan", fajl);
                    p.Interno.Add("Platilac nije upisan: r7 za deonicu SRB navodi „" + pl.Naziv + "“, a šifarnik daje partnera " + pp.Id + " koji je platilac druge deonice iste r7 („"
                                  + sukobDeonice.Naziv + "“) – upisati ručno (v3.3.6 E5a).");
                }
                else
                {
                    p.Postavi("PlatilacID", pp, "r7", fajl);
                    ppR7 = pp;
                    // v3.3.6 (E5): KP7-INFO navodi platioca, a PlatilacID ostaje prazan → uvek INTERNO sa razlogom
                    if (!pp.Id.HasValue)
                        p.Interno.Add("Platilac nije upisan: platilac „" + pl.Naziv + "“ iz r7 " + (pp.Kandidati?.Length > 0 ? "ima više kandidata u šifarniku (" + pp.Kandidati + ")" : "nije pronađen u šifarniku")
                                      + " – upisati ručno (v3.3.6 E5).");
                }
            }
            else if (a?.ZaSrbiju.Any(x => x.Kp) == true || (kp != null && kp.JeKp(r7) && Regex.IsMatch(r7 ?? "", @"(?i)(pla[cć]|zahl|pay|frach|fracht)")))
            {
                // v3.3.2 (F1, UID 1698 „16. Plaćanje u RS KP : 3212“): KP 3212 je naša šifra za naplatu, ne platilac – nije „nepronađen platilac“ (bez teksta u poreklu);
                // platilac je nalogodavac (r15 / r7, npr. „RCL Pos AG-0069“ = Rail Cargo Logistic) samo kada je jednoznačan, inače prazno uz INTERNO kandidat
                // v3.3.3 (D, odluka korisnika 1.12.): KP kao platilac za deonicu kroz Srbiju je greška dokumenta (KP7-NIJE-PLATILAC) – PlatilacID ostaje NULL
                // (ručni izbor na formi). INTERNO navodi šta piše i kandidate; (D2) platilac druge deonice („fuer ŽRS Strecke ist Nova Alumina“) nije kandidat.
                var r15 = T(c.R15);
                var drugeDeonice = a?.Platioci.Where(x => !x.PokrivaSrbiju && x.Naziv.Length > 0).Select(x => x.Naziv).ToList() ?? new List<string>();
                var zapisKp = a?.ZaSrbiju.Where(x => x.Kp).Select(x => x.Zapis).FirstOrDefault() ?? PodaciPosla.Skrati(r7, 200);
                var kand = new List<string>();
                foreach (Match nal in Regex.Matches(r15 + "\n" + r7, @"(?i)\b(rail cargo logistic\w*|rcl\b[^\n]{0,30}|[A-Z][\w.&-]+(?: [A-Z][\w.&-]+){0,3} (?:gmbh|ag|d\.?o\.?o\.?|s\.?r\.?l\.?|s\.?a\.?|kft|ltd))"))
                {
                    var naz = nal.Value.Trim();
                    if (drugeDeonice.Any(x => Provere.IstiPartner(x, naz)) || (kp != null && kp.JeKp(naz))) continue;
                    var pn = pk.Partner(naz, null, null, "platilac");
                    var opis = "„" + naz + "“" + (pn?.Id != null && pn.Pouzdanost >= 90 ? " (" + pn.Id + ")" : pn?.Kandidati?.Length > 0 ? " (kandidati: " + pn.Kandidati + ")" : "");
                    if (!kand.Contains(opis)) kand.Add(opis);
                }
                p.Postavi("PlatilacID", null, "", "r7", 0, "KP (UIC 3212) naveden kao platilac za deonicu kroz Srbiju – greška dokumenta (KP7-NIJE-PLATILAC); platilac se bira ručno"
                    + (kand.Count > 0 ? "; mogući platilac (nalogodavac): " + string.Join(", ", kand) : ""), fajl);
                p.Interno.Add("Platilac nije upisan: u dokumentu piše „" + zapisKp + "“ – KP ne može biti platilac za deonicu kroz Srbiju (greška dokumenta, KP7-NIJE-PLATILAC); platilac se bira ručno na formi"
                    + (kand.Count > 0 ? "; mogući platilac (nalogodavac): " + string.Join(", ", kand) : "")
                    + (drugeDeonice.Count > 0 ? "; platioci drugih deonica nisu kandidati: " + string.Join(", ", drugeDeonice) : "") + ".");
            }
            else p.Postavi("PlatilacID", null, PodaciPosla.Skrati(r7, 400), "r7", 0, "platilac za deonicu KP nije pronađen u r7", fajl);
            // v2.9.2 (1): broj ponude (r7, pa r13, pa r14) određuje platioca deonice KP – ponuda ima prednost nad firmom iz r7
            var pon = Provere.PonudaLista0(c);
            if (pon.Oznaka != null && JeBrojPonude(pon.Oznaka) && p.V["BrojPonude"] == null) p.Postavi("BrojPonude", pon.Oznaka, pon.Zapis, pon.Rubrika, 90, pon.Broj.HasValue ? "" : "nije ceo broj – ne traži se u tabeli ponuda", fajl);
            if (pon.Stanje == Ponude.Stanje.Nadjena)
            {
                // v3.3.6 (K9.4, J7 – do odluke korisnika): kada r7 jasno navodi drugog platioca za deonicu SRB nego što glasi ponuda, upisuje se platilac iz r7
                // i INTERNO „ponuda X glasi na Y, a r7 kaže Z – proveriti“ (ranije je ponuda tiho prepisivala r7 – UID 2205, posao 3488)
                var r7Drugi = pl != null && ppR7?.Id != null && !string.IsNullOrWhiteSpace(pl.Naziv) && !Provere.IstiPartner(pl.Naziv, pon.Naziv);
                if (r7Drugi)
                    p.Interno.Add("Ponuda " + pon.Broj + " glasi na " + pon.Naziv + " (šifra " + pon.PartnerId + "), a r7 za deonicu SRB navodi „" + pl.Naziv
                                  + "“ – upisan platilac iz r7; proveriti (v3.3.6 K9/J7).");
                else
                    p.Postavi("PlatilacID", pon.PartnerId, "ponuda " + pon.Broj + " → " + pon.PartnerId + " " + pon.Naziv + "; " + pon.Zapis, pon.Rubrika, 100, "", fajl);
                p.Postavi("BrojPonude", pon.Broj.Value.ToString(CultureInfo.InvariantCulture), pon.Zapis, pon.Rubrika, 100, "", fajl);
                // v3.3.6 (K3): poruke istog upisa se slažu sa upisanim stanjem – platilac nađen preko ponude nije „nije upisan“
                if (!r7Drugi) p.Interno.RemoveAll(x => x.StartsWith("Platilac nije upisan:", StringComparison.Ordinal));
            }
            else if (pon.Stanje == Ponude.Stanje.NijeNadjena && pl == null)
                p.Postavi("PlatilacID", null, PodaciPosla.Skrati(r7, 400), pon.Rubrika, 0, "ponuda " + pon.Broj + " nije pronađena u sistemu KP", fajl);
            else if (pon.Stanje == Ponude.Stanje.Nedostupna && pl == null)
                p.Postavi("PlatilacID", null, PodaciPosla.Skrati(r7, 400), pon.Rubrika, 0, "ponuda " + pon.Broj + " nije proverena – baza nedostupna", fajl);
            // v3.3.0 (G1, K27/K27b): K501 – platilac iz r27 („Platilac prevoznih troškova EurologSystem d.o.o. Beograd“) → PlatilacID; nije u Partnerji → INTERNO
            if (Pravila.K501Provera.JeK501(c))
            {
                var plK = Pravila.K501Provera.Platilac(T(c.R7));
                if (plK != null)
                {
                    var ppK = pk.Partner(plK, null, null, "platilac"); ppK.Tekst = PodaciPosla.Skrati(T(c.R7), 400) + " → „" + plK + "“";
                    p.Postavi("PlatilacID", ppK, "r27 (K501)", fajl);
                    if (!ppK.Id.HasValue) p.Interno.Add("K27b: platilac iz r27 „" + plK + "“ nije pronađen u Partnerji (ni sinonim) – nije upisan" + (ppK.Kandidati?.Length > 0 ? "; kandidati: " + ppK.Kandidati : ""));
                }
                else p.Postavi("PlatilacID", null, PodaciPosla.Skrati(T(c.R7), 400), "r27 (K501)", 0, "platilac za KP nije naveden u r27", fajl);
            }
            // v3.2.3 (A3, 1648/1649 „42-0003-26“ = broj ugovora PKP-a iz r13): BrojPonude se upisuje samo kada ponuda postoji u tabeli ponuda KP
            // (dbo.Ponudba, samo čitanje); inače NULL + INTERNO. Nedostupna baza: vrednost ostaje uz napomenu (nije „nema u tabeli“).
            // v3.3.4 (G2): oznaka ponude KP sa slovima iz r7 („po ponudbi KP št. RC 10/2026“) nije broj iz dbo.Ponudba – upisuje se kako piše (izričito ponuda KP)
            var ponudaKpIzR7 = p.V.TryGetValue("BrojPonude", out var bpv0) && bpv0 is string bps0 && (Regex.IsMatch(bps0, @"^[A-Z]{1,4} ?\d{1,6}/\d{2,4}$") || bps0 == KpPonudaPosleFirme(r7));
            if (!ponudaKpIzR7 && pon.Stanje != Ponude.Stanje.Nadjena && p.V.TryGetValue("BrojPonude", out var bpv) && bpv is string bps && bps.Trim().Length > 0)
            {
                var po0 = p.Poreklo.FirstOrDefault(x => x.Kolona == "BrojPonude");
                var (stanje, zastoPon) = PonudaUTabeli(bps);
                if (stanje != Ponude.Stanje.Nadjena && stanje != Ponude.Stanje.Nedostupna)
                {
                    p.Postavi("BrojPonude", null, po0?.Tekst ?? bps, po0?.Rubrika ?? "r14", 0, "„" + bps + "“ " + zastoPon + " – nije upisano", fajl);
                    p.Interno.Add("Broj „" + bps + "“ (" + (po0?.Rubrika ?? "r14") + ") " + zastoPon + " – BrojPonude nije upisan; proveriti.");
                }
                else if (stanje == Ponude.Stanje.Nedostupna && po0 != null) po0.Kandidati = (po0.Kandidati + "; ponuda nije proverena – tabela ponuda nedostupna").Trim(' ', ';');
            }

            // roba (v2.9.1, tačka 3.1): šifra iz r24, pa r21; bez šifre – naziv robe; više NHM u istom listu → najčešća grupa (Kod4)
            var nhm = NhmSifre(c);
            var izvorNhm = "r24";
            if (nhm.Count == 0) { nhm = NhmIzTeksta(T(c.R21)); izvorNhm = "r21"; }
            Pogodak g1;
            if (nhm.Count > 0)
            {
                var grupe = nhm.GroupBy(Poklapanje.Nhm4).OrderByDescending(g => g.Count()).ToList();
                g1 = grupe.Count == 1 ? pk.Nhm(nhm[0]) : pk.Nhm(grupe[0].Key);
                if (grupe.Count > 1)
                {
                    p.OstaliNhm = string.Join(", ", grupe.Skip(1).Select(g => g.Key + " ×" + g.Count()));
                    g1.Napomena = (g1.Napomena + "; više NHM u listu – grupa " + grupe[0].Key + " ×" + grupe[0].Count() + ", ostali NHM: " + p.OstaliNhm).Trim(' ', ';');
                }
            }
            else
            {
                var naziv = !string.IsNullOrWhiteSpace(c.R21?.OpisRobe) ? c.R21.OpisRobe : "";
                g1 = naziv.Length > 0 ? pk.NhmPoNazivu(naziv) : new Pogodak { Napomena = "r24 prazna, naziv robe nije pročitan" };
                izvorNhm = "r21 (naziv robe)";
            }
            p.Postavi("NHM1", g1, izvorNhm, fajl);
            p.Nhm4 = Poklapanje.Nhm4(pk.NhmRed(g1.Id)?.Kod8 ?? (nhm.Count > 0 ? nhm[0] : ""));
            p.V["NHM2"] = null;
            // mase (v2.9.1, tačka 5.1): sve što postoji, ostalo 0; tara nikad u bruto
            var (tara, neto, bruto, opisMasa) = Mase(c);
            // v3.2 (odluka 24.11., tačka 7, posao 1068 „Tara 164.21 y“): masa iz nepouzdane r25 (OCR šum, ispod 0,80, a nisu upisane sve tri mase
            // koje se slažu) nikad ne ide u posao – NULL + INTERNO. r25 iz API-ja (posle provere) je pouzdana.
            if (NepouzdanaR25(c, tara, neto, bruto, opisMasa) is string zasto)
            {
                p.Interno.Add("Mase iz r25 nisu upisane: " + zasto + " – tara, neto i bruto proveriti ručno.");
                p.Napomene.Add("Mase iz r25 nisu upisane (" + zasto + ").");
                tara = neto = bruto = null;
                opisMasa += " – nije upisano: " + zasto;
            }
            // v3.3.0 (F2, posao 2290 – EMU 02/03 i putnička kola „na sopstvenim točkovima“, r25 270,370 / 40,000 / 310,370): vozilo koje se prevozi kao roba na
            // sopstvenim točkovima (NHM 8601–8606) – neto = masa vozila (zbir), tara 0, bruto = neto
            if (VoziloKaoRoba(p.Nhm4, T(c.R21)) && MasaVozila(T(c.R25), neto, tara, bruto) is double mv)
            {
                neto = mv; tara = 0; bruto = mv;
                opisMasa += " – vozilo na sopstvenim točkovima (NHM " + p.Nhm4 + "): neto = masa vozila " + Tone(mv).ToString(System.Globalization.CultureInfo.InvariantCulture) + " t, tara 0, bruto = neto";
                p.Napomene.Add("Vozilo na sopstvenim točkovima: neto = masa vozila, tara 0, bruto = neto.");
            }
            p.Postavi("Neto1", Tone(neto ?? 0), opisMasa, "r25/r21", neto.HasValue ? (opisMasa.Contains("neto izračunat") ? 80 : 90) : 0, "", fajl);
            p.Postavi("Tara1", Tone(tara ?? 0), opisMasa, "r25/r21", tara.HasValue ? (opisMasa.Contains("tara izračunata") ? 80 : 90) : 0, "", fajl);
            p.Postavi("Bruto1", Tone(bruto ?? 0), opisMasa, "r25/r21", bruto.HasValue ? (opisMasa.Contains("bruto izračunat") ? 80 : 90) : 0, "", fajl);
            p.NetoKg = neto; p.TaraKg = tara; p.BrutoKg = bruto;
            foreach (var k in new[] { "Bruto2", "Neto2", "BrojKola2", "Duzina2", "Tara2" }) p.V[k] = null;
            p.Kola = KolaIzLista(c);
            // v3.8.3 (B4, UID 5133 r21 „Total 15 Tara: 325.019 kgs“, a pročitano 13): red zbira u r21 je broj kola lista
            var brojKola = UkupnoKolaR21(T(c.R21)) is int nUk && nUk > p.Kola.Count ? nUk : Provere.BrojKolaIzPolja(T(c.R21)) is int nPo && nPo > p.Kola.Count ? nPo : p.Kola.Count > 0 ? p.Kola.Count : Provere.BrojKolaUTekstu(T(c.R21)) is int n21 && n21 > 0 ? n21 : Provere.BrojKolaUTekstu(T(c.R18)) is int n18 && n18 > 0 ? n18
                           // v3.2 (tačka 1: GK30 „32 Uagps“, Prahovo CUV „20 empty x … wagon“): broj ispred serije kola ili „empty/leer/prazna“
                           : BrojKolaIzOpisa(T(c.R21)) is int no21 && no21 > 0 ? no21 : BrojKolaIzOpisa(T(c.R18));
            // v3.3.14 (A3, UID 3735 r21 „6 units in total … +1 passenger waggon rented …“): vozila na sopstvenim točkovima i dodatna kola („+1 waggon“) su sva kola voza
            if (VoziloKaoRoba(p.Nhm4, T(c.R21)) && Regex.Match(T(c.R21), @"(?i)\+\s*(\d{1,2})\s+(?:\p{L}+\s+){0,2}(?:wagg?ons?|wagen|vagon\p{L}*|kola|coach\p{L}*)\b") is Match plus && plus.Success)
                brojKola += int.Parse(plus.Groups[1].Value, CultureInfo.InvariantCulture);
            p.Postavi("BrojKola1", brojKola, PodaciPosla.Skrati(T(c.R18) + " / " + T(c.R21), 300), "r18/r21", brojKola > 0 ? 80 : 0, "", fajl);
            // v3.3.14 (A4, N12 – UID 3704 posao 6309, sken CIM: bruto 2.430,75 t pročitan 430,75, tara 526,75 t kao 0,526): masa sa lista čiji red veličine po
            // kolima nema smisla (tara po kolima van 7–45 t, bruto > 140 t ili neto > 110 t po kolima, bruto manji od tare ili neta) se ne upisuje – INTERNO
            // broj kola za proveru: najveći iz r18 / r21 / spiska (r18 često navodi samo prva kola, a r21 „30 cisterni“ – R-E214)
            var brojZaRed = new[] { brojKola, Provere.BrojKolaUTekstu(T(c.R21)), Provere.BrojKolaUTekstu(T(c.R18)), BrojKolaIzOpisa(T(c.R21)), BrojVozilaURecima(T(c.R21) + "\n" + T(c.R18)) }.Max();
            // jedno poznato kolo (r18 – CIM po grupi kola navodi samo prvo kolo, Euro Gas R-L440) nije pouzdan broj za gornju granicu po kolima;
            // donja granica (tara < 7 t za jedna kola) i odnosi masa i dalje važe (code-review 3.3.14, R-L495)
            if (!(tara == 0 && VoziloKaoRoba(p.Nhm4, T(c.R21))) && RedVelicineMasa(tara, neto, bruto, brojZaRed, brojZaRed <= 1) is string redVel)
            {
                foreach (var kol in new[] { "Neto1", "Tara1", "Bruto1" }) p.Postavi(kol, 0m, opisMasa + " – " + redVel, "r25/r21", 0, "nije upisano: " + redVel, fajl);
                p.NetoKg = p.TaraKg = p.BrutoKg = null; tara = neto = bruto = null;   // code-review 3.3.14: odbijene mase ne ulaze u dalje provere
                p.Interno.Add("Mase iz tovarnog lista nisu upisane: " + redVel + " (pročitano: " + PodaciPosla.Skrati(opisMasa, 160) + ") – proveriti, merodavan je spisak kola (CIT 23).");
            }
            // v3.0.1 (3.8): provera smisla – natovarena kola sa neto < 1 t po kolima (Lukavac02: 4,945 t za 26 kola) → neto se ne upisuje (0) + napomena
            // v3.3.11 (X1, #151): prazna samo uz NHM 9921/9922 ili CUV / „prazna“ u r21 bez robe i bez smislenog neta – vrsta lista sama ne odlučuje
            var (prazna0, praznaInterno) = PraznaKolaLista(c.Obrazac, p.Nhm4, neto, brojKola, T(c.R21));
            if (praznaInterno != null) p.Interno.Add(praznaInterno);
            if (NesmislenNeto(neto, brojKola, prazna0, null) is string bezSmisla)
            {
                p.Postavi("Neto1", 0m, opisMasa + " – " + bezSmisla, "r25/r21", 0, "neto nije upisan: " + bezSmisla, fajl);
                p.NetoKg = null;
                p.Napomene.Add("Neto iz tovarnog lista nije upisan: " + bezSmisla);
            }
            p.Postavi("Duzina1", null, "dužina nije u tovarnom listu", "–", 0, "", fajl);
            // v3.2 (tačka 1, GK30): serija upisana u tovarnom listu („32 Uagps“ → U) ima prednost nad izvedenom iz brojeva kola
            var serijaTekst = SerijaIzOpisa(T(c.R21)) is string s21 && s21.Length > 0 ? s21 : SerijaIzOpisa(T(c.R18));
            var serija = serijaTekst.Length > 0 ? serijaTekst : BrojKolaUic.NajcescaOznaka(p.Kola.Select(k => (k, "")));
            p.Postavi("SerijaKola1", serija.Length == 0 ? null : serija, serijaTekst.Length > 0 ? "serija upisana u r21/r18" : p.Kola.Count == 0 ? "brojevi kola nisu u tovarnom listu" : "iz brojeva kola (UIC 438)", "r18", serija.Length > 0 ? 80 : 0, "", fajl);
            p.V["SerijaKola2"] = null;
            // v3.3.4 (G1): RID iz r23 + r21 (UN, klasa, Kemler, PG); broj odobrenja vanredne pošiljke nije RID – napomena
            var (rid, odobrenje, ridBezUn) = RidPodaci(c);
            p.Postavi("RIDBroj1", rid, PodaciPosla.Skrati("r23 „" + Regex.Replace(T(c.R23), @"\s+", " ").Trim() + "“; r21: " + Regex.Replace(T(c.R21), @"\s+", " ").Trim(), 300), "r23/r21", rid != null ? 85 : 0, "", fajl);
            // v3.3.7 (K10, 3700 prazna kola 9922, 3701 ugalj): kućica r23 bez UN broja i bez RID robe (klasa / Kemler) je samo info, INTERNO samo uz RID robu
            if (ridBezUn)
            {
                var ridRoba = (c.R21?.RidKlase?.Count ?? 0) > 0 || KemlerRx.IsMatch(T(c.R21)) || Regex.IsMatch(T(c.R21) + " " + T(c.R18), @"(?i)\b(?:RID|ADR|klasa|class|klasse)\s*\d");
                if (ridRoba && !prazna0) p.Interno.Add("RID je označen u r23, a UN broj nije pronađen u r21/r18 – RID broj nije upisan, proveriti.");
                else p.Napomene.Add("r23 (RID) izgleda označen, a nema UN broja ni RID robe" + (prazna0 ? " (prazna kola)" : "") + " – info, RID nije upisan.");
            }
            if (odobrenje != null) p.Napomene.Add("Broj odobrenja (r7): " + odobrenje + " – nije RID broj.");
            // v3.3.7 (1.1.6, K-RID): agent nikad ne piše OMBroj1/2 (OM broj se unosi samo ručno); klasa i PG idu u napomenu, više UN brojeva → INTERNO
            if (rid != null && RidOpis(c) is string ridOpis)
            {
                p.Napomene.Add(ridOpis);
                if (Common.RidSpisak.Nedostaju(rid, string.Join(";", PosaoIzDokumenata.UnLista(c))).Count > 0) p.Interno.Add("Više RID brojeva nego što staje u polje – RIDBroj „" + rid + "“, svi: " + ridOpis + "; proveriti.");
            }
            p.V["RIDBroj2"] = null;
            // prazna kola: NHM 9921/9922, ili CUV / „prazna“ u r21 bez robe i bez neta (v3.3.11 X1, #151)
            p.Prazna = prazna0;

            // ključ (v2.9.1, tačka 5.8): r62; kada r62 nije potpuna – ref:<r8>|<OtpravnaID>|<UputnaID>; inače dosadašnji ključ lista
            p.KljucPosiljke = Kljuc(c, ref8, otp.Id, up.Id);
            p.Postavi("KljucPosiljke", p.KljucPosiljke == null ? null : PodaciPosla.Skrati(p.KljucPosiljke, 200), p.KljucPosiljke ?? "", "r62 / r8+relacija", 100, "", fajl);
            return p;
        }

        /// <summary>Ključ posla: r62 (Ponavljanja.KljucLista), inače „ref:&lt;r8&gt;|&lt;OtpravnaID&gt;|&lt;UputnaID&gt;“, inače dosadašnji ključ lista (bez OCR teksta kada je moguće).</summary>
        internal static string Kljuc(CimList c, string referenca, int? otpravna, int? uputna)
        {
            var k = Ponavljanja.KljucLista(c);
            // v2.9.2 (3a.1): r62 je ključ samo kada je ispravna (važeći UIC kod zemlje, kontrolna cifra stanice); inače „r62x:“ (ne vezuje
            // poslove – posao se traži po znacima: ID iz naslova, r8, relacija, kola, mase, datum)
            if (k != null && k.StartsWith("r62:", StringComparison.Ordinal))
            {
                // v3.3.6 (K8.1, UID 2199 str. 7: r62 „45500“ sa 0,76 → „drugi list“ → tri posla): nesigurno pročitana r62 (< 0,90) nije ključ – različita
                // r62 znači različit list samo kada su obe pročitane sigurno; list se tada traži po znacima (mase, kola, r8, relacija)
                if (R62Ispravna(c.R62) && !(c.R62.Pouzdanost > 0 && c.R62.Pouzdanost < 0.9)) return k;
                if (referenca != null && (otpravna.HasValue || uputna.HasValue))
                    return "ref:" + Regex.Replace(Slicnost.Osnovno(referenca), @"\s", "") + "|" + (otpravna?.ToString() ?? "") + "|" + (uputna?.ToString() ?? "");
                return "r62x:" + k.Substring(4);
            }
            if (referenca != null && (otpravna.HasValue || uputna.HasValue))
                return "ref:" + Regex.Replace(Slicnost.Osnovno(referenca), @"\s", "") + "|" + (otpravna?.ToString() ?? "") + "|" + (uputna?.ToString() ?? "");
            return k;
        }

        /// <summary>UIC kodovi zemalja (UIC 920-14) – r62 sa drugom oznakom zemlje nije ključ („12 16201-6“ umesto „72“).</summary>
        internal static readonly HashSet<string> UicKodoviZemalja = new HashSet<string>
        {
            "10", "20", "21", "22", "23", "24", "25", "26", "27", "28", "29", "30", "31", "32", "33", "40", "41", "42", "43", "44", "49", "50", "51", "52", "53", "54", "55",
            "56", "57", "58", "59", "60", "61", "62", "63", "64", "65", "66", "67", "68", "70", "71", "72", "73", "74", "75", "76", "78", "79", "80", "81", "82", "83", "84",
            "85", "86", "87", "88", "90", "91", "92", "93", "94", "95", "96", "97", "98", "99",
        };

        /// <summary>
        /// v2.9.2 (3a.1): r62 je ispravna – važeći UIC kod zemlje, i kontrolna cifra šifre stanice (5 cifara + kontrolna, Luhn kao
        /// u UIC 920-2) se slaže kada je navedena. Broj otpravljanja nema proverljivu kontrolnu cifru.
        /// </summary>
        internal static bool R62Ispravna(Identifikacija r)
        {
            if (r == null) return false;
            var z = Regex.Replace(r.Zemlja ?? "", @"\D", "");
            if (z.Length != 2 || !UicKodoviZemalja.Contains(z)) return false;
            var st = Regex.Replace(r.Stanica ?? "", @"\D", "");
            if (st.Length == 6 && !KontrolnaStanice(st.Substring(0, 5), st[5])) return false;
            return true;
        }

        /// <summary>Kontrolna cifra šifre stanice (5 cifara): Luhn – s desna, svaka druga cifra ×2 počev od poslednje.</summary>
        internal static bool KontrolnaStanice(string pet, char kontrolna)
        {
            if (pet.Length != 5 || !char.IsDigit(kontrolna)) return false;
            int zbir = 0;
            for (int i = 0; i < 5; i++)
            {
                var d = pet[4 - i] - '0';
                var x = i % 2 == 0 ? d * 2 : d;
                zbir += x / 10 + x % 10;
            }
            return (10 - zbir % 10) % 10 == kontrolna - '0';
        }

        /// <summary>
        /// v2.9.1 (5.8): vrednost r8/r14 samo ako liči na oznaku – slova/cifre/crtice, bar 3 alfanumerička znaka, bez znakova kao ©, |;
        /// iz „il 1 42-0003-26“ → „42-0003-26“. Inače null („©j 520 o 0“, „Bj 5 2 0 1 0 0“, „sie –“).
        /// </summary>
        internal static string Oznaka(string tekst)
        {
            var t = Regex.Replace(tekst ?? "", @"\s+", " ").Trim();
            // v3.3.4 (zlatni skup 1375, API r8 „Train no:279F“): natpis i broj bez razmaka – „no:279F“ → „no: 279F“ (inače je izabrana reč „Train“)
            t = Regex.Replace(t, @"(?i)(?<=\b(?:no|nr|br|n°|nº)\.?)[:#](?=\d)|(?<=\b(?:no|nr|br))\.(?=\d)", m => m.Value + " ");
            if (t.Length == 0) return null;
            if (Regex.IsMatch(t, @"[©®|¦§«»°¬~^`´¨\\{}\[\]<>]")) return null;
            // v3.1 (3.0.6 tačka 4.10): oznaka voza „SAD-HER 81“, „HER-SAD 82“, „Coal 17“ – naziv i broj zajedno, ne seći na „SAD-HER“
            if (Regex.IsMatch(t, @"^[\p{L}][\p{L}\-/]{1,20}\s+\d{1,4}[\p{L}]?$")) return t;
            var tokeni = t.Split(' ').Select(x => x.Trim('.', ',', ';', ':', '(', ')', '"', '\'', '„', '“', '”')).Where(x => x.Length > 0).ToList();
            // v3.0: donja crta je deo oznake voza („SBGT26_SRB04“)
            bool Dobar(string x) => Regex.IsMatch(x, @"^[\p{L}\d][\p{L}\d\-/\._]*[\p{L}\d]$") && Regex.Matches(x, @"[\p{L}\d]").Count >= 3;
            var dobri = tokeni.Where(Dobar).ToList();
            if (dobri.Count == 0) return null;
            var sum = tokeni.Count(x => x.Length <= 2);
            // OCR šum: većina reči su jedno-dva slova, a nijedna oznaka nema crticu/kosu crtu ili 5+ znakova
            var jaki = dobri.Where(x => Regex.IsMatch(x, @"[\-/]") && Regex.IsMatch(x, @"\d") || x.Length >= 5).ToList();
            if (sum * 2 >= tokeni.Count && jaki.Count == 0) return null;
            // ceo tekst kada je čist („LDC8-HAMMNOV1“, „SAD HER 79“, „Budamar Coal 17“): kratke reči su manjina, sve reči su slova/cifre
            // v3.3.2 (I, 2451: r8 „AG-0069 - CDEE S 2078“ → „AG-0069“): samostalna crtica između delova oznake je deo oznake (cela oznaka, radi pretrage)
            var bezCrtica = tokeni.Where(x => x != "-" && x != "–").ToList();
            if (bezCrtica.Count(x => x.Length <= 2) * 2 < bezCrtica.Count + 1 && bezCrtica.Count >= 2 && tokeni.Count > bezCrtica.Count && bezCrtica.All(x => Regex.IsMatch(x, @"^[\p{L}\d][\p{L}\d\-/\._]*$")) && t.Length <= 100) return t;
            if (sum * 2 < tokeni.Count && tokeni.All(x => Regex.IsMatch(x, @"^[\p{L}\d][\p{L}\d\-/\._]*$")) && t.Length <= 100) return t;
            var izbor = (jaki.Count > 0 ? jaki : dobri).OrderByDescending(x => Regex.IsMatch(x, @"\d") && Regex.IsMatch(x, @"[\-/]")).ThenByDescending(x => x.Length).First();
            return PodaciPosla.Skrati(izbor, 100);
        }

        /// <summary>v3.0.2 (5.5): referenca bez natpisa „Train no.“, „Train no:“, „Zug Nr.“, „Voz br.“, „Vlak č.“, „Vonat sz.“ („Train no. 256F“ → „256F“).</summary>
        /// <summary>v3.1 (3.0.6 tačka 4.10, posao 1040 „O04NISBAR26“): slovo O ispred ili između cifara u oznaci je nula („004NISBAR26“).</summary>
        internal static string OcrNula(string oznaka)
        {
            if (string.IsNullOrEmpty(oznaka)) return oznaka;
            var t = Regex.Replace(oznaka, @"(?<![\p{L}])[OoО](?=\d)", "0");
            return Regex.Replace(t, @"(?<=\d)[OoО](?=\d)", "0");
        }

        /// <summary>
        /// v3.3.11 (D5 / K6): jedna srpska stanica koja nije granična u naslovu maila („Šid (Kukujevci)“ → Kukujevci) – delovi naslova po zagradama, zarezima i crticama;
        /// više različitih stanica ili nijedna → null.
        /// </summary>
        internal static Pogodak SrpskaStanicaIzNaslova(Poklapanje pk, string naslov)
        {
            if (pk == null || string.IsNullOrWhiteSpace(naslov)) return null;
            var delovi = Regex.Split(naslov, @"[(),;/–]|\s-\s|^\s*(?:re|fw|fwd|aw|wg)\s*:", RegexOptions.IgnoreCase).Select(x => x.Trim())
                .Where(x => x.Length >= 3 && Regex.IsMatch(x, @"\p{L}{3}")).Distinct().ToList();
            var nadjene = new List<Pogodak>();
            foreach (var d in delovi)
            {
                var st = pk.Stanica(d, samoDrzave: new[] { "SRB" });
                if (st?.Id is int id && pk.DrzavaStanice(id) == "SRB" && !pk.JeGranicna(id) && nadjene.All(x => x.Id != id)) nadjene.Add(st);
            }
            return nadjene.Count == 1 ? nadjene[0] : null;
        }

        /// <summary>v3.1 (3.0.6 tačka 4.10): oznaka voza iz naslova maila – „HER-SAD 82“, „SAD-HER 81“, „HER-SAD83“ (dve grupe slova sa crticom + broj).</summary>
        internal static string OznakaVozaIzNaslova(string naslov)
        {
            var m = Regex.Match(naslov ?? "", @"(?<![\p{L}\d])(?<o>\p{Lu}{2,6}-\p{Lu}{2,6})\s?(?<b>\d{1,4})(?!\d)");
            return m.Success ? m.Groups["o"].Value + " " + m.Groups["b"].Value : null;
        }

        /// <summary>
        /// v3.6.0 (C3, Referenca prazna 45 %): oznaka voza / serije iz naslova maila ili imena fajla – „HER-SAD 82“, „296F“, „26G750“, „009BARNIS26“,
        /// „Budamar Coal 19“, „SBGT26_SRB05“, „voz 284“ / „Train 18“, „exSDEE17“. Samo čist tekst (naslov, ime fajla) – nikad OCR.
        /// </summary>
        /// <summary>
        /// v3.8.5 (B7): tekst je prevozni put sa prevoznicima (rubrika 13), a ne stanica – „via“ ili oznaka 13.1/13.2/13.3 i bar dva prevoznika (naziv ili UIC šifra). Čista funkcija.
        /// </summary>
        internal static bool TekstJePrevozniPut(string t)
        {
            if (string.IsNullOrWhiteSpace(t)) return false;
            if (!Regex.IsMatch(t, @"(?i)(?<!\p{L})via(?!\p{L})|(?<!\d)13\s?[.,]\s?[123](?!\d)")) return false;
            return Regex.Matches(t, @"(?<![\p{L}\d])(KP|HEC|S2|TP|CFI|SRBK|CFL|RCA|RCC|ÖBB|OBB|DB|CDC|ZSSK|PKP|MRS|SBB|GKB|FOX|HŽ|HZ|SŽ|SZ|ŽFBH|ŽRS|3212|21\d\d|22\d\d|3[1-5]\d\d)(?![\p{L}\d])")
                .Cast<Match>().Select(m => m.Value).Distinct().Count() >= 2;
        }

        internal static string OznakaVozaIzTeksta(string tekst)
        {
            if (string.IsNullOrWhiteSpace(tekst)) return null;
            if (OznakaVozaIzNaslova(tekst) is string a) return a;
            var t = tekst.Replace('_', ' ');
            Match m;
            if ((m = Regex.Match(tekst, @"(?<![\p{L}\d])(?<v>\p{Lu}{3,5}\d{2}_\p{Lu}{2,4}\d{1,3})(?![\p{L}\d])")).Success) return m.Groups["v"].Value;   // SBGT26_SRB05
            if ((m = Regex.Match(t, @"(?<![\p{L}\d])(?<v>\d{3}\p{Lu}{6}\d{2})(?![\p{L}\d])")).Success) return m.Groups["v"].Value;                  // 009BARNIS26
            if ((m = Regex.Match(t, @"(?<![\p{L}\d])(?<v>\d{2}\p{Lu}\d{3,4})(?![\p{L}\d])")).Success) return m.Groups["v"].Value;                    // 26G750
            if ((m = Regex.Match(t, @"(?<![\p{L}\d])(?<v>\p{Lu}\p{Ll}+\s+(?:Coal|Coke|Ore)\s+\d{1,3})(?![\p{L}\d])")).Success) return m.Groups["v"].Value;   // Budamar Coal 19
            if ((m = Regex.Match(t, @"(?<![\p{L}\d])(?:ex\s?)?(?<v>\p{Lu}{4,5}\d{2})(?![\p{L}\d])")).Success && Regex.IsMatch(t, @"(?i)(?<![\p{L}])ex\s?" + m.Groups["v"].Value)) return m.Groups["v"].Value;   // exSDEE17
            if ((m = Regex.Match(t, @"(?i)(?<![\p{L}\d])(?:voz|vlak|vonat|train|zug|tren)\s*(?:br\.?|broj|no\.?|nr\.?|n°)?\s*:?\s*(?<v>\d{2,5}\s?[EF]?)(?![\p{L}\d])(?![.,/:]\d)")).Success)   // code-review 3.6.0: „Voz 22.12.“ je datum
                return Regex.Replace(m.Groups["v"].Value.Trim(), @"\s+", "");
            if ((m = Regex.Match(t, @"(?<![\p{L}\d./-])(?<v>\d{2,5}\s?[EF])(?![\p{L}\d])")).Success) return Regex.Replace(m.Groups["v"].Value, @"\s+", "");   // 296F
            return null;
        }

        internal static string BezNatpisaVoza(string oznaka)
        {
            if (string.IsNullOrWhiteSpace(oznaka)) return oznaka;
            var t = Regex.Replace(oznaka, @"(?i)^\s*(train|zug|voz|vlak|vonat|tren|pociąg|pociag)(?!\p{L})\s*(no|nr|br|č|c|n°|nº|number|nummer|broj|sz|číslo|cislo)?\s*[.:#]?\s*", "").Trim();
            return t.Length >= 2 ? t : oznaka;
        }

        /// <summary>
        /// v3.0.1 (3.9): broj ponude – ceo broj (ponuda KP, „8957“) ili obrazac stranog ugovora sa crticama („42-0003-26“). Nije broj ponude:
        /// „Kuty br/Lanzhot br“, „KP2026“, „0362.03“.
        /// </summary>
        internal static bool JeBrojPonude(string s)
        {
            var t = (s ?? "").Trim();
            // v3.1 (3.0.6 tačka 4.9, posao 1027 „2026“ iz „KP 2026“ u r13/r14): broj koji liči na godinu (1990–2039) i UIC KP-a (3212) nikad nisu ponuda
            if (Regex.IsMatch(t, @"^(199\d|20[0-3]\d)$") || t == "3212") return false;
            // v3.3.4 (G2): i oznaka ponude KP sa slovima („RC 10/2026“)
            return Regex.IsMatch(t, @"^\d{1,9}$") || Regex.IsMatch(t, @"^\d{1,6}(-\d{1,6}){1,3}$") || Regex.IsMatch(t, @"^[A-Z]{1,4} ?\d{1,6}/\d{2,4}$");
        }

        /// <summary>
        /// v3.0.1 (3.8/3.9): razlog zašto oznaka iz r8 nije referenca, ili null: PIB / matični broj (iste cifre su u r1–r6 ili uz PIB/MB/IČO/VAT),
        /// natpis obrasca („Referenz“, „Рефернним“), OCR šum (malo smislenih znakova).
        /// </summary>
        internal static string NijeReferenca(string oznaka, string r8, CimList c)
        {
            // v3.1 (3.0.6 tačka 4.10, UID 047 „Falcon CZ 5287; SK: Falcon“): tekst izjave iz r7 (oznaka mreže sa dvotačkom „SK:“, „CZ:“) nije referenca
            if (Regex.IsMatch(r8 ?? "", @"(?:^|[;,]\s*)\p{Lu}{2,3}\s*:\s*\p{L}") && (r8 ?? "").Contains(";")) return "tekst izjave (oznaka mreže „XX:“), ne referenca";
            var cif = Regex.Replace(oznaka ?? "", @"\D", "");
            if (cif.Length >= 8 && Regex.Replace(oznaka, @"[\d\s""'/.\-]", "").Length == 0)
            {
                var stranke = string.Join(" ", new[] { c.R1?.Tekst, c.R1?.Pdv, c.R4?.Tekst, c.R4?.Pdv, Motor.RubrikaLista(c, "2")?.Tekst, Motor.RubrikaLista(c, "3")?.Tekst,
                                                       Motor.RubrikaLista(c, "5")?.Tekst, Motor.RubrikaLista(c, "6")?.Tekst });
                if (Regex.Replace(stranke, @"\D", "").Contains(cif)) return "PIB / matični broj stranke";
            }
            if (cif.Length >= 8 && Regex.IsMatch(r8 ?? "", @"(?i)\b(PIB|MB|MBR|JMBG|IČO|ICO|JČO|DIČ|DIC|VAT|USt|Tax|OIB|EIK|CUI)\b")) return "PIB / matični broj";
            // samo cifre (8+), bez slova – PIB / matični broj stranke iz susedne rubrike (UID 62: „"600 7205003/“ = JČO primaoca u r6)
            if (cif.Length >= 8 && !Regex.IsMatch(oznaka, @"\p{L}")) return "broj bez slova (PIB / matični broj)";
            var bezCifara = !Regex.IsMatch(oznaka, @"\d");
            if (bezCifara && Regex.IsMatch(oznaka.Trim(), @"(?i)^(ref|реф|absend|odes[ií]l|exp[ée]d|r[ée]f[ée]renc)\p{L}*\.?$")) return "natpis obrasca";
            // v3.7.0 (A5): „exRuSz008/26“, „ex SDEE17“ – oznaka prethodnog voza (ex + oznaka serije/voza), ne OCR šum
            if (OznakaPrethodnogVoza(oznaka)) return "oznaka prethodnog voza";
            if (Citljivost.Smisao(oznaka) < Citljivost.PragSmisla) return "OCR šum";
            return null;
        }

        /// <summary>v3.7.0 (A5): „ex“ + oznaka voza ili serije (slova i cifre, opciono „/yy“).</summary>
        internal static bool OznakaPrethodnogVoza(string oznaka) =>
            Regex.IsMatch((oznaka ?? "").Trim(), @"(?i)^ex[\s.:\-]*(?=[\p{L}\d]*\d)[\p{L}\d]{2,12}(?:[/\-]\d{2,4})?$");

        /// <summary>v3.2.5 (B): obične reči koje stoje u r8 umesto reference (prazna kola, uputa na spisak, natpis).</summary>
        private static readonly Regex ObicnaRecReference = new Regex(@"(?i)^(empty|leere?|prazn[aieo]?|prazna kola|wagon\s*-?\s*lists?|wagonlists?|wagenlisten?|siehe|see|vidi|vidjeti|attached|anbei|beiliegend|prilog|u prilogu|beilage|lista? kola|spisak|total|ukupno|keine|none|n/?a|nema)$", RegexOptions.Compiled);

        /// <summary>
        /// v3.2.5 (B, 1734 „empty“, 1735 „količinu težinu“, 1736 „količinu i težinu rohe Cargo Logistics-BH d. 0.0“ – izjava pošiljaoca iz r7 koja je
        /// OCR-om prešla u r8): referenca mora da ima bar jednu cifru, ne sme biti obična reč (empty, leer, prazna, wagon list, Wagenliste, siehe…) niti
        /// rečenica (više od 3 reči sa slovima). Vraća razlog ili null. Isto pravilo važi za vezivanje događaja po referenci (A5).
        /// </summary>
        internal static string NijeOznakaReference(string oznaka)
        {
            var t = Regex.Replace(oznaka ?? "", @"\s+", " ").Trim();
            if (t.Length == 0) return "prazno";
            var reci = t.Split(' ').Count(x => Regex.Matches(x, @"\p{L}").Count >= 2);
            if (reci > 3) return "rečenica (" + reci + " reči), ne referenca";
            var slova = Regex.Replace(Regex.Replace(t, @"[^\p{L}/ ]", " "), @"\s+", " ").Trim();
            // obična reč ili niz običnih reči („siehe Wagenliste 1“) uz najviše dve cifre
            var sveObicne = slova.Length > 0 && (ObicnaRecReference.IsMatch(slova) || slova.Split(' ').All(x => ObicnaRecReference.IsMatch(x)));
            if (sveObicne && Regex.Replace(t, @"\D", "").Length <= 2) return "obična reč („" + slova + "“), ne referenca";
            if (!Regex.IsMatch(t, @"\d")) return "bez cifre, ne referenca";
            return null;
        }

        /// <summary>
        /// v3.0.1 (3.8, Lukavac02 „Kostolac“ iz „Franko prevoznina (X) Kost…“): tačka predaje iz teksta (r57/r13/r20) koja nije granična stanica
        /// upisuje se samo kada je pouzdano prepoznata (≥ 95); inače NULL i kandidati.
        /// </summary>
        internal static Pogodak NesigurnaTackaPredaje(Poklapanje pk, Pogodak g)
        {
            if (g == null || !g.Id.HasValue || pk.JeGranicna(g.Id.Value) || g.Pouzdanost >= 95) return g;
            return new Pogodak { Tekst = g.Tekst, Pouzdanost = 0, Kandidati = (g.Id + " (" + g.Pouzdanost + ", nije granična stanica)" + (g.Kandidati.Length > 0 ? "; " + g.Kandidati : "")).Trim(),
                                 Napomena = "tačka predaje iz teksta nije pouzdana (nije granična stanica) – nije upisano" };
        }

        /// <summary>
        /// v3.0.1 (3.8): provera smisla neta – natovarena kola sa neto &lt; 1 t po kolima, ili zbir &lt; 1 % ili &gt; 300 % od r25 → razlog (vrednost se ne upisuje); null ako je u redu.
        /// </summary>
        /// <summary>v3.3.11 (X1, #151): r21 izričito kaže da su kola prazna (sr lat/ćir, hr, sl, bs, en, de, hu, ro, bg, ru/uk, sk/cs, pl, it, tr, fr).</summary>
        internal static readonly Regex PraznaR21Rx = new Regex(@"(?i)\b(?:prazn\w*|празн\w*|порожн\w*|пуст\w*|empty|leer\w*|üres\w*|ures|goal[eă]\w*|vuot[oi]|vide|vides|prázdn\w*|prazdn\w*|pust[eay]\w*|boş)\b", RegexOptions.Compiled);

        /// <summary>
        /// v3.3.11 (X1, #151 – izvedeno iz odluke 3.12. 20:24 „samo i isključivo ako je NHM 9922“): kola su prazna kada je NHM 9921/9922, ili kada r21 izričito
        /// kaže „prazna“ / lista je CUV – ali samo ako list ne nosi robu (NHM robe) ni smislen neto (≥ 1 t po kolima; Lukavac02 4,945 t za 26 kola nije neto).
        /// Vrsta lista (CUV, „X u kućici“) sama nikad ne uključuje logiku praznih kola: CUV sa robom → nisu prazna + INTERNO.
        /// </summary>
        internal static (bool prazna, string interno) PraznaKolaLista(string obrazac, string nhm4, double? netoKg, int brojKola, string r21)
        {
            nhm4 = nhm4 ?? "";
            if (Regex.IsMatch(nhm4, "^992[12]$")) return (true, null);
            var nhmRobe = Regex.IsMatch(nhm4, @"^\d{4}$");
            var netoIma = netoKg > Math.Max(1, brojKola) * 1000.0;
            var cuv = string.Equals(obrazac, "CUV", StringComparison.OrdinalIgnoreCase);
            var r21Prazna = PraznaR21Rx.IsMatch(r21 ?? "");
            if (nhmRobe || netoIma)
                return (false, cuv || r21Prazna
                    ? "Vrsta lista " + (cuv ? "CUV" : "„prazna“ u r21") + ", a list nosi robu (" + (nhmRobe ? "NHM " + nhm4 : "") + (nhmRobe && netoIma ? ", " : "") + (netoIma ? "neto " + Tone(netoKg.Value).ToString("N3", CultureInfo.GetCultureInfo("sr-Latn-RS")) + " t" : "")
                      + ") – kola nisu prazna (#151), mase i NHM iz lista; vrstu lista proveriti."
                    : null);
            return (cuv || r21Prazna, null);
        }

        internal static string NesmislenNeto(double? netoKg, int brojKola, bool prazna, double? r25NetoKg)
        {
            if (prazna || !(netoKg > 0)) return null;
            var sr = CultureInfo.GetCultureInfo("sr-Latn-RS");
            if (brojKola > 0 && netoKg.Value / brojKola < 1000)
                return "neto " + (netoKg.Value / 1000).ToString("N3", sr) + " t za " + brojKola + " kola (manje od 1 t po kolima)";
            // v3.0.2 (5.3): više od 100 t po kolima – nemoguće (pogrešna kolona ili jedinica)
            if (brojKola > 0 && netoKg.Value / brojKola > 100000)
                return "neto " + (netoKg.Value / 1000).ToString("N3", sr) + " t za " + brojKola + " kola (više od 100 t po kolima)";
            if (r25NetoKg > 0 && (netoKg.Value < 0.01 * r25NetoKg.Value || netoKg.Value > 3 * r25NetoKg.Value))
                return "neto " + (netoKg.Value / 1000).ToString("N3", sr) + " t prema r25 " + (r25NetoKg.Value / 1000).ToString("N3", sr) + " t (van 1 %–300 %)";
            return null;
        }

        /// <summary>Broj ponude iz r7: „KP Ponuda 8957“, „Ponuda br. 42-0003-26“, „Offer 8957“.</summary>
        /// <summary>
        /// v3.3.5 (nacrt t. 6, UID 1806 „Payer for RS streche is Lokomotiva d.o.o. KP 7492/25“): „KP &lt;broj&gt;/&lt;godina&gt;“ odmah iza naziva firme (pravni oblik)
        /// je broj ponude KP → „7492/25“. „KP 42/26“ bez firme ispred (referenca, odluka 1.12. za 2546) se ne dira.
        /// </summary>
        internal static string KpPonudaPosleFirme(string r7)
        {
            var m = Regex.Match(r7 ?? "", @"(?i)(?:d\.?\s?o\.?\s?o\.?|gmbh|ltd\.?|s\.?r\.?l\.?|a\.?\s?d\.?|kft\.?|s\.?p\.?a\.?|sp\.?\s?z\s?o\.?\s?o\.?|a\.?s\.?)\s*[,;]?\s*(?=KP\s*\d)");
            return m.Success ? Provere.KpPonudaIzaFirme(r7.Substring(m.Index + m.Length)) : null;
        }

        internal static string PonudaIzR7(string r7)
        {
            // v3.3.4 (G2, UID 1772 r7 „Plačnik prevoza na RS je SŽ TP po ponudbi KP št. RC 10/2026“): slovenački „ponudbi … št.“ i oznaka sa slovima
            // ispred broja („RC 10/2026“) – broj ponude KP, ne referenca
            var ms = Regex.Match(r7 ?? "", @"(?i)(?<!\p{L})(?:ponudb[aei]|ponud[aeiu])\s+(?:\S{1,4}\s+)?(?:št\.?|st\.?|br\.?|broj|no\.?|nr\.?)\s*[:#]?\s*(?<p>[A-Z]{1,4}\s?\d{1,6}\s?/\s?\d{2,4})(?![\d/])");
            if (ms.Success) return Regex.Replace(ms.Groups["p"].Value, @"\s*/\s*", "/");
            // v3.3.5 (nacrt t. 6, UID 1806 „Payer for RS streche is Lokomotiva d.o.o. KP 7492/25“): „KP <broj>/<godina>“ iza naziva firme je broj ponude KP
            if (KpPonudaPosleFirme(r7) is string kpPon) return kpPon;
            // v3.3.7 (K8): „KP SRB 8957“ / „KP RS: 8957“ / „KP 8957“ uz platioca ili deonicu SRB je broj ponude KP za deonicu kroz Srbiju, nije KP kao platilac;
            // UIC šifra KP (3212) i „KP - 2178 HŽC“ (UIC drugog prevoznika uz naziv) nisu ponuda. Ponuda važi tek kada je nađena u tabeli ponuda (Ponude).
            var mk = Regex.Match(r7 ?? "", @"(?i)(?<!\p{L})KP\s*(?:SRB|RS|SRBIJA|SERBIA)?\s*[:.]?\s*(?<p>\d{3,6})(?:\s?/\s?(?<g>\d{2,4}))?(?![\d/])(?!\s*-?\s*\p{Lu}{2,4}\b)");
            if (mk.Success && mk.Groups["p"].Value != "3212"
                && Regex.IsMatch(r7, @"(?i)(?<!\p{L})(SRB|RS|Srbij\w*|Serbi\w*|payer|zahler|platilac|plati\w*|p[łl]atnik|ponud\w*|offer|angebot)(?!\p{L})"))
                return mk.Groups["p"].Value + (mk.Groups["g"].Success ? "/" + mk.Groups["g"].Value : "");
            var m = Regex.Match(r7 ?? "", @"(?i)(?<!\p{L})(?:ponud[aeiu]|offer|angebot|ajánlat)\s*(?:br\.?|broj|no\.?|nr\.?|number)?\s*[:#]?\s*([\p{L}\d][\p{L}\d\-/]{2,30})");
            return m.Success && Regex.IsMatch(m.Groups[1].Value, @"\d") ? Oznaka(m.Groups[1].Value) : null;
        }

        /// <summary>NHM šifre iz teksta (r21, spisak): „993100 TANK KONTEYNER“, „48109200 – Papír“, „NHM 2520 10“.</summary>
        internal static List<string> NhmIzTeksta(string t)
        {
            var l = new List<string>();
            foreach (Match m in Regex.Matches(t ?? "", @"(?i)(?:nhm|hs|code|šifra|sifra)?\s*(?<![\d.,/\-])(\d{4}(?:[ .]?\d{2}){1,2})(?![\d.,/\-])"))
            {
                var d = Regex.Replace(m.Groups[1].Value, @"\D", "");
                if ((d.Length == 6 || d.Length == 8) && !Regex.IsMatch(d, @"^(19|20)\d\d") && !l.Contains(d)) l.Add(d);
            }
            return l;
        }

        /// <summary>
        /// v2.9.1: početak i kraj deonice KP iz šifara u r57 („72 0711 210013“): četvorocifrena šifra = granični prelaz (tmpSinonimi GRANICA),
        /// 5–7 cifara = stanica (uz „72“ ispred); samo stanice u Srbiji. null kada šifra nije pronađena.
        /// </summary>
        internal static (Pogodak od, Pogodak @do) SifreDeonice(Poklapanje pk, PrevoznikNaPutu kp)
        {
            if (kp == null || string.IsNullOrWhiteSpace(kp.Deonica)) return (null, null);
            var tok = Regex.Matches(kp.Deonica, @"\d+(?:-\d)?").Cast<Match>().Select(m => m.Value).ToList();
            var st = new List<Pogodak>();
            for (int i = 0; i < tok.Count; i++)
            {
                var t = tok[i]; var c = Regex.Replace(t, @"\D", "");
                if (c == "72" && i + 1 < tok.Count) continue;   // oznaka zemlje ispred šifre
                var zemlja = i > 0 && tok[i - 1] == "72" ? "72" : "";
                Pogodak g = null;
                if (c.Length == 4) g = pk.Granica(c);
                else if (c.Length >= 5 && c.Length <= 7) g = pk.Stanica(null, (zemlja.Length > 0 ? zemlja : "72") + c, null, false, new[] { "SRB" }, samoDrzave: new[] { "SRB" });
                if (g != null && g.Id.HasValue && pk.DrzavaStanice(g.Id.Value) == "SRB") { g.Tekst = "r57: " + kp.Deonica + " (šifra " + t + ")"; st.Add(g); }
            }
            if (st.Count < 2) return (null, null);
            return (st[0], st[st.Count - 1]);
        }

        private static readonly HashSet<string> SusedneZemlje = new HashSet<string> { "HU", "HR", "RO", "BG", "MK", "BA", "MNE", "AL" };

        /// <summary>
        /// v2.9.1 (5.3): prevoznik iz r57 je na strani deonici susednoj Srbiji – deonica se završava/počinje na graničnom prelazu sa Srbijom
        /// (tmpSinonimi GRANICA), ili je stanica deonice u susednoj zemlji; bez podataka o deonici – prihvata se (kao do sada).
        /// </summary>
        private static bool SusedSrbije(Poklapanje pk, PrevoznikNaPutu x)
        {
            if (string.IsNullOrWhiteSpace(x.Deonica)) return true;
            if (pk.Granica(x.Deonica).Id.HasValue) return true;
            var d = DrzaveDeonice(pk, x);
            return d == null || d.Any(SusedneZemlje.Contains);
        }

        /// <summary>Država deonice prevoznika (stanica iz deonice r57 van Srbije), za izbor partnera i graničnog prelaza.</summary>
        private static string[] DrzaveDeonice(Poklapanje pk, PrevoznikNaPutu x)
        {
            foreach (var t in new[] { x.Od, x.Do })
            {
                if (string.IsNullOrWhiteSpace(t)) continue;
                var st = pk.Stanica(t);
                if (st.Id.HasValue && pk.DrzavaStanice(st.Id.Value) is string dz && dz.Length > 0 && dz != "SRB") return new[] { dz };
            }
            return null;
        }

        /// <summary>
        /// v3.3.4 (F2, F3): prvi granični prelaz u Srbiji u prevoznom putu (delovi razdvojeni sa „/“, „–“, „;“ ili novim redom, redom kojim se prolaze) –
        /// „1./DOBOVA Gr SAVSKI MAROF Gr/ŠID Gr“ → Šid gr., „0554 DOBOVA Gr 0501 TOVARNIK Gr“ → Šid gr. (Tovarnik = Šid), „Sonta – Bogojevo/Erdut“ → Bogojevo gr.
        /// </summary>
        internal static Pogodak GranicaSrbijeIzPuta(Poklapanje pk, params string[] tekstovi) => GranicaSrbijeIzPuta(pk, null, tekstovi);

        /// <summary>
        /// v3.3.4 (F2, UID 1766 r50 „72 14305-7, 72 0620, 52 560, 52 0703, 75 0703“): bez naziva prelaza – susedna zemlja iz redosleda UIC šifara zemalja u putu
        /// (posle 72 za izlaz, pre 72 za ulaz) i jedini prelaz prema toj zemlji (tmpSinonimi GRANICA po zemlji, npr. BG → Dimitrovgrad gr.).
        /// </summary>
        internal static Pogodak GranicaSrbijeIzPuta(Poklapanje pk, bool? izlaz, params string[] tekstovi)
        {
            var poNazivu = GranicaPoNazivu(pk, tekstovi, izlaz == true);
            if (poNazivu != null || izlaz == null) return poNazivu;
            foreach (var t in tekstovi.Where(x => !string.IsNullOrWhiteSpace(x)))
            {
                var zemlje = Regex.Matches(t, @"(?<![\d])(\d{2})\s\d{4,6}(?:\s?-\s?\d)?(?![\d])").Cast<Match>().Select(m => m.Groups[1].Value).Where(z => Poklapanje.UicZemlje.ContainsKey(z)).ToList();
                var i72 = izlaz.Value ? zemlje.LastIndexOf("72") : zemlje.IndexOf("72");
                if (i72 < 0) continue;
                var sused = izlaz.Value ? zemlje.Skip(i72 + 1).FirstOrDefault(z => z != "72") : zemlje.Take(i72).LastOrDefault(z => z != "72");
                if (sused == null) continue;
                var g = pk.Granica(null, sused);
                if (g.Id.HasValue && pk.JeGranicna(g.Id.Value) && pk.DrzavaStanice(g.Id.Value) == "SRB") { g.Napomena = (g.Napomena + "; susedna zemlja iz prevoznog puta (UIC " + sused + ")").Trim(' ', ';'); return g; }
            }
            return null;
        }

        /// <summary>
        /// v3.6.0 (C2): tranzit čiji bi oba kraja deonice KP bila ista granica – tekst puta (r13, r50, r57, naslov maila) koji navodi tačno dva različita prelaza
        /// u Srbiji, od kojih je ulazni (Stanica1) PRVI redom puta, daje drugi kao izlaznu granicu; inače null.
        /// </summary>
        internal static Pogodak DrugaGranicaPuta(Poklapanje pk, int ulaz, params string[] tekstovi)
        {
            foreach (var t in tekstovi.Where(x => !string.IsNullOrWhiteSpace(x)))
            {
                var nadjene = GraniceRedomPuta(pk, t);
                var ids = nadjene.Select(g => g.Id.Value).Distinct().ToList();
                if (ids.Count == 2 && ids[0] == ulaz) return nadjene.First(g => g.Id.Value == ids[1]);
            }
            return null;
        }

        private static bool PostaviDruguGranicu(PodaciPosla p, Pogodak g, int ulaz, string fajl)
        {
            g.Napomena = (g.Napomena + "; drugi prelaz u Srbiji iz prevoznog puta (ulaz " + ulaz + " je prvi) – v3.6.0 C2").Trim(' ', ';');
            p.Postavi("Stanica3ID", g, "r13/r50/r57/naslov (drugi prelaz u Srbiji na putu)", fajl);
            return true;
        }

        /// <summary>v3.6.0 (C2): granični prelazi u Srbiji redom kojim ih tekst prevoznog puta navodi (isti razdelnici kao <see cref="GranicaPoNazivu"/>).</summary>
        internal static List<Pogodak> GraniceRedomPuta(Poklapanje pk, string t)
        {
            var nadjene = new List<Pogodak>();
            foreach (var deo in Regex.Split(t ?? "", @"\s*(?:/|–|;|\n|\s-\s|(?<=\p{L}{3})-(?=\p{L}{3})|(?<=\bgr\.?)\s*-\s*|(?<=\bgr\.?)\s+(?=\d{4}\b))\s*", RegexOptions.IgnoreCase).Where(x => Regex.IsMatch(x, @"\p{L}{3}")))
            {
                var cist = Regex.Replace(deo, @"^\s*\d+\.\s*", "").Trim();
                // naslov maila „Dokumentacija za predaju ID 1726 Subotica gr.“ – naziv je na kraju dela (poslednje 2 ili 3 reči)
                var reci = cist.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                var kraj = reci.Length > 3 ? new[] { string.Join(" ", reci.Skip(reci.Length - 2)), string.Join(" ", reci.Skip(reci.Length - 3)) } : new string[0];
                foreach (var kand in new[] { cist, cist + " gr." }.Concat(kraj))
                {
                    var g = pk.Granica(kand);
                    if (g.Id.HasValue && pk.JeGranicna(g.Id.Value) && pk.DrzavaStanice(g.Id.Value) == "SRB") { nadjene.Add(g); break; }
                    var st = pk.Stanica(kand);
                    if (st.Id.HasValue && st.Pouzdanost >= 90 && pk.JeGranicna(st.Id.Value) && pk.DrzavaStanice(st.Id.Value) == "SRB") { nadjene.Add(st); break; }
                }
            }
            return nadjene;
        }

        /// <summary>
        /// Granični prelaz u Srbiji po nazivu iz prevoznog puta: za ulaz (Stanica1) prvi, za izlaz (Stanica3) poslednji prelaz u Srbiji redom puta.
        /// v3.3.4 (arhiva UID 692/732, r13 „Gevelja-Tabanovce/Presevo-Subotica/Kelebia“): crtica između naziva bez razmaka deli delove puta.
        /// </summary>
        private static Pogodak GranicaPoNazivu(Poklapanje pk, string[] tekstovi, bool poslednja = false)
        {
            foreach (var t in tekstovi.Where(x => !string.IsNullOrWhiteSpace(x)))
            {
                var nadjene = new List<Pogodak>();
                foreach (var deo in Regex.Split(t, @"\s*(?:/|–|;|\n|\s-\s|(?<=\p{L}{3})-(?=\p{L}{3})|(?<=\bgr\.?)\s+(?=\d{4}\b))\s*", RegexOptions.IgnoreCase).Where(x => Regex.IsMatch(x, @"\p{L}{3}")))
                {
                    // „ŠID“ bez „Gr“ (OCR) – i kao „ŠID gr.“
                    var cist = Regex.Replace(deo, @"^\s*\d+\.\s*", "").Trim();
                    foreach (var kand in new[] { cist, cist + " gr." })
                    {
                        var g = pk.Granica(kand);
                        if (g.Id.HasValue && pk.JeGranicna(g.Id.Value) && pk.DrzavaStanice(g.Id.Value) == "SRB") { nadjene.Add(g); break; }
                        // naziv graničnog prelaza iz OP_Stanice („Šid gr.“) – sinonimi GRANICA imaju samo susedne nazive (Tovarnik)
                        var st = pk.Stanica(kand);
                        if (st.Id.HasValue && st.Pouzdanost >= 90 && pk.JeGranicna(st.Id.Value) && pk.DrzavaStanice(st.Id.Value) == "SRB") { nadjene.Add(st); break; }
                    }
                    if (!poslednja && nadjene.Count > 0) return nadjene[0];
                }
                if (nadjene.Count > 0) return nadjene[nadjene.Count - 1];
            }
            return null;
        }

        /// <summary>Granični prelaz iz tekstova (naziv prelaza, granični kod), pa po zemlji susednog prevoznika; inače zadržava raniji pogodak.</summary>
        private static Pogodak Granica(Poklapanje pk, IEnumerable<string> tekstovi, string[] zemlje, Pogodak ranije)
        {
            foreach (var t in tekstovi.Where(x => !string.IsNullOrWhiteSpace(x)))
            {
                var g = pk.Granica(t);
                if (g.Id.HasValue) return g;
            }
            // v3.3.4 (F2): raniji pogodak koji nije granični prelaz (franko mesto iz r20) ne potiskuje prelaz po zemlji susednog prevoznika
            if (ranije != null && ranije.Id.HasValue && pk.JeGranicna(ranije.Id.Value)) return ranije;
            foreach (var z in zemlje ?? new string[0])
            {
                var g = pk.Granica(null, z);
                if (g.Id.HasValue) return g;
            }
            return ranije != null && ranije.Id.HasValue ? ranije : ranije ?? new Pogodak { Napomena = "granični prelaz nije pronađen" };
        }

        private static readonly Regex UmRx = new Regex(@"(?i)(?<![\p{L}])u\.?\s?m\.?\s+([\p{L}][\p{L}\s\.\-]{2,40}?)\s*(?:\)|$|-|–|,|\d)", RegexOptions.Compiled);

        /// <summary>Utovarna mesta („ŠID (u.m. KUKUJEVCI)“ → „KUKUJEVCI“) iz zadatih tekstova, redom (OCR može da odseče naziv – pozivalac bira prvo koje daje stanicu).</summary>
        internal static IEnumerable<(string tekst, string izvorniTekst, string rubrika)> UtovarnaMesta(params (string rubrika, string tekst)[] izvori)
        {
            foreach (var (rub, t) in izvori)
            {
                foreach (Match m in UmRx.Matches(t ?? ""))
                    // v3.3.14 (B1, odluka korisnika 15.12. O1: „Ukoliko je napisano npr. stanica Sid (U.M Kukujevci) onda je stanica Sid“): u.m. u zagradi iza
                    // naziva stanice nije stanica posla
                    if (m.Groups[1].Value.Trim().Length >= 3 && !Regex.IsMatch((t ?? "").Substring(0, m.Index), @"\p{L}{2,}\.?\s*\(\s*$")) yield return (m.Groups[1].Value.Trim(), PodaciPosla.Skrati((t ?? "").Trim(), 300), rub + " (utovarno mesto)");
                // v2.9.1: mesto u zagradi iza stanice („Beograd Ranžirna (Ostružnica)“) – bez „u.m.“
                foreach (Match m in Regex.Matches(t ?? "", @"\p{L}{3,}\s*\(\s*([\p{L}][\p{L}\s\.\-]{2,40}?)\s*\)"))
                    if (!Regex.IsMatch(m.Groups[1].Value, @"(?i)\bu\.?\s?m\b")) yield return (m.Groups[1].Value.Trim(), PodaciPosla.Skrati((t ?? "").Trim(), 300), rub + " (utovarno mesto u zagradi)");
            }
        }

        /// <summary>
        /// v3.2.7 (odluka korisnika 29.11., 264F „JCI i CIM za voz 264 Sombor (u.m. Bukovački Salaši) - San Martin“): utovarno mesto „u.m. Y“ iz naslova ili teksta
        /// maila – Y je stanica u Srbiji iz OP_Stanice (poklapanje imena ≥ 0,95 ili sinonim, kao B2) i nije otpravna. Vraća (stanica, Y) ili null.
        /// </summary>
        internal static (Pogodak st, string mesto)? Stanica2IzUm(Poklapanje pk, int? otpravna, string naslov, string telo)
        {
            foreach (var um in UtovarnaMesta(("naslov maila", naslov), ("tekst maila", telo)).Where(x => x.rubrika.EndsWith("(utovarno mesto)", StringComparison.Ordinal)))
            {
                var st = pk.Stanica(um.tekst, null, null, false, new[] { "SRB" }, samoDrzave: new[] { "SRB" });
                if (!st.Id.HasValue || st.Id == otpravna || st.Pouzdanost < PragImenaBezSifre) continue;
                st.Tekst = um.izvorniTekst;
                st.Napomena = (st.Napomena.Length > 0 ? st.Napomena + "; " : "") + um.rubrika;
                return (st, um.tekst);
            }
            return null;
        }

        /// <summary>v3.3.14.1 (B2): nalaz utovarnog mesta – Mesto (OP_Stanice) ili samo tekst Y; X = stanica ispred „u.m.“ (prazno = „samo u.m. bez stanice“).</summary>
        internal sealed class UtovarnoMestoNalaz
        {
            public Pogodak Mesto; public string Y = ""; public string X = ""; public string Izvorni = ""; public string Rubrika = ""; public bool BezStanice; public bool SaUm; public int? XId;
        }

        private const string RecUm = @"[\p{L}][\p{L}\.\-]*";
        // „X (u.m. Y)“, „X (U M Y)“, „X (um Y)“, „X (utovarno mesto Y)“, „X (Y)“ – zagrada (OCR: „}“ umesto „)“)
        private static readonly Regex UmZagradaRx = new Regex(@"(?i)(?<x>" + RecUm + @"(?:[ \t]+" + RecUm + @"){0,3})[ \t]*\([ \t]*(?<um>(?:(?<![\p{L}])u[ \t]?\.?[ \t]?m\b\.?|у[ \t]?\.?[ \t]?м\.?|utovarn\p{L}*(?:[ \t]+mest\p{L}*)?)[ \t]*:?)?[ \t]*(?<y>[\p{L}][\p{L} \t\.\-]{1,40}?)[ \t]*[\)\}]", RegexOptions.Compiled);
        // „X u.m. Y“, „X um Y“ bez zagrade (u tekstu maila samo sa tačkom – „um“ je i nemačka reč)
        private static readonly Regex UmBezZagradeRx = new Regex(@"(?i)(?:(?<x>" + RecUm + @"(?:[ \t]+" + RecUm + @"){0,3}?)[ \t,]+)?(?<![\p{L}])(?<!\([ \t]*)(?<um>u[ \t]?\.[ \t]?m\b\.?|u[ \t]?m\.|um\b|у[ \t]?\.[ \t]?м\.?|utovarno[ \t]+mesto)[ \t]*:?[ \t]*(?<y>" + RecUm + @"(?:[ \t]+" + RecUm + @"){0,3}?)(?=[ \t]*(?:$|[\r\n\-–,;/\d\)]))", RegexOptions.Compiled | RegexOptions.Multiline);

        // v3.8.0 (A3): „X ⏎ ind.kol. Y“, „X, ind. kolosek Y“, „X industrijski kolosek Y“ – stanica X pa industrijski kolosek u istom ili sledećem redu
        private static readonly Regex IndKolosekRx = new Regex(@"(?i)(?<x>" + RecUm + @"(?:[ \t]+" + RecUm + @"){0,3}?)[ \t,]*(?:\r?\n[ \t]*)?(?<![\p{L}])(?<k>ind(?:ustrijsk\p{L}*)?[ \t]*\.?[ \t]*kol(?:osek\p{L}*)?\.?)[ \t]*:?[ \t]*(?<y>" + RecUm + @"(?:[ \t]+" + RecUm + @"){0,3}?)(?=[ \t]*(?:$|[\r\n,;/\)]))", RegexOptions.Compiled | RegexOptions.Multiline);

        /// <summary>v3.3.14.1 (B2): parovi (X, Y, sa „u.m.“) iz teksta; <paramref name="strogo"/> (tekst maila) – „um“ bez tačke se ne prihvata.</summary>
        internal static List<(string x, string y, bool um)> ParoviUtovarnogMesta(string t, bool strogo)
        {
            var l = new List<(string x, string y, bool um)>();
            t = t ?? "";
            foreach (Match m in UmZagradaRx.Matches(t))
            {
                var um = m.Groups["um"].Success && m.Groups["um"].Value.Trim().Length > 0;
                if (strogo && um && Regex.IsMatch(m.Groups["um"].Value.Trim(), @"(?i)^um$")) um = true;   // u zagradi „(um Y)“ je jasno
                l.Add((m.Groups["x"].Value.Trim(), OcistiMesto(m.Groups["y"].Value), um));
            }
            foreach (Match m in UmBezZagradeRx.Matches(t))
            {
                if (strogo && Regex.IsMatch(m.Groups["um"].Value.Trim(), @"(?i)^um$")) continue;
                var y = OcistiMesto(m.Groups["y"].Value);
                if (l.Any(z => string.Equals(z.y, y, StringComparison.OrdinalIgnoreCase))) continue;
                l.Add((m.Groups["x"].Success ? m.Groups["x"].Value.Trim() : "", y, true));
            }
            // v3.8.0 (A3, N53): „PANČEVO VAROŠ ⏎ ind.kol. PETROHEMIJE“ (r10) – industrijski kolosek ispod stanice je utovarno mesto (HIP); Y = ceo naziv koloseka
            if (!strogo)
                foreach (Match m in IndKolosekRx.Matches(t))
                {
                    var y = OcistiMesto(Regex.Replace(m.Groups["k"].Value, @"\s+", " ") + " " + m.Groups["y"].Value);
                    if (l.Any(z => string.Equals(z.y, y, StringComparison.OrdinalIgnoreCase))) continue;
                    l.Add((m.Groups["x"].Value.Trim(), y, true));
                }
            return l.Where(z => z.y.Length >= 3).ToList();
        }

        private static string OcistiMesto(string y) => Regex.Replace(y ?? "", @"\s+", " ").Trim(' ', '.', '-', ',', ':');

        /// <summary>v3.3.14.1 (B2): stanica X („Sombor“, „Šid“) iz reči ispred „u.m.“ – najduži pouzdan završetak u Srbiji.</summary>
        private static Pogodak StanicaIspred(Poklapanje pk, string x)
        {
            var reci = Regex.Split((x ?? "").Trim(), @"[ \t]+").Where(r => r.Length > 0).ToArray();
            for (int i = 0; i < reci.Length; i++)
            {
                var deo = string.Join(" ", reci.Skip(i));
                if (deo.Length < 3) continue;
                var s = pk.Stanica(deo, null, null, false, new[] { "SRB" }, samoDrzave: new[] { "SRB" });
                if (s != null && s.Id.HasValue && s.Pouzdanost >= 90) return s;
            }
            return null;
        }

        /// <summary>
        /// v3.3.14.1 (B2, korisnik 16.12. 09:14): „X (u.m. Y)“ i slični oblici → utovarno mesto Y (OP_Stanice u Srbiji ili tekst); „Beograd Ranžirna (Ostružnica)“ – mesto u
        /// zagradi bez „u.m.“ samo kada je stanica u Srbiji (granični prelaz nikad: „Kraljevo-Valjevo (Dimitrovgrad gr.)“); samo „Kukujevci“ → nema utovarnog mesta;
        /// samo „u.m. Y“ bez stanice ispred → Y uz oznaku BezStanice (INTERNO „proveriti“). Prvi izvor koji daje mesto.
        /// </summary>
        internal static UtovarnoMestoNalaz UtovarnoMestoPravca(Poklapanje pk, params (string rubrika, string tekst)[] izvori) => UtovarnoMestoPravca(pk, null, izvori);

        /// <summary>v3.3.14.1: <paramref name="staniceX"/> – stanice posla / pravca; prepoznata stanica X ispred „u.m.“ mora biti jedna od njih (spisak drugog voza
        /// „Rovigo-Sid (um Kukujevci)“ vezan za posao Prigrevice ne daje utovarno mesto). Null = bez provere.</summary>
        internal static UtovarnoMestoNalaz UtovarnoMestoPravca(Poklapanje pk, ICollection<int?> staniceX, params (string rubrika, string tekst)[] izvori)
        {
            foreach (var (rub, t) in izvori)
            {
                if (string.IsNullOrWhiteSpace(t)) continue;
                foreach (var (x, y, um) in ParoviUtovarnogMesta(t, rub == "tekst maila"))
                {
                    var st = pk?.Stanica(y, null, null, false, new[] { "SRB" }, samoDrzave: new[] { "SRB" });
                    var nadjen = st != null && st.Id.HasValue && st.Pouzdanost >= (um ? 90 : PragImenaBezSifre);
                    if (nadjen && pk.JeGranicna(st.Id.Value)) continue;
                    if (!um && !nadjen) continue;
                    var stX = StanicaIspred(pk, x);
                    if (!um && stX == null) continue;
                    if (nadjen && stX != null && stX.Id == st.Id) continue;
                    if (stX != null && staniceX != null && staniceX.Any(z => z.HasValue) && !staniceX.Contains(stX.Id) && !(stX.Id == UpisUBazu.BorStanica && staniceX.Contains(UpisUBazu.BorTeretna))) continue;
                    if (!nadjen && !Regex.IsMatch(y, @"^[\p{L}][\p{L} \.\-]{2,60}$")) continue;
                    if (nadjen) { st.Tekst = Skrati(t.Trim(), 300); st.Napomena = (st.Napomena.Length > 0 ? st.Napomena + "; " : "") + rub + (um ? " (utovarno mesto)" : " (utovarno mesto u zagradi)"); }
                    return new UtovarnoMestoNalaz
                    {
                        Mesto = nadjen ? st : null, Y = y, X = stX != null ? x : "", Izvorni = Skrati(t.Trim(), 300),
                        Rubrika = rub + (um ? " (utovarno mesto)" : " (utovarno mesto u zagradi)"), BezStanice = stX == null, SaUm = um, XId = stX?.Id,
                    };
                }
            }
            return null;
        }

        private static string Skrati(string s, int n) => PodaciPosla.Skrati(s, n);

        /// <summary>v3.3.14.1 (B2): utovarno mesto lista → p.V („UtovarnoMestoID“ / „UtovarnoMestoTekst“, bez broja pravca – upis ga stavlja u kolonu grupe lista).</summary>
        /// <returns>v3.4.0 (A14): stanica pravca (Stanica2) kada je nalaz samo „u.m. Y“ bez stanice ispred, inače null.</returns>
        internal static Pogodak PostaviUtovarnoMesto(PodaciPosla p, UtovarnoMestoNalaz um, string fajl)
        {
            // v3.4.0 (A14, odluka korisnika 16.12. t. 9, R-L541 – menja 3.3.14.1 P5): samo „u.m. Y“ bez stanice ispred → Y je STANICA pravca (Stanica2),
            // utovarno mesto ostaje prazno; otpravna/uputna ostaju sa lista (r16/r10). Y van šifarnika → ništa + INTERNO.
            if (um.BezStanice)
            {
                if (um.Mesto == null || !um.Mesto.Id.HasValue)
                {
                    p.Interno.Add("Samo „u.m. " + um.Y + "“ bez stanice ispred – Y je stanica pravca (odluka 16.12.), ali „" + um.Y + "“ nije u šifarniku OP_Stanice; stanica i utovarno mesto nisu upisani, proveriti.");
                    return null;
                }
                p.Postavi("Stanica2ID", um.Mesto, um.Rubrika + " – samo „u.m. " + um.Y + "“ = stanica pravca (odluka 16.12. t. 9)", fajl);
                p.Napomene.Add("Samo „u.m. " + um.Y + "“ bez stanice ispred – Stanica2 = " + um.Y + " (odluka 16.12. t. 9), utovarno mesto prazno.");
                return um.Mesto;
            }
            if (um.Mesto != null) p.Postavi("UtovarnoMestoID", um.Mesto, um.Rubrika, fajl);
            else p.Postavi("UtovarnoMestoTekst", um.Y, "utovarno mesto „" + um.Y + "“ (nije u šifarniku OP_Stanice) iz: " + um.Izvorni, um.Rubrika, 70, "", fajl);
            return null;
        }

        private static readonly Regex StanicaSaUmRx = new Regex(@"(?i)^\s*(?<g>[\p{L}][\p{L}\s\.\-]{1,40}?)\s*\(\s*u\s?\.?\s?m\.?\s*(?<u>[\p{L}][\p{L}\s\.\-]{2,40}?)\s*[\)\}]", RegexOptions.Compiled);   // v3.4.0 (R-L542, 3211): OCR „}“ umesto „)“

        /// <summary>v3.3.14 (B1): „Šid (u.m. Kukujevci)“ → („Šid“, „Kukujevci“); null kada tekst nije „stanica (u.m. mesto)“.</summary>
        internal static (string glavna, string um)? StanicaSaUm(string tekst)
        {
            var prvi = (tekst ?? "").Split('\n').Select(x => x.Trim()).FirstOrDefault(x => x.Length > 0) ?? "";
            var m = StanicaSaUmRx.Match(prvi);
            if (!m.Success) m = StanicaSaUmRx.Match(Regex.Replace(tekst ?? "", @"\s+", " "));
            return m.Success ? (m.Groups["g"].Value.Trim(), m.Groups["u"].Value.Trim()) : ((string, string)?)null;
        }

        /// <summary>
        /// v3.3.14 (B1, odluka korisnika 15.12. O1): stanica napisana kao „Šid (u.m. Kukujevci)“ je Šid (381), i kada šifra iz r12/r17 ili ime daju utovarno mesto
        /// (Kukujevci 1572). Samo „Kukujevci“ ostaje Kukujevci. Pogodak se menja samo kada je glavna stanica pouzdano nađena u istoj državi.
        /// </summary>
        internal static Pogodak GlavnaStanicaPreUm(Poklapanje pk, Pogodak st, string tekst, string zemlja, PodaciPosla p, string uloga)
        {
            if (pk == null || !(StanicaSaUm(tekst) is var su) || !su.HasValue) return st;
            var g = pk.Stanica(su.Value.glavna, null, zemlja);
            // v3.4.0 (R-L542, 3211 „j RUMA (U M STARA PAZOVA}“): OCR šum ispred naziva – najduži pouzdan završetak (kao StanicaIspred), samo u Srbiji
            if ((g == null || !g.Id.HasValue || g.Pouzdanost < 90) && (string.IsNullOrEmpty(zemlja) || zemlja == "SRB") && StanicaIspred(pk, su.Value.glavna) is Pogodak gi) g = gi;
            if (g == null || !g.Id.HasValue || g.Pouzdanost < 90 || g.Id == st?.Id) return st;
            if (st?.Id is int stari && pk.DrzavaStanice(stari) is string d1 && pk.DrzavaStanice(g.Id.Value) is string d2 && d1 != d2) return st;
            g.Tekst = st?.Tekst ?? tekst;
            g.Napomena = (g.Napomena + "; „" + su.Value.glavna + " (u.m. " + su.Value.um + ")“ – stanica je " + su.Value.glavna + ", u.m. nije stanica posla (odluka 15.12., O1)").Trim(' ', ';');
            if (st?.Id.HasValue == true) p?.Napomene.Add(uloga + ": „" + su.Value.glavna + " (u.m. " + su.Value.um + ")“ – upisana stanica " + su.Value.glavna + " (O1, 15.12.), ne utovarno mesto.");
            return g;
        }

        /// <summary>Stanica2 = utovarno mesto koje nije otpravna stanica (prvo koje daje stanicu u Srbiji); null ako ga nema.</summary>
        internal static Pogodak Stanica2(Poklapanje pk, int? otpravna, params (string rubrika, string tekst)[] izvori)
        {
            foreach (var um in UtovarnaMesta(izvori))
            {
                var st = pk.Stanica(um.tekst, null, null, false, new[] { "SRB" }, samoDrzave: new[] { "SRB" });
                if (!st.Id.HasValue || st.Id == otpravna) continue;
                st.Tekst = um.izvorniTekst;
                st.Napomena = (st.Napomena.Length > 0 ? st.Napomena + "; " : "") + um.rubrika;
                return st;
            }
            return null;
        }

        /// <summary>
        /// v3.3.0 (H3): partner strane lista (r1 / r4; K501 r10 / r16) → p.V[kljuc] (PaSifra) sa poreklom. Ključ je bez broja grupe („PosiljalacID“) –
        /// upis ga stavlja u kolonu grupe lista. Naziv postoji, a partner nije pronađen → INTERNO.
        /// </summary>
        internal static void PartnerStrane(PodaciPosla p, Model.Strana s, string kljuc, string uloga, string opis, string fajl, Poklapanje pk)
        {
            var naziv = ((s?.Naziv ?? "").Split('\n', ',', ';')[0]).Trim();
            if (naziv.Length < 3) { p.Postavi(kljuc, null, "", opis, 0, "", fajl); return; }
            if (pk == null) return;
            var pg = pk.Partner(naziv, null, DrzaveStrane(s), uloga);
            pg.Tekst = PodaciPosla.Skrati(T(s).Length > 0 ? T(s) : naziv, 400);
            p.Postavi(kljuc, pg, opis, fajl);
            if (!pg.Id.HasValue) p.Interno.Add(opis + " „" + naziv + "“ nije pronađen u Partnerji (ni sinonim) – nije upisan" + (pg.Kandidati?.Length > 0 ? "; kandidati: " + pg.Kandidati : ""));
        }

        /// <summary>v3.3.0 (F2): šinsko vozilo kao roba – NHM 8601–8606 (lokomotive, motorni vozovi, putnička i teretna kola) ili „na sopstvenim točkovima“.</summary>
        /// <summary>v3.3.0 (H1): naziv železničke stanice u zagradi – „(ŽS NIŠ RANŽIRNA)“, „(ŽEL. ST. …)“, „(stanica …)“.</summary>
        internal static string StanicaUZagradi(string tekst)
        {
            var m = Regex.Match(tekst ?? "", @"(?i)\(\s*(?:ŽS|ZS|ŽEL\.?\s*ST\.?|ZEL\.?\s*ST\.?|železnička stanica|zeleznicka stanica|stanica|station)\s+([^)]{3,40})\)");
            return m.Success ? m.Groups[1].Value.Trim() : null;
        }

        internal static bool VoziloKaoRoba(string nhm4, string r21) =>
            Regex.IsMatch(nhm4 ?? "", "^860[1-6]") ||
            Regex.IsMatch(r21 ?? "", @"(?i)\b(on (its|their) own wheels|auf eigenen r[äa]dern|sur (ses|leurs) propres roues|na sopstvenim to[čc]kovima|na vlastitim kota[čc]ima|na lastnih kolesih|saj[áa]t kerek)");

        /// <summary>
        /// v3.3.0 (F2): masa vozila iz r25 – kada r25 nosi više delova i zbir (270,370 / 40,000 / 310,370), masa je zbir (najveći broj = zbir ostalih);
        /// inače bruto, pa neto. null kada mase nema.
        /// </summary>
        internal static double? MasaVozila(string r25, double? neto, double? tara, double? bruto)
        {
            var brojevi = Regex.Matches(r25 ?? "", @"\d{1,3}(?:[.,\s]\d{3})*(?:[.,]\d{1,3})?").Cast<Match>().Select(m => Kg(m.Value)).Where(x => x.HasValue && x.Value >= 1000).Select(x => x.Value).ToList();
            if (brojevi.Count >= 3)
            {
                var max = brojevi.Max();
                var ostali = brojevi.Sum() - max;
                if (Math.Abs(max - ostali) <= 0.005 * max) return max;
            }
            var poznate = new[] { neto, tara, bruto }.Where(x => x > 0).Select(x => x.Value).ToList();
            if (poznate.Count >= 2 && neto > 0 && tara > 0 && bruto > 0 && Math.Abs(bruto.Value - neto.Value - tara.Value) <= 0.005 * bruto.Value) return bruto;
            return bruto > 0 ? bruto : neto > 0 ? neto : (double?)null;
        }

        private static string[] DrzaveStrane(Model.Strana s) => s == null ? null : Poklapanje.Drzave(s.SifraZemlje).Concat(Poklapanje.Drzave(Model.Zemlje.Iso(s.NazivZemlje) ?? s.NazivZemlje)).Distinct().ToArray();

        /// <summary>Tačka predaje između prevoznika u Srbiji (prvi kandidat koji daje stanicu u Srbiji), sa prednošću „X gr.“.</summary>
        private static Pogodak TackaPredaje(Poklapanje pk, IEnumerable<string> kandidati, string[] drzave)
        {
            // prednost ima granična stanica („X gr.“ postoji ili je stanica granična): predaja između prevoznika je na granici;
            // inače prvi kandidat koji daje stanicu u Srbiji (OCR deonice u r57 može da pripiše pogrešnu deonicu prevozniku)
            Pogodak prvi = null, prviNadjen = null;
            foreach (var t in kandidati.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct())
            {
                var p = pk.Stanica(t, null, null, true, drzave, samoDrzave: drzave);
                if (p.Id.HasValue && (p.Napomena.Contains("granična varijanta") || pk.JeGranicna(p.Id.Value))) return p;
                if (p.Id.HasValue) prviNadjen = prviNadjen ?? p;
                prvi = prvi ?? p;
            }
            return prviNadjen ?? prvi ?? new Pogodak { Napomena = "tačka predaje nije pročitana (r57/r13)" };
        }

        /// <summary>
        /// v3.2 (tačka 1, UMIAS 347 / Lyshchitsy): granične stanice u Srbiji pomenute u prevoznom putu – r13 (i bez „via“: „1,Šid gr. (501) S.Marof gr.“),
        /// r50, r57, r20 – redom kojim se javljaju. Samo stanice iz OP_Stanice u Srbiji koje su granične.
        /// </summary>
        /// <summary>v3.3.2 (D3): natpisi rubrike prevoznog puta (srp/hr/eng/nem/fr/it/rum), ne nazivi stanica.</summary>
        private static readonly Regex NatpisPuta = new Regex(@"(?i)^(prevo\w*|prijevo\w*|prevozni put|prijevozni put|put|route|routing|itin\w*|weg|beförderungsweg|beforderungsweg|via|percorso|itinerario|traseu|ruta|grenz\w*|granic\w*|gr\.?)\W*$", RegexOptions.Compiled);

        internal static List<Pogodak> GraniceSrbije(Poklapanje pk, CimList c)
        {
            // v3.3.5 (B5, odluka korisnika 2.12.): granice primarno iz r13 (prevozni put) i r57 (prevoznici i deonice); r50 (pa r20) samo kada r13 i r57 ne daju granicu
            var rez = GraniceIzTekstova(pk, Prelazi(c).Concat(new[] { T(c.R13), T(c.R57) }));
            return rez.Count > 0 ? rez : GraniceIzTekstova(pk, new[] { T(c.R50), T(c.R20) });
        }

        /// <summary>v3.3.5 (B5): razlika granice iz r13/r57 i r50 – INTERNO (ne GREŠKA pošiljaocu); null kada nema razlike ili nema obe.</summary>
        internal static string RazlikaGranicaR50(Poklapanje pk, CimList c)
        {
            var g1357 = GraniceIzTekstova(pk, Prelazi(c).Concat(new[] { T(c.R13), T(c.R57) })).Where(x => x.Id.HasValue).ToList();
            var g50 = GraniceIzTekstova(pk, new[] { T(c.R50) }).Where(x => x.Id.HasValue).ToList();
            if (g1357.Count == 0 || g50.Count == 0) return null;
            var a = new HashSet<int>(g1357.Select(x => x.Id.Value)); var b = new HashSet<int>(g50.Select(x => x.Id.Value));
            if (a.SetEquals(b) || a.IsSupersetOf(b)) return null;
            return "granica iz r50 (" + string.Join(", ", g50.Select(x => x.Tekst)) + ") razlikuje se od r13/r57 (" + string.Join(", ", g1357.Select(x => x.Tekst)) + ") – važi r13/r57; proveriti";
        }

        private static List<Pogodak> GraniceIzTekstova(Poklapanje pk, IEnumerable<string> izvori)
        {
            var rez = new List<Pogodak>();
            var tekstovi = izvori.SelectMany(t => Regex.Split(t ?? "", @"\s{2,}|[/,;\n()]|\s-\s|\s–\s"));
            foreach (var t in tekstovi.Select(x => Regex.Replace(x ?? "", @"\b\d+\b", " ").Trim()).Where(x => x.Length >= 3).Distinct())
            {
                // v3.3.2 (D3, posao 2450: „prevo:“ iz natpisa „Prevozni put“ → Preševo gr.): natpis rubrike nije stanica; kratak odlomak (< 6 slova) samo uz skoro tačno poklapanje
                var slova = Regex.Replace(t, @"[^\p{L}]", "");
                if (NatpisPuta.IsMatch(t.Trim()) || slova.Length < 3) continue;
                var p = pk.Stanica(t, null, null, true, new[] { "SRB" }, samoDrzave: new[] { "SRB" });
                if (slova.Length < 6 && p.Pouzdanost < 97) continue;
                if (p.Id.HasValue && pk.DrzavaStanice(p.Id.Value) == "SRB" && (p.Napomena.Contains("granična varijanta") || pk.JeGranicna(p.Id.Value)) && p.Pouzdanost >= 88 && !rez.Any(x => x.Id == p.Id))
                { p.Napomena = (p.Napomena + "; granica iz prevoznog puta („" + PodaciPosla.Skrati(t, 40) + "“)").Trim(' ', ';'); rez.Add(p); }
            }
            return rez;
        }

        /// <summary>
        /// v3.2 (tačka 1): Stanica1 / Stanica3 grupe su granične stanice u Srbiji (ili otpravna/uputna domaćeg posla). Stanica van Srbije
        /// („DINAZZANO SCALO“ kao izlaz) se ne upisuje – umesto nje granica iz prevoznog puta; bez nje NULL + INTERNO.
        /// </summary>
        internal static void ProveriGranice(PodaciPosla p, Poklapanje pk, CimList c, string fajl)
        {
            List<Pogodak> granice = null;
            foreach (var (kol, ulaz) in new[] { ("Stanica1ID", true), ("Stanica3ID", false) })
            {
                var treba = ulaz ? p.VrstaLista == "DOLAZAK" || p.VrstaLista == "TRANZIT" : p.VrstaLista == "ODLAZAK" || p.VrstaLista == "TRANZIT";
                if (!treba) continue;
                var sad = p.V.TryGetValue(kol, out var v) ? v as int? : null;
                // stanica bez države u OP_Stanice (DINAZZANO SCALO: Drzava NULL) nije granica u Srbiji
                var dobra = sad.HasValue && pk.DrzavaStanice(sad.Value) == "SRB";
                if (dobra) continue;
                granice = granice ?? GraniceSrbije(pk, c);
                var g = granice.Count == 0 ? null : ulaz ? granice[0] : granice[granice.Count - 1];
                var bilo = sad.HasValue ? " (bila bi " + sad + " – van Srbije)" : "";
                if (g != null) { p.Postavi(kol, g, "r13/r57 (" + (ulaz ? "ulazna" : "izlazna") + " granica iz prevoznog puta)" + bilo, fajl); continue; }
                if (GranicaIzSusedneStanice(p, pk, c, kol, ulaz, bilo, fajl)) continue;   // v3.6.0 (C2)
                if (GranicaIzRelacije(p, pk, kol, ulaz, bilo, fajl)) continue;   // v3.4.0 (A12, R-L543)
                p.Postavi(kol, null, (ulaz ? "ulazna" : "izlazna") + " granica nije određena" + bilo, "r13/r57", 0, "", fajl);
                p.Interno.Add((ulaz ? "Ulazna" : "Izlazna") + " granica (" + kol.Replace("ID", "") + ") nije određena iz prevoznog puta (r13/r50/r57)" + bilo
                              + " – u OP_Stanice nema graničnog prelaza za taj put (GranicniPrelaz = 1) ili nije pročitan; proveriti.");
            }
            // v3.3.5 (B5): r13/r57 ↔ r50 se razlikuju – INTERNO
            try { if ((p.VrstaLista == "DOLAZAK" || p.VrstaLista == "ODLAZAK" || p.VrstaLista == "TRANZIT") && RazlikaGranicaR50(pk, c) is string raz) p.Interno.Add("Granica: " + raz + "."); }
            catch { }
        }

        /// <summary>
        /// v3.4.0 (A12, odluka 16.12. t. 7, R-L543): r13/r57/r50 ne daju granicu – granica iz relacije: zemlja otpravne (ulaz) / uputne (izlaz) je susedna zemlja i u tabeli
        /// pravila\granicni_prelazi.csv ima tačno jedan prelaz (ili jedan sa poslovima) → upis uz INTERNO „granica izvedena iz relacije“; više kandidata → ništa + INTERNO.
        /// Vraća true kada je granica upisana.
        /// </summary>
        internal static bool GranicaIzRelacije(PodaciPosla p, Poklapanje pk, string kol, bool ulaz, string bilo, string fajl)
        {
            var kraj = p.V.TryGetValue(ulaz ? "OtpravnaID" : "UputnaID", out var kv) ? kv as int? : null;
            if (!kraj.HasValue) return false;
            var zemlja = pk.DrzavaStanice(kraj.Value);
            var (prelaz, kandidati) = Pravila.GranicniPrelazi.ZaZemlju(zemlja);
            var smer = ulaz ? "Ulazna" : "Izlazna";
            if (prelaz == null)
            {
                if (kandidati != null)
                    p.Interno.Add(smer + " granica (" + kol.Replace("ID", "") + ") nije u r13/r50/r57; " + (ulaz ? "otpravna" : "uputna") + " je u zemlji " + Pravila.GranicniPrelazi.NormZemlja(zemlja)
                                  + ", a tabela graničnih prelaza ima više kandidata (" + kandidati + ") – nije upisano, proveriti.");
                return false;
            }
            if (pk.DrzavaStanice(prelaz.StanicaId) != "SRB") return false;   // ID iz tabele nije granica u Srbiji (ili nije u OP_Stanice)
            p.Postavi(kol, prelaz.StanicaId, "granica izvedena iz relacije: " + (ulaz ? "otpravna" : "uputna") + " " + kraj + " u zemlji " + prelaz.Zemlja + " → " + prelaz.Naziv
                      + (prelaz.Pravac.Length > 0 ? " (" + prelaz.Pravac + ")" : "") + bilo, "relacija (granicni_prelazi.csv)", 70, "", fajl);
            p.Interno.Add(smer + " granica (" + kol.Replace("ID", "") + ") nije u r13/r50/r57 – granica izvedena iz relacije: " + prelaz.Naziv + " (jedini prelaz prema " + prelaz.Zemlja
                          + " u tabeli graničnih prelaza); proveriti.");
            return true;
        }

        /// <summary>
        /// v3.6.0 (C2, UID 4070 „…Passau-Hegyshalom-Kelebia-Pancevo“): prevozni put (r50, r13, r57) navodi samo susednu graničnu stanicu (Kelebia, Tovarnik, Dragoman …) –
        /// granica u Srbiji iz tabele pravila\granicni_prelazi.csv (kolona Pravac). Ulaz = prva pomenuta, izlaz = poslednja; uz INTERNO „granica izvedena iz …“.
        /// </summary>
        internal static bool GranicaIzSusedneStanice(PodaciPosla p, Poklapanje pk, CimList c, string kol, bool ulaz, string bilo, string fajl)
        {
            var tekst = string.Join(" | ", new[] { T(c.R50), T(c.R13) + " " + string.Join(" ", (c.R13?.Stavke ?? new List<SifraTekst>()).Select(x => x.Tekst)), T(c.R57) });
            var pomenuti = SusedneGranicneUTekstu(tekst);
            if (pomenuti.Count == 0) return false;
            var prelaz = ulaz ? pomenuti[0] : pomenuti[pomenuti.Count - 1];
            // v3.8.4 (K8): prema BiH su prelazi i Brasina i Zvornik Novi – odlučuje stanica sa lista (oba navedena → Brasina, stanica u Srbiji)
            if (prelaz.Zemlja == "BA") prelaz = PrelazBiH(tekst) ?? prelaz;
            if (pk.DrzavaStanice(prelaz.StanicaId) != "SRB" && prelaz.Zemlja != "BA") return false;
            p.Postavi(kol, prelaz.StanicaId, "granica izvedena iz prevoznog puta: " + prelaz.Pravac + " → " + prelaz.Naziv + bilo, "r50/r13/r57 (granicni_prelazi.csv)", 80, "", fajl);
            p.Interno.Add((ulaz ? "Ulazna" : "Izlazna") + " granica (" + kol.Replace("ID", "") + ") izvedena iz prevoznog puta: susedna granična stanica „" + prelaz.Pravac + "“ → " + prelaz.Naziv + " (v3.6.0 C2); proveriti.");
            return true;
        }

        /// <summary>v3.8.4 (K8, odluka 28.12.): prelaz prema BiH po nazivu koji list navodi – „Brasina“ → 1623, samo „Zvornik Novi“ / „Novi Zvornik“ → 629; bez oba null.</summary>
        internal static Pravila.GranicniPrelazi.Prelaz PrelazBiH(string tekst)
        {
            var t = Saobracaj.Common.Text.TekstUtil.Kljuc(tekst ?? "");
            Pravila.GranicniPrelazi.Prelaz Red(string naziv) => Pravila.GranicniPrelazi.Svi().FirstOrDefault(x => x.Zemlja == "BA" && Saobracaj.Common.Text.TekstUtil.Kljuc(x.Naziv).StartsWith(naziv, StringComparison.Ordinal));
            if (Regex.IsMatch(t, @"\bbrasin[aeiou]\b")) return Red("brasina");
            return Regex.IsMatch(t, @"\bzvornik\s+novi\b|\bnovi\s+zvornik\b") ? Red("zvornik novi") : null;
        }

        /// <summary>v3.6.0 (C2): prelazi iz tabele čija je susedna granična stanica (Pravac) pomenuta u tekstu, redom pojavljivanja (bez dijakritika, cela reč).</summary>
        internal static List<Pravila.GranicniPrelazi.Prelaz> SusedneGranicneUTekstu(string tekst)
        {
            var t = " " + Saobracaj.Common.Text.TekstUtil.Kljuc(tekst ?? "") + " ";
            var nadjeno = new List<(int poz, Pravila.GranicniPrelazi.Prelaz pr)>();
            foreach (var pr in Pravila.GranicniPrelazi.Svi().Where(x => !string.IsNullOrWhiteSpace(x.Pravac)))
            {
                var k = Saobracaj.Common.Text.TekstUtil.Kljuc(pr.Pravac);
                var m = Regex.Match(t, @"(?<![\p{L}\d])" + Regex.Escape(k) + @"(?![\p{L}\d])");
                if (m.Success) nadjeno.Add((m.Index, pr));
            }
            return nadjeno.OrderBy(x => x.poz).Select(x => x.pr).GroupBy(x => x.StanicaId).Select(g => g.First()).ToList();
        }

        /// <summary>Granični prelazi iz r13 („13.4 VIA ŠID/TOVARNIK DOBOVA/SAVSKI MAROF-…“) redom.</summary>
        internal static IEnumerable<string> Prelazi(CimList c)
        {
            var t = T(c.R13) + " " + string.Join(" ", (c.R13?.Stavke ?? new List<SifraTekst>()).Select(x => x.Tekst));
            var m = Regex.Match(t, @"(?i)\b(?:via|preko|über|uber)\b\s+(.+?)(?=\s+13[.,]\d|\s*/\s*13[.,]\d|$)");
            if (!m.Success) yield break;
            foreach (var deo in Regex.Split(m.Groups[1].Value, @"\s*-\s*|\s+(?=\p{Lu}{3,}/)"))
                if (deo.Trim().Length >= 3) yield return deo.Trim();
        }

        /// <summary>
        /// Prevoznici redom: r13 (13.3 „3212 KP, 7853 GPRAIL, 2179 SZ, 2183 MIR“) kada sadrži KP, inače r57 (i r58a); deonica iz r57.
        /// </summary>
        internal static List<PrevoznikNaPutu> Prevoznici(CimList c)
        {
            var r57 = new List<PrevoznikNaPutu>();
            foreach (var x in c.R57?.Prevoznici ?? new List<Prevoznik>())
            {
                var u = Regex.Replace(x.Sifra ?? "", @"\D", "");
                if (u.Length == 4 && !r57.Any(y => y.Uic == u)) r57.Add(new PrevoznikNaPutu { Uic = u, Naziv = (x.Naziv ?? "").Trim(), Deonica = (x.Deonica ?? "").Trim() });
            }
            // sirovi tekst r57 po redovima: „7853 ŠID/TOVARNIK-DOBOVA/SAVSKI MAROF“ – dopuna deonica koje parser nije dodelio
            foreach (var red in Regex.Split(c.R57?.Tekst ?? "", @"\s*(?:\r?\n|/\s(?=\d{4}\s))\s*"))
            {
                var m = Regex.Match(red, @"^\s*(\d{4})\s+(?:([A-ZŠĐČĆŽ]{2,8})\s+)?(.+)$");
                if (!m.Success) continue;
                var u = m.Groups[1].Value;
                var z = r57.FirstOrDefault(y => y.Uic == u);
                if (z == null) r57.Add(z = new PrevoznikNaPutu { Uic = u });
                if (z.Naziv.Length == 0 && m.Groups[2].Success) z.Naziv = m.Groups[2].Value;
                if (z.Deonica.Length == 0 && (m.Groups[3].Value.Contains("-") || Regex.IsMatch(m.Groups[3].Value, @"\d{4}"))) z.Deonica = m.Groups[3].Value.Trim();
            }
            var t13 = T(c.R13) + " " + string.Join(" ", (c.R13?.Stavke ?? new List<SifraTekst>()).Select(x => x.Sifra + " " + x.Tekst));
            var r13 = new List<PrevoznikNaPutu>();
            foreach (Match m in Regex.Matches(t13, @"(?<![\d.,])(\d{4})\s+([\p{L}][\p{L}\-]{1,15})(?![\d])"))
            {
                var u = m.Groups[1].Value;
                if (r13.Any(y => y.Uic == u) || Regex.IsMatch(u, @"^(19|20)\d\d$")) continue;
                r13.Add(new PrevoznikNaPutu { Uic = u, Naziv = m.Groups[2].Value });
            }
            var kp = "3212";
            var lista = r13.Count >= 2 && r13.Any(x => x.Uic == kp) ? r13 : r57;
            if (lista == r13)
                foreach (var x in r13) { var y = r57.FirstOrDefault(z => z.Uic == x.Uic); if (y != null) { x.Deonica = y.Deonica; if (y.Naziv.Length > x.Naziv.Length) x.Naziv = y.Naziv; } }
            var u58 = Regex.Replace(c.R58a?.Sifra ?? "", @"\D", "");
            if (u58.Length == 4 && !lista.Any(x => x.Uic == u58)) lista.Insert(0, new PrevoznikNaPutu { Uic = u58, Naziv = c.R58a.Naziv ?? "" });
            return lista;
        }

        /// <summary>NHM šifre iz r24 redom (samo cifre, 4–8).</summary>
        internal static List<string> NhmSifre(CimList c)
        {
            var l = new List<string>();
            foreach (var s in c.R24?.Stavke ?? new List<SifraTekst>())
            {
                var d = Regex.Replace(s.Sifra.Length > 0 ? s.Sifra : s.Tekst ?? "", @"\D", "");
                if (d.Length >= 4 && d.Length <= 8 && !l.Contains(d)) l.Add(d);
            }
            if (l.Count == 0)
                foreach (Match m in Regex.Matches(T(c.R24), @"(?<!\d)\d{4}(?:\s?\d{2}){0,2}(?!\d)")) { var d = Regex.Replace(m.Value, @"\s", ""); if (!l.Contains(d)) l.Add(d); }
            return l;
        }

        /// <summary>12-cifreni brojevi kola iz r18 i r21.</summary>
        internal static List<string> KolaIzLista(CimList c)
        {
            var l = (c.R18?.Stavke ?? new List<SifraTekst>()).Select(x => Regex.Replace(x.Tekst ?? "", @"\D", ""))
                .Concat(c.R21?.BrojeviKola ?? new List<string>()).Select(x => Regex.Replace(x ?? "", @"\D", "")).Where(x => x.Length == 12).Distinct().ToList();
            // v3.2.6 (G5, posao 1935 CUV „Debrecen, 2 wagons“: r18 „3780 7923 340-9 37.200kg / 3780 7923 346-6 37.250kg“): broj kola uz masu u istoj stavci –
            // broj kola iz tovarnog lista (UIC, ispravna kontrolna cifra) ima prednost nad brojem iz opisa robe u r21 („10 empty P wagon“)
            // v3.2.7 (C, UID 1219 domaći ŽS list: „3784 781 3852-2 32.400 kg“): bilo koji raspored razmaka (4-3-4-1 kao i 2-2-4-3-1)
            foreach (var t in (c.R18?.Stavke ?? new List<SifraTekst>()).Select(x => x.Tekst).Concat(new[] { c.R18?.Tekst, SpojeniBrojeviKola(c.R18?.Tekst) }))
                foreach (var k0 in Radionica.IzvlacenjeDogadjaja.KolaIzTeksta(t))
                {
                    var k = Regex.Replace(k0, @"\D", "");
                    if (k.Length == 12 && !l.Contains(k)) l.Add(k);
                }
            return l;
        }

        /// <summary>v3.0 (0a.4): zbir u kg se zaokružuje jednom, na ceo kilogram, pa deli sa 1000 (SAD-HER 80: 694 940,48 kg → 694,940 t).
        /// Pojedinačne mase (spisak) se ne zaokružuju pre sabiranja.</summary>
        internal static decimal Tone(double kg) => Math.Round((decimal)Math.Round(kg, MidpointRounding.AwayFromZero) / 1000m, 3);

        /// <summary>Broj iz teksta mase u kg: „2 234533“, „1.671.863“, „562.670“, „21500“, „1627,580 t“.</summary>
        internal static double? Kg(string s, bool triDecimaleTone = false)
        {
            var t = (s ?? "").Trim();
            var tone = Regex.IsMatch(t, @"\d\s*(t|to|tona|tone|tons?)\b", RegexOptions.IgnoreCase) && !Regex.IsMatch(t, @"kg", RegexOptions.IgnoreCase);
            t = Regex.Replace(t, @"(?i)\s*(kg|t|to|tona|tone|tons?)\.?\s*$", "");
            t = Regex.Replace(t, @"(?<=\d)\s+(?=\d)", "");   // „2 234 533“, OCR „2 234533“
            // oba razdvajača („2.090,52“, „2,090.52“): poslednji je decimalni
            if (t.Contains(".") && t.Contains(","))
            {
                t = t.LastIndexOf(',') > t.LastIndexOf('.') ? t.Replace(".", "") : t.Replace(",", "");
                // v2.9.2 (LDC8 „Netto: 1.848,150 / Bruto: 2.499,750“): hiljade + tačno 3 decimale = tone sa kilogramima
                if (triDecimaleTone && Regex.IsMatch(t, @"^\d{1,4}[.,]\d{3}$")) tone = true;   // samo označene mase u r25 („Netto: …“)
            }
            if (Regex.IsMatch(t, @"^\d{1,3}([.,]\d{3})+$") && !tone) t = Regex.Replace(t, @"[.,]", "");
            // više od 3 decimale u masi nije tona nego kg sa izgubljenim razdvajanjem hiljada (OCR „2.234533“ = 2 234 533 kg)
            else if (Regex.IsMatch(t, @"^\d{1,3}[.,]\d{4,}$") && !tone) t = Regex.Replace(t, @"[.,]", "");
            t = t.Replace(",", ".");
            if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) || v <= 0) return null;
            return tone || v < 200 && t.Contains(".") ? v * 1000 : v;
        }

        // v2.9.1 (tačka 5.1): oznake masa na više jezika; reč pre broja određuje vrstu mase
        private const string OznakeNeto = @"neto|netto|netta|neta|nett|ntto|nto|ne[lt1i][li1t]o|netio|nelto|neito|net|n\s?=|n\s?:|n\.(?=[ \t]*\d)|wg\.?\s?ladung|ladung|masa\s+inc(?:a|ă)rcat(?:a|ă)|rakom(?:a|á)ny\s+t(?:o|ö)mege|masa\s+robe|masa";
        private const string OznakeTara = @"tara\s+vagona|tara\s+vg\.?|tara|tare|taro|tera|dara|eigengewicht|t\s?=|t\s?:";
        private const string OznakeBruto = @"bruto|brutto|btto|bto|brute|brutt|bru[il1t]o|brulo|gross|gesamt(?:gewicht)?|ukupna\s+te(?:z|ž)ina|masa\s+brut(?:a|ă)|elegyt(?:o|ö)meg|g\s?=|b\s?:|b\.(?=[ \t]*\d)";
        private static readonly Regex MasaRx = new Regex(@"(?i)(?<![\p{L}])(" + OznakeTara + "|" + OznakeBruto + "|" + OznakeNeto + @"|ukupno|total)\s*(?:\(\s*(?:kg|t|to|tons?)\s*\)?\s*)?[:=.]?\s*(\d(?:[\d.,]|[ \t](?=\d))*)([ \t]*(?:kg|t|to|tona|tone|tons?)\b(?![ \t]*[:=]))?", RegexOptions.Compiled);   // v3.3.4 (1703: „Net (kg): 702289“, OCR „Gross (kg: 1139409“ – jedinica u zagradi posle oznake); v3.0.3: jedinica u istom redu, ne oznaka sledećeg reda („N: 41 050\nT: 21 900“)
        private static readonly Regex OznakaRx = new Regex(@"(?i)(?<![\p{L}])(" + OznakeTara + "|" + OznakeBruto + "|" + OznakeNeto + @")(?![\p{L}])", RegexOptions.Compiled);

        /// <summary>Vrsta mase po oznaci: „t“ tara, „b“ bruto, „n“ neto (i bez oznake: masa robe), „“ nepoznato.</summary>
        internal static string VrstaMase(string oznaka)
        {
            var o = Regex.Replace(oznaka ?? "", @"\s+", " ").Trim();
            // v3.7.0 (N50, UID 4254/4314 r25 „N. 1 340 969 / B. 1 938 189“): skraćenice sa tačkom ispred broja
            if (Regex.IsMatch(o, @"^(?i)n\.$")) return "n";
            if (Regex.IsMatch(o, @"^(?i)b\.$")) return "b";
            if (Regex.IsMatch(o, "^(?i)(" + OznakeTara + ")$")) return "t";
            if (Regex.IsMatch(o, "^(?i)(" + OznakeBruto + ")$")) return "b";
            if (Regex.IsMatch(o, "^(?i)(" + OznakeNeto + "|ukupno|total)$")) return "n";
            return "";
        }

        /// <summary>
        /// v2.9.1 (tačka 5.1): tara, neto i bruto (kg) iz r25 i r21 po oznakama (Neto/Netto/Ladung…, Tara/Tare/Dara…, Bruto/Brutto/Gesamt…).
        /// r25 bez oznaka (jedan broj, „Ukupno“, pojedinačne mase) = masa robe → neto (GLV-CIM: bruto masa robe, bez tare kola). Kada
        /// tekst ima oznake, broj bez oznake se ne koristi; vrednost označena kao tara nikad ne ide u bruto. „x.xxx“ / „X kg“ = nije navedeno.
        /// Dve od tri poznate → treća se računa (bruto = neto + tara), opis „izračunato“.
        /// </summary>
        /// <summary>
        /// v3.2 (odluka 24.11., tačka 7): r25 nije pouzdana za upis masa kada je iz OCR-a (ne iz API-ja), pouzdanost rubrike je ispod 0,80 ili je
        /// nečitljiva, a nisu upisane sve tri mase koje se slažu (bruto = neto + tara). null = pouzdana (ili bez masa).
        /// </summary>
        internal static string NepouzdanaR25(CimList c, double? tara, double? neto, double? bruto, string opisMasa)
        {
            if (c?.R25 == null || !(tara.HasValue || neto.HasValue || bruto.HasValue)) return null;
            if (c.ApiRubrike != null && c.ApiRubrike.Contains("25")) return null;
            if (!Regex.IsMatch(T(c.R25), @"\d")) return null;   // mase iz r21
            var nepouzdana = c.R25.Status == StatusRubrike.Necitljivo || c.R25.Pouzdanost < 0.80;
            if (!nepouzdana) return null;
            var sveTri = tara.HasValue && neto.HasValue && bruto.HasValue && !(opisMasa ?? "").Contains("izračunat")
                         && Math.Abs(bruto.Value - (tara.Value + neto.Value)) <= 0.005 * bruto.Value;
            if (sveTri) return null;
            return "r25 nije pouzdano pročitana (OCR „" + PodaciPosla.Skrati(Regex.Replace(T(c.R25), @"\s+", " "), 60) + "“, pouzdanost "
                   + c.R25.Pouzdanost.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + ") i ne prolazi proveru bruto = neto + tara";
        }

        /// <summary>
        /// v3.3.14 (A4, UID 3704): provera reda veličine masa lista (kg) prema broju kola – tara po kolima 7–45 t, bruto ≤ 140 t i neto ≤ 110 t po kolima,
        /// bruto ne manji od tare ni neta. Vraća razlog (sumnjiva masa – hiljade/separator) ili null. Bez broja kola proverava se samo odnos bruto/tara/neto.
        /// </summary>
        internal static string RedVelicineMasa(double? taraKg, double? netoKg, double? brutoKg, int brojKola, bool samoDonjaGranica = false)
        {
            var ci = CultureInfo.InvariantCulture;
            if (brutoKg > 0 && taraKg > 0 && brutoKg < taraKg - 1) return "bruto " + Tone(brutoKg.Value).ToString(ci) + " t manji od tare " + Tone(taraKg.Value).ToString(ci) + " t";
            if (brutoKg > 0 && netoKg > 0 && brutoKg < netoKg - 1) return "bruto " + Tone(brutoKg.Value).ToString(ci) + " t manji od neta " + Tone(netoKg.Value).ToString(ci) + " t";
            if (brojKola <= 0) return null;
            if (taraKg > 0 && (taraKg / brojKola < 7000 || (!samoDonjaGranica && taraKg / brojKola > 45000)))
                return "tara " + Tone(taraKg.Value).ToString(ci) + " t za " + brojKola + " kola (" + Math.Round(taraKg.Value / brojKola / 1000, 3).ToString(ci) + " t po kolima, očekivano 7–45 t) – sumnjiv red veličine";
            if (samoDonjaGranica) return null;
            if (brutoKg > 0 && brutoKg / brojKola > 140000)
                return "bruto " + Tone(brutoKg.Value).ToString(ci) + " t za " + brojKola + " kola (> 140 t po kolima) – sumnjiv red veličine";
            if (netoKg > 0 && netoKg / brojKola > 110000)
                return "neto " + Tone(netoKg.Value).ToString(ci) + " t za " + brojKola + " kola (> 110 t po kolima) – sumnjiv red veličine";
            return null;
        }

        /// <summary>v3.3.14 (A4): „30 cisterni“, „24 tanks“, „20 Kesselwagen“, „28 wagons“ – broj kola rečima (samo za proveru reda veličine mase); 0 = nije nađeno.</summary>
        internal static int BrojVozilaURecima(string t)
        {
            var m = Regex.Match(t ?? "", @"(?i)(?<![\d.,/])(\d{1,3})\s*(?:x\s*)?(?:cistern\p{L}*|tank(?!\p{L}*\s*-?\s*contain)\p{L}*|kesselwag\p{L}*|wag+on\p{L}*|vagon\p{L}*|kola\b|wagen\b|wagony?\b)");
            return m.Success && int.TryParse(m.Groups[1].Value, out var n) && n > 0 && n <= 120 ? n : 0;
        }

        /// <summary>v3.8.4 (K17): tara ili bruto poznati samo na delu listova grupe, a zbirovi ne zadovoljavaju bruto = neto + tara. Čista funkcija.</summary>
        internal static bool DelimicneMase(List<(double? neto, double? tara, double? bruto)> l)
        {
            if (l.Count < 2 || !l.Any(x => x.tara > 0) || !l.Any(x => x.neto > 0 && !(x.tara > 0))) return false;
            var zb = l.Sum(x => x.bruto ?? 0);
            return Math.Abs(zb - l.Sum(x => x.neto ?? 0) - l.Sum(x => x.tara ?? 0)) > 0.005 * Math.Max(zb, 1);
        }

        /// <summary>
        /// v3.8.4 (K17): zbir tara (kg) iz r18 obrasca TCDD – uz svaka kola lista „tara KG, granica tovarenja KG, osovine“. Par važi samo kada je tara 15–45 t, a
        /// tara + granica tovarenja = osovine × 22,5 t (± 1,5 t); svako kolo mora imati svoj par, inače null (delimična tara se ne upisuje). Čista funkcija.
        /// </summary>
        internal static double? TaraIzR18(CimList c)
        {
            var t = SpojeniBrojeviKola(string.Join("\n", new[] { T(c?.R18) }.Concat((c?.R18?.Stavke ?? new List<SifraTekst>()).Select(x => (x.Sifra ?? "") + " " + (x.Tekst ?? ""))).Distinct()));
            double B(string x) => double.Parse(Regex.Replace(x, @"[.,]\d{1,2}$|[ ]", ""), CultureInfo.InvariantCulture);
            var parovi = Regex.Matches(T(c?.R18), @"(?<![\d.,])(?<t>\d{2} ?\d{3}(?:[.,]\d{1,2})?)\s*KG\s+(?<g>\d{2} ?\d{3}(?:[.,]\d{1,2})?)\s*KG\s+(?<o>[2468])(?![\d.,])", RegexOptions.IgnoreCase).Cast<Match>()
                .Select(m => (t: B(m.Groups["t"].Value), g: B(m.Groups["g"].Value), o: int.Parse(m.Groups["o"].Value, CultureInfo.InvariantCulture)))
                .Where(x => x.t >= 15000 && x.t <= 45000 && Math.Abs(x.t + x.g - x.o * 22500) <= 1500).ToList();
            var kola = Regex.Matches(t, @"(?<!\d)(?:\d[ \-]?){11}\d(?!\d)").Cast<Match>().Select(m => Regex.Replace(m.Value, @"\D", "")).Distinct().Count();
            return kola > 0 && parovi.Count == kola ? parovi.Sum(x => x.t) : (double?)null;
        }

        /// <summary>v3.8.4 (K17): „31755380041\n-6“ (prelom ispred kontrolne cifre) i „31j755379632-5“ (slovo u broju) → broj kola, samo uz ispravnu kontrolnu cifru.</summary>
        internal static string SpojeniBrojeviKola(string t) =>
            Regex.Replace(t ?? "", @"(?<![\w.,-])(\d(?:[ ]?\d|[ ]?[A-Za-z|](?=\d)){10,11})\s*-\s*(\d)(?![\w.,])", m =>
            {
                var cif = Regex.Replace(m.Groups[1].Value, @"\D", "");
                var slova = Regex.Matches(m.Groups[1].Value, @"[A-Za-z|]").Count;
                return cif.Length == 11 && slova <= 1 && BrojKolaUic.KontrolnaIspravna(cif + m.Groups[2].Value) ? cif + "-" + m.Groups[2].Value : m.Value;
            });

        /// <summary>v3.8.4 (K17): API je iz r18 vratio samo broj kola, a OCR iste rubrike ima „tara KG granica KG osovine“ – mase se dodaju uz broj kola; null = nema šta.</summary>
        internal static string MaseR18IzOcr(string api, string ocr)
        {
            if (!Regex.IsMatch(api ?? "", @"\d{6}") || Regex.IsMatch(api, @"(?i)\d\s*KG\b")) return null;
            var m = Regex.Matches(ocr ?? "", @"(?i)(?<![\d.,])\d{2} ?\d{3}(?:[.,]\d{1,2})?\s*KG\s+\d{2} ?\d{3}(?:[.,]\d{1,2})?\s*KG\s+[2468](?![\d.,])");
            return m.Count == 1 ? api.TrimEnd() + "\n" + m[0].Value : null;
        }

        /// <summary>v3.8.4 (K14): tekst posle mase nosi hemijsku oznaku i procenat koncentracije („, NAOH: 49,25-49,5 %“, „HNO3: 68,04 %“). Čista funkcija.</summary>
        internal static bool CistaSupstanca(string posle) =>
            Regex.IsMatch(posle ?? "", @"^[\s,;.]{0,4}(?!(?i:vlag|moist|feuch|wilg|nedv))(?:(?=\w*[A-Z]\w*[A-Z])[A-Z][A-Za-z0-9]{1,11}|(?i:[ck]on[cz]\p{L}*))\s*[:=]?\s*\d{1,2}(?:[.,]\d+)?\s*%?(?:\s*[-–]?\s*\d{1,2}(?:[.,]\d+)?)?\s*%");

        internal static (double? tara, double? neto, double? bruto, string opis) Mase(CimList c)
        {
            double? tara = null, neto = null, bruto = null;
            var tekst = (T(c.R25) + " / " + T(c.R21)).Trim(' ', '/');
            // v3.3.7 (K26, UID 2652 CUV praznih: r18 „Tara: 829.850 kg“, r21 „24 / WAGON … TARA WEIGHT: 829.850“): r18 je izvor mase samo kada je r25 bez cifara;
            // „TARA WEIGHT:“ / „TARE WEIGHT:“ = tara
            if (!Regex.IsMatch(T(c.R25), @"\d")) tekst = (tekst + " / " + T(c.R18)).Trim(' ', '/');
            tekst = Regex.Replace(tekst, @"(?i)\b(tar[ae])\s+weight\b", "$1");
            var supstanca = false;
            foreach (Match m in MasaRx.Matches(tekst))
            {
                // v3.8.2 (B14, 5813 „BELADENE KESSELWAGEN, LADUNG: 23, UN 1965“ → neto 23 t): broj ispred „UN nnnn“ je Kemlerov broj, ne masa
                if (Regex.IsMatch(tekst.Substring(m.Index + m.Length), @"^[\s,;/.)]*UN\s*-?\s*\d{4}(?!\d)", RegexOptions.IgnoreCase)) continue;
                var v = Kg(m.Groups[2].Value + m.Groups[3].Value, true);
                if (v == null) continue;
                // v3.8.4 (K14 / N132): „Netto: 584.234 KG, NAOH: 49,25 %“ je masa čiste supstance u rastvoru, ne masa robe
                if (VrstaMase(m.Groups[1].Value) == "n" && CistaSupstanca(tekst.Substring(m.Index + m.Length))) { supstanca = true; continue; }
                switch (VrstaMase(m.Groups[1].Value))
                {
                    case "t": tara = tara ?? v; break;
                    case "b": bruto = bruto ?? v; break;
                    case "n": neto = neto ?? v; break;
                }
            }
            // „Össz: / Ges: 1185910.0“ u r21 je zbir mase robe celog lista
            if (supstanca && neto == null && !Regex.IsMatch(T(c.R25), @"\d"))
            {
                var ges = Regex.Match(T(c.R21), @"(?i)(?<!\p{L})Ges(?:amt)?\.?\s*:\s*(\d(?:[\d.,]|[ \t](?=\d))*)([ \t]*(?:kg|t|to)\b)?");
                if (ges.Success && Kg(Regex.Replace(ges.Groups[1].Value, @"[.,]0$", "") + " kg", true) is double gv && gv > 0) neto = gv;
            }
            var saOznakama = OznakaRx.IsMatch(T(c.R25));
            if (!saOznakama)
            {
                var brojevi = new[] { c.R25?.Ukupno }.Concat(c.R25?.Pojedinacne ?? new List<string>()).Select(x => Kg(x)).Where(x => x.HasValue && x > 0).Select(x => x.Value).Distinct().OrderBy(x => x).ToList();
                if (neto == null && tara == null && bruto == null && brojevi.Count == 3 && Math.Abs(brojevi[0] + brojevi[1] - brojevi[2]) <= 0.01 * brojevi[2])
                { tara = brojevi[0]; neto = brojevi[1]; bruto = brojevi[2]; }
                // r25 bez oznaka: upisani broj je masa robe (neto); tara iz posebnog reda („Tara …“) ostaje tara
                if (neto == null && Kg(c.R25?.Ukupno) is double u && (!(Kg(c.R25?.Tara) is double tt0) || Math.Abs(tt0 - u) > 0.5)) neto = u;
                if (neto == null && (c.R25?.Pojedinacne?.Count ?? 0) > 0)
                {
                    var zbir = c.R25.Pojedinacne.Select(x => Kg(x)).Where(x => x.HasValue).Sum(x => x.Value);
                    if (zbir > 0) neto = zbir;
                }
            }
            if (tara == null && Kg(c.R25?.Tara) is double tt) tara = tt;
            // v3.3.11 (D5 / K5c iz 3.3.7, 3701): r25 „T 0 TON“ uz neto (bruto = neto) znači da tara NIJE upisana – tara i bruto nisu poznati (ne „tara 0“);
            // vozilo na sopstvenim točkovima (NHM 8601–8606, tara 0) rešava pozivalac posebno (MasaVozila)
            var taraNula = "";
            if (neto > 0 && (tara == 0 || (tara == null && bruto.HasValue && Math.Abs(bruto.Value - neto.Value) <= 0.001 * neto.Value && Regex.IsMatch(tekst, @"(?i)\b(?:T|tara|tare)\b\W{0,3}0(?:[.,]0+)?\s*(?:kg|t|ton\w*)?\b"))))
            {
                tara = null;
                if (bruto.HasValue && Math.Abs(bruto.Value - neto.Value) <= 0.001 * neto.Value) bruto = null;
                taraNula = "tara 0 u r25 – tara nije upisana";
            }
            // v3.8.4 (K17, 8750 / UID 4466: r25 „T 0 TON“, r18 „31755379258-9 / 24700.00 KG 65300.00 KG 4“): tara, granica tovarenja i osovine su u r18
            if (tara == null && neto > 0 && bruto == null && TaraIzR18(c) is double t18)
            {
                tara = t18;
                taraNula = (taraNula.Length > 0 ? taraNula + "; " : "") + "tara " + t18.ToString("0.###", CultureInfo.InvariantCulture) + " kg iz r18 (v3.8.4 K17)";
            }
            // provera bruto = tara + neto: pogrešna jedinica bruto mase (×1000) se ispravlja zbirom
            if (bruto.HasValue && tara.HasValue && neto.HasValue && Math.Abs(bruto.Value - (tara.Value + neto.Value)) > 0.01 * (tara.Value + neto.Value)
                && (Math.Abs(bruto.Value * 1000 - (tara.Value + neto.Value)) < 0.01 * (tara.Value + neto.Value) || Math.Abs(bruto.Value / 1000 - (tara.Value + neto.Value)) < 0.01 * (tara.Value + neto.Value)))
                bruto = tara + neto;
            var izr = "";
            // v3.3.4 (registar R-L002, 1044 voz 265: „Neto: 1 kg / Tara: 627 000 kg / Bruto: 2 487 000 kg“): pročitani neto je besmisleno mali (< 1 % od
            // bruto − tara), a tara i bruto su poznati i dosledni (bruto > tara) – neto = bruto − tara (izračunato, opis navodi pročitanu vrednost)
            if (bruto.HasValue && tara.HasValue && neto.HasValue && bruto > tara && neto.Value < 0.01 * (bruto.Value - tara.Value)
                && Math.Abs(bruto.Value - (tara.Value + neto.Value)) > 0.01 * bruto.Value)
            {
                izr = "neto izračunat (bruto − tara); pročitani neto " + neto.Value.ToString("0.###", CultureInfo.InvariantCulture) + " kg nema smisla";
                neto = bruto - tara;
            }
            else if (bruto == null && tara.HasValue && neto.HasValue) { bruto = tara + neto; izr = "bruto izračunat (neto + tara)"; }
            else if (neto == null && tara.HasValue && bruto.HasValue && bruto >= tara) { neto = bruto - tara; izr = "neto izračunat (bruto − tara)"; }
            else if (tara == null && neto.HasValue && bruto.HasValue && bruto >= neto) { tara = bruto - neto; izr = "tara izračunata (bruto − neto)"; }
            if (taraNula.Length > 0) izr = izr.Length > 0 ? taraNula + "; " + izr : taraNula;
            var opis = PodaciPosla.Skrati(tekst, 300) + (tara.HasValue || neto.HasValue || bruto.HasValue ? (izr.Length > 0 ? " [" + izr + "]" : "") : " – mase nisu navedene (0)");
            return (tara, neto, bruto, opis);
        }

        /// <summary>Broj odobrenja (RID): r7 šifra 11, ili tekst sa „odobrenje / approval / Genehmigung“ i brojem.</summary>
        internal static string RidBroj(CimList c) => RidPodaci(c).rid;

        /// <summary>
        /// v3.3.4 (G1, odluka korisnika 1.12., posao 2603: r23 „RID da X“, r21 „80, UN 1830 SÜLFÜRİK ASİT … 8, PG II – EMPTY TANK CONTAINER, LAST PRODUCT 80 UN 1830“):
        /// RID podaci grupe – UN broj, klasa, Kemler (identifikacioni broj opasnosti) i grupa pakovanja – kada je r23 označen ili r21 nosi UN broj (prazni
        /// neočišćeni tankovi su RID). Tekst za RIDBroj (≤ 50 znakova – dbo.Najava.RIDBroj, kućica RID na najavi): „UN 1830 kl. 8 Kemler 80 PG II“.
        /// Broj odobrenja vanredne pošiljke (r7 7.11, „št. SŽ-IP 231/26 …“, posao 2290) NIJE RID – vraća se kao <c>odobrenje</c> (napomena).
        /// <c>bezUn</c> = r23 označen, a UN broj nije nađen (INTERNO).
        /// </summary>
        internal static (string rid, string odobrenje, bool bezUn) RidPodaci(CimList c)
        {
            var s11 = (c.R7?.Stavke ?? new List<SifraTekst>()).FirstOrDefault(x => Regex.Replace(x.Sifra ?? "", @"^7\.", "") == "11");
            string odobrenje = null;
            if (s11 != null && Regex.IsMatch(s11.Tekst ?? "", @"\d")) odobrenje = PodaciPosla.Skrati(s11.Tekst.Trim(), 100);
            else
            {
                var m = Regex.Match(T(c.R7), @"(?i)\b(?:odobrenj\w*|approval|genehmigung|autorizacij\w*)\b\D{0,20}(\d[\d/\-.]{2,30})");
                if (m.Success) odobrenje = m.Groups[1].Value.Trim('.', '-');
            }
            var t21 = T(c.R21) + "\n" + T(c.R18);
            var r23 = Regex.Replace(T(c.R23), @"\s+", " ").Trim();
            var oznacen = c.R23?.Popunjena ?? false;
            // v3.3.6 (P): zajednički prepoznavač – „33 UN 1203“, „33UN1203“, „УН 1203“, „33/1203“ (samo u RID kontekstu: r23 označen ili reč RID/klasa/Kemler…)
            var nalazi = RidPrepoznavac.Prepoznaj(t21, oznacen);
            var un = (c.R21?.UnBrojevi ?? new List<string>()).Concat(nalazi.Select(x => x.Un)).Distinct().ToList();
            if (un.Count == 0 && !string.IsNullOrEmpty(c.RidSpiska))   // v3.8.4 (7284): „Siehe Wagenliste“ – UN je na spisku kola istog PDF-a
            { t21 += "\n" + c.RidSpiska; nalazi = RidPrepoznavac.Prepoznaj(c.RidSpiska, true); un = nalazi.Select(x => x.Un).Distinct().ToList(); }
            if (un.Count == 0) return (null, odobrenje, oznacen);
            var delovi = new List<string>();
            var ridovi = new List<string>();
            foreach (var u in un)
            {
                var d = "UN " + u;
                // Kemler ispred UN broja („80, UN 1830“, „80/1830“, „80 UN 1830“, „X423 UN 2257“)
                var kn = nalazi.FirstOrDefault(x => x.Un == u && x.Kemler.Length > 0)?.Kemler;
                var km = kn != null ? Regex.Match(kn, @"(?<k>.+)") : Regex.Match(t21, @"(?<![\d/.,])(?<k>X?[2-9]\d{1,2}X?)\s*[,/]?\s*(?:UN\s?-?)?" + u + @"\b");
                // klasa: „…, 8, PG II“ / „klasa 8“ / „class 8“ / „Kl. 8“
                var kl = Regex.Match(t21, @"(?i)(?:\b(?:klasa|class|klasse|kl\.?|cl\.?)\s*(?<c>\d(?:\.\d)?)\b|,\s*(?<c>\d(?:\.\d)?)\s*,\s*(?:PG|VG|GE|GP)\s*I{1,3}\b)");
                var pg = Regex.Match(t21, @"(?i)\b(?:PG|VG|GE|GP)\s*(?<g>I{1,3})\b");
                if (kl.Success) d += " kl. " + kl.Groups["c"].Value;
                if (km.Success) d += " Kemler " + km.Groups["k"].Value;
                if (pg.Success) d += " PG " + pg.Groups["g"].Value.ToUpperInvariant();
                delovi.Add(d);
                // v3.3.7 (1.1.6, odluka 8.12.): RIDBroj u obliku „Kemler/UN“ (85/2031); bez Kemlera samo UN broj
                ridovi.Add(km.Success ? km.Groups["k"].Value.Trim() + "/" + u : "UN " + u);
            }
            return (UpisUBazu.SpojiRid(ridovi), odobrenje, false);   // v3.8.5 (A4): svi različiti RID brojevi lista, bez „(+1)“
        }

        /// <summary>v3.3.7 (1.1.6): opis RID robe za napomenu – svi UN brojevi sa klasom, Kemlerom i grupom pakovanja (klasa i PG ne idu u RIDBroj).</summary>
        internal static List<string> UnLista(CimList c) =>
            (c.R21?.UnBrojevi ?? new List<string>()).Concat(RidPrepoznavac.Prepoznaj(T(c.R21) + "\n" + T(c.R18), c.R23?.Popunjena ?? false).Select(x => x.Un)).Distinct().Select(x => "UN " + x).ToList();

        internal static string RidOpis(CimList c)
        {
            var t21 = T(c.R21) + "\n" + T(c.R18);
            var nalazi = RidPrepoznavac.Prepoznaj(t21, c.R23?.Popunjena ?? false);
            var un = (c.R21?.UnBrojevi ?? new List<string>()).Concat(nalazi.Select(x => x.Un)).Distinct().ToList();
            if (un.Count == 0 && !string.IsNullOrEmpty(c.RidSpiska))
            { t21 += "\n" + c.RidSpiska; un = RidPrepoznavac.Prepoznaj(c.RidSpiska, true).Select(x => x.Un).Distinct().ToList(); }
            if (un.Count == 0) return null;
            var kl = Regex.Match(t21, @"(?i)(?:\b(?:klasa|class|klasse|kl\.?|cl\.?)\s*(?<c>\d(?:\.\d)?)\b|,\s*(?<c>\d(?:\.\d)?)\s*,\s*(?:PG|VG|GE|GP)\s*I{1,3}\b)");
            var pg = Regex.Match(t21, @"(?i)\b(?:PG|VG|GE|GP)\s*(?<g>I{1,3})\b");
            return "RID: UN " + string.Join(", ", un) + (kl.Success ? ", klasa " + kl.Groups["c"].Value : "") + (pg.Success ? ", PG " + pg.Groups["g"].Value.ToUpperInvariant() : "");
        }

        private static readonly Regex KemlerRx = new Regex(@"(?<![\d/])([2-9]\d{1,2}X?)\s*/\s*(\d{4})(?![\d/])", RegexOptions.Compiled);

        /// <summary>Kemler/UN („80/1824, 85/2031“) iz r21 – samo kada je RID označen (r23) ili su upisani UN brojevi.</summary>
        internal static string OmBroj(CimList c)
        {
            var rid = (c.R23?.Popunjena ?? false) || (c.R21?.UnBrojevi?.Count ?? 0) > 0 || (c.R21?.RidKlase?.Count ?? 0) > 0;
            if (!rid) return "";
            // v3.3.6 (P): zajednički prepoznavač (i „33 UN 1203“, „X423/2257“) – RID je ovde već potvrđen (r23 / UN / klasa)
            var l = RidPrepoznavac.Prepoznaj(T(c.R21), true).Where(x => x.Kemler.Length > 0).Select(x => x.Kemler + "/" + x.Un)
                .Concat(KemlerRx.Matches(T(c.R21)).Cast<Match>().Select(m => m.Groups[1].Value + "/" + m.Groups[2].Value)).Distinct().ToList();
            return PodaciPosla.Skrati(string.Join(", ", l), 100);
        }

        // ------------------------------------------------------------------------------------------- spisak kola → posao

        /// <summary>Grupa robe sa spiska (za NHM1/NHM2).</summary>
        internal sealed class GrupaRobe { public string Nhm = ""; public List<KolaNaSpisku> Kola = new List<KolaNaSpisku>(); public string OstaliNhm = ""; }

        /// <summary>Kola spiska po NHM-u (NHM kola, pa zaglavlje spiska, pa NHM posla), najveća grupa prva.</summary>
        internal static List<GrupaRobe> Grupe(SpisakKola s, string nhmPosla)
        {
            // v3.2 (tačka 2.2): ceo spisak je JEDNA grupa posla (smer daje tovarni list / posao): najčešći NHM (po kolima, intermodal: po
            // tovarnim jedinicama – v2.9.1, 3.1.3) ide u kolonu grupe, ostali u napomenu; prazna kola u punom vozu ulaze u isti broj kola
            if (s.Kola.Count == 0) return new List<GrupaRobe>();
            bool Prazna(KolaNaSpisku k) => k.Prazna || Regex.IsMatch(Regex.Replace(k.Nhm ?? "", @"\D", ""), "^992[12]");
            string NhmKola(KolaNaSpisku k) => k.Nhm.Length > 0 ? k.Nhm : s.NhmZaglavlje.Length > 0 ? s.NhmZaglavlje : nhmPosla ?? "";
            var pune = s.Kola.Where(k => !Prazna(k)).ToList();
            var prazne = s.Kola.Count - pune.Count;
            if (pune.Count == 0) return new List<GrupaRobe> { new GrupaRobe { Nhm = s.Kola.Select(NhmKola).FirstOrDefault(x => x.Length > 0) ?? "992200", Kola = s.Kola.ToList() } };
            var jedinice = s.NhmJedinica.Count > 0 ? s.NhmJedinica : pune.Where(k => k.Uti.Count > 0).Select(k => k.Nhm).Where(x => x.Length > 0).ToList();
            var intermodal = jedinice.Count > 0 && (jedinice.Count > pune.Count || pune.Any(k => k.Uti.Count > 0)) && jedinice.Select(Poklapanje.Nhm4).Distinct().Count() > 1;
            var izvor = intermodal ? jedinice : pune.Select(NhmKola).ToList();
            var poGrupi = izvor.GroupBy(Poklapanje.Nhm4).OrderByDescending(g => g.Key.Length > 0).ThenByDescending(g => g.Count()).ThenBy(g => g.Key).ToList();
            var glavni = intermodal ? poGrupi[0].Key : pune.Select(NhmKola).FirstOrDefault(x => Poklapanje.Nhm4(x) == poGrupi[0].Key) ?? poGrupi[0].Key;
            var ostali = poGrupi.Skip(1).Where(g => g.Key.Length > 0).Select(g => g.Key + " ×" + g.Count()).ToList();
            if (prazne > 0) ostali.Add("9922 ×" + prazne + " (prazna kola)");
            return new List<GrupaRobe> { new GrupaRobe { Nhm = glavni, Kola = s.Kola.ToList(), OstaliNhm = string.Join(", ", ostali) } };
        }

        /// <summary>
        /// Vrednosti posla sa spiska (BrojKola, Neto, Tara, Bruto, Duzina, SerijaKola, NHM, OMBroj; spisak ima prednost nad CIM-om).
        /// v2.9.1 (5.1): mase u tonama po kolonama spiska – tara (zbir kada je ima za skoro sva kola), neto (kada je ima), bruto (bruto kola,
        /// ili tara + neto); dve od tri poznate → treća se računa; prazna kola: neto 0. Spisak samo sa tarom (kola se tek tovare) → Tara = zbir,
        /// Neto 0, Bruto 0. Red „Ukupno / Insgesamt“ (zbir sa spiska): zbir stavki mora da se slaže (± 0,5 %), inače se koristi „Ukupno“, a
        /// stavke se označavaju za ručnu proveru (napomena). Dužina: zbir dužina kola, ili dužina voza sa spiska.
        /// </summary>
        /// <summary>Broj kola za napomenu: „335649932019“ → „3356 4993 201-9“.</summary>
        internal static string BrojZaNapomenu(string broj)
        {
            var c = BrojKolaUic.Cifre(broj);
            return c.Length == 12 ? c.Substring(0, 4) + " " + c.Substring(4, 4) + " " + c.Substring(8, 3) + "-" + c.Substring(11) : (broj ?? "").Trim();
        }

        /// <summary>
        /// v3.0.1 (3.2/3.8): razlozi zbog kojih spisak nije usklađen sam sa sobom (prazno = usklađen): bruto ≠ neto + tara (± 0,5 %), bruto manji
        /// od neta ili tare, dve kolone sa istim zbirom, vrednosti po kolima van opsega (neto &gt; 110 t, tara &lt; 7 t ili &gt; 45 t, bruto &gt; 140 t),
        /// natovarena kola sa neto &lt; 1 t po kolima.
        /// </summary>
        internal static List<string> Neuskladjenost(List<KolaNaSpisku> kola, bool prazna, double? neto, double? tara, double? bruto)
        {
            var r = new List<string>();
            var sr = CultureInfo.GetCultureInfo("sr-Latn-RS");
            string Tt(double? kg) => (kg.Value / 1000).ToString("N3", sr);
            bool Iste(double? x, double? y) => x > 0 && y > 0 && Math.Abs(x.Value - y.Value) <= 0.001 * Math.Max(x.Value, y.Value);
            var bk = kola.Count;
            if (bruto.HasValue && ((neto ?? 0) > bruto + 1 || (tara ?? 0) > bruto + 1)) r.Add("bruto " + Tt(bruto) + " t manji od neta/tare");
            else if (neto > 0 && tara > 0 && bruto > 0 && Math.Abs(bruto.Value - (neto.Value + tara.Value)) > 0.005 * bruto.Value)
                r.Add("bruto " + Tt(bruto) + " t ≠ neto " + Tt(neto) + " t + tara " + Tt(tara) + " t");
            if (!prazna)
            {
                if (Iste(tara, neto)) r.Add("tara jednaka netu");
                if (Iste(neto, bruto)) r.Add("neto i bruto sa istim zbirom");
                // v3.3.6 (E5b): upisana masa robe 0 (kola na sopstvenim točkovima kao roba, UID 2070) – bruto = tara je ispravno
                else if (Iste(tara, bruto) && !(neto == 0 && kola.All(k => k.NetoKg == 0))) r.Add("tara i bruto sa istim zbirom");
                if (neto > 0 && bk > 0 && neto.Value / bk < 1000) r.Add("neto " + Tt(neto) + " t za " + bk + " kola (manje od 1 t po kolima)");
            }
            var van = kola.Count(k => (!prazna && k.NetoKg > 110000) || (k.TaraKg.HasValue && (k.TaraKg < 7000 || k.TaraKg > 45000)) || k.BrutoKg > 140000
                                      || (k.BrutoKg.HasValue && ((k.NetoKg ?? 0) > k.BrutoKg + 1 || (k.TaraKg ?? 0) > k.BrutoKg + 1)));
            if (van > 0 && van >= Math.Max(1, 0.1 * bk)) r.Add(van + " kola sa vrednostima van opsega");
            return r;
        }

        /// <summary>
        /// v3.0.1 (3.4): spisak praznih kola (sva kola prazna – NHM 9921/9922, oznaka „prazna“, ili „prazno / leer / empty“ u nazivu fajla, a kola
        /// bez NHM-a robe): jedina masa je TARA. Vrednost upisana kao „neto“ (Bor: „neto 828,750“) je tara, neto je 0. Vraća true kada je spisak praznih kola.
        /// </summary>
        internal static bool NormalizujPrazna(SpisakKola s, string fajl = null)
        {
            if (s == null || s.Kola.Count == 0) return false;
            bool Nhm992(string n) => Regex.IsMatch(Regex.Replace(n ?? "", @"\D", ""), "^992[12]");
            var oznaka = Regex.IsMatch(System.IO.Path.GetFileNameWithoutExtension(fajl ?? ""), @"(?i)(?<!\p{L})(prazn\w*|leer\w*|empty|üres|goale)(?!\p{L})");
            var sva = s.Kola.All(k => k.Prazna || Nhm992(k.Nhm)) || (oznaka && s.Kola.All(k => string.IsNullOrEmpty(Regex.Replace(k.Nhm ?? "", @"\D", "")) || Nhm992(k.Nhm)));
            if (!sva) return false;
            foreach (var k in s.Kola)
            {
                k.Prazna = true;
                if (!k.TaraKg.HasValue) k.TaraKg = k.NetoKg > 0 ? k.NetoKg : k.BrutoKg;
                if (k.TaraKg.HasValue) { k.NetoKg = 0; if (!k.BrutoKg.HasValue || Math.Abs(k.BrutoKg.Value - k.TaraKg.Value) > 1) k.BrutoKg = k.TaraKg; }
            }
            if (!(s.UkupnoTaraKg > 0) && s.UkupnoNetoKg > 0) { s.UkupnoTaraKg = s.UkupnoNetoKg; s.UkupnoNetoKg = 0; }
            if (!(s.TaraKg > 0) && s.NetoKg > 0) { s.TaraKg = s.NetoKg; s.NetoKg = 0; }
            return true;
        }

        internal static PodaciPosla IzSpiska(SpisakKola s, Poklapanje pk, string nhmPosla, string fajl)
        {
            var p = new PodaciPosla();
            var grupe = Grupe(s, nhmPosla);
            var sr = CultureInfo.GetCultureInfo("sr-Latn-RS");
            for (int i = 0; i < 2; i++)
            {
                var n = (i + 1).ToString();
                if (i >= grupe.Count)
                {
                    foreach (var k in new[] { "NHM", "Bruto", "BrojKola", "Duzina", "Neto", "OMBroj", "SerijaKola" }) p.V[k + n] = null;
                    continue;
                }
                var g = grupe[i];
                var nh = g.Nhm.Length > 0 ? pk.Nhm(g.Nhm) : new Pogodak { Napomena = "NHM nije na spisku" };
                if (g.OstaliNhm.Length > 0)
                {
                    nh.Napomena = (nh.Napomena + "; intermodalni voz – grupa " + Poklapanje.Nhm4(g.Nhm) + " najčešća po jedinicama; ostali NHM: " + g.OstaliNhm).Trim(' ', ';');
                    p.Napomene.Add("Ostali NHM (po tovarnim jedinicama): " + g.OstaliNhm);
                }
                p.Postavi("NHM" + n, nh, "spisak", fajl);
                var prazna = g.Kola.All(k => k.Prazna || Regex.IsMatch(Regex.Replace(k.Nhm ?? "", @"\D", ""), "^992[12]"));
                int bk = g.Kola.Count;
                double? Zbir(Func<KolaNaSpisku, double?> f, double udeo) => g.Kola.Count(k => f(k).HasValue) >= udeo * bk && g.Kola.Any(k => f(k).HasValue) ? g.Kola.Sum(k => f(k) ?? 0) : (double?)null;
                double? tara = Zbir(k => k.TaraKg, 0.9);
                // v3.1 (4.3): kola bez tare ili bez neta (natovarena) – spisak nije potpun
                var nepotpuna = g.Kola.Count(k => !k.Prazna && (!k.TaraKg.HasValue || (!k.NetoKg.HasValue && !k.BrutoKg.HasValue)));
                if (nepotpuna > 0) { p.SpisakNepotpun = true; p.OpisNepotpunog = "na spisku " + nepotpuna + " od " + bk + " kola bez tare ili neta"; }
                // v2.9.2 (3.3): spisak kome fali tara za neka kola – napomena sa brojevima tih kola (prvi spisak SAD-HER 80: 3356 4993 201-9)
                var bezTare = g.Kola.Where(k => !k.TaraKg.HasValue && !k.Prazna).Select(k => BrojZaNapomenu(k.Broj)).ToList();
                if (bezTare.Count > 0 && bezTare.Count < bk && g.Kola.Any(k => k.TaraKg.HasValue))
                    p.Napomene.Add("Spisak kola: nedostaje tara: kola " + string.Join(", ", bezTare.Take(10)) + (bezTare.Count > 10 ? " (+" + (bezTare.Count - 10) + ")" : ""));
                // v3.2.4 (A2, krug J – ID 1650): bruto = tara uz neto > 0 je bruto sa spiska pre utovara (CIT23), a neto sa drugog spiska istog voza (K200,
                // Bio1) – nemoguća kombinacija; bruto tih kola je neto + tara
                var brutoTara = g.Kola.Where(k => k.NetoKg > 0 && k.TaraKg > 0 && k.BrutoKg.HasValue && Math.Abs(k.BrutoKg.Value - k.TaraKg.Value) < 1).ToList();
                foreach (var k in brutoTara) k.BrutoKg = null;
                double? neto = Zbir(k => k.NetoKg, 0.0001);
                double? bruto = Zbir(k => k.BrutoKg ?? (k.TaraKg.HasValue && k.NetoKg.HasValue ? k.TaraKg + k.NetoKg : null), 0.9);
                // prazna kola (Bor – Zabrze, CIT 23 praznih kola): jedina masa na spisku je tara kola
                if (prazna && neto > 0 && tara == null && (bruto == null || Math.Abs(bruto.Value - neto.Value) < 1)) { tara = neto; bruto = neto; neto = 0; }
                if (prazna && neto == null) neto = 0;
                // v3.1 (3.0.6 tačka 4.4): prazna kola – bruto = tara (nikad zbir tare i „bruta“ koji je opet tara)
                if (prazna && tara > 0) { bruto = tara; neto = 0; }
                else if (prazna && bruto > 0 && !(tara > 0)) { tara = bruto; neto = 0; }
                var opis = new List<string>();
                if (brutoTara.Count > 0) opis.Add("bruto = tara za " + brutoTara.Count + " kola (spisak pre utovara) – bruto = neto + tara");
                // red „Ukupno“ (zbir sa spiska): samo kada spisak ima jednu grupu
                if (grupe.Count == 1)
                {
                    double? Uk(double? zbir, double? ukupno, string ime)
                    {
                        if (!ukupno.HasValue || ukupno <= 0) return zbir;
                        if (!zbir.HasValue) { opis.Add(ime + " iz reda „Ukupno“"); return ukupno; }
                        if (Math.Abs(zbir.Value - ukupno.Value) > 0.005 * ukupno.Value)
                        {
                            opis.Add(ime + ": zbir stavki " + (zbir.Value / 1000).ToString("N3", sr) + " t ≠ red „Ukupno“ " + (ukupno.Value / 1000).ToString("N3", sr) + " t – upisan „Ukupno“, stavke za ručnu proveru");
                            p.Napomene.Add("Spisak kola: " + opis.Last());
                            p.SpisakNepotpun = true; p.OpisNepotpunog = (p.OpisNepotpunog.Length > 0 ? p.OpisNepotpunog + "; " : "") + ime + ": zbir stavki " + (zbir.Value / 1000).ToString("N3", sr) + " t ≠ red „Ukupno“ " + (ukupno.Value / 1000).ToString("N3", sr) + " t";   // v3.3.11 (B3): brojevi u jednoj poruci
                            return ukupno;
                        }
                        return zbir;
                    }
                    // v3.2.4 (A2, krug J – ID 1650): red „Ukupno“ spiska poslatog pre utovara ima bruto = tara (bez neta); kada kola imaju neto (K200/Bio1 istog
                    // maila), taj bruto nije bruto natovarenih kola – važi zbir neto + tara
                    var ukBruto = s.UkupnoBrutoKg;
                    if (ukBruto > 0 && s.UkupnoTaraKg > 0 && Math.Abs(ukBruto.Value - s.UkupnoTaraKg.Value) <= 0.005 * ukBruto.Value && !(s.UkupnoNetoKg > 0) && neto > 0)
                    { ukBruto = null; opis.Add("bruto iz reda „Ukupno“ = tara (spisak pre utovara) – nije upisan"); }
                    // v3.3.4 (registar R-E309, SAD-HER 81: stavke Trainlist-a neto 637,769 + tara 595,600 = bruto 1.233,369, a red „Ukupno“ 1.281,609 je iz
                    // tabele K-200 iste radne sveske): kada su zbirovi stavki usklađeni (bruto = neto + tara ± 0,5 %), a red „Ukupno“ bi tu jednakost pokvario,
                    // važi zbir stavki – „Ukupno“ ide u napomenu
                    // (bruto mora biti pročitan po kolima – bruto izračunat kao neto + tara nije nezavisna potvrda)
                    var brutoPoKolima = g.Kola.Any(k => k.BrutoKg.HasValue) && g.Kola.Where(k => k.NetoKg.HasValue || k.TaraKg.HasValue).All(k => k.BrutoKg.HasValue);
                    var ukStavke = brutoPoKolima && neto > 0 && tara > 0 && bruto > 0 && Math.Abs(bruto.Value - (neto.Value + tara.Value)) <= 0.005 * bruto.Value;
                    var ut0 = s.UkupnoTaraKg > 0 ? s.UkupnoTaraKg : tara; var un0 = s.UkupnoNetoKg > 0 ? s.UkupnoNetoKg : neto; var ub0 = ukBruto > 0 ? ukBruto : bruto;
                    if (ukStavke && (s.UkupnoTaraKg > 0 || s.UkupnoNetoKg > 0 || ukBruto > 0) && Math.Abs(ub0.Value - (un0.Value + ut0.Value)) > 0.005 * ub0.Value)
                    {
                        var tu = "red „Ukupno“ (neto " + Tx0(s.UkupnoNetoKg) + ", tara " + Tx0(s.UkupnoTaraKg) + ", bruto " + Tx0(ukBruto) + ") ne slaže se sa bruto = neto + tara – važi zbir stavki";
                        opis.Add(tu); p.Napomene.Add("Spisak kola: " + tu);
                    }
                    // v3.3.7 (K5, zlatni skup UID 2638 / 3701: „Ukupno“ neto 345,700 i tara 850,020, a zbir stavki neto 850,020 i tara 345,700): zamenjene kolone
                    // neta i tare u redu „Ukupno“ – važi zbir po kolima (bruto = neto + tara kada nije pročitan po kolima) + INTERNO
                    else if (UkupnoZamenjeno(s.UkupnoNetoKg, s.UkupnoTaraKg, neto, tara, s.Kola.Count))
                    {
                        if (!bruto.HasValue || !brutoPoKolima || Math.Abs(bruto.Value - (neto.Value + tara.Value)) > 0.005 * (neto.Value + tara.Value)) bruto = neto + tara;
                        var tu = "Ukupno na spisku ne odgovara (neto " + Tx0(s.UkupnoNetoKg) + " i tara " + Tx0(s.UkupnoTaraKg) + " su zamenjeni u odnosu na zbir stavki) – upisan zbir po kolima (neto "
                                 + Tx0(neto) + ", tara " + Tx0(tara) + ", bruto " + Tx0(bruto) + ")";
                        opis.Add(tu); p.Napomene.Add("Spisak kola: " + tu); p.Interno.Add("spisak kola: " + tu);
                    }
                    // v3.3.7 (K5, 3701: „Ukupno“ sa zamenjenim kolonama – bruto 183,045 uz neto 850,02 i taru 345,70 po kolima): red „Ukupno“ koji ne poštuje
                    // bruto = neto + tara ni sam sa sobom ne pobeđuje zbir stavki – važi zbir po kolima (bruto = neto + tara kada nije pročitan po kolima) + INTERNO
                    else if (UkupnoNedosledno(s.UkupnoNetoKg, s.UkupnoTaraKg, ukBruto) && neto > 0 && tara > 0
                             && (!bruto.HasValue || !brutoPoKolima || Math.Abs(bruto.Value - (neto.Value + tara.Value)) <= 0.005 * (neto.Value + tara.Value)))
                    {
                        if (!bruto.HasValue || !brutoPoKolima) bruto = neto + tara;
                        var tu = "Ukupno na spisku ne odgovara (neto " + Tx0(s.UkupnoNetoKg) + ", tara " + Tx0(s.UkupnoTaraKg) + ", bruto " + Tx0(ukBruto) + " – bruto ≠ neto + tara) – upisan zbir po kolima (neto "
                                 + Tx0(neto) + ", tara " + Tx0(tara) + ", bruto " + Tx0(bruto) + ")";
                        opis.Add(tu); p.Napomene.Add("Spisak kola: " + tu); p.Interno.Add("spisak kola: " + tu);
                    }
                    else { tara = Uk(tara, s.UkupnoTaraKg, "tara"); neto = Uk(neto, s.UkupnoNetoKg, "neto"); bruto = Uk(bruto, ukBruto, "bruto"); }
                    string Tx0(double? kg) => kg > 0 ? (kg.Value / 1000).ToString("N3", sr) + " t" : "–";
                }
                // v3.2.4 (A2, ID 1650 Carpinis → Busca: CIT 23 poslat pre utovara – kolona „Net loaded weight“ prazna, bruto = tara): natovarena kola bez
                // neto mase na spisku – neto i bruto NULL (ne 0 i ne bruto = tara), tara sa spiska; kasnija verzija spiska sa netom ih popunjava
                // (krug J: ne kada je posao po tovarnom listu prazan – Lukavac 9922 – ni kada „tara“ nije verovatna tara kola – Prahovo 05: 924,4 t za 18 kola je neto)
                var praznaPoListu = Regex.IsMatch(nhmPosla ?? "", "^992[12]");
                var taraVerovatna = bk > 0 && tara / bk <= 35000;
                // v3.3.6 (E5b, UID 2070 / posao 3474 – 35 novih kola na sopstvenim točkovima, „Masa robe“ 0 i „Bruto masa vag.“ = tara u svim redovima; odluka
                // korisnika 3.12.: upisana težina se prepisuje tačno kako piše, i 0): pravilo „pre utovara“ samo kada kolona mase nije upisana (prazna)
                var maseUpisane = g.Kola.Count > 0 && g.Kola.All(k => k.NetoKg.HasValue && k.BrutoKg.HasValue);
                if (maseUpisane && !(neto > 0) && !prazna)
                {
                    var t0 = "Spisak kola: masa robe 0 upisana za svih " + bk + " kola, bruto po kolima " + (bruto.HasValue ? (bruto.Value / 1000).ToString("N3", sr) + " t" : "–") + " – prepisano kako piše (v3.3.6 E5b)";
                    opis.Add("masa robe 0 upisana na spisku – prepisano"); p.Napomene.Add(t0);
                    neto = 0;
                }
                if (!maseUpisane && !prazna && !praznaPoListu && taraVerovatna && tara > 0 && g.Kola.All(k => k.Prazna || !(k.NetoKg > 0)) && !(neto > 0))
                {
                    neto = null; bruto = null;
                    var t0 = "Spisak kola bez neto mase (" + bk + " kola, tara " + (tara.Value / 1000).ToString("N3", sr) + " t) – verovatno poslat pre utovara; neto i bruto nisu upisani (NULL), tara sa spiska.";
                    opis.Add("spisak bez neto mase – verovatno pre utovara");
                    p.Napomene.Add(t0); p.Interno.Add(t0);
                }
                // v3.0.1 (3.2): spisak ima prednost samo ako je usklađen sam sa sobom – bruto = neto + tara (± 0,5 %), vrednosti po kolima u opsegu,
                // bruto nije manji od neta/tare, kolone nisu iste. Inače se mase sa spiska ne upisuju (važe mase iz r25 tovarnog lista) + napomena
                // „spisak – proveriti kolone“ (amonijak: bugarski CIT 23 „neto 815,9 / bruto 318,5“ ≠ r25 955 450 / 536 500 / 418 950).
                // bruto se poredi sa neto + tara samo kada je pročitan (kolona ili red „Ukupno“), ne kada je izračunat po kolima
                var brutoProcitan = g.Kola.Any(k => k.BrutoKg.HasValue) || (grupe.Count == 1 && s.UkupnoBrutoKg > 0);
                var neuskladjen = Neuskladjenost(g.Kola, prazna, neto, tara, brutoProcitan ? bruto : null);
                if (neuskladjen.Count > 0)
                {
                    // v3.2.1 (tačka 3, SAD-HER 81: red „Ukupno“ bruto ≠ neto + tara): tara po kolima ostaje kada je ima za SVA kola, u opsegu tare kola
                    // (7–45 t) i neslaganje nije u tari – tara kola je najpouzdanija masa spiska; neto i bruto se ne upisuju (važi r25)
                    var taraStavki = g.Kola.Count > 0 && g.Kola.All(k => k.TaraKg >= 7000 && k.TaraKg <= 45000) && !neuskladjen.Any(x => x.StartsWith("tara", StringComparison.Ordinal) || x.Contains("van opsega") || x.Contains("manji od neta/tare")) ? g.Kola.Sum(k => k.TaraKg.Value) : (double?)null;
                    var t = "Spisak kola – proveriti kolone spiska: " + string.Join("; ", neuskladjen) + (taraStavki.HasValue ? " (upisana samo tara po kolima " + (taraStavki.Value / 1000).ToString("N3", sr) + " t; neto i bruto sa spiska nisu upisani – važi r25)" : " (mase sa spiska nisu upisane; važe mase iz tovarnog lista, r25)");
                    opis.Add(t); p.Napomene.Add(t); p.SpisakNeuskladjen = true;
                    neto = null; tara = taraStavki; bruto = null;
                }
                if (bruto == null && tara.HasValue && neto.HasValue) { bruto = tara + neto; opis.Add("bruto izračunat (neto + tara)"); }
                // v3.0.2 (3.7): bruto se ne računa delimično bez oznake – kola bez tare i bez bruta su izvan zbira bruta
                var bezTareBruta = g.Kola.Count(k => !k.Prazna && !k.BrutoKg.HasValue && !k.TaraKg.HasValue);
                if (bruto.HasValue && bezTareBruta > 0) { opis.Add("bruto bez tare za " + bezTareBruta + " kola"); p.Napomene.Add("Spisak kola: bruto bez tare za " + bezTareBruta + " kola"); }
                // v3.8.4 (K1, odgovor Pripreme 28.12.: „neto je tezina kontejnera + masa robe“ – ukida Q1 iz 3.3.6): kod kontejnera i prikolica neto = roba + tara
                // jedinice (masa na kolima), tara = samo kola, bruto = neto + tara – isto na poslu i na stavkama; čista roba ide samo u napomenu
                if (s.NetoRobeKg > 0 && grupe.Count == 1)
                {
                    if (!(neto > 0) && !(bruto > 0 && tara > 0)) opis.Add("neto sa tarom jedinica nije na spisku");
                    var t = "Masa robe bez tare tovarnih jedinica: " + (s.NetoRobeKg.Value / 1000).ToString("N3", sr) + " t (samo napomena; neto posla je roba + tara jedinica, tara je samo tara kola) (v3.8.4 K1)";
                    opis.Add(t); p.Napomene.Add(t);
                }
                if (neto == null && tara.HasValue && bruto.HasValue && bruto >= tara) { neto = bruto - tara; opis.Add("neto izračunat (bruto − tara)"); }
                else if (tara == null && neto.HasValue && bruto.HasValue && bruto >= neto) { tara = bruto - neto; opis.Add("tara izračunata (bruto − neto)"); }
                var imaMase = tara.HasValue || neto.HasValue || bruto.HasValue;
                // spisak bez masa ne briše mase tovarnog lista
                if (imaMase)
                {
                    string Tx(double? kg) => kg.HasValue ? (kg.Value / 1000).ToString("N3", sr) + " t" : "nije navedeno (0)";
                    var tekst = "spisak kola: " + bk + " kola; neto " + Tx(neto) + ", tara " + Tx(tara) + ", bruto " + Tx(bruto) + (opis.Count > 0 ? " [" + string.Join("; ", opis) + "]" : "");
                    // samo mase koje spisak ima (ili izračunate): ostale ostaju iz tovarnog lista (ili 0)
                    if (neto.HasValue) p.Postavi("Neto" + n, Tone(neto.Value), tekst, "spisak", 95, "", fajl);
                    if (tara.HasValue) p.Postavi("Tara" + n, Tone(tara.Value), tekst, "spisak", 95, "", fajl);
                    if (bruto.HasValue) p.Postavi("Bruto" + n, Tone(bruto.Value), tekst, "spisak", 95, "", fajl);
                }
                // v3.3.4 (registar R-E297, GK30 Sbizhub: 32 reda tabele, a broj kola nije pročitan u 2 reda): spisak sa skena koji se ne zatvara – broj kola
                // posla je poslednji RB tabele (red bez pročitanog broja je i dalje kolo); samo mala razlika (do 2 kola ili 10 %), inače broj pročitanih kola
                if (grupe.Count == 1 && s.Nepotpun && s.OcekivanoKola > bk && s.OcekivanoKola - bk <= Math.Max(2, bk / 10))
                {
                    p.Postavi("BrojKola" + n, s.OcekivanoKola, "spisak kola: poslednji RB tabele " + s.OcekivanoKola + " (pročitano " + bk + " brojeva kola)", "spisak", 85, "", fajl);
                    p.Interno.Add("Spisak kola: pročitano " + bk + " od " + s.OcekivanoKola + " brojeva kola (poslednji RB tabele) – broj kola posla " + s.OcekivanoKola + ", teretnicu dopuniti ručno.");
                }
                else p.Postavi("BrojKola" + n, bk, "spisak kola: " + bk + " kola", "spisak", 100, "", fajl);
                // dužina: dokument (po kolima ili dužina voza) ima prednost nad istorijom (dbo.TeretnicaStavke); bez dužine bar jednih kola → NULL
                var bezDuz = g.Kola.Count(k => !k.DuzinaM.HasValue);
                var izIst = g.Kola.Count(k => k.DuzinaM.HasValue && k.DuzinaIzvor == "istorija");
                var duz = g.Kola.Sum(k => k.DuzinaM ?? 0);
                var opisDuz = (bk - bezDuz - izIst) + " kola sa spiska, " + izIst + " iz istorije (dbo.TeretnicaStavke), " + bezDuz + " bez dužine";
                if (grupe.Count == 1 && s.DuzinaVozaM is double dv && dv > 0 && (izIst > 0 || bezDuz > 0))
                    p.Postavi("Duzina" + n, Math.Round((decimal)dv, 2), "dužina voza sa spiska " + dv.ToString("0.0", CultureInfo.InvariantCulture) + " m (" + opisDuz + ")", "spisak", 95, "", fajl);
                else if (bezDuz == 0) p.Postavi("Duzina" + n, Math.Round((decimal)duz, 2), "zbir dužina " + duz.ToString("0.00", CultureInfo.InvariantCulture) + " m: " + opisDuz, izIst > 0 ? "istorija" : "spisak", izIst > 0 ? 80 : 95, "", fajl);
                else p.Postavi("Duzina" + n, null, "dužina nije poznata za sva kola: " + opisDuz, "spisak", 0, "", fajl);
                var ser = BrojKolaUic.NajcescaOznaka(g.Kola.Select(k => (k.Broj, k.Serija)));
                p.Postavi("SerijaKola" + n, ser.Length == 0 ? null : ser, g.Kola.Any(k => k.Serija.Length > 0) ? "serija sa spiska" : "iz brojeva kola (UIC 438)", "spisak", ser.Length > 0 ? 85 : 0, "", fajl);
                // v3.3.7 (1.1.6): Kemler/UN po kolima sa spiska je RID (RIDBroj „Kemler/UN“), nikad OMBroj
                var (ridS, kuS) = UpisUBazu.RidOmIzKemlerUn(g.Kola.Select(k => k.KemlerUn));
                if (ridS != null) p.Postavi("RIDBroj" + n, ridS, "Kemler/UN sa spiska: " + kuS, "spisak", 90, "", fajl);
                p.Grupe.Add((g.Nhm, prazna, g.Kola.Select(k => k.Broj).ToList()));
            }
            return p;
        }
    }
}
