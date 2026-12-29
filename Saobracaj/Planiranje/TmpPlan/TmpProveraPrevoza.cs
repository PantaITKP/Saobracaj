using System;
using System.Collections.Generic;
using System.Linq;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.TmpPlan
{
    // Nezavisna provera prevoza osoblja (dorada v4, odeljak 9). Ne koristi kod pretrage (TmpPrevoz, TmpPosada): iz gotovog plana slaže
    // redom ceo dan svakog automobila i svakog čoveka i proverava da su tamo gde plan kaže. Iz ulaza uzima samo matricu puteva i šifarnike.
    internal static class TmpProveraPrevoza
    {
        internal const string Mesta = "previše ljudi u autu", Vozac = "vozač automobila", AutoNijeTu = "auto nije tu", Prebrzo = "vreme puta", Kasni = "kasni na lokomotivu", DvaMesta = "osoba na dva mesta",
            SvojAuto = "svoj auto bez povratka", Iskljucen = "isključen auto", Putnik = "putnik na lokomotivi", Prerano = "dolazi prerano", Ostao = "ostao bez povratka", Presedanje = "presedanje", KolegaCeka = "kolega predugo čeka";
        private static readonly TimeSpan Tolerancija = TimeSpan.FromMinutes(1.5);     // u bazi su vremena u minutima
        private const double StajeUsputMin = 5, NovaSmenaH = 8;

        // Deo dana jednog čoveka: rad, vožnja automobilom ili vožnja kao putnik na lokomotivi. DoS = null: ostao je bez prevoza.
        private sealed class Deo
        {
            internal DateTime Od, Do;
            internal int OdS;
            internal int? DoS;
            internal MestoOsoblja M;
            internal bool Nema, Povratak;
            internal string Opis;
        }

        internal static List<ProblemPlana> Proveri(PlanTmp plan, UlazPlana u)
        {
            var l = new List<ProblemPlana>();
            if (u.Putevi == null || plan.Putovanja.Count == 0 && plan.Voznje.Count == 0) return l;
            Func<int, string> st = x => u.Kontekst.Naziv(x);
            Action<string, string, int?, int?> kr = (razlog, opis, zadatak, lok) => l.Add(new ProblemPlana { Vrsta = VrstaProblema.Krsenje, Razlog = razlog, ZadatakRB = zadatak, LokomotivaID = lok, Opis = opis });
            foreach (VoznjaAuta v in plan.Voznje) Voznja(v, plan, u, st, kr);
            foreach (var g in plan.Voznje.Where(v => v.VoziloID.HasValue).GroupBy(v => v.VoziloID.Value)) Automobil(g.OrderBy(v => v.Polazak).ToList(), plan.Automobili.FirstOrDefault(a => a.ID == g.Key), st, kr);
            foreach (var g in plan.Voznje.Where(v => v.VlasnikID.HasValue).GroupBy(v => v.VlasnikID.Value)) Svoj(g.OrderBy(v => v.Polazak).ToList(), plan, st, kr);
            Putnici(plan, u, st, kr);
            Presedanja(plan, u, st, kr);
            foreach (int sifra in plan.Osoblje.Where(m => m.DeSifra.HasValue).Select(m => m.DeSifra.Value).Concat(plan.Voznje.SelectMany(v => v.Putnici).Select(q => q.DeSifra)).Distinct()) Dan(sifra, plan, u, st, kr);
            return l;
        }

        private static string Naziv(VoznjaAuta v, Func<int, string> st) { return v.Oznaka + " u " + v.Polazak.ToString("dd.MM. HH:mm") + " iz st. " + st(v.OdID); }

        private static void Voznja(VoznjaAuta v, PlanTmp plan, UlazPlana u, Func<int, string> st, Action<string, string, int?, int?> kr)
        {
            for (int i = 1; i < v.Mesta.Count; i++)
            {
                MestoVoznje a = v.Mesta[i - 1], b = v.Mesta[i];
                List<PutnikVoznje> tu = v.Putnici.Where(q => q.OdRB <= i && q.DoRB > i).ToList();
                if (tu.Count > u.Parametri.AutoMesta) kr(Mesta, Naziv(v, st) + ": od st. " + st(a.StanicaID) + " u autu je " + tu.Count + " ljudi.", null, null);
                OsobaPlan vozi = a.VozacID.HasValue && u.Osoblje != null ? u.Osoblje.Kontekst.Osobe.FirstOrDefault(o => o.DeSifra == a.VozacID.Value) : null;
                if (vozi == null || !vozi.Auto || tu.All(q => q.DeSifra != vozi.DeSifra))
                    kr(Vozac, Naziv(v, st) + ": od st. " + st(a.StanicaID) + (!a.VozacID.HasValue ? " nema vozača." : vozi != null && !vozi.Auto ? " vozi " + vozi.Naziv + ", koji nema dozvolu." : " vozač nije u autu."), null, null);
                if (a.Polazak < a.Dolazak - Tolerancija || (a.StanicaID != b.StanicaID && u.Putevi.Stize(a.StanicaID, b.StanicaID, a.Polazak) > b.Dolazak + Tolerancija))
                    kr(Prebrzo, Naziv(v, st) + ": " + st(a.StanicaID) + " – " + st(b.StanicaID) + " za " + (b.Dolazak - a.Polazak).TotalMinutes.ToString("0") + " min, a treba duže.", null, null);
            }
            if (!v.VoziloID.HasValue) return;
            AutoPlana auto = plan.Automobili.FirstOrDefault(q => q.ID == v.VoziloID.Value);
            if (auto == null || auto.Iskljucen || !auto.UPlanu || u.Automobili.Any(q => q.ID == v.VoziloID.Value && q.Iskljucen)) kr(Iskljucen, Naziv(v, st) + ": automobil nije u planu, a ima vožnju.", null, null);
        }

        private static void Automobil(List<VoznjaAuta> voznje, AutoPlana a, Func<int, string> st, Action<string, string, int?, int?> kr)
        {
            int? gde = a == null ? null : a.StanicaID;
            DateTime od = a == null ? DateTime.MinValue : a.SlobodanOd;
            foreach (VoznjaAuta v in voznje)
            {
                if (gde != v.OdID) kr(AutoNijeTu, Naziv(v, st) + ": automobil je tada " + (gde.HasValue ? "u st. " + st(gde.Value) : "na nepoznatom mestu") + ".", null, null);
                else if (v.Polazak + Tolerancija < od) kr(AutoNijeTu, Naziv(v, st) + ": automobil je slobodan tek od " + od.ToString("dd.MM. HH:mm") + ".", null, null);
                gde = v.DoID;
                od = v.Dolazak;
            }
        }

        // Svojim automobilom se polazi iz OJ i njime se tamo vraća. Ko nema povratak ima upozorenje, pa mu se to ne broji dva puta.
        private static void Svoj(List<VoznjaAuta> voznje, PlanTmp plan, Func<int, string> st, Action<string, string, int?, int?> kr)
        {
            int kuca = voznje[0].OdID, gde = kuca;
            List<PutovanjeOsobe> nema = plan.Putovanja.Where(p => p.DeSifra == voznje[0].VlasnikID && p.Svrha == SvrhaPuta.Povratak && p.Nacin == NacinPuta.Nema).ToList();
            DateTime pre = DateTime.MinValue;
            foreach (VoznjaAuta v in voznje)
            {
                if (nema.Any(p => p.Polazak >= pre && p.Polazak <= v.Polazak)) gde = v.OdID;
                pre = v.Polazak;
                if (v.OdID != gde) kr(SvojAuto, Naziv(v, st) + ": njegov auto je u st. " + st(gde) + ".", null, null);
                gde = v.DoID;
            }
            if (gde != kuca && nema.All(p => p.Polazak < pre)) kr(SvojAuto, voznje[0].Oznaka + ": auto ostaje u st. " + st(gde) + ", a pošao je iz st. " + st(kuca) + ".", null, null);
        }

        private static void Putnici(PlanTmp plan, UlazPlana u, Func<int, string> st, Action<string, string, int?, int?> kr)
        {
            List<PutovanjeOsobe> svi = plan.Putovanja.Where(p => p.Nacin == NacinPuta.Voz).ToList();
            foreach (PutovanjeOsobe p in svi)
            {
                var prolasci = plan.Zadaci.Where(z => z.Voznja && z.Lokomotive.Any(q => q.LokomotivaID == p.LokomotivaID)).SelectMany(z => z.Prolasci()).ToList();
                TimeSpan sme = Tolerancija + TimeSpan.FromMinutes(StajeUsputMin);
                bool ulazi = prolasci.Any(q => q.Key == p.OdID && (q.Value - p.Polazak).Duration() <= sme), izlazi = prolasci.Any(q => q.Key == p.DoID && (q.Value - p.Dolazak).Duration() <= sme);
                if (!ulazi || !izlazi) kr(Putnik, p.Osoba + ": lokomotiva u " + (ulazi ? p.Dolazak : p.Polazak).ToString("dd.MM. HH:mm") + " nije u st. " + st(ulazi ? p.DoID : p.OdID) + ".", p.ZadatakRB, p.LokomotivaID);
                // Ko silazi u toj stanici dok voz stoji više nije u kabini.
                int uz = svi.Count(q => q.LokomotivaID == p.LokomotivaID && q.Polazak <= p.Polazak && q.Dolazak > p.Polazak && !(q.DoID == p.OdID && q.Dolazak <= p.Polazak + sme));
                if (uz > u.Parametri.LokPutnikaMax) kr(Putnik, "Na lokomotivi je u " + p.Polazak.ToString("dd.MM. HH:mm") + " " + uz + " putnika, a sme " + u.Parametri.LokPutnikaMax + ".", p.ZadatakRB, p.LokomotivaID);
            }
        }

        private static bool Ide(PutovanjeOsobe p) { return p.Nacin != NacinPuta.Nema && p.Nacin != NacinPuta.Tu && p.OdID != p.DoID; }

        // Put iz više delova (dorada v7): najviše dva, u istoj stanici, sa ograničenim čekanjem, i ceo – do stanice preuzimanja ili do OJ.
        private static void Presedanja(PlanTmp plan, UlazPlana u, Func<int, string> st, Action<string, string, int?, int?> kr)
        {
            foreach (var g in plan.Putovanja.Where(p => Ide(p) && p.Svrha != SvrhaPuta.Vozi).GroupBy(p => p.DeSifra))
            {
                List<MestoOsoblja> rad = plan.Osoblje.Where(m => m.DeSifra == g.Key && !m.Nedostaje).OrderBy(m => m.Od).ToList();
                if (rad.Count == 0) continue;
                List<PutovanjeOsobe> l = g.OrderBy(p => p.Polazak).ThenBy(p => p.Dolazak).ToList();
                int deo = 1;
                for (int i = 0; i < l.Count; i++)
                {
                    PutovanjeOsobe p = l[i], n = i + 1 < l.Count ? l[i + 1] : null;
                    // Između dva dela istog puta nema rada.
                    bool nastavlja = n != null && n.Svrha == p.Svrha && !rad.Any(m => m.Od >= p.Dolazak - Tolerancija && m.Od < n.Polazak + Tolerancija) && (n.Polazak - p.Dolazak).TotalHours < NovaSmenaH;
                    string opis = p.Osoba + ": " + SvrhaPuta.Naziv(p.Svrha) + " " + st(p.OdID) + " – " + st(p.DoID) + " u " + p.Polazak.ToString("dd.MM. HH:mm");
                    if (!nastavlja)
                    {
                        deo = 1;
                        MestoOsoblja sledeci = rad.FirstOrDefault(m => m.Od >= p.Dolazak - Tolerancija);
                        int? cilj = p.Svrha == SvrhaPuta.Povratak ? rad[0].OJStanicaID : sledeci == null ? null : (int?)sledeci.StanicaOdID;
                        if (cilj.HasValue && cilj != p.DoID) kr(Presedanje, opis + " ne stiže do st. " + st(cilj.Value) + ".", p.ZadatakRB, null);
                        continue;
                    }
                    if (++deo > 2) kr(Presedanje, opis + " je treći deo puta, a sme jedno presedanje.", p.ZadatakRB, null);
                    if (n.OdID != p.DoID) kr(Presedanje, opis + ", a dalje se kreće iz st. " + st(n.OdID) + ".", p.ZadatakRB, null);
                    double ceka = (n.Polazak - p.Dolazak).TotalMinutes, t = Tolerancija.TotalMinutes;
                    if (ceka > u.Parametri.PresedanjeCekaMin + t) kr(Presedanje, opis + ": na presedanju čeka " + ceka.ToString("0") + " min, a sme " + u.Parametri.PresedanjeCekaMin.ToString("0") + ".", p.ZadatakRB, null);
                    if (p.Svrha != SvrhaPuta.Povratak && ceka < u.Parametri.PresedanjeRezervaMin - t) kr(Presedanje, opis + ": na presedanju ima " + ceka.ToString("0") + " min, a na putu na posao treba rezerva od " + u.Parametri.PresedanjeRezervaMin.ToString("0") + ".", p.ZadatakRB, null);
                }
            }
            // Kolega koji vozi druge čeka usput najviše KOLEGA_CEKA_MAX_MIN.
            foreach (VoznjaAuta v in plan.Voznje.Where(v => !v.Zakljucana && !v.Rucno))
                for (int i = 1; i < v.Mesta.Count - 1; i++)
                {
                    double ceka = (v.Mesta[i].Polazak - v.Mesta[i].Dolazak).TotalMinutes;
                    if (ceka > u.Parametri.KolegaCekaMin + Tolerancija.TotalMinutes) kr(KolegaCeka, Naziv(v, st) + ": u st. " + st(v.Mesta[i].StanicaID) + " čeka " + ceka.ToString("0") + " min, a sme " + u.Parametri.KolegaCekaMin.ToString("0") + ".", null, null);
                }
        }

        // Redovni dolazi u stanicu preuzimanja najviše DOLAZAK_PRE_PREUZIMANJA_MAX_H pre preuzimanja (dorada v6). Ko tu stanuje nema dolazak.
        private static void Prerani(int sifra, List<MestoOsoblja> rad, PlanTmp plan, UlazPlana u, Func<int, string> st, Action<string, string, int?, int?> kr)
        {
            foreach (PutovanjeOsobe p in plan.Putovanja.Where(q => q.DeSifra == sifra && q.Svrha == SvrhaPuta.Dolazak && q.Nacin != NacinPuta.Nema && q.Nacin != NacinPuta.Tu && q.OdID != q.DoID))
            {
                MestoOsoblja m = rad.FirstOrDefault(q => q.Od >= p.Dolazak - Tolerancija);
                if (m == null || m.StanicaOdID != p.DoID || m.Izvor != IzvorOsobe.Turnus || (m.Od - p.Dolazak - Tolerancija).TotalHours <= u.Parametri.DolazakPreH) continue;
                kr(Prerano, m.Osoba + ": u st. " + st(p.DoID) + " dolazi " + p.Dolazak.ToString("dd.MM. HH:mm") + ", a preuzima " + m.Od.ToString("dd.MM. HH:mm") + "; sme najviše " + u.Parametri.DolazakPreH.ToString("0.#") + " h ranije.", m.ZadatakRB, m.LokomotivaID);
            }
        }

        private static void Dan(int sifra, PlanTmp plan, UlazPlana u, Func<int, string> st, Action<string, string, int?, int?> kr)
        {
            var delovi = new List<Deo>();
            List<MestoOsoblja> rad = plan.Osoblje.Where(m => m.DeSifra == sifra).OrderBy(m => m.Od).ToList();
            foreach (MestoOsoblja m in rad)
            {
                // Pauza lokomotive posle dolaska nije rad.
                ZadatakPlana z = m.LokomotivaID.HasValue ? plan.Zadatak(m.ZadatakRB) : null;
                delovi.Add(new Deo { Od = m.Od, Do = z != null && z.Dolazak < m.Do ? z.Dolazak : m.Do, OdS = m.StanicaOdID, DoS = m.StanicaDoID, M = m, Opis = "zadatak" });
            }
            foreach (VoznjaAuta v in plan.Voznje)
                foreach (PutnikVoznje q in v.Putnici.Where(q => q.DeSifra == sifra))
                    delovi.Add(new Deo { Od = v.Mesta[q.OdRB - 1].Polazak, Do = v.Mesta[q.DoRB - 1].Dolazak, OdS = v.Mesta[q.OdRB - 1].StanicaID, DoS = v.Mesta[q.DoRB - 1].StanicaID, Opis = "auto " + v.Oznaka });
            foreach (PutovanjeOsobe p in plan.Putovanja.Where(q => q.DeSifra == sifra))
            {
                if (p.Nacin == NacinPuta.Voz) delovi.Add(new Deo { Od = p.Polazak, Do = p.Dolazak, OdS = p.OdID, DoS = p.DoID, Opis = "putnik na lokomotivi" });
                if (p.Nacin == NacinPuta.Nema) delovi.Add(new Deo { Od = p.Polazak, Do = p.Polazak, OdS = p.OdID, Nema = true, Povratak = p.Svrha == SvrhaPuta.Povratak, Opis = "nema prevoza" });
            }
            string ime = rad.Count > 0 ? rad[0].Osoba : plan.Voznje.SelectMany(v => v.Putnici).First(q => q.DeSifra == sifra).Osoba;
            // Kolega koji samo vozi polazi iz svoje OJ.
            int? gde = rad.Count > 0 ? rad[0].OJStanicaID : null;
            int? oj = gde;
            DateTime slobodan = DateTime.MinValue, polazak = DateTime.MinValue;
            Deo pre = null;
            int? lok = null;
            bool putovao = true;
            DateTime? kuci = null;
            int? ostao = null;
            Prerani(sifra, rad, plan, u, st, kr);
            foreach (Deo d in delovi.OrderBy(q => q.Od).ThenBy(q => q.Nema ? 0 : 1).ThenBy(q => q.Do))
            {
                int? zadatak = d.M == null ? (int?)null : d.M.ZadatakRB, lokD = d.M == null ? null : d.M.LokomotivaID;
                if (d.Nema)
                {
                    // Bez dolaska mašinovođe nema ni voza; ko je sam zaključan ili ručno upisan ostaje, uz upozorenje.
                    MestoOsoblja sledeci = rad.FirstOrDefault(m => m.Od >= d.Od - Tolerancija);
                    ZadatakPlana z = sledeci == null ? null : plan.Zadatak(sledeci.ZadatakRB);
                    if (!d.Povratak && sledeci != null && sledeci.Uloga == PonudaOsoblja.UlogaMasinovodja && !(z != null && z.Fiksan) && ostao.HasValue) kr(Ostao, ime + ": posle prethodne smene nema povratka iz st. " + st(ostao.Value) + ", pa ne može na posao u st. " + st(sledeci.StanicaOdID) + ".", sledeci.ZadatakRB, sledeci.LokomotivaID);
                    else if (!d.Povratak && sledeci != null && sledeci.Uloga == PonudaOsoblja.UlogaMasinovodja && !(z != null && z.Fiksan)) kr(TmpPrevozPlana.BezPrevoza, ime + ": nema prevoza iz st. " + st(d.OdS) + " do st. " + st(sledeci.StanicaOdID) + ".", sledeci.ZadatakRB, sledeci.LokomotivaID);
                    gde = null;
                    pre = null;
                    ostao = d.Povratak ? d.OdS : (int?)null;
                    continue;
                }
                // Ko je ostao bez povratka ne može posle toga da krene iz druge stanice (dorada v6).
                if (ostao.HasValue && ostao != d.OdS) kr(Ostao, ime + ": posle prethodne smene nema povratka iz st. " + st(ostao.Value) + ", a " + d.Od.ToString("dd.MM. HH:mm") + " kreće iz st. " + st(d.OdS) + " (" + d.Opis + ").", zadatak ?? rad.Where(m => m.Od >= d.Od - Tolerancija).Select(m => (int?)m.ZadatakRB).FirstOrDefault(), lokD ?? rad.Where(m => m.Od >= d.Od - Tolerancija).Select(m => m.LokomotivaID).FirstOrDefault());
                ostao = null;
                if (d.Od + Tolerancija < slobodan) kr(DvaMesta, ime + ": " + d.Opis + " u " + d.Od.ToString("dd.MM. HH:mm") + " počinje dok traje " + pre.Opis + " (do " + slobodan.ToString("HH:mm") + ").", zadatak, lokD);
                else if (gde.HasValue && gde != d.OdS) kr(DvaMesta, ime + ": " + d.Opis + " u " + d.Od.ToString("dd.MM. HH:mm") + " kreće iz st. " + st(d.OdS) + ", a on je u st. " + st(gde.Value) + ".", zadatak, lokD);
                else if (lokD.HasValue && pre != null && (putovao || lok.HasValue && lokD != lok) && (d.Od - slobodan + Tolerancija).TotalMinutes < u.Parametri.PrimopredajaMin)
                    kr(Kasni, ime + ": u st. " + st(d.OdS) + " je od " + slobodan.ToString("dd.MM. HH:mm") + ", a lokomotivu preuzima u " + d.Od.ToString("HH:mm") + ", bez " + u.Parametri.PrimopredajaMin + " min za primopredaju.", zadatak, lokD);
                // Odmor između smena teče od dolaska u OJ do polaska iz nje. Bez povratka ga proverava TmpProvera, od kraja rada.
                if (pre != null && gde == oj && (d.Od - slobodan).TotalHours >= NovaSmenaH) { kuci = slobodan; polazak = d.Od; }
                ZadatakPlana zad = d.M == null ? null : plan.Zadatak(d.M.ZadatakRB);
                if (d.M != null && kuci.HasValue)
                {
                    double h = (polazak - kuci.Value + Tolerancija).TotalHours;
                    if (h < u.Osoblje.OdmorPosleSmeneH && !(zad != null && zad.Fiksan)) kr("odmor", ime + ": u OJ je od " + kuci.Value.ToString("dd.MM. HH:mm") + ", a na posao kreće posle " + h.ToString("0.#") + " h; treba " + u.Osoblje.OdmorPosleSmeneH.ToString("0") + " h.", zadatak, lokD);
                    kuci = null;
                }

                // Posle vožnje automobilom ili kao putnik i ista lokomotiva se preuzima ponovo; posle posla u stanici odmah se ulazi na voz.
                putovao = d.M == null;
                lok = lokD;
                gde = d.DoS;
                if (d.Do > slobodan) slobodan = d.Do;
                pre = d;
            }
        }
    }
}
