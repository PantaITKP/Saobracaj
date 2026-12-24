using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.Linq;

namespace Saobracaj.Common
{
    /// <summary>
    /// v3.8.2 (APP1, korisnik 24.12. 17:28): „Novi posao“ na formi tmpJobs – posao se unosi od nule i čeka dokumentaciju. Vrednosti unete pri pravljenju važe kao
    /// vrednosti iz najave (pouzdanost 50, RucnoIzmenjeno = 0) – dokument istog voza ih dopunjuje i menja; polje koje korisnik kasnije izmeni dugmetom „Izmeni ručno“
    /// je zaštićeno kao i do sada. Upis samo u planiranje.tmpJobs, tmpJobsPolje i tmpJobsIstorija, u jednoj transakciji.
    /// </summary>
    public static class TmpJobsNovi
    {
        /// <summary>Oznaka u napomeni po kojoj agent i lista poslova prepoznaju ručno unet posao.</summary>
        public const string Oznaka = "ručno unet – čeka dokumentaciju";
        /// <summary>Isti tekst za LIKE bez slova sa kvačicama i crte (poređenje na bazi compat 80).</summary>
        public const string OznakaLike = "%ru_no unet _ _eka dokumentaciju%";
        public const int Pouzdanost = 50;

        /// <summary>Vrsta posla i stanja grupa po istom pravilu kao kod agenta (SmerNajave).</summary>
        public sealed class Odluka
        {
            public string Vrsta = "", Stanje1 = "", Stanje2 = "";
            public List<string> Greske = new List<string>();
        }

        private static int? Id(IDictionary<string, object> v, string k) => v.TryGetValue(k, out var x) && x != null && !(x is DBNull) ? Convert.ToInt32(x, CultureInfo.InvariantCulture) : (int?)null;

        /// <summary>
        /// Najmanje za čuvanje: Stanica2 i bar jedan pravac sa granicom (Stanica1 = dolazak, Stanica3 = odlazak); tranzit (bez Stanica2) – Stanica1 i Stanica3;
        /// domaći – Stanica2 i otpravna i uputna u Srbiji. <paramref name="drzava"/>: država stanice iz OP_Stanice („SRB“).
        /// </summary>
        public static Odluka Odluci(IDictionary<string, object> v, Func<int, string> drzava)
        {
            var o = new Odluka();
            int? s1 = Id(v, "Stanica1ID"), s2 = Id(v, "Stanica2ID"), s3 = Id(v, "Stanica3ID"), od = Id(v, "OtpravnaID"), uput = Id(v, "UputnaID");
            bool Srb(int? id) => id.HasValue && string.Equals((drzava(id.Value) ?? "").Trim(), "SRB", StringComparison.OrdinalIgnoreCase);
            if (!s2.HasValue)
            {
                if (s1.HasValue && s3.HasValue) { o.Vrsta = "TRANZIT"; o.Stanje1 = "NAJAVLJENO"; o.Stanje2 = "NIJE_POTREBNA"; }
                else o.Greske.Add("Izaberite stanicu utovara/istovara (2) i bar jednu granicu (stanica 1 ili 3); za tranzit stanice 1 i 3.");
            }
            else if (!s1.HasValue && !s3.HasValue && Srb(od) && Srb(uput)) { o.Vrsta = "DOMACI"; o.Stanje1 = "NAJAVLJENO"; o.Stanje2 = "NIJE_POTREBNA"; }
            else if (!s1.HasValue && !s3.HasValue) o.Greske.Add("Izaberite bar jednu granicu: stanicu preuzimanja (1) za dolazak ili stanicu predaje (3) za odlazak.");
            else { o.Vrsta = "NEPOTPUN"; o.Stanje1 = s1.HasValue ? "NAJAVLJENO" : "CEKA"; o.Stanje2 = s3.HasValue ? "NAJAVLJENO" : "CEKA"; }
            if (o.Vrsta == "TRANZIT" || o.Vrsta == "DOMACI")
            {
                var p2 = v.Where(x => x.Value != null && !(x.Value is DBNull) && x.Key != "PredajeOperateruID" && (x.Key.EndsWith("2", StringComparison.Ordinal) || x.Key.StartsWith("UtovarnoMesto2", StringComparison.Ordinal))).Select(x => x.Key).ToList();
                if (p2.Count > 0) o.Greske.Add((o.Vrsta == "TRANZIT" ? "Tranzit" : "Domaći prevoz") + " ima samo pravac 1 – ispraznite polja pravca 2 (" + string.Join(", ", p2) + ").");
            }
            return o;
        }

        private static DataTable Tabela(SqlConnection c, SqlTransaction tx, string sql, IEnumerable<object> arg)
        {
            using (var cmd = new SqlCommand(sql, c, tx))
            {
                Parametri(cmd, arg);
                var t = new DataTable();
                using (var da = new SqlDataAdapter(cmd)) da.Fill(t);
                return t;
            }
        }

        private static void Parametri(SqlCommand cmd, IEnumerable<object> arg)
        {
            var a = arg.ToArray();
            for (int i = 0; i + 1 < a.Length; i += 2) cmd.Parameters.AddWithValue((string)a[i], a[i + 1] ?? DBNull.Value);
        }

        /// <summary>Države stanica (ID → država) za <see cref="Odluci"/>.</summary>
        public static Dictionary<int, string> Drzave(SqlConnection c, params int?[] stanice)
        {
            var id = stanice.Where(x => x.HasValue).Select(x => x.Value).Distinct().ToList();
            if (id.Count == 0) return new Dictionary<int, string>();
            return Tabela(c, null, "SELECT ID, RTRIM(Drzava) AS D FROM planiranje.OP_Stanice WHERE ID IN (" + string.Join(",", id) + ")", new object[0]).Rows.Cast<DataRow>()
                .ToDictionary(r => Convert.ToInt32(r["ID"]), r => Convert.ToString(r["D"]));
        }

        /// <summary>
        /// Aktivni poslovi koji su možda isti: ista relacija i smer ±3 dana (ETA pravca, inače poslednji dokument ili vreme upisa) ili ista referenca. Kolone ID i Opis.
        /// </summary>
        public static DataTable Slicni(SqlConnection c, IDictionary<string, object> v, DateTime danas)
        {
            int? s1 = Id(v, "Stanica1ID"), s2 = Id(v, "Stanica2ID"), s3 = Id(v, "Stanica3ID");
            DateTime D(string k) => v.TryGetValue(k, out var x) && x is DateTime d ? d : danas;
            var rf = v.TryGetValue("Referenca", out var r0) ? (r0 as string ?? "").Trim() : "";
            string Datum(int g) => "ABS(DATEDIFF(day, COALESCE(j.ETA" + g + ", (SELECT MAX(d.Primljeno) FROM planiranje.tmpDokument d WHERE d.JobID = j.ID), j.Kreirano), @d" + g + ")) <= 3";
            return Tabela(c, null,
                "SELECT j.ID, CAST(j.ID AS nvarchar(12)) + N' · ' + ISNULL(RTRIM(a.Naziv), N'–') + N' → ' + ISNULL(RTRIM(b.Naziv) + N' → ', N'') + ISNULL(RTRIM(e.Naziv), N'–') + ISNULL(N' · ' + j.Referenca, N'') + N' · ' + CONVERT(nvarchar(10), j.Kreirano, 104) AS Opis " +
                "FROM planiranje.tmpJobs j LEFT JOIN planiranje.OP_Stanice a ON a.ID = j.Stanica1ID LEFT JOIN planiranje.OP_Stanice b ON b.ID = j.Stanica2ID LEFT JOIN planiranje.OP_Stanice e ON e.ID = j.Stanica3ID " +
                "WHERE j.Izvor = 'Agent' AND ISNULL(j.StanjeGrupe1, '') NOT IN ('PRIPOJEN', 'OTKAZANO') AND ISNULL(j.StanjeGrupe2, '') NOT IN ('PRIPOJEN', 'OTKAZANO') AND (" +
                "(@rf <> N'' AND j.Referenca = @rf) " +
                "OR (@s2 IS NULL AND j.Stanica2ID IS NULL AND j.Stanica1ID = @s1 AND j.Stanica3ID = @s3 AND " + Datum(1) + ") " +
                "OR (j.Stanica2ID = @s2 AND j.Stanica1ID = @s1 AND ISNULL(j.StanjeGrupe1, '') IN ('STIGLA', 'NAJAVLJENO') AND " + Datum(1) + ") " +
                "OR (j.Stanica2ID = @s2 AND j.Stanica3ID = @s3 AND ISNULL(j.StanjeGrupe2, '') IN ('STIGLA', 'NAJAVLJENO') AND " + Datum(2) + ")) ORDER BY j.ID DESC",
                new object[] { "@rf", rf, "@s1", s1, "@s2", s2, "@s3", s3, "@d1", D("ETA1"), "@d2", D("ETA2") });
        }

        /// <summary>Upis novog posla (jedna transakcija). Vraća ID. <paramref name="izvor"/>: „Agent“ sa forme; „Provera“ samo u testu.</summary>
        public static int Sacuvaj(SqlConnection c, IDictionary<string, object> vrednosti, Odluka o, string korisnik, DateTime sada, string izvor = "Agent")
        {
            if (o.Greske.Count > 0) throw new InvalidOperationException(string.Join("\n", o.Greske));
            var dozvoljene = new HashSet<string>(TmpJobsUpiti.RucneKolone(true, true, true, true), StringComparer.OrdinalIgnoreCase) { "Referenca" };
            var v = vrednosti.Where(x => x.Value != null && !(x.Value is DBNull)).ToDictionary(x => x.Key, x => x.Value, StringComparer.OrdinalIgnoreCase);
            foreach (var k in v.Keys) if (!dozvoljene.Contains(k)) throw new ArgumentException("Kolona " + k + " se ne unosi ručno.");
            var tekst = v.TryGetValue("Napomena", out var n0) ? Convert.ToString(n0).Trim() : "";
            v["Napomena"] = Oznaka + " (" + korisnik + ", " + sada.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture) + ")" + (tekst.Length > 0 ? "; " + tekst : "");
            var polja = v.Keys.Where(k => k != "Napomena").ToList();
            v["VrstaPosla"] = o.Vrsta; v["StanjeGrupe1"] = o.Stanje1; v["StanjeGrupe2"] = o.Stanje2; v["Izvor"] = izvor; v["Kreirao"] = korisnik;
            v["KljucPosiljke"] = "rucno:" + sada.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + "|" + Guid.NewGuid().ToString("N").Substring(0, 8);
            using (var tx = c.BeginTransaction())
            {
                int id;
                var kol = v.Keys.ToList();
                using (var cmd = new SqlCommand("INSERT planiranje.tmpJobs (" + string.Join(", ", kol) + ") VALUES (" + string.Join(", ", kol.Select((k, i) => "@p" + i)) + "); SELECT CAST(SCOPE_IDENTITY() AS int)", c, tx))
                {
                    Parametri(cmd, kol.SelectMany((k, i) => new[] { "@p" + i, v[k] }));
                    id = Convert.ToInt32(cmd.ExecuteScalar());
                }
                foreach (var k in polja)
                    using (var cmd = new SqlCommand("INSERT planiranje.tmpJobsPolje (JobID, TeretnicaID, Kolona, Vrednost, TekstIzDokumenta, Rubrika, Pouzdanost, RucnoIzmenjeno, Izvor) VALUES (@id, NULL, @k, @v, @t, N'ručni unos', " + Pouzdanost + ", 0, @iz)", c, tx))
                    {
                        Parametri(cmd, new object[] { "@id", id, "@k", k, "@v", TmpJobsForma.Normalizuj(v[k]), "@t", "ručni unos (nov posao): " + korisnik, "@iz", izvor });
                        cmd.ExecuteNonQuery();
                    }
                foreach (var g in new[] { new { k = "StanjeGrupe1", s = o.Stanje1 }, new { k = "StanjeGrupe2", s = o.Stanje2 } }.Where(x => x.s == "NAJAVLJENO"))
                    using (var cmd = new SqlCommand("INSERT planiranje.tmpJobsIstorija (JobID, Kolona, StaraVrednost, NovaVrednost, Razlog, Napomena, Izvor) VALUES (@id, @k, NULL, @n, 'NOVI_POSAO', @nap, @iz)", c, tx))
                    {
                        Parametri(cmd, new object[] { "@id", id, "@k", g.k, "@n", g.s, "@nap", Oznaka + " – uneo " + korisnik + " na formi tmpJobs", "@iz", izvor });
                        cmd.ExecuteNonQuery();
                    }
                tx.Commit();
                return id;
            }
        }
    }
}
