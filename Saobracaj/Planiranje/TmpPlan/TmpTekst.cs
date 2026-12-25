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
            foreach (LokomotivaPlana lok in plan.Lokomotive.Where(x => x.UPlanu || plan.ZaLok(x.ID).Any()).OrderBy(x => x.Oznaka, StringComparer.Ordinal))
            {
                if (!uzete.Add(lok.ID)) continue;
                var grupa = new List<LokomotivaPlana> { lok };
                string kljuc = Redosled(lok);
                if (kljuc.Length > 0)
                    foreach (LokomotivaPlana x in plan.Lokomotive.Where(q => !uzete.Contains(q.ID) && q.StanicaID == lok.StanicaID && Redosled(q) == kljuc).OrderBy(q => q.Oznaka, StringComparer.Ordinal).ToList()) { grupa.Add(x); uzete.Add(x.ID); }
                l.Add(Pasus(grupa));
            }
            return l;
        }

        internal string Sve() { return string.Join(Environment.NewLine + Environment.NewLine, Pasusi().Select(p => p.Tekst)); }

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
            for (int i = 0; i < z.Count; i++)
            {
                ZadatakPlana x = z[i];
                bool prvi = p.Komadi.Count == 1;
                if (o.Osoblje) foreach (string s in Smene(lok.ID, x, true)) Dodaj(p, (p.Komadi.Count == 1 ? "" : " ") + s, x.RB);
                prvi = p.Komadi.Count == 1;
                var t = new StringBuilder();
                if (x.Voznja) t.Append(Voznja(grupa, x, i == 0 ? null : z.Take(i).LastOrDefault(q => q.Vrsta == VrstaZadatka.Prevoz), i == 0));
                else if (x.Vrsta == VrstaZadatka.Manevra) t.Append((prvi ? "u" : "U") + " st. " + naziv(x.OdID) + Radi(x));
                else t.Append((prvi ? "raspremljena" : "Raspremljena") + " u st. " + naziv(x.OdID) + " do " + Vreme(x.Dolazak));
                bool upozorenje = x.Upozorenja.Count > 0;
                // Rad ili rasprema u stanici u koju lokomotiva upravo stiže idu u istu rečenicu.
                var smenePosle = o.Osoblje ? Smene(lok.ID, x, false) : new List<string>();
                while (i + 1 < z.Count && !z[i + 1].Voznja && z[i + 1].OdID == x.DoID && smenePosle.Count == 0 && !(o.Osoblje && Smene(lok.ID, z[i + 1], true).Count > 0) && !(x.Vrsta == VrstaZadatka.Rasprema))
                {
                    ZadatakPlana n = z[++i];
                    string veza = x.Voznja ? " gde " : " i nakon toga ";
                    if (n.Vrsta == VrstaZadatka.Manevra) t.Append(veza + (x.Voznja ? "će " + (n.ManevraOpis != null && n.ManevraOpis.StartsWith("po potrebi") ? "po potrebi " : "") + "da radi " + BezPotrebe(n.ManevraOpis) : "radi " + n.ManevraOpis) + Trajanje(n));
                    else t.Append(veza + "se rasprema do " + Vreme(n.Dolazak));
                    upozorenje |= n.Upozorenja.Count > 0;
                    x = n;
                }
                t.Append(".");
                Dodaj(p, (prvi ? "" : " ") + t, z[i].Voznja || !z[i].Stajanje ? z[i].RB : x.RB, upozorenje);
                foreach (string s in smenePosle) Dodaj(p, " " + s, z[i].RB);
            }
            if (o.Osoblje)
            {
                string os = Osoblje(grupa);
                if (os.Length > 0) Dodaj(p, " " + os, null);
            }
            string nap = string.Join(" ", grupa.Select(x => (x.Napomena ?? "").Trim()).Where(x => x.Length > 0).Distinct());
            if (nap.Length > 0) Dodaj(p, " " + nap, null);
            return p;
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
            string kraj = " do " + genitiv(x.DoID) + (x.ViaID.HasValue ? " (Via " + naziv(x.ViaID.Value) + ")" : "") + Trajanje(x);
            if (x.Vrsta == VrstaZadatka.Rezi) return (prvi ? "" : iz + " ") + "ide reži" + kraj;
            if (x.Uloga(lok) == UlogaLok.PreveziSe)
            {
                string vuce = string.Join(" i ", x.Vucne.Select(Lok));
                return (prvi ? vuce + " je" : iz + " je " + vuce) + " zajedno sa " + OpisKola(x.Poslovi) + " prevlači" + kraj;
            }
            bool carina = !prvi && prethodniVoz != null && prethodniVoz.DoID == x.OdID && x.Poslovi.Any(j => j.Grupa == 2 && prethodniVoz.Poslovi.Any(q => q.JobID == j.JobID && q.Grupa == 1));
            string sa = string.Join(" i ", x.Vucne.Where(l => !njene.Contains(l)).Select(Lok));
            string nosi = string.Join("", x.Lokomotive.Where(l => l.Uloga == UlogaLok.PreveziSe).Select(l => " + " + Lok(l.LokomotivaID)));
            return (prvi ? "" : iz + (carina ? ", nakon završetka carinskih formalnosti" : "") + " ") + (sa.Length > 0 ? "zajedno sa " + sa + " " : "") + "prevlači " + OpisKola(x.Poslovi) + nosi + kraj;
        }

        // „18 Ea tov. (ID 1584)“; dva posla „x Ua praz. (ID 1571/1591)“; deo voza „(ID 1584, deo 1/2)“.
        internal static string OpisKola(IEnumerable<JobNaZadatku> poslovi)
        {
            var l = poslovi.ToList();
            if (l.Count == 0) return "kola";
            string broj = l.All(j => j.BrojKola.HasValue) ? l.Sum(j => j.BrojKola.Value).ToString() : "x";
            string serija = string.Join("/", l.Select(j => string.IsNullOrWhiteSpace(j.Serija) ? "kola" : j.Serija.Trim()).Distinct());
            string tov = string.Join("/", l.Where(j => j.Tovareno.HasValue).Select(j => j.Tovareno.Value ? "tov" : "praz").Distinct());
            return broj + " " + serija + (tov.Length > 0 ? " " + tov + "." : "") + " (ID " + string.Join("/", l.Select(j => j.JobID).Distinct()) + (l.Count == 1 && l[0].Delova > 1 ? ", deo " + l[0].Deo + "/" + l[0].Delova : "") + ")";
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

        // Smena posade: na početku zadatka (u stanici, u pauzi) ili usred puta.
        private List<string> Smene(int lok, ZadatakPlana z, bool naPocetku)
        {
            var l = new List<string>();
            foreach (var g in plan.Osoblje.Where(m => m.ZadatakRB == z.RB && m.LokomotivaID == lok && m.MenjaRB.HasValue && Posada(m.Uloga) && (m.Od <= z.Polazak) == naPocetku)
                .OrderBy(m => m.Od).ThenBy(m => m.RB).GroupBy(m => new { m.StanicaOdID, m.Od }))
            {
                var d = new List<string>();
                foreach (MestoOsoblja m in g)
                {
                    MestoOsoblja koga = plan.Osoblje.FirstOrDefault(x => x.RB == m.MenjaRB.Value);
                    if (m.Nedostaje && (koga == null || koga.Nedostaje)) continue;
                    d.Add((koga != null && !koga.Nedostaje ? "silazi " + koga.Osoba + ", " : "") + "preuzima " + (m.Nedostaje ? "NEDOSTAJE " + MestoOsoblja.NazivUloge(m.Uloga) : m.Osoba + " (" + (m.OJStanicaID.HasValue ? "OJ " + naziv(m.OJStanicaID.Value) + ", " : "") + IzvorOsobe.Naziv(m.Izvor) + ")"));
                }
                if (d.Count > 0) l.Add("U st. " + naziv(g.Key.StanicaOdID) + " u " + Dan(g.Key.Od) + g.Key.Od.ToString("HH:mm") + " smena osoblja: " + string.Join("; ", d) + ".");
            }
            return l;
        }

        private string Zagrada(MestoOsoblja m)
        {
            if (m.Nedostaje) return m.Razlog;
            var d = new List<string>();
            if (m.OJStanicaID.HasValue) d.Add("OJ " + naziv(m.OJStanicaID.Value));
            if (m.Predlog) d.Add("predlog");
            if (m.Izvor == IzvorOsobe.Turnus && m.SmenaOd.HasValue && m.SmenaDo.HasValue)
                d.Add(m.SmenaOd.Value.Minute == 0 && m.SmenaDo.Value.Minute == 0 ? m.SmenaOd.Value.ToString("HH") + "–" + m.SmenaDo.Value.ToString("HH") + "h" : m.SmenaOd.Value.ToString("HH:mm") + "–" + m.SmenaDo.Value.ToString("HH:mm"));
            else if (m.Izvor != IzvorOsobe.Turnus) d.Add(IzvorOsobe.Naziv(m.Izvor));
            return string.Join(", ", d);
        }

        private string Clan(MestoOsoblja m)
        {
            string u = MestoOsoblja.NazivUloge(m.Uloga);
            return (m.Nedostaje ? "NEDOSTAJE " + u : u + " " + m.Osoba) + " (" + Zagrada(m) + ")";
        }

        private string Osoblje(List<LokomotivaPlana> grupa)
        {
            var rbLok = new HashSet<int>(grupa.SelectMany(g => plan.ZaLok(g.ID)).Where(z => grupa.Any(g => z.Vucna == g.ID)).Select(z => z.RB));
            var njeni = plan.Osoblje.Where(m => (m.LokomotivaID.HasValue && grupa.Any(g => g.ID == m.LokomotivaID)) || (!m.LokomotivaID.HasValue && rbLok.Contains(m.ZadatakRB))).ToList();
            var pocetak = new List<string>();
            var kasnije = new List<string>();
            var posada = new List<MestoOsoblja>();
            foreach (var g in njeni.Where(m => Posada(m.Uloga)).GroupBy(m => new { m.LokomotivaID, m.Uloga }))
            {
                MestoOsoblja pre = null;
                foreach (MestoOsoblja m in g.OrderBy(x => x.Od))
                {
                    // Isti radnik (ili isto prazno mesto) na uzastopnim zadacima se piše jednom.
                    if (pre == null || pre.DeSifra != m.DeSifra || pre.Nedostaje != m.Nedostaje) posada.Add(m);
                    pre = m;
                }
            }
            var prvi = new HashSet<string>();
            foreach (MestoOsoblja m in posada.OrderBy(x => x.Od).ThenBy(x => Redni(x.Uloga)))
            {
                if (prvi.Add(m.LokomotivaID + "|" + m.Uloga)) pocetak.Add(Clan(m));
                else kasnije.Add("od st. " + naziv(m.StanicaOdID) + " u " + Dan(m.Od) + m.Od.ToString("HH:mm") + " " + Clan(m));
            }
            foreach (var g in njeni.Where(m => !Posada(m.Uloga)).OrderBy(m => m.Od).GroupBy(m => m.StanicaOdID))
                kasnije.Add("u st. " + naziv(g.Key) + " " + string.Join(", ", g.GroupBy(m => m.Uloga + "|" + m.DeSifra).Select(q => Clan(q.First()))));
            if (pocetak.Count + kasnije.Count == 0) return "";
            return "Osoblje: " + string.Join("; ", new[] { string.Join(", ", pocetak) }.Where(x => x.Length > 0).Concat(kasnije)) + ".";
        }

        private static int Redni(string uloga) { return uloga == PonudaOsoblja.UlogaMasinovodja ? 0 : uloga == PonudaOsoblja.UlogaPomocnik ? 1 : 2; }
    }
}
