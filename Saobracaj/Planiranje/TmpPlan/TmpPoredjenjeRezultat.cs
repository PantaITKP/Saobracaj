using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.TmpPlan
{
    // Kako jedan plan vozi jednu najavu: samo zadaci koji počinju u periodu poređenja.
    internal sealed class VoznjaNajave
    {
        internal List<ZadatakPlana> Zadaci = new List<ZadatakPlana>();
        internal string Lokomotive = "";
        internal HashSet<int> LokID = new HashSet<int>();
        internal DateTime? Polazak, Dolazak;    // dolazak na cilj
        internal bool Ceka;                     // neki deo puta nema mašinovođu
        internal bool Zavisi;                   // pre nje ista lokomotiva ili kola čekaju mašinovođu
        internal bool Kasnije;                  // u planu je, ali kreće posle perioda poređenja
        internal decimal PrilazKm;              // reži vožnja do kola
        internal int Redosled;                  // koji je voz po redu za lokomotivu koja ga prva vuče
        internal string RazlogNema;             // zašto nije u planu
        internal bool Vozi { get { return Zadaci.Count > 0; } }
        internal bool Stize(DateTime kraj) { return Vozi && !Ceka && !Zavisi && Dolazak.HasValue && Dolazak <= kraj; }
    }

    internal static class VrstaRazlike
    {
        internal const string Redosled = "kraći reži ili bolji redosled", Pravilo = "pravilo programa", Masinovodja = "nema mašinovođe", Podatak = "podatak je loš ili nedostaje", Covek = "čovek verovatno zna nešto";
    }

    internal sealed class RedNajave
    {
        internal CiljNajave Cilj;
        internal VoznjaNajave Covek, Program;
        internal double? RazlikaH;              // dolazak programa minus dolazak čoveka
        internal string Vrsta, Razlog;          // null = nema veće razlike
        internal string Potvrda;                // šta je pokazao račun sa zamenjenom odlukom; null = pretpostavka
        internal string Zasto;                  // upisao korisnik: zašto je čovek ovako uradio
        internal bool Razlika { get { return Vrsta != null; } }
    }

    internal sealed class RedLokomotive
    {
        internal int LokomotivaID;
        internal string Naziv;
        internal List<ZadatakPlana> Covek, Program;
        internal double SatiCovek, SatiProgram;
        internal bool Razlika;
    }

    internal sealed class RedZbira { internal string Naziv, Covek, Program, Razlika; }

    internal sealed class ZbirPlana
    {
        internal int StizeBezLjudi, RokPromasen, Stize, Kola, SaMasinovodjom, Ceka, Kasni, Lokomotiva, Dve, Redovnih, NaPoziv, Smenjivanja, BezPovratka, Automobila, Krsenja, Upozorenja, IzTeksta;
        internal decimal Tona, ReziKm, VozKm;
        internal double KasniH, Sati, AutoKm;
        internal decimal UdeoRezi { get { return ReziKm + VozKm == 0 ? 0 : 100 * ReziKm / (ReziKm + VozKm); } }
    }

    // Poređenje dva gotova plana nad istim najavama i lokomotivama.
    internal sealed class RezultatPoredjenja
    {
        private const double VelikaRazlikaH = 2;
        private static readonly CultureInfo Sr = CultureInfo.GetCultureInfo("sr-Latn-RS");

        internal readonly PlanTmp Covek, Program;
        internal readonly DateTime Od, Do;
        internal readonly List<RedNajave> Najave = new List<RedNajave>();
        internal readonly List<RedLokomotive> Lokomotive = new List<RedLokomotive>();
        internal readonly ZbirPlana ZbirCovek, ZbirProgram;
        internal readonly TmpPoredjenje Ulaz;
        private readonly Func<int, string> naziv;

        internal RezultatPoredjenja(TmpPoredjenje ulaz, PlanTmp covek, PlanTmp program, Func<int, string> nazivStanice)
        {
            Ulaz = ulaz; Covek = covek; Program = program; naziv = nazivStanice;
            Od = ulaz.Sada; Do = ulaz.Kraj;
            foreach (CiljNajave c in ulaz.Ciljevi()) Najave.Add(new RedNajave { Cilj = c, Covek = Voznja(covek, c), Program = Voznja(program, c) });
            foreach (RedNajave r in Najave)
            {
                if (r.Covek.Dolazak.HasValue && r.Program.Dolazak.HasValue) r.RazlikaH = (r.Program.Dolazak.Value - r.Covek.Dolazak.Value).TotalHours;
                Objasni(r);
            }
            foreach (StavkaPoredjenja s in ulaz.Lokomotive.Where(q => q.Ulazi))
            {
                var r = new RedLokomotive { LokomotivaID = s.ID, Naziv = s.Naziv, Covek = Rad(covek, s.ID), Program = Rad(program, s.ID) };
                r.SatiCovek = r.Covek.Sum(z => (z.Dolazak - z.Polazak).TotalHours);
                r.SatiProgram = r.Program.Sum(z => (z.Dolazak - z.Polazak).TotalHours);
                r.Razlika = !r.Covek.Where(z => z.Vrsta == VrstaZadatka.Prevoz).Select(Potpis).Distinct().SequenceEqual(r.Program.Where(z => z.Vrsta == VrstaZadatka.Prevoz).Select(Potpis).Distinct());
                Lokomotive.Add(r);
            }
            ZbirCovek = Zbir(covek, r => r.Covek);
            ZbirProgram = Zbir(program, r => r.Program);
        }

        private static string Potpis(ZadatakPlana z) { return string.Join("+", z.Poslovi.Select(j => j.JobID).OrderBy(x => x)); }

        internal List<ZadatakPlana> Rad(PlanTmp p, int lok) { return p.ZaLok(lok).Where(z => !z.Stajanje && z.Polazak < Do).ToList(); }

        private static HashSet<string> Pokriveni(PlanTmp p) { return new HashSet<string>(p.Osoblje.Where(m => m.DeSifra.HasValue && (m.Uloga == PonudaOsoblja.UlogaMasinovodja || m.Uloga == PonudaOsoblja.UlogaMasinovodjaManevra)).Select(m => m.ZadatakRB + "|" + m.LokomotivaID)); }
        private static bool Pokriven(HashSet<string> p, ZadatakPlana z) { return z.Lokomotive.All(l => l.Uloga == UlogaLok.PreveziSe || p.Contains(z.RB + "|" + l.LokomotivaID)); }

        private VoznjaNajave Voznja(PlanTmp p, CiljNajave c)
        {
            var v = new VoznjaNajave();
            List<ZadatakPlana> svi = p.Zadaci.Where(z => z.Vrsta == VrstaZadatka.Prevoz && z.Poslovi.Any(j => j.JobID == c.JobID)).OrderBy(z => z.Polazak).ToList();
            v.Zadaci = svi.Where(z => z.Polazak < Do).ToList();
            v.Kasnije = v.Zadaci.Count == 0 && svi.Count > 0;
            if (svi.Count == 0) { ProblemPlana x = p.Problemi.FirstOrDefault(q => q.Vrsta == VrstaProblema.Neisplaniran && q.JobID == c.JobID); v.RazlogNema = x == null ? "nije u planu" : x.Razlog + (x.Opis == null ? "" : ": " + x.Opis); return v; }
            v.Polazak = svi[0].Polazak;
            ZadatakPlana naCilju = svi.LastOrDefault(z => z.DoID == c.CiljID);
            if (naCilju != null) v.Dolazak = naCilju.Dolazak;
            else foreach (ZadatakPlana z in svi) { KeyValuePair<int, DateTime> q = z.Prolasci().FirstOrDefault(w => w.Key == c.CiljID); if (q.Key == c.CiljID) v.Dolazak = q.Value; }
            HashSet<string> pok = Pokriveni(p);
            v.Ceka = p.Osoblje.Count > 0 && svi.Any(z => !Pokriven(pok, z));
            v.Zavisi = svi.Any(z => z.Upozorenja.Any(u => u.StartsWith("Zavisi od zadatka koji čeka")));
            foreach (ZadatakPlana z in svi) foreach (int l in z.Vucne) v.LokID.Add(l);
            var delovi = new List<string>();
            foreach (ZadatakPlana z in svi) { string s = string.Join(" + ", z.Vucne.Select(l => p.Lok(l).Oznaka)); if (delovi.Count == 0 || delovi[delovi.Count - 1] != s) delovi.Add(s); }
            v.Lokomotive = string.Join(" → ", delovi);
            int prva = svi[0].Vucna ?? svi[0].Lokomotive[0].LokomotivaID;
            List<ZadatakPlana> rad = p.ZaLok(prva).Where(z => !z.Stajanje).ToList();
            int i = rad.IndexOf(svi[0]);
            for (int k = i - 1; k >= 0 && rad[k].Vrsta == VrstaZadatka.Rezi; k--) v.PrilazKm += rad[k].Km;
            v.Redosled = rad.Take(i + 1).Where(z => z.Vrsta == VrstaZadatka.Prevoz).Select(Potpis).Distinct().Count();
            return v;
        }

        private ZbirPlana Zbir(PlanTmp p, Func<RedNajave, VoznjaNajave> koji)
        {
            var z = new ZbirPlana();
            foreach (RedNajave r in Najave)
            {
                VoznjaNajave v = koji(r);
                if (v.Stize(Do)) { z.Stize++; z.Tona += r.Cilj.T ?? 0; z.Kola += r.Cilj.Kola ?? 0; }
                if (v.Vozi && v.Dolazak <= Do) z.StizeBezLjudi++;
                if (r.Cilj.Rok <= Do && !r.Cilj.DrugiCilj && !(v.Stize(Do) && v.Dolazak <= r.Cilj.Rok)) z.RokPromasen++;
                if (v.Vozi) { if (v.Ceka || v.Zavisi) z.Ceka++; else z.SaMasinovodjom++; }
                if (r.Cilj.Rok.HasValue && !r.Cilj.DrugiCilj && v.Vozi && v.Dolazak > r.Cilj.Rok) { z.Kasni++; z.KasniH += (v.Dolazak.Value - r.Cilj.Rok.Value).TotalHours; }
            }
            Brojevi(p, Do, z);
            return z;
        }

        // Deo zbira koji ne zavisi od spiska najava; koristi se i za plan bez ograničenja.
        internal static void Brojevi(PlanTmp p, DateTime kraj, ZbirPlana z)
        {
            List<ZadatakPlana> rad = p.Zadaci.Where(q => !q.Stajanje && q.Polazak < kraj).ToList();
            z.ReziKm = rad.Where(q => q.Vrsta == VrstaZadatka.Rezi).Sum(q => q.Km);
            z.VozKm = rad.Where(q => q.Vrsta == VrstaZadatka.Prevoz).Sum(q => q.Km);
            z.Lokomotiva = rad.SelectMany(q => q.Vucne).Distinct().Count();
            z.Sati = rad.Sum(q => (q.Dolazak - q.Polazak).TotalHours * q.Vucne.Count());
            z.Dve = rad.Count(q => q.Vrsta == VrstaZadatka.Prevoz && q.Vucne.Count() > 1);
            List<MestoOsoblja> m = p.Osoblje.Where(q => q.DeSifra.HasValue && q.Od < kraj && (q.Uloga == PonudaOsoblja.UlogaMasinovodja || q.Uloga == PonudaOsoblja.UlogaMasinovodjaManevra)).ToList();
            var poziv = new HashSet<int>(m.Where(q => q.Izvor == IzvorOsobe.NaPoziv || q.Izvor == IzvorOsobe.Dezurstvo).Select(q => q.DeSifra.Value));
            z.NaPoziv = poziv.Count;
            z.Redovnih = m.Select(q => q.DeSifra.Value).Distinct().Count(s => !poziv.Contains(s));
            foreach (var g in m.Where(q => q.LokomotivaID.HasValue).GroupBy(q => q.LokomotivaID.Value))
            {
                int? pre = null;
                foreach (MestoOsoblja q in g.OrderBy(w => w.Od)) { if (pre.HasValue && pre != q.DeSifra) z.Smenjivanja++; pre = q.DeSifra; }
            }
            z.BezPovratka = p.Putovanja.Count(q => q.Uloga == PonudaOsoblja.UlogaMasinovodja && q.Svrha == SvrhaPuta.Povratak && q.Nacin == NacinPuta.Nema && q.Polazak < kraj);
            List<VoznjaAuta> a = p.Voznje.Where(v => v.Mesta.Count > 0 && v.Polazak < kraj).ToList();
            z.Automobila = a.Select(v => v.Oznaka).Distinct().Count();
            z.AutoKm = a.Sum(v => v.Km);
            Func<ProblemPlana, bool> uPeriodu = x => { ZadatakPlana q = p.Zadatak(x.ZadatakRB); return q == null || q.Polazak < kraj; };
            z.Krsenja = p.Problemi.Count(x => x.Vrsta == VrstaProblema.Krsenje && !TmpRasporedTeksta.Upozorenje(x) && uPeriodu(x));
            z.IzTeksta = p.Problemi.Count(x => TmpRasporedTeksta.Upozorenje(x) && uPeriodu(x));
            z.Upozorenja = p.Problemi.Count(x => x.Vrsta == VrstaProblema.Upozorenje && x.Razlog != "izostavljeno iz teksta" && uPeriodu(x));
        }

        // ---------- zašto se razlikuju ----------

        private string V(DateTime? t) { return t.HasValue ? t.Value.ToString("dd.MM. HH:mm") : "–"; }
        internal static string H(double h) { int m = (int)Math.Round(Math.Abs(h) * 60); return (h < 0 && m > 0 ? "−" : "") + m / 60 + " h " + (m % 60).ToString("00") + " min"; }
        private static string Km(decimal km) { return km.ToString("0", Sr) + " km"; }

        private void Postavi(RedNajave r, string vrsta, string razlog) { r.Vrsta = vrsta; r.Razlog = razlog; }

        internal const string IzRasporeda = "vidi se iz rasporeda";

        // Isti put, a program je za njega u dva plana uzeo različitu istoriju vožnji.
        private string DrugoTrajanje(VoznjaNajave c, VoznjaNajave p)
        {
            if (c.Zadaci.Count != 1 || p.Zadaci.Count != 1) return null;
            ZadatakPlana a = c.Zadaci[0], b = p.Zadaci[0];
            if (a.OdID != b.OdID || a.DoID != b.DoID || Math.Abs(a.TrajanjeMin - b.TrajanjeMin) < VelikaRazlikaH * 60) return null;
            return naziv(a.OdID) + " – " + naziv(a.DoID) + " je kod čoveka " + H(a.TrajanjeMin / 60.0) + ", a kod programa " + H(b.TrajanjeMin / 60.0) + ", jer je kroz istu relaciju nađena druga istorija vožnji";
        }

        // Čovek je vozi, ali posle perioda: red kod iste lokomotive, vreme iz teksta ili ljudi.
        private void ObjasniKasniji(RedNajave r)
        {
            VoznjaNajave c = r.Covek, p = r.Program;
            string pocetak = "Program je vozi " + V(p.Polazak) + " (" + p.Lokomotive + ")";
            if (!c.Kasnije) { Postavi(r, VrstaRazlike.Covek, pocetak + ", a u planu čoveka je u ovih 24 h nema."); return; }
            pocetak += ", a čovek tek " + V(c.Polazak) + " (" + c.Lokomotive + ")";
            ZadatakPlana prvi = Covek.Zadaci.Where(z => z.Vrsta == VrstaZadatka.Prevoz && z.Poslovi.Any(j => j.JobID == r.Cilj.JobID)).OrderBy(z => z.Polazak).First();
            foreach (int lok in prvi.Vucne)
            {
                List<ZadatakPlana> pre = Covek.ZaLok(lok).Where(z => !z.Stajanje && z.Polazak < prvi.Polazak).ToList();
                List<string> vozovi = pre.Where(z => z.Vrsta == VrstaZadatka.Prevoz).Select(z => "ID " + string.Join("+", z.Poslovi.Select(j => j.Naziv))).Distinct().ToList();
                if (vozovi.Count > 0)
                {
                    Postavi(r, VrstaRazlike.Redosled, pocetak + ". Kod čoveka lok. " + Lok(lok) + " pre toga vuče " + string.Join(", ", vozovi) + ", pa ova najava čeka red" + (pre[0].Polazak > Od.AddHours(VelikaRazlikaH) ? "; prvi zadatak te lokomotive počinje " + V(pre[0].Polazak) : "") + ".");
                    r.Potvrda = IzRasporeda;
                    return;
                }
                ZadatakPlana tekst = pre.Concat(new[] { prvi }).FirstOrDefault(z => z.Najranije > p.Polazak);
                if (tekst != null) { Postavi(r, VrstaRazlike.Covek, pocetak + ". U tekstu piše da lok. " + Lok(lok) + " do tada stoji u st. " + naziv(tekst.OdID) + "; zašto, u podacima se ne vidi."); return; }
                ZadatakPlana bez = pre.FirstOrDefault(z => z.Polazak > Od.AddHours(VelikaRazlikaH));
                if (bez != null)
                {
                    Postavi(r, VrstaRazlike.Masinovodja, pocetak + ". Kod čoveka lok. " + Lok(lok) + " pre toga radi u st. " + naziv(bez.OdID) + ", a za to po podacima nema mašinovođe ranije od " + V(bez.Polazak) + ".");
                    r.Potvrda = IzRasporeda;
                    return;
                }
            }
            Postavi(r, VrstaRazlike.Covek, pocetak + ": kola su po najavi spremna " + (r.Cilj.KolaOd.HasValue ? V(r.Cilj.KolaOd) : "odmah") + ".");
        }

        private void Objasni(RedNajave r)
        {
            VoznjaNajave c = r.Covek, p = r.Program;
            if (!c.Vozi && !p.Vozi) return;
            if (!p.Vozi)
            {
                string z = p.Kasnije ? "kreće tek " + V(p.Polazak) : p.RazlogNema ?? "";
                ManevraPoredjenja m = Ulaz.CekaManevru(r.Cilj.JobID);
                if (m != null) { Postavi(r, VrstaRazlike.Masinovodja, "Program je ne vozi u 24 h: pre polaska treba manevra u st. " + naziv(m.StanicaID) + " (" + m.Opis + "), a " + m.Napomena + "."); return; }
                Postavi(r, z.StartsWith(RazlogNeisplaniranog.CekaMasinovodju) || z.StartsWith(RazlogNeisplaniranog.Masinovodja) ? VrstaRazlike.Masinovodja : z.StartsWith(RazlogNeisplaniranog.Podaci) || z.StartsWith(RazlogNeisplaniranog.ProveritiMasu) ? VrstaRazlike.Podatak : VrstaRazlike.Pravilo, "Program je ne vozi u 24 h – " + z.TrimEnd('.') + ".");
                return;
            }
            if (!c.Vozi) { ObjasniKasniji(r); return; }
            string trajanje = DrugoTrajanje(c, p);
            if (trajanje != null && c.LokID.SetEquals(p.LokID) && c.Redosled == p.Redosled && Math.Abs((p.Polazak.Value - c.Polazak.Value).TotalHours) < VelikaRazlikaH / 2)
            {
                Postavi(r, VrstaRazlike.Podatak, "Odluka je ista: ista lokomotiva, isti redosled i skoro isti polazak. Razlikuje se samo procena trajanja: " + trajanje + ". Zato razlika u dolasku nije ni prednost ni mana nijednog plana.");
                r.Potvrda = IzRasporeda;
                return;
            }
            bool druga = !c.LokID.SetEquals(p.LokID), kasni = r.RazlikaH.HasValue && Math.Abs(r.RazlikaH.Value) > VelikaRazlikaH, nemaKo = (c.Ceka || c.Zavisi) != (p.Ceka || p.Zavisi), red = !druga && c.Redosled != p.Redosled;
            if (!druga && !kasni && !nemaKo && !red) return;
            string razlika = r.RazlikaH.HasValue ? " Na cilj stiže " + H(Math.Abs(r.RazlikaH.Value)) + (r.RazlikaH > 0 ? " kasnije" : " ranije") + " nego kod čoveka." : "";
            if (nemaKo)
            {
                bool kodCoveka = c.Ceka || c.Zavisi;
                Postavi(r, VrstaRazlike.Masinovodja, (kodCoveka ? "Kod čoveka " : "Kod programa ") + ((kodCoveka ? c.Ceka : p.Ceka) ? "za deo puta nema mašinovođe" : "prethodni zadatak iste lokomotive čeka mašinovođu") + ", a drugi plan je u to vreme pokriven" + (druga ? ", sa drugom lokomotivom (" + p.Lokomotive + ")" : "") + "." + razlika);
                return;
            }
            if (druga)
            {
                string prilaz = "Program šalje " + p.Lokomotive + " (reži do kola " + Km(p.PrilazKm) + "), čovek " + c.Lokomotive + " (" + Km(c.PrilazKm) + ").";
                if (p.PrilazKm < c.PrilazKm) Postavi(r, VrstaRazlike.Redosled, prilaz + razlika);
                else if (p.Polazak < c.Polazak) Postavi(r, VrstaRazlike.Redosled, prilaz + " Ta lokomotiva je ranije slobodna, pa voz kreće " + V(p.Polazak) + " umesto " + V(c.Polazak) + "." + razlika);
                else Postavi(r, VrstaRazlike.Pravilo, prilaz + " Lokomotiva iz teksta je u programu tada na drugom poslu: program uzima prvo voz iz stanice u kojoj je lokomotiva." + razlika);
                return;
            }
            if (red) { Postavi(r, VrstaRazlike.Redosled, "Ista lokomotiva, a drugi redosled: kod programa je to " + p.Redosled + ". voz po redu, kod čoveka " + c.Redosled + "." + razlika); return; }
            double polazak = (p.Polazak.Value - c.Polazak.Value).TotalHours;
            if (Math.Abs(polazak) > VelikaRazlikaH / 2) Postavi(r, VrstaRazlike.Pravilo, "Ista lokomotiva i isti redosled, a polazak je " + H(Math.Abs(polazak)) + (polazak > 0 ? " kasnije" : " ranije") + ": drugo vreme kad je lokomotiva slobodna (pauza posle voza, smena ili mašinovođa)." + razlika);
            else Postavi(r, VrstaRazlike.Pravilo, "Isti polazak, a put ili čekanje usput traje drugačije (zamena lokomotive, smena posade ili zatvor)." + razlika);
        }

        // Šta je pokazao račun u kome tu najavu voze lokomotive iz plana čoveka. „Ovaj“ je račun programa iste dužine, bez te zamene.
        internal string Potvrdi(RedNajave r, PlanTmp zamena)
        {
            if (zamena == null) return null;
            var z = new RezultatPoredjenja(Ulaz, Covek, zamena, naziv);
            ZbirPlana a = ZbirProgram, b = z.ZbirProgram;
            VoznjaNajave v = z.Najave.First(q => q.Cilj.JobID == r.Cilj.JobID).Program;
            int bolje = b.Stize != a.Stize ? b.Stize.CompareTo(a.Stize) : b.Ceka != a.Ceka ? a.Ceka.CompareTo(b.Ceka) : Math.Abs(b.ReziKm - a.ReziKm) >= 20 ? a.ReziKm.CompareTo(b.ReziKm) : 0;
            r.Potvrda = "Račun sa lokomotivom i polaskom iz plana čoveka (" + r.Covek.Lokomotive + "): ova najava " + (v.Vozi ? "na cilju " + V(v.Dolazak) + " (" + Stanje(v) + ")" : "se ne vozi") + ", ukupno stiže " + b.Stize + " umesto " + a.Stize + ", čeka mašinovođu " + b.Ceka + " umesto " + a.Ceka + ", reži " + Km(b.ReziKm) + " umesto " + Km(a.ReziKm) + ". "
                + (bolje < 0 ? "Potvrđeno: to je po ovim merama lošije." : bolje > 0 ? "To je po ovim merama bolje; program to nije našao u svom računu." : "Po ovim merama nema bitne razlike.");
            return r.Potvrda;
        }

        // ---------- tabele ----------

        private static string N(decimal x) { return x.ToString("#,##0", Sr); }
        private static string Znak(double x, string format = "0") { return Math.Abs(x) < 0.05 ? "0" : (x > 0 ? "+" : "−") + Math.Abs(x).ToString(format, Sr); }

        internal List<RedZbira> Tabela()
        {
            ZbirPlana c = ZbirCovek, p = ZbirProgram;
            var l = new List<RedZbira>();
            Action<string, double, double, string> broj = (n, a, b, f) => l.Add(new RedZbira { Naziv = n, Covek = a.ToString(f, Sr), Program = b.ToString(f, Sr), Razlika = Znak(b - a, f == "#,##0" ? f : f) });
            broj("Najave koje stižu do cilja u 24 h (od " + Najave.Count + ")", c.Stize, p.Stize, "0");
            broj("Isto, kad bi se za svaki voz našao mašinovođa", c.StizeBezLjudi, p.StizeBezLjudi, "0");
            broj("Prevezeno do cilja, t", (double)c.Tona, (double)p.Tona, "#,##0");
            broj("Prevezeno do cilja, kola", c.Kola, p.Kola, "0");
            broj("Najave koje kreću u 24 h, sa mašinovođom na celom putu", c.SaMasinovodjom, p.SaMasinovodjom, "0");
            broj("Najave koje čekaju mašinovođu", c.Ceka, p.Ceka, "0");
            broj("Reži, km", (double)c.ReziKm, (double)p.ReziKm, "#,##0");
            broj("Reži, % svih km", (double)c.UdeoRezi, (double)p.UdeoRezi, "0.0");
            broj("Vozovi, km", (double)c.VozKm, (double)p.VozKm, "#,##0");
            broj("Najave sa predajom u ovih 24 h koje ne stižu na vreme ili uopšte (od " + Najave.Count(q => q.Cilj.Rok <= Do && !q.Cilj.DrugiCilj) + ")", c.RokPromasen, p.RokPromasen, "0");
            broj("Vozovi koji kasne posle predviđene predaje", c.Kasni, p.Kasni, "0");
            broj("Kašnjenje prema predaji, h", c.KasniH, p.KasniH, "0.0");
            broj("Lokomotiva u radu (od " + Lokomotive.Count + ")", c.Lokomotiva, p.Lokomotiva, "0");
            broj("Sati rada po lokomotivi", c.Lokomotiva == 0 ? 0 : c.Sati / c.Lokomotiva, p.Lokomotiva == 0 ? 0 : p.Sati / p.Lokomotiva, "0.0");
            broj("Vožnje sa dve i više lokomotiva", c.Dve, p.Dve, "0");
            broj("Mašinovođe, redovni", c.Redovnih, p.Redovnih, "0");
            broj("Mašinovođe, na poziv i dežurni", c.NaPoziv, p.NaPoziv, "0");
            broj("Smenjivanja na lokomotivi", c.Smenjivanja, p.Smenjivanja, "0");
            broj("Mašinovođe bez povratka", c.BezPovratka, p.BezPovratka, "0");
            broj("Automobili", c.Automobila, p.Automobila, "0");
            broj("Automobili, km", c.AutoKm, p.AutoKm, "#,##0");
            broj("Kršenja pravila", c.Krsenja, p.Krsenja, "0");
            broj("Upozorenja", c.Upozorenja, p.Upozorenja, "0");
            l.Add(new RedZbira { Naziv = "Kršenja koja potiču iz teksta (samo čovek)", Covek = c.IzTeksta.ToString(), Program = "–", Razlika = "–" });
            return l;
        }

        internal string Stanje(VoznjaNajave v) { return !v.Vozi ? v.Kasnije ? "posle 24 h (" + V(v.Polazak) + ")" : "ne vozi se" : v.Ceka ? "čeka mašinovođu" : v.Zavisi ? "zavisi od zadatka bez mašinovođe" : v.Stize(Do) ? "stiže" : "stiže posle 24 h"; }

        internal string Zadatak(ZadatakPlana z, int lok)
        {
            string vreme = z.Polazak.ToString("dd. HH:mm") + "–" + z.Dolazak.ToString("HH:mm") + " ", rel = naziv(z.OdID) + " – " + naziv(z.DoID);
            if (z.Vrsta == VrstaZadatka.Manevra) return vreme + "manevra, " + naziv(z.OdID) + ": " + z.ManevraOpis;
            if (z.Vrsta == VrstaZadatka.Rezi) return vreme + "reži " + rel;
            return vreme + "ID " + string.Join("+", z.Poslovi.Select(j => j.Naziv)) + " " + rel + (z.Uloga(lok) == UlogaLok.PreveziSe ? " (prevozi se)" : z.Vucne.Count() > 1 ? " (" + z.Vucne.Count() + " lok.)" : "");
        }

        // Računato trajanje je mnogo kraće od uzetog: istorija vožnji na toj relaciji je možda sa čekanjem.
        internal List<string> DugaTrajanja()
        {
            var l = new List<string>();
            foreach (var g in new[] { Covek, Program }.SelectMany((p, i) => p.Zadaci.Where(z => z.Voznja && z.Polazak < Do && z.Trajanje != null && z.Trajanje.Racunato > 0 && z.TrajanjeMin >= 180 && z.TrajanjeMin > 2 * z.Trajanje.Racunato).Select(z => new { Z = z, Ko = i == 0 ? "čovek" : "program" })).GroupBy(q => naziv(q.Z.OdID) + " – " + naziv(q.Z.DoID) + (q.Z.Vrsta == VrstaZadatka.Rezi ? " (reži)" : "")))
                l.Add(g.Key + ": " + H(g.Max(q => q.Z.TrajanjeMin) / 60.0) + ", računato " + H(g.First().Z.Trajanje.Racunato / 60.0) + " (" + g.First().Z.Trajanje.Opis + "); u planu: " + string.Join(", ", g.Select(q => q.Ko).Distinct()));
            return l;
        }

        internal List<string> Pitanja()
        {
            return Najave.Where(r => r.Vrsta == VrstaRazlike.Covek || (r.Razlika && r.Potvrda == null && r.Zasto == null && r.Vrsta != VrstaRazlike.Masinovodja))
                .OrderBy(r => r.Vrsta == VrstaRazlike.Covek ? 0 : 1).ThenByDescending(r => r.Cilj.T ?? 0).Take(10)
                .Select(r => r.Vrsta == VrstaRazlike.Covek ? r.Cilj.Naziv + ": zašto se ne vozi ranije? Program bi krenuo " + V(r.Program.Polazak) + " (" + r.Program.Lokomotive + ")." : r.Cilj.Naziv + (r.Covek.LokID.SetEquals(r.Program.LokID) ? ": zašto je to " + r.Covek.Redosled + ". voz za " + r.Covek.Lokomotive + (r.Covek.Redosled == r.Program.Redosled ? " sa polaskom " + V(r.Covek.Polazak) + ", a ne " + V(r.Program.Polazak) : ", a ne " + r.Program.Redosled + ".") + "?" : ": zašto " + r.Covek.Lokomotive.Split('→')[0].Trim() + (r.Program.Vozi ? ", a ne " + r.Program.Lokomotive : "") + "?")).ToList();
        }

        // ---------- izveštaj ----------

        private static string C(string s) { return (s ?? "").Replace("|", "/").Replace("\r", "").Replace("\n", " "); }

        internal string Izvestaj(IEnumerable<string> uvod, IEnumerable<string> pitanja, string tekstCoveka, string tekstPrograma, string izvor, string dodatno = null)
        {
            var s = new StringBuilder();
            s.AppendLine("# Poređenje plana operatike i programa – " + Od.ToString("dd.MM.yyyy.")).AppendLine();
            s.AppendLine("Period: " + Od.ToString("dd.MM.yyyy. HH:mm") + " – " + Do.ToString("dd.MM.yyyy. HH:mm") + ". Iste najave (" + Najave.Count + ") i iste lokomotive (" + Lokomotive.Count + ") u oba plana.").AppendLine();
            s.AppendLine("## 1. Ukratko").AppendLine();
            foreach (string x in uvod ?? Ukratko()) s.AppendLine(x);
            s.AppendLine().AppendLine("## 2. Zbirno").AppendLine().AppendLine("| | Čovek | Program | Razlika |").AppendLine("|---|---:|---:|---:|");
            foreach (RedZbira r in Tabela()) s.AppendLine("| " + r.Naziv + " | " + r.Covek + " | " + r.Program + " | " + r.Razlika + " |");
            if (dodatno != null) s.AppendLine().AppendLine(dodatno);
            s.AppendLine().AppendLine("## 3. Po najavi").AppendLine().AppendLine("Redosled je broj voza po redu za lokomotivu koja ga prva vuče. Razlika: dolazak programa minus dolazak čoveka.").AppendLine();
            s.AppendLine("| Najava | Od – cilj | Čovek: lok. (red.) | Polazak | Na cilju | Stanje | Program: lok. (red.) | Polazak | Na cilju | Stanje | Razlika |").AppendLine("|---|---|---|---|---|---|---|---|---|---|---:|");
            foreach (RedNajave r in Najave)
                s.AppendLine("| " + r.Cilj.Naziv + " | " + naziv(r.Cilj.OdID) + " – " + naziv(r.Cilj.CiljID) + (r.Cilj.DrugiCilj ? " (uputna: " + naziv(r.Cilj.UputnaID.Value) + ")" : "") + " | " + Strana(r.Covek) + " | " + Strana(r.Program) + " | " + (r.RazlikaH.HasValue ? H(r.RazlikaH.Value) : "–") + " |");
            s.AppendLine().AppendLine("## 4. Po lokomotivi").AppendLine().AppendLine("Podebljano: raspored vozova je različit.").AppendLine().AppendLine("| Lokomotiva | Čovek | Program |").AppendLine("|---|---|---|");
            foreach (RedLokomotive r in Lokomotive)
                s.AppendLine("| " + (r.Razlika ? "**" + r.Naziv + "**" : r.Naziv) + " | " + Niz(r.Covek, r.LokomotivaID) + "<br>*" + r.SatiCovek.ToString("0.0", Sr) + " h rada* | " + Niz(r.Program, r.LokomotivaID) + "<br>*" + r.SatiProgram.ToString("0.0", Sr) + " h rada* |");
            s.AppendLine().AppendLine("## 5. Zašto se razlikuju").AppendLine().AppendLine("| Najava | Vrsta razloga | Razlog | Potvrda |").AppendLine("|---|---|---|---|");
            foreach (RedNajave r in Najave.Where(q => q.Razlika)) s.AppendLine("| " + r.Cilj.Naziv + " | " + r.Vrsta + " | " + C(r.Razlog) + (string.IsNullOrWhiteSpace(r.Zasto) ? "" : " **Operatika:** " + C(r.Zasto)) + " | " + C(r.Potvrda ?? "pretpostavka") + " |");
            List<string> duga = DugaTrajanja();
            s.AppendLine().AppendLine("### Trajanja koja su neobično duga").AppendLine();
            if (duga.Count == 0) s.AppendLine("Nema vožnje koja traje više od dva puta duže od računatog vremena.");
            foreach (string x in duga) s.AppendLine("- " + x);
            s.AppendLine().AppendLine("## 6. Pitanja za operatiku").AppendLine();
            int n = 0;
            foreach (string x in (pitanja ?? Pitanja()).Take(10)) s.AppendLine(++n + ". " + x);
            if (n == 0) s.AppendLine("Nema.");
            s.AppendLine().AppendLine("## 7. Plan čoveka (vremena i ljude je izračunao program)").AppendLine().AppendLine("```").AppendLine(tekstCoveka).AppendLine("```");
            s.AppendLine().AppendLine("## 8. Plan programa").AppendLine().AppendLine("```").AppendLine(tekstPrograma).AppendLine("```");
            s.AppendLine().AppendLine("## 9. Izvorni tekst i odluke").AppendLine().AppendLine(izvor).AppendLine().AppendLine("```").AppendLine((Ulaz.Pregled.Tekst ?? "").Trim()).AppendLine("```").AppendLine();
            s.AppendLine("Najave i lokomotive:").AppendLine();
            foreach (StavkaPoredjenja x in Ulaz.Najave.Concat(Ulaz.Lokomotive)) s.AppendLine("- " + (x.Ulazi ? "" : "**ne ulazi** – ") + x.Naziv + ", " + C(x.Opis) + (x.Razlog == null ? "" : " – " + C(x.Razlog)));
            s.AppendLine().AppendLine("Manevre:").AppendLine();
            foreach (ManevraPoredjenja m in Ulaz.Manevre) s.AppendLine("- " + naziv(m.StanicaID) + ", " + C(m.Opis) + ": čovek " + Lok(m.LokTeksta) + ", program " + (m.LokPrograma.HasValue ? Lok(m.LokPrograma.Value) : "–") + (m.Napomena == null ? "" : " (" + m.Napomena + ")"));
            s.AppendLine().AppendLine("Odluke pri čitanju:").AppendLine();
            foreach (string x in Ulaz.Odluke) s.AppendLine("- " + C(x));
            return s.ToString();
        }

        private string Lok(int id) { LokomotivaPlana l = Covek.Lok(id); return l == null ? "?" : l.Oznaka; }
        private string Strana(VoznjaNajave v) { return v.Vozi ? v.Lokomotive + " (" + v.Redosled + ") | " + V(v.Polazak) + " | " + V(v.Dolazak) + " | " + Stanje(v) : "– | – | – | " + C(Stanje(v)); }
        private string Niz(List<ZadatakPlana> l, int lok) { return l.Count == 0 ? "stoji" : string.Join("<br>", l.Select(z => C(Zadatak(z, lok)))); }

        internal List<string> Ukratko()
        {
            ZbirPlana c = ZbirCovek, p = ZbirProgram;
            var l = new List<string>
            {
                "Od " + Najave.Count + " najava u 24 h do cilja stiže " + c.Stize + " po planu čoveka i " + p.Stize + " po planu programa (" + N(c.Tona) + " t prema " + N(p.Tona) + " t).",
                "Reži vožnja je " + N(c.ReziKm) + " km kod čoveka i " + N(p.ReziKm) + " km kod programa.",
                "Mašinovođu čeka " + c.Ceka + " najava kod čoveka i " + p.Ceka + " kod programa.",
                "Veća razlika postoji kod " + Najave.Count(r => r.Razlika) + " najava."
            };
            foreach (var g in Najave.Where(r => r.Razlika).GroupBy(r => r.Vrsta).OrderByDescending(g => g.Count())) l.Add("- " + g.Key + ": " + string.Join(", ", g.Select(r => r.Cilj.Naziv)) + ".");
            l.Add("Poredi se raspored lokomotiva i vozova; vremena i ljude u oba plana je izračunao program, pa ovo nije slika stvarnog dana.");
            return l;
        }
    }
}
