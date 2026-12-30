using System;
using System.Collections.Generic;
using System.Linq;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.TmpPlan
{
    // Veza plana i prevoza: ko u planu gde počinje i završava, i upis vožnji i putovanja u plan.
    internal static class TmpPrevozPlana
    {
        // Konačan plan i brži račun dok se bira između više rasporeda; svaki niz ide na svom jezgru, a uzima se najjeftiniji.
        internal const int Koraka = 1000, KorakaIzbor = 150;
        private const int Nizova = 6, NizovaIzbor = 2;
        private static int BrojNizova(int koraka) { return koraka <= KorakaIzbor ? NizovaIzbor : Nizova; }      // pri izboru se više planova računa uporedo
        internal const double NovaSmenaH = 8;

        private sealed class Stavka
        {
            internal int Sifra;
            internal DeoRada D;
            internal MestoOsoblja M;
        }

        // Smena iz turnusa kojoj pripada rad; mašinovođa sme da preuzme SMENA_NAJRANIJE_MIN pre početka turnusa.
        internal static RadnikTmp Radnik(IEnumerable<RadnikTmp> njegove, DateTime od, double ranijeMin)
        {
            RadnikTmp naj = null;
            foreach (RadnikTmp r in njegove)
            {
                if (!r.OJ.HasValue || r.Do <= od || r.Od.AddMinutes(r.Redovni ? -ranijeMin : 0) > od) continue;
                if (naj == null || (r.Redovni && !naj.Redovni) || (r.Redovni == naj.Redovni && r.Od < naj.Od && naj.Od > od)) naj = r;
            }
            return naj;
        }

        private static List<RadOsobe> Smene(IEnumerable<Stavka> stavke, UlazPlana u, TmpMreza mreza, Func<int, IEnumerable<RadnikTmp>> radnici)
        {
            var r = new List<RadOsobe>();
            double ranije = u.Parametri.SmenaNajranijeMin;
            foreach (var g in stavke.GroupBy(s => s.Sifra).OrderBy(g => g.Key))
            {
                RadOsobe o = null, pre = null;
                DeoRada zadnji = null;
                foreach (Stavka s in g.OrderBy(q => q.D.Od).ThenBy(q => q.D.Do))
                {
                    if (o == null || (s.D.Od - zadnji.Do).TotalHours >= NovaSmenaH)
                    {
                        RadnikTmp x = Radnik(radnici(s.Sifra), s.D.Od, ranije);
                        // Ručno upisan van svoje smene: polazi iz OJ da stigne na vreme.
                        if (x == null)
                        {
                            RadnikTmp bilo = radnici(s.Sifra).FirstOrDefault(q => q.OJ.HasValue);
                            if (bilo == null) break;
                            x = new RadnikTmp { Osoba = bilo.Osoba, OJ = s.M == null ? bilo.OJ : s.M.OJStanicaID ?? bilo.OJ, Izvor = IzvorOsobe.Rucno, Od = s.D.Od.AddHours(-12), Do = s.D.Od.AddHours(12) };
                        }
                        pre = o;
                        o = new RadOsobe { R = x, Uloga = s.M == null ? PonudaOsoblja.UlogaMasinovodja : s.M.Uloga, Obavezan = false, Posada = false, Krece = KreceNajranije(u, x, s.D.Od) };
                        if (pre != null)
                        {
                            // Prethodna smena ga vraća dovoljno rano da se u OJ odmori, a na ovu kreće tek posle toga.
                            double odmor = u.Osoblje.OdmorPosleSmeneH;
                            int oj = x.OJ.Value;
                            DateTime kuci = mreza.Odmoran(zadnji.Do, zadnji.DoID, oj, 0), najkasnije = oj == s.D.OdID ? s.D.Od : u.Putevi.Krece(oj, s.D.OdID, s.D.Od.AddMinutes(-u.Parametri.PrimopredajaMin));
                            if (najkasnije == DateTime.MinValue) najkasnije = s.D.Od;       // nema puta između te dve stanice
                            DateTime krece = najkasnije.AddMinutes(-u.Parametri.AutoSkretanjeMin);
                            if (krece < kuci.AddHours(odmor)) krece = kuci.AddHours(odmor);
                            if (krece > najkasnije) krece = najkasnije;             // ručni raspored bez dovoljno odmora
                            if (krece > o.Krece) o.Krece = krece;
                            pre.Vrati = o.Krece.AddHours(-odmor) > kuci ? o.Krece.AddHours(-odmor) : kuci;
                        }
                        r.Add(o);
                        zadnji = null;
                    }
                    if (s.M == null || s.M.Uloga == PonudaOsoblja.UlogaMasinovodja) o.Obavezan = true;
                    if (s.M == null || s.M.LokomotivaID.HasValue) o.Posada = true;
                    if (zadnji != null && zadnji.Lok == s.D.Lok && zadnji.DoID == s.D.OdID) { zadnji.DoID = s.D.DoID; if (s.D.Do > zadnji.Do) zadnji.Do = s.D.Do; continue; }
                    zadnji = new DeoRada { OdID = s.D.OdID, DoID = s.D.DoID, Od = s.D.Od, Do = s.D.Do, Lok = s.D.Lok, RB = s.D.RB };
                    o.Delovi.Add(zadnji);
                }
            }
            return r;
        }

        // Redovni koji preuzima oko početka svog turnusa polazi ranije, koliko treba da stigne.
        internal static DateTime KreceNajranije(UlazPlana u, RadnikTmp r, DateTime prvi) { return u.KreceIzOJ(r, r.Redovni && prvi < r.Od.AddMinutes(u.Parametri.SmenaNajranijeMin)); }

        // Dok pretraga radi: mašinovođe iz rasporeda lokomotiva.
        internal static List<RadOsobe> Masinovodje(List<ZadatakPlana> zadaci, UlazPlana u, TmpLjudi ljudi)
        {
            return Smene(zadaci.SelectMany(z => z.Lokomotive.Where(l => l.Vozac.HasValue && ljudi.PoSifri.ContainsKey(l.Vozac.Value)).Select(l => new Stavka { Sifra = l.Vozac.Value, D = new DeoRada { OdID = z.OdID, DoID = z.DoID, Od = z.Polazak, Do = z.Dolazak, Lok = l.LokomotivaID, RB = z.RB } })), u, ljudi.Mreza, s => ljudi.PoSifri[s].Smene);
        }

        // Gotov plan: svi ljudi na zadacima.
        internal static List<RadOsobe> Svi(PlanTmp plan, UlazPlana u, TmpLjudi ljudi)
        {
            var rb = plan.Zadaci.GroupBy(z => z.RB).ToDictionary(g => g.Key, g => g.First());
            return Smene(plan.Osoblje.Where(m => m.DeSifra.HasValue && !m.Nedostaje).Select(m =>
            {
                ZadatakPlana z;
                DateTime doV = m.LokomotivaID.HasValue && rb.TryGetValue(m.ZadatakRB, out z) && z.Dolazak < m.Do ? z.Dolazak : m.Do;
                return new Stavka { Sifra = m.DeSifra.Value, M = m, D = new DeoRada { OdID = m.StanicaOdID, DoID = m.StanicaDoID, Od = m.Od, Do = doV, Lok = m.LokomotivaID, RB = m.ZadatakRB } };
            }), u, ljudi.Mreza, s => ljudi.Radnici.Where(q => q.Osoba.DeSifra == s));
        }

        // Vožnje i putovanja za gotov plan. Zaključane i ručno izmenjene vožnje ostaju, a ostalo se računa oko njih.
        internal static ResenjePrevoza Primeni(PlanTmp plan, UlazPlana u, TmpLjudi ljudi, int koraka = Koraka)
        {
            var fiksne = plan.Voznje.Where(v => v.Zakljucana || v.Rucno).ToList();
            plan.Automobili = Automobili(plan, u);
            plan.Voznje = new List<VoznjaAuta>();
            plan.Putovanja = new List<PutovanjeOsobe>();
            plan.OdbaceneVoznje = new List<string>();
            var prevoz = new TmpPrevoz(u, plan.Automobili, u.SviKrenuli);
            if (!prevoz.Radi || u.Osoblje == null) return new ResenjePrevoza();
            // Isključen automobil ne vozi, ni kad je vožnja bila zaključana.
            fiksne.RemoveAll(v => v.VoziloID.HasValue && u.Automobili.Any(a => a.ID == v.VoziloID.Value && a.Iskljucen));
            ResenjePrevoza r = prevoz.Resi(Svi(plan, u, ljudi), plan.Zadaci, fiksne, koraka, BrojNizova(koraka));
            plan.Voznje = r.Voznje;
            plan.Putovanja = r.Putovanja;
            plan.Mere.Prevoz(r);
            plan.OdbaceneVoznje = prevoz.Odbacene;
            OdDolaska(plan, u);
            return r;
        }

        // Dežurnom i čoveku na poziv smena teče od dolaska u stanicu (dorada v6). Pauza posle poslednjeg voza ne prelazi njen kraj.
        private static void OdDolaska(PlanTmp plan, UlazPlana u)
        {
            foreach (var g in plan.Osoblje.Where(m => m.DeSifra.HasValue && m.SmenaOd.HasValue && (m.Izvor == IzvorOsobe.Dezurstvo || m.Izvor == IzvorOsobe.NaPoziv)).GroupBy(m => new { m.DeSifra, m.SmenaOd }).Select(q => q.OrderBy(m => m.Od).ToList()).ToList())
            {
                PutovanjeOsobe d = plan.Putovanja.Where(q => q.DeSifra == g[0].DeSifra && q.Svrha == SvrhaPuta.Dolazak && q.Nacin != NacinPuta.Nema && q.DoID == g[0].StanicaOdID && q.Dolazak <= g[0].Od).OrderByDescending(q => q.Dolazak).FirstOrDefault();
                DateTime od = d == null || (g[0].Od - d.Dolazak).TotalHours > u.Parametri.MaxRadPozivH ? g[0].Od : d.Dolazak, doV = od.AddHours(u.Parametri.MaxRadPozivH);
                foreach (MestoOsoblja m in g)
                {
                    m.SmenaOd = od;
                    m.SmenaDo = doV;
                    ZadatakPlana z = m.LokomotivaID.HasValue && m.Do > doV ? plan.Zadatak(m.ZadatakRB) : null;
                    if (z != null) m.Do = z.Dolazak > doV ? (z.Dolazak < m.Do ? z.Dolazak : m.Do) : doV;
                }
            }
        }

        // Gruba ocena plana pre raspoređivanja ostalih: koliko mašinovođa ne bi stiglo na posao i koliko se ne bi vratilo.
        internal static ResenjePrevoza Brzo(PlanTmp plan, UlazPlana u, TmpLjudi ljudi)
        {
            return new TmpPrevoz(u, u.Automobili, u.SviKrenuli).Resi(Masinovodje(plan.Zadaci, u, ljudi), plan.Zadaci, null, 40, 1);
        }

        // Ko bi vozio mašinovođe kad niko osim njih ne bi imao posao.
        internal static HashSet<int> Vozaci(PlanTmp plan, UlazPlana u, TmpLjudi ljudi, int koraka = Koraka)
        {
            ResenjePrevoza r = new TmpPrevoz(u, plan.Automobili, u.SviKrenuli).Resi(Masinovodje(plan.Zadaci, u, ljudi), plan.Zadaci, null, koraka, BrojNizova(koraka));
            return new HashSet<int>(r.Putovanja.Where(p => p.Svrha == SvrhaPuta.Vozi).Select(p => p.DeSifra));
        }

        // Nov plan uzima trenutno stanje. Pri preračunu automobil ostaje gde je bio na početku plana (GPS se od tada pomerio), osim ako je
        // korisnik upisao mesto ili ga isključio.
        private static List<AutoPlana> Automobili(PlanTmp plan, UlazPlana u)
        {
            if (!u.SviKrenuli.HasValue || plan.Automobili.Count == 0) return u.Automobili.Select(a => a.Kopija()).ToList();
            var l = new List<AutoPlana>();
            foreach (AutoPlana n in u.Automobili)
            {
                AutoPlana bio = plan.Automobili.FirstOrDefault(q => q.ID == n.ID);
                bool upisano = n.IzvorPozicije == "RUCNO" && (bio == null || bio.IzvorPozicije != "RUCNO" || bio.StanicaID != n.StanicaID || bio.SlobodanOd != n.SlobodanOd);
                bool vracen = bio != null && bio.IzvorPozicije == "RUCNO" && n.IzvorPozicije != "RUCNO";
                l.Add((bio == null || upisano || vracen || n.Iskljucen || bio.Iskljucen || !bio.UPlanu ? n : bio).Kopija());
            }
            // Automobil koji GPS više ne vraća, a plan ga koristi.
            l.AddRange(plan.Automobili.Where(q => u.Automobili.All(n => n.ID != q.ID) && !q.Iskljucen).Select(q => q.Kopija()));
            return l;
        }

        internal const string BezPovratka = "nema povratka", BezPrevoza = "nema prevoza", PredugRad = "rad i put preko 14 h", Auto = "automobil nije u planu";
        internal const string DugaSmena = "rad duži od 13 h", Odbacena = "zaključana vožnja je izašla iz plana";
        private const double NajduzeRadIPutH = 14, NajduziRadH = 13;

        internal static IEnumerable<ProblemPlana> Upozorenja(PlanTmp plan, UlazPlana u)
        {
            foreach (string s in plan.OdbaceneVoznje) yield return new ProblemPlana { Vrsta = VrstaProblema.Upozorenje, Razlog = Odbacena, Opis = s + "." };
            foreach (PutovanjeOsobe p in plan.Putovanja.Where(q => q.Nacin == NacinPuta.Nema))
                yield return new ProblemPlana { Vrsta = VrstaProblema.Upozorenje, Razlog = p.Svrha == SvrhaPuta.Povratak ? BezPovratka : BezPrevoza, ZadatakRB = p.ZadatakRB, Opis = p.Osoba + " (" + TaskOsoba.NazivUloge(p.Uloga).ToLower() + "), " + p.Polazak.ToString("dd.MM. HH:mm") + ": " + p.Napomena + "." };
            // Od preuzimanja do kraja poslednje vožnje, npr. kad naredna smena preuzme dva sata ranije.
            foreach (var g in plan.Osoblje.Where(m => m.DeSifra.HasValue && m.SmenaOd.HasValue).GroupBy(m => new { m.DeSifra, m.SmenaOd }).OrderBy(g => g.Key.DeSifra).ThenBy(g => g.Key.SmenaOd))
            {
                DateTime od = g.Min(m => m.Od), doV = g.Max(m => { ZadatakPlana z = plan.Zadatak(m.ZadatakRB); return m.LokomotivaID.HasValue && z != null && z.Dolazak < m.Do ? z.Dolazak : m.Do; });
                if ((doV - od).TotalHours <= NajduziRadH + 0.01) continue;
                MestoOsoblja prvi = g.OrderBy(m => m.Od).First();
                yield return new ProblemPlana { Vrsta = VrstaProblema.Upozorenje, Razlog = DugaSmena, ZadatakRB = prvi.ZadatakRB, LokomotivaID = prvi.LokomotivaID, Opis = prvi.Osoba + ": radi od " + od.ToString("dd.MM. HH:mm") + " do " + doV.ToString("dd.MM. HH:mm") + " (" + (doV - od).TotalHours.ToString("0.#") + " h)." };
            }
            // Od polaska iz OJ do povratka; ko radi u dve smene računa se za svaku posebno.
            foreach (var g in plan.Putovanja.Where(q => q.Svrha != SvrhaPuta.Vozi).GroupBy(q => q.DeSifra).OrderBy(g => g.Key))
            {
                DateTime? od = null;
                PutovanjeOsobe zadnji = null;
                foreach (PutovanjeOsobe p in g.OrderBy(q => q.Polazak).ThenBy(q => q.Dolazak).Concat(new PutovanjeOsobe[] { null }))
                {
                    // Drugi deo dolaska sa presedanjem nastavlja isti put.
                    if (p != null && p.Svrha == SvrhaPuta.Dolazak && od.HasValue && TmpPrikazPrevoza.Prethodno(plan, p) != null) { zadnji = p; continue; }
                    if (p == null || p.Svrha == SvrhaPuta.Dolazak)
                    {
                        if (od.HasValue && zadnji != null && (zadnji.Dolazak - od.Value).TotalHours > NajduzeRadIPutH)
                            yield return new ProblemPlana { Vrsta = VrstaProblema.Upozorenje, Razlog = PredugRad, ZadatakRB = zadnji.ZadatakRB, Opis = zadnji.Osoba + ": iz OJ kreće " + od.Value.ToString("dd.MM. HH:mm") + ", a vraća se " + zadnji.Dolazak.ToString("dd.MM. HH:mm") + " (" + (zadnji.Dolazak - od.Value).TotalHours.ToString("0.#") + " h)." };
                        if (p != null) od = p.Polazak;
                    }
                    zadnji = p;
                }
            }
            foreach (AutoPlana a in plan.Automobili.Where(q => !q.UPlanu)) yield return new ProblemPlana { Vrsta = VrstaProblema.Podaci, Razlog = Auto, Opis = a.Oznaka + ": " + a.Razlog };
        }
    }
}
