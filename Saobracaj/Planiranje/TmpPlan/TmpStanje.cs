using System;
using System.Collections.Generic;
using System.Linq;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.TmpPlan
{
    internal enum RadLokomotive { Stoji, Voz, Rezi, Manevra }
    internal enum RadCoveka { Ceka, Vozi, Radi, Putuje, Putnik, BezPrevoza, Slobodan }

    // Mesto u trenutku: stanica, ili tačka između Od i Do. Deo je pređeni deo puta između njih (0–1); VezaID je prazan za drum.
    internal struct MestoUTrenutku
    {
        internal int? OdID, DoID, VezaID;
        internal double Deo;
        internal int Deonica;               // redni broj deonice u zadatku
        internal bool Krece { get { return DoID.HasValue; } }
        internal static MestoUTrenutku U(int? stanica) { return new MestoUTrenutku { OdID = stanica }; }
    }

    internal sealed class StanjeLokomotive
    {
        internal int LokomotivaID;
        internal RadLokomotive Rad;
        internal bool PreveziSe;
        internal ZadatakPlana Zadatak;      // zadatak koji traje; null = stoji između zadataka
        internal ZadatakPlana Sledeci;
        internal DateTime? SledeceVreme;
        internal MestoUTrenutku Mesto;
        internal int? VozacID;
        internal string Vozac;
        internal bool BezVozaca;            // vožnja bez mašinovođe
    }

    internal sealed class StanjeCoveka
    {
        internal int DeSifra;
        internal string Osoba;
        internal RadCoveka Rad;
        internal DeoDana Deo;
        internal MestoUTrenutku Mesto;
    }

    internal sealed class StanjeAuta
    {
        internal int Kljuc;                 // službeni: ID vozila; svoj automobil: minus šifra vlasnika
        internal string Oznaka;
        internal VoznjaAuta Voznja;         // vožnja koja traje
        internal int Ljudi;
        internal MestoUTrenutku Mesto;
    }

    internal sealed class StanjeUTrenutku
    {
        internal DateTime Vreme;
        internal List<StanjeLokomotive> Lokomotive = new List<StanjeLokomotive>();
        internal List<StanjeCoveka> Ljudi = new List<StanjeCoveka>();
        internal List<StanjeAuta> Automobili = new List<StanjeAuta>();
    }

    // Jedan deo dana jednog čoveka: put, rad ili čekanje između njih.
    internal sealed class DeoDana
    {
        internal DateTime Od, Do;
        internal RadCoveka Rad;
        internal MestoOsoblja Mesto;        // rad na zadatku
        internal PutovanjeOsobe Put;
        internal int OdID, DoID;
        internal int? LokomotivaID;
        internal bool Dolazak { get { return Put != null && Put.Svrha == SvrhaPuta.Dolazak; } }
        internal bool Povratak { get { return Put != null && Put.Svrha == SvrhaPuta.Povratak; } }
    }

    internal sealed class SmenaCoveka
    {
        internal List<DeoDana> Delovi = new List<DeoDana>();
        internal DateTime Od { get { return Delovi[0].Od; } }
        internal DateTime Do { get { return Delovi.Max(d => d.Do); } }
        // Od dolaska u stanicu preuzimanja do kraja poslednjeg rada; bez podatka o dolasku od početka rada.
        internal DateTime Dosao
        {
            get
            {
                // Dolazak sa presedanjem ima dva dela i čekanje između njih.
                DeoDana d = Delovi[0].Dolazak ? Delovi.TakeWhile(x => x.Mesto == null).Last(x => x.Dolazak) : Delovi[0];
                return d.Dolazak && d.Rad != RadCoveka.BezPrevoza ? d.Do : d.Od;
            }
        }
        internal DateTime Zavrsio { get { return Delovi.Where(d => d.Mesto != null).Select(d => d.Do).DefaultIfEmpty(Do).Max(); } }
        internal double Sati { get { return Math.Max(0, (Zavrsio - Dosao).TotalHours); } }
    }

    internal sealed class CovekPlana
    {
        internal int DeSifra;
        internal string Osoba;
        internal int? OJStanicaID;
        internal bool Masinovodja;
        internal List<SmenaCoveka> Smene = new List<SmenaCoveka>();
        internal List<DeoDana> Delovi = new List<DeoDana>();
    }

    internal sealed class AutoUPlanu
    {
        internal int Kljuc;
        internal string Oznaka;
        internal int? PocetnaID;
        internal List<VoznjaAuta> Voznje = new List<VoznjaAuta>();
    }

    // Trenutak na vremenskoj osi na koji treba obratiti pažnju.
    internal sealed class OznakaPlana
    {
        internal DateTime Vreme;
        internal bool Crvena;               // stvaran problem; žuta je upozorenje
        internal string Tekst;
        internal int? ZadatakRB, LokomotivaID, DeSifra;
    }

    // Gde je u datom trenutku svaka lokomotiva, čovek i automobil i šta radi (dorada v6, 3.6). Bez baze i ekrana; plan se samo čita.
    // Mapa, vremenska traka i tabla koriste isti rezultat.
    internal sealed class TmpStanje
    {
        internal const double DugoCekanjeH = 2;
        private const double NovaSmenaH = 8;

        internal readonly PlanTmp Plan;
        internal readonly Dictionary<int, ZadatakPlana> Zadaci;
        internal readonly Dictionary<int, List<ZadatakPlana>> PoLokomotivi = new Dictionary<int, List<ZadatakPlana>>();
        internal readonly Dictionary<int, List<MestoOsoblja>> Posada = new Dictionary<int, List<MestoOsoblja>>();     // po lokomotivi, samo mašinovođe
        internal readonly List<CovekPlana> Ljudi = new List<CovekPlana>();
        internal readonly List<AutoUPlanu> Automobili = new List<AutoUPlanu>();
        internal readonly List<OznakaPlana> Oznake = new List<OznakaPlana>();
        internal readonly HashSet<int> BezMasinovodje = new HashSet<int>();     // RB vožnje
        internal readonly HashSet<int> Krsenja = new HashSet<int>();            // RB zadatka sa kršenjem iz provere
        // Verzije iz v1–v3 nemaju prevoz osoblja: dolazak i povratak su nepoznati, a ne „nema“.
        internal readonly bool ImaPrevoz;
        internal readonly DateTime Od, Do;
        private readonly Dictionary<int, DateTime[]> prolasci = new Dictionary<int, DateTime[]>();

        internal static StanjeUTrenutku Stanje(PlanTmp plan, DateTime vreme) { return new TmpStanje(plan).Stanje(vreme); }

        internal TmpStanje(PlanTmp plan, Func<int, string> naziv = null)
        {
            Plan = plan;
            naziv = naziv ?? (id => id.ToString());
            ImaPrevoz = plan.Putovanja.Count > 0;
            Zadaci = plan.Zadaci.GroupBy(z => z.RB).ToDictionary(g => g.Key, g => g.First());
            foreach (ZadatakPlana z in plan.Zadaci) if (z.Voznja) prolasci[z.RB] = Prolasci(z);
            foreach (int lok in plan.Lokomotive.Select(l => l.ID).Concat(plan.Zadaci.SelectMany(z => z.Lokomotive).Select(l => l.LokomotivaID)).Distinct())
            {
                PoLokomotivi[lok] = plan.ZaLok(lok).ToList();
                Posada[lok] = plan.Osoblje.Where(m => m.LokomotivaID == lok && m.DeSifra.HasValue && !m.Nedostaje && Vozac(m)).OrderBy(m => m.Od).ToList();
            }
            foreach (ZadatakPlana z in plan.Zadaci.Where(q => q.Voznja && q.OdID != q.DoID))
                if (z.Vucne.Any(l => !plan.Osoblje.Any(m => m.ZadatakRB == z.RB && m.LokomotivaID == l && m.DeSifra.HasValue && !m.Nedostaje && Vozac(m)))) BezMasinovodje.Add(z.RB);
            foreach (ProblemPlana p in plan.Problemi.Where(q => q.Vrsta == VrstaProblema.Krsenje && q.ZadatakRB.HasValue && !TmpRasporedTeksta.Upozorenje(q))) Krsenja.Add(p.ZadatakRB.Value);
            SloziLjude();
            SloziAutomobile();
            SloziOznake(naziv);
            Od = plan.Od;
            Do = new[] { plan.Do }.Concat(plan.Zadaci.Where(z => !z.Stajanje).Select(z => z.Dolazak)).Concat(plan.Putovanja.Select(q => q.Dolazak)).Max();
        }

        internal static bool Vozac(MestoOsoblja m) { return m.Uloga == PonudaOsoblja.UlogaMasinovodja || m.Uloga == PonudaOsoblja.UlogaMasinovodjaManevra; }

        // Vreme u svakoj stanici puta, srazmerno km, kao ZadatakPlana.Prolasci; ovde bez keša na zadatku, jer ga isti plan u isto vreme čita i forma.
        private static DateTime[] Prolasci(ZadatakPlana z)
        {
            var t = new DateTime[z.Deonice.Count + 1];
            double ukupno = z.Deonice.Sum(d => (double)d.Km), km = 0, min = (z.Dolazak - z.Polazak).TotalMinutes;
            t[0] = z.Polazak;
            for (int i = 0; i < z.Deonice.Count; i++)
            {
                km += (double)z.Deonice[i].Km;
                t[i + 1] = i == z.Deonice.Count - 1 || ukupno <= 0 ? z.Dolazak : z.Polazak.AddMinutes(min * km / ukupno);
            }
            return t;
        }

        internal DateTime[] Prolazi(ZadatakPlana z) { DateTime[] t; return prolasci.TryGetValue(z.RB, out t) ? t : new[] { z.Polazak }; }

        // ---------- priprema ----------

        private void SloziLjude()
        {
            foreach (int sifra in Plan.Osoblje.Where(m => m.DeSifra.HasValue && !m.Nedostaje).Select(m => m.DeSifra.Value).Concat(Plan.Putovanja.Select(q => q.DeSifra)).Distinct())
            {
                List<MestoOsoblja> mesta = Plan.Osoblje.Where(m => m.DeSifra == sifra && !m.Nedostaje).ToList();
                List<PutovanjeOsobe> put = Plan.Putovanja.Where(q => q.DeSifra == sifra).ToList();
                var c = new CovekPlana { DeSifra = sifra, Osoba = (mesta.Select(m => m.Osoba).Concat(put.Select(q => q.Osoba)).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? sifra.ToString()).Trim(),
                    OJStanicaID = mesta.Select(m => m.OJStanicaID).FirstOrDefault(x => x.HasValue), Masinovodja = mesta.Any(Vozac) };
                var delovi = new List<DeoDana>();
                foreach (PutovanjeOsobe x in put.Where(q => q.Nacin != NacinPuta.Tu))
                    delovi.Add(new DeoDana { Od = x.Polazak, Do = x.Dolazak < x.Polazak ? x.Polazak : x.Dolazak, Put = x, OdID = x.OdID, DoID = x.Nacin == NacinPuta.Nema ? x.OdID : x.DoID, LokomotivaID = x.LokomotivaID,
                        Rad = x.Nacin == NacinPuta.Nema ? RadCoveka.BezPrevoza : x.Nacin == NacinPuta.Voz ? RadCoveka.Putnik : RadCoveka.Putuje });
                foreach (MestoOsoblja m in mesta)
                {
                    ZadatakPlana z;
                    Zadaci.TryGetValue(m.ZadatakRB, out z);
                    delovi.Add(new DeoDana { Od = m.Od, Do = TmpPrikazPrevoza.Kraj(Plan, m), Mesto = m, OdID = m.StanicaOdID, DoID = m.StanicaDoID, LokomotivaID = m.LokomotivaID ?? (z == null ? null : z.Vucna), Rad = Vozac(m) && z != null && z.Voznja ? RadCoveka.Vozi : RadCoveka.Radi });
                }
                SmenaCoveka s = null;
                DateTime doV = DateTime.MinValue;
                int gde = 0;
                foreach (DeoDana d in delovi.OrderBy(q => q.Od).ThenBy(q => q.Do).ThenBy(q => q.Put == null ? 0 : 1))
                {
                    if (s == null || (d.Od - doV).TotalHours >= NovaSmenaH) { c.Smene.Add(s = new SmenaCoveka()); doV = d.Od; }
                    else if ((d.Od - doV).TotalMinutes >= 1) s.Delovi.Add(new DeoDana { Od = doV, Do = d.Od, Rad = RadCoveka.Ceka, OdID = gde, DoID = gde });
                    s.Delovi.Add(d);
                    if (d.Do >= doV) { doV = d.Do; gde = d.DoID; }
                }
                c.Delovi = c.Smene.SelectMany(q => q.Delovi).ToList();
                if (c.Delovi.Count > 0) Ljudi.Add(c);
            }
        }

        private static int KljucAuta(VoznjaAuta v) { return v.VoziloID ?? -(v.VlasnikID ?? v.RB); }

        private void SloziAutomobile()
        {
            foreach (var g in Plan.Voznje.Where(v => v.Mesta.Count > 0).GroupBy(KljucAuta))
            {
                AutoPlana a = g.Key > 0 ? Plan.Automobili.FirstOrDefault(q => q.ID == g.Key) : null;
                List<VoznjaAuta> v = g.OrderBy(q => q.Polazak).ToList();
                Automobili.Add(new AutoUPlanu { Kljuc = g.Key, Oznaka = a != null ? a.Registracija : v[0].Oznaka, PocetnaID = a != null && a.StanicaID.HasValue ? a.StanicaID : v[0].OdID, Voznje = v });
            }
            foreach (AutoPlana a in Plan.Automobili.Where(q => q.UPlanu && q.StanicaID.HasValue && Automobili.All(x => x.Kljuc != q.ID))) Automobili.Add(new AutoUPlanu { Kljuc = a.ID, Oznaka = a.Registracija, PocetnaID = a.StanicaID });
        }

        private void SloziOznake(Func<int, string> naziv)
        {
            Func<ZadatakPlana, string> lok = z => { LokomotivaPlana l = z.Vucna.HasValue ? Plan.Lok(z.Vucna.Value) : null; return (l == null ? "" : l.Oznaka + ", ") + naziv(z.OdID) + (z.DoID == z.OdID ? "" : " – " + naziv(z.DoID)); };
            foreach (ZadatakPlana z in Plan.Zadaci)
            {
                if (BezMasinovodje.Contains(z.RB)) Oznake.Add(new OznakaPlana { Vreme = z.Polazak, Crvena = true, ZadatakRB = z.RB, LokomotivaID = z.Vucna, Tekst = "Bez mašinovođe: " + lok(z) });
                if (z.Vrsta == VrstaZadatka.Prevoz && !z.MasaT.HasValue) Oznake.Add(new OznakaPlana { Vreme = z.Polazak, ZadatakRB = z.RB, LokomotivaID = z.Vucna, Tekst = "Masa nije proverena: " + lok(z) });
                string kasni = Kasni(z);
                if (kasni != null) Oznake.Add(new OznakaPlana { Vreme = z.Dolazak, ZadatakRB = z.RB, LokomotivaID = z.Vucna, Tekst = "Kašnjenje: " + lok(z) + ". " + kasni });
            }
            foreach (ProblemPlana p in Plan.Problemi.Where(q => q.Vrsta == VrstaProblema.Krsenje))
            {
                ZadatakPlana z = null;
                if (p.ZadatakRB.HasValue) Zadaci.TryGetValue(p.ZadatakRB.Value, out z);
                Oznake.Add(new OznakaPlana { Vreme = z == null ? Plan.Od : z.Polazak, Crvena = !TmpRasporedTeksta.Upozorenje(p), ZadatakRB = p.ZadatakRB, LokomotivaID = p.LokomotivaID ?? (z == null ? null : z.Vucna), Tekst = p.Razlog + ": " + p.Opis });
            }
            foreach (CovekPlana c in Ljudi)
                foreach (DeoDana d in c.Delovi)
                {
                    if (d.Rad == RadCoveka.BezPrevoza) Oznake.Add(new OznakaPlana { Vreme = d.Od, Crvena = d.Povratak || c.Masinovodja, DeSifra = c.DeSifra, ZadatakRB = d.Put.ZadatakRB, Tekst = c.Osoba + (d.Povratak ? ": nema povratka iz st. " + naziv(d.OdID) : ": nema prevoza od st. " + naziv(d.Put.OdID) + " do st. " + naziv(d.Put.DoID)) });
                    else if (DugoCeka(d)) Oznake.Add(new OznakaPlana { Vreme = d.Od, DeSifra = c.DeSifra, Tekst = c.Osoba + ": čeka " + TmpTekst.Trajanje((int)Math.Round((d.Do - d.Od).TotalMinutes)) + " u st. " + naziv(d.OdID) });
                }
            Oznake.Sort((a, b) => a.Vreme != b.Vreme ? a.Vreme.CompareTo(b.Vreme) : b.Crvena.CompareTo(a.Crvena));
        }

        internal static bool DugoCeka(DeoDana d) { return d.Rad == RadCoveka.Ceka && (d.Do - d.Od).TotalHours > DugoCekanjeH; }

        // Voz koji po planu stiže posle predviđene predaje; upozorenje je upisano uz zadatak.
        internal static string Kasni(ZadatakPlana z) { return z.Upozorenja.FirstOrDefault(x => x.StartsWith("Predviđena predaja je ")); }

        // ---------- stanje u trenutku ----------

        internal StanjeUTrenutku Stanje(DateTime t)
        {
            var s = new StanjeUTrenutku { Vreme = t };
            foreach (KeyValuePair<int, List<ZadatakPlana>> x in PoLokomotivi) s.Lokomotive.Add(Lokomotiva(x.Key, x.Value, t));
            foreach (AutoUPlanu a in Automobili) s.Automobili.Add(Auto(a, t));
            foreach (CovekPlana c in Ljudi) s.Ljudi.Add(Covek(c, t));
            return s;
        }

        private StanjeLokomotive Lokomotiva(int lok, List<ZadatakPlana> zadaci, DateTime t)
        {
            var s = new StanjeLokomotive { LokomotivaID = lok };
            ZadatakPlana sad = null, pre = null;
            foreach (ZadatakPlana z in zadaci)
            {
                if (z.Polazak > t) { if (!z.Stajanje && s.Sledeci == null) s.Sledeci = z; continue; }
                if (z.Dolazak <= t) { if (pre == null || z.Dolazak >= pre.Dolazak) pre = z; }
                // Vožnja ima prednost nad stajanjem koje se sa njom preklapa.
                else if (sad == null || z.Voznja || !sad.Voznja && !z.Stajanje) sad = z;
            }
            s.Zadatak = sad;
            if (sad != null && sad.Voznja)
            {
                s.Rad = sad.Vrsta == VrstaZadatka.Prevoz ? RadLokomotive.Voz : RadLokomotive.Rezi;
                s.PreveziSe = sad.Uloga(lok) == UlogaLok.PreveziSe;
                s.Mesto = NaPutu(sad, t);
                s.SledeceVreme = sad.Dolazak;
            }
            else
            {
                s.Rad = sad != null && sad.Vrsta == VrstaZadatka.Manevra ? RadLokomotive.Manevra : RadLokomotive.Stoji;
                LokomotivaPlana l = Plan.Lok(lok);
                s.Mesto = MestoUTrenutku.U(sad != null ? sad.OdID : pre != null ? pre.DoID : l != null && l.StanicaID.HasValue ? l.StanicaID : zadaci.Count > 0 ? zadaci[0].OdID : (int?)null);
                s.SledeceVreme = s.Rad == RadLokomotive.Manevra ? sad.Dolazak : s.Sledeci == null ? (DateTime?)null : s.Sledeci.Polazak;
            }
            List<MestoOsoblja> posada;
            MestoOsoblja m = null;
            if (!s.PreveziSe && Posada.TryGetValue(lok, out posada))
                m = sad != null && sad.Voznja ? posada.LastOrDefault(q => q.ZadatakRB == sad.RB && q.Od <= t) ?? posada.FirstOrDefault(q => q.ZadatakRB == sad.RB) : posada.LastOrDefault(q => q.Od <= t && q.Do > t);
            if (m != null) { s.VozacID = m.DeSifra; s.Vozac = m.Osoba; }
            // Na vozu sa dve lokomotive mašinovođa može da nedostaje samo na jednoj.
            else if (sad != null && sad.Voznja && !s.PreveziSe) s.BezVozaca = BezMasinovodje.Contains(sad.RB);
            return s;
        }

        private MestoUTrenutku NaPutu(ZadatakPlana z, DateTime t)
        {
            if (z.OdID == z.DoID) return MestoUTrenutku.U(z.OdID);
            if (z.Deonice.Count == 0) return new MestoUTrenutku { OdID = z.OdID, DoID = z.DoID, Deo = Deo(z.Polazak, z.Dolazak, t) };
            DateTime[] p = Prolazi(z);
            int i = Array.BinarySearch(p, t);
            if (i < 0) i = ~i - 1;
            i = Math.Max(0, Math.Min(z.Deonice.Count - 1, i));
            DeonicaRute d = z.Deonice[i];
            return new MestoUTrenutku { OdID = d.OdID, DoID = d.DoID, VezaID = d.VezaID, Deo = Deo(p[i], p[i + 1], t), Deonica = i };
        }

        private static double Deo(DateTime a, DateTime b, DateTime t) { double u = (b - a).TotalSeconds; return u <= 0 ? 1 : Math.Max(0, Math.Min(1, (t - a).TotalSeconds / u)); }

        private static StanjeAuta Auto(AutoUPlanu a, DateTime t)
        {
            var s = new StanjeAuta { Kljuc = a.Kljuc, Oznaka = a.Oznaka, Mesto = MestoUTrenutku.U(a.PocetnaID) };
            foreach (VoznjaAuta v in a.Voznje)
            {
                if (v.Polazak > t) break;
                if (v.Dolazak <= t) { s.Mesto = MestoUTrenutku.U(v.DoID); continue; }
                s.Voznja = v;
                int i = 0;
                while (i + 2 < v.Mesta.Count && v.Mesta[i + 1].Polazak <= t) i++;
                s.Ljudi = v.Putnici.Count(p => p.OdRB <= i + 1 && p.DoRB >= i + 2);
                MestoVoznje x = v.Mesta[i], y = v.Mesta[i + 1];
                s.Mesto = y.Dolazak <= t ? MestoUTrenutku.U(y.StanicaID) : new MestoUTrenutku { OdID = x.StanicaID, DoID = y.StanicaID, Deo = Deo(x.Polazak, y.Dolazak, t) };
                break;
            }
            return s;
        }

        private StanjeCoveka Covek(CovekPlana c, DateTime t)
        {
            var s = new StanjeCoveka { DeSifra = c.DeSifra, Osoba = c.Osoba, Rad = RadCoveka.Slobodan };
            // Rad ima prednost nad putem kad se dodiruju ili preklapaju.
            DeoDana d = null, pre = null;
            foreach (DeoDana x in c.Delovi)
            {
                if (x.Od > t) break;
                if (x.Do > t) { if (d == null || x.Mesto != null) d = x; }
                else if (pre == null || x.Do >= pre.Do) pre = x;
            }
            s.Deo = d;
            if (d == null)
            {
                s.Mesto = MestoUTrenutku.U(pre != null ? pre.DoID : c.Delovi[0].OdID);
                if (pre != null && pre.Rad == RadCoveka.BezPrevoza) s.Rad = RadCoveka.BezPrevoza;
                return s;
            }
            s.Rad = d.Rad;
            ZadatakPlana z = null;
            // Vozovođa i pomoćnik se voze sa vozom; ko radi samo u stanici (pregledač) ima istu početnu i krajnju stanicu.
            if (d.Rad == RadCoveka.Vozi || d.Mesto != null && d.OdID != d.DoID) Zadaci.TryGetValue(d.Mesto.ZadatakRB, out z);
            else if (d.Rad == RadCoveka.Putnik && d.LokomotivaID.HasValue && PoLokomotivi.ContainsKey(d.LokomotivaID.Value)) z = PoLokomotivi[d.LokomotivaID.Value].FirstOrDefault(q => q.Voznja && q.Polazak <= t && q.Dolazak > t);
            if (z != null) s.Mesto = t < z.Polazak ? MestoUTrenutku.U(z.OdID) : t >= z.Dolazak ? MestoUTrenutku.U(z.DoID) : NaPutu(z, t);
            else if (d.Rad == RadCoveka.Putuje)
            {
                AutoUPlanu a = d.Put.VoznjaRB.HasValue ? Automobili.FirstOrDefault(q => q.Voznje.Any(v => v.RB == d.Put.VoznjaRB.Value)) : null;
                s.Mesto = a != null ? Auto(a, t).Mesto : new MestoUTrenutku { OdID = d.OdID, DoID = d.DoID, Deo = Deo(d.Od, d.Do, t) };
            }
            // Između dva voza kojima putuje, putnik je tamo gde je lokomotiva.
            else if (d.Rad == RadCoveka.Putnik && d.LokomotivaID.HasValue && PoLokomotivi.ContainsKey(d.LokomotivaID.Value)) s.Mesto = Lokomotiva(d.LokomotivaID.Value, PoLokomotivi[d.LokomotivaID.Value], t).Mesto;
            else s.Mesto = MestoUTrenutku.U(d.OdID);
            return s;
        }
    }
}
