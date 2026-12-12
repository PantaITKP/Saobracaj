using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Saobracaj.Agent.CimProvera.Pravila;

namespace Saobracaj.Agent.CimProvera.Baza
{
    /// <summary>
    /// v3.3.11 (T1/T2, pravila #155 i #156, odluka korisnika 12.12. u 12:28; SIMULACIJA_pragova_12.12.md): provera reči za upis partnera i stanice
    /// ispod sigurnog praga (partner 0,80–0,85, stanica 0,80–0,88).
    /// Razlikovne reči = reči naziva bez pravne forme (doo, Kft, GmbH…) i bez opštih reči (Cargo, Rail, Logistics, Serbia, Beograd…), bez brojeva i
    /// reči od jednog slova. Prolazi kada (A) su sve razlikovne reči kandidata u tekstu (jedna slovna greška u reči od ≥ 6 slova: CINROTURK = CINKOTURK)
    /// i tekst nema dužu razlikovnu reč viška, ili (B) je tekst kratak (1–2 razlikovne reči od ≥ 4 slova) i sve one su u nazivu kandidata.
    /// </summary>
    public static class PraviloReci
    {
        public static List<string> RazlikovneReci(string tekst)
        {
            var t = Slicnost.Osnovno(tekst);
            if (t.Length == 0) return new List<string>();
            return t.Split(' ').Where(w => w.Length >= 2 && Regex.IsMatch(w, @"^\p{L}+$")
                                           && !PragoviSigurnosti.PravneForme.Contains(w) && !PragoviSigurnosti.OpsteReci.Contains(w))
                .Distinct().ToList();
        }

        /// <summary>Ista reč: jednake, ili obe od ≥ <see cref="PragoviSigurnosti.SlovnaGreskaOdSlova"/> slova sa jednom slovnom greškom (Levenshtein ≤ 1).</summary>
        public static bool IstaRec(string a, string b)
        {
            if (string.Equals(a, b, StringComparison.Ordinal)) return true;
            if (a == null || b == null || a.Length < PragoviSigurnosti.SlovnaGreskaOdSlova || b.Length < PragoviSigurnosti.SlovnaGreskaOdSlova) return false;
            return Math.Abs(a.Length - b.Length) <= 1 && Levenshtein(a, b) <= 1;
        }

        /// <summary>Broj poklopljenih reči (0 = ne prolazi) i opis (A/B) – <paramref name="tekst"/> i <paramref name="naziv"/> su sirovi nazivi.</summary>
        public static (int reci, string zasto) Proveri(string tekst, string naziv)
        {
            var rt = RazlikovneReci(tekst); var rk = RazlikovneReci(naziv);
            if (rt.Count == 0 || rk.Count == 0) return (0, "nema razlikovnih reči");
            bool UTekstu(string w) => rt.Any(x => IstaRec(x, w));
            bool UNazivu(string w) => rk.Any(x => IstaRec(x, w));
            if (rk.All(UTekstu))
            {
                // reč viška: duža razlikovna reč teksta koje nema u nazivu („Evro Trans Plus“ ≠ „EVRO“); kratke reči su OCR šum / skraćenice
                var visak = rt.Where(w => !UNazivu(w) && w.Length >= 6).ToList();
                if (visak.Count == 0) return (rk.Count, "sve reči kandidata u tekstu");
                return (0, "reč viška u tekstu: " + string.Join(", ", visak));
            }
            if (rt.Count <= 2 && rt.All(w => w.Length >= 4) && rt.All(UNazivu)) return (rt.Count, "kratak tekst u nazivu kandidata");
            return (0, "reči se ne poklapaju");
        }

        private static readonly HashSet<string> Sveti = new HashSet<string>(StringComparer.Ordinal) { "SAN", "SANTO", "SANTA", "SANT", "SVETI", "SVETA", "SVETO", "SANKT", "SAINT" };
        private static readonly HashSet<string> SvetiSkraceno = new HashSet<string>(StringComparer.Ordinal) { "S", "ST", "SV", "STA", "STO" };

        private static List<string> ReciStanice(string tekst, bool saSkracenicama) =>
            // inicijali sa tačkama su jedna reč („G.M.I.“ = GMI, #111: Venezia GMI 1386 ≠ Venezia Marghera 564)
            Slicnost.Osnovno(Regex.Replace(Regex.Replace(tekst ?? "", @"\([^)]*\)", " "), @"(?<!\p{L})\p{L}\.(?:\p{L}\.)+\p{L}?(?!\p{L})", m => m.Value.Replace(".", ""))).Split(' ')
                .Where(w => (w.Length >= 3 || (saSkracenicama && SvetiSkraceno.Contains(w))) && Regex.IsMatch(w, @"^\p{L}+$") && !PragoviSigurnosti.OpsteReci.Contains(w))
                .Distinct().ToList();

        /// <summary>
        /// T2 (#156): stanica od 0,80 – sve reči naziva stanice (≥ 3 slova) su u tekstu (S./St./Sv. = San/Santo/Sveti, jedna slovna greška u reči ≥ 6 slova) i
        /// tekst nema reč viška od ≥ 4 slova („GORNJI MILANOVAC“ ≠ Milatovac), ili je tekst kratak (1–2 reči od ≥ 4 slova) i sve su u nazivu stanice.
        /// Država se proverava kod pozivaoca. Vraća broj poklopljenih reči (0 = ne prolazi).
        /// </summary>
        public static (int reci, string zasto) ProveriStanicu(string tekst, string nazivStanice)
        {
            var rt = ReciStanice(tekst, true); var rs = ReciStanice(nazivStanice, false);
            if (rs.Count == 0 || rt.Count(w => !SvetiSkraceno.Contains(w)) == 0) return (0, "nema reči naziva");
            bool UTekstu(string w) => rt.Any(x => IstaRec(x, w)) || (Sveti.Contains(w) && rt.Any(x => SvetiSkraceno.Contains(x) || Sveti.Contains(x)));
            bool UNazivu(string w) => rs.Any(x => IstaRec(x, w)) || (SvetiSkraceno.Contains(w) && rs.Any(x => Sveti.Contains(x)));
            if (rs.All(UTekstu))
            {
                var visak = rt.Where(w => w.Length >= 4 && !UNazivu(w)).ToList();
                if (visak.Count == 0) return (rs.Count, "sve reči naziva stanice u tekstu");
                return (0, "reč viška u tekstu: " + string.Join(", ", visak));
            }
            var rt2 = rt.Where(w => !SvetiSkraceno.Contains(w)).ToList();
            if (rt2.Count <= 2 && rt2.All(w => w.Length >= 4) && rt2.All(UNazivu)) return (rt2.Count, "kratak tekst u nazivu stanice");
            return (0, "reči se ne poklapaju");
        }

        /// <summary>„c/o“, „obo“, „on behalf of“… u nazivu – posrednik; partner se ne upisuje (pravilo 4).</summary>
        public static bool Posrednik(string tekst)
        {
            var sirov = " " + Regex.Replace((tekst ?? "").ToUpperInvariant(), @"\s+", " ") + " ";
            var n = " " + Slicnost.Osnovno(tekst) + " ";
            return PragoviSigurnosti.PosredniciOznake.Any(o => o.Contains("/") ? sirov.Contains(" " + o) || sirov.Contains(o + " ") || sirov.Contains(o + ":") : n.Contains(" " + o + " "));
        }

        /// <summary>Isto preduzeće upisano dva puta (BorsodChem 1670/1743, Zijin 2322/3049): iste razlikovne reči naziva i ista država (ili jedna prazna).</summary>
        public static bool Duplikat(string nazivA, string drzavaA, string nazivB, string drzavaB)
        {
            var a = RazlikovneReci(nazivA); var b = RazlikovneReci(nazivB);
            if (a.Count == 0 || a.Count != b.Count || !a.All(w => b.Contains(w))) return false;
            return string.IsNullOrEmpty(drzavaA) || string.IsNullOrEmpty(drzavaB) || string.Equals(drzavaA, drzavaB, StringComparison.OrdinalIgnoreCase);
        }

        internal static int Levenshtein(string a, string b)
        {
            var d = new int[a.Length + 1, b.Length + 1];
            for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
            for (int j = 0; j <= b.Length; j++) d[0, j] = j;
            for (int i = 1; i <= a.Length; i++)
                for (int j = 1; j <= b.Length; j++)
                    d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            return d[a.Length, b.Length];
        }
    }
}
