using System;
using System.Collections.Generic;
using System.Linq;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.TmpPlan
{
    // Preračun posle ručne izmene ili svežih podataka: zadaci i mašinovođe koji i dalje važe ostaju kako jesu, a ponovo se bira samo ono što je izmena poremetila.
    // Zadržani zadatak se dok traje preračun ponaša kao zaključan, sa svojim čovekom; posle toga se oznake skidaju.
    internal static class TmpZadrzavanje
    {
        internal static void Zadrzi(PlanTmp plan, UlazPlana u, TmpMreza mreza, TmpLjudi ljudi)
        {
            List<ZadatakPlana> svi = plan.Zadaci.Where(z => !z.Stajanje).OrderBy(z => z.Polazak).ThenBy(z => z.Dolazak).ThenBy(z => z.RB).ToList();
            var ostaju = new HashSet<ZadatakPlana>(svi);
            var redovi = plan.Osoblje.Where(m => m.Uloga == PonudaOsoblja.UlogaMasinovodja && m.DeSifra.HasValue).ToLookup(m => m.ZadatakRB);
            var rucni = new HashSet<ZadatakPlana>(svi.Where(z => redovi[z.RB].Any(m => m.Izvor == IzvorOsobe.Rucno) || (z.RucnoOsoblje != null && z.RucnoOsoblje.Any(m => m.Uloga == PonudaOsoblja.UlogaMasinovodja))));
            Func<ZadatakPlana, int, MestoOsoblja> red = (z, lok) => redovi[z.RB].FirstOrDefault(m => (m.LokomotivaID ?? z.Vucna) == lok);
            foreach (ZadatakPlana z in svi) foreach (LokNaZadatku l in z.Lokomotive) { MestoOsoblja m = l.Uloga == UlogaLok.PreveziSe ? null : red(z, l.LokomotivaID); l.Vozac = m == null ? null : m.DeSifra; }

            // Delovi iste vožnje (smena na putu) ispadaju zajedno, da se mesto smene bira ponovo.
            Func<ZadatakPlana, bool> izbaci = z =>
            {
                if (z.Fiksan || !ostaju.Remove(z)) return false;
                if (z.Vrsta == VrstaZadatka.Prevoz)
                    foreach (ZadatakPlana d in svi.Where(q => q != z && !q.Fiksan && q.Vrsta == z.Vrsta && q.Poslovi.Any(a => z.Poslovi.Any(b => a.Kljuc == b.Kljuc && a.Deo == b.Deo)))) ostaju.Remove(d);
                return true;
            };

            // Zaključan ili ručni zadatak ostaje, ali mašinovođa koga korisnik nije izabrao sme da se promeni.
            var bezLjudi = new HashSet<ZadatakPlana>();
            Func<ZadatakPlana, bool> pusti = z =>
            {
                if (!z.Fiksan) return izbaci(z);
                if (rucni.Contains(z) || !bezLjudi.Add(z)) return false;
                foreach (LokNaZadatku l in z.Lokomotive) l.Vozac = null;
                return true;
            };

            foreach (ZadatakPlana z in svi)
            {
                bool vozi = u.Osoblje != null && (z.Voznja || z.Vrsta == VrstaZadatka.Manevra);
                if (vozi && z.Lokomotive.Any(l => l.Uloga != UlogaLok.PreveziSe && !l.Vozac.HasValue)) izbaci(z);
                else if (z.Voznja && !z.Fiksan)
                {
                    // Zatvor koji je u međuvremenu upisan pomera ili produžava vožnju.
                    ZadatakPlana k = z.Plitka();
                    mreza.Zatvor(k, true);
                    if (k.Polazak != z.Polazak || (k.Dolazak - z.Dolazak).TotalMinutes > 1) izbaci(z);
                }
            }

            TmpPosada posada = u.Osoblje == null ? null : new TmpPosada(u, mreza, ljudi, plan.Lokomotive);
            for (bool promena = true; promena;)
            {
                promena = false;
                foreach (LokomotivaPlana l in plan.Lokomotive.Where(q => q.StanicaID.HasValue)) promena |= Lanac(l, plan, svi, ostaju, izbaci);
                promena |= Kola(plan, u, svi, ostaju, izbaci);
                if (promena || posada == null) continue;
                promena = Ljudi(posada, ljudi, plan, svi.Where(ostaju.Contains).ToList(), rucni, pusti);
            }

            foreach (ZadatakPlana z in ostaju)
            {
                if (!z.Fiksan) z.Zakljucan = z.Zadrzan = true;
                List<MestoOsoblja> l = redovi[z.RB].Where(m => m.Izvor != IzvorOsobe.Rucno).Select(m => m.Kopija()).ToList();
                if (l.Count == 0 || rucni.Contains(z) || bezLjudi.Contains(z)) continue;
                foreach (MestoOsoblja m in l) { m.Izvor = IzvorOsobe.Rucno; m.Zadrzan = true; }
                z.RucnoOsoblje = (z.RucnoOsoblje ?? new List<MestoOsoblja>()).Concat(l).ToList();
            }
        }

        internal static void Otpusti(PlanTmp plan)
        {
            foreach (ZadatakPlana z in plan.Zadaci)
            {
                if (z.Zadrzan) z.Zakljucan = z.Zadrzan = false;
                if (z.RucnoOsoblje == null) continue;
                z.RucnoOsoblje = z.RucnoOsoblje.Where(m => !m.Zadrzan).ToList();
                if (z.RucnoOsoblje.Count == 0) z.RucnoOsoblje = null;
            }
        }

        // Lokomotiva mora da bude tamo odakle zadatak kreće i slobodna; od prvog koji to nije, njen red se pravi ponovo.
        private static bool Lanac(LokomotivaPlana l, PlanTmp plan, List<ZadatakPlana> svi, HashSet<ZadatakPlana> ostaju, Func<ZadatakPlana, bool> izbaci)
        {
            List<ZadatakPlana> njeni = svi.Where(z => z.Uloga(l.ID) != null).ToList();
            int gde = l.StanicaID.Value;
            DateTime slobodna = plan.Od;
            bool prekinut = false, promena = false;
            for (int i = 0; i < njeni.Count; i++)
            {
                ZadatakPlana z = njeni[i], n = i + 1 < njeni.Count ? njeni[i + 1] : null;
                bool ne = prekinut || !ostaju.Contains(z) || z.OdID != gde || z.Polazak < slobodna.AddSeconds(-30);
                // Reži vožnja postoji samo zbog sledećeg zadatka.
                if (z.Vrsta == VrstaZadatka.Rezi && !z.TekstRB.HasValue && (n == null || !ostaju.Contains(n) || n.OdID != z.DoID || n.Polazak < z.Dolazak.AddSeconds(-30))) ne = true;
                if (ne && !z.Fiksan) { prekinut = true; promena |= izbaci(z); continue; }
                gde = z.DoID;
                slobodna = z.SlobodnaOd(l.ID);
            }
            return promena;
        }

        // Kola moraju da budu spremna: iz podataka o poslu, od prethodnog dela puta ili posle dolaska grupe 1.
        private static bool Kola(PlanTmp plan, UlazPlana u, List<ZadatakPlana> svi, HashSet<ZadatakPlana> ostaju, Func<ZadatakPlana, bool> izbaci)
        {
            bool promena = false;
            foreach (ZadatakPlana z in svi.Where(q => q.Vrsta == VrstaZadatka.Prevoz && !q.Fiksan && ostaju.Contains(q)).ToList())
                foreach (JobNaZadatku j in z.Poslovi)
                {
                    PrevozPosla x = u.Prevozi.FirstOrDefault(q => q.Kljuc == j.Kljuc);
                    ZadatakPlana pre = svi.LastOrDefault(q => q != z && q.Vrsta == VrstaZadatka.Prevoz && q.Polazak < z.Polazak && (!z.TekstRB.HasValue || q.DoID == z.OdID) && q.Poslovi.Any(a => a.Kljuc == j.Kljuc && a.Deo == j.Deo));
                    if (pre != null) { if (!ostaju.Contains(pre) || pre.DoID != z.OdID || pre.Dolazak > z.Polazak) promena |= izbaci(z); continue; }
                    if (x == null) continue;
                    if (x.OdID.HasValue && x.OdID != z.OdID && !z.TekstRB.HasValue) { promena |= izbaci(z); continue; }
                    ZadatakPlana g1 = x.CekaGrupu1 ? svi.LastOrDefault(q => q.Vrsta == VrstaZadatka.Prevoz && q.Krajnji && q.Poslovi.Any(a => a.JobID == j.JobID && a.Izvor == j.Izvor && a.Grupa == 1)) : null;
                    if (g1 != null ? !ostaju.Contains(g1) || TmpPomeranje.SpremnoPosleDolaska(x, g1.Dolazak, u.Parametri) > z.Polazak.AddSeconds(30) : x.RaspolozivOd.HasValue && x.RaspolozivOd.Value > z.Polazak.AddSeconds(30)) promena |= izbaci(z);
                }
            return promena;
        }

        // Smena, odmor, znanje, dolazak i primopredaja po istim pravilima kao u računu. Ručno izabrane ljude bira korisnik, pa se ne proveravaju.
        private static bool Ljudi(TmpPosada posada, TmpLjudi ljudi, PlanTmp plan, List<ZadatakPlana> zadaci, HashSet<ZadatakPlana> rucni, Func<ZadatakPlana, bool> izbaci)
        {
            var smene = new Dictionary<int, List<KeyValuePair<ZadatakPlana, Smena>>>();
            foreach (int sifra in zadaci.SelectMany(z => z.Lokomotive).Where(l => l.Vozac.HasValue).Select(l => l.Vozac.Value).Distinct().ToList())
            {
                List<ZadatakPlana> njegovi = zadaci.Where(z => z.Lokomotive.Any(l => l.Vozac == sifra)).ToList();
                if (njegovi.Any(rucni.Contains)) continue;
                if (!ljudi.PoSifri.ContainsKey(sifra)) { bool p = false; foreach (ZadatakPlana z in njegovi) p |= izbaci(z); if (p) return true; continue; }
                List<KeyValuePair<ZadatakPlana, Smena>> s = posada.Smene(sifra, zadaci);
                if (s != null) { smene[sifra] = s; continue; }
                if (Prvi(njegovi, bez => posada.Smene(sifra, zadaci.Where(z => !bez.Contains(z)).ToList()) != null, izbaci)) return true;
            }
            foreach (LokomotivaPlana l in plan.Lokomotive)
            {
                List<ZadatakPlana> njeni = zadaci.Where(z => z.Vucne.Contains(l.ID)).ToList();
                if (njeni.Count == 0 || njeni.Any(rucni.Contains) || posada.Primopredaje(l.ID, zadaci, smene)) continue;
                if (Prvi(njeni, bez => posada.Primopredaje(l.ID, zadaci.Where(z => !bez.Contains(z)).ToList(), smene), izbaci)) return true;
            }
            return false;
        }

        // Prvi zadatak od kog raspored više ne važi: skida se s kraja dok ostatak ne prođe.
        private static bool Prvi(List<ZadatakPlana> niz, Func<HashSet<ZadatakPlana>, bool> vazi, Func<ZadatakPlana, bool> izbaci)
        {
            var bez = new HashSet<ZadatakPlana>();
            for (int i = niz.Count - 1; i >= 0; i--)
            {
                bez.Add(niz[i]);
                if (i > 0 && !vazi(bez)) continue;
                for (int k = i; k < niz.Count; k++) if (izbaci(niz[k])) return true;
                for (int k = i - 1; k >= 0; k--) if (izbaci(niz[k])) return true;
                return false;
            }
            return false;
        }
    }
}
