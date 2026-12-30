using System;
using System.Collections.Generic;
using System.Linq;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.TmpPlan
{
    // Pretraga (ALNS): iz rasporeda se izbaci 5–15 povezanih vozova, vraćaju se najjeftinije ili po žaljenju (regret), a dekoder pravi nov
    // raspored. Naizmenično sa njom TmpSmene popravlja smene mašinovođa, a njihov izbor se vraća u ulaz dekodera. Broj koraka je stalan,
    // pa isti ulaz daje isti plan.
    internal sealed partial class TmpAlgoritam
    {
        private const int Seme = 20261225, KorakaMalih = 1500, MaliZadatak = 8, KorakaDela = 24, NajvisePopravki = 30;
        private const int Koraka = 640;
        private const double DeoH = 6, KorakDelaH = 3;

        private Random slucaj;
        private TmpSmene smene;
        private TmpPrevoz prevoz;               // null bez matrice puteva
        internal int Iteracija { get; private set; }

        // ---- ocena --------------------------------------------------------------------------------------------------------

        // Km automobilom se porede u koracima od 50, inače bi razlika od jednog kilometra odlučivala pre reži vožnje i kašnjenja.
        internal static int KmGrupa(double km) { return (int)Math.Round(km / 50); }

        // Poređenje rešenja redom (dorada v4, odeljak 5): vozovi sa mašinovođom i prevozom, ljudi bez povratka, dežurni i na poziv, smenjivanja,
        // automobili, pa težine. Bez mašinovođe može da ostane samo zaključan ili ručni zadatak i put do njega, i to je kršenje, pa takvo
        // rešenje gubi od svakog u kome mašinovođe ima.
        private bool Bolje(Resenje a, Resenje b)
        {
            Prevezi(b);
            if (!BoljeBez(a, b)) return false;
            if (a.Prevezeno) return true;
            Prevezi(a);
            return BoljeBez(a, b);
        }

        // Prevoz je skup za računanje, a samo pogoršava rešenje: računa se tek kad raspored lokomotiva i smena bez njega vredi.
        private void Prevezi(Resenje r)
        {
            if (r.Prevezeno) return;
            r.Prevezeno = true;
            if (prevoz == null) return;
            ResenjePrevoza a = prevoz.Oceni(TmpPrevozPlana.Masinovodje(r.Zadaci, u, ljudi), r.Zadaci, null);
            r.NemaPrevoza = a.Nema;
            r.Ostaju = a.Ostaju;
            r.BezDolaska = a.BezDolaska; r.BezPovratka = a.BezPovratka; r.Automobila = a.Automobila; r.AutoKm = a.Km; r.SvojAuto = a.SvojAuto;
        }

        private static bool BoljeBez(Resenje a, Resenje b)
        {
            if (a.BezMasinovodje != b.BezMasinovodje) return a.BezMasinovodje < b.BezMasinovodje;
            if (a.Broj - a.BezDolaska != b.Broj - b.BezDolaska) return a.Broj - a.BezDolaska > b.Broj - b.BezDolaska;
            if (a.BezPovratka != b.BezPovratka) return a.BezPovratka < b.BezPovratka;
            if (a.NaPoziv != b.NaPoziv) return a.NaPoziv < b.NaPoziv;
            if (a.Smenjivanja != b.Smenjivanja) return a.Smenjivanja < b.Smenjivanja;
            if (a.Automobila != b.Automobila) return a.Automobila < b.Automobila;
            if (KmGrupa(a.AutoKm) != KmGrupa(b.AutoKm)) return a.AutoKm < b.AutoKm;
            return a.Ocena < b.Ocena - 1e-6;
        }

        // Dok pretraga bira odakle nastavlja, prednosti iz poretka su težine: tako rešenje sa jednim smenjivanjem manje ne sprečava bolji put.
        private const double TezinaPoziva = 60, TezinaSmene = 20, TezinaBezDolaska = 900, TezinaBezPovratka = 120, TezinaSvog = 25, TezinaAutomobila = 8, TezinaAutoKm = 0.05;
        private static double Cilj(Resenje r)
        {
            return r.Ocena + TezinaPoziva * r.NaPoziv + TezinaSmene * r.Smenjivanja + TezinaBezDolaska * r.BezDolaska + TezinaBezPovratka * r.BezPovratka + TezinaSvog * r.SvojAuto + TezinaAutomobila * r.Automobila + TezinaAutoKm * r.AutoKm;
        }

        private void Oceni(Resenje r)
        {
            r.ReziKm = r.Zadaci.Where(z => z.Vrsta == VrstaZadatka.Rezi).Sum(z => z.Km);
            r.VozKm = r.Zadaci.Where(z => z.Vrsta == VrstaZadatka.Prevoz).Sum(z => z.Km);
            r.Broj = r.Isplaniran.Count(x => x);
            r.BezMasinovodje = posada == null || fiksni.Count == 0 ? 0 : TmpDopuna.BezMasinovodje(r.Zadaci);
            r.Smenjivanja = TmpSmene.Smenjivanja(r.Zadaci);
            r.NaPoziv = smene == null ? 0 : smene.NaPoziv(r.Zadaci);
            double stajanje = 0, neprevezeno = 0;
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
                    if (grupa1[i] != Blokirana && (x.RaspolozivOd ?? u.Sada) < kraj) neprevezeno += p.TezinaNeprevezen + p.TezinaStajanje * stojiDana * 24;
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
            double dizel = 0;
            foreach (ZadatakPlana z in r.Zadaci.Where(q => q.Voznja && !q.Fiksan)) foreach (int l in z.Vucne) dizel += PodMrezom(lokomotive[Indeks(l)].Serija, z.Deonice);
            // Mala cena sata vožnje: uz jednak reži prednost ima lokomotiva sa kraćom vožnjom.
            double vozi = r.Zadaci.Where(z => z.Vrsta == VrstaZadatka.Prevoz).Sum(z => (z.Dolazak - z.Polazak).TotalHours);
            r.Ocena = p.TezinaSatVoznje * vozi + p.TezinaRezi * (double)r.ReziKm + p.TezinaKasnjenje * r.KasnjenjeH + stajanje + neprevezeno + p.TezinaDizelPodMrezom * dizel + p.TezinaSmenjivanje * r.Smenjivanja;
        }

        private readonly Dictionary<List<DeonicaRute>, double> kmMreze = new Dictionary<List<DeonicaRute>, double>();

        // Km pod kontaktnom mrežom koje vozi dizel lokomotiva; električna = 0.
        private double PodMrezom(SerijaLok s, List<DeonicaRute> deonice)
        {
            if (s.Elektro) return 0;
            double km;
            if (!kmMreze.TryGetValue(deonice, out km)) kmMreze[deonice] = km = (double)deonice.Where(d => d.Elektrificirana == true).Sum(d => d.Km);
            return km;
        }

        // ---- izbacivanje i vraćanje ---------------------------------------------------------------------------------------

        // Voz u tekućem rasporedu: ko ga vuče i kada, da se proceni šta je blizu i gde bi drugi voz mogao da stane.
        private sealed class Voznja
        {
            internal int I, Lok;
            internal DateTime Od, Do;
            internal double Cena;
        }

        private List<Voznja> Voznje(Resenje r)
        {
            var po = new Dictionary<string, int>();
            for (int i = 0; i < prevozi.Count; i++) po[prevozi[i].Kljuc] = i;
            var l = new Dictionary<ValueTuple<int, int>, Voznja>();
            var rezi = new Dictionary<int, double>();
            foreach (ZadatakPlana z in r.Zadaci.OrderBy(q => q.Polazak).ThenBy(q => q.Dolazak))
                foreach (int id in z.Vucne)
                {
                    int lok = Indeks(id), i;
                    double pre;
                    rezi.TryGetValue(lok, out pre);
                    if (z.Vrsta == VrstaZadatka.Rezi) { rezi[lok] = pre + (double)z.Km; continue; }
                    if (z.Vrsta != VrstaZadatka.Prevoz || z.Poslovi.Count == 0 || !po.TryGetValue(z.Poslovi[0].Kljuc, out i)) continue;
                    Voznja v;
                    if (l.TryGetValue(ValueTuple.Create(i, lok), out v)) { v.Do = z.Kraj; continue; }
                    l[ValueTuple.Create(i, lok)] = new Voznja { I = i, Lok = lok, Od = z.Polazak, Do = z.Kraj, Cena = pre * p.TezinaRezi + p.TezinaKasnjenje * Math.Max(0, (z.Polazak - (z.KolaOd ?? z.Polazak)).TotalHours) };
                    rezi[lok] = 0;
                }
            return l.Values.ToList();
        }

        private double KmIzmedju(int a, int b) { return a == b ? 0 : (double)(mreza.Km(a, b) ?? 1000); }

        private List<int> Izbaci(int nacin, List<Voznja> v, List<int> ne, int k)
        {
            var r = new List<int>();
            if (v.Count == 0) return r;
            switch (nacin)
            {
                case 0: // blizina mesta i vremena
                    return Najblizi(v[slucaj.Next(v.Count)].I, v, k);
                case 1: // lanac jedne lokomotive, pa njeni susedi
                    int lok = v[slucaj.Next(v.Count)].Lok;
                    r.AddRange(v.Where(q => q.Lok == lok).Select(q => q.I).Distinct());
                    return r.Concat(Najblizi(r[0], v, k)).Distinct().Take(k).ToList();
                case 2: // najskuplji
                    return v.OrderByDescending(q => q.Cena * (0.5 + slucaj.NextDouble())).ThenBy(q => q.I).Select(q => q.I).Distinct().Take(k).ToList();
                case 3: // voz bez mašinovođe ili lokomotive i oni oko njega
                    if (ne.Count == 0) goto case 0;
                    return Najblizi(ne[slucaj.Next(ne.Count)], v, k);
                default:
                    return v.OrderBy(q => slucaj.Next()).Select(q => q.I).Distinct().Take(k).ToList();
            }
        }

        private List<int> Najblizi(int i, List<Voznja> v, int k)
        {
            Voznja s = v.FirstOrDefault(q => q.I == i);
            DateTime kad = s != null ? s.Od : prevozi[i].RaspolozivOd ?? u.Sada;
            int st = prevozi[i].OdID.Value;
            return new[] { i }.Concat(v.OrderBy(q => Math.Min(KmIzmedju(prevozi[q.I].OdID.Value, st), KmIzmedju(prevozi[q.I].DoID.Value, st)) / 40 + Math.Abs((q.Od - kad).TotalHours)).ThenBy(q => q.I).Select(q => q.I)).Distinct().Take(k).ToList();
        }

        // Gde bi voz najjeftinije stao kod svake lokomotive: dodatni reži, čekanje kola i dizel pod mrežom. Tačno vreme i mašinovođu računa dekoder.
        private void Vrati(Genom g, List<Voznja> v, List<int> izbaceni, int nacin)
        {
            var red = Enumerable.Range(0, lokomotive.Count).Select(l => v.Where(q => q.Lok == l && !izbaceni.Contains(q.I)).OrderBy(q => q.Od).ToList()).ToArray();
            var ostali = new List<int>(izbaceni);
            double napred = g.Prioritet.Min();
            while (ostali.Count > 0)
            {
                int naj = -1, najLok = -1;
                double najRed = double.MaxValue;
                DateTime najOd = u.Sada;
                foreach (int i in ostali)
                {
                    var cene = new List<Tuple<double, int, DateTime>>();
                    for (int l = 0; l < lokomotive.Count; l++)
                    {
                        if (!lokomotive[l].UPlanu) continue;
                        DateTime od;
                        double c = Umetanje(i, l, red[l], out od);
                        if (c < double.MaxValue) cene.Add(Tuple.Create(c * (0.8 + 0.4 * slucaj.NextDouble()), l, od));
                    }
                    if (cene.Count == 0) continue;
                    cene.Sort((a, b) => { int c = a.Item1.CompareTo(b.Item1); return c != 0 ? c : a.Item2.CompareTo(b.Item2); });
                    double kljuc = nacin == 0 ? cene[0].Item1 : -Enumerable.Range(1, nacin).Sum(h => (h < cene.Count ? cene[h].Item1 : 2000) - cene[0].Item1);
                    if (kljuc < najRed) { najRed = kljuc; naj = i; najLok = cene[0].Item2; najOd = cene[0].Item3; }
                }
                if (naj < 0) break;
                ostali.Remove(naj);
                g.Rezervacija[naj] = najLok;
                if (slucaj.NextDouble() < 0.5) g.Prioritet[naj] = --napred;
                red[najLok].Add(new Voznja { I = naj, Lok = najLok, Od = najOd, Do = najOd.AddHours(KmIzmedju(prevozi[naj].OdID.Value, prevozi[naj].DoID.Value) / (double)p.BrzinaVoz).AddMinutes(p.PauzaMin) });
                red[najLok].Sort((a, b) => { int c = a.Od.CompareTo(b.Od); return c != 0 ? c : a.I.CompareTo(b.I); });
            }
        }

        private readonly Dictionary<ValueTuple<int, int, int>, double> bezLjudi = new Dictionary<ValueTuple<int, int, int>, double>();
        private const double KaznaBezLjudi = 300, KaznaMaloLjudi = 60;

        // Koliko je teško naći mašinovođu za taj voz i seriju u tom satu, bez obzira na to da li je već negde raspoređen.
        private double BezLjudi(int i, int l, PutVoza put, DateTime od)
        {
            if (posada == null) return 0;
            double c;
            int sat = (int)(od - u.Sada).TotalHours;
            var kljuc = ValueTuple.Create(i, serijaI[l], sat);
            if (bezLjudi.TryGetValue(kljuc, out c)) return c;
            int n = posada.MoguOkvirno(lokomotive[l].Serija, put.Deonice, od, od.AddMinutes(put.Trajanje.Minuta));
            return bezLjudi[kljuc] = n == 0 ? KaznaBezLjudi : KaznaMaloLjudi / n;
        }

        private double Umetanje(int i, int l, List<Voznja> red, out DateTime kada)
        {
            kada = u.Sada;
            PrevozPosla x = prevozi[i];
            Opcija o = OpcijaZa(celi[i], x.OdID.Value, x.DoID.Value, lokomotive[l].Serija, null);
            if (!Moze(o)) return double.MaxValue;
            double naj = double.MaxValue, stalno = p.TezinaDizelPodMrezom * PodMrezom(lokomotive[l].Serija, o.Put.Deonice) + (o.ImaMasinovodju ? 0 : p.TezinaBezMasinovodje);
            DateTime spremna = x.RaspolozivOd ?? u.Sada;
            for (int m = 0; m <= red.Count; m++)
            {
                int gde = m == 0 ? lokomotive[l].StanicaID.Value : prevozi[red[m - 1].I].DoID.Value;
                DateTime slobodna = m == 0 ? u.Sada : red[m - 1].Do;
                double doKola = KmIzmedju(gde, x.OdID.Value), dalje = m == red.Count ? 0 : KmIzmedju(x.DoID.Value, prevozi[red[m].I].OdID.Value) - KmIzmedju(gde, prevozi[red[m].I].OdID.Value);
                if (doKola > (double)maxRezi) continue;
                DateTime od = slobodna.AddHours(doKola / (double)p.BrzinaRezi);
                if (od < spremna) od = spremna;
                // Voz sme da sačeka smenu ili bližeg čoveka: probaju se i kasniji polasci.
                for (int h = 0; h <= p.MaxCekanjeH && od < kraj; h += 2, od = od.AddHours(2))
                {
                    double ljudstvo = BezLjudi(i, l, o.Put, od);
                    DateTime doV = od.AddMinutes(o.Put.Trajanje.Minuta + p.PauzaMin);
                    double kasni = m == red.Count ? 0 : Math.Max(0, (doV - red[m].Od).TotalHours) * (red.Count - m);
                    double c = p.TezinaRezi * (doKola + dalje) + p.TezinaKasnjenje * ((od - spremna).TotalHours + kasni) + stalno + ljudstvo;
                    if (c < naj) { naj = c; kada = od; }
                    if (ljudstvo < KaznaBezLjudi) break;
                }
            }
            return naj;
        }

        private const int Izbacivanja = 5, Vracanja = 3, NajviseZabrana = 12;

        private Genom Promeni(Resenje r, DateTime? odVremena, double[] tezine, out int izbor)
        {
            Genom g = r.G.Kopija();
            izbor = Tocak(tezine);
            List<int> ne = Enumerable.Range(0, prevozi.Count).Where(i => !r.Isplaniran[i] && Moguc(r, i) && (prevozi[i].RaspolozivOd ?? u.Sada) < kraj).ToList();
            if (izbor == Izbacivanja * Vracanja) { Pomak(g, r, ne); return g; }
            List<Voznja> v = Voznje(r).Where(q => !odVremena.HasValue || q.Od >= odVremena.Value).ToList();
            List<int> van = Izbaci(izbor / Vracanja, v, ne, 5 + slucaj.Next(11));
            for (int k = slucaj.Next(4); k > 0 && ne.Count > 0; k--) van.Add(ne[slucaj.Next(ne.Count)]);
            van = van.Distinct().ToList();
            foreach (int i in van)
            {
                g.Rezervacija[i] = -1;
                g.Izostavljen[i] = false;
                g.Vozaci[i] = null;
                if (ljudi != null && slucaj.NextDouble() < 0.3) g.Vozaci[i] = new[] { ljudi.Svi[slucaj.Next(ljudi.Svi.Count)].Sifra };
                if (!r.Isplaniran[i] && slucaj.NextDouble() < 0.3) Povisi(g, i);
            }
            Vrati(g, v, van, izbor % Vracanja);
            return g;
        }

        private int Tocak(double[] tezine)
        {
            double t = slucaj.NextDouble() * tezine.Sum();
            for (int i = 0; i < tezine.Length; i++) { t -= tezine[i]; if (t <= 0) return i; }
            return tezine.Length - 1;
        }

        // Mala promena jednog posla ili lokomotive.
        private void Pomak(Genom g, Resenje r, List<int> ne)
        {
            int n = prevozi.Count;
            int a = ne.Count > 0 && slucaj.NextDouble() < 0.4 ? ne[slucaj.Next(ne.Count)] : slucaj.Next(n), b = slucaj.Next(n);
            g.Izostavljen[a] = false;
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
                case 4: // redosled lokomotiva u istoj stanici
                    int c = slucaj.Next(lokomotive.Count), d = slucaj.Next(lokomotive.Count);
                    double s = g.RedLok[c]; g.RedLok[c] = g.RedLok[d]; g.RedLok[d] = s;
                    break;
                case 5: // promena lokomotive na kraju kontaktne mreže
                    if (!Prelom(a).HasValue) { g.Rezervacija[a] = -1; break; }
                    List<KeyValuePair<bool, int>> drugi = Nacini(a).Where(w => w.Key != g.Predaja[a]).ToList();
                    if (drugi.Count > 0) { g.Predaja[a] = drugi[0].Key; g.Nacin[a] = drugi[0].Value; }
                    break;
                case 6: // drugi mašinovođa
                    g.Vozaci[a] = ljudi == null || g.Vozaci[a] != null ? null : new[] { ljudi.Svi[slucaj.Next(ljudi.Svi.Count)].Sifra };
                    break;
                case 7: // drugo mesto smene
                    g.MestoSmene[a] = g.MestoSmene[a] > 0 ? 0 : 1 + slucaj.Next(3);
                    break;
                default: // druga lokomotiva ili deljenje, samo za posao koji niko nije uzeo
                    if (ne.Contains(a)) Povisi(g, a);
                    else g.Rezervacija[a] = -1;
                    break;
            }
        }

        private void Povisi(Genom g, int i)
        {
            g.Rezervacija[i] = -1;
            List<KeyValuePair<bool, int>> l = Nacini(i);
            int k = l.IndexOf(new KeyValuePair<bool, int>(g.Predaja[i], g.Nacin[i])) + 1;
            if (k < l.Count) { g.Predaja[i] = l[k].Key; g.Nacin[i] = l[k].Value; }
            else { g.Predaja[i] = l.Count > 0 && l[0].Key; g.Nacin[i] = 1; }
        }

        // ---- tok računa ---------------------------------------------------------------------------------------------------

        // Simulirano kaljenje; težine postupaka se prilagođavaju prema tome koliko su doneli.
        private Resenje Trazi(Resenje naj, int koraka, DateTime? odVremena, Func<bool> stani, Action<int, Resenje> javi, double toplina = 60)
        {
            Resenje tek = naj;
            double[] tezine = Enumerable.Repeat(1.0, Izbacivanja * Vracanja).Concat(new[] { 4.0 }).ToArray(), zbir = new double[tezine.Length];
            var puta = new int[tezine.Length];
            for (int i = 0; i < koraka && prevozi.Count > 0; i++, Iteracija++)
            {
                if ((i & 7) == 0 && stani()) break;
                if (i % 50 == 0) javi(i, naj);
                int izbor;
                Resenje novo = Dekodiraj(Promeni(tek, odVremena, tezine, out izbor));
                double temperatura = toplina * Math.Pow(0.02, (double)i / koraka), nagrada = 0;
                Prevezi(tek);
                double cTek = Cilj(tek), prag = cTek - temperatura * Math.Log(1 - slucaj.NextDouble());
                if (Cilj(novo) < prag) Prevezi(novo);
                double cNovo = Cilj(novo);
                if (cNovo < cTek - 1e-6) nagrada = 3;
                if (cNovo < prag) { tek = novo; nagrada = Math.Max(nagrada, 1); }
                if (Bolje(novo, naj)) { naj = novo; nagrada = 6; }
                puta[izbor]++;
                zbir[izbor] += nagrada;
                if (i % 40 == 39)
                    for (int k = 0; k < tezine.Length; k++)
                    {
                        if (puta[k] > 0) tezine[k] = Math.Max(k == tezine.Length - 1 ? 1 : 0.2, 0.6 * tezine[k] + 0.4 * zbir[k] / puta[k]);
                        puta[k] = 0;
                        zbir[k] = 0;
                    }
                if (koraka >= 100 && i % 100 == 99) { naj = Smene(naj); tek = naj; }
            }
            return Smene(naj);
        }

        // Smene mašinovođa za gotov raspored lokomotiva, pa nov raspored sa istim ljudima: oslobođeni čovek može da pokrije još neki voz.
        private Resenje Smene(Resenje r)
        {
            if (posada == null) return r;
            var z = r.Zadaci.Select(q => q.Plitka()).ToList();
            if (!smene.Poboljsaj(z)) return r;
            var sa = new Resenje { G = r.G.Kopija(), Zadaci = z, Isplaniran = r.Isplaniran, Loks = r.Loks, Posada = r.Posada };
            Oceni(sa);
            for (int i = 0; i < prevozi.Count; i++)
            {
                int[] v = z.Where(q => q.Poslovi.Any(j => j.Kljuc == prevozi[i].Kljuc)).OrderBy(q => q.Polazak).SelectMany(q => q.Lokomotive).Where(q => q.Vozac.HasValue).Select(q => q.Vozac.Value).Distinct().ToArray();
                sa.G.Vozaci[i] = v.Length == 0 ? null : v;
            }
            Resenje novo = Dekodiraj(sa.G);
            if (!Bolje(sa, r)) sa = r;
            return Bolje(novo, sa) ? novo : sa;
        }

        // Račun ide u fazama: lanci prvo traže svaki za sebe, pa svi nastavljaju od najboljeg. Granice faza su po broju koraka, a ne po
        // vremenu, pa isti ulaz daje isti plan.
        // Rana razmena je u merenjima samo smanjivala raznolikost, pa je jedna, u poslednjoj četvrtini.
        private const double Zajedno = 0.25, ToplinaZajedno = 30;
        private Func<bool> stani;
        private Action<int, Resenje> javi;
        private int gotovo, ukupno;
        internal Resenje Najbolje { get; private set; }

        internal PlanTmp Napravi(Func<bool> prekini, Action<int, string> napredak, DateTime pocetakRacuna)
        {
            Pocni(prekini, napredak, pocetakRacuna);
            Nastavi(Najbolje);
            return Zavrsi();
        }

        // Najbolja rešenja svih lanaca, od najboljeg.
        internal static List<Resenje> Poredaj(IEnumerable<TmpAlgoritam> lanci)
        {
            var r = new List<Resenje>();
            foreach (Resenje x in lanci.Select(a => a.Najbolje).Where(x => x != null)) { int i = r.FindIndex(y => BoljeBez(x, y)); if (i < 0) r.Add(x); else r.Insert(i, x); }
            return r;
        }

        internal void Nastavi(Resenje od)
        {
            if (od == null) return;
            int koraka = (int)(ukupno * Zajedno);
            Najbolje = Trazi(od, koraka, null, stani, javi, ToplinaZajedno);
            gotovo += koraka;
            Prevezi(Najbolje);
        }

        // Ostatak granice računa je za ostalo osoblje, prevoz i proveru, a uz IZBOR_SMENA = 1 i za izbor celih smena.
        private double ZaRaspored { get { return u.Parametri.NovIzborSmena ? 0.65 : 0.8; } }
        internal void Pocni(Func<bool> prekini, Action<int, string> napredak, DateTime pocetakRacuna)
        {
            slucaj = new Random(Seme + 100 * lanac);
            kraj = u.Kraj;
            if (lokomotive.Count == 0) return;
            stani = () => (prekini != null && prekini()) || (DateTime.Now - pocetakRacuna).TotalSeconds > p.RacunMaxS * ZaRaspored;
            if (napredak != null) napredak(5, "Rute i masa…");
            Pripremi(prekini);
            if (napredak != null) napredak(20, "Početno rešenje…");
            // Preko 24 h neparni lanci rešavaju deo po deo perioda (6 h, uz preklapanje 3 h), pa ceo; ostali odmah ceo.
            bool deo = lanac % 2 == 1 && p.HorizontH > 24;
            ukupno = prevozi.Count <= MaliZadatak ? KorakaMalih : Koraka;
            javi = (i, r) => { if (napredak != null) napredak(Math.Min(90, 20 + 70 * (gotovo + i) / ukupno), "Raspored i smene: " + r.Broj + " prevoza, reži " + r.ReziKm.ToString("0") + " km"); };
            Resenje naj;
            if (deo)
            {
                kraj = u.Sada.AddHours(DeoH);
                naj = Dekodiraj(Pocetni());
                for (double h = DeoH; ; h += KorakDelaH)
                {
                    naj = Trazi(naj, KorakaDela, h > DeoH ? u.Sada.AddHours(h - DeoH) : (DateTime?)null, stani, javi);
                    gotovo += KorakaDela;
                    kraj = h + KorakDelaH >= p.HorizontH ? u.Kraj : u.Sada.AddHours(h + KorakDelaH);
                    naj = Dekodiraj(naj.G.Kopija());
                    if (kraj == u.Kraj) break;
                }
            }
            else
            {
                int koraka = (int)(ukupno * (1 - Zajedno));
                naj = Trazi(Dekodiraj(Pocetni()), koraka, null, stani, javi);
                gotovo += koraka;
            }
            kraj = u.Kraj;
            Prevezi(naj);
            Najbolje = naj;
        }

        // Plan ovog lanca i, kad je drugačiji, plan u kome se više mašinovođa vraća kući; između njih bira TmpPlaner posle svih provera.
        internal PlanTmp Zavrsi() { return Planovi()[0]; }

        internal List<PlanTmp> Planovi()
        {
            if (Najbolje == null) return new List<PlanTmp> { UPlan(null) };
            Resenje naj = Smene(Popravi(Najbolje.Kopija(), stani));
            Prevezi(naj);
            // Mašinovođa do koga ili od koga nema prevoza ne sme da ostane na lokomotivi: taj put mu se zabranjuje i raspored se pravi ponovo.
            for (int krug = 0; krug < NajviseZabrana && naj.BezDolaska > 0; krug++)
            {
                foreach (ValueTuple<int, int, int> x in naj.NemaPrevoza) posada.NemaPrevoza.Add(x);
                naj = Smene(Dekodiraj(naj.G.Kopija()));
                Prevezi(naj);
            }
            Resenje vraceni = VratiLjude(naj);
            var l = new List<PlanTmp>();
            if (vraceni != naj) l.Add(UPlan(Dopisi(vraceni)));
            if (posada != null) posada.Zabrane.Clear();
            l.Insert(0, UPlan(Dopisi(naj)));
            return l;
        }

        private PlanTmp UPlan(Resenje naj)
        {
            var plan = new PlanTmp { Izvor = u.Izvor, Od = u.Sada, Do = u.Kraj, DanaUnazad = p.PeriodDana, Lokomotive = u.Lokomotive };
            if (naj == null) return plan;
            plan.Zadaci = naj.Zadaci.OrderBy(z => z.Polazak).ThenBy(z => z.Dolazak).ThenBy(z => z.OdID).ToList();
            Spoji(plan.Zadaci);
            Dopuni(plan, naj);
            plan.Problemi.AddRange(Neisplanirani(naj));
            plan.Mere = new MerePlana
            {
                Prevoza = u.Prevozi.Count, Isplanirano = naj.Broj, ReziKm = naj.ReziKm, VozKm = naj.VozKm, KasnjenjeH = naj.KasnjenjeH, Ocena = naj.Ocena, Iteracija = Iteracija, NaPoziv = naj.NaPoziv, Smenjivanja = naj.Smenjivanja,
                BezDolaska = naj.BezDolaska, BezPovratka = naj.BezPovratka, Automobila = naj.Automobila, AutoKm = naj.AutoKm, SvojAuto = naj.SvojAuto,
                Lokomotiva = plan.Zadaci.Where(z => z.Voznja).SelectMany(z => z.Lokomotive).Select(l => l.LokomotivaID).Distinct().Count()
            };
            plan.Numerisi();
            return plan;
        }

        private const int NajviseVracanja = 6, NajviseProba = 24;

        // Mašinovođa koji na kraju smene nema povratak (dorada v7): proba se da siđe ranije, da taj deo vozi drugi ili da voz vuče druga
        // lokomotiva. Ostaje samo ono što je po istom poretku bolje, pa se voz zbog povratka nikad ne izbacuje.
        private Resenje VratiLjude(Resenje naj)
        {
            if (posada == null || prevoz == null) return naj;
            int proba = 0;
            for (int krug = 0; krug < NajviseVracanja && naj.Ostaju.Count > 0; krug++)
            {
                Resenje bolje = null;
                foreach (int sifra in naj.Ostaju.Distinct().ToList())
                {
                    foreach (ZabranaVoznje x in ZabranaVoznje.Skrati(naj.Zadaci, sifra).ToList())
                    {
                        if (bolje != null || stani() || proba++ >= NajviseProba) break;
                        posada.Zabrane.Add(x);
                        Resenje novo = Smene(Dekodiraj(naj.G.Kopija()));
                        if (Bolje(novo, naj)) bolje = novo; else posada.Zabrane.Remove(x);
                    }
                    ZadatakPlana zadnji = naj.Zadaci.Where(z => z.Vrsta == VrstaZadatka.Prevoz && z.Lokomotive.Any(q => q.Vozac == sifra)).OrderBy(z => z.Polazak).LastOrDefault();
                    int voz = zadnji == null ? -1 : prevozi.FindIndex(q => zadnji.Poslovi.Any(j => j.Kljuc == q.Kljuc));
                    for (int l = 0; l < lokomotive.Count && voz >= 0 && bolje == null && !stani() && proba < NajviseProba; l++)
                    {
                        if (zadnji.Uloga(lokomotive[l].ID) != null) continue;
                        proba++;
                        Genom g = naj.G.Kopija();
                        g.Rezervacija[voz] = l;
                        g.Vozaci[voz] = null;
                        Resenje novo = Smene(Dekodiraj(g));
                        if (Bolje(novo, naj)) bolje = novo;
                    }
                    if (bolje != null) break;
                }
                if (bolje == null) break;
                naj = bolje;
            }
            return naj;
        }

        // Vozovi koji čekaju, a na kraju računa za njih postoji slobodna lokomotiva i slobodan čovek: dopisuju se posle poslednjeg zadatka lokomotive.
        private Resenje Dopisi(Resenje r)
        {
            if (posada == null) return r;
            Osvezi(r);
            for (bool promena = true; promena;)
            {
                promena = false;
                for (int i = 0; i < prevozi.Count; i++)
                {
                    DateTime? spremna = r.Isplaniran[i] || !Moguc(r, i) ? null : Spremno(r, i);
                    if (!spremna.HasValue || spremna.Value >= kraj) continue;
                    foreach (Tuple<double, StanjeLok[], List<Noga>> x in Kandidati(i, r, spremna.Value))
                    {
                        TmpPosada.Ishod q = posada.Pokrij(x.Item3, r.Posada, null);
                        if (q == null || !Odgovara(q.Zadaci, x.Item2)) continue;
                        var n = new Resenje { G = r.G.Kopija(), Zadaci = r.Zadaci.Concat(q.Zadaci).ToList(), Isplaniran = (bool[])r.Isplaniran.Clone(), Loks = r.Loks };
                        n.Isplaniran[i] = true;
                        if (posada.Sve(n.Zadaci) == null) continue;
                        Oceni(n);
                        if (!Bolje(n, r)) continue;
                        Osvezi(n);
                        r = n;
                        promena = true;
                        break;
                    }
                }
            }
            return r;
        }

        // Gde su lokomotive i ljudi na kraju, iz samih zadataka.
        private void Osvezi(Resenje r)
        {
            r.Posada = posada.Stanje(r.Zadaci);
            r.Loks = r.Loks.Select(x =>
            {
                ZadatakPlana zadnji = r.Zadaci.Where(z => z.Uloga(x.L.ID) != null).OrderBy(z => z.Dolazak).LastOrDefault();
                return new StanjeLok { I = x.I, SerijaI = x.SerijaI, Kl = x.Kl, L = x.L, SamoFiksni = x.SamoFiksni, St = zadnji == null ? x.L.StanicaID.Value : zadnji.DoID, T = r.Posada.Slobodna[x.I], VanStanice = zadnji == null && x.VanStanice };
            }).ToList();
        }

        // Najbolji raspored među svim redosledima i dodelama lokomotiva: samo za male primere, da se proveri pretraga.
        internal double Potpuna(out MerePlana mere)
        {
            Genom g = Pocetni();
            Resenje naj = Dekodiraj(g.Kopija());
            int n = prevozi.Count, m = lokomotive.Count + 1, dodela = (int)Math.Pow(m, n);
            foreach (List<int> red in Redosledi(Enumerable.Range(0, n).ToList()))
                for (int k = 0; k < dodela; k++)
                {
                    Genom x = g.Kopija();
                    for (int i = 0, q = k; i < n; i++, q /= m) { x.Prioritet[red[i]] = i; x.Rezervacija[i] = q % m - 1; }
                    Resenje r = Dekodiraj(x);
                    if (Bolje(r, naj)) naj = r;
                }
            mere = new MerePlana { Isplanirano = naj.Broj, NaPoziv = naj.NaPoziv, Smenjivanja = naj.Smenjivanja, Ocena = naj.Ocena };
            return naj.Ocena;
        }

        private static IEnumerable<List<int>> Redosledi(List<int> l)
        {
            if (l.Count < 2) return new[] { l };
            return l.SelectMany(x => Redosledi(l.Where(y => y != x).ToList()).Select(r => new[] { x }.Concat(r).ToList()));
        }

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

        // Poslovi koje niko nije uzeo: proba se svaki način vuče (jedna, predaja, dve, deljenje), a uzima se najbolji.
        private Resenje Popravi(Resenje r, Func<bool> stani)
        {
            int proba = 0;
            for (int i = 0; i < prevozi.Count; i++)
            {
                if (r.Isplaniran[i] || !Moguc(r, i) || (prevozi[i].RaspolozivOd ?? u.Sada) >= kraj) continue;
                Resenje naj = r;
                List<KeyValuePair<bool, int>> l = Nacini(i);
                // Jednostavniji način ima prednost: čim ovaj prevoz uđe u plan, složeniji se ne probaju.
                for (int k = 0; k < l.Count && !naj.Isplaniran[i]; k++)
                {
                    if (stani() || (posada != null && ++proba > NajvisePopravki)) return naj;
                    Genom g = r.G.Kopija();
                    g.Rezervacija[i] = -1;
                    g.Predaja[i] = l[k].Key;
                    g.Nacin[i] = l[k].Value;
                    g.Prioritet[i] = g.Prioritet.Min() - 1;
                    g.Izostavljen[i] = false;
                    Resenje n = Dekodiraj(g);
                    if (Bolje(n, naj)) naj = n;
                }
                r = naj;
            }
            return r;
        }
    }
}
