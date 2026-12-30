using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using Saobracaj.Planiranje.TmpPlan;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Kontrole
{
    // Oba plana na istoj osi: za svaku lokomotivu gore čovek, dole program. Ista najava ima istu boju u oba reda, a broj je u traci.
    internal sealed class KontrolaTrakePoredjenja : VremenskaKontrola
    {
        private static readonly string[] Boje =
        {
            "#1F5FA8", "#C2571A", "#2E7D32", "#8E3A9D", "#B8860B", "#00796B", "#A8324A", "#5B6ABF", "#6D4C41", "#0288A8",
            "#7A8B1F", "#D0467E", "#3E5C76", "#E07A5F", "#4A9C6D", "#7B5EA7", "#9C6B1E", "#2F8F9D", "#B04F2F", "#556B2F"
        };

        private RezultatPoredjenja rez;
        private Func<int, string> naziv;
        private readonly Dictionary<int, Color> boje = new Dictionary<int, Color>();
        private HashSet<int> bezC = new HashSet<int>(), bezP = new HashSet<int>();

        private static int V { get { return Theme.Dp(21); } }
        private static int Red { get { return 2 * V + Theme.Dp(8); } }

        protected override int VisinaSadrzaja { get { return rez == null ? 0 : rez.Lokomotive.Count * Red; } }
        protected override int SirinaZaglavlja { get { return Theme.Dp(172); } }
        protected override string Prazno { get { return rez == null ? "Nema poređenja." : null; } }
        protected override int Prelom(int od, int najvise) { return od + (najvise - od) / Red * Red; }
        internal static int Visina(int lokomotiva) { return VisinaOse + lokomotiva * Red; }

        // Dvoklik: true = plan čoveka.
        internal event Action<bool, int, int?> OtvoriZadatak;

        internal KontrolaTrakePoredjenja() { Dvoklik += p => OtvoriZadatak?.Invoke(p.Izbor.ID == 1, p.ZadatakRB.Value, p.LokomotivaID); }

        internal void Prikazi(RezultatPoredjenja r, Func<int, string> nazivStanice)
        {
            rez = r;
            naziv = nazivStanice;
            boje.Clear();
            int n = 0;
            foreach (RedNajave x in r.Najave) boje[x.Cilj.JobID] = ColorTranslator.FromHtml(Boje[n++ % Boje.Length]);
            bezC = new TmpStanje(r.Covek).BezMasinovodje;
            bezP = new TmpStanje(r.Program).BezMasinovodje;
            PostaviVremena(r.Od, r.Do);
            Ponovo();
        }

        protected override void CrtajSadrzaj(PlatnoGrafike p)
        {
            for (int i = 0; i < rez.Lokomotive.Count; i++)
            {
                RedLokomotive l = rez.Lokomotive[i];
                float y = p.Y(i * Red);
                if (y > p.Polje.Bottom || y + Red < p.Polje.Top) continue;
                using (var b = new SolidBrush(Theme.Pozadina)) p.G.FillRectangle(b, p.Polje.Left, y + Theme.Dp(3) + V, p.Polje.Width, V);
                using (var o = new Pen(Theme.LinijaHover)) p.G.DrawLine(o, p.Polje.Left, y + Red - 1, p.Polje.Right, y + Red - 1);
                foreach (ZadatakPlana z in l.Covek) Crtaj(p, z, l.LokomotivaID, y + Theme.Dp(3), true);
                foreach (ZadatakPlana z in l.Program) Crtaj(p, z, l.LokomotivaID, y + Theme.Dp(3) + V, false);
            }
        }

        private void Crtaj(PlatnoGrafike p, ZadatakPlana z, int lok, float y, bool covek)
        {
            float x = p.X(z.Polazak);
            var r = new RectangleF(x, y + 1, Math.Max(Theme.Dp(2), p.X(z.Dolazak) - x), V - Theme.Dp(3));
            bool bez = (covek ? bezC : bezP).Contains(z.RB);
            Color c = Theme.TekstSporedni;
            if (z.Vrsta == VrstaZadatka.Prevoz)
            {
                if (z.Poslovi.Count == 0 || !boje.TryGetValue(z.Poslovi[0].JobID, out c)) c = Theme.TekstSporedni;
                bool vozi = z.Uloga(lok) != UlogaLok.PreveziSe;
                using (var b = new SolidBrush(vozi ? c : Color.White)) p.G.FillRectangle(b, r);
                if (!vozi) using (var o = new Pen(c, Theme.Dp(2))) p.G.DrawRectangle(o, r.X, r.Y, r.Width, r.Height);
                p.Tekst(string.Join("+", z.Poslovi.Select(j => j.Broj)), p.Debeo, vozi ? Color.White : c, RectangleF.Inflate(r, -Theme.Dp(3), 0));
            }
            else
            {
                bool rezi = z.Vrsta == VrstaZadatka.Rezi;
                if (rezi) using (var b = new SolidBrush(Color.White)) p.G.FillRectangle(b, r);
                else using (var b = new HatchBrush(HatchStyle.LightUpwardDiagonal, Theme.LinijaHover, Color.White)) p.G.FillRectangle(b, r);
                using (var o = new Pen(c) { DashStyle = rezi ? DashStyle.Dash : DashStyle.Solid }) p.G.DrawRectangle(o, r.X, r.Y, r.Width, r.Height);
                p.Tekst(rezi ? "reži" : "manevra", p.Mali, Theme.Tekst, RectangleF.Inflate(r, -Theme.Dp(3), 0));
            }
            if (bez) using (var o = new Pen(BojeGrafike.Problem, Theme.Dp(3))) p.G.DrawLine(o, r.Left, r.Bottom, r.Right, r.Bottom);
            p.Pogoci.Add(new PogodakGrafike { Mesto = r, Izbor = new IzborGrafike(VrstaIzbora.Lokomotiva, covek ? 1 : 2), ZadatakRB = z.RB, LokomotivaID = lok, Opis = (covek ? "Čovek: " : "Program: ") + rez.Zadatak(z, lok) + (bez ? "\nNema mašinovođe." : "") });
        }

        protected override void CrtajZaglavlje(PlatnoGrafike p)
        {
            float levo = p.Polje.Left - SirinaZaglavlja;
            using (var b = new SolidBrush(Theme.ZaglavljeTabele)) p.G.FillRectangle(b, levo, p.Polje.Top, SirinaZaglavlja, p.Polje.Height);
            for (int i = 0; i < rez.Lokomotive.Count; i++)
            {
                RedLokomotive l = rez.Lokomotive[i];
                float y = p.Y(i * Red);
                if (y > p.Polje.Bottom || y + Red < p.Polje.Top) continue;
                using (var o = new Pen(Theme.LinijaHover)) p.G.DrawLine(o, levo, y + Red - 1, p.Polje.Left, y + Red - 1);
                float s = Theme.Dp(104);
                using (var b = new SolidBrush(Theme.Tekst)) p.G.DrawString(l.Naziv, p.Debeo, b, new RectangleF(levo + Theme.Dp(6), y, s, V + Theme.Dp(3)), PlatnoGrafike.Levo);
                using (var b = new SolidBrush(Theme.TekstSporedni))
                {
                    if (!l.Razlika) p.G.DrawString("isti vozovi", p.Mali, b, new RectangleF(levo + Theme.Dp(6), y + V, s, V), PlatnoGrafike.Levo);
                    p.G.DrawString("čovek", p.Mali, b, new RectangleF(levo + s + Theme.Dp(8), y + Theme.Dp(3), Theme.Dp(58), V), PlatnoGrafike.Levo);
                    p.G.DrawString("program", p.Mali, b, new RectangleF(levo + s + Theme.Dp(8), y + Theme.Dp(3) + V, Theme.Dp(58), V), PlatnoGrafike.Levo);
                }
            }
        }

        // Ista slika za izveštaj, bez ekrana.
        internal Bitmap Slika(int sirina, float uvecanje, string naslov)
        {
            int gore = Theme.Dp(30), dole = Theme.Dp(28), visina = gore + Visina(rez.Lokomotive.Count) + dole;
            var slika = new Bitmap((int)(sirina * uvecanje), (int)(visina * uvecanje));
            using (Graphics g = Graphics.FromImage(slika))
            {
                g.Clear(Color.White);
                g.ScaleTransform(uvecanje, uvecanje);
                NacrtajStranu(g, new Rectangle(0, gore, sirina, visina - gore - dole), new List<int> { 0 }, 0);
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                using (var f = new Font(Theme.Tekstualni(9f).FontFamily, Theme.Dp(16), FontStyle.Bold, GraphicsUnit.Pixel)) using (var b = new SolidBrush(Theme.Tekst)) g.DrawString(naslov, f, b, Theme.Dp(6), Theme.Dp(4));
                using (var f = new Font(Theme.Tekstualni(9f).FontFamily, Theme.Dp(12), FontStyle.Regular, GraphicsUnit.Pixel)) using (var b = new SolidBrush(Theme.TekstSporedni))
                    g.DrawString("Broj u traci je ID najave; ista najava ima istu boju u oba plana. Isprekidano: reži vožnja. Šrafirano: manevra. Crvena linija ispod: nema mašinovođe.", f, b, Theme.Dp(6), visina - dole + Theme.Dp(6));
            }
            return slika;
        }
    }
}
