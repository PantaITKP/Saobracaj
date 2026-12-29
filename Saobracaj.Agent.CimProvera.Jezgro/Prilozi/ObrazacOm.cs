using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Saobracaj.Common.Text;

namespace Saobracaj.Agent.CimProvera.Prilozi
{
    /// <summary>v3.8.4 (A2, N113): podaci obrasca „ZAHTEV ZA OM BROJ“ / „ODGOVOR NA ZAHTEV ZA OM BROJ“ (IŽS, vozovi sa opasnom robom).</summary>
    internal sealed class ObrazacOm
    {
        public string Prevoznik { get; set; } = "";
        public string Polazna { get; set; } = "";
        public string Uputna { get; set; } = "";
        public string Posiljalac { get; set; } = "";
        public string Primalac { get; set; } = "";
        public string Voz { get; set; } = "";
        public DateTime? Datum { get; set; }
        /// <summary>Odobren OM broj „4794/26“ (oblik kao u najavi, v3.8.5); prazno dok glavni dispečer nije odgovorio.</summary>
        public string OmBroj { get; set; } = "";
        public List<KolaOm> Kola { get; set; } = new List<KolaOm>();
        public string Opis() => (OmBroj.Length > 0 ? "odgovor na zahtev za OM broj (OM " + OmBroj + ")" : "zahtev za OM broj") + (Kola.Count > 0 ? ", " + Kola.Count + " kola" : "")
                                + (Polazna.Length > 0 || Uputna.Length > 0 ? ", " + Polazna + " – " + Uputna : "") + " – nije spisak kola";
    }

    internal sealed class KolaOm
    {
        public string Broj { get; set; } = "";
        /// <summary>„Kemler/UN“ (23/1965).</summary>
        public string Rid { get; set; } = "";
        public double? NetoT { get; set; }
    }

    /// <summary>
    /// v3.8.4 (A2, N113 – UID 5318 „4794.xlsx“, prazan naslov, pročitan kao CIT 23 i zamenio teretnicu posla 5813): obrazac za OM broj se prepoznaje po SADRŽAJU
    /// (ćirilica i latinica), bez obzira na ime fajla i naslov maila. Nikad nije CIT 23 i nikad ne menja sastav ni mase teretnice (#67).
    /// </summary>
    internal static class ObrazacOmCitac
    {
        // „ЗАХТЕВ ПРЕВОЗНИКА ЗА "ОМ БРОЈ"“, „ОДГОВОР ИЖС А.Д. НА ЗАХТЕВ ПРЕВОЗНИКА ЗА "ОМ БРОЈ"“, „ЗАХТЕВ ЗА ОМ БРОЈ“; između reči najviše tri reči (prevoznik)
        private static readonly Regex Naslov = new Regex(@"(?<![a-z])(?:zahtev|odgovor)\w*(?:\s+[a-z.]+){0,6}?\s+za\s+om\s+broj", RegexOptions.Compiled);
        private static readonly Regex Natpis = new Regex(@"odobreni\s+om\s+broj|ukupna\s+neto\s+masa\s+opasne\s+robe\s+u\s+vozu|naziv\s+(?:polazne|uputne)\s+stanice\s+na\s+mrezi", RegexOptions.Compiled);
        private static readonly Regex Om = new Regex(@"(?i)(?<![\p{L}\d])(?:OM|ОМ)?\s*(\d{3,5})\s*/\s*((?:20)?\d{2})(?!\d)", RegexOptions.Compiled);
        /// <summary>v3.8.5 (A2, UID 5747): samo broj („4829“), bez godine.</summary>
        private static readonly Regex OmBezGodine = new Regex(@"(?i)^\s*(?:OM|ОМ)?\s*(\d{3,5})\s*/?\s*$", RegexOptions.Compiled);

        /// <summary>
        /// v3.8.5 (A2): OM broj u obliku kao u najavi – „4829/26“. Bez godine u polju godina je iz datuma davanja; bez njega ostaje samo broj. Prazan obrazac („ОМ       /2026“) = prazno. Čista funkcija.
        /// </summary>
        internal static string OblikOm(string polje, DateTime? davanje)
        {
            var m = Om.Match(polje ?? "");
            if (m.Success) return m.Groups[1].Value + "/" + m.Groups[2].Value.Substring(m.Groups[2].Value.Length - 2);
            m = OmBezGodine.Match(Regex.Replace(polje ?? "", @"(?<=\d)[.,]0+\s*$", ""));
            if (!m.Success) return "";
            return m.Groups[1].Value + (davanje.HasValue ? "/" + davanje.Value.ToString("yy", CultureInfo.InvariantCulture) : "");
        }

        /// <summary>Latinični ključ (ćirilica preslovljena, bez dijakritika i navodnika).</summary>
        internal static string Kljuc(string s) => TekstUtil.Kljuc(s ?? "");

        /// <summary>Tekst (strana ili tabela) je obrazac za OM broj: naslov obrasca i bar jedan njegov natpis.</summary>
        internal static bool JeObrazac(string tekst)
        {
            if (string.IsNullOrWhiteSpace(tekst) || tekst.IndexOf("om", StringComparison.OrdinalIgnoreCase) < 0 && tekst.IndexOf("ом", StringComparison.OrdinalIgnoreCase) < 0) return false;
            var t = Kljuc(tekst);
            return Naslov.IsMatch(t) && Natpis.IsMatch(t);
        }

        /// <summary>Obrazac iz redova tabele; null kada to nije obrazac za OM broj.</summary>
        internal static ObrazacOm Procitaj(List<string[]> redovi)
        {
            if (redovi == null || !JeObrazac(string.Join("\n", redovi.Select(r => string.Join(" ", r.Where(c => !string.IsNullOrWhiteSpace(c))))))) return null;
            var o = new ObrazacOm();
            string Posle(string[] r, int i) => r.Skip(i + 1).Select(c => (c ?? "").Trim()).FirstOrDefault(c => c.Length > 0) ?? "";
            int kBroj = -1, kKemler = -1, kUn = -1, kNeto = -1; string omPolje = ""; DateTime? davanje = null;
            for (int ri = 0; ri < redovi.Count; ri++)
            {
                var r = redovi[ri];
                for (int i = 0; i < r.Length; i++)
                {
                    var k = Kljuc(r[i]);
                    if (k.Length == 0) continue;
                    if (o.Prevoznik.Length == 0 && k.StartsWith("naziv prevoznika", StringComparison.Ordinal)) o.Prevoznik = Posle(r, i);
                    else if (o.Polazna.Length == 0 && k.StartsWith("naziv polazne stanice", StringComparison.Ordinal)) o.Polazna = Posle(r, i);
                    else if (o.Uputna.Length == 0 && k.StartsWith("naziv uputne stanice", StringComparison.Ordinal)) o.Uputna = Posle(r, i);
                    else if (o.Posiljalac.Length == 0 && k.StartsWith("naziv posiljaoca", StringComparison.Ordinal)) o.Posiljalac = Posle(r, i);
                    else if (o.Primalac.Length == 0 && k.StartsWith("naziv primaoca", StringComparison.Ordinal)) o.Primalac = Posle(r, i);
                    else if (o.Voz.Length == 0 && Regex.IsMatch(k, @"^broj voza\b") && ri + 1 < redovi.Count && i < redovi[ri + 1].Length) o.Voz = (redovi[ri + 1][i] ?? "").Trim();
                    else if (o.Datum == null && Regex.IsMatch(k, @"^datum (ulaska|polaska)\b") && ri + 1 < redovi.Count && i < redovi[ri + 1].Length) o.Datum = Dan(redovi[ri + 1][i]);
                    else if (omPolje.Length == 0 && Regex.IsMatch(k, @"^odobreni om broj")) omPolje = Posle(r, i);
                    else if (davanje == null && Regex.IsMatch(k, @"^datum davanja\b")) davanje = Dan(Posle(r, i));
                    if (k.StartsWith("jedinstveni broj kola", StringComparison.Ordinal)) kBroj = i;
                    else if (k.StartsWith("broj za oznacavanje opasnosti", StringComparison.Ordinal)) kKemler = i;
                    else if (Regex.IsMatch(k, @"^un broj")) kUn = i;
                    else if (k.StartsWith("neto masa opas", StringComparison.Ordinal)) kNeto = i;
                }
                if (kBroj < 0) continue;
                string C(int i) => i >= 0 && i < r.Length ? (r[i] ?? "").Trim() : "";
                var b = Regex.Replace(C(kBroj), @"\D", "");
                if (b.Length != 12 || o.Kola.Any(x => x.Broj == b)) continue;
                var un = Regex.Match(C(kUn), @"(?<!\d)\d{4}(?!\d)").Value; var kem = Regex.Match(C(kKemler), @"(?<!\d)X?\d{2,3}(?!\d)").Value;
                o.Kola.Add(new KolaOm
                {
                    Broj = b, Rid = un.Length == 0 ? "" : (kem.Length > 0 ? kem + "/" : "") + un,
                    NetoT = double.TryParse(C(kNeto).Replace(",", "."), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && n > 0 ? n : (double?)null,
                });
            }
            o.OmBroj = OblikOm(omPolje, davanje ?? o.Datum);
            return o;
        }

        /// <summary>Obrazac iz teksta strane PDF-a: natpis i vrednost u istom redu, kola po obrascu 12 cifara + Kemler + UN + neto (t).</summary>
        internal static ObrazacOm IzTeksta(string tekst)
        {
            var o = new ObrazacOm(); string omPolje = ""; DateTime? davanje = null;
            foreach (var red in (tekst ?? "").Replace("\r", "").Split('\n'))
            {
                string Iza(string natpis) { var m = Regex.Match(Kljuc(red), natpis); if (!m.Success) return ""; var reci = Regex.Split(red.Trim(), @"\s+"); var n = Regex.Matches(m.Value.Trim(), @"\s+").Count + 1; return n < reci.Length ? string.Join(" ", reci.Skip(n)).Trim(' ', ':', '-') : ""; }
                if (o.Polazna.Length == 0) o.Polazna = Iza(@"^naziv polazne stanice( na mrezi( izs)?)?");
                if (o.Uputna.Length == 0) o.Uputna = Iza(@"^naziv uputne stanice( na mrezi( izs)?)?");
                if (o.Posiljalac.Length == 0) o.Posiljalac = Iza(@"^naziv posiljaoca( robe)?");
                if (o.Primalac.Length == 0) o.Primalac = Iza(@"^naziv primaoca( robe)?");
                if (omPolje.Length == 0 && Regex.IsMatch(Kljuc(red), @"odobreni om broj")) omPolje = Om.Match(red) is Match mo && mo.Success ? mo.Value : Regex.Match(red, @"(?<![\d/])\d{3,5}\s*$").Value;
                if (davanje == null && Regex.IsMatch(Kljuc(red), @"datum davanja")) davanje = Dan(red);
                var mk = Regex.Match(red, @"(?<!\d)((?:\d[ -]?){11}\d)(?!\d)(.*)$");
                if (!mk.Success) continue;
                var b = Regex.Replace(mk.Groups[1].Value, @"\D", "");
                if (o.Kola.Any(k => k.Broj == b)) continue;
                var ku = Regex.Match(mk.Groups[2].Value, @"(?<!\d)(X?\d{2,3})\s*[/ ]\s*(?:UN\s*)?(\d{4})(?!\d)(?:\D*?\s(\d{1,2}[.,]\d{1,3})(?![\d.,]))?");
                o.Kola.Add(new KolaOm { Broj = b, Rid = ku.Success ? ku.Groups[1].Value + "/" + ku.Groups[2].Value : "",
                    NetoT = double.TryParse(ku.Groups[3].Value.Replace(",", "."), NumberStyles.Float, CultureInfo.InvariantCulture, out var nt) && nt > 0 ? nt : (double?)null });
            }
            o.OmBroj = OblikOm(omPolje, davanje);
            return o;
        }

        internal static DateTime? Dan(string s)
        {
            // v3.8.5 (A2): Excel serijski datum (46385 = 29.12.2026.)
            if (double.TryParse((s ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var oa) && oa >= 40000 && oa < 60000) return DateTime.FromOADate(oa).Date;
            var m = Regex.Match(s ?? "", @"(?<!\d)(\d{1,2})[./](\d{1,2})[./](20\d{2})");
            if (m.Success && DateTime.TryParseExact(m.Groups[1].Value + "." + m.Groups[2].Value + "." + m.Groups[3].Value, "d.M.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return d;
            return DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d2) && d2.Year > 2000 ? d2.Date : (DateTime?)null;
        }
    }
}
