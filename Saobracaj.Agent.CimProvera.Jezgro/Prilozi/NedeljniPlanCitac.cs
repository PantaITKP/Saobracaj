using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Saobracaj.Agent.CimProvera.Prilozi
{
    /// <summary>Jedan voz iz nedeljnog plana (v3.3.11, A5).</summary>
    internal sealed class StavkaPlana
    {
        public string Oznaka = "";        // kako piše u planu („SAD-HER 89“)
        public string OznakaNorm = "";    // „SADHER89“ (OznakaSatla)
        public string Od = "", Do = "";   // blok plana („Novi Sad“ → „Wanne-Eickel“)
        public DateTime Datum;            // dan iz zaglavlja kolone
        public char Status = 'P';         // P planiran, C otkazan, E ekstra, X odbijen, R ponovo naručen
        public DateTime? Vreme;           // LOCO PLAN: ARR Subotice (predaja na granici), inače ARR / DEP Novi Sad
        public string VremeMesto = "";
        public bool Otkazan => Status == 'C' || Status == 'X';
    }

    /// <summary>Nedeljni plan šatla („WEEK PLAN: NOVI SAD-HERNE“, „Week 50/2026“).</summary>
    internal sealed class PlanNedelje
    {
        public int Nedelja, Godina;
        public string Naslov = "";
        public List<StavkaPlana> Stavke = new List<StavkaPlana>();
        public string Opis => "nedeljni plan W" + Nedelja + "/" + Godina + (Naslov.Length > 0 ? " (" + Naslov + ")" : "") + ", " + Stavke.Count + " vozova";
    }

    /// <summary>
    /// v3.3.11 (A5): nedeljni plan šatla (UID 2278 / 3263 / 3326 „Novi Sad - Herne plan week 50 UPD 3.xlsx“). List „Week plan“: blok od tri reda po smeru
    /// (red „Od | Do | status po danu“, red oznake voza u koloni dana, red lokomotive); list „LOCO PLAN“: kolona po oznaci voza ispod reda „INDEX“ sa
    /// vremenima „ARR Subotice“, „DEP Novi Sad“… Čita se samo kolona sa oznakom; datumi van godine plana (formule – 2153, 2280) se ne uzimaju.
    /// </summary>
    internal static class NedeljniPlanCitac
    {
        private static readonly Regex NedeljaRx = new Regex(@"(?i)^\s*week\s*(\d{1,2})\s*/\s*(\d{4})\s*$");
        private static readonly Regex NaslovRx = new Regex(@"(?i)^\s*week\s*plan\s*:?\s*(.*)$");
        private static readonly Regex OznakaRx = new Regex(@"^\s*([A-Za-z]{3})\s*-\s*([A-Za-z]{3})\s*(\d{2,3})\s*$");

        /// <summary>Oznaka voza šatla („SAD-HER 89“, „SAD-HER89“, „HER - SAD 91“) → „SADHER89“; inače "". Samo dve grupe od 3 slova sa crticom i 2–3 cifre.</summary>
        internal static string OznakaSatla(string tekst)
        {
            var m = Regex.Match(tekst ?? "", @"(?<![\p{L}\d])([A-Za-z]{3})\s*-\s*([A-Za-z]{3})\s*(\d{2,3})(?![\p{L}\d])");
            return m.Success ? (m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value).ToUpperInvariant() : "";
        }

        /// <summary>Sadržaj je nedeljni plan: „WEEK PLAN“ i „Week NN/GGGG“ u prvih 15 redova.</summary>
        internal static bool JePlan(IList<string[]> redovi)
        {
            var prvi = (redovi ?? new List<string[]>()).Take(15).SelectMany(r => r ?? new string[0]).ToList();
            return prvi.Any(c => NaslovRx.IsMatch(c ?? "")) && prvi.Any(c => NedeljaRx.IsMatch(c ?? ""));
        }

        private static string C(string[] r, int i) => r != null && i >= 0 && i < r.Length ? (r[i] ?? "").Trim() : "";

        internal static DateTime? Datum(string s)
        {
            s = (s ?? "").Trim();
            if (s.Length == 0) return null;
            DateTime d;
            // code-review 3.3.11: prvo evropski oblik (dd.MM.yyyy) – „05.12.2026“ je 5. decembar, ne 12. maj; invarijantni oblik samo za vrednosti ćelija datuma
            if (DateTime.TryParseExact(s, new[] { "dd.MM.yyyy", "d.M.yyyy", "dd.MM.yyyy HH:mm", "d.M.yyyy H:mm", "dd.MM.yyyy HH:mm:ss", "d.M.yyyy H:mm:ss", "dd.MM.yyyy.", "d.M.yyyy.", "yyyy-MM-dd", "yyyy-MM-dd HH:mm:ss" },
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) return d;
            if (Regex.IsMatch(s, @"^\d{1,2}\.\d{1,2}\.")) return null;
            if (DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) return d;
            return null;
        }

        /// <summary>Plan iz redova Excel-a (svi vidljivi listovi redom); null kada sadržaj nije plan ili nema nijednog voza.</summary>
        internal static PlanNedelje Procitaj(IList<string[]> redovi)
        {
            if (redovi == null || !JePlan(redovi)) return null;
            var plan = new PlanNedelje();
            int i = 0;
            for (; i < redovi.Count; i++)
            {
                var r = redovi[i];
                foreach (var c in r ?? new string[0])
                {
                    var n = NaslovRx.Match(c ?? ""); if (n.Success && plan.Naslov.Length == 0) plan.Naslov = n.Groups[1].Value.Trim();
                    var w = NedeljaRx.Match(c ?? ""); if (w.Success) { plan.Nedelja = int.Parse(w.Groups[1].Value); plan.Godina = int.Parse(w.Groups[2].Value); }
                }
                if (plan.Godina > 0) break;
            }
            // red sa datumima (≥ 3 datuma godine plana) – kolona → dan
            var dani = new Dictionary<int, DateTime>();
            for (i++; i < redovi.Count && dani.Count == 0; i++)
            {
                var r = redovi[i] ?? new string[0];
                var d = new Dictionary<int, DateTime>();
                for (int k = 0; k < r.Length; k++) { var x = Datum(r[k]); if (x.HasValue && Math.Abs(x.Value.Year - plan.Godina) <= 1) d[k] = x.Value.Date; }
                if (d.Count >= 3) dani = d;
            }
            if (dani.Count == 0) return null;
            // blokovi: red „Od | Do | P …“, ispod u istim kolonama oznake vozova
            string od = "", doS = ""; Dictionary<int, char> status = null; int blokRed = -1;
            for (; i < redovi.Count; i++)
            {
                var r = redovi[i] ?? new string[0];
                var prva = C(r, 0);
                if (Regex.IsMatch(prva, @"(?i)^(legend|note|napomena)") || r.Any(c => Regex.IsMatch(c ?? "", @"^\s*INDEX\s*$"))) break;
                if (prva.Length > 0 && C(r, 1).Length > 0 && !Regex.IsMatch(prva, @"(?i)^from\b"))
                {
                    od = prva; doS = C(r, 1); blokRed = i;
                    status = new Dictionary<int, char>();
                    foreach (var k in dani.Keys) { var s = C(r, k); if (Regex.IsMatch(s, @"^[PCEXRpcexr]$")) status[k] = char.ToUpperInvariant(s[0]); }
                    continue;
                }
                if (status == null || i - blokRed > 3) continue;
                foreach (var k in dani.Keys)
                {
                    var o = C(r, k);
                    if (!OznakaRx.IsMatch(o)) continue;
                    plan.Stavke.Add(new StavkaPlana { Oznaka = Regex.Replace(o, @"\s+", " "), OznakaNorm = OznakaSatla(o), Od = od, Do = doS, Datum = dani[k], Status = status.TryGetValue(k, out var st) ? st : 'P' });
                }
            }
            // LOCO PLAN: red „INDEX“ – kolona → oznaka; redovi „ARR Subotice“ / „DEP Novi Sad“ … sa vremenom u kolonama oznaka
            for (; i < redovi.Count; i++)
            {
                var r = redovi[i] ?? new string[0];
                int ki = Array.FindIndex(r, c => Regex.IsMatch(c ?? "", @"^\s*INDEX\s*$"));
                if (ki < 0) continue;
                var kolone = new Dictionary<int, string>();
                for (int k = ki + 1; k < r.Length; k++) { var on = OznakaSatla(C(r, k)); if (on.Length > 0 && OznakaRx.IsMatch(C(r, k))) kolone[k] = on; }
                for (int j = i + 1; j < redovi.Count; j++)
                {
                    var t = redovi[j] ?? new string[0];
                    if (t.Any(c => Regex.IsMatch(c ?? "", @"^\s*(INDEX|Path:)\s*$"))) break;
                    var natpis = C(t, ki);
                    int prioritet = Regex.IsMatch(natpis, @"(?i)^ARR\s+Subotic") ? 3 : Regex.IsMatch(natpis, @"(?i)^ARR\s+Novi\s*Sad") ? 2 : Regex.IsMatch(natpis, @"(?i)^DEP\s+Novi\s*Sad") ? 1 : 0;
                    if (prioritet == 0) continue;
                    foreach (var kv in kolone)
                    {
                        var v = Datum(C(t, kv.Key));
                        if (!v.HasValue || Math.Abs(v.Value.Year - plan.Godina) > 1 || v.Value.TimeOfDay == TimeSpan.Zero) continue;
                        foreach (var s in plan.Stavke.Where(x => x.OznakaNorm == kv.Value))
                        {
                            int bio = s.VremeMesto.StartsWith("ARR Subotic", StringComparison.OrdinalIgnoreCase) ? 3 : s.VremeMesto.StartsWith("ARR Novi", StringComparison.OrdinalIgnoreCase) ? 2 : s.VremeMesto.Length > 0 ? 1 : 0;
                            if (prioritet > bio) { s.Vreme = v; s.VremeMesto = natpis; }
                        }
                    }
                }
            }
            return plan.Stavke.Count == 0 ? null : plan;
        }
    }
}
