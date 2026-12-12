using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Saobracaj.Agent.CimProvera.Model;
using Saobracaj.Common.Text;

namespace Saobracaj.Agent.CimProvera.Citanje
{
    /// <summary>Blok teksta na strani / u Excel-u (tekstualni okvir): tekst i položaj (0–1, gore-levo).</summary>
    internal sealed class K501Blok
    {
        public string Tekst = "";
        public double X, Y;
        /// <summary>Excel: položaj iz ChildAnchor-a grupe (druga skala od reda/kolone).</summary>
        public bool Dete;
        public override string ToString() => "(" + X.ToString("0.00", CultureInfo.InvariantCulture) + "," + Y.ToString("0.00", CultureInfo.InvariantCulture) + ") " + Tekst.Replace("\n", " / ");
    }

    /// <summary>
    /// v3.3.0 (G, K501): domaći tovarni list Srbija Kargo („ТОВАРНИ ЛИСТ – ЗУТП унутрашњи превоз робе“, obrazac K501). Primeri su radne verzije
    /// u Word-u/RTF-u (PDF pretvoren u Word – crtež obrasca se gubi, ostaju samo upisani podaci) i u Excel-u (podaci u tekstualnim okvirima preko
    /// slike obrasca), bez natpisa rubrika. Zato se polja čitaju po SADRŽAJU i RASPOREDU obrasca: pošiljalac (r10) i primalac (r16) su firme levo
    /// gore (pošiljalac iznad), otpravna (r12) je stanica gore, uputna (r30) stanica niže; mesto utovara/istovara su „ind. kol. / industrijski kolosek“;
    /// izjave (r27) – platilac; kola (r21/22), masa (r24/r41), NHM (r42), datum. Rubrike se mapiraju na rubrike CIM-a kao u šablonu ZS-DOMACI
    /// (pošiljalac → r1, primalac → r4, otpravna → r16, uputna → r10, izjave r27 → r7, kola → r18, roba → r21, NHM → r24, masa → r25).
    /// </summary>
    internal static class K501Citac
    {
        public const string Sablon = "K501";

        private static string K(string s) => " " + TekstUtil.Kljuc(Latinica(s ?? "")) + " ";

        /// <summary>Ćirilica → latinica (srpska), za poređenje sa šifarnicima.</summary>
        internal static string Latinica(string s)
        {
            if (string.IsNullOrEmpty(s)) return s ?? "";
            var sb = new StringBuilder(s.Length);
            foreach (var ch in s)
            {
                var i = "абвгдђежзијклљмнњопрстћуфхцчџшАБВГДЂЕЖЗИЈКЛЉМНЊОПРСТЋУФХЦЧЏШ".IndexOf(ch);
                if (i < 0) { sb.Append(ch); continue; }
                var lat = new[] { "a","b","v","g","d","đ","e","ž","z","i","j","k","l","lj","m","n","nj","o","p","r","s","t","ć","u","f","h","c","č","dž","š",
                                   "A","B","V","G","D","Đ","E","Ž","Z","I","J","K","L","Lj","M","N","Nj","O","P","R","S","T","Ć","U","F","H","C","Č","Dž","Š" };
                sb.Append(lat[i]);
            }
            return sb.ToString();
        }

        /// <summary>Znaci K501 (zaglavlje, ZUTP, Srbija Kargo, ime fajla, platilac, PIB, kola, NHM, kg); null kada nije K501.</summary>
        public static string Znaci(string fajl, IEnumerable<K501Blok> blokovi)
        {
            var t = K(string.Join("\n", blokovi.Select(b => b.Tekst)));
            var ime = K(Path.GetFileNameWithoutExtension(fajl ?? ""));
            var z = new List<string>(); var bod = 0;
            if (Regex.IsMatch(ime, @" k ?501 ")) { z.Add("ime fajla K501"); bod += 3; }
            if (t.Contains(" tovarni list ") || t.Contains(" zutp ") || t.Contains(" srbijakargo ") || t.Contains(" unutrasnji prevoz ")) { z.Add("tovarni list / ZUTP"); bod += 2; }
            if (Regex.IsMatch(t, @" (platilac|placa|prevoznih troskova|frankir\w*) ")) { z.Add("platilac"); bod++; }
            if (Regex.IsMatch(t, @" pib ") || Regex.IsMatch(t, @" (d ?o ?o|a ?d) ")) { z.Add("firma"); bod++; }
            if (Radionica.IzvlacenjeDogadjaja.KolaIzTeksta(string.Join("\n", blokovi.Select(b => b.Tekst))).Count > 0 || BrojISerija(blokovi).broj > 0) { z.Add("kola"); bod++; }
            if (Regex.IsMatch(t, @" (nhm \d{4}|99 ?2[12]) ")) { z.Add("NHM"); bod++; }
            if (Regex.IsMatch(t, @" (kg|tara) ")) { z.Add("masa"); bod++; }
            if (Regex.IsMatch(t, @" (cim|cuv|lettre de voiture|frachtbrief|wagenbrief) ")) bod -= 3;
            // v3.3.11 (V12, UID 3080 „CIT 23 prazno - Copy - Copy.pdf“ – Prilog 4 GLV-TC / 23 GTM-CIT, 19 praznih kola): spisak kola nije K501 – firma, kola,
            // NHM 9922 i „tara“ daju 4 boda; bez naslova domaćeg lista (tovarni list / ZUTP) ni imena fajla K501 natpisi spiska oduzimaju 3
            if (Regex.IsMatch(t, @" (spisak kola|wagenliste|wagenverzeichnis|cit ?23|23 gtm|glv ?tc|list of wagons) ") && !Regex.IsMatch(ime, @" k ?501 ")
                && !(t.Contains(" tovarni list ") || t.Contains(" zutp ") || t.Contains(" unutrasnji prevoz "))) { z.Add("natpisi spiska kola (-3)"); bod -= 3; }
            return bod >= 4 ? string.Join(", ", z) : null;
        }

        private static bool Firma(string t) =>
            Regex.IsMatch(t ?? "", @"(?i)(?<![\p{L}])(d\.?\s?o\.?\s?o\.?|a\.?\s?d\.|doo|group|pib|ltd|gmbh|kft|zrt|s\.?r\.?l\.?|s\.?p\.?a\.?|a\.s\.|s\.r\.o\.)(?![\p{L}])") || Regex.IsMatch(K(t), @" (d ?o ?o|group|pib|doo|ltd|gmbh|kft) ");
        private static bool MestoUtovara(string t) =>
            Regex.IsMatch(t ?? "", @"(?i)\bind\.?[\s.]*kol\b|industrijsk\w*\s+kolosek|manipulativn\w*\s+mest|\bkolosek\b|\bind\.?\s*kolosek") || Regex.IsMatch(K(t), @" (ind \.? ?kol|industrijsk\w* kolosek|ind kolosek|manipulativn\w* mest\w*|kolosek) ");
        private static readonly Regex Nestanica = new Regex(@"(?i)\d{3,}|kola|vagon|prazn|nhm|spisak|\bkp\b|\buic\b|tara|\bkg\b|platilac|prevoz|behalf|srbija|beograd,|put |bulevar|ulica|\bpib\b|cit|privatn|teret|robe|roba|\bx\b");

        /// <summary>„14 Shimns“ → (14, „Shimns“); „Tagnpps 338707625293“ → (1, „Tagnpps“).</summary>
        internal static (int broj, string serija) BrojISerija(IEnumerable<K501Blok> blokovi)
        {
            var t = string.Join("\n", blokovi.Select(b => b.Tekst));
            // v3.3.11 (V12, UID 3080 „4 Podaci o pošiljci“ → 4 kola serije „Podaci“): serija je UIC oznaka vrste kola (prvo slovo E, F, G, H, I, K, L, O, R, S,
            // T, U, Z), ne natpis polja
            var m = Regex.Match(t, @"(?<![\d.,])(\d{1,3})\s+([EFGHIKLORSTUZ][a-z]{2,6}s{0,2})\b(?!\s+(?:o|od|za|i|und|der|des)\b)");
            if (m.Success && int.TryParse(m.Groups[1].Value, out var n) && n > 0 && n <= 60) return (n, m.Groups[2].Value);
            var kola = Radionica.IzvlacenjeDogadjaja.KolaIzTeksta(t);
            var s = Regex.Match(t, @"\b([A-Z][a-z]{3,6}s{0,2})\s+(?:\d[\s\-]?){11}\d");
            return (kola.Count, s.Success ? s.Groups[1].Value : "");
        }

        /// <summary>K501 iz blokova; null kada nema pošiljaoca ni stanica (nije popunjen list).</summary>
        public static CimList Procitaj(List<K501Blok> blokovi, string fajl, out List<string> opisIzlaz)
        {
            var opis = new List<string>();
            opisIzlaz = opis;
            var c = new CimList { Obrazac = "K501", Sablon = Sablon, RedniBroj = 1 };
            var sviTekst = string.Join("\n", blokovi.Select(b => b.Tekst));
            // pošiljalac i primalac: blokovi firmi, po redu odozgo (levo pre desno)
            var firme = blokovi.Where(b => Firma(b.Tekst) && !Regex.IsMatch(K(b.Tekst), @" (platilac|prevoznih troskova) ")).OrderBy(b => b.Y).ThenBy(b => b.X).ToList();
            void Strana(Model.Strana s, K501Blok b, string rub)
            {
                var redovi = b.Tekst.Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
                s.Naziv = redovi.FirstOrDefault() ?? ""; s.Adresa = string.Join(", ", redovi.Skip(1)); s.Tekst = string.Join("\n", redovi);
                s.Status = StatusRubrike.Popunjeno; s.Pouzdanost = 0.95;
                if (Regex.IsMatch(K(b.Tekst), @" (srbija|serbia|beograd|novi sad|subotica) ")) s.NazivZemlje = "Srbija";
                opis.Add(rub + ": " + s.Naziv);
            }
            if (firme.Count > 0) Strana(c.R1, firme[0], "r10 pošiljalac");
            if (firme.Count > 1) Strana(c.R4, firme[1], "r16 primalac");
            // stanice: kratki blokovi (jedan red, 1–4 reči, bez brojeva i natpisa robe/kola) – gornji je otpravna, donji uputna
            var stanice = blokovi.Where(b => !Regex.IsMatch(b.Tekst, @"\d") && !b.Tekst.Contains("\n") && b.Tekst.Trim().Length >= 3 && b.Tekst.Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).Length <= 4
                                            && !Nestanica.IsMatch(b.Tekst) && !MestoUtovara(b.Tekst) && !Firma(b.Tekst) && Regex.IsMatch(b.Tekst, @"\p{L}{3,}")
                                            && !firme.Any(f => f != b && f.Tekst.Split('\n').Any(red => red.Trim() == b.Tekst.Trim())))
                                 .OrderBy(b => b.Y).ToList();
            var (_, serijaK) = BrojISerija(blokovi);
            stanice.RemoveAll(b => serijaK.Length > 0 && b.Tekst.Trim().Equals(serijaK, StringComparison.OrdinalIgnoreCase));
            // serija kola iza broja kola („14 Shimns“, „1 Tagnpps“) nije stanica
            stanice.RemoveAll(b => Regex.IsMatch(sviTekst, @"(?<![\d.,])\d{1,3}\s+" + Regex.Escape(b.Tekst.Trim()) + @"(?![\p{L}])"));
            var sifre = Regex.Matches(sviTekst, @"(?<!\d)72\s?\d{5}-?\d(?!\d)").Cast<Match>().Select(m => m.Value).ToList();
            // K501: otpravna (r12) je u desnom stupcu gore, uputna (r30) u levom stupcu niže – kada se stanice razlikuju po stupcu, stupac odlučuje
            if (stanice.Count >= 2 && Math.Abs(stanice.Max(b => b.X) - stanice.Min(b => b.X)) >= 0.2)
            {
                var desna = stanice.OrderByDescending(b => b.X).ThenBy(b => b.Y).First();
                var leva = stanice.Where(b => b != desna).OrderBy(b => b.X).ThenByDescending(b => b.Y).First();
                stanice = new List<K501Blok> { desna, leva };
            }
            // ime fajla „… NS ranžirna - Vrbas …“ / „Radinac_TVB_SU“: kada sadrži obe stanice, redosled u imenu je otpravna → uputna (Excel okviri bez pouzdanog položaja)
            if (stanice.Count >= 2)
            {
                var ime = K(Path.GetFileNameWithoutExtension(fajl ?? "")).Replace(" ns ", " novi sad ");
                int Poz(K501Blok b) { var k = K(b.Tekst).Trim(); var i = k.Length > 0 ? ime.IndexOf(" " + k + " ", StringComparison.Ordinal) : -1; return i; }
                var uImenu = stanice.Where(b => Poz(b) >= 0).OrderBy(Poz).ToList();
                if (uImenu.Count >= 2) { stanice = new List<K501Blok> { uImenu[0], uImenu.Last() }; opis.Add("redosled stanica po imenu fajla"); }
            }
            if (stanice.Count > 0)
            {
                c.R16.Mesto = stanice[0].Tekst.Trim(); c.R16.Tekst = c.R16.Mesto; c.R16.Status = StatusRubrike.Popunjeno; c.R16.Pouzdanost = 0.9; c.R16.Zemlja = "72";
                opis.Add("r12 otpravna: " + c.R16.Mesto);
            }
            if (stanice.Count > 1)
            {
                var u = stanice.Last();
                c.R10.Stanica = u.Tekst.Trim(); c.R10.Tekst = c.R10.Stanica; c.R10.Status = StatusRubrike.Popunjeno; c.R10.Pouzdanost = 0.9; c.R10.Zemlja = "72";
                opis.Add("r30 uputna: " + c.R10.Stanica);
            }
            if (sifre.Count > 0) c.R16.SifraStanice = sifre[0];
            if (sifre.Count > 1) c.R10.SifraStanice = sifre[1];
            // mesto utovara (bliže otpravnoj, gore) i istovara (niže)
            var mesta = blokovi.Where(b => MestoUtovara(b.Tekst)).OrderBy(b => b.Y).ToList();
            if (mesta.Count > 0 && stanice.Count > 0 && mesta[0].Y <= stanice[0].Y + 0.06)
            {
                c.R16.Tekst = c.R16.Mesto + "\n" + mesta[0].Tekst.Trim(); opis.Add("r14/15 mesto utovara: " + mesta[0].Tekst.Trim());
                mesta.RemoveAt(0);
            }
            if (mesta.Count > 0) { c.R10.Tekst = (c.R10.Stanica + "\n" + mesta.Last().Tekst.Trim()).Trim(); opis.Add("r31/32 mesto istovara: " + mesta.Last().Tekst.Trim()); }
            // r27 izjave: platilac; inače blokovi sa KP / UIC / Kombinovani prevoz (za proveru K27)
            var izjave = blokovi.Where(b => Regex.IsMatch(K(b.Tekst), @" (platilac|placa|prevoznih troskova|frankir\w*) ")).ToList();
            if (izjave.Count == 0) izjave = blokovi.Where(b => Regex.IsMatch(K(b.Tekst), @" (kp|uic 3212|kombinovani prevoz) ") && !Firma(b.Tekst)).ToList();
            if (izjave.Count > 0)
            {
                c.R7.Tekst = string.Join("\n", izjave.Select(b => b.Tekst.Trim())); c.R7.Status = StatusRubrike.Popunjeno; c.R7.Pouzdanost = 0.95;
                opis.Add("r27 izjave: " + Regex.Replace(c.R7.Tekst, @"\s+", " "));
            }
            // kola
            var kola = Radionica.IzvlacenjeDogadjaja.KolaIzTeksta(sviTekst);
            foreach (var k in kola) c.R18.Stavke.Add(new SifraTekst { Tekst = k });
            var (bk, serija) = BrojISerija(blokovi);
            var robaBlokovi = blokovi.Where(b => Regex.IsMatch(K(b.Tekst), @" (vagon|kola|robe|roba|prevozno sredstvo) ") && !Regex.IsMatch(K(b.Tekst), @" spisak kola ") && !Firma(b.Tekst)).ToList();
            var prazna = Regex.IsMatch(K(sviTekst), @" (prazn\w*|empty|leer) ") || Regex.IsMatch(sviTekst, @"99\s?2[12]");
            c.R21.Tekst = (bk > 0 ? bk + " " + serija + " " : "") + string.Join(" ", robaBlokovi.Select(b => Regex.Replace(b.Tekst, @"\s+", " ").Trim())).Trim();
            c.R21.OpisRobe = string.Join(" ", robaBlokovi.Select(b => Regex.Replace(b.Tekst, @"\s+", " ").Trim()));
            c.R21.Status = c.R21.Tekst.Length > 0 ? StatusRubrike.Popunjeno : StatusRubrike.Prazno; c.R21.Pouzdanost = 0.9;
            if (bk > 0 && kola.Count == 0) c.R18.Tekst = bk + " " + serija;
            foreach (Match un in Regex.Matches(sviTekst, @"(?i)\bUN\s?(\d{4})\b")) c.R21.UnBrojevi.Add(un.Groups[1].Value);
            // NHM (r42)
            var nhm = Regex.Match(sviTekst, @"(?i)NHM[\s\-:]*(\d{4}(?:[.\s]?\d{2}){0,2})");
            var nhmV = nhm.Success ? Regex.Replace(nhm.Groups[1].Value, @"\D", "") : blokovi.Select(b => b.Tekst.Trim()).FirstOrDefault(x => Regex.IsMatch(x, @"^\d{4}(\.\d{2})?$")) ?? "";
            nhmV = Regex.Replace(nhmV, @"\D", "");
            if (nhmV.Length >= 4) { c.R24.Stavke.Add(new SifraTekst { Sifra = nhmV }); c.R24.Tekst = nhmV; c.R24.Status = StatusRubrike.Popunjeno; c.R24.Pouzdanost = 0.95; opis.Add("r42 NHM " + nhmV); }
            // masa: „TARA: 302,62“ (t) / „20 320 kg“; prazna kola – upisana masa je tara (neto 0)
            double? kg = null;
            var mkg = Regex.Match(sviTekst, @"(?i)(\d{1,3}(?:[ .]\d{3})+|\d{3,6})\s*kg\b");
            if (mkg.Success) kg = double.Parse(Regex.Replace(mkg.Groups[1].Value, @"\D", ""), CultureInfo.InvariantCulture);
            if (kg == null)
            {
                var mt = Regex.Matches(sviTekst, @"(?<![\d.,])(\d{1,4}[.,]\d{1,3})(?![\d.,])").Cast<Match>().Select(m => double.Parse(m.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture)).Where(v => v >= 5 && v <= 5000).ToList();
                if (mt.Count > 0) kg = Math.Round(mt.GroupBy(v => v).OrderByDescending(g => g.Count()).First().Key * 1000);
            }
            if (kg.HasValue)
            {
                var tons = (kg.Value / 1000).ToString("0.###", CultureInfo.InvariantCulture);
                if (prazna) { c.R25.Tara = kg.Value.ToString(CultureInfo.InvariantCulture); c.R25.Tekst = "Tara: " + kg.Value.ToString(CultureInfo.InvariantCulture) + " kg"; }
                else { c.R25.Ukupno = kg.Value.ToString(CultureInfo.InvariantCulture); c.R25.Tekst = "Neto: " + kg.Value.ToString(CultureInfo.InvariantCulture) + " kg"; }
                c.R25.Status = StatusRubrike.Popunjeno; c.R25.Pouzdanost = 0.95;
                opis.Add((prazna ? "r24 tara " : "r41 masa ") + tons + " t");
            }
            // datum
            var dt = Regex.Match(sviTekst, @"(?<!\d)([0-3]?\d)\.([01]?\d)\.(20\d{2})(?!\d)");
            if (dt.Success) { c.R29.Datum = dt.Groups[3].Value + "-" + dt.Groups[2].Value.PadLeft(2, '0') + "-" + dt.Groups[1].Value.PadLeft(2, '0'); c.R29.Status = StatusRubrike.Popunjeno; }
            c.PouzdanostStrane = 0;   // tekst (Word/Excel) – nije sken
            c.R58a.Status = StatusRubrike.Prazno;   // r66 (žig otpravne stanice) – radna verzija
            if (c.R1.Naziv.Length == 0 && c.R16.Mesto.Length == 0 && c.R10.Stanica.Length == 0) return null;
            return c;
        }

        /// <summary>Blokovi PDF strane (Word/RTF pretvoren u PDF): redovi reči podeljeni na delove po razmaku, pa susedni redovi istog stupca spojeni u blok.</summary>
        public static List<K501Blok> BlokoviStrane(Strana s)
        {
            var delovi = new List<K501Blok>();
            foreach (var l in Raspored.Linije(s.Reci))
            {
                var reci = l.Reci.OrderBy(r => r.X0).ToList();
                var tek = new List<Rec>();
                void Zatvori() { if (tek.Count > 0) delovi.Add(new K501Blok { Tekst = string.Join(" ", tek.Select(r => r.T)), X = tek[0].X0, Y = tek.Average(r => r.Cy) }); tek = new List<Rec>(); }
                foreach (var r in reci) { if (tek.Count > 0 && r.X0 - tek.Last().X1 > 0.06) Zatvori(); tek.Add(r); }
                Zatvori();
            }
            var blokovi = new List<K501Blok>();
            foreach (var d in delovi.OrderBy(x => x.Y))
            {
                var b = blokovi.LastOrDefault(x => Math.Abs(x.X - d.X) < 0.03 && d.Y - x.Y - 0.012 * (x.Tekst.Count(ch => ch == '\n')) < 0.022 && d.Y > x.Y);
                if (b != null && !Firma(d.Tekst) && Firma(b.Tekst)) { b.Tekst += "\n" + d.Tekst; continue; }
                blokovi.Add(new K501Blok { Tekst = d.Tekst, X = d.X, Y = d.Y });
            }
            return blokovi;
        }

        // ------------------------------------------------------------------------------------------- Excel: tekstualni okviri

        /// <summary>
        /// Tekstualni okviri Excel-a sa položajem (red/kolona sidra, normalizovano): .xls (BIFF – MSODRAWING sidro + TXO/CONTINUE) i .xlsx (xl/drawings).
        /// Prazna lista kada okvira nema.
        /// </summary>
        public static List<K501Blok> OkviriExcela(byte[] b)
        {
            var rez = new List<K501Blok>();
            try
            {
                if (b.Length > 4 && b[0] == 0x50 && b[1] == 0x4B) rez = OkviriXlsx(b);
                else if (b.Length > 8 && b[0] == 0xD0 && b[1] == 0xCF) rez = OkviriXls(b);
            }
            catch { return new List<K501Blok>(); }
            if (rez.Count == 0) return rez;
            // grupisani okviri (ChildAnchor) i okviri sa sidrom ćelije imaju različite skale – normalizuje se svaka skala posebno
            foreach (var g in rez.GroupBy(x => x.Dete).ToList())
            {
                double minR = g.Min(x => x.Y), maxR = g.Max(x => x.Y), minK = g.Min(x => x.X), maxK = g.Max(x => x.X);
                foreach (var x in g) { x.Y = maxR > minR ? (x.Y - minR) / (maxR - minR) : 0.5; x.X = maxK > minK ? (x.X - minK) / (maxK - minK) : 0.5; }
            }
            foreach (var x in rez) x.Tekst = x.Tekst.Trim();
            return rez.Where(x => x.Tekst.Length > 0).ToList();
        }

        private static List<K501Blok> OkviriXls(byte[] fajl)
        {
            var rez = new List<K501Blok>();
            byte[] b;
            using (var ms = new MemoryStream(fajl))
            {
                var cf = new OpenMcdf.CompoundFile(ms);
                try { b = cf.RootStorage.GetStream("Workbook").GetData(); }
                catch { try { b = cf.RootStorage.GetStream("Book").GetData(); } catch { cf.Close(); return rez; } }
                cf.Close();
            }
            int i = 0; bool txo = false; int red = 0, kol = 0; bool dete = false;
            while (i + 4 <= b.Length)
            {
                int tip = BitConverter.ToUInt16(b, i), len = BitConverter.ToUInt16(b, i + 2), d = i + 4;
                if (d + len > b.Length) break;
                if (tip == 0x00EC)
                {
                    // OfficeArt ClientAnchor (0xF010, 18 B: flag, colL, dxL, rwT, dyT, …) ili ChildAnchor grupisanog oblika (0xF00F, 16 B: xLeft, yTop, xRight, yBottom)
                    for (int j = d; j + 8 + 16 <= d + len; j++)
                    {
                        if (b[j + 2] == 0x10 && b[j + 3] == 0xF0 && BitConverter.ToInt32(b, j + 4) == 18 && j + 8 + 18 <= d + len)
                        { kol = BitConverter.ToUInt16(b, j + 8 + 2); red = BitConverter.ToUInt16(b, j + 8 + 6); dete = false; }
                        else if (b[j + 2] == 0x0F && b[j + 3] == 0xF0 && BitConverter.ToInt32(b, j + 4) == 16)
                        { kol = BitConverter.ToInt32(b, j + 8); red = BitConverter.ToInt32(b, j + 12); dete = true; }
                    }
                }
                else if (tip == 0x01B6) txo = true;
                else if (tip == 0x003C && txo && len > 1)
                {
                    var hi = b[d] != 0;
                    var s = hi ? Encoding.Unicode.GetString(b, d + 1, len - 1) : Encoding.GetEncoding(1252).GetString(b, d + 1, len - 1);
                    rez.Add(new K501Blok { Tekst = s.Replace("\r", "\n"), X = kol, Y = red, Dete = dete });
                    txo = false;
                }
                else if (tip != 0x003C) txo = false;
                i = d + len;
            }
            return rez;
        }

        private static List<K501Blok> OkviriXlsx(byte[] fajl)
        {
            var rez = new List<K501Blok>();
            using (var z = new ZipArchive(new MemoryStream(fajl), ZipArchiveMode.Read))
                foreach (var e in z.Entries.Where(x => Regex.IsMatch(x.FullName, @"^xl/drawings/drawing\d+\.xml$")))
                {
                    string xml; using (var r = new StreamReader(e.Open(), Encoding.UTF8)) xml = r.ReadToEnd();
                    foreach (Match a in Regex.Matches(xml, @"<xdr:(?:twoCellAnchor|oneCellAnchor)\b.*?</xdr:(?:twoCellAnchor|oneCellAnchor)>", RegexOptions.Singleline))
                    {
                        var kol = Regex.Match(a.Value, @"<xdr:from>\s*<xdr:col>(\d+)</xdr:col>"); var red = Regex.Match(a.Value, @"<xdr:from>.*?<xdr:row>(\d+)</xdr:row>", RegexOptions.Singleline);
                        var par = Regex.Matches(a.Value, @"<a:p\b.*?</a:p>", RegexOptions.Singleline).Cast<Match>()
                            .Select(p => System.Net.WebUtility.HtmlDecode(string.Concat(Regex.Matches(p.Value, @"<a:t>(.*?)</a:t>", RegexOptions.Singleline).Cast<Match>().Select(t => t.Groups[1].Value)))).ToList();
                        var tekst = string.Join("\n", par).Trim();
                        if (tekst.Length > 0) rez.Add(new K501Blok { Tekst = tekst, X = kol.Success ? int.Parse(kol.Groups[1].Value) : 0, Y = red.Success ? int.Parse(red.Groups[1].Value) : 0 });
                    }
                }
            return rez;
        }
    }
}
