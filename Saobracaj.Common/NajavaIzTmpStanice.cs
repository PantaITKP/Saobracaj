using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Saobracaj.Common
{
    // „Prebaci u najavu sa teretnicom“ – Dopuna 1 (PROMPT_PrebaciUNajavu_teretnica_dopuna1, odluka korisnika 8.12.2026. u 13:34):
    // sve stanice koje dugme upisuje u dbo (najava: Otpravna, Uputna, granične; teretnica: StanicaOd/Do/Popisa, stavke Otpravna/Uputna/Uvozna/Izvozna)
    // biraju se DIREKTNO iz šifarnika dbo.Stanice (isti koji koriste padajuće liste frmTeretnica i frmNajava), ne prevodom OP_Stanice → dbo.stanice.
    // Pravilo, redom – prvo što da JEDAN siguran pogodak:
    //  1. ŠIFRA sa dokumenta („72 12601-1“, „0073 02022-2“, „šifra stanice 55127407“ u tekstu/rubrici polja agenta; r62 = otpravna lista) prema dbo.Stanice.Kod
    //     (strane stanice: zemlja + 5 cifara + kontrolna = 8 cifara; srpske: 5 + kontrolna = 6 cifara). Više stanica sa istom šifrom (Prijepolje Teretna i
    //     Prijepolje gr. imaju 157123) nije siguran pogodak.
    //  2. NAZIV: (a) pun naziv stanice iz teksta dokumenta („Niš RANŽIRNA“, „Prijepolje gr.“); (b) naziv iz posla (tekst koji je agent upisao) samo kada je
    //     jedini u šifarniku – „gr.“, „teretna“, „ranžirna“ kao jedina razlika (Niš / Niš ranžirna) = više kandidata, nije siguran pogodak.
    //  3. PRAKSA: među kandidatima iz 1–2 stanica koju su korisnici najčešće birali u poslednjih ~650 ručnih teretnica i najava (granice: Otpravnagr/Uputnagr
    //     najava + Od/Do teretnica; ostalo: Otpravna/Uputna najava + Od/Do teretnica) – najmanje 3 izbora i bar dvostruko više od sledeće.
    //  4. Inače stanica ostaje PRAZNA i korisnik je bira u potvrdi (padajuća lista dbo.Stanice); ne pogađa se.
    // Stanica 1, 2 i 3 (granice i stanica u Srbiji) se biraju samo među stanicama koje nisu strane (Drzava SRB ili prazno): „KAPIKULE“ i „KELEBIA“ u
    // tekstu prelaza su strana strana granice. planiranje.OP_Stanice se koristi SAMO da se pročita naziv koji je agent upisao u posao (tekst „iz posla“) –
    // njen IzvorniID i ID se ne prevode u dbo.
    // Uputna po teretnici: kada grupa ima više teretnica (3698: Thriasio i Sindos), naziv stanice iz imena fajla spiska („12.06_SINDOS..xls“) iste zemlje
    // kao uputna posla predlaže Uvoznu te teretnice (uz „proveriti“).

    public enum IzvorStanice { Nema = 0, Sifra = 1, Naziv = 2, Praksa = 3, Korisnik = 4 }

    /// <summary>Polje stanice iz planiranje.tmpJobsPolje (tekst sa dokumenta koji je agent pročitao).</summary>
    public sealed class PoljeStanice
    {
        public string Kolona = "", Tekst = "", Rubrika = "";
        public int? Pouzdanost;
        /// <summary>Korisnik je stanicu ručno izmenio u poslu – tekst dokumenta više ne važi.</summary>
        public bool Rucno;
    }

    /// <summary>Izbor jedne stanice iz dbo.Stanice (jedno mesto posla za grupu) – predlog, izvor i kandidati; korisnik ga menja u potvrdi.</summary>
    public sealed class IzborStanice
    {
        /// <summary>Otpravna, Uputna, Stanica1, Stanica2, Stanica3 ili „Uvozna:&lt;tmp teretnica&gt;“.</summary>
        public string Slot = "";
        public string Natpis = "";
        /// <summary>Koja polja u dbo puni („najava Uputna, teretnica Do“).</summary>
        public string Koristi = "";
        public int? OpID;
        public string NazivPosla = "";
        public int? ID;
        public string Opis = "";
        public IzvorStanice Izvor;
        public string Obrazlozenje = "";
        public bool Proveriti, SamoSrbija, PoSlicnomNazivu;
        public bool Obavezna = true;
        public List<StanicaNajave> Kandidati = new List<StanicaNajave>();

        public string IzvorTekst
        {
            get
            {
                switch (Izvor)
                {
                    case IzvorStanice.Sifra: return "dokument – šifra";
                    case IzvorStanice.Naziv: return "naziv";
                    case IzvorStanice.Praksa: return "praksa";
                    case IzvorStanice.Korisnik: return "izbor korisnika";
                    default: return "nije pronađena";
                }
            }
        }

        /// <summary>„225 Niš ranžirna (dokument – šifra)“ / „nije izabrana“.</summary>
        public string Opisano => ID.HasValue ? ID.Value.ToString(CultureInfo.InvariantCulture) + " " + Opis + " (" + IzvorTekst + ")" : "nije izabrana";

        /// <summary>Korisnik je u potvrdi izabrao stanicu iz padajuće liste.</summary>
        public void IzaberiRucno(int id, string opis)
        {
            if (ID.HasValue && ID.Value == id) return;
            string bilo = ID.HasValue ? "predlog " + ID.Value + " " + Opis + " (" + IzvorTekst + ")" : "predloga nije bilo";
            ID = id; Opis = (opis ?? "").Trim(); Izvor = IzvorStanice.Korisnik; Proveriti = false; PoSlicnomNazivu = false;
            Obrazlozenje = "izbor korisnika u potvrdi (" + bilo + ")";
        }
    }

    /// <summary>Stanice jedne grupe posla: mesta posla (Otpravna, Uputna, Stanica 1–3) i uputna po teretnici.</summary>
    public sealed class StaniceGrupe
    {
        public int JobID, Grupa;
        public List<IzborStanice> Slotovi = new List<IzborStanice>();
        /// <summary>tmp teretnica → Uvozna te teretnice kada se razlikuje od uputne grupe (ime fajla spiska).</summary>
        public Dictionary<int, IzborStanice> UvoznaTeretnice = new Dictionary<int, IzborStanice>();
        public IzborStanice Slot(string k) => Slotovi.FirstOrDefault(x => x.Slot == k);
        public IEnumerable<IzborStanice> Svi => Slotovi.Concat(UvoznaTeretnice.OrderBy(x => x.Key).Select(x => x.Value));
        /// <summary>Obavezne stanice koje nisu izabrane – blokiraju upis grupe dok ih korisnik ne izabere.</summary>
        public List<IzborStanice> Prazne => Svi.Where(x => x.Obavezna && !x.ID.HasValue).ToList();
    }

    public static class NajavaIzTmpStanice
    {
        public const string Otpravna = "Otpravna", Uputna = "Uputna", Stanica1 = "Stanica1", Stanica2 = "Stanica2", Stanica3 = "Stanica3";
        public const string PrefiksUvozne = "Uvozna:";
        /// <summary>Praksa: najmanje toliko izbora i bar dvostruko više od sledećeg kandidata.</summary>
        public const int MinPraksa = 3;

        public static readonly Dictionary<string, string> Natpisi = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Otpravna] = "Otpravna lista (r16)", [Uputna] = "Uputna lista (r10)", [Stanica1] = "Ulazna granica (Stanica 1)",
            [Stanica2] = "Stanica u Srbiji (Stanica 2)", [Stanica3] = "Izlazna granica (Stanica 3)",
        };

        // ------------------------------------------------------------------------------------------------ mesta posla po grupi

        /// <summary>Mesto posla za Otpravnu najave (i Izvoznu teretnice): grupa 1 / tranzit / domaći = otpravna lista; grupa 2 = Stanica 2.</summary>
        public static string SlotOtpravne(TmpPosaoZaNajavu p, int g)
        {
            if (NajavaIzTmp.JeTranzit(p) || NajavaIzTmp.JeDomaci(p) || g == 1) return Otpravna;
            return p.Stanica2ID.HasValue ? Stanica2 : Otpravna;
        }

        /// <summary>Mesto posla za Uputnu najave (i Uvoznu teretnice): grupa 1 = Stanica 2; grupa 2 / tranzit / domaći = uputna lista.</summary>
        public static string SlotUputne(TmpPosaoZaNajavu p, int g)
        {
            if (NajavaIzTmp.JeTranzit(p) || NajavaIzTmp.JeDomaci(p) || g == 2) return Uputna;
            return p.Stanica2ID.HasValue ? Stanica2 : Uputna;
        }

        public static bool OcekujeUlaznuGranicu(TmpPosaoZaNajavu p, int g) => !NajavaIzTmp.JeDomaci(p) && (NajavaIzTmp.JeTranzit(p) || g == 1);
        public static bool OcekujeIzlaznuGranicu(TmpPosaoZaNajavu p, int g) => !NajavaIzTmp.JeDomaci(p) && (NajavaIzTmp.JeTranzit(p) || g == 2);

        /// <summary>Deo puta KP (teretnica Od / Do) kao mesta posla – isto pravilo kao NajavaIzTmpTeretnica.DeoPuta / agent UpisUBazu.DeoPutaTeretnice.</summary>
        public static void DeoPutaSlotovi(TmpPosaoZaNajavu p, int g, TmpTeretnicaZaNajavu t, out string od, out string @do)
        {
            bool tranzit = NajavaIzTmp.JeTranzit(p), domaci = NajavaIzTmp.JeDomaci(p);
            if (tranzit || domaci) { od = Stanica1; @do = Stanica3; }
            else if (g == 2) { od = p.Stanica2ID.HasValue ? Stanica2 : Stanica1; @do = Stanica3; }
            else if (p.Stanica2ID.HasValue) { od = Stanica1; @do = Stanica2; }
            else { od = Stanica1; @do = Stanica3; }
            if (domaci)
            {
                if (!p.Stanica1ID.HasValue && (t == null || !t.StanicaOd.HasValue)) od = Otpravna;
                if (!p.Stanica3ID.HasValue && (t == null || !t.StanicaDo.HasValue)) @do = Uputna;
            }
        }

        private static int? OpPosla(TmpPosaoZaNajavu p, string slot)
        {
            switch (slot)
            {
                case Otpravna: return p.OtpravnaID;
                case Uputna: return p.UputnaID;
                case Stanica1: return p.Stanica1ID;
                case Stanica2: return p.Stanica2ID;
                case Stanica3: return p.Stanica3ID;
                default: return null;
            }
        }

        /// <summary>
        /// Predlog stanica grupe iz dbo.Stanice (pravilo u zaglavlju fajla). zaNajavu = false: samo teretnica uz postojeću najavu (granične najave se ne traže).
        /// </summary>
        public static StaniceGrupe Predlozi(TmpPosaoZaNajavu p, int g, SifarnikNajave s, IEnumerable<TmpTeretnicaZaNajavu> sve = null, bool zaNajavu = true)
        {
            var st = new StaniceGrupe { JobID = p.ID, Grupa = g };
            var aktivne = sve == null ? new List<TmpTeretnicaZaNajavu>() : NajavaIzTmpTeretnica.AktivneGrupe(p, g, sve).Where(t => !t.TeretnicaID.HasValue).ToList();
            var prva = aktivne.FirstOrDefault();
            string otp = SlotOtpravne(p, g), upt = SlotUputne(p, g), od, @do;
            DeoPutaSlotovi(p, g, prva, out od, out @do);

            var koristi = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            Action<string, string> dodaj = (k, opis) => { List<string> l; if (!koristi.TryGetValue(k, out l)) koristi[k] = l = new List<string>(); l.Add(opis); };
            if (zaNajavu) dodaj(otp, "najava Otpravna");
            if (aktivne.Count > 0) dodaj(otp, "teretnica Izvozna");
            if (zaNajavu) dodaj(upt, "najava Uputna");
            if (aktivne.Count > 0) dodaj(upt, "teretnica Uvozna");
            if (zaNajavu && OcekujeUlaznuGranicu(p, g)) dodaj(Stanica1, "najava Otpravna granična");
            if (zaNajavu && OcekujeIzlaznuGranicu(p, g)) dodaj(Stanica3, "najava Uputna granična");
            if (aktivne.Count > 0) { dodaj(od, "teretnica Od / Popisa"); dodaj(@do, "teretnica Do"); }

            var redosled = new[] { Otpravna, Stanica1, Stanica2, Stanica3, Uputna }.Where(koristi.ContainsKey).ToList();
            // najpre mesta koja agent ima u poslu, pa ona bez stanice (ta isključuju već izabrane – „Subotica gr- Presevo gr“ za Stanicu 3 posle Subotice)
            Func<string, int?> op = k =>
            {
                int? x = OpPosla(p, k);
                if (!x.HasValue && prva != null && k == od && (k == Stanica1 || k == Stanica3)) x = prva.StanicaOd;
                if (!x.HasValue && prva != null && k == @do && (k == Stanica1 || k == Stanica3)) x = prva.StanicaDo;
                return x;
            };
            foreach (string k in redosled.OrderBy(k => op(k).HasValue ? 0 : 1).ThenBy(k => redosled.IndexOf(k)))
            {
                var iz = Izaberi(k, op(k), p, s, st.Slotovi.Where(x => x.ID.HasValue).Select(x => x.ID.Value));
                iz.Koristi = string.Join(", ", koristi[k]);
                st.Slotovi.Add(iz);
            }
            st.Slotovi = st.Slotovi.OrderBy(x => redosled.IndexOf(x.Slot)).ToList();

            // uputna po teretnici (ime fajla spiska) – samo kada je uputna grupe uputna lista (strana stanica)
            var u = st.Slot(upt);
            if (upt == Uputna && u != null && u.ID.HasValue)
                foreach (var t in aktivne)
                {
                    var x = UvoznaIzFajla(t, u, s);
                    if (x != null) st.UvoznaTeretnice[t.ID] = x;
                }
            return st;
        }

        // ------------------------------------------------------------------------------------------------ jedno mesto

        private static readonly Regex SifraUic = new Regex(@"(?<!\d)(?:00)?(\d{2})\s?(\d{5})\s?-\s?(\d)(?!\d)");
        private static readonly Regex SifraStanice = new Regex(@"(?:šifra|sifra)\s+stanice\s*(\d{2})(\d{5})(\d)(?!\d)", RegexOptions.IgnoreCase);

        /// <summary>Šifre stanica u tekstu kao 8 cifara (zemlja + 5 + kontrolna): „72 12601-1“ → „72126011“, „0073 02022-2“ → „73020222“.</summary>
        public static List<string> Sifre(string tekst)
        {
            var l = new List<string>();
            if (string.IsNullOrEmpty(tekst)) return l;
            foreach (Match m in SifraUic.Matches(tekst)) l.Add(m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value);
            foreach (Match m in SifraStanice.Matches(tekst)) l.Add(m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value);
            return l.Distinct().ToList();
        }

        private static string Cifre(string s) => new string((s ?? "").Where(char.IsDigit).ToArray());

        /// <summary>Stanice dbo.Stanice sa šifrom (Kod): 8 cifara isto; srpska (72) i kao 6 cifara (stanica + kontrolna, „126011“).</summary>
        public static List<StanicaNajave> PoSifri(string sifra8, IEnumerable<StanicaNajave> stanice)
        {
            if (sifra8 == null || sifra8.Length != 8) return new List<StanicaNajave>();
            string zemlja = sifra8.Substring(0, 2), sest = sifra8.Substring(2);
            return stanice.Where(x =>
            {
                string k = Cifre(x.Kod);
                return k.Length > 0 && (k == sifra8 || (zemlja == "72" && k == sest));
            }).ToList();
        }

        /// <summary>Naziv za poređenje u tekstu: NajavaIzTmp.NormalizujNaziv + samo slova i cifre („Subotica gr-“ → „SUBOTICA GR“).</summary>
        public static string NormTekst(string s)
        {
            string n = NajavaIzTmp.NormalizujNaziv(s);
            n = Regex.Replace(n, @"[^A-Z0-9 ]", " ");
            return Regex.Replace(n, @"\s+", " ").Trim();
        }

        private static readonly HashSet<string> Oznake = new HashSet<string>(StringComparer.Ordinal) { "GR", "TERETNA", "RANZIRNA" };

        /// <summary>Osnova naziva bez „gr.“, „teretna“, „ranžirna“ („Niš ranžirna“ → „NIS“, „Prijepolje gr.“ → „PRIJEPOLJE“).</summary>
        public static string Osnova(string naziv) => string.Join(" ", NormTekst(naziv).Split(' ').Where(x => x.Length > 0 && !Oznake.Contains(x)));

        /// <summary>Stanica nije strana (Stanica 1–3 su u Srbiji): Drzava SRB ili nepoznata.</summary>
        public static bool NijeStrana(StanicaNajave x)
        {
            string d = (x.Drzava ?? "").Trim().ToUpperInvariant();
            return d.Length == 0 || d == "*" || d == "SRB" || d == "RS";
        }

        /// <summary>Stanice čiji se PUN naziv nalazi u tekstu (cele reči); kraći naziv sadržan u dužem pogotku se izbacuje („Prijepolje“ u „Prijepolje gr.“).</summary>
        public static List<StanicaNajave> NaziviUTekstu(string tekst, IEnumerable<StanicaNajave> stanice, int minDuzina = 3)
        {
            string t = " " + NormTekst(tekst) + " ";
            if (t.Trim().Length == 0) return new List<StanicaNajave>();
            var pog = new List<KeyValuePair<StanicaNajave, string>>();
            foreach (var x in stanice)
            {
                string n = NormTekst(x.Naziv);
                if (n.Length < minDuzina || !n.Any(char.IsLetter)) continue;
                if (t.IndexOf(" " + n + " ", StringComparison.Ordinal) >= 0) pog.Add(new KeyValuePair<StanicaNajave, string>(x, n));
            }
            return pog.Where(a => !pog.Any(b => b.Value.Length > a.Value.Length && (" " + b.Value + " ").IndexOf(" " + a.Value + " ", StringComparison.Ordinal) >= 0))
                .Select(a => a.Key).GroupBy(x => x.ID).Select(x => x.First()).ToList();
        }

        private static string NazivOp(int? id, SifarnikNajave s)
        {
            OpStanicaNajave o;
            return id.HasValue && s.OpStanice.TryGetValue(id.Value, out o) ? (o.Naziv ?? "").Trim() : "";
        }

        private static string Skrati(string s, int max)
        {
            s = Regex.Replace((s ?? "").Replace("\r", " ").Replace("\n", " / "), @"\s+", " ").Trim();
            return s.Length <= max ? s : s.Substring(0, max) + "…";
        }

        private static IzborStanice Pogodak(IzborStanice r, StanicaNajave x, IzvorStanice izvor, string zasto)
        {
            r.ID = x.ID; r.Opis = x.Naziv; r.Izvor = izvor; r.Obrazlozenje = zasto;
            return r;
        }

        /// <summary>Jedno mesto posla → stanica iz dbo.Stanice (šifra, naziv, praksa; inače prazno).</summary>
        public static IzborStanice Izaberi(string slot, int? opId, TmpPosaoZaNajavu p, SifarnikNajave s, IEnumerable<int> iskljuci = null)
        {
            string natpis;
            var r = new IzborStanice
            {
                Slot = slot, Natpis = Natpisi.TryGetValue(slot, out natpis) ? natpis : slot, OpID = opId, NazivPosla = NazivOp(opId, s),
                SamoSrbija = slot == Stanica1 || slot == Stanica2 || slot == Stanica3,
            };
            PoljeStanice polje = null;
            if (p.PoljaStanica != null) p.PoljaStanica.TryGetValue(slot + "ID", out polje);
            bool rucno = polje != null && polje.Rucno;
            var isk = new HashSet<int>(iskljuci ?? Enumerable.Empty<int>());
            // pogoci u tekstu se traže među svim stanicama zemlje, a već izabrane se izbacuju POSLE („Subotica gr.“ ne sme da ostavi „Subotica“)
            var zemlja = s.Stanice.Where(x => !r.SamoSrbija || NijeStrana(x)).ToList();
            var dozvoljene = zemlja.Where(x => !isk.Contains(x.ID)).ToList();
            string osnova = Osnova(r.NazivPosla);
            Func<List<StanicaNajave>, List<StanicaNajave>> istaOsnova = l => osnova.Length == 0 ? l : l.Where(x => Osnova(x.Naziv) == osnova).ToList();
            var kandidati = new List<StanicaNajave>();

            // 1. šifra sa dokumenta (tekst i rubrika polja; r62 = otpravna lista – samo za otpravnu i Stanicu 2 kada je ona otpravna lista)
            if (!rucno)
            {
                var sifre = polje == null ? new List<string>() : Sifre(polje.Tekst + " " + polje.Rubrika);
                PoljeStanice r62;
                bool otpravnaListe = slot == Otpravna || (slot == Stanica2 && p.Stanica2ID.HasValue && p.Stanica2ID == p.OtpravnaID);
                if (otpravnaListe && p.PoljaStanica != null && p.PoljaStanica.TryGetValue("KPTovarniList", out r62))
                {
                    var prva = Sifre(r62.Tekst).FirstOrDefault();
                    if (prva != null && !sifre.Contains(prva)) sifre.Add(prva);
                }
                foreach (string sf in sifre)
                {
                    var po = istaOsnova(PoSifri(sf, dozvoljene));
                    if (po.Count == 1)
                        return Pogodak(r, po[0], IzvorStanice.Sifra, "šifra " + sf.Substring(0, 2) + " " + sf.Substring(2, 5) + "-" + sf.Substring(7) + " sa dokumenta");
                    if (po.Count > 1 && kandidati.Count == 0) kandidati = po;
                }
            }

            // 2a. pun naziv iz teksta dokumenta
            if (!rucno && polje != null)
            {
                var ut = istaOsnova(NaziviUTekstu(polje.Tekst, zemlja)).Where(x => !isk.Contains(x.ID)).ToList();
                if (ut.Count == 1)
                {
                    Pogodak(r, ut[0], IzvorStanice.Naziv, "naziv sa dokumenta („" + Skrati(polje.Tekst, 60) + "“)");
                    if (!opId.HasValue || (polje.Pouzdanost.HasValue && polje.Pouzdanost.Value < 50))
                    {
                        r.Proveriti = true;
                        r.Obrazlozenje += " – agent stanicu nije upisao u posao, proveriti";
                    }
                    return r;
                }
                if (ut.Count > 1 && kandidati.Count == 0) kandidati = ut;
            }

            // 2b. naziv iz posla – siguran samo kada je jedini sa tom osnovom
            if (osnova.Length > 0)
            {
                var ista = dozvoljene.Where(x => Osnova(x.Naziv) == osnova).ToList();
                if (ista.Count == 1)
                    return Pogodak(r, ista[0], IzvorStanice.Naziv, "naziv iz posla („" + r.NazivPosla + "“)" + (rucno ? ", ručno izmenjen u poslu" : ""));
                if (ista.Count > 1)
                {
                    // više stanica iste osnove: pun naziv iz posla ih ne razlikuje sigurno (Niš / Niš ranžirna) – odlučuje praksa
                    if (kandidati.Count == 0) kandidati = ista;
                }
                else
                {
                    // nema ni osnove: sličan naziv iste države, tačno jedan (≥ 0,90) – uz „proveriti“
                    OpStanicaNajave o;
                    string drz = opId.HasValue && s.OpStanice.TryGetValue(opId.Value, out o) ? (o.Drzava ?? "").Trim().ToUpperInvariant() : "";
                    if (drz == "*") drz = "";
                    var slicni = drz.Length == 0 ? new List<StanicaNajave>()
                        : dozvoljene.Where(x => (x.Drzava ?? "").Trim().ToUpperInvariant() == drz && NajavaIzTmp.Slicnost(r.NazivPosla, x.Naziv) >= NajavaIzTmp.PragSlicnosti).ToList();
                    if (slicni.Count == 1)
                    {
                        Pogodak(r, slicni[0], IzvorStanice.Naziv, "sličan naziv: " + r.NazivPosla + " → " + slicni[0].Naziv + " (" +
                            NajavaIzTmp.Slicnost(r.NazivPosla, slicni[0].Naziv).ToString("0.00", CultureInfo.InvariantCulture) + ")");
                        r.Proveriti = true; r.PoSlicnomNazivu = true;
                        return r;
                    }
                }
            }

            // 3. praksa među kandidatima
            if (kandidati.Count > 1)
            {
                var pr = r.SamoSrbija && slot != Stanica2 ? s.PraksaGranica : s.PraksaStanica;
                var red = kandidati.Select(x => new { x, n = pr != null && pr.TryGetValue(x.ID, out int c) ? c : 0 }).OrderByDescending(x => x.n).ThenBy(x => x.x.ID).ToList();
                if (red[0].n >= MinPraksa && red[0].n >= 2 * red[1].n)
                    return Pogodak(r, red[0].x, IzvorStanice.Praksa, "najčešći izbor u ručnim teretnicama i najavama (" + red[0].n + " prema " + red[1].n + " za " + red[1].x.Naziv + ")");
            }

            // 4. ništa sigurno – bira korisnik
            r.Kandidati = kandidati.OrderBy(x => x.Naziv, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (!opId.HasValue && (polje == null || polje.Tekst.Trim().Length == 0)) r.Obrazlozenje = "agent nije pronašao stanicu";
            else if (kandidati.Count > 1) r.Obrazlozenje = "više stanica" + (r.NazivPosla.Length > 0 ? " za „" + r.NazivPosla + "“" : "") + ", nije sigurno koja";
            else r.Obrazlozenje = (r.NazivPosla.Length > 0 ? "„" + r.NazivPosla + "“" : "stanica sa dokumenta") + " nije pronađena u šifarniku dbo.Stanice";
            return r;
        }

        /// <summary>Uvozna teretnice iz imena fajla spiska (iste zemlje kao uputna grupe, različita od nje, tačno jedna) – null kada je nema.</summary>
        public static IzborStanice UvoznaIzFajla(TmpTeretnicaZaNajavu t, IzborStanice uputna, SifarnikNajave s)
        {
            if (t == null || t.Fajlovi == null || t.Fajlovi.Count == 0 || uputna == null || !uputna.ID.HasValue) return null;
            var u = s.Stanice.FirstOrDefault(x => x.ID == uputna.ID.Value);
            string drz = u == null ? "" : (u.Drzava ?? "").Trim().ToUpperInvariant();
            if (drz.Length == 0 || drz == "*" || drz == "SRB" || drz == "RS") return null;
            var imena = t.Fajlovi.Select(f =>
            {
                string n = (f ?? "").Replace('\\', '/');
                n = n.Substring(n.LastIndexOf('/') + 1);
                int tacka = n.LastIndexOf('.');
                return tacka > 0 ? n.Substring(0, tacka) : n;
            }).ToList();
            var kand = NaziviUTekstu(string.Join(" ", imena), s.Stanice.Where(x => (x.Drzava ?? "").Trim().ToUpperInvariant() == drz), 4);
            if (kand.Count != 1 || kand[0].ID == uputna.ID.Value) return null;
            string fajl = t.Fajlovi.FirstOrDefault(f => NaziviUTekstu(f, kand, 4).Count == 1) ?? t.Fajlovi[0];
            fajl = fajl.Replace('\\', '/'); fajl = fajl.Substring(fajl.LastIndexOf('/') + 1);
            return new IzborStanice
            {
                Slot = PrefiksUvozne + t.ID.ToString(CultureInfo.InvariantCulture), Natpis = "Uvozna – tmp teretnica " + t.ID, Koristi = "teretnica (tmp " + t.ID + ") Uvozna",
                ID = kand[0].ID, Opis = kand[0].Naziv, Izvor = IzvorStanice.Naziv, Proveriti = true,
                Obrazlozenje = "naziv iz imena fajla spiska „" + fajl + "“ (uputna grupe: " + uputna.ID + " " + uputna.Opis + ") – proveriti",
            };
        }
    }
}
