using System;
using System.Collections.Generic;
using System.Linq;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.TmpPlan
{
    // Kasniji polazak zadatka u gotovom planu i deljenje vožnje u stanici u kojoj se smenjuje posada.
    internal static class TmpPomeranje
    {
        // Kad su kola odlaska spremna posle dolaska istog posla u ovom planu: po ETD-u, a bez njega 3 h posle dolaska (ukupno, sa pregledom i manevrom).
        internal static DateTime SpremnoPosleDolaska(PrevozPosla x, DateTime dolazak, TmpParametri p)
        {
            return x.ETD.HasValue ? (x.ETD.Value > dolazak ? x.ETD.Value : dolazak) : dolazak.AddMinutes(p.StajanjeKolaMin);
        }

        // Pomera zadatak i sve što od njega zavisi (iste lokomotive, ista kola, odlazak posle dolaska). Ništa se ne menja ako bi to pomerilo
        // ručni ili zaključan zadatak, voz uvelo u zatvor pruge, lokomotivu u servis ili polazak prebacilo iza kraja plana.
        internal static bool Pomeri(PlanTmp plan, UlazPlana u, TmpMreza mreza, ZadatakPlana prvi, DateTime novi, Func<ZadatakPlana, TimeSpan, bool> sme = null)
        {
            if (novi <= prvi.Polazak) return true;
            var polasci = new Dictionary<ZadatakPlana, DateTime> { { prvi, novi } };
            var red = new Queue<ZadatakPlana>();
            red.Enqueue(prvi);
            int koraka = 0;
            while (red.Count > 0)
            {
                if (++koraka > 2000) return false;
                ZadatakPlana z = red.Dequeue();
                TimeSpan za = polasci[z] - z.Polazak;
                if (z != prvi && z.Fiksan) return false;
                if (polasci[z] >= plan.Do && z.Polazak < plan.Do && !z.Nastavak) return false;
                if (mreza.KrozZatvor(z, za) || (sme != null && !sme(z, za))) return false;
                if (z.Lokomotive.Select(l => plan.Lok(l.LokomotivaID)).Any(l => l != null && l.Zauzece.Any(q => q.Od < z.Dolazak + za && q.Do > polasci[z]))) return false;
                foreach (ZadatakPlana q in plan.Zadaci.Where(q => q != z && !q.Stajanje && (q.Polazak > z.Polazak || (q.Polazak == z.Polazak && q.Dolazak >= z.Dolazak))))
                {
                    DateTime? od = null;
                    foreach (LokNaZadatku l in z.Lokomotive.Where(l => q.Uloga(l.LokomotivaID) != null)) { DateTime t = z.SlobodnaOd(l.LokomotivaID) + za; if (!od.HasValue || t > od.Value) od = t; }
                    if (q.Poslovi.Any(a => z.Poslovi.Any(b => a.Kljuc == b.Kljuc && a.Deo == b.Deo)) && (!od.HasValue || z.Dolazak + za > od.Value)) od = z.Dolazak + za;
                    if (z.Krajnji)
                        foreach (JobNaZadatku j in q.Poslovi.Where(a => a.Grupa == 2 && q.Vrsta == VrstaZadatka.Prevoz && z.Poslovi.Any(b => b.Grupa == 1 && b.JobID == a.JobID && b.Izvor == a.Izvor)))
                        {
                            PrevozPosla x = u.Prevozi.FirstOrDefault(p => p.Kljuc == j.Kljuc);
                            if (x == null || !x.CekaGrupu1) continue;
                            DateTime t = SpremnoPosleDolaska(x, z.Dolazak + za, u.Parametri);
                            if (!od.HasValue || t > od.Value) od = t;
                        }
                    DateTime tek;
                    if (!od.HasValue || od.Value <= (polasci.TryGetValue(q, out tek) ? tek : q.Polazak)) continue;
                    polasci[q] = od.Value;
                    red.Enqueue(q);
                }
            }
            foreach (KeyValuePair<ZadatakPlana, DateTime> x in polasci)
            {
                TimeSpan za = x.Value - x.Key.Polazak;
                x.Key.Polazak += za;
                x.Key.Dolazak += za;
                if (x.Key.KolaOd.HasValue && x.Key.Nastavak) x.Key.KolaOd += za;
            }
            return true;
        }

        // Vožnja se deli u mestu i (redni broj mesta na putu): prvi deo zadržava RB, a drugi je nov zadatak. Masa, trase i vremena su po delovima.
        internal static ZadatakPlana[] Podeli(TmpMreza mreza, ZadatakPlana z, int i)
        {
            List<KeyValuePair<int, DateTime>> pr = z.Prolasci();
            int n = z.Deonice.Count;
            ZadatakPlana b = z.Plitka();
            z = z.Plitka();
            b.RB = 0;
            b.Upozorenja = new List<string>();
            b.Nastavak = true;
            b.OdID = pr[i].Key;
            b.Polazak = pr[i].Value;
            b.KolaOd = z.Vrsta == VrstaZadatka.Prevoz ? pr[i].Value : (DateTime?)null;
            b.RucnoOsoblje = null;
            TrajanjeVoznje t = z.Trajanje;
            List<DeonicaRute> sve = z.Deonice;
            Deo(b, mreza, mreza.IsecakRute(sve, i, n, z.MasaT, z.DuzinaM), t);
            z.DoID = pr[i].Key;
            z.Dolazak = pr[i].Value;
            z.Krajnji = false;
            z.PauzaMin = 0;
            Deo(z, mreza, mreza.IsecakRute(sve, 0, i, z.MasaT, z.DuzinaM), t);
            mreza.RazdeliZatvor(z, b);
            return new[] { z, b };
        }

        // Obrnuto od deljenja: delovi iste vožnje (iste lokomotive i isti delovi vozova, bez drugog zadatka između) ponovo su jedan zadatak,
        // da nova podela posade krene od cele vožnje. Ručni i zaključani zadaci ostaju kako jesu.
        internal static void Spoji(PlanTmp plan, TmpMreza mreza)
        {
            foreach (ZadatakPlana a in plan.Zadaci.Where(z => z.Vrsta == VrstaZadatka.Prevoz).OrderBy(z => z.Polazak).ThenBy(z => z.RB).ToList())
                while (plan.Zadaci.Contains(a) && !a.Fiksan && !a.Krajnji)
                {
                    ZadatakPlana b = plan.Zadaci.Where(z => z != a && !z.Stajanje && z.Polazak >= a.Dolazak && z.Lokomotive.Any(l => a.Uloga(l.LokomotivaID) != null)).OrderBy(z => z.Polazak).ThenBy(z => z.RB).FirstOrDefault();
                    if (b == null || b.Fiksan || b.Vrsta != a.Vrsta || b.TekstRB != a.TekstRB || b.OdID != a.DoID || a.Deonice.Count == 0 || b.Deonice.Count == 0 || a.RucnoOsoblje != null || b.RucnoOsoblje != null || !IsteLokomotive(a, b) || !IstiDelovi(a, b)) break;
                    int min = a.TrajanjeMin + b.TrajanjeMin;
                    List<DeonicaRute> sve = a.Deonice.Concat(b.Deonice).ToList();
                    a.DoID = b.DoID;
                    a.Dolazak = a.Polazak.AddMinutes(min);
                    TmpMreza.SpojiZatvor(a, b);
                    a.Krajnji = b.Krajnji;
                    a.PauzaMin = b.PauzaMin;
                    Deo(a, mreza, mreza.IsecakRute(sve, 0, sve.Count, a.MasaT, a.DuzinaM), a.Trajanje);
                    plan.Zadaci.Remove(b);
                }
        }

        private static bool IsteLokomotive(ZadatakPlana a, ZadatakPlana b) { return a.Lokomotive.Count == b.Lokomotive.Count && a.Lokomotive.All(l => b.Uloga(l.LokomotivaID) == l.Uloga); }
        private static bool IstiDelovi(ZadatakPlana a, ZadatakPlana b) { return a.Poslovi.Count > 0 && a.Poslovi.Count == b.Poslovi.Count && a.Poslovi.All(x => b.Poslovi.Any(y => x.Kljuc == y.Kljuc && x.Deo == y.Deo)); }

        private static void Deo(ZadatakPlana z, TmpMreza mreza, Tuple<List<DeonicaRute>, List<DeoPuta>> d, TrajanjeVoznje t)
        {
            z.Deonice = d.Item1;
            z.Delovi = d.Item2;
            z.Km = d.Item1.Sum(x => x.Km);
            z.KmNajkrace = mreza.Km(z.OdID, z.DoID);
            z.ViaID = z.TekstRB.HasValue && z.ViaID.HasValue && z.Deonice.Take(z.Deonice.Count - 1).Any(x => x.DoID == z.ViaID) ? z.ViaID : null;
            if (t != null) z.Trajanje = new TrajanjeVoznje { Minuta = z.TrajanjeMin, Nivo = t.Nivo, Uzoraka = t.Uzoraka, Izbaceno = t.Izbaceno, Opis = t.Opis.StartsWith("srazmerno km: ") ? t.Opis : "srazmerno km: " + t.Opis };
        }
    }
}
