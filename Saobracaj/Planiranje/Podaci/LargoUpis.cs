using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using Saobracaj.Agenti_jobs;

namespace Saobracaj.Planiranje.Podaci
{
    // Zajednički delovi upisa u Largo (docs/FAKTURA_IZ_PORUDZBINE.md, 2.2 i 5.1). Isto kao u PonudeLargoRepo, PonudaUNarudzbinuRepo
    // i LargoDokumentiRepo, koji za sada zadržavaju svoje kopije (prelaze na ovu klasu u posebnom koraku, uz ponovljenu probu).
    internal static class LargoUpis
    {
        internal const string PrefiksSkraceno = "SKRAĆENO ";

        internal static bool Identitet(SqlConnection c, SqlTransaction tx, string tabela, string kolona)
        {
            object v = Db.Table(c, tx, "SELECT COLUMNPROPERTY(OBJECT_ID(@t), @k, 'IsIdentity')", "@t", tabela, "@k", kolona).Rows[0][0];
            return v != DBNull.Value && Convert.ToInt32(v) == 1;
        }

        internal static HashSet<string> Kolone(SqlConnection c, SqlTransaction tx, string tabela)
        {
            return new HashSet<string>(Db.Table(c, tx, "SELECT name FROM sys.columns WHERE object_id = OBJECT_ID(@t)", "@t", tabela).Rows.Cast<DataRow>()
                .Select(r => Convert.ToString(r["name"])), StringComparer.OrdinalIgnoreCase);
        }

        internal static bool Postoji(SqlConnection c, SqlTransaction tx, string objekat)
        {
            return !Db.Table(c, tx, "SELECT OBJECT_ID(@o) AS O", "@o", objekat).Rows[0].IsNull(0);
        }

        // Najveći broj u koloni iz zadatih tabela (dbo), sa zaključavanjem do kraja transakcije; tabela koja ne postoji se preskače.
        // Tabele, kolona i uslov su konstante iz koda.
        internal static long Najveci(SqlConnection c, SqlTransaction tx, string kolona, string uslov, params string[] tabele)
        {
            var delovi = new List<string>();
            foreach (string t in tabele)
                if (Postoji(c, tx, "dbo." + t) && Kolone(c, tx, "dbo." + t).Contains(kolona))
                    delovi.Add("SELECT MAX([" + kolona + "]) AS M FROM dbo.[" + t + "] WITH (UPDLOCK, HOLDLOCK)" + (string.IsNullOrEmpty(uslov) ? "" : " WHERE " + uslov));
            if (delovi.Count == 0) return 0;
            object v = Db.Table(c, tx, "SELECT MAX(M) FROM (" + string.Join(" UNION ALL ", delovi) + ") x").Rows[0][0];
            return v == DBNull.Value ? 0 : Convert.ToInt64(v);
        }

        // INSERT jednog reda: kolone iz sys.columns (bez identity, computed i timestamp); vrednost je „preko“, ili iz šablona za kolone
        // sa spiska i za obavezne kolone bez podrazumevane vrednosti. Predug tekst se skraćuje i prijavljuje („SKRAĆENO …“), a kolone
        // iz „preko“ koje ne postoje u tabeli prijavljuju se u „nedostaju“. saKljucem: vraća SCOPE_IDENTITY().
        internal static int Ubaci(SqlConnection c, SqlTransaction tx, string tabela, DataRow sablon, string[] kopiraj, Dictionary<string, object> preko, List<string> nedostaju, bool saKljucem)
        {
            DataTable kol = Db.Table(c, tx,
                "SELECT name, system_type_id AS Tip, is_nullable AS MozeNull, CASE WHEN default_object_id <> 0 THEN 1 ELSE 0 END AS ImaDefault, " +
                "CASE WHEN system_type_id IN (35, 99) OR max_length = -1 THEN -1 WHEN system_type_id IN (231, 239) THEN max_length / 2 " +
                "WHEN system_type_id IN (167, 175) THEN max_length ELSE 0 END AS Duzina " +
                "FROM sys.columns WHERE object_id = OBJECT_ID(@t) AND is_identity = 0 AND is_computed = 0 AND system_type_id <> 189 ORDER BY column_id", "@t", tabela);
            var imena = new List<string>(); var vrednosti = new List<string>(); var args = new List<object>();
            var poznate = new HashSet<string>(kol.Rows.Cast<DataRow>().Select(r => Convert.ToString(r["name"])), StringComparer.OrdinalIgnoreCase);
            foreach (string k in preko.Keys) if (!poznate.Contains(k)) nedostaju.Add(tabela + "." + k);
            int n = 0;
            foreach (DataRow k in kol.Rows)
            {
                string ime = Convert.ToString(k["name"]);
                object v;
                if (!preko.TryGetValue(ime, out v))
                {
                    bool obavezna = !Convert.ToBoolean(k["MozeNull"]) && Convert.ToInt32(k["ImaDefault"]) == 0;
                    if (!kopiraj.Contains(ime, StringComparer.OrdinalIgnoreCase) && !obavezna) continue;
                    v = sablon != null && sablon.Table.Columns.Contains(ime) ? sablon[ime] : DBNull.Value;
                }
                int duzina = Convert.ToInt32(k["Duzina"]);
                var s = v as string;
                if (s != null && duzina > 0 && s.Length > duzina)
                {
                    v = s.Substring(0, duzina);
                    nedostaju.Add(PrefiksSkraceno + tabela + "." + ime + " na " + duzina + " znakova (bilo " + s.Length + ")");
                }
                string par = "@v" + n++;
                int tip = Convert.ToInt32(k["Tip"]);
                imena.Add("[" + ime + "]");
                vrednosti.Add(tip == 35 ? "CAST(" + par + " AS varchar(max))" : tip == 99 ? "CAST(" + par + " AS nvarchar(max))" : par);
                args.Add(par); args.Add(v ?? DBNull.Value);
            }
            string sql = "INSERT " + tabela + " (" + string.Join(", ", imena) + ") VALUES (" + string.Join(", ", vrednosti) + ")";
            if (!saKljucem)
            {
                using (var cmd = Db.Command(c, tx, sql, args.ToArray())) cmd.ExecuteNonQuery();
                return 0;
            }
            using (var cmd = Db.Command(c, tx, sql + "; SELECT CAST(SCOPE_IDENTITY() AS int)", args.ToArray()))
                return Convert.ToInt32(cmd.ExecuteScalar());
        }

        // Skraćeni tekstovi i nepostojeće kolone iz Ubaci, za izveštaj.
        internal static void Prijavi(List<string> nedostaju, List<string> redovi)
        {
            List<string> skraceno = nedostaju.Where(x => x.StartsWith(PrefiksSkraceno)).Select(x => x.Substring(PrefiksSkraceno.Length)).Distinct().ToList();
            List<string> preskoceno = nedostaju.Where(x => !x.StartsWith(PrefiksSkraceno)).Distinct().ToList();
            if (skraceno.Count > 0) redovi.Add("Tekst duži od kolone je skraćen: " + string.Join("; ", skraceno) + ".");
            if (preskoceno.Count > 0) redovi.Add("Kolone koje upis očekuje, a ne postoje u tabeli (preskočene): " + string.Join(", ", preskoceno) + ".");
        }

        // Tekst bez praznina na kraju (char kolone Larga), da skraćivanje na dužinu kolone ne prijavljuje same razmake.
        internal static object Vrednost(object v)
        {
            var s = v as string;
            return s != null ? s.TrimEnd() : v;
        }

        internal static string Skrati(string s, int n)
        {
            return s == null ? null : s.Length <= n ? s : s.Substring(0, n);
        }

        internal static decimal Broj(DataRow r, string kolona)
        {
            return r.Table.Columns.Contains(kolona) && !r.IsNull(kolona) ? Convert.ToDecimal(r[kolona]) : 0m;
        }

        internal static int Ceo(DataRow r, string kolona)
        {
            return r.Table.Columns.Contains(kolona) && !r.IsNull(kolona) ? Convert.ToInt32(r[kolona]) : 0;
        }

        internal static string Tekst(DataRow r, string kolona)
        {
            return r.Table.Columns.Contains(kolona) && !r.IsNull(kolona) ? Convert.ToString(r[kolona]).Trim() : "";
        }

        internal static bool UpisOmogucen(string kljuc)
        {
            using (var c = Db.Open())
            {
                if (!Postoji(c, null, "planiranje.OP_Parametri")) return false;
                DataTable t = Db.Table(c, null, "SELECT TOP 1 Vrednost FROM planiranje.OP_Parametri WHERE Kljuc = @k AND VaziOd <= SYSDATETIME() ORDER BY VaziOd DESC", "@k", kljuc);
                return t.Rows.Count > 0 && !t.Rows[0].IsNull(0) && Convert.ToDecimal(t.Rows[0][0]) == 1m;
            }
        }
    }
}
