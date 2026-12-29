using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Saobracaj.Common
{
    // „Prebaci u najavu“ (PROMPT_PrebaciUNajavu): pravila prenosa tmp posla agenta CimProvera (planiranje.tmpJobs) u dbo.Najava, bez WinForms-a i
    // bez baze (da mogu da se testiraju). Upis radi aplikacija Saobracaj postojećom procedurom dbo.InsertNajava (procedura se ne menja).
    //  - Najava nema spajanje poslova: svaka grupa tmp posla je poseban voz = posebna najava (grupa 1 dolazak, grupa 2 odlazak; tranzit i domaći = grupa 1).
    //  - Grupa koja čeka dokument (CEKA) i grupa koja već ima najavu (NajavaID1/2) se ne prebacuju.
    //  - Stanice: tmp posao čuva planiranje.OP_Stanice.ID, Najava traži dbo.stanice.ID – poređenje po nazivu (normalizovano), IzvorniID je provera
    //    i bira među istoimenim stanicama.
    //  - Bez pregleda i bez provere obaveznih polja (odluke 30.11.): ništa ne blokira upis; posle upisa korisnik dobija spisak polja za proveru
    //    (ZaProveru). Šta nema: partner → 1 „Kombinovani prevoz“ (nikad 0 – najava mora da bude na listi frmNajava), stanica → 424 „Nema“
    //    (nikad 0 = Prijepolje; NULL ne prolazi kroz frmNajava), brojevi 0, tekst '', datum 1900-01-01.
    //  - Stanice po nazivu u dbo.stanice: isti naziv → taj ID (više istoimenih: IzvorniID bira); inače jedan sličan naziv (≥ 0,90, ista država);
    //    inače 424 „Nema“ i „stanica nije pronađena – izaberite ručno“.
    //  - DOPUNA 1 (8.12.2026, odluka korisnika): gornja dva pravila o stanicama više ne važe za Predlog – stanice se biraju direktno iz dbo.Stanice
    //    (NajavaIzTmpStanice: šifra sa dokumenta, naziv, praksa), kao na izvornim formama; obavezna stanica bez sigurnog pogotka ostaje 0 i korisnik je
    //    bira u potvrdi (upis grupe je blokiran dok je ne izabere). Granična koja se ne očekuje i dalje = 424 „Nema“. UpariStanicu ostaje samo za proveru.

    /// <summary>Tovarni list grupe (zapis „TL:“ u tmpJobsPolje): obrazac (CIM/CUV/…), prazna kola, smer i vrsta lista.</summary>
    public sealed class TmpListZaNajavu
    {
        public string Obrazac = "";
        public bool Prazna;
        public int Smer;
        public string VrstaLista = "";
        /// <summary>CimProvera 3.3.0 (H3): pošiljalac (r1) i primalac (r4) lista iz zapisa TL („pos“ / „pri“, Partnerji.PaSifra).</summary>
        public int? Posiljalac, Primalac;
        public int GrupaPosla => Smer == 2 ? 2 : Smer == 1 ? 1 : (Prazna ? 2 : 1);
    }

    /// <summary>Događaj iz planiranje.tmpJobsDogadjaj (ETA, ETD, BROJ_VOZA, ID_NAJAVE …).</summary>
    public sealed class TmpDogadjajZaNajavu
    {
        public int ID;
        public string Tip = "";
        public int? MestoID;
        public DateTime? Vreme;
        public string Vrednost = "";
        public int? Grupa;
    }

    /// <summary>Podaci tmp posla potrebni za najavu (red iz planiranje.tmpJobs + tovarni listovi + događaji).</summary>
    public sealed class TmpPosaoZaNajavu
    {
        public int ID;
        public string Referenca, VrstaPosla, StanjeGrupe1, StanjeGrupe2, Izvor;
        public int? PlatilacID, PreuzimaOdID, PredajeOperateruID, PredajePartneruID;
        public int? OtpravnaID, UputnaID, Stanica1ID, Stanica2ID, Stanica3ID;
        public int? NHM1, NHM2, BrojKola1, BrojKola2;
        public decimal? Bruto1, Neto1, Tara1, Duzina1, Bruto2, Neto2, Tara2, Duzina2;
        public string SerijaKola1, SerijaKola2, RIDBroj1, RIDBroj2, OMBroj1, OMBroj2;
        public int? NajavaID1, NajavaID2;
        /// <summary>CimProvera 3.4.0 (P2/A14, OP_932): utovarno mesto po pravcu – planiranje.OP_Stanice.ID ili tekst sa dokumenta; NULL kada kolone ne postoje.</summary>
        public int? UtovarnoMesto1ID, UtovarnoMesto2ID;
        public string UtovarnoMesto1Tekst, UtovarnoMesto2Tekst;
        /// <summary>CimProvera 3.3.0 (H3, OP_928): pošiljalac i primalac po grupi (Partnerji.PaSifra); NULL kada ih agent nije upisao ili kolona ne postoji.</summary>
        public int? PosiljalacID1, PosiljalacID2, PrimalacID1, PrimalacID2;
        /// <summary>Pošiljalac grupe: kolona posla, pa zapis TL te grupe.</summary>
        public int? Posiljalac(int g) => (g == 1 ? PosiljalacID1 : PosiljalacID2) ?? Listovi.Where(l => l.GrupaPosla == g).Select(l => l.Posiljalac).FirstOrDefault(x => x.HasValue);
        /// <summary>Primalac grupe: kolona posla, pa zapis TL te grupe.</summary>
        public int? Primalac(int g) => (g == 1 ? PrimalacID1 : PrimalacID2) ?? Listovi.Where(l => l.GrupaPosla == g).Select(l => l.Primalac).FirstOrDefault(x => x.HasValue);
        public List<TmpListZaNajavu> Listovi = new List<TmpListZaNajavu>();
        public List<TmpDogadjajZaNajavu> Dogadjaji = new List<TmpDogadjajZaNajavu>();
        /// <summary>Dopuna 1: tekst sa dokumenta za stanice (tmpJobsPolje: OtpravnaID, UputnaID, Stanica1ID–Stanica3ID, KPTovarniList) – šifra i naziv za dbo.Stanice.</summary>
        public Dictionary<string, PoljeStanice> PoljaStanica = new Dictionary<string, PoljeStanice>(StringComparer.Ordinal);

        public int? NajavaID(int g) => g == 1 ? NajavaID1 : NajavaID2;
        public string Stanje(int g) => ((g == 1 ? StanjeGrupe1 : StanjeGrupe2) ?? "").Trim().ToUpperInvariant();
    }

    public sealed class StanicaNajave
    {
        public int ID;
        public string Naziv = "";
        public string Drzava = "";
        /// <summary>dbo.Stanice.Kod („126011“, „73020222“, „15712-3“) – šifra za poređenje sa dokumentom (Dopuna 1).</summary>
        public string Kod = "";
        public StanicaNajave() { }
        public StanicaNajave(int id, string naziv, string drzava = null, string kod = null) { ID = id; Naziv = (naziv ?? "").Trim(); Drzava = (drzava ?? "").Trim(); Kod = (kod ?? "").Trim(); }
        public override string ToString() => ID + " " + Naziv;
    }

    public sealed class OpStanicaNajave
    {
        public int ID;
        public string Naziv = "";
        public int? IzvorniID;
        public string Drzava = "";
    }

    /// <summary>Šifarnici: dbo.stanice, planiranje.OP_Stanice, NHM (tmpNHM → dbo.NHM), serije kola, partneri i njihove oznake (liste kao u frmNajava).</summary>
    public sealed class SifarnikNajave
    {
        public List<StanicaNajave> Stanice = new List<StanicaNajave>();
        public Dictionary<int, OpStanicaNajave> OpStanice = new Dictionary<int, OpStanicaNajave>();
        /// <summary>planiranje.tmpNHM.ID → Kod8.</summary>
        public Dictionary<int, string> TmpNhmKod8 = new Dictionary<int, string>();
        /// <summary>dbo.NHM: ID → Broj („2815 12“, „9920“, „7326 00 00“).</summary>
        public Dictionary<int, string> Nhm = new Dictionary<int, string>();
        public HashSet<string> Serije = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<int, string> Partneri = new Dictionary<int, string>();
        /// <summary>Oznake iz dbo.Partnerji (frmNajava: Pošiljalac → Posiljalac = 1, Prevoznik → Prevoznik = 1; Primalac, Platilac, Predaje za → Primalac = 1).</summary>
        public HashSet<int> OznakaPosiljalac = new HashSet<int>(), OznakaPrevoznik = new HashSet<int>(), OznakaPrimalac = new HashSet<int>();
        /// <summary>Dopuna 1 – praksa: dbo.Stanice.ID → broj izbora u poslednjih ~650 ručnih najava i teretnica (granice: Otpravnagr/Uputnagr + Od/Do teretnice;
        /// stanice: Otpravna/Uputna + Od/Do teretnice).</summary>
        public Dictionary<int, int> PraksaGranica = new Dictionary<int, int>(), PraksaStanica = new Dictionary<int, int>();

        private Dictionary<string, List<StanicaNajave>> poNazivu;
        internal List<StanicaNajave> PoNazivu(string n)
        {
            if (poNazivu == null)
            {
                poNazivu = new Dictionary<string, List<StanicaNajave>>(StringComparer.Ordinal);
                foreach (var s in Stanice)
                {
                    string k = NajavaIzTmp.NormalizujNaziv(s.Naziv);
                    if (!poNazivu.TryGetValue(k, out var l)) poNazivu[k] = l = new List<StanicaNajave>();
                    l.Add(s);
                }
            }
            return poNazivu.TryGetValue(NajavaIzTmp.NormalizujNaziv(n), out var r) ? r : new List<StanicaNajave>();
        }

        /// <summary>Stanica „Nema“ (dbo.stanice 424) – frmNajava je upisuje kada granične nema; ID 0 je stvarna stanica (Prijepolje).</summary>
        public int NemaStanice
        {
            get
            {
                var l = PoNazivu("Nema");
                return l.Count > 0 ? l.OrderBy(s => s.ID == NajavaIzTmp.NemaStaniceID ? 0 : 1).First().ID : NajavaIzTmp.NemaStaniceID;
            }
        }
    }

    public enum StanjeStanice { Nema, Jedna, PoIzvornomID, PoSlicnomNazivu, ViseKandidata, NijedanKandidat }

    public sealed class UparenaStanica
    {
        public int? OpID;
        public string OpNaziv = "";
        public int? ID;
        /// <summary>Naziv izabrane stanice u dbo.stanice (za poruku „X → Y“).</summary>
        public string Naziv = "";
        public StanjeStanice Stanje;
        public string Napomena = "";
        public List<StanicaNajave> Kandidati = new List<StanicaNajave>();
    }

    /// <summary>Jedna najava (jedna grupa tmp posla) – svi parametri dbo.InsertNajava; šifra 0 = nema podatka.</summary>
    public sealed class PredlogNajave
    {
        public int JobID, Grupa;
        public string OpisGrupe = "";

        public string BrojNajave = "";
        public int Voz, VozP;
        public int Posiljalac, Prevoznik, Primalac, Platilac, PrevoznikZa;
        public int Otpravna, Uputna;
        public int OtpravnaGr, UputnaGr, Granicna;
        public int RobaNHM, RobaNhm2;
        public string PrevozniPut = "";
        public decimal Tezina, NetoTezinaM, Duzina;
        public int BrojKola;
        public bool Rid;
        public string RidBroj = "", OnBroj = "";
        public DateTime PredvidjenoPrimanje = NajavaIzTmp.PrazanDatum, StvarnoPrimanje = NajavaIzTmp.PrazanDatum;
        public DateTime PredvidjenaPredaja = NajavaIzTmp.PrazanDatum, StvarnaPredaja = NajavaIzTmp.PrazanDatum;
        public int Status = 1;
        public string Komentar = "";
        public bool AdHoc;
        public string Faktura = "", Zadatak = "", DispecerRID = "", DodatnoPorudzbina = "", NapomenaPriprema = "";
        public bool CIM;
        public string Korisnik = "";
        public int TipPrevoza;
        public int PorudzbinaID, TehnologijaID;
        public int ImaPovrat;
        public string SerijaVagona = "";
        public int Tovareno;
        /// <summary>Da li se za ovu grupu očekuje predviđeno primanje (grupa 1 / tranzit / domaći) i predaja (grupa 2 / tranzit).</summary>
        public bool TrebaPrimanje, TrebaPredaja;
        /// <summary>Partneri kojih nema u podacima agenta – upisan Kombinovani prevoz (PaSifra 1).</summary>
        public HashSet<string> PartnerKP = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>Stanice koje nisu pronađene (upisano 424 „Nema“) i one nađene po sličnom nazivu.</summary>
        public HashSet<string> StanicaNijePronadjena = new HashSet<string>(StringComparer.Ordinal);
        public Dictionary<string, string> StanicaPoSlicnom = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>Polje → zašto je prazno ili šta treba proveriti (poruka posle upisa).</summary>
        public Dictionary<string, string> Napomene = new Dictionary<string, string>(StringComparer.Ordinal);
        /// <summary>Stanice: polje (Otpravna, Uputna, OtpravnaGr, UputnaGr) → rezultat poređenja po nazivu.</summary>
        public Dictionary<string, UparenaStanica> Stanice = new Dictionary<string, UparenaStanica>(StringComparer.Ordinal);
        /// <summary>Dopuna 1: stanice grupe iz dbo.Stanice (predlog i izbor korisnika u potvrdi) i polje najave → izbor.</summary>
        public StaniceGrupe IzborStanica;
        public Dictionary<string, IzborStanice> StanicePolja = new Dictionary<string, IzborStanice>(StringComparer.Ordinal);
        /// <summary>„Otpravna 225 Niš ranžirna (dokument – šifra), …“ – za poruku i istoriju.</summary>
        public string OpisStanica() => string.Join(", ", new[] { "Otpravna", "Uputna", "OtpravnaGr", "UputnaGr" }.Where(StanicePolja.ContainsKey)
            .Select(k => NajavaIzTmp.Natpisi[k] + " " + StanicePolja[k].Opisano));

        internal void Oznaci(string polje, string napomena)
        {
            if (!string.IsNullOrEmpty(napomena)) Napomene[polje] = Napomene.TryGetValue(polje, out var n) && n.Length > 0 ? n + " · " + napomena : napomena;
        }
    }

    /// <summary>Grupa posla: može li da se prebaci i zašto ne.</summary>
    public sealed class GrupaZaNajavu
    {
        public int Grupa;
        public bool Prebacuje;
        public int? NajavaID;
        public string Opis = "";
        public string Razlog = "";
    }

    public static class NajavaIzTmp
    {
        public static readonly DateTime PrazanDatum = new DateTime(1900, 1, 1);
        public const int NemaStaniceID = 424;
        /// <summary>Partner kada ga agent nema: Kombinovani prevoz d.o.o. (najava sa partnerom 0 se ne vidi na listi frmNajava).</summary>
        public const int KombinovaniPrevoz = 1;
        public const double PragSlicnosti = 0.90;
        /// <summary>TipSaobPrevoza: 1 unutrašnji prazan, 2 unutrašnji pun, 3 uvoz/izvoz/tranzit prazno, 4 uvoz/tranzit tovareno, 5 izvoz tovareno.</summary>
        public const int TipUnutrasnjiPrazan = 1, TipUnutrasnjiPun = 2, TipPrazno = 3, TipUvozTranzitTovareno = 4, TipIzvozTovareno = 5;
        /// <summary>Najduže vrednosti koje dbo.Najava / InsertNajava primaju (duže se odseca u pregledu, da upis ne padne).</summary>
        /// <summary>CimProvera 3.4.0 (P2/A14): naziv utovarnog mesta grupe za komentar najave („u.m. Y“) – naziv iz planiranje.OP_Stanice, inače tekst sa dokumenta; prazno kada ga nema. dbo se ne menja.</summary>
        public static string UtovarnoMestoNajave(TmpPosaoZaNajavu p, int g, SifarnikNajave s)
        {
            if (p == null) return "";
            int? id = g == 1 ? p.UtovarnoMesto1ID : p.UtovarnoMesto2ID;
            if (id.HasValue && s != null && s.OpStanice.TryGetValue(id.Value, out var op) && (op.Naziv ?? "").Trim().Length > 0) return op.Naziv.Trim();
            return ((g == 1 ? p.UtovarnoMesto1Tekst : p.UtovarnoMesto2Tekst) ?? "").Trim();
        }

        public const int MaxBrojNajave = 50, MaxPrevozniPut = 50, MaxKomentar = 500, MaxNapomenaPriprema = 300, MaxSerija = 10, MaxRid = 50, MaxZadatak = 90;
        public const string PrefiksKomentara = "Iz agenta CimProvera: tmp posao ";

        // ---------------------------------------------------------------------------------------------------- stanice

        /// <summary>Naziv za poređenje: velika slova, bez dijakritika, bez tačaka i višestrukih razmaka, „granica“ = „gr“.</summary>
        public static string NormalizujNaziv(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "";
            string t = s.Trim().Replace('đ', 'd').Replace('Đ', 'D').Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(t.Length);
            foreach (char c in t)
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
            t = sb.ToString().ToUpperInvariant().Replace('.', ' ');
            t = Regex.Replace(t, @"\bGRANICA\b", "GR");
            return Regex.Replace(t, @"\s+", " ").Trim();
        }

        /// <summary>Sličnost naziva 0–1 (Levenshtein nad normalizovanim nazivom).</summary>
        public static double Slicnost(string a, string b)
        {
            a = NormalizujNaziv(a); b = NormalizujNaziv(b);
            if (a.Length == 0 || b.Length == 0) return 0;
            // brojevi u nazivu moraju biti isti („Odv. skr. 54 Požega“ nije „odv. skr. 53 Požega“)
            if (Cifre(a) != Cifre(b)) return 0;
            var d = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++) d[j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                int pre = d[0]; d[0] = i;
                for (int j = 1; j <= b.Length; j++)
                {
                    int t = d[j];
                    d[j] = Math.Min(Math.Min(d[j] + 1, d[j - 1] + 1), pre + (a[i - 1] == b[j - 1] ? 0 : 1));
                    pre = t;
                }
            }
            return 1.0 - (double)d[b.Length] / Math.Max(a.Length, b.Length);
        }

        private static string Drzava(string d)
        {
            d = (d ?? "").Trim().ToUpperInvariant();
            return d == "*" ? "" : d;
        }

        /// <summary>
        /// OP_Stanice → dbo.stanice (forma Najava je vezana za dbo.stanice), po NAZIVU:
        /// isti naziv (normalizovan) → taj ID; više istoimenih → IzvorniID iz OP_Stanice bira među njima; nema istog → sličan naziv samo kada je
        /// tačno jedan kandidat iste države sa sličnošću ≥ 0,90; inače nije pronađena (kandidati u napomeni).
        /// </summary>
        public static UparenaStanica UpariStanicu(int? opId, SifarnikNajave s)
        {
            var r = new UparenaStanica { OpID = opId };
            if (!opId.HasValue) { r.Stanje = StanjeStanice.Nema; return r; }
            OpStanicaNajave op;
            if (!s.OpStanice.TryGetValue(opId.Value, out op)) { r.Stanje = StanjeStanice.NijedanKandidat; r.Napomena = "OP_Stanice " + opId + " ne postoji"; return r; }
            r.OpNaziv = op.Naziv;
            var izvorna = op.IzvorniID.HasValue ? s.Stanice.FirstOrDefault(x => x.ID == op.IzvorniID.Value) : null;
            var isti = s.PoNazivu(op.Naziv);
            if (isti.Count == 1)
            {
                r.ID = isti[0].ID; r.Naziv = isti[0].Naziv; r.Stanje = StanjeStanice.Jedna;
                if (izvorna != null && izvorna.ID != isti[0].ID) r.Napomena = "IzvorniID " + izvorna.ID + " („" + izvorna.Naziv + "“) se ne slaže – uzeta stanica po nazivu";
                return r;
            }
            if (isti.Count > 1)
            {
                r.Kandidati = isti.ToList();
                if (izvorna != null && isti.Any(x => x.ID == izvorna.ID))
                {
                    r.ID = izvorna.ID; r.Naziv = izvorna.Naziv; r.Stanje = StanjeStanice.PoIzvornomID;
                    r.Napomena = "više stanica „" + op.Naziv + "“ (" + string.Join(", ", isti.Select(x => x.ID)) + ") – izabrana po IzvorniID";
                }
                else { r.Stanje = StanjeStanice.ViseKandidata; r.Napomena = "više stanica „" + op.Naziv + "“, IzvorniID ne razrešava"; }
                return r;
            }
            // nema istog naziva: sličan naziv, ista država, tačno jedan kandidat
            string drz = Drzava(op.Drzava);
            var slicni = drz.Length == 0 ? new List<KeyValuePair<StanicaNajave, double>>()
                : s.Stanice.Where(x => Drzava(x.Drzava) == drz).Select(x => new KeyValuePair<StanicaNajave, double>(x, Slicnost(op.Naziv, x.Naziv)))
                    .Where(x => x.Value >= 0.75).OrderByDescending(x => x.Value).ToList();
            var dovoljno = slicni.Where(x => x.Value >= PragSlicnosti).ToList();
            if (dovoljno.Count == 1)
            {
                r.ID = dovoljno[0].Key.ID; r.Naziv = dovoljno[0].Key.Naziv; r.Stanje = StanjeStanice.PoSlicnomNazivu;
                r.Napomena = "stanica po sličnom nazivu: " + op.Naziv + " → " + dovoljno[0].Key.Naziv + " (" + dovoljno[0].Value.ToString("0.00", CultureInfo.InvariantCulture) + ")";
                return r;
            }
            r.Stanje = StanjeStanice.NijedanKandidat;
            r.Napomena = "„" + op.Naziv + "“ nije u šifarniku stanica najave" + (drz.Length == 0 ? " (država nepoznata – bez sličnog naziva)" : dovoljno.Count > 1 ? " (više sličnih naziva)" : "");
            if (izvorna != null) r.Kandidati.Add(izvorna);
            foreach (var x in slicni.Take(5)) if (!r.Kandidati.Contains(x.Key)) r.Kandidati.Add(x.Key);
            return r;
        }

        // ---------------------------------------------------------------------------------------------------- NHM

        private static string Cifre(string s) => new string((s ?? "").Where(char.IsDigit).ToArray());

        /// <summary>
        /// planiranje.tmpNHM (tarifa, 8 cifara) → dbo.NHM (combo frmNajava, NHM.ID): ista šifra na 8, 6, 4 pa 2 cifre. Prazna kola 9922 → „9920 PRAZAN“
        /// (tako se u najavama upisuju prazna kola). Bez poklapanja → 0 (prazna stavka šifarnika).
        /// </summary>
        public static int MapirajNhm(int? tmpNhmId, SifarnikNajave s, out string napomena)
        {
            napomena = "";
            if (!tmpNhmId.HasValue) return 0;
            string kod8;
            if (!s.TmpNhmKod8.TryGetValue(tmpNhmId.Value, out kod8)) { napomena = "NHM " + tmpNhmId + " nije u tarifi"; return 0; }
            kod8 = Cifre(kod8);
            if (kod8.StartsWith("9922", StringComparison.Ordinal))
            {
                int prazan = s.Nhm.Where(kv => kv.Value.Trim() == "9920").Select(kv => kv.Key).DefaultIfEmpty(0).First();
                if (prazan > 0) return prazan;
            }
            foreach (int n in new[] { 8, 6, 4, 2 })
            {
                if (kod8.Length < n) continue;
                string p = kod8.Substring(0, n);
                var nadjen = s.Nhm.Where(kv => !kv.Value.Contains("/") && Cifre(kv.Value) == p).Select(kv => kv.Key).OrderBy(x => x).ToList();
                if (nadjen.Count > 0)
                {
                    if (n < 6) napomena = "NHM " + kod8.Substring(0, 4) + " – uzeta šifra na " + n + " cifre";
                    return nadjen[0];
                }
            }
            napomena = "NHM " + kod8.Substring(0, Math.Min(4, kod8.Length)) + " nije u šifarniku NHM najave";
            return 0;
        }

        // ---------------------------------------------------------------------------------------------------- grupe

        private static bool ImaGrupu(TmpPosaoZaNajavu p, int g)
        {
            string st = p.Stanje(g);
            if (st.Length > 0) return st == "STIGLA";
            // stari posao (pre OP_922): grupa postoji ako ima tovarni list ili podatke te grupe
            return p.Listovi.Any(l => l.GrupaPosla == g) || (g == 1 ? p.NHM1.HasValue || p.BrojKola1.HasValue : p.NHM2.HasValue || p.BrojKola2.HasValue);
        }

        public static string VrstaPosla(TmpPosaoZaNajavu p) => (p.VrstaPosla ?? "").Trim().ToUpperInvariant();
        internal static bool JeTranzit(TmpPosaoZaNajavu p) => VrstaPosla(p) == "TRANZIT" || p.Listovi.Any(l => l.GrupaPosla == 1 && (l.VrstaLista ?? "").ToUpperInvariant() == "TRANZIT");
        internal static bool JeDomaci(TmpPosaoZaNajavu p) => VrstaPosla(p) == "DOMACI" || p.Listovi.Any(l => l.GrupaPosla == 1 && (l.VrstaLista ?? "").ToUpperInvariant() == "DOMACI");

        /// <summary>Opis grupe za pregled: „grupa 1 – dolazak (CIM)“, „tranzit (CUV)“.</summary>
        public static string OpisGrupe(TmpPosaoZaNajavu p, int g)
        {
            string obr = string.Join("/", p.Listovi.Where(l => l.GrupaPosla == g).Select(l => (l.Obrazac ?? "").Trim().ToUpperInvariant()).Where(x => x.Length > 0).Distinct());
            string smer = JeTranzit(p) ? "tranzit" : JeDomaci(p) ? "domaći" : g == 1 ? "dolazak" : "odlazak";
            return "grupa " + g + " – " + smer + (obr.Length > 0 ? " (" + obr + ")" : "");
        }

        /// <summary>Grupe posla: koja se prebacuje, koja je već prebačena (NajavaID) i koja čeka dokument.</summary>
        public static List<GrupaZaNajavu> Grupe(TmpPosaoZaNajavu p)
        {
            var l = new List<GrupaZaNajavu>();
            bool jednaGrupa = JeTranzit(p) || JeDomaci(p);
            for (int g = 1; g <= 2; g++)
            {
                if (jednaGrupa && g == 2) continue;
                string st = p.Stanje(g);
                if (st == "NIJE_POTREBNA") continue;
                var x = new GrupaZaNajavu { Grupa = g, Opis = OpisGrupe(p, g), NajavaID = p.NajavaID(g) };
                if (x.NajavaID.HasValue) x.Razlog = "već prebačeno: najava " + x.NajavaID.Value;
                else if (st == "CEKA") x.Razlog = "čeka dokument – ne prebacuje se";
                // v3.3.7 (A3): posao pripojen drugom poslu (spajanje para) se ne prebacuje – prebacuje se posao kome je pripojen
                else if (st == "PRIPOJEN") x.Razlog = "posao je pripojen drugom poslu – ne prebacuje se";
                else if (!ImaGrupu(p, g)) { if (st.Length == 0) continue; x.Razlog = "nema dokumenta (" + st + ")"; }
                else x.Prebacuje = true;
                l.Add(x);
            }
            return l;
        }

        // ---------------------------------------------------------------------------------------------------- predlog

        // Partner iz posla; kada ga agent nema (ili šifra ne postoji) → 1 „Kombinovani prevoz“ (najava mora da bude vidljiva na listi frmNajava).
        // Partner bez oznake (Pošiljalac / Prevoznik / Primalac) se upisuje, uz napomenu – u frmNajava ga padajuća lista ne prikazuje.
        private static int Partner(PredlogNajave n, string polje, int? id, HashSet<int> oznaka, string natpisOznake, SifarnikNajave s)
        {
            string naziv;
            if (id.HasValue && !s.Partneri.TryGetValue(id.Value, out naziv)) { n.Oznaci(polje, "partner " + id + " ne postoji u šifarniku"); id = null; }
            if (!id.HasValue) { n.PartnerKP.Add(polje); return KombinovaniPrevoz; }
            if (oznaka != null && oznaka.Count > 0 && !oznaka.Contains(id.Value))
                n.Oznaci(polje, "„" + s.Partneri[id.Value].Trim() + "“ nema oznaku „" + natpisOznake + "“ u šifarniku partnera (u frmNajava nije u listi)");
            return id.Value;
        }

        private static string Skrati(string s, int max) { s = (s ?? "").Trim(); return s.Length <= max ? s : s.Substring(0, max); }

        /// <summary>
        /// v3.8.5 (APP, N144): tmp RID broj → Najava.OnBroj (polje „RID broj“), tmp OM broj → Najava.RIDBroj (polje „OM Broj“); „RID“ je čekirano kada postoji RID broj.
        /// Broj se nikad ne seče – oni koji ne staju u 50 znakova navode se u napomeni polja.
        /// </summary>
        public static void RidIOm(PredlogNajave n, string rid, string om)
        {
            List<string> visak;
            n.OnBroj = RidSpisak.Stane(rid, MaxRid, out visak);
            if (visak.Count > 0) n.Oznaci("OnBroj", "RID brojevi koji ne staju u polje najave (" + MaxRid + " znakova): " + string.Join(";", visak) + " – upisati ručno");
            n.Rid = n.OnBroj.Length > 0 || visak.Count > 0;
            n.RidBroj = (om ?? "").Trim();
            if (n.RidBroj.Length <= MaxRid) return;
            var delovi = n.RidBroj.Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x.Length > 0).Distinct().ToList();
            var t = ""; visak = new List<string>();
            foreach (var x in delovi)
                if (visak.Count == 0 && t.Length + (t.Length > 0 ? 1 : 0) + x.Length <= MaxRid) t += (t.Length > 0 ? ";" : "") + x; else visak.Add(x);
            n.RidBroj = t;
            if (visak.Count > 0) n.Oznaci("RidBroj", "OM brojevi koji ne staju u polje najave (" + MaxRid + " znakova): " + string.Join(";", visak) + " – upisati ručno");
        }

        private static string NazivOp(int? id, SifarnikNajave s)
        {
            OpStanicaNajave o;
            return id.HasValue && s.OpStanice.TryGetValue(id.Value, out o) ? o.Naziv.Trim() : "";
        }

        // Dopuna 1 (8.12.2026): stanica iz dbo.Stanice (NajavaIzTmpStanice – šifra, naziv, praksa, izbor korisnika), ne prevod OP_Stanice → dbo.
        // Granične koje u grupi nema (ne očekuju se) → 424 „Nema“ bez poruke (frmNajava). Obavezna stanica koja nije izabrana → 0 i blokira upis grupe
        // (StanicaNijePronadjena) dok je korisnik ne izabere u potvrdi – ne pogađa se.
        private static int Stanica(PredlogNajave n, string polje, IzborStanice iz, SifarnikNajave s, bool ocekuje)
        {
            if (!ocekuje) return s.NemaStanice;
            if (iz == null) iz = new IzborStanice { Obrazlozenje = "agent nije pronašao stanicu" };
            n.StanicePolja[polje] = iz;
            n.Stanice[polje] = new UparenaStanica
            {
                OpID = iz.OpID, OpNaziv = iz.NazivPosla, ID = iz.ID, Naziv = iz.Opis, Napomena = iz.Obrazlozenje, Kandidati = iz.Kandidati.ToList(),
                Stanje = iz.ID.HasValue ? (iz.PoSlicnomNazivu ? StanjeStanice.PoSlicnomNazivu : StanjeStanice.Jedna)
                    : iz.Kandidati.Count > 1 ? StanjeStanice.ViseKandidata : iz.OpID.HasValue ? StanjeStanice.NijedanKandidat : StanjeStanice.Nema,
            };
            if (iz.ID.HasValue)
            {
                if (iz.PoSlicnomNazivu) n.StanicaPoSlicnom[polje] = iz.NazivPosla + " → " + iz.Opis;
                else if (iz.Proveriti) n.Oznaci(polje, iz.Obrazlozenje);
                return iz.ID.Value;
            }
            n.StanicaNijePronadjena.Add(polje);
            n.Oznaci(polje, iz.Obrazlozenje + (iz.Kandidati.Count > 0 ? "; kandidati: " + string.Join(", ", iz.Kandidati.Select(k => k.ID + " " + k.Naziv)) : ""));
            return 0;
        }

        private static string NazivStanice(PredlogNajave n, string polje, int? opId, SifarnikNajave s)
        {
            IzborStanice iz;
            return n.StanicePolja.TryGetValue(polje, out iz) && iz.ID.HasValue ? iz.Opis : NazivOp(opId, s);
        }

        /// <summary>Isto mesto za događaj: ista stanica ili stanica i njena granična („Subotica“ i „Subotica gr.“) – mail kaže „ETA Subotica“.</summary>
        public static bool IstoMesto(int? a, int? b, SifarnikNajave s)
        {
            if (!a.HasValue || !b.HasValue) return false;
            if (a.Value == b.Value) return true;
            string na = Osnova(NazivOp(a, s)), nb = Osnova(NazivOp(b, s));
            return na.Length > 0 && na == nb;
        }

        private static string Osnova(string naziv)
        {
            string n = NormalizujNaziv(naziv);
            return n.EndsWith(" GR", StringComparison.Ordinal) ? n.Substring(0, n.Length - 3).Trim() : n;
        }

        private static DateTime Poslednji(TmpPosaoZaNajavu p, int? mesto, int g, SifarnikNajave s, out string napomena, params string[] tipovi)
        {
            napomena = "";
            var d = p.Dogadjaji.Where(x => tipovi.Contains((x.Tip ?? "").Trim().ToUpperInvariant()) && x.Vreme.HasValue && (!x.Grupa.HasValue || x.Grupa.Value == g)).ToList();
            var tu = mesto.HasValue ? d.Where(x => IstoMesto(x.MestoID, mesto, s)).OrderByDescending(x => x.ID).FirstOrDefault() : null;
            if (tu != null) return tu.Vreme.Value;
            if (d.Count > 0) napomena = "postoji " + string.Join("/", tipovi) + " za drugo mesto (" + d.OrderByDescending(x => x.ID).First().Vreme.Value.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture) + ") – nije preneto";
            return PrazanDatum;
        }

        private static string VrednostDogadjaja(TmpPosaoZaNajavu p, int g, string tip)
        {
            var d = p.Dogadjaji.Where(x => (x.Tip ?? "").Trim().ToUpperInvariant() == tip && !string.IsNullOrWhiteSpace(x.Vrednost) && (!x.Grupa.HasValue || x.Grupa.Value == g))
                .OrderByDescending(x => x.ID).FirstOrDefault();
            return d == null ? "" : d.Vrednost.Trim();
        }

        /// <summary>Najava za grupu g po pravilima (PROMPT_PrebaciUNajavu, faza 1) – upisuje se bez pregleda; šta nema = 0 / '' / 1900-01-01.</summary>
        public static PredlogNajave Predlog(TmpPosaoZaNajavu p, int g, SifarnikNajave s, string korisnik) => Predlog(p, g, s, korisnik, null);

        /// <param name="stanice">Stanice grupe iz dbo.Stanice (predlog + izbor korisnika u potvrdi); null = predlog bez teretnica (NajavaIzTmpStanice.Predlozi).</param>
        public static PredlogNajave Predlog(TmpPosaoZaNajavu p, int g, SifarnikNajave s, string korisnik, StaniceGrupe stanice)
        {
            bool tranzit = JeTranzit(p), domaci = JeDomaci(p);
            bool imaG2 = p.Stanje(2) == "STIGLA" || p.Stanje(2) == "CEKA" || (p.Stanje(2).Length == 0 && ImaGrupu(p, 2));
            var n = new PredlogNajave { JobID = p.ID, Grupa = g, OpisGrupe = OpisGrupe(p, g), Korisnik = (korisnik ?? "").Trim() };
            var listovi = p.Listovi.Where(l => l.GrupaPosla == g).ToList();

            // broj najave: referenca (r8), inače broj voza ili ID najave iz događaja
            string broj = (p.Referenca ?? "").Trim();
            if (broj.Length == 0) broj = VrednostDogadjaja(p, g, "BROJ_VOZA");
            if (broj.Length == 0) broj = VrednostDogadjaja(p, g, "ID_NAJAVE");
            n.BrojNajave = Skrati(broj, MaxBrojNajave);
            if (n.BrojNajave.Length == 0) n.Oznaci("BrojNajave", "nema reference ni broja voza");

            // voz i prijemni voz: trase ne znamo → 0 („0000“, kao u najavama unetim ručno)
            n.Voz = 0; n.VozP = 0;

            // stanice tovarnog lista grupe (posao čuva jednu otpravnu i uputnu: grupa 1 = otpravna → stanica 2, grupa 2 = stanica 2 → uputna)
            int? otp, upt;
            if (tranzit || domaci) { otp = p.OtpravnaID; upt = p.UputnaID; }
            else if (g == 1) { otp = p.OtpravnaID; upt = p.Stanica2ID ?? p.UputnaID; }
            else { otp = p.Stanica2ID ?? p.OtpravnaID; upt = p.UputnaID; }
            // Dopuna 1: stanice iz dbo.Stanice po mestu posla (isto pravilo kao gore: grupa 1 = otpravna → Stanica 2, grupa 2 = Stanica 2 → uputna)
            var st = stanice ?? NajavaIzTmpStanice.Predlozi(p, g, s);
            n.IzborStanica = st;
            n.Otpravna = Stanica(n, "Otpravna", st.Slot(NajavaIzTmpStanice.SlotOtpravne(p, g)), s, true);
            n.Uputna = Stanica(n, "Uputna", st.Slot(NajavaIzTmpStanice.SlotUputne(p, g)), s, true);
            // granične: grupa 1 = ulazna (Stanica1), grupa 2 = izlazna (Stanica3), tranzit obe, domaći nijedna; „nema“ = stanica Nema (424), ne 0
            int? gr1 = domaci ? null : (tranzit || g == 1) ? p.Stanica1ID : null;
            int? gr3 = domaci ? null : (tranzit || g == 2) ? p.Stanica3ID : null;
            n.OtpravnaGr = Stanica(n, "OtpravnaGr", st.Slot(NajavaIzTmpStanice.Stanica1), s, NajavaIzTmpStanice.OcekujeUlaznuGranicu(p, g));
            n.UputnaGr = Stanica(n, "UputnaGr", st.Slot(NajavaIzTmpStanice.Stanica3), s, NajavaIzTmpStanice.OcekujeIzlaznuGranicu(p, g));
            // „Trenutna“ (Granicna): u ručno unetim najavama je stvarna stanica (granica ili odredište) → mesto gde KP preuzima voz:
            // ulazna granica (grupa 1 / tranzit), otpravna (grupa 2 i domaći)
            n.Granicna = (domaci || (g == 2 && !tranzit)) ? n.Otpravna : n.OtpravnaGr;

            // partneri: Preuzima od (grupa 1 / tranzit / domaći, i grupa 2 kada posao nema grupu 1), Predaje za (grupa 2 / tranzit, kod grupe 1 partner
            // kojem KP predaje kao poslednji), Primalac = r4 kada je KP poslednji (PredajePartneruID); Pošiljalac (r1) agent ne čuva
            n.Platilac = Partner(n, "Platilac", p.PlatilacID, s.OznakaPrimalac, "Primalac", s);
            // podaci partnera u poslu su iz dokumenta ove grupe: grupa 1, tranzit, domaći, i grupa 2 kada dokument grupe 1 nije stigao
            bool izOveGrupe = g == 1 || tranzit || domaci || p.Stanje(1) != "STIGLA";
            int? prev = izOveGrupe ? p.PreuzimaOdID : null;
            n.Prevoznik = Partner(n, "Prevoznik", prev, s.OznakaPrevoznik, "Prevoznik", s);
            int? za = (g == 2 || tranzit) ? p.PredajeOperateruID : (p.PredajePartneruID ?? (imaG2 || domaci ? null : p.PredajeOperateruID));
            if (domaci) za = p.PredajeOperateruID ?? p.PredajePartneruID;
            n.PrevoznikZa = Partner(n, "PrevoznikZa", za, s.OznakaPrimalac, "Primalac", s);
            // CimProvera 3.3.0 (H3): pošiljalac i primalac grupe (r1 / r4) kada ih agent ima; inače kao ranije (primalac = PredajePartneru, pošiljalac = KP)
            int? prim = p.Primalac(g) ?? (izOveGrupe ? p.PredajePartneruID : null);
            n.Primalac = Partner(n, "Primalac", prim, s.OznakaPrimalac, "Primalac", s);
            n.Posiljalac = Partner(n, "Posiljalac", p.Posiljalac(g), s.OznakaPosiljalac, "Posiljalac", s);

            // roba: NHM grupe; RobaNhm2 = roba povratka (grupa 2) u najavi grupe 1 kada posao ima i povratak
            string nap;
            n.RobaNHM = MapirajNhm(g == 1 ? p.NHM1 : p.NHM2, s, out nap);
            if (nap.Length > 0) n.Oznaci("RobaNHM", nap);
            else if (n.RobaNHM == 0) n.Oznaci("RobaNHM", "agent nije pronašao NHM");
            n.ImaPovrat = g == 1 && !tranzit && !domaci && imaG2 ? 1 : 0;
            if (n.ImaPovrat == 1) { n.RobaNhm2 = MapirajNhm(p.NHM2, s, out nap); if (nap.Length > 0) n.Oznaci("RobaNhm2", nap); }

            // mase, kola, dužina, serija (t / m)
            decimal? bruto = g == 1 ? p.Bruto1 : p.Bruto2, neto = g == 1 ? p.Neto1 : p.Neto2, tara = g == 1 ? p.Tara1 : p.Tara2;
            if (bruto.HasValue) n.Tezina = bruto.Value;
            else if (neto.HasValue && tara.HasValue) { n.Tezina = neto.Value + tara.Value; n.Oznaci("Tezina", "bruto = neto + tara"); }
            else n.Oznaci("Tezina", "agent nije pronašao bruto");
            n.NetoTezinaM = neto ?? 0m;
            n.Duzina = (g == 1 ? p.Duzina1 : p.Duzina2) ?? 0m;
            // dbo.Najava: Tezina, Duzina decimal(18,2), NetoTezinaM numeric(18,2) – pregled pokazuje ono što će biti upisano
            n.Tezina = Math.Round(n.Tezina, 2, MidpointRounding.AwayFromZero);
            n.NetoTezinaM = Math.Round(n.NetoTezinaM, 2, MidpointRounding.AwayFromZero);
            n.Duzina = Math.Round(n.Duzina, 2, MidpointRounding.AwayFromZero);
            n.BrojKola = (g == 1 ? p.BrojKola1 : p.BrojKola2) ?? 0;
            if (n.BrojKola == 0) n.Oznaci("BrojKola", "agent nije pronašao broj kola");
            string serija = ((g == 1 ? p.SerijaKola1 : p.SerijaKola2) ?? "").Trim();
            if (serija.Length > 0)
            {
                string uSifarniku = s.Serije.FirstOrDefault(x => string.Equals(x.Trim(), serija, StringComparison.OrdinalIgnoreCase));
                if (uSifarniku != null && uSifarniku.Trim().Length <= MaxSerija) n.SerijaVagona = uSifarniku.Trim();
                else n.Oznaci("SerijaVagona", "serija „" + serija + "“ nije u šifarniku VagoniSerije");
            }

            // RID i OM (r7 / r21)
            // v3.8.5 (APP, N144): na frmNajava je „OM Broj“ = Najava.RIDBroj, a „RID broj“ = Najava.OnBroj (isto čita frmRIDPoNajavama) – jedino mesto rasporeda
            RidIOm(n, g == 1 ? p.RIDBroj1 : p.RIDBroj2, g == 1 ? p.OMBroj1 : p.OMBroj2);

            // prazno / tovareno i tip prevoza
            bool prazno = listovi.Count > 0 ? listovi.All(l => l.Prazna) : neto.HasValue ? neto.Value == 0m : n.RobaNHM != 0 && s.Nhm.TryGetValue(n.RobaNHM, out var br) && Cifre(br).StartsWith("99", StringComparison.Ordinal);
            // tovareno: prazna kola po tovarnom listu (CUV / 9922) su prazna i kada agent ima neto (tara upisana kao neto – proveriti)
            n.Tovareno = prazno ? 0 : 1;
            if (prazno && neto.HasValue && neto.Value > 0m) n.Oznaci("NetoTezinaM", "kola su prazna po tovarnom listu, a neto je " + neto.Value.ToString("0.###", CultureInfo.InvariantCulture) + " t – proveriti");
            if (domaci) n.TipPrevoza = prazno ? TipUnutrasnjiPrazan : TipUnutrasnjiPun;
            else if (prazno) n.TipPrevoza = TipPrazno;
            else n.TipPrevoza = (g == 2 && !tranzit) ? TipIzvozTovareno : TipUvozTranzitTovareno;

            // vremena: poslednji ETA za Stanicu 1 (primanje) i ETD / ETA za Stanicu 3 (predaja); stvarna vremena se ne znaju
            n.TrebaPrimanje = domaci || tranzit || g == 1;
            n.TrebaPredaja = !domaci && (tranzit || g == 2);
            if (n.TrebaPrimanje)
            {
                n.PredvidjenoPrimanje = Poslednji(p, domaci ? p.OtpravnaID : p.Stanica1ID, g, s, out nap, "ETA");
                if (nap.Length > 0) n.Oznaci("PredvidjenoPrimanje", nap);
            }
            if (n.TrebaPredaja)
            {
                n.PredvidjenaPredaja = Poslednji(p, p.Stanica3ID, g, s, out nap, "ETD", "ETA");
                if (nap.Length > 0) n.Oznaci("PredvidjenaPredaja", nap);
            }

            n.Status = 1;
            // „Dokumentacija“ (chkCIM u frmNajava): tovarni list grupe je stigao (CIM ili CUV) – grupa bez dokumenta se i ne prebacuje
            n.CIM = listovi.Count > 0 || ImaGrupu(p, g);

            // relacija i komentar
            // nazivi iz dbo.Stanice (izabrane stanice), inače naziv iz posla
            string rel = NazivStanice(n, "Otpravna", otp, s) + " – " + NazivStanice(n, "Uputna", upt, s);
            string s1 = NajavaIzTmpStanice.OcekujeUlaznuGranicu(p, g) ? NazivStanice(n, "OtpravnaGr", gr1, s) : "";
            string s3 = NajavaIzTmpStanice.OcekujeIzlaznuGranicu(p, g) ? NazivStanice(n, "UputnaGr", gr3, s) : "";
            if (s1.Length > 0 && s3.Length > 0) rel += " (" + s1 + " → " + s3 + ")";
            else if (s1.Length > 0) rel += " (" + s1 + " →)";
            else if (s3.Length > 0) rel += " (→ " + s3 + ")";
            n.PrevozniPut = Skrati(rel, MaxPrevozniPut);
            string um = UtovarnoMestoNajave(p, g, s);
            n.Komentar = Skrati(PrefiksKomentara + p.ID + ", grupa " + g + ((p.Referenca ?? "").Trim().Length > 0 ? ", ref. " + p.Referenca.Trim() : "") + (um.Length > 0 ? ", u.m. " + um : ""), MaxKomentar);

            n.AdHoc = false; n.Faktura = ""; n.Zadatak = ""; n.DispecerRID = ""; n.PorudzbinaID = 0; n.TehnologijaID = 1;   // TehnologijaID 1 – kao u ručnim najavama n.DodatnoPorudzbina = ""; n.NapomenaPriprema = "";

            // zašto partnera nema (poruka posle upisa)
            if (n.PartnerKP.Contains("Posiljalac")) n.Oznaci("Posiljalac", p.Posiljalac(g).HasValue ? "pošiljalac iz r1 nije u šifarniku partnera" : "agent nema pošiljaoca (r1) za ovu grupu");
            if (n.PartnerKP.Contains("Primalac")) n.Oznaci("Primalac", g == 2 && !tranzit && !domaci ? "KP nije poslednji u lancu (odlazak) – primaoca agent ne čuva" : "agent nije pronašao primaoca");
            if (n.PartnerKP.Contains("Prevoznik")) n.Oznaci("Prevoznik", g == 2 && !tranzit && !domaci ? (izOveGrupe ? "KP je prvi u lancu (odlazak) – u ručnim najavama izvoza „Preuzima od“ je najčešće pošiljalac" : "„Preuzima od“ u poslu je prevoznik grupe 1") : "agent nije pronašao prevoznika od kog KP preuzima");
            if (n.PartnerKP.Contains("PrevoznikZa")) n.Oznaci("PrevoznikZa", "agent nije pronašao kome KP predaje");
            if (n.PartnerKP.Contains("Platilac")) n.Oznaci("Platilac", "agent nije pronašao platioca");
            return n;
        }

        /// <summary>Natpisi polja kao u frmNajava (poruka posle upisa).</summary>
        public static readonly Dictionary<string, string> Natpisi = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["BrojNajave"] = "Broj najave", ["Posiljalac"] = "Pošiljalac", ["Primalac"] = "Primalac", ["Prevoznik"] = "Preuzima od", ["PrevoznikZa"] = "Predaje za",
            ["Platilac"] = "Platilac", ["Otpravna"] = "Otpravna", ["Uputna"] = "Uputna", ["OtpravnaGr"] = "Otpravna granična", ["UputnaGr"] = "Uputna granična",
            ["Granicna"] = "Trenutna", ["RobaNHM"] = "NHM", ["RobaNhm2"] = "NHM 2", ["Tezina"] = "Bruto", ["NetoTezinaM"] = "Neto", ["BrojKola"] = "Broj kola",
            ["Duzina"] = "Dužina", ["SerijaVagona"] = "Serija", ["PredvidjenoPrimanje"] = "Predviđeno primanje", ["PredvidjenaPredaja"] = "Predviđena predaja",
        };

        /// <summary>
        /// Spisak za poruku posle upisa: partneri za koje je upisan Kombinovani prevoz, stanice po sličnom nazivu i nepronađene stanice, i polja
        /// koja su ostala prazna (0 / '' / 1900-01-01) sa razlogom kada je poznat. Neto 0 kod praznih kola, NHM 2 bez povratka i vremena koja se za
        /// grupu ne očekuju se ne navode.
        /// </summary>
        public static List<string> ZaProveru(PredlogNajave n)
        {
            var l = new List<string>();
            Func<string, string> razlog = polje => { string x; return n.Napomene.TryGetValue(polje, out x) && x.Length > 0 ? " (" + x + ")" : ""; };
            foreach (string polje in new[] { "Platilac", "Posiljalac", "Primalac", "Prevoznik", "PrevoznikZa" })
                if (n.PartnerKP.Contains(polje)) l.Add(Natpisi[polje] + " – upisan Kombinovani prevoz – proveriti i dopuniti" + razlog(polje));
            foreach (string polje in new[] { "Otpravna", "Uputna", "OtpravnaGr", "UputnaGr" })
            {
                string x;
                IzborStanice iz;
                if (n.StanicaPoSlicnom.TryGetValue(polje, out x)) l.Add(Natpisi[polje] + " – stanica po sličnom nazivu: " + x + " – proveriti");
                else if (n.StanicaNijePronadjena.Contains(polje)) l.Add(Natpisi[polje] + " – stanica nije pronađena – izaberite ručno" + razlog(polje));
                else if (n.StanicePolja.TryGetValue(polje, out iz) && iz.Proveriti) l.Add(Natpisi[polje] + " – " + iz.ID + " " + iz.Opis + " (" + iz.Obrazlozenje + ")");
            }
            Action<string, bool> prazno = (polje, da) => { if (da) l.Add(Natpisi[polje] + " – prazno" + razlog(polje)); };
            prazno("BrojNajave", (n.BrojNajave ?? "").Trim().Length == 0);
            prazno("RobaNHM", n.RobaNHM == 0);
            prazno("RobaNhm2", n.ImaPovrat == 1 && n.RobaNhm2 == 0);
            prazno("Tezina", n.Tezina == 0m);
            prazno("NetoTezinaM", n.Tovareno == 1 && n.NetoTezinaM == 0m);
            prazno("BrojKola", n.BrojKola == 0);
            prazno("Duzina", n.Duzina == 0m);
            prazno("SerijaVagona", (n.SerijaVagona ?? "").Trim().Length == 0);
            prazno("PredvidjenoPrimanje", n.TrebaPrimanje && n.PredvidjenoPrimanje <= PrazanDatum);
            prazno("PredvidjenaPredaja", n.TrebaPredaja && n.PredvidjenaPredaja <= PrazanDatum);
            return l;
        }

        /// <summary>Komentar najave po kom se prepoznaje da je grupa već prebačena (i bez kolona NajavaID1/2).</summary>
        public static string KomentarZaPretragu(int jobId, int grupa) => PrefiksKomentara + jobId + ", grupa " + grupa;
    }
}
