using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.TmpPlan
{
    // Raspored lokomotiva (odeljak 5 zahteva). Plan pravi „dekoder“: simulacija po vremenu u kojoj lokomotiva koja se oslobodi
    // prvo uzima izvodljiv posao iz stanice u kojoj je, a tek kad ga nema ide reži do najbliže stanice sa poslom. Pretraga (ALNS sa
    // simuliranim kaljenjem) menja samo ulaz dekodera – redosled poslova, rezervacije, način vuče i predaju – pa pravilo ne može da se prekrši.
    internal sealed class TmpAlgoritam
    {
        private const int Slobodna = -1, Blokirana = -2;
        private const int Seme = 20261225, NajviseIteracija = 500, BezNapretka = 300, NajviseDelova = 6;

        // Kola koja se voze zajedno: ceo voz ili jedan njegov deo.
        private sealed class Teret
        {
            internal PrevozPosla P;
            internal int Deo = 1, Delova = 1;
            internal decimal Bruto;
            internal decimal? Duzina;
            internal int? BrojKola;
        }

        private sealed class Opcija
        {
            internal PutVoza Put;
            internal KlasaVoza Kl;
            internal decimal? Dozvoljena;
            internal bool Moze, BezTablice, ImaMasinovodju;
        }

        private sealed class Genom
        {
            internal double[] Prioritet;
            internal int[] Rezervacija;     // -1 = nema
            internal int[] Nacin;           // 1 jedna lokomotiva, 2 dve, 3 deljenje
            internal bool[] Predaja;        // menja se lokomotiva na kraju kontaktne mreže
            internal bool[] BezTablice;     // sme i serija bez tablice
            internal double[] RedLok;

            internal Genom Kopija()
            {
                return new Genom
                {
                    Prioritet = (double[])Prioritet.Clone(), Rezervacija = (int[])Rezervacija.Clone(), Nacin = (int[])Nacin.Clone(),
                    Predaja = (bool[])Predaja.Clone(), BezTablice = (bool[])BezTablice.Clone(), RedLok = (double[])RedLok.Clone()
                };
            }
        }

        private sealed class StanjeLok
        {
            internal int I, SerijaI;
            internal KlasaVoza Kl;
            internal LokomotivaPlana L;
            internal int St;
            internal DateTime T;
            internal bool Aktivna, CekaFiksni, SamoFiksni;
            internal List<ZadatakPlana> Fiksni = new List<ZadatakPlana>();
            internal ZadatakPlana Sledeci { get { return Fiksni.Count > 0 ? Fiksni[0] : null; } }
        }

        private sealed class StanjeT
        {
            internal Teret T;
            internal int P;
            internal List<int> Mesta;       // stanice u kojima teret menja lokomotivu, od početne do krajnje
            internal int Seg;
            internal Opcija[] Jedna, Dve;   // opcije za jednu i za dve lokomotive, po rednom broju serije, za tekući deo puta
            internal DateTime? Spreman;
            internal bool Gotov;
            internal int St { get { return Mesta[Seg]; } }
            internal int Cilj { get { return Mesta[Seg + 1]; } }
            internal bool Poslednji { get { return Seg == Mesta.Count - 2; } }
        }

        private sealed class Resenje
        {
            internal Genom G;
            internal List<ZadatakPlana> Zadaci = new List<ZadatakPlana>();
            internal bool[] Isplaniran;
            internal double Ocena;
            internal decimal ReziKm, VozKm;
            internal double KasnjenjeH;
        }

        private readonly UlazPlana u;
        private readonly TmpParametri p;
        private readonly TmpMreza mreza;
        private readonly TmpVucnaMoc moc;
        private readonly Func<SerijaLok, PutVoza, bool> imaMasinovodju;
        private readonly DateTime kraj;
        private readonly decimal maxRezi;
        private readonly List<PrevozPosla> prevozi;
        private readonly List<LokomotivaPlana> lokomotive;
        private readonly List<SerijaLok> serije;
        private readonly HashSet<string> kaznaPara = new HashSet<string>();
        private readonly Dictionary<string, List<Teret>> tereti = new Dictionary<string, List<Teret>>();
        private readonly Dictionary<ValueTuple<Teret, int, int, int, int>, Opcija> opcije = new Dictionary<ValueTuple<Teret, int, int, int, int>, Opcija>();
        private readonly Dictionary<ValueTuple<List<DeonicaRute>, int, int, decimal>, MasaNaRuti> mase = new Dictionary<ValueTuple<List<DeonicaRute>, int, int, decimal>, MasaNaRuti>();
        private readonly Dictionary<int, int?> prelomi = new Dictionary<int, int?>();
        private readonly int[] grupa1, serijaI;
        private readonly int brojSerija;
        private readonly KlasaVoza[] klase;
        private readonly List<ZadatakPlana> fiksni;
        private readonly int lanac;
        // Krajevi smena redovnih mašinovođa u periodu: vožnja koja ih prelazi traži smenu posade na putu.
        private readonly List<DateTime> krajeviSmena = new List<DateTime>();
        private Random slucaj;
        internal int Iteracija { get; private set; }

        internal TmpAlgoritam(UlazPlana ulaz, TmpMreza m, TmpVucnaMoc v, Func<SerijaLok, PutVoza, bool> znaMasinovodja, int lanac = 0)
        {
            this.lanac = lanac;
            u = ulaz;
            p = ulaz.Parametri;
            maxRezi = p.MaxReziKm;
            mreza = m;
            moc = v;
            imaMasinovodju = znaMasinovodja ?? ((s, x) => true);
            kraj = ulaz.Kraj;
            if (ulaz.Osoblje != null)
            {
                var g = ulaz.Osoblje.Radnici.Where(r => r.Redovni && r.Osoba.Masinovodja && r.Do > ulaz.Sada && r.Do < kraj.AddDays(1)).GroupBy(r => r.Do).ToList();
                krajeviSmena = g.Where(q => q.Count() * 5 >= g.Max(w => w.Count())).Select(q => q.Key).OrderBy(q => q).ToList();
            }
            fiksni = ulaz.Fiksni.OrderBy(z => z.Polazak).ThenBy(z => z.RB).ToList();
            var uFiksnim = new HashSet<int>(fiksni.SelectMany(z => z.Lokomotive).Select(l => l.LokomotivaID));
            lokomotive = ulaz.Lokomotive.Where(l => l.StanicaID.HasValue && l.Serija != null && (l.UPlanu || uFiksnim.Contains(l.ID))).OrderBy(l => l.Broj, StringComparer.Ordinal).ThenBy(l => l.ID).ToList();
            serije = lokomotive.Where(l => l.UPlanu).Select(l => l.Serija).GroupBy(s => s.ID).Select(g => g.First()).OrderBy(s => s.ID).ToList();
            List<int> sveSerije = lokomotive.Select(l => l.Serija.ID).Distinct().ToList();
            brojSerija = sveSerije.Count;
            serijaI = lokomotive.Select(l => sveSerije.IndexOf(l.Serija.ID)).ToArray();
            klase = lokomotive.Select(l => KlasaVoza.Za(l.Serija)).ToArray();
            prevozi = TmpSpisak.Poredak(ulaz.Prevozi.Where(x => x.Nedostaje.Count == 0 && !ulaz.Izuzet(x)));
            grupa1 = prevozi.Select(x =>
            {
                if (x.Grupa != 2 || !x.CekaGrupu1) return Slobodna;
                PrevozPosla g1 = ulaz.Prevozi.FirstOrDefault(y => y.JobID == x.JobID && y.Grupa == 1);
                // Korisnik je izostavio samo dolazak: kola su već u stanici, pa odlazak ne čeka.
                if (g1 == null || ulaz.Izuzet(g1)) return Slobodna;
                int i = prevozi.IndexOf(g1);
                return i >= 0 ? i : Blokirana;
            }).ToArray();
        }

        // ---- izvodljivost -------------------------------------------------------------------------------------------------

        // Dozvoljena masa i brzina po deonicama za jednu ili dve lokomotive.
        private MasaNaRuti Masa(List<DeonicaRute> ruta, SerijaLok a, SerijaLok b, decimal masa)
        {
            MasaNaRuti m;
            var kljuc = ValueTuple.Create(ruta, a.ID, b == null ? 0 : b.ID, masa);
            if (!mase.TryGetValue(kljuc, out m)) mase[kljuc] = m = moc.Dozvoljena(b == null ? new[] { a } : new[] { a, b }, ruta, masa);
            return m;
        }

        private decimal? Dozvoljeno(PutVoza put, SerijaLok a, SerijaLok b, decimal masa) { return Masa(put.Deonice, a, b, masa).DozvoljenaT; }

        // Isti put sa trajanjem za tu masu i te lokomotive; null kad je voz pretežak.
        private PutVoza SaMasom(PutVoza put, SerijaLok a, SerijaLok b, decimal masa)
        {
            MasaNaRuti m = Masa(put.Deonice, a, b, masa);
            return m.Moze(masa) ? mreza.ZaMasu(put, m.Minuta) : null;
        }

        private Opcija OpcijaZa(Teret t, int od, int doS, SerijaLok a, SerijaLok b)
        {
            var kljuc = ValueTuple.Create(t, od, doS, a.ID, b == null ? 0 : b.ID);
            Opcija o;
            if (opcije.TryGetValue(kljuc, out o)) return o;
            KlasaVoza kl = b == null ? KlasaVoza.Za(a) : KlasaVoza.Za(a, b);
            decimal? duzina = t.Duzina.HasValue ? t.Duzina + (a.DuzinaM ?? 0) + (b == null ? 0 : b.DuzinaM ?? 0) : null;
            o = new Opcija { Kl = kl };
            foreach (PutVoza put in mreza.Voz(od, doS, kl, t.Bruto, duzina))
            {
                MasaNaRuti m = Masa(put.Deonice, a, b, t.Bruto);
                bool moze = m.Moze(t.Bruto);
                if (o.Put != null && !moze) continue;
                o.Put = moze ? mreza.ZaMasu(put, m.Minuta) : put;
                o.Dozvoljena = m.DozvoljenaT;
                o.BezTablice = m.BezTablice;
                o.Moze = moze;
                if (moze) break;
            }
            o.ImaMasinovodju = o.Put != null && imaMasinovodju(a, o.Put) && (b == null || imaMasinovodju(b, o.Put));
            opcije[kljuc] = o;
            return o;
        }

        private Opcija Sama(StanjeT t, StanjeLok l)
        {
            if (t.Jedna == null) t.Jedna = new Opcija[brojSerija];
            return t.Jedna[l.SerijaI] ?? (t.Jedna[l.SerijaI] = OpcijaZa(t.T, t.St, t.Cilj, l.L.Serija, null));
        }

        private Opcija Par(StanjeT t, StanjeLok a, StanjeLok b)
        {
            if (t.Dve == null) t.Dve = new Opcija[brojSerija * brojSerija];
            int i = a.SerijaI * brojSerija + b.SerijaI;
            return t.Dve[i] ?? (t.Dve[i] = OpcijaZa(t.T, t.St, t.Cilj, a.L.Serija, b.L.Serija));
        }

        private bool ParMoze(StanjeT t, StanjeLok a, StanjeLok b)
        {
            Opcija o = Par(t, a, b);
            return o.Put != null && o.Moze && !o.BezTablice;
        }

        private Teret Ceo(PrevozPosla x)
        {
            return tereti.ContainsKey(x.Kljuc + "/0") ? tereti[x.Kljuc + "/0"][0]
                : (tereti[x.Kljuc + "/0"] = new List<Teret> { new Teret { P = x, Bruto = x.BrutoT.Value, Duzina = x.DuzinaM, BrojKola = x.BrojKola } })[0];
        }

        // Deljenje voza po stvarnim kolima iz teretnice, redom u vozu; bez teretnice srazmerno broju kola. Null kad ne može.
        internal static List<Tuple<int, decimal, decimal?>> Podeli(PrevozPosla x, decimal najveca)
        {
            var delovi = new List<Tuple<int, decimal, decimal?>>();
            if (najveca <= 0 || !x.BrutoT.HasValue) return null;
            if (x.Kola.Count > 1 && x.Kola.All(k => k.Bruto > 0))
            {
                int n = 0;
                decimal masa = 0, duzina = 0;
                bool imaDuzinu = x.Kola.All(k => k.Duzina.HasValue);
                foreach (KolaTeretnice k in x.Kola.OrderBy(q => q.RB))
                {
                    if (k.Bruto > najveca) return null;
                    if (n > 0 && masa + k.Bruto > najveca) { delovi.Add(Tuple.Create(n, masa, imaDuzinu ? duzina : (decimal?)null)); n = 0; masa = duzina = 0; }
                    n++;
                    masa += k.Bruto;
                    duzina += k.Duzina ?? 0;
                }
                delovi.Add(Tuple.Create(n, masa, imaDuzinu ? duzina : (decimal?)null));
                return delovi;
            }
            int kola = x.BrojKola ?? 0;
            if (kola < 2) return null;
            decimal poKolima = x.BrutoT.Value / kola;
            int uDelu = (int)Math.Floor(najveca / poKolima);
            if (uDelu < 1) return null;
            for (int ostalo = kola; ostalo > 0; ostalo -= uDelu)
            {
                int n = Math.Min(uDelu, ostalo);
                delovi.Add(Tuple.Create(n, poKolima * n, x.DuzinaM.HasValue ? x.DuzinaM * n / kola : null));
            }
            return delovi;
        }

        private List<Teret> TeretiZa(int i, int nacin)
        {
            PrevozPosla x = prevozi[i];
            Teret ceo = Ceo(x);
            if (nacin < 3) return new List<Teret> { ceo };
            List<Teret> l;
            if (tereti.TryGetValue(x.Kljuc + "/3", out l)) return l;
            // Deo mora da stane na jednu lokomotivu: najveća dozvoljena masa koja je manja od mase celog voza.
            decimal najveca = serije.Select(s => OpcijaZa(ceo, x.OdID.Value, x.DoID.Value, s, null)).Where(o => o.Put != null && o.Dozvoljena.HasValue && o.Dozvoljena.Value < x.BrutoT.Value)
                .Select(o => o.Dozvoljena.Value).DefaultIfEmpty(0).Max();
            List<Tuple<int, decimal, decimal?>> d = Podeli(x, najveca);
            l = d == null || d.Count < 2 || d.Count > NajviseDelova ? new List<Teret> { ceo }
                : d.Select((q, n) => new Teret { P = x, Deo = n + 1, Delova = d.Count, BrojKola = q.Item1, Bruto = q.Item2, Duzina = q.Item3 }).ToList();
            return tereti[x.Kljuc + "/3"] = l;
        }

        // Stanica na kojoj se menja lokomotiva: kraj najdužeg elektrificiranog dela s početka ili početak najdužeg dela do kraja puta.
        private int? Prelom(int i)
        {
            int? r;
            if (prelomi.TryGetValue(i, out r)) return r;
            PrevozPosla x = prevozi[i];
            PutVoza put = mreza.Voz(x.OdID.Value, x.DoID.Value, new KlasaVoza(), x.BrutoT, x.DuzinaM).FirstOrDefault();
            if (put != null && put.Deonice.Any(d => d.Elektrificirana != true))
            {
                decimal kmA = 0, kmB = 0;
                int? a = null, b = null;
                decimal km = 0;
                foreach (DeonicaRute d in put.Deonice)
                {
                    if (d.Elektrificirana != true) break;
                    km += d.Km;
                    if (mreza.MozeDaStane(d.DoID)) { a = d.DoID; kmA = km; }
                }
                km = 0;
                foreach (DeonicaRute d in Enumerable.Reverse(put.Deonice))
                {
                    if (d.Elektrificirana != true) break;
                    km += d.Km;
                    if (mreza.MozeDaStane(d.OdID)) { b = d.OdID; kmB = km; }
                }
                if (Math.Max(kmA, kmB) >= p.MinDeoPutaKm) r = kmA >= kmB ? a : b;
                if (r == x.OdID || r == x.DoID) r = null;
            }
            return prelomi[i] = r;
        }

        // Najmanji način koji uopšte postoji: jača lokomotiva, pa dve, pa deljenje.
        private int NajmanjiNacin(int i)
        {
            PrevozPosla x = prevozi[i];
            Teret t = Ceo(x);
            Func<SerijaLok, bool> jedna = s => { Opcija o = OpcijaZa(t, x.OdID.Value, x.DoID.Value, s, null); return o.Moze && !o.BezTablice; };
            if (serije.Any(jedna)) return 1;
            if (serije.Count == 0 || serije.All(s => OpcijaZa(t, x.OdID.Value, x.DoID.Value, s, null).Put == null)) return 1;
            foreach (SerijaLok a in serije)
                foreach (SerijaLok b in serije.Where(s => s.ID >= a.ID))
                {
                    if (a.ID == b.ID && lokomotive.Count(l => l.UPlanu && l.Serija.ID == a.ID) < 2) continue;
                    Opcija o = OpcijaZa(t, x.OdID.Value, x.DoID.Value, a, b);
                    if (o.Moze && !o.BezTablice) return 2;
                }
            return TeretiZa(i, 3).Count > 1 ? 3 : 1;
        }

        // ---- početno rešenje: lanci lokomotiva mađarskim algoritmom -------------------------------------------------------

        private Genom Pocetni()
        {
            int n = prevozi.Count;
            var g = new Genom
            {
                Prioritet = Enumerable.Range(0, n).Select(i => (double)i).ToArray(), Rezervacija = Enumerable.Repeat(-1, n).ToArray(),
                Nacin = Enumerable.Range(0, n).Select(NajmanjiNacin).ToArray(), Predaja = new bool[n], BezTablice = new bool[n],
                RedLok = Enumerable.Range(0, lokomotive.Count).Select(i => (double)i).ToArray()
            };
            for (int i = 0; i < n; i++)
            {
                PrevozPosla x = prevozi[i];
                var o = serije.Select(s => OpcijaZa(Ceo(x), x.OdID.Value, x.DoID.Value, s, null)).ToList();
                g.BezTablice[i] = !o.Any(q => q.Put != null && !q.BezTablice);
                g.Predaja[i] = !o.Any(q => q.Put != null) && Prelom(i).HasValue;
            }
            List<LokomotivaPlana> l = lokomotive.Where(q => q.UPlanu).ToList();
            var gde = l.Select(q => q.StanicaID.Value).ToArray();
            var ostali = Enumerable.Range(0, n).Where(i => grupa1[i] == Slobodna && (prevozi[i].RaspolozivOd ?? u.Sada) < kraj).ToList();
            for (int krug = 0; krug < 4 && ostali.Count > 0 && l.Count > 0; krug++)
            {
                int dim = Math.Max(l.Count, ostali.Count);
                var cena = new double[dim, dim];
                for (int a = 0; a < dim; a++)
                    for (int b = 0; b < dim; b++)
                    {
                        cena[a, b] = Madjarski.Nemoguce;
                        if (a >= l.Count || b >= ostali.Count) continue;
                        PrevozPosla x = prevozi[ostali[b]];
                        Opcija o = OpcijaZa(Ceo(x), x.OdID.Value, x.DoID.Value, l[a].Serija, null);
                        decimal? km = mreza.Km(gde[a], x.OdID.Value, KlasaVoza.Za(l[a].Serija));
                        if (!o.Moze || (o.BezTablice && !g.BezTablice[ostali[b]]) || !km.HasValue || km.Value > maxRezi) continue;
                        cena[a, b] = (double)km.Value + b * 0.01 + (o.ImaMasinovodju ? 0 : p.TezinaBezMasinovodje);
                    }
                int[] r = Madjarski.Resi(cena);
                var uzeti = new List<int>();
                for (int a = 0; a < l.Count; a++)
                {
                    if (r[a] < 0 || r[a] >= ostali.Count || cena[a, r[a]] >= Madjarski.Nemoguce) continue;
                    int i = ostali[r[a]];
                    g.Rezervacija[i] = lokomotive.IndexOf(l[a]);
                    gde[a] = prevozi[i].DoID.Value;
                    uzeti.Add(i);
                }
                if (uzeti.Count == 0) break;
                ostali.RemoveAll(uzeti.Contains);
            }
            return g;
        }

        // ---- dekoder ------------------------------------------------------------------------------------------------------

        private sealed class Potez
        {
            internal StanjeT T;
            internal Opcija O;
            internal PutVoza Put;
            internal DateTime Polazak;
            internal PutVoza ReziA, ReziB;
            internal DateTime ReziAOd, ReziBOd;
            internal StanjeLok B;
        }

        private bool Zauzeta(StanjeLok l, DateTime od, DateTime doV) { return l.L.Zauzece.Any(z => z.Od < doV && z.Do > od); }

        private bool StizeNaFiksni(StanjeLok l, int stanica, DateTime slobodna)
        {
            ZadatakPlana f = l.Sledeci;
            if (f == null) return true;
            if (f.OdID == stanica) return slobodna <= f.Polazak;
            PutVoza r = mreza.Rezi(stanica, f.OdID, l.Kl);
            return r != null && slobodna.AddMinutes(r.Trajanje.Minuta) <= f.Polazak;
        }

        private Potez Probaj(StanjeLok l, StanjeT t, DateTime sada, Genom g, List<StanjeLok> loks, List<StanjeT> sviT)
        {
            Opcija o = Sama(t, l);
            if (o.Put == null) return null;
            if (o.Moze && (!o.BezTablice || g.BezTablice[t.P])) return Slozi(l, null, t, o, sada);
            if (o.Moze || g.Nacin[t.P] != 2) return null;
            // Druga lokomotiva: najbliža slobodna koja u svojoj stanici nema posao.
            foreach (var b in loks.Where(x => x != l && x.Aktivna && !x.CekaFiksni && !x.SamoFiksni && ParMoze(t, l, x))
                .Select(x => new { L = x, Km = mreza.Km(x.St, t.St, x.Kl) })
                .Where(x => x.Km.HasValue && x.Km.Value <= maxRezi).OrderBy(x => x.Km.Value).ThenBy(x => x.L.T).ThenBy(x => x.L.I))
            {
                Opcija par = Par(t, l, b.L);
                StanjeLok bl = b.L;
                if (sviT.Any(q => q != t && !q.Gotov && q.St == bl.St && q.Spreman.HasValue && q.Spreman.Value <= bl.T && !Tudj(q, bl, g) && MozeSama(q, bl, g))) continue;
                Potez z = Slozi(l, bl, t, par, sada);
                if (z != null) return z;
            }
            return null;
        }

        private bool MozeSama(StanjeT t, StanjeLok l, Genom g)
        {
            Opcija o = Sama(t, l);
            return o.Put != null && o.Moze && (!o.BezTablice || g.BezTablice[t.P]);
        }

        private static bool Tudj(StanjeT t, StanjeLok l, Genom g) { return g.Rezervacija[t.P] >= 0 && g.Rezervacija[t.P] != l.I; }

        private bool SloziRezi(StanjeLok l, int cilj, DateTime od, out PutVoza put, out DateTime polazak, out DateTime dolazak)
        {
            put = null;
            polazak = dolazak = od;
            if (l.St == cilj) return true;
            KlasaVoza kl = l.Kl;
            put = mreza.Rezi(l.St, cilj, kl);
            if (put == null) return false;
            put = mreza.UzZatvore(put, kl, true, null, null, ref polazak, null);
            if (put == null || put.Km > maxRezi) return false;
            dolazak = polazak.AddMinutes(put.Trajanje.Minuta);
            return !Zauzeta(l, polazak, dolazak);
        }

        private Potez Slozi(StanjeLok a, StanjeLok b, StanjeT t, Opcija o, DateTime sada)
        {
            var z = new Potez { T = t, O = o, B = b };
            DateTime stigla, polazak;
            if (!SloziRezi(a, t.St, sada, out z.ReziA, out z.ReziAOd, out stigla)) return null;
            polazak = stigla > t.Spreman.Value ? stigla : t.Spreman.Value;
            if (b != null)
            {
                if (!SloziRezi(b, t.St, b.T > sada ? b.T : sada, out z.ReziB, out z.ReziBOd, out stigla)) return null;
                if (stigla > polazak) polazak = stigla;
            }
            z.Polazak = polazak;
            z.Put = mreza.UzZatvore(o.Put, o.Kl, false, t.T.Bruto, null, ref z.Polazak, put => SaMasom(put, a.L.Serija, b == null ? null : b.L.Serija, t.T.Bruto), o);
            if (z.Put == null || z.Polazak >= kraj) return null;
            DateTime kraj1 = z.Polazak.AddMinutes(z.Put.Trajanje.Minuta), slobodna = kraj1.AddMinutes(t.Poslednji ? p.PauzaMin : 0);
            if (Zauzeta(a, z.Polazak, kraj1) || !StizeNaFiksni(a, t.Cilj, slobodna)) return null;
            if (b != null && (Zauzeta(b, z.Polazak, kraj1) || !StizeNaFiksni(b, t.Cilj, slobodna))) return null;
            return z;
        }

        private ZadatakPlana NovaRezi(StanjeLok l, PutVoza put, DateTime od)
        {
            return new ZadatakPlana
            {
                Vrsta = VrstaZadatka.Rezi, OdID = put.OdID, DoID = put.DoID, Polazak = od, Dolazak = od.AddMinutes(put.Trajanje.Minuta), Km = put.Km, KmNajkrace = put.KmNajkrace,
                ViaID = put.ViaID, Deonice = put.Deonice, Delovi = put.Delovi, Trajanje = put.Trajanje, Lokomotive = { new LokNaZadatku { LokomotivaID = l.L.ID, Uloga = UlogaLok.Vucna } }
            };
        }

        private ZadatakPlana NoviPrevoz(StanjeT t, PutVoza put, decimal? dozvoljena, DateTime od, bool krajnji, StanjeLok a, StanjeLok b)
        {
            PrevozPosla x = t.T.P;
            var z = new ZadatakPlana
            {
                Vrsta = VrstaZadatka.Prevoz, OdID = put.OdID, DoID = put.DoID, Polazak = od, Dolazak = od.AddMinutes(put.Trajanje.Minuta), Km = put.Km, KmNajkrace = put.KmNajkrace, ViaID = put.ViaID,
                Deonice = put.Deonice, Delovi = put.Delovi, Trajanje = put.Trajanje, Krajnji = krajnji, PauzaMin = krajnji ? p.PauzaMin : 0, KolaOd = t.Spreman, MasaT = t.T.Bruto, DozvoljenaT = dozvoljena,
                DuzinaM = t.T.Duzina.HasValue ? t.T.Duzina + (a.L.Serija.DuzinaM ?? 0) + (b == null ? 0 : b.L.Serija.DuzinaM ?? 0) : null
            };
            z.Lokomotive.Add(new LokNaZadatku { LokomotivaID = a.L.ID, Uloga = UlogaLok.Vucna });
            if (b != null) z.Lokomotive.Add(new LokNaZadatku { LokomotivaID = b.L.ID, Uloga = UlogaLok.Druga });
            z.Poslovi.Add(NaZadatku(x, t.T.Deo, t.T.Delova, t.T.BrojKola, t.T.Bruto));
            return z;
        }

        internal static JobNaZadatku NaZadatku(PrevozPosla x, int deo = 1, int delova = 1, int? kola = null, decimal? bruto = null)
        {
            return new JobNaZadatku { JobID = x.JobID, Grupa = x.Grupa, Deo = deo, Delova = delova, BrojKola = kola ?? x.BrojKola, Serija = x.Serija, Tovareno = x.Tovareno, BrutoT = bruto ?? x.BrutoT, Otisak = x.Otisak() };
        }

        private void Izvrsi(StanjeLok a, Potez z, Resenje r)
        {
            StanjeT t = z.T;
            StanjeLok b = z.B;
            if (z.ReziA != null) r.Zadaci.Add(NovaRezi(a, z.ReziA, z.ReziAOd));
            if (z.ReziB != null) r.Zadaci.Add(NovaRezi(b, z.ReziB, z.ReziBOd));
            bool krajnji = t.Poslednji;
            if (b != null)
            {
                // Druga lokomotiva ide samo dokle je potrebna, ako posle toga ostaje dovoljno dug put.
                int j = DokleDve(z.Put, a, b, t);
                if (j < 0) { j = DokleDve(z.Put, b, a, t); if (j >= 0) { StanjeLok x = a; a = b; b = x; } }
                if (j > 0)
                {
                    decimal? jedna = t.T.Duzina.HasValue ? t.T.Duzina + (a.L.Serija.DuzinaM ?? 0) : null, obe = jedna + (b.L.Serija.DuzinaM ?? 0);
                    PutVoza prvi = SaMasom(mreza.Isecak(z.Put, 0, j, t.T.Bruto, obe), a.L.Serija, b.L.Serija, t.T.Bruto), drugi = SaMasom(mreza.Isecak(z.Put, j, z.Put.Deonice.Count, t.T.Bruto, jedna), a.L.Serija, null, t.T.Bruto);
                    ZadatakPlana z1 = NoviPrevoz(t, prvi, Dozvoljeno(prvi, a.L.Serija, b.L.Serija, t.T.Bruto), z.Polazak, false, a, b);
                    ZadatakPlana z2 = NoviPrevoz(t, drugi, Dozvoljeno(drugi, a.L.Serija, null, t.T.Bruto), z1.Dolazak, krajnji, a, null);
                    // Delovi zajedno mogu da traju duže od cele vožnje: ne sme da upadne zatvor, servis ni ručni zadatak.
                    if (!mreza.KrozZatvor(prvi, z1.Polazak) && !mreza.KrozZatvor(drugi, z2.Polazak) && !Zauzeta(a, z1.Polazak, z2.Dolazak) && !Zauzeta(b, z1.Polazak, z1.Dolazak) && StizeNaFiksni(a, z2.DoID, z2.Kraj) && StizeNaFiksni(b, z1.DoID, z1.Dolazak))
                    {
                        z2.KolaOd = z1.Dolazak;
                        r.Zadaci.Add(z1);
                        r.Zadaci.Add(z2);
                        b.St = z1.DoID;
                        b.T = z1.Dolazak;
                        Zavrsi(t, z2, a, null);
                        return;
                    }
                }
            }
            ZadatakPlana c = NoviPrevoz(t, z.Put, Dozvoljeno(z.Put, a.L.Serija, b == null ? null : b.L.Serija, t.T.Bruto), z.Polazak, krajnji, a, b);
            r.Zadaci.Add(c);
            Zavrsi(t, c, a, b);
        }

        private int DokleDve(PutVoza put, StanjeLok ostaje, StanjeLok skida, StanjeT t)
        {
            decimal km = 0;
            int naj = -1;
            for (int j = put.Deonice.Count - 1; j > 0; j--)
            {
                DeonicaRute d = put.Deonice[j];
                km += d.Km;
                if (!moc.Dozvoljena(ostaje.L.Serija, new[] { d }).Moze(t.T.Bruto)) break;
                if (km >= p.MinDeoPutaKm && mreza.MozeDaStane(d.OdID)) naj = j;
            }
            return naj;
        }

        private static void Zavrsi(StanjeT t, ZadatakPlana c, StanjeLok a, StanjeLok b)
        {
            foreach (StanjeLok l in new[] { a, b }.Where(x => x != null)) { l.St = c.DoID; l.T = c.Kraj; }
            t.Seg++;
            t.Jedna = t.Dve = null;
            t.Spreman = c.Dolazak;
            if (t.Seg == t.Mesta.Count - 1) t.Gotov = true;
        }

        private Resenje Dekodiraj(Genom g)
        {
            var r = new Resenje { G = g, Isplaniran = new bool[prevozi.Count] };
            var loks = lokomotive.Select((l, i) => new StanjeLok
            {
                I = i, SerijaI = serijaI[i], Kl = klase[i], L = l, St = l.StanicaID.Value, T = u.Sada, Aktivna = true, SamoFiksni = !l.UPlanu, Fiksni = fiksni.Where(z => z.Uloga(l.ID) != null).ToList()
            }).ToList();
            // Voz sa kolima: pre prvog polaska moraju da stanu pregled i manevra (PRIPREMA_NA_POCETKU_MIN); reži sme odmah.
            DateTime prviPolazak = u.Sada.AddMinutes(p.PripremaNaPocetkuMin);
            foreach (StanjeLok l in loks.Where(x => (x.L.KmDoStanice ?? 0) > p.GpsStanicaKm)) r.Zadaci.Add(DoStanice(l));
            var sviT = new List<StanjeT>();
            var preostaloGrupe1 = new int[prevozi.Count];
            for (int i = 0; i < prevozi.Count; i++)
            {
                PrevozPosla x = prevozi[i];
                int pocetak = x.OdID.Value;
                bool zavisi = grupa1[i] != Slobodna;
                List<ZadatakPlana> njegovi = fiksni.Where(z => z.Poslovi.Any(j => j.Kljuc == x.Kljuc)).ToList();
                if (njegovi.Count > 0)
                {
                    pocetak = njegovi.Last().DoID;
                    zavisi = true;
                    if (pocetak == x.DoID) { preostaloGrupe1[i] = njegovi.Count(z => z.DoID == x.DoID); continue; }
                }
                foreach (Teret t in njegovi.Count > 0 ? new List<Teret> { Ceo(x) } : TeretiZa(i, g.Nacin[i]))
                {
                    var mesta = new List<int> { pocetak, x.DoID.Value };
                    int? prelom = g.Predaja[i] && njegovi.Count == 0 ? Prelom(i) : null;
                    if (prelom.HasValue) mesta.Insert(1, prelom.Value);
                    sviT.Add(new StanjeT { T = t, P = i, Mesta = mesta, Spreman = zavisi ? (DateTime?)null : x.RaspolozivOd.HasValue && x.RaspolozivOd.Value > prviPolazak ? x.RaspolozivOd.Value : prviPolazak });
                    preostaloGrupe1[i]++;
                }
            }
            Action<int, DateTime> prevezen = (i, kad) =>
            {
                if (--preostaloGrupe1[i] > 0) return;
                r.Isplaniran[i] = true;
                for (int j = 0; j < prevozi.Count; j++)
                    if (grupa1[j] == i)
                    {
                        DateTime sp = prevozi[j].ETD.HasValue ? (prevozi[j].ETD.Value > kad ? prevozi[j].ETD.Value : kad) : kad.AddHours(p.ZadrzavanjeH);
                        foreach (StanjeT t in sviT.Where(q => q.P == j && q.Seg == 0)) t.Spreman = sp;
                    }
            };

            for (int korak = 0; korak < 20000; korak++)
            {
                StanjeLok l = null;
                foreach (StanjeLok x in loks)
                    if (x.Aktivna && !x.CekaFiksni && (l == null || x.T < l.T || (x.T == l.T && g.RedLok[x.I] < g.RedLok[l.I]))) l = x;
                if (l == null)
                {
                    // Lokomotive koje se međusobno čekaju oko ručnih zadataka: prvi po vremenu ide bez čekanja ostalih.
                    StanjeLok c = loks.Where(x => x.CekaFiksni && x.Sledeci != null).OrderBy(x => x.Sledeci.Polazak).ThenBy(x => x.I).FirstOrDefault();
                    if (c == null) break;
                    IzvrsiFiksni(c.Sledeci, loks, sviT, r, prevezen);
                    continue;
                }
                Interval servis = l.L.Zauzece.FirstOrDefault(z => z.Od <= l.T && z.Do > l.T);
                if (servis != null) { l.T = servis.Do; continue; }
                if (l.T >= kraj && l.Sledeci == null) { l.Aktivna = false; continue; }
                Potez potez = l.SamoFiksni || l.T >= kraj ? null : Izaberi(l, g, loks, sviT);
                if (potez != null)
                {
                    int i = potez.T.P;
                    StanjeT t = potez.T;
                    Izvrsi(l, potez, r);
                    if (t.Gotov) prevezen(i, t.Spreman.Value);
                    continue;
                }
                DateTime? sledece = null;
                foreach (StanjeLok x in loks) if (x != l && x.Aktivna && !x.CekaFiksni && x.T > l.T && (!sledece.HasValue || x.T < sledece.Value)) sledece = x.T;
                foreach (StanjeT t in sviT) if (!t.Gotov && t.Spreman.HasValue && t.Spreman.Value > l.T && (!sledece.HasValue || t.Spreman.Value < sledece.Value)) sledece = t.Spreman;
                ZadatakPlana f = l.Sledeci;
                if (f != null)
                {
                    PutVoza put = l.St == f.OdID ? null : mreza.Rezi(l.St, f.OdID, KlasaVoza.Za(l.L.Serija));
                    DateTime krece = f.Polazak.AddMinutes(put == null ? 0 : -put.Trajanje.Minuta);
                    if (l.T < krece && !l.SamoFiksni) { l.T = sledece.HasValue && sledece.Value < krece ? sledece.Value : krece; continue; }
                    if (put != null)
                    {
                        DateTime od = l.T > krece ? l.T : krece;
                        r.Zadaci.Add(NovaRezi(l, put, od));
                        l.St = f.OdID;
                        l.T = od.AddMinutes(put.Trajanje.Minuta);
                    }
                    l.CekaFiksni = true;
                    if (loks.Where(x => f.Uloga(x.L.ID) != null).All(x => x.CekaFiksni && x.Sledeci == f)) IzvrsiFiksni(f, loks, sviT, r, prevezen);
                    continue;
                }
                if (!sledece.HasValue || sledece.Value >= kraj) l.Aktivna = false;
                else l.T = sledece.Value;
            }
            PrevoziLokomotive(r.Zadaci);
            Oceni(r);
            return r;
        }

        private void IzvrsiFiksni(ZadatakPlana f, List<StanjeLok> loks, List<StanjeT> sviT, Resenje r, Action<int, DateTime> prevezen)
        {
            List<StanjeLok> njene = loks.Where(x => x.Fiksni.Contains(f)).ToList();
            ZadatakPlana z = f.Kopija();
            z.RB = 0;
            DateTime od = njene.Where(x => x.St == f.OdID).Select(x => x.T).Concat(new[] { f.Polazak }).Max();
            z.Dolazak = od + (f.Dolazak - f.Polazak);
            z.Polazak = od;
            r.Zadaci.Add(z);
            foreach (StanjeLok l in njene)
            {
                l.Fiksni.Remove(f);
                l.CekaFiksni = false;
                l.St = z.DoID;
                l.T = z.SlobodnaOd(l.L.ID);
            }
            foreach (JobNaZadatku j in z.Poslovi.Where(q => z.Vrsta == VrstaZadatka.Prevoz))
                foreach (StanjeT t in sviT.Where(q => q.T.P.Kljuc == j.Kljuc && q.St == z.DoID && !q.Spreman.HasValue)) t.Spreman = z.Dolazak;
            if (z.Vrsta == VrstaZadatka.Prevoz)
                for (int i = 0; i < prevozi.Count; i++)
                    if (!r.Isplaniran[i] && prevozi[i].DoID == z.DoID && z.Poslovi.Any(j => j.Kljuc == prevozi[i].Kljuc)) prevezen(i, z.Dolazak);
        }

        // Lokomotiva van stanice (GPS): prvi zadatak je reži do najbliže stanice.
        private ZadatakPlana DoStanice(StanjeLok l)
        {
            int min = Math.Max(1, (int)Math.Ceiling(l.L.KmDoStanice.Value / p.BrzinaRezi * 60));
            var z = new ZadatakPlana
            {
                Vrsta = VrstaZadatka.Rezi, OdID = l.St, DoID = l.St, Polazak = l.T, Dolazak = l.T.AddMinutes(min), Km = Math.Round(l.L.KmDoStanice.Value, 1),
                Trajanje = new TrajanjeVoznje { Minuta = min, Nivo = 5, Opis = "od GPS tačke do najbliže stanice" }, Lokomotive = { new LokNaZadatku { LokomotivaID = l.L.ID, Uloga = UlogaLok.Vucna } }
            };
            z.Upozorenja.Add("Lokomotiva po GPS-u nije u stanici: " + l.L.KmDoStanice.Value.ToString("0.#") + " km do najbliže stanice.");
            l.T = z.Dolazak;
            return z;
        }

        private Potez Izaberi(StanjeLok l, Genom g, List<StanjeLok> loks, List<StanjeT> sviT)
        {
            // 1. Posao iz stanice u kojoj je lokomotiva. Rezervacija važi samo za lokomotivu koja je u istoj stanici i slobodna.
            foreach (StanjeT t in sviT.Where(q => !q.Gotov && q.St == l.St && q.Spreman.HasValue && q.Spreman.Value <= l.T).OrderBy(q => q.Seg > 0 ? 0 : 1).ThenBy(q => g.Prioritet[q.P]).ThenBy(q => q.T.Deo))
            {
                if (Tudj(t, l, g))
                {
                    StanjeLok r = loks[g.Rezervacija[t.P]];
                    if (r.Aktivna && !r.CekaFiksni && r.St == l.St && r.T <= l.T && MozeSama(t, r, g)) continue;
                }
                Potez z = Probaj(l, t, l.T, g, loks, sviT);
                if (z != null) return z;
            }
            // 2. Najbliža stanica sa izvodljivim poslom; posao koji u istoj stanici uskoro stiže je na 0 km.
            Dictionary<int, decimal> odavde = mreza.OdStanice(l.St, l.Kl);
            var blizu = new List<KeyValuePair<decimal, StanjeT>>();
            foreach (StanjeT q in sviT)
            {
                if (q.Gotov || !q.Spreman.HasValue || q.Spreman.Value >= kraj || Tudj(q, l, g) || (kaznaPara.Count > 0 && kaznaPara.Contains(l.L.ID + "|" + q.T.P.Kljuc))) continue;
                decimal km = 0;
                if (q.St != l.St && (!odavde.TryGetValue(q.St, out km) || km > maxRezi)) continue;
                blizu.Add(new KeyValuePair<decimal, StanjeT>(km, q));
            }
            blizu.Sort((a, b) =>
            {
                int c = a.Key.CompareTo(b.Key);
                if (c == 0) c = g.Prioritet[a.Value.P].CompareTo(g.Prioritet[b.Value.P]);
                if (c == 0) c = a.Value.P.CompareTo(b.Value.P);
                return c != 0 ? c : a.Value.T.Deo.CompareTo(b.Value.T.Deo);
            });
            foreach (var x in blizu.Select(q => new { T = q.Value }))
            {
                Potez z = Probaj(l, x.T, l.T, g, loks, sviT);
                if (z == null) continue;
                DateTime stigla = z.ReziA == null ? l.T : z.ReziAOd.AddMinutes(z.ReziA.Trajanje.Minuta);
                if ((x.T.Spreman.Value - stigla).TotalHours <= p.MaxCekanjeH) return z;
            }
            return null;
        }

        // ---- prevoz lokomotive u vozu -------------------------------------------------------------------------------------

        // Reži vožnja se zamenjuje prevozom u vozu druge lokomotive kad voz prolazi obe stanice u pravo vreme i masa dozvoljava.
        private void PrevoziLokomotive(List<ZadatakPlana> zadaci)
        {
            bool promena = true;
            while (promena)
            {
                promena = false;
                foreach (ZadatakPlana rez in zadaci.Where(z => z.Vrsta == VrstaZadatka.Rezi && !z.Fiksan && z.OdID != z.DoID).OrderByDescending(z => z.Km).ToList())
                {
                    int lok = rez.Lokomotive[0].LokomotivaID;
                    LokomotivaPlana x = lokomotive.First(q => q.ID == lok);
                    if (!x.Serija.MasaT.HasValue) continue;
                    List<ZadatakPlana> njeni = zadaci.Where(z => z != rez && z.Uloga(lok) != null).ToList();
                    DateTime od = njeni.Where(z => z.Polazak < rez.Polazak).Select(z => z.SlobodnaOd(lok)).DefaultIfEmpty(u.Sada).Max();
                    ZadatakPlana sledeci = njeni.Where(z => z.Polazak >= rez.Dolazak).OrderBy(z => z.Polazak).FirstOrDefault();
                    if (sledeci == null) continue;
                    // Čekanje voza je dozvoljeno dok je ušteda na reži km veća od cene kašnjenja.
                    DateTime rok = sledeci.Polazak, najkasnije = rok.AddHours(Math.Min(p.MaxCekanjeH, (double)rez.Km * p.TezinaRezi / Math.Max(0.1, p.TezinaKasnjenje)));
                    foreach (ZadatakPlana voz in zadaci.Where(z => z.Vrsta == VrstaZadatka.Prevoz && !z.Fiksan && z.Uloga(lok) == null && z.DozvoljenaT.HasValue && z.Dolazak > od && z.Polazak < najkasnije).OrderBy(z => z.Polazak).ThenBy(z => z.OdID).ToList())
                    {
                        if (voz.MasaT + x.Serija.MasaT > voz.DozvoljenaT || Usporava(voz, voz.MasaT.Value + x.Serija.MasaT.Value)) continue;
                        List<KeyValuePair<int, DateTime>> pr = voz.Prolasci();
                        int i = pr.FindIndex(q => q.Key == rez.OdID), j = pr.FindIndex(q => q.Key == rez.DoID);
                        if (i < 0 || j <= i || pr[i].Value < od || pr[j].Value > najkasnije || Zauzeta(new StanjeLok { L = x }, pr[i].Value, pr[j].Value)) continue;
                        if (!voz.Deonice.Skip(i).Take(j - i).All(d => mreza.Sme(mreza.Veza(d.VezaID), new KlasaVoza { Osovinsko = x.Serija.MasaPoOsovini ?? 0 }))) continue;
                        decimal? duzina = voz.DuzinaM + (x.Serija.DuzinaM ?? 0);
                        if (voz.Delovi.Any(d => !Odgovara(d, voz.MasaT + x.Serija.MasaT, duzina))) continue;
                        if (pr[j].Value > rok && !Pomeri(zadaci, rez, sledeci, pr[j].Value, voz)) continue;
                        zadaci.Remove(rez);
                        ZadatakPlana deo = Iseci(zadaci, voz, i, j, voz.MasaT + x.Serija.MasaT, duzina);
                        deo.Lokomotive.Add(new LokNaZadatku { LokomotivaID = lok, Uloga = UlogaLok.PreveziSe });
                        deo.MasaT += x.Serija.MasaT;
                        deo.DuzinaM = duzina;
                        promena = true;
                        break;
                    }
                    if (promena) break;
                }
            }
        }

        // Teži voz bi išao sporije nego što je planirano.
        private bool Usporava(ZadatakPlana voz, decimal masa)
        {
            List<SerijaLok> s = voz.Vucne.Select(l => lokomotive.First(q => q.ID == l).Serija).ToList();
            MasaNaRuti m = Masa(voz.Deonice, s[0], s.Count > 1 ? s[1] : null, masa);
            return m.Minuta != null && m.Minuta.Sum() > voz.TrajanjeMin + 1;
        }

        // Kasniji polazak zadatka i svega što od njega zavisi (iste lokomotive, ista kola). Ništa se ne menja ako bi to pomerilo ručni zadatak,
        // sam voz koji nosi lokomotivu, prugu sa zatvorom ili polazak posle kraja plana, ili ako bi kašnjenje koštalo više od reži vožnje.
        private bool Pomeri(List<ZadatakPlana> zadaci, ZadatakPlana rez, ZadatakPlana prvi, DateTime novi, ZadatakPlana voz)
        {
            var polasci = new Dictionary<ZadatakPlana, DateTime> { { prvi, novi } };
            var red = new Queue<ZadatakPlana>();
            red.Enqueue(prvi);
            double sati = 0;
            while (red.Count > 0)
            {
                ZadatakPlana z = red.Dequeue();
                TimeSpan za = polasci[z] - z.Polazak;
                if (z == voz || z.Fiksan || polasci[z] >= kraj || polasci.Count > 12 || mreza.ImaZatvor(z.Deonice)) return false;
                if (z.Lokomotive.Any(l => Zauzeta(new StanjeLok { L = lokomotive.First(q => q.ID == l.LokomotivaID) }, polasci[z], z.Dolazak + za))) return false;
                if (z.Vrsta == VrstaZadatka.Prevoz) sati += za.TotalHours;
                if (z.Krajnji && zadaci.Any(q => q.Vrsta == VrstaZadatka.Prevoz && q.Poslovi.Any(a => a.Grupa == 2 && z.Poslovi.Any(b => b.Grupa == 1 && b.JobID == a.JobID)))) return false;
                foreach (ZadatakPlana q in zadaci.Where(q => q != z && q != rez && q.Polazak >= z.Polazak))
                {
                    DateTime? od = null;
                    foreach (LokNaZadatku l in z.Lokomotive.Where(l => q.Uloga(l.LokomotivaID) != null)) { DateTime t = z.SlobodnaOd(l.LokomotivaID) + za; if (!od.HasValue || t > od.Value) od = t; }
                    if (q.Poslovi.Any(a => z.Poslovi.Any(b => a.Kljuc == b.Kljuc && a.Deo == b.Deo)) && (!od.HasValue || z.Dolazak + za > od.Value)) od = z.Dolazak + za;
                    DateTime tek;
                    if (!od.HasValue || od.Value <= (polasci.TryGetValue(q, out tek) ? tek : q.Polazak)) continue;
                    polasci[q] = od.Value;
                    red.Enqueue(q);
                }
            }
            if (sati * p.TezinaKasnjenje >= (double)rez.Km * p.TezinaRezi) return false;
            foreach (KeyValuePair<ZadatakPlana, DateTime> x in polasci) { TimeSpan za = x.Value - x.Key.Polazak; x.Key.Polazak += za; x.Key.Dolazak += za; }
            return true;
        }

        private bool Odgovara(DeoPuta d, decimal? masa, decimal? duzina)
        {
            TrasaZaRutu t = d.TrasaID.HasValue ? mreza.Trasa(d.TrasaID.Value) : null;
            return t == null || ((!t.MaxMasaT.HasValue || !masa.HasValue || masa <= t.MaxMasaT) && (!t.MaxDuzinaM.HasValue || !duzina.HasValue || duzina <= t.MaxDuzinaM));
        }

        private readonly Dictionary<ValueTuple<List<DeonicaRute>, int, int, decimal?, decimal?>, Tuple<List<DeonicaRute>, List<DeoPuta>>> isecci = new Dictionary<ValueTuple<List<DeonicaRute>, int, int, decimal?, decimal?>, Tuple<List<DeonicaRute>, List<DeoPuta>>>();

        private Tuple<List<DeonicaRute>, List<DeoPuta>> IsecakRute(ZadatakPlana voz, int i, int j, decimal? masa, decimal? duzina)
        {
            Tuple<List<DeonicaRute>, List<DeoPuta>> t;
            var kljuc = ValueTuple.Create(voz.Deonice, i, j, masa, duzina);
            if (isecci.TryGetValue(kljuc, out t)) return t;
            List<DeonicaRute> d = voz.Deonice.Skip(i).Take(j - i).ToList();
            return isecci[kljuc] = Tuple.Create(d, mreza.Delovi(d, masa, duzina));
        }

        // Voz se deli na delove pre, sa i posle prevoza lokomotive; vraća srednji deo. Masa i dužina su za srednji deo, pa se i njegove trase biraju po njima.
        private ZadatakPlana Iseci(List<ZadatakPlana> zadaci, ZadatakPlana voz, int i, int j, decimal? masa, decimal? duzina)
        {
            int n = voz.Deonice.Count;
            if (i == 0 && j == n) return voz;
            List<KeyValuePair<int, DateTime>> pr = voz.Prolasci();
            zadaci.Remove(voz);
            ZadatakPlana srednji = null;
            foreach (Tuple<int, int> g in new[] { Tuple.Create(0, i), Tuple.Create(i, j), Tuple.Create(j, n) }.Where(q => q.Item2 > q.Item1))
            {
                ZadatakPlana z = voz.Kopija();
                z.OdID = pr[g.Item1].Key;
                z.DoID = pr[g.Item2].Key;
                z.Polazak = pr[g.Item1].Value;
                z.Dolazak = pr[g.Item2].Value;
                Tuple<List<DeonicaRute>, List<DeoPuta>> isecak = g.Item1 == i ? IsecakRute(voz, i, j, masa, duzina) : IsecakRute(voz, g.Item1, g.Item2, voz.MasaT, voz.DuzinaM);
                z.Deonice = isecak.Item1;
                z.Km = z.Deonice.Sum(d => d.Km);
                z.KmNajkrace = mreza.Km(z.OdID, z.DoID);
                z.ViaID = null;
                z.Delovi = isecak.Item2;
                z.Trajanje = new TrajanjeVoznje { Minuta = z.TrajanjeMin, Nivo = voz.Trajanje.Nivo, Uzoraka = voz.Trajanje.Uzoraka, Izbaceno = voz.Trajanje.Izbaceno, Opis = "srazmerno km: " + voz.Trajanje.Opis };
                z.Krajnji = voz.Krajnji && g.Item2 == n;
                z.PauzaMin = z.Krajnji ? voz.PauzaMin : 0;
                if (g.Item1 > 0) z.KolaOd = z.Polazak;
                if (g.Item1 == i) srednji = z;
                zadaci.Add(z);
            }
            return srednji;
        }

        // ---- ocena i pretraga ---------------------------------------------------------------------------------------------

        private void Oceni(Resenje r)
        {
            r.ReziKm = r.Zadaci.Where(z => z.Vrsta == VrstaZadatka.Rezi).Sum(z => z.Km);
            r.VozKm = r.Zadaci.Where(z => z.Vrsta == VrstaZadatka.Prevoz).Sum(z => z.Km);
            double stajanje = 0, neprevezeno = 0, bezLjudi = 0;
            var prvi = new Dictionary<string, DateTime>();
            foreach (ZadatakPlana z in r.Zadaci.Where(q => q.Vrsta == VrstaZadatka.Prevoz))
                foreach (JobNaZadatku j in z.Poslovi)
                {
                    DateTime d;
                    if (!prvi.TryGetValue(j.Kljuc, out d) || z.Polazak < d) prvi[j.Kljuc] = z.Polazak;
                }
            r.KasnjenjeH = 0;
            for (int i = 0; i < prevozi.Count; i++)
            {
                PrevozPosla x = prevozi[i];
                double stojiDana = x.Merodavno.HasValue ? Math.Max(0, Math.Min(15, (u.Sada - x.Merodavno.Value).TotalDays)) : 0;
                if (!r.Isplaniran[i])
                {
                    // Posao koji ni ne može da krene u periodu ne ulazi u ocenu.
                    if (grupa1[i] == Slobodna && (x.RaspolozivOd ?? u.Sada) < kraj) neprevezeno += p.TezinaNeprevezen + p.TezinaStajanje * stojiDana * 24;
                    if (prvi.ContainsKey(x.Kljuc)) neprevezeno += p.TezinaNeprevezen / 2;
                    continue;
                }
                DateTime polazak;
                if (!prvi.TryGetValue(x.Kljuc, out polazak)) continue;
                DateTime osnova = x.Merodavno.HasValue && x.Merodavno.Value > u.Sada ? x.Merodavno.Value : u.Sada;
                double h = Math.Max(0, (polazak - osnova).TotalHours);
                if (x.Merodavno.HasValue) r.KasnjenjeH += h;
                stajanje += p.TezinaStajanje * stojiDana * h;
            }
            double prelazi = 0;
            foreach (ZadatakPlana z in r.Zadaci.Where(q => q.Voznja && !q.Fiksan))
                foreach (DateTime s in krajeviSmena) if (z.Polazak < s && z.Dolazak >= s.AddMinutes(p.ProduzenjeSmeneMin)) prelazi++;
            foreach (ZadatakPlana z in r.Zadaci.Where(q => q.Voznja && !q.Fiksan))
                foreach (int l in z.Vucne)
                {
                    LokomotivaPlana lok = lokomotive.First(q => q.ID == l);
                    if (!ZnaKo(lok.Serija, z)) bezLjudi++;
                    if (z.Poslovi.Any(j => kaznaPara.Contains(l + "|" + j.Kljuc))) bezLjudi++;
                }
            // Mala cena sata vožnje: uz jednak reži prednost ima lokomotiva sa kraćom vožnjom.
            double vozi = r.Zadaci.Where(z => z.Vrsta == VrstaZadatka.Prevoz).Sum(z => (z.Dolazak - z.Polazak).TotalHours);
            r.Ocena = p.TezinaSatVoznje * vozi + p.TezinaRezi * (double)r.ReziKm + p.TezinaKasnjenje * r.KasnjenjeH + stajanje + neprevezeno + p.TezinaBezMasinovodje * bezLjudi + p.TezinaPrelazSmene * prelazi;
        }

        private readonly Dictionary<ValueTuple<int, List<DeonicaRute>>, bool> znanje = new Dictionary<ValueTuple<int, List<DeonicaRute>>, bool>();

        private bool ZnaKo(SerijaLok s, ZadatakPlana z)
        {
            if (z.Deonice.Count == 0) return true;
            bool b;
            var kljuc = ValueTuple.Create(s.ID, z.Deonice);
            if (!znanje.TryGetValue(kljuc, out b)) znanje[kljuc] = b = imaMasinovodju(s, new PutVoza { OdID = z.OdID, DoID = z.DoID, Deonice = z.Deonice });
            return b;
        }

        private Genom Promeni(Resenje r)
        {
            Genom g = r.G.Kopija();
            int n = prevozi.Count;
            if (n == 0) return g;
            var ne = Enumerable.Range(0, n).Where(i => !r.Isplaniran[i] && grupa1[i] == Slobodna && (prevozi[i].RaspolozivOd ?? u.Sada) < kraj).ToList();
            int a = ne.Count > 0 && slucaj.NextDouble() < 0.4 ? ne[slucaj.Next(ne.Count)] : slucaj.Next(n), b = slucaj.Next(n);
            switch (slucaj.Next(9))
            {
                case 0: // zamena redosleda dva posla
                    double t = g.Prioritet[a]; g.Prioritet[a] = g.Prioritet[b]; g.Prioritet[b] = t;
                    break;
                case 1: // posao napred ili nazad
                    g.Prioritet[a] = slucaj.NextDouble() * n - 1;
                    break;
                case 2: // premeštanje na drugu lokomotivu
                    g.Rezervacija[a] = slucaj.Next(lokomotive.Count);
                    break;
                case 3: // zamena lokomotiva
                    int q = g.Rezervacija[a]; g.Rezervacija[a] = g.Rezervacija[b]; g.Rezervacija[b] = q;
                    break;
                case 4: // izbacivanje: nekoliko poslova gubi lokomotivu
                    for (int i = 0; i < 4; i++) g.Rezervacija[slucaj.Next(n)] = -1;
                    g.Rezervacija[a] = -1;
                    break;
                case 5: // 2-opt: obrnut redosled dela spiska
                    List<int> red = Enumerable.Range(0, n).OrderBy(i => g.Prioritet[i]).ToList();
                    int x = slucaj.Next(n), y = Math.Min(n - 1, x + 1 + slucaj.Next(6));
                    red.Reverse(x, y - x + 1);
                    for (int i = 0; i < n; i++) g.Prioritet[red[i]] = i;
                    break;
                case 6: // redosled lokomotiva u istoj stanici
                    int c = slucaj.Next(lokomotive.Count), d = slucaj.Next(lokomotive.Count);
                    double s = g.RedLok[c]; g.RedLok[c] = g.RedLok[d]; g.RedLok[d] = s;
                    break;
                case 7: // promena lokomotive na kraju kontaktne mreže
                    if (Prelom(a).HasValue) g.Predaja[a] = !g.Predaja[a];
                    else g.Rezervacija[a] = -1;
                    break;
                default: // druga lokomotiva ili deljenje, samo za posao koji niko nije uzeo
                    if (g.Nacin[a] == 3 && !r.Isplaniran[a] && slucaj.Next(2) == 0) g.Nacin[a] = 1;     // deo voza ne vredi voziti kad ceo ne može da stigne
                    else if (ne.Contains(a)) Povisi(g, a);
                    else g.Rezervacija[a] = -1;
                    break;
            }
            return g;
        }

        private void Povisi(Genom g, int i)
        {
            g.Rezervacija[i] = -1;
            if (g.Nacin[i] < 2) g.Nacin[i] = 2;
            else if (g.Nacin[i] == 2 && TeretiZa(i, 3).Count > 1) g.Nacin[i] = 3;
            else { g.Nacin[i] = 1; g.BezTablice[i] = true; }
        }

        internal PlanTmp Napravi(int kruzi, Func<bool> prekini, Action<int, string> napredak, DateTime pocetakRacuna)
        {
            slucaj = new Random(Seme + 100 * lanac + kruzi);
            var plan = new PlanTmp { Od = u.Sada, Do = kraj, DanaUnazad = p.PeriodDana, Lokomotive = u.Lokomotive };
            if (lokomotive.Count == 0) return plan;
            Resenje naj;
            if (najbolje == null)
            {
                if (napredak != null) napredak(5, "Rute i masa…");
                Pripremi(prekini);
                if (napredak != null) napredak(25, "Početno rešenje…");
                naj = Dekodiraj(Pocetni());
            }
            else naj = Dekodiraj(najbolje.G);
            Resenje tek = naj;
            int bezNapretka = 0, najvise = kruzi == 0 ? NajviseIteracija : NajviseIteracija / 4;
            for (int i = 0; i < najvise && bezNapretka < BezNapretka && prevozi.Count > 0; i++, Iteracija++)
            {
                if ((i & 15) == 0 && ((prekini != null && prekini()) || (DateTime.Now - pocetakRacuna).TotalSeconds > p.RacunMaxS)) break;
                if (napredak != null && i % 200 == 0) napredak(25 + 60 * i / najvise, "Poboljšavanje: " + naj.Isplaniran.Count(x => x) + " prevoza, reži " + naj.ReziKm.ToString("0") + " km");
                Resenje novo = Dekodiraj(Promeni(tek));
                double temperatura = 40 * Math.Pow(0.02, (double)i / najvise);
                if (novo.Ocena < tek.Ocena || slucaj.NextDouble() < Math.Exp((tek.Ocena - novo.Ocena) / temperatura)) tek = novo;
                if (novo.Ocena < naj.Ocena - 1e-6) { naj = novo; bezNapretka = 0; }
                else bezNapretka++;
            }
            naj = Popravi(naj, () => (prekini != null && prekini()) || (DateTime.Now - pocetakRacuna).TotalSeconds > p.RacunMaxS);
            najbolje = naj;
            plan.Zadaci = naj.Zadaci.OrderBy(z => z.Polazak).ThenBy(z => z.Dolazak).ThenBy(z => z.OdID).ToList();
            Spoji(plan.Zadaci);
            Dopuni(plan);
            plan.Problemi.AddRange(Neisplanirani(naj));
            plan.Mere = new MerePlana
            {
                Prevoza = u.Prevozi.Count, Isplanirano = naj.Isplaniran.Count(x => x), ReziKm = naj.ReziKm, VozKm = naj.VozKm, KasnjenjeH = naj.KasnjenjeH, Ocena = naj.Ocena, Iteracija = Iteracija,
                Lokomotiva = plan.Zadaci.Where(z => z.Voznja).SelectMany(z => z.Lokomotive).Select(l => l.LokomotivaID).Distinct().Count()
            };
            plan.Numerisi();
            return plan;
        }

        private Resenje najbolje;

        // Rute i mase za sve parove posao–serija unapred, na svim jezgrima (ne utiče na rezultat, samo puni keš).
        private void Pripremi(Func<bool> prekini)
        {
            var parovi = prevozi.SelectMany(x => serije.Select(s => new { X = x, S = s })).ToList();
            System.Threading.Tasks.Parallel.ForEach(parovi.GroupBy(q => q.X.OdID), g =>
            {
                foreach (var q in g)
                    if (prekini == null || !prekini())
                        mreza.Voz(q.X.OdID.Value, q.X.DoID.Value, KlasaVoza.Za(q.S), q.X.BrutoT, q.X.DuzinaM.HasValue ? q.X.DuzinaM + (q.S.DuzinaM ?? 0) : null);
            });
        }

        // Poslovi koje niko nije uzeo: proba se svaki način vuče (jedna, predaja, dve, deljenje, serija bez tablice), a uzima se najbolji.
        private Resenje Popravi(Resenje r, Func<bool> stani)
        {
            for (int i = 0; i < prevozi.Count; i++)
            {
                if (r.Isplaniran[i] || grupa1[i] != Slobodna || (prevozi[i].RaspolozivOd ?? u.Sada) >= kraj) continue;
                Resenje naj = r;
                for (int k = 0; k < 6; k++)
                {
                    if (stani()) return naj;
                    if ((k == 1 && !Prelom(i).HasValue) || (k == 3 && TeretiZa(i, 3).Count < 2)) continue;
                    Genom g = r.G.Kopija();
                    g.Rezervacija[i] = -1;
                    g.Predaja[i] = k == 1;
                    g.Nacin[i] = k == 2 || k == 5 ? 2 : k == 3 ? 3 : 1;
                    g.BezTablice[i] = k >= 4;
                    if (k == 5) g.Prioritet[i] = -1;
                    Resenje n = Dekodiraj(g);
                    if (n.Ocena < naj.Ocena - 1e-6) naj = n;
                }
                r = naj;
            }
            return r;
        }

        // Plan bez mašinovođe: sledeći krug izbegava te parove lokomotive i posla.
        internal void Kazni(IEnumerable<string> parovi) { foreach (string x in parovi) kaznaPara.Add(x); }

        // Uzastopni delovi istog voza sa istim lokomotivama su jedna vožnja.
        private static void Spoji(List<ZadatakPlana> zadaci)
        {
            for (int i = 0; i < zadaci.Count; i++)
            {
                ZadatakPlana a = zadaci[i];
                if (a.Vrsta != VrstaZadatka.Prevoz || a.Krajnji || a.Fiksan) continue;
                Func<ZadatakPlana, string> potpis = z => string.Join(",", z.Lokomotive.Select(l => l.LokomotivaID + l.Uloga)) + "#" + string.Join(",", z.Poslovi.Select(j => j.Kljuc + "/" + j.Deo));
                ZadatakPlana b = zadaci.FirstOrDefault(z => z != a && z.Vrsta == VrstaZadatka.Prevoz && !z.Fiksan && z.OdID == a.DoID && z.Polazak == a.Dolazak && potpis(z) == potpis(a));
                if (b == null) continue;
                a.DoID = b.DoID;
                a.Dolazak = b.Dolazak;
                a.Km += b.Km;
                a.KmNajkrace = null;
                a.Delovi = a.Delovi.ToList();       // lista pripada kešu puteva
                a.Deonice = a.Deonice.Concat(b.Deonice).ToList();
                foreach (DeoPuta d in b.Delovi)
                {
                    DeoPuta pre = a.Delovi.LastOrDefault();
                    if (pre != null && pre.BezTrase && d.BezTrase)
                    {
                        a.Delovi[a.Delovi.Count - 1] = new DeoPuta { OdID = pre.OdID, DoID = d.DoID, Km = pre.Km + d.Km };
                    }
                    else a.Delovi = a.Delovi.Concat(new[] { d }).ToList();
                }
                a.Trajanje = new TrajanjeVoznje { Minuta = a.TrajanjeMin, Nivo = Math.Max(a.Trajanje.Nivo, b.Trajanje.Nivo), Uzoraka = a.Trajanje.Uzoraka + b.Trajanje.Uzoraka, Izbaceno = a.Trajanje.Izbaceno + b.Trajanje.Izbaceno, Opis = a.Trajanje.Opis + " + " + b.Trajanje.Opis };
                a.DozvoljenaT = a.DozvoljenaT.HasValue && b.DozvoljenaT.HasValue ? Math.Min(a.DozvoljenaT.Value, b.DozvoljenaT.Value) : (decimal?)null;
                a.Krajnji = b.Krajnji;
                a.PauzaMin = b.PauzaMin;
                zadaci.Remove(b);
                i--;
            }
        }

        // Opis mase, upozorenja, vreme za ad hoc zahteve, predlozi manevre i stajanje.
        private void Dopuni(PlanTmp plan)
        {
            foreach (ZadatakPlana z in plan.Zadaci) TmpDopuna.Zadatak(z, plan, u, mreza, moc);
            TmpDopuna.Manevre(plan, u, mreza);
            TmpDopuna.Stajanja(plan, p);
        }

        // ---- razlog zašto posao nije isplaniran ---------------------------------------------------------------------------

        private List<ProblemPlana> Neisplanirani(Resenje r)
        {
            var l = new List<ProblemPlana>();
            foreach (PrevozPosla x in u.Prevozi)
            {
                int i = prevozi.IndexOf(x);
                if (i >= 0 && r.Isplaniran[i]) continue;
                string razlog, opis;
                if (i < 0)
                {
                    bool izostavljen = u.Izuzet(x);
                    razlog = izostavljen ? RazlogNeisplaniranog.Izostavljen : RazlogNeisplaniranog.Podaci;
                    opis = izostavljen ? "Korisnik je izostavio posao ili uklonio zadatak." : "Nedostaje: " + string.Join(", ", x.Nedostaje) + ".";
                }
                else Razlog(i, r, out razlog, out opis);
                l.Add(new ProblemPlana { Vrsta = VrstaProblema.Neisplaniran, Razlog = razlog, JobID = x.JobID, Grupa = x.Grupa, Opis = opis });
            }
            return l;
        }

        private void Razlog(int i, Resenje r, out string razlog, out string opis)
        {
            PrevozPosla x = prevozi[i];
            Teret t = Ceo(x);
            ZadatakPlana delimicno = r.Zadaci.Where(z => z.Poslovi.Any(j => j.Kljuc == x.Kljuc)).OrderByDescending(z => z.Dolazak).FirstOrDefault();
            if (grupa1[i] == Blokirana)
            {
                razlog = RazlogNeisplaniranog.Podaci;
                opis = "Čeka grupu 1 istog posla, kojoj nedostaju podaci.";
                return;
            }
            if (grupa1[i] >= 0)
            {
                razlog = RazlogNeisplaniranog.Van24;
                opis = r.Isplaniran[grupa1[i]] ? "Kola prvo stižu grupom 1, pa u stanici stoje još " + p.ZadrzavanjeH.ToString("0") + " h (ETD nije upisan)." : "Čeka grupu 1 istog posla, koja nije isplanirana.";
                if (!r.Isplaniran[grupa1[i]]) return;
                if (x.ETD.HasValue) opis = "Kola stižu grupom 1, a posle toga u periodu nije ostalo vremena ili lokomotive (ETD " + x.ETD.Value.ToString("dd.MM. HH:mm") + ").";
                return;
            }
            if ((x.RaspolozivOd ?? u.Sada) >= kraj)
            {
                razlog = RazlogNeisplaniranog.Van24;
                opis = "Kola su u stanici tek od " + x.RaspolozivOd.Value.ToString("dd.MM. HH:mm") + ".";
                return;
            }
            var o = serije.Select(s => new { S = s, O = OpcijaZa(t, x.OdID.Value, x.DoID.Value, s, null) }).ToList();
            var saPutem = o.Where(q => q.O.Put != null).ToList();
            if (saPutem.Count == 0)
            {
                bool dizel = mreza.Voz(x.OdID.Value, x.DoID.Value, new KlasaVoza(), null, null).Count > 0;
                razlog = dizel ? RazlogNeisplaniranog.Mreza : RazlogNeisplaniranog.Put;
                opis = dizel ? "Put postoji, ali ne pod kontaktnom mrežom ili ne za osovinsko opterećenje lokomotiva u planu." : "Između " + mreza.Naziv(x.OdID.Value) + " i " + mreza.Naziv(x.DoID.Value) + " nema puta po mreži.";
                return;
            }
            var mogu = saPutem.Where(q => q.O.Moze).ToList();
            // Put je zatvoren telegramom, a obilaska za ovu masu nema.
            DateTime spreman = x.RaspolozivOd.HasValue && x.RaspolozivOd.Value > u.Sada ? x.RaspolozivOd.Value : u.Sada;
            if (saPutem.All(q => { DateTime kad = spreman; return mreza.UzZatvore(q.O.Put, q.O.Kl, false, t.Bruto, null, ref kad, put => SaMasom(put, q.S, null, t.Bruto), mogu.Count > 0 ? q.O : null) == null; }))
            {
                razlog = RazlogNeisplaniranog.Zatvor;
                opis = "Put " + mreza.Naziv(x.OdID.Value) + " – " + mreza.Naziv(x.DoID.Value) + " je zatvoren i narednih 12 h (" + mreza.OpisZatvora(saPutem[0].O.Put, spreman) + "), a obilaska nema.";
                return;
            }
            if (mogu.Count == 0)
            {
                var naj = saPutem.OrderByDescending(q => q.O.Dozvoljena ?? 0).First();
                int nacin = NajmanjiNacin(i);
                razlog = nacin == 1 ? RazlogNeisplaniranog.Masa : RazlogNeisplaniranog.Lokomotiva;
                opis = (nacin == 1 ? "Voz je pretežak: ne može ni sa dve lokomotive ni u najviše " + NajviseDelova + " delova. "
                    : nacin == 2 ? "Voz je pretežak za jednu lokomotivu, a dve koje bi mogle zajedno nisu slobodne u periodu. "
                    : "Voz je pretežak i za dve lokomotive, a za " + TeretiZa(i, 3).Count + " dela u periodu nema dovoljno slobodnih lokomotiva. ")
                    + moc.Opis(new[] { naj.S }, Masa(naj.O.Put.Deonice, naj.S, null, t.Bruto), t.Bruto);
                return;
            }
            var serijeMogu = new HashSet<int>((mogu.Count > 0 ? mogu : saPutem).Select(q => q.S.ID));
            var blizu = lokomotive.Where(l => l.UPlanu && serijeMogu.Contains(l.Serija.ID)).Select(l => new { L = l, Km = mreza.Km(l.StanicaID.Value, x.OdID.Value, KlasaVoza.Za(l.Serija)) }).Where(q => q.Km.HasValue).OrderBy(q => q.Km).ToList();
            var krajevi = r.Zadaci.Where(z => z.Voznja).SelectMany(z => z.Vucne.Select(l => new { L = lokomotive.First(q => q.ID == l), z.DoID })).Where(q => serijeMogu.Contains(q.L.Serija.ID))
                .Select(q => mreza.Km(q.DoID, x.OdID.Value, KlasaVoza.Za(q.L.Serija))).Where(q => q.HasValue).ToList();
            if (blizu.Count == 0) { razlog = RazlogNeisplaniranog.Mreza; opis = "Nijedna odgovarajuća lokomotiva ne može po mreži da stigne do stanice " + mreza.Naziv(x.OdID.Value) + "."; return; }
            if (blizu[0].Km > maxRezi && !krajevi.Any(q => q <= maxRezi))
            {
                razlog = RazlogNeisplaniranog.Rezi;
                opis = "Najbliža odgovarajuća lokomotiva " + blizu[0].L.Oznaka + " je " + blizu[0].Km.Value.ToString("0") + " km daleko (najviše " + maxRezi.ToString("0") + " km).";
                return;
            }
            razlog = RazlogNeisplaniranog.Lokomotiva;
            opis = (delimicno != null && delimicno.Poslovi.First(j => j.Kljuc == x.Kljuc).Delova > 1 ? "Voz se deli, a za sve delove nema lokomotive. " : delimicno != null ? "Kola stižu samo do st. " + mreza.Naziv(delimicno.DoID) + ", a dalje nema slobodne lokomotive. " : "") + "Odgovarajuće serije: " + string.Join(", ", (mogu.Count > 0 ? mogu : saPutem).Select(q => q.S.Oznaka).Distinct())
                + "; najbliža " + blizu[0].L.Oznaka + " (" + blizu[0].Km.Value.ToString("0") + " km) i ostale rade druge poslove ili ne stižu u periodu.";
        }
    }
}
