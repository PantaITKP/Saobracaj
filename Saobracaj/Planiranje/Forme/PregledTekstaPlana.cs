using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using Saobracaj.Planiranje.TmpPlan;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Forme
{
    // Boje lokomotiva u tekstu, na mapi i u spisku putovanja. Crvena se ne koristi: ona znači „nedostaje trasa“.
    internal static class BojeLokomotiva
    {
        private static readonly string[] Boje =
        {
            "#1F5FA8", "#00796B", "#7B3FA0", "#B26A00", "#2E7D32", "#0097A7", "#5D4037", "#3949AB", "#7C8B00", "#AD6FC4", "#455A64", "#00A651",
            "#4F8FD9", "#8D6E63", "#51408F", "#C49000", "#558B2F", "#26A69A", "#6A7B8C", "#9C6B30", "#1B3A6B", "#66A61E", "#8E7CC3", "#006064"
        };

        internal static string Html(int redni) { return Boje[Math.Abs(redni) % Boje.Length]; }
        internal static Color Boja(int redni) { return ColorTranslator.FromHtml(Html(redni)); }
    }

    // Blokovi teksta plana, jedan po lokomotivi. Klik na deo teksta javlja zadatak i lokomotivu; upozorenje je označeno podlogom i opisom na prelazu mišem.
    internal sealed class PregledTekstaPlana : RichTextBox
    {
        private sealed class Deo
        {
            internal int Od, Duzina, Lok;
            internal int? RB;
            internal bool Upozorenje;
        }

        internal static readonly Color PodlogaUpozorenja = ColorTranslator.FromHtml("#FFF1CC");
        private static readonly Color PodlogaIzbora = ColorTranslator.FromHtml("#DCE9F7");
        private readonly List<Deo> delovi = new List<Deo>();
        private readonly ToolTip opis = new ToolTip { InitialDelay = 300, AutoPopDelay = 20000 };
        private Deo podMisem;
        private int? izabranRB;

        internal event Action<int?, int> Izabrano;              // RB zadatka, lokomotiva (-1 = deo teksta bez lokomotive)
        internal event Action<int?, int, Point> DesniKlik;
        internal Func<int, string> OpisZadatka;

        internal PregledTekstaPlana()
        {
            ReadOnly = true;
            BorderStyle = BorderStyle.None;
            BackColor = Color.White;
            DetectUrls = false;
            HideSelection = true;
            Font = Theme.Tekstualni(10f);
        }

        private static string Zapis(string s)
        {
            var b = new StringBuilder();
            foreach (char c in s)
                if (c == '\\' || c == '{' || c == '}') b.Append('\\').Append(c);
                else if (c < 128) b.Append(c);
                else b.Append("\\u").Append((short)c).Append('?');
            return b.ToString();
        }

        private static string Boja(Color c) { return "\\red" + c.R + "\\green" + c.G + "\\blue" + c.B + ";"; }

        internal void Prikazi(IList<PasusPlana> pasusi, Func<int, int> redniLok)
        {
            delovi.Clear();
            podMisem = null;
            var boje = new StringBuilder(";" + Boja(Theme.Tekst) + Boja(Theme.TekstSporedni) + Boja(PodlogaUpozorenja) + Boja(Theme.Akcent));
            var telo = new StringBuilder();
            int poz = 0, brojBoje = 5;
            foreach (PasusPlana p in pasusi)
            {
                // Odeljak „Prevoz osoblja“ nema lokomotivu; klik na vožnju bira zadatak putnika.
                int lok = p.Lokomotive.Count == 0 ? -1 : p.Lokomotive[0];
                boje.Append(Boja(lok < 0 ? Theme.TekstSporedni : BojeLokomotiva.Boja(redniLok(lok))));
                bool prvi = true;
                foreach (KomadTeksta k in p.Komadi)
                {
                    if (k.Tekst.Length == 0) continue;
                    delovi.Add(new Deo { Od = poz, Duzina = k.Tekst.Length, Lok = lok, RB = k.ZadatakRB, Upozorenje = k.Upozorenje });
                    poz += k.Tekst.Length;
                    if (prvi) telo.Append("{\\b\\fs24\\cf" + brojBoje + " " + Zapis(k.Tekst) + "}");
                    else
                    {
                        // Razmak ispred rečenice ostaje bez podloge, da se susedna upozorenja vide odvojeno.
                        string t = k.Tekst.TrimStart(), razmak = k.Tekst.Substring(0, k.Tekst.Length - t.Length);
                        bool osoblje = !k.ZadatakRB.HasValue && t.StartsWith(TmpTekst.OznakaOstalog);
                        // Novi red u pasusu je u RTF-u „\line“ (u tekstu kontrole i dalje jedan znak, pa položaji delova ostaju isti).
                        telo.Append(razmak.Replace("\n", "\\line ")).Append("{\\cf" + (osoblje ? 2 : 1) + (k.Upozorenje ? "\\highlight3" : "") + " " + Nedostaje(t) + "}");
                    }
                    prvi = false;
                }
                telo.Append("\\par ");
                poz++;
                brojBoje++;
            }
            string font = Font.Name;
            base.Rtf = "{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0 " + Zapis(font) + ";}}{\\colortbl " + boje + "}\\f0\\fs20\\sa160\\sl276\\slmult1 " + telo + "}";
            Oznaci(izabranRB, null, false);
        }

        // „NEDOSTAJE …“ se ističe i kad deo teksta nema upozorenje.
        private static string Nedostaje(string t)
        {
            return Zapis(t).Replace("NEDOSTAJE", "{\\b\\cf4 NEDOSTAJE}");
        }

        internal void Oznaci(int? rb, int? lok, bool pomeri = true)
        {
            int start = SelectionStart, duz = SelectionLength;
            foreach (Deo d in delovi.Where(x => izabranRB.HasValue && x.RB == izabranRB)) Podloga(d, d.Upozorenje ? PodlogaUpozorenja : BackColor);
            izabranRB = rb;
            List<Deo> novi = delovi.Where(x => rb.HasValue && x.RB == rb).ToList();
            foreach (Deo d in novi) Podloga(d, PodlogaIzbora);
            Deo cilj = novi.OrderBy(x => lok.HasValue && x.Lok == lok ? 0 : 1).FirstOrDefault() ?? delovi.FirstOrDefault(x => lok.HasValue && x.Lok == lok);
            Select(pomeri && cilj != null ? cilj.Od : Math.Min(start, TextLength), pomeri && cilj != null ? 0 : duz);
            if (pomeri && cilj != null) ScrollToCaret();
        }

        private void Podloga(Deo d, Color boja)
        {
            string t = Text.Substring(d.Od, Math.Min(d.Duzina, Math.Max(0, TextLength - d.Od)));
            int razmak = t.Length - t.TrimStart().Length;
            Select(d.Od + razmak, t.Length - razmak);
            SelectionBackColor = boja;
        }

        private Deo Na(Point p)
        {
            if (TextLength == 0) return null;
            int i = GetCharIndexFromPosition(p);
            Point t = GetPositionFromCharIndex(i);
            // Ispod poslednjeg reda nema teksta, a kontrola ipak vraća najbliži znak.
            if (p.Y > t.Y + Font.Height * 2) return null;
            return delovi.LastOrDefault(d => d.Od <= i && i <= d.Od + d.Duzina);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (SelectionLength > 0 && e.Button == MouseButtons.Left) return;   // korisnik je izabrao tekst za kopiranje
            Deo d = Na(e.Location);
            if (d == null) return;
            if (Izabrano != null) Izabrano(d.RB, d.Lok);
            if (e.Button == MouseButtons.Right && DesniKlik != null) DesniKlik(d.RB, d.Lok, PointToScreen(e.Location));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Deo d = Na(e.Location);
            if (d == podMisem) return;
            podMisem = d;
            opis.SetToolTip(this, d == null || !d.RB.HasValue || OpisZadatka == null ? null : OpisZadatka(d.RB.Value));
        }
    }
}
