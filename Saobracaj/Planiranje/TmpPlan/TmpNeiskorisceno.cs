using System;
using System.Collections.Generic;
using System.Linq;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.TmpPlan
{
    // Šta sprečava voz da dobije mašinovođu; Algoritam = slobodan čovek postoji i može.
    internal static class KociVoz
    {
        internal const string Znanje = "znanje", Smene = "raspored smena", Zauzeti = "ljudi na drugim vozovima", Prevoz = "prevoz", Algoritam = "algoritam";
    }

    internal sealed class CovekBezPosla
    {
        internal RadnikTmp R;
        internal string Razlog;
    }

    internal sealed class VozKojiCeka
    {
        internal string Izvor, Broj;
        internal int JobID, Grupa, LokomotivaID, Provereno, Dalje;
        internal string Sta;
        internal Dictionary<string, int> Otpada = new Dictionary<string, int>();        // razlog – koliko ljudi
        internal Dictionary<string, int> SamoTo = new Dictionary<string, int>();        // kad bi se uklonio samo taj razlog, koliko bi ljudi moglo
        internal List<string> Otvara = new List<string>();                              // KociVoz: šta bi samo po sebi pustilo voz
        internal bool Moze { get { return Otvara.Contains(KociVoz.Algoritam); } }
    }

    internal sealed class Neiskorisceno
    {
        internal List<CovekBezPosla> Ljudi = new List<CovekBezPosla>();
        internal List<VozKojiCeka> Vozovi = new List<VozKojiCeka>();
    }

    // Dorada v4, odeljak 7. Gleda gotov plan, nezavisno od pretrage: za svaki voz koji čeka i svakog čoveka u krugu skuplja SVE što ga
    // sprečava, pa se vidi i koji razlog je jedini. Voz se računa sa predloženom lokomotivom posle njenog poslednjeg zadatka.
    internal sealed class TmpNeiskorisceno
    {
        internal const string BezPosla = "mašinovođa bez posla", ZastoCeka = "zašto voz čeka mašinovođu", Zbirno = "šta koči vozove";
        private const string Serija = "ne zna seriju", Pruga = "ne zna prugu", Odsutan = "odsutan", NemaSmenu = "nema smenu u to vreme", Istice = "smena mu ističe", Zauzet = "ima drugi posao", Odmor = "nema odmor", NemaPrevoza = "nema prevoza", ImaRedovnog = "lokomotiva već ima redovnog u toj smeni";

        private sealed class Voz
        {
            internal VozKojiCeka V;
            internal PutVoza Rezi, Put;
            internal SerijaLok Serija;
            internal int Lok, Od;                       // lokomotiva i gde stoji
            internal DateTime Najranije, Najkasnije;    // polazak lokomotive
            internal int Ljudi = 1;                     // dve lokomotive traže dvoje
            internal DateTime PutOd;                    // najraniji polazak sa kolima, i posle zatvora na putu
            internal int Minuta { get { return Put.Trajanje.Minuta + (int)(PutOd - Najranije).TotalMinutes; } }
            internal List<DeonicaRute> Deonice { get { return Rezi == null ? Put.Deonice : Rezi.Deonice.Concat(Put.Deonice).ToList(); } }
            
        }

        private readonly PlanTmp plan;
        private readonly UlazPlana u;
        private readonly TmpMreza mreza;
        private readonly TmpLjudi ljudi;
        private readonly TmpPosada posada;
        private readonly TmpPrevoz prevoz;
        private readonly List<ZadatakPlana> zadaci;

        private TmpNeiskorisceno(PlanTmp p, UlazPlana ulaz, TmpMreza m, TmpLjudi l)
        {
            plan = p;
            u = ulaz;
            mreza = m;
            ljudi = l;
            posada = new TmpPosada(ulaz, m, l, p.Lokomotive);
            prevoz = new TmpPrevoz(ulaz, p.Automobili, ulaz.SviKrenuli);
            // Mašinovođe su u gotovom planu u redovima osoblja.
            zadaci = p.Zadaci.Where(z => !z.Stajanje).Select(z =>
            {
                ZadatakPlana k = z.Plitka();
                k.Lokomotive = z.Lokomotive.Select(q => new LokNaZadatku { LokomotivaID = q.LokomotivaID, Uloga = q.Uloga, Vozac = p.Osoblje.Where(o => o.ZadatakRB == z.RB && o.Uloga == PonudaOsoblja.UlogaMasinovodja && (o.LokomotivaID ?? q.LokomotivaID) == q.LokomotivaID).Select(o => o.DeSifra).FirstOrDefault() }).ToList();
                return k;
            }).ToList();
        }

        internal static Neiskorisceno Nadji(PlanTmp plan, UlazPlana u, TmpMreza mreza, TmpLjudi ljudi) { return new TmpNeiskorisceno(plan, u, mreza, ljudi).Nadji(); }

        private Neiskorisceno Nadji()
        {
            var r = new Neiskorisceno();
            List<Voz> vozovi = plan.Problemi.Where(q => q.Vrsta == VrstaProblema.Neisplaniran && q.Razlog == RazlogNeisplaniranog.CekaMasinovodju && q.LokomotivaID.HasValue && q.JobID.HasValue).Select(Pripremi).Where(q => q != null).ToList();
            var prepreke = new Dictionary<ValueTuple<int, Voz>, HashSet<string>>();
            foreach (Voz v in vozovi)
            {
                foreach (Covek c in ljudi.Svi)
                {
                    List<HashSet<string>> po = Prepreke(c, v);
                    if (po == null) { v.V.Dalje++; continue; }
                    v.V.Provereno++;
                    HashSet<string> naj = po.OrderBy(q => q.Count).First();
                    prepreke[ValueTuple.Create(c.I, v)] = naj;
                    foreach (string x in naj) Dodaj(v.V.Otpada, x);
                    foreach (string x in po.Where(q => q.Count == 1).Select(q => q.First()).Distinct()) Dodaj(v.V.SamoTo, x);
                    foreach (string g in po.Where(q => q.Select(Grupa).Distinct().Count() < 2).Select(q => q.Count == 0 ? KociVoz.Algoritam : Grupa(q.First())).Distinct()) Dodaj(broj, v, g);
                }
                foreach (string g in new[] { KociVoz.Znanje, KociVoz.Smene, KociVoz.Zauzeti, KociVoz.Prevoz, KociVoz.Algoritam })
                {
                    int n, slobodni;
                    if (!broj.TryGetValue(ValueTuple.Create(v, g), out n)) continue;
                    broj.TryGetValue(ValueTuple.Create(v, KociVoz.Algoritam), out slobodni);
                    if (n + (g == KociVoz.Algoritam ? 0 : slobodni) >= v.Ljudi) v.V.Otvara.Add(g);
                }
                r.Vozovi.Add(v.V);
            }
            foreach (Covek c in ljudi.Svi)
            {
                if (plan.Osoblje.Any(m => m.DeSifra == c.Sifra)) continue;
                RadnikTmp s = c.Smene.FirstOrDefault(q => q.Do > u.Sada && q.Od < u.Kraj);
                if (s != null) r.Ljudi.Add(new CovekBezPosla { R = s, Razlog = ZastoBezPosla(c, s, vozovi, prepreke) });
            }
            return r;
        }

        private readonly Dictionary<ValueTuple<Voz, string>, int> broj = new Dictionary<ValueTuple<Voz, string>, int>();
        private static void Dodaj(Dictionary<ValueTuple<Voz, string>, int> d, Voz v, string g) { int n; d.TryGetValue(ValueTuple.Create(v, g), out n); d[ValueTuple.Create(v, g)] = n + 1; }
        private static void Dodaj(Dictionary<string, int> d, string x) { int n; d.TryGetValue(x, out n); d[x] = n + 1; }

        private static string Grupa(string razlog) { return razlog == Serija || razlog == Pruga ? KociVoz.Znanje : razlog == NemaPrevoza ? KociVoz.Prevoz : razlog == Zauzet || razlog == ImaRedovnog ? KociVoz.Zauzeti : KociVoz.Smene; }

        private Voz Pripremi(ProblemPlana x)
        {
            PrevozPosla p = u.Prevozi.FirstOrDefault(q => q.JobID == x.JobID && q.Izvor == x.Izvor && q.Grupa == x.Grupa);
            LokomotivaPlana lok = plan.Lok(x.LokomotivaID.Value);
            if (p == null || lok == null || lok.Serija == null || !p.OdID.HasValue || !p.DoID.HasValue || !lok.StanicaID.HasValue) return null;
            KlasaVoza kl = KlasaVoza.Za(lok.Serija);
            var v = new Voz { Lok = lok.ID, Serija = lok.Serija, Od = lok.StanicaID.Value, V = new VozKojiCeka { Izvor = p.Izvor, Broj = p.Broj, JobID = p.JobID, Grupa = p.Grupa, LokomotivaID = lok.ID, Sta = mreza.Naziv(p.OdID.Value) + " – " + mreza.Naziv(p.DoID.Value) } };
            if (x.Opis != null && x.Opis.StartsWith("Predložene", StringComparison.Ordinal)) v.Ljudi = 2;
            v.Put = mreza.Voz(p.OdID.Value, p.DoID.Value, kl, p.BrutoT, p.DuzinaM.HasValue ? p.DuzinaM + (lok.Serija.DuzinaM ?? 0) : null).FirstOrDefault();
            if (v.Put == null) return null;
            DateTime slobodna = u.Sada;
            ZadatakPlana zadnji = x.ZadatakRB.HasValue ? null : zadaci.Where(z => z.Uloga(lok.ID) != null).OrderByDescending(z => z.Dolazak).FirstOrDefault();
            if (zadnji != null) { v.Od = zadnji.DoID; slobodna = zadnji.SlobodnaOd(lok.ID); }
            if (v.Od != p.OdID.Value && !x.ZadatakRB.HasValue && (v.Rezi = mreza.Rezi(v.Od, p.OdID.Value, kl)) == null) return null;
            if (x.ZadatakRB.HasValue) v.Od = p.OdID.Value;
            DateTime spremna = p.RaspolozivOd.HasValue && p.RaspolozivOd.Value > u.Sada ? p.RaspolozivOd.Value : u.Sada;
            if (p.Grupa == 2)
            {
                ZadatakPlana g1 = zadaci.Where(z => z.Vrsta == VrstaZadatka.Prevoz && z.Poslovi.Any(j => j.JobID == p.JobID && j.Izvor == p.Izvor && j.Grupa == 1)).OrderByDescending(z => z.Dolazak).FirstOrDefault();
                if (g1 != null && g1.Dolazak.AddMinutes(u.Parametri.StajanjeKolaMin) > spremna) spremna = g1.Dolazak.AddMinutes(u.Parametri.StajanjeKolaMin);
            }
            if (spremna < u.Sada.AddMinutes(u.Parametri.PripremaNaPocetkuMin)) spremna = u.Sada.AddMinutes(u.Parametri.PripremaNaPocetkuMin);
            v.Najranije = spremna.AddMinutes(v.Rezi == null ? 0 : -v.Rezi.Trajanje.Minuta);
            if (v.Najranije < slobodna) v.Najranije = slobodna;
            // Zatvor na putu: obilazak ili kasniji polazak, kao u pretrazi. Kad ni toga nema, ostaje redovan put.
            DateTime polazi = v.Najranije;
            if (v.Rezi != null) { PutVoza q = mreza.UzZatvore(v.Rezi, kl, true, null, null, ref polazi, null); if (q != null) { v.Rezi = q; v.Najranije = polazi; } }
            v.PutOd = v.Najranije.AddMinutes(v.Rezi == null ? 0 : v.Rezi.Trajanje.Minuta);
            if (v.PutOd < spremna) v.PutOd = spremna;
            polazi = v.PutOd;
            PutVoza sa = mreza.UzZatvore(v.Put, kl, false, p.BrutoT, p.DuzinaM.HasValue ? p.DuzinaM + (lok.Serija.DuzinaM ?? 0) : null, ref polazi, null);
            if (sa != null) { v.Put = sa; v.PutOd = polazi; if (v.Rezi == null) v.Najranije = polazi; }
            v.Najkasnije = v.Najranije.AddHours(u.Parametri.MaxCekanjeH);
            DateTime granica = u.Kraj.AddMinutes(v.Rezi == null ? 0 : -v.Rezi.Trajanje.Minuta);
            if (v.Najkasnije > granica) v.Najkasnije = granica;
            return v;
        }

        // Za svaku smenu sve što čoveka sprečava da odveze voz; prazan skup = može. Null = OJ je dalje od najvećeg kruga.
        private List<HashSet<string>> Prepreke(Covek c, Voz v)
        {
            decimal krug = u.Parametri.Krugovi.Max();
            List<ZadatakPlana> njegovi = zadaci.Where(z => z.Lokomotive.Any(l => l.Vozac == c.Sifra)).OrderBy(z => z.Polazak).ToList();
            if (!(mreza.KmOsoblja(c.Smene[0].OJ.Value, v.Od) <= krug) && !njegovi.Any(z => mreza.KmOsoblja(z.DoID, v.Od) <= krug)) return null;
            var stalno = new HashSet<string>();
            string ne = TmpLjudi.Sposoban(c.Osoba, v.Najranije);
            if (ne != null) stalno.Add(ne);
            if (!ljudi.ZnaSeriju(c, v.Serija)) stalno.Add(Serija);
            if (!ZnaPut(c, v)) stalno.Add(Pruga);
            var r = new List<HashSet<string>>();
            foreach (RadnikTmp s in c.Smene.Where(q => q.Do > v.Najranije && q.Od <= v.Najkasnije)) r.Add(new HashSet<string>(stalno.Concat(USmeni(c, s, v, njegovi, stalno.Count == 0))));
            if (r.Count == 0) r.Add(new HashSet<string>(stalno) { NemaSmenu });
            return r;
        }

        private bool ZnaPut(Covek c, Voz v)
        {
            foreach (List<DeonicaRute> d in new[] { v.Rezi == null ? null : v.Rezi.Deonice, v.Put.Deonice })
                if (d != null && ljudi.ZnaDo(c, d, ljudi.Mesta(d), 0, null) < d.Count) return false;
            return true;
        }

        private IEnumerable<string> USmeni(Covek c, RadnikTmp s, Voz v, List<ZadatakPlana> njegovi, bool inaceMoze)
        {
            var r = new HashSet<string>();
            // Ko u ovoj smeni već ima posao može tek posle njega.
            DateTime pocinje = s.Redovni ? s.Od.AddMinutes(-u.Parametri.SmenaNajranijeMin) : s.Od;
            ZadatakPlana pre = njegovi.LastOrDefault(z => z.Polazak >= pocinje && z.Polazak < s.Do);
            DateTime t = pre == null ? mreza.StizeOsoblje(s.OJ.Value, v.Od, u.KreceIzOJ(s), true) : pre.DoID == v.Od ? pre.Dolazak.AddMinutes(u.Parametri.PrimopredajaMin) : mreza.StizeOsoblje(pre.DoID, v.Od, pre.Dolazak, true);
            if (t < v.Najranije) t = v.Najranije;
            DateTime kraj = s.Redovni ? s.Do : (pre == null ? t : njegovi.First(z => z.Polazak >= pocinje).Polazak).AddMinutes(mreza.Putevi != null && s.OJ != v.Od ? -u.Parametri.PrimopredajaMin : 0).AddHours(u.Parametri.MaxRadPozivH);
            if (t > v.Najkasnije) r.Add(pre == null ? NemaSmenu : Zauzet);
            else
            {
                if (t >= s.Do || t.AddMinutes(v.Minuta) > kraj.AddMinutes(u.Parametri.ProduzenjeSmeneMin)) r.Add(pre == null ? Istice : Zauzet);
                if (ljudi.Odsutan(c.Sifra, t, t.AddMinutes(v.Minuta))) r.Add(Odsutan);
                if (!ljudi.PraviloOdmoraVazi(s, t) || (pre == null && njegovi.Any(z => (z.Dolazak <= t && mreza.PosleOdmora(z.Dolazak, z.DoID, s.OJ.Value, v.Od, u.Osoblje.OdmorPosleSmeneH) > t) || (z.Polazak > t && (z.Polazak - t.AddMinutes(v.Minuta)).TotalHours < u.Osoblje.OdmorPosleSmeneH)))) r.Add(Odmor);
            }
            // Ista pravila kojima se služi pretraga, pa prevoz: samo za onoga koga ništa drugo ne sprečava.
            if (inaceMoze && r.Count == 0)
            {
                List<ZadatakPlana> novi = Zadaci(c, v, t);
                List<ZadatakPlana> svi = zadaci.Concat(novi).ToList();
                if (posada.Smene(c.Sifra, svi) == null) r.Add(pre == null ? Odmor : Zauzet);
                else if (posada.Sve(svi) == null) r.Add(ImaRedovnog);
                else if (prevoz.Radi && prevoz.Oceni(TmpPrevozPlana.Masinovodje(svi, u, ljudi), svi, null).Nema.Any(q => q.Item1 == c.Sifra)) r.Add(NemaPrevoza);
            }
            return r;
        }

        private List<ZadatakPlana> Zadaci(Covek c, Voz v, DateTime t)
        {
            var r = new List<ZadatakPlana>();
            foreach (PutVoza x in new[] { v.Rezi, v.Put })
            {
                if (x == null) continue;
                if (x == v.Put && t < v.PutOd) t = v.PutOd;
                var z = new ZadatakPlana { RB = 100000 + r.Count, Vrsta = x == v.Put ? VrstaZadatka.Prevoz : VrstaZadatka.Rezi, OdID = x.OdID, DoID = x.DoID, Polazak = t, Dolazak = t.AddMinutes(x.Trajanje.Minuta), Deonice = x.Deonice, Km = x.Km, Trajanje = x.Trajanje };
                z.Lokomotive.Add(new LokNaZadatku { LokomotivaID = v.Lok, Uloga = UlogaLok.Vucna, Vozac = c.Sifra });
                if (x == v.Put) z.Poslovi.Add(new JobNaZadatku { Izvor = v.V.Izvor, JobID = v.V.JobID, Grupa = v.V.Grupa });
                r.Add(z);
                t = z.Dolazak;
            }
            return r;
        }

        // ---- ljudi bez posla ----------------------------------------------------------------------------------------------

        private string ZastoBezPosla(Covek c, RadnikTmp s, List<Voz> vozovi, Dictionary<ValueTuple<int, Voz>, HashSet<string>> prepreke)
        {
            string ne = TmpLjudi.Sposoban(c.Osoba, s.Od > u.Sada ? s.Od : u.Sada);
            if (ne != null) return ne;
            if (ljudi.Odsutan(c.Sifra, s.Od > u.Sada ? s.Od : u.Sada, s.Do < u.Kraj ? s.Do : u.Kraj)) return Odsutan;
            var delovi = new List<string>();
            var ceka = vozovi.Where(v => prepreke.ContainsKey(ValueTuple.Create(c.I, v))).Select(v => new { V = v, P = prepreke[ValueTuple.Create(c.I, v)] }).ToList();
            var moze = ceka.Where(q => q.P.Count == 0).ToList();
            if (moze.Count > 0) return "slobodan je, a čeka ID " + string.Join(", ", moze.Select(q => q.V.V.Broj));
            // Uz voz koji mu je najbliži po uslovima piše tačno šta fali.
            if (ceka.Count > 0)
                delovi.Add("vozovi koji čekaju do 100 km (" + ceka.Count + "): " + string.Join("; ", ceka.GroupBy(q => string.Join(" i ", q.P.OrderBy(w => w, StringComparer.Ordinal).Select(w => Tacno(w, c, q.V)))).OrderBy(g => g.First().P.Count).ThenByDescending(g => g.Count()).Take(3)
                    .Select(g => g.Key + " (ID " + string.Join(", ", g.Select(q => q.V.V.Broj).Distinct()) + ")")));
            var uPlanu = new List<KeyValuePair<ZadatakPlana, string>>();
            foreach (ZadatakPlana z in zadaci.Where(q => q.Vrsta == VrstaZadatka.Prevoz && q.Polazak < s.Do && q.Dolazak > s.Od && mreza.KmOsoblja(s.OJ.Value, q.OdID) <= u.Parametri.Krugovi.Max()))
                foreach (int lok in z.Vucne) uPlanu.Add(new KeyValuePair<ZadatakPlana, string>(z, posada.ZastoNe(c, s, z, lok, zadaci)));
            var mogao = uPlanu.Where(q => q.Value == null || q.Value == ImaRedovnog).ToList();
            if (mogao.Count > 0) delovi.Add("za voz u planu (ID " + string.Join(", ", mogao.SelectMany(q => q.Key.Poslovi).Select(j => j.Broj).Distinct().Take(3)) + ") izabran je bolji kandidat");
            else if (uPlanu.Count > 0) delovi.Add("za vozove u planu do 100 km (" + uPlanu.Select(q => q.Key).Distinct().Count() + "): " + string.Join(", ", uPlanu.GroupBy(q => q.Value).OrderByDescending(g => g.Count()).Take(2).Select(g => g.Key)));
            return delovi.Count == 0 ? "nema posla do 100 km" : string.Join("; ", delovi);
        }

        private string Tacno(string razlog, Covek c, Voz v)
        {
            if (razlog == Serija) return Serija + " " + v.Serija.Oznaka;
            if (razlog != Pruga) return razlog;
            var r = new List<string>();
            foreach (List<DeonicaRute> d in new[] { v.Rezi == null ? null : v.Rezi.Deonice, v.Put.Deonice })
            {
                if (d == null) continue;
                int[] m = ljudi.Mesta(d);
                for (int i = 0; i < d.Count; i++)
                {
                    if (ljudi.ZnaDeonicu(c, d[i], m[i])) continue;
                    int j = i;
                    while (j < d.Count && !ljudi.ZnaDeonicu(c, d[j], m[j])) j++;
                    r.Add(mreza.Naziv(d[i].OdID) + " – " + mreza.Naziv(d[j - 1].DoID));
                    i = j;
                }
            }
            return Pruga + " " + string.Join(", ", r.Distinct().Take(2)) + (r.Distinct().Count() > 2 ? "…" : "");
        }

        // ---- upis u probleme plana ----------------------------------------------------------------------------------------

        internal static void Upisi(PlanTmp plan, UlazPlana u, TmpMreza mreza, TmpLjudi ljudi)
        {
            plan.Problemi.RemoveAll(x => x.Razlog == BezPosla || x.Razlog == ZastoCeka || x.Razlog == Zbirno);
            if (u.Osoblje == null) return;
            Neiskorisceno n = Nadji(plan, u, mreza, ljudi);
            if (n.Vozovi.Count > 0) plan.Problemi.Add(new ProblemPlana { Vrsta = VrstaProblema.Osoblje, Razlog = Zbirno, Opis = Zbir(n.Vozovi) });
            foreach (VozKojiCeka v in n.Vozovi) plan.Problemi.Add(new ProblemPlana { Vrsta = VrstaProblema.Osoblje, Razlog = ZastoCeka, Izvor = v.Izvor, JobID = v.JobID, Grupa = v.Grupa, LokomotivaID = v.LokomotivaID, Opis = Opis(v) });
            foreach (CovekBezPosla c in n.Ljudi.OrderBy(q => q.R.Redovni ? 0 : 1).ThenBy(q => q.R.Od).ThenBy(q => q.R.Osoba.DeSifra)) plan.Problemi.Add(new ProblemPlana { Vrsta = VrstaProblema.Osoblje, Razlog = BezPosla, Opis = Opis(c, mreza) });
        }

        internal static string Opis(CovekBezPosla c, TmpMreza mreza)
        {
            return c.R.Osoba.Naziv + " (OJ " + mreza.Naziv(c.R.OJ.Value) + ", " + IzvorOsobe.Naziv(c.R.Izvor) + " " + c.R.Od.ToString("dd.MM. HH:mm") + "–" + c.R.Do.ToString("dd.MM. HH:mm") + "): " + c.Razlog + ".";
        }

        internal static string Opis(VozKojiCeka v)
        {
            string s = v.Sta + ". Provereno " + v.Provereno + " ljudi do 100 km" + (v.Dalje > 0 ? " (još " + v.Dalje + " je dalje)" : "") + ": " + string.Join(", ", v.Otpada.OrderByDescending(q => q.Value).ThenBy(q => q.Key, StringComparer.Ordinal).Select(q => q.Key + " " + q.Value)) + ". ";
            if (v.Moze) return s + "Slobodan čovek postoji.";
            string samo = string.Join(", ", v.SamoTo.OrderByDescending(q => q.Value).ThenBy(q => q.Key, StringComparer.Ordinal).Select(q => q.Key + " (" + q.Value + ")"));
            return s + (samo.Length == 0 ? "Nijedan razlog sam ne bi pustio voz." : "Bez jednog razloga mogli bi: " + samo + ".");
        }

        internal static string Zbir(List<VozKojiCeka> l)
        {
            Func<string, int> n = g => l.Count(v => v.Otvara.Contains(g));
            return "Čeka " + l.Count + " vozova. Kad bi se uklonilo samo jedno, krenulo bi: znanje " + n(KociVoz.Znanje) + ", raspored smena " + n(KociVoz.Smene) + ", ljudi koji su na drugim vozovima " + n(KociVoz.Zauzeti) + ", prevoz " + n(KociVoz.Prevoz) + ". Tek više razloga zajedno: " + l.Count(v => v.Otvara.Count == 0)
                + ". Slobodan čovek koji može: " + n(KociVoz.Algoritam) + ". Isti čovek može da pusti više vozova, ali vozi samo jedan u isto vreme.";
        }
    }
}
