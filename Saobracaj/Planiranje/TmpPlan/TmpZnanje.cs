using System;
using System.Collections.Generic;
using System.Linq;
using Saobracaj.Planiranje.Modeli;

namespace Saobracaj.Planiranje.TmpPlan
{
    // Znanje koje mašinovođi nedostaje, a pokrilo bi vozove iz grupe „Čeka mašinovođu“. Samo predlog za obuku: u bazu znanja se ništa ne upisuje.
    internal sealed class ZnanjeKojeFali
    {
        internal int DeSifra;
        internal string Osoba;
        internal int OJ;
        internal string Serija;                                         // null = nedostaje samo pruga
        internal List<string> Deonice = new List<string>();
        internal decimal Km;
        internal List<string> Vozovi = new List<string>();              // prevozi koje bi tada mogao da vozi na celom putu
        internal double Sati;
        internal string Sta { get { return string.Join("; ", (Serija == null ? new string[0] : new[] { "serija " + Serija }).Concat(Deonice)); } }
    }

    internal static class TmpZnanje
    {
        internal const string Razlog = "znanje koje nedostaje";
        private const int NajviseRedova = 20, NajviseDelova = 2;

        private sealed class Potreba
        {
            internal Covek C;
            internal HashSet<string> Sta = new HashSet<string>();       // „S<serija>“ i „P<pruga>“
            internal List<DeonicaRute> Deonice = new List<DeonicaRute>();
            internal string Serija, Voz;
            internal double Sati;
        }

        // Za svaki voz koji čeka: ko bi stigao i ima smenu za ceo put, a fali mu samo znanje. Korist je po čoveku i znanju, pa se redovi ne sabiraju.
        internal static List<ZnanjeKojeFali> Nadji(PlanTmp plan, UlazPlana u, TmpMreza mreza, TmpLjudi ljudi)
        {
            var l = new List<Potreba>();
            foreach (ProblemPlana x in plan.Problemi.Where(q => q.Vrsta == VrstaProblema.Neisplaniran && q.Razlog == RazlogNeisplaniranog.CekaMasinovodju && q.LokomotivaID.HasValue))
            {
                PrevozPosla v = u.Prevozi.FirstOrDefault(q => q.JobID == x.JobID && q.Grupa == x.Grupa);
                LokomotivaPlana lok = plan.Lok(x.LokomotivaID.Value);
                if (v == null || lok == null || lok.Serija == null || !v.OdID.HasValue || !v.DoID.HasValue) continue;
                PutVoza put = mreza.Voz(v.OdID.Value, v.DoID.Value, KlasaVoza.Za(lok.Serija), v.BrutoT, v.DuzinaM.HasValue ? v.DuzinaM + (lok.Serija.DuzinaM ?? 0) : null).FirstOrDefault();
                if (put == null) continue;
                DateTime spremna = v.RaspolozivOd.HasValue && v.RaspolozivOd.Value > u.Sada ? v.RaspolozivOd.Value : u.Sada;
                foreach (Covek c in ljudi.Svi)
                    if (Moze(c, plan, u, mreza, ljudi, v.OdID.Value, spremna, put.Trajanje.Minuta))
                    {
                        Potreba q = Fali(c, lok.Serija, put, u, ljudi);
                        if (q == null || q.Sta.Count == 0 || q.Sta.Count > NajviseDelova) continue;
                        q.Voz = v.Kljuc;
                        q.Sati = put.Trajanje.Minuta / 60.0;
                        l.Add(q);
                    }
            }
            var r = new List<ZnanjeKojeFali>();
            foreach (var g in l.GroupBy(q => ValueTuple.Create(q.C.Sifra, string.Join(",", q.Sta.OrderBy(w => w, StringComparer.Ordinal)))))
            {
                Potreba prva = g.First();
                List<Potreba> pokriva = l.Where(q => q.C == prva.C && q.Sta.IsSubsetOf(prva.Sta)).ToList();
                var z = new ZnanjeKojeFali { DeSifra = prva.C.Sifra, Osoba = prva.C.Osoba.Naziv, OJ = prva.C.Smene[0].OJ.Value, Serija = pokriva.Select(q => q.Serija).FirstOrDefault(q => q != null) };
                foreach (var d in pokriva.SelectMany(q => q.Deonice).GroupBy(q => q.PrugaID).OrderBy(q => q.Key))
                {
                    List<DeonicaRute> deo = d.GroupBy(q => q.VezaID).Select(q => q.First()).ToList();
                    decimal km = deo.Sum(q => q.Km);
                    z.Km += km;
                    z.Deonice.Add(Opis(d.Key, deo, u, mreza) + ", " + km.ToString("0.#") + " km");
                }
                z.Vozovi = pokriva.Select(q => q.Voz).Distinct().ToList();
                z.Sati = pokriva.Sum(q => q.Sati);
                r.Add(z);
            }
            return r.OrderByDescending(q => q.Vozovi.Count).ThenByDescending(q => q.Sati).ThenBy(q => q.Km).ThenBy(q => q.DeSifra).ThenBy(q => q.Sta, StringComparer.Ordinal).ToList();
        }

        // Smena, odmor i put od OJ dozvoljavaju ceo voz, a u planu tada nema drugi zadatak.
        private static bool Moze(Covek c, PlanTmp plan, UlazPlana u, TmpMreza mreza, TmpLjudi ljudi, int stanica, DateTime spremna, int min)
        {
            if (TmpLjudi.Sposoban(c.Osoba, spremna) != null) return false;
            TmpParametri p = u.Parametri;
            foreach (RadnikTmp r in c.Smene)
            {
                decimal? km = mreza.Km(r.OJ.Value, stanica);
                if (!km.HasValue || km.Value > p.Krugovi.Max()) continue;
                DateTime od = (r.Od > u.Sada ? r.Od : u.Sada).AddHours((double)(km.Value / p.BrzinaPutaOsoblja));
                if (od < spremna) od = spremna;
                DateTime doV = od.AddMinutes(min), kraj = r.Redovni ? r.Do.AddMinutes(p.ProduzenjeSmeneMin) : od.AddHours(p.MaxRadPozivH);
                if ((od - spremna).TotalHours > p.MaxCekanjeH || od >= r.Do || doV > kraj || od >= u.Kraj) continue;
                if (!ljudi.PraviloOdmoraVazi(r, od) || ljudi.Odsutan(c.Sifra, od, doV)) continue;
                if (plan.Osoblje.Any(m => m.DeSifra == c.Sifra && m.Od < doV && m.Do > od)) continue;
                return true;
            }
            return false;
        }

        // Null = znanje pruga ovog čoveka se ne može proceniti (ne zna nijednu seriju iz plana).
        private static Potreba Fali(Covek c, SerijaLok serija, PutVoza put, UlazPlana u, TmpLjudi ljudi)
        {
            if (!u.Lokomotive.Any(q => q.Serija != null && ljudi.ZnaSeriju(c, q.Serija))) return null;
            var r = new Potreba { C = c };
            if (!ljudi.ZnaSeriju(c, serija)) { r.Sta.Add("S" + serija.ID); r.Serija = serija.Oznaka; }
            List<DeonicaRute> d = put.Deonice;
            int[] mesta = ljudi.Mesta(d);
            for (int i = 0; i < d.Count; i++)
            {
                if (ljudi.ZnaDeonicu(c, d[i], mesta[i])) continue;
                int j = i;
                decimal km = 0;
                while (j < d.Count && !ljudi.ZnaDeonicu(c, d[j], mesta[j])) km += d[j++].Km;
                if (i == 0 || j == d.Count || km > u.Parametri.SpojBezZnanjaKm)
                    for (int k = i; k < j; k++) { r.Sta.Add("P" + d[k].PrugaID); r.Deonice.Add(d[k]); }
                i = j;
            }
            return r;
        }

        // Krajevi dela pruge po redosledu mesta na njoj.
        private static string Opis(int? pruga, List<DeonicaRute> deo, UlazPlana u, TmpMreza mreza)
        {
            var rb = new Dictionary<int, int>();
            foreach (MestoPruge m in u.Kontekst.MestaPruga.Where(q => q.PrugaID == pruga)) if (!rb.ContainsKey(m.StanicaID)) rb[m.StanicaID] = m.RB;
            List<int> mesta = deo.SelectMany(q => new[] { q.OdID, q.DoID }).Distinct().OrderBy(q => rb.ContainsKey(q) ? rb[q] : int.MaxValue).ToList();
            return mreza.Naziv(mesta[0]) + " – " + mreza.Naziv(mesta[mesta.Count - 1]);
        }

        internal static void Upisi(PlanTmp plan, UlazPlana u, TmpMreza mreza, TmpLjudi ljudi)
        {
            plan.Problemi.RemoveAll(x => x.Razlog == Razlog);
            if (u.Osoblje == null) return;
            int i = 0;
            foreach (ZnanjeKojeFali z in Nadji(plan, u, mreza, ljudi).Take(NajviseRedova))
                plan.Problemi.Add(new ProblemPlana
                {
                    Vrsta = VrstaProblema.Osoblje, Razlog = Razlog,
                    Opis = ++i + ". " + z.Osoba + " (OJ " + mreza.Naziv(z.OJ) + "): " + z.Sta + ". Vozova koje bi tada mogao da vozi: " + z.Vozovi.Count + " (ID " + string.Join(", ", z.Vozovi) + "), " + z.Sati.ToString("0.#") + " h vožnje."
                });
        }
    }
}
