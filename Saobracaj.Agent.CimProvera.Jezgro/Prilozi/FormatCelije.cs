using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ExcelDataReader;

namespace Saobracaj.Agent.CimProvera.Prilozi
{
    /// <summary>
    /// v3.3.6 (L8, UID 2171 „CIT_23.xls“ razvrstan kao OSTALO): broj kola upisan kao kraj broja (73910), a početak „37 80 932 “ je doslovni deo
    /// formata ćelije („\3\7\ \80\ \9\3\2\ ####\-#“) – tekst ćelije je onakav kakav se vidi u Excel-u. Primenjuju se samo formati sa doslovnim
    /// ciframa; mase, valute, datumi i hiljade ostaju neformatirani (kao do sada).
    /// </summary>
    internal static class FormatCelije
    {
        /// <summary>Tekst ćelije čitača: broj sa formatom sa doslovnim ciframa kako ga Excel prikazuje, inače vrednost (InvariantCulture).</summary>
        public static string Tekst(IExcelDataReader reader, int kolona, object v)
        {
            if (v is double d)
            {
                string f = null;
                try { f = reader.GetNumberFormatString(kolona); } catch { }
                var s = SaFormatom(d, f);
                if (s != null) return s.Trim();
            }
            return Convert.ToString(v, CultureInfo.InvariantCulture)?.Trim() ?? "";
        }

        /// <summary>
        /// Format broja sa DOSLOVNIM ciframa (73910 → „37 80 932 7391-0“); null kada format nema doslovnih cifara ili ima decimale, procenat,
        /// eksponent, tekst ili datum. Mesta cifara (0 # ?) se pune sa desna; višak cifara ide u prvo mesto (kao u Excel-u).
        /// </summary>
        internal static string SaFormatom(double v, string format)
        {
            if (string.IsNullOrEmpty(format) || v < 0 || v != Math.Floor(v) || v > 1e15) return null;
            var tok = new List<(bool mesto, char z)>();
            var cifraDoslovno = false;
            for (var i = 0; i < format.Length; i++)
            {
                var c = format[i];
                if (c == ';') break;   // samo prvi odeljak (pozitivni brojevi)
                if (c == '\\' && i + 1 < format.Length) { var z = format[++i]; tok.Add((false, z)); if (char.IsDigit(z)) cifraDoslovno = true; continue; }
                if (c == '"') { var j = format.IndexOf('"', i + 1); if (j < 0) j = format.Length; foreach (var z in format.Substring(i + 1, j - i - 1)) { tok.Add((false, z)); if (char.IsDigit(z)) cifraDoslovno = true; } i = j; continue; }
                if (c == '[') { var j = format.IndexOf(']', i + 1); if (j < 0) return null; i = j; continue; }
                if (c == '_' || c == '*') { i++; continue; }
                if (c == '0' || c == '#' || c == '?') { tok.Add((true, c)); continue; }
                if (c == '.' || c == '%' || c == '@' || char.IsLetter(c)) return null;
                if (c == ',') continue;
                tok.Add((false, c));
            }
            if (!cifraDoslovno || !tok.Any(t => t.mesto)) return null;
            var cifre = ((long)v).ToString(CultureInfo.InvariantCulture);
            var k = cifre.Length;
            var izlaz = new char[tok.Count][];
            var prvoMesto = tok.FindIndex(t => t.mesto);
            for (var i = tok.Count - 1; i >= 0; i--)
            {
                var t = tok[i];
                if (!t.mesto) { izlaz[i] = new[] { t.z }; continue; }
                if (k > 0) izlaz[i] = i == prvoMesto ? cifre.Substring(0, k).ToCharArray() : new[] { cifre[--k] };
                else izlaz[i] = t.z == '0' ? new[] { '0' } : t.z == '?' ? new[] { ' ' } : new char[0];
                if (i == prvoMesto) k = 0;
            }
            return new string(izlaz.SelectMany(x => x).ToArray());
        }
    }
}
