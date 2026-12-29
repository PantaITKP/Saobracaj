using System;
using System.Drawing;
using System.Windows.Forms;
using Saobracaj.Lokalizacija;

namespace Saobracaj.Agenti_jobs
{
    // Red je promenjen na drugom računaru. Ucitaj odbacuje lokalnu izmenu i čita sveže podatke.
    internal sealed class SukobIzmenaException : InvalidOperationException
    {
        internal readonly Action Ucitaj;
        internal SukobIzmenaException(string poruka, Action ucitaj, Exception uzrok) : base(poruka, uzrok) { Ucitaj = ucitaj; }
    }

    // Pitanje sa sopstvenim natpisima na dugmadima.
    internal static class Pitanje
    {
        // Redni broj dugmeta; -1 kada je prozor zatvoren (Esc ili X).
        internal static int Pitaj(IWin32Window vlasnik, string tekst, string naslov, params string[] dugmad)
        {
            using (Form f = Napravi(tekst, naslov, dugmad))
            {
                f.ShowDialog(vlasnik);
                return f.Tag is int ? (int)f.Tag : -1;
            }
        }

        internal static Form Napravi(string tekst, string naslov, params string[] dugmad)
        {
            var f = new Form
            {
                Text = Jezik.T(naslov), Font = SystemFonts.MessageBoxFont, FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent,
                MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, KeyPreview = true,
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, AutoScaleMode = AutoScaleMode.Font
            };
            int sirina = Math.Max(420, f.Font.Height * 28);
            var red = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Padding = new Padding(12) };
            red.Controls.Add(new Label { Text = Jezik.T(tekst), AutoSize = true, MaximumSize = new Size(sirina, 0), Margin = new Padding(3, 3, 3, 14) });
            var traka = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MaximumSize = new Size(sirina + 40, 0), Anchor = AnchorStyles.Right };
            for (int i = 0; i < dugmad.Length; i++)
            {
                int broj = i;
                var b = new Button { Text = Jezik.T(dugmad[i]), AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(8, 3, 8, 3), UseMnemonic = false };
                b.Click += (s, e) => { f.Tag = broj; f.Close(); };
                traka.Controls.Add(b);
            }
            red.Controls.Add(traka);
            f.Controls.Add(red);
            f.KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) f.Close(); };
            // Enter ne sme sam da odbaci izmenu: početno je izabrano poslednje dugme (ostavi / odustani).
            f.Shown += (s, e) => traka.Controls[traka.Controls.Count - 1].Focus();
            return f;
        }

        // Zajednički prikaz greške: sukob nudi ponovno učitavanje, ostalo je obična poruka.
        internal static void Greska(IWin32Window vlasnik, Exception ex, string naslov)
        {
            var sukob = ex as SukobIzmenaException;
            if (sukob == null) { Poruka.Show(vlasnik, ex.Message, naslov); return; }
            if (Pitaj(vlasnik, sukob.Message, naslov, "Učitaj ponovo (moja izmena se odbacuje)", "Ostavi") != 0) return;
            try { sukob.Ucitaj(); }
            catch (Exception e)
            {
                OperationalDiagnostics.Write("Ponovno učitavanje posle sukoba: " + e);
                Poruka.Show(vlasnik, e.Message, naslov);
            }
        }
    }
}
