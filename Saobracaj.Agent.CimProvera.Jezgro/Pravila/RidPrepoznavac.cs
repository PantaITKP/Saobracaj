using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Saobracaj.Agent.CimProvera.Pravila
{
    /// <summary>
    /// v3.3.6 (P, korisnik 5.12.: „2 ili 4 cifre + UN + 4 cifre“ – „11 UN 1111“ – ili „11/1111“): jedan prepoznavač RID-a (broj opasnosti / Kemler + UN broj)
    /// za r21, r23, spisak/CIT 23 po kolima, K501 i najavu. Oblici: „33 UN 1203“, „33UN1203“, „33 UN-1203“, „33 UN No. 1203“, „UN 1830“, „УН 1203“,
    /// „N° ONU 1203“, „UN-Nr. 1203“; bez reči UN („33/1203“, „33 / 1203“, „33-1203“, „X423/2257“) samo u RID kontekstu (r23 označen, reč RID/ADR/klasa/
    /// Kemler/opasn/PG u istom tekstu, kolona Kemler/UN). Nikad: datum/godina („11/2026“, „04/12/2026“), broj ponude („RC 10/2026“, „KP 7492/25“), r62, broj kola.
    /// </summary>
    internal static class RidPrepoznavac
    {
        internal sealed class Nalaz
        {
            public string Kemler = "";
            public string Un = "";
            /// <summary>UN broj je naveden uz reč UN (ili ćirilicu / ONU) – siguran nalaz.</summary>
            public bool SaRecjuUn;
            public string Tekst = "";
            public string KemlerUn => (Kemler.Length > 0 ? Kemler + "/" : "") + Un;
            public override string ToString() => Tekst;
        }

        private const string RecUn = @"(?:U\.?\s?N\.?|УН|ООН|ONU|OON)";
        private static readonly Regex SaUn = new Regex(
            @"(?<![\p{L}\d/.,])(?:(?<k>X?\d{2,3})\s*[,/\-]?\s*)?(?:N[°ºo]\.?\s*)?" + RecUn + @"(?![\p{L}])\s*(?:-?\s*(?:Nr|No|N°|Nº|br|broj|number|nummer|num)\.?)?\s*[-:]?\s*(?<u>\d{4})(?!\d)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex BezUn = new Regex(@"(?<![\p{L}\d/.,\-])(?<k>X?\d{2,3})\s*[/\-]\s*(?<u>\d{4})(?![\d/.\-])", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex Kontekst = new Regex(@"(?i)\b(RID|ADR|kemler|klasa|class|klasse|opasn\w*|gefahr\w*|danger\w*|hazard\w*|PG|VG|GE)\b|ООН|УН\b|опасн|" + PoslednjiTeret, RegexOptions.Compiled);
        /// <summary>v3.3.11 (#138): prazna neočišćena cisterna nosi RID poslednjeg tereta – „LEER, letzte Ladung …“, „VUOTO, ultimo carico …“, „prazno, posljednji teret …“.</summary>
        private const string PoslednjiTeret = @"\b(?:letzte[rsn]?\s+Ladung|letzte[sr]?\s+Ladegut|ungereinigt|last\s+(?:product|cargo|load(?:ing)?|contents?)|uncleaned|ultimo\s+carico|non\s+bonificat\w*|posl(?:j)?ednji\s+(?:teret|tovar)|neo[čc]i[šs][ćc]en\w*)\b";
        /// <summary>v3.3.11 (#138): „letzte Ladung 30 1202“ – Kemler i UN razdvojeni samo razmakom, odmah posle reči o poslednjem teretu.</summary>
        private static readonly Regex PosleTeretaRazmak = new Regex(PoslednjiTeret + @"\W{0,5}(?<k>X?\d{2,3})\s+(?<u>\d{4})(?![\d/.,\-])", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex IspredNijeRid = new Regex(@"(?i)(\b(KP|RC|ponud\w*|ponudb\w*|offer|angebot|br|no|nr|voz|vlak|train|zug|ID|ref\w*|CIM\d?|faktur\w*|invoice|račun)\s*[.:_]?\s*)$", RegexOptions.Compiled);

        /// <summary>Tekst ima RID kontekst (reč RID/ADR/klasa/Kemler/opasn/PG…).</summary>
        public static bool ImaKontekst(string tekst) => Kontekst.IsMatch(tekst ?? "");

        /// <summary>
        /// RID nalazi u tekstu. <paramref name="ridKontekst"/>: r23 označen ili kolona Kemler/UN – tada važi i oblik bez reči UN (inače samo ako tekst sam ima
        /// RID kontekst). <paramref name="sumnjivi"/>: oblici „xx/xxxx“ bez konteksta (za INTERNO „mogući RID – proveriti“).
        /// </summary>
        public static List<Nalaz> Prepoznaj(string tekst, bool ridKontekst, List<string> sumnjivi = null)
        {
            var rez = new List<Nalaz>();
            tekst = tekst ?? "";
            var zauzeto = new List<(int, int)>();
            foreach (Match m in SaUn.Matches(tekst))
            {
                var k = m.Groups["k"].Success ? m.Groups["k"].Value.ToUpperInvariant() : "";
                if (k.Length > 0 && !KemlerIspravan(k)) k = "";
                Dodaj(rez, new Nalaz { Kemler = k, Un = m.Groups["u"].Value, SaRecjuUn = true, Tekst = m.Value.Trim() });
                zauzeto.Add((m.Index, m.Index + m.Length));
            }
            var kontekst = ridKontekst || ImaKontekst(tekst);
            foreach (Match m in BezUn.Matches(tekst))
            {
                if (zauzeto.Any(z => m.Index < z.Item2 && m.Index + m.Length > z.Item1)) continue;
                var k = m.Groups["k"].Value.ToUpperInvariant(); var u = m.Groups["u"].Value;
                if (!KemlerIspravan(k) || NijeRid(tekst, m, k, u)) continue;
                if (!kontekst) { sumnjivi?.Add(m.Value.Trim()); continue; }
                Dodaj(rez, new Nalaz { Kemler = k, Un = u, Tekst = m.Value.Trim() });
            }
            foreach (Match m in PosleTeretaRazmak.Matches(tekst))
            {
                var k = m.Groups["k"].Value.ToUpperInvariant(); var u = m.Groups["u"].Value;
                if (!KemlerIspravan(k) || Regex.IsMatch(u, @"^(19|20)\d\d$")) continue;
                Dodaj(rez, new Nalaz { Kemler = k, Un = u, Tekst = m.Value.Trim() });
            }
            return rez;
        }

        private static void Dodaj(List<Nalaz> rez, Nalaz n)
        {
            var post = rez.FirstOrDefault(x => x.Un == n.Un);
            if (post == null) { rez.Add(n); return; }
            if (post.Kemler.Length == 0 && n.Kemler.Length > 0) post.Kemler = n.Kemler;
            post.SaRecjuUn |= n.SaRecjuUn;
        }

        /// <summary>Broj opasnosti: 2–3 cifre, opciono „X“ ispred (X423) – ukupno 2–4 znaka; „00“ i „0x“ nisu brojevi opasnosti.</summary>
        internal static bool KemlerIspravan(string k) => Regex.IsMatch(k ?? "", @"^X?\d{2,3}$", RegexOptions.IgnoreCase) && !Regex.IsMatch(k, @"^X?0");

        private static bool NijeRid(string tekst, Match m, string k, string u)
        {
            // godina / datum: „11/2026“, „10/2026“, „12/26“ (u je 4 cifre: 19xx/20xx uz broj ≤ 31 je datum/godina)
            if (Regex.IsMatch(u, @"^(19|20)\d\d$") && int.TryParse(k.TrimStart('X', 'x'), out var kn) && kn <= 31) return true;
            // broj ponude, voza, dokumenta ispred („RC 10/2026“, „KP 7492/25“, „br. 33/1203“)
            var ispred = tekst.Substring(Math.Max(0, m.Index - 14), Math.Min(14, m.Index));
            if (IspredNijeRid.IsMatch(ispred)) return true;
            return false;
        }
    }
}
