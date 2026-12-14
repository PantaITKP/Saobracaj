using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Kontrole
{
    // Meni filtera kolone kao u Excelu: sortiranje, pretraga i lista vrednosti za čekiranje.
    // Izabrane vrednosti: null = sve (kolona nije filtrirana); prazna vrednost je u listi „(prazno)“.
    internal static class FilterKolone
    {
        internal const string Prazno = "(prazno)";

        internal static void Prikazi(Control vlasnik, Point ekran, IEnumerable<string> vrednosti, HashSet<string> izabrane,
            Action<bool> sortiraj, Action<HashSet<string>> primeni, Action sakrij)
        {
            List<string> sve = vrednosti.Select(v => string.IsNullOrEmpty(v) ? Prazno : v).Distinct()
                .OrderBy(v => v == Prazno ? 1 : 0).ThenBy(v => v, StringComparer.CurrentCultureIgnoreCase).ToList();
            var stanje = sve.ToDictionary(v => v, v => izabrane == null || izabrane.Contains(v));

            var dd = new ToolStripDropDown { Padding = Padding.Empty, AutoClose = true };
            var panel = new Panel { Size = new Size(Theme.Dp(250), Theme.Dp(380)), BackColor = Color.White, Padding = new Padding(Theme.Dp(8)), Font = Theme.Tekstualni(9f) };
            Func<string, Button> dugme = t =>
            {
                var b = new Button { Text = Saobracaj.Lokalizacija.Jezik.T(t), Dock = DockStyle.Top, Height = Theme.Dp(28), TextAlign = ContentAlignment.MiddleLeft };
                ThemeApplier.StilDugmeta(b, false);
                return b;
            };
            Button rastuce = dugme("Sortiraj A → Ž"), opadajuce = dugme("Sortiraj Ž → A");
            Button sakrijKolonu = sakrij == null ? null : dugme("Sakrij kolonu");
            var pretraga = new TextBox { Dock = DockStyle.Top };
            var lista = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false, BorderStyle = BorderStyle.FixedSingle };
            var dno = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Theme.Dp(38), FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, Theme.Dp(6), 0, 0) };
            var otkazi = new Button { Text = Saobracaj.Lokalizacija.Jezik.T("Otkaži"), AutoSize = true };
            var uRedu = new Button { Text = Saobracaj.Lokalizacija.Jezik.T("U redu"), AutoSize = true };
            ThemeApplier.StilDugmeta(otkazi, false);
            ThemeApplier.StilDugmeta(uRedu, true);
            dno.Controls.Add(otkazi);
            dno.Controls.Add(uRedu);

            const string SveStavke = "(Izaberi sve)";
            bool punim = false;
            Func<List<string>> vidljive = () =>
            {
                string q = pretraga.Text.Trim();
                return q.Length == 0 ? sve : sve.Where(v => v.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0).ToList();
            };
            Action napuni = () =>
            {
                punim = true;
                lista.BeginUpdate();
                lista.Items.Clear();
                List<string> v = vidljive();
                lista.Items.Add(SveStavke, v.Count > 0 && v.All(x => stanje[x]));
                foreach (string x in v) lista.Items.Add(x, stanje[x]);
                lista.EndUpdate();
                punim = false;
            };
            // ItemCheck stiže pre promene; „(Izaberi sve)“ menja sve vidljive stavke posle obrade događaja.
            lista.ItemCheck += (s, e) =>
            {
                if (punim) return;
                bool cek = e.NewValue == CheckState.Checked;
                if (e.Index == 0)
                {
                    foreach (string x in vidljive()) stanje[x] = cek;
                    lista.BeginInvoke((Action)(() =>
                    {
                        punim = true;
                        for (int i = 1; i < lista.Items.Count; i++) lista.SetItemChecked(i, cek);
                        punim = false;
                    }));
                }
                else stanje[(string)lista.Items[e.Index]] = cek;
            };
            pretraga.TextChanged += (s, e) => napuni();

            rastuce.Click += (s, e) => { dd.Close(); sortiraj(false); };
            opadajuce.Click += (s, e) => { dd.Close(); sortiraj(true); };
            if (sakrijKolonu != null) sakrijKolonu.Click += (s, e) => { dd.Close(); sakrij(); };
            otkazi.Click += (s, e) => dd.Close();
            uRedu.Click += (s, e) =>
            {
                // Uz pretragu važe samo pronađene i čekirane vrednosti (kao u Excelu).
                List<string> v = vidljive();
                var izbor = new HashSet<string>(v.Where(x => stanje[x]));
                if (pretraga.Text.Trim().Length == 0) izbor.UnionWith(sve.Where(x => stanje[x]));
                dd.Close();
                primeni(izbor.Count == sve.Count ? null : izbor);
            };

            // Dock ide od poslednje dodate kontrole: dno, pa dugmad odozgo, a lista (prva dodata) popunjava ostatak.
            panel.Controls.Add(lista);
            panel.Controls.Add(new Panel { Dock = DockStyle.Top, Height = Theme.Dp(6) });
            panel.Controls.Add(pretraga);
            panel.Controls.Add(new Label { Text = Saobracaj.Lokalizacija.Jezik.T("Pretraga"), Dock = DockStyle.Top, Height = Theme.Dp(20), ForeColor = Theme.TekstSporedni });
            if (sakrijKolonu != null) panel.Controls.Add(sakrijKolonu);
            panel.Controls.Add(opadajuce);
            panel.Controls.Add(rastuce);
            panel.Controls.Add(dno);
            napuni();

            dd.Items.Add(new ToolStripControlHost(panel) { AutoSize = false, Size = panel.Size, Margin = Padding.Empty, Padding = Padding.Empty });
            dd.Closed += (s, e) => vlasnik.BeginInvoke((Action)dd.Dispose);
            dd.Show(ekran);
            pretraga.Focus();
        }
    }
}
