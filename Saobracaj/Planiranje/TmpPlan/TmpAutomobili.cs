using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.TmpPlan
{
    // Službeni automobil u planu (dorada v4, odeljak 2).
    internal sealed class AutoPlana
    {
        internal int ID;                    // idVehicles iz GPS-a
        internal string Oznaka, Model;
        internal int? StanicaID;
        internal string IzvorPozicije;      // GPS, RUCNO
        internal DateTime? VremePozicije;
        internal decimal? KmDoStanice;
        internal double? Lat, Lon, Brzina;
        internal DateTime SlobodanOd;
        internal bool UPlanu = true;
        internal bool Iskljucen;
        internal string Razlog;             // zašto se ne koristi

        internal AutoPlana Kopija() { return (AutoPlana)MemberwiseClone(); }

        internal const string OznakaIskljucenog = "isključen – ";

        internal void Iskljuci(string ko, DateTime kada, string razlog)
        {
            UPlanu = false;
            Iskljucen = true;
            Razlog = OznakaIskljucenog + ko + ", " + kada.ToString("dd.MM. HH:mm") + (string.IsNullOrWhiteSpace(razlog) ? "" : ", " + razlog.Trim());
        }

        internal bool KreceSe { get { return Brzina > TmpAutomobili.StojiKmh; } }

        // „M/Ruma-RV (BG-1620-RV)“ → „BG-1620-RV“: na tablici i u tekstu piše registracija.
        internal string Registracija
        {
            get
            {
                string s = Oznaka ?? "";
                int a = s.IndexOf('('), b = s.IndexOf(')');
                return (a >= 0 && b > a ? s.Substring(a + 1, b - a - 1) : s).Replace('*', '-').Trim();
            }
        }
    }

    // Poslednji zapis vozila iz GPS-a.
    internal sealed class TackaAuta
    {
        internal int ID;
        internal string Oznaka, Model;
        internal double? Lat, Lon, Brzina;
        internal DateTime? Vreme;
    }

    // Gde je automobil i od kada je slobodan, kako je upisao korisnik (važi umesto GPS-a).
    internal sealed class RucnoMestoAuta
    {
        internal int StanicaID;
        internal DateTime SlobodanOd, Uneto;
    }

    internal static class TmpAutomobili
    {
        internal const int Cisterna = 2910, Vagon = 2964;
        internal const double StojiKmh = 2;             // GPS šum dok vozilo stoji
        private const double IstoMestoKm = 3;           // OJ stanica u istom mestu ima prednost iako je druga nešto bliža

        internal static List<AutoPlana> Napravi(IEnumerable<TackaAuta> tacke, Dictionary<int, double[]> stanice, HashSet<int> oj, Dictionary<int, RucnoMestoAuta> rucna, DateTime sada, TmpParametri p)
        {
            var l = new List<AutoPlana>();
            CultureInfo sr = CultureInfo.GetCultureInfo("sr-Latn-RS");
            foreach (TackaAuta t in tacke.Where(q => q.ID != Cisterna && q.ID != Vagon).OrderBy(q => q.Oznaka, StringComparer.OrdinalIgnoreCase).ThenBy(q => q.ID))
            {
                var a = new AutoPlana { ID = t.ID, Oznaka = t.Oznaka, Model = t.Model, Lat = t.Lat, Lon = t.Lon, Brzina = t.Brzina, VremePozicije = t.Vreme, SlobodanOd = sada };
                l.Add(a);
                if (t.Lat.HasValue && t.Lon.HasValue)
                {
                    double naj = double.MaxValue, najOJ = double.MaxValue;
                    int? st = null, stOJ = null;
                    foreach (KeyValuePair<int, double[]> s in stanice.OrderBy(q => q.Key))
                    {
                        double km = GpsLokacije.KmVazdusno(t.Lat.Value, t.Lon.Value, s.Value[0], s.Value[1]) * PuteviAuta.ProcenaFaktor;
                        if (km < naj) { naj = km; st = s.Key; }
                        if (oj.Contains(s.Key) && km < najOJ) { najOJ = km; stOJ = s.Key; }
                    }
                    if (stOJ.HasValue && najOJ <= naj + IstoMestoKm) { st = stOJ; naj = najOJ; }
                    a.StanicaID = st;
                    if (st.HasValue) a.KmDoStanice = Math.Round((decimal)naj, 2);
                    a.IzvorPozicije = "GPS";
                }
                RucnoMestoAuta r;
                if (rucna.TryGetValue(t.ID, out r))
                {
                    a.StanicaID = r.StanicaID;
                    a.IzvorPozicije = "RUCNO";
                    a.VremePozicije = r.Uneto;
                    a.KmDoStanice = null;
                    if (r.SlobodanOd > sada) a.SlobodanOd = r.SlobodanOd;
                    continue;
                }
                double h = t.Vreme.HasValue ? (sada - t.Vreme.Value).TotalHours : 0;
                if (!a.StanicaID.HasValue || !t.Vreme.HasValue) Van(a, "nema GPS pozicije; upisati gde je");
                else if (h > p.AutoGpsH) Van(a, "GPS pozicija je stara " + (h >= 48 ? (h / 24).ToString("0") + " dana" : h.ToString("0") + " h") + "; potvrditi gde je");
                else if (a.KreceSe) Van(a, "kreće se (" + t.Brzina.Value.ToString("0") + " km/h); upisati gde i kada će biti slobodan");
                else if ((double)a.KmDoStanice.Value > p.AutoStaniceKm) Van(a, a.KmDoStanice.Value.ToString("0.#", sr) + " km od najbliže stanice; upisati gde je");
            }
            return l;
        }

        private static void Van(AutoPlana a, string razlog) { a.UPlanu = false; a.Razlog = razlog; }
    }
}
