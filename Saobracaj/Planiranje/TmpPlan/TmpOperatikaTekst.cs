using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Saobracaj.Agenti_jobs;

namespace Saobracaj.Planiranje.TmpPlan
{
    internal enum StanjeStavke { Prepoznato, Proveriti, Neprepoznato, Napomena, Program }

    internal sealed class MestoTeksta
    {
        internal string Tekst;
        internal NalazStanice Nalaz = new NalazStanice();
        internal int? ID { get { return Nalaz.ID; } }
    }

    internal sealed class LokTeksta
    {
        internal string Cifre;              // prvih šest cifara: „185-691“ → 185691
        internal string Uloga = UlogaLok.Vucna;
        internal string Oznaka { get { return Cifre.Length == 6 ? Cifre.Substring(0, 3) + "." + Cifre.Substring(3) : Cifre; } }
    }

    internal sealed class KolaTeksta
    {
        internal int? Broj;                 // null = „x“ ili nije napisano
        internal string Serija;
        internal bool? Tovareno;
        internal bool TovPraz;              // „tov/praz.“
        internal List<string> Brojevi = new List<string>();      // ID kako piše u tekstu
        internal decimal? MasaT;            // bruto masa napisana u tekstu: „1.450 t“
        internal string Deo;                // „deo 1/2“: voz koji je program podelio između dve lokomotive
        internal string Tekst;
    }

    // Vreme iz teksta: „sutra u 06h“, „20h“, „večeras“, „sutra veče“, „28.12. u 07h“.
    internal sealed class VremeTeksta
    {
        internal int? Dana;                 // 0 = dan početka plana; null = nije napisano
        internal int? Dan, Mesec;
        internal int? Minuta;               // od ponoći; null = nije napisano
        internal bool Vece, Podne, Ponoc, Jutro;
        internal string Tekst;

        internal DateTime Kada(DateTime pocetak, TmpParametri p)
        {
            double h = Minuta.HasValue ? Minuta.Value / 60.0 : Podne ? 12 : Ponoc ? 24 : Vece ? p.OperatikaVeceH : p.OperatikaSutraH;
            if (Vece && Minuta.HasValue && h < 12) h += 12;
            if (Dan.HasValue)
            {
                DateTime d;
                if (DateTime.TryParseExact(Dan + "." + Mesec + "." + pocetak.Year, "d.M.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) return (d < pocetak.Date.AddMonths(-6) ? d.AddYears(1) : d).AddHours(h);
            }
            if (Dana.HasValue) return pocetak.Date.AddDays(Dana.Value).AddHours(h);
            // Samo sat: prvi takav posle početka plana. „Večeras“ i „veče“ su uvek dan početka.
            DateTime t = pocetak.Date.AddHours(h);
            return t < pocetak && !Vece ? t.AddDays(1) : t;
        }
    }

    // Jedna radnja iz teksta (vožnja, manevra, rasprema) ili deo teksta koji nije zadatak.
    internal sealed class StavkaTeksta
    {
        internal int Pasus, Recenica;
        internal int Od, Duzina;            // mesto u izvornom tekstu
        internal string Tekst;
        internal string Vrsta;              // VrstaZadatka; null = nije zadatak
        internal StanjeStavke Stanje;
        internal string Fali;               // zašto od prepoznate radnje ne može da nastane zadatak
        internal MestoTeksta Iz, Do, Via;
        internal List<LokTeksta> Loks = new List<LokTeksta>();   // ostale lokomotive u rečenici (bez onih iz naslova pasusa)
        internal bool PreveziSe;            // lokomotiva pasusa se prevozi: „je lok. 185-691 zajedno sa … prevlači“
        internal List<KolaTeksta> Kola = new List<KolaTeksta>();
        internal string Manevra;
        internal bool Carina, NaPoziv, PoPotrebi;
        internal string CarinaMesto;        // „(CA Požega)“: ispostava, samo napomena
        internal string Provera;            // pročitano je, ali iz oblika koji nije siguran: korisnik potvrđuje
        internal VremeTeksta Polazak, Kraj; // Kraj: do kada je raspremljena ili do kada radi manevru
        internal string Kljuc;              // za pamćenje ispravke: lokomotiva, sadržaj i koji put se ponavlja
    }

    internal sealed class PasusTeksta
    {
        internal int RB;
        internal int Od, Duzina;
        internal List<LokTeksta> Loks = new List<LokTeksta>();   // prazno = tekst van pasusa lokomotive
        internal List<StavkaTeksta> Stavke = new List<StavkaTeksta>();
        internal string Naslov { get { return string.Join("/", Loks.Select(l => l.Oznaka)); } }
    }

    // Čitanje nalepljenog plana po pravilima (dorada v5, 3.2). Nema baze ni ekrana. Nijedan deo teksta ne nestaje: što se ne prepozna, ostaje posebna stavka.
    internal sealed class TmpOperatikaTekst
    {
        private const string Num = @"\d{3}[ .\-]?\d{3}(?:-\d|\d)?(?!\d)";
        private const string Lok = @"(?:lok(?:omotiv\w*)?\b\.? *)";
        private const string LokP = @"(?:lok(?:omotiv\w*)?\b\.?\s*)";       // sa mogućim prelomom reda
        private const string Loks = LokP + "?" + Num + @"(?:\s*(?:/|,|\+|i\b)\s*" + LokP + "?" + Num + ")*";
        private const RegexOptions R = RegexOptions.CultureInvariant | RegexOptions.Compiled;

        // Bruto masa voza: „1.450 t“, „(bruto 1450 t)“, „sa 850 tona“. Manje od tri cifre nije masa, da „31 Ta“ i „6 t“ ne postanu voz.
        private const string Masa = @"\(?\s*(?:(?:sa|od|ukupno|bruto|mas[aeou]m?|tezin\w*)\b[ .:]*)*(?<m>\d{1,2}[. ]\d{3}(?:,\d+)?|\d{3,5}(?:,\d+)?)\s*t(?:on[aei]?)?\b(?!\s*neto)\.?(?:\s*bruto\b)?\s*\)?";
        private static readonly Regex MasaUzID = new Regex(Masa, R);
        private static readonly Regex Naslov = new Regex(@"(?<=^|\n)[ >\-]*(?:\d{1,2}[.)] +)?(?<l>" + Lok + "?" + Num + "(?: *[/+,] *" + Lok + "?" + Num + @")*)(?: *[-:]+(?= |\n|$|[a-z])| +(?=(?:ide|prevlaci|raspremlj|rasprema|u st|zajedno|iz|radi|stoji|ostaje|bez zad|je lok|lok|po potrebi)\b))", R);
        private static readonly Regex Poseban = new Regex(@"(?<=^|\n)[ >\-]*(?:prevoz osoblja,|iskljucene iz plana *-)", R);
        private static readonly Regex Broj = new Regex(Num, R);
        // Naslov celog plana iznad prvog pasusa.
        private static readonly Regex NaslovPlana = new Regex(@"^plan (?:aktivnosti|rada) lokomotiva(?: *(?:za|od|-)? *\d{1,2}\.\d{1,2}\.(?:\d{4}\.?)?)?[ .:\-]*$", R);
        // Rečenice o osoblju koje piše TmpTekst.
        private static readonly Regex Programska = new Regex(@"^(?:na lok\.?(?: *" + Num + @")? dolazi .+\(.+\) u st\. |u st\. .+? (?:sutra |\d\d\.\d\d\. )?u \d\d:\d\d(?: na lok\.? *" + Num + @")? (?:smena osoblja:|preuzima masinovodja .+\(|silazi |nedostaje masinovodja)|nedostaje masinovodja|ostalo osoblje:|bez zadatka\b)", R | RegexOptions.Singleline);
        private static readonly HashSet<string> Skracenice = new HashSet<string> { "tov", "praz", "lok", "st", "gr", "br", "kol", "ind", "teh", "ranz", "rasp", "odn", "npr", "sl", "sr", "gl", "ter", "put", "ing", "dipl", "tzv", "kr", "sv", "vel", "pan", "panc" };
        private static readonly Regex Pocetak = new Regex(@"\G\s+(?:- *)?(?:Iz |iz (?=[^.]*(?:prevlaci|rezi|zajedno|je lok))|U st|Na lok|Raspremlj|Rasprema |NEDOSTAJE|Ostalo osoblje|Bez zadatka|Zajedno |Lok\.? *\d|Ide |Prevla|Lokomotiva prvo|Prevoz osoblja)", R);
        private static readonly Regex Radnja = new Regex(@"\b(?:prevlac|rezi|raspremlj|rasprema|radi|prvo dolazi)", R);

        private readonly TmpOperatikaStanice stanice;
        private readonly string izvor;      // bez težina koje Planer dodaje iza ID-a: masa se i dalje uzima iz iste najave
        private readonly TekstBezTezina bez;
        private readonly SvedenTekst t;
        private readonly string s;          // svedeno, sa zaklonjenim sadržajem navodnika (nazivi koloseka ne smeju da liče na radnje)

        internal TmpOperatikaTekst(string tekst, TmpOperatikaStanice st)
        {
            bez = new TekstBezTezina(tekst ?? "");
            izvor = bez.Tekst;
            stanice = st;
            t = new SvedenTekst(izvor);
            s = Regex.Replace(t.S, "\"[^\"\\n]{1,80}\"", m => "\"" + new string('q', m.Length - 2) + "\"");
        }

        internal List<PasusTeksta> Procitaj()
        {
            var l = new List<PasusTeksta>();
            var naslovi = new List<Tuple<int, int, Match>>();
            foreach (Match m in Naslov.Matches(s)) if (!NastavakReda(m.Index)) naslovi.Add(Tuple.Create(m.Index, m.Index + m.Length, m));
            foreach (Match m in Poseban.Matches(s)) naslovi.Add(Tuple.Create(m.Index, m.Index, (Match)null));
            naslovi = naslovi.OrderBy(x => x.Item1).ToList();
            int prvi = naslovi.Count == 0 ? s.Length : naslovi[0].Item1;
            if (s.Substring(0, prvi).Trim().Length > 0) l.Add(Pasus(null, 0, 0, prvi, l.Count + 1));
            for (int i = 0; i < naslovi.Count; i++) l.Add(Pasus(naslovi[i].Item3, naslovi[i].Item1, naslovi[i].Item2, i + 1 < naslovi.Count ? naslovi[i + 1].Item1 : s.Length, l.Count + 1));
            Kljucevi(l);
            return l;
        }

        // Prelom reda usred rečenice: „… zajedno sa lok.⏎441-513 prevlači …“ nije nov pasus.
        private bool NastavakReda(int i)
        {
            string pre = s.Substring(0, i).TrimEnd();
            return pre.Length > 0 && !Regex.IsMatch(s.Substring(pre.Length, i - pre.Length), "\n *\n") && Regex.IsMatch(pre, @"(?:\blok\.?|\+|/|,|\bi|\bsa|\bid)$");
        }

        // Isti sadržaj kod iste lokomotive ima isti ključ i kad se tekst dopuni, pa se ispravke ne traže ponovo.
        private static void Kljucevi(List<PasusTeksta> pasusi)
        {
            var broj = new Dictionary<string, int>();
            foreach (PasusTeksta p in pasusi)
                foreach (StavkaTeksta x in p.Stavke)
                {
                    string k = p.Naslov + "|" + TmpOperatikaStanice.Kljuc(x.Tekst);
                    if (k.Length > 380) k = k.Substring(0, 360) + "~" + k.Aggregate(17L, (h, c) => unchecked(h * 31 + c)).ToString("x");
                    int n;
                    broj.TryGetValue(k, out n);
                    broj[k] = ++n;
                    x.Kljuc = n == 1 ? k : k + "|" + n;
                }
        }

        private static string Cifre(string x) { string c = new string(x.Where(char.IsDigit).ToArray()); return c.Length > 6 ? c.Substring(0, 6) : c; }

        internal static List<LokTeksta> Lokomotive(string x, string uloga) { return Broj.Matches(x).Cast<Match>().Select(m => new LokTeksta { Cifre = Cifre(m.Value), Uloga = uloga }).ToList(); }

        private PasusTeksta Pasus(Match naslov, int od, int telo, int kraj, int rb)
        {
            int a = bez.Pun(t.Izvorno(od), true);
            var p = new PasusTeksta { RB = rb, Od = a, Duzina = bez.Pun(t.IzvorniKraj(kraj), true) - a };
            if (naslov != null)
            {
                p.Loks = Lokomotive(naslov.Groups["l"].Value, UlogaLok.Druga);
                p.Loks[0].Uloga = UlogaLok.Vucna;
            }
            else if (telo > 0 || Poseban.IsMatch(s.Substring(od, kraj - od)))
            {
                p.Stavke.Add(Stavka(p, 0, telo, kraj, StanjeStavke.Program));
                return p;
            }
            int n = 0;
            foreach (Tuple<int, int> r in Recenice(telo, kraj)) Recenica(p, ++n, r.Item1, r.Item2);
            return p;
        }

        private StavkaTeksta Stavka(PasusTeksta p, int recenica, int a, int b, StanjeStavke stanje)
        {
            while (a < b && (char.IsWhiteSpace(s[a]) || s[a] == ',' || s[a] == ';')) a++;
            while (b > a && char.IsWhiteSpace(s[b - 1])) b--;
            int od = t.Izvorno(a), duz = Math.Max(0, t.IzvorniKraj(b) - od);
            int puno = bez.Pun(od, true);
            return new StavkaTeksta { Pasus = p.RB, Recenica = recenica, Od = puno, Duzina = bez.Pun(od + duz, true) - puno, Tekst = izvor.Substring(od, duz), Stanje = stanje };
        }

        // ---------- rečenice ----------

        private IEnumerable<Tuple<int, int>> Recenice(int a, int b)
        {
            int od = a;
            for (int i = a; i < b; i++)
            {
                // Spisak ostalog osoblja ima „st. Šid gr. – NEDOSTAJE“: skraćenica u njemu nikad nije kraj rečenice.
                bool spisak = s[i] == '.' && s.Substring(od, i - od).TrimStart().StartsWith("ostalo osoblje");
                if (s[i] == '\n')
                {
                    // Red bez tačke na kraju, a sledeći počinje novom rečenicom.
                    if (Pocetak.IsMatch(t.Latinica, i) && Radnja.IsMatch(s.Substring(od, i - od))) { yield return Tuple.Create(od, i); od = i; }
                    else if (Regex.IsMatch(s.Substring(i, Math.Min(b, i + 40) - i), @"^\n *\n") && Radnja.IsMatch(s.Substring(od, i - od))) { yield return Tuple.Create(od, i); od = i; }
                    continue;
                }
                if (s[i] != '.' || !Kraj(i, b, spisak)) continue;
                while (i + 1 < b && s[i + 1] == '.') i++;
                yield return Tuple.Create(od, i + 1);
                od = i + 1;
            }
            if (s.Substring(od, b - od).Any(char.IsLetterOrDigit)) yield return Tuple.Create(od, b);
        }

        private bool Kraj(int i, int b, bool spisak)
        {
            if (i + 1 >= b || s[i + 1] == '.') return true;
            if (!char.IsWhiteSpace(s[i + 1]) && !(char.IsUpper(t.Latinica[i + 1]) && i > 0 && (char.IsLetter(s[i - 1]) || s[i - 1] == ')'))) return false;
            if (s.Substring(i + 1, b - i - 1).Trim().Length == 0) return true;
            int a = i;
            while (a > 0 && char.IsLetterOrDigit(s[a - 1])) a--;
            string rec = s.Substring(a, i - a);
            if (rec == "lok" || rec == "st") return false;
            if (Skracenice.Contains(rec) || rec.Length == 1 || (rec.Length > 0 && rec.All(char.IsDigit))) return !spisak && Pocetak.IsMatch(t.Latinica, i + 1);
            return true;
        }

        // ---------- jedna rečenica ----------

        private static Regex G(string obrazac) { return new Regex(@"\G(?:" + obrazac + ")", R); }

        private static readonly Regex Veznik = G(@"(?:i nakon toga|nakon toga|posle toga|nakon cega|posle cega|a zatim|zatim|potom|a onda|onda|pa|gde|kada|kad|tamo|tu|ce|da|treba|i|a|je(?= rasprem)|se(?= +(?:u st|rasprem|do|na poziv)))\b"),
            Carina = G(@"(?:nakon|posle|po)\s+(?:zavrsetk\w+\s+)?carin\w*(?:\s+(?:formalnosti|pregleda|obrade|postupka))?"),
            NaPoziv = G(@"na\s+poziv\b"), PoPotrebi = G(@"po\s+potrebi\b"),
            GRezi = G(@"(?:(?:ide|vozi|krece|nastavlja|vraca\s+se)\s+)?(?:kao\s+|u\s+)?rezi\w*|(?:ide|vraca\s+se)\b"),
            GDolazi = G(@"(?:lok(?:omotiva)?\b\.?\s+)?prvo\s+dolazi\b"),
            GPrevoz = G(@"(?:prevlaci|prevuci|prevozi|vuce|vozi|odvozi|dovozi)\w*"),
            GRadi = G(@"(?:radi|vrsi|obavlja|uradi|manevrise)\b"),
            GVrsta = G(@"(?:utovar|istovar|postavk|izvlacenj|izmen|manevr|premestanj|pretovar|raspustanj)\w*(?:\s*/\s*(?:utovar|istovar|postavk|izvlacenj|izmen|manevr|premestanj|pretovar|raspustanj)\w*)*"),
            GRasprema = G(@"(?:(?:ostaje|stoji|bice)\s+)?raspremljen\w*|(?:se\s+)?rasprema(?:\s+se)?\b|(?:ostaje|stoji)\b"),
            GPrevozeJe = G(@"(?:je\s+(?<l>" + Loks + @")|(?<l>" + Loks + @")\s+je)(?:\s+zajedno)?(?:\s+sa(?=\s))?"),
            GZajedno = G(@"(?:zajedno\s+)?sa\s+(?<l>" + Loks + ")"),
            GSaKolima = G(@"(?:zajedno\s+)?sa(?=\s+(?:\d{1,3}|x)\s)"),
            GPlus = G(@"(?:\+\s*)?(?<l>" + Loks + ")"),
            GIz = G(@"iz\s+(?:st(?:anice|\.)?\s+)?"), GUSt = G(@"(?:u|iz)\s+st(?:anici|anice|\.|\b)\s*"), GDo = G(@"do\s+(?:st(?:anice|\.)?\s+)?"), GVia = G(@"\(?\s*(?:via|preko)\s+(?:st(?:anice|\.)?\s+)?"),
            GDoVremena = G(@"(?:najkasnije\s+)?do\s+"), GPolazak = G(@"(?:polazak\s+|krece\s+|od\s+)?(?:u\s+(?=\d)|(?=sutra|veceras|\d\d?\.\d\d?\.))"),
            GKolosek = G(@"(?:na|sa|iz)\s+(?:ik|ind(?:ustrijsk\w*)?\.?\s*kol\w*)\b\.?\s*(?:""[^""]*""|[^,.;()""]*?(?=\s+i\s|\s+gde\s|\s+do\s|[,.;()]|\s*$))?|(?:na|sa|iz)\s+(?:\d+\.?\s*kol(?:osek\w*)?\b\.?|(?:ne)?elektr\w*\.?\s+kolosek\w*|kolosek\w*\s*\d*\.?)(?:\s*,?\s*park\s+[a-z0-9]{1,2}\b)?"),
            GTrajanje = G(@"\(\s*(?:\d+\s*h(?:\s*\d+\s*min)?|\d+\s*min|(?:sutra\s+|\d\d\.\d\d\.\s+)?\d\d:\d\d-)[^)]*\)"),
            GDodatak = G(@"(?:obilazak zbog|polazak pomeren sa|\+\d+ min,|bez polozenog:).*?(?=\s+gde\s+(?:se|ce)\b|\s+i nakon toga\b|\.?\s*$)"),
            GMasa = G(Masa),
            GCarinarnica = G(@"\(\s*ca\b\.?\s*(?<c>[^()\d]{3,40})\)"),
            GRaspusta = G(@"\((?<k>[^()]*?)[\s,]*\braspust\w*\b(?<g>[^()]*)\)"),
            GKola = G(@"(?:(?<n>\d{1,3}|x|×)\s+)?(?:(?<t0>tov|praz)\w*\.?\s+)?(?:(?<ser>(?!(?:tov|praz)|(?:kola|kolima|vagon\w*|id|do|iz|na|sa|u|i|min|h)\b)[a-z][a-z0-9\-]{0,7}(?:\s*/\s*[a-z][a-z0-9\-]{0,7})*)(?=\s|\()\s*)?(?<k>(?:kola|kolima|vagon\w*)\b\s*)?(?:(?<t1>tov|praz)\w*\.?(?:\s*/\s*(?<t2>tov|praz)\w*\.?)?\s*)?(?<i>\(\s*(?:serija nije upisana,\s*)?(?:id|najav\w*|br)\b[ .:]*(?<id>[^)]*)\)|\bid[ .:]*(?<id>\d+(?:\s*/\s*\d+)*))?"),
            GVreme = G(@"(?:(?<dan>danas|sutradan|sutra|prekosutra|veceras)\b\s*|(?<d>\d{1,2})\.(?<mes>\d{1,2})\.(?:\d{4}\.?)?\s*)?(?:(?<deo>ujutru|ujutro|uvece|uvecer|vece|u\s+podne|podne|u\s+ponoc|ponoc)\b\s*)?(?:(?:u\s+|oko\s+)?(?<h>\d{1,2})(?:[:.](?<m>\d{2})(?:\s*h\b)?|\s*(?:h|cas\w*)\s*(?<m>\d{2})?\b|(?=\s*(?:[,.;)]|$|na\s+poziv|i\s|gde\s|kad))))?");

        private static readonly HashSet<string> Prekid = new HashSet<string> { "via", "preko", "gde", "i", "pa", "zajedno", "nakon", "posle", "radi", "se", "kada", "kad", "prevlaci", "vuce", "ide", "je", "lok", "u", "na", "sa", "do", "od", "iz", "po", "ce", "sutra", "veceras", "rezi", "vozi", "stoji", "ostaje", "raspremljena", "rasprema", "obilazak", "polazak", "tov", "praz", "zbog", "ako", "ili" };

        private sealed class Ostatak { internal int Od, Do; }

        private void Recenica(PasusTeksta p, int rb, int a, int b)
        {
            string cela = s.Substring(a, b - a).Trim();
            if (!cela.Any(char.IsLetterOrDigit)) { if (cela.Trim('.', ',', '-', ';', ' ').Length > 0) p.Stavke.Add(Stavka(p, rb, a, b, StanjeStavke.Neprepoznato)); return; }
            if (Programska.IsMatch(cela)) { p.Stavke.Add(Stavka(p, rb, a, b, StanjeStavke.Program)); return; }
            if (p.Loks.Count == 0) { p.Stavke.Add(Stavka(p, rb, a, b, NaslovPlana.IsMatch(cela) ? StanjeStavke.Napomena : StanjeStavke.Neprepoznato)); return; }
            var nadjene = new List<KeyValuePair<int, StavkaTeksta>>();
            var ostaci = new List<Ostatak>();
            var x = new StavkaTeksta();
            decimal? masa = null;                       // masa napisana ispred kola
            int pocetak = a, i = a, manevraOd = -1, manevraDo = -1;
            string rec = s.Substring(0, b);            // da nijedan obrazac ne pređe u sledeću rečenicu
            Action zavrsi = () =>
            {
                if (masa.HasValue && x.Vrsta == VrstaZadatka.Prevoz && x.Kola.Count == 0) { x.Kola.Add(new KolaTeksta { MasaT = masa, Tekst = "" }); masa = null; }
                if (x.Vrsta == VrstaZadatka.Manevra && x.Manevra == null) x.Manevra = manevraOd < 0 ? "manevru" : Regex.Replace(izvor.Substring(t.Izvorno(manevraOd), t.IzvorniKraj(manevraDo) - t.Izvorno(manevraOd)), @"\s+", " ").Trim().TrimEnd('.');
                if (x.Vrsta != null) nadjene.Add(new KeyValuePair<int, StavkaTeksta>(pocetak, x));
                manevraOd = manevraDo = -1;
            };
            Action<int> nova = od => { zavrsi(); x = new StavkaTeksta(); pocetak = od; };
            StavkaTeksta dolazi = null;                 // „Lokomotiva prvo dolazi do Rume“: do sada je pisalo „Iz Rume ide reži do Rume“
            int veznik = -1;                            // gde počinje „gde će da“ ispred sledeće radnje
            while (i < b)
            {
                if (char.IsWhiteSpace(s[i]) || s[i] == ',' || s[i] == ';' || s[i] == '.' || s[i] == '-') { i++; continue; }
                Match m;
                int kraj;
                MestoTeksta st;
                VremeTeksta v;
                int start = veznik >= 0 ? veznik : i;
                if ((m = GMasa.Match(rec, i)).Success)
                {
                    if (x.Kola.Count > 0) x.Kola[x.Kola.Count - 1].MasaT = BrojMase(m.Groups["m"].Value); else masa = BrojMase(m.Groups["m"].Value);
                    i += m.Length;
                    if (x.Vrsta == VrstaZadatka.Manevra && manevraOd >= 0) manevraDo = i;
                    continue;
                }
                if ((m = GDodatak.Match(rec, i)).Success || (m = GTrajanje.Match(rec, i)).Success) { i = m.Index + m.Length; veznik = -1; continue; }
                if (x.Do != null && (m = GCarinarnica.Match(rec, i)).Success) { x.CarinaMesto = Izvorno(m.Groups["c"].Index, m.Groups["c"].Index + m.Groups["c"].Length); i += m.Length; continue; }
                // „do Beograd ranžirne (20 Ea tov. ID 1806, raspustiti na 3. kolosek)“: posao u krajnjoj stanici, ali ne piše čiji je.
                if (x.Vrsta == VrstaZadatka.Prevoz && x.Do != null && (m = GRaspusta.Match(rec, i)).Success)
                {
                    nova(i);
                    x.Vrsta = VrstaZadatka.Manevra;
                    x.Provera = "Raspuštanje kola je upisano kao manevra ove lokomotive posle dolaska. Ako to radi stanica ili druga lokomotiva, označiti kao napomenu.";
                    KolaTeksta deo = Kola(rec.Substring(0, m.Groups["k"].Index + m.Groups["k"].Length), m.Groups["k"].Index, x.Vrsta, out kraj);
                    if (deo != null) x.Kola.Add(deo);
                    // Program ovo piše u svom tekstu, pa mora da može i da se zalepi nazad.
                    string gde = Izvorno(m.Groups["g"].Index, m.Groups["g"].Index + m.Groups["g"].Length);
                    x.Manevra = "raspuštanje" + (deo == null ? "" : " " + string.Join(" ", new[] { deo.Broj.HasValue ? deo.Broj.ToString() : "x", deo.Serija, deo.TovPraz ? "tov/praz." : deo.Tovareno == null ? null : deo.Tovareno.Value ? "tov." : "praz.", deo.Brojevi.Count == 0 ? null : "(ID " + string.Join("/", deo.Brojevi) + ")" }.Where(q => q != null))) + (gde.Length == 0 ? "" : " " + gde);
                    i += m.Length; veznik = -1; continue;
                }
                if ((m = Carina.Match(rec, i)).Success) { x.Carina = true; i += m.Length; continue; }
                if ((m = NaPoziv.Match(rec, i)).Success) { x.NaPoziv = true; i += m.Length; continue; }
                if ((m = PoPotrebi.Match(rec, i)).Success) { if (x.Vrsta != null) nova(start); x.PoPotrebi = true; i += m.Length; veznik = -1; continue; }
                if ((m = GPrevozeJe.Match(rec, i)).Success)
                {
                    if (x.Vrsta != null) nova(start);
                    x.PreveziSe = true;
                    x.Loks.AddRange(Lokomotive(m.Groups["l"].Value, UlogaLok.Vucna));
                    i += m.Length; veznik = -1; continue;
                }
                if ((m = GDolazi.Match(rec, i)).Success) { if (x.Vrsta != null) nova(start); x.Vrsta = VrstaZadatka.Rezi; dolazi = x; i += m.Length; veznik = -1; continue; }
                if ((m = GRezi.Match(rec, i)).Success) { if (x.Vrsta != null) nova(start); x.Vrsta = VrstaZadatka.Rezi; i += m.Length; veznik = -1; continue; }
                if ((m = GZajedno.Match(rec, i)).Success)
                {
                    if (x.Vrsta != null && x.Do != null) nova(start);
                    x.Loks.AddRange(Lokomotive(m.Groups["l"].Value, UlogaLok.Druga));
                    i += m.Length; veznik = -1; continue;
                }
                if ((m = GPrevoz.Match(rec, i)).Success) { if (x.Vrsta != null) nova(start); x.Vrsta = VrstaZadatka.Prevoz; i += m.Length; veznik = -1; continue; }
                if ((m = GVrsta.Match(rec, i)).Success)
                {
                    if (x.Vrsta != null && (x.Vrsta != VrstaZadatka.Manevra || manevraOd >= 0)) nova(start);
                    x.Vrsta = VrstaZadatka.Manevra;
                    manevraOd = i; i += m.Length; manevraDo = i; veznik = -1; continue;
                }
                if ((m = GRadi.Match(rec, i)).Success) { if (x.Vrsta != null) nova(start); x.Vrsta = VrstaZadatka.Manevra; i += m.Length; veznik = -1; continue; }
                if ((m = GRasprema.Match(rec, i)).Success && m.Length > 0) { if (x.Vrsta != null) nova(start); x.Vrsta = VrstaZadatka.Rasprema; i += m.Length; veznik = -1; continue; }
                if (x.Vrsta == VrstaZadatka.Manevra && (m = GKolosek.Match(rec, i)).Success) { i += m.Length; manevraDo = i; if (manevraOd < 0) manevraOd = m.Index; continue; }
                if ((m = GUSt.Match(rec, i)).Success && (st = Stanica(i + m.Length, b, out kraj)) != null)
                {
                    if (x.Vrsta != null && (x.Do != null || x.Iz != null || x.Vrsta == VrstaZadatka.Prevoz || x.Vrsta == VrstaZadatka.Rezi)) nova(start);
                    x.Iz = st; i = kraj; veznik = -1; continue;
                }
                if ((m = GIz.Match(rec, i)).Success && (st = Stanica(i + m.Length, b, out kraj)) != null)
                {
                    if (x.Vrsta != null && (x.Do != null || x.Iz != null || x.Vrsta == VrstaZadatka.Manevra || x.Vrsta == VrstaZadatka.Rasprema)) nova(start);
                    x.Iz = st; i = kraj; veznik = -1; continue;
                }
                if ((m = GDoVremena.Match(rec, i)).Success && x.Vrsta != VrstaZadatka.Prevoz && x.Vrsta != VrstaZadatka.Rezi && x.Vrsta != null && (v = Vreme(rec, i + m.Length, out kraj)) != null) { x.Kraj = v; i = kraj; continue; }
                if ((m = GDo.Match(rec, i)).Success && x.Do == null && (st = Stanica(i + m.Length, b, out kraj)) != null) { x.Do = st; i = kraj; continue; }
                if ((m = GVia.Match(rec, i)).Success && (st = Stanica(i + m.Length, b, out kraj)) != null) { x.Via = st; i = kraj; while (i < b && (s[i] == ' ' || s[i] == ')')) i++; continue; }
                if ((m = GSaKolima.Match(rec, i)).Success) { i += m.Length; continue; }
                KolaTeksta kola = Kola(rec, i, x.Vrsta, out kraj);
                if (kola != null)
                {
                    if (x.Vrsta == VrstaZadatka.Rezi && x.Do == null) x.Vrsta = VrstaZadatka.Prevoz;
                    KolaTeksta prethodna = x.Kola.LastOrDefault();
                    if (masa.HasValue && !kola.MasaT.HasValue) kola.MasaT = masa;
                    masa = null;
                    // „24 Ea 1.450 t tov. (ID 1584)“: masa stoji u sredini istih kola.
                    if (prethodna != null && prethodna.MasaT.HasValue && prethodna.Brojevi.Count == 0 && !kola.Broj.HasValue && kola.Serija == null)
                    {
                        prethodna.Brojevi = kola.Brojevi; prethodna.Deo = kola.Deo; prethodna.Tovareno = prethodna.Tovareno ?? kola.Tovareno; prethodna.TovPraz |= kola.TovPraz; prethodna.MasaT = kola.MasaT ?? prethodna.MasaT;
                    }
                    // „utovar x Ua praz. (ID 1571/1591) na IK „…“ (ID 1571/1591)“: isti ID napisan dva puta.
                    else if (kola.Broj.HasValue || kola.Serija != null || kola.Tovareno.HasValue || kola.TovPraz || kola.MasaT.HasValue || kola.Brojevi.Count == 0 || !kola.Brojevi.All(q => x.Kola.Any(kk => kk.Brojevi.Contains(q)))) x.Kola.Add(kola);
                    i = kraj;
                    if (x.Vrsta == VrstaZadatka.Manevra) { if (manevraOd < 0) manevraOd = start; manevraDo = kraj; }
                    continue;
                }
                if ((m = GPlus.Match(rec, i)).Success) { x.Loks.AddRange(Lokomotive(m.Groups["l"].Value, UlogaLok.PreveziSe)); i += m.Length; continue; }
                if ((m = GPolazak.Match(rec, i)).Success && (v = Vreme(rec, i + m.Length, out kraj)) != null && (x.Vrsta == null || x.Vrsta == VrstaZadatka.Rasprema || m.Value.Contains("polazak") || m.Value.Contains("krece")))
                {
                    if (x.Vrsta == VrstaZadatka.Rasprema) x.Kraj = v; else x.Polazak = v;
                    i = kraj; continue;
                }
                if ((m = Veznik.Match(rec, i)).Success) { if (veznik < 0) veznik = i; i += m.Length; continue; }
                // Neprepoznata reč.
                int w = i;
                if (s[i] == '(') { int z = rec.IndexOf(')', i); i = z < 0 ? b : z + 1; }
                else if (s[i] == '"') { int z = rec.IndexOf('"', i + 1); i = z < 0 ? i + 1 : z + 1; }
                else while (i < b && !char.IsWhiteSpace(s[i]) && s[i] != ',' && s[i] != ';' && s[i] != '(') i++;
                if (i == w) i++;
                if (veznik >= 0) { w = veznik; veznik = -1; }
                Ostatak pre = ostaci.LastOrDefault();
                if (pre != null && s.Substring(pre.Do, w - pre.Do).All(c => !char.IsLetterOrDigit(c))) pre.Do = i; else ostaci.Add(new Ostatak { Od = w, Do = i });
            }
            // „Iz Prahova je lok. 647-103 zajedno sa 23 Za praz. (ID 1600) do Zaječara“: izostavljeno je „prevlači“.
            if (x.Vrsta == null && x.PreveziSe && x.Do != null && x.Kola.Count > 0) { x.Vrsta = VrstaZadatka.Prevoz; x.Provera = "U rečenici ne piše „prevlači“. Pročitano je kao prevoz voza i ove lokomotive."; }
            zavrsi();
            if (dolazi != null && dolazi.Iz == null) dolazi.Iz = dolazi.Do;
            if (nadjene.Count == 0) { p.Stavke.Add(Stavka(p, rb, a, b, StanjeStavke.Neprepoznato)); return; }
            for (int k = 0; k < nadjene.Count; k++)
            {
                StavkaTeksta q = nadjene[k].Value, o = Stavka(p, rb, nadjene[k].Key, k + 1 < nadjene.Count ? nadjene[k + 1].Key : b, StanjeStavke.Prepoznato);
                q.Pasus = o.Pasus; q.Recenica = rb; q.Od = o.Od; q.Duzina = o.Duzina; q.Tekst = o.Tekst; q.Stanje = o.Stanje;
                q.Fali = Nepotpuna(q);
                if (q.Fali != null) q.Stanje = StanjeStavke.Neprepoznato;
                p.Stavke.Add(q);
            }
            foreach (Ostatak o in ostaci) if (s.Substring(o.Od, o.Do - o.Od).Any(char.IsLetterOrDigit)) p.Stavke.Add(Stavka(p, rb, o.Od, o.Do, StanjeStavke.Neprepoznato));
        }

        internal static string Nepotpuna(StavkaTeksta q)
        {
            bool voznja = q.Vrsta == VrstaZadatka.Prevoz || q.Vrsta == VrstaZadatka.Rezi;
            if (voznja && q.Do == null) return "Nije napisano do koje stanice ide.";
            // Bez poznate stanice „via“ voz se i dalje planira, a put bira program (poruka uz zadatak).
            foreach (MestoTeksta m in new[] { q.Iz, q.Do }) if (m != null && !m.ID.HasValue) return "Stanica „" + m.Tekst + "“ nije prepoznata.";
            return null;
        }

        // Najduži niz reči koji je stanica; kad nijedan nije, uzima se sve do prve reči koja ne može da bude deo naziva.
        private MestoTeksta Stanica(int od, int b, out int kraj)
        {
            var krajevi = new List<int>();
            int i = od, kratko = -1;
            kraj = od;
            while (i < b && krajevi.Count < 6)
            {
                while (i < b && char.IsWhiteSpace(s[i])) i++;
                int w = i;
                while (i < b && (char.IsLetterOrDigit(s[i]) || s[i] == '/' || s[i] == '#' || (s[i] == '-' && i > w))) i++;
                if (i == w) break;
                string rec = s.Substring(w, i - w);
                if (krajevi.Count == 0 && (Prekid.Contains(rec) || char.IsDigit(rec[0]))) return null;
                if (Prekid.Contains(rec) && kratko < 0) kratko = krajevi.Count;
                bool tacka = i < b && s[i] == '.';
                if (tacka && (Skracenice.Contains(rec) || rec.Length <= 4)) i++;
                krajevi.Add(i);
                if (i < b && s[i] == ' ' && i + 1 < b && s[i + 1] == '/') { i += 2; continue; }
                if (i < b && !char.IsWhiteSpace(s[i])) break;
                if (tacka && i < b && !(Skracenice.Contains(rec) || rec.Length <= 4)) break;
            }
            if (krajevi.Count == 0) return null;
            for (int k = krajevi.Count - 1; k >= 0; k--)
            {
                NalazStanice n = stanice.Nadji(t.S.Substring(od, krajevi[k] - od));
                if (!n.ID.HasValue || n.Priblizno) continue;
                kraj = krajevi[k];
                return new MestoTeksta { Tekst = Izvorno(od, kraj), Nalaz = n };
            }
            // Program ne pogađa: sličan naziv je predlog, a nepoznat ostaje neprepoznat.
            for (int k = (kratko > 0 ? kratko : krajevi.Count) - 1; k >= 0; k--)
            {
                NalazStanice n = stanice.Nadji(t.S.Substring(od, krajevi[k] - od));
                if (!n.ID.HasValue && k > 0) continue;
                if (!n.ID.HasValue) k = (kratko > 0 ? kratko : krajevi.Count) - 1;
                kraj = krajevi[k];
                return new MestoTeksta { Tekst = Izvorno(od, kraj), Nalaz = n };
            }
            return null;
        }

        private string Izvorno(int a, int b) { return Regex.Replace(izvor.Substring(t.Izvorno(a), t.IzvorniKraj(b) - t.Izvorno(a)), @"\s+", " ").Trim(' ', '.', ','); }

        // „1.450“, „1 450“, „1450“ i „1450,5“ su isti način pisanja: tačka i razmak odvajaju hiljade.
        internal static decimal? BrojMase(string s)
        {
            decimal d;
            s = Regex.Replace((s ?? "").Trim().ToLowerInvariant(), @"\s*t(?:ona?)?\.?$", "");
            if (!Regex.IsMatch(s, @"^(?:\d{1,2}[. ]\d{3}|\d{1,5})(?:,\d+)?$")) return null;
            return decimal.TryParse(s.Replace(".", "").Replace(" ", "").Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out d) && d > 0 ? d : (decimal?)null;
        }

        private KolaTeksta Kola(string rec, int i, string vrsta, out int kraj)
        {
            kraj = i;
            Match m = GKola.Match(rec, i);
            if (!m.Success || m.Length == 0) return null;
            Func<string, bool> ima = g => m.Groups[g].Success;
            bool tov = ima("t0") || ima("t1"), radnja = vrsta == VrstaZadatka.Prevoz || vrsta == VrstaZadatka.Manevra || vrsta == VrstaZadatka.Rezi;
            if (!tov && !ima("i") && !(radnja && ima("n") && (ima("ser") || ima("k"))) && !(radnja && ima("k") && !ima("ser"))) return null;
            // Bez broja kola serija je samo kratka oznaka, da obična reč ne postane serija.
            if (!ima("n") && ima("ser") && m.Groups["ser"].Value.Split('/').Any(x => x.Trim().Length > 4)) return null;
            var k = new KolaTeksta { Tekst = Izvorno(m.Index, m.Index + m.Length) };
            int n;
            if (int.TryParse(m.Groups["n"].Value, out n)) k.Broj = n;
            if (ima("ser")) k.Serija = Regex.Replace(t.Latinica.Substring(m.Groups["ser"].Index, m.Groups["ser"].Length), @"\s+", "");
            if (k.Serija != null) k.Serija = string.Join("/", k.Serija.Split('/').Select(x => x.Length <= 3 ? char.ToUpperInvariant(x[0]) + x.Substring(1).ToLowerInvariant() : x));
            string t1 = ima("t0") ? m.Groups["t0"].Value : ima("t1") ? m.Groups["t1"].Value : null, t2 = ima("t2") ? m.Groups["t2"].Value : null;
            k.TovPraz = t2 != null && t1 != t2;
            if (t1 != null && !k.TovPraz) k.Tovareno = t1 == "tov";
            string id = m.Groups["id"].Value;
            Match uz = MasaUzID.Match(id);
            if (uz.Success) { k.MasaT = BrojMase(uz.Groups["m"].Value); id = id.Remove(uz.Index, uz.Length); }
            Match podeljen = Regex.Match(id, @"deo\s*(\d+)\s*/\s*(\d+)");
            if (podeljen.Success) k.Deo = podeljen.Groups[1].Value + "/" + podeljen.Groups[2].Value;
            if (ima("i")) k.Brojevi = Regex.Matches(Regex.Replace(id, @"deo\s*\d+\s*/\s*\d+", ""), @"\d+").Cast<Match>().Select(q => q.Value).ToList();
            kraj = m.Index + m.Value.TrimEnd().Length;
            return k;
        }

        private VremeTeksta Vreme(string rec, int i, out int kraj)
        {
            kraj = i;
            Match m = GVreme.Match(rec, i);
            if (!m.Success || m.Value.Trim().Length == 0) return null;
            Func<string, bool> ima = g => m.Groups[g].Success;
            var v = new VremeTeksta { Tekst = Izvorno(m.Index, m.Index + m.Length) };
            string dan = m.Groups["dan"].Value, deo = m.Groups["deo"].Value;
            if (ima("d")) { v.Dan = int.Parse(m.Groups["d"].Value); v.Mesec = int.Parse(m.Groups["mes"].Value); if (v.Mesec < 1 || v.Mesec > 12 || v.Dan < 1 || v.Dan > 31) return null; }
            if (dan == "danas" || dan == "veceras") v.Dana = 0; else if (dan.StartsWith("sutra")) v.Dana = 1; else if (dan == "prekosutra") v.Dana = 2;
            v.Vece = dan == "veceras" || deo.StartsWith("uvec") || deo == "vece";
            v.Podne = deo.EndsWith("podne");
            v.Ponoc = deo.EndsWith("ponoc");
            v.Jutro = deo.StartsWith("ujutr");
            if (ima("h"))
            {
                int h = int.Parse(m.Groups["h"].Value), min = ima("m") ? int.Parse(m.Groups["m"].Value) : 0;
                if (h > 24 || min > 59) return null;
                v.Minuta = h * 60 + min;
            }
            kraj = m.Index + m.Value.TrimEnd().Length;
            return v;
        }
    }
}
