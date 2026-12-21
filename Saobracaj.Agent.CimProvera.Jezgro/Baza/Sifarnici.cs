using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Saobracaj.Agent.CimProvera.Baza
{
    internal sealed class StanicaZapis
    {
        public int Id; public string Opis = ""; public bool Granicna; public string Kod = ""; public string Drzava = "";
        /// <summary>v3.3.3 (C): OP_Stanice.Granicna – stanica na granici (npr. 629 „Zvornik Novi“ uz 391 „Zvornik Novi“); nije granični prelaz.</summary>
        public bool NaGranici;
        /// <summary>v3.1: UIC šifra iz planiranje.OP_Stanice („7223499“ = 72 + 5 cifara, bez kontrolne).</summary>
        public string Uic = "";
        internal string Norm; internal string KodCifre; internal string UicCifre;
    }

    internal sealed class PartnerZapis
    {
        public int PaSifra; public string PaNaziv = ""; public string PaDoNaziv = ""; public string PaKraj = ""; public string Drzava = "";
        public string Uic = ""; public bool Prevoznik; public bool Posiljalac; public bool Primalac;
        internal string Norm1; internal string Norm2; internal HashSet<string> Reci1 = new HashSet<string>(); internal HashSet<string> Reci2 = new HashSet<string>();
    }

    /// <summary>v2.9.1: red šifarnika planiranje.tmpNHM (tarifa Srbija Kargo, Deo 2 – Klasifikacija robe).</summary>
    internal sealed class NhmZapis
    {
        public int Id; public string Kod8 = ""; public int Nivo = 8; public string Naziv = ""; public string NazivNorm = "";
        public string Kod6 => Kod8.Length >= 6 ? Kod8.Substring(0, 6) : Kod8;
        public string Kod4 => Kod8.Length >= 4 ? Kod8.Substring(0, 4) : Kod8;
        /// <summary>„2520 10 00“.</summary>
        public string Prikaz => Kod8.Length == 8 ? Kod8.Substring(0, 4) + " " + Kod8.Substring(4, 2) + " " + Kod8.Substring(6, 2) : Kod8;
        internal HashSet<string> Reci;
    }

    internal sealed class SinonimZapis { public string Tip = ""; public string Tekst = ""; public int CiljniId; }

    /// <summary>
    /// v2.9.0: šifarnici za prevod teksta iz dokumenata u šifre – planiranje.OP_Stanice (od v3.1; ranije dbo.stanice), dbo.Partnerji, dbo.NHM, planiranje.tmpSinonimi i
    /// učestalost stanica u postojećim planiranje.OP_Jobs i dbo.TeretnicaStavke (samo čitanje; za izbor između duplikata u šifarniku).
    /// Učitavaju se jednom po prolazu agenta.
    /// </summary>
    internal sealed class Sifarnici
    {
        public List<StanicaZapis> Stanice = new List<StanicaZapis>();
        public List<PartnerZapis> Partneri = new List<PartnerZapis>();
        public List<NhmZapis> Nhm = new List<NhmZapis>();
        public List<SinonimZapis> Sinonimi = new List<SinonimZapis>();
        /// <summary>v3.1: OP_Stanice nije pročitana (nema prava) – stanice ostaju NULL.</summary>
        public bool StaniceNisuUcitane;
        /// <summary>Koliko puta se ID stanice (OP_Stanice) koristi u postojećim OP_Jobs i TeretnicaStavke.</summary>
        public Dictionary<int, int> UpotrebaStanica = new Dictionary<int, int>();

        /// <summary>Priprema normalizovanih naziva (posle punjenja listi, i u testovima).</summary>
        public Sifarnici Pripremi()
        {
            // v3.0.3 (UID 45, „942290“): grupe NHM iz tarife za proveru vrste dokumenta – šifra koje nema u tarifi je OCR šum
            // (samo cela tarifa – bar 200 grupa; mali šifarnici iz testova ne menjaju proveru)
            var grupe = new HashSet<string>(Nhm.Select(x => x.Kod4).Where(x => x.Length == 4));
            if (grupe.Count >= 200) Pravila.Provere.NhmGrupe = grupe;
            foreach (var s in Stanice)
            {
                s.Norm = Slicnost.Stanica(s.Opis); s.KodCifre = Regex.Replace(s.Kod ?? "", @"\D", ""); s.UicCifre = Regex.Replace(s.Uic ?? "", @"\D", "");
                s.Drzava = DrzavaStanice(s.Drzava);
            }
            foreach (var p in Partneri)
            {
                p.Norm1 = Slicnost.Partner(p.PaNaziv, p.PaKraj); p.Norm2 = Slicnost.Partner(p.PaDoNaziv, p.PaKraj);
                p.Drzava = (p.Drzava ?? "").Trim().ToUpperInvariant(); p.Uic = Regex.Replace(p.Uic ?? "", @"\D", "");
                p.Reci1 = new HashSet<string>(Slicnost.Osnovno(p.PaNaziv).Split(' ')); p.Reci2 = new HashSet<string>(Slicnost.Osnovno(p.PaDoNaziv).Split(' '));
            }
            foreach (var n in Nhm)
            {
                n.Kod8 = Regex.Replace(n.Kod8 ?? "", @"\D", "");
                if (string.IsNullOrEmpty(n.NazivNorm)) n.NazivNorm = Slicnost.Osnovno(n.Naziv).ToLowerInvariant();
                n.Reci = new HashSet<string>(Slicnost.Osnovno(n.NazivNorm).Split(' ').Where(w => w.Length >= 3));
            }
            return this;
        }

        /// <summary>v2.9.1: naziv tmp tabele sa zadatim prefiksom („planiranje.tmp“; za probe „planiranje.tmpProba“).</summary>
        internal static string Tmp(string sql, string prefiks) =>
            string.IsNullOrEmpty(prefiks) || prefiks == UpisUBazu.PodrazumevaniPrefiks ? sql : sql.Replace(UpisUBazu.PodrazumevaniPrefiks, prefiks);

        /// <summary>
        /// v3.1 (DOPUNA_v3.1_OP_Stanice): oznaka države iz OP_Stanice svedena na oznake koje agent koristi („BiH“/„FBi“ → BA, „SLO“/„SL“ → SI,
        /// „*“ → prazno). „AU“ ostaje (UIC 81 → AT ili AU).
        /// </summary>
        internal static string DrzavaStanice(string d)
        {
            var x = (d ?? "").Trim().ToUpperInvariant();
            switch (x)
            {
                case "BIH": case "FBI": return "BA";
                case "SLO": case "SL": return "SI";
                case "*": return "";
                default: return x;
            }
        }

        /// <summary>v3.1: stari ID iz dbo.stanice → ID u planiranje.OP_Stanice (IzvorniID, uz COALESCE(DuplikatOd, ID)). Za učestalost iz OP_Jobs/TeretnicaStavke.</summary>
        public Dictionary<int, int> StaroUNovo = new Dictionary<int, int>();
        /// <summary>v3.3.0 (C2): duplikat stanice → glavna stanica (OP_Stanice.DuplikatOd) – ista Stanica2 za par poslova.</summary>
        public Dictionary<int, int> Duplikati = new Dictionary<int, int>();

        /// <summary>v3.6.0 (A6a, C2.3, N34): isti čvor SAMO za poređenje (par, najava, noćna provera) – upisana stanica se ne menja.
        /// Izvori: pravila\isti_cvor.csv (Niš 225 = Niš ranžirna 226, odluka 18.12. 08:24) i isti naziv + država u OP_Stanice (dupli red, npr. 960/1001 Portogruaro Caorle).
        /// Vrednost = najmanji ID grupe.</summary>
        public Dictionary<int, int> IstiCvor = new Dictionary<int, int>();

        internal static string FajlIstogCvora = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory ?? "", "pravila", "isti_cvor.csv");

        /// <summary>v3.6.0: čvor stanice za poređenje (null ostaje null).</summary>
        public int? CvorZaPoredjenje(int? id) => id.HasValue && IstiCvor.TryGetValue(id.Value, out var g) ? g : id;

        /// <summary>v3.6.0: grupe istog čvora – parovi iz fajla i stanice istog naziva i države; svaka grupa vodi na najmanji ID.</summary>
        internal static Dictionary<int, int> GrupeIstogCvora(IEnumerable<(int id, string naziv, string drzava)> stanice, IEnumerable<(int a, int b)> parovi)
        {
            var roditelj = new Dictionary<int, int>();
            int Koren(int x) { while (roditelj.TryGetValue(x, out var r) && r != x) x = r; return x; }
            void Spoji(int a, int b) { var ka = Koren(a); var kb = Koren(b); if (ka == kb) return; if (ka < kb) roditelj[kb] = ka; else roditelj[ka] = kb; if (!roditelj.ContainsKey(ka)) roditelj[ka] = ka; if (!roditelj.ContainsKey(kb)) roditelj[kb] = kb; }
            foreach (var g in stanice.Where(s => !string.IsNullOrWhiteSpace(s.naziv)).GroupBy(s => (Slicnost.Stanica(s.naziv), (s.drzava ?? "").Trim().ToUpperInvariant())))
            {
                var l = g.Select(s => s.id).Distinct().OrderBy(x => x).ToList();
                for (int i = 1; i < l.Count; i++) Spoji(l[0], l[i]);
            }
            foreach (var (a, b) in parovi) if (a != b) Spoji(a, b);
            var rez = new Dictionary<int, int>();
            foreach (var k in roditelj.Keys.ToList()) rez[k] = Koren(k);   // i koren grupe (sam sebi)
            return rez;
        }

        internal static List<(int a, int b)> ParoviIstogCvora(string fajl, Log log = null)
        {
            var l = new List<(int, int)>();
            try
            {
                if (string.IsNullOrEmpty(fajl) || !System.IO.File.Exists(fajl)) return l;
                foreach (var red in System.IO.File.ReadAllLines(fajl))
                {
                    var p = red.Split(';');
                    if (p.Length >= 2 && int.TryParse(p[0].Trim(), out var a) && int.TryParse(p[1].Trim(), out var b) && a != b) l.Add((a, b));
                }
            }
            catch (Exception ex) { log?.Upozorenje("  isti čvor (" + fajl + ") nije pročitan: " + ex.Message); }
            return l;
        }

        /// <summary>
        /// v3.1: stanice iz planiranje.OP_Stanice (samo čitanje). Duplikati (DuplikatOd) se ne nude kao poseban pogodak – njihov naziv vodi na glavnu
        /// stanicu. Granična stanica = GranicniPrelaz ili „X gr.“ (u OP_Stanice „Granicna“ znači stanicu na granici, npr. „Subotica“, ne prelaz).
        /// </summary>
        internal const string StaniceSql = @"SELECT ID, Naziv, ISNULL(CAST(GranicniPrelaz AS int), 0), ISNULL(Kod, ''), ISNULL(UIC, ''), ISNULL(Drzava, ''), DuplikatOd, IzvorniID, CAST(Aktivna AS int), ISNULL(CAST(Granicna AS int), 0)
FROM planiranje.OP_Stanice";

        /// <summary>v3.5.0 (Q2): zamenljiv fajl pravila\stanice_kanonske.csv (OdID;DoID;Napomena) – stanica OdID se upisuje kao DoID.</summary>
        internal static string FajlKanonskih = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory ?? "", "pravila", "stanice_kanonske.csv");

        /// <summary>v3.5.0 (Q2): parovi OdID → DoID iz fajla; bez fajla ili sa neispravnim redom – prazno / red se preskače (upozorenje u logu).</summary>
        internal static Dictionary<int, int> KanonskeStanice(string fajl, Log log = null)
        {
            var d = new Dictionary<int, int>();
            try
            {
                if (string.IsNullOrEmpty(fajl) || !System.IO.File.Exists(fajl)) return d;
                foreach (var red in System.IO.File.ReadAllLines(fajl))
                {
                    var p = red.Split(';');
                    if (p.Length < 2 || !int.TryParse(p[0].Trim(), out var od) || !int.TryParse(p[1].Trim(), out var dok) || od == dok) continue;
                    d[od] = dok;
                }
            }
            catch (Exception ex) { log?.Upozorenje("  kanonske stanice (" + fajl + ") nisu pročitane: " + ex.Message); }
            return d;
        }

        /// <summary>v3.5.0 (Q2): naziv, šifra i UIC stanice OdID vode na DoID (isti zapis dobija ID DoID); OdID je duplikat DoID za par poslova; sinonimi na OdID vode na DoID.</summary>
        internal static void PrimeniKanonske(Sifarnici s, Dictionary<int, int> kan)
        {
            foreach (var st in s.Stanice) if (kan.TryGetValue(st.Id, out var g)) st.Id = g;
            foreach (var sn in s.Sinonimi) if (sn.Tip == "STANICA" && kan.TryGetValue(sn.CiljniId, out var g)) sn.CiljniId = g;
            foreach (var k in s.Duplikati.Keys.ToList()) if (kan.TryGetValue(s.Duplikati[k], out var g)) s.Duplikati[k] = g;
            foreach (var k in s.StaroUNovo.Keys.ToList()) if (kan.TryGetValue(s.StaroUNovo[k], out var g)) s.StaroUNovo[k] = g;
            foreach (var kv in kan) s.Duplikati[kv.Key] = kv.Value;
        }

        public static Sifarnici Ucitaj(SqlConnection c, Log log, SqlTransaction tx = null, string prefiks = null)
        {
            var s = new Sifarnici();
            var duplikati = new List<(string naziv, int cilj)>();
            try
            {
                using (var cmd = new SqlCommand(StaniceSql, c, tx))
                using (var r = cmd.ExecuteReader())
                    while (r.Read())
                    {
                        var id = r.GetInt32(0); var naziv = r.GetString(1).Trim();
                        int? dup = r.IsDBNull(6) ? (int?)null : r.GetInt32(6);
                        int? izv = r.IsDBNull(7) ? (int?)null : r.GetInt32(7);
                        if (izv.HasValue) s.StaroUNovo[izv.Value] = dup ?? id;
                        if (dup.HasValue) { duplikati.Add((naziv, dup.Value)); s.Duplikati[id] = dup.Value; continue; }
                        if (r.GetInt32(8) == 0 && Regex.IsMatch(naziv, @"^(Nema|POČETAK PRUGE|KRAJ PRUGE|Km\s)", RegexOptions.IgnoreCase)) continue;   // nisu stanice
                        s.Stanice.Add(new StanicaZapis
                        {
                            Id = id, Opis = naziv, Granicna = r.GetInt32(2) == 1 || Regex.IsMatch(naziv, @"\sgr\.?$", RegexOptions.IgnoreCase),
                            Kod = r.GetString(3).Trim(), Uic = r.GetString(4).Trim(), Drzava = r.GetString(5).Trim(), NaGranici = r.GetInt32(9) == 1,
                        });
                    }
            }
            catch (SqlException ex)
            {
                log?.Greska("  upis u bazu: planiranje.OP_Stanice nije pročitana (" + ex.Message + ") – stanice se ne upisuju (NULL); prava: OP_920_tmp_v31.sql (GRANT SELECT ON planiranje.OP_Stanice).");
                s.StaniceNisuUcitane = true;
            }
            using (var cmd = new SqlCommand("SELECT PaSifra, ISNULL(PaNaziv, ''), ISNULL(PaDoNaziv, ''), ISNULL(PaKraj, ''), ISNULL(PaSifDrzave, ''), ISNULL(UIC, ''), ISNULL(Prevoznik, 0), ISNULL(Posiljalac, 0), ISNULL(Primalac, 0) FROM dbo.Partnerji", c, tx))
            using (var r = cmd.ExecuteReader())
                while (r.Read())
                    s.Partneri.Add(new PartnerZapis
                    {
                        PaSifra = r.GetInt32(0), PaNaziv = r.GetString(1).Trim(), PaDoNaziv = r.GetString(2).Trim(), PaKraj = r.GetString(3).Trim(), Drzava = r.GetString(4).Trim(),
                        Uic = r.GetString(5).Trim(), Prevoznik = Convert.ToInt32(r.GetValue(6)) == 1, Posiljalac = Convert.ToInt32(r.GetValue(7)) == 1, Primalac = Convert.ToInt32(r.GetValue(8)) == 1,
                    });
            // v2.9.1: NHM iz tarife (planiranje.tmpNHM) umesto dbo.NHM; bez tabele/prava NHM ostaje NULL (upozorenje u logu)
            try
            {
                using (var cmd = new SqlCommand(Tmp("SELECT ID, Kod8, Nivo, ISNULL(NazivLat, ''), ISNULL(NazivNorm, '') FROM planiranje.tmpNHM", prefiks), c, tx))
                using (var r = cmd.ExecuteReader())
                    while (r.Read()) s.Nhm.Add(new NhmZapis { Id = r.GetInt32(0), Kod8 = r.GetString(1).Trim(), Nivo = Convert.ToInt32(r.GetValue(2)), Naziv = r.GetString(3).Trim(), NazivNorm = r.GetString(4).Trim() });
                if (s.Nhm.Count == 0) log?.Upozorenje("  upis u bazu: planiranje.tmpNHM je prazna – NHM se ne upisuje (pokrenuti OP_917_tmp_NHM_Podaci.sql).");
            }
            catch (SqlException ex) { log?.Upozorenje("  upis u bazu: planiranje.tmpNHM nije pročitana (" + ex.Message + ") – NHM se ne upisuje (OP_916/OP_917/OP_913)."); }
            using (var cmd = new SqlCommand(Tmp("SELECT Tip, TekstNormalizovan, CiljniID FROM planiranje.tmpSinonimi", prefiks), c, tx))
            using (var r = cmd.ExecuteReader())
                while (r.Read()) s.Sinonimi.Add(new SinonimZapis { Tip = r.GetString(0), Tekst = r.GetString(1), CiljniId = r.GetInt32(2) });
            // v3.1: naziv duplikata iz OP_Stanice („Banatsko Veliko selo gr.“ → 163) je sinonim glavne stanice – posle sinonima iz tmpSinonimi (oni imaju prednost)
            foreach (var (naziv, cilj) in duplikati)
                if (!s.Sinonimi.Any(x => x.Tip == "STANICA" && x.Tekst == Slicnost.Stanica(naziv)))
                    s.Sinonimi.Add(new SinonimZapis { Tip = "STANICA", Tekst = Slicnost.Stanica(naziv), CiljniId = cilj });
            // v3.5.0 (Q2, odluka 17.12. 08:18): kanonske stanice iz zamenljivog fajla (384, 1525 → 1572 Kukujevci - Erdevik); dbo.stanice se ne menja
            var kan = KanonskeStanice(FajlKanonskih, log);
            if (kan.Count > 0) PrimeniKanonske(s, kan);
            // v3.6.0 (A6a, C2.3): isti čvor za poređenje – fajl + isti naziv i država
            s.IstiCvor = GrupeIstogCvora(s.Stanice.Select(x => (x.Id, x.Opis, x.Drzava)), ParoviIstogCvora(FajlIstogCvora, log));
            // učestalost: samo čitanje postojećih tabela; bez prava (OP_913) se preskače – duplikati se tada biraju po šifri i ID-u
            try
            {
                const string sql = @"SELECT ID, COUNT(*) FROM (
    SELECT OtpravnaID AS ID FROM planiranje.OP_Jobs UNION ALL SELECT UputnaID FROM planiranje.OP_Jobs UNION ALL
    SELECT Stanica1ID FROM planiranje.OP_Jobs UNION ALL SELECT Stanica3ID FROM planiranje.OP_Jobs UNION ALL
    SELECT Otpravna FROM dbo.TeretnicaStavke UNION ALL SELECT Uputna FROM dbo.TeretnicaStavke UNION ALL
    SELECT Uvozna FROM dbo.TeretnicaStavke UNION ALL SELECT Izvozna FROM dbo.TeretnicaStavke) x
WHERE ID IS NOT NULL GROUP BY ID";
                using (var cmd = new SqlCommand(sql, c, tx) { CommandTimeout = 120 })
                using (var r = cmd.ExecuteReader())
                    while (r.Read())
                    {
                        // v3.1: OP_Jobs i dbo.TeretnicaStavke još čuvaju ID iz dbo.stanice – prevod na OP_Stanice (IzvorniID); bez para se ne broji
                        if (!s.StaroUNovo.TryGetValue(r.GetInt32(0), out var novi)) continue;
                        s.UpotrebaStanica[novi] = (s.UpotrebaStanica.TryGetValue(novi, out var b) ? b : 0) + r.GetInt32(1);
                    }
            }
            catch (SqlException ex) { log?.Upozorenje("  upis u bazu: učestalost stanica nije pročitana (" + ex.Message + ") – duplikati se biraju po šifri i ID-u."); }
            return s.Pripremi();
        }
    }

    /// <summary>Rezultat prevoda teksta u šifru: ID (null = nije pronađeno), pouzdanost 0–100, tekst i kandidati za poreklo polja.</summary>
    internal sealed class Pogodak
    {
        public int? Id;
        public int Pouzdanost;
        public string Tekst = "";
        public string Kandidati = "";
        public string Napomena = "";
        /// <summary>v3.3.11 (T4): osnov pogotka stanice – „TacnaRec“ = kratak naziv (3 slova) kao posebna reč uz državu iz dokumenta (0,92; nije približno ime).</summary>
        public string Osnov = "";
        public const string OsnovTacnaRec = "TacnaRec", OsnovPraviloReci = "PraviloReci";
        public override string ToString() => (Id?.ToString() ?? "NULL") + " (" + Pouzdanost + ") " + Napomena;
    }

    /// <summary>v2.9.0: prevod stanica, partnera i NHM-a iz dokumenta u šifre šifarnika (tačka 2 zahteva).</summary>
    internal sealed class Poklapanje
    {
        // code-review 3.3.11: pragovi iz konfiguracije (PragoviSigurnosti, appSettings PartnerSiguran / StanicaSigurna), podrazumevano 0,85 / 0,88
        public static double PragPartnera => Pravila.PragoviSigurnosti.PartnerSiguran;
        /// <summary>
        /// v3.3.8 (B2, korisnik 9.12. u 14:12): donja granica „najbližeg naziva“ – jedan kandidat ispod <see cref="PragPartnera"/>, a ≥ ove granice i bar
        /// <see cref="RazlikaKandidata"/> ispred sledećeg, upisuje se (pouzdanost = ocena, napomena „najbliži naziv – proveriti“, INTERNO).
        /// </summary>
        public const double PragNajblizi = 0.70;
        /// <summary>v3.3.8 (B2): partneri upisani po najbližem nazivu u ovom čitanju (za INTERNO „partner upisan po najbližem nazivu“).</summary>
        public readonly List<string> NajbliziNazivi = new List<string>();
        public static double PragStanice => Pravila.PragoviSigurnosti.StanicaSigurna;
        /// <summary>Partner: kada je drugi kandidat bliži od ovoga prvom, ne upisuje se nijedan (NULL i kandidati).</summary>
        public const double RazlikaKandidata = 0.05;
        private const double Blizu = 0.03;
        private readonly Sifarnici s;

        public Poklapanje(Sifarnici s) { this.s = s; }

        /// <summary>UIC šifra zemlje (UIC 920-14) → oznaka države u dbo.stanice / dbo.Partnerji.</summary>
        internal static readonly Dictionary<string, string[]> UicZemlje = new Dictionary<string, string[]>
        {
            ["72"] = new[] { "SRB" }, ["78"] = new[] { "HR" }, ["79"] = new[] { "SI" }, ["55"] = new[] { "HU" }, ["53"] = new[] { "RO" }, ["52"] = new[] { "BG" },
            ["83"] = new[] { "IT" }, ["81"] = new[] { "AT", "AU" }, ["80"] = new[] { "DE" }, ["54"] = new[] { "CZ" }, ["56"] = new[] { "SK" }, ["51"] = new[] { "PL" },
            ["44"] = new[] { "BA" }, ["50"] = new[] { "BA" }, ["62"] = new[] { "MNE" }, ["65"] = new[] { "MK" }, ["75"] = new[] { "TR" }, ["87"] = new[] { "FR" },
            ["85"] = new[] { "CH" }, ["84"] = new[] { "NL" }, ["88"] = new[] { "BE" }, ["73"] = new[] { "GR" }, ["41"] = new[] { "AL" }, ["22"] = new[] { "UA" },
        };

        /// <summary>Države iz teksta zemlje („72“, „Serbia“, „IT“, „ITALY“).</summary>
        internal static string[] Drzave(string zemlja)
        {
            var z = Slicnost.Osnovno(zemlja);
            if (z.Length == 0) return new string[0];
            var d = Regex.Match(z, @"^\d{2}").Value;
            if (d.Length == 2 && UicZemlje.TryGetValue(d, out var u)) return u;
            var mapa = new Dictionary<string, string>
            {
                ["RS"] = "SRB", ["SRB"] = "SRB", ["SRBIJA"] = "SRB", ["SERBIA"] = "SRB", ["SERBIEN"] = "SRB", ["IT"] = "IT", ["ITALY"] = "IT", ["ITALIA"] = "IT", ["ITALIJA"] = "IT",
                ["HR"] = "HR", ["CROATIA"] = "HR", ["HRVATSKA"] = "HR", ["HU"] = "HU", ["HUNGARY"] = "HU", ["MADJARSKA"] = "HU", ["RO"] = "RO", ["ROMANIA"] = "RO", ["RUMUNIJA"] = "RO",
                ["BG"] = "BG", ["BULGARIA"] = "BG", ["BUGARSKA"] = "BG", ["SI"] = "SI", ["SLOVENIA"] = "SI", ["SLOVENIJA"] = "SI", ["AT"] = "AT", ["AUSTRIA"] = "AT", ["DE"] = "DE",
                ["GERMANY"] = "DE", ["SK"] = "SK", ["SLOVAKIA"] = "SK", ["CZ"] = "CZ", ["BA"] = "BA", ["BIH"] = "BA", ["ME"] = "MNE", ["MNE"] = "MNE", ["MK"] = "MK", ["TR"] = "TR", ["TURKEY"] = "TR", ["PL"] = "PL",
            };
            foreach (var w in z.Split(' ').AsEnumerable().Reverse())
                if (mapa.TryGetValue(w, out var x)) return x == "AT" ? new[] { "AT", "AU" } : new[] { x };
            // v3.1 (1040 „BAR MONTENEGRO“): ostali nazivi iz rečnika zemalja (Model.Zemlje) – ISO → oznaka u OP_Stanice (RS → SRB, ME → MNE)
            var iso = Model.Zemlje.Iso(Model.Zemlje.Nadji(zemlja ?? ""));
            if (iso != null) return iso == "RS" ? new[] { "SRB" } : iso == "ME" ? new[] { "MNE" } : iso == "AT" ? new[] { "AT", "AU" } : new[] { iso };
            return new string[0];
        }

        // ------------------------------------------------------------------------------------------- stanice

        /// <summary>Delovi teksta stanice: ceo tekst, delovi razdvojeni sa „/“, novim redom ili „ - “ („ŠID/TOVARNIK“ → ŠID, TOVARNIK).</summary>
        private static IEnumerable<string> Varijante(string tekst)
        {
            var t = (tekst ?? "").Trim();
            if (t.Length == 0) yield break;
            yield return t;
            foreach (var d in Regex.Split(t, @"\s*(?:/|\r?\n|\s-\s|\s–\s|;)\s*")) if (d.Trim().Length >= 2 && d.Trim() != t) yield return d.Trim();
        }

        /// <summary>
        /// v2.9.2 (3a.5): šifra stanice upisana u tekstu – UIC oznaka zemlje (2 cifre) + 5 cifara stanice (+ kontrolna), razdvojeni kosom
        /// crtom, crticom, tačkom ili razmakom („72/12601“, „72/12601 1“, „72 12601-1“). Samo cifre (bez „72/“ i ostalih znakova); null = nema.
        /// </summary>
        internal static string SifraIzTeksta(string tekst)
        {
            var m = Regex.Match(tekst ?? "", @"(?<![\d/.,])(?<z>\d{2})(?:\s?[/\-.]\s?|\s)(?<s>\d{5})(?:\s?-?\s?(?<k>\d)(?![\d/.,]))?(?![\d/.,])");
            if (!m.Success || !UicZemlje.ContainsKey(m.Groups["z"].Value)) return null;
            return m.Groups["z"].Value + m.Groups["s"].Value + m.Groups["k"].Value;
        }

        /// <summary>Šifra stanice iz dokumenta („83 03200-3“, „83032003“, „72 16509-2“) se poklapa sa Kod iz šifarnika (razni zapisi).</summary>
        internal static bool KodPoklapa(string sifraDokumenta, string kodCifre)
        {
            var d = Regex.Replace(sifraDokumenta ?? "", @"\D", "");
            if (d.Length < 5 || string.IsNullOrEmpty(kodCifre) || kodCifre.Length < 5) return false;
            var zemlja = d.Length >= 7 ? d.Substring(0, 2) : "";
            var st = d.Length >= 7 ? d.Substring(2) : d;              // 5 cifara + kontrolna
            var st5 = st.Length >= 5 ? st.Substring(0, 5) : st;
            return kodCifre == d || kodCifre == st || kodCifre == st5 || kodCifre == zemlja + st5 || kodCifre == zemlja + st
                   || (kodCifre.Length >= 7 && kodCifre.EndsWith(st, StringComparison.Ordinal))
                   // v2.9.1: šifra bez kontrolne cifre („72 14305“) i Kod sa kontrolnom cifrom („143057“)
                   || (st.Length == 5 && kodCifre.Length == 6 && kodCifre.StartsWith(st, StringComparison.Ordinal));
        }

        private string ImeStanice(int id) => s.Stanice.FirstOrDefault(x => x.Id == id)?.Opis ?? id.ToString();

        /// <summary>v2.9.1: stanice iz šifarnika sa istom šifrom (npr. 1380 Wlasna i 1385 Kwidzyn – obe 51023119).</summary>
        public List<int> StaniceSaKodom(string sifra) => s.Stanice.Where(x => Sifra(sifra, x)).Select(x => x.Id).ToList();

        /// <summary>v3.1: šifra iz dokumenta se poklapa sa Kod ili UIC stanice iz OP_Stanice.</summary>
        internal static bool Sifra(string sifraDokumenta, StanicaZapis z) => KodPoklapa(sifraDokumenta, z.KodCifre) || KodPoklapa(sifraDokumenta, z.UicCifre);

        /// <summary>Država stanice iz šifarnika („SRB“, „IT“…), prazno ako nije upisana.</summary>
        public string DrzavaStanice(int id) => s.Stanice.FirstOrDefault(x => x.Id == id)?.Drzava ?? "";

        /// <summary>Granična stanica: „X gr.“ po nazivu ili oznaka Granicna.</summary>
        /// <summary>
        /// v3.3.14 (D1, UID 3684 „arrival … at Rajka station“ → 286 Rajac – R-L464): mesto događaja iz slobodnog teksta maila vezuje se za stanicu samo kada
        /// je naziv siguran – ista prva reč naziva (bez kvačica; „Sid“ = „Šid“, „Subotica“ = „Subotica teretna“) ili pouzdanost ≥ 95. Slično ime druge
        /// stanice („Rajka“ ↔ „Rajac“) nije mesto događaja – MestoID ostaje prazan (strana stanica nije ETA posla, #145).
        /// </summary>
        public static bool SigurnoMestoDogadjaja(string tekst, string nazivStanice, int pouzdanost)
        {
            if (pouzdanost >= 95) return true;
            string Prva(string x) => (Slicnost.Stanica(x ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "");
            var a = Prva(tekst); var b = Prva(nazivStanice);
            return a.Length >= 3 && a == b;
        }

        /// <summary>v3.3.14 (D1): normalizovan naziv stanice iz šifarnika (za proveru mesta događaja), null ako nema.</summary>
        public string NazivStanice(int id) => s.Stanice.FirstOrDefault(x => x.Id == id)?.Opis;

        public bool JeGranicna(int id) => s.Stanice.FirstOrDefault(x => x.Id == id) is StanicaZapis z && (z.Granicna || Regex.IsMatch(z.Norm ?? "", @" GR$"));
        // v3.3.7 (K7, odluka 7.12.: „277 Prijepolje teretna nije granični prelaz“): cilj sinonima GRANICA više nije granična stanica sam po sebi (3.3.6 K2/Q2 povučeno)

        /// <summary>
        /// v3.3.7 (K7): prelazi prema Crnoj Gori i Severnoj Makedoniji po susednim mestima – „Vrbnica / Bijelo Polje / Prijepolje“ → Vrbnica gr. (802),
        /// „Preševo / Tabanovce“ → Preševo gr. (274), u oba smera. Samo stanica sa GranicniPrelaz = 1 u OP_Stanice.
        /// </summary>
        private static readonly (string rec, string prelaz)[] SusedniPrelazi =
        {
            ("VRBNICA", "VRBNICA GR"), ("BIJELO POLJE", "VRBNICA GR"), ("PRIJEPOLJE", "VRBNICA GR"),
            ("PRESEVO", "PRESEVO GR"), ("TABANOVCE", "PRESEVO GR"),
        };

        /// <summary>
        /// Stanica po nazivu (tačka 2.1): najbliži naziv (prag 0,88); kod skoro jednakih (razlika &lt; 0,03) prednost ima država iz
        /// dokumenta, pa (za isti naziv – duplikati) stanica koja se najčešće koristi u OP_Jobs/TeretnicaStavke, pa šifra stanice iz
        /// dokumenta, pa manji ID. <paramref name="granicna"/>: ako za stanicu postoji „X gr.“, upisuje se ona (Granicna samo kod izbora).
        /// </summary>
        public Pogodak Stanica(string tekst, string sifra = null, string zemlja = null, bool granicna = false, string[] drzavePrednost = null, string[] samoDrzave = null)
        {
            var p = new Pogodak { Tekst = (tekst ?? "").Trim() };
            // v2.9.2 (3a.5): šifra stanice u tekstu sa kosom crtom ili razmakom („72/12601“, „72 12601-1“) – normalizovana pre traženja po Kod
            if (string.IsNullOrWhiteSpace(sifra)) sifra = SifraIzTeksta(tekst);
            bool Dozvoljena(StanicaZapis z) => samoDrzave == null || samoDrzave.Length == 0 || z.Drzava.Length == 0 || samoDrzave.Contains(z.Drzava);
            var drzave = Drzave(zemlja).Concat(Drzave(sifra)).Concat(drzavePrednost ?? new string[0]).Distinct().ToList();
            var ocene = new Dictionary<int, double>();
            var normalizovani = Varijante(tekst).Select(Slicnost.Stanica).Where(n => n.Length >= 2).Distinct().ToList();
            OceniVarijante(normalizovani, ocene, Dozvoljena);
            // v3.3.3 (C, UID 1726 r10 „SLATINA / ROMANIA“ → 1350 „Slatina RO“): naziv u šifarniku sa oznakom države na kraju poredi se i bez nje – samo uz istu
            // državu iz dokumenta (Slatina HR / Slatina RO: presuđuje država)
            if (drzave.Count > 0)
                foreach (var st in s.Stanice.Where(x => Dozvoljena(x) && drzave.Contains(x.Drzava) && Regex.IsMatch(x.Norm ?? "", @" [A-Z]{2,3}$") && x.Norm.EndsWith(" " + x.Drzava, StringComparison.Ordinal)))
                {
                    var bez = st.Norm.Substring(0, st.Norm.Length - st.Drzava.Length - 1);
                    foreach (var n in normalizovani)
                    {
                        var o = Slicnost.Ocena(n, bez);
                        if (o > 0.5 && (!ocene.TryGetValue(st.Id, out var b0) || o > b0)) ocene[st.Id] = o;
                    }
                }
            // v3.1 (1040): kratak naziv stanice (3 slova, „BAR“) kao posebna reč – samo uz državu iz dokumenta (inače „BAR“ u nazivu firme)
            var tacnaRec = new HashSet<int>();
            if ((ocene.Count == 0 || ocene.Values.Max() < PragStanice) && drzave.Count > 0)
                foreach (var w in normalizovani.SelectMany(n => n.Split(' ')).Where(w => w.Length == 3).Distinct())
                    foreach (var st in s.Stanice.Where(x => x.Norm == w && drzave.Contains(x.Drzava) && Dozvoljena(x)))
                    {
                        ocene[st.Id] = Math.Max(ocene.TryGetValue(st.Id, out var b0) ? b0 : 0, 0.92);
                        tacnaRec.Add(st.Id);
                    }
            // OCR šum oko naziva („P PRE PANCEVO GLAVNA“, „} PORTOGRUARO CAORLE ITALY“): nizovi od 1–4 uzastopne reči
            if (ocene.Count == 0 || ocene.Values.Max() < PragStanice)
            {
                var prozori = new List<string>();
                foreach (var n in normalizovani)
                {
                    var w = n.Split(' ');
                    for (int duz = Math.Min(4, w.Length - 1); duz >= 1; duz--)
                        for (int i = 0; i + duz <= w.Length; i++)
                        {
                            var deo = string.Join(" ", w.Skip(i).Take(duz));
                            if (deo.Replace(" ", "").Length >= 4 && Regex.IsMatch(deo, @"[A-Z]{3}")) prozori.Add(deo);
                        }
                }
                OceniVarijante(prozori.Distinct().ToList(), ocene, Dozvoljena);
            }
            var delimicno = DelimicanNaziv(normalizovani, ocene, Dozvoljena, drzave);
            ZavrsiStanicu(p, tekst, sifra, drzave, ocene, granicna, Dozvoljena);
            if (delimicno != null)
            {
                p.Napomena = (p.Napomena.Length > 0 ? p.Napomena + "; " : "") + delimicno;
                NajbliziNazivi.Add("Stanica „" + p.Tekst + "“ → " + (p.Id.HasValue ? p.Id + " " + ImeStanice(p.Id.Value) : "nije upisana") + ", " + delimicno);
            }
            // v3.3.11 (T4): pogodak po tačnoj reči uz državu nije „približno ime“ (sito B2 ga propušta)
            if (p.Id.HasValue && tacnaRec.Contains(p.Id.Value) && ocene.TryGetValue(p.Id.Value, out var oT) && oT <= 0.92 + 1e-9 && oT >= 0.92 - 1e-9) p.Osnov = Pogodak.OsnovTacnaRec;
            return p;
        }

        /// <summary>Oznaka u napomeni pogotka stanice za delimično pročitan naziv (N56) – po njoj upis šalje INTERNO.</summary>
        internal const string OznakaDelimicnogNaziva = "delimično pročitan naziv";

        /// <summary>
        /// v3.7.0 (N56, UID 4466: r10 „Crveni – Sirbistan RS“ → 371 Crvenka umesto 370 Crveni Krst): pročitane reči koje su ceo početak naziva postojeće stanice
        /// („CRVENI“ → „CRVENI KRST“) imaju prednost nad nazivom koji je sličan samo po slovima („CRVENKA“). Jedna takva stanica (ili ona i njena granična varijanta) →
        /// dobija ocenu najboljeg (najmanje prag) i napomenu; više njih → najbliži naziv po slovima se uklanja, polje ostaje prazno uz kandidate. Pravilo važi samo kada
        /// tačan naziv ne postoji i najbolji pogodak potiče baš od tih reči, a nije stanica koja počinje njima. Vraća napomenu ili null.
        /// </summary>
        private string DelimicanNaziv(List<string> normalizovani, Dictionary<int, double> ocene, Func<StanicaZapis, bool> dozvoljena, List<string> drzave)
        {
            if (ocene.Count == 0) return null;
            var naj = ocene.OrderByDescending(kv => kv.Value).First();
            if (naj.Value > 1.0 - 1e-9) return null;   // tačan naziv ili sinonim
            var stNaj = s.Stanice.FirstOrDefault(x => x.Id == naj.Key);
            if (stNaj == null) return null;
            string Osn(string norm) => Regex.Replace(norm ?? "", @" GR$", "");
            foreach (var n in normalizovani.Where(x => x.Replace(" ", "").Length >= 4 && Regex.IsMatch(x, @"^[A-Z]+( [A-Z]+)?$")))
            {
                if (s.Stanice.Any(x => x.Norm == n && dozvoljena(x))) return null;
                if (stNaj.Norm.StartsWith(n + " ", StringComparison.Ordinal))
                {
                    // 4547 („Venezia Marghera“ → prazno, a jedina stanica koja počinje tim rečima je 564 „Venezia Marghera Scalo“): jedina takva stanica ispod praga
                    // dobija prag (uz napomenu i INTERNO)
                    var jedine = s.Stanice.Where(x => dozvoljena(x) && (x.Norm ?? "").StartsWith(n + " ", StringComparison.Ordinal)).Select(x => Osn(x.Norm)).Distinct().Count();
                    if (jedine == 1 && naj.Value < PragStanice && Slicnost.Ocena(n, stNaj.Norm) >= naj.Value - 1e-6 && n.Contains(" "))
                    {
                        ocene[stNaj.Id] = PragStanice;
                        return OznakaDelimicnogNaziva + " „" + n + "“ – jedina stanica čiji naziv počinje pročitanim rečima (" + stNaj.Id + " " + stNaj.Opis + ") – proveriti";
                    }
                    continue;
                }
                if (Slicnost.Ocena(n, stNaj.Norm) < naj.Value - 1e-6) continue;   // najbolji pogodak ne potiče od ovih reči
                var pocinju = s.Stanice.Where(x => dozvoljena(x) && (x.Norm ?? "").StartsWith(n + " ", StringComparison.Ordinal)
                                                   && (drzave.Count == 0 || x.Drzava.Length == 0 || drzave.Contains(x.Drzava))).ToList();
                if (pocinju.Count == 0) continue;
                var osnove = pocinju.Select(x => Osn(x.Norm)).Distinct().ToList();
                if (osnove.Count == 1)
                {
                    var iz = pocinju.OrderBy(x => Regex.IsMatch(x.Norm, @" GR$") ? 1 : 0).ThenBy(x => x.Id).First();
                    ocene[iz.Id] = Math.Max(naj.Value + 0.001, PragStanice);
                    ocene.Remove(stNaj.Id);
                    return OznakaDelimicnogNaziva + " „" + n + "“ – izabrana stanica čiji naziv počinje pročitanim rečima (" + iz.Id + " " + iz.Opis
                           + "), ne najbliži naziv po slovima (" + stNaj.Id + " " + stNaj.Opis + ") – proveriti";
                }
                ocene.Remove(stNaj.Id);
                // code-review 3.7.0: nijedna druga stanica ne sme ostati iznad praga – polje ostaje prazno (kandidati)
                foreach (var key in ocene.Keys.ToList()) if (ocene[key] >= PragStanice) ocene[key] = PragStanice - 0.01;
                foreach (var x in pocinju) if (!ocene.ContainsKey(x.Id)) ocene[x.Id] = Math.Min(PragStanice - 0.01, Slicnost.Ocena(n, x.Norm));
                return OznakaDelimicnogNaziva + " „" + n + "“ – više stanica počinje pročitanim rečima (" + string.Join(", ", pocinju.Take(5).Select(x => x.Id + " " + x.Opis))
                       + "); najbliži naziv po slovima (" + stNaj.Id + " " + stNaj.Opis + ") se ne bira – ručno";
            }
            return null;
        }

        private void OceniVarijante(List<string> varijante, Dictionary<int, double> ocene, Func<StanicaZapis, bool> dozvoljena)
        {
            foreach (var n in varijante)
            {
                var sin = s.Sinonimi.FirstOrDefault(x => x.Tip == "STANICA" && x.Tekst == n);
                if (sin != null && s.Stanice.Any(x => x.Id == sin.CiljniId)) ocene[sin.CiljniId] = 1.01;
                foreach (var st in s.Stanice)
                {
                    if (!dozvoljena(st)) continue;
                    var o = Slicnost.Ocena(n, st.Norm);
                    if (o > 0.5 && (!ocene.TryGetValue(st.Id, out var b) || o > b)) ocene[st.Id] = o;
                }
            }
        }

        /// <summary>v2.9.1: SRB kodovi stanica iz dokumenata kojih nema u šifarniku (kod → naziv iz dokumenta, predlog ID) – CSV predlog za korisnika.</summary>
        public readonly SortedDictionary<string, string> KodoviBezSifre = new SortedDictionary<string, string>(StringComparer.Ordinal);

        private void ZavrsiStanicu(Pogodak p, string tekst, string sifra, List<string> drzave, Dictionary<int, double> ocene, bool granicna, Func<StanicaZapis, bool> dozvoljena)
        {
            try { ZavrsiStanicu0(p, tekst, sifra, drzave, ocene, granicna, dozvoljena); }
            finally
            {
                var d = Regex.Replace(sifra ?? "", @"\D", "");
                // SRB šifra: „72“ + stanica, ili 5–6 cifara kada je dokument/stanica iz Srbije (strane šifre bez zemlje se ne prijavljuju)
                // „21001-3“ (5 cifara, crtica, kontrolna cifra) je oblik šifre stanice ŽS/KP i bez oznake zemlje
                var izSrbije = drzave.Contains("SRB") || (p.Id.HasValue && DrzavaStanice(p.Id.Value) == "SRB") || Regex.IsMatch(sifra ?? "", @"^\s*(?:72\s*)?\d{5}\s*-\s*\d\s*$");
                var srb = d.Length >= 7 && d.StartsWith("72") ? d.Substring(2) : (d.Length == 6 || d.Length == 5) && izSrbije ? d : "";
                if (srb.Length >= 5 && !s.Stanice.Any(x => x.Drzava == "SRB" && Sifra("72" + srb, x)) && !KodoviBezSifre.ContainsKey(srb))
                    KodoviBezSifre[srb] = Regex.Replace(tekst ?? "", @"\s+", " ").Trim() + ";" + (p.Id.HasValue && DrzavaStanice(p.Id.Value) == "SRB" ? p.Id + " " + ImeStanice(p.Id.Value) : "");
            }
        }

        private void ZavrsiStanicu0(Pogodak p, string tekst, string sifra, List<string> drzave, Dictionary<int, double> ocene, bool granicna, Func<StanicaZapis, bool> dozvoljena)
        {
            // šifra iz dokumenta bez naziva (ili OCR naziv): stanica sa istom šifrom je kandidat
            if (!string.IsNullOrWhiteSpace(sifra))
                foreach (var st in s.Stanice.Where(x => dozvoljena(x) && Sifra(sifra, x)))
                    if (!ocene.ContainsKey(st.Id) || ocene[st.Id] < 0.9) ocene[st.Id] = Math.Max(ocene.TryGetValue(st.Id, out var b) ? b : 0, 0.9);
            if (ocene.Count == 0) { p.Napomena = "stanica nije pronađena"; return; }
            var lista = ocene.Select(kv => (st: s.Stanice.First(x => x.Id == kv.Key), o: kv.Value)).OrderByDescending(x => x.o).ToList();
            var najbolja = lista[0].o;
            var bliski = lista.Where(x => x.o >= najbolja - Blizu).ToList();
            int Upotreba(StanicaZapis z) => s.UpotrebaStanica.TryGetValue(z.Id, out var u) ? u : 0;
            var izbor = bliski
                .OrderByDescending(x => drzave.Count > 0 && drzave.Contains(x.st.Drzava))
                .ThenByDescending(x => x.o >= najbolja - 0.0001)
                // v3.3.3 (C, UID 1726: 391 „Zvornik Novi“ i 629 „Zvornik Novi“ granična): isti naziv – otpravna/uputna je stanica koja nije granična
                .ThenByDescending(x => granicna || !(x.st.Granicna || x.st.NaGranici) || !bliski.Any(y => y.st.Norm == x.st.Norm && !(y.st.Granicna || y.st.NaGranici)))
                .ThenByDescending(x => Upotreba(x.st))
                .ThenByDescending(x => sifra != null && Sifra(sifra, x.st))
                .ThenBy(x => x.st.Id).First();
            p.Kandidati = string.Join("; ", lista.Take(3).Select(x => x.st.Id + " " + x.st.Opis + (x.st.Drzava.Length > 0 ? " (" + x.st.Drzava + ")" : "") + " " + x.o.ToString("0.00", CultureInfo.InvariantCulture)));
            // v2.9.1 (ispravka 16.11.): ista šifra kod više stanica različitih naziva (1380 Wlasna i 1385 Kwidzyn – 51023119), a naziv ih ne
            // razlikuje: pravilo 6 – stanica koja se najviše koristi u OP_Jobs/TeretnicaStavke; nijedna korišćena (ili ista upotreba) → NULL i kandidati
            if (!string.IsNullOrWhiteSpace(sifra) && Sifra(sifra, izbor.st))
            {
                var ista = lista.Where(x => Math.Abs(x.o - izbor.o) < 0.0001 && x.st.Norm != izbor.st.Norm && Sifra(sifra, x.st)).ToList();
                if (ista.Count > 0)
                {
                    var svi = new[] { izbor }.Concat(ista).ToList();
                    var max = svi.Max(x => Upotreba(x.st));
                    var najvise = svi.Where(x => Upotreba(x.st) == max).ToList();
                    p.Kandidati = string.Join("; ", svi.Select(x => x.st.Id + " " + x.st.Opis + " (upotreba " + Upotreba(x.st) + ")"));
                    if (max == 0 || najvise.Count > 1)
                    {
                        p.Napomena = "šifra " + sifra + " pripada stanicama " + string.Join(", ", svi.Select(x => x.st.Id)) + (max == 0 ? " – nijedna nije korišćena" : " – ista upotreba") + "; nije upisano";
                        p.Pouzdanost = (int)Math.Round(izbor.o * 50);
                        return;
                    }
                    izbor = najvise[0];
                    p.Napomena = "šifra " + sifra + " pripada stanicama " + string.Join(", ", svi.Select(x => x.st.Id)) + " – izabrana najviše korišćena (pravilo 6)";
                }
            }
            if (izbor.o < PragStanice)
            {
                // v3.3.11 (T2, #156 – odluka 12.12.): opšti prag ostaje 0,88; od 0,80 samo uz pravilo reči i istu državu (iz dokumenta ili teksta); više stanica
                // različitih naziva prolazi → prazno; upis uz INTERNO
                var drT = drzave.Concat(Drzave(tekst)).Distinct().ToList();
                var poRec = drT.Count == 0 ? new List<(StanicaZapis st, double o, (int reci, string zasto) pr)>()
                    : lista.Where(x => x.o >= Pravila.PragoviSigurnosti.StanicaDonji && x.st.Drzava.Length > 0 && drT.Contains(x.st.Drzava) && dozvoljena(x.st))
                        .Select(x => (x.st, x.o, pr: PraviloReci.ProveriStanicu(tekst, x.st.Opis)))
                        .Where(x => x.pr.reci > 0).OrderByDescending(x => x.pr.reci).ThenByDescending(x => x.o).ThenByDescending(x => Upotreba(x.st)).ThenBy(x => x.st.Id).ToList();
                var vrhS = poRec.Where(x => poRec.Count > 0 && x.pr.reci == poRec[0].pr.reci).ToList();
                // code-review 3.3.11: stanica i njena granična varijanta („X“ / „X gr.“) su ista stanica – bira se osnovna, granična ide ispod (granicna)
                string Osn(string norm) => Regex.Replace(norm ?? "", @" GR$", "");
                // v3.3.12 (R-L433, arhiva „Lukavac“ 26.11.): tekst je tačan naziv druge stanice (463 Lukavac, BiH) koju je isključio filter države –
                // pravilo reči tada ne bira drugu stanicu sličnog naziva (762 Lukavac Kolubarski), polje ostaje prazno uz napomenu
                // code-review 3.3.12: samo ceo tekst (ne deo „X / Y“) i samo stanica koja ovde nije dozvoljena (filter ili druga država)
                var tekstNorm = Slicnost.Stanica(tekst ?? "");
                var tacnaDruga = poRec.Count == 0 || tekstNorm.Length < 2 ? null
                    : s.Stanice.FirstOrDefault(x => x.Norm == tekstNorm && Osn(x.Norm) != Osn(vrhS[0].st.Norm) && (!dozvoljena(x) || !drT.Contains(x.Drzava)));
                if (tacnaDruga != null)
                {
                    p.Napomena = "najbliži naziv ispod praga " + PragStanice.ToString("0.00", CultureInfo.InvariantCulture) + " – tekst je tačan naziv stanice "
                        + tacnaDruga.Id + " " + tacnaDruga.Opis + (tacnaDruga.Drzava.Length > 0 ? " (" + tacnaDruga.Drzava + ")" : "") + ", koja ovde nije dozvoljena; pravilo reči ne bira drugu stanicu – ručno";
                    p.Pouzdanost = (int)Math.Round(izbor.o * 100); return;
                }
                if (poRec.Count > 0 && vrhS.All(x => Osn(x.st.Norm) == Osn(vrhS[0].st.Norm)))
                {
                    var iz = vrhS.OrderBy(x => Regex.IsMatch(x.st.Norm, @" GR$") ? 1 : 0).First();
                    p.Id = iz.st.Id; p.Pouzdanost = (int)Math.Round(iz.o * 100); p.Osnov = Pogodak.OsnovPraviloReci;
                    p.Napomena = "upisano po pravilu reči (ocena " + iz.o.ToString("0.00", CultureInfo.InvariantCulture) + ", " + iz.st.Id + " " + iz.st.Opis + " (" + iz.st.Drzava + "); " + iz.pr.zasto + ") – proveriti";
                    NajbliziNazivi.Add("Stanica „" + p.Tekst + "“ → " + iz.st.Id + " " + iz.st.Opis + " (" + iz.st.Drzava + "), " + p.Napomena);
                    // code-review 3.3.11: stanica po pravilu reči prolazi i sinonim (tmpSinonimi) i graničnu varijantu („X gr.“) kao i stanica iznad praga
                    izbor = (iz.st, iz.o);
                }
                else
                {
                    p.Napomena = "najbliži naziv ispod praga " + PragStanice.ToString("0.00", CultureInfo.InvariantCulture) + (poRec.Count > 0 ? " (više stanica prolazi pravilo reči – ručno)" : "");
                    p.Pouzdanost = (int)Math.Round(izbor.o * 100); return;
                }
            }
            var dup = bliski.Where(x => x.st.Norm == izbor.st.Norm && x.st.Id != izbor.st.Id).ToList();
            if (dup.Count > 0) p.Napomena = (p.Napomena.Length > 0 ? p.Napomena + "; " : "") + "duplikat u šifarniku: izabran " + izbor.st.Id + " (upotreba " + Upotreba(izbor.st) + "), ostali: " + string.Join(", ", dup.Select(x => x.st.Id + " (upotreba " + Upotreba(x.st) + ")"));
            var st0 = izbor.st;
            // sinonim važi i za izabranu stanicu: naziv izabrane stanice je u tmpSinonimi („Pančevo“ 1464 → 246) – i kada OCR šum
            // („PANČEVO jr“) sprečava tačno poklapanje teksta
            var preusmeren = s.Sinonimi.FirstOrDefault(x => x.Tip == "STANICA" && x.Tekst == st0.Norm && x.CiljniId != st0.Id);
            if (preusmeren != null && s.Stanice.FirstOrDefault(x => x.Id == preusmeren.CiljniId) is StanicaZapis cilj)
            {
                p.Napomena = (p.Napomena.Length > 0 ? p.Napomena + "; " : "") + "sinonim „" + preusmeren.Tekst + "“: " + st0.Id + " → " + cilj.Id;
                st0 = cilj;
            }
            p.Id = st0.Id; p.Pouzdanost = (int)Math.Round(Math.Min(1, izbor.o) * 100);
            if (granicna && !Regex.IsMatch(st0.Norm, @" GR$"))
            {
                var gr = s.Stanice.Where(x => x.Norm == st0.Norm + " GR")
                    .OrderByDescending(x => x.Granicna).ThenByDescending(x => x.Drzava == st0.Drzava).ThenByDescending(Upotreba).ThenBy(x => x.Id).FirstOrDefault();
                if (gr != null)
                {
                    p.Id = gr.Id;
                    p.Napomena = (p.Napomena.Length > 0 ? p.Napomena + "; " : "") + "granična varijanta „" + gr.Opis + "“ za " + st0.Id + " " + st0.Opis;
                }
            }
        }

        // ------------------------------------------------------------------------------------------- partneri

        /// <summary>
        /// v2.9.1: partneri koji nisu nađeni ili su nađeni preko šifre/skraćenice bez UIC-a ili oznake Prevoznik – za dnevnu internu listu
        /// („nije nađen u Partnerji: UIC …, naziv …“, „partner postoji, ali nema UIC / oznaku Prevoznik: PaSifra …“).
        /// </summary>
        public readonly SortedSet<string> ZaSifarnik = new SortedSet<string>(StringComparer.Ordinal);

        private static readonly HashSet<string> NisuSkracenice = new HashSet<string>
        {
            "KP", "SRB", "RS", "DOO", "AD", "SRO", "KFT", "ZRT", "GMBH", "SRL", "SPA", "LTD", "THE", "AND", "FOR", "RAIL", "CARGO", "VIA",
        };

        /// <summary>Skraćenice prevoznika iz teksta r57/r13 („3277 CRW“ → CRW): reči od 3–6 velikih slova.</summary>
        internal static List<string> Skracenice(string tekst) =>
            Regex.Matches(tekst ?? "", @"(?<![\p{L}\d])\p{Lu}{3,6}(?![\p{L}\d])").Cast<Match>().Select(m => Slicnost.Osnovno(m.Value))
                .Where(x => x.Length >= 3 && !NisuSkracenice.Contains(x)).Distinct().ToList();

        /// <summary>
        /// Partner po nazivu → PaSifra. Redosled (v2.9.1): (1) tmpSinonimi; za prevoznika: (2) tačan UIC među Prevoznik = 1, (3) tačan UIC
        /// među svim partnerima (napomena „oznaka Prevoznik nije postavljena“), (4) skraćenica iz r57/r13 kao posebna reč naziva
        /// (PaNaziv, PaDoNaziv), prednost Prevoznik = 1 i zemlja deonice – jedan kandidat → pouzdanost 90, više → NULL i kandidati;
        /// (5) sličnost naziva ≥ 0,85. Dva bliska kandidata (razlika &lt; 0,05) → NULL, osim kada samo jedan odgovara zemlji iz dokumenta
        /// ili ulozi (Prevoznik / Posiljalac / Primalac) – filter bira između kandidata, ne isključuje ostale.
        /// </summary>
        /// <summary>Opšte reči u nazivima firmi – nisu znak identiteta partnera.</summary>
        private static readonly HashSet<string> OpsteReci = new HashSet<string>(StringComparer.Ordinal)
        {
            "SERVICES", "SERVICE", "SERVIS", "LOGISTICS", "LOGISTIC", "LOGISTIKA", "LOGISTIK", "CARGO", "TRANSPORT", "TRANSPORTS", "RAIL", "RAILWAY",
            "BEOGRAD", "BELGRADE", "NOVI", "TRADE", "TRADING", "INTERNATIONAL", "GROUP", "SPEDICIJA", "SPEDITION", "HOLDING", "COMPANY", "EXPORT",
            "IMPORT", "INDUSTRY", "INDUSTRIJA", "SRBIJA", "SERBIA", "HUNGARIA", "AUSTRIA", "GMBH", "LIMITED", "FREIGHT", "TERMINAL", "TERMINALS",
        };

        /// <summary>v3.2: reč naziva (5+ slova, nije opšta) koja je cela reč u nazivu tačno jednog partnera; null ako nema takve.</summary>
        private (PartnerZapis, string)? JedinstvenaRec(string normalizovanNaziv)
        {
            // v3.3.11 (T1, „Italy 3 p.A.“ → 2681 CHS ITALY): i opšte reči / pravne forme iz pragova sigurnosti (države, delatnost) nisu jedinstvena reč
            foreach (var w in (normalizovanNaziv ?? "").Split(' ').Where(x => x.Length >= 5 && Regex.IsMatch(x, @"^\p{L}+$") && !OpsteReci.Contains(x)
                                                                               && !Pravila.PragoviSigurnosti.OpsteReci.Contains(x) && !Pravila.PragoviSigurnosti.PravneForme.Contains(x)).Distinct())
            {
                var sa = s.Partneri.Where(z => (" " + z.Norm1 + " ").Contains(" " + w + " ") || (" " + z.Norm2 + " ").Contains(" " + w + " ")).Take(2).ToList();
                if (sa.Count == 1) return (sa[0], w);
            }
            return null;
        }

        public Pogodak Partner(string naziv, string uic = null, string[] drzave = null, string uloga = null)
        {
            var p = new Pogodak { Tekst = (naziv ?? "").Trim() };
            var n = Slicnost.Partner(naziv);
            var u = Regex.Replace(uic ?? "", @"\D", "");
            var drOblik = Slicnost.DrzaveIzPravnogOblika(naziv).ToList();
            var dr = (drzave ?? new string[0]).Concat(drOblik).Distinct().ToList();
            if (n.Length > 0)
            {
                // v2.9.2 (3a.3): sinonim ima prednost nad poređenjem po nazivu; sinonim je ceo sadržan u nazivu (pravna forma ostaje),
                // najduži prvi: „BUDAMAR SOUTH SRO“ → 3355, „BUDAMAR SOUTH“ → 3143, „BUDAMAR LOGISTICS“ → 1580, „BUDAMAR“ → 3143
                var ns = " " + Slicnost.SinonimPartnera(naziv) + " ";
                var sin = s.Sinonimi.Where(x => x.Tip == "PARTNER" && !string.IsNullOrEmpty(x.Tekst) && s.Partneri.Any(z => z.PaSifra == x.CiljniId))
                    .Where(x => x.Tekst == n || ns.Contains(" " + Slicnost.SinonimPartnera(x.Tekst) + " "))
                    .OrderByDescending(x => Slicnost.SinonimPartnera(x.Tekst).Length).FirstOrDefault();
                if (sin != null) { p.Id = sin.CiljniId; p.Pouzdanost = 100; p.Napomena = "sinonim (tmpSinonimi: „" + sin.Tekst + "“)"; return p; }
            }
            bool Uloga(PartnerZapis z) => uloga == "prevoznik" ? z.Prevoznik : uloga == "posiljalac" ? z.Posiljalac : uloga == "primalac" ? z.Primalac : true;
            double Ocena(PartnerZapis z) => Math.Max(Slicnost.Ocena(n, z.Norm1), Slicnost.Ocena(n, z.Norm2));
            string Opis(PartnerZapis z, double o) => z.PaSifra + " " + z.PaNaziv + (z.Drzava.Length > 0 ? " (" + z.Drzava + ")" : "") + (z.Uic.Length > 0 ? " UIC " + z.Uic : "") + " " + o.ToString("0.00", CultureInfo.InvariantCulture);
            string Oznaka(PartnerZapis z) => z.PaSifra + " " + z.PaNaziv;
            // v3.2.1 (tačka 6): i platilac se traži po UIC šifri iz teksta r7 („INRAIL 3128“, „UIC 3154“) pre poređenja naziva – svaki partner sa tom šifrom
            if ((uloga == "prevoznik" || uloga == "platilac") && u.Length == 4)
            {
                var poUic = s.Partneri.Where(z => (uloga != "prevoznik" || z.Prevoznik) && z.Uic.TrimStart('0') == u.TrimStart('0')).ToList();
                var bezOznake = false;
                if (poUic.Count == 0 && uloga == "prevoznik") { poUic = s.Partneri.Where(z => z.Uic.Length > 0 && z.Uic.TrimStart('0') == u.TrimStart('0')).ToList(); bezOznake = poUic.Count > 0; }
                if (poUic.Count > 0)
                {
                    var ocene = poUic.Select(z => (z, o: n.Length > 0 ? Ocena(z) : 0)).OrderByDescending(x => x.o).ThenByDescending(x => dr.Contains(x.z.Drzava)).ThenBy(x => x.z.PaSifra).ToList();
                    var z0 = ocene[0];
                    // ista UIC šifra kod više partnera, a nazivi ne razlikuju jednog (razlika < 0,05): NULL i kandidati (odluka 14.11.)
                    if (ocene.Count > 1 && ocene[0].o - ocene[1].o < RazlikaKandidata)
                    {
                        p.Kandidati = string.Join("; ", ocene.Take(3).Select(x => Opis(x.z, x.o)));
                        p.Napomena = "UIC " + u + ": " + poUic.Count + " partnera sa istom šifrom, nazivi bliski (razlika < " + RazlikaKandidata.ToString("0.00", CultureInfo.InvariantCulture) + ") – nije upisano";
                        p.Pouzdanost = (int)Math.Round(80 * z0.o);
                        return p;
                    }
                    p.Id = z0.z.PaSifra; p.Pouzdanost = poUic.Count == 1 ? 95 : (int)Math.Round(80 + 15 * z0.o);
                    p.Kandidati = string.Join("; ", ocene.Take(3).Select(x => Opis(x.z, x.o)));
                    // v3.3.13 (C2b, odluka 14.12. O2 = B): uvek naglasiti da je partner upisan zbog UIC broja
                    p.Napomena = Saobracaj.Agent.CimProvera.Pravila.RicsKodovi.TekstPoUic(u) + (poUic.Count > 1 ? " (" + poUic.Count + " partnera sa istom šifrom, izbor po nazivu)" : "") + (n.Length > 0 && z0.o < 0.5 ? "; naziv iz dokumenta se ne poklapa (" + z0.o.ToString("0.00", CultureInfo.InvariantCulture) + ")" : "")
                                 + (bezOznake ? "; oznaka Prevoznik nije postavljena" : "");
                    if (bezOznake) ZaSifarnik.Add("partner postoji, ali nema oznaku Prevoznik: PaSifra " + Oznaka(z0.z) + " (UIC " + u + ")");
                    return p;
                }
                p.Napomena = "UIC " + u + " nije u šifarniku; ";
            }
            // skraćenica prevoznika („3277 CRW“ → „CENTRAL RAILWAYS A.S. CRW“): posebna reč naziva – odmah kada je naziv samo skraćenica,
            // inače tek kada naziv ne prolazi prag („CER Hungary Zrt.“ se traži po nazivu, ne po „CER“)
            var samoSkracenica = Slicnost.Osnovno(naziv).Split(' ').Where(w => w.Length > 0).ToList() is var tok && tok.Count > 0 && tok.Count <= 2 && tok.All(w => w.Length <= 6);
            Pogodak PoSkracenici()
            {
                if (uloga != "prevoznik") return null;
                foreach (var sk in Skracenice(naziv))
                {
                    var kand = s.Partneri.Where(z => z.Reci1.Contains(sk) || z.Reci2.Contains(sk)).ToList();
                    // v2.9.1 (ispravka 16.11.): partner sa popunjenim UIC-om različitim od UIC-a iz dokumenta nije pogodak (PKP: 2151 ≠ 2338 PKP Cargo Connect)
                    if (u.Length == 4) kand = kand.Where(z => z.Uic.Length == 0).ToList();
                    if (kand.Count == 0) continue;
                    var uz = kand.Where(z => z.Prevoznik).ToList(); if (uz.Count > 0) kand = uz;
                    if (dr.Count > 0) { var zz = kand.Where(z => dr.Contains(z.Drzava)).ToList(); if (zz.Count > 0) kand = zz; }
                    p.Kandidati = string.Join("; ", kand.Take(3).Select(z => Opis(z, 1)));
                    if (kand.Count > 1) { p.Napomena += "skraćenica „" + sk + "“: " + kand.Count + " partnera – nije upisano"; p.Pouzdanost = 50; return p; }
                    var z1 = kand[0];
                    p.Id = z1.PaSifra; p.Pouzdanost = u.Length == 4 ? 70 : 90;
                    p.Napomena += "skraćenica „" + sk + "“ u nazivu partnera" + (u.Length == 4 ? " (UIC " + u + " nije u šifarniku – proveriti)" : "");
                    if (u.Length == 4)
                        ZaSifarnik.Add("proveriti: skraćenica „" + sk + "“ → PaSifra " + Oznaka(z1) + " (partner bez UIC-a; u dokumentu UIC " + u + ")");
                    else if (!z1.Prevoznik)
                        ZaSifarnik.Add("partner postoji, ali nema oznaku Prevoznik: PaSifra " + Oznaka(z1));
                    return p;
                }
                return null;
            }
            if (samoSkracenica && PoSkracenici() is Pogodak ps) return ps;
            if (n.Length < 2)
            {
                p.Napomena += "naziv nije pročitan";
                if (uloga == "prevoznik" && u.Length == 4) ZaSifarnik.Add("nije nađen u Partnerji: UIC " + u + ", naziv " + (p.Tekst.Length > 0 ? p.Tekst : "–"));
                return p;
            }
            // v3.3.11 (T1, pravilo 4): „c/o“, „obo“, „on behalf of“ u nazivu pošiljaoca/primaoca – dva preduzeća u jednom tekstu (Milšped c/o Tetra Pak,
            // Borsari obo Ameropa) – ne upisuje se, ručno
            if ((uloga == null || uloga == "posiljalac" || uloga == "primalac") && PraviloReci.Posrednik(naziv))
            {
                p.Napomena += "u nazivu je posrednik (c/o, obo, on behalf of) – partner se ne upisuje, ručno";
                p.Pouzdanost = 0; return p;
            }
            var lista = s.Partneri.Select(z => (z, o: Ocena(z))).Where(x => x.o > 0.5)
                .OrderByDescending(x => x.o).ThenByDescending(x => Uloga(x.z)).ThenByDescending(x => dr.Contains(x.z.Drzava)).ToList();
            if ((lista.Count == 0 || lista[0].o < PragPartnera) && !samoSkracenica && PoSkracenici() is Pogodak ps2) return ps2;
            if (lista.Count == 0 || lista[0].o < PragPartnera)
            {
                if (uloga == "prevoznik") ZaSifarnik.Add("nije nađen u Partnerji: " + (u.Length == 4 ? "UIC " + u + ", " : "") + "naziv " + p.Tekst);
                if (lista.Count == 0) { p.Napomena += "partner nije pronađen"; return p; }
            }
            var izbor = lista[0];
            p.Kandidati = string.Join("; ", lista.Take(3).Select(x => Opis(x.z, x.o)));
            // v3.2 (tačka 1, Coal 16 „Kopax Services doo“ → 1765 KOPAX RAIL SERVICES DOO BEOGRAD): ispod praga, ali reč iz naziva (5+ slova, nije
            // opšta reč) postoji kao reč u nazivu TAČNO JEDNOG partnera – taj partner (pouzdanost 86, poreklo „jedinstvena reč“)
            // (samo naziv firme: „INRAIL 3128“ sa UIC šifrom je prevoznik u lancu, ne potvrda platioca)
            if (izbor.o < PragPartnera && !(uloga == "platilac" && Regex.IsMatch(naziv ?? "", @"(?<!\d)\d{4}(?!\d)")) && JedinstvenaRec(n) is (PartnerZapis jz, string rec))
            {
                p.Id = jz.PaSifra; p.Pouzdanost = 86; p.Napomena += "jedinstvena reč „" + rec + "“ u nazivu partnera (ocena naziva " + izbor.o.ToString("0.00", CultureInfo.InvariantCulture) + ")";
                return p;
            }
            // v3.3.11 (T1, #155 menja #81 – odluka 12.12.): ispod sigurnog praga (0,85) upis samo od 0,80 i samo uz proveru reči (PraviloReci); više
            // kandidata prolazi → više poklopljenih reči; izjednačeno, a isto preduzeće upisano dva puta (iste razlikovne reči, ista država) → manji ID;
            // različita preduzeća → prazno; država iz teksta ne sme da se kosi sa državom kandidata; svaki upis uz INTERNO
            if (izbor.o < PragPartnera)
            {
                string O2(double x) => x.ToString("0.00", CultureInfo.InvariantCulture);
                if (izbor.o < Pravila.PragoviSigurnosti.PartnerDonji)
                {
                    p.Napomena += "nije pronađen u Partnerji (najbliži naziv " + O2(izbor.o) + " < " + O2(Pravila.PragoviSigurnosti.PartnerDonji) + ")";
                    p.Pouzdanost = (int)Math.Round(izbor.o * 100); return p;
                }
                var drTeksta = dr.Concat(Drzave(naziv)).Distinct().ToList();
                bool DrzavaSeKosi(PartnerZapis z) => drTeksta.Count > 0 && z.Drzava.Length > 0 && !drTeksta.Contains(z.Drzava) && !(z.Drzava == "AU" && drTeksta.Contains("AT"));
                var poRecima = lista.Where(x => x.o >= Pravila.PragoviSigurnosti.PartnerDonji && !DrzavaSeKosi(x.z))
                    .Select(x =>
                    {
                        var a1 = PraviloReci.Proveri(naziv, x.z.PaNaziv);
                        var a2 = string.IsNullOrEmpty(x.z.PaDoNaziv) ? (reci: 0, zasto: "") : PraviloReci.Proveri(naziv, x.z.PaDoNaziv);
                        return (x.z, x.o, pr: a1.reci >= a2.reci ? a1 : a2);
                    })
                    .Where(x => x.pr.reci > 0)
                    .OrderByDescending(x => x.pr.reci).ThenByDescending(x => x.o).ThenBy(x => x.z.PaSifra).ToList();
                if (poRecima.Count == 0)
                {
                    p.Napomena += "nije pronađen u Partnerji (najbliži naziv " + O2(izbor.o) + ", reči naziva se ne poklapaju – pravilo reči #155)";
                    p.Pouzdanost = (int)Math.Round(izbor.o * 100); return p;
                }
                var vrh = poRecima.Where(x => x.pr.reci == poRecima[0].pr.reci).ToList();
                if (vrh.Count > 1 && !vrh.Skip(1).All(x => PraviloReci.Duplikat(vrh[0].z.PaNaziv, vrh[0].z.Drzava, x.z.PaNaziv, x.z.Drzava)))
                {
                    p.Kandidati = string.Join("; ", vrh.Take(3).Select(x => Opis(x.z, x.o)));
                    p.Napomena += "više različitih partnera prolazi pravilo reči (" + string.Join(", ", vrh.Take(3).Select(x => x.z.PaSifra)) + ") – nije upisano, ručno";
                    p.Pouzdanost = (int)Math.Round(izbor.o * 50); return p;
                }
                var iz = vrh.OrderBy(x => x.z.PaSifra).First();
                // izjednačena različita preduzeća (VTG AT/DE/CH): drugi partner slične ocene čiji naziv takođe sadrži sve razlikovne reči teksta, a nije
                // duplikat izabranog – tekst ih ne razlikuje → prazno, ručno
                var reciTeksta = PraviloReci.RazlikovneReci(naziv);
                var suparnici = lista.Where(x => x.z.PaSifra != iz.z.PaSifra && x.o >= Pravila.PragoviSigurnosti.PartnerDonji && Math.Abs(x.o - iz.o) < RazlikaKandidata
                        && !PraviloReci.Duplikat(iz.z.PaNaziv, iz.z.Drzava, x.z.PaNaziv, x.z.Drzava)
                        && reciTeksta.Count > 0 && reciTeksta.All(w => PraviloReci.RazlikovneReci(x.z.PaNaziv + " " + x.z.PaDoNaziv).Any(r => PraviloReci.IstaRec(r, w))))
                    .ToList();
                if (suparnici.Count > 0)
                {
                    p.Kandidati = string.Join("; ", new[] { (iz.z, iz.o) }.Concat(suparnici.Select(x => (x.z, x.o))).Take(3).Select(x => Opis(x.Item1, x.Item2)));
                    p.Napomena += "izjednačeni različiti partneri istih reči (" + iz.z.PaSifra + ", " + string.Join(", ", suparnici.Take(3).Select(x => x.z.PaSifra)) + ") – nije upisano, ručno";
                    p.Pouzdanost = (int)Math.Round(izbor.o * 50); return p;
                }
                p.Id = iz.z.PaSifra; p.Pouzdanost = (int)Math.Round(iz.o * 100);
                var opisPr = "upisano po pravilu reči (ocena " + O2(iz.o) + ", kandidat " + Oznaka(iz.z) + "; " + iz.pr.zasto + (vrh.Count > 1 ? "; duplikat u Partnerji – izabran manji ID od " + string.Join("/", vrh.Select(x => x.z.PaSifra)) : "") + ")";
                p.Napomena += opisPr + " – proveriti";
                NajbliziNazivi.Add("„" + p.Tekst + "“ → " + Oznaka(iz.z) + (uloga != null ? " (" + uloga + ")" : "") + ", " + opisPr);
                return p;
            }
            // dva bliska kandidata (razlika < 0,05): NULL i kandidati – pogrešan partner je gori od praznog (odluka 14.11.; izuzetak su
            // nazivi iz tmpSinonimi); v2.9.1: ako samo jedan od bliskih odgovara zemlji iz dokumenta (ili ulozi), bira se on
            var bliski = lista.Where(x => izbor.o - x.o < RazlikaKandidata).ToList();
            if (bliski.Count > 1)
            {
                // v2.9.2 (3a.3, odluka 17.11.): pravna forma je znak zemlje (s.r.o. → SK/CZ, d.o.o. → SRB/HR/SI/BA…), zatim zemlja iz adrese
                // u dokumentu; ako ni tada nema jednog kandidata → NULL i kandidati
                var drDok = (drzave ?? new string[0]).ToList();
                var poObliku = drOblik.Count > 0 ? bliski.Where(x => drOblik.Contains(x.z.Drzava)).ToList() : bliski;
                if (poObliku.Count == 0) poObliku = bliski;
                var poZemlji = drDok.Count > 0 ? poObliku.Where(x => drDok.Contains(x.z.Drzava)).ToList() : poObliku;
                if (poZemlji.Count == 0) poZemlji = poObliku;
                var poUlozi = poZemlji.Where(x => Uloga(x.z)).ToList();
                var jedan = poZemlji.Count == 1 ? poZemlji[0] : poUlozi.Count == 1 && poZemlji.Count > 1 ? poUlozi[0] : ((PartnerZapis z, double o)?)null;
                if (jedan != null && jedan.Value.o >= PragNajblizi && (jedan.Value.o >= PragPartnera || IsteReci(n, jedan.Value.z)))
                {
                    p.Id = jedan.Value.z.PaSifra; p.Pouzdanost = (int)Math.Round(jedan.Value.o * 85);
                    if (jedan.Value.o < PragPartnera)
                    {
                        p.Napomena += "najbliži naziv (ocena " + jedan.Value.o.ToString("0.00", CultureInfo.InvariantCulture) + ") – proveriti; ";
                        NajbliziNazivi.Add("„" + p.Tekst + "“ → " + Oznaka(jedan.Value.z) + (uloga != null ? " (" + uloga + ")" : "") + ", ocena " + jedan.Value.o.ToString("0.00", CultureInfo.InvariantCulture));
                    }
                    p.Napomena += "bliski kandidati – izabran po " + (poObliku.Count == 1 && drOblik.Count > 0 && poObliku.Count < bliski.Count ? "pravnoj formi (" + string.Join("/", drOblik) + ")"
                        : poZemlji.Count == 1 && drDok.Count > 0 ? "zemlji iz dokumenta (" + string.Join("/", drDok) + ")" : "oznaci uloge (" + uloga + ")");
                    p.Kandidati = string.Join("; ", bliski.Take(3).Select(x => Opis(x.z, x.o)));
                    return p;
                }
                // v3.3.11 (T1, pravilo 2): isto preduzeće upisano dva puta (BorsodChem 1670/1743 – ista ocena) → manji ID, uz INTERNO
                if (bliski.Skip(1).All(x => PraviloReci.Duplikat(bliski[0].z.PaNaziv, bliski[0].z.Drzava, x.z.PaNaziv, x.z.Drzava)))
                {
                    var mn = bliski.OrderBy(x => x.z.PaSifra).First();
                    p.Id = mn.z.PaSifra; p.Pouzdanost = (int)Math.Round(Math.Min(1, mn.o) * 90);
                    p.Kandidati = string.Join("; ", bliski.Take(3).Select(x => Opis(x.z, x.o)));
                    var opisD = "duplikat u Partnerji (" + string.Join("/", bliski.Select(x => x.z.PaSifra)) + ", isti naziv i država) – izabran manji ID";
                    p.Napomena += opisD + " – proveriti";
                    NajbliziNazivi.Add("„" + p.Tekst + "“ → " + Oznaka(mn.z) + (uloga != null ? " (" + uloga + ")" : "") + ", " + opisD);
                    return p;
                }
                p.Napomena += "dva bliska kandidata (" + bliski[0].z.PaSifra + " " + bliski[0].o.ToString("0.00", CultureInfo.InvariantCulture) + ", " + bliski[1].z.PaSifra + " "
                              + bliski[1].o.ToString("0.00", CultureInfo.InvariantCulture) + "; razlika < " + RazlikaKandidata.ToString("0.00", CultureInfo.InvariantCulture) + ") – nije upisano";
                p.Pouzdanost = (int)Math.Round(izbor.o * 50);
                return p;
            }
            p.Id = izbor.z.PaSifra; p.Pouzdanost = (int)Math.Round(izbor.o * 100);
            if (uloga == "prevoznik" && (!izbor.z.Prevoznik || (u.Length == 4 && izbor.z.Uic.Length == 0)))
                ZaSifarnik.Add("partner postoji, ali nema " + (u.Length == 4 && izbor.z.Uic.Length == 0 ? "UIC " + u : "oznaku Prevoznik") + ": PaSifra " + Oznaka(izbor.z));
            return p;
        }

        /// <summary>
        /// v3.3.8 (B2): najbliži naziv ispod 0,85 sme da se upiše samo kada naziv dokumenta i partnera imaju isti broj značajnih reči i svaka reč je bliska
        /// (Jaro-Winkler ≥ 0,85, istim redom), ili su isti bez razmaka („LQA“ = „L Q A“). „Evro Trans“ ≠ „EVRO“ (reč viška).
        /// </summary>
        internal static bool IsteReci(string normDok, PartnerZapis z) =>
            IsteReci(normDok, z.Norm1) || (!string.IsNullOrEmpty(z.Norm2) && IsteReci(normDok, z.Norm2));

        internal static bool IsteReci(string a, string b)
        {
            a = (a ?? "").Trim(); b = (b ?? "").Trim();
            if (a.Length == 0 || b.Length == 0) return false;
            if (string.Equals(a.Replace(" ", ""), b.Replace(" ", ""), StringComparison.OrdinalIgnoreCase)) return true;
            var ra = a.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); var rb = b.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (ra.Length != rb.Length) return false;
            for (int i = 0; i < ra.Length; i++) if (Slicnost.JaroWinkler(ra[i].ToUpperInvariant(), rb[i].ToUpperInvariant()) < 0.85) return false;
            return true;
        }

        /// <summary>Država partnera iz šifarnika (PaSifDrzave), prazno ako nije upisana.</summary>
        public string DrzavaPartnera(int paSifra) => s.Partneri.FirstOrDefault(x => x.PaSifra == paSifra)?.Drzava ?? "";

        /// <summary>Partner sa oznakom Prevoznik = 1 po adresi pošiljaoca maila (domen u nazivu: „cercargo.eu“ → CER …) – samo kandidat za izvođenje.</summary>
        public Pogodak PrevoznikPoDomenu(string adresa)
        {
            var p = new Pogodak { Tekst = adresa ?? "" };
            var dom = Regex.Match(adresa ?? "", @"@([^@\s>]+)$").Groups[1].Value.ToLowerInvariant();
            if (dom.Length == 0) return p;
            var deo = dom.Split('.')[0];
            // „cercargo“ → „CER“ + „CARGO“: prva reč naziva partnera je početak domena
            var kand = s.Partneri.Where(z => z.Prevoznik && z.Reci1.Count > 0).Where(z =>
            {
                var prva = Slicnost.Osnovno(z.PaNaziv).Split(' ')[0].ToLowerInvariant();
                return prva.Length >= 3 && deo.StartsWith(prva, StringComparison.Ordinal);
            }).ToList();
            if (kand.Count == 0) { p.Napomena = "nema prevoznika za domen " + dom; return p; }
            p.Kandidati = string.Join("; ", kand.Take(5).Select(z => z.PaSifra + " " + z.PaNaziv + " (" + z.Drzava + ")"));
            var tld = dom.Substring(dom.LastIndexOf('.') + 1).ToUpperInvariant();
            var poZemlji = kand.Where(z => z.Drzava == tld || (tld == "EU" && false)).ToList();
            if (kand.Count == 1) { p.Id = kand[0].PaSifra; p.Pouzdanost = 60; p.Napomena = "pošiljalac maila (" + dom + ")"; }
            else if (poZemlji.Count == 1) { p.Id = poZemlji[0].PaSifra; p.Pouzdanost = 55; p.Napomena = "pošiljalac maila (" + dom + "), zemlja " + tld; }
            else p.Napomena = "pošiljalac maila (" + dom + "): više prevoznika – nije upisano";
            return p;
        }

        // ------------------------------------------------------------------------------------------- granični prelazi

        /// <summary>
        /// v2.9.1: granični prelaz (tmpSinonimi tip GRANICA: „KELEBIA“, „0711“, „HU“ → 328 Subotica gr.) iz teksta (naziv prelaza, granični
        /// kod) ili zemlje susednog prevoznika. Po nazivu/kodu pouzdanost 90, samo po zemlji 60.
        /// </summary>
        public Pogodak Granica(string tekst, string zemlja = null)
        {
            var p = new Pogodak { Tekst = ((tekst ?? "") + (string.IsNullOrEmpty(zemlja) ? "" : " [" + zemlja + "]")).Trim() };
            var t0 = " " + Slicnost.Osnovno(tekst) + " ";
            // Prijepolje (i odredište u Srbiji) je prelaz samo uz znak Crne Gore u istom tekstu (Bar, Podgorica, MNE, ŽPCG)
            var crnaGora = Regex.IsMatch(t0, @" (BAR|PODGORICA|MNE|ZPCG|CRNA GORA|MONTENEGRO|BIJELO POLJE) ");
            foreach (var (rec, prelaz) in SusedniPrelazi)
                if (t0.Contains(" " + rec + " ") && (rec != "PRIJEPOLJE" || crnaGora) && s.Stanice.FirstOrDefault(z => z.Norm == prelaz && z.Granicna) is StanicaZapis zp)
                { p.Id = zp.Id; p.Pouzdanost = 90; p.Napomena = "granični prelaz „" + zp.Opis + "“ (" + rec.ToLowerInvariant() + ", v3.3.7 K7)"; return p; }
            // v3.3.7 (K7): upisuje se samo stanica sa GranicniPrelaz = 1 – cilj sinonima koji nije prelaz (277 Prijepolje teretna) se ne uzima
            var gr = s.Sinonimi.Where(x => x.Tip == "GRANICA" && s.Stanice.Any(z => z.Id == x.CiljniId && (z.Granicna || Regex.IsMatch(z.Norm ?? "", @" GR$")))).ToList();
            if (gr.Count == 0) { p.Napomena = "tabela prelaza (tmpSinonimi GRANICA) je prazna"; return p; }
            var t = " " + Slicnost.Osnovno(tekst) + " ";
            // naziv prelaza ili kod (duži tekstovi prvo: „STAMORA MORAVITA“ pre „HU“); oznake zemalja samo iz parametra zemlja
            foreach (var x in gr.Where(x => x.Tekst.Length > 3 || Regex.IsMatch(x.Tekst, @"^\d+$")).OrderByDescending(x => x.Tekst.Length))
                if (t.Contains(" " + x.Tekst + " ")) { p.Id = x.CiljniId; p.Pouzdanost = 90; p.Napomena = "granični prelaz „" + x.Tekst + "“"; return p; }
            foreach (var z in Drzave(zemlja))
            {
                if (VisePrelaza.TryGetValue(z, out var vise) && vise.Length > 0)
                {
                    p.Kandidati = string.Join("; ", vise.Select(id => id + " " + ImeStanice(id)));
                    p.Napomena = "zemlja " + z + " ima više graničnih prelaza – samo po zemlji se ne određuje (NULL i kandidati)";
                    return p;
                }
                var x = gr.FirstOrDefault(y => y.Tekst == z);
                if (x != null) { p.Id = x.CiljniId; p.Pouzdanost = 60; p.Napomena = "granični prelaz samo po zemlji susednog prevoznika (" + z + ")"; return p; }
            }
            p.Napomena = "granični prelaz nije prepoznat";
            return p;
        }

        /// <summary>
        /// v2.9.1 (odluka 16.11.): zemlje sa više prelaza prema Srbiji – samo po zemlji se prelaz ne pogađa. v3.1: prelazi po nazivu iz OP_Stanice
        /// (ID se razlikuje od dbo.stanice: Šid gr. 381 → 382, Bogojevo gr. 51 → 52).
        /// </summary>
        private static readonly Dictionary<string, string[]> VisePrelazaNazivi = new Dictionary<string, string[]> { ["HR"] = new[] { "SID GR", "BOGOJEVO GR" } };

        private Dictionary<string, int[]> VisePrelaza => VisePrelazaNazivi.ToDictionary(kv => kv.Key,
            kv => kv.Value.Select(n => s.Stanice.FirstOrDefault(z => z.Norm == n)?.Id ?? 0).Where(id => id > 0).ToArray());

        // ------------------------------------------------------------------------------------------- NHM

        private string OpisNhm(NhmZapis z) => z.Id + " " + z.Prikaz + " " + PodaciPosla.Skrati(z.Naziv, 60);

        /// <summary>
        /// v2.9.1 (tačka 3.1): NHM iz šifre (samo cifre) → ID iz planiranje.tmpNHM. 8 cifara → tačan Kod8; inače redovi sa istim Kod6:
        /// tačno jedan → taj red; nijedan ili više → red grupe Kod4 (Nivo 4); bez Kod4 → NULL i kandidati.
        /// </summary>
        public Pogodak Nhm(string sifra)
        {
            var d = Regex.Replace(sifra ?? "", @"\D", "");
            var p = new Pogodak { Tekst = sifra ?? "" };
            if (d.Length < 4) { p.Napomena = "NHM nije pročitan"; return p; }
            if (s.Nhm.Count == 0) { p.Napomena = "šifarnik planiranje.tmpNHM nije učitan"; return p; }
            if (d.Length > 8) d = d.Substring(0, 8);
            if (d.Length == 8 && s.Nhm.FirstOrDefault(z => z.Kod8 == d) is NhmZapis t8) { p.Id = t8.Id; p.Pouzdanost = 100; p.Napomena = "Kod8 " + t8.Prikaz; return p; }
            var d4 = d.Substring(0, 4);
            if (d.Length >= 6)
            {
                var d6 = d.Substring(0, 6);
                var k6 = s.Nhm.Where(z => z.Kod6 == d6 && z.Nivo >= 6).ToList();
                if (k6.Count == 1) { p.Id = k6[0].Id; p.Pouzdanost = 95; p.Napomena = "Kod6 " + d6 + " → " + k6[0].Prikaz; return p; }
                if (k6.Count > 1) p.Kandidati = string.Join("; ", k6.Take(4).Select(OpisNhm));
                p.Napomena = "Kod6 " + d6 + (k6.Count == 0 ? " ne postoji" : ": " + k6.Count + " redova") + " – ";
            }
            var g = s.Nhm.Where(z => z.Kod4 == d4 && z.Nivo == 4).OrderBy(z => z.Id).FirstOrDefault();
            if (g != null) { p.Id = g.Id; p.Pouzdanost = d.Length == 4 ? 100 : 85; p.Napomena += "grupa " + d4; return p; }
            var sl = s.Nhm.Where(z => z.Kod4 == d4).ToList();
            if (sl.Count == 0) sl = s.Nhm.Where(z => z.Kod8.StartsWith(d.Substring(0, 2), StringComparison.Ordinal) && z.Nivo <= 4).ToList();
            p.Kandidati = string.Join("; ", sl.Take(3).Select(OpisNhm));
            p.Napomena += "NHM " + d + ": grupa " + d4 + " nije u tarifi";
            return p;
        }

        private static readonly HashSet<string> NhmStop = new HashSet<string>
        {
            "ILI", "SVE", "VRSTE", "OSIM", "THE", "AND", "FOR", "BULK", "RINFUZA", "RASUTO", "TERET", "ROBA", "NEW", "USED", "OSTALO", "OSTALI", "WAGON", "KOLA", "VAGON",
        };

        /// <summary>
        /// v2.9.1 (tačka 3.1.2): NHM po nazivu robe kada šifre nema – tmpSinonimi (tip NHM, CiljniID = tmpNHM.ID), pa reči naziva u
        /// nazivu iz tarife (NazivNorm). Jedan kandidat → njegov red; više kandidata iste grupe → red Kod4; ostalo → NULL i kandidati.
        /// </summary>
        public Pogodak NhmPoNazivu(string naziv)
        {
            var p = new Pogodak { Tekst = (naziv ?? "").Trim() };
            var n = Slicnost.Osnovno(naziv);
            if (n.Length < 3) { p.Napomena = "naziv robe nije pročitan"; return p; }
            var sin = s.Sinonimi.FirstOrDefault(x => x.Tip == "NHM" && x.Tekst == n && s.Nhm.Any(z => z.Id == x.CiljniId));
            if (sin != null) { p.Id = sin.CiljniId; p.Pouzdanost = 100; p.Napomena = "sinonim (tmpSinonimi)"; return p; }
            if (s.Nhm.Count == 0) { p.Napomena = "šifarnik planiranje.tmpNHM nije učitan"; return p; }
            var reci = n.Split(' ').Where(w => w.Length >= 3 && !NhmStop.Contains(w) && !Regex.IsMatch(w, @"\d")).Distinct().ToList();
            if (reci.Count == 0 || reci.Count > 6) { p.Napomena = "naziv robe nije upotrebljiv za traženje"; return p; }
            bool Rec(NhmZapis z, string w) => z.Reci.Contains(w) || (w.Length >= 5 && z.Reci.Any(x => x.Length >= 5 && (x.StartsWith(w.Substring(0, Math.Min(w.Length, x.Length) - 1), StringComparison.Ordinal) || w.StartsWith(x.Substring(0, x.Length - 1), StringComparison.Ordinal))));
            var kand = s.Nhm.Where(z => z.Nivo >= 4 && reci.All(w => Rec(z, w))).OrderBy(z => z.Reci.Count).ThenBy(z => z.Nivo).ToList();
            if (kand.Count == 0) { p.Napomena = "naziv robe „" + p.Tekst + "“ nije pronađen u tarifi (strani naziv → tmpSinonimi tip NHM)"; return p; }
            p.Kandidati = string.Join("; ", kand.Take(3).Select(OpisNhm));
            if (kand.Count == 1) { p.Id = kand[0].Id; p.Pouzdanost = 80; p.Napomena = "po nazivu robe"; return p; }
            var grupe = kand.Select(z => z.Kod4).Distinct().ToList();
            if (grupe.Count == 1 && s.Nhm.FirstOrDefault(z => z.Kod4 == grupe[0] && z.Nivo == 4) is NhmZapis g)
            { p.Id = g.Id; p.Pouzdanost = 75; p.Napomena = "po nazivu robe: " + kand.Count + " redova iste grupe " + grupe[0]; return p; }
            p.Napomena = "po nazivu robe: " + kand.Count + " kandidata u " + grupe.Count + " grupa – nije upisano";
            return p;
        }

        /// <summary>Red tmpNHM po ID-u (null ako ga nema).</summary>
        public NhmZapis NhmRed(int? id) => id.HasValue ? s.Nhm.FirstOrDefault(z => z.Id == id.Value) : null;

        /// <summary>NHM sa 4 cifre (VRNP u stavkama teretnice), npr. „1001“.</summary>
        public static string Nhm4(string sifra)
        {
            var d = Regex.Replace(sifra ?? "", @"\D", "");
            return d.Length >= 4 ? d.Substring(0, 4) : "";
        }
    }
}
