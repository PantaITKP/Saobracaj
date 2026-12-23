using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Saobracaj.Agent.CimProvera.Citanje;

namespace Saobracaj.Agent.CimProvera.NT
{
    /// <summary>NT1: polja po položaju na strani – natpis sa brojem u uglastoj zagradi ([18 04]) i vrednost ispod ili desno od njega.</summary>
    internal static class NtPolja
    {
        /// <summary>Normalizovan tekst reči za traženje koda: OCR zagrade (,{,| → [ i ),} → ].</summary>
        private static string Kod(string t) => (t ?? "").Replace('(', '[').Replace('{', '[').Replace(')', ']').Replace('}', ']').Replace('|', ']');

        /// <summary>Položaj koda „[18 04]“ na strani: linija, prva reč natpisa (početak segmenta), kraj segmenta (početak sledećeg natpisa) i reč posle koda.</summary>
        public sealed class Natpis
        {
            public Linija Linija;
            public int IndeksPocetka, IndeksKraja;   // reči natpisa u liniji (Kraj = poslednja reč koda)
            public double XOd, XDo;                  // segment vrednosti
            public Rec Pocetak => Linija.Reci[IndeksPocetka];
            public Rec Kraj => Linija.Reci[IndeksKraja];
            /// <summary>Tekst linije posle koda (vrednost u istoj liniji: „AUSFUHRZOLLSTELLE [17 02] DE002903“).</summary>
            public string Desno => string.Join(" ", Linija.Reci.Skip(IndeksKraja + 1).Select(r => r.T));
        }

        public static Natpis NadjiKod(NtStrana s, string kod, int od = 0)
        {
            var cilj = "[" + kod.Replace(" ", "") + "]";
            foreach (var l in s.Linije)
            {
                var r = l.Reci;
                for (int i = 0; i < r.Count; i++)
                {
                    int kraj = -1;
                    var a = Kod(r[i].T);
                    if (a.Replace(" ", "") == cilj || a.EndsWith(cilj)) kraj = i;
                    else if (i + 1 < r.Count && (a + Kod(r[i + 1].T)).Replace(" ", "").EndsWith(cilj) && a.StartsWith("[")) kraj = i + 1;
                    else if (i + 2 < r.Count && (a + Kod(r[i + 1].T) + Kod(r[i + 2].T)).Replace(" ", "").EndsWith(cilj) && a.StartsWith("[")) kraj = i + 2;
                    if (kraj < 0) continue;
                    // početak natpisa: reči levo do prethodnog koda („…]“) ili širokog razmaka
                    int poc = i;
                    var visina = Math.Max(r[i].Visina, 0.006);
                    while (poc > 0 && !Kod(r[poc - 1].T).EndsWith("]") && r[poc].X0 - r[poc - 1].X1 < visina * 1.4) poc--;
                    var n = new Natpis { Linija = l, IndeksPocetka = poc, IndeksKraja = kraj, XOd = r[poc].X0 - 0.012 };
                    // kraj segmenta: početak sledećeg natpisa (prva reč posle koda), inače desna ivica
                    n.XDo = kraj + 1 < r.Count ? r[kraj + 1].X0 - 0.003 : 1.0;
                    return n;
                }
            }
            return null;
        }

        /// <summary>Reči ispod natpisa u njegovom segmentu (prvih <paramref name="maxLinija"/> linija), prva linija koja zadovoljava uslov.</summary>
        public static string Ispod(NtStrana s, Natpis n, Func<string, bool> uslov = null, int maxLinija = 4, double sire = 0)
        {
            if (n == null) return null;
            var poRedu = s.Linije.Where(l => l.Y > n.Linija.Y + 0.002).OrderBy(l => l.Y).Take(maxLinija);
            foreach (var l in poRedu)
            {
                var reci = l.Reci.Where(r => r.Cx >= n.XOd - sire && r.Cx < n.XDo + sire).ToList();
                if (reci.Count == 0) continue;
                var t = string.Join(" ", reci.Select(r => r.T)).Trim();
                if (uslov == null || uslov(t)) return t;
            }
            return null;
        }

        /// <summary>Broj ispod natpisa (prvi broj u segmentu).</summary>
        public static string BrojIspod(NtStrana s, Natpis n, int maxLinija = 4, string obrazac = @"^\d[\d.,]*$")
        {
            if (n == null) return null;
            foreach (var l in s.Linije.Where(l => l.Y > n.Linija.Y + 0.002).OrderBy(l => l.Y).Take(maxLinija))
                foreach (var r in l.Reci.Where(r => r.Cx >= n.XOd && r.Cx < n.XDo))
                    if (Regex.IsMatch(r.T, obrazac)) return r.T;
            return null;
        }

        /// <summary>Prva linija čiji ključ (bez razmaka, mala slova) sadrži zadati tekst.</summary>
        public static Linija LinijaSa(NtStrana s, string kljuc, int odIndeksa = 0)
        {
            var k = NtTekst.Kljuc(kljuc);
            return s.Linije.Skip(odIndeksa).FirstOrDefault(l => NtTekst.Kljuc(l.Tekst).Contains(k));
        }

        /// <summary>Linije posle date linije (po Y).</summary>
        public static IEnumerable<Linija> Posle(NtStrana s, Linija l) => s.Linije.Where(x => x.Y > l.Y + 0.002).OrderBy(x => x.Y);

        /// <summary>Regex nad tekstom strane bez razmaka (za PDF-ove sa „slepljenim“ rečima).</summary>
        public static string Regex1(string tekst, string obrazac, RegexOptions o = RegexOptions.IgnoreCase)
        {
            var m = Regex.Match(tekst ?? "", obrazac, o);
            return m.Success ? m.Groups[1].Value.Trim() : null;
        }
    }
}
