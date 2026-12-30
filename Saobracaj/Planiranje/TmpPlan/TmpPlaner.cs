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

        // Isti ulaz i mreža, a svoje stanje dodele: za više planova uporedo.
        private TmpPlaner(TmpPlaner p)
        {
            Ulaz = p.Ulaz; Mreza = p.Mreza; Moc = p.Moc; ljudi = p.ljudi;
            osoblje = new TmpOsoblje(Ulaz, Mreza, ljudi);
        }

        // Osoblje i prevoz za više planova odjednom, bržom pretragom.
        private int[] OsobljeUporedo(List<PlanTmp> planovi)
        {
            var nema = new int[planovi.Count];
            Parallel.For(0, planovi.Count, new ParallelOptions { MaxDegreeOfParallelism = Lanaca }, i => nema[i] = new TmpPlaner(this).Osoblje(planovi[i], TmpPrevozPlana.KorakaIzbor));
            return nema;
        }

        // Mere svih lanaca i koji je izabran, za poređenje načina računa.
        internal MerePlana[] Lanci { get; private set; }
        internal List<ZnanjeKojeFali> Znanje(PlanTmp plan) { return TmpZnanje.Nadji(plan, Ulaz, Mreza, ljudi); }
        internal Neiskorisceno Neiskorisceno(PlanTmp plan) { return TmpNeiskorisceno.Nadji(plan, Ulaz, Mreza, ljudi); }
        internal int NajboljiLanac { get; private set; }

        internal PlanTmp Napravi(Action<int, string> napredak = null, Func<bool> prekini = null)
        {
            DateTime pocetak = DateTime.Now;
            // Nezavisni lanci pretrage idu uporedo; bira se najbolji, pa broj jezgara ne utiče na plan.
            TmpAlgoritam[] lanci = Enumerable.Range(0, Lanaca).Select(i => new TmpAlgoritam(Ulaz, Mreza, Moc, ljudi, i)).ToArray();
            var uporedo = new ParallelOptions { MaxDegreeOfParallelism = Lanaca };
            Parallel.For(0, Lanaca, uporedo, i => lanci[i].Pocni(prekini, i == 0 ? napredak : null, pocetak));
            // Poslednju četvrtinu svi traže od najboljeg rešenja.
            TmpAlgoritam.Resenje zajednicko = TmpAlgoritam.Poredaj(lanci).FirstOrDefault();
            Parallel.For(0, Lanaca, uporedo, i => lanci[i].Nastavi(zajednicko));
            var zavrseni = new List<PlanTmp>[Lanaca];
            Parallel.For(0, Lanaca, uporedo, i => zavrseni[i] = lanci[i].Planovi());
            List<PlanTmp> planovi = zavrseni.SelectMany(q => q).ToList();
            List<int> red = Enumerable.Range(0, planovi.Count).OrderBy(i => Ulaz.Osoblje == null ? 0 : TmpDopuna.BezMasinovodje(planovi[i].Zadaci)).ThenByDescending(i => planovi[i].Mere.Isplanirano - planovi[i].Mere.BezDolaska).ThenBy(i => planovi[i].Mere.BezPovratka).ThenBy(i => planovi[i].Mere.NaPoziv).ThenBy(i => planovi[i].Mere.Smenjivanja)
                .ThenBy(i => planovi[i].Mere.Automobila).ThenBy(i => TmpAlgoritam.KmGrupa(planovi[i].Mere.AutoKm)).ThenBy(i => planovi[i].Mere.Ocena).ToList();
            Lanci = planovi.Select(q => q.Mere.Kopija()).ToArray();
            if (napredak != null) napredak(94, "Ostalo osoblje i provera…");
            PlanTmp naj = null;
            int[] najOcena = null;
            // Kad u konačnom računu neki mašinovođa ostane bez prevoza ili povratka, uzima se sledeći lanac u kome je takvih najmanje.
            foreach (PlanTmp q in planovi) q.Voznje = Ulaz.FiksneVoznje.Select(v => v.Kopija()).ToList();
            int[] bezPrevoza = OsobljeUporedo(planovi);
            foreach (int i in red)
            {
                int[] ocena = Ocena(planovi[i], bezPrevoza[i]);
                if (najOcena != null && !Manje(ocena, najOcena)) continue;
                najOcena = ocena;
                naj = planovi[i];
                NajboljiLanac = i;
            }
            naj = Konacno(naj);
            Proveri(naj);
            naj.Mere.Iteracija = lanci.Sum(a => a.Iteracija);
            naj.Mere.RacunS = (DateTime.Now - pocetak).TotalSeconds;
            if (napredak != null) napredak(100, "Gotovo");
            return naj;
        }

        // Plan-Operatika: lokomotive, vozovi i redosled su iz teksta.
        internal PlanTmp IzTeksta(PregledOperatike pregled, IEnumerable<IspravkaTeksta> ispravke, Action<int, string> napredak = null, Func<bool> prekini = null)
        {
            DateTime pocetak = DateTime.Now;
            ljudi.Zabrane.Clear();
            var raspored = new TmpRasporedTeksta(pregled, ispravke, Ulaz, Mreza, Moc, ljudi);
            List<PlanTmp> planovi = raspored.Napravi(Ulaz.Parametri.RacunMaxS * 0.45, napredak, prekini);
            planovi = PoPrevozu(planovi);
            if (napredak != null) napredak(92, "Ostalo osoblje i provera…");
            PlanTmp naj = null;
            int[] najOcena = null;
            // Prvo plan bez kršenja koje bi napravio program (ono što piše u tekstu se ne računa), pa više celih vozova, pa više mašinovođa, pa svi sa prevozom, pa
            // svi mašinovođe sa povratkom.
            for (int k0 = 0; k0 < planovi.Count; k0 += Lanaca)
            {
                List<PlanTmp> deo = planovi.Skip(k0).Take(Lanaca).ToList();
                if (najOcena != null && ((najOcena[0] == 0 && TmpDopuna.NeisplaniranihVozova(deo[0], Ulaz, DateTime.MaxValue) > najOcena[1]) || najOcena.All(x => x == 0) || (DateTime.Now - pocetak).TotalSeconds > Ulaz.Parametri.RacunMaxS * 0.35)) break;
                int[] nema = OsobljeUporedo(deo);
                for (int k = 0; k < deo.Count; k++)
                {
                    int[] ocena = Ocena(deo[k], nema[k]);
                    if (najOcena == null || Manje(ocena, najOcena)) { najOcena = ocena; naj = deo[k]; }
                }
            }
            // Ko bi prekršio pravilo, ne vozi tu lokomotivu: traži se drugi, a ako ga nema, zadatak čeka mašinovođu.
            PlanTmp p2 = naj;
            for (int i = 0; i < 12 && (najOcena[0] > 0 || i == 0) && (DateTime.Now - pocetak).TotalSeconds < Ulaz.Parametri.RacunMaxS * 0.7; i++)
            {
                List<ProblemPlana> krsenja = Krsenja(p2);
                List<ZabranaVoznje> nove = TmpRasporedTeksta.Prekrsioci(p2, krsenja);
                if (nove.Count == 0) break;
                ljudi.Zabrane.AddRange(nove);
                if (napredak != null) napredak(94, "Drugi mašinovođa za zadatke sa kršenjem…");
                List<PlanTmp> deo = PoPrevozu(raspored.Ponovi(p2, i)).Take(Lanaca).ToList();
                int[] nema = OsobljeUporedo(deo), ovde = null;
                for (int k = 0; k < deo.Count; k++)
                {
                    int[] ocena = Ocena(deo[k], nema[k]);
                    if (ovde == null || Manje(ocena, ovde)) { ovde = ocena; p2 = deo[k]; }
                }
                if (Manje(ovde, najOcena)) { najOcena = ovde; naj = p2; }
            }
            // Mašinovođe bez povratka: proba se da ih neko smeni ranije.
            for (int i = 0; i < 3 && najOcena[0] == 0 && najOcena[4] > 0 && (DateTime.Now - pocetak).TotalSeconds < Ulaz.Parametri.RacunMaxS * 0.7; i++)
            {
                List<PlanTmp> deo = PoPrevozu(raspored.VratiLjude(naj, Ostaju(naj).Select(q => q.DeSifra))).Take(Lanaca).ToList();
                int[] nema = OsobljeUporedo(deo);
                bool bolje = false;
                for (int k = 0; k < deo.Count; k++)
                {
                    int[] ocena = Ocena(deo[k], nema[k]);
                    if (Manje(ocena, najOcena)) { najOcena = ocena; naj = deo[k]; bolje = true; }
                }
                if (!bolje) break;
            }
            naj = Konacno(naj);
            ljudi.Zabrane.Clear();
            Proveri(naj);
            naj.Mere.RacunS = (DateTime.Now - pocetak).TotalSeconds;
            if (napredak != null) napredak(100, "Gotovo");
            return naj;
        }

        // Redosled za punu procenu: ceo voz ispada i kad njegov mašinovođa nema čime da dođe.
        private List<PlanTmp> PoPrevozu(List<PlanTmp> planovi)
        {
            if (Ulaz.Osoblje == null || Ulaz.Putevi == null || planovi.Count < 2) return planovi;
            var ocena = new double[planovi.Count];
            Parallel.For(0, planovi.Count, new ParallelOptions { MaxDegreeOfParallelism = Lanaca }, i =>
            {
                ResenjePrevoza r = TmpPrevozPlana.Brzo(planovi[i], Ulaz, ljudi);
                ocena[i] = planovi[i].Mere.Ocena + r.BezDolaska * 4000 + r.BezPovratka * 400;
            });
            return Enumerable.Range(0, planovi.Count).OrderBy(i => ocena[i]).ThenBy(i => i).Select(i => planovi[i]).ToList();
        }

        // Izabran plan dobija prevoz iz duže pretrage; ako ona nije bolja (ostalo osoblje se tada bira ponovo), ostaje onaj iz izbora.
        private int[] Ocena(PlanTmp p, int nema)
        {
            return new[] { Krsenja(p).Count, TmpDopuna.NeisplaniranihVozova(p, Ulaz, DateTime.MaxValue), TmpDopuna.BezMasinovodje(p.Zadaci), nema, Ostaju(p).Count() };
        }

        private static IEnumerable<PutovanjeOsobe> Ostaju(PlanTmp p) { return p.Putovanja.Where(q => q.Nacin == NacinPuta.Nema && q.Uloga == Pravila.PonudaOsoblja.UlogaMasinovodja && q.Svrha == SvrhaPuta.Povratak); }

        private static bool Manje(int[] a, int[] b)
        {
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return a[i] < b[i];
            return false;
        }

        private PlanTmp Konacno(PlanTmp plan)
        {
            if (Ulaz.Osoblje == null || Ulaz.Putevi == null) return plan;
            PlanTmp n = plan.Kopija();
            n.Voznje = Ulaz.FiksneVoznje.Select(v => v.Kopija()).ToList();
            n.Putovanja = new List<PutovanjeOsobe>();
            Osoblje(n, TmpPrevozPlana.Koraka);
            return Manje(Ishod(plan), Ishod(n)) ? plan : n;
        }

        // Redom: kršenja, bez dolaska, mašinovođe bez povratka, svi bez povratka, automobili i njihovi km.
        private int[] Ishod(PlanTmp p)
        {
            List<PutovanjeOsobe> nema = p.Putovanja.Where(q => q.Nacin == NacinPuta.Nema).ToList();
            return new[] { Krsenja(p).Count, nema.Count(q => q.Svrha != SvrhaPuta.Povratak), nema.Count(q => q.Uloga == Pravila.PonudaOsoblja.UlogaMasinovodja), nema.Count, p.Mere.Automobila, TmpAlgoritam.KmGrupa(p.Mere.AutoKm) };
        }

        private List<ProblemPlana> Krsenja(PlanTmp p) { return TmpProvera.Proveri(p, Ulaz).Where(x => x.Vrsta == VrstaProblema.Krsenje && !TmpRasporedTeksta.Upozorenje(x)).ToList(); }

        // Posle ručne izmene: vremena, osoblje i sve provere ponovo.
        internal void Preracunaj(PlanTmp plan)
        {
            Ulaz.SviKrenuli = plan.Od;
            Ulaz.VecKrenuli(plan, l => true);
            try
            {
                TmpZadrzavanje.Zadrzi(plan, Ulaz, Mreza, ljudi);
                TmpDopuna.Preracunaj(plan, Ulaz, Mreza, Moc, ljudi);
                TmpZadrzavanje.Otpusti(plan);
                if (plan.Operatika != null) TmpRasporedTeksta.Period(plan);
                Osoblje(plan);
                Proveri(plan);
            }
            finally { Ulaz.SviKrenuli = null; }
        }

        // Broj mašinovođa bez dolaska ili prelaska. Prevoz mašinovođe ima prednost: ko jedini može da ga odveze ne dobija drugi posao.
        private int Osoblje(PlanTmp plan, int koraka = TmpPrevozPlana.Koraka)
        {
            osoblje.PauzaJeSmena.Clear();
            osoblje.Ostao.Clear();
            List<VoznjaAuta> voznje = plan.Voznje;
            List<AutoPlana> automobili = plan.Automobili;
            int nema = OsobljeIPrevoz(plan, koraka);
            // Ostalo osoblje koje je u dugoj pauzi otišlo kući, a nije se odmorilo: raspoređuje se ponovo, bez tog drugog posla.
            for (int i = 0; i < 5 && Ulaz.Osoblje != null; i++)
            {
                List<int> bezOdmora = TmpProvera.Proveri(plan, Ulaz).Where(x => x.Razlog == "odmor" && x.ZadatakRB.HasValue)
                    .SelectMany(x => plan.Osoblje.Where(m => m.ZadatakRB == x.ZadatakRB && m.DeSifra.HasValue && m.Uloga != Pravila.PonudaOsoblja.UlogaMasinovodja && m.Izvor != IzvorOsobe.Rucno && x.Opis.StartsWith(m.Osoba + ":", StringComparison.Ordinal)))
                    .Select(m => m.DeSifra.Value).Where(s => !osoblje.PauzaJeSmena.Contains(s)).Distinct().ToList();
                List<PutovanjeOsobe> ostali = BezPovratkaPaNaPosao(plan).Where(q => !osoblje.Ostao.ContainsKey(q.DeSifra)).ToList();
                if (bezOdmora.Count == 0 && ostali.Count == 0) break;
                foreach (PutovanjeOsobe q in ostali) if (!osoblje.Ostao.ContainsKey(q.DeSifra)) osoblje.Ostao[q.DeSifra] = q.Polazak;
                osoblje.PauzaJeSmena.UnionWith(bezOdmora);
                plan.Voznje = voznje;
                plan.Automobili = automobili;
                nema = OsobljeIPrevoz(plan, koraka);
            }
            return nema;
        }

        // Ostalo osoblje bez povratka u OJ, a sa poslom u narednoj smeni: povratak posle kog taj posao ne može.
        private static IEnumerable<PutovanjeOsobe> BezPovratkaPaNaPosao(PlanTmp plan)
        {
            foreach (PutovanjeOsobe p in plan.Putovanja.Where(q => q.Svrha == SvrhaPuta.Povratak && q.Nacin == NacinPuta.Nema).OrderBy(q => q.Polazak))
                if (plan.Osoblje.Any(m => m.DeSifra == p.DeSifra && m.Od >= p.Polazak) && plan.Osoblje.Where(m => m.DeSifra == p.DeSifra && m.Od >= p.Polazak).All(m => m.Uloga != Pravila.PonudaOsoblja.UlogaMasinovodja && m.Izvor != IzvorOsobe.Rucno)) yield return p;
        }

        private int OsobljeIPrevoz(PlanTmp plan, int koraka)
        {
            osoblje.VozeKolege.Clear();
            List<VoznjaAuta> voznje = plan.Voznje;
            List<AutoPlana> automobili = plan.Automobili;
            int nema = Rasporedi(plan, koraka);
            if (nema == 0) return 0;
            osoblje.VozeKolege = TmpPrevozPlana.Vozaci(plan, Ulaz, ljudi, koraka);
            if (osoblje.VozeKolege.Count == 0) return nema;
            plan.Voznje = voznje;
            plan.Automobili = automobili;
            return Rasporedi(plan, koraka);
        }

        private int Rasporedi(PlanTmp plan, int koraka)
        {
            osoblje.Dodeli(plan);
            if (Ulaz.Osoblje == null) return 0;
            foreach (ZadatakPlana z in plan.Zadaci) TmpDopuna.Zadatak(z, plan, Ulaz, Mreza, Moc);
            TmpDopuna.Spojevi(plan, Mreza);
            TmpDopuna.Stajanja(plan, Ulaz.Parametri);
            plan.Numerisi();
            TmpDopuna.Prebroj(plan, Ulaz);
            return TmpPrevozPlana.Primeni(plan, Ulaz, ljudi, koraka).Nema.Count;
        }

        private const string NemaPovratka = "Nema povratka za mašinovođu ";
        private void Proveri(PlanTmp plan)
        {
            plan.Problemi.RemoveAll(x => x.Vrsta == VrstaProblema.Krsenje || x.Vrsta == VrstaProblema.Podaci);
            plan.Problemi.AddRange(TmpProvera.Proveri(plan, Ulaz));
            if (plan.Izvor == IzvorPlana.Operatika) TmpRasporedTeksta.Zavisni(plan, Ulaz);
            foreach (ZadatakPlana z in plan.Zadaci) z.Upozorenja.RemoveAll(x => x.StartsWith(NemaPovratka));
            foreach (PutovanjeOsobe q in Ostaju(plan).Where(q => q.ZadatakRB.HasValue))
            {
                ZadatakPlana z = plan.Zadatak(q.ZadatakRB.Value);
                if (z != null) z.Upozorenja.Add(NemaPovratka + q.Osoba + ", iz st. " + Ulaz.Kontekst.Naziv(q.OdID) + ": " + TmpPrikazPrevoza.Razlog(q) + ".");
            }
            TmpZnanje.Upisi(plan, Ulaz, Mreza, ljudi);
            TmpNeiskorisceno.Upisi(plan, Ulaz, Mreza, ljudi);
            plan.Problemi.RemoveAll(x => x.Vrsta == VrstaProblema.Upozorenje && (x.Razlog == TmpPrevozPlana.BezPovratka || x.Razlog == TmpPrevozPlana.BezPrevoza || x.Razlog == TmpPrevozPlana.PredugRad || x.Razlog == TmpPrevozPlana.DugaSmena || x.Razlog == TmpPrevozPlana.Odbacena));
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
