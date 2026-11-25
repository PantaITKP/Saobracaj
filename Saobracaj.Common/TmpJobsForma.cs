using System;
using System.Globalization;
using System.IO;

namespace Saobracaj.Common
{
    /// <summary>
    /// v3.2.3 (PROMPT_v3.2.3 C): pravila forme frmTmpJobs / frmTmpTeretnica bez WinForms-a (da mogu da se testiraju):
    /// prazno ostaje prazno (NULL se nikad ne prikazuje kao 0, „ne“ ili današnji datum), poređenje vrednosti za ručni unos i provera
    /// dokumenta pre otvaranja.
    /// </summary>
    public static class TmpJobsForma
    {
        /// <summary>Tekst za prikaz: NULL → prazno (nikad 0 ni „–“ kao podatak).</summary>
        public static string Prikaz(object v)
        {
            if (v == null || v is DBNull) return "";
            if (v is decimal d) return d.ToString("0.###", CultureInfo.CurrentCulture);
            if (v is double x) return x.ToString("0.###", CultureInfo.CurrentCulture);
            if (v is DateTime t) return t.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);
            if (v is bool b) return b ? "da" : "ne";
            return Convert.ToString(v, CultureInfo.CurrentCulture).Trim();
        }

        /// <summary>Da/ne za bit kolonu: NULL (nije pročitano) → prazno, ne „ne“.</summary>
        public static string DaNe(object v) => v == null || v is DBNull ? "" : Convert.ToBoolean(v, CultureInfo.InvariantCulture) ? "da" : "ne";

        /// <summary>Kanonski oblik za poređenje (NULL i prazan tekst su isto; broj bez suvišnih nula; datum na minut; bit 0/1).</summary>
        public static string Normalizuj(object v)
        {
            if (v == null || v is DBNull) return null;
            switch (v)
            {
                case decimal d: return d.ToString("0.######", CultureInfo.InvariantCulture);
                case double x: return ((decimal)x).ToString("0.######", CultureInfo.InvariantCulture);
                case float f: return ((decimal)f).ToString("0.######", CultureInfo.InvariantCulture);
                case int i: return i.ToString(CultureInfo.InvariantCulture);
                case long l: return l.ToString(CultureInfo.InvariantCulture);
                case short s: return s.ToString(CultureInfo.InvariantCulture);
                case byte by: return by.ToString(CultureInfo.InvariantCulture);
                case bool b: return b ? "1" : "0";
                case DateTime t: return t.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            }
            var tekst = Convert.ToString(v, CultureInfo.InvariantCulture).Trim();
            return tekst.Length == 0 ? null : tekst;
        }

        /// <summary>Ručni unos: polje je promenjeno samo kada se kanonski oblik razlikuje (prazno = prazno; 5 = 5,000).</summary>
        public static bool Promenjeno(object staro, object novo) => !string.Equals(Normalizuj(staro), Normalizuj(novo), StringComparison.Ordinal);

        /// <summary>Broj iz polja forme: prazno → NULL (uspeh); „1.234,5“ / „1234,5“ / „1234.5“ → 1234,5; inače neuspeh (polje se ne čuva).</summary>
        public static bool ProbajBroj(string tekst, CultureInfo kultura, out decimal? vrednost)
        {
            vrednost = null;
            var t = (tekst ?? "").Trim().Replace(" ", "");
            if (t.Length == 0) return true;
            if (decimal.TryParse(t, NumberStyles.Number, kultura ?? CultureInfo.CurrentCulture, out var d) || decimal.TryParse(t, NumberStyles.Number, CultureInfo.InvariantCulture, out d))
            {
                vrednost = d;
                return true;
            }
            return false;
        }

        /// <summary>
        /// Provera pre otvaranja dokumenta: null = može da se otvori; inače jasna poruka (nema putanje – prilog nije u folderu posla; fajl nije
        /// dostupan – mreža ili prava). <paramref name="postoji"/> je za testove (podrazumevano File.Exists).
        /// </summary>
        public static string ProveriDokument(string putanja, Func<string, bool> postoji = null)
        {
            if (string.IsNullOrWhiteSpace(putanja))
                return "Dokument nema sačuvan fajl u folderu posla (prilog je primljen pre verzije 3.2.3 ili folder nije bio dostupan) – original je u arhivi pošte.";
            bool ima;
            try { ima = (postoji ?? File.Exists)(putanja); }
            catch (Exception ex) { return "Fajl „" + putanja + "“ nije dostupan: " + ex.Message; }
            return ima ? null : "Fajl „" + putanja + "“ nije dostupan (mreža ili prava pristupa) – proverite vezu sa \\\\192.168.1.6\\ai i prava čitanja.";
        }
    }
}
