using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;
using System.Text.RegularExpressions;

namespace Saobracaj.Agent.CimProvera.NT
{
    /// <summary>Predlog veze pošiljke NT sa poslom (planiranje.tmpJobs) – samo predlog u tmpNTPosiljka.JobID; tmpJobs se ne menja.</summary>
    internal sealed class NtVeza
    {
        public int? JobID;
        public string Kandidati;
        public string Osnov;
        /// <summary>ID najave i oznaka voza vode na različite poslove – važi ID najave, red je žut.</summary>
        public string Upozorenje;
    }

    /// <summary>
    /// NT1 E.2: ID najave → NajavaID1 / NajavaID2 (ID 1846 = 261846, prefiks godine maila), pa oznaka voza (HER-SAD 92 = Referenca „HER-SAD92“),
    /// pa jedinica na spisku voza (tmpTeretnicaStavke.BrojKola). Tačno jedan aktivan posao, inače prazno + kandidati. Bez pogađanja po datumu.
    /// Aktivan posao: Izvor Agent, nije pripojen ni otkazan.
    /// </summary>
    internal static class NtVezaPosla
    {
        private const string Aktivan = "j.Izvor = 'Agent' AND j.PripojenPoslu IS NULL AND ISNULL(j.StanjeGrupe1, '') NOT IN ('PRIPOJEN','OTKAZANO')";

        /// <summary>ID najave iz maila (1846) → NajavaID posla (261846): prefiks dve cifre godine maila.</summary>
        public static int? NajavaId(int? id, DateTime? primljeno)
        {
            if (!id.HasValue || id.Value <= 0) return null;
            if (id.Value >= 10000) return id.Value;   // već pun ID
            var god = (primljeno ?? DateTime.Now).Year % 100;
            return god * 10000 + id.Value;
        }

        /// <summary>„HER-SAD 92“, „HERSAD92“, „her sad 92“ → „HERSAD92“.</summary>
        public static string NormVoz(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            var n = Regex.Replace(s.ToUpperInvariant(), @"[^A-Z0-9]", "");
            return Regex.IsMatch(n, @"^[A-Z]{3,}\d{1,4}$") ? n : null;
        }

        public static string NormJedinica(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            var n = Regex.Replace(s.ToUpperInvariant(), @"[^A-Z0-9]", "");
            return n.Length >= 6 ? n : null;
        }

        /// <summary>Odluka iz kandidata po koracima (čista funkcija – testira se bez baze).</summary>
        public static NtVeza Odluci(IList<int> poId, IList<int> poVozu, IList<int> poJedinici)
        {
            poId = (poId ?? new int[0]).Distinct().ToList(); poVozu = (poVozu ?? new int[0]).Distinct().ToList(); poJedinici = (poJedinici ?? new int[0]).Distinct().ToList();
            var v = new NtVeza();
            if (poId.Count == 1)
            {
                v.JobID = poId[0]; v.Osnov = "ID najave";
                var drugi = poVozu.Where(x => x != poId[0]).ToList();
                if (poVozu.Count > 0 && drugi.Count > 0 && !poVozu.Contains(poId[0]))
                    v.Upozorenje = "ID najave vodi na posao " + poId[0] + ", a oznaka voza na " + string.Join(", ", drugi) + " – važi ID najave";
                return v;
            }
            if (poId.Count > 1) { v.Kandidati = Spisak(poId); v.Osnov = "više poslova sa istim ID najave"; return v; }
            if (poVozu.Count == 1) { v.JobID = poVozu[0]; v.Osnov = "oznaka voza"; return v; }
            if (poVozu.Count > 1)
            {
                // jedinica na spisku presuđuje samo među poslovima istog voza
                var zajedno = poVozu.Intersect(poJedinici).ToList();
                if (zajedno.Count == 1) { v.JobID = zajedno[0]; v.Osnov = "oznaka voza i jedinica na spisku"; return v; }
                v.Kandidati = Spisak(poVozu); v.Osnov = "više poslova sa istom oznakom voza"; return v;
            }
            if (poJedinici.Count == 1) { v.JobID = poJedinici[0]; v.Osnov = "jedinica na spisku voza"; return v; }
            if (poJedinici.Count > 1) { v.Kandidati = Spisak(poJedinici); v.Osnov = "jedinica na spiskovima više poslova"; return v; }
            return v;
        }

        private static string Spisak(IEnumerable<int> ids)
        {
            var s = string.Join(", ", ids.OrderBy(x => x));
            return s.Length > 200 ? s.Substring(0, 197) + "..." : s;
        }

        /// <summary>Kandidati iz baze (samo čitanje tmpJobs / tmpTeretnica*).</summary>
        public static NtVeza Nadji(SqlConnection k, SqlTransaction t, int? idNajave, DateTime? primljeno, string oznakaVoza, string jedinica)
        {
            var poId = new List<int>(); var poVozu = new List<int>(); var poJed = new List<int>();
            var nid = NajavaId(idNajave, primljeno);
            if (nid.HasValue)
                poId = Lista(k, t, "SELECT j.ID FROM planiranje.tmpJobs j WHERE (j.NajavaID1 = @n OR j.NajavaID2 = @n) AND " + Aktivan, "@n", nid.Value);
            var voz = NormVoz(oznakaVoza);
            if (voz != null)
                poVozu = Lista(k, t, "SELECT j.ID FROM planiranje.tmpJobs j WHERE (REPLACE(REPLACE(UPPER(ISNULL(j.Referenca, N'')), N'-', N''), N' ', N'') = @v OR j.KljucPosiljke LIKE N'%-' + LOWER(@v)) AND " + Aktivan, "@v", voz);
            var jed = NormJedinica(jedinica);
            if (jed != null)
                poJed = Lista(k, t, @"SELECT DISTINCT j.ID FROM planiranje.tmpTeretnicaStavke s
                        JOIN planiranje.tmpTeretnica tt ON tt.ID = s.BrojTeretnice
                        JOIN planiranje.tmpJobs j ON j.ID = tt.JobID
                        WHERE REPLACE(REPLACE(UPPER(ISNULL(s.BrojKola, N'')), N'-', N''), N' ', N'') = @j AND ISNULL(tt.Zamenjena, 0) = 0
                          AND tt.Izvor = 'Agent' AND " + Aktivan, "@j", jed);
            return Odluci(poId, poVozu, poJed);
        }

        private static List<int> Lista(SqlConnection k, SqlTransaction t, string sql, string p, object v)
        {
            var r = new List<int>();
            using (var c = new SqlCommand(sql, k, t))
            {
                c.Parameters.AddWithValue(p, v);
                using (var rd = c.ExecuteReader()) while (rd.Read()) r.Add(rd.GetInt32(0));
            }
            return r;
        }
    }
}
