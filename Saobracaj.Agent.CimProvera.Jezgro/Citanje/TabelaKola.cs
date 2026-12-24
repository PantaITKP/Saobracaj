using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Saobracaj.Agent.CimProvera.Model;

namespace Saobracaj.Agent.CimProvera.Citanje
{
    /// <summary>
    /// v3.3.4 (D1, D2, D4, C1 – testovi 1.12.): opšte čitanje tabele kola sa skena ili PDF-a.
    /// <list type="bullet">
    /// <item>broj kola sa kontrolnom cifrom (12 cifara) ili bez nje (11 cifara 2-2-4-3, „Seznam vagonov“ UID 1772 – kontrolna cifra UIC se izračunava);</item>
    /// <item>mase po kolima u kg ili t, sa decimalnim zarezom ili tačkom (19620, 10.247,00, 21,800, 53.000) – jedinica po veličini (tara 8–45 t po kolima);</item>
    /// <item>kolona koda (NHM 9922 / 701980 / 100100, plombe) nikad nije masa – ceo broj bez separatora ponovljen u većini redova je kod;</item>
    /// <item>red tabele razlomljen OCR-om u dva reda (mase u sledećem ili prethodnom redu bez broja kola) se spaja;</item>
    /// <item>neto + tara = bruto (± 2 kg) određuje kolone kada zaglavlje nije pročitano; samo tara kod praznih kola;</item>
    /// <item>„zatvaranje“: red zbira (Ukupno / Skupaj / Summe / Wagensumme / Σ) – poredi se sa zbirom kolona.</item>
    /// </list>
    /// </summary>
    internal static class TabelaKola
    {
        private static readonly Regex Broj12 = new Regex(@"(?<![\d\-])(\d{2})\s?(\d{2})\s?(\d{4})\s?(\d{3})\s?-?\s?(\d)(?![\d])", RegexOptions.Compiled);
        private static readonly Regex Broj11 = new Regex(@"(?<![\d\-])(\d{2})\s(\d{2})\s?(\d{4})\s(\d{3})(?!\s?-?\s?\d)(?![\d])|(?<![\d\-])(\d{4})\s(\d{4})\s(\d{3})(?!\s?-?\s?\d)(?![\d])|(?<![\d\-])(\d{8})\s(\d{3})(?!\s?-?\s?\d)(?![\d])", RegexOptions.Compiled);
        private static readonly Regex Masa = new Regex(@"(?<![\d.,])\d{1,3}(?:[.,]\d{3})+(?:,\d{2})?(?![\d])|(?<![\d.,\-])[1-9]\d{3,5}(?![\d.,\-])|(?<![\d.,])\d{1,2},\d{2}(?![\d.,])", RegexOptions.Compiled);

        /// <summary>Kontrolna cifra UIC za 11 cifara.</summary>
        internal static int KontrolnaCifra(string jedanaest)
        {
            int zbir = 0;
            for (int i = 0; i < 11; i++) { var d = jedanaest[i] - '0'; var x = i % 2 == 0 ? d * 2 : d; zbir += x / 10 + x % 10; }
            return (10 - zbir % 10) % 10;
        }

        /// <summary>Masa u kg iz zapisa („10.247,00“ → 10247; „19620“ → 19620; „21,800“ / „53.000“ → 21800 / 53000; „9,425,00“ → 9425).</summary>
        internal static double? MasaKg(string t)
        {
            var s = t.Trim();
            // v3.5.0 (D3.5, R-L557): „21,80“ – nejasno (tone ili kg); ranije je provera stajala iza decimala i nikad nije važila („21,80“ → 21 kg)
            if (Regex.IsMatch(s, @"^\d{1,2},\d{2}$")) return null;
            var dec = Regex.Match(s, @",(\d{2})$");
            string celo = dec.Success ? s.Substring(0, s.Length - 3) : s;
            celo = Regex.Replace(celo, @"[.,]", "");
            if (!double.TryParse(celo, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)) return null;
            return v;
        }

        /// <summary>
        /// v3.3.4 (H1, UID 1778 – CIT 23 GTM „Spisak kola 23 GTM CIT“; UID 1772 str. 2 – „Seznam vagonov“): stanice i prevozni put iz zaglavlja spiska kola –
        /// vrednost ispod natpisa (otpravna: „Otpravna stanica / Odpravna postaja / Versandbahnhof“, a kod CIT 23 GTM „Preuzimanje“ = „&lt;stanica&gt; via &lt;granica&gt;“;
        /// uputna: „Uputna stanica / Namembna postaja / Bestimmungsbahnhof / Mesto izdavanja – Ablieferungsort“; put: „Prevozni put / Prevozna pot / Leitungsweg“).
        /// </summary>
        internal static (string otpravna, string uputna, string put) Zaglavlje(string tekst)
        {
            var l = (tekst ?? "").Replace("\r", "").Split('\n').Select(x => x.Trim()).ToList();
            string Fraza(string s)
            {
                s = Regex.Replace(s ?? "", @"(?i)^\s*(stanica\s*-?\s*bahnhof|postaja\s*-?\s*bahnhof)\s*", "");
                var m = Regex.Match(s, @"^[^\p{L}]*(?<f>\p{L}[\p{L}.\-]*(?:\s\p{L}[\p{L}.\-]*){0,3})");
                return m.Success ? Regex.Replace(m.Groups["f"].Value, @"(?i)\s+(wagenliste|seznam|zum|stanica|bahnhof|via)\b.*$", "").Trim() : "";
            }
            string Ispod(string natpis, Func<string, bool> uslov = null)
            {
                var i = l.FindIndex(x => Regex.IsMatch(x, natpis, RegexOptions.IgnoreCase));
                if (i < 0) return "";
                for (int j = i + 1; j < Math.Min(l.Count, i + 5); j++)
                {
                    if (!Regex.IsMatch(l[j], @"\p{L}{3}") || Regex.IsMatch(l[j], @"(?i)mesec|monat|tag|stunde|zemlja|land|preduze|unternehmen|otpravljanje|versand\s*nr")) continue;
                    var f = Fraza(l[j]);
                    if (Regex.IsMatch(f, @"(?i)^(fracht|wagenbrief|prevzem|übernahme|uebernahme|namembna|država|drzava|postaja|stanica|bahnhof|odpravna|otpravna|uputna)")) continue;
                    if (f.Length >= 3 && (uslov == null || uslov(l[j]))) return f;
                }
                return "";
            }
            var otp = Ispod(@"otpravna stanica|odpravna postaja|versandbahnhof|versnadbahnof");
            var up = Ispod(@"uputna stanica|namembna postaja|bestimmungsbahnho|mesto izdavanja|ablieferungsort");
            // CIT 23 GTM: „Novi Sad ranžirna via Tovarnik“ ispod „Preuzimanje – na prevoz“
            var via = l.Select(x => Regex.Match(x, @"^(?<s>\p{L}[\p{L} .\-]{2,40}?)\s+via\s+(?<g>\p{L}[\p{L}\-]+)", RegexOptions.IgnoreCase)).FirstOrDefault(m => m.Success);
            if (otp.Length == 0 && via != null) otp = via.Groups["s"].Value.Trim();
            var putL = new List<string>();
            var ip = l.FindIndex(x => Regex.IsMatch(x, @"(?i)prevozni put|prevozna po[lt]|leitungs?weg|leltungswego"));
            if (ip >= 0)
                for (int j = ip + 1; j < Math.Min(l.Count, ip + 4); j++)
                    if (Regex.IsMatch(l[j], @"(?i)\bgr\b|/|via")) { putL.Add(l[j]); break; }
            foreach (var x in l.Where(x => Regex.IsMatch(x, @"^\p{L}[\p{L}\-]+\s*/\s*$"))) putL.Add(x.TrimEnd('/', ' '));
            if (via != null) putL.Add(via.Groups["g"].Value);
            return (otp, up, string.Join(" / ", putL.Distinct()));
        }

        internal sealed class Rezultat
        {
            public List<KolaNaSpisku> Kola = new List<KolaNaSpisku>();
            public double? UkupnoNeto, UkupnoTara, UkupnoBruto;
            public int Izracunatih;
            /// <summary>v3.8.2 (B14): broj kola po oznaci spiska („5 WAGEN“), 0 = nije poznat.</summary>
            public int OcekivanoKola;
            /// <summary>Zatvorena: zbir tare (i neta, ako postoji) jednak redu zbira (± 0,5 %).</summary>
            public bool Zatvorena;
            public string Opis = "";
        }

        /// <summary>v3.8.1 (N61): „29634.0“ / „29634,0“ – kg sa jednom nulom iza decimale („Wagenliste“ InRail) = 29634.</summary>
        private static readonly Regex MasaZbira = new Regex(@"(?<![\d.,\-])[1-9]\d{3,6}(?![\d.,\-])", RegexOptions.Compiled);
        internal static string BezDecimaleNula(string s) => Regex.Replace(s ?? "", @"(?<![\d.,])([1-9]\d{3,6})[.,]0(?![\d.,])", "$1");

        /// <summary>v3.8.1 (N61): opis robe u redu kola sa natpisom „Tare: 0kg“ (OCR „Okg“, „kg“) – mase u njemu nisu kolone tabele.</summary>
        internal static bool JeOpisRobe(string s) => Regex.IsMatch(s ?? "", @"(?i)\btar[ae]\s*:\s*[0oо]?\s?kg");
        /// <summary>v3.8.1 (N61): neto iz opisa robe („Net: 29634kg;“); null kada nije čitljiv („Net: 3734j3kg“).</summary>
        internal static double? NetoIzOpisa(string s)
        {
            var m = Regex.Match(s ?? "", @"(?i)\bnet(?:to)?\s*:\s*([1-9]\d{3,5})(?=\s|kg|[;.,]|$)");
            return m.Success ? double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : (double?)null;
        }

        /// <summary>
        /// v3.8.2 (B14, UID 5002 Euro Gas – CIT-23 sa masama „43,50 32,70 76,20“): spisak sa masama u tonama na dve decimale. OCR broj kola „3780 781 3016-8“
        /// razdvaja od reda mase, a nekad i sam broj na dva reda – zato se mase vezuju redom (i-ta masa ide i-tim kolima) samo kada ih ima tačno koliko i kola.
        /// Zatvoreno = zbir se nalazi u redu zbira (bar dve od tri mase; prazna kola: tara) i broj kola je onaj uz „N WAGEN“. Null kada spisak nije takav.
        /// </summary>
        internal static Rezultat UTonama(string tekst)
        {
            var linije = (tekst ?? "").Replace("\r", "").Split('\n').ToList();
            if (!linije.Any(l => Regex.IsMatch(l, @"(?i)tara|tare"))) return null;
            var kola = new List<string>(); var trojke = new List<(double n, double t, double b)>(); var tare = new List<double>(); var ostalo = new List<double>();
            double V(string x) => double.Parse(x.Replace(".", "").Replace(",", "."), CultureInfo.InvariantCulture);
            var upotrebljene = new HashSet<int>();
            for (int i = 0; i < linije.Count; i++)
            {
                var l = linije[i];
                var br = Regex.Match(l, @"(?<![\d\-])(\d{4})\s?(\d{3})\s?(\d{4})\s?-?\s?(\d)(?!\d)");
                var c = br.Success ? br.Groups[1].Value + br.Groups[2].Value + br.Groups[3].Value + br.Groups[4].Value : null;
                if (c == null && !upotrebljene.Contains(i) && Regex.Match(l, @"^\D{0,4}(\d{4})\s(\d{3})(?!\s?\d)") is Match pocetak && pocetak.Success)
                    foreach (var j in new[] { i - 1, i + 1 })
                    {
                        if (j < 0 || j >= linije.Count || upotrebljene.Contains(j)) continue;
                        var kraj = Regex.Match(linije[j], @"^\D{0,4}(\d{4})\s?-\s?(\d)(?!\d)");
                        var spoj = kraj.Success ? pocetak.Groups[1].Value + pocetak.Groups[2].Value + kraj.Groups[1].Value + kraj.Groups[2].Value : "";
                        if (spoj.Length == 12 && Baza.BrojKolaUic.KontrolnaIspravna(spoj)) { c = spoj; upotrebljene.Add(j); break; }
                    }
                // broj sa neispravnom kontrolnom cifrom ostaje u redosledu (mase se vezuju redom); da li se upisuje odlučuje upis (INTERNO)
                var ceo = c != null && br.Success && Regex.IsMatch(br.Value, @"^\d{4} \d{3} \d{4} ?- ?\d$");
                if (c != null && (ceo || Baza.BrojKolaUic.KontrolnaIspravna(c)) && !kola.Contains(c)) kola.Add(c);
                var v = Regex.Matches(l, @"(?<![\d.,])\d{1,3},\d{2}(?![\d.,])").Cast<Match>().Select(x => V(x.Value)).ToList();
                if (v.Count >= 3 && v.Skip(v.Count - 3).ToList() is var z && Math.Abs(z[0] + z[1] - z[2]) <= 0.015 && z[1] >= 8 && z[1] <= 45 && z[0] <= 110) { trojke.Add((z[0], z[1], z[2])); continue; }
                if (v.Count == 1 && v[0] >= 8 && v[0] <= 45) tare.Add(v[0]);
                ostalo.AddRange(v);
                ostalo.AddRange(Regex.Matches(l, @"(?<![\d.,])\d\.\d{3},\d{2}(?![\d.,])").Cast<Match>().Select(x => V(x.Value)));
            }
            if (kola.Count < 2 || trojke.Count == 0 && tare.Count == 0) return null;
            var rez = new Rezultat();
            var pune = trojke.Count > 0;
            var redom = pune ? trojke.Count == kola.Count : tare.Count == kola.Count;
            var ridovi = Regex.Matches(tekst, @"(?<!\d)([2-9]\d{1,2})\s*,?\s*UN\s*(\d{4})(?!\d)").Cast<Match>().Select(m => m.Groups[1].Value + "/" + m.Groups[2].Value).Distinct().ToList();
            for (int i = 0; i < kola.Count; i++)
            {
                var k = new KolaNaSpisku { Broj = kola[i], Rb = i + 1, KemlerUn = ridovi.Count == 1 ? ridovi[0] : "" };
                if (redom && pune) { k.NetoKg = Math.Round(trojke[i].n * 1000); k.TaraKg = Math.Round(trojke[i].t * 1000); k.BrutoKg = Math.Round(trojke[i].b * 1000); k.Prazna = trojke[i].n == 0; }
                else if (redom) { k.TaraKg = Math.Round(tare[i] * 1000); k.Prazna = true; }
                rez.Kola.Add(k);
            }
            var ocekivano = linije.Select(l => Regex.Match(l, @"(?<![\d.,])(\d{1,2})\s*WAG[EO]N\b")).Where(m => m.Success).Select(m => int.Parse(m.Groups[1].Value)).FirstOrDefault();
            rez.OcekivanoKola = Math.Max(ocekivano, kola.Count);
            if (redom)
            {
                bool Ima(double kg) => kg > 0 && ostalo.Any(x => Math.Abs(x * 1000 - kg) <= 15);
                double sn = rez.Kola.Sum(k => k.NetoKg ?? 0), st = rez.Kola.Sum(k => k.TaraKg ?? 0), sb = rez.Kola.Sum(k => k.BrutoKg ?? 0);
                if (Ima(sn)) rez.UkupnoNeto = sn;
                if (Ima(st)) rez.UkupnoTara = st;
                if (Ima(sb)) rez.UkupnoBruto = sb;
                rez.Zatvorena = rez.OcekivanoKola == kola.Count && (pune ? new[] { rez.UkupnoNeto, rez.UkupnoTara, rez.UkupnoBruto }.Count(x => x.HasValue) >= 2 : rez.UkupnoTara.HasValue);
            }
            rez.Opis = kola.Count + " kola (mase u tonama), mase za " + rez.Kola.Count(k => k.TaraKg.HasValue) + (ocekivano > 0 ? ", na spisku piše " + ocekivano + " kola" : "") + (rez.Zatvorena ? ", tabela zatvorena" : ", tabela NIJE zatvorena");
            // code-review 3.8.2: samo tare (jedan broj po redu) mogu biti i dužine – važe samo kada zbir postoji na spisku i nije u redu sa rečju dužina
            if (!pune && (!rez.Zatvorena || linije.Any(l => Regex.IsMatch(l, @"(?i)l[äa]nge|du[žz]in|length|lunghezza|hossz")
                    && Regex.Matches(l, @"(?<![\d.,])(?:\d\.)?\d{1,3},\d{2}(?![\d.,])").Cast<Match>().Any(x => Math.Abs(V(x.Value) * 1000 - rez.UkupnoTara.Value) <= 15)))) return null;
            return rez;
        }

        internal static Rezultat Procitaj(string tekst)
        {
            var rez = new Rezultat();
            var linije = (tekst ?? "").Replace("\r", "").Split('\n').ToList();
            // red zbira – posle njega nema kola
            int krajTabele = linije.FindIndex(l => Regex.IsMatch(l, @"(?i)(ukupno|skupaj|summe|wagensumme|insgesamt|total|σ|∑)"));
            var red = new List<(int i, string broj, bool izr, string posle)>();
            for (int i = 0; i < linije.Count; i++)
            {
                var l = linije[i];
                var m12 = Broj12.Matches(l).Cast<Match>().Select(m => (m, c: string.Concat(m.Groups.Cast<Group>().Skip(1).Select(g => g.Value)))).FirstOrDefault(x => x.c.Length == 12 && Baza.BrojKolaUic.KontrolnaIspravna(x.c));
                if (m12.m != null) { red.Add((i, m12.c, false, l.Substring(m12.m.Index + m12.m.Length))); continue; }
                var m11 = Broj11.Match(l);
                if (m11.Success)
                {
                    var c = string.Concat(m11.Groups.Cast<Group>().Skip(1).Select(g => g.Value));
                    if (c.Length == 11 && Regex.IsMatch(c, @"^[0-9][0-9]") && !Regex.IsMatch(c, @"^(19|20)\d{2}"))
                        red.Add((i, c + KontrolnaCifra(c), true, l.Substring(m11.Index + m11.Length)));
                }
            }
            if (red.Count < 2) return rez;
            // kodovi: ceo broj bez separatora ponovljen u većini redova (NHM, prefiks plombi) – nije masa
            var tokeniPoRedu = red.Select(r => Masa.Matches(r.posle).Cast<Match>().Select(x => x.Value).ToList()).ToList();
            var kodovi = new HashSet<string>(tokeniPoRedu.SelectMany(x => x.Distinct()).Where(x => Regex.IsMatch(x, @"^\d+$")).GroupBy(x => x)
                .Where(g => g.Count() * 10 >= red.Count * 9).Select(g => g.Key));
            // NHM / kodovi koji liče na NHM (9922, 992200, 70198010) nikad nisu masa
            bool Kod(string x) => kodovi.Contains(x) || Regex.IsMatch(x, @"^99\d{2}(\d{2})?$");
            var korisceni = new HashSet<int>(red.Select(r => r.i));
            List<double> Mase(string s) => Masa.Matches(BezDecimaleNula(s)).Cast<Match>().Select(x => x.Value).Where(x => !Kod(x)).Select(MasaKg).Where(v => v.HasValue && v >= 1000 && v <= 140000).Select(v => v.Value).ToList();
            // redosled kolona po zaglavlju (podrazumevano neto, tara, bruto)
            var zag = string.Join("\n", linije.Take(red[0].i));
            int Poz(string rx) { var m = Regex.Match(zag, rx, RegexOptions.IgnoreCase); return m.Success ? m.Index : -1; }
            var pN = Poz(@"masa robe|masse lad|neto|netto|net\b"); var pT = Poz(@"tara|tare"); var pB = Poz(@"brut");
            foreach (var (i, broj, izr, posle) in red)
            {
                var mase = Mase(posle);
                bool Celo(List<double> m) => Trojka(m) != null;
                // v3.8.1 (N61, posao 5812 – „Wagenliste“ InRail): mase „29634.0 22660.0 52294.0“ su u redu ispod opisa robe („…, Tare: 0kg , Net: 29634kg;“).
                // Masa iz opisa uz natpis „Net:“ je neto – nikad jedina masa reda koja bi se upisala kao tara
                double? netoIzOpisa = null; var imaOpis = false;
                if (!Celo(mase))
                {
                    if (JeOpisRobe(posle)) { imaOpis = true; netoIzOpisa = NetoIzOpisa(posle); mase = new List<double>(); }
                    for (int j = i + 1; j <= i + 2 && j < linije.Count && !korisceni.Contains(j) && (krajTabele < 0 || j < krajTabele); j++)
                    {
                        var mj = Mase(linije[j]);
                        if (JeOpisRobe(linije[j]) && !Celo(mj)) { imaOpis = true; netoIzOpisa = netoIzOpisa ?? NetoIzOpisa(linije[j]); mase = new List<double>(); korisceni.Add(j); continue; }
                        if (imaOpis && Celo(mj)) { mase = mj; korisceni.Add(j); }
                        break;
                    }
                }
                if (!Celo(mase) && i + 1 < linije.Count && !korisceni.Contains(i + 1) && (krajTabele < 0 || i + 1 < krajTabele) && Mase(linije[i + 1]).Count > 0)
                { var sa = mase.Concat(Mase(linije[i + 1])).ToList(); if (Celo(sa) || mase.Count == 0) { mase = sa; korisceni.Add(i + 1); } }
                if (!Celo(mase) && i - 1 >= 0 && !korisceni.Contains(i - 1) && Mase(linije[i - 1]).Count >= 2)
                { var sa = Mase(linije[i - 1]).Concat(mase).ToList(); if (Celo(sa)) { mase = sa; korisceni.Add(i - 1); } }
                var k = new KolaNaSpisku { Broj = broj, Rb = rez.Kola.Count + 1 };
                var t3 = Trojka(mase);
                if (t3 != null) { k.NetoKg = t3.Value.n; k.TaraKg = t3.Value.t; k.BrutoKg = t3.Value.b; k.Prazna = t3.Value.n == 0; }
                else
                {
                    // samo tara (prazna kola) – jedna masa u opsegu tare
                    var tare = mase.Where(v => v >= 8000 && v <= 45000).ToList();
                    // v3.8.1 (N61): poznat je samo neto iz opisa robe – tara ostaje prazna
                    if (imaOpis) { k.NetoKg = netoIzOpisa; k.Natovarena = netoIzOpisa > 0; }
                    else if (tare.Count == 1 && mase.Count == 1) { k.TaraKg = tare[0]; }
                }
                if (izr) rez.Izracunatih++;
                if (!rez.Kola.Any(x => x.Broj == k.Broj)) rez.Kola.Add(k);
            }
            // v3.3.9 (V14, 4549 / UID 3102 „CIT 23.xls 29 vagona.pdf“, KP obrazac: kolona „Tara kola“ 23,3 po kolima, Ukupno 675,70): tara upisana u tonama –
            // nijedna kola nemaju masu u kg, zaglavlje ima kolonu tare, a (skoro) svaki red ima tačno jednu vrednost 8–45 sa decimalnim zarezom/tačkom
            var toneBezZbira = false;
            if (pT >= 0 && rez.Kola.Count >= 2 && rez.Kola.All(k => !k.TaraKg.HasValue && !k.NetoKg.HasValue && !k.BrutoKg.HasValue))
            {
                toneBezZbira = true;
                // od decimalnih vrednosti reda većih od 0 tara mora biti JEDINA (natovaren spisak u tonama, „2.TRAIN CAPACITY“ UID 1766: neto 84,21 + tara 34,8 – nije ovaj slučaj)
                var tone = red.Select(r => Regex.Matches(r.posle, @"(?<![\d.,])\d{1,3}[,.]\d{1,3}(?![\d.,])").Cast<Match>()
                    .Select(x => double.TryParse(x.Value.Replace(",", "."), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0).Where(v => v > 0).ToList()).ToList();
                for (int j = 0; j < tone.Count; j++) if (!(tone[j].Count == 1 && tone[j][0] >= 8 && tone[j][0] <= 45)) tone[j].Clear();
                if (tone.Count(t => t.Count == 1) * 10 >= red.Count * 9)
                    for (int j = 0; j < red.Count && j < rez.Kola.Count; j++)
                        if (tone[j].Count == 1 && rez.Kola.FirstOrDefault(k => k.Broj == red[j].broj) is KolaNaSpisku kt && !kt.TaraKg.HasValue)
                        { kt.TaraKg = Math.Round(tone[j][0] * 1000); kt.Prazna = true; }   // neto/bruto praznih kola računa spisak (neto 0, bruto = tara) – ne E5b (R-L381, UID 1778)
                // red zbira u tonama („Ukupno 0,00 675,70 0,00“)
                if (rez.Kola.Any(k => k.TaraKg.HasValue) && krajTabele >= 0)
                {
                    var zt = Regex.Matches(linije[krajTabele], @"(?<![\d.,])\d{1,4}[,.]\d{1,3}(?![\d.,])").Cast<Match>()
                        .Select(x => double.TryParse(x.Value.Replace(".", "").Replace(",", "."), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v * 1000 : 0).ToList();
                    var zbir = rez.Kola.Sum(k => k.TaraKg ?? 0);
                    var uk = zt.FirstOrDefault(v => v > 0 && Math.Abs(v - zbir) <= 0.01 * zbir);
                    if (uk > 0) { rez.UkupnoTara = uk; toneBezZbira = false; }
                }
            }
            // red zbira: posle natpisa (Ukupno / Skupaj vagoni …) ili poslednji red sa 2–3 velike mase posle kola
            var poslednji = red.Last().i;
            var maxRed = rez.Kola.Select(k => Math.Max(k.BrutoKg ?? 0, k.TaraKg ?? 0)).DefaultIfEmpty(0).Max();
            var pragZbira = Math.Max(20000, maxRed * 1.5);
            for (int i = poslednji + 1; i < linije.Count; i++)
            {
                var t = Regex.Replace(linije[i], @"(?<=\s)B(?=\d{2}[.,]\d{3})", "8");   // OCR „B24.046,00“ → 824.046,00
                // v3.8.1 (code-review): zbir u istom obliku kao mase kola („592680.0 453200.0 1045880.0“, i sedam cifara)
                var tz = BezDecimaleNula(t);
                var vel = (tz != t ? MasaZbira : Masa).Matches(tz).Cast<Match>().Select(x => MasaKg(x.Value)).Where(v => v.HasValue && v > pragZbira).Select(v => v.Value).ToList();
                if (vel.Count >= 2)
                {
                    if (Trojka(vel, 1e9) is var z && z != null) { rez.UkupnoNeto = z.Value.n; rez.UkupnoTara = z.Value.t; rez.UkupnoBruto = z.Value.b; }
                    else if (vel.Count == 2)
                    {
                        // v3.3.4 (registar R-E297, GK30 Sbizhub str. 5: „Ukupno 1.845.680,00 647,00 2.492.680,00“ – tara zbira upisana u tonama): manja od dve
                        // velike mase je neto (a ne tara) kada je po kolima veća od tare kola (> 45 t); tara = bruto − neto, i kada je u redu upisana u tonama
                        var mn = vel.Min(); var mx = vel.Max(); var nk = Math.Max(1, rez.Kola.Count); var razlika = mx - mn;
                        var tone = Regex.Matches(t, @"(?<![\d.,])\d{1,4},\d{2,3}(?![\d.,])").Cast<Match>().Select(x => double.TryParse(x.Value.Replace(",", "."), NumberStyles.Float, CultureInfo.InvariantCulture, out var tv) ? tv * 1000 : 0).ToList();
                        if (mn / nk > 45000 && razlika / nk >= 7000 && razlika / nk <= 45000)
                        {
                            rez.UkupnoNeto = mn; rez.UkupnoBruto = mx;
                            if (tone.Any(x => Math.Abs(x - razlika) <= Math.Max(2, 0.005 * razlika))) rez.UkupnoTara = razlika;
                        }
                        else { rez.UkupnoTara = mn; rez.UkupnoBruto = mx; }
                    }
                    break;
                }
                if (vel.Count == 1 && Regex.IsMatch(t, @"(?i)ukupno|skupaj|summe|total|tara")) { rez.UkupnoTara = vel[0]; break; }
            }
            var st = rez.Kola.Sum(x => x.TaraKg ?? 0); var sn = rez.Kola.Sum(x => x.NetoKg ?? 0);
            bool Isto(double a, double b) => Math.Abs(a - b) <= 0.005 * Math.Max(a, b);
            // tara u tonama bez potvrde reda zbira (OCR je mogao da preskoči kola – GG054: 13 od 15) nikad ne zatvara tabelu – ide na API
            rez.Zatvorena = !toneBezZbira && rez.Kola.All(x => x.TaraKg.HasValue) && (rez.UkupnoTara == null || Isto(st, rez.UkupnoTara.Value)) && (rez.UkupnoNeto == null || rez.UkupnoNeto == 0 || Isto(sn, rez.UkupnoNeto.Value));
            rez.Opis = rez.Kola.Count + " kola" + (rez.Izracunatih > 0 ? " (" + rez.Izracunatih + " bez kontrolne cifre – izračunata)" : "") + ", tara za " + rez.Kola.Count(x => x.TaraKg.HasValue)
                       + (rez.UkupnoTara.HasValue ? ", red zbira tara " + (rez.UkupnoTara.Value / 1000).ToString("0.000", CultureInfo.InvariantCulture) + " t" : "") + (rez.Zatvorena ? ", tabela zatvorena" : ", tabela NIJE zatvorena");
            return rez;

            (double n, double t, double b)? Trojka(List<double> m, double maxTara = 45000)
            {
                if (m.Count < 3) return null;
                // uzastopne trojke (kolone redom), po zaglavlju; neto + tara = bruto
                for (int s = 0; s + 2 < m.Count; s++)
                {
                    var v = new[] { m[s], m[s + 1], m[s + 2] };
                    var red3 = new[] { ("n", pN < 0 ? 0 : pN), ("t", pT < 0 ? 1 : pT), ("b", pB < 0 ? 2 : pB) }.OrderBy(x => x.Item2).Select(x => x.Item1).ToArray();
                    double M(string k) => v[Array.IndexOf(red3, k)];
                    if (Math.Abs(M("n") + M("t") - M("b")) <= Math.Max(2, 0.0005 * M("b")) && M("t") >= 8000 && M("t") <= maxTara) return (M("n"), M("t"), M("b"));
                    foreach (var pm in new[] { new[] { 0, 1, 2 }, new[] { 1, 0, 2 } })
                        if (Math.Abs(v[pm[0]] + v[pm[1]] - v[2]) <= Math.Max(2, 0.0005 * v[2]) && v[pm[1]] >= 8000 && v[pm[1]] <= maxTara) return (v[pm[0]], v[pm[1]], v[2]);
                }
                return null;
            }
        }
    }
}
