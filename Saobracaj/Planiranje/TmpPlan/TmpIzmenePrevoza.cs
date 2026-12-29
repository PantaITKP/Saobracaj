using System;
using System.Collections.Generic;
using System.Linq;

namespace Saobracaj.Planiranje.TmpPlan
{
    // Podaci iz dijaloga „Izmeni vožnju“.
    internal sealed class UnosVoznje
    {
        internal int? RB;                   // null = nova vožnja
        internal int? VoziloID;
        internal int? VozacID;              // null = bira program među putnicima; ko nije putnik vozi kao kolega i vraća automobil
        internal List<int> Putovanja = new List<int>();     // PutovanjeOsobe.RB
        internal bool Zakljucana;
    }

    // Ručne izmene vožnji osoblja (dorada v4, odeljak 6.7), bez baze i ekrana. Posle izmene forma zove TmpPlaner.Preracunaj, a ručne i zaključane
    // vožnje tada ostaju, dok se ostali prevoz računa oko njih.
    internal sealed class TmpIzmenePrevoza
    {
        private const int KorakMin = 5, NajdaljeMin = 12 * 60;

        private readonly TmpPlaner planer;
        private UlazPlana U { get { return planer.Ulaz; } }

        internal TmpIzmenePrevoza(TmpPlaner p) { planer = p; }

        private sealed class Clan
        {
            internal PutovanjeOsobe P;
            internal int Od, Do;                // stanica ulaska i izlaska, redni broj od 0
            internal DateTime Naj, Rok;
            internal bool Vozi;
        }

        internal static UnosVoznje Unos(PlanTmp plan, VoznjaAuta v)
        {
            int? vozac = v.Mesta[0].VozacID;
            return new UnosVoznje { RB = v.RB, VoziloID = v.VoziloID, VozacID = vozac, Zakljucana = v.Zakljucana, Putovanja = plan.Putovanja.Where(q => q.VoznjaRB == v.RB && q.Svrha != SvrhaPuta.Vozi).Select(q => q.RB).ToList() };
        }

        // Ručne i zaključane vožnje koje tek počinju ulaze u novu verziju plana.
        internal static List<VoznjaAuta> Fiksne(PlanTmp stari, UlazPlana u)
        {
            return stari == null ? new List<VoznjaAuta>() : stari.Voznje.Where(v => (v.Zakljucana || v.Rucno) && v.Polazak >= u.Sada).Select(v => v.Kopija()).ToList();
        }

        // Automobil je tu samo zato što su ga dovezle ranije vožnje, pa se i one zaključavaju.
        private static void ZakljucajRanije(PlanTmp plan, VoznjaAuta v)
        {
            foreach (VoznjaAuta q in plan.Voznje.Where(q => q != v && q.VoziloID.HasValue && q.VoziloID == v.VoziloID && q.Polazak < v.Polazak)) q.Zakljucana = true;
        }

        internal IshodIzmene Zakljucaj(PlanTmp plan, int rb, bool zakljucana)
        {
            VoznjaAuta v = TmpPrikazPrevoza.Voznja(plan, rb);
            if (v == null) return IshodIzmene.Odbijeno("Vožnja više ne postoji u planu.");
            v.Zakljucana = zakljucana;
            if (zakljucana) ZakljucajRanije(plan, v); else v.Rucno = false;
            return new IshodIzmene();
        }

        private string Naziv(int st) { return U.Kontekst.Naziv(st); }

        private Clan Napravi(PlanTmp plan, PutovanjeOsobe q)
        {
            var c = new Clan { P = q, Naj = DateTime.MinValue, Rok = DateTime.MaxValue };
            List<RadnikTmp> smene = U.Osoblje == null ? new List<RadnikTmp>() : U.Osoblje.Radnici.Where(r => r.Osoba.DeSifra == q.DeSifra).ToList();
            c.Vozi = smene.Any(r => r.Osoba.Auto);
            DateTime merilo = q.Rok ?? q.Polazak;
            if (q.Svrha == SvrhaPuta.Dolazak)
            {
                RadnikTmp r = TmpPrevozPlana.Radnik(smene, merilo, U.Parametri.SmenaNajranijeMin);
                if (r != null) c.Naj = r.Od > plan.Od && merilo >= r.Od.AddMinutes(U.Parametri.SmenaNajranijeMin) ? r.Od : plan.Od;
            }
            else
            {
                List<DateTime> kraj = plan.Osoblje.Where(m => m.DeSifra == q.DeSifra && !m.Nedostaje).Select(m => TmpPrikazPrevoza.Kraj(plan, m)).Where(t => t <= merilo.AddMinutes(1)).ToList();
                if (kraj.Count > 0) c.Naj = kraj.Max().AddMinutes(q.Svrha == SvrhaPuta.Povratak ? U.Parametri.PrimopredajaMin : 0);
            }
            if (q.Svrha != SvrhaPuta.Povratak) c.Rok = q.Rok ?? q.Dolazak;
            // Deo puta sa presedanjem: vremena drži onaj drugi deo, ko god da ga vozi.
            PutovanjeOsobe pre = TmpPrikazPrevoza.Prethodno(plan, q), dalje = TmpPrikazPrevoza.Nastavak(plan, q);
            if (pre != null && pre.Dolazak > c.Naj) c.Naj = pre.Dolazak;
            if (dalje != null) c.Rok = q.Svrha == SvrhaPuta.Dolazak ? dalje.Polazak.AddMinutes(-U.Parametri.PresedanjeRezervaMin) : dalje.Polazak;
            return c;
        }

        internal IshodIzmene Upisi(PlanTmp plan, UnosVoznje n)
        {
            if (U.Putevi == null) return IshodIzmene.Odbijeno("Tabela puteva nije upisana, pa se prevoz osoblja ne planira.");
            VoznjaAuta stara = TmpPrikazPrevoza.Voznja(plan, n.RB);
            if (n.RB.HasValue && stara == null) return IshodIzmene.Odbijeno("Vožnja više ne postoji u planu.");
            if (!n.VoziloID.HasValue) return IshodIzmene.Odbijeno("Izabrati službeni automobil.");
            AutoPlana a = plan.Automobili.Concat(U.Automobili).FirstOrDefault(q => q.ID == n.VoziloID.Value);
            if (a == null || !a.StanicaID.HasValue) return IshodIzmene.Odbijeno("Ne zna se gde je izabrani automobil. Prvo upisati gde je.");
            if (!a.UPlanu || U.Automobili.Any(q => q.ID == a.ID && !q.UPlanu)) return IshodIzmene.Odbijeno(a.Registracija + " nije u planu.");
            List<Clan> ljudi = n.Putovanja.Distinct().Select(rb => plan.Putovanja.FirstOrDefault(q => q.RB == rb)).Where(q => q != null && q.Svrha != SvrhaPuta.Vozi && q.OdID != q.DoID).Select(q => Napravi(plan, q)).ToList();
            if (ljudi.Count == 0) return IshodIzmene.Odbijeno("Izabrati bar jednog putnika.");

            DateTime pocetak = stara != null ? stara.Polazak : ljudi.Min(c => c.P.Nacin == NacinPuta.Nema && c.Rok < DateTime.MaxValue ? U.Putevi.Krece(c.P.OdID, c.P.DoID, c.Rok) : c.P.Polazak);
            int gde = a.StanicaID.Value;
            DateTime slobodan = a.SlobodanOd > plan.Od ? a.SlobodanOd : plan.Od;
            VoznjaAuta pre = plan.Voznje.Where(q => q != stara && q.VoziloID == a.ID && q.Polazak < pocetak).OrderByDescending(q => q.Polazak).FirstOrDefault();
            if (pre != null) { gde = pre.DoID; slobodan = pre.Dolazak.AddMinutes(U.Parametri.PrimopredajaMin); }

            RadnikTmp kolega = null;
            if (n.VozacID.HasValue && ljudi.All(c => c.P.DeSifra != n.VozacID.Value))
            {
                List<RadnikTmp> smene = U.Osoblje.Radnici.Where(r => r.Osoba.DeSifra == n.VozacID.Value).ToList();
                if (smene.Count == 0) return IshodIzmene.Odbijeno("Izabrani vozač nije u spisku raspoloživih.");
                if (!smene[0].Osoba.Auto) return IshodIzmene.Odbijeno(smene[0].Osoba.Naziv + " nema dozvolu za službeni automobil (polje AUTO na formi Osoblje).");
                kolega = smene.FirstOrDefault(r => r.Redovni && r.Od <= pocetak && r.Do > pocetak && r.OJ == gde);
                if (kolega == null) return IshodIzmene.Odbijeno(smene[0].Osoba.Naziv + " tada nije u smeni u st. " + Naziv(gde) + ", gde je automobil.");
                if (plan.Osoblje.Any(m => m.DeSifra == n.VozacID && m.Od < kolega.Do && m.Do > kolega.Od)) return IshodIzmene.Odbijeno(smene[0].Osoba.Naziv + " u toj smeni već ima zadatak.");
            }
            else if (n.VozacID.HasValue && !ljudi.First(c => c.P.DeSifra == n.VozacID.Value).Vozi) return IshodIzmene.Odbijeno(ljudi.First(c => c.P.DeSifra == n.VozacID.Value).P.Osoba + " nema dozvolu za službeni automobil (polje AUTO na formi Osoblje).");

            var st = new List<int> { gde };
            var uAutu = new List<Clan>();
            foreach (Clan c in ljudi.OrderBy(c => c.Rok < DateTime.MaxValue ? c.Rok : c.Naj)) { Umetni(st, uAutu, c); uAutu.Add(c); }
            if (kolega != null && st[st.Count - 1] != gde) st.Add(gde);
            for (int i = 0; i < st.Count - 1; i++)
            {
                List<Clan> tu = uAutu.Where(c => c.Od <= i && c.Do > i).ToList();
                if (tu.Count + (kolega == null ? 0 : 1) > U.Parametri.AutoMesta) return IshodIzmene.Odbijeno("U automobilu može najviše " + U.Parametri.AutoMesta + " ljudi.");
                if (kolega == null && tu.Count == 0) return IshodIzmene.Odbijeno(a.Registracija + " je tada u st. " + Naziv(st[i]) + ", a niko ga ne vozi do st. " + Naziv(st[i + 1]) + ".");
                if (kolega == null && !tu.Any(c => c.Vozi)) return IshodIzmene.Odbijeno("Od st. " + Naziv(st[i]) + " do st. " + Naziv(st[i + 1]) + " u automobilu nema nikoga sa dozvolom.");
                if (!U.Putevi.Km(st[i], st[i + 1]).HasValue) return IshodIzmene.Odbijeno("Nema puta automobilom od st. " + Naziv(st[i]) + " do st. " + Naziv(st[i + 1]) + ".");
            }

            DateTime[] dol = null, pol = null;
            string razlog = null;
            for (int k = 0; k <= NajdaljeMin && dol == null; k += KorakMin)
                foreach (DateTime t in k == 0 ? new[] { pocetak } : new[] { pocetak.AddMinutes(-k), pocetak.AddMinutes(k) })
                    if (dol == null && t >= slobodan) Vremena(st, uAutu, t, out dol, out pol, ref razlog);
            if (dol == null) return IshodIzmene.Odbijeno(razlog ?? a.Registracija + " tada nije slobodan (slobodan je od " + slobodan.ToString("dd.MM. HH:mm") + ").");
            if (kolega != null && dol[st.Count - 1] > kolega.Do) return IshodIzmene.Odbijeno(kolega.Osoba.Naziv + " ne bi vratio automobil do kraja smene (" + kolega.Do.ToString("HH:mm") + ").");
            VoznjaAuta posle = plan.Voznje.Where(q => q != stara && q.VoziloID == a.ID && (q.Zakljucana || q.Rucno) && q.Polazak >= pocetak).OrderBy(q => q.Polazak).FirstOrDefault();
            if (posle != null && (posle.OdID != st[st.Count - 1] || posle.Polazak < dol[st.Count - 1])) return IshodIzmene.Odbijeno(a.Registracija + " ima zaključanu vožnju u " + posle.Polazak.ToString("dd.MM. HH:mm") + " iz st. " + Naziv(posle.OdID) + ", a ova vožnja ga ne ostavlja tamo na vreme.");

            var v = new VoznjaAuta { RB = stara != null ? stara.RB : plan.Voznje.Count == 0 ? 1 : plan.Voznje.Max(q => q.RB) + 1, VoziloID = a.ID, Oznaka = a.Registracija, Rucno = true, Zakljucana = n.Zakljucana };
            int? vozac = null;
            for (int i = 0; i < st.Count; i++)
            {
                if (i == st.Count - 1) vozac = null;
                else if (kolega != null) vozac = kolega.Osoba.DeSifra;
                else
                {
                    List<Clan> tu = uAutu.Where(c => c.Od <= i && c.Do > i && c.Vozi).ToList();
                    if (tu.Any(c => c.P.DeSifra == n.VozacID)) vozac = n.VozacID;
                    else if (tu.All(c => c.P.DeSifra != vozac)) vozac = tu.OrderByDescending(c => c.Do).ThenBy(c => c.P.DeSifra).First().P.DeSifra;
                }
                v.Mesta.Add(new MestoVoznje { StanicaID = st[i], Dolazak = dol[i], Polazak = pol[i], VozacID = vozac, Km = i == 0 ? 0 : U.Putevi.Km(st[i - 1], st[i]).Value });
                if (i > 0 && U.Putevi.Procena(st[i - 1], st[i])) v.Procena = true;
            }
            if (kolega != null) v.Putnici.Add(new PutnikVoznje { DeSifra = kolega.Osoba.DeSifra, Osoba = kolega.Osoba.Naziv, OdRB = 1, DoRB = st.Count });
            v.Putnici.AddRange(uAutu.OrderBy(c => c.Od).ThenBy(c => c.P.DeSifra).Select(c => new PutnikVoznje { DeSifra = c.P.DeSifra, Osoba = c.P.Osoba, OdRB = c.Od + 1, DoRB = c.Do + 1 }));

            // Ko je prebačen u ovu vožnju više nije u onoj u kojoj je bio.
            foreach (Clan c in uAutu.Where(c => c.P.VoznjaRB.HasValue && c.P.VoznjaRB != v.RB))
            {
                VoznjaAuta bila = TmpPrikazPrevoza.Voznja(plan, c.P.VoznjaRB);
                if (bila != null) bila.Putnici.RemoveAll(q => q.DeSifra == c.P.DeSifra && bila.Mesta[q.OdRB - 1].StanicaID == c.P.OdID);
            }
            plan.Voznje.Remove(stara);
            plan.Voznje.Add(v);
            ZakljucajRanije(plan, v);
            return new IshodIzmene { ZadatakRB = uAutu.Select(c => c.P.ZadatakRB).FirstOrDefault(q => q.HasValue) };
        }

        private double Minuta(int od, int doS)
        {
            DateTime t = new DateTime(2026, 12, 20, 12, 0, 0), s = U.Putevi.Stize(od, doS, t);
            return s == DateTime.MaxValue ? 1e6 : (s - t).TotalMinutes;
        }

        // Ulazak i izlazak na mesta koja najmanje produžavaju put.
        private void Umetni(List<int> st, List<Clan> u, Clan c)
        {
            List<int> naj = null;
            double cena = double.MaxValue;
            int mestoOd = 0, mestoDo = 0;
            bool novOd = false, novDo = false;
            for (int i = 0; i <= st.Count; i++)
                foreach (bool nov in new[] { false, true })
                {
                    if (nov ? i == 0 : i == st.Count || st[i] != c.P.OdID) continue;
                    var s1 = new List<int>(st);
                    if (nov) s1.Insert(i, c.P.OdID);
                    for (int j = i + 1; j <= s1.Count; j++)
                        foreach (bool nov2 in new[] { false, true })
                        {
                            if (!nov2 && (j == s1.Count || s1[j] != c.P.DoID)) continue;
                            var s2 = new List<int>(s1);
                            if (nov2) s2.Insert(j, c.P.DoID);
                            double m = 0;
                            bool ista = false;
                            for (int k = 1; k < s2.Count; k++) { m += Minuta(s2[k - 1], s2[k]); ista |= s2[k - 1] == s2[k]; }
                            if (ista || m >= cena - 1e-6) continue;
                            cena = m; naj = s2; novOd = nov; novDo = nov2; mestoOd = i; mestoDo = j;
                        }
                }
            foreach (Clan x in u)
            {
                if (novOd) { if (x.Od >= mestoOd) x.Od++; if (x.Do >= mestoOd) x.Do++; }
                if (novDo) { if (x.Od >= mestoDo) x.Od++; if (x.Do >= mestoDo) x.Do++; }
            }
            st.Clear();
            st.AddRange(naj);
            c.Od = mestoOd;
            c.Do = mestoDo;
        }

        private void Vremena(List<int> st, List<Clan> u, DateTime polazak, out DateTime[] dol, out DateTime[] pol, ref string razlog)
        {
            var d = new DateTime[st.Count];
            var p = new DateTime[st.Count];
            dol = pol = null;
            for (int i = 0; i < st.Count; i++)
            {
                d[i] = i == 0 ? polazak : U.Putevi.Stize(st[i - 1], st[i], p[i - 1]);
                p[i] = d[i];
                foreach (Clan c in u.Where(c => c.Od == i && c.Naj > p[i])) p[i] = c.Naj;
                // Ne kreće se ranije samo da bi se usput čekalo.
                if (i == 0 ? p[i] > d[i] : (p[i] - d[i]).TotalMinutes > U.Parametri.AutoSkretanjeMin) { razlog = razlog ?? u.First(c => c.Od == i && c.Naj == p[i]).P.Osoba + " je slobodan tek u " + p[i].ToString("dd.MM. HH:mm") + "."; return; }
                Clan kasni = u.FirstOrDefault(c => c.Do == i && d[i] > c.Rok);
                if (kasni != null) { razlog = kasni.P.Osoba + " bi stigao u " + d[i].ToString("HH:mm") + ", a mora do " + kasni.Rok.ToString("HH:mm") + "."; return; }
            }
            dol = d;
            pol = p;
        }
    }
}
