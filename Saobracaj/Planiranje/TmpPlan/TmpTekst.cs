using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.TmpPlan
{
    internal sealed class OpcijeTeksta
    {
        internal bool Trajanja = true, Vremena, Osoblje = true;
    }

    // Komad pasusa vezan za zadatak, da klik na tekst označi zadatak.
    internal sealed class KomadTeksta
    {
        internal string Tekst;
        internal int? ZadatakRB;
        internal bool Upozorenje;
    }

    internal sealed class PasusPlana
    {
        internal List<int> Lokomotive = new List<int>();
        internal List<KomadTeksta> Komadi = new List<KomadTeksta>();
        internal string Tekst { get { return string.Concat(Komadi.Select(k => k.Tekst)); } }
    }

    // Tekst plana (odeljak 7 zahteva): uvek se pravi iz zadataka, nikad se ne čuva.
    internal sealed class TmpTekst
    {
        private readonly PlanTmp plan;
        private readonly Func<int, string> naziv, genitiv;
        private readonly OpcijeTeksta o;

        internal TmpTekst(PlanTmp p, Func<int, string> nazivStanice, Func<int, string> genitivStanice, OpcijeTeksta opcije = null)
        {
            plan = p;
            naziv = nazivStanice;
            genitiv = genitivStanice;
            o = opcije ?? new OpcijeTeksta();
        }

        internal List<PasusPlana> Pasusi()
        {
            var l = new List<PasusPlana>();
            var uzete = new HashSet<int>();
            foreach (LokomotivaPlana lok in plan.Lokomotive.Where(x => plan.Operatika == null ? x.UPlanu || plan.ZaLok(x.ID).Any() : plan.Operatika.Lokomotive.Contains(x.ID) || plan.ZaLok(x.ID).Any(z => !z.Stajanje)).OrderBy(Mesto).ThenBy(x => x.Oznaka, StringComparer.Ordinal))
            {
                if (!uzete.Add(lok.ID)) continue;
                var grupa = new List<LokomotivaPlana> { lok };
                string kljuc = Redosled(lok);
                if (kljuc.Length > 0)
                    foreach (LokomotivaPlana x in plan.Lokomotive.Where(q => !uzete.Contains(q.ID) && q.StanicaID == lok.StanicaID && Redosled(q) == kljuc).OrderBy(Mesto).ThenBy(q => q.Oznaka, StringComparer.Ordinal).ToList()) { grupa.Add(x); uzete.Add(x.ID); }
                l.Add(Pasus(grupa));
            }
            List<LokomotivaPlana> van = plan.Lokomotive.Where(x => x.Iskljucena && !uzete.Contains(x.ID)).OrderBy(x => x.Oznaka, StringComparer.Ordinal).ToList();
            if (van.Count > 0)
            {
                var p = new PasusPlana { Lokomotive = van.Select(x => x.ID).ToList() };
                Dodaj(p, "Isključene iz plana – ", null);
                Dodaj(p, string.Join("; ", van.Select(x => x.Oznaka + " (" + x.Razlog.Substring(LokomotivaPlana.OznakaIskljucene.Length) + ")")) + ".", null);
                l.Add(p);
            }
            if (o.Osoblje) Prevoz(l);
            return l;
        }

        // Plan-Operatika: lokomotive redom kojim su u nalepljenom tekstu, a na kraju one koje je dodao korisnik.
        private int Mesto(LokomotivaPlana l)
        {
            int i = plan.Operatika == null ? 0 : plan.Operatika.Lokomotive.IndexOf(l.ID);
            return i < 0 ? int.MaxValue : i;
        }

        // ---------- prevoz osoblja (dorada v4) ----------

        internal const string OznakaPrevoza = "Prevoz osoblja";

        private bool ImaPrevoz { get { return plan.Putovanja.Count > 0; } }

        private int? Zadatak(VoznjaAuta v) { return plan.Putovanja.Where(q => q.VoznjaRB == v.RB && q.ZadatakRB.HasValue).OrderBy(q => q.Polazak).Select(q => q.ZadatakRB).FirstOrDefault(); }

        // Posle lokomotiva: po jedan pasus za svaki automobil, pa svojim automobilom, našim vozom i ko nema prevoz.
        private void Prevoz(List<PasusPlana> l)
        {
            foreach (var g in plan.Voznje.Where(v => v.VoziloID.HasValue).GroupBy(v => v.VoziloID.Value).OrderBy(g => g.Min(v => v.Polazak)).ThenBy(g => g.Key))
            {
                var p = new PasusPlana();
                Dodaj(p, OznakaPrevoza + ", " + g.First().Oznaka + " – ", null);
                List<VoznjaAuta> v = g.OrderBy(q => q.Polazak).ToList();
                for (int i = 0; i < v.Count; i++) Dodaj(p, (i == 0 ? "" : " ") + Voznja(v[i]) + ".", Zadatak(v[i]));
                Dodaj(p, " Ostaje u st. " + naziv(v[v.Count - 1].DoID) + ".", null);
                l.Add(p);
            }
            Spisak(l, "svojim automobilom (predlog)", plan.Voznje.Where(v => v.VlasnikID.HasValue).OrderBy(v => v.Polazak).Select(v => Tuple.Create(TmpPrikazPrevoza.Vozaci(v) + " " + Vremena(v.Polazak, v.Dolazak) + " " + naziv(v.OdID) + " – " + naziv(v.DoID), Zadatak(v))));
            Spisak(l, "našim vozom", plan.Putovanja.Where(q => q.Nacin == NacinPuta.Voz).Select(q => Tuple.Create(q.Osoba + " " + Vremena(q.Polazak, q.Dolazak) + " " + naziv(q.OdID) + " – " + naziv(q.DoID) + TmpPrikazPrevoza.Cime(plan, q).Replace("našim vozom", ""), q.ZadatakRB)));
            Spisak(l, "bez prevoza", plan.Putovanja.Where(q => q.Nacin == NacinPuta.Nema).Select(q => Tuple.Create(q.Osoba + ", " + SvrhaPuta.Naziv(q.Svrha) + " iz st. " + naziv(q.OdID) + " do " + genitiv(q.DoID) + " od " + Dan(q.Polazak) + q.Polazak.ToString("HH:mm"), q.ZadatakRB)));
        }

        private void Spisak(List<PasusPlana> l, string nacin, IEnumerable<Tuple<string, int?>> redovi)
        {
            List<Tuple<string, int?>> r = redovi.ToList();
            if (r.Count == 0) return;
            var p = new PasusPlana();
            Dodaj(p, OznakaPrevoza + ", " + nacin + " – ", null);
            for (int i = 0; i < r.Count; i++) Dodaj(p, (i == 0 ? "" : " ") + r[i].Item1 + (i == r.Count - 1 ? "." : ";"), r[i].Item2);
            l.Add(p);
        }

        private string Vremena(DateTime od, DateTime doV) { return Dan(od) + od.ToString("HH:mm") + "–" + (doV.Date != od.Date ? Dan(doV) : "") + doV.ToString("HH:mm"); }

        private string Voznja(VoznjaAuta v)
        {
            int? vozac = v.Mesta[0].VozacID;
            string sa = string.Join(", ", v.Putnici.Where(q => q.OdRB == 1 && q.DeSifra != vozac).Select(q => q.Osoba));
            var t = new StringBuilder(Dan(v.Polazak) + v.Polazak.ToString("HH:mm") + " " + naziv(v.OdID) + " – " + (v.Dolazak.Date != v.Polazak.Date ? Dan(v.Dolazak) : "") + v.Dolazak.ToString("HH:mm") + " " + naziv(v.DoID) + ": vozi " + TmpPrikazPrevoza.Ime(v, vozac) + (sa.Length > 0 ? ", sa njim " + sa : ""));
            for (int i = 1; i < v.Mesta.Count - 1; i++)
            {
                MestoVoznje m = v.Mesta[i];
                t.Append("; u st. " + naziv(m.StanicaID) + " u " + m.Dolazak.ToString("HH:mm") + " " + TmpPrikazPrevoza.Izmene(v, i));
                if (m.VozacID.HasValue && m.VozacID != vozac) t.Append(", dalje vozi " + TmpPrikazPrevoza.Ime(v, m.VozacID));
                vozac = m.VozacID ?? vozac;
            }
            return t.ToString();
        }

        // Kako je mašinovođa stigao na mesto na kom preuzima lokomotivu.
        private PutovanjeOsobe Dolazak(MestoOsoblja m)
        {
            return m.Nedostaje ? null : plan.Putovanja.Where(q => q.DeSifra == m.DeSifra && (q.Svrha == SvrhaPuta.Dolazak || q.Svrha == SvrhaPuta.Prelaz) && q.DoID == m.StanicaOdID && q.Dolazak <= m.Od.AddMinutes(1) && (m.Od - q.Dolazak).TotalHours < 12).OrderByDescending(q => q.Dolazak).FirstOrDefault();
        }

        // Kuda ide kad siđe sa lokomotive.
        private PutovanjeOsobe Odlazak(MestoOsoblja m)
        {
            DateTime kraj = TmpPrikazPrevoza.Kraj(plan, m);
            return m.Nedostaje ? null : plan.Putovanja.Where(q => q.DeSifra == m.DeSifra && (q.Svrha == SvrhaPuta.Povratak || q.Svrha == SvrhaPuta.Prelaz) && q.OdID == m.StanicaDoID && q.Polazak >= kraj.AddMinutes(-1) && (q.Polazak - kraj).TotalHours < 12).OrderBy(q => q.Polazak).FirstOrDefault();
        }

        private string Vraca(PutovanjeOsobe q)
        {
            if (q.Nacin == NacinPuta.Nema) return (q.Svrha == SvrhaPuta.Povratak ? "NEMA POVRATKA do " : "NEMA PREVOZA do ") + genitiv(q.DoID);
            if (q.Nacin == NacinPuta.Tu) return "kraj rada u svojoj OJ";
            return (q.Svrha == SvrhaPuta.Povratak ? "vraća se " : "prelazi ") + TmpPrikazPrevoza.CimeSve(plan, q, genitiv) + " do " + genitiv((TmpPrikazPrevoza.Nastavak(plan, q) ?? q).DoID);
        }

        // Nova posada je došla automobilom kojim se stara vraća.
        private bool IstimAutom(PutovanjeOsobe dolazi, PutovanjeOsobe odlazi)
        {
            VoznjaAuta a = TmpPrikazPrevoza.Voznja(plan, dolazi.VoznjaRB), b = TmpPrikazPrevoza.Voznja(plan, odlazi.VoznjaRB);
            return a != null && b != null && a.VoziloID.HasValue && a.VoziloID == b.VoziloID && odlazi.Svrha == SvrhaPuta.Povratak && dolazi.Dolazak <= odlazi.Polazak;
        }

        // „ autom BG-1620-RV u 13:00, preuzima u 14:00“
        private string DolaziU(MestoOsoblja m)
        {
            PutovanjeOsobe d = Dolazak(m);
            string cime = d == null ? "" : TmpPrikazPrevoza.CimeSve(plan, d, genitiv);
            if (cime.Length == 0) return " " + UVreme(m.Od);
            return " " + cime + (d.Nacin != NacinPuta.Nema && (m.Od - d.Dolazak).TotalMinutes > StigaoRanijeMin ? " " + UVreme(d.Dolazak) + ", preuzima " + UVreme(m.Od) : " " + UVreme(m.Od));
        }

        private const int StigaoRanijeMin = 15;

        // Rečenica o silasku kad ga niko ne menja na licu mesta.
        private string Silazi(MestoOsoblja m)
        {
            PutovanjeOsobe q = Odlazak(m);
            return q == null ? null : "U st. " + naziv(m.StanicaDoID) + " " + UVreme(TmpPrikazPrevoza.Kraj(plan, m)) + " silazi " + m.Osoba + ", " + Vraca(q) + ".";
        }

        internal string Sve() { return string.Join(Environment.NewLine + Environment.NewLine, Pasusi().Select(p => p.Tekst.Replace("\n", Environment.NewLine))); }

        // Lokomotive koje rade ceo dan zajedno imaju iste zadatke, obe kao vučne.
        private string Redosled(LokomotivaPlana l)
        {
            var z = plan.ZaLok(l.ID).Where(x => !x.Stajanje).ToList();
            return z.Any(x => x.Uloga(l.ID) == UlogaLok.PreveziSe) ? "" : string.Join(",", z.Select(x => x.RB));
        }

        private PasusPlana Pasus(List<LokomotivaPlana> grupa)
        {
            LokomotivaPlana lok = grupa[0];
            var p = new PasusPlana { Lokomotive = grupa.Select(x => x.ID).ToList() };
            Dodaj(p, string.Join("/", grupa.Select(x => x.Oznaka)) + " – ", null);
            List<ZadatakPlana> z = plan.ZaLok(lok.ID).Where(x => x.Vrsta != VrstaZadatka.Cekanje && x.Vrsta != VrstaZadatka.Pauza).ToList();
            if (z.Count == 0) Dodaj(p, lok.StanicaID.HasValue ? "bez zadatka, u st. " + naziv(lok.StanicaID.Value) + "." : "bez zadatka, pozicija nije poznata.", null);
            // Pasus počinje mašinovođom koji dolazi na lokomotivu.
            foreach (ZadatakPlana x in z) foreach (string s in Masinovodje(grupa, x, true)) Dodaj(p, (p.Komadi.Count == 1 ? "" : " ") + s, x.RB);
            for (int i = 0; i < z.Count; i++)
            {
                ZadatakPlana x = z[i];
                foreach (string s in Masinovodje(grupa, x, false, true)) Dodaj(p, (p.Komadi.Count == 1 ? "" : " ") + s, x.RB);
                bool prvi = p.Komadi.Count == 1;
                var t = new StringBuilder();
                if (x.Voznja) t.Append(Voznja(grupa, x, i == 0 ? null : z.Take(i).LastOrDefault(q => q.Vrsta == VrstaZadatka.Prevoz), prvi));
                else if (x.Vrsta == VrstaZadatka.Manevra) t.Append((prvi ? "u" : "U") + " st. " + naziv(x.OdID) + Radi(x));
                else t.Append((prvi ? "raspremljena" : "Raspremljena") + " u st. " + naziv(x.OdID) + DoKada(x, i + 1 < z.Count ? z[i + 1] : null, lok.ID));
                bool upozorenje = x.Upozorenja.Count > 0;
                // Rad ili rasprema u stanici u koju lokomotiva upravo stiže idu u istu rečenicu.
                List<string> smenePosle = Masinovodje(grupa, x, false, false);
                while (i + 1 < z.Count && !z[i + 1].Voznja && z[i + 1].OdID == x.DoID && smenePosle.Count == 0 && Masinovodje(grupa, z[i + 1], false).Count == 0 && !(x.Vrsta == VrstaZadatka.Rasprema))
                {
                    ZadatakPlana n = z[++i];
                    string veza = x.Voznja ? " gde " : " i nakon toga ";
                    if (n.Vrsta == VrstaZadatka.Manevra) t.Append(veza + (x.Voznja ? "će " + (n.ManevraOpis != null && n.ManevraOpis.StartsWith("po potrebi") ? "po potrebi " : "") + "da radi " + BezPotrebe(n.ManevraOpis) : "radi " + n.ManevraOpis) + Trajanje(n));
                    else t.Append(veza + "se rasprema" + DoKada(n, i + 1 < z.Count ? z[i + 1] : null, lok.ID));
                    upozorenje |= n.Upozorenja.Count > 0;
                    x = n;
                }
                // Rasprema iz teksta za koju u planu nije ostalo vremena: lokomotiva završava poslednja.
                if (i == z.Count - 1 && x.Vrsta != VrstaZadatka.Rasprema && plan.Operatika != null && plan.Operatika.Rasprema.ContainsKey(lok.ID)) t.Append((x.Voznja ? " gde" : " i nakon toga") + " se rasprema" + DoKada(x, null, lok.ID));
                t.Append(".");
                Dodaj(p, (prvi ? "" : " ") + t, z[i].Voznja || !z[i].Stajanje ? z[i].RB : x.RB, upozorenje);
                foreach (string s in smenePosle) Dodaj(p, " " + s, z[i].RB);
            }
            if (o.Osoblje && ImaPrevoz)
                foreach (LokomotivaPlana g in grupa)
                {
                    MestoOsoblja zadnji = NjeneMasinovodje(g).OrderBy(m => m.Od).ThenBy(m => m.RB).LastOrDefault();
                    string s = zadnji == null ? null : Silazi(zadnji);
                    if (s != null) Dodaj(p, " " + s, zadnji.ZadatakRB);
                }
            string nap = string.Join(" ", grupa.Select(x => (x.Napomena ?? "").Trim()).Where(x => x.Length > 0).Distinct());
            if (nap.Length > 0) Dodaj(p, " " + nap, null);
            string os = o.Osoblje ? OstaloOsoblje(grupa) : "";
            if (os.Length > 0) Dodaj(p, "\n" + os, null);
            return p;
        }

        // Kraj raspreme znači nešto samo kada posle nje postoji zadatak; inače lokomotiva stoji do kraja plana.
        private string DoKada(ZadatakPlana rasprema, ZadatakPlana sledeci, int lok)
        {
            ZavrsnaRasprema k = null;
            if (sledeci == null && plan.Operatika != null) plan.Operatika.Rasprema.TryGetValue(lok, out k);
            if (k != null) return (k.Do.HasValue ? " do " + Vreme(k.Do.Value) : "") + (k.NaPoziv ? " na poziv" : "");
            return sledeci == null ? "" : " do " + Vreme(rasprema.Dolazak) + (sledeci.NaPoziv ? " na poziv" : "");
        }

        private static string BezPotrebe(string s) { s = s ?? ""; return s.StartsWith("po potrebi") ? s.Substring(10).Trim() : s; }

        private string Radi(ZadatakPlana x)
        {
            string opis = x.ManevraOpis ?? "manevru";
            return (opis.StartsWith("po potrebi") ? " po potrebi" : "") + " radi " + BezPotrebe(opis) + Trajanje(x);
        }

        private static void Dodaj(PasusPlana p, string t, int? rb, bool upozorenje = false) { p.Komadi.Add(new KomadTeksta { Tekst = t, ZadatakRB = rb, Upozorenje = upozorenje }); }

        private string Lok(int id) { LokomotivaPlana l = plan.Lok(id); return "lok. " + (l == null ? id.ToString() : l.OznakaTekst); }

        private string Voznja(List<LokomotivaPlana> grupa, ZadatakPlana x, ZadatakPlana prethodniVoz, bool prvi)
        {
            int lok = grupa[0].ID;
            var njene = new HashSet<int>(grupa.Select(g => g.ID));
            string iz = prvi ? "" : "Iz " + genitiv(x.OdID);
            string kraj = " do " + genitiv(x.DoID) + (x.ViaID.HasValue ? " (Via " + naziv(x.ViaID.Value) + ")" : "") + Trajanje(x) + (x.ZatvorOpis == null ? "" : ", " + x.ZatvorOpis.Replace("; ", ", ")) + BezPolozenog(njene, x);
            // Lokomotiva je van stanice, pa vožnja do nje nema drugu početnu stanicu.
            if (x.Vrsta == VrstaZadatka.Rezi && x.OdID == x.DoID) return (prvi ? "lokomotiva" : "Lokomotiva") + " prvo dolazi" + kraj;
            if (x.Vrsta == VrstaZadatka.Rezi) return (prvi ? "" : iz + " ") + "ide reži" + kraj;
            if (x.Uloga(lok) == UlogaLok.PreveziSe)
            {
                string vuce = string.Join(" i ", x.Vucne.Select(Lok));
                return (prvi ? vuce + " je" : iz + " je " + vuce) + " zajedno sa " + OpisKola(x.Poslovi) + " prevlači" + kraj;
            }
            bool carina = !prvi && prethodniVoz != null && prethodniVoz.DoID == x.OdID && (x.TekstRB.HasValue ? prethodniVoz.PauzaMin > 0 && !prethodniVoz.Krajnji && x.Poslovi.Any(j => prethodniVoz.Poslovi.Any(q => q.Kljuc == j.Kljuc)) : x.Poslovi.Any(j => j.Grupa == 2 && prethodniVoz.Poslovi.Any(q => q.JobID == j.JobID && q.Izvor == j.Izvor && q.Grupa == 1)));
            string sa = string.Join(" i ", x.Vucne.Where(l => !njene.Contains(l)).Select(Lok));
            string nosi = string.Join("", x.Lokomotive.Where(l => l.Uloga == UlogaLok.PreveziSe).Select(l => " + " + Lok(l.LokomotivaID)));
            return (prvi ? "" : iz + (carina ? ", nakon završetka carinskih formalnosti" : "") + " ") + (sa.Length > 0 ? "zajedno sa " + sa + " " : "") + "prevlači " + OpisKola(x.Poslovi) + nosi + kraj;
        }

        private string BezPolozenog(HashSet<int> njene, ZadatakPlana x)
        {
            var s = plan.Spojevi.Where(q => q.ZadatakRB == x.RB && q.LokomotivaID.HasValue && njene.Contains(q.LokomotivaID.Value)).ToList();
            return !o.Osoblje || s.Count == 0 ? "" : ", " + TmpDopuna.OpisSpojeva(s, naziv);
        }

        // „18 Ea tov. (ID 1584)“; dva posla „x Ua praz. (ID 1571/1591)“; deo voza „(ID 1584, deo 1/2)“.
        internal static string OpisKola(IEnumerable<JobNaZadatku> poslovi)
        {
            var l = poslovi.ToList();
            if (l.Count == 0) return "kola";
            string broj = l.All(j => j.BrojKola.HasValue) ? l.Sum(j => j.BrojKola.Value).ToString() : "x";
            string serija = string.Join("/", l.Where(j => !string.IsNullOrWhiteSpace(j.Serija)).Select(j => j.Serija.Trim()).Distinct());
            bool bezSerije = l.Any(j => string.IsNullOrWhiteSpace(j.Serija));
            string tov = string.Join("/", l.Where(j => j.Tovareno.HasValue).Select(j => j.Tovareno.Value ? "tov" : "praz").Distinct());
            return broj + " " + (serija.Length > 0 ? serija : "kola") + (tov.Length > 0 ? " " + tov + "." : "") + (bezSerije ? " (serija nije upisana, ID " : " (ID ") + string.Join("/", l.Select(j => j.Naziv).Distinct()) + (l.Count == 1 && l[0].Delova > 1 ? ", deo " + l[0].Deo + "/" + l[0].Delova : "") + ")";
        }

        internal static string Trajanje(int min) { return min < 60 ? min + " min" : min / 60 + " h" + (min % 60 == 0 ? "" : " " + (min % 60).ToString("00") + " min"); }

        private string Trajanje(ZadatakPlana x)
        {
            var d = new List<string>();
            if (o.Trajanja) d.Add(Trajanje(x.TrajanjeMin));
            if (o.Vremena) d.Add(Dan(x.Polazak) + x.Polazak.ToString("HH:mm") + "–" + (x.Dolazak.Date != x.Polazak.Date ? Dan(x.Dolazak) : "") + x.Dolazak.ToString("HH:mm"));
            return d.Count == 0 ? "" : " (" + string.Join(", ", d) + ")";
        }

        private string Dan(DateTime t) { return t.Date == plan.Od.Date ? "" : t.Date == plan.Od.Date.AddDays(1) ? "sutra " : t.ToString("dd.MM. "); }

        private static string Sat(DateTime t) { return t.Minute == 0 ? t.ToString("HH") + "h" : t.ToString("HH:mm"); }

        private string Vreme(DateTime t) { return t.Date == plan.Od.Date ? Sat(t) : t.Date == plan.Od.Date.AddDays(1) ? "sutra u " + Sat(t) : t.ToString("dd.MM.") + " u " + Sat(t); }

        private static bool Posada(string uloga) { return uloga == PonudaOsoblja.UlogaMasinovodja || uloga == PonudaOsoblja.UlogaVozovodja || uloga == PonudaOsoblja.UlogaPomocnik; }

        private sealed class Nastup
        {
            internal MestoOsoblja M, Pre;       // Pre: poslednje mesto prethodnog čoveka
            internal int Produzeno;
        }

        // Isti radnik (ili isto prazno mesto) na uzastopnim zadacima je jedan nastup.
        private static List<Nastup> Nastupi(IEnumerable<MestoOsoblja> mesta)
        {
            var l = new List<Nastup>();
            MestoOsoblja pre = null;
            foreach (MestoOsoblja m in mesta.OrderBy(x => x.Od).ThenBy(x => x.RB))
            {
                if (pre == null || pre.Nedostaje != m.Nedostaje || (!m.Nedostaje && (pre.DeSifra != m.DeSifra || pre.SmenaOd != m.SmenaOd))) l.Add(new Nastup { M = m, Pre = pre });
                l[l.Count - 1].Produzeno = Math.Max(l[l.Count - 1].Produzeno, m.Nedostaje ? 0 : m.ProduzenoMin);
                pre = m;
            }
            return l;
        }

        private string UVreme(DateTime t) { return t.Date == plan.Od.Date ? "u " + t.ToString("HH:mm") : Dan(t).Trim() + " u " + t.ToString("HH:mm"); }

        private const string Fali = "NEDOSTAJE mašinovođa";
        // Posle dužeg stajanja prethodni čovek je već otišao, pa to više nije primopredaja.
        private const int PauzaIzmedjuPosada = 60;

        private IEnumerable<MestoOsoblja> NjeneMasinovodje(LokomotivaPlana g) { return plan.Osoblje.Where(m => m.LokomotivaID == g.ID && m.Uloga == PonudaOsoblja.UlogaMasinovodja); }

        // Mašinovođa na delu puta koji počinje ovim zadatkom: prvi u planu dolazi na lokomotivu i nije smena, kao ni dolazak posle praznog mesta.
        private List<string> Masinovodje(List<LokomotivaPlana> grupa, ZadatakPlana z, bool prvi, bool? naPocetku = null)
        {
            var l = new List<string>();
            if (!o.Osoblje) return l;
            foreach (LokomotivaPlana g in grupa)
            {
                string na = grupa.Count > 1 ? " na lok. " + g.OznakaTekst : "";
                foreach (Nastup n in Nastupi(NjeneMasinovodje(g)).Where(x => x.M.ZadatakRB == z.RB && (x.Pre == null) == prvi && (naPocetku == null || (x.M.Od <= z.Polazak) == naPocetku)))
                {
                    MestoOsoblja m = n.M;
                    string ko = m.Nedostaje ? null : m.Osoba + " (" + Zagrada(m, n.Produzeno) + ")", mesto = "U st. " + naziv(m.StanicaOdID) + " " + UVreme(m.Od) + na + " ";
                    if (n.Pre == null) l.Add(m.Nedostaje ? Fali + na + " od " + Dan(m.Od) + m.Od.ToString("HH:mm") + "." : "Na lok." + (grupa.Count > 1 ? " " + g.OznakaTekst : "") + " dolazi " + ko + " u st. " + naziv(m.StanicaOdID) + DolaziU(m) + ".");
                    else if (n.Pre.Nedostaje || !m.MenjaRB.HasValue || (m.Od - n.Pre.Do).TotalMinutes > PauzaIzmedjuPosada)
                    {
                        string silazi = n.Pre.Nedostaje ? null : Silazi(n.Pre);
                        if (silazi != null) l.Add(silazi);
                        l.Add(mesto + (m.Nedostaje ? Fali : "preuzima mašinovođa " + ko + Dolazi(m, null)) + ".");
                    }
                    else l.Add(mesto + "smena osoblja: silazi " + n.Pre.Osoba + ", " + (m.Nedostaje ? Fali : "preuzima " + ko) + Dolazi(m, n.Pre) + ".");
                }
            }
            return l;
        }

        // Uz smenu: čime dolazi nova posada i čime odlazi stara.
        private string Dolazi(MestoOsoblja m, MestoOsoblja stari)
        {
            PutovanjeOsobe d = Dolazak(m), k = stari == null ? null : Odlazak(stari);
            if (d != null && k != null && IstimAutom(d, k)) 
            {
                PutovanjeOsobe dalje = TmpPrikazPrevoza.Nastavak(plan, k);
                return ", dolazi istim autom (" + TmpPrikazPrevoza.Voznja(plan, d.VoznjaRB).Oznaka + ") kojim se " + stari.Osoba + " vraća do " + genitiv(k.DoID) + (dalje == null ? "" : ", dalje " + TmpPrikazPrevoza.Cime(plan, dalje) + " do " + genitiv(dalje.DoID));
            }
            string cime = d == null ? "" : TmpPrikazPrevoza.CimeSve(plan, d, genitiv);
            return (cime.Length == 0 ? "" : ", dolazi " + cime) + (k == null ? "" : "; " + stari.Osoba + ": " + Vraca(k));
        }

        private string Zagrada(MestoOsoblja m, int produzeno)
        {
            var d = new List<string>();
            if (m.OJStanicaID.HasValue) d.Add("OJ " + naziv(m.OJStanicaID.Value));
            if (m.Izvor == IzvorOsobe.Turnus && m.SmenaOd.HasValue && m.SmenaDo.HasValue)
                d.Add(m.SmenaOd.Value.Minute == 0 && m.SmenaDo.Value.Minute == 0 ? m.SmenaOd.Value.ToString("HH") + "–" + m.SmenaDo.Value.ToString("HH") + "h" : m.SmenaOd.Value.ToString("HH:mm") + "–" + m.SmenaDo.Value.ToString("HH:mm"));
            else d.Add(IzvorOsobe.Naziv(m.Izvor));
            if (produzeno > 0) d.Add("produžena smena " + produzeno + " min");
            return string.Join(", ", d);
        }

        // Vozovođa, pomoćnik, pregledači i manevristi: kratko, po stanicama u kojima počinju. Razlozi za prazna mesta su u oblačiću i u tabu Problemi.
        private string OstaloOsoblje(List<LokomotivaPlana> grupa)
        {
            var rbLok = new HashSet<int>(grupa.SelectMany(g => plan.ZaLok(g.ID)).Where(z => grupa.Any(g => z.Vucna == g.ID)).Select(z => z.RB));
            var njeni = plan.Osoblje.Where(m => m.Uloga != PonudaOsoblja.UlogaMasinovodja && (m.LokomotivaID.HasValue ? grupa.Any(g => g.ID == m.LokomotivaID) : rbLok.Contains(m.ZadatakRB))).ToList();
            var mesta = njeni.Where(m => Posada(m.Uloga)).GroupBy(m => new { m.LokomotivaID, m.Uloga }).SelectMany(g => Nastupi(g).Select(n => n.M)).Concat(njeni.Where(m => !Posada(m.Uloga))).OrderBy(m => m.Od).ThenBy(m => Redni(m.Uloga)).ToList();
            var stanice = new List<string>();
            foreach (var g in mesta.GroupBy(m => m.StanicaOdID))
            {
                var d = g.Where(m => !m.Nedostaje).GroupBy(m => m.DeSifra).Select(r => string.Join(" i ", r.Select(m => MestoOsoblja.NazivUloge(m.Uloga)).Distinct()) + " " + r.First().Osoba
                    + (r.Any(m => Posada(m.Uloga)) ? " od " + Dan(r.First(m => Posada(m.Uloga)).Od) + r.First(m => Posada(m.Uloga)).Od.ToString("HH:mm") : "")).ToList();
                string fali = string.Join(", ", g.Where(m => m.Nedostaje).Select(m => MestoOsoblja.NazivUloge(m.Uloga)).Distinct());
                if (fali.Length > 0) d.Add("NEDOSTAJE " + fali);
                stanice.Add("st. " + naziv(g.Key) + " – " + string.Join(", ", d));
            }
            return stanice.Count == 0 ? "" : OznakaOstalog + " " + string.Join("; ", stanice) + ".";
        }

        internal const string OznakaOstalog = "Ostalo osoblje:";

        private static int Redni(string uloga) { return uloga == PonudaOsoblja.UlogaMasinovodja ? 0 : uloga == PonudaOsoblja.UlogaPomocnik ? 1 : 2; }
    }
}
