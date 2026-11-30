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
    //  - Bez pregleda i bez provere obaveznih polja (odluka 30.11.): šta nema u podacima agenta → 0 / '' / 1900-01-01; stanica bez jednoznačnog
    //    poklapanja po nazivu → 0. Ništa ne blokira upis; posle upisa korisnik dobija spisak polja koja su ostala prazna (PraznaPolja).
    //  - Granična stanica koje u grupi nema (grupa 1 nema izlaznu, grupa 2 ulaznu, domaći nijednu) → „Nema“ (424), kao u frmNajava.

    /// <summary>Tovarni list grupe (zapis „TL:“ u tmpJobsPolje): obrazac (CIM/CUV/…), prazna kola, smer i vrsta lista.</summary>
    public sealed class TmpListZaNajavu
    {
        public string Obrazac = "";
        public bool Prazna;
        public int Smer;
        public string VrstaLista = "";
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
        public List<TmpListZaNajavu> Listovi = new List<TmpListZaNajavu>();
        public List<TmpDogadjajZaNajavu> Dogadjaji = new List<TmpDogadjajZaNajavu>();

        public int? NajavaID(int g) => g == 1 ? NajavaID1 : NajavaID2;
        public string Stanje(int g) => ((g == 1 ? StanjeGrupe1 : StanjeGrupe2) ?? "").Trim().ToUpperInvariant();
    }

    public sealed class StanicaNajave
    {
        public int ID;
        public string Naziv = "";
        public StanicaNajave() { }
        public StanicaNajave(int id, string naziv) { ID = id; Naziv = (naziv ?? "").Trim(); }
        public override string ToString() => ID + " " + Naziv;
    }

    public sealed class OpStanicaNajave
    {
        public int ID;
        public string Naziv = "";
        public int? IzvorniID;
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

    public enum StanjeStanice { Nema, Jedna, PoIzvornomID, ViseKandidata, NijedanKandidat }

    public sealed class UparenaStanica
    {
        public int? OpID;
        public string OpNaziv = "";
        public int? ID;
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

        /// <summary>Polje → zašto je prazno ili šta treba proveriti (poruka posle upisa).</summary>
        public Dictionary<string, string> Napomene = new Dictionary<string, string>(StringComparer.Ordinal);
        /// <summary>Stanice: polje (Otpravna, Uputna, OtpravnaGr, UputnaGr) → rezultat poređenja po nazivu.</summary>
        public Dictionary<string, UparenaStanica> Stanice = new Dictionary<string, UparenaStanica>(StringComparer.Ordinal);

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
        /// <summary>TipSaobPrevoza: 1 unutrašnji prazan, 2 unutrašnji pun, 3 uvoz/izvoz/tranzit prazno, 4 uvoz/tranzit tovareno, 5 izvoz tovareno.</summary>
        public const int TipUnutrasnjiPrazan = 1, TipUnutrasnjiPun = 2, TipPrazno = 3, TipUvozTranzitTovareno = 4, TipIzvozTovareno = 5;
        /// <summary>Najduže vrednosti koje dbo.Najava / InsertNajava primaju (duže se odseca u pregledu, da upis ne padne).</summary>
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

        /// <summary>
        /// OP_Stanice → dbo.stanice: tačno jedno poklapanje po nazivu → ta stanica (IzvorniID koji se ne slaže je samo napomena); više istoimenih →
        /// ona koja je IzvorniID, inače prazno uz kandidate; nijedno → prazno uz kandidate (IzvorniID prvi, zatim stanice koje počinju istom rečju).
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
                r.ID = isti[0].ID; r.Stanje = StanjeStanice.Jedna;
                if (izvorna != null && izvorna.ID != isti[0].ID) r.Napomena = "IzvorniID " + izvorna.ID + " („" + izvorna.Naziv + "“) se ne slaže – uzeta stanica po nazivu";
                return r;
            }
            if (isti.Count > 1)
            {
                r.Kandidati = isti.ToList();
                if (izvorna != null && isti.Any(x => x.ID == izvorna.ID))
                {
                    r.ID = izvorna.ID; r.Stanje = StanjeStanice.PoIzvornomID;
                    r.Napomena = "više stanica „" + op.Naziv + "“ (" + string.Join(", ", isti.Select(x => x.ID)) + ") – izabrana po IzvorniID";
                }
                else { r.Stanje = StanjeStanice.ViseKandidata; r.Napomena = "više stanica „" + op.Naziv + "“ – izaberite"; }
                return r;
            }
            r.Stanje = StanjeStanice.NijedanKandidat;
            r.Napomena = "„" + op.Naziv + "“ nije u šifarniku stanica najave – izaberite";
            string prva = NormalizujNaziv(op.Naziv).Split(' ')[0];
            if (izvorna != null) r.Kandidati.Add(izvorna);
            foreach (var x in s.Stanice)
            {
                if (r.Kandidati.Count >= 8) break;
                if (prva.Length >= 3 && NormalizujNaziv(x.Naziv).StartsWith(prva, StringComparison.Ordinal) && !r.Kandidati.Contains(x)) r.Kandidati.Add(x);
            }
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
        private static bool JeTranzit(TmpPosaoZaNajavu p) => VrstaPosla(p) == "TRANZIT" || p.Listovi.Any(l => l.GrupaPosla == 1 && (l.VrstaLista ?? "").ToUpperInvariant() == "TRANZIT");
        private static bool JeDomaci(TmpPosaoZaNajavu p) => VrstaPosla(p) == "DOMACI" || p.Listovi.Any(l => l.GrupaPosla == 1 && (l.VrstaLista ?? "").ToUpperInvariant() == "DOMACI");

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
                else if (!ImaGrupu(p, g)) { if (st.Length == 0) continue; x.Razlog = "nema dokumenta (" + st + ")"; }
                else x.Prebacuje = true;
                l.Add(x);
            }
            return l;
        }

        // ---------------------------------------------------------------------------------------------------- predlog

        // Partner iz posla; nepostojeća šifra → 0. Partner bez oznake (Pošiljalac / Prevoznik / Primalac) se upisuje, uz napomenu – u frmNajava ga
        // padajuća lista ne prikazuje, pa ga korisnik tamo vidi kao prazno polje.
        private static int Partner(PredlogNajave n, string polje, int? id, HashSet<int> oznaka, string natpisOznake, SifarnikNajave s)
        {
            if (!id.HasValue) return 0;
            string naziv;
            if (!s.Partneri.TryGetValue(id.Value, out naziv)) { n.Oznaci(polje, "partner " + id + " ne postoji u šifarniku – upisano 0"); return 0; }
            if (oznaka != null && oznaka.Count > 0 && !oznaka.Contains(id.Value))
                n.Oznaci(polje, "„" + naziv.Trim() + "“ nema oznaku „" + natpisOznake + "“ u šifarniku partnera (u frmNajava nije u listi)");
            return id.Value;
        }

        private static string Skrati(string s, int max) { s = (s ?? "").Trim(); return s.Length <= max ? s : s.Substring(0, max); }

        private static string NazivOp(int? id, SifarnikNajave s)
        {
            OpStanicaNajave o;
            return id.HasValue && s.OpStanice.TryGetValue(id.Value, out o) ? o.Naziv.Trim() : "";
        }

        // OP_Stanice → dbo.stanice; bez jednoznačnog poklapanja po nazivu → 0 (kandidati u napomeni). Granična koje nema → „Nema“ (424).
        private static int Stanica(PredlogNajave n, string polje, int? opId, SifarnikNajave s, bool granicna)
        {
            var u = UpariStanicu(opId, s);
            n.Stanice[polje] = u;
            if (u.ID.HasValue)
            {
                if (u.Napomena.Length > 0) n.Oznaci(polje, u.Napomena);
                return u.ID.Value;
            }
            if (u.Stanje == StanjeStanice.Nema) return granicna ? s.NemaStanice : 0;
            n.Oznaci(polje, u.Napomena.Replace(" – izaberite", "") + " – upisano 0" + (u.Kandidati.Count > 0 ? " (kandidati: " + string.Join(", ", u.Kandidati.Select(k => k.ID + " " + k.Naziv)) + ")" : ""));
            return 0;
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
        public static PredlogNajave Predlog(TmpPosaoZaNajavu p, int g, SifarnikNajave s, string korisnik)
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
            n.Otpravna = Stanica(n, "Otpravna", otp, s, false);
            n.Uputna = Stanica(n, "Uputna", upt, s, false);
            // granične: grupa 1 = ulazna (Stanica1), grupa 2 = izlazna (Stanica3), tranzit obe, domaći nijedna; „nema“ = stanica Nema (424), ne 0
            int? gr1 = domaci ? null : (tranzit || g == 1) ? p.Stanica1ID : null;
            int? gr3 = domaci ? null : (tranzit || g == 2) ? p.Stanica3ID : null;
            n.OtpravnaGr = Stanica(n, "OtpravnaGr", gr1, s, true);
            n.UputnaGr = Stanica(n, "UputnaGr", gr3, s, true);
            if (!domaci && (tranzit || g == 1) && !p.Stanica1ID.HasValue) n.Oznaci("OtpravnaGr", "agent nije pronašao ulaznu graničnu stanicu");
            if (!domaci && (tranzit || g == 2) && !p.Stanica3ID.HasValue) n.Oznaci("UputnaGr", "agent nije pronašao izlaznu graničnu stanicu");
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
            int? prim = izOveGrupe ? p.PredajePartneruID : null;
            n.Primalac = Partner(n, "Primalac", prim, s.OznakaPrimalac, "Primalac", s);
            n.Posiljalac = 0;   // r1 agent ne čuva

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
            n.RidBroj = Skrati(g == 1 ? p.RIDBroj1 : p.RIDBroj2, MaxRid);
            n.Rid = n.RidBroj.Length > 0;
            n.OnBroj = Skrati(g == 1 ? p.OMBroj1 : p.OMBroj2, MaxRid);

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
            string rel = NazivOp(otp, s) + " – " + NazivOp(upt, s);
            string s1 = NazivOp(gr1, s), s3 = NazivOp(gr3, s);
            if (s1.Length > 0 && s3.Length > 0) rel += " (" + s1 + " → " + s3 + ")";
            else if (s1.Length > 0) rel += " (" + s1 + " →)";
            else if (s3.Length > 0) rel += " (→ " + s3 + ")";
            n.PrevozniPut = Skrati(rel, MaxPrevozniPut);
            n.Komentar = Skrati(PrefiksKomentara + p.ID + ", grupa " + g + ((p.Referenca ?? "").Trim().Length > 0 ? ", ref. " + p.Referenca.Trim() : ""), MaxKomentar);

            n.AdHoc = false; n.Faktura = ""; n.Zadatak = ""; n.DispecerRID = ""; n.PorudzbinaID = 0; n.TehnologijaID = 0; n.DodatnoPorudzbina = ""; n.NapomenaPriprema = "";

            // zašto su partneri prazni (poruka posle upisa)
            n.Oznaci("Posiljalac", "pošiljaoca (r1) agent ne čuva");
            if (n.Primalac == 0) n.Oznaci("Primalac", g == 2 && !tranzit && !domaci ? "KP nije poslednji u lancu (odlazak) – primaoca agent ne čuva" : "agent nije pronašao primaoca");
            if (n.Prevoznik == 0) n.Oznaci("Prevoznik", g == 2 && !tranzit && !domaci ? (izOveGrupe ? "KP je prvi u lancu (odlazak) – u ručnim najavama izvoza „Preuzima od“ je najčešće pošiljalac" : "„Preuzima od“ u poslu je prevoznik grupe 1") : "agent nije pronašao prevoznika od kog KP preuzima");
            if (n.PrevoznikZa == 0) n.Oznaci("PrevoznikZa", "agent nije pronašao kome KP predaje");
            if (n.Platilac == 0) n.Oznaci("Platilac", "agent nije pronašao platioca");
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
        /// Polja koja su ostala prazna (0 / '' / 1900-01-01) – za poruku posle upisa, sa razlogom kada je poznat. Neto 0 kod praznih kola,
        /// NHM 2 bez povratka i vremena koja se za grupu ne očekuju se ne navode.
        /// </summary>
        public static List<string> PraznaPolja(PredlogNajave n)
        {
            var prazna = new List<string>();
            Action<string, bool> dodaj = (polje, prazno) =>
            {
                if (!prazno) return;
                string nap;
                prazna.Add(Natpisi[polje] + (n.Napomene.TryGetValue(polje, out nap) && nap.Length > 0 ? " (" + nap + ")" : ""));
            };
            dodaj("BrojNajave", (n.BrojNajave ?? "").Trim().Length == 0);
            dodaj("Platilac", n.Platilac == 0);
            dodaj("Posiljalac", n.Posiljalac == 0);
            dodaj("Primalac", n.Primalac == 0);
            dodaj("Prevoznik", n.Prevoznik == 0);
            dodaj("PrevoznikZa", n.PrevoznikZa == 0);
            dodaj("Otpravna", n.Otpravna == 0);
            dodaj("Uputna", n.Uputna == 0);
            dodaj("OtpravnaGr", n.OtpravnaGr == 0);
            dodaj("UputnaGr", n.UputnaGr == 0);
            dodaj("Granicna", n.Granicna == 0);
            dodaj("RobaNHM", n.RobaNHM == 0);
            dodaj("RobaNhm2", n.ImaPovrat == 1 && n.RobaNhm2 == 0);
            dodaj("Tezina", n.Tezina == 0m);
            dodaj("NetoTezinaM", n.Tovareno == 1 && n.NetoTezinaM == 0m);
            dodaj("BrojKola", n.BrojKola == 0);
            dodaj("Duzina", n.Duzina == 0m);
            dodaj("SerijaVagona", (n.SerijaVagona ?? "").Trim().Length == 0);
            dodaj("PredvidjenoPrimanje", n.TrebaPrimanje && n.PredvidjenoPrimanje <= PrazanDatum);
            dodaj("PredvidjenaPredaja", n.TrebaPredaja && n.PredvidjenaPredaja <= PrazanDatum);
            return prazna;
        }

        /// <summary>Komentar najave po kom se prepoznaje da je grupa već prebačena (i bez kolona NajavaID1/2).</summary>
        public static string KomentarZaPretragu(int jobId, int grupa) => PrefiksKomentara + jobId + ", grupa " + grupa;
    }
}
