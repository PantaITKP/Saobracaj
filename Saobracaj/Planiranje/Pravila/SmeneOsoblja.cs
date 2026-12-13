using System;
using System.Collections.Generic;
using System.Linq;
using Saobracaj.Planiranje.Modeli;

namespace Saobracaj.Planiranje.Pravila
{
    // Odluka korisnika 13.12.2026: osoblje se ne raspoređuje mesto po mesto, nego prvo smene, pa raspored.
    //   1. Smene: radna mesta iste struke se ulančavaju u smene. Vozovođa i pregledač rade više vozova istovremeno na istom čvoru
    //      (stanice do PonudaOsoblja.SusednaStanicaKm, pravilo 8.18), pa se njihova mesta na čvoru koja se preklapaju spajaju u blok.
    //      Mašinovođa i pomoćnik rade jedan voz u isto vreme; mašinovođa vozi i rezi vožnju do voza. Smena traje najviše
    //      SMENA_MAX_H_MASINOVODJA / SMENA_MAX_H_PREGLEDAC (13 h) ili SMENA_MAX_H (12 h).
    //   2. Raspored: svi ljudi i sve smene odjednom (mađarski algoritam), najmanji put od polazne (matične) stanice i nazad;
    //      do početka smene najviše MAX_PUT_DO_SMENE_MIN (180 min). Ljudi sa više kvalifikacija su skuplji, pa ostaju za smene
    //      koje niko drugi ne može da pokrije.
    //   Stalni pregledač (parametar STALNI_PREGLEDAC: stanica → DeSifra) radi svaki voz na svom čvoru.
    //   Samo pregled (oznaka OP_OsobljePlan.SamoPregled) – radnik se raspoređuje samo kao pregledač.
    //   Smena bez čoveka je spisak potrebe (čvor, struka, od–do).
    internal static class SmeneOsoblja
    {
        internal const string Masinovodja = "Mašinovođa", Pomocnik = "Pomoćnik mašinovođe", Vozovodja = "Vozovođa", Pregledac = "Pregledač kola", Manevrista = "Manevrista";
        internal static readonly string[] Struke = { Masinovodja, Pomocnik, Vozovodja, Pregledac, Manevrista };

        private const int BudzetPretrage = 200000;

        // Ključevi parametara koje raspored koristi; pozivalac ih učitava u PlanKontekst (ParametriRepo.ZaKljuc).
        internal static readonly string[] KljuceviParametara =
            { "SMENA_MAX_H", "SMENA_MAX_H_MASINOVODJA", "SMENA_MAX_H_PREGLEDAC", "MAX_PUT_DO_SMENE_MIN", "STALNI_PREGLEDAC", "BRZINA_PRAZNE_VOZNJE_KMH" };

        internal sealed class Mesto
        {
            internal TaskOsoba RadnoMesto;
            internal TaskOP Task;
            internal string Struka;
            internal int StanicaID;
            internal int KrajID;
            internal DateTime Od;
            internal DateTime Do;
        }

        internal sealed class Blok
        {
            internal string Struka;
            internal int StanicaID;
            internal int KrajID;
            internal DateTime Od;
            internal DateTime Do;
            internal readonly List<Mesto> Mesta = new List<Mesto>();
        }

        internal sealed class Smena
        {
            internal string Struka;
            internal readonly List<Blok> Blokovi = new List<Blok>();
            internal OsobaPlan Osoba;
            internal int PutMin;
            internal bool Stalni;
            internal string Razlog;
            internal DateTime Od { get { return Blokovi[0].Od; } }
            internal DateTime Do { get { return Blokovi.Max(b => b.Do); } }
            internal int PocetakID { get { return Blokovi[0].StanicaID; } }
            internal int KrajID { get { return Blokovi[Blokovi.Count - 1].KrajID; } }
            internal IEnumerable<Mesto> Mesta { get { return Blokovi.SelectMany(b => b.Mesta); } }
        }

        internal sealed class Rezultat
        {
            internal readonly List<Smena> Smene = new List<Smena>();
            // Radna mesta koja se ne raspoređuju po smenama (mašinovođa dodatne lokomotive, mašinovođa na manevri, ostali).
            internal readonly List<Mesto> Ostala = new List<Mesto>();
        }

        internal static string StrukaZa(TaskOsoba m)
        {
            if (m.LokomotivaID.HasValue) return null;
            switch (m.Uloga)
            {
                case PonudaOsoblja.UlogaMasinovodja: return Masinovodja;
                case PonudaOsoblja.UlogaPomocnik: return Pomocnik;
                case PonudaOsoblja.UlogaVozovodja: return Vozovodja;
                case PonudaOsoblja.UlogaPrijem:
                case PonudaOsoblja.UlogaPredaja: return Pregledac;
                case PonudaOsoblja.UlogaManevrista: return Manevrista;
                default: return null;
            }
        }

        private static bool Ume(OsobaPlan o, string struka)
        {
            switch (struka)
            {
                case Masinovodja: return o.Masinovodja;
                case Pomocnik: return o.Pomocnik;
                case Vozovodja: return o.Vozovodja;
                case Pregledac: return o.Pregledac;
                case Manevrista: return o.Manevrista;
                default: return false;
            }
        }

        private static int BrojKvalifikacija(OsobaPlan o)
        {
            return (o.Masinovodja ? 1 : 0) + (o.Pomocnik ? 1 : 0) + (o.Vozovodja ? 1 : 0) + (o.Pregledac ? 1 : 0) + (o.Manevrista ? 1 : 0);
        }

        // Vozovođa i pregledač rade više vozova istovremeno na istom čvoru.
        private static bool VisePoslova(string struka) { return struka == Vozovodja || struka == Pregledac; }

        // Mašinovođa i pomoćnik se voze sa vozom i završavaju u krajnjoj stanici taska; ostali ostaju na čvoru.
        private static bool VoziSe(string struka) { return struka == Masinovodja || struka == Pomocnik; }

        private static bool Stanicna(string struka) { return struka == Pregledac || struka == Manevrista; }

        internal static decimal MaxSatiSmene(PlanKontekst k, string struka, DateTime datum)
        {
            decimal opste = k.Parametar("SMENA_MAX_H", datum, null, null, null, 12);
            if (struka == Masinovodja) return k.Parametar("SMENA_MAX_H_MASINOVODJA", datum, null, null, null, 13);
            if (struka == Pregledac) return k.Parametar("SMENA_MAX_H_PREGLEDAC", datum, null, null, null, 13);
            return opste;
        }

        // Vrednosti parametra (svi važeći redovi, npr. lista radnika); stanica je null kad je red za sve stanice.
        private static List<ParametarRed> Redovi(PlanKontekst k, string kljuc, DateTime datum)
        {
            List<ParametarRed> r;
            if (!k.Parametri.TryGetValue(kljuc, out r)) return new List<ParametarRed>();
            DateTime dan = datum.Date;
            return r.Where(x => x.VaziOd.Date <= dan && (!x.VaziDo.HasValue || dan < x.VaziDo.Value.Date)).ToList();
        }

        // taskovi: taskovi testa sa radnim mestima (i njihove rezi vožnje); preskoci: radna mesta koja već imaju zadatak.
        internal static Rezultat Napravi(OsobljeKontekst o, IList<TaskOP> taskovi, ICollection<int> preskoci)
        {
            PlanKontekst k = o.Plan;
            var rez = new Rezultat();
            var svaMesta = new List<Mesto>();
            foreach (TaskOP t in taskovi.Where(x => x.AktivanPlan && (x.Status == StatusTaska.Otvoren || x.Status == StatusTaska.Lansiran)))
                foreach (TaskOsoba m in t.Osoblje)
                {
                    if (preskoci != null && preskoci.Contains(m.ID)) continue;
                    string s = StrukaZa(m);
                    var x = new Mesto { RadnoMesto = m, Task = t, Struka = s, StanicaID = m.StanicaID, Od = m.Od, Do = m.Do };
                    x.KrajID = s != null && VoziSe(s) && m.StanicaID == t.OdID ? t.DoID : m.StanicaID;
                    if (s == null) rez.Ostala.Add(x);
                    else svaMesta.Add(x);
                }
            if (svaMesta.Count == 0) return rez;

            DateTime datum = svaMesta.Min(m => m.Od);
            decimal brzina = k.Parametar("BRZINA_PRAZNE_VOZNJE_KMH", datum, null, null, null, 50);
            int maxPut = (int)k.Parametar("MAX_PUT_DO_SMENE_MIN", datum, null, null, null, 180);
            var rastojanja = new Dictionary<int, Dictionary<int, decimal>>();
            Func<int, int, int?> putMin = (a, b) =>
            {
                if (a == b) return 0;
                Dictionary<int, decimal> d;
                if (!rastojanja.TryGetValue(b, out d)) rastojanja[b] = d = k.Graf.Rastojanja(b);
                decimal km;
                if (!d.TryGetValue(a, out km)) return null;
                return brzina > 0 ? (int)Math.Ceiling(km / brzina * 60) : 0;
            };

            // Čvorovi: stanice do SusednaStanicaKm mrežom (unija).
            var roditelj = new Dictionary<int, int>();
            Func<int, int> koren = null;
            koren = s => { int r; if (!roditelj.TryGetValue(s, out r)) { roditelj[s] = s; return s; } return r == s ? s : (roditelj[s] = koren(r)); };
            List<int> stanice = svaMesta.Select(m => m.StanicaID).Concat(svaMesta.Select(m => m.KrajID)).Distinct().ToList();
            foreach (int a in stanice)
                foreach (int b in stanice)
                    if (a < b && PonudaOsoblja.IstaIliSusedna(k, a, b)) roditelj[koren(a)] = koren(b);
            Func<int, int> cvor = s => koren(s);

            // Stalni pregledač i samo pregled (parametri).
            var stalni = new Dictionary<int, int>();   // čvor → DeSifra
            foreach (ParametarRed r in Redovi(k, "STALNI_PREGLEDAC", datum).Where(x => x.StanicaID.HasValue))
            {
                if (!roditelj.ContainsKey(r.StanicaID.Value)) roditelj[r.StanicaID.Value] = r.StanicaID.Value;
                stalni[cvor(r.StanicaID.Value)] = (int)r.Vrednost;
            }
            // Oznaka radnika u planiranju osoblja (OP_OsobljePlan.SamoPregled, OP_075).
            var samoPregled = new HashSet<int>(o.Osobe.Where(x => x.SamoPregled).Select(x => x.DeSifra));
            var stalniOsobe = new HashSet<int>(stalni.Values);
            List<OsobaPlan> osobe = o.Osobe.Where(x => x.Aktivan && !stalniOsobe.Contains(x.DeSifra)).ToList();

            // Ko je kvalifikovan i stiže do stanice (za izdvajanje mesta do kojih niko ne stiže).
            Func<string, int, bool> neko = (struka, st) => osobe.Any(x => Ume(x, struka) && (!samoPregled.Contains(x.DeSifra) || struka == Pregledac)
                && x.PolaznaNa(datum).HasValue && (putMin(x.PolaznaNa(datum).Value, st) ?? int.MaxValue) <= maxPut);

            foreach (string struka in Struke)
            {
                List<Mesto> mesta = svaMesta.Where(m => m.Struka == struka).OrderBy(m => m.Od).ThenBy(m => m.Task.ID).ToList();
                if (mesta.Count == 0) continue;
                double sati = (double)MaxSatiSmene(k, struka, datum);
                List<Blok> blokovi = Blokovi(mesta, struka, cvor, sati);

                if (struka == Pregledac)
                    foreach (KeyValuePair<int, int> s in stalni)
                    {
                        List<Blok> njegovi = blokovi.Where(b => cvor(b.StanicaID) == s.Key).ToList();
                        OsobaPlan p = o.Osobe.FirstOrDefault(x => x.DeSifra == s.Value);
                        if (njegovi.Count == 0 || p == null) continue;
                        var sm = new Smena { Struka = struka, Osoba = p, Stalni = true };
                        sm.Blokovi.AddRange(njegovi);
                        rez.Smene.Add(sm);
                        blokovi.RemoveAll(njegovi.Contains);
                    }

                // Stanična mesta do kojih niko ne stiže idu u svoje smene, da ne povuku za sobom mesta do kojih se stiže.
                List<Blok> dostupni = Stanicna(struka) ? blokovi.Where(b => neko(struka, b.StanicaID)).ToList() : blokovi;
                List<Blok> nedostupni = blokovi.Except(dostupni).ToList();
                foreach (List<Blok> lanac in Lanci(dostupni, sati, putMin).Concat(Lanci(nedostupni, sati, putMin)))
                {
                    var sm = new Smena { Struka = struka };
                    sm.Blokovi.AddRange(lanac);
                    rez.Smene.Add(sm);
                }
            }

            // Raspored: smene bez stalnog čoveka × ljudi. Smena bez čoveka se deli na manje delove (rezi vožnja ostaje uz svoj voz)
            // i raspoređuje ponovo sa ljudima koji su ostali slobodni – duga smena retko ima čoveka koji zna sve pruge i serije.
            var taskIds = new HashSet<int>(taskovi.Select(t => t.ID));
            // Zašto osoba ne može na smenu (null = može); put do početka smene.
            Func<Smena, OsobaPlan, Tuple<string, int>> provera = (s, x) =>
            {
                if (!Ume(x, s.Struka)) return Tuple.Create("kvalifikacija", 0);
                if (samoPregled.Contains(x.DeSifra) && s.Struka != Pregledac) return Tuple.Create("samo pregled", 0);
                int? polazna = x.PolaznaNa(s.Od);
                if (!polazna.HasValue) return Tuple.Create("bez matične", 0);
                // Samo domicilna: pregledač radi samo na svom čvoru.
                if (x.SamoDomicilna && s.Blokovi.Any(b => cvor(b.StanicaID) != cvor(polazna.Value))) return Tuple.Create("samo domicilna", 0);
                int? doPocetka = putMin(polazna.Value, s.PocetakID);
                if (!doPocetka.HasValue || doPocetka.Value > maxPut) return Tuple.Create("daleko", 0);
                if (PonudaOsoblja.Neraspoloziv(o, x.DeSifra, s.Od.AddMinutes(-doPocetka.Value), s.Do) != null) return Tuple.Create("odsutan", doPocetka.Value);
                if (s.Blokovi.Any(b => PonudaOsoblja.ZauzetDrugim(o, x.DeSifra, taskIds, b.Mesta[0].RadnoMesto.Uloga, b.StanicaID, b.Od, b.Do) != null))
                    return Tuple.Create("zauzet drugim poslom", doPocetka.Value);
                if (s.Struka == Masinovodja && NeznaVozove(o, x.DeSifra, s.Mesta.ToList()) != null) return Tuple.Create("ne zna prugu/seriju", doPocetka.Value);
                return Tuple.Create((string)null, doPocetka.Value);
            };
            var slobodni = new List<OsobaPlan>(osobe);
            List<Smena> zaRaspored = rez.Smene.Where(s => s.Osoba == null).ToList();
            for (int krug = 0; krug < 3 && zaRaspored.Count > 0 && slobodni.Count > 0; krug++)
            {
                var cena = new double[zaRaspored.Count, slobodni.Count];
                var put = new int[zaRaspored.Count, slobodni.Count];
                for (int i = 0; i < zaRaspored.Count; i++)
                    for (int j = 0; j < slobodni.Count; j++)
                    {
                        Tuple<string, int> p = provera(zaRaspored[i], slobodni[j]);
                        cena[i, j] = p.Item1 != null ? Madjarski.Nemoguce
                            : p.Item2 + (putMin(zaRaspored[i].KrajID, slobodni[j].PolaznaNa(zaRaspored[i].Od).Value) ?? 0) + 60 * (BrojKvalifikacija(slobodni[j]) - 1);
                        put[i, j] = p.Item2;
                    }
                int[] izbor = Madjarski.Resi(cena);
                var dodeljeni = new List<OsobaPlan>();
                var nove = new List<Smena>();
                for (int i = 0; i < zaRaspored.Count; i++)
                {
                    Smena s = zaRaspored[i];
                    if (izbor[i] >= 0) { s.Osoba = slobodni[izbor[i]]; s.PutMin = put[i, izbor[i]]; dodeljeni.Add(s.Osoba); continue; }
                    List<Smena> delovi = Podeli(s);
                    if (delovi.Count < 2) continue;
                    rez.Smene.Remove(s);
                    rez.Smene.AddRange(delovi);
                    nove.AddRange(delovi);
                }
                slobodni.RemoveAll(dodeljeni.Contains);
                zaRaspored = nove;
            }
            // Razlog za smene bez čoveka: koliko kvalifikovanih je u dometu i zašto nijedan ne može.
            foreach (Smena s in rez.Smene.Where(x => x.Osoba == null))
            {
                List<OsobaPlan> kvalifikovani = osobe.Where(x => Ume(x, s.Struka) && !(samoPregled.Contains(x.DeSifra) && s.Struka != Pregledac)).ToList();
                List<string> razlozi = kvalifikovani.Select(x => slobodni.Contains(x) ? provera(s, x).Item1 ?? "slobodan" : "raspoređen u drugu smenu")
                    .Where(r => r != "daleko" && r != "bez matične").ToList();
                s.Razlog = razlozi.Count == 0
                    ? "niko kvalifikovan ne stiže od matične stanice za " + (maxPut / 60.0).ToString("0.#") + " h"
                    : "u dometu " + razlozi.Count + ": " + string.Join(", ", razlozi.GroupBy(r => r).OrderByDescending(g => g.Count()).Select(g => g.Key + " " + g.Count()));
            }
            return rez;
        }

        // Smena bez čoveka se deli: mašinovođa – rezi vožnja sa vozom zbog koga se vozi, ostalo po bloku; ostale struke – po bloku.
        private static List<Smena> Podeli(Smena s)
        {
            var delovi = new List<Smena>();
            if (s.Blokovi.Count < 2) return delovi;
            Smena tekuca = null;
            foreach (Blok b in s.Blokovi)
            {
                bool nastavakRezija = tekuca != null && s.Struka == Masinovodja && tekuca.Blokovi.Count == 1
                    && tekuca.Blokovi[0].Mesta.All(m => m.Task.Rezija && m.Task.RezijaZaTaskID.HasValue && b.Mesta.Any(x => x.Task.ID == m.Task.RezijaZaTaskID.Value));
                if (nastavakRezija) { tekuca.Blokovi.Add(b); continue; }
                tekuca = new Smena { Struka = s.Struka };
                tekuca.Blokovi.Add(b);
                delovi.Add(tekuca);
            }
            return delovi;
        }

        // Mašinovođa zna serije i deonice svih vozova smene (kao u Ponudi osoblja).
        private static string NeznaVozove(OsobljeKontekst o, int osoba, List<Mesto> mesta)
        {
            var t = new TerminPosla();
            var lokomotive = new List<int>();
            foreach (Mesto m in mesta)
            {
                lokomotive.AddRange(m.Task.Lokomotive.Where(l => l.Uloga == TaskLokomotiva.Vucna).Select(l => l.LokomotivaID));
                for (int i = 1; i < m.Task.Stanice.Count; i++) t.DodajDeonicu(m.Task.Stanice[i].PrugaID, m.Task.Stanice[i - 1].StanicaID, m.Task.Stanice[i].StanicaID);
            }
            return PonudaOsoblja.NeznaVoz(o, osoba, lokomotive, t, mesta.Min(m => m.Od));
        }

        // Vozovođa i pregledač: mesta na istom čvoru koja se preklapaju su jedan blok (ne duži od smene). Ostali: mesto = blok.
        private static List<Blok> Blokovi(List<Mesto> mesta, string struka, Func<int, int> cvor, double sati)
        {
            var rez = new List<Blok>();
            if (!VisePoslova(struka))
            {
                foreach (Mesto m in mesta)
                {
                    var b = new Blok { Struka = struka, StanicaID = m.StanicaID, KrajID = m.KrajID, Od = m.Od, Do = m.Do };
                    b.Mesta.Add(m);
                    rez.Add(b);
                }
                return rez;
            }
            foreach (IGrouping<int, Mesto> g in mesta.GroupBy(m => cvor(m.StanicaID)))
            {
                Blok b = null;
                foreach (Mesto m in g.OrderBy(x => x.Od))
                {
                    if (b != null && m.Od <= b.Do && ((m.Do > b.Do ? m.Do : b.Do) - b.Od).TotalHours <= sati)
                    {
                        b.Mesta.Add(m);
                        if (m.Do > b.Do) b.Do = m.Do;
                        continue;
                    }
                    b = new Blok { Struka = struka, StanicaID = m.StanicaID, KrajID = m.StanicaID, Od = m.Od, Do = m.Do };
                    b.Mesta.Add(m);
                    rez.Add(b);
                }
            }
            return rez.OrderBy(b => b.Od).ToList();
        }

        private static bool Moze(List<Blok> lanac, Blok b, double sati, Func<int, int, int?> putMin)
        {
            Blok z = lanac[lanac.Count - 1];
            int? p = putMin(z.KrajID, b.StanicaID);
            return p.HasValue && z.Do.AddMinutes(p.Value) <= b.Od && (b.Do - lanac[0].Od).TotalHours <= sati;
        }

        // Najmanje smena: pohlepno (blok ide smeni koja je najskorije završila), pa pretraga sa vraćanjem za manje smena, u okviru budžeta.
        private static List<List<Blok>> Lanci(List<Blok> blokovi, double sati, Func<int, int, int?> putMin)
        {
            List<Blok> red = blokovi.OrderBy(b => b.Od).ThenBy(b => b.Do).ToList();
            var pohlepno = new List<List<Blok>>();
            foreach (Blok b in red)
            {
                List<Blok> najbolji = null;
                foreach (List<Blok> l in pohlepno)
                    if (Moze(l, b, sati, putMin) && (najbolji == null || l[l.Count - 1].Do > najbolji[najbolji.Count - 1].Do)) najbolji = l;
                if (najbolji == null) pohlepno.Add(new List<Blok> { b });
                else najbolji.Add(b);
            }
            List<List<Blok>> najbolje = pohlepno;
            for (int cilj = pohlepno.Count - 1; cilj >= 1; cilj--)
            {
                int koraka = 0;
                var lanci = new List<List<Blok>>();
                if (!Trazi(red, 0, cilj, lanci, sati, putMin, ref koraka)) break;
                najbolje = lanci.Select(l => new List<Blok>(l)).ToList();
            }
            return najbolje;
        }

        private static bool Trazi(List<Blok> red, int i, int cilj, List<List<Blok>> lanci, double sati, Func<int, int, int?> putMin, ref int koraka)
        {
            if (i == red.Count) return true;
            if (++koraka > BudzetPretrage) return false;
            Blok b = red[i];
            foreach (List<Blok> l in lanci.Where(x => Moze(x, b, sati, putMin)).OrderByDescending(x => x[x.Count - 1].Do).ToList())
            {
                l.Add(b);
                if (Trazi(red, i + 1, cilj, lanci, sati, putMin, ref koraka)) return true;
                l.RemoveAt(l.Count - 1);
                if (koraka > BudzetPretrage) return false;
            }
            if (lanci.Count < cilj)
            {
                lanci.Add(new List<Blok> { b });
                if (Trazi(red, i + 1, cilj, lanci, sati, putMin, ref koraka)) return true;
                lanci.RemoveAt(lanci.Count - 1);
            }
            return false;
        }
    }
}
