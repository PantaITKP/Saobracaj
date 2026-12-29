using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Saobracaj.Planiranje.TmpPlan
{
    // Tekst sveden na mala latinična slova bez kvačica, sa jednim oblikom crtica, navodnika i razmaka. Svaki znak pamti mesto u izvornom tekstu,
    // pa se u pregledu uvek označava ono što je korisnik nalepio.
    internal sealed class SvedenTekst
    {
        internal readonly string S, Latinica;       // Latinica: isto, a velika slova i kvačice ostaju (za prepis serije i manevre)
        private readonly int[] mesto;
        private readonly int duzina;

        internal SvedenTekst(string izvor)
        {
            izvor = izvor ?? "";
            var s = new StringBuilder(izvor.Length + 16);
            var l = new StringBuilder(izvor.Length + 16);
            var m = new List<int>(izvor.Length + 16);
            for (int i = 0; i < izvor.Length; i++)
            {
                string lat = Znak(izvor[i]);
                foreach (char c in lat) { l.Append(c); s.Append(BezKvacice(c)); m.Add(i); }
            }
            S = s.ToString();
            Latinica = l.ToString();
            mesto = m.ToArray();
            duzina = izvor.Length;
        }

        internal int Izvorno(int i) { return i < mesto.Length ? mesto[i] : duzina; }
        internal int IzvorniKraj(int kraj) { return kraj <= 0 ? 0 : kraj - 1 < mesto.Length ? mesto[kraj - 1] + 1 : duzina; }

        private const string Cirilica = "абвгдђежзијклљмнњопрстћуфхцчџшАБВГДЂЕЖЗИЈКЛЉМНЊОПРСТЋУФХЦЧЏШ";
        private static readonly string[] Latinicom = ("a b v g d dj e ž z i j k l lj m n nj o p r s t ć u f h c č dž š A B V G D Dj E Ž Z I J K L Lj M N Nj O P R S T Ć U F H C Č Dž Š").Split(' ');

        private static string Znak(char c)
        {
            int i = Cirilica.IndexOf(c);
            if (i >= 0) return Latinicom[i];
            if (c >= '\u0300' && c <= '\u036F') return "";                                                  // kvačica upisana kao poseban znak
            if (c == '\u200B' || c == '\u200C' || c == '\u200D' || c == '\u2060' || c == '\uFEFF' || c == '\u00AD' || c == '\r') return "";
            if (c == '\n' || c == '\u2028' || c == '\u2029' || c == '\v' || c == '\f') return "\n";
            if (c == '\t' || c == '\u00A0' || c == '\u202F' || (c >= '\u2000' && c <= '\u200A') || c == '\u3000') return " ";
            if ((c >= '\u2010' && c <= '\u2015') || c == '\u2212' || c == '\u2043') return "-";
            if (c == '\u201E' || c == '\u201C' || c == '\u201D' || c == '\u201F' || c == '\u00AB' || c == '\u00BB' || c == '\u2018' || c == '\u2019' || c == '\u201A' || c == '\u2039' || c == '\u203A' || c == '\'' || c == '`' || c == '\u00B4') return "\"";
            if (c == '\u2022' || c == '\u25CF' || c == '\u25AA' || c == '\u25E6' || c == '\u00B7' || c == '\u2023' || c == '\uF0B7' || c == '*') return " ";
            if (c == '\u2026') return "...";
            if (c == 'đ') return "dj";
            if (c == 'Đ') return "Dj";
            return c.ToString();
        }

        private static char BezKvacice(char c)
        {
            switch (c)
            {
                case 'č': case 'ć': case 'Č': case 'Ć': return 'c';
                case 'š': case 'Š': return 's';
                case 'ž': case 'Ž': return 'z';
                default: return char.ToLowerInvariant(c);
            }
        }

        internal static string Svedi(string s) { return new SvedenTekst(s).S; }
    }

    internal sealed class StanicaTeksta
    {
        internal int ID;
        internal string Naziv, Genitiv;
        internal bool UMrezi;               // ima vezu u registru pruga
        internal int Upotreba;              // koliko je puta korišćena u najavama; odlučuje između istih naziva
    }

    internal sealed class NalazStanice
    {
        internal int? ID;
        internal bool Sigurno;
        internal bool Priblizno;            // sličan naziv (greška u kucanju), samo kao predlog
        internal List<int> Kandidati = new List<int>();
        internal string Opis;               // zašto treba proveriti
    }

    // Stanica iz teksta: genitiv („do Valjeva“) ili nominativ („u st. Valjevo“), bez obzira na slova, kvačice, pismo i skraćenice.
    internal sealed class TmpOperatikaStanice
    {
        private readonly Dictionary<int, StanicaTeksta> sve;
        private readonly Dictionary<string, List<StanicaTeksta>> tacno = new Dictionary<string, List<StanicaTeksta>>(), bezOznake = new Dictionary<string, List<StanicaTeksta>>(), mesano = new Dictionary<string, List<StanicaTeksta>>();
        private readonly Dictionary<string, int> pojmovi = new Dictionary<string, int>();
        private readonly Dictionary<string, NalazStanice> nalazi = new Dictionary<string, NalazStanice>();
        private static readonly Dictionary<string, string> Skraceno = new Dictionary<string, string> { { "bg", "beograd" }, { "bgd", "beograd" }, { "beo", "beograd" }, { "ns", "novi sad" }, { "ranz", "ranzirna" }, { "ranzir", "ranzirna" }, { "rk", "ranzirna" }, { "gl", "glavna" }, { "ter", "teretna" }, { "granica", "gr" } };

        internal TmpOperatikaStanice(IEnumerable<StanicaTeksta> stanice, IEnumerable<KeyValuePair<string, int>> zapamceno = null)
        {
            sve = stanice.ToDictionary(s => s.ID);
            foreach (StanicaTeksta s in sve.Values)
                foreach (string naziv in new[] { s.Naziv, s.Genitiv, TmpGenitiv.Od(s.Naziv) })
                {
                    string k = Kljuc(naziv);
                    if (k.Length == 0) continue;
                    Dodaj(tacno, k, s);
                    // „Beograd ranžirna A“ se u tekstu piše bez oznake dela stanice.
                    int i = k.LastIndexOf(' ');
                    if (i > 0 && k.Length - i <= 2) Dodaj(bezOznake, k.Substring(0, i), s);
                }
            foreach (StanicaTeksta s in sve.Values) foreach (string k in Mesani(s)) if (!tacno.ContainsKey(k)) Dodaj(mesano, k, s);
            foreach (KeyValuePair<string, int> p in zapamceno ?? new KeyValuePair<string, int>[0]) if (sve.ContainsKey(p.Value)) pojmovi[Kljuc(p.Key)] = p.Value;
        }

        // „do Aleksandrovo Predgrađa“, „do Niša ranžirne“: u nazivu od više reči samo je neka reč u genitivu.
        private static IEnumerable<string> Mesani(StanicaTeksta s)
        {
            string[] n = Kljuc(s.Naziv).Split(' ');
            if (n.Length < 2 || n.Length > 4) return new string[0];
            var oblici = new List<string[]> { n };
            foreach (string g in new[] { s.Genitiv, TmpGenitiv.Od(s.Naziv) }) { string[] r = Kljuc(g).Split(' '); if (r.Length == n.Length) oblici.Add(r); }
            oblici.Add(n.Select(r => r.Length < 3 ? r : Kljuc(TmpGenitiv.Od(r))).ToArray());
            IEnumerable<string> l = new[] { "" };
            for (int i = 0; i < n.Length; i++) { int m = i; l = l.SelectMany(p => oblici.Select(o => o[m]).Distinct().Select(r => m == 0 ? r : p + " " + r)).ToList(); }
            return l.Distinct();
        }

        private static void Dodaj(Dictionary<string, List<StanicaTeksta>> d, string k, StanicaTeksta s)
        {
            List<StanicaTeksta> l;
            if (!d.TryGetValue(k, out l)) d[k] = l = new List<StanicaTeksta>();
            if (!l.Contains(s)) l.Add(s);
        }

        internal string Naziv(int id) { StanicaTeksta s; return sve.TryGetValue(id, out s) ? s.Naziv : "stanica " + id; }
        internal string Genitiv(int id) { StanicaTeksta s; return sve.TryGetValue(id, out s) ? string.IsNullOrEmpty(s.Genitiv) ? TmpGenitiv.Od(s.Naziv) : s.Genitiv : "stanice " + id; }

        // Ključ za poređenje i pamćenje: „Sr. Mitrovice“ → „sr mitrovice“.
        internal static string Kljuc(string s)
        {
            var b = new StringBuilder();
            foreach (char c in SvedenTekst.Svedi(s)) b.Append(char.IsLetterOrDigit(c) || c == '/' || c == '#' ? c : ' ');
            return string.Join(" ", b.ToString().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)).Replace(" /", "/").Replace("/ ", "/");
        }

        internal NalazStanice Nadji(string tekst)
        {
            string k = Kljuc(tekst);
            NalazStanice n;
            if (!nalazi.TryGetValue(k, out n)) nalazi[k] = n = Trazi(k, tekst);
            return n;
        }

        private NalazStanice Trazi(string k, string tekst)
        {
            var n = new NalazStanice();
            int id;
            if (k.Length == 0) return n;
            // „#45“: stanica koju je korisnik izabrao u ispravci.
            if (k[0] == '#' && int.TryParse(k.Substring(1), out id) && sve.ContainsKey(id)) return Jedna(id);
            if (pojmovi.TryGetValue(k, out id)) return Jedna(id);
            if (k.Contains("/"))
            {
                // „do Ralje/Mladenovca“: obe se nude, prva je predlog.
                List<NalazStanice> d = k.Split('/').Select(x => Nadji(x)).ToList();
                if (d.Any(x => !x.ID.HasValue)) return n;
                n.Kandidati = d.Select(x => x.ID.Value).Distinct().ToList();
                n.ID = n.Kandidati[0];
                n.Sigurno = n.Kandidati.Count == 1 && d.All(x => x.Sigurno);
                n.Opis = "U tekstu su dve stanice.";
                return n;
            }
            List<StanicaTeksta> l;
            if (tacno.TryGetValue(k, out l)) return Izaberi(l, "Više stanica ima ovaj naziv.");
            string dug = string.Join(" ", k.Split(' ').Select(r => { string x; return Skraceno.TryGetValue(r, out x) ? x : r; }));
            if (dug != k && tacno.TryGetValue(dug, out l)) return Izaberi(l, "Više stanica ima ovaj naziv.");
            if (bezOznake.TryGetValue(k, out l) || bezOznake.TryGetValue(dug, out l)) return Izaberi(l, "Stanica ima više delova.");
            if (mesano.TryGetValue(k, out l) || mesano.TryGetValue(dug, out l)) return Izaberi(l, "Više stanica ima ovaj naziv.");
            l = Skracenica(dug, tekst);
            if (l.Count > 0) return Izaberi(l, "Skraćenica odgovara više stanica.");
            NalazStanice duzi = Duzi(dug);
            return duzi.ID.HasValue ? duzi : Slicna(dug);
        }

        private static NalazStanice Jedna(int id) { return new NalazStanice { ID = id, Sigurno = true, Kandidati = { id } }; }

        // Isti naziv na više mesta: prednost ima stanica u mreži, pa ona koja se u najavama zaista koristi.
        private static NalazStanice Izaberi(List<StanicaTeksta> l, string opis)
        {
            List<StanicaTeksta> r = l.OrderByDescending(s => s.UMrezi).ThenByDescending(s => s.Upotreba).ThenBy(s => s.ID).ToList();
            bool sigurno = r.Count == 1 || (r[0].UMrezi && !r[1].UMrezi) || (r[0].UMrezi == r[1].UMrezi && r[0].Upotreba >= 5 && r[0].Upotreba >= 5 * r[1].Upotreba);
            return new NalazStanice { ID = r[0].ID, Sigurno = sigurno, Kandidati = r.Select(s => s.ID).ToList(), Opis = sigurno ? null : opis };
        }

        // „Sr. Mitrovica“, „Panč. gl.“: reč sa tačkom je početak reči u nazivu.
        private List<StanicaTeksta> Skracenica(string k, string tekst)
        {
            var r = new List<StanicaTeksta>();
            if (!(tekst ?? "").Contains(".")) return r;
            string[] reci = k.Split(' ');
            if (reci.All(x => x.Length < 3)) return r;
            foreach (KeyValuePair<string, List<StanicaTeksta>> p in tacno)
            {
                string[] n = p.Key.Split(' ');
                if (n.Length != reci.Length) continue;
                bool isto = true;
                for (int i = 0; i < n.Length && isto; i++) isto = n[i].StartsWith(reci[i]) || (n[i].Length > 1 && reci[i].Length > 1 && reci[i][0] == n[i][0] && Podniz(reci[i], n[i]) && reci[i].Length <= 3);
                if (isto) foreach (StanicaTeksta s in p.Value) if (s.UMrezi && !r.Contains(s)) r.Add(s);
            }
            return r;
        }

        // „Kr.“ za „Krsta“ je početak, a „Sr.“ za „Sremska“ nije: slova skraćenice idu istim redom kroz reč.
        private static bool Podniz(string kratko, string rec) { int i = 0; foreach (char c in rec) if (i < kratko.Length && c == kratko[i]) i++; return i == kratko.Length; }

        // „Via Orlovat“, a u šifarniku je „Orlovat stajalište“: predlog koji korisnik potvrđuje.
        private NalazStanice Duzi(string k)
        {
            var n = new NalazStanice();
            if (k.Length < 4) return n;
            string poc = k + " ";
            n.Kandidati = sve.Values.Where(s => new[] { s.Naziv, s.Genitiv }.Any(x => Kljuc(x).StartsWith(poc)) || Kljuc(s.Naziv).Split(' ').Length == 2 && Kljuc(TmpGenitiv.Od(Kljuc(s.Naziv).Split(' ')[0])) == k)
                .OrderByDescending(s => s.UMrezi).ThenByDescending(s => s.Upotreba).ThenBy(s => s.ID).Select(s => s.ID).Take(6).ToList();
            if (n.Kandidati.Count > 0) { n.ID = n.Kandidati[0]; n.Priblizno = true; n.Opis = "U šifarniku je naziv duži."; }
            return n;
        }

        // Greška u kucanju: predlog koji korisnik potvrđuje, nikad ćutke.
        private NalazStanice Slicna(string k)
        {
            var n = new NalazStanice();
            if (k.Length < 4) return n;
            int najvise = k.Length >= 9 ? 2 : 1;
            var l = new List<KeyValuePair<int, StanicaTeksta>>();
            foreach (KeyValuePair<string, List<StanicaTeksta>> p in tacno)
            {
                if (Math.Abs(p.Key.Length - k.Length) > najvise) continue;
                int d = Razlika(k, p.Key, najvise);
                if (d <= najvise) foreach (StanicaTeksta s in p.Value) l.Add(new KeyValuePair<int, StanicaTeksta>(d, s));
            }
            n.Kandidati = l.OrderBy(x => x.Key).ThenByDescending(x => x.Value.UMrezi).ThenByDescending(x => x.Value.Upotreba).ThenBy(x => x.Value.ID).Select(x => x.Value.ID).Distinct().Take(6).ToList();
            if (n.Kandidati.Count > 0) { n.ID = n.Kandidati[0]; n.Priblizno = true; n.Opis = "Naziv nije tačno prepoznat."; }
            return n;
        }

        private static int Razlika(string a, string b, int najvise)
        {
            var pre = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++) pre[j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                var red = new int[b.Length + 1];
                red[0] = i;
                int naj = i;
                for (int j = 1; j <= b.Length; j++)
                {
                    red[j] = Math.Min(Math.Min(red[j - 1], pre[j]) + 1, pre[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
                    if (red[j] < naj) naj = red[j];
                }
                if (naj > najvise) return naj;
                pre = red;
            }
            return pre[b.Length];
        }
    }
}
