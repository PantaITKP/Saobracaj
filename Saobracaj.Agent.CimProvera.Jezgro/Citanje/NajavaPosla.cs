using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Saobracaj.Common.Text;

namespace Saobracaj.Agent.CimProvera.Citanje
{
    /// <summary>
    /// v3.3.9 (A, N1/N2, odluke 5.12. i 8.12.): podaci jedne najave voza za posao – relacija, broj voza, planirana predaja, broj kola, bruto, dužina, NHM,
    /// primalac, prevozni put. Koristi se sve što piše, ništa se ne izmišlja (neto i tara se ne izvode).
    /// </summary>
    internal sealed class StavkaNajave
    {
        public string Voz = "", Od = "", OdDrzava = "", Do = "", DoDrzava = "", Primalac = "", Put = "", MestoPredaje = "", OdgovorSledeceg = "", Izvor = "";
        /// <summary>v3.8.0 (B3): stavka iz teksta maila zbog priloga koji nije pročitan – ime tog priloga (dokument dobija posao, odgovor na njega ga nalazi).</summary>
        public string NeprocitanPrilog;
        public int? BrojKola;
        public decimal? BrutoT, DuzinaM;
        /// <summary>v3.3.9 (V13): datum je datum utovara (instrukcija za utovar), ne predaje; godina maila za „17/12“.</summary>
        public bool DatumUtovara; public int GodinaMaila;
        /// <summary>NHM kako piše (4–8 cifara); u posao ide najviše 6 cifara.</summary>
        public string Nhm = "";
        /// <summary>Planirana predaja / ETA (srpsko vreme); null kada nema datuma.</summary>
        public DateTime? Predaja;
        /// <summary>Datum bez sata (polovična najava) – za poređenje obrta, ne za ETA.</summary>
        public bool PredajaBezSata;
        public bool Otkaz, Izmena;
        /// <summary>v3.8.4 (C1): vrsta poruke je pročitana iz „Predmet / Subject“ obrasca – ime fajla i naslov maila je ne menjaju.</summary>
        public bool VrstaIzPredmeta;
        /// <summary>v3.8.4 (C2): voz do granice („Slatina – Stamora Moravita, ETA Vrsac“) – poznate su otpravna i granica, odredište nije.</summary>
        public bool SamoDoGranice;

        public bool ImaRelaciju => Od.Length > 0 || Do.Length > 0;

        public string Opis()
        {
            var d = new List<string>();
            if (ImaRelaciju) d.Add((Od.Length > 0 ? Od : "?") + " → " + (Do.Length > 0 ? Do : "?"));
            if (Voz.Length > 0) d.Add("voz " + Voz);
            if (Predaja.HasValue) d.Add(Predaja.Value.ToString(PredajaBezSata ? "dd.MM.yyyy" : "dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture));
            if (BrojKola.HasValue) d.Add(BrojKola + " kola");
            if (BrutoT.HasValue) d.Add("bruto " + BrutoT.Value.ToString("0.###", CultureInfo.InvariantCulture) + " t");
            if (Otkaz) d.Add("OTKAZ");
            return string.Join(", ", d);
        }
    }

    internal static class NajavaPosla
    {
        // natpisi obrasca KP/HŽ „NAJAVA VLAKA / train announcement“ i formulara „Najava voza / Train announcement / Zuganmeldung“ (ključ bez kvačica, mala slova)
        private static readonly (string polje, Regex natpis)[] Natpisi =
        {
            ("voz", new Regex(@"^(?!datum)(broj (vlaka|voza)|train number|zugnummer|numar tren|vonatszam|tren numaras\w*|број воза|номер на влака|номер влак|nomer na vlaka|nomer vlak\w*)\b")),   // v3.3.11 (#134): tr, sr-Cyrl, bg
            ("od_drz", new Regex(@"\b(otpremna drzava|otpravna drzava|source country|country of departure)\b")),
            ("do_drz", new Regex(@"\b(uputna drzava|destination country|country of destination)\b")),
            ("od", new Regex(@"\b(otpremni kolodvor|otpravna stanica|otpremna stanica|source station|forwarding station|station of departure|versandbahnhof|statie de expeditie|feladasi allomas|loading station|stazione di carico|verladebahnhof|statie de incarcare|utovarna stanica|stanica utovara)\b")),
            ("do", new Regex(@"\b(uputni kolodvor|uputna stanica|destination station|station of destination|bestimmungsbahnhof|statie de destinatie|rendeltetesi allomas|unloading station|discharge station|stazione di scarico|entladebahnhof|istovarna stanica|stanica istovara)\b")),
            ("primalac", new Regex(@"^(primatelj|primalac|consignee|empfanger)\b(?!.*(posiljatelj|sender))")),
            ("put", new Regex(@"\b(prijevozni put|prevozni put|route|beforderungsweg)\b")),
            ("bruto", new Regex(@"\b(bruto tezina vlaka|tezina voza|bruto tezina voza|gross train weight|train gross weight|train brutoweight|zug bruto gewicht|bruttogewicht|max gross weight|gross weight)\b")),
            ("duzina", new Regex(@"\b(duzina vlaka|duzina voza|train len\w*|trainlength|zuglange)\b")),
            ("kola", new Regex(@"\b(broj vagona|broj kola|number of wagons?|anzahl der wagen|numar de vagoane|kocsik szama)\b|^(wagons?|vagoni|vagons?|wagen)$")),
            // v3.3.9 (V13, UID 3090 „AM03 LOADING INSTRUCTIONS“: „loading date: 17/12“) – datum utovara (dan/mesec, godina iz datuma maila)
            ("utovar", new Regex(@"\b(loading date|date of loading|data di carico|verladedatum|datum utovara|datum ukrcaja)\b")),
            ("nhm", new Regex(@"^(nhm|goods|roba)\b")),
            // v3.5.0 (A4.1, UID 3880 GP Rail: „PLANNED HANDOVER OF / PREDVIĐENA PREDAJA / TRAIN ON …….AT | 20.12.2026. 23:00“)
            ("predaja", new Regex(@"\b(predvideni datum i vrijeme predaje|predvideni datum i vreme predaje|planned handover|datum predaje|eta|predvidena predaja|train on( at)?|dana u sati)\b")),
            ("mesto", new Regex(@"\b(kolodvor primopredaje|stanica primopredaje|stanica predaje|handover station|ubergabebahnhof)\b")),
            ("odgovor", new Regex(@"\b(datum sat i broj vlaka|date time and train number)\b")),
        };

        // v3.6.0 (A17 N46, UID 4136 SŽ „22. 12. 26 10:00“): dvocifrena godina samo uz sat posle nje
        private static readonly Regex Datum = new Regex(@"(?<d>\d{1,2})\.\s?(?<mo>\d{1,2})\.\s?(?<g>\d{4}|\d{2}(?=\s+\d{1,2}[:.]\d{2}(?!\d)))\.?(?:\s*(?:u\s*)?(?<h>\d{1,2})[:.](?<mi>\d{2}))?");

        /// <summary>Otkaz najave („otkaz najave“, „train cancellation“, „Zugkündigung“, „storno“).</summary>
        internal static bool JeOtkaz(string tekst) =>
            Regex.IsMatch(TekstUtil.Kljuc(tekst ?? ""), @"\b(otkaz\w*|train cancell?ation|cancell?ation of (the )?train|zugkundigung|zugabsage|storno\w*|anulare tren)\b");

        /// <summary>Izmena najave („PROMJENA PODATAKA / train data change“, „izmena najave“, „kašnjenje“).</summary>
        internal static bool JeIzmena(string tekst) =>
            Regex.IsMatch(TekstUtil.Kljuc(tekst ?? ""), @"\b(promjena podataka|promena podataka|train data change|izmjena najave|izmena najave|kasnjenje|delay)\b");

        /// <summary>
        /// v3.3.9 (V13, #108, UID 3090 „AM03 LOADING INSTRUCTIONS“ + Word obrazac CIM-a): instrukcija / specifikacija za utovar – nije tovarni list; po A je najava
        /// (posao NAJAVLJENO iz teksta maila, bez provere rubrika). Višejezično.
        /// </summary>
        internal static bool JeInstrukcijaZaUtovar(string tekst) =>
            Regex.IsMatch(TekstUtil.Kljuc(tekst ?? ""), @"\b(loading instructions?|loading specifications?|verladeanweisung\w*|beladeanweisung\w*|istruzion\w* di carico|instructiuni de incarcare|rakodasi utasitas\w*|instrukcij\w* za utovar|uputstv\w* za utovar|upute za utovar|instrukcje zaladunku|instrukcje zaladunkowe|yukleme talimat\w*)\b")
            // v3.3.11 (#134): ćirilica (srpski / bugarski) na sirovom tekstu – Kljuc preslovljava
            || Regex.IsMatch((tekst ?? "").ToLowerInvariant(), @"(инструкциј\w*|инструкци\w*|упутств\w*|указани\w*)\s+(за\s+)?(утовар|товарене|натоварване)");

        /// <summary>Naslov ili tekst maila koji najavljuje prevoz (višejezično; „Status najave“ i „instrukcije“ nisu najava).</summary>
        internal static bool MozdaNajava(string naslov)
        {
            var t = TekstUtil.Kljuc(naslov ?? "");
            if (Regex.IsMatch(t, @"\b(status najave|instrukc\w*|instruction\w*)\b")) return false;
            // v3.3.11 (#134): mađarski „Vonat előjelzés“, turski „Tren ihbarı“; ćirilica na sirovom tekstu (Kljuc preslovljava ćirilicu)
            var sirov = (naslov ?? "").ToLowerInvariant();
            return Regex.IsMatch(t, @"\b(najava vlaka|najava voza|najava|train announcement|pre ?announcement|announcement|aviso|avizo|avizare|zugankundigung|zuganmeldung|vonat elojelzes|elojelzes|tren ihbar\w*"
                                     // v3.6.0 (A12): italijanski, poljski, češki/slovački
                                     + @"|preavviso|avviso (?:di )?(?:arrivo|treno)|awizo|awizacja|zapowiedz pociagu|ohlaseni vlaku|avizace|avizacia|avizo vlaku)\b")
                   || t.Contains("наява") || t.Contains("најава") || sirov.Contains("наява") || sirov.Contains("најава") || sirov.Contains("предизвестие");
        }

        /// <summary>
        /// v3.3.11 (#134): najava na jeziku koji agent ne čita (natpisi su srpski/hrvatski, engleski, nemački, mađarski, rumunski, italijanski, bugarski, turski):
        /// grčko, arapsko, hebrejsko ili istočnoazijsko pismo – poruka za INTERNO; inače null.
        /// </summary>
        internal static string NepodrzanJezik(string tekst)
        {
            var t = tekst ?? "";
            var slova = t.Count(char.IsLetter);
            if (slova < 20) return null;
            var tudja = t.Count(ch => (ch >= '\u0370' && ch <= '\u03FF') || (ch >= '\u0590' && ch <= '\u06FF') || (ch >= '\u3040' && ch <= '\u9FFF') || (ch >= '\uAC00' && ch <= '\uD7AF'));
            if (tudja < 0.3 * slova) return null;
            var pismo = t.Any(ch => ch >= '\u0370' && ch <= '\u03FF') ? "grčko" : t.Any(ch => ch >= '\u0590' && ch <= '\u06FF') ? "arapsko/hebrejsko" : "istočnoazijsko";
            return "Najava je na jeziku koji agent ne čita (" + pismo + " pismo) – posao nije otvoren; proveriti ručno.";
        }

        /// <summary>
        /// Stavka iz teksta najave: redovi „natpis | vrednost“ (Excel obrazac) ili „natpis: vrednost“ (tekst maila). Ćelija sa dva datuma u dva reda
        /// („07.12.2026. 12:00 / 10.12.2026. 10:00“) – važi poslednji (izmena).
        /// </summary>
        internal static StavkaNajave IzTeksta(string tekst, string izvor, int godinaMaila = 0)
        {
            var s = new StavkaNajave { Izvor = izvor ?? "", GodinaMaila = godinaMaila };
            var redovi = (tekst ?? "").Replace("\r", "").Split('\n');
            string poslednje = null;
            foreach (var red0 in redovi)
            {
                var red = red0.Trim();
                if (red.Length == 0) continue;
                string natpis, vrednost;
                var i = red.IndexOf(" | ", StringComparison.Ordinal);
                // nastavak ćelije u novom redu (drugi datum predaje – izmena)
                if (i < 0 && poslednje == "predaja" && Regex.IsMatch(red, @"^\d{1,2}\.\s?\d{1,2}\.\s?\d{4}")) { Postavi(s, "predaja", red); continue; }
                if (i > 0) { natpis = red.Substring(0, i); vrednost = red.Substring(i + 3).Split(new[] { " | " }, StringSplitOptions.None).Select(x => x.Trim()).LastOrDefault(x => x.Length > 0) ?? ""; }
                else if (Regex.Match(red, @"^(?<n>[^:]{3,80}):\s*(?<v>.+)$") is Match mm && mm.Success) { natpis = mm.Groups["n"].Value; vrednost = mm.Groups["v"].Value.Trim(); }
                else
                {
                    // nastavak ćelije u novom redu (drugi datum predaje)
                    if (poslednje == "predaja" && Datum.IsMatch(red)) Postavi(s, "predaja", red);
                    continue;
                }
                var k = TekstUtil.Kljuc(natpis).Trim();
                poslednje = null;
                foreach (var (polje, rx) in Natpisi)
                {
                    if (!rx.IsMatch(k)) continue;
                    poslednje = polje;
                    if (vrednost.Length > 0 && TekstUtil.Kljuc(vrednost) != k) Postavi(s, polje, vrednost);
                    break;
                }
            }
            var predmet = PredmetObrasca(tekst);
            s.Otkaz = JeOtkaz(predmet);
            s.Izmena = !s.Otkaz && JeIzmena(predmet);
            s.VrstaIzPredmeta = s.Otkaz || s.Izmena || Regex.IsMatch(TekstUtil.Kljuc(predmet), @"\b(najava (vlaka|voza)|train announcement)\b");
            return s;
        }

        /// <summary>
        /// v3.5.0 (A4.1, UID 3880): tekst Word/PDF formulara sa kolonama razdvojenim sa 3+ razmaka ili tabom („OTPREMNI KOLODVOR   STATION OF DESPATCH   Polesella“)
        /// → redovi „natpis | … | vrednost“ kao kod Excel obrasca; tačkice za popunjavanje („…….“) se uklanjaju.
        /// </summary>
        // v3.6.0 (A17 N46, UID 4136 SŽ: „destination station  Novi Sad ranžirna“, „handover station \u2009Šid“): dvaRazmaka – kolone razdvojene i sa 2 razmaka
        // (tanki i tvrdi razmak su razmak); koristi se samo kada obično čitanje ne nađe relaciju
        internal static string KoloneUTabelu(string tekst, bool dvaRazmaka = false)
        {
            var redovi = new List<string>();
            foreach (var r0 in (tekst ?? "").Replace("\r", "").Split('\n'))
            {
                var r = Regex.Replace(dvaRazmaka ? r0.Replace('\u2009', ' ').Replace('\u00A0', ' ').Replace('\u202F', ' ') : r0, @"[.…]{2,}", " ").Trim();
                if (r.Length == 0) continue;
                var delovi = Regex.Split(r, dvaRazmaka ? @"\t+|\s{2,}" : @"\t+|\s{3,}").Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
                redovi.Add(delovi.Count > 1 ? string.Join(" | ", delovi) : r);
            }
            return string.Join("\n", redovi);
        }

        /// <summary>v3.5.0 (A4.1): prazna polja stavke se popunjavaju iz druge stavke istog dokumenta (ništa se ne prepisuje).</summary>
        internal static void Dopuni(StavkaNajave s, StavkaNajave iz)
        {
            if (s == null || iz == null) return;
            if (s.Od.Length == 0 && s.Do.Length == 0 && iz.ImaRelaciju) { s.Od = iz.Od; s.Do = iz.Do; s.OdDrzava = iz.OdDrzava; s.DoDrzava = iz.DoDrzava; }
            if (!s.Predaja.HasValue && iz.Predaja.HasValue) { s.Predaja = iz.Predaja; s.PredajaBezSata = iz.PredajaBezSata; }
            if (s.Voz.Length == 0) s.Voz = iz.Voz;
            if (!s.BrojKola.HasValue) s.BrojKola = iz.BrojKola;
            if (!s.BrutoT.HasValue) s.BrutoT = iz.BrutoT;
            if (!s.DuzinaM.HasValue) s.DuzinaM = iz.DuzinaM;
            if (s.Primalac.Length == 0) s.Primalac = iz.Primalac;
            if (s.Put.Length == 0) s.Put = iz.Put;
            if (s.Nhm.Length == 0) s.Nhm = iz.Nhm;
            if (s.MestoPredaje.Length == 0) s.MestoPredaje = iz.MestoPredaje;
        }

        /// <summary>v3.8.4 (C1, UID 5310 „KP Portogruaro - Sremska Mitrovica  16.00.xlsx“): sat na kraju imena fajla (samo puni sat, 15, 30 ili 45 min – „16.12“ je datum).</summary>
        internal static TimeSpan? SatIzImena(string fajl)
        {
            var b = Regex.Replace(System.IO.Path.GetFileNameWithoutExtension(fajl ?? ""), @"(?i)[\s\-_,]*\(?(otkaz|izmjena|izmena|promjena|promena|storno)\)?\s*$", "");
            var mm = Regex.Match(b, @"(?<![\d.:])([01]?\d|2[0-3])[.:](00|15|30|45)\s*h?\s*$");
            return mm.Success ? new TimeSpan(int.Parse(mm.Groups[1].Value), int.Parse(mm.Groups[2].Value), 0) : (TimeSpan?)null;
        }

        /// <summary>
        /// v3.8.4 (C2, UID 5370 DB Cargo Romania): godina koja je očigledno pogrešna – datum je više od 60 dana od maila, a isti dan i mesec u susednoj ili tekućoj
        /// godini je najviše 30 dana od maila. Vraća ispravljen datum ili null.
        /// </summary>
        internal static DateTime? IspravljenaGodina(DateTime datum, DateTime mail)
        {
            if (mail.Year < 2000 || Math.Abs((datum - mail).TotalDays) <= 60) return null;
            var moguce = new[] { mail.Year - 1, mail.Year, mail.Year + 1 }.Where(g => datum.Day <= DateTime.DaysInMonth(g, datum.Month))
                .Select(g => new DateTime(g, datum.Month, datum.Day).Add(datum.TimeOfDay)).OrderBy(x => Math.Abs((x - mail).TotalDays)).ToList();
            return moguce.Count > 0 && Math.Abs((moguce[0] - mail).TotalDays) <= 30 ? moguce[0] : (DateTime?)null;
        }

        /// <summary>v3.8.4 (C2): „56579 027 empty train Slatina-Stamora Moravita will depart …“ → (oznaka voza, od, do); prazno kada tekst nema taj oblik ili ima više vozova.</summary>
        internal static (string voz, string od, string doS) VozIRelacija(string telo)
        {
            var nadjeni = Regex.Matches(telo ?? "", @"(?i)(?<!\d)(?<v>\d{5}\s?\d{3})(?!\d)\s+(?:empty|loaded|full)\s+train\s+(?<od>\p{L}[\p{L} .]*?)\s*[\-–]\s*(?<do>\p{L}[\p{L} .]*?)(?=\s+(?:will|is|has|was|departed|arrived|left|eta|etd)\b|\s*(?:[,;:(]|\r|\n|$))")
                .Cast<Match>().Select(x => (voz: Regex.Replace(x.Groups["v"].Value, @"^(\d{5})\s?(\d{3})$", "$1 $2"), od: x.Groups["od"].Value.Trim(), doS: x.Groups["do"].Value.Trim())).Distinct().ToList();
            return nadjeni.Select(x => x.voz).Distinct().Count() == 1 ? nadjeni[0] : ("", "", "");
        }

        /// <summary>Predmet obrasca („Predmet / Subject:“ i red ispod) – izmena / otkaz.</summary>
        private static string PredmetObrasca(string tekst)
        {
            var r = (tekst ?? "").Replace("\r", "").Split('\n');
            for (int i = 0; i < r.Length; i++)
                if (Regex.IsMatch(TekstUtil.Kljuc(r[i]), @"\b(predmet|subject)\b")) return r[i] + " " + (i + 1 < r.Length ? r[i + 1] : "");
            return "";
        }

        /// <summary>Formular najave KP (Word/PDF) – iz opisa dokumenta „najava voza 48080: A → B, 5 kola, težina 156t, dužina 105 m, ETA 15.11.2026 02:40 (…)“.</summary>
        internal static StavkaNajave IzOpisa(string opis, string izvor)
        {
            var s = new StavkaNajave { Izvor = izvor ?? "" };
            var o = opis ?? "";
            var m = Regex.Match(o, @"najava voza(?: (?<voz>[^:]+))?:\s*(?<od>[^→,]*?)\s*→\s*(?<do>[^,(]*)");
            if (!m.Success) return s;
            if (m.Groups["voz"].Success) s.Voz = Regex.Match(m.Groups["voz"].Value, @"\d{2,6}[A-Z]?").Value;
            if (m.Groups["od"].Value.Trim() != "?") s.Od = m.Groups["od"].Value.Trim();
            if (m.Groups["do"].Value.Trim() != "?") s.Do = m.Groups["do"].Value.Trim();
            var k = Regex.Match(o, @"(\d{1,3}) kola"); if (k.Success) s.BrojKola = int.Parse(k.Groups[1].Value);
            var t = Regex.Match(o, @"težina (?>([\d.,]+))(?!\s*kg)\s*t?(?![\p{L}\d])"); if (t.Success) s.BrutoT = Broj(t.Groups[1].Value);   // X2: „težina 950“ (tone bez „t“); code-review: „kg“ nikad kao tone
            var du = Regex.Match(o, @"dužina ([\d.,]+)"); if (du.Success) s.DuzinaM = Broj(du.Groups[1].Value);
            var e = Regex.Match(o, @"ETA[^,(]*"); if (e.Success) Postavi(s, "predaja", e.Value);
            s.Otkaz = JeOtkaz(o);
            return s;
        }

        private static void Postavi(StavkaNajave s, string polje, string v)
        {
            v = Regex.Replace(v ?? "", @"\s+", " ").Trim(' ', ':', '-', '–', '|', ';');
            if (v.Length == 0) return;
            switch (polje)
            {
                case "voz": var vz = Regex.Match(v, @"\b\d{2,6}\s?[A-Z]?\b"); if (vz.Success) s.Voz = vz.Value.Replace(" ", ""); break;
                case "od": s.Od = v; break;
                case "do": s.Do = v; break;
                case "od_drz": s.OdDrzava = v; break;
                case "do_drz": s.DoDrzava = v; break;
                case "primalac": s.Primalac = v; break;
                case "put": s.Put = v; break;
                case "mesto": s.MestoPredaje = v; break;
                case "odgovor": s.OdgovorSledeceg = v; break;
                case "nhm": var n = Regex.Match(v, @"\b\d{4,8}\b"); if (n.Success) s.Nhm = n.Value; break;
                case "kola": var k = Regex.Match(v, @"\b\d{1,3}\b"); if (k.Success && int.Parse(k.Value) > 0 && int.Parse(k.Value) <= 80) s.BrojKola = int.Parse(k.Value); break;
                case "bruto": var b = Broj(Regex.Match(v, @"\d[\d.,]*").Value); if (b.HasValue && b.Value >= 10 && b.Value <= 6000) s.BrutoT = b; break;
                case "duzina": var d = Broj(Regex.Match(v, @"\d[\d.,]*").Value); if (d.HasValue && d.Value >= 20 && d.Value <= 1500) s.DuzinaM = d; break;
                case "utovar":
                    if (s.Predaja.HasValue) break;
                    var du = Regex.Match(v, @"(?<!\d)(?<d>\d{1,2})\s?[./]\s?(?<mo>\d{1,2})(?:\s?[./]\s?(?<g>\d{2,4}))?(?!\d)");
                    if (!du.Success) break;
                    try
                    {
                        var god = du.Groups["g"].Success ? int.Parse(du.Groups["g"].Value) : (s.GodinaMaila > 0 ? s.GodinaMaila : DateTime.Today.Year);
                        if (god < 100) god += 2000;
                        s.Predaja = new DateTime(god, int.Parse(du.Groups["mo"].Value), int.Parse(du.Groups["d"].Value));
                        s.PredajaBezSata = true; s.DatumUtovara = true;
                    }
                    catch { }
                    break;
                case "predaja":
                    var dm = Datum.Matches(v).Cast<Match>().LastOrDefault();
                    if (dm == null) break;
                    try
                    {
                        var sat = dm.Groups["h"].Success;
                        var god = int.Parse(dm.Groups["g"].Value); if (god < 100) god += 2000;
                        s.Predaja = new DateTime(god, int.Parse(dm.Groups["mo"].Value), int.Parse(dm.Groups["d"].Value),
                            sat ? int.Parse(dm.Groups["h"].Value) : 0, sat ? int.Parse(dm.Groups["mi"].Value) : 0, 0);
                        s.PredajaBezSata = !sat;
                    }
                    catch { }
                    break;
            }
        }

        /// <summary>„2.240“ → 2240, „2240,5“ → 2240,5, „415“ → 415.</summary>
        internal static decimal? Broj(string v)
        {
            v = (v ?? "").Trim().TrimEnd('.', ',');
            if (v.Length == 0) return null;
            if (Regex.IsMatch(v, @"^\d{1,3}(\.\d{3})+$")) v = v.Replace(".", "");
            else v = v.Replace(",", ".");
            return decimal.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : (decimal?)null;
        }

        /// <summary>
        /// v3.5.0 (A4.2, N26 – UID 3916 „Aviso next Surcin Train (SURC017)“: „Next week we will have the next train to Surcin … ETA Sturovo / ETA Subotica /
        /// ETA Surcin“ → „nema stanice ni granice u Srbiji (? → ?)“): mesta iz teksta najave bez natpisa „od/do“ – redovi „ETA X“ redom puta i izričito odredište
        /// („train to X“, „next X train“, „vlak za X“). Vraća (mesta redom, odredište ili ""). Čista funkcija – stanicu i državu proverava pozivalac.
        /// </summary>
        internal static (List<string> mesta, string odrediste) MestaIzTeksta(string telo, string naslov)
        {
            var mesta = new List<string>();
            void Dodaj(string m0)
            {
                var m = Regex.Replace(m0 ?? "", @"\s+", " ").Trim(' ', '.', ',', ':', '-', '–', '(', ')');
                m = Regex.Replace(m, @"(?i)\s+(KP|CER|HU|RS|SRB|gr\.?|train|vlak|voz)$", "").Trim();
                if (m.Length < 3 || Regex.IsMatch(m, @"(?i)^(the|next|week|train|wagons?|kp|cer|to|at|on|in|and|please|time)$")) return;
                if (!mesta.Any(x => string.Equals(TekstUtil.Kljuc(x), TekstUtil.Kljuc(m), StringComparison.Ordinal))) mesta.Add(m);
            }
            var novo = Regex.Split(telo ?? "", @"(?im)^\s*(from|od|von|šalje|salje|sent|-{3,}\s*original)\s*:").First();
            foreach (Match x in Regex.Matches(novo, @"(?im)^\s*ETA\s*(?:[:\-]\s*)?(?:in\s+|at\s+|u\s+)?(?<m>\p{L}[\p{L}\-]+(?:[ \t]+\p{L}[\p{L}\-]+)?)[ \t]*(?=\r?$|[:,(]|[ \t]+\d)"))
                Dodaj(x.Groups["m"].Value);
            var odr = "";
            foreach (var t in new[] { novo, naslov ?? "" })
            {
                var o = Regex.Match(t, @"(?i)\b(?:train|vlak|voz|zug)\s+(?:to|za|nach|do)\s+(?<m>\p{L}[\p{L}\-]+)");
                if (!o.Success) o = Regex.Match(t, @"(?i)\bnext\s+(?<m>\p{L}[\p{L}\-]+)\s+train\b");
                if (o.Success && odr.Length == 0) { odr = o.Groups["m"].Value; Dodaj(odr); }
            }
            return (mesta, odr);
        }

        /// <summary>
        /// v3.8.2 (B6, N73): mesta iz redova „ETA X“ uz koja, pre sledećeg reda „ETA“, piše predaja između prevoznika („PKPC hand over to CER“, „predaja CER-u“).
        /// </summary>
        internal static List<string> MestaPredaje(string telo)
        {
            var rez = new List<string>();
            string mesto = null;
            foreach (var red in Regex.Split(telo ?? "", @"\r?\n"))
            {
                var m = Regex.Match(red, @"(?i)^\s*ETA\s*(?:[:\-]\s*)?(?:in\s+|at\s+|u\s+)?(?<m>\p{L}[\p{L}\-]+(?:[ \t]+\p{L}[\p{L}\-]+)?)[ \t]*(?=$|[:,(]|[ \t]+\d)");
                if (m.Success) mesto = m.Groups["m"].Value.Trim();
                if (mesto == null) continue;
                if (Regex.IsMatch(red, @"(?i)\b(?:hand(?:s|ed|ing)?[ \-]?over|handover|[üu]bergabe|predaj[aeu]\b)")) { rez.Add(mesto); mesto = null; }
            }
            return rez;
        }

        /// <summary>v3.8.2 (B6, N73): broj kola iz teksta najave („36x 2axle HB wagons“, „24 x 4-axle wagons“) – samo oblik „N x … wagons/vagona/kola“, 2–60.</summary>
        internal static int? KolaIzTeksta(string telo)
        {
            var m = Regex.Matches(telo ?? "", @"(?i)(?<![\d.,/])(?<n>\d{1,2})\s?x\s+(?:\d\s?-?\s?(?:axles?|os\p{L}*)\s+)?(?:\p{L}{1,8}\s+)?(?:wagons?|wagen|waggons?|vagon\p{L}*|kola)\b")
                .Cast<Match>().Select(x => int.Parse(x.Groups["n"].Value)).Where(x => x >= 2 && x <= 60).Distinct().ToList();
            return m.Count == 1 ? m[0] : (int?)null;
        }

        /// <summary>Delovi prevoznog puta / mesta predaje („Bogojevo/Erdut“, „Šid / Tovarnik“, „Erdut GR./Bogojevo“).</summary>
        internal static IEnumerable<string> DeloviPuta(string put) =>
            (put ?? "").Split('/', ',', '-', '–').Select(x => x.Trim()).Where(x => x.Length > 1);
    }
}
