using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Saobracaj.Agenti_jobs
{
    // Jedno mesto za pravilo o godini najave: ID je dve cifre godine + redni broj od četiri cifre.
    internal static class BrojNajave
    {
        // Do četiri cifre: najava tekuće godine, pa prethodne („001“ = „0001“). Šest cifara važi tačno kako piše.
        internal static int[] Kandidati(string broj, DateTime danas)
        {
            int n;
            if (string.IsNullOrEmpty(broj) || !int.TryParse(broj, NumberStyles.None, CultureInfo.InvariantCulture, out n) || n <= 0) return new int[0];
            if (broj.Length == 6) return new[] { n };
            if (broj.Length > 4) return new int[0];
            int godina = danas.Year % 100;
            return new[] { godina * 10000 + n, (godina + 99) % 100 * 10000 + n };
        }

        internal static int? Nadji(string broj, DateTime danas, Func<int, bool> postoji)
        {
            foreach (int id in Kandidati(broj, danas)) if (postoji(id)) return id;
            return null;
        }
    }

    // Brojevi najava napisani zajedno: „ID 1552/1589“.
    internal sealed class GrupaNajava
    {
        internal int Od, Do;                    // od „ID“ do kraja poslednjeg broja
        internal int Mesto;                     // gde se dodaje težina
        internal List<string> Brojevi = new List<string>();     // kako piše u tekstu
    }

    internal sealed class PlanSaTezinama
    {
        internal string Tekst;
        internal List<string> NijeNadjena = new List<string>(), BezTezine = new List<string>();

        internal string Poruka()
        {
            var l = new List<string>();
            if (NijeNadjena.Count > 0) l.Add("Najava nije nađena: " + string.Join(", ", NijeNadjena) + ".");
            if (BezTezine.Count > 0) l.Add("Nije uneta težina: " + string.Join(", ", BezTezine) + ".");
            return string.Join(Environment.NewLine, l);
        }
    }

    // Težine najava u tekstu plana. Ispred „t“ program piše neprelomivi razmak: po njemu prepoznaje svoj dodatak,
    // pa masa koju je planer napisao sam (sa običnim razmakom) ostaje.
    internal static class PlanTezine
    {
        private const char Znak = '\u00A0';
        private const string Tona = @"\d{1,3}(?:\.\d{3})*";
        private const string Stavke = @"\d{1,6} = " + Tona + @"(?:, \d{1,6} = " + Tona + ")*";
        // Dugi oblici su uvek programski; kratak samo sa neprelomivim razmakom.
        private static readonly Regex Dodatak = new Regex(" ?\\[(?:" + Tona + "\u00A0t|ukupno " + Tona + "[ \u00A0]t: " + Stavke + "|" + Stavke + "[ \u00A0]t)\\]", RegexOptions.CultureInvariant);

        private const string Razmak = "[ \\t\u00A0]*";
        private const string Kraj = @"(?![\w]|[-.]\d)";
        private static readonly Regex Prvi = new Regex(@"\bID" + Razmak + "[:.]?" + Razmak + @"(?<b>\d{6}|\d{1,4})" + Kraj, RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        // Nastavak spiska bez „ID“: samo tri, četiri ili šest cifara, i samo kad iza ne stoji ono što se broji („30 Ua“, „120 t“).
        private static readonly Regex Sledeci = new Regex(@"\G" + Razmak + @"(?:/|,|\+|\bi\b)" + Razmak + "(?:(?:ID" + Razmak + "[:.]?" + Razmak + @"(?<b>\d{6}|\d{1,4})" + Kraj + @")|(?<b>2\d{5}|\d{3,4})" + Kraj +
            "(?=" + Razmak + @"(?:$|[\n\r)/,;+.\[\]]|(?:do|iz|na|u|sa|i|se|gde|od|za|via|kod|preko|prevlači|prevlaci|ide|radi)\b))|(?<=/" + Razmak + @")(?<b>2\d{5}|\d{4})" + Kraj + "(?!" + Razmak + @"(?:t|to|tona|tone|kg|m|kola|vagona?)\b))", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        internal static List<GrupaNajava> Grupe(string tekst)
        {
            var l = new List<GrupaNajava>();
            tekst = tekst ?? "";
            for (Match m = Prvi.Match(tekst); m.Success;)
            {
                var g = new GrupaNajava { Od = m.Index, Do = m.Index + m.Length };
                g.Brojevi.Add(m.Groups["b"].Value);
                for (Match n = Sledeci.Match(tekst, g.Do); n.Success; n = Sledeci.Match(tekst, g.Do))
                {
                    g.Brojevi.Add(n.Groups["b"].Value);
                    g.Do = n.Index + n.Length;
                }
                g.Mesto = g.Do;
                // „(ID 1867, EuroGas)“: težina ide iza zagrade koja počinje brojem najave.
                int a = g.Od - 1;
                while (a >= 0 && (tekst[a] == ' ' || tekst[a] == Znak)) a--;
                if (a >= 0 && tekst[a] == '(')
                {
                    int z = tekst.IndexOfAny(new[] { ')', '(', '\n', '\r' }, g.Do);
                    if (z >= 0 && tekst[z] == ')') g.Mesto = z + 1;
                }
                l.Add(g);
                m = Prvi.Match(tekst, g.Do);
            }
            return l;
        }

        // Svi ID-jevi koje treba pročitati iz baze.
        internal static List<int> Kandidati(string tekst, DateTime danas)
        {
            return Grupe(Ukloni(tekst)).SelectMany(g => g.Brojevi).SelectMany(b => BrojNajave.Kandidati(b, danas)).Distinct().ToList();
        }

        internal static string Ukloni(string tekst) { return Dodatak.Replace(tekst ?? "", ""); }

        // tezine: samo najave koje postoje; null ili 0 = težina nije uneta.
        internal static PlanSaTezinama Dodaj(string tekst, DateTime danas, IDictionary<int, decimal?> tezine)
        {
            var r = new PlanSaTezinama();
            string cist = Ukloni(tekst);
            var b = new StringBuilder(cist.Length + 512);
            int pre = 0;
            foreach (GrupaNajava g in Grupe(cist))
            {
                var poznate = new List<KeyValuePair<string, decimal>>();
                var vidjene = new HashSet<int>();
                bool sve = true;
                foreach (string broj in g.Brojevi)
                {
                    int? id = BrojNajave.Nadji(broj, danas, tezine.ContainsKey);
                    if (!id.HasValue) { sve = false; if (!r.NijeNadjena.Contains(broj)) r.NijeNadjena.Add(broj); continue; }
                    if (!vidjene.Add(id.Value)) continue;
                    decimal t = decimal.Round(tezine[id.Value] ?? 0, 0, MidpointRounding.AwayFromZero);
                    if (t <= 0) { sve = false; if (!r.BezTezine.Contains(broj)) r.BezTezine.Add(broj); continue; }
                    poznate.Add(new KeyValuePair<string, decimal>(broj, t));
                }
                if (poznate.Count == 0) continue;
                string stavke = string.Join(", ", poznate.Select(x => x.Key + " = " + Tone(x.Value)));
                string blok = sve && poznate.Count == 1 ? " [" + Tone(poznate[0].Value) + Znak + "t]"
                    : sve ? " [ukupno " + Tone(poznate.Sum(x => x.Value)) + Znak + "t: " + stavke + "]"
                    : " [" + stavke + Znak + "t]";
                b.Append(cist, pre, g.Mesto - pre).Append(blok);
                pre = g.Mesto;
                // Isti dodatak kome je pri kopiranju neprelomivi razmak postao običan nije ručno upisana masa.
                string obican = blok.Replace(Znak, ' ');
                if (string.CompareOrdinal(cist, pre, obican, 0, obican.Length) == 0) pre += obican.Length;
            }
            r.Tekst = b.Append(cist, pre, cist.Length - pre).ToString();
            return r;
        }

        private static string Tone(decimal t) { return t.ToString("#,##0", CultureInfo.InvariantCulture).Replace(',', '.'); }

        internal static MatchCollection Dodaci(string tekst) { return Dodatak.Matches(tekst ?? ""); }
    }

    // Tekst bez težina i veza njegovih mesta sa mestima u punom tekstu.
    internal sealed class TekstBezTezina
    {
        private readonly List<int> od = new List<int>(), duzina = new List<int>(), mesto = new List<int>();   // mesto: u tekstu bez težina
        internal readonly string Tekst;

        internal TekstBezTezina(string pun)
        {
            int skinuto = 0;
            foreach (Match m in PlanTezine.Dodaci(pun))
            {
                od.Add(m.Index); duzina.Add(m.Length); mesto.Add(m.Index - skinuto);
                skinuto += m.Length;
            }
            Tekst = PlanTezine.Ukloni(pun);
        }

        internal int BezTezina(int i)
        {
            int skinuto = 0;
            for (int k = 0; k < od.Count && od[k] < i; k++) skinuto += Math.Min(duzina[k], i - od[k]);
            return i - skinuto;
        }

        // iza: mesto posle dodatka koji stoji baš tu; inače ispred njega.
        internal int Pun(int i, bool iza)
        {
            int dodato = 0;
            for (int k = 0; k < od.Count && (mesto[k] < i || (iza && mesto[k] == i)); k++) dodato += duzina[k];
            return i + dodato;
        }

        // Da li odsečak [a, b) punog teksta dodiruje dodatak koji stoji na mestu i.
        internal bool Zahvata(int i, int a, int b)
        {
            for (int k = 0; k < od.Count; k++) if (mesto[k] == i && a < od[k] + duzina[k] && b > od[k]) return true;
            return false;
        }

        internal bool Ima(int i) { return mesto.Contains(i); }
    }

    // Prenos oznaka i kursora na novu verziju: porede se tekstovi bez težina, pa dodate težine ne troše ograničenje poređenja i ne seku oznaku.
    internal sealed class PrenosOznaka
    {
        private readonly TekstBezTezina staro, novo;
        private readonly Lazy<TextRangeMapper> mapa;

        internal PrenosOznaka(string stari, string novi)
        {
            staro = new TekstBezTezina(stari);
            novo = new TekstBezTezina(novi);
            mapa = new Lazy<TextRangeMapper>(() => new TextRangeMapper(staro.Tekst, novo.Tekst));
        }

        internal bool Prenesi(int start, int length, out int novStart, out int novaDuzina)
        {
            novStart = novaDuzina = 0;
            if (start < 0 || length <= 0) return false;
            int a = staro.BezTezina(start), b = staro.BezTezina(start + length), m;
            if (a == b)
            {
                // Označena samo težina: ostaje na novoj težini iste najave.
                if (a == 0 || !mapa.Value.TryMap(a - 1, 1, out m) || !novo.Ima(m + 1)) return false;
                novStart = novo.Pun(m + 1, false);
                novaDuzina = novo.Pun(m + 1, true) - novStart;
                return true;
            }
            if (!mapa.Value.TryMap(a, b - a, out m)) return false;
            novStart = novo.Pun(m, !staro.Zahvata(a, start, start + length));
            novaDuzina = novo.Pun(m + b - a, staro.Zahvata(b, start, start + length)) - novStart;
            return true;
        }

        // Kursor posle čuvanja: isti tekst sa drugim težinama.
        internal int Kursor(int i) { return novo.Pun(Math.Min(staro.BezTezina(i), novo.Tekst.Length), false); }
    }
}
