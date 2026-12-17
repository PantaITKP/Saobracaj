using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Forme
{
    // Razlog izmene (OP_066): skidanje potvrde i promena današnjeg dana. Tekst od najmanje 3 znaka; padajući spisak ranije unetih razloga.
    // null = odustao.
    internal static class DijalogRazloga
    {
        internal static string Pitaj(IWin32Window vlasnik, Font font, string naslov, string pitanje, string pocetni = null)
        {
            List<string> raniji;
            try { raniji = TurnusPlanRepo.RanijiRazlozi(); }
            catch { raniji = new List<string>(); }
            int w = Theme.Dp(460);
            using (var f = new Form { Text = naslov, FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MinimizeBox = false,
                                      MaximizeBox = false, ShowInTaskbar = false, Font = font, AutoScaleMode = AutoScaleMode.None })
            {
                int x = Theme.Dp(12), y = Theme.Dp(12);
                var l = new Label { Text = pitanje, AutoSize = false, Left = x, Top = y, Width = w - 2 * x, Height = Theme.Dp(40) };
                y = l.Bottom + Theme.Dp(6);
                var cb = new ComboBox { Left = x, Top = y, Width = w - 2 * x, DropDownStyle = ComboBoxStyle.DropDown, MaxLength = 300,
                                        AutoCompleteMode = AutoCompleteMode.SuggestAppend, AutoCompleteSource = AutoCompleteSource.ListItems };
                cb.Items.AddRange(raniji.Cast<object>().ToArray());
                y = cb.Bottom + Theme.Dp(6);
                var info = new Label { Text = "Najmanje " + PotvrdaSmene.NajmanjeZnakovaRazloga + " znaka. Razlog ide u istoriju dana (ko, kada, forma).", AutoSize = false,
                                       Left = x, Top = y, Width = w - 2 * x, Height = Theme.Dp(20), ForeColor = Color.DimGray };
                y = info.Bottom + Theme.Dp(8);
                var ok = new Button { Text = "U redu", DialogResult = DialogResult.OK, Width = Theme.Dp(90), Height = Theme.Dp(28), Top = y, Left = w - x - Theme.Dp(190), Enabled = false };
                var ne = new Button { Text = "Odustani", DialogResult = DialogResult.Cancel, Width = Theme.Dp(90), Height = Theme.Dp(28), Top = y, Left = w - x - Theme.Dp(90) };
                cb.TextChanged += (s, e) => ok.Enabled = cb.Text.Trim().Length >= PotvrdaSmene.NajmanjeZnakovaRazloga;
                if (!string.IsNullOrEmpty(pocetni)) cb.Text = pocetni;
                f.Controls.AddRange(new Control[] { l, cb, info, ok, ne });
                f.AcceptButton = ok;
                f.CancelButton = ne;
                f.ClientSize = new Size(w, ok.Bottom + Theme.Dp(12));
                if (f.ShowDialog(vlasnik) != DialogResult.OK) return null;
                string r = cb.Text.Trim();
                return r.Length >= PotvrdaSmene.NajmanjeZnakovaRazloga ? r : null;
            }
        }
    }
}
