using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Saobracaj.Planiranje.Modeli;

namespace Saobracaj.Planiranje.TmpPlan
{
    // Rečenica iz koje je zadatak plana (TekstRB): mesto u nalepljenom tekstu.
    internal sealed class RecenicaPlana { internal int RB, Od, Duzina; }

    internal sealed class ZavrsnaRasprema { internal DateTime? Do; internal bool NaPoziv; }

    // Ono što uz plan ostaje od nalepljenog teksta: original, ispravke iz pregleda, redosled lokomotiva i veza zadataka sa rečenicama.
    internal sealed class TekstPlana
    {
        internal string Tekst;
        internal DateTime Pocetak;
        internal List<IspravkaTeksta> Ispravke = new List<IspravkaTeksta>();
        internal List<int> Lokomotive = new List<int>();
        internal Dictionary<int, RecenicaPlana> Recenice = new Dictionary<int, RecenicaPlana>();
        internal Dictionary<int, ZavrsnaRasprema> Rasprema = new Dictionary<int, ZavrsnaRasprema>();
        internal Dictionary<int, MasaVoza> Mase = new Dictionary<int, MasaVoza>();     // po rečenici: masa voza i odakle je
        internal int Zadataka;              // vožnje i manevre iz teksta
        internal List<string> Izostavljeno = new List<string>();        // sa razlogom

        internal string Recenica(int? rb)
        {
            RecenicaPlana r;
            return rb.HasValue && Recenice.TryGetValue(rb.Value, out r) && r.Od + r.Duzina <= Tekst.Length ? Tekst.Substring(r.Od, r.Duzina).Trim() : null;
        }
    }

    // Plan-Operatika: lokomotive, vozovi i redosled su iz teksta, a program računa vremena, put, trase i mašinovođe (dorada v5, 3.4 i 3.5).
    internal sealed class TmpRasporedTeksta
    {
        internal const string IzTeksta = "iz teksta: ";
        private const int Niti = 6, NajvisePlanova = 60, BezNapretka = 40;

        // Put i masa za zadatak iz teksta: isti su u svakom pokušaju, menja se samo vreme.
        private sealed class Vuca
        {
            internal PutVoza Put;
            internal KlasaVoza Kl;
            internal List<SerijaLok> Serije;
            internal decimal? Masa, Duzina, Dozvoljena;
            internal bool Rezi, Moze;
            internal int? Via;
        }

        private readonly PregledOperatike r;
        private readonly UlazPlana u;
        private readonly TmpMreza mreza;
        private readonly TmpVucnaMoc moc;
        private readonly TmpLjudi ljudi;
        private readonly List<LokomotivaPlana> loks;
        private readonly List<ZadatakPlana> sabloni = new List<ZadatakPlana>();
        private readonly Dictionary<int, Vuca> vuce = new Dictionary<int, Vuca>();
        private readonly Dictionary<ZadatakTeksta, int> trajanje = new Dictionary<ZadatakTeksta, int>();
        private readonly List<ProblemPlana> problemi = new List<ProblemPlana>();
        private readonly List<ZadatakTeksta> redom = new List<ZadatakTeksta>();
        private const double ZabranaH = 4;    // koliko pre i posle zadatka sa kršenjem isti mašinovođa ne preuzima tu lokomotivu
        private readonly DateTime granica;
        private readonly Dictionary<PlanTmp, double[]> pomeraji = new Dictionary<PlanTmp, double[]>();
        internal readonly TekstPlana Tekst;

        internal TmpRasporedTeksta(PregledOperatike pregled, IEnumerable<IspravkaTeksta> ispravke, UlazPlana ulaz, TmpMreza m, TmpVucnaMoc vucnaMoc, TmpLjudi lj)
        {
            r = pregled; u = ulaz; mreza = m; moc = vucnaMoc; ljudi = lj;
            granica = u.Sada.AddHours(UlazPlana.NajduziPeriodH);
            Tekst = new TekstPlana { Tekst = r.Tekst, Pocetak = r.Pocetak, Ispravke = (ispravke ?? new IspravkaTeksta[0]).ToList(), Lokomotive = r.Lokomotive.ToList() };
            loks = Lokomotive();
            foreach (ZadatakTeksta z in r.Redom) Dodaj(z);
            foreach (StavkaTeksta x in r.Neprepoznato.Keys) Izostavi(r.Pasusi[x.Pasus - 1].Naslov, x.Tekst, "nije prepoznato", null);
            foreach (int lok in r.Red.Keys)
            {
                ZadatakTeksta z = r.Red[lok].LastOrDefault();
                if (z != null && z.Vrsta == VrstaZadatka.Rasprema) Tekst.Rasprema[lok] = new ZavrsnaRasprema { Do = z.Kraj, NaPoziv = z.NaPoziv };
            }
        }

        // Lokomotive iz teksta ulaze u plan i kad ih računanje inače preskače (servis, namenska zauzetost); isključena ostaje isključena, uz upozorenje.
        private List<LokomotivaPlana> Lokomotive()
        {
            var l = new List<LokomotivaPlana>();
            foreach (LokomotivaPlana x in u.Lokomotive)
            {
                LokomotivaPlana k = x.Kopija();
                List<ZadatakTeksta> red;
                if (r.Red.TryGetValue(x.ID, out red))
                {
                    if (!k.UPlanu && !k.Iskljucena) { k.UPlanu = true; k.ZauzetaCeoPeriod = false; k.Upozorenje = "Po podacima nije za plan (" + k.Razlog + "), a u tekstu ima zadatke."; k.Razlog = null; }
                    int? prva = red.Select(z => z.OdID).FirstOrDefault(id => id.HasValue);
                    if (!k.StanicaID.HasValue && prva.HasValue) { k.StanicaID = prva; k.Upozorenje = "Pozicija nije poznata; uzeto je da je u st. " + mreza.Naziv(prva.Value) + ", odakle po tekstu kreće."; }
                }
                l.Add(k);
            }
            return l;
        }

        private void Izostavi(string lok, string recenica, string zasto, int? lokID)
        {
            string op = lok + ": „" + recenica.Trim() + "“ – " + zasto + ".";
            Tekst.Izostavljeno.Add(op);
            problemi.Add(new ProblemPlana { Vrsta = VrstaProblema.Upozorenje, Razlog = "izostavljeno iz teksta", Izvor = IzvorPlana.Operatika, LokomotivaID = lokID, Opis = op });
        }

        // ---------- zadaci ----------

        private void Dodaj(ZadatakTeksta z)
        {
            Tekst.Recenice[z.RB] = new RecenicaPlana { RB = z.RB, Od = z.Izvor.Od, Duzina = z.Izvor.Duzina };
            if (z.Vrsta == VrstaZadatka.Rasprema || (z.Vrsta == VrstaZadatka.Rezi && z.OdID == z.DoID && z.OdID.HasValue)) return;
            Tekst.Zadataka++;
            string pasus = r.Pasusi[z.Izvor.Pasus - 1].Naslov;
            int lok = z.Lokomotive[0].LokomotivaID;
            if (!z.OdID.HasValue || !z.DoID.HasValue) { Izostavi(pasus, z.Izvor.Tekst, "nije poznata " + (z.OdID.HasValue ? "krajnja" : "početna") + " stanica", lok); return; }
            if (z.Vrsta == VrstaZadatka.Prevoz && z.OdID == z.DoID) { Izostavi(pasus, z.Izvor.Tekst, "voz bi krenuo iz iste stanice u koju ide", lok); return; }
            var p = new ZadatakPlana { TekstRB = z.RB, Vrsta = z.Vrsta, OdID = z.OdID.Value, DoID = z.DoID.Value, Najranije = z.Najranije, NaPoziv = z.NaPoziv };
            p.Lokomotive.AddRange(z.Lokomotive.Select(l => new LokNaZadatku { LokomotivaID = l.LokomotivaID, Uloga = l.Uloga }));
            Poslovi(z, p);
            if (z.Vrsta == VrstaZadatka.Manevra)
            {
                string op = (z.PoPotrebi ? "po potrebi " : "") + z.Manevra;
                p.ManevraOpis = op.Length > 300 ? op.Substring(0, 299) + "…" : op;
                p.Trajanje = new TrajanjeVoznje { Minuta = u.Parametri.ManevraMin, Nivo = 5, Opis = "parametar MANEVRA_MIN" };
                p.Dolazak = p.Polazak.AddMinutes(p.Trajanje.Minuta);
            }
            else
            {
                Vuca v = Put(z, p);
                if (v == null) { Izostavi(pasus, z.Izvor.Tekst, "nema puta po mreži između st. " + mreza.Naziv(z.OdID.Value) + " i " + mreza.Naziv(z.DoID.Value), lok); return; }
                vuce[z.RB] = v;
                p.Deonice = v.Put.Deonice;
                p.Trajanje = v.Put.Trajanje;
                p.Dolazak = p.Polazak.AddMinutes(v.Put.Trajanje.Minuta);
                p.MasaT = v.Rezi ? null : v.Masa;
                p.DuzinaM = v.Rezi ? null : v.Duzina;
                p.DozvoljenaT = v.Rezi ? null : v.Dozvoljena;
                p.Krajnji = z.Vrsta == VrstaZadatka.Prevoz && z.Vozovi.All(x => r.Redom.Last(q => q.Vrsta == VrstaZadatka.Prevoz && q.Vozovi.Contains(x) && q.IstaKola(z)) == z);
                // Carinske formalnosti su u stanici u koju prethodni deo istog voza stiže: toliko stoje i kola i lokomotiva.
                bool carina = z.Vrsta == VrstaZadatka.Prevoz && r.Redom.SkipWhile(q => q != z).Skip(1).Any(q => q.Carina && q.OdID == z.DoID && q.IstaKola(z) && q.Vozovi.Any(z.Vozovi.Contains));
                p.PauzaMin = p.Krajnji ? u.Parametri.PauzaMin : carina ? u.Parametri.StajanjeKolaMin : 0;
            }
            trajanje[z] = p.TrajanjeMin + p.PauzaMin;
            sabloni.Add(p);
            redom.Add(z);
        }

        private void Poslovi(ZadatakTeksta z, ZadatakPlana p)
        {
            int? ukupno = z.BrojKola;
            List<int?> kola = z.Vozovi.Select(v => v.Najava != null && v.Najava.BrojKola > 0 ? v.Najava.BrojKola : v.Prevoz.BrojKola).ToList();
            if (z.Vozovi.Count == 1 && ukupno.HasValue) kola[0] = ukupno;
            else if (ukupno.HasValue && kola.Sum(k => k ?? 0) != ukupno) kola = z.Vozovi.Select((v, i) => i == 0 ? ukupno : 0).ToList();
            for (int i = 0; i < z.Vozovi.Count; i++)
            {
                VozTeksta v = z.Vozovi[i];
                int[] oznaka = (z.Deo ?? "1/1").Split('/').Select(int.Parse).ToArray();
                JobNaZadatku j = TmpAlgoritam.NaZadatku(v.Prevoz, oznaka[0], oznaka[1], kola[i], null);
                j.BrutoT = z.Masa != null ? z.Masa.Po[v] : v.Prevoz.BrutoT;
                KolaTeksta k = z.Kola.FirstOrDefault();
                if (k != null) { j.Serija = k.Serija ?? j.Serija; if (z.Vozovi.Count == 1 && k.Tovareno.HasValue) j.Tovareno = k.Tovareno; }
                p.Poslovi.Add(j);
            }
            if (z.Vrsta != VrstaZadatka.Prevoz) return;
            List<LokomotivaPlana> l = z.Lokomotive.Select(q => loks.First(x => x.ID == q.LokomotivaID)).ToList();
            Tekst.Mase[z.RB] = z.Masa;
            if (z.Masa.T.HasValue) p.MasaT = z.Masa.T.Value + z.Lokomotive.Where(q => q.Uloga == UlogaLok.PreveziSe).Sum(q => { SerijaLok s = loks.First(x => x.ID == q.LokomotivaID).Serija; return s == null ? 0 : s.MasaT ?? 0; });
            if (z.Vozovi.All(v => v.Prevoz.DuzinaM.HasValue)) p.DuzinaM = z.Vozovi.Select((v, i) => v.Prevoz.DuzinaM.Value * (z.Vozovi.Count == 1 && v.Najava != null && v.Najava.BrojKola > 0 && kola[i].HasValue ? (decimal)kola[i].Value / v.Najava.BrojKola.Value : 1)).Sum() + l.Sum(x => x.Serija == null ? 0 : x.Serija.DuzinaM ?? 0);
        }

        // ---------- put ----------

        // Električna bez puta pod mrežom i preteška lokomotiva idu običnim putem, a provera to prijavljuje kao upozorenje iz teksta.
        private Vuca Put(ZadatakTeksta z, ZadatakPlana p)
        {
            var v = new Vuca { Rezi = z.Vrsta == VrstaZadatka.Rezi, Masa = p.MasaT, Duzina = p.DuzinaM, Via = z.ViaID == z.OdID || z.ViaID == z.DoID ? null : z.ViaID };
            List<SerijaLok> sve = z.Lokomotive.Select(l => loks.First(x => x.ID == l.LokomotivaID).Serija).Where(s => s != null).ToList();
            v.Serije = z.Lokomotive.Where(l => l.Uloga != UlogaLok.PreveziSe).Select(l => loks.First(x => x.ID == l.LokomotivaID).Serija).ToList();
            bool znaSerije = v.Serije.Count > 0 && v.Serije.All(s => s != null);
            KlasaVoza kl = sve.Count == 0 ? new KlasaVoza() : KlasaVoza.Za(sve.ToArray());
            kl = new KlasaVoza { Elektro = v.Serije.Any(s => s != null && s.Elektro), Osovinsko = kl.Osovinsko, Vmax = kl.Vmax };
            foreach (KlasaVoza k in new[] { kl, new KlasaVoza { Osovinsko = kl.Osovinsko, Vmax = kl.Vmax }, new KlasaVoza { Vmax = kl.Vmax } })
            {
                foreach (PutVoza put in Putevi(z.OdID.Value, z.DoID.Value, v, k))
                {
                    MasaNaRuti m = v.Rezi || !v.Masa.HasValue || !znaSerije ? null : moc.Dozvoljena(v.Serije, put.Deonice, v.Masa);
                    bool moze = m == null || m.Moze(v.Masa.Value);
                    if (v.Put != null && !moze) continue;
                    v.Put = m != null && moze ? mreza.ZaMasu(put, m.Minuta) : put;
                    v.Dozvoljena = m == null ? null : m.DozvoljenaT;
                    v.Moze = moze;
                    v.Kl = k;
                    if (moze) break;
                }
                if (v.Put != null) return v;
            }
            return null;
        }

        private IEnumerable<PutVoza> Putevi(int od, int doS, Vuca v, KlasaVoza k)
        {
            if (!v.Via.HasValue)
            {
                if (!v.Rezi) return mreza.Voz(od, doS, k, v.Masa, v.Duzina);
                PutVoza x = mreza.Rezi(od, doS, k);
                return x == null ? new PutVoza[0] : new[] { x };
            }
            PutVoza a, b;
            if (v.Rezi) { a = mreza.Rezi(od, v.Via.Value, k); b = mreza.Rezi(v.Via.Value, doS, k); }
            else { a = mreza.Voz(od, v.Via.Value, k, v.Masa, v.Duzina).FirstOrDefault(); b = mreza.Voz(v.Via.Value, doS, k, v.Masa, v.Duzina).FirstOrDefault(); }
            if (a == null || b == null) return new PutVoza[0];
            List<DeonicaRute> d = a.Deonice.Concat(b.Deonice).ToList();
            return new[] { mreza.IzDeonica(d, mreza.Delovi(d, v.Rezi ? null : v.Masa, v.Rezi ? null : v.Duzina), v.Rezi, v.Rezi ? k.Vmax : 0) };
        }

        // Obilazak vredi samo ako prolazi kroz „Via“ iz teksta i ako lokomotive na njemu vuku tu masu.
        private PutVoza Prihvati(Vuca v, PutVoza put)
        {
            if (v.Via.HasValue && put.Deonice.All(d => d.DoID != v.Via.Value)) return null;
            if (v.Rezi || !v.Masa.HasValue || !v.Moze || v.Serije.Any(s => s == null)) return put;
            MasaNaRuti m = moc.Dozvoljena(v.Serije, put.Deonice, v.Masa);
            return m.Moze(v.Masa.Value) ? mreza.ZaMasu(put, m.Minuta) : null;
        }

        // Vožnja iz teksta u dato vreme: posle zauzetosti lokomotive i uz obilazak ili čekanje zbog zatvora pruge.
        private ZadatakPlana Voznja(ZadatakPlana sablon, DateTime t)
        {
            Vuca v = vuce[sablon.TekstRB.Value];
            List<Interval> zauzece = sablon.Lokomotive.SelectMany(l => loks.First(x => x.ID == l.LokomotivaID).Zauzece).Where(q => q.Do < granica).OrderBy(q => q.Od).ToList();
            foreach (Interval q in zauzece) if (q.Od < t.AddMinutes(v.Put.Trajanje.Minuta) && q.Do > t) t = q.Do;
            PutVoza put = mreza.UzZatvore(v.Put, v.Kl, v.Rezi, v.Rezi ? null : v.Masa, v.Rezi ? null : v.Duzina, ref t, x => Prihvati(v, x), v) ?? v.Put;
            ZadatakPlana k = sablon.Plitka();
            k.Upozorenja = new List<string>();
            k.Polazak = t;
            k.Dolazak = t.AddMinutes(put.Trajanje.Minuta);
            k.Km = put.Km;
            k.KmNajkrace = put.KmNajkrace;
            k.ViaID = v.Via ?? put.ViaID;
            k.Deonice = put.Deonice;
            k.Delovi = put.Delovi;
            k.Trajanje = put.Trajanje;
            if (!v.Rezi && v.Masa.HasValue && put.Zatvor != null && v.Serije.All(s => s != null)) k.DozvoljenaT = moc.Dozvoljena(v.Serije, put.Deonice, v.Masa).DozvoljenaT;
            k.Zatvor(put.Zatvor);
            return k;
        }

        // ---------- redosled i izbor plana ----------

        // Redosled u kom se zadacima traže mašinovođe: svaki posle svojih prethodnika, a među spremnima najraniji (uz pomeraj koji pretraga menja).
        private List<int> Poredaj(double[] pomeraj)
        {
            var ostalo = Enumerable.Range(0, redom.Count).ToList();
            var slobodna = new Dictionary<int, DateTime>();
            var kola = new Dictionary<VozTeksta, DateTime>();
            var red = new List<int>();
            while (ostalo.Count > 0)
            {
                int naj = -1;
                double ocena = double.MaxValue;
                DateTime pocinje = u.Sada;
                foreach (int i in ostalo)
                {
                    ZadatakTeksta z = redom[i];
                    // Ranije u redosledu teksta, sa istom lokomotivom ili istim kolima, mora pre.
                    if (ostalo.TakeWhile(j => j != i).Any(j => redom[j].Lokomotive.Any(l => z.Uloga(l.LokomotivaID) != null) || (redom[j].IstaKola(z) && redom[j].Vozovi.Any(z.Vozovi.Contains)))) continue;
                    DateTime t = z.Najranije ?? u.Sada, x;
                    foreach (LokNaZadatku l in z.Lokomotive) if (slobodna.TryGetValue(l.LokomotivaID, out x) && x > t) t = x;
                    foreach (VozTeksta v in z.Vozovi) if (kola.TryGetValue(v, out x) && x > t) t = x;
                    double o = (t - u.Sada).TotalHours + pomeraj[i];
                    if (o < ocena) { ocena = o; naj = i; pocinje = t; }
                }
                ostalo.Remove(naj);
                red.Add(naj);
                DateTime kraj = pocinje.AddMinutes(trajanje[redom[naj]]);
                foreach (LokNaZadatku l in redom[naj].Lokomotive) slobodna[l.LokomotivaID] = kraj;
                foreach (VozTeksta v in redom[naj].Vozovi) kola[v] = kraj;
            }
            return red;
        }

        private sealed class Pokusaj
        {
            internal PlanTmp Plan;
            internal double[] Pomeraj;
            internal double Ocena;
            internal string Kljuc;
        }

        private Pokusaj Probaj(double[] pomeraj)
        {
            var plan = new PlanTmp { Izvor = IzvorPlana.Operatika, Od = u.Sada, Do = granica, DanaUnazad = u.Parametri.PeriodDana, Lokomotive = loks.Select(l => l.Kopija()).ToList(), Operatika = Tekst };
            int n = 0;
            foreach (int i in Poredaj(pomeraj))
            {
                ZadatakPlana z = sabloni[i].Kopija();
                int min = z.TrajanjeMin;
                z.RB = n + 1;
                z.Polazak = u.Sada.AddSeconds(n++);
                z.Dolazak = z.Polazak.AddMinutes(min);
                plan.Zadaci.Add(z);
            }
            TmpDopuna.Preracunaj(plan, u, mreza, moc, ljudi, Voznja);
            List<ZadatakPlana> iz = plan.Zadaci.Where(z => z.TekstRB.HasValue && !z.Stajanje).ToList();
            int bez = u.Osoblje == null ? 0 : plan.Zadaci.Where(z => !z.Stajanje).Sum(z => z.Lokomotive.Count(l => l.Uloga != UlogaLok.PreveziSe && !l.Vozac.HasValue));
            int poziv = u.Osoblje == null ? 0 : new TmpSmene(new TmpPosada(u, mreza, ljudi, plan.Lokomotive), mreza, u.Parametri).NaPoziv(plan.Zadaci);
            plan.Mere.NaPoziv = poziv;
            int vozova = u.Osoblje == null ? 0 : TmpDopuna.NeisplaniranihVozova(plan, u, granica);
            // Prvo što više celih vozova. Zadatak koji ispadne iz perioda je gori od zadatka koji čeka mašinovođu. Zatim mašinovođe na što više zadataka, pa redovni pre na poziv, pa što raniji završetak i manje smenjivanja.
            return new Pokusaj { Plan = plan, Pomeraj = pomeraj, Ocena = vozova * 3000 + bez * 1000 + iz.Count(z => z.Dolazak > granica) * 1500 + poziv * 50 + iz.Sum(z => (z.Dolazak - u.Sada).TotalHours) + plan.Mere.Smenjivanja * u.Parametri.TezinaSmenjivanje };
        }

        // Najbolji planovi redom; konačno osoblje i proveru radi TmpPlaner.
        internal List<PlanTmp> Napravi(double sekundi, Action<int, string> napredak, Func<bool> prekini)
        {
            DateTime pocetak = DateTime.Now;
            var svi = new List<Pokusaj> { Probaj(new double[redom.Count]) };
            Pokusaj naj = svi[0];
            int bezNapretka = 0, krug = 0;
            while (redom.Count > 1 && u.Osoblje != null && bezNapretka < BezNapretka && (DateTime.Now - pocetak).TotalSeconds < sekundi && (prekini == null || !prekini()))
            {
                double[] od = naj.Pomeraj;
                PlanTmp tek = naj.Plan;
                int k = krug;
                Pokusaj[] novi = Enumerable.Range(0, Niti).AsParallel().AsOrdered().WithDegreeOfParallelism(Niti).Select(n => Probaj(Izmeni(od, tek, new Random(k * 100 + n)))).ToArray();
                Pokusaj bolji = novi.OrderBy(q => q.Ocena).First();
                bezNapretka = bolji.Ocena < naj.Ocena - 0.01 ? 0 : bezNapretka + 1;
                if (bolji.Ocena < naj.Ocena - 0.01) naj = bolji;
                svi = Razliciti(svi.Concat(novi)).Take(NajvisePlanova).ToList();
                krug++;
                if (napredak != null) napredak(Math.Min(90, 10 + (int)(80 * (DateTime.Now - pocetak).TotalSeconds / sekundi)), "Mašinovođe i vremena… pokriveno " + tek.Zadaci.Count(z => z.TekstRB.HasValue && !z.Stajanje && z.Lokomotive.All(l => l.Uloga == UlogaLok.PreveziSe || l.Vozac.HasValue)));
            }
            foreach (Pokusaj q in svi) { pomeraji[q.Plan] = q.Pomeraj; q.Plan.Mere.Iteracija = 1 + krug * Niti; q.Plan.Mere.Ocena = q.Ocena; Skrati(q.Plan); }
            return svi.Select(q => q.Plan).ToList();
        }

        // Različit redosled često da isti plan; dalje se računa samo jedan od njih.
        private static List<Pokusaj> Razliciti(IEnumerable<Pokusaj> l)
        {
            var bilo = new HashSet<string>();
            return l.OrderBy(q => q.Ocena).Where(q => bilo.Add(q.Kljuc ?? (q.Kljuc = string.Join(";", q.Plan.Zadaci.Where(z => !z.Stajanje).Select(z => z.TekstRB + "@" + z.Polazak.Ticks / TimeSpan.TicksPerMinute + ":" + string.Join(",", z.Lokomotive.Select(x => x.LokomotivaID + "=" + x.Vozac))).OrderBy(x => x, StringComparer.Ordinal))))).ToList();
        }

        // Isti redosled traženja i njegove izmene, posle novih zabrana (TmpLjudi.Zabrane); najbolji je prvi.
        internal List<PlanTmp> Ponovi(PlanTmp p, int krug)
        {
            double[] od = pomeraji[p];
            List<Pokusaj> l = Razliciti(Enumerable.Range(0, Niti * 5).AsParallel().AsOrdered().WithDegreeOfParallelism(Niti).Select(n => Probaj(n == 0 ? od : Izmeni(od, p, new Random(1000000 + krug * 100 + n)))).ToArray());
            foreach (Pokusaj q in l)
            {
                pomeraji[q.Plan] = q.Pomeraj;
                q.Plan.Mere.Iteracija = p.Mere.Iteracija + 1;
                q.Plan.Mere.Ocena = q.Ocena;
                Skrati(q.Plan);
            }
            return l.Select(q => q.Plan).ToList();
        }

        // Mašinovođa bez povratka: isti redosled, a ranije ga menja drugi (dorada v7). Lokomotiva i voz su iz teksta, pa se ne menjaju.
        internal List<PlanTmp> VratiLjude(PlanTmp p, IEnumerable<int> ostaju)
        {
            double[] od = pomeraji[p];
            var l = new List<Pokusaj>();
            foreach (ZabranaVoznje x in ostaju.Distinct().SelectMany(s => ZabranaVoznje.Skrati(p.Zadaci, s)).ToList())
            {
                ljudi.Zabrane.Add(x);
                l.Add(Probaj(od));
                ljudi.Zabrane.Remove(x);
            }
            l = Razliciti(l);
            foreach (Pokusaj q in l)
            {
                pomeraji[q.Plan] = q.Pomeraj;
                q.Plan.Mere.Iteracija = p.Mere.Iteracija;
                q.Plan.Mere.Ocena = q.Ocena;
                Skrati(q.Plan);
            }
            return l.Select(q => q.Plan).ToList();
        }

        // Mašinovođe zbog kojih je provera prijavila kršenje koje ne potiče iz teksta, sa lokomotivom na kojoj su.
        internal static List<ZabranaVoznje> Prekrsioci(PlanTmp plan, IEnumerable<ProblemPlana> krsenja)
        {
            var l = new List<ZabranaVoznje>();
            foreach (ProblemPlana x in krsenja)
                foreach (MestoOsoblja m in plan.Osoblje.Where(m => m.Uloga == Pravila.PonudaOsoblja.UlogaMasinovodja && m.DeSifra.HasValue && m.LokomotivaID.HasValue && x.ZadatakRB.HasValue && m.ZadatakRB == x.ZadatakRB && (!x.LokomotivaID.HasValue || m.LokomotivaID == x.LokomotivaID)))
                {
                    // Ko je ostao bez povratka ne može ni na jednu lokomotivu u narednoj smeni.
                    if (x.Razlog == TmpProveraPrevoza.Ostao) { l.Add(new ZabranaVoznje { DeSifra = m.DeSifra.Value, LokomotivaID = -1, SveOsim = true, Od = m.Od.AddHours(-ZabranaH), Do = DateTime.MaxValue }); continue; }
                    MestoOsoblja stari = x.Razlog != TmpProvera.SmenaPreKraja ? null : plan.Osoblje.Where(q => q.LokomotivaID == m.LokomotivaID && q.Uloga == m.Uloga && q.DeSifra.HasValue && q.DeSifra != m.DeSifra && q.Od < m.Od).OrderByDescending(q => q.Od).FirstOrDefault();
                    if (stari != null) { l.Add(new ZabranaVoznje { DeSifra = stari.DeSifra.Value, LokomotivaID = m.LokomotivaID.Value, Ostalima = true, Od = m.Od.AddMinutes(-60), Do = m.Od.AddMinutes(60) }); continue; }
                    MestoOsoblja pre = x.Razlog != TmpProvera.PrelazakRedovnog ? null : plan.Osoblje.Where(q => q.DeSifra == m.DeSifra && q.Uloga == m.Uloga && q.LokomotivaID.HasValue && q.LokomotivaID != m.LokomotivaID && q.Od < m.Od).OrderBy(q => q.Od).LastOrDefault();
                    if (pre == null) l.Add(Zabrana(m));
                    else l.Add(new ZabranaVoznje { DeSifra = m.DeSifra.Value, LokomotivaID = pre.LokomotivaID.Value, SveOsim = true, Od = pre.Od, Do = m.SmenaDo ?? m.Do });
                }
            return l;
        }

        private static ZabranaVoznje Zabrana(MestoOsoblja m) { return new ZabranaVoznje { DeSifra = m.DeSifra.Value, LokomotivaID = m.LokomotivaID.Value, Od = m.Od.AddHours(-ZabranaH), Do = m.Do.AddHours(ZabranaH) }; }

        // Zadatak bez mašinovođe dobija prednost, a ponekad se izmeni i redosled nasumično izabranih.
        private double[] Izmeni(double[] p, PlanTmp plan, Random g)
        {
            double[] n = (double[])p.Clone();
            var bez = new HashSet<int>(plan.Zadaci.Where(z => z.TekstRB.HasValue && z.Lokomotive.Any(l => l.Uloga != UlogaLok.PreveziSe && !l.Vozac.HasValue)).Select(z => z.TekstRB.Value));
            List<int> njihovi = Enumerable.Range(0, redom.Count).Where(i => bez.Contains(redom[i].RB)).ToList();
            if (njihovi.Count > 0 && g.Next(3) > 0)
            {
                int i = njihovi[g.Next(njihovi.Count)];
                double za = 1 + g.NextDouble() * 12;
                // I raniji zadaci iste lokomotive moraju ranije.
                foreach (int j in Enumerable.Range(0, i + 1).Where(j => j == i || redom[j].Lokomotive.Any(l => redom[i].Uloga(l.LokomotivaID) != null))) n[j] -= za;
            }
            for (int k = 1 + g.Next(3); k > 0; k--) n[g.Next(n.Length)] += (g.NextDouble() - 0.5) * 12;
            return n;
        }

        // Period je od početka do kraja poslednjeg zadatka, najviše 48 h; šta ne staje ostaje u spisku sa razlogom.
        private void Skrati(PlanTmp plan)
        {
            List<ZadatakPlana> van = plan.Zadaci.Where(z => !z.Stajanje && z.Dolazak > granica).ToList();
            plan.Zadaci.RemoveAll(van.Contains);
            plan.Problemi.AddRange(problemi);
            foreach (ZadatakPlana z in van.Where(q => q.TekstRB.HasValue).GroupBy(q => q.TekstRB).Select(g => g.First()))
            {
                LokomotivaPlana l = plan.Lok(z.Lokomotive[0].LokomotivaID);
                string zasto = "ne staje u " + UlazPlana.NajduziPeriodH.ToString("0") + " h od početka plana (završio bi se " + z.Dolazak.ToString("dd.MM. HH:mm") + ")";
                plan.Problemi.Add(new ProblemPlana { Vrsta = VrstaProblema.Upozorenje, Razlog = "izostavljeno iz teksta", Izvor = IzvorPlana.Operatika, LokomotivaID = l.ID, JobID = z.Poslovi.Select(j => (int?)j.JobID).FirstOrDefault(), Grupa = z.Poslovi.Count == 0 ? (int?)null : 1, Opis = l.Oznaka + ": „" + (Tekst.Recenica(z.TekstRB) ?? "") + "“ – " + zasto + "." });
                foreach (JobNaZadatku j in z.Poslovi.Where(j => plan.Problemi.All(q => q.Vrsta != VrstaProblema.Neisplaniran || q.Kljuc != j.Kljuc)))
                    plan.Problemi.Add(new ProblemPlana { Vrsta = VrstaProblema.Neisplaniran, Razlog = "van " + UlazPlana.NajduziPeriodH.ToString("0") + " h", Izvor = j.Izvor, JobID = j.JobID, Grupa = j.Grupa, Opis = "Voz " + zasto + "." });
            }
            Period(plan);
            TmpDopuna.Stajanja(plan, u.Parametri);
            plan.Numerisi();
        }

        // ---------- posle računa i posle svake ručne izmene ----------

        internal static void Period(PlanTmp plan)
        {
            DateTime granica = plan.Od.AddHours(UlazPlana.NajduziPeriodH), bar = plan.Od.AddHours(1);
            DateTime kraj = plan.Zadaci.Where(z => !z.Stajanje).Select(z => z.Dolazak).Concat(plan.Operatika.Rasprema.Values.Where(q => q.Do.HasValue).Select(q => q.Do.Value)).Where(t => t <= granica).DefaultIfEmpty(bar).Max();
            plan.Do = kraj < bar ? bar : kraj;
        }

        // Zadatak posle onog koji čeka mašinovođu: vremena su računata kao da je i taj urađen.
        internal static void Zavisni(PlanTmp plan, UlazPlana u)
        {
            const string poc = "Zavisi od zadatka koji čeka mašinovođu";
            if (u.Osoblje == null) return;
            var ceka = new HashSet<ZadatakPlana>();
            var redosled = plan.Zadaci.Where(z => !z.Stajanje).OrderBy(z => z.Polazak).ThenBy(z => z.Dolazak).ToList();
            foreach (ZadatakPlana z in redosled)
            {
                z.Upozorenja.RemoveAll(x => x.StartsWith(poc));
                List<ZadatakPlana> pre = redosled.TakeWhile(q => q != z).ToList();
                ZadatakPlana uzrok = z.Lokomotive.Select(l => pre.LastOrDefault(q => q.Uloga(l.LokomotivaID) != null)).Concat(z.Poslovi.Select(j => pre.LastOrDefault(q => q.Vrsta == VrstaZadatka.Prevoz && q.Poslovi.Any(w => w.Kljuc == j.Kljuc)))).FirstOrDefault(q => q != null && ceka.Contains(q));
                if (uzrok != null) z.Upozorenja.Add(poc + ": " + plan.Lok(uzrok.Lokomotive[0].LokomotivaID).Oznaka + ", " + u.Kontekst.Naziv(uzrok.OdID) + (uzrok.Voznja ? " – " + u.Kontekst.Naziv(uzrok.DoID) : "") + ". Vreme je računato kao da se i on obavi.");
                if (uzrok != null || z.Lokomotive.Any(l => l.Uloga != UlogaLok.PreveziSe && !l.Vozac.HasValue)) ceka.Add(z);
            }
        }

        internal static MasaVoza MasaIz(PlanTmp plan, ZadatakPlana z)
        {
            MasaVoza m = null;
            if (plan.Operatika != null && z.TekstRB.HasValue) plan.Operatika.Mase.TryGetValue(z.TekstRB.Value, out m);
            return m;
        }

        internal static bool Upozorenje(ProblemPlana x) { return x.Vrsta == VrstaProblema.Krsenje && x.Razlog != null && x.Razlog.StartsWith(IzTeksta); }

        // Zbir za formu i izveštaj: jedan zadatak iz teksta je pokriven kad svi njegovi delovi imaju mašinovođu.
        internal static ZbirOperatike Zbir(PlanTmp plan)
        {
            var z = new ZbirOperatike { Zadataka = plan.Operatika == null ? 0 : plan.Operatika.Zadataka, Upozorenja = plan.Problemi.Count(Upozorenje) };
            var pokriveni = new HashSet<string>(plan.Osoblje.Where(m => m.Uloga == Pravila.PonudaOsoblja.UlogaMasinovodja && m.DeSifra.HasValue).Select(m => m.ZadatakRB + "|" + m.LokomotivaID));
            foreach (var g in plan.Zadaci.Where(q => q.TekstRB.HasValue && !q.Stajanje).GroupBy(q => q.TekstRB.Value))
            {
                z.UPlanu++;
                if (g.All(q => q.Lokomotive.All(l => l.Uloga == UlogaLok.PreveziSe || pokriveni.Contains(q.RB + "|" + l.LokomotivaID)))) z.Pokriveno++; else z.Ceka++;
            }
            foreach (var g in plan.Zadaci.Where(q => q.TekstRB.HasValue && q.Vrsta == VrstaZadatka.Prevoz).GroupBy(q => MasaIz(plan, q) == null ? -q.TekstRB.Value : MasaIz(plan, q).Voz))
            {
                MasaVoza m = MasaIz(plan, g.First());
                // Planovi iz v5 nemaju zapisan izvor, a masu su mogli da dobiju samo iz najave.
                string izvor = m == null ? g.First().MasaT.HasValue ? MasaVoza.IzNajave : null : m.Izvor;
                if (izvor == MasaVoza.IzTeksta) z.MasaTekst++; else if (izvor == MasaVoza.IzNajave) z.MasaNajava++; else if (izvor == MasaVoza.Rucno) z.MasaRucno++; else z.BezMase++;
            }
            foreach (DeoPuta d in plan.Zadaci.Where(q => q.Voznja).SelectMany(q => q.Delovi)) if (d.BezTrase) z.BezTrase++; else z.Trasa++;
            return z;
        }
    }

    internal sealed class ZbirOperatike
    {
        internal int MasaTekst, MasaNajava, MasaRucno, BezMase;
        internal int Zadataka, UPlanu, Pokriveno, Ceka, Trasa, BezTrase, Upozorenja;
        internal string Opis()
        {
            return "Zadataka iz teksta " + Zadataka + " · sa mašinovođom " + Pokriveno + " · čeka mašinovođu " + Ceka + (Zadataka > UPlanu ? " · nije u planu " + (Zadataka - UPlanu) : "") + " · trase: nađeno " + Trasa + ", nedostaje " + BezTrase + " · upozorenja iz teksta " + Upozorenja +
                " · masa vozova: iz teksta " + MasaTekst + ", iz najave " + MasaNajava + ", ručno " + MasaRucno + ", nije poznata " + BezMase;
        }
    }
}
