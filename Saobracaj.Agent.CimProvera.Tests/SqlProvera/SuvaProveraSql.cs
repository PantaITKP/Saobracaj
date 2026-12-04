using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace Saobracaj.Agent.CimProvera.Tests.SqlProvera
{
    /// <summary>
    /// v3.3.1 (PROMPT_v3.3.1 tačka B2): suva provera SQL skripti ispravke podataka – bez baze. Iz stanja „pre“ (SELECT nad rezervnim tabelama bkp_*,
    /// sačuvan kao JSON) izvršava naredbe skripte nad modelom tabela planiranje.tmpJobs / tmpTeretnica / tmpTeretnicaStavke i proverava sve uslove iz
    /// dela „provera“ (IF [NOT] EXISTS … INSERT @Greske). Skripta se ne predaje dok ovaj proračun ne prođe.
    /// Podržan je podskup T-SQL-a koji koriste skripte ispravki (UPDATE sa konstantama, INSERT tmpJobs / tmpTeretnica / tmpTeretnicaStavke, spajanje
    /// parova preko @Spajanja, IF NOT EXISTS … BEGIN … END). Neprepoznat uslov provere je greška (<see cref="Neprepoznato"/>) – ne preskače se tiho.
    /// Naredbe nad tmpJobsPolje, tmpDokument, tmpJobsIstorija i tmpJobsDogadjaj se ne modeluju (ne utiču na uslove).
    /// </summary>
    internal sealed class SuvaProveraSql
    {
        public readonly Dictionary<int, Dictionary<string, object>> Poslovi = new Dictionary<int, Dictionary<string, object>>();
        public readonly Dictionary<int, HashSet<string>> Rucno = new Dictionary<int, HashSet<string>>();
        /// <summary>Teretnica → (posao, broj stavki).</summary>
        public readonly Dictionary<int, (int? job, int stavki)> Teretnice = new Dictionary<int, (int? job, int stavki)>();
        /// <summary>v3.3.2: RB stavki teretnica koje skripta upisuje (zamena stavki) – za proveru „RB 1…N“.</summary>
        public readonly Dictionary<int, List<int>> RbStavki = new Dictionary<int, List<int>>();
        /// <summary>@Novi: UID maila → ID novog posla.</summary>
        public readonly Dictionary<int, int> Novi = new Dictionary<int, int>();
        public readonly List<string> Greske = new List<string>();
        public readonly List<string> Neprepoznato = new List<string>();
        public readonly List<string> Uslovi = new List<string>();
        public readonly List<string> Dnevnik = new List<string>();
        /// <summary>B3: spajanje parova po pravilu agenta (UpisUBazu.PlanSpajanja) umesto po SQL-u skripte – za poređenje pravila.</summary>
        public bool SpajanjePoAgentu;
        public readonly List<(int keep, int drop, int g)> Spajanja = new List<(int keep, int drop, int g)>();

        private readonly Dictionary<string, int> promenljive = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<int> posloviSkripte = new HashSet<int>();
        private int sledeciPosao = 900001, sledecaTeretnica = 800001, poslednjiIdentitet;
        private PlanSqlSpajanja sqlSpajanje;

        public static SuvaProveraSql IzJsona(string fajl, string pre = "pre")
        {
            var j = JObject.Parse(File.ReadAllText(fajl, Encoding.UTF8));
            var s = new SuvaProveraSql();
            foreach (JObject r in j[pre + "_poslovi"])
            {
                var red = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                foreach (var p in r.Properties()) red[p.Name] = Vrednost(p.Value);
                s.Poslovi[Convert.ToInt32(red["ID"])] = red;
            }
            foreach (JObject r in j[pre + "_rucno"]) s.RucnoZa((int)r["JobID"]).Add((string)r["Kolona"]);
            foreach (JObject r in j[pre + "_teretnice"]) s.Teretnice[(int)r["ID"]] = ((int?)r["JobID"], (int)r["Stavki"]);
            return s;
        }

        private static object Vrednost(JToken t)
        {
            switch (t.Type)
            {
                case JTokenType.Null: return null;
                case JTokenType.Integer: return (int)(long)t;
                case JTokenType.Float: return (decimal)(double)t;
                case JTokenType.Boolean: return (bool)t;
                default: return (string)t;
            }
        }

        private HashSet<string> RucnoZa(int id) => Rucno.TryGetValue(id, out var h) ? h : Rucno[id] = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // ------------------------------------------------------------------------------------------- deljenje na naredbe

        /// <summary>Bez komentara „--“ (van niski) i bez „GO“.</summary>
        internal static string BezKomentara(string sql)
        {
            var sb = new StringBuilder();
            bool niska = false;
            for (int i = 0; i < sql.Length; i++)
            {
                var c = sql[i];
                if (!niska && c == '-' && i + 1 < sql.Length && sql[i + 1] == '-') { while (i < sql.Length && sql[i] != '\n') i++; sb.Append('\n'); continue; }
                if (c == '\'') niska = !niska;
                sb.Append(c);
            }
            return Regex.Replace(sb.ToString(), @"(?im)^\s*GO\s*$", ";");
        }

        internal static List<string> Naredbe(string sql)
        {
            var l = new List<string>();
            var sb = new StringBuilder();
            bool niska = false; int dubina = 0;
            foreach (var c in sql)
            {
                if (c == '\'') niska = !niska;
                if (!niska) { if (c == '(') dubina++; else if (c == ')') dubina--; }
                if (c == ';' && !niska && dubina == 0) { Dodaj(); continue; }
                sb.Append(c);
            }
            Dodaj();
            return l;
            void Dodaj() { var t = Regex.Replace(sb.ToString(), @"\s+", " ").Trim(); if (t.Length > 0) l.Add(t); sb.Clear(); }
        }

        // ------------------------------------------------------------------------------------------- izvršavanje

        public void Izvrsi(string sql)
        {
            var tekst = BezKomentara(sql.Replace("\r", ""));
            // petlja spajanja (WHILE … END) se izdvaja celа – telo opisuje pravilo spajanja
            var w = Regex.Match(tekst, @"WHILE\s+@i\s*<=\s*@n\s*BEGIN", RegexOptions.IgnoreCase);
            if (w.Success)
            {
                var kraj = KrajBloka(tekst, w.Index + w.Length);
                sqlSpajanje = PlanSqlSpajanja.Procitaj(tekst.Substring(w.Index, kraj - w.Index));
                tekst = tekst.Substring(0, w.Index) + ";__SPAJANJA__;" + tekst.Substring(kraj);
            }
            bool preskoci = false;
            foreach (var n0 in Naredbe(tekst))
            {
                var n = n0;
                if (Regex.IsMatch(n, @"^END\b", RegexOptions.IgnoreCase)) { preskoci = false; n = Regex.Replace(n, @"^END\s*", "", RegexOptions.IgnoreCase); if (n.Length == 0) continue; }
                if (preskoci) continue;
                // IF NOT EXISTS (… KljucPosiljke = N'…') BEGIN <naredba> – nov posao samo ako ga nema
                var ine = Regex.Match(n, @"^IF NOT EXISTS \(SELECT 1 FROM planiranje\.tmpJobs WHERE Izvor = 'Agent' AND KljucPosiljke = N?'([^']*)'\) BEGIN (.*)$", RegexOptions.IgnoreCase);
                if (ine.Success)
                {
                    if (Poslovi.Values.Any(p => Equals(p.TryGetValue("KljucPosiljke", out var k) ? k : null, ine.Groups[1].Value))) { preskoci = true; Dnevnik.Add("preskočeno (posao postoji): " + ine.Groups[1].Value); continue; }
                    n = ine.Groups[2].Value;
                }
                // v3.3.2: IF NOT EXISTS (SELECT 1 FROM planiranje.tmpTeretnica WHERE JobID = N) BEGIN <naredba> – nova teretnica samo ako posao nema nijednu
                var inet = Regex.Match(n, @"^IF NOT EXISTS \(SELECT 1 FROM planiranje\.tmpTeretnica WHERE JobID = (\d+)\) BEGIN (.*)$", RegexOptions.IgnoreCase);
                if (inet.Success)
                {
                    if (Teretnice.Values.Any(t => t.job == int.Parse(inet.Groups[1].Value))) { preskoci = true; Dnevnik.Add("preskočeno (posao " + inet.Groups[1].Value + " ima teretnicu)"); continue; }
                    n = inet.Groups[2].Value;
                }
                if (Naredba(n) == Ishod.Stop) return;
            }
        }

        private enum Ishod { Dalje, Stop }

        private static int KrajBloka(string t, int od)
        {
            int dubina = 1;
            // CASE … END je izraz, ne blok – broji se kao otvaranje
            var m = Regex.Matches(t.Substring(od), @"\b(BEGIN|CASE|END)\b", RegexOptions.IgnoreCase);
            foreach (Match x in m)
            {
                dubina += x.Value.Equals("END", StringComparison.OrdinalIgnoreCase) ? -1 : 1;
                if (dubina == 0) return od + x.Index + x.Length;
            }
            throw new InvalidOperationException("WHILE bez END");
        }

        private Ishod Naredba(string n)
        {
            Match m;
            // @Poslovi
            if ((m = Regex.Match(n, @"^INSERT @Poslovi VALUES (.*)$", RegexOptions.IgnoreCase)).Success)
            { foreach (Match x in Regex.Matches(m.Groups[1].Value, @"\((\d+)\)")) posloviSkripte.Add(int.Parse(x.Groups[1].Value)); return Ishod.Dalje; }
            // zaštita: posao sa NajavaID / tuđi posao → STOP
            if ((m = Regex.Match(n, @"^IF EXISTS \(SELECT 1 FROM planiranje\.tmpJobs j JOIN @Poslovi p ON p\.ID = j\.ID WHERE (.*?)\) BEGIN", RegexOptions.IgnoreCase)).Success)
            {
                var pogodak = posloviSkripte.Where(Poslovi.ContainsKey).FirstOrDefault(id => Uslov(Poslovi[id], m.Groups[1].Value));
                if (pogodak != 0) { Greske.Add("STOP (zaštita skripte): posao " + pogodak); return Ishod.Stop; }
                return Ishod.Dalje;
            }
            if ((m = Regex.Match(n, @"^INSERT @Sablon SELECT TOP 1 .* FROM planiranje\.tmpTeretnicaStavke WHERE BrojTeretnice = (\d+|@\w+)$", RegexOptions.IgnoreCase)).Success)
            { sablonPrazan = !(Teretnice.TryGetValue(Broj(m.Groups[1].Value) ?? -1, out var ts) && ts.stavki > 0); return Ishod.Dalje; }
            if (Regex.IsMatch(n, @"^(SELECT|RETURN|DECLARE @(?!Spajanja)|SET (NOCOUNT|XACT_ABORT|ARITHABORT|ANSI_\w+|QUOTED_IDENTIFIER|CONCAT_NULL_YIELDS_NULL)|BEGIN TRANSACTION|IF OBJECT_ID|INSERT planiranje\.tmpJobsIstorija|INSERT planiranje\.tmpJobsPolje|UPDATE planiranje\.tmpJobsPolje|DELETE FROM planiranje\.tmpJobsPolje|UPDATE planiranje\.tmpDokument|INSERT @Sablon|INSERT @Dok|IF @@ROWCOUNT|ELSE|IF EXISTS \(SELECT 1 FROM @Greske\))", RegexOptions.IgnoreCase))
            {
                // IF @@ROWCOUNT > 0 INSERT tmpJobsIstorija … – samo istorija
                return Ishod.Dalje;
            }
            if (n.StartsWith("DECLARE @Spajanja", StringComparison.OrdinalIgnoreCase)) return Ishod.Dalje;
            if ((m = Regex.Match(n, @"^INSERT @Spajanja \([^)]*\) VALUES (.*)$", RegexOptions.IgnoreCase)).Success)
            {
                foreach (Match x in Regex.Matches(m.Groups[1].Value, @"\(\s*(\d+)\s*,\s*(\d+)\s*,\s*(\d)\s*,\s*N?'(?:[^']|'')*'\s*,\s*'([^']*)'\s*\)"))
                    Spajanja.Add((int.Parse(x.Groups[1].Value), int.Parse(x.Groups[2].Value), int.Parse(x.Groups[3].Value)));
                vrsteSpajanja = Regex.Matches(m.Groups[1].Value, @"\(\s*\d+\s*,\s*(\d+)\s*,\s*\d\s*,\s*N?'(?:[^']|'')*'\s*,\s*'([^']*)'\s*\)").Cast<Match>().ToDictionary(x => int.Parse(x.Groups[1].Value), x => x.Groups[2].Value);
                return Ishod.Dalje;
            }
            if (n == "__SPAJANJA__") { Spoji(); return Ishod.Dalje; }
            // UPDATE tmpJobs SET … WHERE …
            if ((m = Regex.Match(n, @"^UPDATE planiranje\.tmpJobs SET (.*?) WHERE (.*)$", RegexOptions.IgnoreCase)).Success)
            {
                var dodele = Dodele(m.Groups[1].Value);
                var pogodjeni = Poslovi.Values.Where(p => Uslov(p, m.Groups[2].Value)).ToList();
                foreach (var p in pogodjeni) foreach (var d in dodele) p[d.Key] = d.Value;
                Dnevnik.Add("UPDATE tmpJobs (" + pogodjeni.Count + "): " + string.Join(", ", dodele.Select(x => x.Key + "=" + Tekst(x.Value))) + " WHERE " + m.Groups[2].Value);
                return Ishod.Dalje;
            }
            // INSERT tmpJobs (kolone) VALUES (…)
            if ((m = Regex.Match(n, @"^INSERT planiranje\.tmpJobs \(([^)]*)\) VALUES \((.*)\)$", RegexOptions.IgnoreCase)).Success)
            {
                var kol = m.Groups[1].Value.Split(',').Select(x => x.Trim()).ToList();
                var vr = DeliZarezom(m.Groups[2].Value);
                if (kol.Count != vr.Count) { Neprepoznato.Add("INSERT tmpJobs: " + kol.Count + " kolona, " + vr.Count + " vrednosti"); return Ishod.Dalje; }
                var red = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase) { ["ID"] = sledeciPosao, ["Izvor"] = "Agent" };
                for (int i = 0; i < kol.Count; i++) red[kol[i]] = Literal(vr[i], out var ok) is var v && ok ? v : null;
                Poslovi[sledeciPosao] = red; poslednjiIdentitet = sledeciPosao++;
                return Ishod.Dalje;
            }
            if ((m = Regex.Match(n, @"^SET (@\w+) = SCOPE_IDENTITY\(\)$", RegexOptions.IgnoreCase)).Success) { promenljive[m.Groups[1].Value] = poslednjiIdentitet; return Ishod.Dalje; }
            if ((m = Regex.Match(n, @"^INSERT @Novi VALUES \((\d+), (@\w+)\)$", RegexOptions.IgnoreCase)).Success) { Novi[int.Parse(m.Groups[1].Value)] = promenljive[m.Groups[2].Value]; return Ishod.Dalje; }
            // tmpTeretnica
            if ((m = Regex.Match(n, @"^INSERT planiranje\.tmpTeretnica \([^)]*\) VALUES \((\d+|@\w+),", RegexOptions.IgnoreCase)).Success)
            {
                Teretnice[sledecaTeretnica] = (Broj(m.Groups[1].Value), 0); poslednjiIdentitet = sledecaTeretnica++;
                return Ishod.Dalje;
            }
            if ((m = Regex.Match(n, @"^UPDATE planiranje\.tmpTeretnica SET JobID = (\d+|@\w+)(?:,.*?)? WHERE (?:ID = (\d+)(?: AND JobID = (\d+))?|JobID = (\d+)|JobID IS NULL AND DokumentID IN .*)$", RegexOptions.IgnoreCase)).Success)
            {
                var job = Broj(m.Groups[1].Value);
                if (m.Groups[2].Success)
                {
                    var id = int.Parse(m.Groups[2].Value);
                    if (Teretnice.TryGetValue(id, out var t) && (!m.Groups[3].Success || t.job == int.Parse(m.Groups[3].Value))) Teretnice[id] = (job, t.stavki);
                }
                else if (m.Groups[4].Success)
                    foreach (var id in Teretnice.Where(x => x.Value.job == int.Parse(m.Groups[4].Value)).Select(x => x.Key).ToList()) Teretnice[id] = (job, Teretnice[id].stavki);
                // „JobID IS NULL AND DokumentID IN (…)“ – teretnica spiska iz mail-a novog posla: van modela (nema JobID u stanju pre)
                return Ishod.Dalje;
            }
            if ((m = Regex.Match(n, @"^UPDATE planiranje\.tmpTeretnicaStavke SET BrojTeretnice = (\d+|@\w+) WHERE BrojTeretnice = (\d+|@\w+)$", RegexOptions.IgnoreCase)).Success)
            {
                int a = Broj(m.Groups[1].Value).Value, b = Broj(m.Groups[2].Value).Value;
                var tb = Teretnice.TryGetValue(b, out var x) ? x : (null, 0); var ta = Teretnice.TryGetValue(a, out var y) ? y : (null, 0);
                Teretnice[a] = (ta.job, ta.stavki + tb.stavki); Teretnice[b] = (tb.job, 0);
                return Ishod.Dalje;
            }
            // v3.3.2: zamena stavki teretnice (brisanje iz tmp je samo DELETE)
            if ((m = Regex.Match(n, @"^DELETE FROM planiranje\.tmpTeretnicaStavke WHERE BrojTeretnice = (\d+|@\w+)$", RegexOptions.IgnoreCase)).Success)
            { var tb = Broj(m.Groups[1].Value).Value; var x0 = Teretnice.TryGetValue(tb, out var y0) ? y0 : (null, 0); Teretnice[tb] = (x0.job, 0); RbStavki[tb] = new List<int>(); return Ishod.Dalje; }
            if ((m = Regex.Match(n, @"^UPDATE planiranje\.tmpTeretnica SET StanicaOd = (\d+|NULL), StanicaDo = (\d+|NULL)(?:,.*?)? WHERE ID = (\d+|@\w+)$", RegexOptions.IgnoreCase)).Success)
                return Ishod.Dalje;
            if ((m = Regex.Match(n, @"^INSERT planiranje\.tmpTeretnicaStavke \([^)]*\) VALUES \((\d+), (\d+|@\w+),", RegexOptions.IgnoreCase)).Success)
            {
                var tb = Broj(m.Groups[2].Value).Value;
                DodajStavke(tb, 1);
                if (!RbStavki.TryGetValue(tb, out var rl)) RbStavki[tb] = rl = new List<int>();
                rl.Add(int.Parse(m.Groups[1].Value));
                return Ishod.Dalje;
            }
            if ((m = Regex.Match(n, @"^INSERT planiranje\.tmpTeretnicaStavke \([^)]*\) SELECT x\.rb, (\d+|@\w+),.* FROM \(VALUES (.*)\) x\(", RegexOptions.IgnoreCase)).Success)
            {
                var redova = Regex.Matches(m.Groups[2].Value, @"\(\s*\d+\s*,").Count;
                if (n.IndexOf("CROSS JOIN @Sablon", StringComparison.OrdinalIgnoreCase) >= 0 && sablonPrazan) { redova = 0; Dnevnik.Add("CROSS JOIN @Sablon je prazan – 0 stavki"); }
                DodajStavke(Broj(m.Groups[1].Value).Value, redova); return Ishod.Dalje;
            }
            // provera
            if (n.IndexOf("INSERT @Greske", StringComparison.OrdinalIgnoreCase) >= 0) { Provera(n); return Ishod.Dalje; }
            if (Regex.IsMatch(n, @"^DECLARE|^SET @|^COMMIT|^ROLLBACK|^BEGIN$|^END$", RegexOptions.IgnoreCase)) return Ishod.Dalje;
            Dnevnik.Add("nije modelovano: " + (n.Length > 120 ? n.Substring(0, 120) + "…" : n));
            return Ishod.Dalje;
        }

        private bool sablonPrazan;
        private Dictionary<int, string> vrsteSpajanja = new Dictionary<int, string>();

        private void DodajStavke(int t, int n) { var x = Teretnice.TryGetValue(t, out var y) ? y : (null, 0); Teretnice[t] = (x.job, x.stavki + n); }

        private int? Broj(string s) => s.StartsWith("@") ? promenljive.TryGetValue(s, out var v) ? v : (int?)null : int.Parse(s, CultureInfo.InvariantCulture);

        // ------------------------------------------------------------------------------------------- spajanje

        private void Spoji()
        {
            foreach (var (keep, drop, g) in Spajanja)
            {
                if (!Poslovi.TryGetValue(keep, out var k) || !Poslovi.TryGetValue(drop, out var d)) { Dnevnik.Add("spajanje " + keep + " + " + drop + ": posao ne postoji – preskočeno"); continue; }
                var rucno = RucnoZa(keep);
                if (SpajanjePoAgentu)
                {
                    var poruke = new List<string>();
                    var plan = Baza.UpisUBazu.PlanSpajanja(k, d, g, rucno, (c, v) => Tekst(v), poruke, new Dictionary<string, string>());
                    foreach (var x in plan) k[x.Key] = x.Value;
                    if (plan.ContainsKey("UputnaID") && rucno.Contains("UputnaID")) rucno.Remove("UputnaID");
                    if (plan.ContainsKey("OtpravnaID") && rucno.Contains("OtpravnaID")) rucno.Remove("OtpravnaID");
                    Dnevnik.Add("spajanje po agentu " + keep + " + " + drop + ": " + string.Join(", ", plan.Select(x => x.Key + "=" + Tekst(x.Value))) + (poruke.Count > 0 ? " | " + string.Join("; ", poruke) : ""));
                }
                else
                {
                    if (sqlSpajanje == null) { Neprepoznato.Add("spajanje bez petlje WHILE"); return; }
                    sqlSpajanje.Primeni(k, d, g, rucno);
                    Dnevnik.Add("spajanje po SQL-u " + keep + " + " + drop);
                }
                if (vrsteSpajanja.TryGetValue(drop, out var vrsta)) k["VrstaPosla"] = vrsta;
                foreach (var id in Teretnice.Where(x => x.Value.job == drop).Select(x => x.Key).ToList()) Teretnice[id] = (keep, Teretnice[id].stavki);
                Poslovi.Remove(drop);
            }
        }

        /// <summary>Pravilo spajanja kako ga piše SQL skripta (telo petlje WHILE): kolone k.X = d.X, ručna zaštita (CASE WHEN EXISTS … RucnoIzmenjeno = 1),
        /// ISNULL(k.X, d.X), „ili“ za KPTovarniList/ImaGreske, konstante.</summary>
        internal sealed class PlanSqlSpajanja
        {
            public readonly Dictionary<int, List<(string kolona, string vrsta)>> PoGrupi = new Dictionary<int, List<(string, string)>>();
            public readonly List<(string kolona, string vrsta)> Zajednicke = new List<(string, string)>();

            public static PlanSqlSpajanja Procitaj(string telo)
            {
                var p = new PlanSqlSpajanja();
                var t = Regex.Replace(telo, @"\s+", " ");
                var g1 = Regex.Match(t, @"IF @G = 1 UPDATE k SET (.*?) FROM planiranje\.tmpJobs k", RegexOptions.IgnoreCase);
                var g2 = Regex.Match(t, @"ELSE UPDATE k SET (.*?) FROM planiranje\.tmpJobs k", RegexOptions.IgnoreCase);
                var z = Regex.Matches(t, @"UPDATE k SET (.*?) FROM planiranje\.tmpJobs k", RegexOptions.IgnoreCase).Cast<Match>().Where(x => !(x.Index >= g1.Index && x.Index < g1.Index + g1.Length) && !(x.Index >= g2.Index && x.Index < g2.Index + g2.Length)).ToList();
                if (!g1.Success || !g2.Success || z.Count != 1) throw new InvalidOperationException("petlja spajanja: očekivane su tri naredbe UPDATE k SET (grupa 1, grupa 2, zajedničke)");
                p.PoGrupi[1] = Dodele(g1.Groups[1].Value); p.PoGrupi[2] = Dodele(g2.Groups[1].Value); p.Zajednicke.AddRange(Dodele(z[0].Groups[1].Value));
                return p;
            }

            private static List<(string, string)> Dodele(string s)
            {
                var l = new List<(string, string)>();
                foreach (var a in DeliZarezom(s))
                {
                    var m = Regex.Match(a, @"^k\.(\w+) = (.*)$");
                    if (!m.Success) continue;
                    var c = m.Groups[1].Value; var e = m.Groups[2].Value.Trim();
                    if (e == "d." + c) l.Add((c, "kopija"));
                    else if (Regex.IsMatch(e, @"^CASE WHEN EXISTS \(.*r\.Kolona = '" + c + @"' AND r\.RucnoIzmenjeno = 1\) THEN k\." + c + @" ELSE d\." + c + " END$")) l.Add((c, "kopija-osim-rucne"));
                    else if (e == "ISNULL(k." + c + ", d." + c + ")" || e == "ISNULL(NULLIF(k." + c + ", ''), d." + c + ")") l.Add((c, "ako-prazno"));
                    else if (Regex.IsMatch(e, @"^CASE WHEN k\." + c + @" = 1 OR d\." + c + @" = 1 THEN 1 ELSE (k\." + c + "|0) END$")) l.Add((c, "ili"));
                    else if (Regex.IsMatch(e, @"^'[^']*'$")) l.Add((c, "konst:" + e.Trim('\'')));
                    else l.Add((c, "ostalo"));
                }
                return l;
            }

            public void Primeni(Dictionary<string, object> k, Dictionary<string, object> d, int g, HashSet<string> rucno)
            {
                object V(Dictionary<string, object> r, string c) => r.TryGetValue(c, out var v) ? v : null;
                bool Prazno(object v) => v == null || (v is string s && s.Length == 0);
                var nove = new Dictionary<string, object>();
                foreach (var (c, vrsta) in PoGrupi[g].Concat(Zajednicke))
                {
                    if (vrsta == "kopija") nove[c] = V(d, c);
                    else if (vrsta == "kopija-osim-rucne") { if (!rucno.Contains(c)) nove[c] = V(d, c); }
                    else if (vrsta == "ako-prazno") { if (Prazno(V(k, c))) nove[c] = V(d, c); }
                    else if (vrsta == "ili") nove[c] = Equals(V(k, c), true) || Equals(V(d, c), true);
                    else if (vrsta.StartsWith("konst:")) nove[c] = vrsta.Substring(6);
                }
                foreach (var x in nove) k[x.Key] = x.Value;
            }
        }

        // ------------------------------------------------------------------------------------------- izrazi

        internal static List<string> DeliZarezom(string s)
        {
            var l = new List<string>(); var sb = new StringBuilder(); bool niska = false; int dub = 0;
            foreach (var c in s)
            {
                if (c == '\'') niska = !niska;
                if (!niska) { if (c == '(') dub++; else if (c == ')') dub--; }
                if (c == ',' && !niska && dub == 0) { l.Add(sb.ToString().Trim()); sb.Clear(); continue; }
                sb.Append(c);
            }
            if (sb.ToString().Trim().Length > 0) l.Add(sb.ToString().Trim());
            return l;
        }

        /// <summary>Dodele sa konstantom (broj, NULL, niska); izrazi (Napomena, Izmenio, Izmenjeno) se ne modeluju.</summary>
        private static Dictionary<string, object> Dodele(string s)
        {
            var r = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            foreach (var a in DeliZarezom(s))
            {
                var m = Regex.Match(a, @"^(\w+)\s*=\s*(.*)$");
                if (!m.Success) continue;
                var v = Literal(m.Groups[2].Value, out var ok);
                if (ok) r[m.Groups[1].Value] = v;
            }
            return r;
        }

        internal static object Literal(string e, out bool ok)
        {
            e = e.Trim(); ok = true;
            if (e.Equals("NULL", StringComparison.OrdinalIgnoreCase)) return null;
            if (Regex.IsMatch(e, @"^-?\d+$")) return int.Parse(e, CultureInfo.InvariantCulture);
            if (Regex.IsMatch(e, @"^-?\d+\.\d+$")) return decimal.Parse(e, CultureInfo.InvariantCulture);
            var m = Regex.Match(e, @"^N?'((?:[^']|'')*)'$");
            if (m.Success) return m.Groups[1].Value.Replace("''", "'");
            ok = false; return null;
        }

        /// <summary>Uslov WHERE: AND atomi (kolona = / &lt;&gt; konstanta, IS [NOT] NULL, ID IN (…), n.Uid = X, NOT EXISTS ručne kolone, (… OR …)).</summary>
        private bool Uslov(Dictionary<string, object> red, string uslov)
        {
            foreach (var atom0 in DeliPo(uslov, " AND "))
            {
                var atom = Regex.Replace(atom0.Trim(), @"\b[jk]\.", "");
                if (atom.StartsWith("(") && atom.EndsWith(")") && Zatvoreno(atom))
                {
                    var unutra = atom.Substring(1, atom.Length - 2);
                    if (!DeliPo(unutra, " OR ").Any(x => Uslov(red, x))) return false;
                    continue;
                }
                if (DeliPo(atom, " OR ") is var ili && ili.Count > 1) { if (!ili.Any(x => Uslov(red, x))) return false; continue; }
                if (!Atom(red, atom)) return false;
            }
            return true;
        }

        private static bool Zatvoreno(string s)
        {
            int dub = 0;
            for (int i = 0; i < s.Length; i++) { if (s[i] == '(') dub++; else if (s[i] == ')') { dub--; if (dub == 0 && i < s.Length - 1) return false; } }
            return true;
        }

        private static List<string> DeliPo(string s, string sep)
        {
            var l = new List<string>(); int dub = 0, od = 0; bool niska = false;
            for (int i = 0; i < s.Length; i++)
            {
                var c = s[i];
                if (c == '\'') niska = !niska;
                if (niska) continue;
                if (c == '(') dub++; else if (c == ')') dub--;
                else if (dub == 0 && string.Compare(s, i, sep, 0, sep.Length, StringComparison.OrdinalIgnoreCase) == 0) { l.Add(s.Substring(od, i - od)); od = i + sep.Length; i += sep.Length - 1; }
            }
            l.Add(s.Substring(od));
            return l.Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
        }

        private bool Atom(Dictionary<string, object> red, string a)
        {
            Match m;
            object V(string c) => red.TryGetValue(c, out var v) ? v : null;
            if ((m = Regex.Match(a, @"^n\.Uid = (\d+)$")).Success) return Novi.TryGetValue(int.Parse(m.Groups[1].Value), out var nid) && Equals(V("ID"), nid);
            if ((m = Regex.Match(a, @"^(\w+) IS (NOT )?NULL$", RegexOptions.IgnoreCase)).Success) return (V(m.Groups[1].Value) == null) != m.Groups[2].Success;
            if ((m = Regex.Match(a, @"^ID IN \(SELECT ID FROM @Poslovi\)$", RegexOptions.IgnoreCase)).Success) return posloviSkripte.Contains(Convert.ToInt32(V("ID")));
            if ((m = Regex.Match(a, @"^ID IN \(([\d,\s]+)\)$", RegexOptions.IgnoreCase)).Success) return m.Groups[1].Value.Split(',').Select(x => int.Parse(x.Trim())).Contains(Convert.ToInt32(V("ID")));
            if ((m = Regex.Match(a, @"^NOT EXISTS \(SELECT 1 FROM planiranje\.tmpJobsPolje WHERE JobID = (\d+) AND Kolona = '(\w+)' AND RucnoIzmenjeno = 1\)$", RegexOptions.IgnoreCase)).Success)
                return !(Rucno.TryGetValue(int.Parse(m.Groups[1].Value), out var h) && h.Contains(m.Groups[2].Value));
            if ((m = Regex.Match(a, @"^(\w+) (=|<>) (.+)$")).Success)
            {
                var lit = Literal(m.Groups[3].Value, out var ok);
                if (!ok) throw new NotSupportedException("uslov: " + a);
                var isto = Isto(V(m.Groups[1].Value), lit);
                if (m.Groups[2].Value == "=") return V(m.Groups[1].Value) != null && isto;
                return V(m.Groups[1].Value) != null && !isto;   // SQL: NULL <> x nije tačno
            }
            throw new NotSupportedException("uslov: " + a);
        }

        internal static bool Isto(object a, object b)
        {
            if (a == null || b == null) return a == null && b == null;
            if (a is bool ab) return b is int bi ? ab == (bi == 1) : Equals(a, b);
            if ((a is int || a is decimal) && (b is int || b is decimal)) return Math.Abs(Convert.ToDecimal(a) - Convert.ToDecimal(b)) < 0.0005m;
            return string.Equals(Convert.ToString(a, CultureInfo.InvariantCulture), Convert.ToString(b, CultureInfo.InvariantCulture), StringComparison.Ordinal);
        }

        internal static string Tekst(object v) => v == null ? "NULL" : Convert.ToString(v, CultureInfo.InvariantCulture);

        // ------------------------------------------------------------------------------------------- uslovi provere

        private void Provera(string n)
        {
            var poruka = Regex.Match(n, @"INSERT @Greske VALUES \(N?'((?:[^']|'')*)'\)", RegexOptions.IgnoreCase).Groups[1].Value;
            Uslovi.Add(poruka);
            try
            {
                Match m;
                bool pala;
                if ((m = Regex.Match(n, @"^IF (NOT )?EXISTS \(SELECT 1 FROM planiranje\.tmpJobs(?: j JOIN @Novi n ON n\.ID = j\.ID)? WHERE (.*)\) INSERT @Greske", RegexOptions.IgnoreCase)).Success)
                {
                    var postoji = Poslovi.Values.Any(p => Uslov(p, m.Groups[2].Value));
                    pala = m.Groups[1].Success ? !postoji : postoji;
                }
                else if ((m = Regex.Match(n, @"^IF \(SELECT COUNT\(\*\) FROM planiranje\.tmpTeretnicaStavke WHERE BrojTeretnice (?:= (\d+|@\w+)|IN \(([^)]*)\))\) <> (\d+)(?: OR \(SELECT JobID FROM planiranje\.tmpTeretnica WHERE ID = (\d+)\) <> (\d+))? INSERT @Greske", RegexOptions.IgnoreCase)).Success)
                {
                    var ids = m.Groups[1].Success ? new[] { Broj(m.Groups[1].Value) } : m.Groups[2].Value.Split(',').Select(x => Broj(x.Trim())).ToArray();
                    var broj = ids.Sum(id => id.HasValue && Teretnice.TryGetValue(id.Value, out var t) ? t.stavki : 0);
                    pala = broj != int.Parse(m.Groups[3].Value);
                    if (m.Groups[4].Success) pala |= !(Teretnice.TryGetValue(int.Parse(m.Groups[4].Value), out var t4) && t4.job == int.Parse(m.Groups[5].Value));
                }
                else if ((m = Regex.Match(n, @"^IF \(SELECT COUNT\(\*\) FROM planiranje\.tmpTeretnicaStavke s JOIN planiranje\.tmpTeretnica t ON t\.ID = s\.BrojTeretnice JOIN @Novi n ON n\.ID = t\.JobID WHERE n\.Uid = (\d+)\) <> (\d+) INSERT @Greske", RegexOptions.IgnoreCase)).Success)
                {
                    var job = Novi.TryGetValue(int.Parse(m.Groups[1].Value), out var nj) ? nj : -1;
                    pala = Teretnice.Values.Where(t => t.job == job).Sum(t => t.stavki) != int.Parse(m.Groups[2].Value);
                }
                // v3.3.2: RB stavki teretnica posla je 1…N (proverava se za teretnice čije stavke skripta upisuje)
                else if (Regex.IsMatch(n, @"^IF EXISTS \(SELECT 1 FROM planiranje\.tmpTeretnicaStavke s JOIN planiranje\.tmpTeretnica t ON t\.ID = s\.BrojTeretnice WHERE t\.JobID IN \(SELECT ID FROM @Poslovi\) GROUP BY s\.BrojTeretnice HAVING MIN\(s\.RB\) <> 1 OR MAX\(s\.RB\) <> COUNT\(\*\) OR COUNT\(DISTINCT s\.RB\) <> COUNT\(\*\)\) INSERT @Greske", RegexOptions.IgnoreCase))
                    pala = RbStavki.Any(x => x.Value.Count > 0 && (x.Value.Min() != 1 || x.Value.Max() != x.Value.Count || x.Value.Distinct().Count() != x.Value.Count));
                else { Neprepoznato.Add(poruka + " ← " + (n.Length > 160 ? n.Substring(0, 160) + "…" : n)); return; }
                if (pala) Greske.Add(poruka);
            }
            catch (NotSupportedException e) { Neprepoznato.Add(poruka + " ← " + e.Message); }
        }
    }
}
