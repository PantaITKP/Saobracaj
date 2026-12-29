using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Saobracaj.Common
{
    /// <summary>
    /// v3.8.5 (A4, odluka korisnika 29.12. 08:06): jedini postupak za polje RID broj (tmpJobs.RIDBroj1/2 i najava) – svi različiti RID brojevi pravca,
    /// svaki jednom, redom pojavljivanja, u obliku Kemler/UN, razdvojeni „;“ bez razmaka: 80/1824;80/1789;85/2031;80/1791.
    /// Čita i stare zapise: zarez, „(+1)“, „UN 2031 Kemler 85“.
    /// </summary>
    public static class RidSpisak
    {
        public const char Znak = ';';

        private static readonly Regex Visak = new Regex(@"\s*\(\+\s*\d+\s*\)\s*", RegexOptions.Compiled);
        private static readonly Regex Par = new Regex(@"^(?<k>X?\d{2,3}X?)\s*/\s*(?:UN\s*)?(?<u>\d{4})$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex Un = new Regex(@"^(?:UN\s*)?(?<u>\d{4})$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex UnReci = new Regex(@"\bUN\s*(?<u>\d{4})\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex KemlerReci = new Regex(@"\bKemler\s*(?<k>X?\d{2,3}X?)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>Jedan zapis u obliku Kemler/UN; bez Kemlera „UN 1965“; tekst koji nije RID ostaje kakav jeste.</summary>
        public static string Oblik(string zapis)
        {
            var s = (zapis ?? "").Trim();
            var m = Par.Match(s);
            if (m.Success) return m.Groups["k"].Value.ToUpperInvariant() + "/" + m.Groups["u"].Value;
            m = Un.Match(s);
            if (m.Success) return "UN " + m.Groups["u"].Value;
            m = UnReci.Match(s);
            if (!m.Success) return s;
            var k = KemlerReci.Match(s);
            return k.Success ? k.Groups["k"].Value.ToUpperInvariant() + "/" + m.Groups["u"].Value : "UN " + m.Groups["u"].Value;
        }

        /// <summary>UN broj zapisa; prazno kada zapis nije RID.</summary>
        public static string UnBroj(string zapis)
        {
            var o = Oblik(zapis);
            var m = Par.Match(o);
            if (!m.Success) m = Un.Match(o);
            return m.Success ? m.Groups["u"].Value : "";
        }

        /// <summary>Kemler zapisa; prazno kada nije naveden.</summary>
        public static string Kemler(string zapis) { var m = Par.Match(Oblik(zapis)); return m.Success ? m.Groups["k"].Value : ""; }

        /// <summary>Različiti RID brojevi iz polja, redom.</summary>
        public static List<string> Razdvoji(string polje) => Razliciti(new[] { polje });

        /// <summary>Različiti RID brojevi iz više polja, redom; „UN 1965“ se ne ponavlja uz „23/1965“.</summary>
        public static List<string> Razliciti(IEnumerable<string> polja)
        {
            var l = new List<string>();
            foreach (var z in (polja ?? new string[0]).Where(x => !string.IsNullOrWhiteSpace(x))
                .SelectMany(x => Visak.Replace(x, " ").Split(new[] { ';', ',', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)).Select(Oblik).Where(x => x.Length > 0))
            {
                if (l.Contains(z, StringComparer.OrdinalIgnoreCase)) continue;
                var un = UnBroj(z);
                if (un.Length > 0)
                {
                    if (Kemler(z).Length == 0 && l.Any(x => UnBroj(x) == un)) continue;
                    var i = l.FindIndex(x => UnBroj(x) == un && Kemler(x).Length == 0);
                    if (i >= 0) { l[i] = z; continue; }
                }
                l.Add(z);
            }
            return l;
        }

        /// <summary>Vrednost polja: svi različiti RID brojevi razdvojeni „;“; null kada ih nema.</summary>
        public static string Spoji(params string[] polja) => Spoji((IEnumerable<string>)polja);

        public static string Spoji(IEnumerable<string> polja)
        {
            var l = Razliciti(polja);
            return l.Count == 0 ? null : string.Join(Znak.ToString(), l);
        }

        /// <summary>Celi brojevi koji staju u polje te dužine (nikad presečen broj); <paramref name="nisuStali"/> = ostali.</summary>
        public static string Stane(string polje, int duzina, out List<string> nisuStali)
        {
            var t = ""; nisuStali = new List<string>();
            foreach (var x in Razdvoji(polje))
                if (nisuStali.Count == 0 && t.Length + (t.Length > 0 ? 1 : 0) + x.Length <= duzina) t += (t.Length > 0 ? Znak.ToString() : "") + x;
                else nisuStali.Add(x);
            return t;
        }

        public static string Stane(string polje, int duzina) { List<string> n; return Stane(polje, duzina, out n); }

        /// <summary>Isti RID brojevi, bez obzira na znak razdvajanja, red i stari oblik zapisa. Prazno je jednako praznom.</summary>
        public static bool Isti(string a, string b)
        {
            // „1824 (+1)“ krije broj koji nije zapisan – nije isto što i „UN 1824“
            if (Visak.IsMatch(a ?? "") != Visak.IsMatch(b ?? "")) return false;
            var x = Razdvoji(a); var y = Razdvoji(b);
            return x.Count == y.Count && x.All(z => y.Contains(z, StringComparer.OrdinalIgnoreCase));
        }

        /// <summary>RID brojevi kojih u polju nema (za INTERNO razliku i dopunu).</summary>
        public static List<string> Nedostaju(string polje, string novi)
        {
            var ima = Razdvoji(polje);
            return Razdvoji(novi).Where(x => !ima.Contains(x, StringComparer.OrdinalIgnoreCase) && !(Kemler(x).Length == 0 && ima.Any(y => UnBroj(y) == UnBroj(x)))).ToList();
        }
    }
}
