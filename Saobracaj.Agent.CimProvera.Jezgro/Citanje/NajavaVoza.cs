using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Saobracaj.Agent.CimProvera.Citanje
{
    /// <summary>
    /// v2.8.3: najava (ili otkaz) voza – formular „Najava voza / Train announcement / Zuganmeldung“. Nije tovarni list i ne proverava se;
    /// za log se čitaju samo broj voza, otpravna i uputna stanica, broj kola, težina, dužina i ETA.
    /// </summary>
    internal static class NajavaVoza
    {
        /// <summary>
        /// v3.3.2 (E2, „Copy of LOGRAIL KP.xlsx“): planirana predaja iz najave partnera – „Predviđeni datum i vrijeme predaje … | 10.01.2025. u 03:00 h“ i
        /// „Kolodvor primopredaje … | Tovarnik / Šid“ → događaj ETA (mesto: naša granična stanica). Datum se ne proverava (stari primeri su namerni).
        /// </summary>
        internal static Radionica.Dogadjaj PredajaIzNajave(string tekst, Func<string, (int? id, string naziv)> stanica)
        {
            var t = tekst ?? "";
            var v = System.Text.RegularExpressions.Regex.Match(t, @"(?im)^[^\n|]*(predaj|primopredaj|handover)[^\n|]*\|\s*(\d{1,2})\.\s?(\d{1,2})\.\s?(\d{4})\.?\s*(?:u\s*)?(\d{1,2})[:.](\d{2})");
            if (!v.Success) return null;
            var mz = System.Text.RegularExpressions.Regex.Match(t, @"(?im)^[^\n|]*(kolodvor primopredaj\w*|handover station|stanica primopredaj\w*|stanica predaj\w*)[^\n|]*\|\s*([^\n|]+)");
            var mesto = mz.Success ? mz.Groups[2].Value.Trim() : "";
            DateTime dt;
            try { dt = new DateTime(int.Parse(v.Groups[4].Value), int.Parse(v.Groups[3].Value), int.Parse(v.Groups[2].Value), int.Parse(v.Groups[5].Value), int.Parse(v.Groups[6].Value), 0); }
            catch { return null; }
            var zona = TimeZoneInfo.FindSystemTimeZoneById("Central European Standard Time");
            var d = new Radionica.Dogadjaj { Tip = "ETA", Vreme = new DateTimeOffset(dt, zona.GetUtcOffset(dt)), VremeTekst = dt.ToString("dd.MM.yyyy HH:mm"), VremenskaZona = "CET",
                Recenica = v.Value.Trim(), Jezik = "hr", Pouzdanost = 90, Izraz = "najava partnera (predaja)" };
            // „Tovarnik / Šid“: naša strana je stanica koju šifarnik prepozna (Šid gr.)
            // primopredaja je na granici – prvo granična varijanta („Šid gr.“), pa naziv kako piše
            foreach (var deo in mesto.Split('/', ',', '-').Select(x => x.Trim()).Where(x => x.Length > 1).Reverse())
            {
                var (id, naziv) = Regex.IsMatch(deo, @"(?i)\bgr\.?$") ? (null, null) : stanica?.Invoke(deo + " gr.") ?? (null, null);
                if (!id.HasValue) (id, naziv) = stanica?.Invoke(deo) ?? (null, null);
                if (id.HasValue) { d.MestoID = id; d.MestoTekst = naziv ?? deo; break; }
            }
            if (d.MestoTekst.Length == 0) d.MestoTekst = mesto;
            return d;
        }

        /// <summary>
        /// Registar R-L133 (UID 1502 Word „Najava voza Zemun – Ljubljana Zalog“, „*ETA ŠID: 02.12.2026. 14:00“): ETA iz formulara najave voza KP – iz opisa
        /// dokumenta („… ETA ŠID 02.12.2026. 14:00 (ne proverava se)“, <see cref="Opis"/>) ili iz teksta formulara. Samo uz sat (ETA bez sata nije događaj);
        /// zona CET (Europe/Belgrade). Mesto: naša granična stanica kada je šifarnik prepozna („Šid“ → „Šid gr.“).
        /// </summary>
        internal static Radionica.Dogadjaj EtaIzNajave(string tekst, Func<string, (int? id, string naziv)> stanica)
        {
            var t = tekst ?? "";
            string mesto = "";
            var v = Regex.Match(t, @"(?i)\bETA\b[ \t]*(?<m>\p{L}[\p{L}.\- ]{0,30}?)?[ \t]*:?[ \t]*(?<d>\d{1,2})\.(?<mo>\d{1,2})\.(?<g>\d{4})\.?\s+(?<h>\d{1,2}):(?<mi>\d{2})");
            if (v.Success) mesto = v.Groups["m"].Value.Trim();
            else
            {
                var p = Procitaj(t);
                if (!p.TryGetValue("eta", out var eta)) return null;
                v = Regex.Match(eta, @"(?<d>\d{1,2})\.(?<mo>\d{1,2})\.(?<g>\d{4})\.?\s+(?<h>\d{1,2}):(?<mi>\d{2})");
                if (!v.Success) return null;
                mesto = p.TryGetValue("eta_mesto", out var em) ? em : "";
            }
            DateTime dt;
            try { dt = new DateTime(int.Parse(v.Groups["g"].Value), int.Parse(v.Groups["mo"].Value), int.Parse(v.Groups["d"].Value), int.Parse(v.Groups["h"].Value), int.Parse(v.Groups["mi"].Value), 0); }
            catch { return null; }
            var zona = TimeZoneInfo.FindSystemTimeZoneById("Central European Standard Time");
            var d = new Radionica.Dogadjaj { Tip = "ETA", Vreme = new DateTimeOffset(dt, zona.GetUtcOffset(dt)), VremeTekst = dt.ToString("dd.MM.yyyy HH:mm"), VremenskaZona = "CET",
                Recenica = v.Value.Trim(), Jezik = "sr", Pouzdanost = 85, Izraz = "najava voza (ETA)" };
            PostaviMesto(d, mesto, stanica);
            return d;
        }

        /// <summary>Mesto predaje („Tovarnik / Šid“): prvo granična varijanta naše stanice („Šid gr.“), pa naziv kako piše.</summary>
        private static void PostaviMesto(Radionica.Dogadjaj d, string mesto, Func<string, (int? id, string naziv)> stanica)
        {
            foreach (var deo in (mesto ?? "").Split('/', ',', '-').Select(x => x.Trim()).Where(x => x.Length > 1).Reverse())
            {
                var (id, naziv) = Regex.IsMatch(deo, @"(?i)\bgr\.?$") ? (null, null) : stanica?.Invoke(deo + " gr.") ?? (null, null);
                if (!id.HasValue) (id, naziv) = stanica?.Invoke(deo) ?? (null, null);
                if (id.HasValue) { d.MestoID = id; d.MestoTekst = naziv ?? deo; break; }
            }
            if (d.MestoTekst.Length == 0) d.MestoTekst = mesto ?? "";
        }

        /// <summary>v3.3.2 (E2): dužina voza iz najave („Dužina vlaka / train lenght (m) | 420“), m; null kada nije navedena.</summary>
        internal static decimal? DuzinaIzNajave(string tekst)
        {
            var m = System.Text.RegularExpressions.Regex.Match(tekst ?? "", @"(?im)^[^\n|]*(du[žz]ina vlaka|du[žz]ina voza|train len\w*)[^\n|]*\|\s*(\d{2,4}(?:[.,]\d+)?)");
            return m.Success && decimal.TryParse(m.Groups[2].Value.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) && v >= 20 && v <= 1500 ? v : (decimal?)null;
        }

        internal static readonly string[] Natpisi =
        {
            "najava voza", "train announcement", "zuganmeldung", "otkaz voza", "train cancellation", "zugkundigung", "zugkündigung",
            "наява на влак", "најава воза", "najava vlaka", "avizare tren",
        };

        private static readonly (string polje, string[] natpisi)[] Polja =
        {
            // v3.3.11 (X2, UID 3137/3366 Bulmarket PREDAVIZO): i bugarski natpisi srpsko-bugarskog formulara (vrednost je posle poslednjeg natpisa u redu)
            ("voz", new[] { "zugnummer", "train number", "broj voza", "номер влак", "номер  влак" }),
            ("od", new[] { "versandbahnhof", "forwarding station", "otpravna stanica", "отправна гара" }),
            ("do", new[] { "bestimmungsbahnhof", "station of destination", "uputna stanica", "получаваща гара" }),
            ("kola", new[] { "anzahl der wagen", "number of wagon", "number of wagons", "broj kola", "брой вагони" }),
            ("tezina", new[] { "zug bruto gewicht", "train brutoweight", "train gross weight", "težina voza", "tezina voza", "бруто тона на влака" }),
            ("duzina", new[] { "zuglänge", "zuglange", "trainlength", "train length", "dužina voza", "duzina voza", "дължина" }),
            ("predaja", new[] { "predviđena predaja", "predvidjena predaja", "предвидено предаване", "voz će biti primljen dana", "voz ce biti primljen dana" }),
        };

        /// <summary>Vrednost posle poslednjeg natpisa polja u redu („BROJ VOZA   TRAIN NUMBER   ZUGNUMMER   48080“ → „48080“).</summary>
        internal static Dictionary<string, string> Procitaj(string tekst)
        {
            var rez = new Dictionary<string, string>();
            var redovi = (tekst ?? "").Replace("\r", "").Split('\n');
            for (int i = 0; i < redovi.Length; i++)
            {
                var red = redovi[i];
                foreach (var (polje, natpisi) in Polja)
                {
                    // X2: predaja sa satom (odgovor susedne uprave „Voz će biti primljen dana: 13.12.2026. 00:40“) ima prednost nad datumom bez sata
                    if (rez.ContainsKey(polje) && !(polje == "predaja" && !rez[polje].Contains(":"))) continue;
                    int kraj = -1;
                    foreach (var n in natpisi)
                    {
                        var j = LastIndex(red, n);
                        if (j >= 0) kraj = System.Math.Max(kraj, j + n.Length);
                    }
                    if (kraj < 0) continue;
                    var v = Regex.Replace(red.Substring(kraj), @"\s+", " ").Trim(' ', ':', '-', '–', '|');
                    // X2: ostatak natpisa („ДАТА | 13.12.2026“, „DANA . U SATI“) – vrednost počinje od prve cifre ili slova koje nije deo natpisa
                    if (polje == "predaja") { var dm = Regex.Match(v, @"\d{1,2}\.\s?\d{1,2}\.\s?\d{4}\.?(?:\s+\d{1,2}[:.]\d{2})?"); v = dm.Success ? dm.Value : ""; }
                    if (v.Length > 0 && v.Length <= 80) rez[polje] = v;
                }
                if (!rez.ContainsKey("eta") && Regex.IsMatch(red, @"\bETA\b", RegexOptions.IgnoreCase))
                {
                    var okolina = red + " " + (i + 1 < redovi.Length ? redovi[i + 1] : "");
                    var m = Regex.Match(okolina, @"\b\d{1,2}\.\d{1,2}\.\d{4}\.?(?:\s+\d{1,2}:\d{2})?");
                    if (m.Success) rez["eta"] = m.Value.Trim();
                    // registar R-L133 (UID 1502 „*ETA ŠID: 02.12.2026. 14:00“): mesto predaje uz ETA
                    var mm = Regex.Match(red, @"(?i)\bETA\b[ \t]*(?<m>\p{L}[\p{L}.\- ]{1,30}?)[ \t]*:");
                    if (m.Success && mm.Success) rez["eta_mesto"] = mm.Groups["m"].Value.Trim();
                }
            }
            return rez;
        }

        private static int LastIndex(string s, string n) => s.ToLowerInvariant().LastIndexOf(n.ToLowerInvariant(), System.StringComparison.Ordinal);

        /// <summary>„najava voza 48080: Lüleburgaz - 3510445 → Crveni Krst …, 5 kola, 156t, 105 m, ETA 15.11.2026 02:40 (ne proverava se)“.</summary>
        internal static string Opis(string tekst)
        {
            var p = Procitaj(tekst);
            string V(string k) => p.TryGetValue(k, out var v) ? v : null;
            var delovi = new List<string>();
            if (V("od") != null || V("do") != null) delovi.Add((V("od") ?? "?") + " → " + (V("do") ?? "?"));
            if (V("kola") != null) delovi.Add(V("kola") + " kola");
            if (V("tezina") != null) delovi.Add("težina " + V("tezina"));
            if (V("duzina") != null) delovi.Add("dužina " + V("duzina"));
            if (V("eta") != null) delovi.Add("ETA " + (V("eta_mesto") != null ? V("eta_mesto") + " " : "") + V("eta"));
            else if (V("predaja") != null) delovi.Add("ETA " + V("predaja"));
            return "najava voza" + (V("voz") != null ? " " + V("voz") : "") + (delovi.Count > 0 ? ": " + string.Join(", ", delovi) : "") + " (ne proverava se)";
        }
    }
}
