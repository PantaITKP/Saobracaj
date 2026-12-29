using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Saobracaj.Agent.CimProvera.Citanje;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Agent.CimProvera.Pravila;
using Saobracaj.Agent.CimProvera.Prilozi;

namespace Saobracaj.Agent.CimProvera.Baza
{
    /// <summary>v2.9.1: jedan tovarni list u upisu (posle spajanja kopija) – vrednosti, dokument i oznaka.</summary>
    internal sealed class ListPosla
    {
        public PodaciPosla P;
        public int? DokId;
        public List<int> SviDokumenti = new List<int>();
        public string Oznaka = "";
        /// <summary>v3.3.9 (V5): fajl lista – spisak iz istog fajla (CIT 23 na str. 2) daje kola lista bez brojeva kola u r18/r21.</summary>
        public string Fajl = "";
        public int Kopija = 1;
        public int? Stanica1 => P.V.TryGetValue("Stanica1ID", out var v) ? v as int? : null;
        public int? Stanica3 => P.V.TryGetValue("Stanica3ID", out var v) ? v as int? : null;
        public int? Otpravna => P.V.TryGetValue("OtpravnaID", out var v) ? v as int? : null;
        public int? Uputna => P.V.TryGetValue("UputnaID", out var v) ? v as int? : null;
        public int BrojKola => P.V.TryGetValue("BrojKola1", out var v) && v is int i ? i : 0;
        /// <summary>Ključ zapisa TL: ključ lista; bez pouzdane r62 dopunjen brojevima kola (listovi istog voza dele ključ „ref:“).</summary>
        public string KljucTl => ((P.KljucPosiljke ?? "").StartsWith("r62:", StringComparison.Ordinal) || P.Kola.Count == 0 ? P.KljucPosiljke ?? ""
            : P.KljucPosiljke + "|kola:" + string.Join(",", P.Kola.OrderBy(x => x, StringComparer.Ordinal).Take(3)) + (P.Kola.Count > 3 ? ",+" + (P.Kola.Count - 3) : "")) + KljucDodatak;
        /// <summary>v3.3.11 (X1, #152): dodatak ključa za drugi list istog voza sa istim ključem u istom mailu (bez r62 i kola, druge mase) – „|m:&lt;bruto kg&gt;“.</summary>
        public string KljucDodatak = "";
        public override string ToString() => Oznaka + " [" + P.KljucPosiljke + "]";
    }

    /// <summary>v2.9.1: tovarni listovi istog voza u jednom mailu (ista deonica KP: Stanica1 i Stanica3).</summary>
    internal sealed class VozListova
    {
        public List<ListPosla> Listovi = new List<ListPosla>();
        public bool SvaPrazna => Listovi.Count > 0 && Listovi.All(x => x.P.Prazna);
    }

    /// <summary>
    /// v2.9.1: zapis tovarnog lista u poslu (red u tmpJobsPolje, Kolona „TL:&lt;ključ&gt;“, JSON u TekstIzDokumenta) – od njih se računaju
    /// grupe posla (grupa 1 = natovarena kola, grupa 2 = prazna kola / druga roba) i kada stignu u različitim mailovima.
    /// </summary>
    internal sealed class ZapisTl
    {
        [JsonProperty("k")] public string Kljuc = "";
        [JsonProperty("o")] public string Obrazac = "";
        [JsonProperty("p")] public bool Prazna;
        [JsonProperty("n4")] public string Nhm4 = "";
        [JsonProperty("nid")] public int? NhmId;
        [JsonProperty("on")] public string OstaliNhm = "";
        [JsonProperty("bk")] public int BrojKola;
        [JsonProperty("ne")] public double? Neto;
        [JsonProperty("ta")] public double? Tara;
        [JsonProperty("br")] public double? Bruto;
        [JsonProperty("om")] public string Om = "";
        [JsonProperty("rid")] public string Rid = "";
        [JsonProperty("pov")] public bool Povratak;
        [JsonProperty("kola")] public List<string> Kola = new List<string>();
        /// <summary>v3.0: referenca lista (r8, normalizovana) – draft i konačni CIM istog voza su ista lista (LDC8).</summary>
        [JsonProperty("r8")] public string Ref = "";
        /// <summary>v3.3.13 (D6, R-L430): sirova r8 (sa razdvajačima) – „KP 1/26“ i „KP 12/6“ imaju isti <see cref="Ref"/>, a nisu ista referenca.</summary>
        [JsonProperty("r8s", NullValueHandling = NullValueHandling.Ignore)] public string RefSirova;
        /// <summary>v3.8.2 (B16, voz 306): krajnja stanica lista (odlazak: uputna, dolazak: otpravna) – ispravljen list istog voza ne menja stanicu posla (A4),
        /// a najava za ispravljenu relaciju mora da nađe taj posao.</summary>
        [JsonProperty("ks", NullValueHandling = NullValueHandling.Ignore)] public int? KrajnjaStanica;
        /// <summary>v3.8.4 (K4): uputna lista (i za dolazak) – voz sa više uputnih: ispravka jednog lista ne menja uputnu koju nose ostali.</summary>
        [JsonProperty("up", NullValueHandling = NullValueHandling.Ignore)] public int? Uputna;
        /// <summary>v3.2 (tačka 2): grupa po smeru – 1 dolazak (i tranzit/domaći), 2 odlazak; 0 = stari zapis (prazna → 2, inače 1).</summary>
        [JsonProperty("sm")] public int Smer;
        /// <summary>v3.2: DOLAZAK, ODLAZAK, TRANZIT, DOMACI.</summary>
        [JsonProperty("vl")] public string VrstaLista = "";
        /// <summary>v3.2 (2.3): datum dokumenta (yyyy-MM-dd) – grupa 2 kreće posle grupe 1.</summary>
        [JsonProperty("dt")] public string Datum = "";
        /// <summary>v3.2 (GK30): serija kola upisana u tovarnom listu („32 Uagps“ → U) – kada brojeva kola nema.</summary>
        [JsonProperty("se")] public string Serija = "";
        /// <summary>v3.3.0 (H3, C2b): pošiljalac (r1) i primalac (r4) lista – Partnerji.PaSifra; čuva se i bez kolona OP_928 (znak para po partneru).</summary>
        [JsonProperty("pos")] public int? Posiljalac;
        [JsonProperty("pri")] public int? Primalac;
        /// <summary>v3.3.1 (C): značajne reči r1 / r4 i MRN lista – veza overene verzije i kopije bez r62 i stanica.</summary>
        [JsonProperty("r1z", NullValueHandling = NullValueHandling.Ignore)] public string R1Znaci;
        [JsonProperty("r4z", NullValueHandling = NullValueHandling.Ignore)] public string R4Znaci;
        [JsonProperty("mrn", NullValueHandling = NullValueHandling.Ignore)] public List<string> Mrn;
        [JsonProperty("m25", NullValueHandling = NullValueHandling.Ignore)] public List<long> R25;
        /// <summary>v3.3.4 (B4): r15 „Vlak br. 281 / 30 vagona“ – „281/30“ (više: „;“) – jak znak para u oba prolaza.</summary>
        [JsonProperty("r15v", NullValueHandling = NullValueHandling.Ignore)] public string VlakR15;
        /// <summary>v3.5.0 (A4.3, N28 – 3941 → 5813: TRANZIT iz strana pouzdanosti 0,71–0,73 sa nečitljivim uputnim): vrsta lista je izvedena iz nesigurno
        /// pročitane otpravne ili uputne (&lt; 85) – ne odlučuje o vrsti posla.</summary>
        [JsonProperty("vns", NullValueHandling = NullValueHandling.Ignore)] public bool? VrstaNesigurna;

        /// <summary>v3.2: grupa posla zapisa (1 ili 2).</summary>
        [JsonIgnore] public int GrupaPosla => Smer == 2 ? 2 : Smer == 1 ? 1 : (Prazna ? 2 : 1);
        /// <summary>v3.3.11 (D1, 4048): tmpDokument lista (DokumentID reda „TL:…“) – ne ide u JSON, puni ga ZapisiTl.</summary>
        [JsonIgnore] public int? DokId;

        public string Grupa => Prazna ? "9922" : Nhm4 ?? "";

        public static ZapisTl Iz(ListPosla l)
        {
            var p = l.P;
            string S(string k) => p.V.TryGetValue(k, out var v) ? v as string ?? "" : "";
            var z = new ZapisTl
            {
                KrajnjaStanica = p.V.TryGetValue(p.Smer == 2 ? "UputnaID" : "OtpravnaID", out var ks) ? ks as int? : null,
                Uputna = p.V.TryGetValue("UputnaID", out var upL) ? upL as int? : null,
                Kljuc = l.KljucTl, Obrazac = p.Obrazac, Prazna = p.Prazna, Nhm4 = p.Nhm4, NhmId = p.V.TryGetValue("NHM1", out var n) ? n as int? : null, OstaliNhm = p.OstaliNhm,
                BrojKola = l.BrojKola, Neto = p.NetoKg, Tara = p.TaraKg, Bruto = p.BrutoKg, Om = S("OMBroj1"), Rid = S("RIDBroj1"), Kola = p.Kola.ToList(),
                Ref = UpisUBazu.NormOznaka(S("Referenca")),
                RefSirova = S("Referenca").Trim().Length == 0 ? null : PodaciPosla.Skrati(S("Referenca").Trim(), 40),
                Smer = p.Smer, VrstaLista = p.VrstaLista ?? "", Serija = S("SerijaKola1"), Datum = p.Datum?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "",
                Posiljalac = p.V.TryGetValue("PosiljalacID", out var pz) ? pz as int? : null, Primalac = p.V.TryGetValue("PrimalacID", out var pr) ? pr as int? : null,
                R1Znaci = string.IsNullOrEmpty(p.R1Znaci) ? null : PodaciPosla.Skrati(p.R1Znaci, 80), R4Znaci = string.IsNullOrEmpty(p.R4Znaci) ? null : PodaciPosla.Skrati(p.R4Znaci, 80),
                Mrn = p.Mrn != null && p.Mrn.Count > 0 ? p.Mrn.ToList() : null,
                R25 = p.R25Brojevi != null && p.R25Brojevi.Count > 0 ? p.R25Brojevi.ToList() : null,
                VlakR15 = p.VlakR15 != null && p.VlakR15.Count > 0 ? string.Join(";", p.VlakR15.Select(x => x.broj + "/" + x.kola)) : null,
                VrstaNesigurna = UpisUBazu.StaniceNesigurne(p) ? true : (bool?)null,
            };
            // prazna kola: neto 0; bruto = tara kada je navedena samo jedna
            // v3.3.0 (H2, 1856 g2 „WAGON 21 CUV“: tara 27,6 t upisana kao neto): masa praznih kola je tara – neto bez tare i bruta postaje tara (neto 0)
            if (z.Prazna && z.Neto > 0 && z.Tara == null && (z.Bruto == null || Math.Abs(z.Bruto.Value - z.Neto.Value) <= 1)) { z.Tara = z.Neto; z.Bruto = z.Neto; z.Neto = 0; }
            if (z.Prazna) { z.Neto = z.Neto ?? 0; if (z.Bruto == null && z.Tara.HasValue) z.Bruto = z.Tara; if (z.Tara == null && z.Bruto.HasValue) z.Tara = z.Bruto; }
            return z;
        }

        public string Json()
        {
            var t = JsonConvert.SerializeObject(this);
            while (t.Length > 1000 && Kola.Count > 0) { Kola.RemoveAt(Kola.Count - 1); t = JsonConvert.SerializeObject(this); }
            return t;
        }

        public string Opis(int grupa) => "grupa " + grupa + ": " + (Obrazac.Length > 0 ? Obrazac + ", " : "") + BrojKola + " kola, NHM " + (Prazna ? "9922 (prazna)" : Nhm4)
            + ", neto " + T(Neto) + " t, tara " + T(Tara) + " t, bruto " + T(Bruto) + " t" + (Povratak ? ", povratak praznih kola" : "");

        private static string T(double? kg) => kg.HasValue ? (kg.Value / 1000).ToString("0.000", CultureInfo.InvariantCulture) : "–";
    }

    internal sealed partial class UpisUBazu
    {
        // ------------------------------------------------------------------------------------------- kopije i vozovi

        /// <summary>Ključ za kolonu tmpJobsPolje (do 128 znakova).</summary>
        internal static string KolonaTl(string kljuc) =>
            "TL:" + ((kljuc ?? "").Length <= 120 ? kljuc : kljuc.Substring(0, 100) + "#" + Prilog.Sha256(System.Text.Encoding.UTF8.GetBytes(kljuc)).Substring(0, 12));

        /// <summary>
        /// v2.9.1 (4.1): listovi istog kompleta (original, faktura, list prijema, duplikat…) i kopije u istom skenu su jedan tovarni list:
        /// isti ključ (r62); kada r62 nije pouzdana – isti brojevi kola, ili (bez kola) isti pošiljalac, primalac, otpravna i uputna.
        /// Za svako polje uzima se najbolje pročitana kopija (veća pouzdanost porekla).
        /// </summary>
        internal static List<ListPosla> SpojiKopije(List<ListPosla> listovi)
        {
            var rez = new List<ListPosla>();
            bool R62(ListPosla x) => (x.P.KljucPosiljke ?? "").StartsWith("r62:", StringComparison.Ordinal);
            foreach (var l in listovi.OrderByDescending(R62).ThenByDescending(x => x.P.Poreklo.Sum(po => po.Vrednost == null ? 0 : po.Pouzdanost)))
            {
                var isti = rez.FirstOrDefault(x => IstiList(x, l));
                if (isti == null) { rez.Add(l); continue; }
                Dopuni(isti, l);
            }
            return rez;
        }

        private static bool IstiList(ListPosla a, ListPosla b)
        {
            var ka = a.P.KljucPosiljke ?? ""; var kb = b.P.KljucPosiljke ?? "";
            bool r62a = ka.StartsWith("r62:", StringComparison.Ordinal), r62b = kb.StartsWith("r62:", StringComparison.Ordinal);
            if (r62a && r62b) return ka == kb || R62Kompatibilni(ka, kb);   // dve pouzdane r62: isti broj = isti list (v3.3.2: i OCR varijanta kontrolne cifre stanice)
            // v3.0.1 (3.1, amonijak UID 259: 001784 i 001792, bruto 955 450 / 954 500 kg spojeni → 12 kola umesto 24): bez pouzdane r62 kopije su
            // SAMO listovi sa istim masama (± 0,1 %), istim kolima i istim (ili kompatibilnim) brojem otpravljanja. Nesiguran r62 nikad nije razlog za spajanje.
            if (!KompatibilanBroj(a.P.BrojOtpravljanja, b.P.BrojOtpravljanja)) return false;
            var (iste, razlicite) = IsteMase(a.P, b.P, 0.001);
            if (razlicite > 0) return false;
            if (a.P.BrojVoza.Length > 0 && b.P.BrojVoza.Length > 0 && !string.Equals(UpisUBazu.NormOznaka(a.P.BrojVoza), UpisUBazu.NormOznaka(b.P.BrojVoza), StringComparison.Ordinal)) return false;
            // kola: kada ih oba lista imaju – ista kola (kopija skena: OCR može da pogreši pojedine brojeve – dovoljno je 80 % istih)
            if (a.P.Kola.Count > 0 && b.P.Kola.Count > 0) return a.P.Kola.Intersect(b.P.Kola).Count() >= 0.8 * Math.Max(a.P.Kola.Count, b.P.Kola.Count) && (iste >= 1 || NemaMasa(a.P, b.P));
            if (a.P.Kola.Count > 0 || b.P.Kola.Count > 0) return false;
            // bez kola: iste mase (bar dve od tri, nijedna različita), ista otpravna i uputna – kopija skena sa nečitljivom r62 (Šabac: 11132026Scan130104.pdf)
            if (iste >= 2 && a.Otpravna.HasValue && a.Otpravna == b.Otpravna && a.Uputna.HasValue && a.Uputna == b.Uputna) return true;
            // v3.1 (3.0.6 tačka 4.1, UID 044 – 004NISBAR26 u tri primerka, uputna Bar nije u šifarniku): sve tri mase iste (± 0,1 %), a otpravna i
            // uputna iste ili nepročitane – kopija istog lista (mase se ne sabiraju: 2609,8 → 1304,9)
            bool IstoIliNema(int? x, int? y) => !x.HasValue || !y.HasValue || x == y;
            if (iste == 3 && IstoIliNema(a.Otpravna, b.Otpravna) && IstoIliNema(a.Uputna, b.Uputna)) return true;
            // v3.3.2 (B1, Vp 0040 „CIM JSW…pdf“: 5 primeraka istog lista, r62 primerka 1 nepročitana): primerak istog lista u ISTOM fajlu – iste mase
            // (bar jedna, nijedna različita), kompatibilan broj otpravljanja, otpravna i uputna iste ili nepročitane
            if ((iste >= 1 || ZajednickaMasaR25(a.P, b.P)) && a.DokId.HasValue && a.DokId == b.DokId && IstoIliNema(a.Otpravna, b.Otpravna) && IstoIliNema(a.Uputna, b.Uputna)
                && !(r62a && r62b) && (a.P.Kola.Count == 0 || b.P.Kola.Count == 0 || a.P.Kola.Intersect(b.P.Kola).Count() >= 0.8 * Math.Min(a.P.Kola.Count, b.P.Kola.Count))) return true;
            // isti sadržaj (ključ „sadrzaj:“/„list:“) samo uz bar jednu istu masu ili kada nijedan nema masu
            if (ka == kb && ka.Length > 0 && !ka.StartsWith("ref:", StringComparison.Ordinal) && (iste >= 1 || NemaMasa(a.P, b.P))) return true;
            // v3.3.9 (#140, V7, UID 2998: isti CUV u tri fajla bez pouzdane r62) – ista otpravna i uputna i kopija bez kola (isti obrazac, roba, broj kola, stranke)
            if (a.Otpravna.HasValue && a.Otpravna == b.Otpravna && a.Uputna.HasValue && a.Uputna == b.Uputna && (IstaKopijaBezKola(ZapisTl.Iz(a), ZapisTl.Iz(b)) || IstiListPoMasama(ZapisTl.Iz(a), ZapisTl.Iz(b)))) return true;
            return iste >= 1 && a.P.Posiljalac.Length >= 3 && Slicnost.Ocena(a.P.Posiljalac, b.P.Posiljalac) >= 0.9 && a.P.Primalac.Length >= 3 && Slicnost.Ocena(a.P.Primalac, b.P.Primalac) >= 0.9
                   && a.Otpravna.HasValue && a.Otpravna == b.Otpravna && a.Uputna.HasValue && a.Uputna == b.Uputna;
        }

        /// <summary>
        /// v3.3.2 (B1, Vp 0040: „r62:83-067744-3128-247125“ i „r62:83-06774-3128-247125“): ista zemlja, preduzeće i broj otpravljanja, a stanica se razlikuje
        /// samo po kontrolnoj cifri (5 cifara bez nje, ili ista prvih 5 cifara) – isti list.
        /// </summary>
        internal static bool R62Kompatibilni(string ka, string kb)
        {
            var a = ka.Substring(4).Split('-'); var b = kb.Substring(4).Split('-');
            if (a.Length != 4 || b.Length != 4) return false;
            if (a[0] != b[0] || a[2] != b[2] || a[3].TrimStart('0') != b[3].TrimStart('0') || a[3].Length < 5) return false;
            var sa = a[1]; var sb = b[1];
            return sa.Length >= 5 && sb.Length >= 5 && sa.Substring(0, 5) == sb.Substring(0, 5);
        }

        /// <summary>v3.3.2 (B1): bar jedan isti broj (≥ 10 000 kg, ± 0,1 %) u tekstu r25 oba lista – primerak istog lista kada OCR nije razdvojio neto/bruto.</summary>
        internal static bool ZajednickaMasaR25(PodaciPosla a, PodaciPosla b)
        {
            var x = (a.R25Brojevi ?? new List<long>()).Concat(new[] { a.NetoKg, a.TaraKg, a.BrutoKg }.Where(v => v.HasValue).Select(v => (long)v.Value)).Where(v => v >= 10000).ToList();
            var y = (b.R25Brojevi ?? new List<long>()).Concat(new[] { b.NetoKg, b.TaraKg, b.BrutoKg }.Where(v => v.HasValue).Select(v => (long)v.Value)).Where(v => v >= 10000).ToList();
            return x.Any(v => y.Any(w => Math.Abs(v - w) <= 0.001 * Math.Max(v, w)));
        }

        /// <summary>Broj parova masa (neto, tara, bruto) koji su oba navedena i isti u granici tolerancije, i broj različitih.</summary>
        internal static (int iste, int razlicite) IsteMase(PodaciPosla a, PodaciPosla b, double tolerancija)
        {
            var iste = 0; var razlicite = 0;
            foreach (var (x, y) in new[] { (a.NetoKg, b.NetoKg), (a.TaraKg, b.TaraKg), (a.BrutoKg, b.BrutoKg) })
                if (x > 0 && y > 0) { if (Math.Abs(x.Value - y.Value) <= tolerancija * Math.Max(x.Value, y.Value)) iste++; else razlicite++; }
            return (iste, razlicite);
        }

        private static bool NemaMasa(PodaciPosla a, PodaciPosla b) =>
            !(a.NetoKg > 0 || a.TaraKg > 0 || a.BrutoKg > 0) && !(b.NetoKg > 0 || b.TaraKg > 0 || b.BrutoKg > 0);

        /// <summary>
        /// v3.0.1 (3.1): brojevi otpravljanja su kompatibilni kada jedan nije pročitan ili su isti; OCR sme da pogreši najviše jednu cifru
        /// (iste dužine). „001784“ i „001792“ nisu kompatibilni.
        /// </summary>
        internal static bool KompatibilanBroj(string a, string b)
        {
            var x = Regex.Replace(a ?? "", @"\D", ""); var y = Regex.Replace(b ?? "", @"\D", "");
            if (x.Length < 4 || y.Length < 4) return true;
            if (x == y) return true;
            if (x.Length != y.Length) return false;
            return x.Zip(y, (p, q) => p != q).Count(r => r) <= 1;
        }

        /// <summary>Kopija dopunjuje list: polje se zamenjuje kada je u kopiji pročitano pouzdanije (ili nije bilo pročitano).</summary>
        private static void Dopuni(ListPosla l, ListPosla kopija)
        {
            l.Kopija++;
            if (kopija.DokId.HasValue && !l.SviDokumenti.Contains(kopija.DokId.Value)) l.SviDokumenti.Add(kopija.DokId.Value);
            foreach (var po in kopija.P.Poreklo)
            {
                if (po.Kolona == "KljucPosiljke" || po.Vrednost == null) continue;
                var staro = l.P.Poreklo.FirstOrDefault(x => x.Kolona == po.Kolona);
                var bolje = staro == null || staro.Vrednost == null || (staro.Vrednost is decimal d && d == 0 && !(po.Vrednost is decimal d2 && d2 == 0)) || po.Pouzdanost > staro.Pouzdanost + 5;
                if (!bolje) continue;
                l.P.Postavi(po.Kolona, po.Vrednost, po.Tekst + " [kopija " + System.IO.Path.GetFileName(po.Fajl) + "]", po.Rubrika, po.Pouzdanost, po.Kandidati, po.Fajl);
            }
            if (l.P.NetoKg == null) l.P.NetoKg = kopija.P.NetoKg;
            if (l.P.TaraKg == null) l.P.TaraKg = kopija.P.TaraKg;
            if (l.P.BrutoKg == null) l.P.BrutoKg = kopija.P.BrutoKg;
            if (l.P.Kola.Count == 0) l.P.Kola = kopija.P.Kola;
            if (l.P.Nhm4.Length == 0) l.P.Nhm4 = kopija.P.Nhm4;
            if (l.P.BrojVoza.Length == 0) l.P.BrojVoza = kopija.P.BrojVoza;
            // v3.3.2 (B1): brojevi iz r25 i MRN svih primeraka (OCR primerka može da pročita bruto koji drugi nije)
            l.P.R25Brojevi = (l.P.R25Brojevi ?? new List<long>()).Concat(kopija.P.R25Brojevi ?? new List<long>()).Distinct().Take(10).ToList();
            l.P.Mrn = (l.P.Mrn ?? new List<string>()).Concat(kopija.P.Mrn ?? new List<string>()).Distinct().Take(3).ToList();
        }

        /// <summary>
        /// v2.9.1 (4.2): tovarni listovi istog maila sa istom deonicom KP (Stanica1 i Stanica3) su jedan voz; list bez neke od tih stanica
        /// ide u voz sa istom drugom stanicom (ili u jedini voz maila).
        /// </summary>
        internal static List<VozListova> Vozovi(List<ListPosla> listovi, Func<int?, int?> cvor = null)
        {
            var vozovi = new List<VozListova>();
            // v3.0.1 (3.6, Eurolog UID 170: 268F, 269F, 270F, 272F → bila su 3 posla): različit broj voza ili referenca r8 nikad nisu isti voz,
            // ni kada je deonica ista
            // v3.2 (tačka 2): listovi različitog smera (dolazak / odlazak) nikad nisu isti voz u mailu – postaju grupe 1 i 2 posla (korak 2)
            // v3.2 (provera 24.11., tačka 10 – Srem ex256 i 263E): dva CUV-a (prazna kola) sa različitim tovarnim listom (r62 / ključ) nikad nisu ista
            // grupa – jedna grupa praznih kola = jedan tovarni list sa svojim spiskom; to su dva posla
            // v3.3.9 (V1/V15, UID 2205: prazan „1.CIM_291_1.pdf“ Prigrevica → Revere upisan u posao 3488 Vrbas → Sl. Brod): listovi sa različitom Stanicom2
            // (posao = obrt oko Stanice2) nikad nisu isti voz u mailu
            // v3.3.9 (V15, UID 3041: CUV 72 25502 3212 17670-1 – 2 prazna kola Prigrevica → Sl. Brod – i CIM voza 291 Prigrevica → Revere u istom mailu;
            // CUV je BrojKola2 posla voza 291 promenio 28 → 2): prazan i natovaren list sa različitom uputnom (otpravnom za dolazak) nisu isti voz.
            // GG058 / GG059 (oba prazna, uputna Sindos / Thriassio – pravilo #72) ostaju jedan voz.
            // v3.7.0 (A7): voz za više uputnih stanica – najviše MaxStanicaVoza različitih Stanica2
            int? St2V(ListPosla x) => (cvor ?? Cvor)(x.P.V.TryGetValue("Stanica2ID", out var s2) ? s2 as int? : null);
            bool Moze(VozListova v, ListPosla l) => v.Listovi.All(y => IstiVozIliNepoznat(y, l) && (y.P.Smer == 2) == (l.P.Smer == 2) && !RazlicitiCuv(y, l) && !RazlicitaStanica2(y, l, cvor) && !PrazanIPunDrugaRelacija(y, l))
                                                    && v.Listovi.Concat(new[] { l }).Select(St2V).Where(x => x.HasValue).Distinct().Count() <= MaxStanicaVoza;
            foreach (var l in listovi.Where(x => x.Stanica1.HasValue && x.Stanica3.HasValue))
            {
                var v = vozovi.FirstOrDefault(x => x.Listovi[0].Stanica1 == l.Stanica1 && x.Listovi[0].Stanica3 == l.Stanica3 && Moze(x, l));
                if (v == null) vozovi.Add(v = new VozListova());
                v.Listovi.Add(l);
            }
            foreach (var l in listovi.Where(x => !x.Stanica1.HasValue || !x.Stanica3.HasValue))
            {
                var bezDeonice = !l.Stanica1.HasValue && !l.Stanica3.HasValue;
                int? St2(ListPosla x) => x.P.V.TryGetValue("Stanica2ID", out var s2) ? s2 as int? : null;
                var v = vozovi.FirstOrDefault(x => ((l.Stanica1.HasValue && x.Listovi[0].Stanica1 == l.Stanica1) || (l.Stanica3.HasValue && x.Listovi[0].Stanica3 == l.Stanica3)) && Moze(x, l))
                        // v3.2: dolazak/odlazak bez pročitane granice – isti voz istog smera sa istom Stanicom2
                        ?? (St2(l).HasValue ? vozovi.FirstOrDefault(x => Moze(x, l) && St2(x.Listovi[0]) == St2(l)) : null)
                        ?? (vozovi.Count == 1 && bezDeonice && Moze(vozovi[0], l) ? vozovi[0] : null)
                        // v2.9.2: list bez obe tačke deonice (nečitljiv sken – „12 е въглища.pdf“, listovi 6 i 9) ide u voz istog maila sa istom
                        // otpravnom/uputnom, pa sa istom grupom robe (NHM 4)
                        ?? (bezDeonice ? vozovi.FirstOrDefault(x => Moze(x, l) && x.Listovi.Any(y => (l.Otpravna.HasValue && y.Otpravna == l.Otpravna) || (l.Uputna.HasValue && y.Uputna == l.Uputna))) : null)
                        ?? (bezDeonice && l.P.Nhm4.Length > 0 ? vozovi.Where(x => Moze(x, l) && x.Listovi.Any(y => y.P.Nhm4 == l.P.Nhm4)).OrderByDescending(x => x.Listovi.Count).FirstOrDefault() : null);
                if (v == null) vozovi.Add(v = new VozListova());
                v.Listovi.Add(l);
            }
            // v2.9.2 (005NISBAR26): voz čiji listovi nemaju kola, a mase su iste kao mase lista drugog voza istog maila (CUV u prilogu
            // izvoznih dokumenata) – isti voz, ne poseban posao
            foreach (var v in vozovi.ToList())
            {
                if (vozovi.Count < 2 || !v.Listovi.All(l => l.P.Kola.Count == 0 && l.BrojKola == 0)) continue;
                var drugi = vozovi.FirstOrDefault(x => x != v && v.Listovi.All(b => Moze(x, b)) && x.Listovi.Any(a => v.Listovi.Any(b => IsteMase(ZapisTl.Iz(a), ZapisTl.Iz(b)))));
                if (drugi == null) continue;
                drugi.Listovi.AddRange(v.Listovi);
                vozovi.Remove(v);
            }
            return vozovi;
        }

        /// <summary>v3.3.9 (V1/V15, #139): oba lista imaju pročitanu Stanicu2 i ona se razlikuje (Bor 55 = Bor teretna 56) – različit obrt, nikad isti voz.</summary>
        /// <remarks>v3.7.0 (A7 / N56): izuzetak – listovi istog voza za više uputnih stanica u Srbiji (<see cref="IstiVozViseStanica"/>) su jedan posao.</remarks>
        internal static bool RazlicitaStanica2(ListPosla a, ListPosla b, Func<int?, int?> cvor = null)
        {
            int? St2(ListPosla x) => x.P.V.TryGetValue("Stanica2ID", out var s2) ? s2 as int? : null;
            var f = cvor ?? Cvor;
            var sa = f(St2(a)); var sb = f(St2(b));
            return sa.HasValue && sb.HasValue && sa != sb && IstiVozViseStanica(a, b) == null;
        }

        /// <summary>
        /// v3.7.0 (A7): listovi voza imaju više različitih Stanica2 – stanica sa najviše kola (zbir broja kola listova; jednako → više listova, pa manji ID).
        /// razlog = null kada voz ima jednu Stanicu2.
        /// </summary>
        internal static (int? st2, string razlog, string opis) VecinskaStanica2(List<ListPosla> listovi)
        {
            int? St2(ListPosla x) => Cvor(x.P.V.TryGetValue("Stanica2ID", out var s2) ? s2 as int? : null);
            var g = listovi.Where(x => St2(x).HasValue).GroupBy(x => St2(x).Value)
                .Select(x => (st: x.Key, kola: x.Sum(l => Math.Max(l.BrojKola, l.P.Kola.Count)), listova: x.Count()))
                .OrderByDescending(x => x.kola).ThenByDescending(x => x.listova).ThenBy(x => x.st).ToList();
            if (g.Count < 2) return (g.Count == 1 ? g[0].st : (int?)null, null, null);
            var razlog = Enumerable.Range(1, listovi.Count - 1).Select(i => IstiVozViseStanica(listovi[0], listovi[i])).FirstOrDefault(x => x != null) ?? "isti voz";
            return (g[0].st, razlog, string.Join(", ", g.Select(x => "stanica " + x.st + " – " + x.kola + " kola (" + x.listova + " list.)")));
        }

        /// <summary>v3.7.0 (A7): najviše uputnih stanica u Srbiji za jedan voz (odluka korisnika 21.12.: „do 3“).</summary>
        internal const int MaxStanicaVoza = 3;

        /// <summary>
        /// v3.7.0 (A7, odluka korisnika 21.12. 09:07 – N36 5812/6310: „jedinim vozom ulaze vagoni za 3 razlicite stanice … jedan posao, a teretnica treba da kaze koji
        /// vagon ide u koju stanicu“; N56 4466: list 13 sa nesigurnom uputnom „Crvenka“): dva natovarena lista dolaska istog voza sa različitom uputnom (Stanica2) su
        /// jedan voz kada imaju istu ulaznu granicu (Stanica1) i istu otpravnu, isti pošiljalac (ako je pročitan kod oba) i bar jedan znak istog voza: ista oznaka
        /// voza / referenca (koja nije broj ugovora) ili r62 iz istog niza (ista zemlja, preduzeće i stanica, broj otpravljanja ± 100). Vraća razlog ili null.
        /// Prazna kola, odlazak, tranzit i domaći se ne spajaju ovako (pravilo #139 ostaje).
        /// </summary>
        internal static string IstiVozViseStanica(ListPosla a, ListPosla b)
        {
            if (a?.P == null || b?.P == null) return null;
            if (a.P.Prazna || b.P.Prazna || a.P.Smer == 2 || b.P.Smer == 2) return null;
            if ((a.P.VrstaLista ?? "") != "DOLAZAK" || (b.P.VrstaLista ?? "") != "DOLAZAK") return null;
            if (!a.Stanica1.HasValue || a.Stanica1 != b.Stanica1 || !a.Otpravna.HasValue || a.Otpravna != b.Otpravna) return null;
            int? Pos(ListPosla x) => x.P.V.TryGetValue("PosiljalacID1", out var v) ? v as int? : null;
            if (Pos(a).HasValue && Pos(b).HasValue && Pos(a) != Pos(b)) return null;
            if (Pos(a) != Pos(b) && !string.IsNullOrEmpty(a.P.R1Znaci) && !string.IsNullOrEmpty(b.P.R1Znaci) && a.P.R1Znaci != b.P.R1Znaci) return null;
            var va = NormOznaka(a.P.BrojVoza); var vb = NormOznaka(b.P.BrojVoza);
            if (va.Length >= 2 && va == vb) return "isti voz " + a.P.BrojVoza;
            string Ref(ListPosla x) => x.P.V.TryGetValue("Referenca", out var v) ? (v as string ?? "").Trim() : "";
            var ra = Ref(a); var rb = Ref(b);
            if (ra.Length >= 4 && NormOznaka(ra) == NormOznaka(rb) && Regex.IsMatch(ra, @"\d{3}") && !Regex.IsMatch(ra, @"(?i)\bKP\s*\d{1,4}\s*/\s*\d{2}\b")) return "ista referenca " + ra;
            var ma = Regex.Match(a.P.KljucPosiljke ?? "", @"^r62:(\d+)-(\d+)-(\d+)-(\d+)$"); var mb = Regex.Match(b.P.KljucPosiljke ?? "", @"^r62:(\d+)-(\d+)-(\d+)-(\d+)$");
            if (ma.Success && mb.Success && ma.Groups[1].Value == mb.Groups[1].Value && ma.Groups[2].Value == mb.Groups[2].Value && ma.Groups[3].Value == mb.Groups[3].Value
                && long.TryParse(ma.Groups[4].Value, out var na) && long.TryParse(mb.Groups[4].Value, out var nb) && na != nb && Math.Abs(na - nb) <= 100)
                return "r62 iz istog niza (" + ma.Groups[2].Value + "-" + ma.Groups[3].Value + ")";
            return null;
        }

        /// <summary>
        /// v3.3.9 (#139, V1/V15): jaka veza po ključu je samo isti pun r62 („r62:“). Ključ „ref:“ (r8 + relacija, i kada je referenca broj voza), „sadrzaj:“,
        /// „list:“ i „r62x:“ su slaba veza – prolaze proveru drugih stanica i drugog obrta kao veza po dosijeu ili znacima.
        /// </summary>
        internal static bool JakaVeza(string veza) => (veza ?? "").StartsWith("ključ r62:", StringComparison.Ordinal);

        /// <summary>
        /// v3.3.9 (#140, V7, UID 2998: isti CUV 83 007047 3832 011469 u tri fajla, ključevi „sadrzaj:“ bez r62, masa i brojeva kola → 28 + 28 + 28 = 84 kola):
        /// dve kopije istog lista bez pouzdane r62 i bez brojeva kola – isti obrazac, ista roba, isti broj kola (više kola), isti pošiljalac i primalac,
        /// ista vrsta lista, mase iste ili nepročitane, reference iste ili jedna nije upisana, datumi isti ili nepoznati.
        /// </summary>
        internal static bool IstaKopijaBezKola(ZapisTl a, ZapisTl b)
        {
            if (a == null || b == null) return false;
            if ((a.Kljuc ?? "").StartsWith("r62:", StringComparison.Ordinal) && (b.Kljuc ?? "").StartsWith("r62:", StringComparison.Ordinal)) return false;
            if (a.BrojKola <= 1 || a.BrojKola != b.BrojKola || a.Grupa.Length == 0 || a.Grupa != b.Grupa || a.GrupaPosla != b.GrupaPosla) return false;
            if (!string.Equals(a.Obrazac ?? "", b.Obrazac ?? "", StringComparison.OrdinalIgnoreCase) || (a.VrstaLista ?? "") != (b.VrstaLista ?? "")) return false;
            if (a.Kola.Count > 0 && b.Kola.Count > 0 && a.Kola.Intersect(b.Kola).Count() < 0.8 * Math.Min(a.Kola.Count, b.Kola.Count)) return false;
            var stranke = (a.Posiljalac.HasValue && a.Posiljalac == b.Posiljalac && a.Primalac.HasValue && a.Primalac == b.Primalac)
                          || (!string.IsNullOrEmpty(a.R1Znaci) && a.R1Znaci == b.R1Znaci && !string.IsNullOrEmpty(a.R4Znaci) && a.R4Znaci == b.R4Znaci);
            if (!stranke) return false;
            if (!string.IsNullOrEmpty(a.Ref) && !string.IsNullOrEmpty(b.Ref) && a.Ref != b.Ref) return false;
            if ((a.Datum ?? "").Length > 0 && (b.Datum ?? "").Length > 0 && a.Datum != b.Datum) return false;
            foreach (var (x, y) in new[] { (a.Neto, b.Neto), (a.Tara, b.Tara), (a.Bruto, b.Bruto) })
                if (x > 0 && y > 0 && !IstaMasa(x.Value, y.Value, 0.001)) return false;
            return true;
        }

        /// <summary>
        /// v3.3.9 (V1/F6, voz 291: UID 3002 sken sa r8 „7“ i UID 3027/3028 sa r8 „291F“ – isti list, neto 1.660,803 / tara 570,280 / bruto 2.231,083 t, a dva posla):
        /// isti natovaren list bez pouzdane r62 – isti obrazac, vrsta i grupa, sve tri mase pročitane i iste (± 0,05 %, neto ≥ 10 t), datum isti ili nepoznat,
        /// kola (ako ih oba imaju) ≥ 80 % ista. Reference se ne porede (pogrešno pročitana r8 sa skena). Prazna kola se ne porede ovako (isti prazni sastav ide u više obrta).
        /// </summary>
        /// <summary>v3.3.13 (B3, UID 3617: r25 3.697,680 = 2 × 1.848,840): isti list u istom mailu – i dve kopije bez pročitanih kola (0 kola) sa istim masama.</summary>
        /// <summary>
        /// v3.3.13 (C1, odluka 14.12. O1 = A, R-L413): <paramref name="stari"/> je nacrt bez r62, <paramref name="novi"/> konačni CUV/CIM sa r62 – isti obrazac,
        /// ista vrsta (prazna/puna), ista vrsta lista i grupa posla, ista roba (ili nepročitana). Broj kola se ne poredi (21 → 12). Dan proverava pozivalac.
        /// </summary>
        internal static bool NacrtIKonacni(ZapisTl stari, ZapisTl novi)
        {
            if (stari == null || novi == null) return false;
            if ((stari.Kljuc ?? "").StartsWith("r62:", StringComparison.Ordinal) || !(novi.Kljuc ?? "").StartsWith("r62:", StringComparison.Ordinal)) return false;
            var o = (novi.Obrazac ?? "").ToUpperInvariant();
            if (!(o == "CUV" || o == "CIM") || !string.Equals(stari.Obrazac ?? "", novi.Obrazac ?? "", StringComparison.OrdinalIgnoreCase)) return false;
            if (stari.Prazna != novi.Prazna || stari.GrupaPosla != novi.GrupaPosla || (stari.VrstaLista ?? "") != (novi.VrstaLista ?? "")) return false;
            if (stari.Grupa.Length > 0 && novi.Grupa.Length > 0 && stari.Grupa != novi.Grupa) return false;
            // ista kola u oba (kada su oba pročitana) – pretežno druga kola su drugi list
            if (stari.Kola.Count > 0 && novi.Kola.Count > 0 && stari.Kola.Intersect(novi.Kola).Count() < 0.5 * Math.Min(stari.Kola.Count, novi.Kola.Count)) return false;
            return true;
        }

        internal static bool IstiUIstomMailu(ZapisTl a, ZapisTl b) => (a.BrojKola > 1 || b.BrojKola > 1) && IstiZapis(a, b) || IstiListPoMasama(a, b);

        internal static bool IstiListPoMasama(ZapisTl a, ZapisTl b)
        {
            if (a == null || b == null || a.Prazna || b.Prazna) return false;
            if ((a.Kljuc ?? "").StartsWith("r62:", StringComparison.Ordinal) && (b.Kljuc ?? "").StartsWith("r62:", StringComparison.Ordinal)) return false;
            if (a.Grupa.Length == 0 || a.Grupa != b.Grupa || a.GrupaPosla != b.GrupaPosla) return false;
            if (!string.Equals(a.Obrazac ?? "", b.Obrazac ?? "", StringComparison.OrdinalIgnoreCase) || (a.VrstaLista ?? "") != (b.VrstaLista ?? "")) return false;
            if (!(a.Neto >= 10 && b.Neto >= 10 && a.Tara > 0 && b.Tara > 0 && a.Bruto > 0 && b.Bruto > 0)) return false;
            if (!IstaMasa(a.Neto.Value, b.Neto.Value, 0.0005) || !IstaMasa(a.Tara.Value, b.Tara.Value, 0.0005) || !IstaMasa(a.Bruto.Value, b.Bruto.Value, 0.0005)) return false;
            if ((a.Datum ?? "").Length > 0 && (b.Datum ?? "").Length > 0 && a.Datum != b.Datum) return false;
            if (a.BrojKola > 1 && b.BrojKola > 1 && a.BrojKola != b.BrojKola) return false;
            if (a.Kola.Count > 0 && b.Kola.Count > 0 && a.Kola.Intersect(b.Kola).Count() < 0.8 * Math.Min(a.Kola.Count, b.Kola.Count)) return false;
            return true;
        }

        /// <summary>v3.3.9 (V15): jedan list prazan, drugi natovaren, a druga strana relacije (uputna odlaska / otpravna dolaska) poznata i različita.</summary>
        internal static bool PrazanIPunDrugaRelacija(ListPosla a, ListPosla b)
        {
            if (a.P.Prazna == b.P.Prazna) return false;
            var odlazak = a.P.Smer == 2 || b.P.Smer == 2;
            var da = odlazak ? a.Uputna : a.Otpravna; var db = odlazak ? b.Uputna : b.Otpravna;
            return da.HasValue && db.HasValue && da != db;
        }

        /// <summary>v3.2 (tačka 10): oba lista su CUV / prazna kola, a tovarni listovi su različiti (različit ključ pošiljke – r62 ili „ref:“).</summary>
        internal static bool RazlicitiCuv(ListPosla a, ListPosla b)
        {
            bool Cuv(ListPosla x) => x.P.Prazna || string.Equals(x.P.Obrazac, "CUV", StringComparison.OrdinalIgnoreCase);
            var ka = a.P.KljucPosiljke ?? ""; var kb = b.P.KljucPosiljke ?? "";
            // v3.3.9 (#141, V5: GG058 / GG059 – dva CUV-a praznih cisterni, oba sa spiskom voza 46960): isti broj voza je jedan voz
            var va = NormOznaka(a.P.BrojVoza); var vb = NormOznaka(b.P.BrojVoza);
            if (va.Length >= 3 && va == vb && Regex.IsMatch(va, @"\d{3}")) return false;
            return Cuv(a) && Cuv(b) && ka.Length > 0 && kb.Length > 0 && ka != kb;
        }

        /// <summary>
        /// v3.3.9 (#141, V5, UID 2853 / 10.12. „Aviso za Hellas Shuttle GG0058+GG059“): CIM bez broja voza dobija broj voza sa spiska istog maila
        /// (i iz dosijea) čija su kola ista (≥ 80 %). Kola lista su iz r18/r21, a bez njih sa spiska u istom fajlu (CIT 23 na str. 2). Samo kada je
        /// taj broj voza jedinstven.
        /// </summary>
        internal static void BrojVozaSaSpiska(List<ListPosla> listovi, List<(string fajl, List<string> kola, string voz)> spiskovi)
        {
            string Ime(string f) => System.IO.Path.GetFileName(f ?? "");
            HashSet<string> Norm(IEnumerable<string> k) => new HashSet<string>(k.Select(x => Regex.Replace(x ?? "", @"\D", "")).Where(x => x.Length == 12));
            foreach (var l in listovi.Where(x => NormOznaka(x.P.BrojVoza).Length == 0))
            {
                var kola = Norm(l.P.Kola);
                if (kola.Count == 0 && Ime(l.Fajl).Length > 0)
                    foreach (var s in spiskovi.Where(s => string.Equals(Ime(s.fajl), Ime(l.Fajl), StringComparison.OrdinalIgnoreCase))) kola.UnionWith(Norm(s.kola));
                if (kola.Count < 2) continue;
                var vozovi = spiskovi.Where(s => Regex.IsMatch(NormOznaka(s.voz), @"\d{3}"))
                    .Where(s => { var k = Norm(s.kola); return k.Count > 0 && k.Intersect(kola).Count() >= 0.8 * Math.Min(k.Count, kola.Count); })
                    .Select(s => NormOznaka(s.voz)).Distinct().ToList();
                if (vozovi.Count == 1) l.P.BrojVoza = vozovi[0];
            }
        }

        /// <summary>
        /// v3.0.1 (3.6): dva lista mogu biti isti voz samo kada se broj voza i referenca (r8) ne razlikuju – jednaki su ili jedan nije upisan.
        /// </summary>
        internal static bool IstiVozIliNepoznat(ListPosla a, ListPosla b)
        {
            string Ref(ListPosla x) => NormOznaka(x.P.V.TryGetValue("Referenca", out var v) ? v as string : null);
            var va = NormOznaka(a.P.BrojVoza); var vb = NormOznaka(b.P.BrojVoza);
            if (va.Length > 0 && vb.Length > 0 && va != vb && !KompatibilneReference(va, vb)) return false;
            // v3.3.9 (#141, V5: GG058 / GG059 voz 46960 – dva CIM-a sa referencama „GG 058/26“ i „GG 059/26“): isti broj voza je isti voz i kada se
            // reference (oznake grupe kola) razlikuju – jedan voz = jedan posao
            if (va.Length >= 3 && va == vb && Regex.IsMatch(va, @"\d{3}")) return true;
            var ra = Ref(a); var rb = Ref(b);
            if (ra.Length > 0 && rb.Length > 0 && !KompatibilneReference(ra, rb)) return false;
            return true;
        }

        /// <summary>
        /// v3.3.2 (B2, „Acte tren S2078.pdf“: r8 „AG-0069 - CDEE S 2078“ i OCR „82078“): reference istog voza – iste, jedna sadrži drugu, ili se završni broj
        /// jedne završava završnim brojem druge (OCR „S“ → „8“). „268F“ / „269F“ nisu kompatibilne.
        /// </summary>
        internal static bool KompatibilneReference(string ra, string rb)
        {
            if (ra == rb || ra.Contains(rb) || rb.Contains(ra)) return true;
            string Kraj(string x) { var m = Regex.Match(x ?? "", @"(\d+)\D*$"); return m.Success ? m.Groups[1].Value : ""; }
            var ka = Kraj(ra); var kb = Kraj(rb);
            if (ka.Length < 3 || kb.Length < 3) return false;
            var sufA = Regex.Match(ra, @"\d+(\D*)$").Groups[1].Value; var sufB = Regex.Match(rb, @"\d+(\D*)$").Groups[1].Value;
            return sufA == sufB && ka != kb && (ka.EndsWith(kb, StringComparison.Ordinal) || kb.EndsWith(ka, StringComparison.Ordinal)) && Math.Abs(ka.Length - kb.Length) == 1;
        }

        /// <summary>
        /// v3.0.2 (5.1): udeo istih kola dva spiska (prema manjem): isti broj, ili OCR varijanta – broj koji ne prolazi kontrolnu cifru UIC
        /// je isti kao najbliži broj drugog spiska kada se razlikuju najviše 2 znaka.
        /// </summary>
        /// <summary>
        /// v3.2.4 (D, odluka 25.11.): kola odlučuju kada su poznata za obe grupe – „isti“ (≥ 80 % istih kola, isti posao), „deljenje“ (20–80 %,
        /// ne spaja se, INTERNO), „razliciti“ (&lt; 20 %, različiti poslovi i kada drugi znaci ukazuju na isti posao – INTERNO „znaci u sukobu“);
        /// „nepoznato“ – kola jedne grupe nisu poznata, odlučuju ostali znaci (oznaka voza, ponuda, ID, prepiska).
        /// </summary>
        internal static string OdlukaPoKolima(int kola0, int kolaK, double udeo) =>
            kola0 == 0 || kolaK == 0 ? "nepoznato" : udeo >= 0.8 ? "isti" : udeo >= 0.2 ? "deljenje" : "razliciti";

        internal static double UdeoIstihKola(List<string> a, List<string> b)
        {
            var x = a.Select(BrojKolaUic.Cifre).Where(k => k.Length > 0).Distinct().ToList();
            var y = b.Select(BrojKolaUic.Cifre).Where(k => k.Length > 0).Distinct().ToList();
            if (x.Count == 0 || y.Count == 0) return 0;
            var (manji, veci) = x.Count <= y.Count ? (x, y) : (y, x);
            var skup = new HashSet<string>(veci);
            int isti = 0;
            foreach (var k in manji)
            {
                if (skup.Contains(k)) { isti++; continue; }
                var nijeIspravan = !BrojKolaUic.KontrolnaIspravna(k);
                if (veci.Any(v => v.Length == k.Length && (nijeIspravan || !BrojKolaUic.KontrolnaIspravna(v)) && Saobracaj.Common.Text.TekstUtil.Rastojanje(k, v) <= 2)) isti++;
            }
            return (double)isti / manji.Count;
        }

        /// <summary>Bar dve iste mase (± 0,5 %), nijedna različita.</summary>
        private static bool IsteMase(ZapisTl a, ZapisTl b)
        {
            int iste = 0, razlicite = 0;
            foreach (var (x, y) in new[] { (a.Neto, b.Neto), (a.Tara, b.Tara), (a.Bruto, b.Bruto) })
                if (x > 0 && y > 0) { if (Math.Abs(x.Value - y.Value) <= 0.005 * Math.Max(x.Value, y.Value)) iste++; else razlicite++; }
            return iste >= 2 && razlicite == 0;
        }

        // ------------------------------------------------------------------------------------------- posao voza

        /// <summary>Posao kome pripada tovarni list sa ključem: ključ posla, dokument sa tim ključem, ili zapis TL u poslu.</summary>
        /// <summary>v3.3.8 (R-L363): ključ posla sastavljen od reference i relacije („ref:…“) nije ključ istog lista kada referenca nije broj voza
        /// (KP 42/26 = broj ugovora, zajednički za sve vozove relacije). Referenca koja je broj voza (284F) ostaje jaka veza (3.3.6 K8).</summary>
        internal static bool VezaPoReferenci(string kljuc)
        {
            if (kljuc == null || !kljuc.StartsWith("ref:", StringComparison.Ordinal)) return false;
            var kraj = kljuc.IndexOf('|');
            var referenca = kraj > 4 ? kljuc.Substring(4, kraj - 4) : kljuc.Substring(4);
            return ExcelCitac.BrojVozaIzReference(referenca).Length == 0;
        }

        private int? PosaoPoKljucu(string kljuc)
        {
            if (string.IsNullOrEmpty(kljuc)) return null;
            var k = PodaciPosla.Skrati(kljuc, 200);
            var o = Skalar("SELECT ID FROM planiranje.tmpJobs WHERE KljucPosiljke = @k" + Iz() + Aktivan(), "@k", k)
                    ?? Skalar("SELECT TOP 1 JobID FROM planiranje.tmpJobsPolje WHERE TeretnicaID IS NULL AND Kolona = @c" + Iz() + " ORDER BY ID DESC", "@c", KolonaTl(kljuc))
                    ?? Skalar("SELECT TOP 1 JobID FROM planiranje.tmpDokument WHERE KljucPosiljke = @k AND JobID IS NOT NULL" + Iz() + " ORDER BY ID DESC", "@k", k);
            if (o == null) return null;
            // v3.8.4 (C3): zapis lista ili dokument pripojenog posla vodi do glavnog posla
            var koren = KorenPosla(Convert.ToInt32(o));
            // v3.8.4 (K2): otkazan posao se više ne menja – nov list istog ključa otvara nov posao
            return koren <= 0 || Otkazan(koren) ? (int?)null : koren;
        }

        /// <summary>
        /// v3.3.5 (C1, B11): list je drugi obrt u odnosu na posao – grupa istog smera ima zapise TL sa datumom, i svi su udaljeni više od 4 dana od datuma lista
        /// (šatl vozi isti broj voza svake nedelje). Vraća opis ili null.
        /// </summary>
        /// <summary>v3.3.13 (B4): zapis lista bez brojeva kola i bez ijedne mase (radna verzija) – ne određuje obrt.</summary>
        internal static bool NacrtBezSadrzaja(ZapisTl z) => z != null && z.Kola.Count == 0 && !(z.Neto > 0) && !(z.Tara > 0) && !(z.Bruto > 0);

        /// <summary>
        /// v3.8.5 (B6): r62 lista prema r62 zapisa posla – true = ista cela, false = obe cele i različite, null = nije poznato (bar jedna nije cela). Ceo ključ „r62:72-165167-3212-181900“;
        /// kada je r62 lista nesigurna (ključ po referenci), dovoljan je isti broj otpravljanja (≥ 5 cifara) uz već nađenu vezu. Čista funkcija.
        /// </summary>
        internal static bool? IstaR62Zapisa(string kljucZapisa, string kljucLista, string brojOtpravljanja)
        {
            string R(string k) => (k ?? "").StartsWith("r62:", StringComparison.Ordinal) ? Regex.Match(k.Substring(4), @"^\d+(?:-\d+){3}").Value : "";
            var z = R(kljucZapisa); if (z.Length == 0) return null;
            var n = R(kljucLista); if (n.Length > 0) return n == z;
            var b = Regex.Replace(brojOtpravljanja ?? "", @"\D", "");
            return b.Length >= 5 && z.EndsWith("-" + b, StringComparison.Ordinal) ? true : (bool?)null;
        }

        /// <summary>
        /// v3.8.5 (B6): list bez datuma ostaje u postojećem poslu – osim kada sadržaj pokazuje drugi obrt: druge mase, druga grupa je već između (dolazak posle odlaska) ili
        /// je grupa starija od 14 dana. Datum maila sam nije dokaz. Čista funkcija.
        /// </summary>
        internal static bool ListBezDatumaIstiObrt(IList<ZapisTl> zapisi, ZapisTl nov, DateTime? datumGrupe, DateTime? datumDruge, DateTime primljeno, int smer)
        {
            if (!datumGrupe.HasValue || (primljeno.Date - datumGrupe.Value.Date).TotalDays > 14) return false;
            if (smer == 1 && datumDruge.HasValue && datumDruge.Value.Date < primljeno.Date) return false;
            // druga kola = drugi voz, i kada mase nisu poznate ili su iste
            var kolaPosla = new HashSet<string>(zapisi.SelectMany(z => z.Kola).Select(BrojKolaUic.Cifre)); var kolaLista = nov.Kola.Select(BrojKolaUic.Cifre).Distinct().ToList();
            if (kolaPosla.Count >= 2 && kolaLista.Count >= 2 && kolaLista.Count(kolaPosla.Contains) < 0.8 * Math.Min(kolaLista.Count, kolaPosla.Count)) return false;
            double? M(ZapisTl z) => z.Bruto > 0 ? z.Bruto : z.Neto > 0 ? z.Neto : z.Tara > 0 ? z.Tara : null;
            bool Ista(double? a, double? b) => !(a > 0) || !(b > 0) || Math.Abs(a.Value - b.Value) <= 0.001 * Math.Max(a.Value, b.Value);
            var poznati = zapisi.Where(z => M(z) > 0).ToList();
            // natovaren list druge mase je drugi list istog broja voza (šatl); prazna kola i list bez masa ne govore ništa
            return poznati.Count == 0 || !(M(nov) > 0) || poznati.Any(z => Ista(z.Bruto, nov.Bruto) && Ista(z.Neto, nov.Neto) && Ista(z.Tara, nov.Tara));
        }

        private string DrugiObrt(int jobId, ListPosla l, int smer, DateTime primljeno)
        {
            if (l?.P == null) return null;
            var datumi = new List<DateTime>();
            var zapisi = ZapisiTl(jobId).Values.Where(z => (z.Smer == 2 ? 2 : 1) == smer).ToList();
            // v3.8.5 (B6, 8752/10964): ista cela r62 = isti list, bez obzira na datum maila; bez datuma na listu važi postojeći posao
            if (zapisi.Any(z => IstaR62Zapisa(z.Kljuc, l.P.KljucPosiljke, l.P.BrojOtpravljanja) == true)) return null;
            if (!l.P.Datum.HasValue && zapisi.Any(z => !NacrtBezSadrzaja(z)) && !zapisi.Any(z => IstaR62Zapisa(z.Kljuc, l.P.KljucPosiljke, l.P.BrojOtpravljanja) == false)
                && ListBezDatumaIstiObrt(zapisi, ZapisTl.Iz(l), DatumGrupePosla(jobId, smer), DatumGrupePosla(jobId, 3 - smer), primljeno, smer)
                && KolaUMedjuvremenu(jobId, KolaGrupePosla(jobId, smer), DatumGrupePosla(jobId, smer), primljeno) == null) return null;
            foreach (var z in zapisi)
            {
                // v3.3.13 (B4, voz 287: radna verzija CIM-a 4.12. bez kola i masa u poslu 3489, konačni list 14.12.): nacrt bez kola i masa nije dokaz obrta
                if (NacrtBezSadrzaja(z)) continue;
                if (DateTime.TryParseExact(z.Datum ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) { datumi.Add(d); continue; }
                // list bez datuma (radna verzija bez r29/r16) – datum prijema maila sa tim listom
                if (!string.IsNullOrEmpty(z.Kljuc) && Skalar("SELECT MAX(Primljeno) FROM planiranje.tmpDokument WHERE JobID = @j AND KljucPosiljke = @k" + Iz(), "@j", jobId, "@k", PodaciPosla.Skrati(z.Kljuc, 200)) is DateTime dp) datumi.Add(dp);
            }
            if (datumi.Count == 0) return null;
            var dl = (l.P.Datum ?? primljeno).Date;
            var najblizi = datumi.Min(d => Math.Abs((d.Date - dl).TotalDays));
            if (najblizi <= ObrtIstiDana) return null;
            var opis = "list od " + dl.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) + ", grupa " + smer + " posla ima listove od " + string.Join(", ", datumi.Select(d => d.ToString("dd.MM.", CultureInfo.InvariantCulture)).Distinct());
            // v3.3.6 (E7, pitanje P20 kolegama): između 3 i 4 dana nije sigurno – ne spaja se, INTERNO
            return najblizi <= ObrtDrugiDana ? opis + " – razmak " + najblizi.ToString("0", CultureInfo.InvariantCulture) + " dana (između " + ObrtIstiDana + " i " + ObrtDrugiDana + " – nesigurno, čeka odgovor P20; ne spaja se)" : opis;
        }

        /// <summary>v3.3.6 (E7): vremenski prozori obrta šatla na jednom mestu – do <see cref="ObrtIstiDana"/> dana isti obrt, preko <see cref="ObrtDrugiDana"/> drugi obrt,
        /// između njih nesigurno (ne spaja se, INTERNO). Uveo Code u 3.3.5 – nije odluka korisnika (pitanje P20).</summary>
        internal static int ObrtIstiDana = 3, ObrtDrugiDana = 4;

        /// <summary>
        /// v3.3.11 (X1, #152): dodatak ključa („|m:&lt;bruto kg&gt;“) za list koji ima isti ključ zapisa kao list već upisan u ovom mailu, a bar jednu masu različitu
        /// (± 0,1 %) – drugi list istog voza. Iste mase ili bez masa → null (isti list / kopija).
        /// </summary>
        internal static string DodatakKljucaDrugogLista(ZapisTl postojeci, ZapisTl novi)
        {
            if (postojeci == null || novi == null) return null;
            // code-review 3.3.11: kopija istog lista sa pogrešno pročitanom masom (OCR) nije drugi list – oba zapisa moraju imati sve tri mase usklađene
            // (bruto = neto + tara ± 0,1 %) i bar dve mase različite; inače isti zapis (mase se ne sabiraju), kao do sada
            bool Uskladjen(ZapisTl z) => z.Neto > 0 && z.Tara > 0 && z.Bruto > 0 && Math.Abs(z.Neto.Value + z.Tara.Value - z.Bruto.Value) <= 0.001 * z.Bruto.Value;
            if (!Uskladjen(postojeci) || !Uskladjen(novi)) return null;
            var razlicite = new[] { (postojeci.Neto, novi.Neto), (postojeci.Tara, novi.Tara), (postojeci.Bruto, novi.Bruto) }
                .Count(x => Math.Abs(x.Item1.Value - x.Item2.Value) > 0.001 * Math.Max(x.Item1.Value, x.Item2.Value));
            if (razlicite < 2) return null;
            var m = novi.Bruto > 0 ? novi.Bruto : novi.Neto > 0 ? novi.Neto : novi.Tara;
            return "|m:" + ((long)Math.Round(m ?? 0)).ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// v3.3.13 (B1): spisak prelazi tovarne listove grupe kada ima bar 25 % i bar 3 kola više od zbira listova (33 → 64; 33 → 34 je samo napomena).
        /// Bez poznatog broja kola iz listova nema poređenja.
        /// </summary>
        internal static bool SpisakPrelaziTovarniList(int kolaSpisak, int kolaListova) =>
            kolaListova > 0 && kolaSpisak >= kolaListova + 3 && kolaSpisak > 1.25 * kolaListova;

        /// <summary>
        /// v3.8.3 (R-L696, UID 2978: listovi GG058 „Total 15 Tara …“ i GG059 bez broja kola, spiskovi 15 + 15): grupa ima bar dva lista, bar jednom broj kola nije
        /// pročitan (zbir kola je nepotpun), a tara spiska = zbir tara svih listova (± 1 %) – spisak pokriva sve listove i ne prelazi ih. Čista funkcija.
        /// </summary>
        internal static bool TaraPotvrdjujeSpisak(double taraSpiskaKg, IList<(int kola, double? taraKg)> listovi) =>
            listovi != null && listovi.Count > 1 && listovi.Any(z => z.kola <= 0) && listovi.All(z => z.taraKg > 1000) && taraSpiskaKg > 0
            && Math.Abs(taraSpiskaKg - listovi.Sum(z => z.taraKg.Value)) <= 0.01 * taraSpiskaKg;

        /// <summary>
        /// v3.3.11 (X1, #152) / v3.3.14 (C1, R-L440 – Euro Gas UID 3603: CIM po grupi kola, r18 samo prvo kolo, r21/r25 grupa od 2/7/2/5/8 kola): broj kola
        /// tovarnih listova grupe. List čija su sva kola pročitana broji se po različitim kolima (kopije istog lista se ne sabiraju); list sa manje pročitanih
        /// kola od svog broja kola (r18 samo prvo kolo) broji se po broju kola lista – ranije je takav list brojao jedno kolo, pa je spisak „prelazio“ listove.
        /// Vraća (ukupno, po listu).
        /// </summary>
        internal static (int ukupno, List<int> poListu) KolaListovaGrupe(IList<ZapisTl> tlGrupe, int kolaCim)
        {
            var sve = tlGrupe ?? new List<ZapisTl>();
            if (sve.Count == 0) return (kolaCim, new List<int> { kolaCim });
            // code-review 3.3.14 (R-L493): kopija lista čija su pročitana kola podskup kola drugog lista (ili isti skup, raniji list) se ne broji posebno
            var skupovi = sve.Select(z => new HashSet<string>(z.Kola.Select(BrojKolaUic.Cifre).Where(x => x.Length > 0))).ToList();
            var lista = sve.Where((z, i) => !(skupovi[i].Count > 0 && Enumerable.Range(0, sve.Count).Any(j => j != i && skupovi[j].Count > 0
                && skupovi[i].IsSubsetOf(skupovi[j]) && (skupovi[j].Count > skupovi[i].Count || j < i)))).ToList();
            var kolaTl = new HashSet<string>(lista.SelectMany(z => z.Kola).Select(BrojKolaUic.Cifre).Where(x => x.Length > 0));
            var svaKola = lista.All(z => z.Kola.Count > 0 && z.Kola.Count >= z.BrojKola);
            List<int> poListu;
            if (svaKola && kolaTl.Count < lista.Sum(z => z.Kola.Count)) poListu = new List<int> { kolaTl.Count };
            else poListu = lista.Select(z => Math.Max(z.Kola.Count, z.BrojKola)).ToList();
            var ukupno = svaKola ? kolaTl.Count : poListu.Sum();
            if (poListu.Sum() < kolaCim) poListu = new List<int> { kolaCim };
            return (Math.Max(kolaCim, ukupno), poListu);
        }

        /// <summary>v3.3.11 (X1, #152): napomena o broju kola – zbir kola svih listova istog voza (grupe) prema spisku; null kada se slažu ili nije poznato.</summary>
        internal static string NapomenaBrojaKola(IEnumerable<int> poListu, int kolaSpisak)
        {
            var l = (poListu ?? Enumerable.Empty<int>()).Where(x => x > 0).ToList();
            if (l.Count == 0 || kolaSpisak <= 0 || l.Sum() == kolaSpisak) return null;
            return l.Count > 1
                ? "Broj kola u tovarnim listovima voza (zbir " + l.Count + " lista: " + string.Join(" + ", l) + " = " + l.Sum() + ") ne odgovara spisku kola (" + kolaSpisak + ")"
                : "Broj kola u tovarnom listu (" + l[0] + ") ne odgovara spisku kola (" + kolaSpisak + ")";
        }

        /// <summary>Zapisi TL posla.</summary>
        private Dictionary<string, ZapisTl> ZapisiTl(int jobId)
        {
            var d = new Dictionary<string, ZapisTl>(StringComparer.Ordinal);
            using (var cmd = Komanda("SELECT Kolona, TekstIzDokumenta, DokumentID FROM planiranje.tmpJobsPolje WHERE JobID = @j AND TeretnicaID IS NULL AND Kolona LIKE 'TL:%'", "@j", jobId))
            using (var r = cmd.ExecuteReader())
                while (r.Read())
                    try { var z = JsonConvert.DeserializeObject<ZapisTl>(r.IsDBNull(1) ? "" : r.GetString(1)); if (z != null) { z.DokId = r.IsDBNull(2) ? (int?)null : Convert.ToInt32(r.GetValue(2)); d[r.GetString(0)] = z; } } catch { }
            return d;
        }

        /// <summary>
        /// v3.0 (0a.3): NHM za kola spiska (kada ga spisak nema) samo iz grupe posla čija su to kola – nikad iz druge grupe (ID 1654: IBC
        /// spisak je dobio NHM uglja iz grupe 1). Posao bez zapisa TL: NHM posla (kao ranije). Kola se ne poklapaju ni sa jednom grupom
        /// (a grupe imaju brojeve kola) → prazno (NULL).
        /// </summary>
        internal string NhmZaKola(int jobId, IEnumerable<string> kolaSpiska)
        {
            var gr = Grupe(ZapisiTl(jobId).Values);
            if (gr.All(g => g.Count == 0)) return NhmPosla(jobId);
            return NhmGrupeZaKola(gr, kolaSpiska, id => sif.Nhm.FirstOrDefault(z => z.Id == id)?.Kod8);
        }

        /// <summary>
        /// v3.8.4 (C9, N109, UID 5187: kola 10–14 iz otpravljanja 186701, NHM 2711, dobila NHM 2901 prvog lista): NHM po kolima iz lista na kome su ta kola, kada
        /// listovi iste grupe imaju različitu robu; kola na više listova ili list bez NHM-a – ostaje NHM grupe. Čista funkcija.
        /// </summary>
        internal static Dictionary<string, string> NhmPoKolima(List<List<ZapisTl>> gr, IEnumerable<string> kolaSpiska, Func<int, string> kod8)
        {
            var rez = new Dictionary<string, string>();
            var kola = new HashSet<string>((kolaSpiska ?? Enumerable.Empty<string>()).Select(BrojKolaUic.Cifre).Where(x => x.Length == 12));
            var g = gr.OrderByDescending(x => x.SelectMany(z => z.Kola).Select(BrojKolaUic.Cifre).Distinct().Count(kola.Contains)).FirstOrDefault();
            if (g == null || kola.Count == 0) return rez;
            string Nhm(ZapisTl z) => Poklapanje.Nhm4(z.NhmId.HasValue && kod8(z.NhmId.Value) is string k && k.Length > 0 ? k : z.Nhm4 ?? "");
            var puni = g.Where(z => !z.Prazna && Nhm(z).Length == 4).ToList();
            if (puni.Select(Nhm).Distinct().Count() < 2) return rez;
            foreach (var b in kola)
            {
                var n = puni.Where(z => z.Kola.Any(x => BrojKolaUic.Cifre(x) == b)).Select(Nhm).Distinct().ToList();
                if (n.Count == 1) rez[b] = n[0];
            }
            return rez;
        }

        private Dictionary<string, string> NhmPoKolima(int jobId, IEnumerable<string> kola) => NhmPoKolima(Grupe(ZapisiTl(jobId).Values), kola, id => sif.Nhm.FirstOrDefault(z => z.Id == id)?.Kod8);

        internal static string NhmGrupeZaKola(List<List<ZapisTl>> gr, IEnumerable<string> kolaSpiska, Func<int, string> kod8)
        {
            string NhmGrupe(List<ZapisTl> g)
            {
                if (g.All(z => z.Prazna)) return "992200";
                g = g.Where(z => !z.Prazna).ToList();
                var ids = g.Select(z => z.NhmId).Where(x => x.HasValue).Distinct().ToList();
                if (ids.Count == 1 && kod8(ids[0].Value) is string k && k.Length > 0) return k;
                return g.Select(z => z.Nhm4).FirstOrDefault(x => !string.IsNullOrEmpty(x)) ?? "";
            }
            gr = gr.Where(g => g.Count > 0).ToList();
            if (gr.Count == 0) return "";
            var kola = new HashSet<string>((kolaSpiska ?? Enumerable.Empty<string>()).Select(BrojKolaUic.Cifre).Where(x => x.Length > 0));
            var preklop = gr.Select(g => (g, n: g.SelectMany(z => z.Kola).Select(BrojKolaUic.Cifre).Distinct().Count(kola.Contains))).OrderByDescending(x => x.n).First();
            // v3.2: mešovita roba istog voza je jedna grupa (ugalj + IBC, ID 1654) – NHM iz listova čija su to kola, ne iz cele grupe
            if (preklop.n > 0)
            {
                var listovi = preklop.g.Where(z => z.Kola.Select(BrojKolaUic.Cifre).Any(kola.Contains)).ToList();
                return NhmGrupe(listovi.Count > 0 ? listovi : preklop.g);
            }
            // tovarni listovi bez brojeva kola: samo kada je posao jedna grupa
            if (gr.Count == 1 && !gr[0].Any(z => z.Kola.Count > 0)) return NhmGrupe(gr[0]);
            return "";
        }

        /// <summary>
        /// v3.2 (tačka 2): grupe posla po SMERU – uvek dve liste: [0] = grupa 1 (dolazak; i tranzit/domaći), [1] = grupa 2 (odlazak).
        /// Lista je prazna kada ta grupa još nije stigla. Mešovita roba i prazna kola u istom vozu ostaju u istoj grupi (najčešći NHM u
        /// kolonu grupe, ostali u napomenu). v2.9.2 (005NISBAR26): zapis bez kola čije su mase iste kao mase ostatka grupe (CUV u prilogu
        /// izvoznih dokumenata) nema sopstvene mase – ne sabira se.
        /// </summary>
        internal static List<List<ZapisTl>> Grupe(IEnumerable<ZapisTl> zapisi)
        {
            var sve = zapisi.ToList();
            List<ZapisTl> Grupa(int n)
            {
                var g = BezZamenjenihListova(sve.Where(z => z.GrupaPosla == n).ToList());
                var saKolima = g.Where(z => z.BrojKola > 0 || z.Kola.Count > 0).ToList();
                if (saKolima.Count == 0 || saKolima.Count == g.Count) return g;
                double? Z(IEnumerable<ZapisTl> x, Func<ZapisTl, double?> f) => x.Any(z => f(z) > 0) ? x.Sum(z => f(z) ?? 0) : (double?)null;
                bool IsteKaoOstatak(ZapisTl x)
                {
                    if (!(x.Neto > 0 || x.Tara > 0 || x.Bruto > 0)) return true;
                    foreach (var f in new Func<ZapisTl, double?>[] { z => z.Neto, z => z.Tara, z => z.Bruto })
                    {
                        var a = f(x); var b = Z(saKolima, f);
                        if ((a > 0) != (b > 0) || (a > 0 && Math.Abs(a.Value - b.Value) > 0.005 * Math.Max(a.Value, b.Value))) return false;
                    }
                    return true;
                }
                return g.Where(z => saKolima.Contains(z) || !IsteKaoOstatak(z)).ToList();
            }
            return new List<List<ZapisTl>> { Grupa(1), Grupa(2) };
        }

        /// <summary>
        /// v3.8.4 (K13 / N133, posao 7284: list sa 22 kola od 18.09. zamenjen listovima sa 15 i 7 istih kola od 24.09. – upisano 52 kola umesto 30): list čija su sva
        /// kola na kasnijim listovima iste grupe (najmanje dva dana, svaki kasniji list samo sa kolima starog lista) je zamenjen – ne sabira se. Čista funkcija.
        /// </summary>
        internal static List<ZapisTl> BezZamenjenihListova(List<ZapisTl> g)
        {
            if (g.Count < 2) return g;
            HashSet<string> K(ZapisTl z) => new HashSet<string>(z.Kola.Select(BrojKolaUic.Cifre).Where(x => x.Length == 12), StringComparer.Ordinal);
            DateTime? D(ZapisTl z) => DateTime.TryParseExact(z.Datum ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : (DateTime?)null;
            var svi = g.Select(z => (z, k: K(z), d: D(z))).ToList();
            var zamenjeni = new HashSet<ZapisTl>();
            foreach (var (z, k, d) in svi)
            {
                if (k.Count < 2 || d == null || (z.BrojKola > 0 && z.BrojKola != k.Count)) continue;
                var noviji = svi.Where(x => x.d > d && x.k.Count > 0 && x.k.IsSubsetOf(k)).ToList();
                if (noviji.Count == 0) continue;
                // delovi se ne preklapaju i zajedno nose tačno kola starog lista
                if (noviji.Sum(x => x.k.Count) == k.Count && k.SetEquals(noviji.SelectMany(x => x.k))) zamenjeni.Add(z);
            }
            // listovi bez pročitanih brojeva kola (7284: 706044 = 22 kola 1.185.910 kg; 706853 + 706846 = 15 + 7 kola, 809.420 + 376.490 kg): isti pošiljalac, primalac i
            // roba, svi kasniji listovi te robe zajedno imaju tačno isti broj kola i isti neto (± 1 kg)
            foreach (var (z, k, d) in svi)
            {
                if (zamenjeni.Contains(z) || k.Count > 0 || d == null || z.BrojKola < 2 || !(z.Neto > 0) || !z.Posiljalac.HasValue || !z.Primalac.HasValue) continue;
                var noviji = svi.Where(x => x.d > d && x.z.Posiljalac == z.Posiljalac && x.z.Primalac == z.Primalac && x.z.Nhm4 == z.Nhm4 && x.z.Prazna == z.Prazna).Select(x => x.z).ToList();
                if (noviji.Count > 0 && noviji.All(x => x.BrojKola > 0 && x.Neto > 0) && noviji.Sum(x => x.BrojKola) == z.BrojKola && Math.Abs(noviji.Sum(x => x.Neto.Value) - z.Neto.Value) <= 1) zamenjeni.Add(z);
            }
            return zamenjeni.Count == 0 ? g : g.Where(z => !zamenjeni.Contains(z)).ToList();
        }

        /// <summary>Vrednosti grupe n (1 ili 2) iz zapisa TL: NHM, broj kola, mase (zbir), serija, OM/RID.</summary>
        private void VrednostiGrupe(PodaciPosla p, int n, List<ZapisTl> g, int? dokId)
        {
            var s = n.ToString();
            var opis = string.Join("; ", g.Select(z => z.Opis(n)));
            // v3.2 (2.2): mešovita roba u istoj grupi – najčešći NHM (po broju kola) u kolonu grupe, ostali u napomenu; prazna kola u punom
            // vozu ulaze u isti broj kola uz napomenu („27 tov. + 1 praz.“)
            var pune = g.Where(z => !z.Prazna).ToList();
            var poNhm = (pune.Count > 0 ? pune : g).GroupBy(z => z.Nhm4 ?? "").Select(x => (nhm4: x.Key, n: x.Sum(z => Math.Max(1, z.BrojKola)), z: x.ToList()))
                .OrderByDescending(x => x.nhm4.Length > 0).ThenByDescending(x => x.n).ToList();
            var glavna = poNhm[0].z;
            var nhmIds = glavna.Select(z => z.NhmId).Distinct().ToList();
            var nhm = nhmIds.Count == 1 && nhmIds[0].HasValue ? new Pogodak { Id = nhmIds[0], Pouzdanost = 95, Tekst = glavna[0].Nhm4 }
                      : pk.Nhm(pune.Count == 0 ? "9922" : poNhm[0].nhm4);
            var ostali = poNhm.Skip(1).Where(x => x.nhm4.Length > 0).Select(x => x.nhm4 + " ×" + x.n).Concat(g.Where(z => z.OstaliNhm.Length > 0).Select(z => z.OstaliNhm)).Distinct().ToList();
            if (ostali.Count > 0)
            {
                nhm.Napomena = (nhm.Napomena + "; ostali NHM: " + string.Join(", ", ostali)).Trim(' ', ';');
                p.Napomene.Add("Grupa " + s + ": više vrsta robe – NHM " + (glavna[0].Nhm4 ?? "") + " u koloni, ostali: " + string.Join(", ", ostali));
            }
            if (pune.Count > 0 && pune.Count < g.Count)
                p.Napomene.Add("Grupa " + s + ": " + pune.Sum(z => z.BrojKola) + " tov. + " + g.Where(z => z.Prazna).Sum(z => z.BrojKola) + " praz. kola");
            p.Postavi("NHM" + s, nhm, "tovarni listovi", "");
            var kola = g.SelectMany(z => z.Kola).Distinct().Count();
            // v3.2.1 (tačka 1, TIK: 17 CIM-ova po vagonu, dva bez pročitanog broja kola → bilo 15): kola sa listova koji ih navode + listovi bez brojeva
            // kola; kada je grupa od listova po vagonu (većina za jedna kola), list bez pročitanog broja kola je jedna kola
            var poVagonu = g.Count >= 3 && g.Count(z => z.BrojKola == 1 || z.Kola.Count == 1) >= 0.5 * g.Count;
            var bk = g.All(z => z.Kola.Count > 0) ? kola
                     : kola + g.Where(z => z.Kola.Count == 0).Sum(z => z.BrojKola > 0 ? z.BrojKola : poVagonu ? 1 : 0);
            // v3.2.1 (tačka 3): broj kola koji nije poznat je NULL, ne 0
            p.Postavi("BrojKola" + s, bk > 0 ? (object)bk : null, opis, "tovarni listovi", bk > 0 ? 80 : 0);
            double? Zbir(Func<ZapisTl, double?> f) => g.Any(z => f(z).HasValue) ? g.Sum(z => f(z) ?? 0) : (double?)null;
            var ne = Zbir(z => z.Neto); var ta = Zbir(z => z.Tara); var br = Zbir(z => z.Bruto);
            // v3.8.4 (K17, 8750 / UID 4466: tara poznata na 11 od 16 listova → „tara 274,600, bruto 882,430“ uz neto 797,480): delimičan zbir nije masa grupe –
            // kada bruto ≠ neto + tara, tara i bruto se ne upisuju dok ih nemaju svi listovi grupe
            if (PosaoIzDokumenata.DelimicneMase(g.Select(z => (z.Neto, z.Tara, z.Bruto)).ToList()))
            {
                p.Napomene.Add("Grupa " + s + ": tara je poznata na " + g.Count(z => z.Tara > 0) + " od " + g.Count + " tovarnih listova – zbir tara i bruto se ne upisuje (v3.8.4 K17)");
                ta = br = null;
            }
            // v3.2.1 (tačke 2 i 3): masa koja nije na dokumentu je NULL (+ INTERNO na kraju maila), nikad 0
            decimal? Tn(double? kg) => kg.HasValue ? PosaoIzDokumenata.Tone(kg.Value) : (decimal?)null;
            // v3.0.1 (3.8, Lukavac02: neto 4,945 t uz broj kola preuzet iz ranijeg zapisa): provera smisla i na nivou grupe posla
            // prazna kola (CUV, 9921/9922): neto je uvek 0 (Lukavac02: CUV sa OCR „neto 4,945 t“)
            // v3.1 (3.0.6 tačka 4.4; 1042 CUV r25 „388,700“ bez oznake → neto → 0, tara 0; 1033 „Btto 666.620“ + tara → bruto dvostruko): kod praznih
            // kola jedina masa je TARA kola – vrednost iz r25 (kako god da je označena) je tara, bruto = tara, neto = 0; nikad 0 ni dvostruko
            if (g.All(z => z.Prazna))
            {
                var masa = ta > 0 ? ta : br > 0 ? br : ne > 0 ? ne : null;
                if (masa > 0 && (!(ta > 0) || !(br > 0) || Math.Abs(ta.Value - br.Value) > 0.005 * Math.Max(ta.Value, br.Value)))
                {
                    p.Napomene.Add("Prazna kola (grupa " + s + "): masa sa lista " + Tn(masa).Value.ToString(CultureInfo.InvariantCulture) + " t je tara; bruto = tara, neto 0");
                    ta = masa; br = masa;
                }
                // v3.2.1 (tačka 2): prazna kola bez tare na dokumentu – tara i bruto NULL (spisak kola ih kasnije dopunjuje), nikad 0
                if (!(masa > 0)) { ta = null; br = null; }
                if (ne > 0)
                {
                    p.Postavi("Neto" + s, 0m, opis + " – prazna kola: neto 0", "r25/r21", 90, "prazna kola – neto sa lista (" + Tn(ne).Value.ToString(CultureInfo.InvariantCulture) + " t) nije upisan");
                    if (ne != masa) p.Napomene.Add("Prazna kola (grupa " + s + "): neto sa lista " + Tn(ne).Value.ToString(CultureInfo.InvariantCulture) + " t nije upisan – neto 0");
                }
                else p.Postavi("Neto" + s, 0m, opis + " – prazna kola: neto 0", "r25/r21", 90);
            }
            else if (PosaoIzDokumenata.NesmislenNeto(ne, bk, g.All(z => z.Prazna), null) is string bez)
            {
                p.Postavi("Neto" + s, null, opis + " – " + bez, "r25/r21", 0, "neto nije upisan: " + bez);
                p.Napomene.Add("Neto grupe " + s + " nije upisan: " + bez);
            }
            else
            p.Postavi("Neto" + s, Tn(ne), opis, "r25/r21", ne.HasValue ? 90 : 0);
            p.Postavi("Tara" + s, TaraZaUpis(Tn(ta)), opis, "r25/r21", ta.HasValue ? 90 : 0);
            p.Postavi("Bruto" + s, Tn(br), opis, "r25/r21", br.HasValue ? 90 : 0);
            var ser = BrojKolaUic.NajcescaOznaka(g.SelectMany(z => z.Kola).Distinct().Select(k => (k, "")));
            if (ser.Length == 0) ser = g.Select(z => z.Serija ?? "").FirstOrDefault(x => x.Length > 0) ?? "";
            p.Postavi("SerijaKola" + s, ser.Length == 0 ? null : ser, "iz brojeva kola (UIC 438)", "r18", ser.Length > 0 ? 80 : 0);
            // v3.3.7 (1.1.6, K-RID): agent ne piše OMBroj
            var rid = SpojiRid(g.Select(z => z.Rid));   // v3.8.2 (B14, 5813): 23/1077 i 23/1965
            p.Postavi("RIDBroj" + s, rid, rid ?? "", "r7", rid != null ? 80 : 0);
            p.V["Duzina" + s] = null;
        }

        /// <summary>
        /// v3.2.3 (A4): provera smisla mase po kolima – tara (i bruto) praznih kola 10–45 t po kolima (v3.2.6; bilo 10–35), bruto natovarenih kola najviše 92 t po kolima.
        /// Vraća razlog (za INTERNO) ili null kada je vrednost verovatna ili broj kola nije poznat.
        /// </summary>
        internal static string NeverovatnaMasa(string kolona, decimal tone, int kola, bool prazna) => NeverovatnaMasa(kolona, tone, kola, prazna, null);

        /// <summary>
        /// v3.3.4 (D3, UID 1766: CIM-ovi sa 114–120 t po kolima – kola 31 75 4960 …, Sg, 2 kontejnera – odbačeni granicom od 92 t): granica bruta natovarenih
        /// kola zavisi od broja osovina (UIC broj kola, cifre 5–6): 2 osovine 50 t, 3 osovine 70 t, 4 osovine 90 t, 6 osovina 135 t, 8 i više 180 t;
        /// nepoznat broj osovina (ili kola nisu poznata) 135 t. Za grupu se sabira granica svih poznatih kola, ostala kola po 135 t.
        /// </summary>
        internal static string NeverovatnaMasa(string kolona, decimal tone, int kola, bool prazna, IEnumerable<string> brojeviKola)
        {
            if (kola <= 0 || tone <= 0) return null;
            var poKolima = tone / kola;
            var sr = CultureInfo.GetCultureInfo("sr-Latn-RS");
            var opis = kolona.ToLowerInvariant() + " " + tone.ToString("N3", sr) + " t za " + kola + " kola (" + poKolima.ToString("N2", sr) + " t po kolima)";
            // v3.2.6 (G5, posao 1935: 2 cisterne za TNG, r18 37,200 + 37,250 t): gornja granica tare praznih kola 45 t po kolima (bilo 35)
            if (prazna && (kolona == "Tara" || kolona == "Bruto") && (poKolima < 10 || poKolima > 45)) return opis + " – tara praznih kola je 10–45 t po kolima";
            if (!prazna && kolona == "Bruto")
            {
                var granica = GranicaBruta(brojeviKola, kola);
                if (tone > granica) return opis + " – bruto natovarenih kola je najviše " + (granica / kola).ToString("N0", sr) + " t po kolima (po broju osovina)";
            }
            return null;
        }

        /// <summary>v3.3.4 (D3): granica bruta grupe (t) – zbir granica po kolima prema broju osovina iz UIC broja; nepoznato 135 t po kolima.</summary>
        internal static decimal GranicaBruta(IEnumerable<string> brojeviKola, int kola)
        {
            var poznata = (brojeviKola ?? Enumerable.Empty<string>()).Select(BrojKolaUic.Cifre).Where(x => x.Length == 12).Distinct().Take(Math.Max(0, kola)).ToList();
            decimal Gr(int os) => os <= 0 ? 135m : os <= 2 ? 50m : os == 3 ? 70m : os <= 4 ? 90m : os <= 6 ? 135m : 180m;
            return poznata.Sum(b => Gr(BrojKolaUic.Osovine(b))) + Math.Max(0, kola - poznata.Count) * 135m;
        }

        /// <summary>
        /// v3.2.3 (A4, 1629 Lukavac: tara 61,94 t za 26 praznih kola ≈ 2,4 t – verovatno 619,4): neverovatna masa grupe se ne upisuje (ostaje NULL, odnosno
        /// ranija vrednost) + INTERNO. Broj kola iz novog zapisa, inače iz posla.
        /// </summary>
        private void MasePoKolima(PodaciPosla p, IDictionary<string, object> stari, int grupa, bool prazna, int? jobId, IshodUpisa ishod, string izvor)
        {
            var s = grupa.ToString();
            var kola = p.V.TryGetValue("BrojKola" + s, out var bkv) && bkv is int bkn && bkn > 0 ? bkn
                       : stari != null && stari.TryGetValue("BrojKola" + s, out var bks) && bks is int bko && bko > 0 ? bko : 0;
            foreach (var kol in new[] { "Tara", "Bruto" })
            {
                if (!(p.V.TryGetValue(kol + s, out var v) && v is decimal t)) continue;
                var zasto = NeverovatnaMasa(kol, t, kola, prazna, p.Kola);
                if (zasto == null) continue;
                p.V.Remove(kol + s);
                p.Poreklo.RemoveAll(x => x.Kolona == kol + s);
                ishod.Interno.Add((jobId.HasValue ? "Posao " + jobId + ", grupa " : "Grupa ") + s + (prazna ? " (prazna kola)" : "") + ": " + zasto + " – neverovatna vrednost nije upisana (" + izvor + "); proveriti dokument.");
            }
        }

        /// <summary>
        /// v3.2.3 (A6, 1644 grupa 2: neto 502,189 + tara 595,6, bruto NULL): kada su poznate dve od tri mase grupe iz dokumenata te grupe, treća se računa
        /// (bruto = neto + tara, neto = bruto − tara, tara = bruto − neto), uz poreklo „izračunato“. Ne računa se iz ručno unetih ni ranije izračunatih
        /// vrednosti, kada rezultat nije pozitivan (mase se ne slažu → INTERNO) ili kada nije verovatan (A4).
        /// </summary>
        private void TrecaMasa(int jobId, IshodUpisa ishod)
        {
            var r = Red("SELECT * FROM planiranje.tmpJobs WHERE ID = @id", "@id", jobId);
            if (r == null) return;
            var sr = CultureInfo.GetCultureInfo("sr-Latn-RS");
            for (int i = 1; i <= 2; i++)
            {
                var s = i.ToString();
                decimal? M(string k) => r.TryGetValue(k + s, out var v) && v is decimal d && (d > 0 || k == "Neto") ? d : (decimal?)null;
                var (ne, ta, br) = (M("Neto"), M("Tara"), M("Bruto"));
                // v3.2.5 (D, 1734: bruto 356,71 ≠ neto 0 + tara 326,05): sve tri mase poznate, a bruto ≠ neto + tara (> 0,5 %) – INTERNO (agent ne bira sam)
                if (MaseSeNeSlazu(ne, ta, br) is string neslaganje)
                {
                    var t = "Posao " + jobId + ", grupa " + s + ": " + neslaganje;
                    if (!ishod.Interno.Contains(t)) ishod.Interno.Add(t);
                    continue;
                }
                if (new[] { ne, ta, br }.Count(x => x.HasValue) != 2) continue;
                var kola = r["BrojKola" + s] is int bk && bk > 0 ? bk : 0;
                if (kola == 0) continue;
                var poreklo = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                using (var cmd = Komanda("SELECT Kolona, ISNULL(Rubrika, ''), RucnoIzmenjeno FROM planiranje.tmpJobsPolje WHERE JobID = @j AND TeretnicaID IS NULL AND Kolona IN (@n, @t, @b)", "@j", jobId, "@n", "Neto" + s, "@t", "Tara" + s, "@b", "Bruto" + s))
                using (var rd = cmd.ExecuteReader())
                    while (rd.Read()) poreklo[rd.GetString(0)] = Convert.ToBoolean(rd.GetValue(2)) ? "Ručno" : rd.GetString(1);
                string Izvor(string k) => poreklo.TryGetValue(k + s, out var x) ? x : "";
                var poznate = new[] { ("Neto", ne), ("Tara", ta), ("Bruto", br) }.Where(x => x.Item2.HasValue).Select(x => x.Item1).ToList();
                if (poznate.Any(k => Izvor(k) == "Ručno" || Izvor(k) == "izračunato")) continue;
                string kol; decimal vr; string formula;
                if (!br.HasValue) { kol = "Bruto"; vr = ne.Value + ta.Value; formula = "bruto = neto + tara"; }
                else if (!ne.HasValue) { kol = "Neto"; vr = br.Value - ta.Value; formula = "neto = bruto − tara"; }
                else { kol = "Tara"; vr = br.Value - ne.Value; formula = "tara = bruto − neto"; }
                var opisIzvora = string.Join(", ", poznate.Select(k => k.ToLowerInvariant() + ": " + (Izvor(k).Length > 0 ? Izvor(k) : "dokument")));
                var prazna = r["NHM" + s] is int nid && (sif.Nhm.FirstOrDefault(z => z.Id == nid)?.Kod8 ?? "").StartsWith("992", StringComparison.Ordinal);
                if (vr < 0 || (vr == 0 && !(kol == "Neto" && prazna)))
                {
                    ishod.Interno.Add("Posao " + jobId + ", grupa " + s + ": " + kol.ToLowerInvariant() + " nije izračunat – " + formula + " daje " + vr.ToString("N3", sr) + " t (" + opisIzvora + "); mase se ne slažu, proveriti.");
                    continue;
                }
                if (NeverovatnaMasa(kol, vr, kola, prazna) is string zasto)
                {
                    ishod.Interno.Add("Posao " + jobId + ", grupa " + s + ": izračunat " + kol.ToLowerInvariant() + " nije upisan – " + zasto + " (" + formula + "; " + opisIzvora + ").");
                    continue;
                }
                var p = new PodaciPosla();
                p.Postavi(kol + s, kol == "Tara" ? TaraZaUpis(vr) : vr, "izračunato: " + formula + " (" + opisIzvora + ")", "izračunato", 80, "", "");
                izvorUpisa = new IzvorUpisa { Dokument = "izračunato iz masa grupe " + s, Grupe = new HashSet<int> { i } };
                try { PrimeniPromene(jobId, r, p, new List<string> { kol + s }, Kolona("SELECT Kolona FROM planiranje.tmpJobsPolje WHERE JobID = @id AND TeretnicaID IS NULL AND RucnoIzmenjeno = 1", "@id", jobId), null, RazlogIstorije("IZRACUNATO", "SPISAK_KOLA"), null); }
                finally { izvorUpisa = null; }
                ishod.Napomene.Add("Posao " + jobId + ", grupa " + s + ": " + kol.ToLowerInvariant() + " " + vr.ToString("N3", sr) + " t izračunat (" + formula + "; " + opisIzvora + ")");
            }
        }

        /// <summary>Posao sa praznim kolima u suprotnom smeru (30 dana, ≥ 80 % istih kola) – povratak praznih kola (tačka 4.3).</summary>
        private int? PovratakPraznih(VozListova voz)
        {
            var kola = voz.Listovi.SelectMany(x => x.P.Kola).Distinct().ToList();
            if (kola.Count == 0) return null;
            var brojevi = kola.Select(BrojKolaUic.ZaTeretnicu).ToList();
            var imena = new List<string>(); var arg = new List<object>();
            for (int i = 0; i < brojevi.Count && i < 200; i++) { imena.Add("@k" + i); arg.Add("@k" + i); arg.Add(brojevi[i]); }
            // kola iz teretnica posla i iz zapisa TL (brojevi kola u JSON-u)
            var kandidati = new Dictionary<int, HashSet<string>>();
            using (var cmd = Komanda(@"SELECT t.JobID, s.BrojKola FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice
WHERE t.JobID IS NOT NULL AND s.BrojKola IN (" + string.Join(", ", imena) + ") AND t.Kreirano >= DATEADD(day, -30, SYSDATETIME()) AND ISNULL(t.Zamenjena, 0) = 0" + Iz("t"), arg.ToArray()))
            using (var r = cmd.ExecuteReader())
                while (r.Read()) { var j = r.GetInt32(0); if (!kandidati.ContainsKey(j)) kandidati[j] = new HashSet<string>(); kandidati[j].Add(BrojKolaUic.Cifre(r.GetString(1))); }
            using (var cmd = Komanda(@"SELECT p.JobID, p.TekstIzDokumenta FROM planiranje.tmpJobsPolje p JOIN planiranje.tmpJobs j ON j.ID = p.JobID
WHERE p.TeretnicaID IS NULL AND p.Kolona LIKE 'TL:%' AND j.Kreirano >= DATEADD(day, -30, SYSDATETIME())" + Iz("j") + Aktivan("j")))
            using (var r = cmd.ExecuteReader())
                while (r.Read())
                {
                    ZapisTl z; try { z = JsonConvert.DeserializeObject<ZapisTl>(r.IsDBNull(1) ? "" : r.GetString(1)); } catch { continue; }
                    if (z == null || z.Prazna) continue;
                    var j = r.GetInt32(0); if (!kandidati.ContainsKey(j)) kandidati[j] = new HashSet<string>();
                    foreach (var k in z.Kola.Intersect(kola)) kandidati[j].Add(k);
                }
            var l0 = voz.Listovi[0];
            foreach (var kv in kandidati.Where(x => x.Value.Count >= 0.8 * kola.Count).OrderByDescending(x => x.Value.Count).ThenByDescending(x => x.Key))
            {
                var j = Red("SELECT OtpravnaID, UputnaID, Stanica1ID, Stanica3ID FROM planiranje.tmpJobs WHERE ID = @id", "@id", kv.Key);
                bool Isto(object a, int? b) => a is int x && b.HasValue && x == b.Value;
                var suprotno = Isto(j["UputnaID"], l0.Otpravna) || Isto(j["OtpravnaID"], l0.Uputna) || Isto(j["Stanica3ID"], l0.Stanica1) || Isto(j["Stanica1ID"], l0.Stanica3);
                if (suprotno) return kv.Key;
            }
            return null;
        }

        /// <summary>Oznake voza iz teksta (r8, naslov): reči sa slovima i ciframa, 5+ znakova („SBGT26_SRB04“, „LDC8-HAMMNOV1“), normalizovane.</summary>
        internal static HashSet<string> OznakeVoza(params string[] tekstovi)
        {
            var s = new HashSet<string>(StringComparer.Ordinal);
            foreach (var t in tekstovi.Where(x => !string.IsNullOrWhiteSpace(x)))
                foreach (Match m in Regex.Matches(t, @"(?<![\p{L}\d])[\p{L}\d][\p{L}\d_\-/\.]{3,30}[\p{L}\d](?![\p{L}\d])"))
                {
                    var n = NormOznaka(m.Value);
                    if (n.Length >= 5 && Regex.IsMatch(n, @"\d") && Regex.IsMatch(n, @"[A-Z]") && !Regex.IsMatch(n, @"^\d+[A-Z]?$")) s.Add(n);
                }
            return s;
        }

        internal static string NormOznaka(string x) => Regex.Replace((x ?? "").ToUpperInvariant(), @"[^A-Z0-9]", "");

        /// <summary>
        /// v3.0 (0a.2, Zmajevo SBGT26_SRB04): prazna kola sa istom oznakom voza ili referencom (r8 lista, naslov maila) kao natovaren posao
        /// u suprotnom smeru – povratak praznih (grupa 2 istog posla), i kada se brojevi kola ne poklapaju.
        /// </summary>
        private (int? id, string opis) PovratakPraznihPoOznaci(VozListova voz, MailZaUpis m)
        {
            var oznake = OznakeVoza(voz.Listovi.Select(x => x.P.V.TryGetValue("Referenca", out var v) ? v as string : null).Concat(new[] { m.Naslov }).ToArray());
            if (oznake.Count == 0) return (null, "");
            var l0 = voz.Listovi[0];
            foreach (var k in NedavniPoslovi().OrderByDescending(x => x.Id))
            {
                var nadjena = OznakeVoza(k.Referenca, k.Naslovi).FirstOrDefault(oznake.Contains);
                if (nadjena == null || PosaoPraznih(k.Id)) continue;
                var j = Red("SELECT OtpravnaID, UputnaID, Stanica1ID, Stanica3ID, Referenca FROM planiranje.tmpJobs WHERE ID = @id", "@id", k.Id);
                bool Isto(object a, int? b) => a is int x && b.HasValue && x == b.Value;
                var suprotno = Isto(j["UputnaID"], l0.Otpravna) || Isto(j["OtpravnaID"], l0.Uputna) || Isto(j["Stanica3ID"], l0.Stanica1) || Isto(j["Stanica1ID"], l0.Stanica3);
                if (!suprotno) continue;
                var pune = ZapisiTl(k.Id).Values.Where(z => !z.Prazna).SelectMany(z => z.Kola);
                return (k.Id, OpisPovratka(j["Referenca"] as string ?? nadjena, pune, voz.Listovi.SelectMany(x => x.P.Kola)));
            }
            return (null, "");
        }

        /// <summary>Posao iz dosijea pošiljke sa istom deonicom KP (Stanica1 i Stanica3) – drugi tovarni list istog voza iz iste prepiske.</summary>
        private int? PosaoIzDosijeaIsteDeonice(MailZaUpis m, VozListova voz)
        {
            var j = PosaoIzDosijea(m);
            if (j == null) return null;
            var red = Red("SELECT Stanica1ID, Stanica3ID, Referenca FROM planiranje.tmpJobs WHERE ID = @id", "@id", j.Value);
            var l0 = voz.Listovi[0];
            if (!(red["Stanica1ID"] is int s1 && red["Stanica3ID"] is int s3 && l0.Stanica1 == s1 && l0.Stanica3 == s3)) return null;
            // v2.9.1 (posle ponovne obrade 17.11.): ista prepiska i deonica nisu dovoljni – „Budamar Coal 16“ i „Coal 17“ su dva voza iste
            // relacije u istoj niti. Isti voz samo kada se poklapa referenca (r8), kola (≥ 80 %) ili su mase iste (kopija lista)
            string N(object x) => Regex.Replace(Slicnost.Osnovno(x as string ?? ""), @"\s", "");
            var refPosla = N(red["Referenca"]);
            var refVoza = voz.Listovi.Select(x => N(x.P.V.TryGetValue("Referenca", out var v) ? v : null)).FirstOrDefault(x => x.Length > 0) ?? "";
            if (refPosla.Length > 0 && refVoza.Length > 0) return refPosla == refVoza ? j : null;
            var tl = ZapisiTl(j.Value).Values.ToList();
            foreach (var l in voz.Listovi) { var z = ZapisTl.Iz(l); if (tl.Any(t => IstiZapis(t, z))) return j; }
            return null;
        }

        /// <summary>v3.0.1 (3.5): posao ranijeg maila iz dosijea („UID 46“) – JobID dokumenta tog maila u tmpDokument; null ako ga nema.</summary>
        private int? PosaoMaila(string oznaka, MailZaUpis m)
        {
            var u = Regex.Match(oznaka ?? "", @"^UID (\d+)$");
            if (!u.Success) return null;
            var j = Skalar("SELECT TOP 1 JobID FROM planiranje.tmpDokument WHERE UID = @u AND Sanduce = @s AND JobID IS NOT NULL" + Iz() + " ORDER BY ID DESC", "@u", long.Parse(u.Groups[1].Value), "@s", N(m.Sanduce, 200));
            return j == null ? (int?)null : Convert.ToInt32(j);
        }

        /// <summary>„ID 1602“, „ID 1602 + 1496“, „ID1657“ iz naslova maila → brojevi (3–5 cifara).</summary>
        internal static HashSet<string> IdIzNaslova(string naslov)
        {
            var s = new HashSet<string>();
            foreach (Match m in Regex.Matches(naslov ?? "", @"(?<![\p{L}\d])ID\s*[:#.]?\s*(?<b>\d{3,5})(?<dalje>(?:\s*[+,/&i]\s*\d{3,5}(?!\d))*)"))
            {
                s.Add(m.Groups["b"].Value);
                foreach (Match d in Regex.Matches(m.Groups["dalje"].Value, @"\d{3,5}")) s.Add(d.Value);
            }
            return s;
        }

        private sealed class ZnaciPosla
        {
            public int Id; public int? O, U; public int PouzdO, PouzdU; public string Referenca = ""; public string Kljuc = "";
            public HashSet<string> Ids = new HashSet<string>(); public DateTime? Primljeno; public HashSet<string> Kola = new HashSet<string>();
            public List<ZapisTl> Tl = new List<ZapisTl>(); public bool Nit; public string Ponuda = ""; public int BrojKola; public string BrojVoza = "";
        }

        /// <summary>
        /// v2.9.2 (3a.1): postojeći posao kada r62 nije pouzdan ključ (nečitljiva ili pogrešno pročitana – „12“ umesto „72“) – zbir znakova:
        /// isti „ID nnnn“ u naslovu maila ili ista prepiska (dosije); ista referenca r8; ista Otpravna i Uputna (relacija); isti NHM;
        /// kola ≥ 50 % (samo brojevi sa ispravnom kontrolnom cifrom UIC); mase ± 1 %; datum ± 5 dana. Dovoljno je: (ID iz naslova ili r8)
        /// + relacija, ili kola ≥ 50 % + relacija; uz to – ista prepiska + relacija + isti NHM + iste mase (Prahovo 05, skenovi bez kola i
        /// r8). Različite reference r8 (Coal 16 / Coal 17) nikad nisu isti voz, osim kada su kola ista. Relacija: ista uputna i ista
        /// otpravna – ili otpravna nepouzdano pročitana na jednoj strani (OCR šum u r16), i obrnuto.
        /// </summary>
        private (int? id, string opis) PosaoPoZnacima(VozListova voz, MailZaUpis m)
        {
            var l0 = voz.Listovi.OrderByDescending(x => !x.P.Prazna).ThenByDescending(x => x.BrojKola).First();
            int Pouzd(ListPosla l, string kol) => l.P.Poreklo.FirstOrDefault(po => po.Kolona == kol)?.Pouzdanost ?? 0;
            var o = l0.Otpravna; var u = l0.Uputna; var po0 = Pouzd(l0, "OtpravnaID"); var pu0 = Pouzd(l0, "UputnaID");
            if (!o.HasValue && !u.HasValue) return (null, null);
            string N(object x) => Regex.Replace(Slicnost.Osnovno(x as string ?? ""), @"\s", "");
            var ref0 = voz.Listovi.Select(x => N(x.P.V.TryGetValue("Referenca", out var v) ? v : null)).FirstOrDefault(x => x.Length > 0) ?? "";
            var ids0 = IdIzNaslova(m.Naslov);
            var vozBroj0 = NormOznaka(l0.P.BrojVoza);
            // kola voza: listovi + spiskovi kola istog maila; samo brojevi sa ispravnom kontrolnom cifrom
            var kola0 = new HashSet<string>(voz.Listovi.SelectMany(x => x.P.Kola).Concat((m.Provera?.Dokumenti ?? new List<Model.Dokument>())
                .Where(d => d.Tip == Model.TipDokumenta.SpisakKola && !d.IzDosijea).SelectMany(d => d.Spisak).SelectMany(s => s.Kola).Select(k => k.Broj))
                .Select(BrojKolaUic.Cifre).Where(BrojKolaUic.KontrolnaIspravna));
            var zapisi0 = voz.Listovi.Select(ZapisTl.Iz).ToList();
            var ponuda0 = voz.Listovi.Select(x => x.P.V.TryGetValue("BrojPonude", out var v) ? Convert.ToString(v) : "").FirstOrDefault(x => Regex.IsMatch(x ?? "", @"^\d{1,6}$")) ?? "";
            var brojKola0 = voz.Listovi.Sum(x => x.BrojKola);
            var nit = new HashSet<int>();
            if (m.Dosije != null)
                foreach (var oz in m.Dosije.Mailovi)
                {
                    var uu = Regex.Match(oz ?? "", @"^UID (\d+)$");
                    if (!uu.Success) continue;
                    foreach (var j in Kolona("SELECT DISTINCT JobID FROM planiranje.tmpDokument WHERE UID = @u AND Sanduce = @s AND JobID IS NOT NULL" + Iz(), "@u", long.Parse(uu.Groups[1].Value), "@s", N0(m.Sanduce, 200)))
                        if (int.TryParse(j, out var ji)) nit.Add(ji);
                }

            // kandidati: poslovi poslednjih dana (datum prijema dokumenata ± 5 dana od maila)
            var kand = new Dictionary<int, ZnaciPosla>();
            using (var cmd = Komanda(@"SELECT j.ID, j.OtpravnaID, j.UputnaID, ISNULL(j.Referenca, ''), ISNULL(j.KljucPosiljke, ''),
    ISNULL((SELECT TOP 1 p.Pouzdanost FROM planiranje.tmpJobsPolje p WHERE p.JobID = j.ID AND p.TeretnicaID IS NULL AND p.Kolona = 'OtpravnaID' ORDER BY p.ID DESC), 0),
    ISNULL((SELECT TOP 1 p.Pouzdanost FROM planiranje.tmpJobsPolje p WHERE p.JobID = j.ID AND p.TeretnicaID IS NULL AND p.Kolona = 'UputnaID' ORDER BY p.ID DESC), 0),
    (SELECT MAX(d.Primljeno) FROM planiranje.tmpDokument d WHERE d.JobID = j.ID), ISNULL(j.BrojPonude, ''), ISNULL(NULLIF(j.BrojKola1, 0), ISNULL(j.BrojKola2, 0))
FROM planiranje.tmpJobs j WHERE j.Kreirano >= DATEADD(day, -@dana, SYSDATETIME())" + Iz("j") + Aktivan("j"), "@dana", DanaZaVezu))
            using (var r = cmd.ExecuteReader())
                while (r.Read())
                    kand[r.GetInt32(0)] = new ZnaciPosla
                    {
                        Id = r.GetInt32(0), O = r.IsDBNull(1) ? (int?)null : r.GetInt32(1), U = r.IsDBNull(2) ? (int?)null : r.GetInt32(2), Referenca = N(r.GetString(3)), Kljuc = r.GetString(4),
                        PouzdO = Convert.ToInt32(r.GetValue(5)), PouzdU = Convert.ToInt32(r.GetValue(6)), Primljeno = r.IsDBNull(7) ? (DateTime?)null : r.GetDateTime(7),
                        Ponuda = Convert.ToString(r.GetValue(8)).Trim(), BrojKola = Convert.ToInt32(r.GetValue(9)), BrojVoza = NormOznaka(ExcelCitac.BrojVozaIzReference(r.GetString(3))),
                    };
            if (kand.Count == 0) return (null, null);
            using (var cmd = Komanda("SELECT DISTINCT JobID, ISNULL(Naslov, '') FROM planiranje.tmpDokument WHERE JobID IS NOT NULL" + Iz()))
            using (var r = cmd.ExecuteReader())
                while (r.Read()) if (kand.TryGetValue(r.GetInt32(0), out var z)) foreach (var x in IdIzNaslova(r.GetString(1))) z.Ids.Add(x);
            using (var cmd = Komanda("SELECT JobID, TekstIzDokumenta FROM planiranje.tmpJobsPolje WHERE TeretnicaID IS NULL AND Kolona LIKE 'TL:%' AND JobID IS NOT NULL" + Iz()))
            using (var r = cmd.ExecuteReader())
                while (r.Read())
                {
                    if (!kand.TryGetValue(r.GetInt32(0), out var z)) continue;
                    try { var t = JsonConvert.DeserializeObject<ZapisTl>(r.IsDBNull(1) ? "" : r.GetString(1)); if (t != null) { z.Tl.Add(t); foreach (var k in t.Kola) z.Kola.Add(BrojKolaUic.Cifre(k)); } } catch { }
                }
            using (var cmd = Komanda("SELECT t.JobID, s.BrojKola FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID IS NOT NULL AND ISNULL(t.Zamenjena, 0) = 0" + Iz("t")))
            using (var r = cmd.ExecuteReader())
                while (r.Read()) if (kand.TryGetValue(r.GetInt32(0), out var z)) z.Kola.Add(BrojKolaUic.Cifre(r.IsDBNull(1) ? "" : r.GetString(1)));
            foreach (var j in nit) if (kand.TryGetValue(j, out var z)) z.Nit = true;

            bool Rel(ZnaciPosla z)
            {
                const int Pouzdano = 95;
                var istaO = o.HasValue && z.O == o; var istaU = u.HasValue && z.U == u;
                var nepO = !o.HasValue || !z.O.HasValue || po0 < Pouzdano || z.PouzdO < Pouzdano;
                var nepU = !u.HasValue || !z.U.HasValue || pu0 < Pouzdano || z.PouzdU < Pouzdano;
                return (istaO && istaU) || (istaU && nepO && o != z.U) || (istaO && nepU && u != z.O);
            }
            bool IsteMase(ZnaciPosla z) => z.Tl.Any(t => zapisi0.Any(x =>
            {
                int iste = 0, razl = 0;
                foreach (var (a, b) in new[] { (t.Neto, x.Neto), (t.Tara, x.Tara), (t.Bruto, x.Bruto) })
                    if (a > 0 && b > 0) { if (Math.Abs(a.Value - b.Value) <= 0.01 * Math.Max(a.Value, b.Value)) iste++; else razl++; }
                return iste >= 1 && razl == 0;
            }));
            bool IstiNhm(ZnaciPosla z) => z.Tl.Any(t => zapisi0.Any(x => x.Grupa.Length > 0 && t.Grupa == x.Grupa));
            // isti r62 osim oznake zemlje („12 16201-6 3212 16390-0“ = „72 16201-6 3212 16390-0“)
            string BezZemlje(string k) => Regex.Match(k ?? "", @"^r62x?:\d{2}-(.+)$").Groups[1].Value;
            var r62bz = voz.Listovi.Select(x => BezZemlje(x.P.KljucPosiljke)).FirstOrDefault(x => x.Length > 0) ?? "";

            var izbor = new List<(ZnaciPosla z, int poeni, string opis)>();
            foreach (var z in kand.Values)
            {
                if (z.Primljeno.HasValue && Math.Abs((z.Primljeno.Value - m.Primljeno).TotalDays) > 5) continue;
                if (!Rel(z)) continue;
                var istiKola = kola0.Count > 0 && z.Kola.Count > 0 ? kola0.Intersect(z.Kola).Count() : 0;
                var kola50 = istiKola > 0 && istiKola >= 0.5 * Math.Min(kola0.Count, z.Kola.Count);
                var refIsta = ref0.Length > 0 && z.Referenca.Length > 0 && ref0 == z.Referenca;
                var refRazl = ref0.Length > 0 && z.Referenca.Length > 0 && ref0 != z.Referenca;
                if (refRazl && !kola50) continue;   // Coal 16 / Coal 17 – različiti vozovi iste relacije
                // v3.0.1 (3.6): različit broj voza – nikad isti posao (ni uz ista kola: isti vagoni u sledećem obrtu)
                if (vozBroj0.Length > 0 && z.BrojVoza.Length > 0 && vozBroj0 != z.BrojVoza) continue;
                // v3.3.4 (zlatni skup 1375 + 1771: 288F istih 25 kola kao 279F, Referenca posla prazna): broj voza i iz zapisa TL posla (r8 svakog lista)
                if (vozBroj0.Length > 0 && z.BrojVoza.Length == 0)
                {
                    var vozoviTl = new HashSet<string>(z.Tl.Select(t => NormOznaka(ExcelCitac.BrojVozaIzReference(t.Ref ?? ""))).Where(x => x.Length > 0));
                    if (vozoviTl.Count > 0 && !vozoviTl.Contains(vozBroj0)) continue;
                }
                var idIsti = ids0.Count > 0 && z.Ids.Overlaps(ids0);
                var r62Isti = r62bz.Length > 0 && BezZemlje(z.Kljuc) == r62bz;
                // dve ispravne, različite r62 su dve pošiljke – isti voz samo uz isti ID iz naslova ili r8 (voz od više listova)
                var dveR62 = (z.Kljuc ?? "").StartsWith("r62:", StringComparison.Ordinal) && voz.Listovi.Any(x => (x.P.KljucPosiljke ?? "").StartsWith("r62:", StringComparison.Ordinal))
                             && !voz.Listovi.Any(x => x.P.KljucPosiljke == z.Kljuc);
                if (dveR62 && !idIsti && !refIsta) continue;
                var opis = new List<string>();
                if (idIsti) opis.Add("ID " + string.Join("/", ids0.Intersect(z.Ids)) + " iz naslova");
                if (refIsta) opis.Add("r8");
                if (kola50) opis.Add("kola " + istiKola + "/" + Math.Min(kola0.Count, z.Kola.Count));
                if (r62Isti) opis.Add("r62 osim oznake zemlje");
                var dovoljno = idIsti || refIsta || kola50 || r62Isti;
                if (!dovoljno && z.Nit && IstiNhm(z) && IsteMase(z)) { dovoljno = true; opis.Add("ista prepiska, NHM i mase ± 1 %"); }
                // ista ponuda KP (ceo broj) + isti NHM + isti broj kola (Bor ID 1657: CUV iz „Status najave_koks“ i „Dokumentacija za predaju“)
                if (!dovoljno && ponuda0.Length > 0 && z.Ponuda == ponuda0 && IstiNhm(z) && brojKola0 > 0 && z.BrojKola == brojKola0) { dovoljno = true; opis.Add("ista ponuda " + ponuda0 + ", NHM i broj kola"); }
                if (!dovoljno) continue;
                opis.Add("relacija");
                var poeni = (kola50 ? 4 : 0) + (r62Isti ? 4 : 0) + (refIsta ? 3 : 0) + (idIsti ? 3 : 0) + (z.Nit ? 1 : 0) + (IstiNhm(z) ? 1 : 0) + (IsteMase(z) ? 1 : 0);
                izbor.Add((z, poeni, string.Join(", ", opis)));
            }
            if (izbor.Count == 0) return (null, null);
            var naj = izbor.OrderByDescending(x => x.poeni).ThenBy(x => x.z.Id).First();
            return (naj.z.Id, "znaci: " + naj.opis);
        }

        private static string N0(string s, int n) => string.IsNullOrEmpty(s) ? "" : s.Length <= n ? s : s.Substring(0, n);

        /// <summary>Dva zapisa TL su isti tovarni list (kopija iz drugog maila sa drugim ključem): ista kola (≥ 80 %) ili iste mase (bar dve, nijedna različita).</summary>
        /// <summary>
        /// v3.2.7 (A, GIPS.pdf UID 1356: „Tara: 580.26 / Btto: 2107.08“ bez jedinice pročitano kao kg – 580,26 kg prema 580 260 kg u ranijem zapisu): ista masa
        /// u granici tolerancije, i kada je jedna pročitana u kg, a druga u t (tačno ×1000).
        /// </summary>
        internal static bool IstaMasa(double x, double y, double tol)
        {
            bool Blizu(double a, double b) => Math.Abs(a - b) <= tol * Math.Max(a, b);
            return Blizu(x, y) || Blizu(x * 1000, y) || Blizu(x, y * 1000);
        }

        internal static bool IstiZapis(ZapisTl a, ZapisTl b)
        {
            // v3.2 (provera 24.11., amonijak UID 259: 001784 / 001792, bruto 955 450 / 954 500 kg): dve RAZLIČITE pouzdane r62 nikad nisu isti list
            // (kao u SpojiKopije) – i kada su mase skoro iste
            if ((a.Kljuc ?? "").StartsWith("r62:", StringComparison.Ordinal) && (b.Kljuc ?? "").StartsWith("r62:", StringComparison.Ordinal))
                return a.Kljuc == b.Kljuc || (a.Kola.Count > 0 && b.Kola.Count > 0 && a.Kola.Intersect(b.Kola).Count() >= 0.8 * Math.Min(a.Kola.Count, b.Kola.Count));
            // v3.3.9 (#140, V7): kopije istog lista bez r62, masa i brojeva kola (isti obrazac, roba, broj kola, stranke) – jedan list, kola se ne sabiraju
            if (IstaKopijaBezKola(a, b) || IstiListPoMasama(a, b)) return true;
            if (a.Kola.Count > 0 && b.Kola.Count > 0)
            {
                var udeoKola = a.Kola.Intersect(b.Kola).Count() / (double)Math.Min(a.Kola.Count, b.Kola.Count);
                if (udeoKola >= 0.8) return true;
                // v3.3.4 (zlatni skup 1703: „CIM JSW…pdf“ i „EXA COMPLETA…pdf“ – dva skena istog lista, neto 702 289 / bruto 1 139 409 kg, brojevi kola
                // pročitani OCR-om različito): iste mase natovarenih kola (neto > 0 i bruto, ± 0,1 %) i isti broj kola (više kola) – isti list;
                // kada broj kola jednog lista nije pročitan, potrebna su i delimično ista kola (≥ 20 %)
                return a.Neto > 0 && b.Neto > 0 && a.Bruto > 0 && b.Bruto > 0
                    && IstaMasa(a.Neto.Value, b.Neto.Value, 0.001) && IstaMasa(a.Bruto.Value, b.Bruto.Value, 0.001)
                    && ((a.BrojKola > 1 && a.BrojKola == b.BrojKola) || ((a.BrojKola == 0 || b.BrojKola == 0) && udeoKola >= 0.2));
            }
            // v3.0 (LDC8): ista referenca (r8), ista grupa robe i isti broj kola – nova verzija istog lista (draft → konačni CIM), i kada
            // se mase razlikuju (draft: tara 643,420; konačni: 651,600)
            if (!string.IsNullOrEmpty(a.Ref) && a.Ref == b.Ref && a.Grupa.Length > 0 && a.Grupa == b.Grupa && a.BrojKola > 1 && a.BrojKola == b.BrojKola) return true;   // samo list za više kola (CIM po vagonu – ID 1654 – ima istu referencu za svaki vagon)
            // v3.0.1 (3.3, Bor ID 1657: VTG UID 66 bez r62 + KP UID 103 → 74 kola): radna verzija (bez r62) i konačna (sa r62) istog lista – i za CUV.
            // Ista grupa robe, isti broj kola (više kola), reference iste ili jedna nije upisana, mase bez većih razlika (± 5 %) → zamena, ne zbir.
            if (a.Kljuc.StartsWith("r62:", StringComparison.Ordinal) != b.Kljuc.StartsWith("r62:", StringComparison.Ordinal) && a.Grupa.Length > 0 && a.Grupa == b.Grupa
                && a.BrojKola > 1 && a.BrojKola == b.BrojKola && (string.IsNullOrEmpty(a.Ref) || string.IsNullOrEmpty(b.Ref) || a.Ref == b.Ref)
                && new[] { (a.Neto, b.Neto), (a.Tara, b.Tara), (a.Bruto, b.Bruto) }.All(m => !(m.Item1 > 0 && m.Item2 > 0) || IstaMasa(m.Item1.Value, m.Item2.Value, 0.05)))
                return true;
            // v3.3.4 (zlatni skup 1703: dva skena istog lista, mase nisu upisane jer r25 nije prošla proveru, a sirovi brojevi r25 su isti – 702289 / 1139409):
            // isti brojevi iz r25 (bar dva, svaki ≥ 1000 kg) i isti broj kola (više kola) – isti list
            if (a.R25 != null && b.R25 != null && a.BrojKola > 1 && a.BrojKola == b.BrojKola)
            {
                var r25a = new HashSet<long>(a.R25.Where(x => x >= 1000)); var r25b = new HashSet<long>(b.R25.Where(x => x >= 1000));
                if (r25a.Count >= 2 && r25a.SetEquals(r25b) && !(a.Neto > 0 && b.Neto > 0 && !IstaMasa(a.Neto.Value, b.Neto.Value, 0.001))) return true;
            }
            int iste = 0, razlicite = 0;
            foreach (var (x, y) in new[] { (a.Neto, b.Neto), (a.Tara, b.Tara), (a.Bruto, b.Bruto) })
                if (x > 0 && y > 0) { if (IstaMasa(x.Value, y.Value, 0.001)) iste++; else razlicite++; }   // v3.0.1 (3.1): kopija = iste mase ± 0,1 %
            // v2.9.2: kopije skena sa jednom masom (Prahovo 05: samo neto 924,4) – ista masa, ista grupa robe i isti broj kola
            // v3.0 (LDC8, UID 789): kopija sa jednom masom bez pročitanog broja kola (0) je isti list za VIŠE kola (ne za list jednih kola –
            // ID 1654: dva vagona uglja mogu imati isti neto 60,130)
            return razlicite == 0 && (iste >= 2 || (iste == 1 && a.Grupa.Length > 0 && a.Grupa == b.Grupa && (a.BrojKola == b.BrojKola || (a.BrojKola == 0 && b.BrojKola > 1) || (b.BrojKola == 0 && a.BrojKola > 1))));
        }

        /// <summary>
        /// v3.2 (provera 24.11., 9.1 GK30 i 9.4 270F): nova verzija istog tovarnog lista u istoj grupi posla – isti list po <see cref="IstiZapis"/>, ili
        /// ista referenca r8 (slova i cifre, „GK30“, „270F“), ista roba (ili nepročitana) i isti broj kola (ili nepročitan): nacrt → konačni CIM,
        /// ispravljen nacrt. Nikad list za jedna kola (CIM po vagonu – ID 1654 – ima istu referencu za svaki vagon).
        /// </summary>
        internal static bool IstaVerzijaLista(ZapisTl a, ZapisTl b) => IstaVerzijaLista(a, b, true);

        /// <summary>
        /// v3.3.12 (Y1/Y2, UID 3451, posao 3702): referenca pročitana OCR-om („SBGT26_SRBOS“) i ista referenca iz teksta PDF-a („SBGT26_SRB05“) – iste posle
        /// zamene znakova koje OCR meša (O↔0, I↔1, S↔5); razmaci, „_“ i „-“ se ne gledaju. Prava razlika cifre (SRB05 / SRB06, 284F / 288F) nije ista.
        /// </summary>
        internal static bool IstaReferencaOcr(string a, string b)
        {
            // code-review 3.3.12: razdvajači ostaju granice (niz razmaka / „_“ / „-“ = jedan razdvajač, „/“ i „.“ ostaju) – „KP 1/26“ ≠ „KP 12/6“
            string N(string s) => Regex.Replace(Regex.Replace((s ?? "").Trim().ToUpperInvariant(), @"[\s_\-]+", "-"), @"[^A-Z0-9/.\-]", "")
                .Replace('O', '0').Replace('I', '1').Replace('S', '5').Replace('B', '8');   // v3.5.0 (D3.6): i B↔8 – samo za poređenje
            var x = N(a); var y = N(b);
            return x.Count(char.IsLetterOrDigit) >= 3 && x == y;
        }

        /// <summary>
        /// v3.3.13 (D6, R-L430): grupe cifara sirove r8 posle OCR zamena (O→0, I→1, S→5) – razdvajači su granice. Bez obe sirove r8 (zapis pre 3.3.13) – true.
        /// </summary>
        internal static bool IsteGrupeCifara(string a, string b)
        {
            if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) return true;
            List<string> G(string s) => Regex.Matches(s.ToUpperInvariant().Replace('O', '0').Replace('I', '1').Replace('S', '5'), @"\d+").Cast<Match>().Select(m => m.Value).ToList();
            return G(a).SequenceEqual(G(b));
        }

        /// <summary><paramref name="iIstiZapis"/> = false: samo po referenci (traženje posla među svim poslovima – ista kola se vraćaju u sledećem obrtu).</summary>
        internal static bool IstaVerzijaLista(ZapisTl a, ZapisTl b, bool iIstiZapis)
        {
            if (a == null || b == null || a.GrupaPosla != b.GrupaPosla) return false;
            // dve različite pouzdane r62 su dva tovarna lista (amonijak UID 259: 001784 i 001792, po 12 kola, ista referenca), ne verzije
            if ((a.Kljuc ?? "").StartsWith("r62:", StringComparison.Ordinal) && (b.Kljuc ?? "").StartsWith("r62:", StringComparison.Ordinal) && a.Kljuc != b.Kljuc) return false;
            if (iIstiZapis && IstiZapis(a, b)) return true;
            if (a.Neto > 0 && b.Neto > 0 && Math.Abs(a.Neto.Value - b.Neto.Value) > 0.1 * Math.Max(a.Neto.Value, b.Neto.Value)) return false;
            var r = a.Ref ?? "";
            // v3.3.12 (Y1, UID 3451): referenca OCR-a i teksta iste posle O/0, I/1, S/5 (SBGT26SRBOS = SBGT26SRB05) – ista verzija, ne drugi list (27, ne 54)
            // code-review 3.3.12: cifra i slovo se traže u OBE reference (odluka ne zavisi od redosleda argumenata)
            bool Oznaka(string x) => Regex.IsMatch(x ?? "", @"\d") && Regex.IsMatch(x ?? "", "[A-Z]");
            if (r.Length < 3 || !(r == (b.Ref ?? "") || IstaReferencaOcr(r, b.Ref)) || !Oznaka(r) || !Oznaka(b.Ref)) return false;
            // v3.3.13 (D6, R-L430): kada oba zapisa imaju sirovu r8, grupe cifara moraju biti iste („KP 1/26“ = [1, 26] ≠ „KP 12/6“ = [12, 6])
            if (!IsteGrupeCifara(a.RefSirova, b.RefSirova)) return false;
            if (a.Grupa.Length > 0 && b.Grupa.Length > 0 && a.Grupa != b.Grupa) return false;
            if (a.BrojKola == 1 || b.BrojKola == 1) return false;
            return a.BrojKola == 0 || b.BrojKola == 0 || a.BrojKola == b.BrojKola;
        }

        /// <summary>
        /// v3.2 (provera 24.11., 9.1 i 9.4): posao u kome je ranija verzija istog lista (<see cref="IstaVerzijaLista"/>) u istoj grupi i sa istom
        /// Stanicom2 – poredi se zapis grupe (referenca, r62, kola), ne zaglavlje posla (GK30 je grupa 2 posla exGK33). Tačno jedan posao.
        /// </summary>
        private (int? id, string opis) PosaoPoVerzijiLista(VozListova voz, int? bez = null)
        {
            // v3.3.9 (#140, V7, UID 2991 → posao 4542, duplikat 3697): i list bez reference za više kola – kopija ranijeg lista bez kola i r62 (IstaKopijaBezKola)
            var zapisi = voz.Listovi.Select(ZapisTl.Iz).Where(z => !string.IsNullOrEmpty(z.Ref) || z.BrojKola > 1 || (z.Neto >= 10 && z.Tara > 0 && z.Bruto > 0)).ToList();
            if (zapisi.Count == 0) return (null, null);
            var st2 = voz.Listovi.Select(x => x.P.V.TryGetValue("Stanica2ID", out var v) ? v as int? : null).FirstOrDefault(x => x.HasValue);
            var nadjeni = new List<(int id, string opis)>();
            using (var cmd = Komanda(@"SELECT p.JobID, p.TekstIzDokumenta, j.Stanica2ID FROM planiranje.tmpJobsPolje p JOIN planiranje.tmpJobs j ON j.ID = p.JobID
WHERE p.TeretnicaID IS NULL AND p.Kolona LIKE 'TL:%' AND j.Kreirano >= DATEADD(day, -@dana, SYSDATETIME())" + Iz("j") + Aktivan("j"), "@dana", DanaZaVezu))
            using (var r = cmd.ExecuteReader())
                while (r.Read())
                {
                    ZapisTl t; try { t = JsonConvert.DeserializeObject<ZapisTl>(r.IsDBNull(1) ? "" : r.GetString(1)); } catch { continue; }
                    if (t == null) continue;
                    var js2 = r.IsDBNull(2) ? (int?)null : r.GetInt32(2);
                    if (st2.HasValue && js2.HasValue && st2 != js2) continue;
                    var z = zapisi.FirstOrDefault(x => (!string.IsNullOrEmpty(x.Ref) && IstaVerzijaLista(t, x, false)) || IstaKopijaBezKola(t, x) || IstiListPoMasama(t, x));
                    var jid = r.GetInt32(0);
                    if (bez.HasValue && jid == bez.Value) continue;   // v3.3.9 (V1/F6): posao koji je provera obrta / stanica upravo odbila
                    if (z != null && !nadjeni.Any(n => n.id == jid))
                        nadjeni.Add((jid, (IstaKopijaBezKola(t, z) ? "kopija istog lista (isti obrazac, roba, " + z.BrojKola + " kola, pošiljalac i primalac)" : IstiListPoMasama(t, z) ? "isti list po masama (neto " + z.Neto + " t, tara " + z.Tara + " t, bruto " + z.Bruto + " t)" : "ranija verzija istog lista" + (z.Ref.Length > 0 ? " " + z.Ref : "")) + " u grupi " + z.GrupaPosla + " posla " + jid));
                }
            return nadjeni.Count == 1 ? (nadjeni[0].id, nadjeni[0].opis) : (null, null);
        }

        /// <summary>v3.0: nova verzija lista preuzima iz ranije ono što sama nema (sken bez broja kola, kopija sa samo netom).</summary>
        internal static void DopuniZapis(ZapisTl novi, ZapisTl stari)
        {
            if (novi.Neto == null && stari.Neto != null && novi.Tara == null && novi.Bruto == null) { novi.Neto = stari.Neto; }
            // nova verzija sa delimičnim masama (samo neto) zadržava taru/bruto ranije pune verzije kada se neto slaže
            if (novi.Neto.HasValue && stari.Neto.HasValue && Math.Abs(novi.Neto.Value - stari.Neto.Value) <= 0.005 * Math.Max(novi.Neto.Value, stari.Neto.Value))
            { if (novi.Tara == null) novi.Tara = stari.Tara; if (novi.Bruto == null) novi.Bruto = stari.Bruto; }
            if (novi.BrojKola == 0) novi.BrojKola = stari.BrojKola;
            if (novi.Kola.Count == 0) novi.Kola = stari.Kola.ToList();
            if (string.IsNullOrEmpty(novi.Ref)) novi.Ref = stari.Ref;
            if (string.IsNullOrEmpty(novi.Nhm4)) { novi.Nhm4 = stari.Nhm4; novi.NhmId = stari.NhmId; }
        }

        private static readonly string[] KoloneZaglavlja =
        {
            "PlatilacID", "OrganizatorID", "TipPrevozaID", "OtpravnaID", "UputnaID", "Status", "PreuzimaOdID", "PredajeOperateruID", "PredajePartneruID",
            "Stanica1ID", "Stanica2ID", "Stanica3ID", "ETD", "KljucPosiljke", "Referenca", "BrojPonude", "KPTovarniList",
        };

        /// <summary>
        /// v2.9.1 (tačka 4): voz (tovarni listovi istog maila sa istom deonicom KP) → jedan posao. Postojeći posao: ključ bilo kog lista,
        /// isti voz i relacija, dosije sa istom deonicom, povratak praznih kola. Zapisi TL svih listova posla daju grupe (1 = natovarena,
        /// 2 = prazna / druga roba; više od dve → Napomena); zaglavlje iz glavnog lista grupe 1 (samo kada je taj list u ovom mailu).
        /// </summary>
        /// <summary>
        /// v3.3.4 (zlatni skup 1375: glavni list – sken sa 23 kola – nema referencu, a tekstualni CIM istog voza ima r8 „Train no: 279F“): prazna referenca
        /// i broj ponude glavnog lista se popunjavaju iz drugog lista iste grupe istog voza (drugi dokument samo popunjava prazno).
        /// </summary>
        private static void DopuniPraznoIzVoza(ListPosla glavni, IEnumerable<ListPosla> drugi)
        {
            var lista = drugi.ToList();
            foreach (var kp in new[] { "Referenca", "BrojPonude" })
            {
                if (glavni.P.V.TryGetValue(kp, out var gv) && !string.IsNullOrWhiteSpace(Convert.ToString(gv))) continue;
                var donor = lista.FirstOrDefault(x => x.P.V.TryGetValue(kp, out var dv) && !string.IsNullOrWhiteSpace(Convert.ToString(dv)));
                if (donor == null) continue;
                glavni.P.V[kp] = donor.P.V[kp];
                glavni.P.Poreklo.RemoveAll(po => po.Kolona == kp);
                glavni.P.Poreklo.AddRange(donor.P.Poreklo.Where(po => po.Kolona == kp));
            }
        }

        private int UpisiVoz(VozListova voz, MailZaUpis m, IshodUpisa ishod)
        {
            string cit18Bez = null, cit18Kandidati = "";
            // v3.0.2 (4): CIT 18 – otkačena kola: vezuje se za posao originalne pošiljke (isti r62 / broj otpravljanja) kao napomena, ne kao
            // nov posao; bez originala – nov posao uz INTERNO „CIT 18 bez originalnog lista“
            if (voz.Listovi.All(x => x.P.Cit18))
            {
                int? orig = null;
                foreach (var l in voz.Listovi) { orig = PosaoPoKljucu(l.P.KljucPosiljke); if (orig != null) break; }
                if (orig == null)
                    foreach (var l in voz.Listovi.Where(x => x.P.BrojOtpravljanja.Length >= 5))
                        if (Skalar("SELECT TOP 1 ID FROM planiranje.tmpJobs WHERE KljucPosiljke LIKE @k" + Iz() + Aktivan() + " ORDER BY ID DESC", "@k", "%-" + l.P.BrojOtpravljanja) is object o && o != DBNull.Value) { orig = Convert.ToInt32(o); break; }
                var kolaCit = string.Join(", ", voz.Listovi.SelectMany(x => x.P.Kola).Distinct().Select(PosaoIzDokumenata.BrojZaNapomenu));
                // v3.0.3 (2.1, UID 184 → posao UID 230): r62 nije upareno – ponuda + relacija + roba + period (± 10 dana)
                if (orig == null) { var (oj, kand) = Cit18PoZnacima(ZnaciCit18Lista(voz.Listovi[0], m), null); orig = oj; cit18Kandidati = kand; }
                if (orig != null)
                {
                    var t = "CIT 18 – otkačena kola " + (kolaCit.Length > 0 ? kolaCit : "(broj kola nije pročitan)") + " (" + string.Join(", ", voz.Listovi.Select(x => x.Oznaka)) + ")";
                    var stara = Skalar("SELECT Napomena FROM planiranje.tmpJobs WHERE ID = @id", "@id", orig.Value) as string;
                    if (NapomenaRedovi(stara, new[] { t }) is string nap18) Izvrsi("UPDATE planiranje.tmpJobs SET Napomena = @n WHERE ID = @id", "@n", nap18, "@id", orig.Value);
                    Istorija(orig, null, null, null, null, voz.Listovi.Select(x => x.DokId).FirstOrDefault(x => x.HasValue), "CIT18", PodaciPosla.Skrati(t, 400));
                    ishod.Napomene.Add(t + " → napomena uz posao " + orig);
                    return orig.Value;
                }
                ishod.Interno.Add("CIT 18 bez originalnog lista – nov posao (otkačena kola " + kolaCit + ")" + (cit18Kandidati.Length > 0 ? "; kandidati: " + cit18Kandidati : ""));
                cit18Bez = "CIT 18 – otkačena kola " + (kolaCit.Length > 0 ? kolaCit : "(broj kola nije pročitan)") + " (" + string.Join(", ", voz.Listovi.Select(x => x.Oznaka)) + ")";
            }
            SpojiPosloveDelovaVoza(voz, m, ishod);   // v3.8.3 (B11)
            int? id = null; var veza = "";
            // v3.3.8 (R-L363, UID 2863 voz 7 → posao 2546 voz 6): ključ „ref:<r8>|otpravna|uputna“ nije isti list – referenca je često broj ugovora / ponude
            // (KP 42/26) zajednički za sve vozove relacije; veza po njemu je slaba i prolazi proveru drugih stanica i drugog obrta kao ostale veze
            foreach (var l in voz.Listovi) { id = PosaoPoKljucu(l.P.KljucPosiljke); if (id != null) { veza = (VezaPoReferenci(l.P.KljucPosiljke) ? "referenca i relacija " : "ključ ") + l.P.KljucPosiljke; break; } }
            // v3.0.1 (3.5, YU DIN UID 54): dosije je prepoznao isti tovarni list iz ranijeg maila – mail ide u posao tog maila i kada je r62 nesiguran
            if (id == null)
                foreach (var l in voz.Listovi.Where(x => !string.IsNullOrEmpty(x.P.DosijeVeza)))
                    if (PosaoMaila(l.P.DosijeVeza, m) is int jd0)
                    {
                        id = jd0; veza = "dosije: isti tovarni list kao " + l.P.DosijeVeza + (l.P.OverenaVerzija ? " (skenirana i overena verzija)" : "");
                        foreach (Match u in Regex.Matches(l.P.DosijeVeza, @"UID (\d+)")) istiListIzUid.Add(long.Parse(u.Groups[1].Value));
                        break;
                    }
            // v3.2.1 (tačka 1, TIK: 16 listova dolazak u Crveni Krst, list 9 „tranzit“ sa uputnom Kapikule): list čija vrsta (dolazak/odlazak/tranzit/
            // domaći) odstupa od izrazite većine listova voza (≥ 3 lista, većina bar 2/3) je verovatno loše pročitan – INTERNO, ne utiče na zaglavlje
            // ni na vrstu posla (vrsta zapisa = vrsta većine)
            var odstupaju = new HashSet<ListPosla>();
            var vrsteListova = voz.Listovi.GroupBy(x => x.P.VrstaLista ?? "").OrderByDescending(g => g.Count()).ToList();
            if (voz.Listovi.Count >= 3 && vrsteListova.Count > 1 && vrsteListova[0].Key.Length > 0 && vrsteListova[0].Count() * 3 >= voz.Listovi.Count * 2)
                foreach (var l in vrsteListova.Skip(1).SelectMany(g => g))
                {
                    odstupaju.Add(l);
                    ishod.Interno.Add("List " + l.Oznaka + " odstupa od većine listova voza (" + (l.P.VrstaLista ?? "?").ToLowerInvariant() + (l.Uputna is int ul ? ", uputna " + MestoStanice(ul) : "")
                                      + "; većina: " + vrsteListova[0].Key.ToLowerInvariant() + ", " + vrsteListova[0].Count() + " od " + voz.Listovi.Count + ") – ne utiče na zaglavlje ni vrstu posla; proveriti list.");
                    l.P.VrstaLista = vrsteListova[0].Key;
                }
            // v3.7.0 (A7): voz za više uputnih stanica – Stanica2 posla je stanica sa najviše kola (glavni list je list te stanice), ostale uputne idu u stavke teretnice
            var vecinska = VecinskaStanica2(voz.Listovi.Where(x => !odstupaju.Contains(x)).ToList());
            if (vecinska.razlog != null) ishod.Interno.Add("Voz za više stanica (" + vecinska.razlog + "): " + vecinska.opis + " – Stanica2 posla je stanica sa najviše kola, uputna ostalih kola je u stavkama teretnice; proveriti (odluka 21.12., A7).");
            var glavni0 = voz.Listovi.Where(x => !odstupaju.Contains(x)).OrderByDescending(x => !x.P.Prazna)
                .ThenByDescending(x => vecinska.st2.HasValue && Cvor(x.P.V.TryGetValue("Stanica2ID", out var s2g) ? s2g as int? : null) == vecinska.st2)
                .ThenByDescending(x => x.BrojKola).First();
            DopuniPraznoIzVoza(glavni0, voz.Listovi.Where(x => x != glavni0 && !odstupaju.Contains(x) && x.P.Smer == glavni0.P.Smer));
            // v3.4.0 (A15, odluka 16.12. t. 11): oznaka voza (F = pun, E ili bez oznake = prazan) protivreči dokumentu (prazna kola / NHM 9921-9922 ili neto) → INTERNO
            {
                var ozn = OznakaVozaIzTeksta(voz.Listovi.Select(x => x.P.V.TryGetValue("Referenca", out var rv) ? rv as string : "")
                    .Concat(voz.Listovi.Select(x => System.IO.Path.GetFileNameWithoutExtension(x.Fajl ?? "")))
                    // code-review 3.4.0: goli broj bez E/F (r8 = broj narudžbine „70123“, fajl „2603.pdf“) nije oznaka voza – samo uz E/F ili „voz/train/Zug N“
                    .Where(t => !System.Text.RegularExpressions.Regex.IsMatch(t ?? "", @"^\s*\d+\s*$")));
                bool? pun = voz.SvaPrazna ? false : voz.Listovi.All(x => !x.P.Prazna) && voz.Listovi.Any(x => x.P.NetoKg > 0) ? true : (bool?)null;
                var osnov = pun == false ? "prazna kola" : pun == true ? "neto " + (voz.Listovi.Sum(x => x.P.NetoKg ?? 0) / 1000).ToString("0.###", CultureInfo.InvariantCulture) + " t" : null;
                if (ProtivrecnostOznakeVoza(ozn, pun, osnov) is string pro) ishod.Interno.Add("Tovarni list " + glavni0.Oznaka + ": " + pro);
            }
            // v3.2 (provera 24.11., 9.1 / 9.4): nova verzija lista koji je već u nekoj grupi posla (GK30 nacrt → konačni CIM u grupi 2 posla 1146;
            // 270F ispravljen nacrt sa drugom uputnom) – isti posao, zapis se zamenjuje
            if (id == null && PosaoPoVerzijiLista(voz) is var pv && pv.id.HasValue) { id = pv.id; veza = pv.opis; }
            if (id == null && glavni0.P.BrojVoza.Length > 0 && glavni0.Otpravna is int o0 && glavni0.Uputna is int u0)
            {
                var isti = NedavniPoslovi().Where(j => ExcelCitac.BrojVozaIzReference(j.Referenca) == glavni0.P.BrojVoza && j.Otpravna == o0 && j.Uputna == u0).OrderByDescending(j => j.Id).FirstOrDefault();
                if (isti != null) { id = isti.Id; veza = "isti voz " + glavni0.P.BrojVoza + " i relacija"; }
            }
            // v2.9.2 (3a.1): r62 nije pouzdan ključ – posao po zbiru znakova (ID iz naslova / r8 / kola + relacija, …)
            if (id == null && PosaoPoZnacima(voz, m) is var zn && zn.id.HasValue) { id = zn.id; veza = zn.opis; }
            if (id == null && PosaoIzDosijeaIsteDeonice(m, voz) is int jd) { id = jd; veza = "isti dosije i deonica KP"; }
            // v3.3.6 (K8.3, L2.2, L3.1): ista grupa postojećeg posla (≥ 80 % istih kola ili isti broj voza) – nova verzija, ne nov posao
            if (id == null && PosaoIsteGrupe(voz, m, ishod) is var ig && ig.id.HasValue) { id = ig.id; veza = ig.opis; }
            // v3.2 (tačka 2.3, korak 2): par grupa – dolazak i odlazak oko iste Stanice2 (zamenjuje „povratak praznih“ iz 3.0)
            var smer = glavni0.P.Smer == 2 ? 2 : 1;
            var parGrupa = false; string opisPara = null;
            if (id == null && (glavni0.P.VrstaLista == "DOLAZAK" || glavni0.P.VrstaLista == "ODLAZAK") && ParGrupa(voz, m, ishod) is var par && par.id.HasValue)
            { id = par.id; parGrupa = true; opisPara = par.opis; veza = "grupa " + smer + " vezana uz posao " + par.id + ": " + par.opis; }
            // v3.3.0 (A4, UID 1647 → posao 2299): veza koja nije isti ključ lista (dosije, verzija, znaci) ne sme da prepiše stanice grupe koja već postoji –
            // druge stanice znače drugi tovarni list: list se ne upisuje u taj posao (INTERNO „drugi tovarni list?“) i ide kao nov posao
            // v3.8.2 (B16, voz 306: CIM_306_1 → Venezia, 23.12. isti dan ispravljen CIM_306_2 → Poggio Rusco otvorio drugi posao istog voza): ispravljen
            // list istog voza (≤ 2 dana) ostaje u svom poslu; stanica posla se ne menja (invarijanta A4 – menja je CIT 7 ili ručni unos), INTERNO niže
            if (id.HasValue && !parGrupa && !JakaVeza(veza) && !noviPosloviMaila.Contains(id.Value) && !IspravkaIstogVoza(id.Value, glavni0, smer, m)
                && DrugeStanice(id.Value, glavni0, smer, !veza.StartsWith("ključ", StringComparison.Ordinal), m) is string drugeSt)
            {
                ishod.Interno.Add("Posao " + id + ": " + string.Join(", ", voz.Listovi.Select(x => x.Oznaka)) + " nosi druge stanice (" + drugeSt + ") – drugi tovarni list? Nije upisan u posao " + id
                                  + " (veza je bila: " + veza + "); stanice posla menja samo CIT 7 ili ručni unos.");
                Istorija(id, null, null, null, null, voz.Listovi.Select(x => x.DokId).FirstOrDefault(x => x.HasValue), "NOVA_VERZIJA_CIM", PodaciPosla.Skrati("INVARIJANTA (A4): drugi tovarni list? " + drugeSt + " – nije upisan (veza: " + veza + ")", 400));
                ishod.InvarijantiZaustavilo++;
                var odbijenpar2 = id; id = null; veza = "";
                // v3.3.9 (V1/F6, voz 291): ključ je našao pogrešan (stari / drugi) posao – isti list po verziji ili masama u drugom poslu ipak važi
                if (PosaoPoVerzijiLista(voz, odbijenpar2) is var pvpar2 && pvpar2.id.HasValue && pvpar2.id != odbijenpar2 && DrugiObrt(pvpar2.id.Value, glavni0, smer, m.Primljeno) == null && DrugeStanice(pvpar2.id.Value, glavni0, smer, true) == null)
                { id = pvpar2.id; veza = pvpar2.opis; }
                else if (glavni0.P.VrstaLista == "DOLAZAK" || glavni0.P.VrstaLista == "ODLAZAK")
                    if (ParGrupa(voz, m, ishod) is var par2 && par2.id.HasValue) { id = par2.id; parGrupa = true; opisPara = par2.opis; veza = "grupa " + smer + " vezana uz posao " + par2.id + ": " + par2.opis; }
            }
            // v3.3.5 (C1, B11 – šatl: voz 280 svake nedelje, CIM 280F od 2.12. upisan u posao 280F od 25.11.): veza koja nije isti ključ lista (isti voz i relacija,
            // verzija lista, znaci, dosije) ne vodi u posao čija ista grupa ima listove sa datumom udaljenim više od 4 dana – to je drugi obrt (nov posao)
            // v3.3.9 (#139): drugi obrt se proverava za svaku vezu osim punog r62; ključ po referenci koja je broj voza (ref:284F|231|480, 3.3.6 K8)
            // odvaja se samo pri sigurnom razmaku (> ObrtDrugiDana – voz 291: 04.12. / 10.12.), ne u nesigurnoj zoni 3–4 dana (284F: 30.11. / 04.12.)
            if (id.HasValue && !parGrupa && !JakaVeza(veza) && !noviPosloviMaila.Contains(id.Value) && DrugiObrt(id.Value, glavni0, smer, m.Primljeno) is string drugiObrt
                && !(veza.StartsWith("ključ ref:", StringComparison.Ordinal) && drugiObrt.Contains("nesigurno")))
            {
                ishod.Interno.Add("Posao " + id + ": " + string.Join(", ", voz.Listovi.Select(x => x.Oznaka)) + " je drugi obrt (" + drugiObrt + ") – nov posao (veza je bila: " + veza + ").");
                Istorija(id, null, null, null, null, voz.Listovi.Select(x => x.DokId).FirstOrDefault(x => x.HasValue), "NOVA_VERZIJA_CIM", PodaciPosla.Skrati("drugi obrt: " + drugiObrt + " – nije upisan (veza: " + veza + ")", 400));
                var odbijenpar3 = id; id = null; veza = "";
                // v3.3.9 (V1/F6, voz 291): ključ je našao pogrešan (stari / drugi) posao – isti list po verziji ili masama u drugom poslu ipak važi
                if (PosaoPoVerzijiLista(voz, odbijenpar3) is var pvpar3 && pvpar3.id.HasValue && pvpar3.id != odbijenpar3 && DrugiObrt(pvpar3.id.Value, glavni0, smer, m.Primljeno) == null && DrugeStanice(pvpar3.id.Value, glavni0, smer, true) == null)
                { id = pvpar3.id; veza = pvpar3.opis; }
                else if (glavni0.P.VrstaLista == "DOLAZAK" || glavni0.P.VrstaLista == "ODLAZAK")
                    if (ParGrupa(voz, m, ishod) is var par3 && par3.id.HasValue) { id = par3.id; parGrupa = true; opisPara = par3.opis; veza = "grupa " + smer + " vezana uz posao " + par3.id + ": " + par3.opis; }
            }
            // v3.3.9 (A, N5): prvi tovarni list istog voza dopunjuje posao iz najave (NAJAVLJENO) – ne otvara drugi posao
            var izNajave = false;   // v3.4.0 (code-review): PosaoIzNajaveZaVoz sam piše istoriju NAJAVLJENO → STIGLA
            // v3.5.0 (A4.7): broj kola i bruto celog voza (svi listovi maila istog voza) – zbir najava (6313 + 6703 = list 6704)
            var kolaVozaN = voz.Listovi.Sum(x => x.BrojKola);
            var brutoVozaN = voz.Listovi.All(x => x.P.BrutoKg.HasValue) ? (decimal?)Math.Round((decimal)voz.Listovi.Sum(x => x.P.BrutoKg.Value) / 1000m, 3) : null;
            if (id == null && PosaoIzNajaveZaVoz(glavni0, smer, m, ishod, kolaVozaN, brutoVozaN) is int idNaj) { id = idNaj; veza = "posao iz najave " + idNaj; izNajave = true; }
            // v3.8.4 (K2): bez obzira kojom vezom je nađen, otkazan posao se ne dopunjuje – nov tovarni list otvara nov posao
            if (id.HasValue && !izNajave && Otkazan(id.Value))
            {
                ishod.Interno.Add("Tovarni list " + glavni0.Oznaka + " odgovara poslu " + id + " (" + veza + "), koji je OTKAZANO – posao nije menjan, otvoren je nov posao; proveriti (v3.8.4 K2).");
                id = null; veza = ""; parGrupa = false;
            }
            var najaveZbir = id == null ? najaveZaPripajanje : null;
            // v3.4.0 (A5, O9, R-L459 – UID 3561/3621 „JCI i CIM za voz 300“: uputna „анца - )Кмбри о ITALY“ otvorila 6011/6661 pored posla najave): CIM sa
            // nečitljivom stanicom ide u posao istog voza i iste druge stanice samo uz ≥ 80 % istih kola (1.1.1); inače nov posao + INTERNO sa kandidatom
            if (id == null && PosaoIstogVozaNecitljivaStanica(voz, glavni0, m, ishod) is int idNs)
            {
                // šatl: isti broj voza i ista kola nedelju kasnije je drugi obrt (B11) – nov posao
                if (DrugiObrt(idNs, glavni0, smer, m.Primljeno) is string doNs)
                    ishod.Interno.Add("Tovarni list " + glavni0.Oznaka + ": nečitljiva stanica, isti voz i ista kola kao posao " + idNs + ", ali drugi obrt (" + doNs + ") – nov posao, proveriti (O9).");
                else { id = idNs; veza = "isti voz, nečitljiva stanica, ista kola (A5) – posao " + idNs; }
            }
            // v3.6.0 (A13 – M9 1735/5815: „FW: Dokumentacija za predaju ID 1705“ 14.12. sa istim listovima kao 26.11. otvorio 5815, jer je ključ drugačiji –
            // „list:…“ iz 3.3.x, „ref:KP04826“ sada): ista relacija, isti broj kola i iste tri mase (bruto, neto, tara ±0,01 t) kao aktivan posao = ista pošiljka
            if (id == null && IstaPosiljkaPoMasama(glavni0, smer, kolaVozaN, voz, m.Primljeno) is int idM)
            {
                id = idM; veza = "ista relacija, broj kola i mase (bruto/neto/tara) kao posao " + idM + " – ista pošiljka (v3.6.0 A13)";
                ishod.Interno.Add("Tovarni list " + glavni0.Oznaka + ": ključ pošiljke se razlikuje, a relacija, broj kola i sve tri mase su iste kao kod posla " + idM + " – nova verzija tog posla, nov posao nije otvoren (v3.6.0 A13).");
            }
            // v3.7.0 (C1, N50 8549/8650): jedna funkcija identiteta voza (kola, r62, oznaka voza, relacija, mase, nit, ID najave; veto: drugi obrt, suprotan smer, > 45 dana)
            // (posao sa drugim stanicama grupe – A4 3.3.0 – nikad: drugi tovarni list)
            if (id == null && !(glavni0.P.VrstaLista == "TRANZIT") && PosaoIstogIdentiteta(voz, glavni0, smer, m, kolaVozaN, ishod) is int idI)
            {
                if (DrugeStanice(idI, glavni0, smer, true, m) is string drugeI)
                    ishod.Interno.Add("Tovarni list " + glavni0.Oznaka + ": isti identitet voza kao posao " + idI + ", ali druge stanice (" + drugeI + ") – nov posao, proveriti (v3.7.0 C1).");
                else { id = idI; veza = "isti identitet voza kao posao " + idI + " (v3.7.0 C1)"; }
            }
            if (!izNajave && id.HasValue && PosaoIzNajave && !parGrupa && Skalar("SELECT COUNT(*) FROM planiranje.tmpJobs WHERE ID = @j AND StanjeGrupe" + smer + " = @s AND (" + UslovCekaDokumentaciju("Napomena") + " OR " + UslovRucniKljuc + ")", "@j", id.Value, "@s", StanjeNajavljeno) is int nNaj && nNaj > 0)
                Istorija(id.Value, null, "StanjeGrupe" + smer, StanjeNajavljeno, "STIGLA", glavni0.DokId, "DOGADJAJ", PodaciPosla.Skrati("NAJAVA → dokument " + glavni0.Oznaka + " (UID " + m.Uid + ", " + veza + ")", 400));
            var povratak = false;   // v3.2: povratak praznih je grupa 2 (odlazak) – zaglavlje se ne gazi kroz parGrupa
            if (veza.Length > 0 && !veza.StartsWith("ključ", StringComparison.Ordinal)) ishod.Napomene.Add(voz.Listovi.Count + " tovarnih listova → posao " + id + " (" + veza + ")");

            // zapisi TL: postojeći + listovi ovog maila
            var tl = id.HasValue ? ZapisiTl(id.Value) : new Dictionary<string, ZapisTl>(StringComparer.Ordinal);
            var noviKljucevi = new HashSet<string>();
            var alias = new Dictionary<string, string>(StringComparer.Ordinal);
            // v3.2.1 (17.10): listovi ovog maila koji su nova verzija ranijeg ISTOG lista iste grupe (isti ključ, kopija/verzija, overena verzija)
            var verzije = new HashSet<string>(StringComparer.Ordinal);
            // v3.2.2 (odluka 1): nova verzija istog lista sa drugom vrstom (domaći → dolazak…) – stara vrsta, nova vrsta, dokument ranije verzije
            var promeneVrste = new List<(string stara, string nova, int? dok)>();
            int? DokZapisa(string kolonaTl) => id.HasValue && Skalar("SELECT TOP 1 DokumentID FROM planiranje.tmpJobsPolje WHERE JobID = @j AND TeretnicaID IS NULL AND Kolona = @k", "@j", id.Value, "@k", kolonaTl) is object d0 && !(d0 is DBNull) ? Convert.ToInt32(d0) : (int?)null;
            void PromenaVrste(ZapisTl stari0, ZapisTl novi0, string kolonaTl)
            {
                if (stari0.VrstaLista.Length > 0 && novi0.VrstaLista.Length > 0 && stari0.VrstaLista != novi0.VrstaLista) promeneVrste.Add((stari0.VrstaLista, novi0.VrstaLista, DokZapisa(kolonaTl)));
            }
            // v3.3.10 (C1, code-review): posao koji je spojen tranzit (oba smera) – granice posla za nov list povratka
            var zt = id.HasValue ? Red("SELECT VrstaPosla, StanjeGrupe2, Stanica1ID, Stanica3ID FROM planiranje.tmpJobs WHERE ID = @id", "@id", id.Value) : null;
            int? ZtI(string k) => zt != null && zt.TryGetValue(k, out var v) && v is int i ? i : (int?)null;
            var ztOba = zt != null && TranzitObaSmera(zt.TryGetValue("VrstaPosla", out var ztv) ? ztv as string : null, zt.TryGetValue("StanjeGrupe2", out var zts) ? zts as string : null);
            foreach (var l in voz.Listovi)
            {
                var z = ZapisTl.Iz(l); z.Povratak = povratak;
                // v3.3.11 (X1, #152, UID 3180 EXA 23628 + EXA 23629): drugi list istog voza sa istim ključem u ovom mailu (bez r62 i kola, druge mase) je poseban
                // zapis – inače prepisuje prvi i mase se ne sabiraju (jedan voz, više listova = mase se sabiraju, #3)
                if (noviKljucevi.Contains(KolonaTl(z.Kljuc)) && DodatakKljucaDrugogLista(tl[KolonaTl(z.Kljuc)], z) is string dod)
                {
                    l.KljucDodatak = dod;
                    z = ZapisTl.Iz(l); z.Povratak = povratak;
                    ishod.Napomene.Add("tovarni list " + l.Oznaka + " ima isti ključ kao drugi list ovog maila, a druge mase – drugi list istog voza (mase se sabiraju)");
                }
                if (tl.TryGetValue(KolonaTl(z.Kljuc), out var tr0) && PovratakTranzitaOstaje(tr0, z)) z.Smer = 2;   // v3.3.10 (C1)
                else if (z.VrstaLista == "TRANZIT" && z.Smer != 2 && PovratakPoGranicama(ztOba, ZtI("Stanica1ID"), ZtI("Stanica3ID"), l.Stanica1, l.Stanica3)) z.Smer = 2;
                if (tl.TryGetValue(KolonaTl(z.Kljuc), out var isti0) && !noviKljucevi.Contains(KolonaTl(z.Kljuc)))
                {
                    if (isti0.GrupaPosla == z.GrupaPosla) verzije.Add(z.Kljuc);
                    PromenaVrste(isti0, z, KolonaTl(z.Kljuc));
                }
                // v3.0.1 (3.5): overena verzija već upisanog lista (dosije) – isti list: dopunjuje postojeći zapis iste grupe, ne dodaje kola ni mase
                if (l.P.OverenaVerzija && !tl.ContainsKey(KolonaTl(z.Kljuc)))
                {
                    var postojeci = tl.Where(kv => !noviKljucevi.Contains(kv.Key) && (kv.Value.Grupa == z.Grupa || z.Grupa.Length == 0)).OrderByDescending(kv => kv.Value.BrojKola).Select(kv => kv.Key).FirstOrDefault();
                    if (postojeci != null)
                    {
                        DopuniZapis(tl[postojeci], z);
                        alias[KolonaTl(z.Kljuc)] = postojeci;
                        verzije.Add(z.Kljuc);
                        ishod.Napomene.Add("tovarni list " + l.Oznaka + " je skenirana i overena verzija lista " + postojeci + " (" + l.P.DosijeVeza + ") – isti zapis");
                        continue;
                    }
                }
                // v3.0 (LDC8, UID 789): isti list dva puta u istom mailu (konačni CIM i kopija „ex docs“ sa drugim ključem) – jedan zapis
                // v3.2 (provera 24.11., amonijak UID 259): u istom mailu dva lista sa RAZLIČITIM masama (neto 536,5 / 535,2 t) nisu isti list ni kada
                // jednom r62 nije pročitana – „radna i konačna verzija“ (± 5 %) važi samo između mailova
                bool RazliciteMase(ZapisTl a, ZapisTl b) => new[] { (a.Neto, b.Neto), (a.Tara, b.Tara), (a.Bruto, b.Bruto) }.Any(x => x.Item1 > 0 && x.Item2 > 0 && Math.Abs(x.Item1.Value - x.Item2.Value) > 0.001 * Math.Max(x.Item1.Value, x.Item2.Value));
                var istiUMailu = tl.Where(kv => noviKljucevi.Contains(kv.Key) && kv.Key != KolonaTl(z.Kljuc) && IstiUIstomMailu(kv.Value, z) && !RazliciteMase(kv.Value, z)).Select(kv => kv.Key).FirstOrDefault();
                if (istiUMailu != null)
                {
                    DopuniZapis(tl[istiUMailu], z);
                    alias[KolonaTl(z.Kljuc)] = istiUMailu;
                    if (tl.ContainsKey(KolonaTl(z.Kljuc)) && !noviKljucevi.Contains(KolonaTl(z.Kljuc)))
                    {
                        tl.Remove(KolonaTl(z.Kljuc));
                        if (id.HasValue) Izvrsi("DELETE FROM planiranje.tmpJobsPolje WHERE JobID = @j AND TeretnicaID IS NULL AND Kolona = @k", "@j", id.Value, "@k", KolonaTl(z.Kljuc));
                    }
                    ishod.Napomene.Add("tovarni list " + l.Oznaka + " je isti list kao " + istiUMailu + " (u istom mailu) – jedan zapis");
                    continue;
                }
                // kopija istog lista iz ranijeg maila sa drugim ključem (sken „ref:…“ / r62) zamenjuje raniji zapis – mase se ne sabiraju dvaput
                // v3.3.13 (C1, O1 = A, R-L413, posao 1932): konačni list sa r62 iste vrste i istog dana zamenjuje nacrt bez r62 i kada je broj kola drugačiji
                bool IstiDanNacrta(string kolonaTl, ZapisTl stari0)
                {
                    if ((stari0.Datum ?? "").Length > 0 && (z.Datum ?? "").Length > 0) return stari0.Datum == z.Datum;
                    var dokN = DokZapisa(kolonaTl);
                    return dokN.HasValue && Skalar("SELECT Primljeno FROM planiranje.tmpDokument WHERE ID = @d", "@d", dokN.Value) is DateTime pr && pr.Date == m.Primljeno.Date;
                }
                var nacrti = new HashSet<string>(tl.Where(kv => kv.Key != KolonaTl(z.Kljuc) && !noviKljucevi.Contains(kv.Key) && !IstiZapis(kv.Value, z) && !IstaVerzijaLista(kv.Value, z)
                                                              && NacrtIKonacni(kv.Value, z) && IstiDanNacrta(kv.Key, kv.Value)).Select(kv => kv.Key), StringComparer.Ordinal);
                foreach (var stari in tl.Where(kv => kv.Key != KolonaTl(z.Kljuc) && !noviKljucevi.Contains(kv.Key) && (IstiZapis(kv.Value, z) || IstaVerzijaLista(kv.Value, z) || nacrti.Contains(kv.Key))).Select(kv => kv.Key).ToList())
                {
                    if (nacrti.Contains(stari))
                    {
                        ishod.Interno.Add("Posao " + (id?.ToString() ?? "nov") + ": nacrt zamenjen konačnim listom (" + tl[stari].BrojKola + " → " + z.BrojKola + " kola) – " + l.Oznaka
                                          + " (r62) zamenjuje raniji list bez r62 iste vrste i istog dana (odluka 14.12., O1).");
                        // kola i mase nacrta se ne prenose u konačni list (code-review 3.3.13: ni mase ni broj kola kada ih konačni list nema)
                        tl[stari].Kola = new List<string>();
                        tl[stari].BrojKola = z.BrojKola;
                        tl[stari].Neto = null; tl[stari].Tara = null; tl[stari].Bruto = null; tl[stari].R25 = null;
                    }
                    // v3.0: ono što nova kopija nema (mase, broj kola, kola, referenca) ostaje iz ranijeg zapisa
                    if (tl[stari].GrupaPosla == z.GrupaPosla) verzije.Add(z.Kljuc);
                    PromenaVrste(tl[stari], z, stari);
                    DopuniZapis(z, tl[stari]);
                    // v3.2.7 (A): masa nove kopije pročitana u pogrešnoj jedinici (kg kao t, ×1000) – ostaje masa ranijeg zapisa
                    double? Jedinica(double? nova, double? ranija)
                    {
                        if (!(nova > 0 && ranija > 0)) return nova;
                        var direktno = Math.Abs(nova.Value - ranija.Value) <= 0.001 * Math.Max(nova.Value, ranija.Value);
                        return !direktno && IstaMasa(nova.Value, ranija.Value, 0.001) ? ranija : nova;
                    }
                    z.Neto = Jedinica(z.Neto, tl[stari].Neto); z.Tara = Jedinica(z.Tara, tl[stari].Tara); z.Bruto = Jedinica(z.Bruto, tl[stari].Bruto);
                    tl.Remove(stari);
                    if (id.HasValue) Izvrsi("DELETE FROM planiranje.tmpJobsPolje WHERE JobID = @j AND TeretnicaID IS NULL AND Kolona = @k", "@j", id.Value, "@k", stari);
                    ishod.Napomene.Add("tovarni list " + l.Oznaka + " je kopija ranijeg (" + stari + ") – zapis zamenjen");
                }
                tl[KolonaTl(z.Kljuc)] = z;
                noviKljucevi.Add(KolonaTl(z.Kljuc));
            }
            var kljuceviTl = new HashSet<string>(voz.Listovi.Select(x => x.KljucTl));
            var grupe = Grupe(tl.Values);
            var zbir = new PodaciPosla();
            // v3.2 (tačka 2.2): zaglavlje iz glavnog lista OVE grupe (najviše kola, pa najviše kopija). Kada druga grupa već postoji:
            // ova grupa upisuje samo svoje kolone (grupa 1: Otpravna, Stanica1, PreuzimaOd; grupa 2: Uputna, Stanica3, PredajeOperateru),
            // a zajedničke kolone (Stanica2, platilac, ponuda, referenca…) samo kada su prazne; platilac/ponuda drugačiji → INTERNO, upisano se ne menja.
            var kljuceviGrupe = new HashSet<string>(grupe[smer - 1].Select(z => z.Kljuc));
            var glavni = voz.Listovi.Where(x => kljuceviGrupe.Contains(x.KljucTl) && !odstupaju.Contains(x)).OrderByDescending(x => !x.P.Prazna).ThenByDescending(x => x.BrojKola).ThenByDescending(x => x.Kopija).FirstOrDefault()
                         ?? glavni0;
            DopuniPraznoIzVoza(glavni, voz.Listovi.Where(x => x != glavni && kljuceviGrupe.Contains(x.KljucTl) && !odstupaju.Contains(x)));
            // v3.2.1 (tačka 5, Zmajevo): druga grupa postoji i kada je stigla samo kao spisak kola (povratak praznih) – njene kolone (Stanica3…) se ne brišu
            var drugaPostoji = grupe[2 - smer].Count > 0
                               || (id.HasValue && Skalar("SELECT TOP 1 ID FROM planiranje.tmpTeretnica WHERE JobID = @j AND Grupa = @g AND ISNULL(Zamenjena, 0) = 0", "@j", id.Value, "@g", (byte)(3 - smer)) != null);
            var staroZaglavlje = id.HasValue ? Red("SELECT * FROM planiranje.tmpJobs WHERE ID = @id", "@id", id.Value) : null;
            // v3.3.0 (A4): grupa ovog lista je već postojala u poslu (nova verzija, kopija) – njene stanice se ne menjaju
            var grupaPostojala = staroZaglavlje != null && staroZaglavlje.TryGetValue("StanjeGrupe" + smer, out var sgp) && sgp as string == "STIGLA" && !parGrupa;
            var kolGrupe = smer == 1 ? new[] { "OtpravnaID", "Stanica1ID", "PreuzimaOdID" } : new[] { "UputnaID", "Stanica3ID", "PredajeOperateruID" };
            // v3.2.1 (ODLUKE 17.10): opšte pravilo kasnijeg dokumenta – ko upisuje (grupe čiji su listovi u ovom mailu, nova verzija istog lista,
            // grupa koja stiže prvi put dok druga postoji)
            var izvor = new IzvorUpisa { Dokument = "tovarni list " + glavni.Oznaka + (voz.Listovi.Count > 1 ? " i još " + (voz.Listovi.Count - 1) : ""), ObeGrupe = drugaPostoji };
            for (int i = 0; i < 2; i++)
                if (grupe[i].Any(z => noviKljucevi.Contains(KolonaTl(z.Kljuc)) || verzije.Contains(z.Kljuc))) izvor.Grupe.Add(i + 1);
            if (verzije.Contains(glavni.KljucTl)) izvor.NovaVerzija.Add(smer);
            if (drugaPostoji && grupe[smer - 1].Count > 0 && grupe[smer - 1].All(z => noviKljucevi.Contains(KolonaTl(z.Kljuc)) && !verzije.Contains(z.Kljuc))
                && !(id.HasValue && Skalar("SELECT TOP 1 ID FROM planiranje.tmpTeretnica WHERE JobID = @j AND Grupa = @g AND ISNULL(Zamenjena, 0) = 0", "@j", id.Value, "@g", (byte)smer) != null))
                izvor.Preuzima.Add(smer);
            // v3.3.1 (A): grupa stiže uz postojeću drugu grupu (par dolazak + odlazak) – ručna uputna/otpravna jednaka Stanici2 sme da se zameni
            if (drugaPostoji && izvor.Preuzima.Contains(smer)) izvor.RucnoSmePar = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { smer == 2 ? "UputnaID" : "OtpravnaID" };
            // v3.2.2 (odluka 1): nova verzija istog lista promenila je vrstu – polja koja model nove vrste propisuje kao prazna smeju da se isprazne,
            // ali samo ako ih je upisala ranija verzija tog lista (dokument porekla polja = dokument ranije verzije); upisano drugom grupom ili spiskom ostaje
            if (id.HasValue)
                foreach (var (stara, nova, dok) in promeneVrste.Where(x => x.dok.HasValue))
                    foreach (var k in PraznaPoModelu(nova))
                        if (!izvor.Isprazni.ContainsKey(k) && Skalar("SELECT TOP 1 DokumentID FROM planiranje.tmpJobsPolje WHERE JobID = @j AND TeretnicaID IS NULL AND Kolona = @k", "@j", id.Value, "@k", k) is object dp && !(dp is DBNull) && Convert.ToInt32(dp) == dok.Value)
                            izvor.Isprazni[k] = "vrsta promenjena (" + stara.ToLowerInvariant() + " → " + nova.ToLowerInvariant() + ")";
            // v3.8.5 (B2): par preko stanica istog mesta – Stanica2 posla je ona sa tovarnog lista odlaska (ručna ostaje)
            if (id.HasValue && parGrupa && smer == 2 && staroZaglavlje != null && staroZaglavlje.TryGetValue("Stanica2ID", out var s2Pre) && s2Pre is int s2P
                && glavni.P.V.TryGetValue("Stanica2ID", out var s2Nova) && s2Nova is int s2N && s2P != s2N && IstoMesto(s2P, s2N))
            {
                var uNajavi = staroZaglavlje.TryGetValue("NajavaID1", out var nn1) && nn1 is int || staroZaglavlje.TryGetValue("NajavaID2", out var nn2) && nn2 is int;
                if (!uNajavi && Skalar("SELECT TOP 1 1 FROM planiranje.tmpJobsPolje WHERE JobID = @j AND TeretnicaID IS NULL AND Kolona = 'Stanica2ID' AND RucnoIzmenjeno = 1", "@j", id.Value) == null) izvor.Ispravka.Add("Stanica2ID");
                ishod.Interno.Add("Posao " + id + ": spojeni dolazak (" + MestoStanice(s2P) + ") i odlazak (" + MestoStanice(s2N) + ") istog mesta – " + opisPara + (uNajavi ? "; posao je već u najavi, Stanica2 nije menjana" : "") + ".");
            }
            // v3.8.4 (K4, N87): nova uputna sa ispravljenog lista istog voza (voz 306: Venezia → Poggio Rusco) se upisuje
            if (id.HasValue && grupaPostojala && glavni.Uputna is int novaUp && staroZaglavlje.TryGetValue("UputnaID", out var sup) && sup is int staraUp && Cvor(novaUp) != Cvor(staraUp)
                && (verzije.Contains(glavni.KljucTl) || IspravkaIstogVoza(id.Value, glavni, smer, m)))
            {
                var ostali = grupe[smer - 1].Where(z => z.Kljuc != glavni.KljucTl && z.KrajnjaStanica.HasValue && !verzije.Contains(z.Kljuc)).ToList();
                var zasto = RazlogBezNoveUputne(smer, drugaPostoji, glavni.P.Poreklo.FirstOrDefault(x => x.Kolona == "UputnaID"),
                    staroZaglavlje.TryGetValue("NajavaID1", out var nj1) && nj1 is int || staroZaglavlje.TryGetValue("NajavaID2", out var nj2) && nj2 is int,
                    Skalar("SELECT TOP 1 1 FROM planiranje.tmpJobsPolje WHERE JobID = @j AND TeretnicaID IS NULL AND Kolona IN ('UputnaID', @s2) AND RucnoIzmenjeno = 1", "@j", id.Value, "@s2", smer == 1 ? "Stanica2ID" : "UputnaID") != null,
                    Skalar("SELECT TOP 1 1 FROM planiranje.tmpJobsIstorija WHERE JobID = @j AND Kolona = 'UputnaID' AND Razlog = 'CIT7'", "@j", id.Value) != null,
                    glavni.P.Datum, ostali.Select(z => DateTime.TryParseExact(z.Datum ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dz) ? dz : (DateTime?)null).Max());
                // pregled koda 3.8.4: nova verzija jednog od više listova voza (A7: do 3 uputne) ne menja uputnu posla koju nose drugi listovi (ili se ne zna da je ne nose)
                if (zasto == null && !IspravkaIstogVoza(id.Value, glavni, smer, m)
                    && grupe[smer - 1].Any(z => z.Kljuc != glavni.KljucTl && !verzije.Contains(z.Kljuc) && !((z.Uputna ?? (smer == 2 ? z.KrajnjaStanica : null)) is int zu && Cvor(zu) == Cvor(novaUp))))
                    zasto = "drugi tovarni listovi istog voza nose upisanu uputnu";
                if (zasto == null)
                {
                    izvor.Ispravka.Add("UputnaID");
                    if (smer == 1 && glavni.P.V.TryGetValue("Stanica2ID", out var ns2) && ns2 is int) izvor.Ispravka.Add("Stanica2ID");
                    ishod.Interno.Add("Posao " + id + ": ispravljen tovarni list istog voza (" + glavni.Oznaka + ") menja uputnu " + MestoStanice(staraUp) + " → " + MestoStanice(novaUp) + " – upisana nova; proveriti (v3.8.4 K4).");
                }
                else ishod.Interno.Add("Posao " + id + ": ispravljen tovarni list istog voza (" + glavni.Oznaka + ") nosi uputnu " + MestoStanice(novaUp) + " umesto " + MestoStanice(staraUp) + " – nije menjana: " + zasto + " (v3.8.4 K4).");
            }
            foreach (var k in KoloneZaglavlja.Where(glavni.P.V.ContainsKey))
            {
                var nova = glavni.P.V[k];
                if (izvor.Ispravka.Contains(k) && nova is int)
                {
                    zbir.V[k] = nova;
                    if (glavni.P.Poreklo.FirstOrDefault(x => x.Kolona == k) is PoljePorekla poI) zbir.Poreklo.Add(poI);
                    continue;
                }
                var postoji = staroZaglavlje != null && staroZaglavlje.TryGetValue(k, out var sv) && sv != null && !(sv is DBNull);
                // druga strana posla (Stanica1 grupe 1 / Stanica3 grupe 2 i sl.) pripada drugoj grupi – ova je ne briše
                if (drugaPostoji && !kolGrupe.Contains(k) && (k == "OtpravnaID" || k == "UputnaID" || k == "Stanica1ID" || k == "Stanica3ID" || k == "PreuzimaOdID" || k == "PredajeOperateruID")) continue;
                // v3.2.1 (Bor → Zabrze: kasniji mail iste prepiske bez KP lista vraćao je „da“ u „ne“): KP tovarni list se nikad ne menja iz „da“ u „ne“
                // v3.2.1 (17.10): „ne“ ide do pravila kasnijeg dokumenta, koje zadržava „da“ i beleži razliku u INTERNO
                if (k == "KPTovarniList" && postoji && staroZaglavlje[k] is bool kpS0 && kpS0 && !(nova is bool kn0 && kn0))
                {
                    if (nova is bool) zbir.V[k] = nova;
                    continue;
                }
                // v3.2 (provera 24.11., GK30): KP tovarni list važi za posao kada je bar jedan list KP-ov – grupa sa KP listom menja „ne“ u „da“
                if (k == "KPTovarniList" && drugaPostoji && postoji && nova is bool kpN && kpN && !(staroZaglavlje[k] is bool kpS && kpS))
                {
                    zbir.V[k] = true;
                    if (glavni.P.Poreklo.FirstOrDefault(x => x.Kolona == k) is PoljePorekla poKp) zbir.Poreklo.Add(poKp);
                    continue;
                }
                if (drugaPostoji && !kolGrupe.Contains(k) && postoji)
                {
                    if ((k == "PlatilacID" || k == "BrojPonude") && nova != null && UpisUBazu.Tekst(nova) != UpisUBazu.Tekst(staroZaglavlje[k]))
                        ishod.Interno.Add("Grupa " + smer + " navodi " + (k == "PlatilacID" ? "drugog platioca" : "drugu ponudu") + " (" + UpisUBazu.Tekst(nova) + ") od upisane u posao (" + UpisUBazu.Tekst(staroZaglavlje[k]) + ") – upisano se ne menja (jedan platilac i jedna ponuda za ceo posao).");
                    continue;
                }
                // v3.3.0 (A4, invarijanta): nova verzija lista (NOVA_VERZIJA_CIM) nikad ne menja Otpravnu / Uputnu / Stanicu1 / Stanicu2 grupe koja već postoji –
                // to sme samo CIT 7 ili ručni unos; različita stanica → upisana ostaje, INTERNO „drugi tovarni list?“
                if (postoji && grupaPostojala && nova is int nsA && staroZaglavlje[k] is int ssA && nsA != ssA && (k == "OtpravnaID" || k == "UputnaID" || k == "Stanica1ID" || k == "Stanica2ID"))
                {
                    ishod.Interno.Add("Posao " + id + ": nova verzija lista (" + glavni.Oznaka + ") nosi " + k.Replace("ID", "") + " " + MestoStanice(nsA) + " umesto " + MestoStanice(ssA)
                                      + " – drugi tovarni list? Stanica nije menjana (menja je samo CIT 7 ili ručni unos).");
                    ishod.InvarijantiZaustavilo++;
                    continue;
                }
                // v3.2 (provera 24.11., 9.4 – 270F: Poggio Rusco → Venezia Marghera u ispravljenom nacrtu): nova verzija lista menja otpravnu/uputnu – INTERNO
                // v3.2.1 (17.10): samo kada je to nova verzija istog lista – inače razliku beleži pravilo kasnijeg dokumenta (upisano se ne menja)
                if (postoji && nova is int ns0 && staroZaglavlje[k] is int ss0 && ns0 != ss0 && (k == "UputnaID" || k == "OtpravnaID") && izvor.NovaVerzija.Contains(smer))
                    ishod.Interno.Add("Nova verzija lista (" + glavni.Oznaka + ") menja " + (k == "UputnaID" ? "uputnu" : "otpravnu") + " stanicu posla " + id + ": " + MestoStanice(ss0) + " → " + MestoStanice(ns0) + " – upisana nova; proveriti.");
                zbir.V[k] = nova;
                if (glavni.P.Poreklo.FirstOrDefault(x => x.Kolona == k) is PoljePorekla po) zbir.Poreklo.Add(po);
            }
            // v3.3.0 (H3): pošiljalac i primalac glavnog lista → kolone njegove grupe; upisano se ne menja (kasniji dokument popunjava prazno)
            if (ImaKolonu("tmpJobs", "PosiljalacID1"))
                foreach (var kp0 in new[] { "PosiljalacID", "PrimalacID" })
                {
                    var kol = kp0 + smer;
                    var vr = voz.Listovi.Where(x => !odstupaju.Contains(x) && kljuceviGrupe.Contains(x.KljucTl)).OrderByDescending(x => x == glavni)
                        .Select(x => x.P.V.TryGetValue(kp0, out var v0) ? v0 as int? : null).FirstOrDefault(x => x.HasValue);
                    var bilo = staroZaglavlje != null && staroZaglavlje.TryGetValue(kol, out var sv0) && sv0 is int;
                    if (vr.HasValue && !bilo)
                    {
                        zbir.V[kol] = vr.Value;
                        if (glavni.P.Poreklo.FirstOrDefault(x => x.Kolona == kp0) is PoljePorekla pp0)
                            zbir.Poreklo.Add(new PoljePorekla { Kolona = kol, Vrednost = pp0.Vrednost, Tekst = pp0.Tekst, Rubrika = pp0.Rubrika, Pouzdanost = pp0.Pouzdanost, Kandidati = pp0.Kandidati, Fajl = pp0.Fajl });
                    }
                    // v3.3.1 (F3): partner nije pronađen – tekst r1/r4 ostaje u poreklu (forma tmpJobs ga prikazuje „? tekst“, kao Platioca)
                    else if (!vr.HasValue && !bilo && !(staroZaglavlje != null && staroZaglavlje.ContainsKey(kol) && Skalar("SELECT TOP 1 1 FROM planiranje.tmpJobsPolje WHERE JobID = @j AND TeretnicaID IS NULL AND Kolona = @k", "@j", id ?? -1, "@k", kol) != null)
                             && glavni.P.Poreklo.FirstOrDefault(x => x.Kolona == kp0 && !string.IsNullOrWhiteSpace(x.Tekst)) is PoljePorekla pn)
                    {
                        zbir.V[kol] = null;
                        zbir.Poreklo.Add(new PoljePorekla { Kolona = kol, Vrednost = null, Tekst = pn.Tekst, Rubrika = pn.Rubrika, Pouzdanost = 0, Kandidati = pn.Kandidati, Fajl = pn.Fajl });
                    }
                }
            // v3.3.14.1 (B2, OP_932): utovarno mesto lista → kolona pravca (UtovarnoMesto1/2 ID ili Tekst); upisano se ne menja (kasniji dokument popunjava prazno),
            // ručno uneto štiti PrimeniPromene
            if (ImaKolonu("tmpJobs", "UtovarnoMesto1ID"))
            {
                var gUm = smer == 2 ? 2 : 1;
                string kUmId = "UtovarnoMesto" + gUm + "ID", kUmT = "UtovarnoMesto" + gUm + "Tekst";
                var biloUm = staroZaglavlje != null && ((staroZaglavlje.TryGetValue(kUmId, out var um0) && um0 is int) || (staroZaglavlje.TryGetValue(kUmT, out var um1) && um1 is string ums && ums.Trim().Length > 0));
                if (!biloUm)
                    foreach (var lUm in voz.Listovi.Where(x => !odstupaju.Contains(x) && kljuceviGrupe.Contains(x.KljucTl)).OrderByDescending(x => x == glavni))
                    {
                        var poUm = lUm.P.Poreklo.FirstOrDefault(x => x.Kolona == "UtovarnoMestoID" && x.Vrednost != null) ?? lUm.P.Poreklo.FirstOrDefault(x => x.Kolona == "UtovarnoMestoTekst" && x.Vrednost != null);
                        if (poUm == null) continue;
                        var kolUm = poUm.Kolona == "UtovarnoMestoID" ? kUmId : kUmT;
                        zbir.V[kolUm] = poUm.Vrednost;
                        zbir.Poreklo.Add(new PoljePorekla { Kolona = kolUm, Vrednost = poUm.Vrednost, Tekst = poUm.Tekst, Rubrika = poUm.Rubrika, Pouzdanost = poUm.Pouzdanost, Kandidati = poUm.Kandidati, Fajl = poUm.Fajl });
                        break;
                    }
            }
            // Stanica2 iz bilo kog lista voza
            if ((!zbir.V.ContainsKey("Stanica2ID") || zbir.V["Stanica2ID"] == null) && !(staroZaglavlje != null && staroZaglavlje.TryGetValue("Stanica2ID", out var s2s) && s2s is int)
                && voz.Listovi.Where(x => !odstupaju.Contains(x)).Select(x => x.P.Poreklo.FirstOrDefault(po => po.Kolona == "Stanica2ID" && po.Vrednost != null)).FirstOrDefault(x => x != null) is PoljePorekla s2)
            { zbir.V["Stanica2ID"] = s2.Vrednost; zbir.Poreklo.Add(s2); }
            if (!(drugaPostoji && staroZaglavlje != null)) { zbir.KljucPosiljke = glavni.P.KljucPosiljke; zbir.BrojVoza = glavni.P.BrojVoza; }
            else { zbir.V.Remove("KljucPosiljke"); zbir.KljucPosiljke = staroZaglavlje["KljucPosiljke"] as string; }
            {
                var greske = voz.Listovi.SelectMany(x => x.P.Poreklo.Where(po => po.Kolona == "ImaGreske" && po.Vrednost is bool b && b).Select(po => po.Tekst)).Distinct().ToList();
                if (!(drugaPostoji && greske.Count == 0))
                    zbir.Postavi("ImaGreske", greske.Count > 0, greske.Count == 0 ? "bez grešaka" : PodaciPosla.Skrati(string.Join("; ", greske), 900), "provera");
            }
            // vrednosti grupa: obe se računaju iz svih zapisa TL posla; grupa koja nije stigla ostaje prazna (osim grupe sa spiska – teretnica)
            var tranzitOba = staroZaglavlje != null && TranzitObaSmera(staroZaglavlje.TryGetValue("VrstaPosla", out var vpo) ? vpo as string : null, staroZaglavlje.TryGetValue("StanjeGrupe2", out var sg2o) ? sg2o as string : null);
            for (int i = 0; i < 2; i++)
            {
                if (grupe[i].Count > 0) VrednostiGrupe(zbir, i + 1, grupe[i], null);
                else if (i == 1 && tranzitOba) { }   // v3.3.10 (C1): grupa 2 spojenog tranzita bez zapisa TL (3697) ostaje
                else if (!(id.HasValue && Skalar("SELECT TOP 1 ID FROM planiranje.tmpTeretnica WHERE JobID = @j AND Grupa = @g", "@j", id.Value, "@g", (byte)(i + 1)) != null))
                {
                    foreach (var k in new[] { "NHM", "Bruto", "BrojKola", "Duzina", "Neto", "RIDBroj", "OMBroj", "SerijaKola" }) zbir.V[k + (i + 1)] = null;
                    zbir.V["Tara" + (i + 1)] = TaraZaUpis(null);   // v3.2.1: NULL (OP_924); stara baza bez OP_924 – Tara1/Tara2 NOT NULL → 0
                }
            }
            // v3.2.3 (A4): neverovatna masa po kolima se ne upisuje
            for (int i = 0; i < 2; i++)
                if (grupe[i].Count > 0) MasePoKolima(zbir, staroZaglavlje, i + 1, grupe[i].All(z => z.Prazna), id, ishod, "tovarni list " + glavni.Oznaka);
            // v3.2 (2.2): vrsta posla i stanje grupa
            var (vrsta, st1, st2s) = VrstaPosla(grupe);
            if (vrsta == "TRANZIT" && tranzitOba) st2s = "STIGLA";   // v3.3.10 (C1)
            // v3.5.0 (A4.3, N28 – 5813 NEPOTPUN → TRANZIT iz OCR 0,71–0,73): svi listovi grupe 1 su nesigurno pročitani (otpravna/uputna < 85) – vrsta i
            // stanje grupa posla se ne menjaju, samo INTERNO
            if (id.HasValue && grupe[0].Count > 0 && grupe[0].All(z => z.VrstaNesigurna == true)
                && Red("SELECT VrstaPosla, StanjeGrupe1, StanjeGrupe2 FROM planiranje.tmpJobs WHERE ID = @j", "@j", id.Value) is Dictionary<string, object> svA43
                && svA43.TryGetValue("VrstaPosla", out var vso) && vso is string vStara && ZadrzatiVrstuPosla(vStara, vrsta))
            {
                ishod.Interno.Add("Posao " + id + ": vrsta posla nije promenjena (" + vStara + ", a nesigurno pročitani listovi daju " + vrsta
                                  + ") – otpravna/uputna listova nisu pouzdano pročitane; proveriti relaciju (v3.5.0 A4.3).");
                vrsta = vStara;
                if (svA43.TryGetValue("StanjeGrupe1", out var s1o) && s1o is string s1a && s1a.Length > 0) st1 = s1a;
                if (svA43.TryGetValue("StanjeGrupe2", out var s2o) && s2o is string s2a && s2a.Length > 0) st2s = s2a;
            }
            // v3.2 (9.8): grupa bez tovarnog lista, a sa spiskom kola (Zmajevo: spisak praznih = grupa 2) je stigla
            if (id.HasValue && vrsta == "NEPOTPUN")
                for (int i = 0; i < 2; i++)
                {
                    if (grupe[i].Count > 0) continue;
                    var ter = Skalar("SELECT TOP 1 t.ID FROM planiranje.tmpTeretnica t WHERE t.JobID = @j AND t.Grupa = @g AND ISNULL(t.Zamenjena, 0) = 0", "@j", id.Value, "@g", (byte)(i + 1));
                    if (ter == null) continue;
                    var prazan = Skalar("SELECT CASE WHEN EXISTS (SELECT 1 FROM planiranje.tmpTeretnicaStavke s WHERE s.BrojTeretnice = @t AND ISNULL(s.VRNP, '') NOT LIKE '992%') THEN 0 ELSE 1 END", "@t", Convert.ToInt32(ter)) is int pz && pz == 1;
                    string Obr(List<ZapisTl> g) => g.Any(z => string.Equals(z.Obrazac, "CIM", StringComparison.OrdinalIgnoreCase)) ? "CIM" : g.All(z => z.Prazna) ? "CUV" : "CIM";
                    var ovaj = prazan ? "CUV" : "CIM";
                    vrsta = i == 1 ? Obr(grupe[0]) + "-" + ovaj : ovaj + "-" + Obr(grupe[1]);
                    if (i == 0) st1 = "STIGLA"; else st2s = "STIGLA";
                }
            zbir.Postavi("VrstaPosla", vrsta, string.Join("; ", grupe.Select((g, i) => "grupa " + (i + 1) + ": " + (g.Count == 0 ? "–" : string.Join(", ", g.Select(z => (z.Obrazac.Length > 0 ? z.Obrazac : "?") + " " + z.VrstaLista).Distinct())))), "grupe");
            zbir.Postavi("StanjeGrupe1", st1, "grupa 1 (dolazak)", "grupe");
            zbir.Postavi("StanjeGrupe2", st2s, "grupa 2 (odlazak)", "grupe");
            zbir.Kola = voz.Listovi.SelectMany(x => x.P.Kola).Distinct().ToList();
            var dokId = glavni?.DokId ?? voz.Listovi.Select(x => x.DokId).FirstOrDefault(x => x.HasValue);
            if (id == null && zbir.KljucPosiljke == null) { zbir.KljucPosiljke = glavni0.P.KljucPosiljke; zbir.V["KljucPosiljke"] = PodaciPosla.Skrati(glavni0.P.KljucPosiljke, 200); }
            int jid;
            izvorUpisa = izvor;
            try { jid = UpisiPosao(zbir, id, dokId, m, "NOVA_VERZIJA_CIM", ishod); }
            finally { izvorUpisa = null; }
            // v3.8.4 (K4): nova uputna i na teretnicama posla (spisak koji nije u ovom mailu)
            if (izvor.Ispravka.Count > 0)
                foreach (var tI in Kolona("SELECT CAST(ID AS varchar(12)) FROM planiranje.tmpTeretnica WHERE JobID = @j AND Grupa = @g AND ISNULL(Zamenjena, 0) = 0", "@j", jid, "@g", (byte)smer).Select(int.Parse).ToList()) StaniceTeretnice(jid, tI);
            // v3.5.0 (A4.7): zbir najava istog prevoza → PRIPOJEN poslu ovog lista
            if (id == null && najaveZbir != null) PripojiNajaveListu(jid, najaveZbir, smer, m, ishod);
            // v3.2 (provera 24.11., 9.3): mail sa listovima obe grupe istog posla – grupa maila nije određena (0)
            grupaDokumenata[jid] = grupaDokumenata.TryGetValue(jid, out var g0m) && g0m != smer ? 0 : smer;
            if (ImaKolonu("tmpDokument", "Grupa")) foreach (var l in voz.Listovi) foreach (var d in l.SviDokumenti.Concat(l.DokId.HasValue ? new[] { l.DokId.Value } : new int[0]).Distinct())
                Izvrsi("UPDATE planiranje.tmpDokument SET Grupa = @g WHERE ID = @d", "@g", (byte)smer, "@d", d);
            if (parGrupa) Istorija(jid, null, null, null, null, dokId, "PAR_GRUPA", PodaciPosla.Skrati("grupa " + smer + " vezana uz posao " + jid + ": " + opisPara, 400));
            // v3.0.3 (2.1): CIT 18 bez originala – oznaka u istoriji (original koji stigne kasnije ga preuzima) i kandidati u poreklu
            if (cit18Bez != null)
            {
                Istorija(jid, null, null, null, null, dokId, Cit18BezOriginala, PodaciPosla.Skrati(cit18Bez, 400));
                if (cit18Kandidati.Length > 0)
                    UpisiPoreklo(jid, null, new PoljePorekla { Kolona = "CIT18", Vrednost = null, Tekst = cit18Bez, Rubrika = "CIT 18", Pouzdanost = 0, Kandidati = PodaciPosla.Skrati("original nije siguran – kandidati: " + cit18Kandidati, 400) }, dokId);
            }
            else if (id == null)
            {
                // dokument maila se vezuje za posao tek posle UpisiVoz – prijem novog posla je prijem ovog maila
                var zp = ZnaciCit18Posla(jid); zp.Primljeno = zp.Primljeno ?? m.Primljeno;
                PreuzmiCit18(jid, zp, dokId, ishod);
            }
            // zapisi TL (poreklo grupa) i istorija povratka
            foreach (var l in voz.Listovi)
            {
                if (!tl.TryGetValue(alias.TryGetValue(KolonaTl(l.KljucTl), out var a0) ? a0 : KolonaTl(l.KljucTl), out var z)) continue;
                var gi = z.GrupaPosla;
                UpisiPoreklo(jid, null, new PoljePorekla { Kolona = KolonaTl(z.Kljuc), Vrednost = z.Opis(gi), Tekst = z.Json(), Rubrika = "tovarni list", Pouzdanost = 100, Kandidati = l.Oznaka + (l.Kopija > 1 ? " (" + l.Kopija + " kopije)" : "") }, l.DokId);
            }
            if (povratak) Istorija(jid, null, null, null, voz.Listovi.Sum(x => x.BrojKola) + " praznih kola", dokId, "POVRATAK_PRAZNIH", "povratak praznih kola uz posao " + jid + " (grupa 2)");
            return jid;
        }

        /// <summary>
        /// v3.3.0 (A4): opis stanica lista koje se razlikuju od stanica posla za grupu koja već postoji (StanjeGrupe = STIGLA); null kada se slažu ili grupa
        /// još nije stigla. Grupa 1: otpravna, Stanica1, Stanica2 (i uputna dok grupa 2 ne postoji); grupa 2: uputna, Stanica2 (i otpravna dok grupa 1 ne postoji).
        /// </summary>
        /// <param name="slabKljuc">v3.3.9 (#139, V1): veza po ključu koji nije pun r62 – stanica koju je promenio CIT 7 ili korisnik se ne poredi (nova verzija
        /// lista sa prvobitnom stanicom ostaje isti list); Bor 55 = Bor teretna 56.</param>
        /// <summary>v3.3.13 (B2): stanica postavljena rezervnim izvorom (r4 grad primaoca, r57 prevozni put) – r10/r12 je nisu dale.</summary>
        internal static bool RezervniIzvorStanice(string rubrika) => (rubrika ?? "").StartsWith("r4 (grad primaoca", StringComparison.Ordinal) || (rubrika ?? "").StartsWith("r57 (prevozni put", StringComparison.Ordinal);

        /// <summary>v3.8.2 (B12/B14): spisak je samo deo teretnice – više od petine njegovog broja kola na teretnici nije na njemu.</summary>
        internal static bool DeoTeretnice(int kolaSpiska, int kolaVanSpiska) => kolaVanSpiska * 5 > kolaSpiska;

        /// <summary>
        /// v3.8.2 (B16, voz 306): ispravljen tovarni list istog voza – ista oznaka voza (Referenca), ista Stanica2, ista strana Stanice2 (odlazak: otpravna, dolazak:
        /// uputna), a grupa posla već ima tovarni list primljen najviše 2 dana ranije (nit nije uslov: ispravka stiže i kao nov mail). Oznaka spojenog posla je i
        /// Referenca posla koji mu je pripojen za istu grupu (306F pripojen poslu 281E). Razlikuje se samo krajnja stanica (uputna odlaska / otpravna dolaska).
        /// </summary>
        private bool IspravkaIstogVoza(int jobId, ListPosla l, int smer, MailZaUpis m)
        {
            var r = Red("SELECT OtpravnaID, UputnaID, Stanica2ID, Referenca FROM planiranje.tmpJobs WHERE ID = @id", "@id", jobId);
            if (r == null) return false;
            int? L(string k) => l.P.V.TryGetValue(k, out var v) ? v as int? : null;
            var nasa = OznakaIzReference(L0(l));
            if (nasa == null) return false;
            var oznake = new List<string> { r["Referenca"] as string };
            if (ImaKolonu("tmpJobs", "PripojenPoslu"))
                oznake.AddRange(Kolona("SELECT ISNULL(Referenca, '') FROM planiranje.tmpJobs WHERE PripojenPoslu = @j AND StanjeGrupe" + (smer == 2 ? 2 : 1) + " = 'PRIPOJEN'", "@j", jobId));
            if (!oznake.Select(OznakaIzReference).Any(o => o != null && OceneIdentiteta.Norm(o) == OceneIdentiteta.Norm(nasa))) return false;
            if (!(L("Stanica2ID") is int s2) || !(r["Stanica2ID"] is int p2) || Cvor(s2) != Cvor(p2)) return false;
            var blizu = smer == 2 ? "OtpravnaID" : "UputnaID";
            // u spojenom poslu OtpravnaID / UputnaID pripadaju i drugoj grupi (otpravna dolaska) – tada se poredi sa Stanicom2
            if (L(blizu) is int b1 && Cvor(b1) != Cvor(p2) && !(r[blizu] is int b2 && Cvor(b1) == Cvor(b2))) return false;
            return Kolona("SELECT ISNULL(Naslov, '') FROM planiranje.tmpDokument WHERE JobID = @j AND TipDokumenta IN ('CIM', 'CUV') AND ISNULL(Grupa, @g) = @g AND Primljeno BETWEEN DATEADD(day, -2, @p) AND @p",
                          "@j", jobId, "@g", (byte)smer, "@p", m.Primljeno).Any();
        }

        /// <summary>
        /// v3.8.4 (K4, odluka korisnika „DA“ na N87): razlog zbog kog se nova uputna ispravljenog lista istog voza NE upisuje, ili null (upisuje se). Ručno menjana
        /// stanica, posao u najavi, CIT 7, nesigurno pročitana ili rezervna vrednost, raniji datum lista i dolazak koji već ima odlazak → samo INTERNO. Čista funkcija.
        /// </summary>
        internal static string RazlogBezNoveUputne(int smer, bool drugaPostoji, PoljePorekla uputna, bool uNajavi, bool rucno, bool cit7, DateTime? datumLista, DateTime? datumRanijeg)
        {
            if (uNajavi) return "posao je već u najavi";
            if (rucno) return "stanica je ručno menjana";
            if (cit7) return "uputnu je već promenio CIT 7";
            if (smer == 1 && drugaPostoji) return "posao već ima odlazak iz te stanice";
            if (uputna == null || uputna.Pouzdanost < 85 || RezervniIzvorStanice(uputna.Rubrika)) return "stanica na listu nije sigurno pročitana";
            if (datumLista.HasValue && datumRanijeg.HasValue && datumLista.Value.Date < datumRanijeg.Value.Date) return "list je stariji od upisanog";
            return null;
        }

        private static string L0(ListPosla l) => l.P.V.TryGetValue("Referenca", out var v) ? v as string : null;

        /// <summary>
        /// v3.8.5 (B7, 8862/10965): jedina razlika je nesigurno pročitana stanica, a kola (≥ 80 %) i oznaka voza su ista – isti voz, posao se dopunjuje, stanica ostaje. Čista funkcija.
        /// </summary>
        internal static bool NesigurnaStanicaIstogVoza(IList<int> pouzdanostiRazlika, double udeoKola, bool istaOznaka) =>
            pouzdanostiRazlika != null && pouzdanostiRazlika.Count == 1 && pouzdanostiRazlika[0] < 85 && udeoKola >= 0.8 && istaOznaka;

        private string DrugeStanice(int jobId, ListPosla l, int smer, bool slabKljuc = false, MailZaUpis m = null)
        {
            var r = Red("SELECT OtpravnaID, UputnaID, Stanica1ID, Stanica2ID, StanjeGrupe1, StanjeGrupe2 FROM planiranje.tmpJobs WHERE ID = @id", "@id", jobId);
            if (r == null || r.Count == 0 || !(r["StanjeGrupe" + smer] as string == "STIGLA")) return null;
            var druga = r["StanjeGrupe" + (3 - smer)] as string == "STIGLA";
            var kolone = smer == 1 ? new List<string> { "OtpravnaID", "Stanica2ID" } : new List<string> { "UputnaID", "Stanica2ID" };
            if (!druga) kolone.Add(smer == 1 ? "UputnaID" : "OtpravnaID");
            var razlike = new List<string>(); var pouzd = new List<int>();
            foreach (var k in kolone)
                if (l.P.V.TryGetValue(k, out var nv) && nv is int n && r[k] is int s && n != s)
                {
                    if (slabKljuc && Cvor(n) == Cvor(s)) continue;
                    // v3.3.13 (B2, UID 3617 → 5814 duplikat posla 4932): stanica iz rezervnog izvora (grad primaoca r4, poslednja stanica r57) ne obara vezu – lošiji izvor
                    if (RezervniIzvorStanice(l.P.Poreklo.FirstOrDefault(po => po.Kolona == k)?.Rubrika)) continue;
                    if (slabKljuc && Skalar("SELECT TOP 1 1 FROM planiranje.tmpJobsIstorija WHERE JobID = @j AND Kolona = @k AND Razlog IN ('CIT7', 'RUCNO')", "@j", jobId, "@k", k) != null) continue;
                    if (slabKljuc && Skalar("SELECT TOP 1 1 FROM planiranje.tmpJobsPolje WHERE JobID = @j AND TeretnicaID IS NULL AND Kolona = @k AND RucnoIzmenjeno = 1", "@j", jobId, "@k", k) != null) continue;
                    razlike.Add(k.Replace("ID", "") + " " + MestoStanice(s) + " → " + MestoStanice(n));
                    pouzd.Add(l.P.Poreklo.FirstOrDefault(po => po.Kolona == k)?.Pouzdanost ?? 0);
                }
            if (razlike.Count == 1 && m != null && pouzd[0] < 85)
            {
                var nasi = new VozListova { Listovi = { l } };
                var a = IdentitetIzVoza(nasi, l, m, l.BrojKola); var b = IdentitetPosla(jobId, smer, a.Nit);
                var ka = a.Kola.ToList(); var kb = b?.Kola.ToList() ?? new List<string>();
                var istaOznaka = b != null && a.Oznake.Select(OceneIdentiteta.Norm).Intersect(b.Oznake.Select(OceneIdentiteta.Norm)).Any();
                if (NesigurnaStanicaIstogVoza(pouzd, ka.Count >= 2 && kb.Count >= 2 ? UdeoIstihKola(ka, kb) : 0, istaOznaka))
                {
                    ishodUpisa?.Interno.Add("Posao " + jobId + ": tovarni list " + l.Oznaka + " ima ista kola i istu oznaku voza, a nesigurno pročitanu stanicu (" + razlike[0] + ", pouzdanost " + pouzd[0] + " %) – isti posao, stanica nije menjana; proveriti (v3.8.5 B7).");
                    return null;
                }
            }
            return razlike.Count > 0 ? string.Join(", ", razlike) : null;
        }

        /// <summary>
        /// v3.2 (tačka 2.3, korak 2): par grupa – dolazak (grupa 1) i odlazak (grupa 2) oko iste Stanice2.
        /// Kandidati su samo nepotpuni poslovi kojima OVA grupa nedostaje (StanjeGrupe = CEKA), bez vremenskog ograničenja.
        /// Obavezno: ista Stanica2. Uz to bar jedan znak: ≥ 80 % istih kola; uparena oznaka voza ili referenca (HER-SAD n ↔ SAD-HER n; „ex…“
        /// sama nije znak); isti broj ponude ili „ID nnnn“; ista prepiska (dosije ili isti mail). Grupa 2 kreće posle grupe 1.
        /// Tačno jedan kandidat → grupa se dopisuje; više kandidata ili znaci u sukobu → ne spaja, INTERNO; ista kola uz drugu Stanicu2 →
        /// INTERNO „moguće premeštanje kola“; delimično ista kola (deljenje/spajanje) → ne spaja, INTERNO.
        /// </summary>
        /// <summary>v3.3.6 (K8.3, L2.2, L3.1): kola grupe posla (zapisi TL te grupe i aktivne teretnice te grupe).</summary>
        private HashSet<string> KolaGrupePosla(int jobId, int grupa) =>
            new HashSet<string>(ZapisiTl(jobId).Values.Where(z => z.GrupaPosla == grupa).SelectMany(z => z.Kola)
                .Concat(Kolona("SELECT s.BrojKola FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = @j AND ISNULL(t.Zamenjena, 0) = 0 AND t.Grupa = @g", "@j", jobId, "@g", grupa))
                .Select(BrojKolaUic.Cifre).Where(x => x.Length == 12));

        /// <summary>
        /// v3.3.6 (K8.3 voz 284 → 2295, L2.2 Futog → 1857, L3.1 Surčin → 2612): pre otvaranja novog posla – posao sa istom Stanica2 čija ISTA grupa (smer) već postoji
        /// i ima ≥ 80 % istih kola, ili isti broj voza (bez E/F) kada jedna strana nema kola. Jedan kandidat → nova verzija te grupe (ne nov posao); više → INTERNO.
        /// Drugi r62 (radna i konačna verzija, drugi CUV za ista kola) ne otvara nov posao.
        /// </summary>
        private (int? id, string opis) PosaoIsteGrupe(VozListova voz, MailZaUpis m, IshodUpisa ishod)
        {
            if (!ImaKolonu("tmpJobs", "StanjeGrupe1")) return (null, null);
            var l0 = voz.Listovi.OrderByDescending(x => !x.P.Prazna).ThenByDescending(x => x.BrojKola).First();
            if (l0.P.VrstaLista != "DOLAZAK" && l0.P.VrstaLista != "ODLAZAK") return (null, null);
            var smer = l0.P.Smer == 2 ? 2 : 1;
            var st2 = GlavnaStanica(voz.Listovi.Select(x => x.P.V.TryGetValue("Stanica2ID", out var v) ? v as int? : null).FirstOrDefault(x => x.HasValue));
            if (!st2.HasValue) return (null, null);
            var kola0 = new HashSet<string>(KolaVozaZaPar(voz, m).Where(x => x.Length == 12));
            var vozovi0 = new HashSet<string>(voz.Listovi.SelectMany(x => VozoviIzTeksta((x.P.V.TryGetValue("Referenca", out var rv) ? rv as string : "") + " " + x.P.BrojVoza)).Select(OsnovaVoza).Where(x => x.Length > 0));
            if (kola0.Count < 2 && vozovi0.Count == 0) return (null, null);
            var kand = new List<(int id, int? st2, string refe)>();
            using (var cmd = Komanda("SELECT ID, Stanica2ID, ISNULL(Referenca, '') FROM planiranje.tmpJobs WHERE StanjeGrupe" + smer + " = 'STIGLA' AND (Kreirano >= DATEADD(day, -@dana, SYSDATETIME())"
                                      // v3.8.4 (C3, N128 – posao 6714 otvoren 16.12., odlazak 309F stigao 28.12.): starost se meri i po dokumentima posla, ne samo po otvaranju
                                      + " OR EXISTS (SELECT 1 FROM planiranje.tmpDokument d WHERE d.JobID = planiranje.tmpJobs.ID AND d.Primljeno BETWEEN DATEADD(day, -@dana, @prim) AND DATEADD(day, 1, @prim)))" + Iz(), "@dana", DanaZaVezu, "@prim", m.Primljeno))
            using (var r = cmd.ExecuteReader())
                while (r.Read()) kand.Add((r.GetInt32(0), r.IsDBNull(1) ? (int?)null : r.GetInt32(1), r.GetString(2)));
            // v3.8.4 (C3): oznake vozova poslova koji su pripojeni kandidatu (309F → 9437, pripojen poslu 6714)
            var pripojeni = new List<(int glavni, string refe)>();
            if (ImaKolonu("tmpJobs", "PripojenPoslu"))
                using (var cmd = Komanda("SELECT PripojenPoslu, ISNULL(Referenca, '') FROM planiranje.tmpJobs WHERE PripojenPoslu IS NOT NULL AND ISNULL(Referenca, '') <> '' AND StanjeGrupe" + smer + " = '" + StanjePripojen + "' AND Kreirano >= DATEADD(day, -@dana, SYSDATETIME())" + Iz(), "@dana", DanaZaVezu))
                using (var r = cmd.ExecuteReader())
                    while (r.Read()) pripojeni.Add((r.GetInt32(0), r.GetString(1)));
            var pog = new List<(int id, string opis, double udeo)>();
            foreach (var k in kand.Where(x => !noviPosloviMaila.Contains(x.id)))
            {
                if (GlavnaStanica(k.st2) != st2) continue;
                var kolaK = KolaGrupePosla(k.id, smer);
                var isti = kola0.Count(x => kolaK.Contains(x));
                var udeo = kola0.Count >= 2 && kolaK.Count >= 2 ? isti / (double)Math.Max(kola0.Count, kolaK.Count) : 0;
                var vozK = new HashSet<string>(new[] { k.refe }.Concat(pripojeni.Where(x => x.glavni == k.id).Select(x => x.refe)).SelectMany(x => VozoviIzTeksta(x)).Select(OsnovaVoza).Where(x => x.Length > 0));
                var istiVoz = vozovi0.Count > 0 && vozovi0.Overlaps(vozK);
                if (udeo >= 0.8) pog.Add((k.id, isti + "/" + Math.Max(kola0.Count, kolaK.Count) + " istih kola grupe " + smer, udeo));
                else if (istiVoz && (kola0.Count < 2 || kolaK.Count < 2)) pog.Add((k.id, "isti broj voza " + string.Join("/", vozovi0.Intersect(vozK)) + " (Referenca „" + k.refe + "“), grupa " + smer + " već postoji", 0));
            }
            if (pog.Count == 0) return (null, null);
            var izbor = pog.Count == 1 ? pog[0] : pog.Where(x => x.udeo >= 0.8).OrderByDescending(x => x.udeo).ThenByDescending(x => x.id).FirstOrDefault();
            if (pog.Count > 1)
            {
                ishod.Interno.Add("Grupa " + smer + ": više postojećih poslova iste Stanice2 sa istom grupom (" + string.Join("; ", pog.Select(x => "posao " + x.id + ": " + x.opis)) + ")"
                                  + (izbor.opis != null ? " – izabran posao " + izbor.id + " (najviše istih kola)" : " – nov posao nije otvoren po ovom pravilu; proveriti") + " (v3.3.6 K8/L2).");
                if (izbor.opis == null) return (null, null);
            }
            return (izbor.id, "nova verzija grupe " + smer + " posla " + izbor.id + ": " + izbor.opis + " (v3.3.6 K8/L2/L3)");
        }

        /// <summary>
        /// v3.6.0 (A13, M9 1735/5815): aktivan posao (ne pripojen) iste otpravne i uputne čija grupa <paramref name="smer"/> ima isti broj kola i iste bruto, neto i
        /// taru (±0,01 t) kao listovi voza – tačno jedan → ID. Sve tri mase moraju biti poznate, neto &gt; 0 i bruto = neto + tara.
        /// </summary>
        private int? IstaPosiljkaPoMasama(ListPosla glavni, int smer, int kola, VozListova voz, DateTime primljeno)
        {
            if (kola <= 0 || voz.Listovi.Any(x => !x.P.BrutoKg.HasValue || !x.P.NetoKg.HasValue || !x.P.TaraKg.HasValue)) return null;
            var b = Math.Round((decimal)voz.Listovi.Sum(x => x.P.BrutoKg.Value) / 1000m, 3);
            var n = Math.Round((decimal)voz.Listovi.Sum(x => x.P.NetoKg.Value) / 1000m, 3);
            var t = Math.Round((decimal)voz.Listovi.Sum(x => x.P.TaraKg.Value) / 1000m, 3);
            if (!MaseZaIstuPosiljku(b, n, t)) return null;
            var o = glavni.P.V.TryGetValue("OtpravnaID", out var ov) ? ov as int? : null;
            var u = glavni.P.V.TryGetValue("UputnaID", out var uv) ? uv as int? : null;
            if (!o.HasValue || !u.HasValue) return null;
            var g = smer == 2 ? 2 : 1;
            var ids = Kolona("SELECT CAST(j.ID AS varchar(12)) FROM planiranje.tmpJobs j WHERE j.OtpravnaID = @o AND j.UputnaID = @u AND j.PripojenPoslu IS NULL AND j.BrojKola" + g + " = @k"
                             + " AND ABS(j.Bruto" + g + " - @b) <= 0.01 AND ABS(ISNULL(j.Neto" + g + ", 0) - @n) <= 0.01 AND ABS(j.Tara" + g + " - @t) <= 0.01" + Iz("j") + Aktivan("j"),
                             "@o", o.Value, "@u", u.Value, "@k", kola, "@b", b, "@n", n, "@t", t);
            if (ids.Count != 1 || !int.TryParse(ids[0], out var id)) return null;
            // code-review 3.6.0: šatl sa nominalnim masama ima iste mase svake nedelje – drugi obrt (B11) i druga kola nikad nisu ista pošiljka
            if (DrugiObrt(id, glavni, smer, primljeno) != null) return null;
            var kolaVoza = new HashSet<string>(voz.Listovi.SelectMany(x => x.P.Kola), StringComparer.Ordinal);
            var kolaPosla = new HashSet<string>(ZapisiTl(id).Values.Where(z => (z.Smer == 2 ? 2 : 1) == g).SelectMany(z => z.Kola), StringComparer.Ordinal);
            if (kolaVoza.Count > 0 && kolaPosla.Count > 0 && kolaVoza.Count(kolaPosla.Contains) < 0.8 * Math.Min(kolaVoza.Count, kolaPosla.Count)) return null;
            return id;
        }

        /// <summary>A13: mase se porede samo za natovarena kola (neto &gt; 0) i kada važi bruto = neto + tara (±0,01 t) –
        /// prazan povratak šatla ima istu taru svake nedelje (drugi obrt, B11).</summary>
        internal static bool MaseZaIstuPosiljku(decimal bruto, decimal neto, decimal tara)
            => bruto > 0 && neto > 0 && tara >= 0 && Math.Abs(bruto - neto - tara) <= 0.01m;

        /// <summary>
        /// v3.4.0 (A5, O9, R-L459): list čija je jedna stanica (otpravna ili uputna) nečitljiva – nije nađena ili pouzdanost ispod
        /// <see cref="Pravila.PragoviSigurnosti.StanicaSigurna"/> – a druga pročitana: kandidati su aktivni poslovi istog broja voza (naslov, ime fajla, r8 /
        /// dokumenti posla) sa istom pročitanom stanicom. Odluka <see cref="OdlukaNecitljiveStanice"/>; INTERNO kada nije vezan.
        /// </summary>
        private int? PosaoIstogVozaNecitljivaStanica(VozListova voz, ListPosla glavni, MailZaUpis m, IshodUpisa ishod)
        {
            if (glavni.P.VrstaLista == "TRANZIT") return null;
            int Pouzd(string kol) => glavni.P.Poreklo.FirstOrDefault(po => po.Kolona == kol && po.Vrednost != null)?.Pouzdanost ?? 0;
            var o = glavni.Otpravna; var u = glavni.Uputna;
            var vozovi0 = new HashSet<string>(voz.Listovi.SelectMany(x => VozoviIzTeksta((x.P.V.TryGetValue("Referenca", out var rv) ? rv as string : "") + " " + x.P.BrojVoza + " "
                                                                                      + System.IO.Path.GetFileNameWithoutExtension(x.Fajl ?? "")))
                .Concat(VozoviIzTeksta(m.Naslov)).Select(OsnovaVoza).Where(x => x.Length > 0));
            var stanje = NecitljivaStanica(o, Pouzd("OtpravnaID"), u, Pouzd("UputnaID"));
            if (stanje.kolona == null || vozovi0.Count == 0) return null;
            var kola0 = KolaVozaZaPar(voz, m).Where(x => x.Length == 12).Distinct().ToList();
            var kand = new List<(int id, HashSet<string> vozovi, List<string> kola)>();
            foreach (var idS in Kolona("SELECT ID FROM planiranje.tmpJobs WHERE " + stanje.kolona + " = @s AND Kreirano >= DATEADD(day, -@dana, SYSDATETIME())" + Iz() + Aktivan(), "@s", stanje.procitana.Value, "@dana", DanaZaVezu))
            {
                var j = int.Parse(idS);
                if (noviPosloviMaila.Contains(j)) continue;
                var tekst = Kolona("SELECT ISNULL(Referenca, '') FROM planiranje.tmpJobs WHERE ID = @j UNION ALL SELECT ISNULL(ImeFajla, '') + ' ' + ISNULL(Naslov, '') FROM planiranje.tmpDokument WHERE JobID = @j", "@j", j);
                var vz = new HashSet<string>(tekst.SelectMany(t => VozoviIzTeksta(t)).Select(OsnovaVoza).Where(x => x.Length > 0));
                if (!vz.Overlaps(vozovi0)) continue;
                kand.Add((j, vz, KolaPosla(j)));
            }
            var (izbor, poruka) = OdlukaNecitljiveStanice(stanje.opis, string.Join("/", vozovi0), kola0, kand.Select(k => (k.id, k.kola)).ToList());
            if (poruka != null) ishod.Interno.Add("Tovarni list " + glavni.Oznaka + ": " + poruka);
            return izbor;
        }

        /// <summary>v3.4.0 (A5): koja stanica lista je nečitljiva – (kolona posla za pročitanu stanicu, pročitana stanica, opis); kolona null = pravilo ne važi
        /// (obe pročitane ili obe nečitljive). Pouzdanost u procentima (0–100). Čista funkcija.</summary>
        internal static (string kolona, int? procitana, string opis) NecitljivaStanica(int? otpravna, int pouzdO, int? uputna, int pouzdU)
        {
            var prag = (int)Math.Round(Pravila.PragoviSigurnosti.StanicaSigurna * 100);
            var necO = !otpravna.HasValue || pouzdO < prag; var necU = !uputna.HasValue || pouzdU < prag;
            if (necO == necU) return (null, null, null);
            return necU ? ("OtpravnaID", otpravna, "uputna nečitljiva (" + (uputna.HasValue ? "pouzdanost " + pouzdU + " %" : "nije u šifarniku") + ")")
                        : ("UputnaID", uputna, "otpravna nečitljiva (" + (otpravna.HasValue ? "pouzdanost " + pouzdO + " %" : "nije u šifarniku") + ")");
        }

        /// <summary>
        /// v3.4.0 (A5, O9 → A uz uslov 1.1.1, korisnik 15.12.): kandidati istog voza i iste pročitane stanice – tačno jedan sa ≥ 80 % istih kola (bar 2) → taj
        /// posao; inače (kola nepoznata, ispod 80 %, više kandidata) nov posao se ne spaja – INTERNO sa kandidatima. Bez kandidata – null, null. Čista funkcija.
        /// </summary>
        internal static (int? id, string poruka) OdlukaNecitljiveStanice(string opisStanice, string voz, ICollection<string> kola0, IList<(int id, List<string> kola)> kandidati)
        {
            if (kandidati == null || kandidati.Count == 0) return (null, null);
            var ocene = kandidati.Select(k =>
            {
                var kk = (k.kola ?? new List<string>()).Distinct().ToList();
                var isti = kola0 == null ? 0 : kola0.Count(kk.Contains);
                var udeo = kola0 != null && kola0.Count >= 2 && kk.Count >= 2 ? isti / (double)Math.Max(kola0.Count, kk.Count) : -1;
                return (k.id, udeo, opis: udeo < 0 ? "kola nisu poznata" : isti + "/" + Math.Max(kola0.Count, kk.Count) + " kola");
            }).ToList();
            var jaki = ocene.Where(x => x.udeo >= 0.8).ToList();
            if (jaki.Count == 1)
                return (jaki[0].id, null);
            var sp = string.Join("; ", ocene.Select(x => "posao " + x.id + " (" + x.opis + ")"));
            return (null, opisStanice + ", voz " + voz + " – kandidat" + (ocene.Count > 1 ? "i" : "") + " istog voza i iste druge stanice: " + sp
                          + (jaki.Count > 1 ? " – više poslova sa istim kolima" : " – ispod 80 % istih kola (1.1.1)") + "; nov posao nije spojen – moguć duplikat, proveriti i spojiti ručno (O9).");
        }

        private (int? id, string opis) ParGrupa(VozListova voz, MailZaUpis m, IshodUpisa ishod)
        {
            var l0 = voz.Listovi.OrderByDescending(x => !x.P.Prazna).ThenByDescending(x => x.BrojKola).First();
            var smer = l0.P.Smer == 2 ? 2 : 1;
            var st2 = voz.Listovi.Select(x => x.P.V.TryGetValue("Stanica2ID", out var v) ? v as int? : null).FirstOrDefault(x => x.HasValue);
            var kola0 = KolaVozaZaPar(voz, m);
            var oznake0 = voz.Listovi.Select(x => x.P.V.TryGetValue("Referenca", out var v) ? v as string : null).Concat(new[] { m.Naslov }).Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
            var parovi0 = new HashSet<string>(oznake0.SelectMany(KljuceviPara));
            // v3.2 (provera 24.11., 9.6): broj voza i iz teksta maila („voz br 4“, „PRAHOVO 05/06“); za prazna kola u odlasku „ex Prahovo 4“ je
            // upravo voz sa kojim se uparuju (CUV za povratak praznih vagona ex Prahovo 4)
            var teloNovo = Obrada.TekstPosiljaoca("", m.Telo ?? "");
            foreach (var k in KljuceviPara(teloNovo)) parovi0.Add(k);
            if (smer == 2 && voz.SvaPrazna)
                foreach (var t in oznake0.Concat(new[] { teloNovo })) foreach (var k in KljuceviPara(t, saEx: true)) parovi0.Add(k);
            var ponuda0 = voz.Listovi.Select(x => x.P.V.TryGetValue("BrojPonude", out var v) ? Convert.ToString(v) : "").FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? "";
            var ids0 = IdIzNaslova(m.Naslov);
            var datumi0 = voz.Listovi.Select(x => x.P.Datum).Where(d => d.HasValue).Select(d => d.Value).ToList();
            var datum0 = datumi0.Count > 0 ? (smer == 2 ? datumi0.Min() : datumi0.Max()) : m.Primljeno.Date;
            var nit = new HashSet<int>(grupaDokumenata.Keys);
            if (m.Dosije != null)
                foreach (var oz in m.Dosije.Mailovi)
                {
                    var uu = Regex.Match(oz ?? "", @"^UID (\d+)$");
                    if (!uu.Success) continue;
                    foreach (var j in Kolona("SELECT DISTINCT JobID FROM planiranje.tmpDokument WHERE UID = @u AND Sanduce = @s AND JobID IS NOT NULL" + Iz(), "@u", long.Parse(uu.Groups[1].Value), "@s", N0(m.Sanduce, 200)))
                        if (int.TryParse(j, out var ji)) nit.Add(ji);
                }

            // kandidati: poslovi kojima nedostaje ova grupa (druga je stigla); baza bez OP_922 – nema para
            if (!ImaKolonu("tmpJobs", "StanjeGrupe1")) return (null, null);
            // prepiska sa više vozova: poslovi iste prepiske (ovaj mail i dosije) imaju bar dve različite reference
            var refNiti = nit.Count < 2 ? new List<string>() : nit.Select(j => NormOznaka(Skalar("SELECT ISNULL(Referenca, '') FROM planiranje.tmpJobs WHERE ID = @j", "@j", j) as string)).Where(x => x.Length > 0).Distinct().ToList();
            var visevozna = refNiti.Count >= 2;
            var kand = new List<(int id, int? st2, string refPosla, string ponuda)>();
            // v3.3.0 (C2b): partner druge grupe – primalac dolaska (PrimalacID1 / PredajePartneruID) ili pošiljalac odlaska (PosiljalacID2)
            var saPartnerom = ImaKolonu("tmpJobs", "PosiljalacID1");
            var partnerK = new Dictionary<int, int?>();
            using (var cmd = Komanda("SELECT ID, Stanica2ID, ISNULL(Referenca, ''), ISNULL(BrojPonude, '')"
                                     + (saPartnerom ? (smer == 2 ? ", PrimalacID1" : ", PosiljalacID2") : ", CAST(NULL AS int)")
                                     + " FROM planiranje.tmpJobs WHERE StanjeGrupe" + smer + " = 'CEKA'" + Iz()))
            using (var r = cmd.ExecuteReader())
                while (r.Read())
                {
                    kand.Add((r.GetInt32(0), GlavnaStanica(r.IsDBNull(1) ? (int?)null : r.GetInt32(1)), r.GetString(2), Convert.ToString(r.GetValue(3)).Trim()));
                    partnerK[r.GetInt32(0)] = r.IsDBNull(4) ? (int?)null : r.GetInt32(4);
                }
            if (kand.Count == 0) return (null, null);
            st2 = GlavnaStanica(st2);
            // v3.4.0 (A13, odluka 16.12. t. 8): utovarno mesto ovog voza (3.3.14.1 „X (u.m. Y)“) – za „isto mesto“ para
            var um0 = GlavnaStanica(voz.Listovi.Select(x => x.P.V.TryGetValue("UtovarnoMestoID", out var v) ? v as int? : null).FirstOrDefault(x => x.HasValue));
            // partner ovog voza: odlazak → pošiljalac (r1), dolazak → primalac (r4)
            // v3.3.7 (K28): partner dolaska je samo primalac (r4) – PredajePartneruID nije primalac i ne daje znak para
            var partner0 = voz.Listovi.Select(x => x.P.V.TryGetValue(smer == 2 ? "PosiljalacID" : "PrimalacID", out var v) ? v as int? : null).FirstOrDefault(x => x.HasValue);

            string Ime(int? s) => s.HasValue ? MestoStanice(s) + " (" + s + ")" : "–";
            // v3.3.4 (B2): ista pravila (znaci i sukobi) kao provera parova posle upisa maila – OceniPar
            var strana0 = new StranaPara
            {
                Grupa = smer, Kola = kola0, BrojKola = voz.Listovi.Sum(x => x.BrojKola), Partner = partner0, Ponuda = ponuda0, Ids = ids0, Oznake = parovi0,
                Vozovi = new HashSet<string>(voz.Listovi.SelectMany(x => VozoviIzTeksta((x.P.V.TryGetValue("Referenca", out var rv) ? rv as string : "") + " " + x.P.BrojVoza + " " + x.Oznaka))),
                VlakR15 = voz.Listovi.SelectMany(x => x.P.VlakR15 ?? new List<(string broj, int kola)>()).Distinct().ToList(),
                // v3.3.8 (A1): ista hronologija kao noćna provera – bez datuma dokumenta datum prijema maila
                Datum = datum0,
                Referenca = voz.Listovi.Select(x => x.P.V.TryGetValue("Referenca", out var rv2) ? rv2 as string : null).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? "",
                Ex = voz.Listovi.Select(x => x.P.ExVoza).Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList(),
            };
            if (smer == 1) strana0.PovratakVoza = PovratakVoza(strana0.Vozovi, null);
            var pogodci = new List<(int id, string opis, bool jak)>();
            var premestanje = new List<string>(); var deljenje = new List<string>(); var sukobi = new List<string>(); var potvrde = new List<string>();
            foreach (var k in kand)
            {
                var pk0 = CitajZaPar(k.id);
                if (pk0 == null) continue;
                var stranaK = StranaIzPosla(pk0);
                var dol = smer == 1 ? strana0 : stranaK; var odl = smer == 1 ? stranaK : strana0;
                var oc = OceniPar(dol, odl, nit.Contains(k.id) && !visevozna, NazivPartnera);
                var udeo = Math.Max(0, oc.Udeo);
                var opisKola = oc.OpisKola;
                // v3.2.3 (A2, Bor 1657 ↔ 1636: ista ponuda 8957, Stanica2 „Bor teretna“ / „Bor“): pravilo Stanice2 se ne menja, ali se par koji bi
                // bio spojen da nije različite Stanice2 beleži u INTERNO sa obe stanice (korisnik odlučuje da li su iste – OP_Stanice.DuplikatOd)
                // v3.4.0 (A13): isto mesto i preko utovarnog mesta (Stanica2 jednog = u.m. drugog, isto u.m.); kola i dalje odlučuju
                var drugaSt2 = !st2.HasValue || !IstoMestoPara(st2, um0, k.st2, pk0.Um);
                // v3.8.5 (B2, 8868 Pančevo varoš / 10576 Pančevo glavna): stanice istog mesta uz ista kola i istu oznaku voza su isti obrt
                if (drugaSt2 && IstoMestoIOznaka(st2, k.st2, udeo, ZajednickaOznaka(voz.Listovi.Select(L0), voz.Listovi.Select(x => System.IO.Path.GetFileNameWithoutExtension(x.Fajl ?? "")), new[] { pk0.Ref }, pk0.Fajlovi)) is string oznM)
                {
                    drugaSt2 = false;
                    oc.Napomene.Add(PorukaIstogMesta(oznM));
                }
                if (drugaSt2 && udeo >= 0.8)
                {
                    premestanje.Add("posao " + k.id + " (" + opisKola + ", Stanica2 " + Ime(k.st2) + " ≠ " + Ime(st2) + ")");
                    continue;
                }
                if (drugaSt2)
                {
                    if (st2.HasValue && k.st2.HasValue && oc.Znaci.Count > 0 && oc.Sukobi.Count == 0)
                        ishod.Interno.Add("Grupa " + smer + ": par sa poslom " + k.id + " odbijen samo zbog Stanice2 – " + Ime(st2) + " ≠ " + Ime(k.st2) + " (posao " + k.id + "); znaci: "
                                          + string.Join(", ", oc.Znaci) + " – ako su to iste stanice, označiti duplikat u OP_Stanice (DuplikatOd); nije spojeno.");
                    continue;
                }
                if (oc.OdlukaKola == "deljenje")
                {
                    var ostali = oc.Znaci.Where(x => x != opisKola).ToList();
                    deljenje.Add("posao " + k.id + " (" + opisKola + (ostali.Count > 0 ? "; " + string.Join(", ", ostali) : "") + ", Stanica2 " + Ime(st2) + ")");
                    continue;
                }
                if (oc.Sukobi.Count > 0)
                {
                    if (oc.Znaci.Count > 0) sukobi.Add("posao " + k.id + ": " + string.Join(", ", oc.Znaci) + ", ali " + string.Join("; ", oc.Sukobi));
                    continue;
                }
                if (oc.OdlukaKola == "razliciti") continue;
                if (oc.Znaci.Count == 0)
                {
                    if (udeo >= 0.2) deljenje.Add("posao " + k.id + " (" + opisKola + ", Stanica2 " + Ime(st2) + ")");
                    continue;
                }
                // v3.3.7 (1.1.1): oznaka voza, ID najave, r15 i prepiska su samo potvrda – bez istih kola (ili partnera/ponude) samo predlog + INTERNO
                if (oc.SamoPotvrda) { potvrde.Add("posao " + k.id + ": " + string.Join(", ", oc.Znaci)); continue; }
                if (!oc.Spoji) continue;
                // v3.3.8 (A1): ista odluka para kao noćna provera – bez poznatog datuma kandidata nema spajanja; evidencija izlaska istih kola između
                if (!pk0.Datum.HasValue)
                {
                    sukobi.Add("posao " + k.id + ": " + string.Join(", ", oc.Znaci) + ", ali datum posla nije poznat – hronologija se ne može proveriti");
                    continue;
                }
                // v3.8.0 (N59): Stanica2 i vozovi ovog voza – za dokaz međuobrta odlaskom istog šatla bez spiska kola
                var sam = new PosaoZaPar { Id = -1, Grupa = smer, Datum = datum0, Kola = kola0.Where(x => x.Length == 12).Distinct().ToList(), St2 = st2, Vozovi = new HashSet<string>(strana0.Vozovi) };
                if (EvidencijaIzlaska(smer == 1 ? sam : pk0, smer == 1 ? pk0 : sam) is string evU)
                {
                    sukobi.Add("posao " + k.id + ": " + string.Join(", ", oc.Znaci) + ", ali " + evU);
                    continue;
                }
                pogodci.Add((k.id, string.Join(", ", oc.Znaci) + (oc.Napomene.Count > 0 ? "; " + string.Join("; ", oc.Napomene) : "") + ", Stanica2 " + Ime(st2), oc.Jak));
            }
            foreach (var x in premestanje) ishod.Interno.Add("Grupa " + smer + ": ista kola kao " + x + " – moguće premeštanje kola, potreban poseban posao (nije spojeno).");
            if (pogodci.Count == 0 && deljenje.Count > 0) ishod.Interno.Add("Grupa " + smer + ": delimično ista kola kao " + string.Join("; ", deljenje) + " – deljenje ili spajanje kola, nije spojeno (proveriti).");
            foreach (var x in sukobi) ishod.Interno.Add("Grupa " + smer + ": znaci u sukobu – " + x + " – nije spojeno.");
            if (pogodci.Count == 0 && potvrde.Count > 0)
            {
                ishod.PredloziPara++;
                ishod.Interno.Add("Grupa " + smer + ": predlog para – " + string.Join("; ", potvrde) + " – kola nisu poznata (oznaka voza, ID najave i r15 su samo potvrda), nije spojeno; proveriti.");
            }
            // v3.3.7 (A2/A5): kola ovog voza već aktivna u drugom otvorenom poslu iste grupe – nema para (isti obrt ne može imati ista kola u dva posla)
            if (pogodci.Count > 0 && kola0.Count >= 2)
            {
                // v3.4.0 (A3, O7): dolazak para – ovaj voz (dolazak) ili jedini kandidat (odlazak); odlazak trećeg posla pre njega je raniji obrt
                var dolPara = smer == 1 ? datum0 : pogodci.Count == 1 ? CitajZaPar(pogodci[0].id)?.Datum : null;
                // v3.8.1 (N65): dolazak trećeg posla posle odlaska para je kasniji obrt
                var odlPara = smer == 2 ? datum0 : pogodci.Count == 1 ? CitajZaPar(pogodci[0].id)?.Datum : null;
                var treci = KolaUTrecemPoslu(pogodci.Select(x => x.id).Concat(noviPosloviMaila), smer, kola0.Where(x => x.Length == 12).ToList(), dolPara, ishod, odlPara);
                if (treci != null)
                {
                    ishod.PredloziPara++;
                    ishod.Interno.Add("Grupa " + smer + ": par sa " + string.Join(", ", pogodci.Select(x => "posao " + x.id)) + " nije spojen – " + treci + "; proveriti ručno.");
                    return (null, null);
                }
            }
            // v3.2 (provera 24.11., 9.6): tačno jedan kandidat sa jakim znakom (ista kola, oznaka voza, ID najave, r15) ima prednost nad kandidatima samo
            // sa ponudom / partnerom / prepiskom
            var jaki = pogodci.Where(x => x.jak).ToList();
            if (pogodci.Count > 1 && jaki.Count == 1)
            {
                ishod.Interno.Add("Grupa " + smer + ": više mogućih poslova (" + string.Join("; ", pogodci.Select(x => "posao " + x.id + ": " + x.opis)) + ") – izabran posao " + jaki[0].id + " po jakom znaku.");
                return (jaki[0].id, jaki[0].opis);
            }
            if (pogodci.Count == 1) return (pogodci[0].id, pogodci[0].opis);
            if (pogodci.Count > 1)
                ishod.Interno.Add("Grupa " + smer + ": više mogućih poslova (" + string.Join("; ", pogodci.Select(x => "posao " + x.id + ": " + x.opis)) + ") – nije spojeno, nov posao.");
            return (null, null);
        }

        /// <summary>v3.3.4 (B2): strana para iz posla u bazi (isti podaci za oba prolaza).</summary>
        private StranaPara StranaIzPosla(PosaoZaPar p) => new StranaPara
        {
            Id = p.Id, Grupa = p.Grupa, Kola = p.Kola, BrojKola = p.BrojKola, Partner = p.Grupa == 1 ? p.Primalac1 : p.Posiljalac2, Ponuda = p.Ponuda,
            Ids = p.Ids, Oznake = p.Oznake, Vozovi = p.Vozovi, VlakR15 = p.VlakR15, Datum = p.Datum, DatumPoslednji = p.DatumPoslednji,
            PovratakVoza = p.Grupa == 1 ? PovratakVoza(p.Vozovi, p.Id) : null,
            Referenca = p.Ref, Ex = p.Ex,
        };

        /// <summary>Broj vozova (grupa listova) u mailu koji se upisuje – v3.3.4 (B5).</summary>
        private int vozovaUMailu = 1;

        /// <summary>
        /// v3.3.4 (B4, B5): kola voza za poređenje para – kola tovarnih listova voza i spiskova kola iz maila koji pripadaju TOM vozu (ista kola ≥ 50 %, isti
        /// broj voza u imenu spiska, ili jedini voz u mailu). Spisak drugog tovarnog lista istog maila (Excel „ex279“ uz CIM 288) se ne koristi.
        /// </summary>
        private List<string> KolaVozaZaPar(VozListova voz, MailZaUpis m)
        {
            var kolaL = voz.Listovi.SelectMany(x => x.P.Kola).Select(BrojKolaUic.Cifre).Where(x => x.Length > 0).Distinct().ToList();
            var vozoviL = new HashSet<string>(voz.Listovi.SelectMany(x => VozoviIzTeksta((x.P.V.TryGetValue("Referenca", out var rv) ? rv as string : "") + " " + x.P.BrojVoza + " " + x.Oznaka)).Select(OsnovaVoza).Where(x => x.Length > 0));
            var rez = new List<string>(kolaL);
            foreach (var d in (m.Provera?.Dokumenti ?? new List<Model.Dokument>()).Where(d => d.Tip == Model.TipDokumenta.SpisakKola && !d.IzDosijea))
            {
                var ks = d.Spisak.SelectMany(s => s.Kola).Select(k => BrojKolaUic.Cifre(k.Broj)).Where(x => x.Length > 0).Distinct().ToList();
                if (ks.Count == 0) continue;
                var vozoviS = new HashSet<string>(VozoviIzTeksta(d.Fajl, saEx: true).Select(OsnovaVoza).Where(x => x.Length > 0));
                bool pripada;
                if (kolaL.Count > 0) pripada = UdeoIstihKola(kolaL, ks) >= 0.5;
                else if (vozoviS.Count > 0 && vozoviL.Count > 0) pripada = vozoviS.Overlaps(vozoviL);
                else pripada = vozovaUMailu <= 1;
                if (pripada) rez.AddRange(ks);
            }
            return rez.Distinct().ToList();
        }

        /// <summary>
        /// v3.2 (2.3, znak 2): ključevi uparene oznake voza – slovni delovi bez redosleda + broj („HER-SAD 82“ i „SAD-HER 82“ → „HER|SAD#82“).
        /// „ex…“ (ex256) nije znak. Iz r8/reference i naslova maila.
        /// </summary>
        internal static IEnumerable<string> KljuceviPara(string tekst) => KljuceviPara(tekst, false);

        /// <summary>
        /// v3.2 (provera 24.11., 9.6): <paramref name="saEx"/> – i oznaka iza „ex“ („ex Prahovo 4“): za prazna kola u odlasku to je voz sa kojim se
        /// uparuju. Uz to „voz br 4“ / „train no 4“ → „VOZ#4“.
        /// </summary>
        internal static IEnumerable<string> KljuceviPara(string tekst, bool saEx)
        {
            var t = Slicnost.Osnovno(tekst ?? "").ToUpperInvariant();
            // v3.3.4 (B1): „ID 313“, „Dokumentacija za predaju ID 1746“ je ID najave u KP sistemu – nije oznaka voza (dolazak i odlazak imaju svaki svoju najavu)
            t = Regex.Replace(t, @"(?<![A-Z0-9])ID\s*\d{3,5}(?:\s+(?:I\s+)?\d{3,5}(?!\d))*", " ");
            var rez = new HashSet<string>(StringComparer.Ordinal);
            // v3.3.4 (B3): broj voza sa oznakom prazan/pun ostaje deo oznake („279E“ ≠ „279F“ – povratak istog voza nije isti voz)
            foreach (Match v in Regex.Matches(t, @"(?<![A-Z0-9])(?:VOZ|VOZA|TRAIN|ZUG|VLAK|VONAT)\s*(?:BR|NO|NR|BROJ|NUMBER)?[\s.:#]*(\d{1,4})([EF](?![A-Z0-9]))?(?![\d/]|[.,]\d)"))
                rez.Add("VOZ#" + v.Groups[1].Value.TrimStart('0') + v.Groups[2].Value);
            // v3.3.4 (registar R-E299: CUV „for train no. ex256“ ↔ posao 256F): prazna kola „ex NNN“ su kola punog voza NNN(F) – ključ VOZ#NNNF i VOZ#NNN
            if (saEx)
                foreach (Match v in Regex.Matches(t, @"(?<![A-Z0-9])EX\s*(\d{2,4})(?![\d/])"))
                { var b = v.Groups[1].Value.TrimStart('0'); rez.Add("VOZ#" + b + "F"); rez.Add("VOZ#" + b); }
            foreach (Match m in Regex.Matches(t, @"(?<![A-Z0-9])((?:[A-Z]{2,}[\s\-_/.:]*){1,4})(\d{1,4}[A-Z]?)(?![A-Z0-9])"))
            {
                // „ex256“, „ex Prahovo 4“: oznaka iza „ex“ sama nije znak (2.3) – osim za prazna kola u odlasku (saEx)
                var reci = Regex.Matches(m.Groups[1].Value, "[A-Z]{2,}").Cast<Match>().Select(x => x.Value).ToList();
                var ex = reci.FindLastIndex(x => x == "EX");
                if (ex >= 0 && !saEx) continue;
                if (ex >= 0) reci = reci.Skip(ex + 1).ToList();
                reci = reci.Where(x => !NeOznaka.Contains(x)).ToList();
                // poslednjih 1–3 reči ispred broja, bez redosleda („HER-SAD 82“ = „SAD-HER 82“; „najava za Coal 20“ = „Budamar Coal 20“)
                for (int n = 1; n <= Math.Min(3, reci.Count); n++)
                    rez.Add(string.Join("|", reci.Skip(reci.Count - n).OrderBy(x => x, StringComparer.Ordinal)) + "#" + m.Groups[2].Value.TrimStart('0'));
            }
            // ista referenca (r8, normalizovana, 3+ znaka sa cifrom, ne „ex…“)
            var norm = NormOznaka(tekst);
            if (norm.Length >= 3 && norm.Length <= 20 && Regex.IsMatch(norm, @"\d") && !norm.StartsWith("EX", StringComparison.Ordinal) && !Regex.IsMatch(tekst ?? "", @"\s\S+\s")
                && !Regex.IsMatch(norm, @"^ID\d+$")) rez.Add("REF#" + norm);
            return rez;
        }

        /// <summary>Reči koje nisu deo oznake voza („voz 264“, „za 20“, „ID 1650“, „RE:“…).</summary>
        private static readonly HashSet<string> NeOznaka = new HashSet<string>(StringComparer.Ordinal)
        { "ZA", "VOZ", "VOZA", "ZUG", "TRAIN", "NO", "NR", "BR", "CIM", "CUV", "CIT", "ID", "RE", "FW", "FWD", "AW", "WG", "KP", "NA", "SA", "OD", "DO", "JCI", "NHM", "STR", "UM", "AVISO", "NAJAVA", "WEEK", "PLAN",
          // v3.2 (provera 24.11., 9.2): reči iz naslova test/prosleđenih mailova nikad nisu oznaka voza („FW: fw test1“ → „TEST 1“)
          "TEST", "TESTS", "PROBA", "STATUS", "INFO", "ARR", "ETA", "ETD", "DOC", "DOCS", "FILE", "PAGE", "PART", "VER", "VERZIJA", "VERSION", "PRILOG", "ATTACHMENT" };

        /// <summary>v3.2: grupa (1/2) poslednjeg voza upisanog u posao u ovom mailu – za Grupa u tmpJobsDogadjaj.</summary>
        internal readonly Dictionary<int, int> grupaDokumenata = new Dictionary<int, int>();

        /// <summary>v3.3.10 (C1, 3697 posle F7 3.3.9): tranzit koji već drži oba smera (grupa 2 STIGLA) – sledeći dokument ne vraća NIJE_POTREBNA i ne briše grupu 2.</summary>
        internal static bool TranzitObaSmera(string staraVrsta, string staroStanje2) => staraVrsta == "TRANZIT" && staroStanje2 == "STIGLA";

        /// <summary>v3.3.10 (C1): nova verzija lista koji je u spojenom tranzitu povratak (smer 2) ostaje povratak – ne vraća se u grupu 1.</summary>
        internal static bool PovratakTranzitaOstaje(ZapisTl stari, ZapisTl novi) =>
            stari != null && novi != null && stari.Smer == 2 && stari.VrstaLista == "TRANZIT" && novi.VrstaLista == "TRANZIT" && novi.Smer != 2;

        /// <summary>
        /// v3.3.10 (C1, code-review): nov tranzitni list (drugi ključ) u posao spojenog tranzita – granice zamenjene u odnosu na posao (ulaz = Stanica3 posla,
        /// izlaz = Stanica1 posla) znače povratak (smer 2, grupa 2), ne prvi prolaz.
        /// </summary>
        internal static bool PovratakPoGranicama(bool tranzitObaSmera, int? s1Posla, int? s3Posla, int? s1Lista, int? s3Lista) =>
            tranzitObaSmera && TranzitSuprotanSmer(s1Posla, s3Posla, s1Lista, s3Lista);

        /// <summary>
        /// v3.2 (tačka 2.2): VrstaPosla i stanje grupa iz zapisa TL. Tranzit i domaći: samo grupa 1, grupa 2 NIJE_POTREBNA (spojen tranzit: grupa 2 = povratak).
        /// Obe grupe: „&lt;obrazac grupe 1&gt;-&lt;obrazac grupe 2&gt;“ (CIM ako grupa ima bar jedan CIM, inače CUV); jedna grupa: NEPOTPUN.
        /// </summary>
        internal static (string vrsta, string stanje1, string stanje2) VrstaPosla(List<List<ZapisTl>> grupe)
        {
            var g1 = grupe.Count > 0 ? grupe[0] : new List<ZapisTl>(); var g2 = grupe.Count > 1 ? grupe[1] : new List<ZapisTl>();
            // v3.2.1 (tačka 1, TIK): vrsta po VEĆINI listova grupe 1 – jedan loše pročitan list („tranzit“) ne menja dolazak u tranzit
            // v3.5.0 (A4.3, N28): većina samo iz listova sa pouzdano pročitanom otpravnom i uputnom; kada takvih nema – svi listovi
            var g1s = g1.Where(z => z.VrstaNesigurna != true).ToList(); if (g1s.Count == 0) g1s = g1;
            bool Vecina(string v) => g1s.Count > 0 && g1s.Count(z => z.VrstaLista == v) * 2 > g1s.Count;
            // v3.3.10 (C1, #16): spojen tranzit drži oba smera – povratak (tranzitni list smera 2) je grupa 2; pogrešno pročitan list odlaska u tranzitu
            // nije povratak (code-review) – grupa 2 ostaje NIJE_POTREBNA
            if (Vecina("TRANZIT")) return ("TRANZIT", "STIGLA", g2.Any(z => z.VrstaLista == "TRANZIT" && z.Smer == 2) ? "STIGLA" : "NIJE_POTREBNA");
            if (Vecina("DOMACI")) return ("DOMACI", "STIGLA", "NIJE_POTREBNA");
            string Obr(List<ZapisTl> g) => g.Any(z => string.Equals(z.Obrazac, "CIM", StringComparison.OrdinalIgnoreCase)) ? "CIM" : g.Any(z => string.Equals(z.Obrazac, "CUV", StringComparison.OrdinalIgnoreCase)) ? "CUV" : g.All(z => z.Prazna) ? "CUV" : "CIM";
            var s1 = g1.Count > 0 ? "STIGLA" : "CEKA"; var s2 = g2.Count > 0 ? "STIGLA" : "CEKA";
            return (g1.Count > 0 && g2.Count > 0 ? Obr(g1) + "-" + Obr(g2) : "NEPOTPUN", s1, s2);
        }

        // ------------------------------------------------------------------------------------------- CIT 18 – original po znacima (v3.0.3, 2.1)

        private const string Cit18BezOriginala = "CIT18_BEZ_ORIGINALA";   // OP_919

        internal sealed class ZnaciCit18
        {
            public int? Id; public string Ponuda = ""; public int? O, U; public string Nhm4 = ""; public DateTime? Primljeno;
        }

        private ZnaciCit18 ZnaciCit18Lista(ListPosla l, MailZaUpis m) => new ZnaciCit18
        {
            Ponuda = Convert.ToString(l.P.V.TryGetValue("BrojPonude", out var bp) ? bp : "") ?? "", O = l.Otpravna, U = l.Uputna, Nhm4 = l.P.Nhm4 ?? "", Primljeno = m.Primljeno,
        };

        private ZnaciCit18 ZnaciCit18Posla(int jobId)
        {
            var r = Red("SELECT ISNULL(j.BrojPonude, '') AS Ponuda, j.OtpravnaID, j.UputnaID, j.NHM1, (SELECT MAX(d.Primljeno) FROM planiranje.tmpDokument d WHERE d.JobID = j.ID) AS Prim FROM planiranje.tmpJobs j WHERE j.ID = @id", "@id", jobId);
            int? I(object o) => o is int x ? x : (int?)null;
            var nhmId = I(r["NHM1"]);
            return new ZnaciCit18
            {
                Id = jobId, Ponuda = Convert.ToString(r["Ponuda"] ?? "").Trim(), O = I(r["OtpravnaID"]), U = I(r["UputnaID"]),
                Nhm4 = nhmId.HasValue ? sif.Nhm.FirstOrDefault(z => z.Id == nhmId.Value)?.Kod4 ?? "" : "", Primljeno = r["Prim"] as DateTime?,
            };
        }

        /// <summary>
        /// v3.0.3 (2.1): CIT 18 i posao su ista pošiljka kada imaju istu ponudu KP, istu relaciju (ista uputna stanica ili isto mesto –
        /// „BOR TERETNA“ / „BOR“ –, ili ista otpravna), robu iste grupe NHM (kada su obe poznate) i prijem u razmaku do 10 dana.
        /// </summary>
        internal static string SlazeSeCit18(ZnaciCit18 a, ZnaciCit18 b, Func<int?, string> mesto)
        {
            if (a.Ponuda.Length == 0 || a.Ponuda != b.Ponuda) return null;
            if (!a.Primljeno.HasValue || !b.Primljeno.HasValue) return null;
            var dana = Math.Abs((a.Primljeno.Value - b.Primljeno.Value).TotalDays);
            if (dana > 10) return null;
            var mu = mesto(a.U);
            var rel = (a.U.HasValue && a.U == b.U) || (mu.Length >= 3 && mu == mesto(b.U)) || (a.O.HasValue && a.O == b.O);
            if (!rel) return null;
            if (a.Nhm4.Length >= 2 && b.Nhm4.Length >= 2 && a.Nhm4.Substring(0, 2) != b.Nhm4.Substring(0, 2)) return null;
            return "ponuda " + a.Ponuda + ", relacija" + (a.Nhm4.Length >= 2 && b.Nhm4.Length >= 2 ? ", NHM " + b.Nhm4 : "") + ", " + Math.Round(dana, 1).ToString(CultureInfo.InvariantCulture) + " dana";
        }

        private string MestoStanice(int? id)
        {
            if (!id.HasValue) return "";
            var opis = sif.Stanice.FirstOrDefault(x => x.Id == id.Value)?.Opis ?? "";
            return Regex.Match(PraviloKp.Normalizuj(opis), @"[a-z]+").Value;
        }

        /// <summary>v3.3.7 (V5): pun naziv stanice za poruke („Novi Sad ranžirna (231)“), ne prva reč.</summary>
        internal string NazivStanice(int? id)
        {
            if (!id.HasValue) return "–";
            var opis = (sif.Stanice.FirstOrDefault(x => x.Id == id.Value)?.Opis ?? "").Trim();
            return (opis.Length > 0 ? opis + " " : "") + "(" + id.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")";
        }

        /// <summary>Original za CIT 18 po znacima: tačno jedan posao – veza; više – kandidati (opis), bez veze.</summary>
        private (int? id, string kandidati) Cit18PoZnacima(ZnaciCit18 cit, int? osim)
        {
            if (cit.Ponuda.Length == 0) return (null, "");
            var siroci = new HashSet<int>(Kolona("SELECT DISTINCT JobID FROM planiranje.tmpJobsIstorija WHERE Razlog = @r AND JobID IS NOT NULL" + Iz(), "@r", Cit18BezOriginala).Select(int.Parse));
            var nadjeni = new List<(int id, string opis)>();
            foreach (var j in Kolona("SELECT ID FROM planiranje.tmpJobs WHERE BrojPonude = @p" + Iz() + Aktivan(), "@p", cit.Ponuda).Select(int.Parse))
            {
                if (j == osim || siroci.Contains(j)) continue;
                if (SlazeSeCit18(cit, ZnaciCit18Posla(j), MestoStanice) is string op) nadjeni.Add((j, op));
            }
            if (nadjeni.Count == 1) return (nadjeni[0].id, nadjeni[0].opis);
            return (null, string.Join("; ", nadjeni.Select(x => "posao " + x.id + " (" + x.opis + ")")));
        }

        /// <summary>
        /// v3.0.3 (2.1): nov posao preuzima raniji CIT 18 bez originala (CIT 18 stigao pre tovarnog lista – UID 184 pre UID 230) kada se
        /// slaže tačno jedan: dokumenti, događaji i istorija prelaze na posao, napomena „CIT 18 – otkačena kola …“, posao CIT 18 se briše.
        /// </summary>
        private void PreuzmiCit18(int jobId, ZnaciCit18 posao, int? dokId, IshodUpisa ishod)
        {
            if (posao.Ponuda.Length == 0) return;
            var siroci = Kolona("SELECT DISTINCT JobID FROM planiranje.tmpJobsIstorija WHERE Razlog = @r AND JobID IS NOT NULL AND JobID <> @j" + Iz(), "@r", Cit18BezOriginala, "@j", jobId).Select(int.Parse).ToList();
            var slazu = siroci.Select(c => (c, op: SlazeSeCit18(ZnaciCit18Posla(c), posao, MestoStanice))).Where(x => x.op != null).ToList();
            if (slazu.Count != 1) return;
            var (cid, opis) = slazu[0];
            var tekst = Skalar("SELECT TOP 1 Napomena FROM planiranje.tmpJobsIstorija WHERE JobID = @c AND Razlog = @r ORDER BY ID", "@c", cid, "@r", Cit18BezOriginala) as string ?? "CIT 18";
            Izvrsi("UPDATE planiranje.tmpJobsIstorija SET Razlog = 'CIT18' WHERE JobID = @c AND Razlog = @r", "@c", cid, "@r", Cit18BezOriginala);
            foreach (var t in new[] { "tmpDokument", "tmpTeretnica", "tmpJobsIstorija", "tmpJobsDogadjaj" })
                Izvrsi("IF OBJECT_ID(N'planiranje." + t + "', N'U') IS NOT NULL UPDATE planiranje." + t + " SET JobID = @j WHERE JobID = @c", "@j", jobId, "@c", cid);
            Izvrsi("DELETE FROM planiranje.tmpJobsPolje WHERE JobID = @c", "@c", cid);
            Izvrsi("DELETE FROM planiranje.tmpJobs WHERE ID = @c", "@c", cid);
            var stara = Skalar("SELECT Napomena FROM planiranje.tmpJobs WHERE ID = @id", "@id", jobId) as string;
            if (NapomenaRedovi(stara, new[] { tekst }) is string nap18) Izvrsi("UPDATE planiranje.tmpJobs SET Napomena = @n WHERE ID = @id", "@n", nap18, "@id", jobId);
            Istorija(jobId, null, null, cid.ToString(), jobId.ToString(), dokId, "CIT18", PodaciPosla.Skrati(tekst + " – raniji posao " + cid + " (CIT 18 bez originala) spojen sa ovim poslom: " + opis, 400));
            ishod.Napomene.Add(tekst + " → posao " + jobId + " (raniji CIT 18, posao " + cid + ", spojen: " + opis + ")");
        }

        // ------------------------------------------------------------------------------------------- CIT 7 (5.6)

        /// <summary>
        /// v2.9.1 (5.6): CIT 7 povezan sa poslom (broj pošiljke r62 / ključ lista, pa brojevi kola, pa dosije) ažurira posao: „Box 25: …“ →
        /// neto (spisak kola ima prednost – razlika ide u napomenu), „wagon … detached“ → stavka Otkacena = 1 (ako su kola na spisku),
        /// Box 4 / 10 / 12 → primalac / uputna (i PredajePartneru kada je KP poslednji). Svaka izmena u istoriju (izvor CIT 7, datum) i
        /// jedan red u Napomeni.
        /// </summary>
        /// <summary>v3.4.0 (P3): rok za posao po broju voza iz imena CIT 7 (dana, isto kao C3 3.3.13).</summary>
        internal const int DanaCit7PoVozu = 45;

        /// <summary>v3.4.0 (P3): oznaka voza iz imena fajla CIT 7 – „281.1E-HŽC-12-26-CIT7.2.pdf“ → „281E“, „CIT7 285E.pdf“ → „285E“; null kada je nema.</summary>
        internal static string VozIzImenaCit7(string fajl)
        {
            var ime = System.IO.Path.GetFileNameWithoutExtension((fajl ?? "").Replace('\\', '/').Split('/').Last());
            var mv = Regex.Match(ime, @"(?i)(?<![\p{L}\d.])(\d{3,4})(?:[._]\d)?[._]?([EF])(?![\p{L}])");
            return mv.Success ? mv.Groups[1].Value + mv.Groups[2].Value.ToUpperInvariant() : null;
        }

        /// <summary>v3.2.4 (B4): vraća posao kome je CIT 7 promenio Stanicu2 (nova uputna dolaska) – za ponovno traženje para; inače null.</summary>
        private int? PrimeniCit7(Cit7Rezultat c7, int? dokId, MailZaUpis m, IshodUpisa ishod)
        {
            if (c7?.Z == null) return null;
            int? promenjenaStanica2 = null;
            var z = c7.Z;
            int? jobId = null;
            // v3.3.0 (B): CIT 7 vezan za list istog maila – posao upravo tog lista (po oznaci lista); fajl sa više listova (doc..pdf) nije jednoznačan
            if (c7.Veza?.IzIstogMaila == true && c7.Veza.Lista?.Oznaka != null && poslovPoOznaciLista.TryGetValue(c7.Veza.Lista.Oznaka, out var jOz)) jobId = jOz;
            // v3.2.4 (B2): CIT 7 vezan za list istog maila (i po starim vrednostima) – posao tog lista po njegovom dokumentu u ovom mailu, PRE ključa i kola
            // (krug J, UID 904: CUV 264E – prazna kola se vraćaju – ima ista kola kao raniji 264F, posao 1777; CIT 7 se odnosi na posao lista 264E)
            if (jobId == null && c7.Veza?.IzIstogMaila == true && !string.IsNullOrEmpty(c7.Veza.Fajl)
                && Skalar("SELECT TOP 1 JobID FROM planiranje.tmpDokument WHERE UID = @u AND Sanduce = @s AND JobID IS NOT NULL AND (ImeFajla = @f OR ImeFajla LIKE @f2)" + Iz(),
                          "@u", m.Uid, "@s", N(m.Sanduce, 200), "@f", N(System.IO.Path.GetFileName(c7.Veza.Fajl), 400), "@f2", "%/" + System.IO.Path.GetFileName(c7.Veza.Fajl)) is object jl && !(jl is DBNull))
                jobId = Convert.ToInt32(jl);
            if (jobId == null && c7.Veza?.Lista?.Cim != null) jobId = PosaoPoKljucu(Ponavljanja.KljucLista(c7.Veza.Lista.Cim));
            if (jobId == null)
            {
                var r62 = R62Kljuc(new Identifikacija { Zemlja = z.Zemlja, Stanica = z.Stanica, Preduzece = z.Preduzece, Broj = z.Broj });
                if (r62 != null) jobId = PosaoPoKljucu(r62);
            }
            // v3.4.0 (P3, UID 3906: „285.1E-KP-12-26-CIT7.1.pdf“ → 3471, „281.1E-HŽC-12-26-CIT7.2.pdf“ → 4835 – ista identifikacija CUV, bez kola): broj voza iz
            // imena fajla CIT 7 (281.1E = voz 281E) – posao tog voza (Referenca / ključ ref:) ne stariji od 45 dana; jedan kandidat → primena, više → INTERNO
            if (jobId == null && VozIzImenaCit7(c7.Fajl) is string vozC7)
            {
                var kand = Kolona("SELECT CAST(ID AS varchar(12)) FROM planiranje.tmpJobs WHERE (Referenca = @v OR KljucPosiljke LIKE @k)"
                                  + (ImaKolonu("tmpJobs", "PripojenPoslu") ? " AND PripojenPoslu IS NULL" : "")
                                  + " AND Kreirano >= DATEADD(day, -@dana, @t)" + Iz(), "@v", vozC7, "@k", "ref:" + vozC7 + "|%", "@dana", DanaCit7PoVozu, "@t", m.Primljeno)
                           .Select(int.Parse).Distinct().ToList();
                if (kand.Count == 1) { jobId = kand[0]; c7.Osnov.Add("broj voza " + vozC7 + " iz imena fajla"); }
                // v3.4.0 (code-review): čekajući CIT 7 (SamoPoVozu, pokušaj uz svaki mail) ne ponavlja INTERNO – javljen je kada je prvi put sačuvan
                else if (kand.Count > 1 && !c7.SamoPoVozu)
                    ishod.Interno.Add("CIT 7 " + System.IO.Path.GetFileName(c7.Fajl) + ": voz " + vozC7 + " iz imena fajla ima više poslova (" + string.Join(", ", kand) + ") – nije primenjen; proveriti ručno.");
            }
            var kola = z.BrojeviKola.Concat(c7.Veza?.Kola ?? new List<string>()).Distinct().ToList();
            if (jobId == null && kola.Count > 0 && TeretnicaIstihKola(kola, true) is var tk && tk?.jobId != null) jobId = tk.Value.jobId;
            if (jobId == null && kola.Count > 0)
            {
                var po = Skalar("SELECT TOP 1 t.JobID FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID IS NOT NULL" + Iz("t") + " AND s.BrojKola IN ("
                                + string.Join(", ", kola.Select((k, i) => "@k" + i)) + ") ORDER BY t.ID DESC", kola.SelectMany((k, i) => new object[] { "@k" + i, BrojKolaUic.ZaTeretnicu(k) }).ToArray());
                if (po != null) jobId = Convert.ToInt32(po);
            }
            // v3.3.0 (B2, UID 1624 → 2157): CIT 7 se nikad ne vezuje samo po dosijeu ili stanici – bez znaka iz sadržaja (r62, list, kola) nema upisa;
            // CIT 7 se čuva kao čekajući i primenjuje kada stigne njegov list (B3)
            if (jobId.HasValue && Otkazan(jobId.Value))
            {
                ishod.Interno.Add("CIT 7 " + System.IO.Path.GetFileName(c7.Fajl) + " se odnosi na posao " + jobId + ", koji je OTKAZANO – nije primenjen (v3.8.4 K2).");
                return null;
            }
            if (jobId == null && c7.SamoPoVozu) return null;   // v3.4.0 (P3): čekajući CIT 7 i dalje čeka, bez ponovljenog INTERNO
            if (jobId == null)
            {
                c7.Ceka = c7.CekajuciIzMaila == null; c7.CekajuciDokId = c7.CekajuciDokId ?? dokId;
                if (c7.Ceka) ishod.Cit7Ceka++;
                ishod.Napomene.Add("CIT 7 (" + c7.Fajl + "): posao nije pronađen – čeka svoj tovarni list (tmpDokument, čekajući CIT 7)");
                ishod.Interno.Add("CIT 7 " + System.IO.Path.GetFileName(c7.Fajl) + " (" + (c7.Z.Identifikacija.Length > 0 ? "r62 " + c7.Z.Identifikacija : "bez r62") + "): nema znaka iz sadržaja za posao (r62, pošiljalac/primalac, broj voza, kola) – nije primenjen; čeka tovarni list.");
                return null;
            }
            if (c7.Osnov.Any(x => x.StartsWith("stara r", StringComparison.Ordinal)))
                ishod.Interno.Add("Posao " + jobId + " – CIT 7 (" + System.IO.Path.GetFileName(c7.Fajl) + ") vezan po starim vrednostima i broju voza (" + string.Join(", ", c7.Osnov) + ") za list " + System.IO.Path.GetFileName(c7.Veza.Fajl) + ".");
            var j = jobId.Value;
            c7.PrimenjenNaPosao = j;
            if (c7.CekajuciIzMaila != null) { ishod.Cit7Primenjen++; ishod.Interno.Add("Posao " + j + " – čekajući CIT 7 " + System.IO.Path.GetFileName(c7.Fajl) + " iz " + c7.CekajuciIzMaila + " primenjen (list je stigao u ovom mailu: " + string.Join(", ", c7.Osnov) + ")."); }
            if (dokId.HasValue) Izvrsi("UPDATE planiranje.tmpDokument SET JobID = ISNULL(JobID, @j) WHERE ID = @d", "@j", j, "@d", dokId.Value);   // v2.9.2 (3a.7)
            var datum = z.Datum.Length > 0 ? z.Datum : m.Primljeno.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
            var izvor = "CIT 7 (" + System.IO.Path.GetFileName(c7.Fajl) + ", " + datum + ")";
            var stari = Red("SELECT * FROM planiranje.tmpJobs WHERE ID = @id", "@id", j);
            var rucno = Kolona("SELECT Kolona FROM planiranje.tmpJobsPolje WHERE JobID = @id AND TeretnicaID IS NULL AND RucnoIzmenjeno = 1", "@id", j);
            var p = new PodaciPosla();
            var redovi = new List<string>();
            var sr = CultureInfo.GetCultureInfo("sr-Latn-RS");

            // v3.2.2 (odluka 3): CIT 7 je izmena ugovora o prevozu, ne nova verzija tovarnog lista – menja samo ono što izričito navodi
            // (otkačena kola, nova uputna, primalac, Box 25), uz INTERNO; ništa drugo ne briše ni ne menja
            var samoKolone = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var c7Ocr = c7.Ocr ?? m.Provera?.Dokumenti.FirstOrDefault(d => d.Tip == TipDokumenta.Cit7 && d.Fajl == c7.Fajl)?.Izvor == "ocr";
            // v3.3.0 (B4): datum CIT 7 se samo beleži – stariji od lista je INTERNO napomena, nikad razlog za odbijanje (granica 9)
            if (DateTime.TryParseExact(z.Datum ?? "", new[] { "dd.MM.yyyy", "d.M.yyyy", "yyyy-MM-dd" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dC7)
                && DateTime.TryParseExact(c7.Veza?.Lista?.Cim?.R29?.Datum ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dL) && dC7.Date < dL.Date)
                ishod.Interno.Add("Posao " + j + " – CIT 7 " + System.IO.Path.GetFileName(c7.Fajl) + " ima datum " + dC7.ToString("dd.MM.yyyy") + ", stariji od lista (" + dL.ToString("dd.MM.yyyy") + ") – samo napomena.");
            // grupa CIT 7: grupa zapisa tovarnog lista na koji se odnosi (ključ lista, r62), inače jedina grupa posla; 0 = nepoznata
            var zapisiC7 = ZapisiTl(j);
            var grupeC7 = Grupe(zapisiC7.Values);
            var grupaC7 = 0;
            var kljuceviC7 = new List<string>();
            if (c7.Veza?.Lista?.Cim != null) kljuceviC7.Add(Ponavljanja.KljucLista(c7.Veza.Lista.Cim));
            if (R62Kljuc(new Identifikacija { Zemlja = z.Zemlja, Stanica = z.Stanica, Preduzece = z.Preduzece, Broj = z.Broj }) is string r62c7) kljuceviC7.Add(r62c7);
            ZapisTl zapisC7 = null;
            foreach (var kk in kljuceviC7) if (kk != null && zapisiC7.TryGetValue(KolonaTl(kk), out var zc7)) { grupaC7 = zc7.GrupaPosla; zapisC7 = zc7; break; }
            if (grupaC7 == 0 && grupeC7[0].Count > 0 != grupeC7[1].Count > 0) { grupaC7 = grupeC7[0].Count > 0 ? 1 : 2; if (grupeC7[grupaC7 - 1].Count == 1) zapisC7 = grupeC7[grupaC7 - 1][0]; }
            var obeGrupeC7 = grupeC7[0].Count > 0 && grupeC7[1].Count > 0;

            // Box 25: masa robe → neto grupe CIT 7 – samo kada je CIT 7 pouzdano pročitan (nije OCR sa skena), grupa poznata i ima jedan tovarni list
            // (masa lista = masa grupe); spisak kola ima prednost. U suprotnom INTERNO, neto se ne menja (HER-SAD 80: neto ostaje sa spiska)
            foreach (var iz in z.Izmene.Where(x => x.Rubrika == "25"))
            {
                var vr = Regex.Match(iz.Vrednost, @"\d[\d.,\s]*\d(?:\s*(?:kg|t|to)\b)?", RegexOptions.IgnoreCase).Value.Trim();
                var kg = PosaoIzDokumenata.Kg(vr);
                if (kg == null) continue;
                iz.Vrednost = vr;
                var t = PosaoIzDokumenata.Tone(kg.Value);
                var kolN = "Neto" + (grupaC7 == 2 ? 2 : 1);
                var izSpiska = grupaC7 > 0 && Skalar("SELECT Rubrika FROM planiranje.tmpJobsPolje WHERE JobID = @j AND TeretnicaID IS NULL AND Kolona = @k", "@j", j, "@k", kolN) as string == "spisak";
                string zasto = null;
                if (grupaC7 == 0) zasto = "nije poznato na koju se grupu posla odnosi";
                else if (c7Ocr) zasto = "CIT 7 je pročitan OCR-om sa skena (nije pouzdano)";
                else if (izSpiska) zasto = "neto ostaje sa spiska kola (" + (stari[kolN] is decimal sn ? sn.ToString("N3", sr) : "–") + " t)";
                else if (grupeC7[grupaC7 - 1].Count != 1) zasto = "grupa " + grupaC7 + " ima " + grupeC7[grupaC7 - 1].Count + " tovarna lista – masa CIT 7 nije masa grupe";
                if (zasto != null)
                {
                    var tekst = "Box 25: " + iz.Vrednost + " (" + t.ToString("N3", sr) + " t) – " + zasto + "; neto nije menjan";
                    Istorija(j, null, kolN, Tekst(stari[kolN]), Tekst(t), dokId, "CIT7", PodaciPosla.Skrati(izvor + ": " + tekst, 400));
                    ishod.Interno.Add("Posao " + j + " – " + izvor + " (izmena ugovora o prevozu): " + tekst + "; proveriti.");
                    redovi.Add(tekst);
                }
                else { p.Postavi(kolN, t, izvor + ": Box 25: " + iz.Vrednost, "CIT 7 r25", 90); samoKolone.Add(kolN); redovi.Add("Box 25: " + iz.Vrednost); }
            }
            // otkačena kola („wagon 358049566241 detached“)
            foreach (Match mm in Regex.Matches(z.Napomene ?? "", @"(?i)(?:wagon|kola|wagen|vagon)?\s*((?:\d[\s\-]?){12})\s*(?:is\s+|je\s+|wurde\s+)?(detached|otka[čc]en\w*|abgeh[äa]ngt|ausgesetzt|isklju[čc]en\w*|uncoupled)"))
            {
                var broj = BrojKolaUic.Cifre(mm.Groups[1].Value);
                if (broj.Length != 12) continue;
                if (!BrojKolaUic.KontrolnaIspravna(broj))
                {
                    Istorija(j, null, "Otkacena", null, null, dokId, "CIT7", PodaciPosla.Skrati(izvor + ": broj kola „" + broj + "“ nema ispravnu kontrolnu cifru – ništa se ne otkačuje", 400));
                    redovi.Add("kola " + broj + " „detached“ – broj nije ispravan, ništa se ne otkačuje");
                    continue;
                }
                var st = Skalar("SELECT TOP 1 s.ID FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = @j AND s.BrojKola = @b ORDER BY s.ID DESC", "@j", j, "@b", BrojKolaUic.ZaTeretnicu(broj));
                // CIT 7 sa skena (OCR): broj kola može biti pogrešno pročitan (HER-SAD 80: „624-1“ pročitano kao „824-1“, kola sa spiska) –
                // Otkacena se ne postavlja, samo napomena za proveru
                var ocrCit7 = m.Provera?.Dokumenti.FirstOrDefault(d => d.Tip == TipDokumenta.Cit7 && d.Fajl == c7.Fajl)?.Izvor == "ocr";
                if (st != null && ocrCit7)
                {
                    Istorija(j, null, "Otkacena", null, null, dokId, "CIT7", PodaciPosla.Skrati(izvor + ": kola " + BrojKolaUic.ZaTeretnicu(broj) + " „detached“ (pročitano OCR-om sa skena) – Otkacena nije postavljena, proveriti", 400));
                    redovi.Add("kola " + BrojKolaUic.ZaTeretnicu(broj) + " „detached“ (sken, OCR) – proveriti, nije otkačeno");
                }
                else if (st != null)
                {
                    Izvrsi("UPDATE planiranje.tmpTeretnicaStavke SET Otkacena = 1 WHERE ID = @s", "@s", Convert.ToInt32(st));
                    Istorija(j, null, "Otkacena", "0", "1", dokId, "CIT7", PodaciPosla.Skrati(izvor + ": kola " + BrojKolaUic.ZaTeretnicu(broj) + " otkačena", 400));
                    redovi.Add("kola " + BrojKolaUic.ZaTeretnicu(broj) + " otkačena");
                    ishod.Interno.Add("Posao " + j + " – " + izvor + " (izmena ugovora o prevozu): kola " + BrojKolaUic.ZaTeretnicu(broj) + " otkačena – upisano; proveriti.");
                }
                else
                {
                    Istorija(j, null, "Otkacena", null, null, dokId, "CIT7", PodaciPosla.Skrati(izvor + ": kola " + BrojKolaUic.ZaTeretnicu(broj) + " nisu na spisku posla – ništa se ne otkačuje", 400));
                    redovi.Add("kola " + BrojKolaUic.ZaTeretnicu(broj) + " „detached“ – nisu na spisku, ništa se ne otkačuje");
                }
            }
            // Box 10 / 12 → uputna; Box 4 → primalac (PredajePartneru kada je KP poslednji – voz se završava u Srbiji)
            var upIzmena = z.Izmene.Where(x => x.Rubrika == "10" || x.Rubrika == "12").Select(x => x.Vrednost).Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
            bool kraj = stari["UputnaID"] is int u0 && pk.DrzavaStanice(u0) == "SRB";
            if (upIzmena.Count > 0)
            {
                var tekst = string.Join("\n", upIzmena);
                var sifra = Regex.Match(tekst, @"\d{2}\s?\d{5}-?\d").Value;
                var st = pk.Stanica(tekst, sifra.Length > 0 ? sifra : null);
                // v3.2.2 (odluka 3): samo uputna (Stanica3 se ne izvodi – model grupa); kada posao ima obe grupe, uputna posla pripada grupi 2
                if (obeGrupeC7 && grupaC7 != 2)
                    ishod.Interno.Add("Posao " + j + " – " + izvor + " (izmena ugovora o prevozu): nova uputna „" + Regex.Replace(tekst, @"\s+", " ") + "“ za list grupe " + (grupaC7 == 0 ? "?" : grupaC7.ToString())
                                      + " – uputna posla pripada grupi 2, nije menjana; proveriti.");
                else if (st.Id.HasValue)
                {
                    p.Postavi("UputnaID", st, "CIT 7 r10/r12", c7.Fajl);
                    samoKolone.Add("UputnaID");
                    kraj = pk.DrzavaStanice(st.Id.Value) == "SRB";
                    // v3.2.4 (B3): nova uputna dolaska (grupa 1) menja i Stanicu2 te grupe (po modelu je uputna = Stanica2; utovarno/istovarno mesto
                    // „u.m.“ ima prednost); Stanica3 se i dalje ne izvodi
                    var dolazak = grupaC7 == 1 && (zapisC7 == null ? stari["VrstaPosla"] as string != "TRANZIT" : zapisC7.VrstaLista == "DOLAZAK");
                    if (dolazak && kraj)
                    {
                        // v3.3.14.1 (B2): „X (u.m. Y)“ u Box 10 – Stanica2 = nova uputna X, Y ide u utovarno mesto pravca 1 (samo kada je prazno)
                        var s2 = st;
                        if (ImaKolonu("tmpJobs", "UtovarnoMesto1ID") && !(stari["UtovarnoMesto1ID"] is int) && string.IsNullOrWhiteSpace(stari["UtovarnoMesto1Tekst"] as string)
                            && PosaoIzDokumenata.UtovarnoMestoPravca(pk, new List<int?> { st.Id }, ("CIT 7 r10", tekst)) is PosaoIzDokumenata.UtovarnoMestoNalaz umC7)
                        {
                            // v3.4.0 (A14, R-L541): samo „u.m. Y“ u Box 10 – Y je stanica pravca (Stanica2), utovarno mesto se ne upisuje
                            if (umC7.BezStanice) { if (umC7.Mesto?.Id != null) s2 = umC7.Mesto; }
                            else if (umC7.Mesto != null) { p.Postavi("UtovarnoMesto1ID", umC7.Mesto, "CIT 7 " + umC7.Rubrika, c7.Fajl); samoKolone.Add("UtovarnoMesto1ID"); }
                            else { p.Postavi("UtovarnoMesto1Tekst", umC7.Y, umC7.Izvorni, "CIT 7 " + umC7.Rubrika, 70, "", c7.Fajl); samoKolone.Add("UtovarnoMesto1Tekst"); }
                        }
                        if (s2.Id.HasValue && !(stari["Stanica2ID"] is int s2s && s2s == s2.Id.Value))
                        {
                            p.Postavi("Stanica2ID", s2, "CIT 7 r10/r12 (dolazak: nova uputna = Stanica2)", c7.Fajl);
                            samoKolone.Add("Stanica2ID");
                            promenjenaStanica2 = j;
                        }
                    }
                }
                redovi.Add("Box 10/12: " + Regex.Replace(tekst, @"\s+", " "));
            }
            // v3.3.0 (B5): Box 13 / 50 – prevozni put → Napomena (i istorija)
            foreach (var iz in z.Izmene.Where(x => (x.Rubrika == "13" || x.Rubrika == "50") && !string.IsNullOrWhiteSpace(x.Vrednost)))
            {
                var put = Regex.Replace(iz.Vrednost, @"\s+", " ").Trim();
                redovi.Add("Box " + iz.Rubrika + " (prevozni put): " + (put.Length > 160 ? put.Substring(0, 157) + "…" : put));
            }
            PrevozniciIGranicaCit7(j, z, stari, p, samoKolone, redovi, grupaC7, obeGrupeC7, c7Ocr, izvor, c7.Fajl, ishod);
            var prim = z.Izmene.Where(x => x.Rubrika == "4").Select(x => x.Vrednost).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));
            // v3.1 (3.0.6 tačka 4.14, UID 031): samo naziv i adresa primaoca – bez natpisa obrasca CIT 7 i OCR šuma
            prim = NazivIAdresa(prim);
            if (prim != null)
            {
                if (kraj) { p.Postavi("PredajePartneruID", pk.Partner(prim.Split('\n', ',')[0], null, null, "primalac"), "CIT 7 r4 (primalac)", c7.Fajl); samoKolone.Add("PredajePartneruID"); }
                // v3.3.0 (B5, H3): Box 4 → primalac grupe CIT 7 (PrimalacID1/2) – znak para „primalac dolaska = pošiljalac odlaska“
                var gP = grupaC7 == 2 ? 2 : 1;
                if (ImaKolonu("tmpJobs", "PrimalacID" + gP) && pk.Partner(prim.Split('\n', ',')[0], null, null, "primalac") is Pogodak pgP && pgP.Id.HasValue)
                { p.Postavi("PrimalacID" + gP, pgP, "CIT 7 r4 (primalac)", c7.Fajl); samoKolone.Add("PrimalacID" + gP); }
                redovi.Add("Box 4: " + Regex.Replace(prim, @"\s+", " "));
            }
            // v3.2 (provera 24.11., tačka 13): jedan kratak red po izmeni CIT 7 („CIT 7: kola … otkačena“); ceo tekst je u istoriji
            var napomena = NapomenaRedovi(stari["Napomena"] as string, redovi.Select(x => "CIT 7: " + x));
            var promene = Uporedi(stari, p.V, p.V.Keys.ToList());
            // v3.2.2 (odluka 3): CIT 7 = izmena ugovora o prevozu – samo izričito navedene kolone, svaka izmena u INTERNO, ništa se ne briše
            izvorUpisa = new IzvorUpisa { Dokument = izvor, SamoKolone = samoKolone };
            try { if (promene.Count > 0) PrimeniPromene(j, stari, p, promene, rucno, dokId, "CIT7", napomena); }
            finally { izvorUpisa = null; }
            if (promene.Count == 0 && napomena != null) Izvrsi("UPDATE planiranje.tmpJobs SET Napomena = @n WHERE ID = @j", "@n", napomena, "@j", j);
            if (redovi.Count > 0 || promene.Count > 0) ishod.IzmenjenihPoslova++;
            // v3.8.2 (B16, 4835: posle CIT 7 stanice posla nove, a teretnica i stavke stare): aktivne teretnice posla uzimaju stanice posla
            foreach (var tC7 in Kolona("SELECT CAST(ID AS varchar(12)) FROM planiranje.tmpTeretnica WHERE JobID = @j" + (ImaZamenjena() ? " AND ISNULL(Zamenjena, 0) = 0" : ""), "@j", j).Select(int.Parse).ToList()) StaniceTeretnice(j, tC7);
            // v3.8.2 (B16, 7951): izmena koju agent nije primenio nikad nije tiho „bez izmena“
            if (NeprimenjenoCit7(z) is string neprim)
                ishod.Interno.Add("Posao " + j + " – " + izvor + ": izmene koje agent nije primenio: " + neprim + "; uneti ručno.");
            ishod.Napomene.Add("CIT 7 → posao " + j + (redovi.Count > 0 ? ": " + string.Join("; ", redovi) : " (bez izmena)"));
            return promenjenaStanica2 != null && promene.Contains("Stanica2ID") ? promenjenaStanica2 : null;
        }

        /// <summary>v3.8.2 (B16): rubrike CIT 7 koje agent ne primenjuje (ili CIT 7 bez ijedne prepoznate izmene) – tekst za INTERNO, inače null.</summary>
        internal static string NeprimenjenoCit7(Cit7Zahtev z)
        {
            string Kratko(string t) { t = Regex.Replace(t ?? "", @"\s+", " ").Trim(); return t.Length > 160 ? t.Substring(0, 157) + "…" : t; }
            var poznate = new HashSet<string> { "4", "10", "12", "13", "25", "50", "57" };
            var ost = z.Izmene.Where(x => !poznate.Contains(x.Rubrika)).Select(x => "Box " + x.Rubrika + ": " + Kratko(x.Vrednost)).ToList();
            if (z.Izmene.Count == 0 && Kratko(z.Napomene).Length > 0 && !Regex.IsMatch(z.Napomene, @"(?i)detached|otka[čc]en|abgeh[äa]ngt|ausgesetzt|isklju[čc]en|uncoupled")) ost.Add("napomena: " + Kratko(z.Napomene));
            return ost.Count > 0 ? string.Join("; ", ost) : null;
        }

        /// <summary>
        /// v3.8.2 (B16): prevoznici i granica iz CIT 7. Lanac r57 / r13 → dolazak: PreuzimaOdID (pre KP), odlazak: PredajeOperateruID (posle KP), tranzit oba.
        /// Prelaz iz r13 / r50 → Stanica1 dolaska, Stanica3 odlaska. r13 i r57 koji daju različitog prevoznika, nepoznata grupa ili nesiguran partner → samo INTERNO.
        /// </summary>
        private void PrevozniciIGranicaCit7(int j, Cit7Zahtev z, IDictionary<string, object> stari, PodaciPosla p, HashSet<string> samoKolone, List<string> redovi,
                                            int grupa, bool obeGrupe, bool ocr, string izvor, string fajl, IshodUpisa ishod)
        {
            string Rub(string r) => string.Join("\n", z.Izmene.Where(x => x.Rubrika == r && !string.IsNullOrWhiteSpace(x.Vrednost)).Select(x => x.Vrednost));
            string r13 = Rub("13"), r50 = Rub("50"), r57 = Rub("57");
            if (r13.Length + r50.Length + r57.Length == 0) return;
            void Interno(string t) => ishod.Interno.Add("Posao " + j + " – " + izvor + " (izmena ugovora o prevozu): " + t + "; proveriti.");
            var tranzit = !obeGrupe && stari["VrstaPosla"] as string == "TRANZIT";
            var l57 = Cit7Prevoznici.Lanac(r57); var l13 = Cit7Prevoznici.Lanac(r13);
            if (l57.Count > 0) redovi.Add("Box 57 (prevoznici): " + string.Join(", ", l57));
            if (grupa == 0 && !tranzit)
            {
                Interno("prevoznici/granica (" + Regex.Replace(string.Join("; ", new[] { r13, r50, r57 }.Where(x => x.Length > 0)), @"\s+", " ") + ") nisu upisani – nije poznato na koju se grupu posla odnosi");
                return;
            }
            void Prevoznik(bool posle)
            {
                var a = Cit7Prevoznici.SusedKp(l57, posle); var b = Cit7Prevoznici.SusedKp(l13, posle);
                var x = a ?? b;
                if (x == null || x.Uic == "3212") return;
                var kol = posle ? "PredajeOperateruID" : "PreuzimaOdID";
                var opis = posle ? "prevoznik kome KP predaje voz" : "prevoznik od koga KP preuzima voz";
                if (a != null && b != null && a.Uic != b.Uic) { Interno(opis + " nije isti u Box 57 (" + a + ") i Box 13 (" + b + ") – nije menjan"); return; }
                if (tranzit && !l57.Concat(l13).Any(y => y.Uic == "3212")) { Interno(opis + ": KP (3212) nije u novom lancu prevoznika (" + string.Join(", ", l57.Count > 0 ? l57 : l13) + ") – nije menjan"); return; }
                var pg = pk.Partner(x.Naziv, x.Uic, null, "prevoznik");
                if (pg?.Id == null || pg.Pouzdanost < (ocr ? 90 : 80)) { Interno("novi " + opis + " „" + x + "“ nije sigurno nađen u Partnerji – nije upisan"); return; }
                p.Postavi(kol, pg, "CIT 7 " + (a != null ? "r57" : "r13") + ": " + x, fajl); samoKolone.Add(kol);
                redovi.Add(opis + ": " + x);
            }
            if (tranzit) { Prevoznik(false); Prevoznik(true); }
            else Prevoznik(grupa == 2);
            // prelaz: samo iz izričito navedenog mesta u r13 / r50 (bez izvođenja iz zemlje)
            var put = new[] { r50, r13 }.Where(x => x.Length > 0).Select(x => Cit7Prevoznici.NovaVrednost(x) ?? "").Where(x => x.Length > 0).ToArray();
            if (put.Length == 0) return;
            var granice = put.SelectMany(t => PosaoIzDokumenata.GraniceRedomPuta(pk, t)).Where(g => g?.Id != null).GroupBy(g => g.Id.Value).Select(g => g.First()).ToList();
            if (granice.Count == 0) return;
            if (tranzit || granice.Count > 1) { Interno("prevozni put navodi prelaz " + string.Join(", ", granice.Select(g => pk.NazivStanice(g.Id.Value))) + (tranzit ? " (tranzit – ulaz ili izlaz nije jednoznačan)" : " (više prelaza)") + " – granica nije menjana"); return; }
            var kolG = grupa == 2 ? "Stanica3ID" : "Stanica1ID";
            p.Postavi(kolG, granice[0], "CIT 7 r13/r50 (prelaz)", fajl); samoKolone.Add(kolG);
        }

        // ------------------------------------------------------------------------------------------- ponovljeni mail (5.7)

        /// <summary>
        /// v2.9.1 (5.7): ponovljeni mail (isti prilozi, odgovor se ne šalje): prilozi se beleže u tmpDokument (novi red ili BrojPrijema + 1 i
        /// PoslednjePrimljeno), a tekst maila ide u Napomenu posla sa kojim su ti prilozi povezani (tačno jednom).
        /// </summary>
        private void UpisiPonovljeni(MailZaUpis m, IshodUpisa ishod)
        {
            var fajlovi = new List<Prilog>();
            foreach (var (ime, b) in m.Prilozi) fajlovi.AddRange(Raspakivanje.Raspakuj(ime, b, new List<string>()));
            foreach (var f in fajlovi) if (f.Sadrzaj != null && !priloziMaila.ContainsKey(f.Hes)) priloziMaila[f.Hes] = f;   // v3.2.3 (B)
            var ids = new List<int>();
            foreach (var f in fajlovi.GroupBy(x => x.Hes).Select(g => g.First()))
            {
                if (Raspakivanje.Ukras(f) != null || Raspakivanje.SopstveniPrimer(f) != null) continue;
                ids.Add(UpisiDokument(m, f, new List<Model.Dokument>()));
                ishod.Dokumenata++;
            }
            if (ids.Count == 0) return;
            var poslovi = PosloviBezPotpisa("ID IN (" + string.Join(", ", ids) + ")");   // v3.8.5 (B8): slika iz potpisa ne vezuje mail za posao
            foreach (var j in poslovi)
            {
                // v3.2 (provera 24.11., tačka 13): tekst maila u istoriju (Mail), u Napomenu samo kratak red
                var z = PodaciPosla.Skrati(ZaglavljeNapomene(m), 400);
                if (Skalar("SELECT TOP 1 ID FROM planiranje.tmpJobsIstorija WHERE JobID = @j AND Kolona = 'Mail' AND Napomena = @z", "@j", j, "@z", z) != null) continue;
                MailUIstoriju(j, m, ids[0], "PONOVLJEN_MAIL");
                var stara = Skalar("SELECT Napomena FROM planiranje.tmpJobs WHERE ID = @j", "@j", j) as string;
                var nap = NapomenaRedovi(stara, new[] { "ponovljen mail " + m.Primljeno.ToString("dd.MM. HH:mm", CultureInfo.InvariantCulture) + " (isti prilozi)" });
                if (nap != null) Izvrsi("UPDATE planiranje.tmpJobs SET Napomena = @n, Izmenio = @izm, Izmenjeno = SYSDATETIME() WHERE ID = @j", "@n", nap, "@izm", Korisnik, "@j", j);
                ishod.IstihPoslova++;
            }
            ishod.Napomene.Add("ponovljen mail – prijem zabeležen (" + ids.Count + " priloga" + (poslovi.Count > 0 ? ", posao " + string.Join(", ", poslovi) : "") + ")");
        }

        // ------------------------------------------------------------------------------------------- teretnica → posao (po grupama)

        private static readonly string[] KoloneGrupe = { "NHM", "Bruto", "BrojKola", "Duzina", "Neto", "Tara", "OMBroj", "SerijaKola" };

        /// <summary>v3.2.2 (odluka 1): polja koja model grupa (17.2) za vrstu lista propisuje kao prazna – dolazak: Stanica3, odlazak: Stanica1, tranzit/domaći: polja grupe 2.</summary>
        internal static string[] PraznaPoModelu(string vrsta)
        {
            switch ((vrsta ?? "").ToUpperInvariant())
            {
                case "DOLAZAK": return new[] { "Stanica3ID" };
                case "ODLAZAK": return new[] { "Stanica1ID" };
                case "TRANZIT": case "DOMACI": return KoloneGrupe.Concat(new[] { "RIDBroj" }).Select(k => k + "2").ToArray();
                default: return new string[0];
            }
        }

        /// <summary>v3.0 (0a.2): poreklo povratka praznih – „povratak praznih po oznaci voza SBGT26_SRB04, kola se ne poklapaju“.</summary>
        internal static string OpisPovratka(string oznakaVoza, IEnumerable<string> kolaPunih, IEnumerable<string> kolaPraznih)
        {
            var pune = new HashSet<string>((kolaPunih ?? Enumerable.Empty<string>()).Select(BrojKolaUic.Cifre).Where(x => x.Length > 0));
            var prazna = (kolaPraznih ?? Enumerable.Empty<string>()).Select(BrojKolaUic.Cifre).Where(x => x.Length > 0).Distinct().ToList();
            var istih = prazna.Count(pune.Contains);
            var oznaka = string.IsNullOrWhiteSpace(oznakaVoza) ? "" : " po oznaci voza " + oznakaVoza.Trim();
            return "povratak praznih" + oznaka + (pune.Count == 0 ? "" : istih == 0 ? ", kola se ne poklapaju" : ", " + istih + " od " + prazna.Count + " kola ista");
        }

        /// <summary>v3.0 (0a.1): tekst INTERNO napomene – „spisak (28 kola) ≠ tovarni list (30 kola) – proveriti“.</summary>
        internal static string SpisakNijeTovarniList(int kolaSpiska, int kolaTl, int tudjih) =>
            "spisak (" + kolaSpiska + " kola) ≠ tovarni list (" + kolaTl + " kola)" + (tudjih > 0 ? ", " + tudjih + " kola nisu u tovarnom listu" : "") + " – proveriti";

        /// <summary>v3.0 (0a.1): da li spisak sme da menja broj kola i mase posla (ne sme: manje kola od tovarnog lista ili kola kojih nema u listu).</summary>
        internal static bool SpisakMenjaPosao(IEnumerable<string> kolaSpiska, IEnumerable<string> kolaTl, int brojKolaTl)
        {
            var tl = new HashSet<string>((kolaTl ?? Enumerable.Empty<string>()).Select(BrojKolaUic.Cifre).Where(x => x.Length > 0));
            var sp = (kolaSpiska ?? Enumerable.Empty<string>()).Select(BrojKolaUic.Cifre).ToList();
            var broj = Math.Max(brojKolaTl, tl.Count);
            if (broj == 0) return true;
            if (sp.Count < broj) return false;                       // manje kola od tovarnog lista (LDC8: 28 od 30)
            if (tl.Count == 0 || sp.All(tl.Contains)) return true;    // isti skup kola
            // spisak ima VIŠE kola od pročitanih tovarnih listova i sadrži sva njihova kola – neki list nije pročitan (ID 1654: 5 IBC kola,
            // pročitana 4 lista) – spisak ima prednost; inače (druga kola) ne menja posao
            // v3.3.6 (L4, UID 2279: CUV jednih kola 338407643380 + K200 voza 293 sa 27 kola → BrojKola2 1 → 27): kola listova moraju biti bar
            // polovina spiska – spisak drugog voza koji slučajno sadrži kola lista nije spisak tog lista
            // v3.4.0 (A7, UID 3603 Euro Gas / posao 5813, R-L492): r18 navodi samo prva kola listova (5 od 24), a broj kola grupe je zbir listova (r21,
            // #152) – spisak sa TAČNO tim brojem kola koji sadrži sva kola navedena u listovima je spisak tih listova (ranije: samo spisak sa VIŠE kola)
            return sp.Count >= broj && tl.All(sp.Contains) && broj * 2 >= sp.Count;
        }

        /// <summary>
        /// Posle povezivanja: posao iz stavki teretnice, razlog SPISAK_KOLA. v2.9.1: teretnica pripada grupi posla čija su kola na njoj
        /// (grupa 1 = natovarena, 2 = prazna / druga roba); vrednosti spiska menjaju samo tu grupu (prazan vagon iz posebnog CUV-a ostaje u
        /// grupi 2). Razlika neto r25 ↔ spisak &gt; 1 % → napomena u poreklu i istoriji. Granični prelaz sa spiska (r69 „Prelazni put“, CER
        /// „Érkezési állomás“) kada posao nema pouzdan prelaz.
        /// </summary>
        /// <summary>v3.0.2 (5.1): UID-ovi ranijih mailova čiji je tovarni list (po dosijeu) isti kao list ovog maila – njihov spisak se zamenjuje.</summary>
        private readonly HashSet<long> istiListIzUid = new HashSet<long>();

        /// <summary>
        /// v3.0.2 (5.1): raniji spisak istog posla je ista pošiljka (zamenjuje se, ne sabira) kada je njegov mail po dosijeu isti tovarni list
        /// (nova, skenirana ili overena verzija – Coal 17, UID 260 → UID 140) ili kada je isti fajl ponovo poslat (ispravljen spisak u odgovoru –
        /// Zmajevo, „CIT 23 Zmajevo-CR.xlsx“ UID 175 → 176).
        /// </summary>
        private string IstaPosiljkaSpiska(int tid, int drugaTid)
        {
            (long? uid, string ime) Dok(int t)
            {
                using (var cmd = Komanda("SELECT TOP 1 d.UID, ISNULL(d.ImeFajla, '') FROM planiranje.tmpTeretnica t JOIN planiranje.tmpDokument d ON d.ID = t.DokumentID WHERE t.ID = @t", "@t", t))
                using (var r = cmd.ExecuteReader())
                    return r.Read() ? (r.IsDBNull(0) ? (long?)null : Convert.ToInt64(r.GetValue(0)), r.GetString(1)) : ((long?)null, "");
            }
            var (uid, ime) = Dok(drugaTid);
            if (uid.HasValue && istiListIzUid.Contains(uid.Value)) return "isti tovarni list kao UID " + uid.Value + " (dosije)";
            var (uidMoj, imeMoj) = Dok(tid);
            if (ime.Length > 0 && string.Equals(ime, imeMoj, StringComparison.OrdinalIgnoreCase) && uid != uidMoj) return "isti fajl „" + ime + "“ ponovo poslat";
            return null;
        }

        private bool? imaZamenjena;
        private bool ImaZamenjena() => (imaZamenjena ?? (imaZamenjena = Skalar("SELECT COL_LENGTH('planiranje.tmpTeretnica', 'Zamenjena')") is object o && !(o is DBNull))).Value;

        /// <summary>v3.0.3 (2.2): raniji spisak iste pošiljke – Zamenjena = 1, ZamenjenaTeretnicaID = novi spisak, istorija SPISAK_KOLA.</summary>
        private void OznaciZamenjenu(int stara, int nova, string razlog, IshodUpisa ishod)
        {
            if (!ImaZamenjena()) return;
            // v3.3.14 (A6, posao 4788 – teretnice 3375 → 4917 → 4766 → 3375 u krugu, 0 aktivnih stavki od 82): teretnica se nikad ne zamenjuje teretnicom
            // koja i sama nije aktivna (zamenjena) – inače grupa ostaje bez aktivne teretnice; INTERNO
            if (stara == nova || Skalar("SELECT ISNULL(Zamenjena, 0) FROM planiranje.tmpTeretnica WHERE ID = @n", "@n", nova) is bool novaZam && novaZam)
            {
                ishod?.Interno.Add("teretnica " + stara + " nije zamenjena teretnicom " + nova + " – " + (stara == nova ? "ista teretnica" : "teretnica " + nova + " je i sama zamenjena (nije aktivna)") + "; " + razlog + " – proveriti.");
                return;
            }
            Izvrsi("UPDATE planiranje.tmpTeretnica SET Zamenjena = 1, ZamenjenaTeretnicaID = @n, Izmenjeno = SYSDATETIME() WHERE ID = @s AND Zamenjena = 0", "@n", nova, "@s", stara);
            var job = Skalar("SELECT JobID FROM planiranje.tmpTeretnica WHERE ID = @s", "@s", stara) as int?;
            Istorija(job, stara, "Zamenjena", "0", "1", null, "SPISAK_KOLA", PodaciPosla.Skrati("teretnica " + stara + " zamenjena teretnicom " + nova + " – " + razlog, 400));
        }

        /// <summary>
        /// v3.2 (provera 24.11., Coal 20): zapisi grupe koji imaju bar jednu masu – list bez masa (nepouzdana r25 → NULL, odluka 17.0b.7) ne obara
        /// proveru „r25 usklađen“ ostalih listova grupe (Coal 20: r25 1 706,479 / 719,06 / 2 425,539 iz lista UID 260).
        /// </summary>
        internal static List<ZapisTl> SaMasama(List<ZapisTl> g)
        {
            bool Ima(ZapisTl z) => z.Neto > 0 || z.Tara > 0 || z.Bruto > 0;
            return g.Any(Ima) ? g.Where(Ima).ToList() : g;
        }

        /// <summary>v3.3.5 (B2, odluka 2.12.): CIT 23 (spisak) je merodavan za mase – pravilo „razlika do 1 % → ostaje r25“ (3.2.5 C) se više ne primenjuje.</summary>
        internal static readonly bool? CitMerodavan = true;

        /// <summary>v3.2.5 (C, odluka 27.11.): neto sa spiska i r25 se razlikuju, ali manje od 1 % (zaokruženje: 1 021,5 / 1 021,627 t) – ostaje r25.</summary>
        /// <summary>
        /// v3.2.7 (E1): dužina grupe sa spiska prema već upisanoj (prvi dokument). null = nema razlike ili nema obe vrednosti; inače (opis, zadrži upisanu):
        /// razlika ispod 1 % → zadrži upisanu, veća → spisak + INTERNO.
        /// </summary>
        internal static (string tekst, bool zadrzi)? DuzinaSaSpiska(IDictionary<string, object> stari, IDictionary<string, object> novi, int grupa)
        {
            var k = "Duzina" + grupa;
            if (stari == null || !stari.TryGetValue(k, out var s) || s == null || s is DBNull || !novi.TryGetValue(k, out var n) || n == null || n is DBNull) return null;
            var ds = Convert.ToDecimal(s, CultureInfo.InvariantCulture); var dn = Convert.ToDecimal(n, CultureInfo.InvariantCulture);
            if (ds <= 0 || dn <= 0 || ds == dn) return null;
            var sr = CultureInfo.GetCultureInfo("sr-Latn-RS");
            return Math.Abs(ds - dn) < 0.01m * ds
                ? ("dužina sa spiska " + dn.ToString("N1", sr) + " m, upisano " + ds.ToString("N1", sr) + " m (razlika manja od 1 %) – ostaje upisana", true)
                : ("dužina sa spiska " + dn.ToString("N1", sr) + " m, upisano " + ds.ToString("N1", sr) + " m (razlika veća od 1 %) – upisan spisak; proveriti", false);
        }

        /// <summary>v3.3.8 (E5 / AU7): spisak sa sve tri mase usklađen sam sa sobom (bruto = neto + tara ± 0,5 %).</summary>
        internal static bool SpisakUskladjen(object neto, object tara, object bruto)
        {
            if (!(neto is decimal n && tara is decimal t && bruto is decimal b) || n <= 0 || t <= 0 || b <= 0) return false;
            return Math.Abs(b - (n + t)) <= 0.005m * b;
        }

        /// <summary>v3.3.8 (E5 / AU7): r25 drugog reda veličine od spiska (van 1 %–300 %) – tekst za INTERNO (upisuje se spisak); null kada je u redu.</summary>
        internal static string RedVelicineR25(double spisakKg, double r25Kg)
        {
            if (!(spisakKg > 0 && r25Kg > 0) || (spisakKg >= 0.01 * r25Kg && spisakKg <= 3 * r25Kg) && (r25Kg >= 0.01 * spisakKg && r25Kg <= 3 * spisakKg)) return null;
            var sr = CultureInfo.GetCultureInfo("sr-Latn-RS");
            return "r25 tovarnog lista " + (r25Kg / 1000).ToString("N3", sr) + " t i spisak kola (CIT 23) " + (spisakKg / 1000).ToString("N3", sr)
                   + " t se razlikuju za red veličine – upisan spisak (CIT 23, usklađen: bruto = neto + tara); proveriti r25 (jedinica t / kg, OCR).";
        }

        /// <summary>v3.3.7 (K-MASA, pravilo 1.1.2 – 8.12.): spisak (CIT 23) i r25 se razlikuju za više od 0,5 % → INTERNO sa obe vrednosti (upisuje se CIT 23).</summary>
        internal static bool RazlikaMaseInterno(double spisakKg, double r25Kg) => r25Kg > 0 && spisakKg > 0 && Math.Abs(spisakKg - r25Kg) > 0.005 * r25Kg;

        internal static bool OstajeR25(double spisakKg, double r25Kg) => r25Kg > 0 && spisakKg > 0 && Math.Abs(spisakKg - r25Kg) > 0.5 && Math.Abs(spisakKg - r25Kg) <= 0.01 * r25Kg;

        /// <summary>v3.2.5 (D, 1734): INTERNO kada spisak ima neto uz prazna kola po tovarnom listu.</summary>
        internal static string PraznaSaNetomNaSpisku(double netoKg) =>
            "spisak ima neto " + (netoKg / 1000).ToString("N3", CultureInfo.GetCultureInfo("sr-Latn-RS")) + " t, a kola su po tovarnom listu prazna (CUV/NHM 9922) – neto 0, bruto = tara; neto sa spiska nije upisan (ostatak u neočišćenim kolima?), proveriti";

        /// <summary>v3.2.5 (E2): prazna kola – tara spiska i masa iz r25 (tara) se slažu (razlika do 1 %).</summary>
        internal static bool TaraPraznihSeSlaze(double taraSpiskaKg, double r25Kg) => r25Kg > 0 && Math.Abs(taraSpiskaKg - r25Kg) <= 0.01 * r25Kg;

        /// <summary>v3.2.5 (D, 1734): sve tri mase poznate, a bruto ≠ neto + tara (više od 0,5 %) – opis neslaganja; null kada se slažu ili nisu sve poznate.</summary>
        internal static string MaseSeNeSlazu(decimal? ne, decimal? ta, decimal? br)
        {
            if (!(ne.HasValue && ta.HasValue && br.HasValue && br.Value > 0) || Math.Abs(br.Value - (ne.Value + ta.Value)) <= 0.005m * br.Value) return null;
            var sr = CultureInfo.GetCultureInfo("sr-Latn-RS");
            return "mase se ne slažu – bruto " + br.Value.ToString("N3", sr) + " t ≠ neto " + ne.Value.ToString("N3", sr) + " + tara " + ta.Value.ToString("N3", sr)
                   + " t (razlika " + (br.Value - ne.Value - ta.Value).ToString("N3", sr) + " t); proveriti.";
        }

        /// <summary>v3.3.11 (D3): natovarena kola sa netom 0 uz druga natovarena kola sa netom > 0 – neto nije poznat (null). Vraća broj takvih kola.</summary>
        internal static int NetoNulaNijePoznat(List<KolaNaSpisku> kola, bool nulaUpisana)
        {
            if (nulaUpisana || kola == null) return 0;
            var pune = kola.Where(k => !k.Prazna).ToList();
            if (!pune.Any(k => k.NetoKg > 0)) return 0;
            var bez = pune.Where(k => k.NetoKg == 0).ToList();
            foreach (var k in bez) k.NetoKg = null;
            return bez.Count;
        }

        /// <summary>v3.3.11 (B3): poruka spiska koja protivreči upisu masa iz r25 („neto i bruto nisu upisani (NULL)“, „upisan „Ukupno““).</summary>
        internal static bool ProtivrecnaPorukaMasa(string x) => x != null && (x.Contains("nisu upisani (NULL)") || x.Contains("– upisan „Ukupno“"));

        /// <summary>v3.3.11 (B3, UID 3285 / 3472): pre poruke „upisane mase iz r25“ uklanjaju se poruke spiska istog posla koje kažu drugo (jedna poruka – šta je upisano i zašto).</summary>
        internal static void UkloniProtivrecnePoruke(PodaciPosla p, IshodUpisa ishod, int jobId)
        {
            p.Napomene.RemoveAll(ProtivrecnaPorukaMasa);
            ishod.Interno.RemoveAll(x => x.StartsWith("Posao " + jobId + " – ", StringComparison.Ordinal) && ProtivrecnaPorukaMasa(x));
        }

        /// <summary>v3.2.5 (D, 1735/1736): INTERNO za nepotpun spisak opisuje šta je stvarno upisano – sa spiska, iz tovarnog lista, nije poznato.</summary>
        internal static string PorukaNepotpunogSpiska(string opis, IEnumerable<string> saSpiska, IEnumerable<string> izTl, IEnumerable<string> nema)
        {
            string L(IEnumerable<string> x) => string.Join(", ", x.Select(y => y.ToLowerInvariant()));
            var a = L(saSpiska); var b = L(izTl); var c = L(nema);
            return "Spisak kola nije potpun (" + opis + "), a mase iz r25 nisu pouzdano pročitane ili nisu usklađene – sa spiska upisano: " + (a.Length > 0 ? a : "ništa")
                   + (b.Length > 0 ? "; iz tovarnog lista ostaje: " + b : "") + (c.Length > 0 ? "; nije poznato: " + c : "") + "; proveriti ručno";
        }

        /// <summary>
        /// v3.3.0 (E): null kada se spiskovi teretnica <paramref name="a"/> i <paramref name="b"/> smeju sabrati (isti voz / r62 / mail), inače razlog.
        /// Broj voza: ključ spiska („voz:268“), referenca teretnice i ime fajla („ex 268“, „ex271“).
        /// </summary>
        private string IstiVozSpiskova(int a, int b)
        {
            (HashSet<string> vozovi, string r62, string uid, string fajl) Podaci(int t)
            {
                var r = Red("SELECT t.KljucSpiska, t.Referenca, d.ImeFajla, d.UID FROM planiranje.tmpTeretnica t LEFT JOIN planiranje.tmpDokument d ON d.ID = t.DokumentID WHERE t.ID = @t", "@t", t);
                if (r == null) return (new HashSet<string>(), "", "", "");
                var kljuc = r["KljucSpiska"] as string ?? "";
                var v = Dosije.Vozovi(r["ImeFajla"] as string, r["Referenca"] as string);
                var mv = Regex.Match(kljuc, @"^voz:(\d{3,4})");
                if (mv.Success) v.Add(mv.Groups[1].Value);
                var r62 = kljuc.StartsWith("r62:", StringComparison.Ordinal) ? kljuc.Split('#')[0] : "";
                return (v, r62, Convert.ToString(r["UID"] is DBNull ? "" : r["UID"]), r["ImeFajla"] as string ?? "");
            }
            var pa = Podaci(a); var pb = Podaci(b);
            if (pa.r62.Length > 0 && pa.r62 == pb.r62) return null;
            // v3.8.3 (B12, UID 5178: r62 …501379 i …501361, 17 + 16 kola): posao ima oba lista u istoj grupi – različita r62 je različit list istog voza, ne drugi voz
            if (pa.r62.Length > 0 && pb.r62.Length > 0 && Skalar("SELECT JobID FROM planiranje.tmpTeretnica WHERE ID = @t", "@t", a) is int jr62)
            {
                int G(string k) => ZapisiTl(jr62).Values.Where(z => string.Equals(z.Kljuc, k, StringComparison.OrdinalIgnoreCase)).Select(z => z.GrupaPosla).FirstOrDefault();
                if (G(pa.r62) is var ga && ga > 0 && ga == G(pb.r62)) return null;
            }
            // v3.3.4 (zlatni skup 947: „Cit23 gg054.pdf“ i „GG056_empty.xls“ u istom mailu – r62 spiska nečitljiv): različite oznake pošiljke KP u imenima fajlova
            // (ista slova, različit broj: GG054 ≠ GG056) = različiti vozovi
            // – osim kada posao ima tovarne listove sa obe oznake (zlatni skup 1631: CIM GG055 i CIM GG057 istog voza – spiskovi se sabiraju)
            if (OznakaFajla(pa.fajl) is var oa && OznakaFajla(pb.fajl) is var ob && oa.slova != null && oa.slova == ob.slova && oa.broj != ob.broj)
            {
                var oznakeListova = new HashSet<string>(Kolona(@"SELECT DISTINCT d.ImeFajla FROM planiranje.tmpDokument d JOIN planiranje.tmpTeretnica t ON t.JobID = d.JobID
WHERE t.ID IN (@a, @b) AND d.TipDokumenta IN ('cim', 'cuv', 'kopija_lista')", "@a", a, "@b", b).Select(OznakaFajla).Where(x => x.slova != null).Select(x => x.slova + x.broj));
                if (!(oznakeListova.Contains(oa.slova + oa.broj) && oznakeListova.Contains(ob.slova + ob.broj)))
                    return "različite oznake u imenima fajlova (" + oa.slova + oa.broj + " ≠ " + ob.slova + ob.broj + ") – posao nema tovarne listove sa obe oznake";
            }
            // v3.3.4 (E, zlatni skup 947: „Cit23 gg054.pdf“ i „GG056_empty“ u istom mailu – dva voza): različiti pouzdani r62 spiskova = različiti tovarni listovi
            if (pa.r62.Length > 0 && pb.r62.Length > 0) return "različiti r62 spiskova (" + pa.r62 + " ≠ " + pb.r62 + ")";
            if (pa.vozovi.Count > 0 && pb.vozovi.Count > 0)
                return pa.vozovi.Overlaps(pb.vozovi) ? null : "različiti vozovi (" + string.Join("/", pa.vozovi) + " ≠ " + string.Join("/", pb.vozovi) + ")";
            if (pa.uid.Length > 0 && pa.uid == pb.uid) return null;
            return "nije utvrđeno da pripadaju istom tovarnom listu ili vozu (nema istog r62, broja voza ni istog maila)";
        }

        /// <summary>
        /// v3.3.4 (947): oznaka pošiljke KP iz imena fajla – dva slova i tri cifre („Cit23 gg054.pdf“ → GG/054, „GG056_empty.xls“ → GG/056); bez oznake (null, null).
        /// Više različitih oznaka u istom imenu – nije jednoznačno (null, null).
        /// </summary>
        internal static (string slova, string broj) OznakaFajla(string ime)
        {
            // (zlatni skup 1631: „cim1_cit23 gg55.pdf“ i „GG055_empty.xls“ – ista oznaka sa 2 ili 3 cifre; broj se poredi kao broj, „055“ = „55“)
            var m = Regex.Matches(System.IO.Path.GetFileNameWithoutExtension(ime ?? ""), @"(?i)(?<![a-z0-9])([a-z]{2})[ _-]?(\d{2,3})(?![0-9])").Cast<Match>()
                .Select(x => (x.Groups[1].Value.ToUpperInvariant(), int.Parse(x.Groups[2].Value).ToString("000"))).Distinct().ToList();
            return m.Count == 1 ? m[0] : (null, null);
        }

        /// <summary>v3.2.1 (17.10): izvor upisa spiska važi samo dok se upisuje ovaj spisak.</summary>
        /// <summary>
        /// v3.3.13 (A / Z1): spisak tranzitnog ili domaćeg posla je uvek grupa 1 – osim kada posao ima drugu grupu: pripojen povratak tranzita
        /// (C1, StanjeGrupe2 STIGLA/CEKA/PRIPOJEN), zapisi listova grupe 2 ili teretnica koja je već u grupi 2.
        /// </summary>
        internal static bool SamoGrupa1Spiska(int listovaG1, int tranzitnihG1, int listovaG2, string stanjeGrupe2, int ranijaGrupa)
        {
            if (listovaG1 == 0 || tranzitnihG1 * 2 <= listovaG1) return false;
            if (listovaG2 > 0 || ranijaGrupa == 2) return false;
            var s2 = (stanjeGrupe2 ?? "").Trim().ToUpperInvariant();
            return s2.Length == 0 || s2 == "NIJE_POTREBNA";
        }

        /// <summary>
        /// v3.3.9 (B2): grupa spiska po znacima listova kada kola nisu za poređenje – broj kola grupe = broj kola spiska, tara grupe ± 1 % (kg), spisak praznih
        /// uz grupu praznih. Tačno jedna grupa sa više znakova → ta grupa; inače 0 (nije određena).
        /// </summary>
        internal static int GrupaSpiskaPoZnacima(List<ZapisTl> g1, List<ZapisTl> g2, int kolaSpiska, double taraSpiskaKg, bool prazanSpisak)
        {
            int Znak(List<ZapisTl> g)
            {
                var z = 0;
                var bk = g.Sum(x => x.BrojKola);
                if (bk > 0 && bk == kolaSpiska) z++;
                var ta = g.Where(x => x.Tara.HasValue).Sum(x => x.Tara.Value);
                if (ta > 0 && taraSpiskaKg > 0 && Math.Abs(ta - taraSpiskaKg) <= 0.01 * ta) z++;
                if (prazanSpisak && g.Count > 0 && g.All(x => x.Prazna)) z++;
                return z;
            }
            int z1 = Znak(g1), z2 = Znak(g2);
            return z1 == z2 ? 0 : z1 > z2 ? 1 : 2;
        }

        /// <summary>
        /// v3.8.2 (B16, UID 4847 → 4835: „CIT-23 for the train no. 306 Rimski Šančevi-Poggio Rusco“ upisan kao grupa 1 i zamenio spisak dolaska): smer spiska iz
        /// njegovih stanica – strana otpravna i srpska uputna = 1 (dolazak), srpska otpravna i strana uputna = 2 (odlazak), inače 0.
        /// </summary>
        private bool OdlazakIzStanice2(int jobId, SpisakKola s) =>
            s != null && SmerSpiska(s) == 2 && pk?.Stanica(s.OtpravnaTekst) is Pogodak ot && ot.Id.HasValue && ot.Pouzdanost >= 85
            && Skalar("SELECT Stanica2ID FROM planiranje.tmpJobs WHERE ID = @j", "@j", jobId) is int st2 && GlavnaStanica(st2) == GlavnaStanica(ot.Id);

        private int SmerSpiska(SpisakKola s) => s == null ? 0 : SmerPoDrzavama(DrzavaTeksta(s.OtpravnaTekst), DrzavaTeksta(s.UputnaTekst));

        /// <summary>true = stanica u Srbiji, false = strana, null = nije poznato. Čista funkcija smera.</summary>
        internal static int SmerPoDrzavama(bool? otpravnaSrb, bool? uputnaSrb) =>
            otpravnaSrb == false && uputnaSrb == true ? 1 : otpravnaSrb == true && uputnaSrb == false ? 2 : 0;

        private bool? DrzavaTeksta(string t)
        {
            if (string.IsNullOrWhiteSpace(t)) return null;
            var m = Regex.Match(t, @"(?<!\d)(\d{2})[\s\-]?\d{5}[\s\-]?\d?(?!\d)");
            if (m.Success && RicsKodovi.DrzavaUic(m.Groups[1].Value) is string dz) return dz == "RS";
            return pk?.Stanica(t) is Pogodak st && st.Id.HasValue && st.Pouzdanost >= 88 && pk.DrzavaStanice(st.Id.Value) is string ds && ds.Length > 0 ? ds == "SRB" : (bool?)null;
        }

        /// <summary>v3.4.0 (A2, R-L504): teretnica pripada drugom poslu (JobID poznat i različit) – posao maila iz nje ne preuzima grupu ni mase.</summary>
        internal static bool TeretnicaDrugogPosla(int? jobTeretnice, int jobId) => jobTeretnice.HasValue && jobTeretnice.Value != jobId;

        /// <summary>v3.8.4 (A3): prazna polja stavki teretnice <paramref name="cilj"/> dopunjuju se iz teretnice <paramref name="izvor"/> po broju kola.</summary>
        private void DopuniIzTeretnice(int cilj, int izvor)
        {
            foreach (var k in new[] { "Serija", "BrojOsovina", "Duzina", "Tara", "Neto", "VRNP", "RID" })
            {
                var tekst = k == "Serija" || k == "VRNP" || k == "RID";
                string Prazno(string a) => tekst ? "ISNULL(" + a + "." + k + ", '') = ''" : "ISNULL(" + a + "." + k + ", 0) = 0";
                Izvrsi("UPDATE a SET " + k + " = b." + k + " FROM planiranje.tmpTeretnicaStavke a JOIN planiranje.tmpTeretnicaStavke b ON b.BrojKola = a.BrojKola AND b.BrojTeretnice = @i"
                       + " WHERE a.BrojTeretnice = @c AND " + Prazno("a") + " AND NOT (" + Prazno("b") + ")"
                       + " AND NOT EXISTS (SELECT 1 FROM planiranje.tmpJobsPolje p WHERE p.TeretnicaID = @c AND p.RucnoIzmenjeno = 1)", "@i", izvor, "@c", cilj);
            }
        }

        private void PosaoIzTeretnice(int jobId, int tid, int? dokId, string razlog, IshodUpisa ishod, SpisakKola izvorni = null)
        {
            try { PosaoIzTeretniceUpis(jobId, tid, dokId, razlog, ishod, izvorni); }
            finally { izvorUpisa = null; }
        }

        private void PosaoIzTeretniceUpis(int jobId, int tid, int? dokId, string razlog, IshodUpisa ishod, SpisakKola izvorni)
        {
            // v3.4.0 (A2 / O5, R-L504, UID 3636: spisak izvoza 5816 dopunio teretnicu 3969 DOMAĆEG posla 4050, pa je 5816 prebacio 3969 u grupu 2 i preuzeo mase,
            // a teretnica je ostala na 4050): teretnica drugog posla nikad ne menja grupu ni zaglavlje posla maila
            if (TeretnicaDrugogPosla(Skalar("SELECT JobID FROM planiranje.tmpTeretnica WHERE ID = @t", "@t", tid) is int jt ? jt : (int?)null, jobId))
            {
                ishod.Interno.Add("Spisak kola posla " + jobId + " je vezan za teretnicu " + tid + " drugog posla – grupa i mase posla " + jobId + " nisu menjane; proveriti da li posao " + jobId + " treba svoju teretnicu.");
                return;
            }
            var s = new SpisakKola();
            var smerSp = SmerSpiska(izvorni);   // v3.8.2 (B16)
            var odlazakIzStanice2 = OdlazakIzStanice2(jobId, izvorni);   // v3.8.3 (B10)
            // v3.8.4 (C5, UID 5569 → 6311: CIM Koper – Zemun, CUV Zemun – Ljubljana i CIT 23 Koper – Zemun u istom mailu; spisak dolaska upisan u grupu 2): mail sa
            // listovima oba smera nema „grupu maila“ – važi smer sa samog spiska
            var obaSmera = smerSp > 0 && smerMaila.TryGetValue(jobId, out var smO) && smO == 0;
            if (odlazakIzStanice2) smerSp = 2;
            var izvorDuzine = Skalar("SELECT Rubrika FROM planiranje.tmpJobsPolje WHERE TeretnicaID = @t AND Kolona = 'Duzina'", "@t", tid) as string == "istorija" ? "istorija" : "spisak";
            List<KolaNaSpisku> Stavke(int t)
            {
                var l = new List<KolaNaSpisku>();
                using (var cmd = Komanda("SELECT BrojKola, ISNULL(Serija, ''), ISNULL(BrojOsovina, 0), Duzina, Tara, Neto, ISNULL(VRNP, ''), ISNULL(RID, '') FROM planiranje.tmpTeretnicaStavke WHERE BrojTeretnice = @t ORDER BY RB", "@t", t))
                using (var r = cmd.ExecuteReader())
                    while (r.Read())
                    {
                        double? T(int i) => r.IsDBNull(i) ? (double?)null : Convert.ToDouble(r.GetValue(i)) * 1000;   // stavke su u t, spisak u kg
                        var nhm = r.GetString(6);
                        l.Add(new KolaNaSpisku
                        {
                            Broj = BrojKolaUic.Cifre(r.GetString(0)), Serija = r.GetString(1).Length > 1 ? r.GetString(1) : "", Nhm = nhm, KemlerUn = r.GetString(7),
                            TaraKg = T(4) > 0 ? T(4) : null, NetoKg = T(5), DuzinaM = r.IsDBNull(3) ? (double?)null : Convert.ToDouble(r.GetValue(3)), DuzinaIzvor = r.IsDBNull(3) ? "" : izvorDuzine,
                            Prazna = Regex.IsMatch(nhm, "^992[12]"),
                        });
                    }
                return l;
            }
            s.Kola.AddRange(Stavke(tid));
            if (s.Kola.Count == 0) return;
            // v3.0.1 (3.1, amonijak UID 259: dva lista sa po jednim spiskom od 12 kola): spiskovi RAZLIČITIH kola iste robe u istom poslu (drugi
            // tovarni list istog voza) se sabiraju u grupu – drugi spisak ne gazi prvi (24 kola, ne 12)
            string Grupa(IEnumerable<KolaNaSpisku> k) => k.Select(x => x.Prazna ? "9922" : Poklapanje.Nhm4(x.Nhm)).GroupBy(x => x).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault() ?? "";
            var mojaGrupa = Grupa(s.Kola);
            var mojaKola = new HashSet<string>(s.Kola.Select(k => k.Broj));
            var drugiSpiskovi = 0;
            foreach (var t in Kolona("SELECT ID FROM planiranje.tmpTeretnica WHERE JobID = @j AND ID <> @t" + (ImaZamenjena() ? " AND Zamenjena = 0" : ""), "@j", jobId, "@t", tid).Select(int.Parse))
            {
                var druga = Stavke(t);
                // v3.0.2 (5.1, Coal 17: 34 → 67 kola; Zmajevo grupa 2: 27 → 54): spisak ISTIH kola (i OCR varijante brojeva) je nova verzija
                // istog spiska – zamenjuje raniji, ne sabira se; sabiraju se samo spiskovi različitih kola
                if (druga.Count == 0) continue;
                var udeo = UdeoIstihKola(s.Kola.Select(k => k.Broj).ToList(), druga.Select(k => k.Broj).ToList());
                // v3.2.4 (I, 1692 005NISBAR26: dva aktivna spiska istih 18 kola): isti skup kola u istoj grupi je nova verzija istog spiska i kada je
                // roba (NHM) na jednom spisku pročitana drugačije ili je nema – stari spisak se označava kao zamenjen
                // v3.3.4 (B5, 2603/2604): nova teretnica još nema grupu – kada je grupa listova ovog maila poznata, ona važi (spisak odlaska istih kola ne zamenjuje spisak dolaska)
                var gMaila = odlazakIzStanice2 ? 2 : obaSmera ? smerSp : grupaDokumenata.TryGetValue(jobId, out var gmz) && gmz > 0 ? gmz : smerSp;
                var istaGrupaTeretnice = Skalar("SELECT CASE WHEN ISNULL(a.Grupa, @gm) = ISNULL(b.Grupa, 0) OR (ISNULL(a.Grupa, @gm) = 0) OR b.Grupa IS NULL THEN 1 ELSE 0 END FROM planiranje.tmpTeretnica a, planiranje.tmpTeretnica b WHERE a.ID = @a AND b.ID = @b", "@a", tid, "@b", t, "@gm", gMaila) is int ig && ig == 1;
                // (krug J, Zmajevo 1710: ista 27 kola dolaze natovarena – soja, grupa 1 – i vraćaju se prazna – CIT 23, grupa 2): spisak praznih i spisak
                // natovarenih kola nisu verzije istog spiska – pravilo važi samo kada su oba natovarena ili oba prazna
                var obaIstaVrsta = (Grupa(druga) == "9922") == (mojaGrupa == "9922");
                // v3.8.4 (A3, N114 – 5813: T9477/9478/9796/9797 i T10324): lošiji spisak istih kola (bez tare ili bez neta, a postojeći ih ima) nikad ne zamenjuje bolji –
                // dopunjuje samo njegova prazna polja; mase i broj kola posla se ne menjaju
                if (udeo >= 0.8 && istaGrupaTeretnice && obaIstaVrsta && LosijiSpisak(s.Kola, druga) && mojaKola.Count > druga.Count)
                    DopuniIzTeretnice(tid, t);   // pregled koda 3.8.4: spisak bez masa, ali sa više kola – ostaje on, a mase istih kola prelaze sa manjeg
                else if (udeo >= 0.8 && istaGrupaTeretnice && obaIstaVrsta && LosijiSpisak(s.Kola, druga))
                {
                    DopuniIzTeretnice(t, tid);
                    OznaciZamenjenu(tid, t, "spisak istih kola bez masa – ostaje potpuniji", ishod);
                    ishod.Interno.Add("Posao " + jobId + ": spisak od " + mojaKola.Count + " kola (teretnica " + tid + ") nema taru ili neto, a teretnica " + t + " istih kola ih ima – zadržana je teretnica " + t
                                      + ", novi spisak je dopunio samo prazna polja (v3.8.4 A3).");
                    return;
                }
                if (udeo >= 0.8 && istaGrupaTeretnice && obaIstaVrsta && Grupa(druga) != mojaGrupa) { OznaciZamenjenu(t, tid, "isti spisak (" + Math.Round(100 * udeo) + " % istih kola, roba pročitana drugačije)", ishod); continue; }
                if (Grupa(druga) != mojaGrupa) continue;
                // v3.0.3 (2.2): zamenjeni spisak ostaje kao teretnica, uz Zamenjena = 1 i ZamenjenaTeretnicaID (nije aktivan)
                // v3.8.3 (B10, UID 5147: spisak 9 kola jednog lista zamenio teretnicu od 24 i od 15 kola): deo postojećeg spiska ga ne zamenjuje – ostaje potpuniji,
                // osim kada je to skraćen spisak istog lista (isti r62 ili isti fajl)
                if (udeo >= 0.8 && istaGrupaTeretnice && mojaKola.Count < 0.8 * druga.Count && IstaPosiljkaSpiska(tid, t) == null)
                {
                    OznaciZamenjenu(tid, t, "deo spiska (" + mojaKola.Count + " od " + druga.Count + " kola) – ostaje potpuniji", ishod);
                    ishod.Interno.Add("Posao " + jobId + ": spisak od " + mojaKola.Count + " kola (teretnica " + tid + ") je deo postojećeg spiska od " + druga.Count + " kola (teretnica " + t + ") – ostaje potpuniji; ako je voz skraćen, ispraviti ručno (v3.8.3 B10).");
                    return;
                }
                if (udeo >= 0.8 && !istaGrupaTeretnice) continue;   // v3.3.4 (B5): ista kola u drugoj grupi (dolazak / odlazak) – nije nova verzija, ne sabira se
                if (udeo >= 0.8) { OznaciZamenjenu(t, tid, "isti spisak (" + Math.Round(100 * udeo) + " % istih kola)", ishod); continue; }
                if (udeo >= 0.2) continue;
                // ista pošiljka (dosije ili isti fajl ponovo poslat) – novi spisak zamenjuje raniji i kada su kola različita (ispravljen spisak)
                if (IstaPosiljkaSpiska(tid, t) is string ista) { OznaciZamenjenu(t, tid, ista, ishod); ishod.Napomene.Add("spisak kola zamenjuje raniji spisak istog posla (" + ista + ") – ne sabira se"); continue; }
                // v3.3.0 (E, UID 1620 → 1851 = 84 kola od spiskova ex268, ex271 i ex275): sabiraju se samo spiskovi istog tovarnog lista ili voza – isti r62,
                // isti broj voza, ili oba iz istog maila bez različitog broja voza; spiskovi različitih vozova se nikad ne sabiraju (invarijanta L3)
                if (IstiVozSpiskova(tid, t) is string razlogNe)
                {
                    ishod.InvarijantiZaustavilo++;
                    ishod.Interno.Add("Posao " + jobId + ": spisak (teretnica " + tid + ") nije sabran sa spiskom teretnice " + t + " – " + razlogNe + ".");
                    continue;
                }
                s.Kola.AddRange(druga); foreach (var k in druga) mojaKola.Add(k.Broj);
                drugiSpiskovi++;
            }
            if (drugiSpiskovi > 0) ishod.Napomene.Add("spisak kola sabran sa " + drugiSpiskovi + " ranijim spiskom istog posla (druga kola iste robe) – ukupno " + s.Kola.Count + " kola");
            // v3.0 (0a.4): stavke čuvaju mase u tonama na 3 decimale (po kolima zaokruženo na kg) – kada je originalni spisak istog maila
            // dostupan, mase po kolima idu iz njega, pa se zbir zaokružuje jednom (SAD-HER 80: 694 940,48 kg → 694,940 t, ne 694,941)
            if (izvorni != null)
            {
                var poBroju = izvorni.Kola.GroupBy(k => BrojKolaUic.Cifre(k.Broj)).ToDictionary(g => g.Key, g => g.First());
                foreach (var k in s.Kola)
                    if (poBroju.TryGetValue(BrojKolaUic.Cifre(k.Broj), out var o))
                    {
                        if (o.TaraKg.HasValue && k.TaraKg.HasValue && Math.Abs(o.TaraKg.Value - k.TaraKg.Value) < 1) k.TaraKg = o.TaraKg;
                        if (o.NetoKg.HasValue && k.NetoKg.HasValue && Math.Abs(o.NetoKg.Value - k.NetoKg.Value) < 1) k.NetoKg = o.NetoKg;
                        // v3.0.1 (3.2): bruto po kolima (stavke ga ne čuvaju) – za proveru da li je spisak usklađen sam sa sobom
                        // v3.2.4 (A2, ID 1650: CIT23 pre utovara „bruto = tara“, bez neta; neto po kolima iz K200/Bio1 istog maila) – bruto = tara sa spiska
                        // bez neta nije bruto natovarenih kola; kola sa netom dobijaju bruto = neto + tara (IzSpiska)
                        var brutoJeTara = o.TaraKg.HasValue && o.BrutoKg.HasValue && Math.Abs(o.BrutoKg.Value - o.TaraKg.Value) < 1 && !(o.NetoKg > 0);
                        if (o.BrutoKg.HasValue && !(brutoJeTara && k.NetoKg > 0)) k.BrutoKg = o.BrutoKg;
                    }
            }
            // neto 0 u stavci je „nije navedeno“ kada nijedna stavka nema neto (spisak samo sa tarom)
            // v3.3.6 (E5b, UID 2070): osim kada originalni spisak maila ima masu robe 0 i bruto UPISANE za sva kola – tada se 0 prepisuje kako piše
            var nulaUpisana = izvorni != null && izvorni.Kola.Count > 0 && izvorni.Kola.All(k => k.NetoKg.HasValue && k.BrutoKg.HasValue);
            if (!nulaUpisana && s.Kola.All(k => (k.NetoKg ?? 0) == 0) && !s.Kola.All(k => k.Prazna)) foreach (var k in s.Kola) k.NetoKg = null;
            if (nulaUpisana) foreach (var k in s.Kola) if (!k.NetoKg.HasValue) k.NetoKg = 0;
            // v3.3.11 (D3, 1.1.2): teretnica dopunjena delom voza bez mase – neto 0 natovarenih kola uz kola sa netom je „nije poznat“; spisak tada nije potpun
            // i mase posla idu iz r25 ili reda „Ukupno“, ne zbir dela kola
            NetoNulaNijePoznat(s.Kola, nulaUpisana);
            // v3.8.2 (B12/B14): red „Ukupno“ je zbir samo svog spiska – teretnica sastavljena od više spiskova (9431 + 9432: 15 + 14 kola) se sa njim ne poredi
            var vanIzvornog = izvorni == null ? 0 : s.Kola.Count(k => !izvorni.Kola.Any(x => BrojKolaUic.Cifre(x.Broj) == BrojKolaUic.Cifre(k.Broj)));
            if (izvorni != null && drugiSpiskovi == 0 && !DeoTeretnice(izvorni.Kola.Count, vanIzvornog)) { s.UkupnoTaraKg = izvorni.UkupnoTaraKg; s.UkupnoNetoKg = izvorni.UkupnoNetoKg; s.UkupnoBrutoKg = izvorni.UkupnoBrutoKg; }
            if (izvorni != null) { s.NetoRobeKg = izvorni.NetoRobeKg; s.TaraJedinicaIzostavljena = izvorni.TaraJedinicaIzostavljena; s.DuzinaVozaM = izvorni.DuzinaVozaM; s.PrelazniPut = izvorni.PrelazniPut; s.Prevoznici = izvorni.Prevoznici; s.NhmJedinica = izvorni.NhmJedinica; }
            var p = PosaoIzDokumenata.IzSpiska(s, pk, NhmZaKola(jobId, s.Kola.Select(k => k.Broj)), "");
            // v3.2.4 (A2): INTERNO sa spiska („spisak bez neto mase – verovatno pre utovara“)
            foreach (var x in p.Interno) if (!ishod.Interno.Contains("Posao " + jobId + " – " + x)) ishod.Interno.Add("Posao " + jobId + " – " + x);
            var stari = Red("SELECT * FROM planiranje.tmpJobs WHERE ID = @id", "@id", jobId);
            var rucno = Kolona("SELECT Kolona FROM planiranje.tmpJobsPolje WHERE JobID = @id AND TeretnicaID IS NULL AND RucnoIzmenjeno = 1", "@id", jobId);

            // grupa teretnice: po kolima u zapisima TL posla; spisak samo praznih kola → grupa praznih
            // v3.2 (tačka 2): spisak je jedna grupa posla – grupa po kolima iz zapisa TL (dolazak / odlazak), pa grupa voza ovog maila,
            // pa jedina grupa posla; dva smera bez kola na listovima: prazan spisak uz praznu grupu, inače grupa 1
            var gr = Grupe(ZapisiTl(jobId).Values);
            var kolaSp = new HashSet<string>((p.Grupe.Count > 0 ? p.Grupe[0].kola : new List<string>()).Select(BrojKolaUic.Cifre));
            int Preklop(List<ZapisTl> g) => g.SelectMany(z => z.Kola).Select(BrojKolaUic.Cifre).Distinct().Count(kolaSp.Contains);
            int n1 = Preklop(gr[0]), n2 = Preklop(gr[1]);
            int grupa;
            // v3.2 (provera 24.11., 9.8 Zmajevo): spisak PRAZNIH kola uz natovaren voz u grupi 1 je povratak praznih – grupa 2, i kada su to ista
            // kola (ista kola se vraćaju prazna); spisak natovarenih kola uz prazna kola u grupi 1 (CUV-CIM: dolazak praznih, odlazak punih) – grupa 2
            var prazanSpisak = s.Kola.Count > 0 && s.Kola.All(k => k.Prazna);
            var punSpisak = s.Kola.Any(k => !k.Prazna) && !prazanSpisak;
            var g1Pun = gr[0].Count > 0 && gr[0].Any(z => !z.Prazna);
            var g1Prazan = gr[0].Count > 0 && gr[0].All(z => z.Prazna);
            // v3.2 (provera 24.11., 9.3 HER-SAD 80): spisak koji je već dobio grupu je zadržava – slabiji razlog (jedina grupa, podrazumevana grupa 1)
            // ga ne prebacuje u drugu grupu, pa upis jedne grupe nikad ne menja drugu
            var ranija = Skalar("SELECT Grupa FROM planiranje.tmpTeretnica WHERE ID = @t", "@t", tid) is object rg && !(rg is DBNull) ? Convert.ToInt32(rg) : 0;
            // tranzit i domaći posao imaju samo grupu 1 (grupa 2 NIJE_POTREBNA) – spisak je uvek grupa 1 (ID 1650 Carpinis – Busca, Lukavac)
            // v3.3.13 (A / Z1, UID 3479 → 2546): tranzit sa pripojenim povratkom (C1, 1.1.1 – grupa 2 STIGLA/CEKA ili teretnica već u grupi 2) NIJE „samo grupa 1“ –
            // spisak praznog povratka ide u grupu 2, ne preko natovarenog prvog prolaza
            var stanje2 = ImaKolonu("tmpJobs", "StanjeGrupe2") ? Skalar("SELECT StanjeGrupe2 FROM planiranje.tmpJobs WHERE ID = @j", "@j", jobId) as string : null;
            var samoGrupa1 = SamoGrupa1Spiska(gr[0].Count, gr[0].Count(z => z.VrstaLista == "TRANZIT" || z.VrstaLista == "DOMACI"), gr[1].Count, stanje2, ranija);
            // v3.8.3 (B10, UID 5147 → 5813): spisak čija je otpravna stanica Stanica2 posla (a uputna u inostranstvu) je uvek odlazak – i kod tranzita sa jednom grupom
            if (odlazakIzStanice2) grupa = 2;
            else if (samoGrupa1) grupa = 1;
            // v3.8.2 (B16): smer sa samog spiska (otpravna / uputna) ima prednost nad preklapanjem kola – odlazak istih kola nije dolazak
            else if (smerSp > 0 && ranija == 0 && (obaSmera || !grupaDokumenata.ContainsKey(jobId)) && gr[0].All(z => z.VrstaLista != "TRANZIT" && z.VrstaLista != "DOMACI")) grupa = smerSp;
            else if (prazanSpisak && g1Pun) grupa = 2;
            else if (punSpisak && g1Prazan) grupa = 2;
            // v3.3.4 (B5): ista kola u obe grupe (dolazak i odlazak istih kola, 2603/2604) – grupa voza ovog maila odlučuje
            else if (n1 > 0 && n1 == n2 && grupaDokumenata.TryGetValue(jobId, out var gmIsto) && gmIsto > 0 && ranija == 0) grupa = gmIsto;
            else if (n1 > 0 || n2 > 0) grupa = n1 >= n2 ? 1 : 2;
            else if (grupaDokumenata.TryGetValue(jobId, out var gm) && gm > 0) grupa = gm;
            else if (ranija == 1 || ranija == 2) grupa = ranija;
            else if (gr[0].Count > 0 != gr[1].Count > 0) grupa = gr[0].Count > 0 ? 1 : 2;
            else if (p.Grupe.Count == 1 && p.Grupe[0].prazna && gr[1].Count > 0 && gr[1].All(z => z.Prazna) && !gr[0].All(z => z.Prazna)) grupa = 2;
            else if (gr[0].Count > 0 && gr[1].Count > 0)
            {
                // v3.3.9 (B2, 1933 / UID 2968: 24 prazna kola Kol65/K200 uz CUV grupe 2 upisana u grupu 1 – 48 stavki za 24 kola): grupa po znacima lista
                // (broj kola, tara ± 1 %, prazna kola); nesigurno → teretnica bez grupe + INTERNO, nikad grupa 1 po podrazumevanju
                var zg = GrupaSpiskaPoZnacima(gr[0], gr[1], s.Kola.Count, s.Kola.Where(k => k.TaraKg.HasValue).Sum(k => k.TaraKg.Value), prazanSpisak);
                if (zg == 0)
                {
                    Izvrsi("UPDATE planiranje.tmpTeretnica SET Grupa = NULL WHERE ID = @t", "@t", tid);
                    ishod.Interno.Add("Spisak kola (teretnica " + tid + ", posao " + jobId + "): grupa nije određena (nema istih kola, a posao ima obe grupe; broj kola i tara ne odgovaraju tačno jednoj grupi) – teretnica je bez grupe, zaglavlje posla nije menjano; proveriti.");
                    return;
                }
                grupa = zg;
            }
            else grupa = 1;
            if (ranija > 0 && ranija != grupa) Istorija(jobId, tid, "Grupa", ranija.ToString(), grupa.ToString(), dokId, razlog, "spisak prebačen u grupu " + grupa + (prazanSpisak && g1Pun ? " (spisak praznih kola uz natovaren voz)" : ""));
            // v3.2.4 (D): spisak jedne grupe u već spojenom poslu (obe grupe) sa < 20 % istih kola kao druga grupa – agent ne razdvaja sam, INTERNO
            if (!samoGrupa1 && kolaSp.Count > 0)
            {
                var kolaDruge = gr[2 - grupa].SelectMany(z => z.Kola).Concat(Kolona("SELECT s.BrojKola FROM planiranje.tmpTeretnicaStavke s JOIN planiranje.tmpTeretnica t ON t.ID = s.BrojTeretnice WHERE t.JobID = @j AND t.Grupa = @g AND t.ID <> @t AND ISNULL(t.Zamenjena, 0) = 0", "@j", jobId, "@g", (byte)(3 - grupa), "@t", tid))
                    .Select(BrojKolaUic.Cifre).Where(x => x.Length > 0).Distinct().ToList();
                if (kolaDruge.Count > 0)
                {
                    var udeoD = UdeoIstihKola(kolaSp.ToList(), kolaDruge);
                    if (udeoD < 0.2)
                        ishod.Interno.Add("Posao " + jobId + " treba razdvojiti: spisak grupe " + grupa + " (teretnica " + tid + ") ima " + (int)Math.Round(udeoD * Math.Min(kolaSp.Count, kolaDruge.Count)) + "/" + Math.Min(kolaSp.Count, kolaDruge.Count)
                                          + " istih kola kao grupa " + (3 - grupa) + " – kola odlučuju (manje od 20 %), agent posao ne razdvaja sam; proveriti.");
                }
            }
            // v3.2.1 (ODLUKE 17.10): spisak upisuje samo svoju grupu (zbir spiska ima prednost nad zbirom tovarnih listova te grupe); kolone
            // zaglavlja druge grupe ne dira, popunjeno ne briše
            izvorUpisa = new IzvorUpisa
            {
                Dokument = "spisak kola (teretnica " + tid + ")",
                Grupe = new HashSet<int> { grupa },
                ObeGrupe = gr[2 - grupa].Count > 0 || Skalar("SELECT TOP 1 ID FROM planiranje.tmpTeretnica WHERE JobID = @j AND Grupa = @g AND ID <> @t AND ISNULL(Zamenjena, 0) = 0", "@j", jobId, "@g", (byte)(3 - grupa), "@t", tid) != null,
            };
            // v3.2 (9.8): spisak je stigao za grupu koja je čekala (Zmajevo: spisak praznih kola = grupa 2) – grupa je stigla, vrsta posla po obe grupe
            if (!samoGrupa1 && ImaKolonu("tmpJobs", "StanjeGrupe1") && gr[grupa - 1].Count == 0 && gr[2 - grupa].Count > 0
                && Skalar("SELECT StanjeGrupe" + grupa + " FROM planiranje.tmpJobs WHERE ID = @j", "@j", jobId) as string == "CEKA")
            {
                string Obr(List<ZapisTl> g) => g.Any(z => string.Equals(z.Obrazac, "CIM", StringComparison.OrdinalIgnoreCase)) ? "CIM" : g.All(z => z.Prazna) ? "CUV" : "CIM";
                var ovaj = prazanSpisak ? "CUV" : "CIM";
                var vrsta = grupa == 2 ? Obr(gr[0]) + "-" + ovaj : ovaj + "-" + Obr(gr[1]);
                var staraVrsta = Skalar("SELECT VrstaPosla FROM planiranje.tmpJobs WHERE ID = @j", "@j", jobId) as string;
                Izvrsi("UPDATE planiranje.tmpJobs SET StanjeGrupe" + grupa + " = 'STIGLA', VrstaPosla = @v WHERE ID = @j", "@v", vrsta, "@j", jobId);
                Istorija(jobId, tid, "VrstaPosla", staraVrsta, vrsta, dokId, razlog, "grupa " + grupa + " stigla sa spiskom kola (" + s.Kola.Count + " kola" + (prazanSpisak ? ", prazna" : "") + ")");
            }
            // v3.2.1 (tačka 5): povratak praznih kola samo sa spiskom – izlazna granica (Stanica3)
            if (!samoGrupa1 && grupa == 2 && prazanSpisak && gr[1].Count == 0) GranicaPovratkaPraznih(jobId, s, dokId, ishod);
            if (grupa == 2)
            {
                foreach (var k in KoloneGrupe) { p.V.Remove(k + "2"); if (p.V.TryGetValue(k + "1", out var v)) { p.V[k + "2"] = v; p.V.Remove(k + "1"); } }
                foreach (var po in p.Poreklo) if (po.Kolona.EndsWith("1")) po.Kolona = po.Kolona.Substring(0, po.Kolona.Length - 1) + "2";
            }
            // spisak grupe 1 nikad ne briše grupu 2 (druga grupa tovarnih listova ili spisak odlaska)
            else foreach (var k in KoloneGrupe) { p.V.Remove(k + "2"); p.Poreklo.RemoveAll(x => x.Kolona == k + "2"); }
            Izvrsi("UPDATE planiranje.tmpTeretnica SET Grupa = @g WHERE ID = @t", "@g", (byte)grupa, "@t", tid);
            var g0 = grupa.ToString();
            // v3.8.4 (K1): kod kontejnera i prikolica r25 je čista roba, a neto spiska roba + tara jedinica – r25 se poredi sa čistom robom i ne zamenjuje mase spiska
            var tovarneJedinice = s.NetoRobeKg > 0 || s.TaraJedinicaIzostavljena;

            // NHM sa spiska samo kada ga spisak ima; iste 4 cifre kao NHM posla ne menjaju podgrupu iz tovarnog lista
            if (!s.Kola.Any(k => k.Nhm.Length > 0)) { p.V.Remove("NHM1"); p.V.Remove("NHM2"); }
            // v3.2 (tačka 1, gips 2520): NHM sa spiska koji nije u tarifi (OCR „1678“) ne briše NHM iz tovarnog lista
            foreach (var k in new[] { "NHM1", "NHM2" }) if (p.V.TryGetValue(k, out var nv0) && nv0 == null) { p.V.Remove(k); p.Poreklo.RemoveAll(x => x.Kolona == k); }
            string Nhm4Id(object id) => id is int i ? Poklapanje.Nhm4(sif.Nhm.FirstOrDefault(z => z.Id == i)?.Kod8) : "";
            foreach (var k in new[] { "NHM1", "NHM2" })
                if (p.V.TryGetValue(k, out var nv) && stari.TryGetValue(k, out var sv) && sv != null && Nhm4Id(nv) == Nhm4Id(sv)) p.V.Remove(k);
            // broj kola u tovarnom listu i na spisku: razlika u istoriju i poreklo
            var izCim = Skalar("SELECT Vrednost FROM planiranje.tmpJobsPolje WHERE JobID = @j AND TeretnicaID IS NULL AND Kolona = @k AND Rubrika IN ('r18/r21', 'tovarni listovi')", "@j", jobId, "@k", "BrojKola" + g0);
            var kolaCim = izCim != null && int.TryParse(Convert.ToString(izCim), out var bk) ? bk : 0;
            var kolaSpisak = s.Kola.Count;
            // v3.0 (0a.1, LDC8): spisak sa MANJE kola od tovarnog lista, ili sa kolima kojih u tovarnom listu nema, ne menja broj kola
            // ni mase posla – stavke ostaju kao posebna verzija (teretnica), uz INTERNO napomenu
            var tlGrupe = gr.Count >= grupa ? gr[grupa - 1] : new List<ZapisTl>();
            var kolaTl = new HashSet<string>(tlGrupe.SelectMany(z => z.Kola).Select(BrojKolaUic.Cifre).Where(x => x.Length > 0));
            var (brojTl, poListu) = KolaListovaGrupe(tlGrupe, kolaCim);
            var tudjih = kolaTl.Count > 0 ? s.Kola.Count(k => !kolaTl.Contains(BrojKolaUic.Cifre(k.Broj))) : 0;
            // spisak sa više grupa (LDC8 „louis dreyfus“: 28 kola robe + 1 sa drugim NHM-om) – poredi se grupa kojoj spisak pripada
            var kolaZaProveru = p.Grupe.Count > 1 && p.Grupe.Count >= grupa ? p.Grupe[grupa - 1].kola.ToList() : s.Kola.Select(k => k.Broj).ToList();
            if (!SpisakMenjaPosao(kolaZaProveru, kolaTl, brojTl))
            {
                var t = SpisakNijeTovarniList(kolaZaProveru.Count, brojTl, tudjih);
                ishod.Napomene.Add(t); ishod.Interno.Add(t);
                Istorija(jobId, tid, null, null, null, dokId, razlog, t);
                Izvrsi("UPDATE planiranje.tmpTeretnica SET Napomena = LEFT(ISNULL(Napomena + ' | ', '') + @n, " + duz.Max("tmpTeretnica", "Napomena") + ") WHERE ID = @t", "@n", t, "@t", tid);   // v3.5.0 (R-L571): kolona je nvarchar(512) – greška 8152 i rollback maila
                return;
            }
            // v3.3.11 (X1, #152): broj kola se poredi sa zbirom svih listova istog voza (grupe), ne sa jednim listom (4812: 2 × 13 = 26)
            var nap = NapomenaBrojaKola(poListu, kolaSpisak);
            // v3.3.13 (B1, 2231 / UID 3645: BrojKola2 33 → 64, spisak dva lista Excel-a sabran): spisak sa znatno više kola od tovarnih listova grupe
            // ne menja broj kola ni mase posla – teretnica ostaje, invarijanta zaustavlja upis uz INTERNO
            if (SpisakPrelaziTovarniList(kolaSpisak, poListu.Sum())
                && !TaraPotvrdjujeSpisak(s.Kola.Sum(k => k.TaraKg ?? 0), tlGrupe.Select(z => (Math.Max(z.BrojKola, z.Kola.Count), z.Tara)).ToList()))
            {
                var t = "Posao " + jobId + ", grupa " + g0 + ": spisak (teretnica " + tid + ") ima " + kolaSpisak + " kola, a tovarni listovi grupe " + poListu.Sum()
                        + " – broj kola i mase posla nisu menjani (invarijanta: spisak ne sme da pređe tovarni list; dva spiska ili dve verzije sabrane?); proveriti.";
                ishod.Napomene.Add(t); ishod.Interno.Add(t);
                ishod.ZabeleziZaustavljeno(jobId, new[] { ("BrojKola" + g0, "spisak " + kolaSpisak + " kola > tovarni list " + poListu.Sum()) }, "spisak kola, teretnica " + tid);
                Istorija(jobId, tid, null, null, null, dokId, razlog, PodaciPosla.Skrati(t, 400));
                Izvrsi("UPDATE planiranje.tmpTeretnica SET Napomena = LEFT(ISNULL(Napomena + ' | ', '') + @n, " + duz.Max("tmpTeretnica", "Napomena") + ") WHERE ID = @t", "@n", t, "@t", tid);   // v3.5.0 (R-L571): kolona je nvarchar(512) – greška 8152 i rollback maila
                return;
            }
            if (nap != null)
            {
                ishod.Napomene.Add(nap);
                var po = p.Poreklo.FirstOrDefault(x => x.Kolona == "BrojKola" + g0);
                if (po != null) po.Kandidati = nap;
            }
            // v3.1 (3.0.6 tačke 4.3 i 4.5; 1037 gips – 2 kola bez tare: 1465,8 / 564,63 / 2030,43 umesto r25 1577,56 / 608,08 / 2185,64; 1022 GK30 – 30 od 32
            // reda pročitano, „Ukupno“ = r25): spisak nije potpun, a r25 je usklađen sam sa sobom (bruto = neto + tara ± 0,5 %) – važe SVE TRI mase iz r25 i
            // broj kola iz tovarnog lista; spisak ostaje kao teretnica
            var nepotpunIzR25 = false;
            if (p.SpisakNepotpun && gr.Count >= grupa)
            {
                var gT = SaMasama(gr[grupa - 1]);
                double? Z(Func<ZapisTl, double?> f) => gT.All(z => f(z) > 0) ? gT.Sum(z => f(z).Value) : (double?)null;
                var (n25, t25, b25) = (Z(z => z.Neto), Z(z => z.Tara), Z(z => z.Bruto));
                // v3.3.0 (F6, 2298: neto sa spiska 0,03 t nije upisan, a bruto 644,42 ga sadrži): prazna kola – neto 0, bruto = tara (bruto = neto + tara)
                if (gT.Count > 0 && gT.All(z => z.Prazna) && t25 > 0) { n25 = 0.000001; b25 = t25 + n25; }
                // v3.2 (provera 24.11., voz 258): r25 pripada kolima spiska samo kada bruto po kolima ima smisla (≤ 92 t – kola sa 4 osovine, 22,5 t po
                // osovini); r25 2 447,15 t za 25 kola spiska (97,9 t po kolima) je list za više kola – važi spisak, uz INTERNO
                var kolaZaR25 = Math.Max(kolaSpisak, kolaCim);
                // v3.3.4 (D3): granica po broju osovina (nepoznato 135 t po kolima)
                var r25Smisao = !(b25 > 0) || kolaZaR25 == 0 || b25.Value <= (double)GranicaBruta(null, kolaZaR25) * 1000;
                if (!r25Smisao) ishod.Interno.Add("Spisak kola nije potpun, a r25 (bruto " + (b25.Value / 1000).ToString("N3", CultureInfo.GetCultureInfo("sr-Latn-RS")) + " t) za " + kolaZaR25 + " kola daje " + (b25.Value / kolaZaR25 / 1000).ToString("N1", CultureInfo.GetCultureInfo("sr-Latn-RS")) + " t po kolima – r25 nije za ova kola; upisan spisak, proveriti.");
                if (r25Smisao && !tovarneJedinice && n25 > 0 && t25 > 0 && b25 > 0 && Math.Abs(b25.Value - (n25.Value + t25.Value)) <= 0.005 * b25.Value)
                {
                    var sr0 = CultureInfo.GetCultureInfo("sr-Latn-RS");
                    var pr0 = gT.All(z => z.Prazna);
                    var t = "Spisak kola nije potpun (" + p.OpisNepotpunog + ") – upisane mase iz r25 (neto " + (pr0 ? 0 : n25.Value / 1000).ToString("N3", sr0) + " + tara "
                            + (t25.Value / 1000).ToString("N3", sr0) + " = bruto " + ((pr0 ? t25.Value : b25.Value) / 1000).ToString("N3", sr0) + " t" + (pr0 ? "; prazna kola – neto 0, bruto = tara" : "") + ")"
                            + (kolaCim > kolaSpisak ? " i broj kola iz tovarnog lista (" + kolaCim + ")" : "");
                    var prazneMase = gT.All(z => z.Prazna);
                    foreach (var (kol, kg) in new[] { ("Neto", prazneMase ? 0 : n25.Value), ("Tara", t25.Value), ("Bruto", prazneMase ? t25.Value : b25.Value) })
                    {
                        p.V[kol + g0] = PosaoIzDokumenata.Tone(kg);
                        p.Poreklo.RemoveAll(x => x.Kolona == kol + g0);
                        p.Postavi(kol + g0, p.V[kol + g0], t, "r25/r21", 95, "", "");
                    }
                    if (kolaCim > kolaSpisak) { p.V["BrojKola" + g0] = kolaCim; p.Poreklo.RemoveAll(x => x.Kolona == "BrojKola" + g0); p.Postavi("BrojKola" + g0, kolaCim, t, "r18/r21", 95, "", ""); }
                    // v3.3.11 (B3, UID 3285 / 3472, 2968 / 1933): upisan je r25 – poruke spiska koje kažu drugo se uklanjaju; jedna poruka kaže šta je upisano i zašto
                    UkloniProtivrecnePoruke(p, ishod, jobId);
                    p.Napomene.Add(t); ishod.Interno.Add(t);
                    Istorija(jobId, tid, null, null, null, dokId, razlog, PodaciPosla.Skrati(t, 400));
                    p.SpisakNeuskladjen = false;
                    gr = new List<List<ZapisTl>>();   // dalje provere spiska prema r25 nisu potrebne – upisan je r25
                    nepotpunIzR25 = true;
                }
                // v3.3.6 (E4 / Q1, 3481 HER-SAD 89: spisak „nije potpun (1 od 20 kola bez tare)“, r25 neto 1.035,293 t – upisan spisak 1.081,300 t): CIT 23 je
                // merodavan samo kada je zatvoren – nepotpun spisak nikad ne daje neto/bruto kada r25 ima neto; tara sa spiska samo kada je r25 nema
                // (samo kada r25 nije u sukobu sama sa sobom – nedostaje tara ili bruto; r25 neusklađena ostaje pravilo „upisano ono što je na spisku“ + INTERNO)
                else if (r25Smisao && !tovarneJedinice && n25 > 0 && !gT.All(z => z.Prazna) && !(t25 > 0 && b25 > 0))
                {
                    var sr0 = CultureInfo.GetCultureInfo("sr-Latn-RS");
                    var mase = new List<(string kol, double kg)> { ("Neto", n25.Value) };
                    if (b25 > 0) mase.Add(("Bruto", b25.Value));
                    if (b25 > n25) mase.Add(("Tara", b25.Value - n25.Value));
                    else if (t25 > 0) { mase.Add(("Tara", t25.Value)); mase.Add(("Bruto", n25.Value + t25.Value)); }
                    var t = "CIT 23 nepotpun/nesiguran (" + p.OpisNepotpunog + ") – mase iz r25: " + string.Join(", ", mase.Select(x => x.kol.ToLowerInvariant() + " " + (x.kg / 1000).ToString("N3", sr0) + " t"))
                            + (mase.Any(x => x.kol == "Tara") ? "" : "; tara sa spiska") + " (v3.3.6 E4)";
                    foreach (var (kol, kg) in mase)
                    {
                        p.V[kol + g0] = PosaoIzDokumenata.Tone(kg);
                        p.Poreklo.RemoveAll(x => x.Kolona == kol + g0);
                        p.Postavi(kol + g0, p.V[kol + g0], t, "r25", 90, "", "");
                    }
                    if (!mase.Any(x => x.kol == "Bruto") && p.V.ContainsKey("Bruto" + g0)) { p.V.Remove("Bruto" + g0); p.Poreklo.RemoveAll(x => x.Kolona == "Bruto" + g0); }
                    UkloniProtivrecnePoruke(p, ishod, jobId);   // v3.3.11 (B3)
                    p.Napomene.Add(t); ishod.Interno.Add(t);
                    Istorija(jobId, tid, null, null, null, dokId, razlog, PodaciPosla.Skrati(t, 400));
                    p.SpisakNeuskladjen = false;
                    gr = new List<List<ZapisTl>>();
                    nepotpunIzR25 = true;
                }
            }
            // v3.1 (provera 23.11., Coal 20): spisak nepotpun, a r25 nije pročitana ili nije usklađena – upisuje se samo ono što je na spisku, uz INTERNO
            if (p.SpisakNepotpun && !nepotpunIzR25)
            {
                // v3.2.5 (D, 1735/1736: poruka „upisano samo ono što je na spisku“, a u poslu su bile mase iz r25): poruka opisuje šta je stvarno upisano –
                // mase sa spiska, mase koje ostaju iz tovarnog lista (pravilo kasnijeg dokumenta: spisak ne briše popunjeno) i mase koje nisu poznate
                bool Sa(string k) => p.V.TryGetValue(k + g0, out var x) && x is decimal xd && xd > 0;
                bool Bilo(string k) => stari.TryGetValue(k + g0, out var x) && x is decimal xd && xd > 0;
                var mase = new[] { "Neto", "Tara", "Bruto" };
                var t = PorukaNepotpunogSpiska(p.OpisNepotpunog, mase.Where(Sa), mase.Where(k => !Sa(k) && Bilo(k)), mase.Where(k => !Sa(k) && !Bilo(k)));
                p.Napomene.Add(t); ishod.Interno.Add(t);
                Istorija(jobId, tid, null, null, null, dokId, razlog, PodaciPosla.Skrati(t, 400));
            }
            // v2.9.2 (3a.2): masa sa spiska jednaka DRUGOJ masi iz tovarnog lista (Coal 16: „neto“ spiska 2 425,806 = bruto r25; Prahovo 05:
            // „tara“ spiska 924,4 = neto r25) – kolona spiska je pogrešno pročitana: ta vrednost se ne upisuje + „proveriti kolone spiska“
            // v3.2.5 (E2, 1859 VISU005: „tara sa spiska 618,700 t = neto iz tovarnog lista … sa spiska nije upisano“): kod CUV-a i praznih kola masa iz r25 je
            // tara (kako god da je označena), pa se tara spiska poredi sa njom (tara–tara) – ova provera kolona se ne radi
            var praznaGrupa = (prazanSpisak || !s.Kola.Any(k => k.NetoKg > 0)) && gr.Count >= grupa && gr[grupa - 1].Count > 0 && gr[grupa - 1].All(z => z.Prazna);
            if (gr.Count >= grupa && !praznaGrupa && !tovarneJedinice)
            {
                double? TlZbir(Func<ZapisTl, double?> f) { var g = SaMasama(gr[grupa - 1]); return g.Any(z => f(z) > 0) ? g.Sum(z => f(z) ?? 0) : (double?)null; }
                var tlMase = new Dictionary<string, double?> { ["Neto"] = TlZbir(z => z.Neto), ["Tara"] = TlZbir(z => z.Tara), ["Bruto"] = TlZbir(z => z.Bruto) };
                var uklonjeno = new List<string>();
                foreach (var kol in new[] { "Neto", "Tara", "Bruto" })
                {
                    if (!(p.V.TryGetValue(kol + g0, out var sv0) && sv0 is decimal sd && sd > 0)) continue;
                    var kg = (double)sd * 1000;
                    bool Isto(double? a) => a > 0 && Math.Abs(a.Value - kg) <= 0.001 * kg;
                    var druga = tlMase.Where(kv => kv.Key != kol && Isto(kv.Value)).Select(kv => kv.Key).FirstOrDefault();
                    if (druga == null || Isto(tlMase[kol])) continue;
                    // v3.0 (LDC8): vrednost iz tovarnog lista (ako postoji) vraća se u posao – ispravlja i raniju pogrešnu kolonu istog spiska
                    if (tlMase[kol] > 0)
                    {
                        p.V[kol + g0] = PosaoIzDokumenata.Tone(tlMase[kol].Value);
                        var po = p.Poreklo.FirstOrDefault(x => x.Kolona == kol + g0);
                        if (po != null) { po.Vrednost = p.V[kol + g0]; po.Rubrika = "r25/r21"; po.Tekst = "tovarni list (kolona spiska pogrešno pročitana: " + (kg / 1000).ToString("N3", CultureInfo.GetCultureInfo("sr-Latn-RS")) + " t = " + druga.ToLowerInvariant() + ")"; }
                    }
                    else p.V.Remove(kol + g0);
                    uklonjeno.Add(kol.ToLowerInvariant() + " sa spiska " + (kg / 1000).ToString("N3", CultureInfo.GetCultureInfo("sr-Latn-RS")) + " t = " + druga.ToLowerInvariant() + " iz tovarnog lista");
                }
                if (uklonjeno.Count > 0)
                {
                    // vrednosti izračunate iz pogrešne kolone („bruto izračunat (neto + tara)“) se takođe ne upisuju
                    foreach (var po in p.Poreklo.Where(x => x.Kolona.EndsWith(g0) && (x.Tekst ?? "").Contains("izračunat")).ToList()) p.V.Remove(po.Kolona);
                    var t = "Spisak kola: proveriti kolone spiska – " + string.Join("; ", uklonjeno) + " (sa spiska nije upisano; ostaje vrednost iz tovarnog lista)";
                    p.Napomene.Add(t);
                    Istorija(jobId, tid, null, null, null, dokId, razlog, PodaciPosla.Skrati(t, 400));
                }
            }
            // neto r25 ↔ spisak > 1 % (5.1): interna napomena u poreklu i istoriji
            var r25 = gr.Count >= grupa ? gr[grupa - 1].Where(z => z.Neto.HasValue).Sum(z => z.Neto.Value) : 0;
            // v3.2.5 (D, odluka korisnika 27.11., 1734 FORTRACK: CUV/prazna kola, spisak GG056_empty.xls sa kolonom „neto“ 30,66 t – ostatak u neočišćenim kolima):
            // grupa je po tovarnom listu prazna – neto 0, bruto = tara; neto sa spiska se ne upisuje ni posredno kroz bruto, uz INTERNO
            var tlPrazna = gr.Count >= grupa && gr[grupa - 1].Count > 0 && gr[grupa - 1].All(z => z.Prazna);
            if (tlPrazna && s.Kola.Any(k => k.NetoKg > 0) && !s.Kola.All(k => k.Prazna))
            {
                var netoSp = s.Kola.Sum(k => k.NetoKg ?? 0);
                p.V.Remove("Neto" + g0); p.Poreklo.RemoveAll(x => x.Kolona == "Neto" + g0);
                if (p.V.TryGetValue("Tara" + g0, out var tP) && tP is decimal tpd && tpd > 0)
                {
                    p.V["Bruto" + g0] = tpd; p.Poreklo.RemoveAll(x => x.Kolona == "Bruto" + g0);
                    p.Postavi("Bruto" + g0, tpd, "prazna kola: bruto = tara sa spiska", "spisak", 90, "", "");
                }
                else { p.V.Remove("Bruto" + g0); p.Poreklo.RemoveAll(x => x.Kolona == "Bruto" + g0); }
                var t = PraznaSaNetomNaSpisku(netoSp);
                p.Napomene.Add(t); ishod.Interno.Add("Posao " + jobId + " – " + t);
                Istorija(jobId, tid, null, null, null, dokId, razlog, PodaciPosla.Skrati(t, 400));
            }
            // v3.2.5 (E2): prazna kola – tara spiska i masa iz r25 (tara) se razlikuju više od 1 % → INTERNO (kada se slažu – bez napomene)
            if (praznaGrupa && p.V.TryGetValue("Tara" + g0, out var tsp) && tsp is decimal tsd && tsd > 0)
            {
                var g25 = SaMasama(gr[grupa - 1]);
                var tara25 = g25.Sum(z => z.Tara > 0 ? z.Tara.Value : z.Bruto > 0 ? z.Bruto.Value : z.Neto ?? 0);
                if (tara25 > 0 && !TaraPraznihSeSlaze((double)tsd * 1000, tara25))
                {
                    var sr = CultureInfo.GetCultureInfo("sr-Latn-RS");
                    var t = "Prazna kola: tara sa spiska " + tsd.ToString("N3", sr) + " t, masa iz tovarnog lista (r25, tara) " + (tara25 / 1000).ToString("N3", sr) + " t – upisan spisak, proveriti";
                    // v3.3.5 (C3, arhiva UID 732 – GG055+GG057: zahtev za OM sa taron polovine kola, 321,95 umesto 644,39): spisak zahteva za OM nije
                    // izvor masa – tara i bruto ostaju iz tovarnog lista
                    var imeT = Skalar("SELECT d.ImeFajla FROM planiranje.tmpTeretnica t JOIN planiranje.tmpDokument d ON d.ID = t.DokumentID WHERE t.ID = @t", "@t", tid) as string;
                    if (JeZahtevZaOm(System.IO.Path.GetFileNameWithoutExtension(imeT ?? "")))
                    {
                        foreach (var mk in new[] { "Tara" + g0, "Bruto" + g0, "Neto" + g0 }) { p.V.Remove(mk); p.Poreklo.RemoveAll(x => x.Kolona == mk); }
                        t = "Prazna kola: tara sa zahteva za OM („" + imeT + "“) " + tsd.ToString("N3", sr) + " t ≠ tovarni list " + (tara25 / 1000).ToString("N3", sr) + " t – zahtev za OM nije izvor masa, ostaje tovarni list; proveriti";
                    }
                    p.Napomene.Add(t); ishod.Interno.Add("Posao " + jobId + " – " + t);
                }
            }
            // v3.0.1 (3.2): spisak nije usklađen sam sa sobom – mase sa spiska nisu upisane (ostaju iz r25), INTERNO „spisak – proveriti kolone“
            if (p.SpisakNeuskladjen) foreach (var x in p.Napomene.Where(x => x.StartsWith("Spisak kola – proveriti kolone", StringComparison.Ordinal))) ishod.Interno.Add(x);
            // v3.0.1 (3.2, amonijak UID 259: spisak „neto 1 630,5“ bez tare i bruta, r25 1 071,7 / 838,25 / 1 909,95): spisak samo sa netom ne
            // može da se proveri sam sa sobom – kada r25 ima sve tri mase usklađene (bruto = neto + tara ± 0,5 %) i razlikuje se > 5 %, važi r25
            // v3.1 (3.0.6 tačka 4.6, 1011 Coal 20 = Coal 17: spisak neto 1166,525 / tara 700,62, bez bruta; r25 1706,479 / 719,06 / 2425,539): i spisak sa
            // netom i tarom, ali BEZ pročitanog bruta, ne može da se proveri sam sa sobom – važi isto (r25 usklađen, neto se razlikuje > 5 % → r25, sve tri mase)
            var brutoSaSpiska = p.Poreklo.Any(x => x.Kolona == "Bruto" + g0 && !(x.Tekst ?? "").Contains("bruto izračunat"));
            if (!tovarneJedinice && gr.Count >= grupa && p.V.TryGetValue("Neto" + g0, out var nspS) && nspS is decimal nsS && nsS > 0
                && !(brutoSaSpiska && p.V.TryGetValue("Bruto" + g0, out var bsp) && bsp is decimal bsd && bsd > 0))
            {
                var g1 = SaMasama(gr[grupa - 1]);
                double? Z(Func<ZapisTl, double?> f) => g1.All(z => f(z) > 0) ? g1.Sum(z => f(z).Value) : (double?)null;
                var (n25, t25, b25) = (Z(z => z.Neto), Z(z => z.Tara), Z(z => z.Bruto));
                if (n25 > 0 && t25 > 0 && b25 > 0 && Math.Abs(b25.Value - (n25.Value + t25.Value)) <= 0.005 * b25.Value && Math.Abs((double)nsS * 1000 - n25.Value) > 0.05 * n25.Value)
                {
                    p.V["Neto" + g0] = PosaoIzDokumenata.Tone(n25.Value);
                    p.V["Tara" + g0] = PosaoIzDokumenata.Tone(t25.Value);
                    p.V["Bruto" + g0] = PosaoIzDokumenata.Tone(b25.Value);
                    var po = p.Poreklo.FirstOrDefault(x => x.Kolona == "Neto" + g0);
                    var sr0 = CultureInfo.GetCultureInfo("sr-Latn-RS");
                    foreach (var kol in new[] { "Tara", "Bruto" })
                    {
                        p.Poreklo.RemoveAll(x => x.Kolona == kol + g0);
                        p.Postavi(kol + g0, p.V[kol + g0], "r25 usklađen (spisak bez bruta ne može da se proveri)", "r25/r21", 90, "", "");
                    }
                    var t = "Spisak kola – proveriti kolone spiska: spisak ima neto " + nsS.ToString("N3", sr0) + " t bez pročitanog bruta, a r25 je usklađen (neto "
                            + (n25.Value / 1000).ToString("N3", sr0) + " + tara " + (t25.Value / 1000).ToString("N3", sr0) + " = bruto " + (b25.Value / 1000).ToString("N3", sr0) + " t) – upisan r25";
                    if (po != null) { po.Vrednost = p.V["Neto" + g0]; po.Rubrika = "r25/r21"; po.Tekst = t; }
                    ishod.Napomene.Add(t); ishod.Interno.Add(t);
                    Istorija(jobId, tid, null, null, null, dokId, razlog, PodaciPosla.Skrati(t, 400));
                }
            }
            // v3.0.1 (3.8): provera smisla – neto spiska < 1 % ili > 300 % od r25 → ne upisuje se. v3.0.2 (5.3): r25 je merilo samo kada je
            // usklađen sam sa sobom (bruto = neto + tara ± 0,5 %) ili nema sve tri mase – pogrešno pročitan r25 ne odbacuje ispravan spisak
            var r25Uskladjen = gr.Count < grupa || !(SaMasama(gr[grupa - 1]).All(z => z.Neto > 0 && z.Tara > 0 && z.Bruto > 0))
                               || Math.Abs(SaMasama(gr[grupa - 1]).Sum(z => z.Bruto.Value) - SaMasama(gr[grupa - 1]).Sum(z => z.Neto.Value + z.Tara.Value)) <= 0.005 * SaMasama(gr[grupa - 1]).Sum(z => z.Bruto.Value);
            // v3.3.8 (E5 / AU7, UID 1258 / 1319: r25 „011100 tons“ pročitano 11,1 t, spisak zatvoren na 1.100 / 495 / 1.595 t): spisak (CIT 23) usklađen sam sa sobom
            // (bruto sa spiska = neto + tara ± 0,5 %) je merodavan – r25 drugog reda veličine ga ne odbacuje; razlika ide u INTERNO (ne u upis)
            var spisakUskladjen = brutoSaSpiska && SpisakUskladjen(p.V.TryGetValue("Neto" + g0, out var un0) ? un0 : null, p.V.TryGetValue("Tara" + g0, out var ut0) ? ut0 : null,
                                                                   p.V.TryGetValue("Bruto" + g0, out var ub0) ? ub0 : null);
            if (spisakUskladjen && p.V.TryGetValue("Neto" + g0, out var nspR) && nspR is decimal nsR && nsR > 0 && r25 > 0 && RedVelicineR25((double)nsR * 1000, r25) is string rv)
            {
                var tR = "Posao " + jobId + ", grupa " + g0 + ": " + rv;
                ishod.Napomene.Add(tR); if (!ishod.Interno.Contains(tR)) ishod.Interno.Add(tR);
                Istorija(jobId, tid, "Neto" + g0, null, null, dokId, razlog, PodaciPosla.Skrati(tR, 400));
            }
            if (p.V.TryGetValue("Neto" + g0, out var nsp0) && nsp0 is decimal ns0 && ns0 > 0
                && PosaoIzDokumenata.NesmislenNeto((double)ns0 * 1000, kolaSpisak, p.Grupe.Count > 0 && p.Grupe[Math.Min(grupa, p.Grupe.Count) - 1].prazna, r25 > 0 && r25Uskladjen && !spisakUskladjen ? r25 : (double?)null) is string bez)
            {
                p.V.Remove("Neto" + g0); p.Poreklo.RemoveAll(x => x.Kolona == "Neto" + g0);
                // v3.2.5 (D, 1734): bruto izračunat iz odbačenog neta (neto + tara) se takođe ne upisuje
                if (p.Poreklo.Any(x => x.Kolona == "Bruto" + g0 && (x.Tekst ?? "").Contains("izračunat"))) { p.V.Remove("Bruto" + g0); p.Poreklo.RemoveAll(x => x.Kolona == "Bruto" + g0); }
                var t = "Spisak kola: neto nije upisan – " + bez;
                ishod.Napomene.Add(t); ishod.Interno.Add(t);
                Istorija(jobId, tid, null, null, null, dokId, razlog, t);
            }
            // v3.2.5 (C, odluka korisnika 27.11., posao 1858 HER-SAD86: r25 1 021 627 kg, Wagenliste zaokruženo 1 021,5 t): spisak i r25 se razlikuju za manje od
            // 1 % – ostaje r25 (drugi dokument ne menja tačniju vrednost), bruto = neto r25 + tara sa spiska; INTERNO „spisak X t, r25 Y t“. Razlika > 1 % – kao do sada
            // (spisak ima prednost, 17.10); neverovatan r25 (van 1–300 %) ne odbacuje spisak (NesmislenNeto).
            // v3.3.5 (B2, odluka korisnika 2.12. – „CIT 23 je merodavniji i podaci se uzimaju sa njega“, J2: i kada je razlika ≤ 1 %): spisak (CIT 23) ostaje,
            // r25 služi samo za proveru – razlika do 1 % samo napomena; veća razlika ide INTERNO (ranije pravilo)
            if (p.V.TryGetValue("Neto" + g0, out var nspB) && nspB is decimal nsB && nsB > 0 && !prazanSpisak && OstajeR25((double)nsB * 1000, r25) && Math.Abs((double)nsB * 1000 - r25) > 0.5
                && !RazlikaMaseInterno((double)nsB * 1000, r25))
            {
                // v3.3.7 (K-MASA, 1.1.2): razlika do 0,5 % – samo napomena; veća razlika ide INTERNO (ispod, napMase)
                var srB = CultureInfo.GetCultureInfo("sr-Latn-RS");
                ishod.Napomene.Add("Posao " + jobId + ", grupa " + g0 + ": spisak (CIT 23) " + nsB.ToString("N3", srB) + " t, r25 " + (r25 / 1000).ToString("N3", srB) + " t (razlika do 0,5 %) – važi spisak (CIT 23)");
            }
            if (CitMerodavan == false && p.V.TryGetValue("Neto" + g0, out var nspC) && nspC is decimal nsC && nsC > 0 && !prazanSpisak && OstajeR25((double)nsC * 1000, r25))
            {
                var sr = CultureInfo.GetCultureInfo("sr-Latn-RS");
                p.V["Neto" + g0] = PosaoIzDokumenata.Tone(r25);
                var po = p.Poreklo.FirstOrDefault(x => x.Kolona == "Neto" + g0);
                var t = "Posao " + jobId + ", grupa " + g0 + ": spisak " + nsC.ToString("N3", sr) + " t, r25 " + (r25 / 1000).ToString("N3", sr) + " t (razlika manja od 1 %) – ostaje r25";
                if (po != null) { po.Vrednost = p.V["Neto" + g0]; po.Rubrika = "r25/r21"; po.Tekst = t; }
                if (p.V.TryGetValue("Tara" + g0, out var tC) && tC is decimal tc && tc > 0)
                {
                    p.V["Bruto" + g0] = PosaoIzDokumenata.Tone(r25 + (double)tc * 1000);
                    p.Poreklo.RemoveAll(x => x.Kolona == "Bruto" + g0);
                    p.Postavi("Bruto" + g0, p.V["Bruto" + g0], "izračunato: neto r25 + tara sa spiska", "izračunato", 90, "", "");
                }
                else if (p.V.ContainsKey("Bruto" + g0)) { p.V.Remove("Bruto" + g0); p.Poreklo.RemoveAll(x => x.Kolona == "Bruto" + g0); }
                ishod.Interno.Add(t); ishod.Napomene.Add(t);
                Istorija(jobId, tid, null, null, null, dokId, razlog, PodaciPosla.Skrati(t, 400));
            }
            // v3.2.7 (E1, posao 2157: „Duzina2 411,4 → 410 (SPISAK_KOLA)“): dužina iz drugog dokumenta – isto pravilo kao za masu: razlika ispod 1 % ne menja prvu
            // (upisanu) vrednost; veća razlika – spisak se upisuje uz INTERNO
            if (DuzinaSaSpiska(stari, p.V, Convert.ToInt32(g0)) is (string tekstD, bool zadrzi))
            {
                if (zadrzi) { p.V["Duzina" + g0] = stari["Duzina" + g0]; p.Poreklo.RemoveAll(x => x.Kolona == "Duzina" + g0); ishod.Napomene.Add("Posao " + jobId + ", grupa " + g0 + ": " + tekstD); }
                else { ishod.Interno.Add("Posao " + jobId + ", grupa " + g0 + ": " + tekstD); ishod.Napomene.Add("Posao " + jobId + ", grupa " + g0 + ": " + tekstD); }
                Istorija(jobId, tid, "Duzina" + g0, null, null, dokId, razlog, PodaciPosla.Skrati(tekstD, 400));
            }
            string napMase = null;
            // v3.3.7 (K-MASA, pravilo 1.1.2 – 8.12.): prag 0,5 % (ranije 1 %) i razlika ide INTERNO sa obe vrednosti; upisuje se CIT 23 (spisak)
            if (p.V.TryGetValue("Neto" + g0, out var nsp) && nsp is decimal ns && ns > 0 && !prazanSpisak && !(tovarneJedinice && !(s.NetoRobeKg > 0)) && RazlikaMaseInterno(s.NetoRobeKg > 0 ? s.NetoRobeKg.Value : (double)ns * 1000, r25))
            {
                var sr = CultureInfo.GetCultureInfo("sr-Latn-RS");
                napMase = "r25 i spisak se razlikuju za više od 0,5 %: neto u tovarnom listu (r25) " + (r25 / 1000).ToString("N3", sr) + " t" + (r25Uskladjen ? "" : " (r25 nije usklađen sam sa sobom)") + ", spisak kola (CIT 23) " + (s.NetoRobeKg > 0 ? "čista roba " + (s.NetoRobeKg.Value / 1000).ToString("N3", sr) : ns.ToString("N3", sr)) + " t – upisan spisak (CIT 23)";
                ishod.Napomene.Add(napMase);
                var napI = "Posao " + jobId + ", grupa " + g0 + ": " + napMase;
                if (!ishod.Interno.Contains(napI)) ishod.Interno.Add(napI);
                var po = p.Poreklo.FirstOrDefault(x => x.Kolona == "Neto" + g0);
                if (po != null) po.Kandidati = napMase;
            }
            foreach (var x in p.Napomene) ishod.Napomene.Add(x);
            // v3.2.3 (A4): neverovatna masa po kolima sa spiska se ne upisuje
            MasePoKolima(p, stari, grupa, prazanSpisak, jobId, ishod, "spisak kola (teretnica " + tid + ")");
            var promene = Uporedi(stari, p.V, PosaoIzDokumenata.KoloneSpiska);
            if (nap != null && !promene.Contains("BrojKola" + g0)) Istorija(jobId, tid, "BrojKola" + g0, kolaCim.ToString(), kolaSpisak.ToString(), dokId, razlog, nap);
            if (napMase != null && !promene.Contains("Neto" + g0)) Istorija(jobId, tid, "Neto" + g0, null, null, dokId, razlog, napMase);
            GranicaSaSpiska(jobId, s, dokId, stari);
            PrevoznikSaSpiska(jobId, s, dokId, stari);
            // v3.3.2 (C4, 2451: r25 571,440 / 2.062,290, spisak 571,450 / 2.062,300): masa grupe iz tovarnog lista ostaje kada se spisak razlikuje manje od 1 %
            // (samo natovarena kola – kod praznih kola (CUV) tara sa spiska ima prednost nad r25, odluka 3.3.0 F6: GG054/GG055)
            // v3.3.5 (B2, odluka 2.12. – CIT 23 merodavan i kada je razlika ≤ 1 %): pravilo se više ne primenjuje (HER-SAD82: neto 948,215 iz r25 uz bruto 1.578,5 sa spiska)
            foreach (var mk in new[] { "Neto", "Tara", "Bruto" }.Select(x => x + g0).Where(x => CitMerodavan != true && !prazanSpisak && promene.Contains(x)).ToList())
                if (stari.TryGetValue(mk, out var sm0) && sm0 != null && !(sm0 is DBNull) && Convert.ToDecimal(sm0) > 0 && p.V.TryGetValue(mk, out var nm0) && nm0 is decimal nmd && nmd > 0
                    && Math.Abs(nmd - Convert.ToDecimal(sm0)) < 0.01m * Convert.ToDecimal(sm0))
                    promene.Remove(mk);
            // v3.3.2 (C2, 2451: Tara1 571,45 sa spiska uz neto 752,6 i bruto 1.036,18): stroga invarijanta mase i za mase sa spiska – kada posle izmene
            // bruto ≠ neto + tara, nijedna masa grupe se ne upisuje (ni samo tara), uz INTERNO
            var zastitaS = ZastitaKolaIMasa(stari, p.V, promene, gx => KolaAktivneTeretnice(jobId, gx), gx => StavkiAktivnihTeretnica(jobId, gx)).ToList();
            if (zastitaS.Count > 0) ishod.ZabeleziZaustavljeno(jobId, zastitaS, "spisak kola, teretnica " + tid);
            foreach (var (kol, zasto) in zastitaS)
            {
                if (!promene.Remove(kol)) continue;
                Istorija(jobId, tid, kol, Tekst(stari.TryGetValue(kol, out var s0) ? s0 : null), Tekst(p.V[kol]), dokId, razlog, PodaciPosla.Skrati("nije upisano: " + zasto, 400));
                var poruka = "Posao " + jobId + ": " + zasto + " – mase sa spiska nisu upisane, ostaju ranije vrednosti; proveriti.";
                if (!ishod.Interno.Contains(poruka)) ishod.Interno.Add(poruka);
            }
            // v3.3.11 (K5b): „ostaju ranije vrednosti“ samo kada su ranije mase dosledne – inače polja prazna + INTERNO
            IsprazniLoseMase(jobId, stari, p, zastitaS, rucno, dokId, razlog, ishod);
            if (promene.Count == 0) return;
            foreach (var po in p.Poreklo) if (po.Rubrika != "istorija") po.Rubrika = "spisak";
            PrimeniPromene(jobId, stari, p, promene, rucno, dokId, razlog, null);
            ishod.OznaciIzmenjen(jobId);
            foreach (var (kol, tekst) in new[] { ("BrojKola" + g0, nap), ("Neto" + g0, napMase) })
                if (tekst != null && promene.Contains(kol))
                    Izvrsi("UPDATE planiranje.tmpJobsIstorija SET Napomena = @n WHERE ID = (SELECT MAX(ID) FROM planiranje.tmpJobsIstorija WHERE JobID = @j AND Kolona = @k)", "@n", PodaciPosla.Skrati(tekst, 400), "@j", jobId, "@k", kol);
        }

        /// <summary>
        /// v3.1 (3.0.6 tačka 4.14): naziv i adresa iz teksta polja CIT 7 – prvi redovi koji nisu natpis obrasca („Primalac / Empfänger / Consignee“,
        /// „(ime, adresa)“, ćirilični natpisi) ni OCR šum; najviše 3 reda i 150 znakova. null ako ništa ne ostane.
        /// </summary>
        internal static string NazivIAdresa(string tekst)
        {
            if (string.IsNullOrWhiteSpace(tekst)) return null;
            var redovi = Regex.Split(tekst, @"\r?\n|,\s*(?=\p{Lu})").Select(x => Regex.Replace(x, @"\s+", " ").Trim(' ', ',', ';', '|', '/'))
                .Where(x => x.Length >= 3)
                .Where(x => !Regex.IsMatch(x, @"(?i)\b(primalac|прималац|empf[äa]nger|consignee|destinataire|destinatario|name|anschrift|adresa|address|adresse|naziv|ime)\b") || Regex.Matches(x, @"\p{L}{3,}").Count >= 4)
                .Where(x => !Regex.IsMatch(x, @"[Ѐ-ӿ]{3,}") || !Regex.IsMatch(x, @"[A-Za-z]{3,}"))
                .Where(x => Regex.Matches(x, @"[\p{L}\d]").Count >= 0.6 * x.Replace(" ", "").Length)
                .Take(3).ToList();
            if (redovi.Count == 0) return null;
            var t = string.Join(", ", redovi);
            return t.Length <= 150 ? t : t.Substring(0, 149) + "…";
        }

        /// <summary>
        /// v2.9.1 (5.3): PreuzimaOd sa spiska voza („CER Hungary Zrt. UIC: 3085“) kada ga posao nema (KP nije u r57), a voz se završava u
        /// Srbiji – po nazivu (UIC sa spiska samo za potvrdu); pouzdanost najviše 60, napomena u poreklu.
        /// </summary>
        private void PrevoznikSaSpiska(int jobId, SpisakKola s, int? dokId, Dictionary<string, object> stari)
        {
            if (Environment.GetEnvironmentVariable("CIMPROVERA_DBG") == "1") Console.Error.WriteLine("[dbg prevoznik spiska] " + string.Join(" | ", s.Prevoznici) + " ; PreuzimaOd=" + stari["PreuzimaOdID"] + " ; Uputna=" + stari["UputnaID"]);
            if (s.Prevoznici.Count == 0 || stari["PreuzimaOdID"] != null) return;
            if (!(stari["UputnaID"] is int u) || pk.DrzavaStanice(u) != "SRB") return;
            foreach (var t in s.Prevoznici)
            {
                var naziv = Regex.Replace(t.Split('\n')[0], @"(?i)\bUIC\s*:?\s*\d{4}.*$", "").Trim(' ', ',', ';', '-');
                var g = pk.Partner(naziv, null, null, "prevoznik");
                if (!g.Id.HasValue) continue;
                g.Pouzdanost = Math.Min(60, g.Pouzdanost);
                g.Napomena = (g.Napomena + "; izvedeno: KP nije u r57 – prevoznik sa spiska voza").Trim(' ', ';');
                g.Tekst = PodaciPosla.Skrati(t, 400);
                var p = new PodaciPosla(); p.Postavi("PreuzimaOdID", g, "spisak voza (izvedeno)", "");
                PrimeniPromene(jobId, stari, p, new List<string> { "PreuzimaOdID" }, Kolona("SELECT Kolona FROM planiranje.tmpJobsPolje WHERE JobID = @id AND TeretnicaID IS NULL AND RucnoIzmenjeno = 1", "@id", jobId), dokId, "SPISAK_KOLA", null);
                return;
            }
        }

        /// <summary>Granični prelaz sa spiska (prelazni put) za Stanica1 (ulaz) ili Stanica3 (izlaz) kada posao nema pouzdan prelaz (pouzdanost ≤ 60).</summary>
        /// <summary>
        /// v3.2.1 (tačka 5, Zmajevo): grupa 2 = povratak praznih kola samo sa spiskom (bez tovarnog lista) – Stanica3 (izlazna granica) sa spiska
        /// (prelazni put, uputna sa spiska); kada je spisak nema – isti granični prelaz kao dolazak natovarenog voza (Stanica1 iz r13 grupe 1), uz INTERNO.
        /// </summary>
        private void GranicaPovratkaPraznih(int jobId, SpisakKola s, int? dokId, IshodUpisa ishod)
        {
            var stari = Red("SELECT * FROM planiranje.tmpJobs WHERE ID = @id", "@id", jobId);
            if (stari["Stanica3ID"] is int) return;
            Pogodak g = null; string izvor = null;
            foreach (var (t, opis) in new[] { (s.PrelazniPut, "spisak kola – prelazni put"), (s.UputnaTekst, "spisak kola – uputna") })
            {
                if (string.IsNullOrWhiteSpace(t)) continue;
                var kand = pk.Granica(t);
                if (kand.Id.HasValue && pk.JeGranicna(kand.Id.Value) && pk.DrzavaStanice(kand.Id.Value) == "SRB") { g = kand; izvor = opis + ": " + t; break; }
            }
            var pretpostavka = false;
            if (g == null && stari["Stanica1ID"] is int s1 && pk.JeGranicna(s1))
            {
                g = new Pogodak { Id = s1, Pouzdanost = 70 };
                izvor = "povratak praznih kola istim graničnim prelazom kao dolazak (Stanica1 grupe 1, " + MestoStanice(s1) + ")";
                pretpostavka = true;
            }
            if (g == null) return;
            g.Tekst = izvor;
            var p = new PodaciPosla(); p.Postavi("Stanica3ID", g, izvor, "spisak");
            PrimeniPromene(jobId, stari, p, new List<string> { "Stanica3ID" }, Kolona("SELECT Kolona FROM planiranje.tmpJobsPolje WHERE JobID = @id AND TeretnicaID IS NULL AND RucnoIzmenjeno = 1", "@id", jobId), dokId, "SPISAK_KOLA", null);
            if (pretpostavka) ishod.Interno.Add("Posao " + jobId + ", grupa 2 (prazna kola, samo spisak): Stanica3 = " + MestoStanice(g.Id) + " – pretpostavljen povratak istim prelazom kao dolazak; proveriti.");
        }

        private void GranicaSaSpiska(int jobId, SpisakKola s, int? dokId, Dictionary<string, object> stari)
        {
            if (string.IsNullOrWhiteSpace(s.PrelazniPut)) return;
            var g = pk.Granica(s.PrelazniPut);
            if (!g.Id.HasValue) return;
            var polazi = stari["OtpravnaID"] is int o && pk.DrzavaStanice(o) == "SRB";
            var kol = polazi ? "Stanica3ID" : "Stanica1ID";
            var pouzd = Skalar("SELECT Pouzdanost FROM planiranje.tmpJobsPolje WHERE JobID = @j AND TeretnicaID IS NULL AND Kolona = @k", "@j", jobId, "@k", kol);
            if (stari[kol] != null && pouzd != null && Convert.ToInt32(pouzd) > 60) return;
            if (stari[kol] is int st && st == g.Id.Value) return;
            g.Tekst = "spisak kola – prelazni put: " + s.PrelazniPut;
            var p = new PodaciPosla(); p.Postavi(kol, g, "spisak (prelazni put)", "");
            PrimeniPromene(jobId, stari, p, new List<string> { kol }, Kolona("SELECT Kolona FROM planiranje.tmpJobsPolje WHERE JobID = @id AND TeretnicaID IS NULL AND RucnoIzmenjeno = 1", "@id", jobId), dokId, "SPISAK_KOLA", null);
        }
    }
}
