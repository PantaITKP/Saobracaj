using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;

namespace Saobracaj.Common
{
    /// <summary>
    /// v3.6.0 (B3 / T1): „Prebaci u najavu“ – svaki tekst koji ide u dbo (procedure InsertNajava, sp_InsertNajavaLOG, InsertTeretnica, InsertTeretnicaStavka)
    /// skraćuje se na dužinu kolone u dbo, da dugačka napomena ili komentar ne prekine prenos (8152). Dužine se samo ČITAJU (INFORMATION_SCHEMA.COLUMNS,
    /// keš po tabeli); dbo se ne menja. Parametar @X procedure odgovara koloni X iste tabele; parametar bez kolone se skraćuje samo na svoju veličinu (Size).
    /// </summary>
    public static class DuzineDbo
    {
        private static readonly Dictionary<string, Dictionary<string, int>> kes = new Dictionary<string, Dictionary<string, int>>(StringComparer.OrdinalIgnoreCase);
        private static readonly object zakljucavanje = new object();

        /// <summary>Za testove: zadate dužine tabele (bez baze); null briše keš.</summary>
        public static void Postavi(string tabela, IDictionary<string, int> duzine)
        {
            lock (zakljucavanje)
            {
                if (duzine == null) { kes.Remove(tabela); return; }
                kes[tabela] = new Dictionary<string, int>(duzine, StringComparer.OrdinalIgnoreCase);
            }
        }

        private static Dictionary<string, int> Duzine(SqlConnection c, SqlTransaction tx, string tabela)
        {
            lock (zakljucavanje) if (kes.TryGetValue(tabela, out var d)) return d;
            var nove = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (c != null)
            {
                try
                {
                    using (var cmd = new SqlCommand("SELECT COLUMN_NAME, CHARACTER_MAXIMUM_LENGTH FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = 'dbo' AND TABLE_NAME = @t AND CHARACTER_MAXIMUM_LENGTH IS NOT NULL", c, tx))
                    {
                        cmd.Parameters.AddWithValue("@t", tabela);
                        using (var r = cmd.ExecuteReader())
                            while (r.Read()) nove[r.GetString(0)] = Convert.ToInt32(r.GetValue(1), CultureInfo.InvariantCulture);
                    }
                }
                catch (SqlException) { return nove; }   // bez prava čitanja šeme: samo veličina parametra
            }
            lock (zakljucavanje) kes[tabela] = nove;
            return nove;
        }

        /// <summary>Dužina kolone dbo.tabela (-1 = max), ili null kada kolona nije poznata.</summary>
        public static int? Duzina(SqlConnection c, SqlTransaction tx, string tabela, string kolona) =>
            Duzine(c, tx, tabela).TryGetValue(kolona ?? "", out var d) ? d : (int?)null;

        /// <summary>Skraćuje tekstualne parametre komande (procedure) na dužinu kolone dbo.tabela i na veličinu parametra; vraća opis skraćenih („Komentar 812 → 500“).</summary>
        public static List<string> Prilagodi(SqlCommand cmd, string tabela)
        {
            var opis = new List<string>();
            if (cmd == null) return opis;
            var d = Duzine(cmd.Connection, cmd.Transaction, tabela);
            foreach (SqlParameter p in cmd.Parameters)
            {
                if (!(p.Value is string s) || s.Length == 0) continue;
                if (p.SqlDbType != SqlDbType.NVarChar && p.SqlDbType != SqlDbType.VarChar && p.SqlDbType != SqlDbType.NChar && p.SqlDbType != SqlDbType.Char) continue;
                int max = int.MaxValue;
                if (p.Size > 0) max = p.Size;
                if (d.TryGetValue(p.ParameterName.TrimStart('@'), out var dk) && dk > 0) max = Math.Min(max, dk);
                if (s.Length <= max) continue;
                p.Value = s.Substring(0, max);
                opis.Add(p.ParameterName.TrimStart('@') + " " + s.Length.ToString(CultureInfo.InvariantCulture) + " → " + max.ToString(CultureInfo.InvariantCulture));
            }
            return opis;
        }
    }
}
