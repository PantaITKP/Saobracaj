using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Saobracaj.Agent.CimProvera.Baza
{
    /// <summary>
    /// v3.6.0 (B / T1, korisnik 17.12. u 19:15, povod R-L571): dužina teksta nikad ne sme da poništi upis maila.
    /// Jedno mesto za sve upise teksta u šemu planiranje: stvarna dužina kolone se čita iz INFORMATION_SCHEMA.COLUMNS (keš po koloni,
    /// osvežava se jednom po mailu – radi i pre i posle OP_935), parametar koji je duži od kolone se skraćuje sa „…“ i beleži,
    /// a upis maila dobija INTERNO „tekst skraćen: kolona, dužina“.
    /// Mapiranje parametar → kolona: INSERT planiranje.X (kolone) VALUES (@p, …), UPDATE planiranje.X SET Kol = @p | ISNULL(Kol, @p) | ISNULL(@p, Kol).
    /// Složeni izrazi (LEFT(@n + Napomena, …)) koriste <see cref="Max"/> umesto fiksne dužine.
    /// </summary>
    internal sealed class DuzineKolona
    {
        /// <summary>-1 = nvarchar(max); ključ „tabela.kolona“ (tabela bez šeme, npr. tmpJobs.Napomena), bez razlike velikih slova.</summary>
        private readonly Dictionary<string, int> duzine = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Dužine po OP_910 – rezerva dok čitanje šeme nije uspelo (nalog bez prava na INFORMATION_SCHEMA i sl.).</summary>
        internal static readonly Dictionary<string, int> PoOp910 = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["tmpJobs.Napomena"] = 2000, ["tmpTeretnica.Napomena"] = 512, ["tmpJobsIstorija.Napomena"] = 400,
            ["tmpJobsIstorija.StaraVrednost"] = 2000, ["tmpJobsIstorija.NovaVrednost"] = 2000,
            ["tmpJobsPolje.TekstIzDokumenta"] = 1000, ["tmpJobsPolje.Kandidati"] = 1000, ["tmpJobsPolje.Vrednost"] = 400,
            ["tmpTeretnicaStavke.OpisNepravilnosti"] = 1024, ["tmpTeretnicaStavke.Primedba"] = 100,
        };

        /// <summary>Skraćeni tekstovi tekućeg maila: „tabela.kolona“ → (najduži tekst, dužina kolone).</summary>
        internal readonly Dictionary<string, (int duzina, int max)> Skraceno = new Dictionary<string, (int, int)>(StringComparer.OrdinalIgnoreCase);

        internal bool Ucitano => duzine.Count > 0;

        /// <summary>Čita dužine tekstualnih kolona šeme planiranje (sve tabele, i probne tmpProba*). Greška → ostaju dužine po OP_910.</summary>
        internal void Ucitaj(SqlConnection c, SqlTransaction tx)
        {
            try
            {
                using (var cmd = new SqlCommand(@"SELECT TABLE_NAME, COLUMN_NAME, CHARACTER_MAXIMUM_LENGTH FROM INFORMATION_SCHEMA.COLUMNS
WHERE TABLE_SCHEMA = 'planiranje' AND DATA_TYPE IN ('nvarchar', 'varchar', 'nchar', 'char') AND CHARACTER_MAXIMUM_LENGTH IS NOT NULL", c, tx) { CommandTimeout = 60 })
                using (var r = cmd.ExecuteReader())
                {
                    var nove = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    while (r.Read()) nove[r.GetString(0) + "." + r.GetString(1)] = Convert.ToInt32(r.GetValue(2), CultureInfo.InvariantCulture);
                    if (nove.Count > 0) { duzine.Clear(); foreach (var kv in nove) duzine[kv.Key] = kv.Value; }
                }
            }
            catch (SqlException) { /* ostaju poslednje poznate dužine ili OP_910 */ }
        }

        /// <summary>Za testove: zadate dužine (bez baze).</summary>
        internal void Postavi(string tabelaKolona, int duzina) => duzine[tabelaKolona] = duzina;

        /// <summary>Dužina kolone (-1 = max); nepoznata kolona → null.</summary>
        internal int? Duzina(string tabela, string kolona)
        {
            var k = Tabela(tabela) + "." + kolona;
            if (duzine.TryGetValue(k, out var d)) return d;
            // probne tabele (tmpProbaJobs …) imaju iste dužine kao prave
            var osnovna = Regex.Replace(Tabela(tabela), @"^tmpProba", "tmp", RegexOptions.IgnoreCase) + "." + kolona;
            if (duzine.TryGetValue(osnovna, out d)) return d;
            if (PoOp910.TryGetValue(osnovna, out d)) return d;
            return null;
        }

        /// <summary>Broj znakova za LEFT(…, n) u SQL izrazu: stvarna dužina kolone, za nvarchar(max) 1073741823.</summary>
        internal int Max(string tabela, string kolona)
        {
            var d = Duzina(tabela, kolona);
            return d == null ? 400 : d.Value < 0 ? 1073741823 : d.Value;
        }

        private static string Tabela(string t)
        {
            t = (t ?? "").Trim().Trim('[', ']');
            var i = t.LastIndexOf('.');
            return (i >= 0 ? t.Substring(i + 1) : t).Trim('[', ']');
        }

        /// <summary>Tekst skraćen na dužinu kolone („…“ na kraju) uz zapis za INTERNO; null/prazno i kraći tekst ostaju isti.</summary>
        internal string Skrati(string tabela, string kolona, string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            var d = Duzina(tabela, kolona);
            if (d == null || d.Value < 0 || s.Length <= d.Value) return s;
            var k = Tabela(tabela) + "." + kolona;
            if (!Skraceno.TryGetValue(k, out var bilo) || bilo.duzina < s.Length) Skraceno[k] = (s.Length, d.Value);
            return d.Value <= 1 ? s.Substring(0, d.Value) : s.Substring(0, d.Value - 1) + "…";
        }

        private static readonly Regex Insert = new Regex(@"INSERT\s+(?:INTO\s+)?(?<t>[\w\.\[\]]+)\s*\((?<k>[^()]*)\)\s*(?:OUTPUT\s+[^;]*?)?VALUES\s*\(", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex Update = new Regex(@"UPDATE\s+(?<t>[\w\.\[\]]+)\s+SET\s+", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex Dodela = new Regex(@"(?<![\w@\.])(?<k>\w+)\s*=\s*(?:(?<p>@\w+)|(?:ISNULL|COALESCE)\(\s*(?:(?<p>@\w+)\s*,\s*[\w\.\[\]]+|[\w\.\[\]]+\s*,\s*(?<p>@\w+))\s*\))\s*(?=,|\bWHERE\b|\bFROM\b|\bOUTPUT\b|;|\)|$|\r|\n)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>Parametar → (tabela, kolona) za jednostavne INSERT/UPDATE naredbe teksta komande.</summary>
        internal static List<(string param, string tabela, string kolona)> Mapiraj(string sql)
        {
            var l = new List<(string, string, string)>();
            if (string.IsNullOrEmpty(sql)) return l;
            foreach (Match m in Insert.Matches(sql))
            {
                var kol = m.Groups["k"].Value.Split(',').Select(x => x.Trim().Trim('[', ']')).ToList();
                var vr = DeliVrednosti(sql, m.Index + m.Length);
                for (int i = 0; i < Math.Min(kol.Count, vr.Count); i++)
                    if (Regex.IsMatch(vr[i], @"^@\w+$")) l.Add((vr[i], m.Groups["t"].Value, kol[i]));
            }
            foreach (Match m in Update.Matches(sql))
            {
                var od = m.Index + m.Length;
                var w = Regex.Match(sql.Substring(od), @"\bWHERE\b|\bFROM\b|\bOUTPUT\b|;|\b(?:IF|ELSE|INSERT|UPDATE|DELETE|SELECT)\b", RegexOptions.IgnoreCase);
                var set = w.Success ? sql.Substring(od, w.Index) : sql.Substring(od);
                foreach (Match d in Dodela.Matches(set + "\n"))
                    l.Add((d.Groups["p"].Value, m.Groups["t"].Value, d.Groups["k"].Value));
            }
            return l;
        }

        /// <summary>Vrednosti iz VALUES ( … ) na najvišem nivou zagrada, od pozicije posle „(“.</summary>
        private static List<string> DeliVrednosti(string sql, int od)
        {
            var l = new List<string>(); int dubina = 0; var sb = new System.Text.StringBuilder(); bool navod = false;
            for (int i = od; i < sql.Length; i++)
            {
                var ch = sql[i];
                if (ch == '\'') navod = !navod;
                if (!navod)
                {
                    if (ch == '(') dubina++;
                    else if (ch == ')') { if (dubina == 0) { l.Add(sb.ToString().Trim()); return l; } dubina--; }
                    else if (ch == ',' && dubina == 0) { l.Add(sb.ToString().Trim()); sb.Clear(); continue; }
                }
                sb.Append(ch);
            }
            return l;
        }

        /// <summary>Skraćuje tekstualne parametre komande na dužinu kolone u koju se upisuju (jedno mesto za sve upise teksta).</summary>
        internal void Prilagodi(SqlCommand cmd)
        {
            if (cmd == null || cmd.Parameters.Count == 0) return;
            var sql = cmd.CommandText ?? "";
            if (sql.IndexOf("INSERT", StringComparison.OrdinalIgnoreCase) < 0 && sql.IndexOf("UPDATE", StringComparison.OrdinalIgnoreCase) < 0) return;
            foreach (var (param, tabela, kolona) in Mapiraj(sql))
            {
                if (!cmd.Parameters.Contains(param)) continue;
                var p = cmd.Parameters[param];
                if (!(p.Value is string s)) continue;
                var d = Duzina(tabela, kolona);
                if (d == null || d.Value < 0 || s.Length <= d.Value) continue;
                p.Value = Skrati(tabela, kolona, s);
            }
        }

        /// <summary>Poruke INTERNO za skraćene tekstove tekućeg maila (jedna po koloni) i brisanje zapisa.</summary>
        internal List<string> PorukeIPrazni()
        {
            var l = Skraceno.OrderBy(x => x.Key, StringComparer.Ordinal)
                .Select(kv => "tekst skraćen: " + kv.Key + ", dužina " + kv.Value.duzina.ToString(CultureInfo.InvariantCulture) + " → " + kv.Value.max.ToString(CultureInfo.InvariantCulture)
                              + " znakova (kolona u bazi; upis maila nije prekinut – v3.6.0 T1, OP_935 povećava kolonu)").ToList();
            Skraceno.Clear();
            return l;
        }
    }
}
