using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace Saobracaj.Lokalizacija
{
    public enum Jezici { Srpski, Engleski, Slovacki }

    // Prevod tekstova interfejsa (srpski -> engleski / slovacki). Srpski tekst iz koda je kljuc recnika
    // (Lokalizacija\prevodi.tsv: sr TAB en TAB sk). Prevodi se samo ceo tekst ili ceo sablon sa mestima {0};
    // vrednosti na tim mestima (podaci iz baze) ostaju kakve jesu. Delovi teksta se ne zamenjuju.
    public static class Jezik
    {
        private sealed class Sablon
        {
            public Regex Izraz;
            public string[] Prevodi;
            public int Tezina;
        }

        // Sablon sa manje od ovoliko slova u stalnom delu ne koristi se za prepoznavanje (mogao bi da zahvati podatke).
        private const int NajmanjeSlovaSablona = 4;

        private static readonly Dictionary<string, string[]> tacni = new Dictionary<string, string[]>(StringComparer.Ordinal);
        private static readonly Dictionary<string, string[]> bezKvacica = new Dictionary<string, string[]>(StringComparer.Ordinal);
        private static readonly List<Sablon> sabloni = new List<Sablon>();
        private static readonly Dictionary<string, string> kes = new Dictionary<string, string>(StringComparer.Ordinal);

        private static readonly string fajlIzbora = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Saobracaj", "jezik.txt");

        public static Jezici Trenutni { get; private set; }
        public static bool Prevodi => Trenutni != Jezici.Srpski;
        public static event EventHandler Promenjen;

        static Jezik()
        {
            Trenutni = Procitaj();
            UcitajRecnik();
        }

        public static void Postavi(Jezici jezik)
        {
            if (jezik == Trenutni) return;
            Trenutni = jezik;
            kes.Clear();
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(fajlIzbora));
                File.WriteAllText(fajlIzbora, Kod(jezik));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            Promenjen?.Invoke(null, EventArgs.Empty);
        }

        public static string Kod(Jezici jezik)
        {
            return jezik == Jezici.Engleski ? "EN" : jezik == Jezici.Slovacki ? "SK" : "SR";
        }

        private static Jezici Procitaj()
        {
            try
            {
                if (!File.Exists(fajlIzbora)) return Jezici.Srpski;
                string kod = File.ReadAllText(fajlIzbora).Trim().ToUpperInvariant();
                return kod == "EN" ? Jezici.Engleski : kod == "SK" ? Jezici.Slovacki : Jezici.Srpski;
            }
            catch (IOException) { return Jezici.Srpski; }
            catch (UnauthorizedAccessException) { return Jezici.Srpski; }
        }

        // ===== Recnik =====

        private static void UcitajRecnik()
        {
            Assembly sklop = Assembly.GetExecutingAssembly();
            using (Stream tok = sklop.GetManifestResourceStream("Saobracaj.Lokalizacija.prevodi.tsv"))
            {
                if (tok == null) return;
                using (var citac = new StreamReader(tok, Encoding.UTF8))
                {
                    string red;
                    while ((red = citac.ReadLine()) != null)
                    {
                        if (red.Length == 0 || red[0] == '#') continue;
                        string[] polja = red.Split('\t');
                        if (polja.Length == 3) Dodaj(Odkodiraj(polja[0]), new[] { Odkodiraj(polja[1]), Odkodiraj(polja[2]) });
                    }
                }
            }
            sabloni.Sort((a, b) => b.Tezina.CompareTo(a.Tezina));
        }

        private static void Dodaj(string sr, string[] prevodi)
        {
            sr = Novired(sr).Trim();
            if (sr.Length == 0) return;
            if (!Regex.IsMatch(sr, @"\{\d+\}"))
            {
                tacni[sr] = prevodi;
                string bez = BezKvacica(sr);
                if (!bezKvacica.ContainsKey(bez)) bezKvacica[bez] = prevodi;
                return;
            }
            int slova = 0;
            foreach (char c in Regex.Replace(sr, @"\{\d+\}", ""))
                if (char.IsLetter(c)) slova++;
            if (slova < NajmanjeSlovaSablona) return;

            var uzorak = new StringBuilder("^");
            int kraj = 0;
            foreach (Match m in Regex.Matches(sr, @"\{(\d+)\}"))
            {
                uzorak.Append(Regex.Escape(sr.Substring(kraj, m.Index - kraj)));
                uzorak.Append("(?<h").Append(m.Groups[1].Value).Append(">.*?)");
                kraj = m.Index + m.Length;
            }
            uzorak.Append(Regex.Escape(sr.Substring(kraj))).Append('$');
            sabloni.Add(new Sablon { Izraz = new Regex(uzorak.ToString(), RegexOptions.Singleline | RegexOptions.CultureInvariant), Prevodi = prevodi, Tezina = slova });
        }

        private static string Odkodiraj(string s)
        {
            if (s.IndexOf('\\') < 0) return s;
            var b = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] != '\\' || i + 1 >= s.Length) { b.Append(s[i]); continue; }
                char c = s[++i];
                b.Append(c == 'n' ? '\n' : c == 't' ? '\t' : c);
            }
            return b.ToString();
        }

        private static string Novired(string s) => s.Replace("\r\n", "\n");

        private static string BezKvacica(string s)
        {
            var b = new StringBuilder(s.Length);
            foreach (char c in s.ToLowerInvariant())
                b.Append(c == 'š' ? 's' : c == 'đ' ? 'd' : c == 'č' || c == 'ć' ? 'c' : c == 'ž' ? 'z' : c);
            return b.ToString();
        }

        // ===== Prevod =====

        public static string T(string tekst)
        {
            if (!Prevodi || string.IsNullOrWhiteSpace(tekst)) return tekst;
            string prevod;
            if (kes.TryGetValue(tekst, out prevod)) return prevod;

            string izvor = Novired(tekst);
            string jezgro = izvor.Trim();
            int pocetak = izvor.IndexOf(jezgro, StringComparison.Ordinal);
            string preveden = Jezgro(jezgro, 0);
            prevod = preveden == null ? tekst : izvor.Substring(0, pocetak) + preveden + izvor.Substring(pocetak + jezgro.Length);
            if (preveden != null && tekst.IndexOf("\r\n", StringComparison.Ordinal) >= 0)
                prevod = prevod.Replace("\n", Environment.NewLine);
            if (kes.Count > 20000) kes.Clear();
            kes[tekst] = prevod;
            return prevod;
        }

        // Sablon sa string.Format mestima: prevodi se sablon pre popunjavanja.
        public static string F(string sablon, params object[] vrednosti) => string.Format(CultureInfo.CurrentCulture, T(sablon), vrednosti);

        private static string Jezgro(string s, int dubina)
        {
            int i = (int)Trenutni - 1;
            string[] p;
            if (tacni.TryGetValue(s, out p)) return p[i];

            // Isti tekst sa dvotackom ili tackama na kraju.
            string bezKraja = s.TrimEnd(':', '.', '…', ' ');
            if (bezKraja.Length > 1 && bezKraja.Length < s.Length)
            {
                string kraj = s.Substring(bezKraja.Length);
                if (tacni.TryGetValue(bezKraja, out p)) return p[i].TrimEnd(':', '.', '…') + kraj;
            }

            // Bez kvacica i razlike u velicini slova (stari ekrani pisu "Sifra", "Duzina"...).
            if (bezKvacica.TryGetValue(BezKvacica(s), out p))
                return SveVelika(s) ? p[i].ToUpperInvariant() : p[i];
            if (bezKraja.Length > 1 && bezKraja.Length < s.Length && bezKvacica.TryGetValue(BezKvacica(bezKraja), out p))
            {
                string v = p[i].TrimEnd(':', '.', '…');
                return (SveVelika(s) ? v.ToUpperInvariant() : v) + s.Substring(bezKraja.Length);
            }

            foreach (Sablon sablon in sabloni)
            {
                Match m = sablon.Izraz.Match(s);
                if (!m.Success) continue;
                return Regex.Replace(sablon.Prevodi[i], @"\{(\d+)\}", h => m.Groups["h" + h.Groups[1].Value].Value);
            }

            // Putanje ("Transport / Planiranje", "Plan · Leadovi"): deo po deo, samo ako je bar jedan deo u recniku.
            if (dubina == 0)
                foreach (string razdvajac in new[] { " / ", " · ", "  —  " })
                {
                    if (s.IndexOf(razdvajac, StringComparison.Ordinal) < 0) continue;
                    string[] delovi = s.Split(new[] { razdvajac }, StringSplitOptions.None);
                    bool bilo = false;
                    for (int d = 0; d < delovi.Length; d++)
                    {
                        string v = Jezgro(delovi[d], 1);
                        if (v == null) continue;
                        delovi[d] = v;
                        bilo = true;
                    }
                    if (bilo) return string.Join(razdvajac, delovi);
                }
            return null;
        }

        private static bool SveVelika(string s)
        {
            bool slovo = false;
            foreach (char c in s)
            {
                if (char.IsLower(c)) return false;
                if (char.IsUpper(c)) slovo = true;
            }
            return slovo && s.Length > 3;
        }
    }
}
