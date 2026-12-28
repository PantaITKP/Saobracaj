using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using Saobracaj.Planiranje.Forme;
using Saobracaj.Planiranje.TmpPlan;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Kontrole
{
    // Grafikon pruge (dorada v6, 3.5): vreme vodoravno, stanice pravca uspravno u srazmeri kilometara, svaki voz je kosa linija.
    internal sealed class KontrolaGrafikonaPruge : VremenskaKontrola
    {
        private PrikazGrafike prikaz;
        private PravacPruge pravac;
        private List<LinijaVoza> linije = new List<LinijaVoza>();
        private List<SusretVozova> susreti = new List<SusretVozova>();
        private List<ZatvorNaPravcu> zatvori = new List<ZatvorNaPravcu>();
        private Func<int, int> redni;

        internal int ZaProveru { get { return susreti.Count(s => s.Proveriti); } }

        // Pravac uvek staje po visini; duži prikaz daje zum prozora, a na štampi strana.
        protected override int VisinaSadrzaja { get { return 0; } }
        protected override int SirinaZaglavlja { get { return Theme.Dp(158); } }
        protected override string Prazno { get { return prikaz == null ? "Plan nije učitan." : pravac == null ? "U planu nema vožnje. Izabrati početnu i krajnju stanicu pravca." : null; } }

        internal void Prikazi(PrikazGrafike p, PravacPruge put, IEnumerable<ZatvorUVremenu> zatvoreno, Func<int, bool> stajanje, Func<int, bool?> dvokolosecna, Func<int, int> redniLok)
        {
            prikaz = p;
            pravac = put;
            redni = redniLok;
            linije = put == null || p == null ? new List<LinijaVoza>() : TmpGrafikonPruge.Linije(p.Stanje, put).Where(l => l.Zadatak.Lokomotive.Any(q => p.Lokomotive.Contains(q.LokomotivaID))).ToList();
            susreti = put == null ? new List<SusretVozova>() : TmpGrafikonPruge.Susreti(linije, put, stajanje, dvokolosecna);
            zatvori = put == null ? new List<ZatvorNaPravcu>() : TmpGrafikonPruge.NaPravcu(zatvoreno, put);
            Ponovo();
        }

        internal void Istakni(IzborGrafike i) { Izbor = i; Ponovo(); }

        private static float Y(PlatnoGrafike p, double km, double duzina) { float m = Theme.Dp(14); return p.Polje.Top + m + (float)(km / Math.Max(duzina, 0.1)) * (p.Polje.Height - 2 * m); }

        protected override void CrtajSadrzaj(PlatnoGrafike p)
        {
            Func<double, float> y = km => Y(p, km, pravac.Duzina);
            using (var o = new Pen(Theme.Pozadina2)) foreach (double km in pravac.Km) p.G.DrawLine(o, p.Polje.Left, y(km), p.Polje.Right, y(km));
            foreach (ZatvorNaPravcu z in zatvori)
            {
                float x = p.X(z.Od);
                var r = new RectangleF(x, y(z.KmOd), Math.Max(2, p.X(z.Do) - x), Math.Max(2, y(z.KmDo) - y(z.KmOd)));
                if (!p.Vidi(r.Left, r.Right)) continue;
                using (var b = new SolidBrush(Color.FromArgb(55, z.Ceo ? BojeGrafike.Zatvor : BojeGrafike.Kolosek))) p.G.FillRectangle(b, r);
                p.Pogoci.Add(new PogodakGrafike { Mesto = r, Opis = z.Opis + "\n" + PrikazGrafike.Vremena(z.Od, z.Do) });
            }
            var natpisi = new List<RectangleF>();
            foreach (LinijaVoza l in linije)
            {
                int? lok = l.Zadatak.Vucna ?? l.Zadatak.Lokomotive.Select(q => (int?)q.LokomotivaID).FirstOrDefault();
                bool jako = prikaz.Istaknut(Izbor, l.Zadatak);
                Color boja = BojeLokomotiva.Boja(redni(lok ?? 0));
                if (!jako) boja = Theme.Mesaj(Color.White, boja, 0.2);
                PointF[] t = l.Tacke.Select(q => new PointF(p.X(q.Vreme), y(q.Km))).ToArray();
                if (!p.Vidi(t[0].X, t[t.Length - 1].X)) continue;
                using (var o = new Pen(boja, Theme.Dp(jako && !Izbor.Nista ? 4 : 2)) { LineJoin = LineJoin.Round }) { if (l.Rezi) o.DashStyle = DashStyle.Dash; p.G.DrawLines(o, t); }
                Natpis(p, t, prikaz.Lok(lok) + (l.Rezi ? " reži" : ""), boja, natpisi);
                p.Pogoci.Add(new PogodakGrafike { Linija = t, Izbor = lok.HasValue ? new IzborGrafike(VrstaIzbora.Lokomotiva, lok.Value) : default(IzborGrafike), ZadatakRB = l.Zadatak.RB, LokomotivaID = lok, Opis = prikaz.Opis(l.Zadatak) });
            }
            foreach (SusretVozova s in susreti)
            {
                float r = Theme.Dp(s.Proveriti ? 6 : 4);
                var m = new RectangleF(p.X(s.Vreme) - r, y(s.Km) - r, 2 * r, 2 * r);
                if (!p.Vidi(m.Left, m.Right)) continue;
                using (var b = new SolidBrush(s.Proveriti ? BojeGrafike.PaznjaPodloga : Color.White)) p.G.FillEllipse(b, m);
                using (var o = new Pen(s.Proveriti ? BojeGrafike.Paznja : BojeGrafike.Stoji, Theme.Dp(2))) p.G.DrawEllipse(o, m);
                if (s.Proveriti) using (var b = new SolidBrush(Theme.Tekst)) p.G.DrawString("proveriti", p.Mali, b, new RectangleF(m.Right + Theme.Dp(3), m.Top - Theme.Dp(2), Theme.Dp(70), Theme.Dp(16)), PlatnoGrafike.Levo);
                p.Pogoci.Add(new PogodakGrafike { Mesto = RectangleF.Inflate(m, 2, 2), ZadatakRB = s.A.RB, LokomotivaID = s.A.Vucna, Opis = Opis(s) });
            }
        }

        // Broj lokomotive uz liniju, na prvom mestu na kom ne prelazi preko drugog broja.
        private static void Natpis(PlatnoGrafike p, PointF[] t, string tekst, Color boja, List<RectangleF> zauzeto)
        {
            float x1 = Math.Max(t[0].X, p.Polje.Left), x2 = Math.Min(t[t.Length - 1].X, p.Polje.Right), s = p.Sirina(tekst, p.Debeo) + Theme.Dp(4);
            var r = RectangleF.Empty;
            foreach (float deo in new[] { 0.5f, 0.35f, 0.65f, 0.2f, 0.8f, 0.08f, 0.92f })
            {
                float x = x1 + (x2 - x1) * deo;
                int i = 1;
                while (i < t.Length - 1 && t[i].X < x) i++;
                float dx = t[i].X - t[i - 1].X, y = dx <= 0 ? t[i].Y : t[i - 1].Y + (t[i].Y - t[i - 1].Y) * (x - t[i - 1].X) / dx;
                r = new RectangleF(x + Theme.Dp(5), y - Theme.Dp(8), s, Theme.Dp(16));
                if (!zauzeto.Any(q => q.IntersectsWith(r))) break;
                r = RectangleF.Empty;
            }
            // Kad nigde nema mesta, broj je u opisu linije.
            if (r.IsEmpty) return;
            zauzeto.Add(r);
            using (var b = new SolidBrush(Color.FromArgb(215, Color.White))) p.G.FillRectangle(b, r);
            using (var b = new SolidBrush(boja)) p.G.DrawString(tekst, p.Debeo, b, r, PlatnoGrafike.Sredina);
        }

        private string Opis(SusretVozova s)
        {
            int i = 0;
            while (i < pravac.Km.Count - 2 && pravac.Km[i + 1] < s.Km) i++;
            return (s.Proveriti ? "Proveriti: " : "") + (s.Sustizanje ? "sustizanje" : "ukrštanje") + (s.UStanici ? " u stanici ili uz nju" : " van stanice") + ", " + s.Vreme.ToString("dd.MM. HH:mm") + "\n" + prikaz.Naziv(pravac.Stanice[i]) + " – " + prikaz.Naziv(pravac.Stanice[i + 1])
                + (s.Dvokolosecna == true ? ", dva koloseka" : s.Dvokolosecna == false ? ", jedan kolosek" : ", broj koloseka nije poznat") + "\n" + prikaz.Lok(s.A.Vucna) + ": " + prikaz.Relacija(s.A) + "\n" + prikaz.Lok(s.B.Vucna) + ": " + prikaz.Relacija(s.B) + (s.Proveriti ? "\nPlaner ne računa ukrštanja vozova." : "");
        }

        protected override void CrtajZaglavlje(PlatnoGrafike p)
        {
            float levo = p.Polje.Left - SirinaZaglavlja, v = Theme.Dp(15);
            using (var b = new SolidBrush(Theme.ZaglavljeTabele)) p.G.FillRectangle(b, levo, p.Polje.Top, SirinaZaglavlja, p.Polje.Height);
            // Krajnje stanice i one u kojima voz iz plana kreće ili staje imaju prednost; ostale pišu kad ima mesta.
            var vazne = new HashSet<int>(linije.SelectMany(l => new[] { l.Zadatak.OdID, l.Zadatak.DoID })) { pravac.Stanice[0], pravac.Stanice[pravac.Stanice.Count - 1] };
            var zauzeto = new List<float>();
            foreach (int i in Enumerable.Range(0, pravac.Stanice.Count).OrderBy(q => q == 0 || q == pravac.Stanice.Count - 1 ? 0 : vazne.Contains(pravac.Stanice[q]) ? 1 : 2))
            {
                float y = Y(p, pravac.Km[i], pravac.Duzina);
                if (zauzeto.Any(q => Math.Abs(q - y) < v)) continue;
                zauzeto.Add(y);
                bool vazna = vazne.Contains(pravac.Stanice[i]);
                using (var b = new SolidBrush(vazna ? Theme.Tekst : Theme.TekstSporedni))
                {
                    p.G.DrawString(prikaz.Naziv(pravac.Stanice[i]), vazna ? p.Debeo : p.Mali, b, new RectangleF(levo + Theme.Dp(6), y - v / 2, SirinaZaglavlja - Theme.Dp(44), v), PlatnoGrafike.Levo);
                    p.G.DrawString(pravac.Km[i].ToString("0"), p.Mali, b, new RectangleF(p.Polje.Left - Theme.Dp(36), y - v / 2, Theme.Dp(34), v), PlatnoGrafike.Sredina);
                }
            }
        }
    }
}
