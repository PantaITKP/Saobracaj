using System;
using System.Collections.Generic;
using System.Linq;

namespace Saobracaj.Planiranje.TmpPlan
{
    // Izbor celih smena mašinovođa za gotov raspored lokomotiva: tabu pretraga. Čovek preuzima deo rada drugog (uzastopne zadatke jedne
    // lokomotive), a ko pri tome ostane bez mesta može da potisne trećeg (A preuzme od B, B od C). Vremena vozova se ne menjaju.
    // Ciljevi redom: pokrivena vožnja, bez dežurnih i na poziv gde redovni može, što manje smenjivanja, rang iz dorade v4, što manje putovanja.
    internal sealed class TmpSmene
    {
        private const int Koraka = 40, BezNapretka = 12, Zabrana = 7;
        private const double CenaSata = 1e6, CenaPoziva = 5000, CenaSmene = 1000, CenaRanga = 10;

        private readonly TmpPosada posada;
        private readonly TmpMreza mreza;
        private readonly TmpParametri p;

        private sealed class Deo
        {
            internal List<ZadatakPlana> Z;
            internal int Lok;
            internal int? Ko;
        }

        private sealed class Stanje
        {
            internal List<ZadatakPlana> Zadaci;
            internal Dictionary<int, List<KeyValuePair<ZadatakPlana, Smena>>> Smene = new Dictionary<int, List<KeyValuePair<ZadatakPlana, Smena>>>();
            internal Dictionary<int, double> Cena = new Dictionary<int, double>();
        }

        internal TmpSmene(TmpPosada pos, TmpMreza m, TmpParametri par) { posada = pos; mreza = m; p = par; }

        // Koliko puta lokomotivu preuzima drugi mašinovođa.
        internal static int Smenjivanja(List<ZadatakPlana> zadaci)
        {
            var ko = new Dictionary<int, int>();
            int n = 0;
            foreach (ZadatakPlana z in zadaci.OrderBy(q => q.Polazak).ThenBy(q => q.Dolazak))
                foreach (LokNaZadatku l in z.Lokomotive)
                {
                    int pre;
                    if (!l.Vozac.HasValue) continue;
                    if (ko.TryGetValue(l.LokomotivaID, out pre) && pre != l.Vozac.Value) n++;
                    ko[l.LokomotivaID] = l.Vozac.Value;
                }
            return n;
        }

        // Koliko puta dežurni ili čovek na poziv preuzima lokomotivu koju je mogao redovni.
        internal int NaPoziv(List<ZadatakPlana> zadaci)
        {
            int n = 0;
            Dictionary<LokNaZadatku, int> ko = null;
            foreach (ZadatakPlana z in zadaci)
                foreach (LokNaZadatku l in z.Lokomotive)
                {
                    Covek c;
                    if (!l.Vozac.HasValue || z.Fiksan || !posada.Ljudi.PoSifri.TryGetValue(l.Vozac.Value, out c) || posada.Ljudi.UTurnusu(c, z.Polazak)) continue;
                    // Isti čovek nastavlja na istoj lokomotivi: to nije novo preuzimanje.
                    if (ko == null) ko = Prethodni(zadaci);
                    int pre;
                    if (ko.TryGetValue(l, out pre) && pre == c.Sifra) continue;
                    if (posada.MogaoRedovni(z, l.LokomotivaID, zadaci)) n++;
                }
            return n;
        }

        // Ko je vozio lokomotivu na zadatku pre ovog.
        private static Dictionary<LokNaZadatku, int> Prethodni(List<ZadatakPlana> zadaci)
        {
            var r = new Dictionary<LokNaZadatku, int>();
            var zadnji = new Dictionary<int, int>();
            foreach (ZadatakPlana z in zadaci.OrderBy(q => q.Polazak).ThenBy(q => q.Dolazak))
                foreach (LokNaZadatku l in z.Lokomotive)
                {
                    int pre;
                    if (!l.Vozac.HasValue) continue;
                    if (zadnji.TryGetValue(l.LokomotivaID, out pre)) r[l] = pre;
                    zadnji[l.LokomotivaID] = l.Vozac.Value;
                }
            return r;
        }

        private static LokNaZadatku Na(ZadatakPlana z, int lok) { foreach (LokNaZadatku l in z.Lokomotive) if (l.LokomotivaID == lok) return l; return null; }

        private static bool Rucno(ZadatakPlana z) { return z.RucnoOsoblje != null && z.RucnoOsoblje.Any(m => m.Uloga == Pravila.PonudaOsoblja.UlogaMasinovodja); }

        // Cena smena jednog čoveka: rang i put na početku smene i pri prelasku na drugu lokomotivu.
        internal double CenaCoveka(List<KeyValuePair<ZadatakPlana, Smena>> l)
        {
            double c = 0;
            KeyValuePair<ZadatakPlana, Smena>? pre = null;
            foreach (KeyValuePair<ZadatakPlana, Smena> x in l)
            {
                bool nova = pre == null || pre.Value.Value.R != x.Value.R;
                if (nova && pre != null) c += Povratak(pre.Value);
                if (nova || pre.Value.Value.Lok != x.Value.Lok)
                {
                    int korak, od = nova ? x.Value.R.OJ.Value : pre.Value.Key.DoID;
                    int? krug;
                    decimal km = mreza.KmOsoblja(od, x.Key.OdID) ?? 999;
                    int rang = posada.Ljudi.Rang(x.Value.R, km, posada.Ljudi.NajblizaOJ(x.Key.OdID, x.Key.Polazak), out korak, out krug);
                    c += CenaRanga * (rang < 0 ? 50 : rang + (nova ? 0 : 5)) + (double)km / 100;
                }
                pre = x;
            }
            return pre == null ? c : c + Povratak(pre.Value);
        }

        // Povratak u OJ (dorada v4): kao dolazak, a tačan prevoz se računa za ceo raspored.
        private double Povratak(KeyValuePair<ZadatakPlana, Smena> x) { return mreza.Putevi == null ? 0 : (double)(mreza.KmOsoblja(x.Key.DoID, x.Value.R.OJ.Value) ?? 999) / 20; }

        private double Ukupno(Stanje s)
        {
            double bez = 0;
            foreach (ZadatakPlana z in s.Zadaci) if (z.Voznja) foreach (LokNaZadatku l in z.Lokomotive) if (l.Uloga != UlogaLok.PreveziSe && !l.Vozac.HasValue) bez += (z.Dolazak - z.Polazak).TotalHours + 0.01;
            return bez * CenaSata + NaPoziv(s.Zadaci) * CenaPoziva + Smenjivanja(s.Zadaci) * CenaSmene + s.Cena.Values.Sum();
        }

        // Rad jednog čoveka na jednoj lokomotivi bez prekida, i njegovi počeci i krajevi: to može da preuzme drugi.
        private static List<Deo> Delovi(List<ZadatakPlana> zadaci)
        {
            var r = new List<Deo>();
            foreach (var g in zadaci.Where(z => !z.Stajanje).SelectMany(z => z.Lokomotive.Where(l => l.Uloga != UlogaLok.PreveziSe), (z, l) => new { Z = z, L = l }).GroupBy(q => q.L.LokomotivaID).OrderBy(g => g.Key))
            {
                var niz = new List<ZadatakPlana>();
                int? ko = null;
                Action zatvori = () =>
                {
                    int n = niz.Count;
                    for (int k = 0; k < n; k++) r.Add(new Deo { Z = niz.GetRange(k, n - k), Lok = g.Key, Ko = ko });
                    for (int k = 1; k < n; k++) r.Add(new Deo { Z = niz.GetRange(0, k), Lok = g.Key, Ko = ko });
                    niz.Clear();
                };
                foreach (var q in g.OrderBy(q => q.Z.Polazak).ThenBy(q => q.Z.Dolazak))
                {
                    if (Rucno(q.Z)) { zatvori(); continue; }
                    if (niz.Count > 0 && ko != q.L.Vozac) zatvori();
                    ko = q.L.Vozac;
                    niz.Add(q.Z);
                }
                zatvori();
            }
            return r;
        }

        private static void Postavi(Deo d, int? ko) { foreach (ZadatakPlana z in d.Z) Na(z, d.Lok).Vozac = ko; }

        // Posle promene: samo pogođeni ljudi i lokomotive. Null = krši pravila.
        private Stanje Oceni(Stanje s, IEnumerable<int> ljudi, IEnumerable<int> loks)
        {
            var n = new Stanje { Zadaci = s.Zadaci, Smene = new Dictionary<int, List<KeyValuePair<ZadatakPlana, Smena>>>(s.Smene), Cena = new Dictionary<int, double>(s.Cena) };
            foreach (int c in ljudi.Distinct())
            {
                List<KeyValuePair<ZadatakPlana, Smena>> l = posada.Smene(c, s.Zadaci);
                if (l == null) return null;
                if (l.Count == 0) { n.Smene.Remove(c); n.Cena.Remove(c); continue; }
                n.Smene[c] = l;
                n.Cena[c] = CenaCoveka(l);
            }
            // Ko pređe na drugu lokomotivu oslobađa prethodnu, pa se gledaju sve na kojima ti ljudi rade.
            var sve = new HashSet<int>(loks);
            foreach (int c in ljudi) { List<KeyValuePair<ZadatakPlana, Smena>> l; if (n.Smene.TryGetValue(c, out l)) foreach (KeyValuePair<ZadatakPlana, Smena> x in l) sve.Add(x.Value.Lok); }
            return sve.All(l => posada.Primopredaje(l, s.Zadaci, n.Smene)) ? n : null;
        }

        private static HashSet<int> Rucni(List<ZadatakPlana> zadaci) { return new HashSet<int>(zadaci.Where(Rucno).SelectMany(z => z.Lokomotive).Where(l => l.Vozac.HasValue).Select(l => l.Vozac.Value)); }

        private Stanje Pocetno(List<ZadatakPlana> zadaci, HashSet<int> rucni, IEnumerable<int> loks)
        {
            return Oceni(new Stanje { Zadaci = zadaci }, zadaci.SelectMany(z => z.Lokomotive).Where(l => l.Vozac.HasValue && !rucni.Contains(l.Vozac.Value)).Select(l => l.Vozac.Value).Distinct().ToList(), loks);
        }

        // Cena rasporeda smena kakav je na zadacima; null = krši pravila.
        internal double? Cena(List<ZadatakPlana> zadaci)
        {
            Stanje s = Pocetno(zadaci, Rucni(zadaci), zadaci.SelectMany(z => z.Lokomotive).Select(l => l.LokomotivaID).ToList());
            return s == null ? (double?)null : Ukupno(s);
        }

        // Menja Vozac na zadacima; vraća da li je nađeno nešto bolje.
        internal bool Poboljsaj(List<ZadatakPlana> zadaci)
        {
            HashSet<int> rucni = Rucni(zadaci);
            Stanje s = Pocetno(zadaci, rucni, new int[0]);
            if (s == null) return false;
            double cena = Ukupno(s), pocetna = cena, najCena = cena;
            var naj = zadaci.SelectMany(z => z.Lokomotive).Select(l => l.Vozac).ToList();
            var zabrane = new Dictionary<ValueTuple<ZadatakPlana, int, int>, int>();
            for (int korak = 0, bez = 0; korak < Koraka && bez < BezNapretka; korak++)
            {
                List<Potez> potezi = Potezi(s, rucni, korak, najCena, zabrane);
                Potez q = potezi.OrderBy(x => x.Cena).FirstOrDefault();
                if (q == null) break;
                foreach (KeyValuePair<Deo, int> x in q.Promene) { if (x.Key.Ko.HasValue) zabrane[ValueTuple.Create(x.Key.Z[0], x.Key.Lok, x.Key.Ko.Value)] = korak + Zabrana; Postavi(x.Key, x.Value); }
                s = q.S;
                cena = q.Cena;
                if (cena < najCena - 1e-6) { najCena = cena; bez = 0; naj = zadaci.SelectMany(z => z.Lokomotive).Select(l => l.Vozac).ToList(); }
                else bez++;
            }
            int i = 0;
            foreach (LokNaZadatku l in zadaci.SelectMany(z => z.Lokomotive)) l.Vozac = naj[i++];
            return najCena < pocetna - 1e-6;
        }

        private sealed class Potez
        {
            internal List<KeyValuePair<Deo, int>> Promene;
            internal Stanje S;
            internal double Cena;
        }

        private List<Potez> Potezi(Stanje s, HashSet<int> rucni, int korak, double najCena, Dictionary<ValueTuple<ZadatakPlana, int, int>, int> zabrane)
        {
            var r = new List<Potez>();
            List<Deo> delovi = Delovi(s.Zadaci);
            foreach (Deo d in delovi.Where(q => !q.Ko.HasValue || !rucni.Contains(q.Ko.Value)))
                foreach (Covek c in posada.Ljudi.Svi)
                {
                    if (d.Ko == c.Sifra || rucni.Contains(c.Sifra) || !Moze(c, d)) continue;
                    int do1;
                    bool zabranjen = zabrane.TryGetValue(ValueTuple.Create(d.Z[0], d.Lok, c.Sifra), out do1) && do1 > korak;
                    Postavi(d, c.Sifra);
                    Stanje n = Oceni(s, Ljudi(d.Ko, c.Sifra), new[] { d.Lok });
                    if (n != null) Dodaj(r, n, zabranjen, najCena, new KeyValuePair<Deo, int>(d, c.Sifra));
                    else
                    {
                        // Čovek je tada zauzet: njegov rad u to vreme preuzima treći (ili prethodni vlasnik).
                        DateTime od = d.Z[0].Polazak, doV = d.Z[d.Z.Count - 1].Dolazak;
                        foreach (Deo e in delovi.Where(q => q.Ko == c.Sifra && q.Lok != d.Lok && q.Z[0].Polazak < doV && q.Z[q.Z.Count - 1].Dolazak > od))
                            foreach (Covek t in posada.Ljudi.Svi)
                            {
                                if (t == c || rucni.Contains(t.Sifra) || !Moze(t, e)) continue;
                                Postavi(e, t.Sifra);
                                n = Oceni(s, Ljudi(d.Ko, c.Sifra).Concat(new[] { t.Sifra }), new[] { d.Lok, e.Lok });
                                if (n != null) Dodaj(r, n, zabranjen, najCena, new KeyValuePair<Deo, int>(d, c.Sifra), new KeyValuePair<Deo, int>(e, t.Sifra));
                                Postavi(e, c.Sifra);
                            }
                    }
                    Postavi(d, d.Ko);
                }
            return r;
        }

        private static IEnumerable<int> Ljudi(int? pre, int novi) { return pre.HasValue ? new[] { pre.Value, novi } : new[] { novi }; }

        private void Dodaj(List<Potez> r, Stanje n, bool zabranjen, double najCena, params KeyValuePair<Deo, int>[] promene)
        {
            double cena = Ukupno(n);
            if (!zabranjen || cena < najCena - 1e-6) r.Add(new Potez { Promene = promene.ToList(), S = n, Cena = cena });
        }

        // Brza provera pre pune: serija, vreme smene i prva deonica puta.
        private bool Moze(Covek c, Deo d)
        {
            DateTime od = d.Z[0].Polazak, doV = d.Z[d.Z.Count - 1].Dolazak;
            if (!c.Smene.Any(r => r.Od.AddMinutes(r.Redovni ? -p.SmenaNajranijeMin : 0) <= od && (r.Redovni ? r.Do.AddMinutes(p.ProduzenjeSmeneMin) > doV : r.Do > od))) return false;
            return posada.MozeSeriju(c, d.Lok) && d.Z.All(z => z.Deonice.Count == 0 || posada.Ljudi.ZnaDeonicu(c, z.Deonice[0], posada.Ljudi.Mesto(z.Deonice[0])) || z != d.Z[0]);
        }
    }
}
