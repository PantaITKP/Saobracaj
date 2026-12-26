using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Saobracaj.Planiranje.TmpPlan
{
    // Ceo račun jednog plana: raspored lokomotiva i mašinovođa, ostalo osoblje, nezavisna provera.
    internal sealed class TmpPlaner
    {
        private const int Lanaca = 6;

        internal readonly UlazPlana Ulaz;
        internal readonly TmpMreza Mreza;
        internal readonly TmpVucnaMoc Moc;
        private readonly TmpLjudi ljudi;
        private readonly TmpOsoblje osoblje;

        internal TmpPlaner(UlazPlana u)
        {
            Ulaz = u;
            Mreza = new TmpMreza(u.Kontekst, u.Trase, u.Vremena, u.Parametri);
            Mreza.PostaviMestaZaStajanje(u.MestaZaStajanje);
            Mreza.Putevi = u.Putevi;
            Moc = new TmpVucnaMoc(u.Kontekst.Veze, u.Parametri, x => u.Kontekst.Naziv(x));
            ljudi = new TmpLjudi(u, Mreza);
            osoblje = new TmpOsoblje(u, Mreza, ljudi);
        }

        // Mere svih lanaca i koji je izabran, za poređenje načina računa.
        internal MerePlana[] Lanci { get; private set; }
        internal List<ZnanjeKojeFali> Znanje(PlanTmp plan) { return TmpZnanje.Nadji(plan, Ulaz, Mreza, ljudi); }
        internal int NajboljiLanac { get; private set; }

        internal PlanTmp Napravi(Action<int, string> napredak = null, Func<bool> prekini = null)
        {
            DateTime pocetak = DateTime.Now;
            // Nezavisni lanci pretrage idu uporedo; bira se najbolji, pa broj jezgara ne utiče na plan.
            TmpAlgoritam[] lanci = Enumerable.Range(0, Lanaca).Select(i => new TmpAlgoritam(Ulaz, Mreza, Moc, ljudi, i)).ToArray();
            var planovi = new PlanTmp[Lanaca];
            var uporedo = new ParallelOptions { MaxDegreeOfParallelism = Lanaca };
            Parallel.For(0, Lanaca, uporedo, i => lanci[i].Pocni(prekini, i == 0 ? napredak : null, pocetak));
            // Poslednju četvrtinu svi traže od najboljeg rešenja.
            TmpAlgoritam.Resenje zajednicko = TmpAlgoritam.Poredaj(lanci).FirstOrDefault();
            Parallel.For(0, Lanaca, uporedo, i => lanci[i].Nastavi(zajednicko));
            Parallel.For(0, Lanaca, uporedo, i => planovi[i] = lanci[i].Zavrsi());
            NajboljiLanac = Enumerable.Range(0, Lanaca).OrderBy(i => Ulaz.Osoblje == null ? 0 : TmpDopuna.BezMasinovodje(planovi[i].Zadaci)).ThenByDescending(i => planovi[i].Mere.Isplanirano - planovi[i].Mere.BezDolaska).ThenBy(i => planovi[i].Mere.BezPovratka).ThenBy(i => planovi[i].Mere.NaPoziv).ThenBy(i => planovi[i].Mere.Smenjivanja)
                .ThenBy(i => planovi[i].Mere.Automobila).ThenBy(i => TmpAlgoritam.KmGrupa(planovi[i].Mere.AutoKm)).ThenBy(i => planovi[i].Mere.Ocena).First();
            Lanci = planovi.Select(q => q.Mere.Kopija()).ToArray();
            PlanTmp naj = planovi[NajboljiLanac];
            if (napredak != null) napredak(94, "Ostalo osoblje i provera…");
            Osoblje(naj);
            Proveri(naj);
            naj.Mere.Iteracija = lanci.Sum(a => a.Iteracija);
            naj.Mere.RacunS = (DateTime.Now - pocetak).TotalSeconds;
            if (napredak != null) napredak(100, "Gotovo");
            return naj;
        }

        // Posle ručne izmene: vremena, osoblje i sve provere ponovo.
        internal void Preracunaj(PlanTmp plan)
        {
            Ulaz.SviKrenuli = plan.Od;
            Ulaz.VecKrenuli(plan, l => true);
            try
            {
                TmpDopuna.Preracunaj(plan, Ulaz, Mreza, Moc, ljudi);
                Osoblje(plan);
                Proveri(plan);
            }
            finally { Ulaz.SviKrenuli = null; }
        }

        private void Osoblje(PlanTmp plan)
        {
            osoblje.Dodeli(plan);
            if (Ulaz.Osoblje == null) return;
            foreach (ZadatakPlana z in plan.Zadaci) TmpDopuna.Zadatak(z, plan, Ulaz, Mreza, Moc);
            TmpDopuna.Spojevi(plan, Mreza);
            TmpDopuna.Stajanja(plan, Ulaz.Parametri);
            plan.Numerisi();
            TmpDopuna.Prebroj(plan, Ulaz);
            TmpPrevozPlana.Primeni(plan, Ulaz, ljudi);
        }

        private void Proveri(PlanTmp plan)
        {
            plan.Problemi.RemoveAll(x => x.Vrsta == VrstaProblema.Krsenje || x.Vrsta == VrstaProblema.Podaci);
            plan.Problemi.AddRange(TmpProvera.Proveri(plan, Ulaz));
            TmpZnanje.Upisi(plan, Ulaz, Mreza, ljudi);
            plan.Problemi.RemoveAll(x => x.Vrsta == VrstaProblema.Upozorenje && (x.Razlog == TmpPrevozPlana.BezPovratka || x.Razlog == TmpPrevozPlana.BezPrevoza || x.Razlog == TmpPrevozPlana.PredugRad || x.Razlog == TmpPrevozPlana.DugaSmena));
            plan.Problemi.AddRange(TmpPrevozPlana.Upozorenja(plan, Ulaz));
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
