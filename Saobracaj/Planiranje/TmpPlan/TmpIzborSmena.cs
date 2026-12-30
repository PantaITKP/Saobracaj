using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Saobracaj.Planiranje.TmpPlan
{
    // Izbor celih smena (dorada v7, odeljak 5): za zadat raspored lokomotiva nabroje se dozvoljene smene svakog mašinovođe, pa se bira skup u kome je svaki
    // deo vožnje pokriven najviše jednom, a čovek ima najviše jedan takav dan. Pravila proverava TmpPosada, kao i svuda. Prevoz je ovde procena: ko u tačnom
    // računu (TmpPrevoz) ostane bez dolaska ili povratka dobija kaznu, pa se bira ponovo.
    internal sealed class TmpIzborSmena
    {
        private const int NajvisePoCoveku = 1500, ProbaPoCoveku = 5000, NajviseRezova = 40, BlizuKm = 100;
        private const double CenaSata = 1e6, CenaPoziva = 5000, CenaSmene = 1000, CenaBezPovratka = 3000, KaznaPovratka = 20000, KaznaDolaska = 300000;

        // Mesto mašinovođe: jedna lokomotiva na jednom zadatku.
        private sealed class Mesto
        {
            internal int I, Lok, Sledece = -1;
            internal ZadatakPlana Z;
            internal bool Smena;            // pre ovog zadatka posada sme da se smeni
            internal bool Mogao;            // mogao je redovni
        }

        internal sealed class CelaSmena
        {
            internal int Sifra;
            internal int[] Mesta;
            internal double Osnovna, Povratak;      // cena bez kazni; deo zbog procene povratka
            internal int Preuzimanja;
            internal int[] Pocetci, Krajevi;        // prvo i poslednje mesto svake smene u danu
        }

        // Različite težine daju različite dobre izbore; koji je zaista najbolji pokazuje tek tačan račun prevoza.
        internal sealed class Tezine { internal double Smenjivanje = 1, Povratak = 1, Put = 1; }
        internal static readonly Tezine[] Sve =
        {
            new Tezine(), new Tezine { Povratak = 5 }, new Tezine { Smenjivanje = 0.3 }, new Tezine { Smenjivanje = 0.3, Povratak = 5 }, new Tezine { Put = 5 }, new Tezine { Smenjivanje = 3, Povratak = 5 }
        };

        private readonly UlazPlana u;
        private readonly TmpMreza mreza;
        private readonly TmpLjudi ljudi;
        private readonly List<LokomotivaPlana> loks;
        private readonly Dictionary<ValueTuple<int, int, bool>, double> kazne = new Dictionary<ValueTuple<int, int, bool>, double>();
        private List<ZadatakPlana> zadaci;
        private List<Mesto> mesta;
        private HashSet<int> rucni;
        internal List<CelaSmena> Smene { get; private set; }
        internal string Greska { get; private set; }

        internal TmpIzborSmena(UlazPlana ulaz, TmpMreza m, TmpLjudi lj, List<LokomotivaPlana> lokomotive) { u = ulaz; mreza = m; ljudi = lj; loks = lokomotive; }

        private TmpPosada Posada() { return new TmpPosada(u, mreza, ljudi, loks); }
        private static LokNaZadatku Na(ZadatakPlana z, int lok) { foreach (LokNaZadatku l in z.Lokomotive) if (l.LokomotivaID == lok) return l; return null; }
        private static bool Rucno(ZadatakPlana z) { return z.RucnoOsoblje != null && z.RucnoOsoblje.Any(m => m.Uloga == Pravila.PonudaOsoblja.UlogaMasinovodja); }

        // Nabraja smene za ovaj raspored lokomotiva; vremena zadataka se ne menjaju. Ručno upisane ljude bira korisnik, pa se ne diraju.
        internal void Pripremi(List<ZadatakPlana> plan)
        {
            zadaci = plan.Where(z => !z.Stajanje).OrderBy(z => z.Polazak).ThenBy(z => z.Dolazak).Select(z => z.Plitka()).ToList();
            rucni = new HashSet<int>(zadaci.Where(Rucno).SelectMany(z => z.Lokomotive).Where(l => l.Vozac.HasValue).Select(l => l.Vozac.Value));
            mesta = new List<Mesto>();
            TmpPosada posada = Posada();
            foreach (ZadatakPlana z in zadaci.Where(z => !Rucno(z)))
                foreach (LokNaZadatku l in z.Lokomotive.Where(q => q.Uloga != UlogaLok.PreveziSe))
                    mesta.Add(new Mesto { I = mesta.Count, Lok = l.LokomotivaID, Z = z });
            Parallel.ForEach(mesta, () => Posada(), (m, s, pos) => { m.Mogao = m.Z.Voznja && !m.Z.Fiksan && pos.MogaoRedovni(m.Z, m.Lok, zadaci); return pos; }, pos => { });
            foreach (var g in zadaci.SelectMany(z => z.Lokomotive.Where(q => q.Uloga != UlogaLok.PreveziSe), (z, l) => new { Z = z, l.LokomotivaID }).GroupBy(q => q.LokomotivaID))
            {
                ZadatakPlana pre = null;
                Mesto mp = null;
                foreach (var q in g)
                {
                    Mesto m = mesta.FirstOrDefault(x => x.Z == q.Z && x.Lok == g.Key);
                    if (m != null) { m.Smena = pre == null || posada.SmeSmena(pre, q.Z); if (mp != null && mp.Z == pre) mp.Sledece = m.I; mp = m; }
                    pre = q.Z;
                }
            }
            var po = new List<CelaSmena>[ljudi.Svi.Count];
            Parallel.For(0, ljudi.Svi.Count, i => po[i] = rucni.Contains(ljudi.Svi[i].Sifra) ? new List<CelaSmena>() : Nabroj(ljudi.Svi[i]));
            Smene = po.SelectMany(q => q).ToList();
        }

        // ---- nabrajanje ---------------------------------------------------------------------------------------------------

        private List<CelaSmena> Nabroj(Covek c)
        {
            var r = new List<CelaSmena>();
            List<ZadatakPlana> z = zadaci.Select(q => q.Plitka()).ToList();
            var red = new Dictionary<ZadatakPlana, int>();
            for (int i = 0; i < z.Count; i++) red[zadaci[i]] = i;
            LokNaZadatku[] na = mesta.Select(m => Na(z[red[m.Z]], m.Lok)).ToArray();
            int[] sada = mesta.Where(m => Na(m.Z, m.Lok).Vozac == c.Sifra).Select(m => m.I).ToArray();
            foreach (int i in sada) na[i].Vozac = null;
            TmpPosada posada = Posada();
            var cene = new TmpSmene(posada, mreza, u.Parametri);
            var put = new List<int>();
            int proba = 0, granica = ProbaPoCoveku;
            Func<List<KeyValuePair<ZadatakPlana, Smena>>> proveri = () => { proba++; return posada.Smene(c.Sifra, z); };
            Action<List<KeyValuePair<ZadatakPlana, Smena>>> dodaj = l => r.Add(Napravi(c, put, l, cene));
            Action siri = null;
            siri = () =>
            {
                List<KeyValuePair<ZadatakPlana, Smena>> l = proveri();
                if (l == null) return;
                Mesto m = mesta[put[put.Count - 1]];
                bool kraj = m.Sledece < 0 || mesta[m.Sledece].Smena;
                if (kraj) dodaj(l);
                foreach (Mesto n in Dalje(m, kraj))
                {
                    if (r.Count >= NajvisePoCoveku || proba >= granica) return;
                    int? bio = na[n.I].Vozac;
                    put.Add(n.I);
                    na[n.I].Vozac = c.Sifra;
                    siri();
                    na[n.I].Vozac = bio;
                    put.RemoveAt(put.Count - 1);
                }
            };
            // Sadašnji raspored ovog čoveka uvek ulazi u izbor.
            if (sada.Length > 0)
            {
                foreach (int i in sada) { na[i].Vozac = c.Sifra; put.Add(i); }
                List<KeyValuePair<ZadatakPlana, Smena>> l = proveri();
                if (l != null) dodaj(l);
                foreach (int i in sada) na[i].Vozac = null;
                put.Clear();
            }
            List<Mesto> prva = mesta.Where(m => m.Smena && posada.MozeSeriju(c, m.Lok) && c.Smene.Any(s => s.Od.AddMinutes(-u.Parametri.SmenaNajranijeMin) <= m.Z.Polazak && s.Do > m.Z.Polazak)).ToList();
            // Svaki početak dobija svoj deo proba, da prvi zadaci ne potroše sve.
            for (int k = 0; k < prva.Count && r.Count < NajvisePoCoveku; k++)
            {
                Mesto m = prva[k];
                int? bio = na[m.I].Vozac;
                granica = Math.Min(ProbaPoCoveku, proba + Math.Max(60, (ProbaPoCoveku - proba) / (prva.Count - k)));
                put.Add(m.I);
                na[m.I].Vozac = c.Sifra;
                siri();
                na[m.I].Vozac = bio;
                put.Clear();
            }
            // Isti skup mesta samo jednom.
            return r.GroupBy(q => string.Join(",", q.Mesta)).Select(g => g.First()).ToList();
        }

        // Isti čovek nastavlja na lokomotivi ili, kad ona sme da se preda, prelazi na drugu.
        private IEnumerable<Mesto> Dalje(Mesto m, bool kraj)
        {
            if (m.Sledece >= 0) yield return mesta[m.Sledece];
            if (!kraj) yield break;
            for (int i = m.I + 1; i < mesta.Count; i++)
            {
                Mesto n = mesta[i];
                if (n.I != m.Sledece && n.Smena && n.Z.Polazak >= m.Z.Dolazak && n.Lok != m.Lok) yield return n;
            }
        }

        private CelaSmena Napravi(Covek c, List<int> put, List<KeyValuePair<ZadatakPlana, Smena>> l, TmpSmene cene)
        {
            var s = new CelaSmena { Sifra = c.Sifra, Mesta = put.ToArray() };
            var pocetci = new List<int>();
            var krajevi = new List<int>();
            double cena = cene.CenaCoveka(l);
            for (int k = 0; k < put.Count; k++)
            {
                Mesto m = mesta[put[k]], pre = k == 0 ? null : mesta[put[k - 1]];
                bool nova = k == 0 || l[k].Value.R != l[k - 1].Value.R;
                if (nova) { pocetci.Add(m.I); if (k > 0) krajevi.Add(pre.I); }
                if (pre != null && pre.Sledece == m.I) continue;
                s.Preuzimanja++;
                if (m.Mogao && !ljudi.UTurnusu(c, m.Z.Polazak)) cena += CenaPoziva;
            }
            krajevi.Add(put[put.Count - 1]);
            s.Osnovna = cena;
            s.Pocetci = pocetci.ToArray();
            s.Krajevi = krajevi.ToArray();
            int oj = l[0].Value.R.OJ.Value;
            s.Povratak = mreza.Putevi == null ? 0 : s.Krajevi.Count(k => !ImaPovratak(mesta[k], oj)) * CenaBezPovratka;
            return s;
        }

        // Procena: kolega može da dođe po njega, ili naš voz ubrzo ide ka njegovoj OJ.
        private bool ImaPovratak(Mesto m, int oj)
        {
            int st = m.Z.DoID;
            if (st == oj || (mreza.KmOsoblja(st, oj) ?? 999) <= BlizuKm) return true;
            return zadaci.Any(z => z.Voznja && z.OdID == st && z.Polazak >= m.Z.Dolazak && z.Polazak <= m.Z.Dolazak.AddMinutes(u.Parametri.PresedanjeCekaMin) && (mreza.KmOsoblja(z.DoID, oj) ?? 999) <= BlizuKm);
        }

        // ---- izbor --------------------------------------------------------------------------------------------------------

        // Zadaci sa novim mašinovođama; null = nema rešenja (razlog je u Greska).
        internal List<ZadatakPlana> Izaberi(Tezine t)
        {
            // Rešenja koja su već probana tačnim računom se preskaču, pa sledeći krug daje sledeće najbolje.
            var rezovi = new List<int[]>(probana);
            for (int krug = 0; krug <= NajviseRezova; krug++)
            {
                double[] x;
                string greska = TmpHighs.Resi(Model(t, rezovi), out x);
                if (greska != null) { Greska = greska; return null; }
                List<int> izabrane = Enumerable.Range(0, Smene.Count).Where(i => x[i] > 0.5).ToList();
                List<ZadatakPlana> z = Primeni(izabrane);
                int[] sukob = Sukob(z, izabrane);
                if (sukob == null) return z;
                rezovi.Add(sukob);
            }
            Greska = "izabrane smene se ne slažu";
            return null;
        }

        private double Cena(CelaSmena s, Tezine t)
        {
            double k = 0, v;
            foreach (int m in s.Krajevi) if (kazne.TryGetValue(ValueTuple.Create(s.Sifra, m, true), out v)) k += v;
            foreach (int m in s.Pocetci) if (kazne.TryGetValue(ValueTuple.Create(s.Sifra, m, false), out v)) k += v;
            return s.Osnovna * t.Put + s.Preuzimanja * CenaSmene * t.Smenjivanje + s.Povratak * t.Povratak + k;
        }

        private ModelIzbora Model(Tezine t, List<int[]> rezovi)
        {
            var m = new ModelIzbora();
            var poMestu = mesta.Select(q => new List<KeyValuePair<int, double>>()).ToArray();
            var poCoveku = new SortedDictionary<int, List<KeyValuePair<int, double>>>();
            for (int i = 0; i < Smene.Count; i++)
            {
                var x = new KeyValuePair<int, double>(m.Promenljiva(Cena(Smene[i], t), true), 1);
                foreach (int k in Smene[i].Mesta) poMestu[k].Add(x);
                List<KeyValuePair<int, double>> l;
                if (!poCoveku.TryGetValue(Smene[i].Sifra, out l)) poCoveku[Smene[i].Sifra] = l = new List<KeyValuePair<int, double>>();
                l.Add(x);
            }
            foreach (Mesto q in mesta)
            {
                // Nepokriveno mesto; bez mašinovođe nema ni voza, pa je to skuplje od svega.
                poMestu[q.I].Add(new KeyValuePair<int, double>(m.Promenljiva(((q.Z.Dolazak - q.Z.Polazak).TotalHours + 0.01) * CenaSata * (q.Z.Voznja ? 1 : 0.5), false), 1));
                m.Red(1, 1, poMestu[q.I]);
            }
            foreach (List<KeyValuePair<int, double>> l in poCoveku.Values) m.Red(0, 1, l);
            foreach (int[] r in rezovi) m.Red(0, r.Length - 1, r.Select(i => new KeyValuePair<int, double>(i, 1)));
            return m;
        }

        private List<ZadatakPlana> Primeni(List<int> izabrane)
        {
            List<ZadatakPlana> z = zadaci.Select(q => q.Plitka()).ToList();
            var red = new Dictionary<ZadatakPlana, int>();
            for (int i = 0; i < z.Count; i++) red[zadaci[i]] = i;
            foreach (Mesto m in mesta) Na(z[red[m.Z]], m.Lok).Vozac = null;
            foreach (int i in izabrane) foreach (int k in Smene[i].Mesta) Na(z[red[mesta[k].Z]], mesta[k].Lok).Vozac = Smene[i].Sifra;
            return z;
        }

        // Smene koje zajedno krše pravila (primopredaja, prelazak na drugu lokomotivu); null = sve je u redu.
        private int[] Sukob(List<ZadatakPlana> z, List<int> izabrane)
        {
            TmpPosada posada = Posada();
            var smene = new Dictionary<int, List<KeyValuePair<ZadatakPlana, Smena>>>();
            foreach (int i in izabrane)
            {
                List<KeyValuePair<ZadatakPlana, Smena>> l = posada.Smene(Smene[i].Sifra, z);
                if (l == null) { var lok = new HashSet<int>(Smene[i].Mesta.Select(k => mesta[k].Lok)); return izabrane.Where(j => Smene[j].Mesta.Any(k => lok.Contains(mesta[k].Lok))).ToArray(); }
                smene[Smene[i].Sifra] = l;
            }
            foreach (LokomotivaPlana l in loks)
                if (!posada.Primopredaje(l.ID, z, smene)) { int[] r = izabrane.Where(j => Smene[j].Mesta.Any(k => mesta[k].Lok == l.ID)).ToArray(); return r.Length > 0 ? r : null; }
            return null;
        }

        private readonly List<int[]> probana = new List<int[]>();

        // Raspored je proban tačnim računom: naredni izbor traži drugi.
        internal void Probano(List<ZadatakPlana> z)
        {
            var po = new Dictionary<int, List<int>>();
            var red = new Dictionary<ZadatakPlana, int>();
            for (int i = 0; i < zadaci.Count; i++) red[zadaci[i]] = i;
            foreach (Mesto m in mesta)
            {
                int? c = Na(z[red[m.Z]], m.Lok).Vozac;
                if (!c.HasValue) continue;
                List<int> l;
                if (!po.TryGetValue(c.Value, out l)) po[c.Value] = l = new List<int>();
                l.Add(m.I);
            }
            int[] r = Enumerable.Range(0, Smene.Count).Where(i => { List<int> l; return po.TryGetValue(Smene[i].Sifra, out l) && l.SequenceEqual(Smene[i].Mesta); }).ToArray();
            if (r.Length > 0) probana.Add(r);
        }

        // ---- povratna veza iz tačnog računa prevoza ------------------------------------------------------------------------

        // Vraća da li je nešto novo naučeno.
        internal bool Nauci(PlanTmp plan)
        {
            bool novo = false;
            foreach (PutovanjeOsobe q in plan.Putovanja.Where(p => p.Nacin == NacinPuta.Nema && p.Uloga == Pravila.PonudaOsoblja.UlogaMasinovodja && p.Svrha != SvrhaPuta.Vozi))
            {
                bool povratak = q.Svrha == SvrhaPuta.Povratak;
                Mesto m = povratak ? mesta.Where(x => Vozi(plan, x, q.DeSifra) && x.Z.DoID == q.OdID && x.Z.Dolazak <= q.Polazak.AddMinutes(1)).OrderBy(x => x.Z.Dolazak).LastOrDefault()
                    : mesta.Where(x => Vozi(plan, x, q.DeSifra) && x.Z.OdID == q.DoID).OrderBy(x => Math.Abs((x.Z.Polazak - q.Dolazak).TotalMinutes)).FirstOrDefault();
                if (m == null) continue;
                var kljuc = ValueTuple.Create(q.DeSifra, m.I, povratak);
                novo |= !kazne.ContainsKey(kljuc);
                kazne[kljuc] = povratak ? KaznaPovratka : KaznaDolaska;
            }
            return novo;
        }

        private static bool Vozi(PlanTmp plan, Mesto m, int sifra)
        {
            foreach (ZadatakPlana z in plan.Zadaci) if (z.Polazak == m.Z.Polazak && z.OdID == m.Z.OdID && z.DoID == m.Z.DoID) { LokNaZadatku l = Na(z, m.Lok); if (l != null && l.Vozac == sifra) return true; }
            return false;
        }

        // Ista lokomotiva, vreme i relacija: mašinovođe iz izbora na zadatke plana.
        internal static void Upisi(PlanTmp plan, List<ZadatakPlana> izbor)
        {
            foreach (ZadatakPlana z in izbor)
                foreach (ZadatakPlana p in plan.Zadaci.Where(q => !q.Stajanje && q.Polazak == z.Polazak && q.Dolazak == z.Dolazak && q.OdID == z.OdID && q.DoID == z.DoID))
                    foreach (LokNaZadatku l in z.Lokomotive) { LokNaZadatku n = Na(p, l.LokomotivaID); if (n != null) n.Vozac = l.Vozac; }
        }

        internal static string Potpis(List<ZadatakPlana> z) { return string.Join(",", z.SelectMany(q => q.Lokomotive).Select(l => l.Vozac)); }
    }
}
