using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Saobracaj.Planiranje.TmpPlan
{
    // Ceo račun jednog plana: raspored lokomotiva, osoblje, ponovni krug kad nema mašinovođe, nezavisna provera.
    internal sealed class TmpPlaner
    {
        private const int NajviseKrugova = 3, Lanaca = 3;

        internal readonly UlazPlana Ulaz;
        internal readonly TmpMreza Mreza;
        internal readonly TmpVucnaMoc Moc;
        private readonly TmpOsoblje osoblje;
        internal List<string> PreteskiNaVmax = new List<string>();

        internal TmpPlaner(UlazPlana u)
        {
            Ulaz = u;
            Mreza = new TmpMreza(u.Kontekst, u.Trase, u.Vremena, u.Parametri);
            Mreza.PostaviMestaZaStajanje(u.MestaZaStajanje);
            Moc = new TmpVucnaMoc(u.Kontekst.Veze, u.Parametri, x => u.Kontekst.Naziv(x));
            osoblje = new TmpOsoblje(u, Mreza);
        }

        internal PlanTmp Napravi(Action<int, string> napredak = null, Func<bool> prekini = null)
        {
            DateTime pocetak = DateTime.Now;
            // Tri nezavisna lanca pretrage idu uporedo; bira se najbolji, pa broj jezgara ne utiče na plan.
            TmpAlgoritam[] lanci = Enumerable.Range(0, Lanaca).Select(i => new TmpAlgoritam(Ulaz, Mreza, Moc, osoblje.ImaMasinovodju, i)).ToArray();
            PlanTmp naj = null;
            double najOcena = double.MaxValue;
            for (int krug = 0; krug < NajviseKrugova; krug++)
            {
                int k = krug;
                var planovi = new PlanTmp[Lanaca];
                Parallel.For(0, Lanaca, i => planovi[i] = lanci[i].Napravi(k, prekini, k == 0 && i == 0 ? napredak : null, pocetak));
                PlanTmp p = planovi.OrderBy(q => q.Mere.Ocena).First();
                if (napredak != null) napredak(88 + krug * 3, "Osoblje, krug " + (krug + 1) + "…");
                Osoblje(p);
                // Prednost ima plan sa više prevoza i manje sati vožnje bez mašinovođe.
                double ocena = Ulaz.Parametri.TezinaRezi * (double)p.Mere.ReziKm + Ulaz.Parametri.TezinaKasnjenje * p.Mere.KasnjenjeH + Ulaz.Parametri.TezinaNeprevezen * (p.Mere.Prevoza - p.Mere.Isplanirano)
                    + Ulaz.Parametri.TezinaSatBezMasinovodje * osoblje.BezMasinovodjeH;
                if (ocena < najOcena - 1e-6) { naj = p; najOcena = ocena; }
                if (osoblje.BezMasinovodje.Count == 0 || (prekini != null && prekini()) || (DateTime.Now - pocetak).TotalSeconds > Ulaz.Parametri.RacunMaxS) break;
                foreach (TmpAlgoritam a in lanci) a.Kazni(osoblje.BezMasinovodje.ToList());
            }
            PreteskiNaVmax = lanci[0].PreteskiSamoNaVmax();
            Proveri(naj);
            naj.Mere.Iteracija = lanci.Sum(a => a.Iteracija);
            naj.Mere.RacunS = (DateTime.Now - pocetak).TotalSeconds;
            if (napredak != null) napredak(100, "Gotovo");
            return naj;
        }

        // Posle ručne izmene: vremena, osoblje i sve provere ponovo.
        internal void Preracunaj(PlanTmp plan)
        {
            TmpDopuna.Preracunaj(plan, Ulaz, Mreza, Moc);
            Osoblje(plan);
            Proveri(plan);
        }

        // Posada može da pomeri polazak ili da podeli vožnju u stanici smene, pa se opisi, stajanja i mere računaju posle nje.
        private void Osoblje(PlanTmp plan)
        {
            osoblje.Dodeli(plan);
            if (Ulaz.Osoblje == null) return;
            foreach (ZadatakPlana z in plan.Zadaci) TmpDopuna.Zadatak(z, plan, Ulaz, Mreza, Moc);
            TmpDopuna.Stajanja(plan, Ulaz.Parametri);
            plan.Numerisi();
            TmpDopuna.Prebroj(plan, Ulaz);
        }

        private void Proveri(PlanTmp plan)
        {
            plan.Problemi.RemoveAll(x => x.Vrsta == VrstaProblema.Krsenje || x.Vrsta == VrstaProblema.Podaci);
            plan.Problemi.AddRange(TmpProvera.Proveri(plan, Ulaz));
            foreach (LokomotivaPlana l in plan.Lokomotive.Where(x => !x.UPlanu || x.Upozorenje != null))
                plan.Problemi.Add(new ProblemPlana { Vrsta = VrstaProblema.Podaci, Razlog = l.UPlanu ? "pozicija lokomotive" : "lokomotiva nije u planu", LokomotivaID = l.ID, Opis = l.Oznaka + ": " + (l.UPlanu ? l.Upozorenje : l.Razlog) });
            foreach (var g in plan.Lokomotive.Where(x => x.Serija != null).GroupBy(x => x.Serija.ID))
            {
                List<string> fali = g.First().Serija.Nedostaje();
                if (fali.Count > 0) plan.Problemi.Add(new ProblemPlana { Vrsta = VrstaProblema.Podaci, Razlog = "serija bez podataka", Opis = "Serija " + g.First().Serija.Oznaka + ": nije upisano " + string.Join(", ", fali) + "." });
            }
        }
    }
}
