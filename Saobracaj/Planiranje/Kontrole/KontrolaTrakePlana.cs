using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.TmpPlan;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Kontrole
{
    // Šta se od plana prikazuje: zajedničko za mapu, traku, grafikon pruge i tablu.
    internal sealed class PrikazGrafike
    {
        internal TmpStanje Stanje;
        internal Func<int?, string> Naziv;
        internal List<int> Lokomotive = new List<int>();
        internal List<CovekPlana> Ljudi = new List<CovekPlana>();
        internal List<AutoUPlanu> Automobili = new List<AutoUPlanu>();
        internal bool OstaloOsoblje;

        internal PlanTmp Plan { get { return Stanje.Plan; } }
        internal string Lok(int? id) { LokomotivaPlana l = id.HasValue ? Plan.Lok(id.Value) : null; return l == null ? id.HasValue ? "lok. " + id : "" : l.Oznaka; }

        internal static string Prezime(string osoba)
        {
            string s = (osoba ?? "").Trim();
            int i = s.IndexOf(' ');
            return i < 0 ? s : s.Substring(0, i);
        }

        internal static string Kola(ZadatakPlana z)
        {
            return string.Join(", ", z.Poslovi.Select(j => ("ID " + j.Broj + " " + (j.BrojKola.HasValue ? j.BrojKola + " " : "") + (j.Serija ?? "")).Trim() + (j.Tovareno == true ? " tov." : j.Tovareno == false ? " pr." : "") + (j.Delova > 1 ? " deo " + j.Deo + "/" + j.Delova : "")));
        }

        internal string Relacija(ZadatakPlana z) { return Naziv(z.OdID) + (z.DoID == z.OdID ? "" : " – " + Naziv(z.DoID)); }

        internal string Opis(ZadatakPlana z)
        {
            var d = new List<string> { (z.Vrsta == VrstaZadatka.Prevoz ? "Voz" : VrstaZadatka.Naziv(z.Vrsta)) + " " + Relacija(z), Vremena(z.Polazak, z.Dolazak) + (z.Voznja ? ", " + z.Km.ToString("0.#") + " km" : "") };
            if (z.Poslovi.Count > 0) d.Add(Kola(z));
            d.Add("Lokomotiva " + string.Join(" + ", z.Lokomotive.Select(l => Lok(l.LokomotivaID) + (l.Uloga == UlogaLok.PreveziSe ? " (prevozi se)" : ""))));
            foreach (MestoOsoblja m in Plan.Osoblje.Where(q => q.ZadatakRB == z.RB).OrderBy(q => q.Od)) d.Add(MestoOsoblja.NazivUloge(m.Uloga) + ": " + (m.Nedostaje ? "NEDOSTAJE" : m.Osoba + ", " + m.Od.ToString("HH:mm") + "–" + TmpPrikazPrevoza.Kraj(Plan, m).ToString("HH:mm")));
            if (Stanje.BezMasinovodje.Contains(z.RB)) d.Add("Voz je bez mašinovođe.");
            if (z.Vrsta == VrstaZadatka.Prevoz && !z.MasaT.HasValue) d.Add("Masa nije proverena.");
            string kasni = TmpStanje.Kasni(z);
            if (kasni != null) d.Add(kasni);
            d.AddRange(Plan.Problemi.Where(q => q.ZadatakRB == z.RB && q.Vrsta == VrstaProblema.Krsenje).Select(q => q.Razlog + ": " + q.Opis));
            return string.Join("\n", d);
        }

        internal string Opis(CovekPlana c, DeoDana d)
        {
            string t = c.Osoba + "\n" + Vremena(d.Od, d.Do) + ", ";
            switch (d.Rad)
            {
                case RadCoveka.Ceka: return t + "čeka u st. " + Naziv(d.OdID) + " " + TmpTekst.Trajanje((int)Math.Round((d.Do - d.Od).TotalMinutes));
                case RadCoveka.BezPrevoza: return t + (d.Povratak ? "nema povratka iz st. " + Naziv(d.OdID) : "nema prevoza od st. " + Naziv(d.Put.OdID) + " do st. " + Naziv(d.Put.DoID)) + (string.IsNullOrEmpty(d.Put.Napomena) ? "" : "\n" + d.Put.Napomena);
                case RadCoveka.Putuje:
                case RadCoveka.Putnik:
                    string cime = TmpPrikazPrevoza.Cime(Plan, d.Put);
                    return t + (d.Dolazak ? "dolazak" : d.Povratak ? "povratak" : "prelazak") + ": " + Naziv(d.OdID) + " – " + Naziv(d.DoID) + (string.IsNullOrEmpty(cime) ? "" : ", " + cime);
                default:
                    ZadatakPlana z;
                    return t + MestoOsoblja.NazivUloge(d.Mesto.Uloga) + ", lok. " + Lok(d.LokomotivaID) + (Stanje.Zadaci.TryGetValue(d.Mesto.ZadatakRB, out z) ? "\n" + VrstaZadatka.Naziv(z.Vrsta) + " " + Relacija(z) : "");
            }
        }

        internal string Opis(AutoUPlanu a, VoznjaAuta v)
        {
            return "Automobil " + a.Oznaka + "\n" + string.Join("\n", v.Mesta.Select((m, i) => (i == 0 ? m.Polazak : m.Dolazak).ToString("HH:mm") + "  " + Naziv(m.StanicaID)))
                + "\n" + TmpPrikazPrevoza.Svrha(Plan, v) + ": " + string.Join(", ", v.Putnici.Select(q => q.Osoba).Distinct());
        }

        internal static string Vremena(DateTime a, DateTime b) { return a.ToString("dd.MM. HH:mm") + " – " + b.ToString(a.Date == b.Date ? "HH:mm" : "dd.MM. HH:mm"); }

        // Zadaci, lokomotive, ljudi i vožnje koji pripadaju izboru; ostalo izbledi.
        internal bool Istaknut(IzborGrafike i, ZadatakPlana z)
        {
            switch (i.Vrsta)
            {
                case VrstaIzbora.Lokomotiva: return z.Uloga(i.ID) != null;
                case VrstaIzbora.Covek: return Covek(i.ID, d => d.Mesto != null && d.Mesto.ZadatakRB == z.RB || d.Rad == RadCoveka.Putnik && d.LokomotivaID.HasValue && z.Voznja && z.Uloga(d.LokomotivaID.Value) != null && z.Polazak < d.Do && z.Dolazak > d.Od);
                case VrstaIzbora.Auto: return false;
                default: return true;
            }
        }

        internal bool Istaknut(IzborGrafike i, int sifra)
        {
            switch (i.Vrsta)
            {
                case VrstaIzbora.Covek: return i.ID == sifra;
                case VrstaIzbora.Lokomotiva: return Covek(sifra, d => d.LokomotivaID == i.ID && (d.Mesto != null || d.Rad == RadCoveka.Putnik));
                case VrstaIzbora.Auto: return Stanje.Automobili.Any(a => a.Kljuc == i.ID && a.Voznje.Any(v => v.Putnici.Any(q => q.DeSifra == sifra)));
                default: return true;
            }
        }

        internal bool Istaknut(IzborGrafike i, AutoUPlanu a, VoznjaAuta v)
        {
            switch (i.Vrsta)
            {
                case VrstaIzbora.Auto: return a.Kljuc == i.ID;
                case VrstaIzbora.Covek: return v == null ? a.Voznje.Any(q => q.Putnici.Any(x => x.DeSifra == i.ID)) : v.Putnici.Any(x => x.DeSifra == i.ID);
                case VrstaIzbora.Lokomotiva: return false;
                default: return true;
            }
        }

        private bool Covek(int sifra, Func<DeoDana, bool> uslov)
        {
            CovekPlana c = Stanje.Ljudi.FirstOrDefault(q => q.DeSifra == sifra);
            return c != null && c.Delovi.Any(uslov);
        }
    }

    // Vremenska traka plana (dorada v6, 3.2): po lokomotivama (vožnje, pa posada) ili po ljudima (ceo dan u jednom redu).
    internal sealed class KontrolaTrakePlana : VremenskaKontrola
    {
        private sealed class Red
        {
            internal int Vrh, Visina;
            internal IzborGrafike Izbor;
            internal string Naslov, Podnaslov;
            internal Color Boja;
            internal Action<PlatnoGrafike, Red> Crtaj;
        }

        private readonly List<Red> redovi = new List<Red>();
        private readonly Dictionary<IzborGrafike, Red> poIzboru = new Dictionary<IzborGrafike, Red>();
        private PrikazGrafike prikaz;
        private bool poLjudima;
        private int visina;

        private static int V { get { return Theme.Dp(22); } }

        protected override int VisinaSadrzaja { get { return visina; } }
        protected override int SirinaZaglavlja { get { return Theme.Dp(158); } }
        protected override string Prazno { get { return prikaz == null ? "Plan nije učitan." : redovi.Count == 0 ? "Nema redova za izabrane filtere." : null; } }

        internal void Prikazi(PrikazGrafike p, bool ljudi)
        {
            prikaz = p;
            poLjudima = ljudi;
            Slozi();
            Ponovo();
        }

        internal void Istakni(IzborGrafike i, bool dovedi)
        {
            Izbor = i;
            Red r;
            if (dovedi && poIzboru.TryGetValue(i, out r)) Dovedi(r.Vrh, r.Visina);
            Ponovo();
        }

        private void Slozi()
        {
            redovi.Clear();
            poIzboru.Clear();
            visina = 0;
            if (prikaz == null) return;
            if (poLjudima)
            {
                foreach (CovekPlana c in prikaz.Ljudi)
                {
                    CovekPlana x = c;
                    string oj = c.OJStanicaID.HasValue ? "OJ " + prikaz.Naziv(c.OJStanicaID) : "";
                    Dodaj(new IzborGrafike(VrstaIzbora.Covek, c.DeSifra), c.Osoba, oj, Theme.Tekst, V + Theme.Dp(12), (p, r) => CrtajCoveka(p, r, x));
                }
                return;
            }
            foreach (int id in prikaz.Lokomotive)
            {
                int lok = id;
                List<MestoOsoblja>[] ostali = prikaz.OstaloOsoblje ? Trake(prikaz.Plan.Osoblje.Where(m => m.LokomotivaID == lok && m.DeSifra.HasValue && !m.Nedostaje && !TmpStanje.Vozac(m)).OrderBy(m => m.Od)) : new List<MestoOsoblja>[0];
                Dodaj(new IzborGrafike(VrstaIzbora.Lokomotiva, id), prikaz.Lok(id), "posada" + (ostali.Length > 0 ? ", osoblje" : ""), Theme.Tekst, 2 * V + ostali.Length * (V - Theme.Dp(3)) + Theme.Dp(8), (p, r) => CrtajLokomotivu(p, r, lok, ostali));
            }
            foreach (AutoUPlanu a in prikaz.Automobili.Where(q => q.Voznje.Count > 0))
            {
                AutoUPlanu x = a;
                Dodaj(new IzborGrafike(VrstaIzbora.Auto, a.Kljuc), a.Oznaka, null, BojeGrafike.Auto, V + Theme.Dp(4), (p, r) => CrtajAuto(p, r, x));
            }
        }

        private static List<MestoOsoblja>[] Trake(IEnumerable<MestoOsoblja> mesta)
        {
            var l = new List<List<MestoOsoblja>>();
            foreach (MestoOsoblja m in mesta)
            {
                List<MestoOsoblja> t = l.FirstOrDefault(q => q[q.Count - 1].Do <= m.Od);
                if (t == null) l.Add(t = new List<MestoOsoblja>());
                t.Add(m);
            }
            return l.ToArray();
        }

        private void Dodaj(IzborGrafike i, string naslov, string podnaslov, Color boja, int v, Action<PlatnoGrafike, Red> crtaj)
        {
            var r = new Red { Vrh = visina, Visina = v, Izbor = i, Naslov = naslov, Podnaslov = podnaslov, Boja = boja, Crtaj = crtaj };
            redovi.Add(r);
            poIzboru[i] = r;
            visina += v;
        }

        protected override int Prelom(int od, int najvise) { return redovi.Where(r => r.Vrh <= najvise && r.Vrh > od).Select(r => r.Vrh).DefaultIfEmpty(najvise).Max(); }

        private static Color Bledo(Color c, bool jako) { return jako ? c : Theme.Mesaj(Color.White, c, 0.22); }

        protected override void CrtajSadrzaj(PlatnoGrafike p)
        {
            foreach (Red r in redovi)
            {
                float y = p.Y(r.Vrh);
                if (y > p.Polje.Bottom || y + r.Visina < p.Polje.Top) continue;
                using (var o = new Pen(Theme.Linija)) p.G.DrawLine(o, p.Polje.Left, y + r.Visina - 1, p.Polje.Right, y + r.Visina - 1);
                r.Crtaj(p, r);
            }
            if (!poLjudima) CrtajVeze(p);
        }

        protected override void CrtajZaglavlje(PlatnoGrafike p)
        {
            float levo = p.Polje.Left - SirinaZaglavlja;
            using (var b = new SolidBrush(Theme.ZaglavljeTabele)) p.G.FillRectangle(b, levo, p.Polje.Top, SirinaZaglavlja, p.Polje.Height);
            foreach (Red r in redovi)
            {
                float y = p.Y(r.Vrh);
                if (y > p.Polje.Bottom || y + r.Visina < p.Polje.Top) continue;
                var m = new RectangleF(levo, y, SirinaZaglavlja, r.Visina);
                if (!Izbor.Nista && r.Izbor.Equals(Izbor)) using (var b = new SolidBrush(ColorTranslator.FromHtml("#DCE9F7"))) p.G.FillRectangle(b, m);
                using (var o = new Pen(Theme.Linija)) p.G.DrawLine(o, levo, y + r.Visina - 1, p.Polje.Left, y + r.Visina - 1);
                using (var b = new SolidBrush(r.Boja)) p.G.DrawString(r.Naslov, p.Debeo, b, new RectangleF(levo + Theme.Dp(6), y + Theme.Dp(2), SirinaZaglavlja - Theme.Dp(10), Theme.Dp(18)), PlatnoGrafike.Levo);
                if (!string.IsNullOrEmpty(r.Podnaslov))
                    using (var b = new SolidBrush(Theme.TekstSporedni)) p.G.DrawString(r.Podnaslov, p.Mali, b, new RectangleF(levo + Theme.Dp(6), y + Theme.Dp(poLjudima ? 17 : 24), SirinaZaglavlja - Theme.Dp(10), Theme.Dp(15)), PlatnoGrafike.Levo);
                p.Pogoci.Add(new PogodakGrafike { Mesto = m, Izbor = r.Izbor, Opis = r.Naslov + (string.IsNullOrEmpty(r.Podnaslov) || !poLjudima ? "" : "\n" + r.Podnaslov) });
            }
        }

        // ---------- crtanje delova ----------

        private static void Traka(PlatnoGrafike p, RectangleF r, Color boja, Color? ivica = null, bool isprekidano = false, float debljina = 1)
        {
            using (var b = new SolidBrush(boja)) p.G.FillRectangle(b, r);
            if (!ivica.HasValue) return;
            using (var o = new Pen(ivica.Value, debljina)) { if (isprekidano) o.DashStyle = DashStyle.Dash; p.G.DrawRectangle(o, r.X, r.Y, r.Width, r.Height); }
        }

        private static void Srafura(PlatnoGrafike p, RectangleF r, Color crte, Color podloga)
        {
            using (var b = new HatchBrush(HatchStyle.LightUpwardDiagonal, crte, podloga)) p.G.FillRectangle(b, r);
        }

        private RectangleF Mesto(PlatnoGrafike p, DateTime a, DateTime b, float vrh, float v) { float x = p.X(a); return new RectangleF(x, vrh, Math.Max(Theme.Dp(2), p.X(b) - x), v); }

        private bool Vazno(ZadatakPlana z) { return prikaz.Stanje.BezMasinovodje.Contains(z.RB) || prikaz.Stanje.Krsenja.Contains(z.RB); }

        private void CrtajZadatak(PlatnoGrafike p, ZadatakPlana z, int lok, RectangleF r, IzborGrafike izbor)
        {
            bool jako = Izbor.Vrsta == VrstaIzbora.Lokomotiva ? Izbor.ID == lok : prikaz.Istaknut(Izbor, z), voz = z.Vrsta == VrstaZadatka.Prevoz, rezi = z.Vrsta == VrstaZadatka.Rezi, vozi = z.Uloga(lok) != UlogaLok.PreveziSe;
            Color boja = Bledo(voz ? BojeGrafike.Voz : rezi ? BojeGrafike.Rezi : BojeGrafike.Manevra, jako);
            if (rezi || !vozi) Traka(p, r, Color.White, boja, true, Theme.Dp(2)); else Traka(p, r, boja);
            bool paznja = voz && !z.MasaT.HasValue || TmpStanje.Kasni(z) != null;
            if (Vazno(z) || paznja) using (var o = new Pen(Bledo(Vazno(z) ? BojeGrafike.Problem : BojeGrafike.Paznja, jako), Theme.Dp(3))) p.G.DrawLine(o, r.Left, r.Bottom, r.Right, r.Bottom);
            string t = !vozi ? "prevozi se" : voz ? PrikazGrafike.Kola(z) : rezi ? "reži" : VrstaZadatka.Naziv(z.Vrsta).ToLowerInvariant();
            var u = RectangleF.Inflate(r, -Theme.Dp(4), 0);
            p.Tekst(t, p.Obican, rezi || !vozi ? Bledo(Theme.Tekst, jako) : Color.White, u);
            p.Pogoci.Add(new PogodakGrafike { Mesto = r, Izbor = izbor, ZadatakRB = z.RB, LokomotivaID = lok, Opis = prikaz.Opis(z) });
        }

        private void CrtajLokomotivu(PlatnoGrafike p, Red red, int lok, List<MestoOsoblja>[] ostali)
        {
            float y = p.Y(red.Vrh) + Theme.Dp(3), h = V - Theme.Dp(4);
            List<ZadatakPlana> zadaci = prikaz.Stanje.PoLokomotivi[lok].Where(z => !z.Stajanje).ToList();
            LokomotivaPlana l = prikaz.Plan.Lok(lok);
            bool jako = Izbor.Nista || Izbor.Vrsta == VrstaIzbora.Lokomotiva && Izbor.ID == lok;
            // Stajanje između zadataka, sa nazivom stanice.
            DateTime od = prikaz.Stanje.Od;
            int? gde = l != null && l.StanicaID.HasValue ? l.StanicaID : zadaci.Count > 0 ? zadaci[0].OdID : (int?)null;
            Action<DateTime> stoji = doV =>
            {
                if (doV <= od || !gde.HasValue) return;
                RectangleF r = Mesto(p, od, doV, y, h);
                if (!p.Vidi(r.Left, r.Right)) return;
                using (var o = new Pen(Bledo(BojeGrafike.Stoji, jako), Theme.Dp(2))) p.G.DrawLine(o, r.Left, r.Bottom - Theme.Dp(1), r.Right, r.Bottom - Theme.Dp(1));
                p.Tekst(prikaz.Naziv(gde), p.Mali, Bledo(Theme.TekstSporedni, jako), RectangleF.Inflate(r, -Theme.Dp(2), 0), true);
                p.Pogoci.Add(new PogodakGrafike { Mesto = r, Izbor = red.Izbor, LokomotivaID = lok, Opis = prikaz.Lok(lok) + " stoji u st. " + prikaz.Naziv(gde) + "\n" + PrikazGrafike.Vremena(od, doV) });
            };
            foreach (ZadatakPlana z in zadaci)
            {
                stoji(z.Polazak);
                if (z.Dolazak >= od) { od = z.Dolazak; gde = z.DoID; }
            }
            stoji(prikaz.Stanje.Do);
            foreach (ZadatakPlana z in zadaci) CrtajZadatak(p, z, lok, Mesto(p, z.Polazak, z.Dolazak, y, h), red.Izbor);

            // Posada: čekanje, ko vozi, mesto smene i voz bez mašinovođe.
            y += V;
            int? pre = null;
            foreach (MestoOsoblja m in prikaz.Stanje.Posada[lok])
            {
                CovekPlana c = prikaz.Stanje.Ljudi.FirstOrDefault(q => q.DeSifra == m.DeSifra);
                bool vidim = prikaz.Istaknut(Izbor, m.DeSifra.Value) && (Izbor.Vrsta != VrstaIzbora.Lokomotiva || Izbor.ID == lok);
                var izbor = new IzborGrafike(VrstaIzbora.Covek, m.DeSifra.Value);
                DeoDana ceka = c == null ? null : c.Delovi.LastOrDefault(d => d.Rad == RadCoveka.Ceka && d.Do == m.Od);
                if (ceka != null)
                {
                    RectangleF w = Mesto(p, ceka.Od, ceka.Do, y, h);
                    Srafura(p, w, Bledo(BojeGrafike.Stoji, vidim), TmpStanje.DugoCeka(ceka) ? Bledo(BojeGrafike.PaznjaPodloga, vidim) : Color.White);
                    p.Pogoci.Add(new PogodakGrafike { Mesto = w, Izbor = izbor, Opis = prikaz.Opis(c, ceka) });
                }
                RectangleF r = Mesto(p, m.Od, TmpPrikazPrevoza.Kraj(prikaz.Plan, m), y, h);
                Traka(p, r, Bledo(ColorTranslator.FromHtml("#DCE9F7"), vidim), Bledo(BojeGrafike.Voz, vidim));
                p.Tekst(PrikazGrafike.Prezime(m.Osoba), p.Obican, Bledo(Theme.Tekst, vidim), RectangleF.Inflate(r, -Theme.Dp(4), 0));
                if (pre.HasValue && pre != m.DeSifra)
                {
                    // Smena posade: znak na granici, naziv stanice je u opisu.
                    using (var b = new SolidBrush(Bledo(Theme.Tekst, vidim))) p.G.FillPolygon(b, new[] { new PointF(r.Left - Theme.Dp(5), y - Theme.Dp(4)), new PointF(r.Left + Theme.Dp(5), y - Theme.Dp(4)), new PointF(r.Left, y + Theme.Dp(3)) });
                }
                p.Pogoci.Add(new PogodakGrafike { Mesto = r, Izbor = izbor, ZadatakRB = m.ZadatakRB, LokomotivaID = lok, Opis = m.Osoba + ", " + MestoOsoblja.NazivUloge(m.Uloga) + "\n" + PrikazGrafike.Vremena(m.Od, TmpPrikazPrevoza.Kraj(prikaz.Plan, m)) + "\n" + prikaz.Naziv(m.StanicaOdID) + (m.StanicaDoID == m.StanicaOdID ? "" : " – " + prikaz.Naziv(m.StanicaDoID)) + (pre.HasValue && pre != m.DeSifra ? "\nSmena posade u st. " + prikaz.Naziv(m.StanicaOdID) : "") + (m.ProduzenoMin > 0 ? "\nProdužena smena " + m.ProduzenoMin + " min" : "") });
                pre = m.DeSifra;
            }
            foreach (ZadatakPlana z in zadaci.Where(q => prikaz.Stanje.BezMasinovodje.Contains(q.RB) && q.Uloga(lok) != UlogaLok.PreveziSe && !prikaz.Stanje.Posada[lok].Any(m => m.ZadatakRB == q.RB)))
            {
                RectangleF r = Mesto(p, z.Polazak, z.Dolazak, y, h);
                Traka(p, r, Bledo(BojeGrafike.Problem, jako));
                p.Tekst("bez mašinovođe", p.Debeo, Color.White, RectangleF.Inflate(r, -Theme.Dp(4), 0));
                p.Pogoci.Add(new PogodakGrafike { Mesto = r, Izbor = red.Izbor, ZadatakRB = z.RB, LokomotivaID = lok, Opis = prikaz.Opis(z) });
            }

            y += V;
            foreach (List<MestoOsoblja> t in ostali)
            {
                foreach (MestoOsoblja m in t)
                {
                    RectangleF r = Mesto(p, m.Od, TmpPrikazPrevoza.Kraj(prikaz.Plan, m), y, h - Theme.Dp(3));
                    bool vidim = prikaz.Istaknut(Izbor, m.DeSifra.Value) && (Izbor.Vrsta != VrstaIzbora.Lokomotiva || Izbor.ID == lok);
                    Traka(p, r, Bledo(Theme.Pozadina2, vidim), Bledo(Theme.LinijaHover, vidim));
                    p.Tekst(PrikazGrafike.Prezime(m.Osoba) + ", " + MestoOsoblja.NazivUloge(m.Uloga), p.Mali, Bledo(Theme.Tekst, vidim), RectangleF.Inflate(r, -Theme.Dp(3), 0));
                    p.Pogoci.Add(new PogodakGrafike { Mesto = r, Izbor = new IzborGrafike(VrstaIzbora.Covek, m.DeSifra.Value), ZadatakRB = m.ZadatakRB, LokomotivaID = lok, Opis = m.Osoba + ", " + MestoOsoblja.NazivUloge(m.Uloga) + "\n" + PrikazGrafike.Vremena(m.Od, TmpPrikazPrevoza.Kraj(prikaz.Plan, m)) });
                }
                y += V - Theme.Dp(3);
            }
        }

        private void CrtajAuto(PlatnoGrafike p, Red red, AutoUPlanu a)
        {
            float y = p.Y(red.Vrh) + Theme.Dp(3), h = V - Theme.Dp(3);
            foreach (VoznjaAuta v in a.Voznje)
            {
                bool jako = prikaz.Istaknut(Izbor, a, v);
                RectangleF r = Mesto(p, v.Polazak, v.Dolazak, y, h);
                Traka(p, r, Bledo(BojeGrafike.Auto, jako));
                p.Tekst(prikaz.Naziv(v.OdID) + " – " + prikaz.Naziv(v.DoID), p.Mali, Color.White, RectangleF.Inflate(r, -Theme.Dp(3), 0));
                p.Pogoci.Add(new PogodakGrafike { Mesto = r, Izbor = red.Izbor, ZadatakRB = Zadatak(v), Opis = prikaz.Opis(a, v) });
            }
        }

        // Vožnja osoblja nema svoj zadatak na formi plana; dvoklik otvara zadatak zbog kog se vozi.
        private int? Zadatak(VoznjaAuta v) { return prikaz.Plan.Putovanja.Where(q => q.VoznjaRB == v.RB && q.ZadatakRB.HasValue).Select(q => q.ZadatakRB).FirstOrDefault(); }

        private void CrtajCoveka(PlatnoGrafike p, Red red, CovekPlana c)
        {
            float y = p.Y(red.Vrh) + Theme.Dp(6), h = V;
            bool jako = prikaz.Istaknut(Izbor, c.DeSifra);
            foreach (SmenaCoveka s in c.Smene)
            {
                foreach (DeoDana d in s.Delovi)
                {
                    RectangleF r = Mesto(p, d.Od, d.Do, y, h);
                    string t = null;
                    Color slovo = Color.White;
                    Font f = p.Obican;
                    switch (d.Rad)
                    {
                        case RadCoveka.Ceka:
                            Srafura(p, r, Bledo(BojeGrafike.Stoji, jako), TmpStanje.DugoCeka(d) ? Bledo(BojeGrafike.PaznjaPodloga, jako) : Color.White);
                            break;
                        case RadCoveka.Vozi:
                            Traka(p, r, Bledo(BojeGrafike.Voz, jako), Color.White);
                            t = prikaz.Lok(d.LokomotivaID);
                            break;
                        case RadCoveka.Radi:
                            Traka(p, r, Bledo(BojeGrafike.Manevra, jako), Color.White);
                            t = TmpStanje.Vozac(d.Mesto) ? "manevra" : MestoOsoblja.NazivUloge(d.Mesto.Uloga);
                            break;
                        case RadCoveka.Putnik:
                            Traka(p, r, Bledo(BojeGrafike.Putnik, jako), Bledo(BojeGrafike.Voz, jako), true);
                            t = "putnik, " + prikaz.Lok(d.LokomotivaID);
                            slovo = Bledo(Theme.Tekst, jako);
                            break;
                        case RadCoveka.Putuje:
                            Traka(p, r, Bledo(BojeGrafike.Auto, jako), Color.White);
                            t = d.Dolazak ? "dolazak" : d.Povratak ? "povratak" : "put";
                            break;
                        default:
                            // Bez povratka nema trajanja: oznaka stoji od kraja rada.
                            t = d.Povratak ? "nema povratka" : "nema prevoza";
                            r = new RectangleF(r.Left, r.Top, Math.Max(r.Width, p.Sirina(t, p.Debeo) + Theme.Dp(10)), r.Height);
                            if (r.Left <= p.Polje.Right && r.Right > p.Polje.Right) r.X = p.Polje.Right - r.Width;     // uz desnu ivicu ostaje čitljivo
                            Traka(p, r, Color.White, Bledo(BojeGrafike.Problem, jako), false, Theme.Dp(2));
                            slovo = Bledo(BojeGrafike.Problem, jako);
                            f = p.Debeo;
                            break;
                    }
                    if (t != null) p.Tekst(t, f, slovo, RectangleF.Inflate(r, -Theme.Dp(4), 0));
                    p.Pogoci.Add(new PogodakGrafike { Mesto = r, Izbor = red.Izbor, ZadatakRB = d.Mesto != null ? d.Mesto.ZadatakRB : d.Put != null ? d.Put.ZadatakRB : null, LokomotivaID = d.LokomotivaID, Opis = prikaz.Opis(c, d) });
                }
                // Ukupno od dolaska do kraja rada; bez podatka o prevozu računa se od početka rada.
                DeoDana kraj = s.Delovi.OrderBy(d => d.Do).Last();
                float x = p.X(s.Do) + Theme.Dp(5) + (kraj.Rad == RadCoveka.BezPrevoza ? p.Sirina("nema povratka", p.Debeo) + Theme.Dp(10) : 0);
                string u = TmpTekst.Trajanje((int)Math.Round(s.Sati * 60));
                // Smena koja se završava uz desnu ivicu: sati pišu ispred nje, da se ne iseku.
                float sirina = p.Sirina(u, p.Debeo);
                if (p.X(s.Do) <= p.Polje.Right + 1 && x + sirina > p.Polje.Right && p.X(s.Od) - sirina - Theme.Dp(8) > p.Polje.Left) x = p.X(s.Od) - sirina - Theme.Dp(5);
                if (p.Vidi(x, x + 1)) using (var b = new SolidBrush(Bledo(Theme.Tekst, jako))) p.G.DrawString(u, p.Debeo, b, new RectangleF(x, y, Theme.Dp(110), h), PlatnoGrafike.Levo);
            }
        }

        // Tanka linija spaja istog čoveka kad pređe na drugu lokomotivu, u auto ili na drugi voz. Vidi se jače za izabranog.
        private void CrtajVeze(PlatnoGrafike p)
        {
            foreach (CovekPlana c in prikaz.Stanje.Ljudi)
            {
                if (!c.Masinovodja && !prikaz.OstaloOsoblje) continue;
                bool izabran = Izbor.Vrsta == VrstaIzbora.Covek && Izbor.ID == c.DeSifra, jako = Izbor.Nista || prikaz.Istaknut(Izbor, c.DeSifra);
                foreach (SmenaCoveka s in c.Smene)
                {
                    DeoDana pre = null;
                    float preY = 0;
                    Red preRed = null;
                    foreach (DeoDana d in s.Delovi)
                    {
                        Red r;
                        if (d.Rad == RadCoveka.Ceka || d.Rad == RadCoveka.BezPrevoza || !poIzboru.TryGetValue(RedDela(d), out r)) continue;
                        float y = p.Y(r.Vrh) + (r.Izbor.Vrsta == VrstaIzbora.Auto ? r.Visina / 2f : d.Rad == RadCoveka.Putnik ? V / 2f : V * 1.5f);
                        if (pre != null && preRed != r)
                            using (var o = new Pen(izabran ? Theme.Akcent : jako && !Izbor.Nista ? BojeGrafike.Stoji : Theme.Linija, izabran ? Theme.Dp(2) : 1))
                            {
                                float x1 = p.X(pre.Do), x2 = p.X(d.Od);
                                p.G.DrawBezier(o, x1, preY, x1 + Theme.Dp(10), preY, x2 - Theme.Dp(10), y, x2, y);
                            }
                        pre = d;
                        preY = y;
                        preRed = r;
                    }
                }
            }
        }

        private IzborGrafike RedDela(DeoDana d)
        {
            if (d.Rad != RadCoveka.Putuje) return d.LokomotivaID.HasValue ? new IzborGrafike(VrstaIzbora.Lokomotiva, d.LokomotivaID.Value) : default(IzborGrafike);
            AutoUPlanu a = d.Put.VoznjaRB.HasValue ? prikaz.Automobili.FirstOrDefault(q => q.Voznje.Any(v => v.RB == d.Put.VoznjaRB.Value)) : null;
            return a == null ? default(IzborGrafike) : new IzborGrafike(VrstaIzbora.Auto, a.Kljuc);
        }
    }
}
