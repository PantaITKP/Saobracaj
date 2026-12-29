using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Saobracaj.Common
{
    // „Prebaci u najavu“ sa teretnicom (PROMPT_PrebaciUNajavu_teretnica, 8.12.2026): pravila prenosa AKTIVNE tmp teretnice grupe posla
    // (planiranje.tmpTeretnica / tmpTeretnicaStavke) u dbo.Teretnica / dbo.TeretnicaStavke – bez baze i bez WinForms-a (testira se).
    // Upis radi NajavaIzTmpTeretnicaUpis postojećim procedurama forme frmTeretnica (dbo.InsertTeretnica, dbo.InsertTeretnicaStavka), u istoj
    // transakciji kao najava. Rezultat je isti kao ručni unos kroz frmTeretnica (pravila izvedena iz 652 ručno unete teretnice, 8.12.2026).
    //
    // MAPIRANJE tmp → dbo (polje tmp → polje dbo → pravilo):
    //  ZAGLAVLJE dbo.Teretnica (procedura InsertTeretnica)
    //   (nema)                       → BrojTeretnice („Voz broj“) → „0“ – tako ga korisnici upisuju (100 % ručnih teretnica)
    //   deo puta KP posla            → StanicaOd / StanicaDo      → dolazak: Stanica1 → Stanica2; odlazak: Stanica2 → Stanica3; tranzit / domaći: Stanica1 →
    //                                                                Stanica3 (isto pravilo kao agent, UpisUBazu.DeoPutaTeretnice); posao bez stanice →
    //                                                                tmpTeretnica.StanicaOd/Do; domaći bez granica → otpravna / uputna. DOPUNA 1: stanica se bira
    //                                                                direktno iz dbo.Stanice (NajavaIzTmpStanice: šifra sa dokumenta, naziv, praksa), iste kao
    //                                                                za najavu; bez sigurnog pogotka ostaje prazna i korisnik je bira u potvrdi (do tada nema upisa)
    //   = StanicaOd                  → StanicaPopisa              → kao u ručnim teretnicama (99 %)
    //   vreme prebacivanja           → VremeOd = VremeDo          → kao „Novi“ u frmTeretnica (oba DateTime.Now)
    //   ID nove najave               → BrojLista                  → poslednje 4 cifre ID najave (261795 → „1795“, 98 % ručnih)
    //   (nema)                       → Prijemna 0, Predajna 0, Prevozna 0, Carinska 1 („Komercijalna“), RN 0 – kao ručni unos; „Prijemnu“ kopiju korisnik pravi
    //                                                                dugmetom „Prekopiraj“ na frmTeretnica posle provere
    //   korisnik aplikacije          → Korisnik
    //  STAVKE dbo.TeretnicaStavke (procedura InsertTeretnicaStavka – redom kola tmp teretnice; procedura dodeljuje RB = MAX(RB) + 1 → RB 1…N)
    //   ID nove najave               → IDNajave
    //   (nema)                       → Uvrstena, Otkacena         → stanica bez naziva (dbo.stanice 1072) – vrednost koju forma upisuje kada se ne izabere
    //   tmp Otkacena ≠ 0             → (stavka se NE prenosi)     → otkačena kola nisu u vozu KP (agent ih ne broji); navode se u poruci
    //   BrojKola                     → BrojKola                   → „33854850210-7“; UIC kontrolna cifra mora biti ispravna (inače GREŠKA)
    //   Serija, BrojOsovina, Duzina, Tara, Neto (t, m) → isto      → jedinice kao forma (t, m); prazno → iz poslednje dbo stavke istih kola (kao frmTeretnica
    //                                                                pri unosu broja kola: Serija, osovine, dužina, tara), inače 0 / ''; iz ranije stavke samo
    //                                                                verovatno: osovine 2–12, dužina 5–40 m, tara 8–45 t (ostalo napomena „nije preuzeta“)
    //   P, RucKoc                    → P, RucKoc                  → tmp ih nema (0) → iz poslednje dbo stavke istih kola (frmTeretnica.VratiPodatkeKola), inače 0
    //   G, R, RR                     → G, R, RR                   → iz tmp (agent upisuje 0)
    //   VRNP (NHM)                   → VRNP
    //   deo puta (zaglavlje)         → Otpravna / Uputna          → StanicaOd / StanicaDo zaglavlja (95 % ručnih stavki)
    //   otpravna / uputna lista grupe → Izvozna / Uvozna          → kao Otpravna / Uputna najave (ručne: Izvozna = otpravna, Uvozna = uputna najave);
    //                                                                Uvozna po teretnici iz imena fajla spiska iste zemlje (3698: Sindos / Thriasio) – proveriti
    //   Reon, Primedba, Dokument (r62) → isto                     → prazno = '' (kao forma)
    //   RID (UN) + RIDBroj grupe („UN 2031 Kemler 85“) → RID      → obrazac „Kemler/UN“ („85/2031“, kao „268/1005“ u ručnim stavkama); bez Kemlera samo UN
    //  VEZA: planiranje.tmpTeretnica.TeretnicaID = dbo.Teretnica.ID, TeretnicaOtisak = otisak tmp teretnice u trenutku prenosa (OP_930).

    /// <summary>Stavka tmp teretnice (planiranje.tmpTeretnicaStavke).</summary>
    public sealed class TmpStavkaZaTeretnicu
    {
        public int ID;
        public int? RB;
        public string BrojKola = "", Serija, VRNP, Reon, Primedba, RID, Dokument;
        public decimal? BrojOsovina, Duzina, Tara, Neto, G, P, R, RR, RucKoc;
        public int? Otkacena;
        /// <summary>v3.3.11 (K3, #136): uputna sa spiska za ova kola (tmpTeretnicaStavke.Uvozna, OP_Stanice); null = uputna grupe.</summary>
        public int? Uvozna;
        public bool JeOtkacena => Otkacena.HasValue && Otkacena.Value != 0;
    }

    /// <summary>Tmp teretnica (planiranje.tmpTeretnica) sa stavkama i vezom ka dbo.Teretnica (OP_930).</summary>
    public sealed class TmpTeretnicaZaNajavu
    {
        public int ID;
        public int? Grupa;
        public bool Zamenjena;
        public int? ZamenjenaTeretnicaID;
        public int? StanicaOd, StanicaDo;
        public string BrojTeretnice;
        /// <summary>dbo.Teretnica.ID upisana iz ove tmp teretnice (NULL = nije prebačena).</summary>
        public int? TeretnicaID;
        /// <summary>Otisak tmp teretnice u trenutku prenosa (za oznaku „promenjena posle prebacivanja“).</summary>
        public string TeretnicaOtisak;
        public List<TmpStavkaZaTeretnicu> Stavke = new List<TmpStavkaZaTeretnicu>();
        /// <summary>Dopuna 1: imena fajlova dokumenata ove teretnice (tmpDokument) – uputna po teretnici („12.06_SINDOS..xls“).</summary>
        public List<string> Fajlovi = new List<string>();
    }

    /// <summary>Poslednja dbo stavka istih kola (frmTeretnica.VratiPodatkeKola: Serija, BrojOsovina, Duzina, Tara, P, RucKoc).</summary>
    public sealed class RanijaKola
    {
        public int TeretnicaID;
        public string Serija = "";
        public decimal BrojOsovina, Duzina, Tara, P, RucKoc;
    }

    /// <summary>Jedna stavka za dbo.InsertTeretnicaStavka – svi parametri (IDNajave se postavlja pri upisu).</summary>
    public sealed class StavkaTeretnice
    {
        public int TmpStavkaID, RB;
        public int Uvrstena, Otkacena;
        public string BrojKola = "", Serija = "";
        public decimal BrojOsovina, Duzina, Tara, Neto, G, P, R, RR, RucKoc;
        public string VRNP = "";
        public int Otpravna, Uputna;
        public string Reon = "", Primedba = "";
        public int Uvozna, Izvozna;
        public string RID = "", Dokument = "";
        /// <summary>Polja preuzeta iz ranije dbo teretnice istih kola (kao frmTeretnica pri unosu broja kola).</summary>
        public List<string> IzRanije = new List<string>();
        /// <summary>Neverovatne vrednosti iz ranije teretnice koje nisu preuzete (npr. „dužina 2030“).</summary>
        public List<string> Odbaceno = new List<string>();
    }

    /// <summary>Jedna dbo teretnica iz jedne aktivne tmp teretnice grupe.</summary>
    public sealed class PredlogTeretnice
    {
        public int TmpTeretnicaID, JobID, Grupa;
        public string BrojTeretnice = "0";
        public int StanicaOd, StanicaDo, StanicaPopisa;
        public string NazivOd = "", NazivDo = "";
        public DateTime VremeOd, VremeDo;
        public int Prijemna, Predajna, Prevozna, RN, Carinska = 1;
        public string Korisnik = "";
        public List<StavkaTeretnice> Stavke = new List<StavkaTeretnice>();
        /// <summary>Otkačena kola (tmp Otkacena ≠ 0) – ne prenose se.</summary>
        public List<string> OtkacenaKola = new List<string>();
        public string Otisak = "";
        /// <summary>Greške zbog kojih se ništa ne upisuje (ni najava).</summary>
        public List<string> Greske = new List<string>();
        /// <summary>Dopuna 1: stanice koje nisu izabrane iz dbo.Stanice – nije greška posla; korisnik ih bira u potvrdi, do tada nema upisa.</summary>
        public List<string> NedostajuStanice = new List<string>();
        /// <summary>„Od 225 Niš ranžirna (dokument – šifra), Do 1365 Prijepolje gr. (naziv), …“ – poruka i istorija.</summary>
        public string OpisStanica = "";
        /// <summary>Napomene za poruku posle upisa (polja iz ranije teretnice, RID, odsečeni tekst…).</summary>
        public List<string> Napomene = new List<string>();
        public string Opis => "tmp teretnica " + TmpTeretnicaID + " (" + Stavke.Count + " kola" + (NazivOd.Length > 0 || NazivDo.Length > 0 ? ", " + NazivOd + " → " + NazivDo : "") + ")";
    }

    /// <summary>Teretnice jedne grupe posla: šta se prenosi, šta je već preneto, greške i upozorenja.</summary>
    public sealed class TeretniceGrupe
    {
        public int JobID, Grupa;
        public List<PredlogTeretnice> Predlozi = new List<PredlogTeretnice>();
        /// <summary>Aktivne tmp teretnice grupe koje su već prebačene: tmp ID → dbo.Teretnica.ID.</summary>
        public Dictionary<int, int> VecPrebacene = new Dictionary<int, int>();
        /// <summary>Upozorenja – korisnik može da nastavi (broj kola, otkačena kola).</summary>
        public List<string> Upozorenja = new List<string>();
        /// <summary>Kada grupa nema teretnicu: „teretnica nije prebačena – nema je u poslu“.</summary>
        public string BezTeretnice = "";
        public List<string> Greske => Predlozi.SelectMany(p => p.Greske.Select(g => (Predlozi.Count > 1 ? "tmp teretnica " + p.TmpTeretnicaID + ": " : "") + g)).ToList();
        public List<string> NedostajuStanice => Predlozi.SelectMany(p => p.NedostajuStanice.Select(g => (Predlozi.Count > 1 ? "tmp teretnica " + p.TmpTeretnicaID + ": " : "") + g)).ToList();
        public bool MozeUpis => Greske.Count == 0 && NedostajuStanice.Count == 0;
    }

    public static class NajavaIzTmpTeretnica
    {
        public const string BrojTeretniceForme = "0";
        public const int MaxBrojKola = 20, MaxSerija = 20, MaxVrnp = 20, MaxReon = 20, MaxPrimedba = 50, MaxRid = 30, MaxDokument = 20, MaxKorisnik = 50;
        /// <summary>Granica za proveru jedinica: teretnica je u tonama (tara kola 8–45 t, neto do ~ 110 t).</summary>
        public const decimal MaxTaraT = 60m, MaxNetoT = 150m;
        /// <summary>Granice za vrednosti iz ranije dbo teretnice (ručni unos ima greške kucanja).</summary>
        public const decimal MinDuzinaM = 5m, MaxDuzinaM = 40m, MinTaraRanijaT = 8m, MaxTaraRanijaT = 45m;
        public const string BezTeretnicePoruka = "teretnica nije prebačena – nema je u poslu";

        // ---------------------------------------------------------------------------------------------------- broj kola (UIC)

        public static string Cifre(string s) => new string((s ?? "").Where(char.IsDigit).ToArray());

        /// <summary>Kontrolna cifra UIC (Luhn nad prvih 11 cifara; isto kao agent BrojKolaUic i frmTeretnica.txtBrojKola_Leave).</summary>
        public static bool UicIspravan(string broj)
        {
            string c = Cifre(broj);
            if (c.Length != 12) return false;
            int zbir = 0;
            for (int i = 0; i < 11; i++)
            {
                int d = c[i] - '0';
                int x = i % 2 == 0 ? d * 2 : d;
                zbir += x / 10 + x % 10;
            }
            return (10 - zbir % 10) % 10 == c[11] - '0';
        }

        /// <summary>„338548502107“ → „33854850210-7“ (zapis u dbo.TeretnicaStavke); drugo ostaje kako jeste.</summary>
        public static string ZaTeretnicu(string broj)
        {
            string c = Cifre(broj);
            return c.Length == 12 ? c.Substring(0, 11) + "-" + c.Substring(11) : (broj ?? "").Trim();
        }

        // ---------------------------------------------------------------------------------------------------- RID

        private static readonly Regex RidUn = new Regex(@"\bUN\s*(\d{4})\b", RegexOptions.IgnoreCase);
        private static readonly Regex RidKemler = new Regex(@"\bKemler\s*(X?\d{2,4})\b", RegexOptions.IgnoreCase);
        private static readonly Regex RidObrazac = new Regex(@"^\s*(X?\d{2,4})\s*/\s*(\d{4})\s*$", RegexOptions.IgnoreCase);

        /// <summary>RIDBroj grupe („UN 2031 Kemler 85“, „UN 1830 kl. 8 Kemler 80 PG II“) → (UN, Kemler); prazno kada ga nema.</summary>
        public static void RidGrupe(string ridBroj, out string un, out string kemler)
        {
            un = ""; kemler = "";
            string s = ridBroj ?? "";
            var m = RidUn.Match(s); if (m.Success) un = m.Groups[1].Value;
            m = RidKemler.Match(s); if (m.Success) kemler = m.Groups[1].Value.ToUpperInvariant();
            if (un.Length == 0) { m = RidObrazac.Match(s); if (m.Success) { kemler = m.Groups[1].Value.ToUpperInvariant(); un = m.Groups[2].Value; } }
        }

        /// <summary>
        /// RID stavke u obrascu forme „Kemler/UN“ („85/2031“): RID stavke („1005“ ili već „268/1005“), dopunjen Kemlerom iz RIDBroj grupe za isti UN;
        /// stavka bez RID-a dobija RID grupe (r21/r23 tovarnog lista važi za sva kola lista). Bez Kemlera ostaje samo UN.
        /// </summary>
        public static string RidStavke(string ridStavke, string ridBrojGrupe)
        {
            string un, kem;
            string st = (ridStavke ?? "").Trim();
            // v3.8.5 (A4): grupa sa više RID brojeva („85/2031;80/1824“) – stavka dobija samo svoj, a stavka bez RID-a ostaje prazna (ne zna se koji je njen)
            var grupa = RidSpisak.Razdvoji(ridBrojGrupe);
            if (grupa.Count > 1)
            {
                string unS = RidSpisak.UnBroj(st);
                ridBrojGrupe = unS.Length == 0 ? "" : grupa.FirstOrDefault(x => RidSpisak.UnBroj(x) == unS) ?? "";
            }
            RidGrupe(ridBrojGrupe, out un, out kem);
            if (st.Length > 0)
            {
                if (RidObrazac.IsMatch(st)) { var m = RidObrazac.Match(st); return m.Groups[1].Value.ToUpperInvariant() + "/" + m.Groups[2].Value; }
                string unSt = Regex.IsMatch(st, @"^\d{4}$") ? st : (RidUn.Match(st) is Match mu && mu.Success ? mu.Groups[1].Value : "");
                if (unSt.Length == 4) return unSt == un && kem.Length > 0 ? kem + "/" + unSt : unSt;
                return st;
            }
            if (un.Length == 0) return "";
            return kem.Length > 0 ? kem + "/" + un : un;
        }

        // ---------------------------------------------------------------------------------------------------- grupa i deo puta

        /// <summary>Grupa tmp teretnice; NULL (stari zapisi) → grupa koja je stigla (samo grupa 2 → 2), tranzit i domaći → 1 (kao agent).</summary>
        public static int GrupaTeretnice(TmpTeretnicaZaNajavu t, TmpPosaoZaNajavu p)
        {
            if (t.Grupa.HasValue && (t.Grupa.Value == 1 || t.Grupa.Value == 2)) return t.Grupa.Value;
            if (NajavaIzTmp.JeTranzit(p) || NajavaIzTmp.JeDomaci(p)) return 1;
            return p.Stanje(2) == "STIGLA" && p.Stanje(1) != "STIGLA" ? 2 : 1;
        }

        /// <summary>Aktivne (nezamenjene) tmp teretnice grupe, redom upisa.</summary>
        public static List<TmpTeretnicaZaNajavu> AktivneGrupe(TmpPosaoZaNajavu p, int g, IEnumerable<TmpTeretnicaZaNajavu> sve)
            => (sve ?? Enumerable.Empty<TmpTeretnicaZaNajavu>()).Where(t => !t.Zamenjena && GrupaTeretnice(t, p) == g).OrderBy(t => t.ID).ToList();

        /// <summary>Deo puta koji vozi KP za grupu (OP_Stanice): isto pravilo kao agent (UpisUBazu.DeoPutaTeretnice) nad trenutnim (i ručno ispravljenim) poslom.</summary>
        public static void DeoPuta(TmpPosaoZaNajavu p, int g, TmpTeretnicaZaNajavu t, out int? od, out int? @do)
        {
            bool tranzit = NajavaIzTmp.JeTranzit(p), domaci = NajavaIzTmp.JeDomaci(p);
            if (tranzit || domaci) { od = p.Stanica1ID; @do = p.Stanica3ID; }
            else if (g == 2) { od = p.Stanica2ID ?? p.Stanica1ID; @do = p.Stanica3ID; }
            else if (p.Stanica2ID.HasValue) { od = p.Stanica1ID; @do = p.Stanica2ID; }
            else { od = p.Stanica1ID; @do = p.Stanica3ID; }
            if (!od.HasValue && t != null) od = t.StanicaOd;
            if (!@do.HasValue && t != null) @do = t.StanicaDo;
            if (domaci) { if (!od.HasValue) od = p.OtpravnaID; if (!@do.HasValue) @do = p.UputnaID; }
        }

        /// <summary>Otpravna i uputna lista grupe (OP_Stanice) – iste kao Otpravna / Uputna najave (NajavaIzTmp.Predlog).</summary>
        public static void StaniceLista(TmpPosaoZaNajavu p, int g, out int? otp, out int? upt)
        {
            if (NajavaIzTmp.JeTranzit(p) || NajavaIzTmp.JeDomaci(p)) { otp = p.OtpravnaID; upt = p.UputnaID; }
            else if (g == 1) { otp = p.OtpravnaID; upt = p.Stanica2ID ?? p.UputnaID; }
            else { otp = p.Stanica2ID ?? p.OtpravnaID; upt = p.UputnaID; }
        }

        /// <summary>BrojLista kao u ručnim teretnicama: poslednje 4 cifre ID najave (261795 → „1795“).</summary>
        public static string BrojListaIzNajave(int najavaId)
        {
            string s = najavaId.ToString(CultureInfo.InvariantCulture);
            return s.Length <= 4 ? s : s.Substring(s.Length - 4);
        }

        // ---------------------------------------------------------------------------------------------------- otisak

        private static string D(decimal? d) => d.HasValue ? d.Value.ToString("0.###", CultureInfo.InvariantCulture) : "~";
        private static string T(string s) => (s ?? "").Trim();

        /// <summary>
        /// Otisak tmp teretnice (SHA-1 nad stanicama, grupom i svim stavkama redom RB): drugačiji otisak posle prebacivanja = agent je izmenio teretnicu
        /// (CIT 23, ispravka, otkačena kola…). Zamenjena teretnica i nova teretnica grupe se prepoznaju posebno.
        /// </summary>
        public static string Otisak(TmpTeretnicaZaNajavu t)
        {
            var sb = new StringBuilder();
            sb.Append(t.StanicaOd).Append('|').Append(t.StanicaDo).Append('|').Append(t.Grupa).Append('\n');
            foreach (var s in t.Stavke.OrderBy(x => x.RB ?? int.MaxValue).ThenBy(x => x.ID))
                sb.Append(s.RB).Append(';').Append(T(s.BrojKola)).Append(';').Append(T(s.Serija)).Append(';').Append(D(s.BrojOsovina)).Append(';').Append(D(s.Duzina)).Append(';')
                  .Append(D(s.Tara)).Append(';').Append(D(s.Neto)).Append(';').Append(D(s.P)).Append(';').Append(D(s.RucKoc)).Append(';').Append(T(s.VRNP)).Append(';')
                  .Append(T(s.RID)).Append(';').Append(T(s.Dokument)).Append(';').Append(T(s.Primedba)).Append(';').Append(s.JeOtkacena ? 1 : 0).Append('\n');
            using (var sha = SHA1.Create())
                return string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString())).Select(b => b.ToString("x2", CultureInfo.InvariantCulture)));
        }

        // ---------------------------------------------------------------------------------------------------- predlog

        private static string Skrati(string s, int max, string polje, List<string> napomene)
        {
            s = (s ?? "").Trim();
            if (s.Length <= max) return s;
            napomene?.Add(polje + " „" + s + "“ odsečeno na " + max + " znakova (dužina parametra procedure)");
            return s.Substring(0, max);
        }

        // Dopuna 1: stanica iz dbo.Stanice (NajavaIzTmpStanice); nije izabrana → NedostajuStanice (korisnik bira u potvrdi), ne prevod OP_Stanice.
        private static int? Stanica(IzborStanice iz, string polje, PredlogTeretnice pr, List<string> opis, out string naziv)
        {
            naziv = "";
            if (iz != null && iz.ID.HasValue)
            {
                naziv = iz.Opis;
                opis.Add(polje + " " + iz.Opisano);
                if (iz.Proveriti) pr.Napomene.Add(polje + ": " + iz.ID + " " + iz.Opis + " – " + iz.Obrazlozenje);
                return iz.ID.Value;
            }
            pr.NedostajuStanice.Add(polje + ": " + (iz == null ? "agent nije pronašao stanicu" : iz.Obrazlozenje) + " – izaberite stanicu u potvrdi");
            return null;
        }

        /// <summary>
        /// Teretnice grupe g za prenos (bez upisa): aktivne tmp teretnice koje još nisu prebačene → predlozi sa proverama; već prebačene → VecPrebacene.
        /// </summary>
        /// <param name="ranija">Broj kola („33854850210-7“) → poslednja dbo stavka istih kola (frmTeretnica.VratiPodatkeKola); može biti prazno.</param>
        /// <param name="praznaStanica">dbo.stanice bez naziva (1072) – Uvrstena / Otkacena kada se ne izaberu; null = nema je u šifarniku (GREŠKA).</param>
        /// <param name="stanice">Dopuna 1: stanice grupe iz dbo.Stanice (predlog + izbor korisnika); null = NajavaIzTmpStanice.Predlozi.</param>
        public static TeretniceGrupe Pripremi(TmpPosaoZaNajavu p, int g, IList<TmpTeretnicaZaNajavu> sve, SifarnikNajave s, IDictionary<string, RanijaKola> ranija,
            int? praznaStanica, string korisnik, DateTime sada, StaniceGrupe stanice = null)
        {
            var r = new TeretniceGrupe { JobID = p.ID, Grupa = g };
            var aktivne = AktivneGrupe(p, g, sve);
            if (aktivne.Count == 0) { r.BezTeretnice = BezTeretnicePoruka; return r; }
            foreach (var t in aktivne.Where(x => x.TeretnicaID.HasValue)) r.VecPrebacene[t.ID] = t.TeretnicaID.Value;
            string ridGrupe = g == 1 ? p.RIDBroj1 : p.RIDBroj2;
            var stg = stanice ?? NajavaIzTmpStanice.Predlozi(p, g, s, sve, !p.NajavaID(g).HasValue);
            var izIzv = stg.Slot(NajavaIzTmpStanice.SlotOtpravne(p, g));
            var izUvzGrupe = stg.Slot(NajavaIzTmpStanice.SlotUputne(p, g));
            string slotOd, slotDo;
            NajavaIzTmpStanice.DeoPutaSlotovi(p, g, aktivne.FirstOrDefault(x => !x.TeretnicaID.HasValue), out slotOd, out slotDo);
            int? otpGrupe, uptGrupe;
            StaniceLista(p, g, out otpGrupe, out uptGrupe);
            var uputnaStavke = new Dictionary<int, IzborStanice>();

            foreach (var t in aktivne.Where(x => !x.TeretnicaID.HasValue))
            {
                var pr = new PredlogTeretnice
                {
                    TmpTeretnicaID = t.ID, JobID = p.ID, Grupa = g, BrojTeretnice = BrojTeretniceForme, VremeOd = sada, VremeDo = sada,
                    Prijemna = 0, Predajna = 0, Prevozna = 0, RN = 0, Carinska = 1, Korisnik = Skrati(korisnik, MaxKorisnik, "Korisnik", null), Otisak = Otisak(t),
                };
                string nOd, nDo, nX;
                var opis = new List<string>();
                IzborStanice izUvz;
                if (!stg.UvoznaTeretnice.TryGetValue(t.ID, out izUvz)) izUvz = izUvzGrupe;
                int? sOd = Stanica(stg.Slot(slotOd), "Od", pr, opis, out nOd);
                int? sDo = Stanica(stg.Slot(slotDo), "Do", pr, opis, out nDo);
                int? izv = Stanica(izIzv, "Izvozna", pr, opis, out nX);
                int? uvz = Stanica(izUvz, "Uvozna", pr, opis, out nX);
                bool uvoznaTeretnice = stg.UvoznaTeretnice.ContainsKey(t.ID);
                pr.OpisStanica = string.Join(", ", opis);
                if (!praznaStanica.HasValue) pr.Greske.Add("u šifarniku stanica nema stanice bez naziva (Uvrštena / Otkačena kada se ne izaberu)");
                pr.StanicaOd = sOd ?? 0; pr.StanicaDo = sDo ?? 0; pr.StanicaPopisa = pr.StanicaOd;
                pr.NazivOd = nOd; pr.NazivDo = nDo;

                var vidjena = new HashSet<string>(StringComparer.Ordinal);
                var uputnaPoKolima = new List<string>();
                foreach (var st in t.Stavke.OrderBy(x => x.RB ?? int.MaxValue).ThenBy(x => x.ID))
                {
                    string broj = ZaTeretnicu(st.BrojKola);
                    if (st.JeOtkacena) { pr.OtkacenaKola.Add(broj); continue; }
                    if (!UicIspravan(broj)) pr.Greske.Add("kola „" + broj + "“ (RB " + st.RB + "): broj nema ispravnu UIC kontrolnu cifru");
                    if (!vidjena.Add(Cifre(broj))) pr.Greske.Add("kola „" + broj + "“ su dva puta u teretnici");
                    var x = new StavkaTeretnice
                    {
                        TmpStavkaID = st.ID, RB = pr.Stavke.Count + 1, Uvrstena = praznaStanica ?? 0, Otkacena = praznaStanica ?? 0,
                        BrojKola = Skrati(broj, MaxBrojKola, "Broj kola", pr.Napomene), Serija = Skrati(st.Serija, MaxSerija, "Serija", pr.Napomene),
                        BrojOsovina = st.BrojOsovina ?? 0m, Duzina = st.Duzina ?? 0m, Tara = st.Tara ?? 0m, Neto = st.Neto ?? 0m,
                        G = st.G ?? 0m, P = st.P ?? 0m, R = st.R ?? 0m, RR = st.RR ?? 0m, RucKoc = st.RucKoc ?? 0m,
                        VRNP = Skrati(st.VRNP, MaxVrnp, "VRNP", pr.Napomene), Otpravna = pr.StanicaOd, Uputna = pr.StanicaDo,
                        Reon = Skrati(st.Reon, MaxReon, "Reon", pr.Napomene), Primedba = Skrati(st.Primedba, MaxPrimedba, "Primedba", pr.Napomene),
                        Uvozna = uvz ?? 0, Izvozna = izv ?? 0,
                        RID = Skrati(RidStavke(st.RID, ridGrupe), MaxRid, "RID", pr.Napomene), Dokument = Skrati(st.Dokument, MaxDokument, "Dokument", pr.Napomene),
                    };
                    // v3.3.11 (K3, #136): uputna sa spiska ovih kola (drugi deo voza ide drugoj uputnoj) → Uvozna stavke; nije nađena u dbo.Stanice → uputna grupe + napomena.
                    // code-review: samo kada teretnica nema svoju Uvoznu (predlog ili izbor korisnika u potvrdi) – izbor korisnika se nikad ne menja po stavci
                    if (st.Uvozna.HasValue && st.Uvozna != uptGrupe && !uvoznaTeretnice)
                    {
                        IzborStanice izSt;
                        if (!uputnaStavke.TryGetValue(st.Uvozna.Value, out izSt))
                            uputnaStavke[st.Uvozna.Value] = izSt = NajavaIzTmpStanice.Izaberi(NajavaIzTmpStanice.Uputna, st.Uvozna,
                                new TmpPosaoZaNajavu { ID = p.ID, VrstaPosla = p.VrstaPosla, UputnaID = st.Uvozna, PoljaStanica = null }, s);
                        if (izSt != null && izSt.ID.HasValue) { x.Uvozna = izSt.ID.Value; uputnaPoKolima.Add(broj + " → " + izSt.Opis); }
                        else pr.Napomene.Add("kola „" + broj + "“: uputna sa spiska (OP " + st.Uvozna.Value + ") nije nađena u šifarniku stanica – upisana uputna grupe, proveriti");
                    }
                    // frmTeretnica.VratiPodatkeKola: pri unosu broja kola forma uzima Seriju, osovine, dužinu, taru, P i ručnu kočnicu iz poslednje stavke istih kola –
                    // ovde samo za polja koja tmp teretnica nema (podatak iz dokumenta ima prednost)
                    RanijaKola rk;
                    if (ranija != null && ranija.TryGetValue(broj, out rk) && rk != null)
                    {
                        if (x.Serija.Length == 0 && (rk.Serija ?? "").Trim().Length > 0) { x.Serija = Skrati(rk.Serija, MaxSerija, "Serija", null); x.IzRanije.Add("Serija"); }
                        // samo verovatne vrednosti (ručni unos ima greške kucanja, npr. dužina 2030): osovine 2–12, dužina 5–40 m, tara 8–45 t (pravila agenta)
                        if (x.BrojOsovina == 0m && rk.BrojOsovina > 0m)
                        { if (rk.BrojOsovina >= 2m && rk.BrojOsovina <= 12m) { x.BrojOsovina = rk.BrojOsovina; x.IzRanije.Add("osovine"); } else x.Odbaceno.Add("osovine " + rk.BrojOsovina.ToString("0.##", CultureInfo.InvariantCulture)); }
                        if (x.Duzina == 0m && rk.Duzina > 0m)
                        { if (rk.Duzina >= MinDuzinaM && rk.Duzina <= MaxDuzinaM) { x.Duzina = rk.Duzina; x.IzRanije.Add("dužina"); } else x.Odbaceno.Add("dužina " + rk.Duzina.ToString("0.##", CultureInfo.InvariantCulture)); }
                        if (x.Tara == 0m && rk.Tara > 0m)
                        { if (rk.Tara >= MinTaraRanijaT && rk.Tara <= MaxTaraRanijaT) { x.Tara = rk.Tara; x.IzRanije.Add("tara"); } else x.Odbaceno.Add("tara " + rk.Tara.ToString("0.###", CultureInfo.InvariantCulture)); }
                        if (x.P == 0m && rk.P > 0m) { x.P = rk.P; x.IzRanije.Add("P"); }
                        if (x.RucKoc == 0m && rk.RucKoc > 0m) { x.RucKoc = rk.RucKoc; x.IzRanije.Add("ručna kočnica"); }
                    }
                    // parametri procedure: Duzina, P, RucKoc decimal(18,2); Tara, Neto decimal(18,3) – predlog pokazuje ono što će biti upisano
                    x.Duzina = Math.Round(x.Duzina, 2, MidpointRounding.AwayFromZero);
                    x.P = Math.Round(x.P, 2, MidpointRounding.AwayFromZero);
                    x.RucKoc = Math.Round(x.RucKoc, 2, MidpointRounding.AwayFromZero);
                    x.Tara = Math.Round(x.Tara, 3, MidpointRounding.AwayFromZero);
                    x.Neto = Math.Round(x.Neto, 3, MidpointRounding.AwayFromZero);
                    if (x.Tara > MaxTaraT || x.Neto > MaxNetoT || x.Tara < 0m || x.Neto < 0m)
                        pr.Greske.Add("kola „" + broj + "“: tara " + x.Tara.ToString("0.###", CultureInfo.InvariantCulture) + " / neto " + x.Neto.ToString("0.###", CultureInfo.InvariantCulture) + " – teretnica je u tonama");
                    pr.Stavke.Add(x);
                }
                if (pr.Stavke.Count == 0) pr.Greske.Add("teretnica nema nijedna kola za prenos");
                if (uputnaPoKolima.Count > 0) pr.Napomene.Add("uputna po kolima sa spiska (#136): " + string.Join(", ", uputnaPoKolima) + " – Uvozna tih stavki, proveriti");
                var izRanije = pr.Stavke.Where(x => x.IzRanije.Count > 0).ToList();
                if (izRanije.Count > 0)
                    pr.Napomene.Add(izRanije.Count + " kola: " + string.Join(", ", izRanije.SelectMany(x => x.IzRanije).Distinct()) + " iz ranije teretnice istih kola (kao frmTeretnica pri unosu broja kola) – proveriti");
                var odbaceno = pr.Stavke.Where(x => x.Odbaceno.Count > 0).ToList();
                if (odbaceno.Count > 0)
                    pr.Napomene.Add("ranija teretnica, neverovatna vrednost – nije preuzeta (upisati ručno): " + string.Join("; ", odbaceno.Select(x => x.BrojKola + " " + string.Join(", ", x.Odbaceno))));
                if (pr.Stavke.Any(x => x.RID.Length > 0 && !x.RID.Contains("/"))) pr.Napomene.Add("RID bez Kemlerovog broja (samo UN) – dopuniti");
                r.Predlozi.Add(pr);
            }

            // duplikat kola u dve teretnice iste grupe
            var dupli = r.Predlozi.SelectMany(x => x.Stavke.Select(y => new { x, y })).GroupBy(z => Cifre(z.y.BrojKola)).Where(z => z.Select(q => q.x).Distinct().Count() > 1).ToList();
            foreach (var d in dupli)
                foreach (var pr in d.Select(q => q.x).Distinct()) pr.Greske.Add("kola „" + d.First().y.BrojKola + "“ su i u drugoj teretnici iste grupe");

            // broj stavki = broj kola grupe (upozorenje – korisnik može da nastavi)
            int? bk = g == 1 ? p.BrojKola1 : p.BrojKola2;
            int ukupno = r.Predlozi.Sum(x => x.Stavke.Count);
            int vecPreneto = aktivne.Where(x => x.TeretnicaID.HasValue).Sum(x => x.Stavke.Count(y => !y.JeOtkacena));
            if (r.Predlozi.Count > 0)
            {
                if (bk.HasValue && bk.Value != ukupno + vecPreneto)
                    r.Upozorenja.Add("broj kola grupe je " + bk.Value + ", a teretnic" + (r.Predlozi.Count > 1 ? "e imaju " : "a ima ") + (ukupno + vecPreneto) + " kola");
                else if (!bk.HasValue) r.Upozorenja.Add("broj kola grupe nije poznat – teretnica ima " + ukupno + " kola");
                var otk = r.Predlozi.SelectMany(x => x.OtkacenaKola).ToList();
                if (otk.Count > 0) r.Upozorenja.Add("otkačena kola se ne prenose: " + string.Join(", ", otk));
            }
            return r;
        }

        // ---------------------------------------------------------------------------------------------------- posle prebacivanja

        /// <summary>
        /// Oznaka „promenjena posle prebacivanja“: prebačena tmp teretnica je zamenjena novijom ili izmenjena (otisak), ili je grupa sa najavom dobila novu
        /// aktivnu teretnicu koja nije prebačena. dbo teretnica se nikad ne menja automatski. Prazno = nema promena.
        /// </summary>
        public static List<string> PromenePosle(TmpPosaoZaNajavu p, IList<TmpTeretnicaZaNajavu> sve)
        {
            var l = new List<string>();
            if (sve == null) return l;
            foreach (var t in sve.Where(x => x.TeretnicaID.HasValue).OrderBy(x => x.ID))
            {
                if (t.Zamenjena) l.Add("teretnica " + t.TeretnicaID.Value + ": tmp teretnica " + t.ID + " zamenjena novijom" + (t.ZamenjenaTeretnicaID.HasValue ? " (" + t.ZamenjenaTeretnicaID.Value + ")" : ""));
                else if (!string.IsNullOrEmpty(t.TeretnicaOtisak) && !string.Equals(t.TeretnicaOtisak, Otisak(t), StringComparison.OrdinalIgnoreCase))
                    l.Add("teretnica " + t.TeretnicaID.Value + ": tmp teretnica " + t.ID + " izmenjena");
            }
            for (int g = 1; g <= 2; g++)
            {
                bool imaNajavu = p.NajavaID(g).HasValue;
                var akt = AktivneGrupe(p, g, sve);
                bool bilaPrebacena = sve.Any(x => x.TeretnicaID.HasValue && GrupaTeretnice(x, p) == g);
                if (!imaNajavu || !bilaPrebacena) continue;
                foreach (var t in akt.Where(x => !x.TeretnicaID.HasValue))
                    l.Add("grupa " + g + ": nova tmp teretnica " + t.ID + " (" + t.Stavke.Count(x => !x.JeOtkacena) + " kola) – nije prebačena");
            }
            return l;
        }

        /// <summary>Prebačene teretnice posla po grupi (za red ispod trake i dugme „Otvori teretnicu“).</summary>
        public static List<KeyValuePair<int, int>> Prebacene(TmpPosaoZaNajavu p, IList<TmpTeretnicaZaNajavu> sve)
            => (sve ?? new List<TmpTeretnicaZaNajavu>()).Where(x => x.TeretnicaID.HasValue).OrderBy(x => x.ID)
                .Select(x => new KeyValuePair<int, int>(GrupaTeretnice(x, p), x.TeretnicaID.Value)).ToList();
    }
}
