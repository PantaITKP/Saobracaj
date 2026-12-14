using System;
using System.Collections.Generic;
using System.Linq;
using Saobracaj.Planiranje.Modeli;

namespace Saobracaj.Planiranje.Pravila
{
    // Pravilo F (odluka korisnika 13.12.2026): lokomotive za sve taskove odjednom, a ne task po task.
    // Svaki task dobija „prethodnika“: početnu poziciju lokomotive ili prethodni task posle koga ista lokomotiva stiže na njegov polazak.
    // Cena veze = km prazne (rezi) vožnje od kraja prethodnog posla do početka sledećeg + minuti kašnjenja polaska (1 km po minutu).
    // Kad posao počinje tamo gde se prethodni završio, rezi vožnje nema: lokomotiva nastavlja.
    // Vuča: električna samo na EL rutu i samo pod mrežom; dizel na EL rutu samo kad nema druge (velika kazna).
    // Sve veze se biraju zajedno mađarskim algoritmom; plan se zatim primenjuje redom polazaka kroz običnu ponudu (TestOkruzenje).
    internal static class LanacLokomotiva
    {
        internal const double KaznaDizelNaElKm = 1000;
        internal const int NajviseKasniMin = 360;
        // Prethodni task se uzima u obzir samo ako se završava najviše toliko posle polaska sledećeg (inače je kasnjenje sigurno preveliko).
        private const int ProzorSati = 6;

        internal sealed class Plan
        {
            // Task → lokomotiva.
            internal readonly Dictionary<int, int> Lokomotiva = new Dictionary<int, int>();
            // Task → opis veze (za izveštaj).
            internal readonly Dictionary<int, string> Opis = new Dictionary<int, string>();
            internal decimal RezijaKm;
            internal int Rezija;
        }

        private sealed class Cvor
        {
            internal TaskOP Task;
            internal string Vuca;      // E, D ili "" (bilo koja)
            internal DateTime Polazak;
            internal DateTime Kraj;
        }

        // Taskovi koje treba pokriti (već imaju polazak); drugi = ostali taskovi u periodu (zauzetost i lokacija lokomotiva).
        internal static Plan Napravi(PlanKontekst k, IList<TaskOP> taskovi, IList<TaskOP> drugi, IDictionary<int, GpsLokacija> gps, DateTime sada)
        {
            var plan = new Plan();
            List<Cvor> cvorovi = taskovi.Where(t => t.Od.HasValue && t.Do.HasValue && t.Stanice.Count >= 2 && t.Lokomotive.Count == 0)
                .OrderBy(t => t.Od.Value).ThenBy(t => t.ID)
                .Select(t =>
                {
                    ElektroRute el = PonudaLokomotivaTaska.Elektrifikacija(k, t);
                    return new Cvor { Task = t, Vuca = el.Elektrificirana ? "E" : el.KmBezMreze > 0 ? "D" : "", Polazak = t.Od.Value, Kraj = t.Do.Value };
                }).ToList();
            if (cvorovi.Count == 0) return plan;

            var ids = new HashSet<int>(cvorovi.Select(c => c.Task.ID));
            List<TaskOP> ostali = drugi.Where(x => !ids.Contains(x.ID) && x.Status != StatusTaska.Storniran).ToList();
            DateTime prvi = cvorovi[0].Polazak;
            decimal brzina = k.Parametar("BRZINA_PRAZNE_VOZNJE_KMH", prvi, null, null, null, 50);
            Func<decimal, int> minuta = x => brzina > 0 ? (int)Math.Ceiling(x / brzina * 60) : 0;

            // Početne pozicije: lokomotiva u planiranju sa poznatom stanicom, kao u ponudi u trenutku prvog polaska.
            var lokomotive = new List<Tuple<LokomotivaOP, int, DateTime>>();
            foreach (LokomotivaOP l in k.Lokomotive.Where(x => x.UPlaniranju && !x.BezMasinovodje))
            {
                DateTime? slobodna;
                string izvor;
                int? st = PonudaLokomotivaTaska.Lokacija(k, l, ostali, new HashSet<int>(), gps, prvi, sada, out slobodna, out izvor);
                if (!st.HasValue) continue;
                lokomotive.Add(Tuple.Create(l, st.Value, slobodna.HasValue && slobodna.Value > sada ? slobodna.Value : sada));
            }

            // Rastojanja od polaznih stanica taskova (po celoj i po elektrificiranoj mreži).
            var sve = new Dictionary<int, Dictionary<int, decimal>>();
            var elektro = new Dictionary<int, Dictionary<int, decimal>>();
            foreach (int st in cvorovi.Select(c => c.Task.OdID).Distinct())
            {
                sve[st] = k.Graf.Rastojanja(st);
                elektro[st] = k.GrafElektro.Rastojanja(st);
            }
            Func<int, int, bool, decimal?> km = (od, doSt, el) =>
            {
                if (od == doSt) return 0;
                decimal d;
                return (el ? elektro[doSt] : sve[doSt]).TryGetValue(od, out d) ? d : (decimal?)null;
            };

            int nL = lokomotive.Count, nT = cvorovi.Count;
            var cena = new double[nT, nL + nT];
            for (int i = 0; i < nT; i++)
                for (int j = 0; j < nL + nT; j++) cena[i, j] = Madjarski.Nemoguce;

            for (int i = 0; i < nT; i++)
            {
                Cvor t = cvorovi[i];
                // Početna pozicija lokomotive.
                for (int j = 0; j < nL; j++)
                {
                    LokomotivaOP l = lokomotive[j].Item1;
                    if (l.Vuca == "E" && t.Vuca == "D") continue;
                    // Lokomotiva zauzeta u vremenu taska (drugi task ili kalendar) ne može biti početak lanca za njega.
                    if (ostali.Any(x => x.Lokomotive.Any(y => y.LokomotivaID == l.ID) && x.Od.HasValue && x.Do.HasValue && x.Od.Value < t.Kraj && x.Do.Value > t.Polazak)) continue;
                    if (k.Kalendar.Any(z => z.LokomotivaID == l.ID && z.Od < t.Kraj && z.Do > t.Polazak)) continue;
                    decimal? d = km(lokomotive[j].Item2, t.Task.OdID, l.Vuca == "E");
                    if (!d.HasValue) continue;
                    DateTime stize = lokomotive[j].Item3.AddMinutes(minuta(d.Value));
                    double kasni = Math.Max(0, (stize - t.Polazak).TotalMinutes);
                    if (kasni > NajviseKasniMin) continue;
                    double kazna = l.Vuca == "D" && t.Vuca == "E" ? KaznaDizelNaElKm : 0;
                    cena[i, j] = (double)d.Value + kasni + kazna;
                }
                // Prethodni task: ista lokomotiva nastavlja.
                for (int p = 0; p < nT; p++)
                {
                    Cvor x = cvorovi[p];
                    if (p == i || x.Polazak >= t.Polazak || x.Kraj > t.Polazak.AddHours(ProzorSati)) continue;
                    // Posle EL taska lokomotiva može biti električna, pa ne sme na rutu bez mreže; posle dizel taska je sigurno dizel.
                    if (x.Vuca == "E" && t.Vuca == "D") continue;
                    bool el = x.Vuca == "E";
                    decimal? d = km(x.Task.DoID, t.Task.OdID, el);
                    if (!d.HasValue) continue;
                    DateTime stize = x.Kraj.AddMinutes(minuta(d.Value));
                    double kasni = Math.Max(0, (stize - t.Polazak).TotalMinutes);
                    if (kasni > NajviseKasniMin) continue;
                    double kazna = x.Vuca == "D" && t.Vuca == "E" ? KaznaDizelNaElKm : 0;
                    cena[i, nL + p] = (double)d.Value + kasni + kazna;
                }
            }

            int[] izbor = Madjarski.Resi(cena);
            // Lanci po redosledu polaska: prethodnik je već rešen.
            for (int i = 0; i < nT; i++)
            {
                int j = izbor[i];
                if (j < 0) continue;
                Cvor t = cvorovi[i];
                int lok;
                decimal d;
                string opis;
                if (j < nL)
                {
                    lok = lokomotive[j].Item1.ID;
                    d = km(lokomotive[j].Item2, t.Task.OdID, lokomotive[j].Item1.Vuca == "E") ?? 0;
                    opis = lokomotive[j].Item1.Broj + " iz " + k.Naziv(lokomotive[j].Item2);
                }
                else
                {
                    Cvor x = cvorovi[j - nL];
                    if (!plan.Lokomotiva.TryGetValue(x.Task.ID, out lok)) continue;
                    d = km(x.Task.DoID, t.Task.OdID, x.Vuca == "E") ?? 0;
                    opis = "nastavlja posle taska " + x.Task.ID + " (" + k.Naziv(x.Task.DoID) + ")";
                }
                plan.Lokomotiva[t.Task.ID] = lok;
                plan.Opis[t.Task.ID] = opis + (d > 0 ? ", rezi " + d.ToString("N0") + " km" : ", bez rezi vožnje");
                if (d > 0) { plan.Rezija++; plan.RezijaKm += d; }
            }
            return plan;
        }
    }
}
