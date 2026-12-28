using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Saobracaj.Agent.CimProvera.Citanje
{
    /// <summary>v3.8.4 (B2): podaci bezbednosnog lista (SDS) – odeljak 1, zaglavlje i odeljak 14.</summary>
    internal sealed class SdsPodaci
    {
        public string Proizvod { get; set; } = "";
        public string Dobavljac { get; set; } = "";
        /// <summary>UN broj iz odeljka 14 (red RID kada su vrste prevoza razdvojene); prazno = nije pročitan ili proizvod nije opasan za prevoz.</summary>
        public string Un { get; set; } = "";
        /// <summary>Svi različiti UN brojevi odeljka 14.</summary>
        public List<string> SviUn { get; set; } = new List<string>();
        public string Klasa { get; set; } = "";
        public string GrupaPakovanja { get; set; } = "";
        /// <summary>Datum revizije yyyy-MM-dd.</summary>
        public string Revizija { get; set; } = "";
        public string Verzija { get; set; } = "";
        public string Jezik { get; set; } = "";
        /// <summary>Broj različitih naslova odeljaka (1–16).</summary>
        public int Odeljaka { get; set; }
        public double Pouzdanost { get; set; }
        public bool Siguran => Pouzdanost >= 0.80 && Un.Length == 4;
        public string Opis() => "bezbednosni list (SDS)" + (Proizvod.Length > 0 ? " " + Proizvod : "") + (Un.Length > 0 ? ", UN " + Un : ", UN nije pročitan")
                                + (Klasa.Length > 0 ? ", klasa " + Klasa : "") + (GrupaPakovanja.Length > 0 ? ", PG " + GrupaPakovanja : "")
                                + (Verzija.Length > 0 ? ", v. " + Verzija : "") + (Revizija.Length > 0 ? ", rev. " + Revizija : "") + (Dobavljac.Length > 0 ? ", " + Dobavljac : "")
                                + (Siguran ? "" : " – nesigurno, proveriti");
    }

    /// <summary>
    /// v3.8.4 (B1, B2): bezbednosni list (Safety Data Sheet). Odlučuju naslov dokumenta i struktura od 16 odeljaka, nikad ime fajla; dokument koji SDS samo pominje
    /// (sertifikat UID 3603 „Safety data sheet of the product, vers. 3.1“, opšti uslovi UID 984) nema odeljak 1 ispod naslova i nije SDS.
    /// </summary>
    internal static class SdsCitac
    {
        internal const int MinOdeljaka = 8;

        private static readonly (string jezik, Regex re)[] Naslovi =
        {
            ("en", new Regex(@"(?:material\s+)?safety\s+data\s+sheet|(?<![a-z])m?sds(?![a-z])")),
            ("sr", new Regex(@"bezb(?:j)?ednosni\s+list|(?:sigurnosno|bezb(?:j)?ednosno)\s*-?\s*tehnicki\s+list")),
            ("de", new Regex(@"sicherheitsdatenblatt")),
            ("pl", new Regex(@"karta\s+charakterystyki")),
            ("hu", new Regex(@"biztonsagi\s+adatlap")),
            ("ro", new Regex(@"fisa\s+(?:cu\s+)?(?:de\s+)?date(?:le)?\s+de\s+securitate")),
            ("bg", new Regex(@"informacionen\s+list\s+za\s+bezopasnost")),
            ("it", new Regex(@"scheda\s+(?:(?:di|dei)\s+dati\s+)?di\s+sicurezza")),
            ("tr", new Regex(@"guvenlik\s+bilgi\s+formu")),
        };

        private const string RecOdeljak = @"(?:section|odeljak|odjeljak|poglavlje|abschnitt|sekcja|szakasz|sectiunea|sectiune|razdel|sezione|bolum|kisim)";
        private static readonly Regex Odeljak = new Regex(@"^\s*(?:(?:" + RecOdeljak + @"\s*(?<n>\d{1,2})\s*[.:)\-]*(?:\s+\p{L}|\s*$))|(?:(?<n>\d{1,2})\s*[.:)]\s*(?:" + RecOdeljak + @"\b.*|\p{L}{3}.*)))", RegexOptions.Compiled);

        private const string Datum = @"(?<d>\d{4}-\d{2}-\d{2}|\d{1,2}\s?[./-]\s?\d{1,2}\s?[./-]\s?\d{4}|\d{4}\s?\.\s?\d{1,2}\s?\.\s?\d{1,2}|\d{1,2}[ .-]+[a-z]{3,9}[ .,-]+\d{4})";
        private static readonly Regex Revizija = new Regex(
            @"(?:revision\s+date|date\s+of\s+(?:last\s+)?revision|date\s*/\s*revised|revised(?:\s+on)?|datum\s+(?:poslednje\s+)?(?:revizije|izmene|izmjene)|revidirano|uberarbeitet\s+am|uberarbeitungsdatum|uberarbeitet"
            + @"|data\s+(?:ostatniej\s+)?(?:aktualizacji|rewizji)|felulvizsgalat\w*(?:\s+(?:datuma|kelte))?|data\s+(?:ultimei\s+)?revizi(?:ei|uirii)|data\s+na\s+(?:poslednata\s+)?(?:reviziya|reviziq|revizija|preglejdane|redakciya)"
            + @"|data\s+(?:di\s+)?revisione|(?:revizyon|yeniden\s+duzenleme)\s+tarihi|revision|revizija)\s*(?:no\.?\s*)?[:\s]{1,60}" + Datum, RegexOptions.Compiled);
        private static readonly Regex Izdanje = new Regex(
            @"(?:issue\s+date|date\s+of\s+(?:issue|preparation)|issued(?:\s+on)?|version\s+date|datum\s+(?:izdavanja|izrade)|ausgabedatum|erstellt\s+am|data\s+(?:wydania|sporzadzenia)|kiallitas\s+(?:datuma|kelte)|data\s+(?:emiterii|elaborarii|intocmirii)"
            + @"|data\s+na\s+izdavane|data\s+di\s+emissione|(?:hazirlama|yayin)\s+tarihi)\s*[:\s]{1,60}" + Datum, RegexOptions.Compiled);
        private static readonly Regex Verzija = new Regex(@"(?<![a-z])(?:version|verzija|wersja|verzio\w*|versiunea|versiune|versiya|versija|versione|versiyon|surum)\s*(?:no|nr|br|number|numer|szama?)?\.?\s*[:/]?\s*(?<v>\d{1,3}(?:[.,]\d{1,2})?)(?![\d./]\d)", RegexOptions.Compiled);

        private const string NatpisProizvoda = @"product\s+name|trade\s+name|commercial\s+name|product|trgovacko\s+ime|trgovacki\s+naziv|naziv\s+proizvoda|ime\s+proizvoda|handelsname|produktname|bezeichnung\s+des\s+(?:stoffs|gemischs|produkts)"
            + @"|nazwa\s+handlowa|nazwa\s+(?:produktu|substancji)|termek(?:\s*nev|\s+neve|\s+megnevezese)|kereskedelmi\s+nev|a\s+keverek\s+neve|denumirea?\s+(?:comerciala|produsului)|nume(?:le)?\s+(?:comercial|produs\w*)"
            + @"|targovsko\s+(?:ime|naimenovanie)|naimenovanie\s+na\s+produkta|ime\s+na\s+produkta|nome\s+commerciale|nome\s+(?:del\s+)?prodotto|denominazione(?:\s+commerciale)?|urun\s+(?:adi|ismi)|ticari\s+(?:adi?|unvan\w*)|substance\s+name|product\s+identifier";
        private static readonly Regex Proizvod = new Regex(@"^\s*(?:1\s?\.\s?1\s?\.?\s*)?(?<l>" + NatpisProizvoda + @")\b[^:]{0,30}?(?<dt>:|$)", RegexOptions.Compiled);
        private const string NatpisDobavljaca = @"company(?:\s+(?:identification|name))?|supplier|manufacturer|producer|dobavljac|proizvodjac|proizvodac|snabdevac|firma|naziv\s+firme|lieferant|hersteller(?:\s*/\s*lieferant)?|dostawca|producent"
            + @"|szallito|gyarto|forgalmazo|furnizor|producator|dostavcik|dostavchik|proizvoditel|fornitore|produttore|societa|ragione\s+sociale|tedarikci|uretici|imalatci|firma\s+(?:adi|unvani)";
        private static readonly Regex Dobavljac = new Regex(@"^\s*(?:" + NatpisDobavljaca + @")\b[^:]{0,40}?:", RegexOptions.Compiled);

        /// <summary>Slova bez dijakritika, ćirilica u latinicu, mala slova – red po red, interpunkcija ostaje.</summary>
        internal static string Savij(string s)
        {
            var sb = new StringBuilder((s ?? "").Length + 16);
            foreach (var ch0 in (s ?? "").Normalize(NormalizationForm.FormD))
            {
                if (CharUnicodeInfo.GetUnicodeCategory(ch0) == UnicodeCategory.NonSpacingMark) continue;
                var ch = char.ToLowerInvariant(ch0);
                int i = Cir.IndexOf(ch);
                if (i >= 0) sb.Append(Lat[i]);
                else if (ch == 'ł') sb.Append('l');
                else if (ch == 'đ') sb.Append("dj");
                else if (ch == 'ı') sb.Append('i');
                else if (ch == 'ß') sb.Append("ss");
                else if (ch == '\u00A0' || ch == '\u2009' || ch == '\u202F') sb.Append(' ');
                else if (ch == '–' || ch == '—' || ch == '\u2011') sb.Append('-');
                else sb.Append(ch);
            }
            return sb.ToString();
        }

        private const string Cir = "абвгдђежзијклљмнњопрстћуфхцчџшщъыьэюяѝ";
        private static readonly string[] Lat = { "a", "b", "v", "g", "d", "dj", "e", "z", "z", "i", "j", "k", "l", "lj", "m", "n", "nj", "o", "p", "r", "s", "t", "c", "u", "f", "h", "c", "c", "dz", "s", "st", "a", "y", "", "e", "ju", "ja", "i" };

        private static List<string> Redovi(string t) => (t ?? "").Replace("\r", "").Split('\n').ToList();

        /// <summary>Brojevi odeljaka (1–16) čiji je naslov na početku reda.</summary>
        internal static List<int> BrojeviOdeljaka(string savijen) =>
            Redovi(savijen).Select(r => Odeljak.Match(r)).Where(m => m.Success).Select(m => int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture)).Where(n => n >= 1 && n <= 16).ToList();

        private static string JezikNaslova(string t) => Naslovi.Select(n => (n.jezik, m: n.re.Match(t))).Where(x => x.m.Success).OrderBy(x => x.m.Index).Select(x => x.jezik).FirstOrDefault();

        /// <summary>Prva strana SDS-a: naslov dokumenta u prvih 12 redova i odeljak 1 na istoj strani (rastućih odeljaka, počev od 1).</summary>
        internal static bool Pocetak(string tekst)
        {
            var t = Savij(tekst);
            var red = Redovi(t).Where(x => x.Trim().Length > 0).ToList();
            // naslov je sam u redu ili na njegovom početku („SAFETY DATA SHEET (SDS)“, „BASF Safety data sheet according to …“) – ne u rečenici
            var prviOdeljak = red.FindIndex(x => Odeljak.IsMatch(x)); if (prviOdeljak < 0) return false;
            var naslov = red.Take(Math.Min(12, prviOdeljak)).Any(x => Naslovi.Any(n => n.re.Match(x) is Match m && m.Success && m.Index <= 40 && !Regex.IsMatch(x.Substring(m.Index + m.Length), @"^\s*(?:of\s+the\s+product|see|za\s+proizvod\s+je)")));
            if (!naslov) return false;
            var od = BrojeviOdeljaka(t);
            return od.Count > 0 && od[0] == 1;
        }

        /// <summary>Strana nosi naslov SDS-a ili naslov nekog odeljka – nastavak započetog SDS-a.</summary>
        private static bool Nastavak(string savijen) => JezikNaslova(string.Join("\n", Redovi(savijen).Where(x => x.Trim().Length > 0).Take(12))) != null || BrojeviOdeljaka(savijen).Any(n => n > 1);

        /// <summary>
        /// SDS-ovi u jednom prilogu: strane [od, do] (redni broj u listi) i podaci. <paramref name="drugi"/>: strana je sigurno drugi dokument (tovarni list, spisak,
        /// carinski) – tu se SDS završava. Posle odeljka 16 strana pripada SDS-u samo sa njegovim naslovom (prilozi „exposure scenario“).
        /// </summary>
        internal static List<(int od, int @do, SdsPodaci sds)> Izdvoji(IList<string> strane, Func<int, bool> drugi = null)
        {
            var rez = new List<(int, int, SdsPodaci)>();
            for (int i = 0; i < strane.Count; i++)
            {
                if (!Pocetak(strane[i])) continue;
                int j = i, poslednji = BrojeviOdeljaka(Savij(strane[i])).DefaultIfEmpty(1).Max();
                while (j + 1 < strane.Count && !Pocetak(strane[j + 1]) && !(drugi?.Invoke(j + 1) ?? false))
                {
                    var s = Savij(strane[j + 1]);
                    if (poslednji >= 16 && !Nastavak(s)) break;
                    j++;
                    foreach (var n in BrojeviOdeljaka(s)) if (n > poslednji && n <= poslednji + 3) poslednji = n;
                }
                var p = Procitaj(strane.Skip(i).Take(j - i + 1).ToList());
                if (p != null) { rez.Add((i, j, p)); i = j; }
            }
            return rez;
        }

        /// <summary>Podaci jednog SDS-a (sve njegove strane); null = nema strukturu SDS-a.</summary>
        internal static SdsPodaci Procitaj(IList<string> strane)
        {
            var original = string.Join("\n", strane);
            var savijen = Savij(original);
            // odeljci po redu (rastući niz od 1)
            var od = new List<int>();
            foreach (var n in BrojeviOdeljaka(savijen)) if (n == (od.Count == 0 ? 1 : od.Last() + 1) || (od.Count > 0 && n > od.Last() && n <= od.Last() + 3)) od.Add(n);
            if (od.Count == 0 || od[0] != 1) return null;
            var p = new SdsPodaci { Odeljaka = od.Count, Jezik = JezikNaslova(savijen) ?? "" };
            if (p.Odeljaka < 3) return null;   // samo pominjanje

            // zaglavlje i odeljak 1
            var rs = Redovi(savijen); var ro = Redovi(original);
            int kraj1 = rs.FindIndex(x => Odeljak.Match(x) is Match m && m.Success && m.Groups["n"].Value == "2");
            if (kraj1 < 0) kraj1 = Math.Min(rs.Count, 120);
            p.Proizvod = Vrednost(rs, ro, kraj1, Proizvod, new[] { "product name", "trade name", "trgov", "naziv pro", "handelsname", "nazwa handlowa", "termek", "kereskedelmi", "denumire", "targovsko", "nome", "urun", "ticari" });
            p.Dobavljac = Vrednost(rs, ro, kraj1, Dobavljac, new[] { "company", "supplier" });
            var pocetak = string.Join("\n", rs.Take(Math.Max(kraj1, Math.Min(rs.Count, 60))));
            p.Revizija = NadjiDatum(Revizija, pocetak) ?? NadjiDatum(Izdanje, pocetak) ?? NadjiDatum(Revizija, savijen) ?? "";
            var v = Verzija.Match(pocetak); if (!v.Success) v = Verzija.Match(savijen);
            if (v.Success) p.Verzija = v.Groups["v"].Value.Replace(',', '.');

            // odeljak 14
            int o14 = rs.FindIndex(kraj1 < rs.Count ? kraj1 : 0, x => Odeljak.Match(x) is Match m && m.Success && m.Groups["n"].Value == "14" && !Regex.IsMatch(x, @"^\s*14\s?\.\s?\d"));
            if (o14 < 0) o14 = rs.FindIndex(x => Regex.IsMatch(x, @"^\s*14\s?\.\s?1\b"));
            if (o14 >= 0)
            {
                int o15 = rs.FindIndex(o14 + 1, x => Odeljak.Match(x) is Match m && m.Success && m.Groups["n"].Value == "15");
                var t14 = string.Join("\n", rs.Skip(o14).Take((o15 > o14 ? o15 : Math.Min(rs.Count, o14 + 120)) - o14));
                p.SviUn = UnBrojevi(t14);
                var blok = BlokRid(t14);
                p.Un = UnBrojevi(blok).FirstOrDefault() ?? p.SviUn.FirstOrDefault() ?? "";
                p.Klasa = KlasaIz(blok) ?? KlasaIz(t14) ?? "";
                p.GrupaPakovanja = PgIz(blok) ?? PgIz(t14) ?? "";
            }
            p.Pouzdanost = p.Odeljaka >= 14 ? 0.95 : p.Odeljaka >= MinOdeljaka ? 0.85 : 0.50;
            if (p.SviUn.Count > 1 && p.Un.Length > 0) p.Pouzdanost = Math.Min(p.Pouzdanost, RidRed.IsMatch(savijen) ? 0.85 : 0.60);
            return p;
        }

        private static string Vrednost(List<string> rs, List<string> ro, int kraj, Regex natpis, string[] prednost)
        {
            var nadjeno = new List<(int rang, int red, string v)>();
            for (int i = 0; i < Math.Min(kraj, Math.Min(rs.Count, ro.Count)); i++)
            {
                var m = natpis.Match(rs[i]);
                if (!m.Success) continue;
                // vrednost posle dvotačke u originalnom redu; prazno → prvi sledeći neprazan red (do 3) koji nije novi natpis
                int dt = ro[i].IndexOf(':');
                var v = dt >= 0 ? ro[i].Substring(dt + 1).Trim() : "";
                for (int k = i + 1; v.Length == 0 && k < Math.Min(rs.Count, i + 4); k++)
                    if (ro[k].Trim().Length > 0 && !Odeljak.IsMatch(rs[k])) { if (ro[k].Contains(":")) break; v = ro[k].Trim(); }
                v = Regex.Split(v, @"\s{3,}")[0].Trim(' ', '-', '*');
                if (v.Length < 2 || !v.Any(char.IsLetter)) continue;
                var ob = rs[i].TrimStart(' ', '1', '.');
                nadjeno.Add((prednost.Any(x => ob.StartsWith(x, StringComparison.Ordinal)) ? 0 : 1, i, v.Length > 120 ? v.Substring(0, 120) : v));
            }
            return nadjeno.OrderBy(x => x.rang).ThenBy(x => x.red).Select(x => x.v).FirstOrDefault() ?? "";
        }

        private static readonly Regex RidRed = new Regex(@"(?m)^\s*(?:rid|adr\s*/\s*rid\S*|rid\s*/\s*adr\S*)\b", RegexOptions.Compiled);
        private static readonly Regex DrugiPrevoz = new Regex(@"(?m)^\s*(?:adn\w*|imdg\S*|iata\S*|icao\S*|inland\s+waterway|sea\s+transport|air\s+transport|binnenschiff\w*|seeschiff\w*|lufttransport)\b", RegexOptions.Compiled);

        /// <summary>Deo odeljka 14 za železnicu: od reda „RID“ do sledeće vrste prevoza; bez reda RID – ceo odeljak.</summary>
        internal static string BlokRid(string t14)
        {
            var m = Regex.Match(t14, @"(?m)^\s*rid\b"); if (!m.Success) m = RidRed.Match(t14);
            if (!m.Success) return t14;
            var d = DrugiPrevoz.Match(t14, m.Index + m.Length);
            var b = d.Success ? t14.Substring(m.Index, d.Index - m.Index) : t14.Substring(m.Index);
            return UnBrojevi(b).Count > 0 ? b : t14;
        }

        internal static List<string> UnBrojevi(string t)
        {
            var rez = new List<string>();
            foreach (Match m in Regex.Matches(t ?? "", @"(?<![a-z])(?:un|onu|oon)(?![a-z])\s*[-:]?\s*(?:(?:number|broj|nummer|nr|no|numer|szam|numarasi|numar|nomer|numero)\b[^\n\d]{0,40}|[-/\p{L} ]{0,30}:\s*(?:un\s*)?)?\s*(?<u>\d{4})(?!\d)"
                         + @"|^\s*14\s?\.\s?1\s?\.?(?!\d)[^\n\d]*(?:\n\s*)?(?:un\s*)?(?<u>\d{4})(?!\d)", RegexOptions.Multiline))
                if (!rez.Contains(m.Groups["u"].Value) && !Regex.IsMatch(m.Groups["u"].Value, @"^(?:19|20)\d\d$" ) ) rez.Add(m.Groups["u"].Value);
                else if (Regex.IsMatch(m.Groups["u"].Value, @"^(?:19|20)\d\d$") && !rez.Contains(m.Groups["u"].Value) && Regex.IsMatch(m.Value, @"(?:un|onu|oon)\s*[-:]?\s*\d{4}$|^\s*14")) rez.Add(m.Groups["u"].Value);
            return rez;
        }

        private static string KlasaIz(string t)
        {
            var m = Regex.Match(t ?? "", @"(?:class|klas|osztaly|clasa|classe|sinif)\w*(?:\s*\([^)\n]*\))*[^\d\n]{0,40}(?:\n\s*)?(?<k>[1-9](?:\.[1-6])?)(?![\d.])");
            return m.Success ? m.Groups["k"].Value : null;
        }

        private static string PgIz(string t)
        {
            var m = Regex.Match(t ?? "", @"(?:packing\s+group|ambalazna\s+grupa|(?:grupa|skupina)\s+(?:pakovanja|pakiranja|pakowania)|verpackungsgruppe|csomagolasi\s+csoport|grupul?\s+de\s+ambala\w*|opakovacna\s+grupa|gruppo\s+d\S*\s?imballaggio|ambala\w*\s+grubu)[^\n:]{0,20}:?\s*(?:\n\s*)?(?<g>i{1,3})(?![a-z])");
            return m.Success ? m.Groups["g"].Value.ToUpperInvariant() : null;
        }

        private static readonly string[] Meseci = { "jan", "feb", "mar", "apr", "ma", "jun", "jul", "aug|avg", "sep", "okt|oct", "nov", "dec|dez" };

        private static string NadjiDatum(Regex re, string t)
        {
            foreach (Match m in re.Matches(t))
            {
                var d = Regex.Replace(m.Groups["d"].Value, @"\s*([./-])\s*", "$1");
                var a = Regex.Match(d, @"^(\d{4})[-.](\d{1,2})[-.](\d{1,2})$");
                var b = Regex.Match(d, @"^(\d{1,2})[./-](\d{1,2})[./-](\d{4})$");
                var c = Regex.Match(d, @"^(\d{1,2})[ .-]+([a-z]+)[ .,-]+(\d{4})$");
                int g = 0, me = 0, dan = 0;
                if (a.Success) { g = I(a, 1); me = I(a, 2); dan = I(a, 3); }
                else if (b.Success) { dan = I(b, 1); me = I(b, 2); g = I(b, 3); if (me > 12) { var x = me; me = dan; dan = x; } }
                else if (c.Success) { dan = I(c, 1); g = I(c, 3); me = c.Groups[2].Value.StartsWith("mar", StringComparison.Ordinal) ? 3 : Array.FindIndex(Meseci, x => Regex.IsMatch(c.Groups[2].Value, "^(?:" + x + ")")) + 1; }
                if (g >= 1990 && g < 2100 && me >= 1 && me <= 12 && dan >= 1 && dan <= DateTime.DaysInMonth(g, me)) return new DateTime(g, me, dan).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }
            return null;
        }

        private static int I(Match m, int g) => int.Parse(m.Groups[g].Value, CultureInfo.InvariantCulture);
    }
}
