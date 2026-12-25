using System;
using System.Data;
using System.Drawing;
using System.Windows.Forms;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Forme
{
    // Izbor jedne stanice kucanjem (forma tmpJOBS): ručna pozicija lokomotive i ispravka naziva u tekstu plana.
    internal sealed class DijalogStanica : Form
    {
        private readonly UredjivacReda polja;
        private readonly bool saTekstom;

        internal int? StanicaID
        {
            get { object v = ((ComboBox)polja.Polje("ID")).SelectedValue; return v == null || v == DBNull.Value ? (int?)null : Convert.ToInt32(v); }
        }

        internal string Tekst { get { return polja.Polje("Tekst").Text.Trim(); } }

        internal DijalogStanica(string naslov, string natpis, DataTable stanice, int? izabrana, string natpisTeksta, Func<int, string> tekstStanice)
        {
            saTekstom = natpisTeksta != null;
            Text = naslov;
            Font = Theme.Tekstualni(9.5f);
            BackColor = Color.White;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = MaximizeBox = ShowInTaskbar = false;
            polja = new UredjivacReda(naslov).IzborSaPretragom("ID", natpis, true);
            if (saTekstom) polja.Tekst("Tekst", natpisTeksta, true);
            polja.IzvorIzbora("ID", stanice, "Naziv", "ID", true);
            var c = (ComboBox)polja.Polje("ID");
            c.BindingContext = new BindingContext();
            if (saTekstom) c.SelectedValueChanged += (s, e) => polja.Polje("Tekst").Text = StanicaID.HasValue ? tekstStanice(StanicaID.Value) : "";
            if (izabrana.HasValue) c.SelectedValue = izabrana.Value;

            int sirina = Theme.Dp(440), visina = polja.Kartica.Rasporedi(sirina);
            polja.Kartica.SetBounds(0, 0, sirina, visina);
            var ok = new Button { Text = "Sačuvaj" };
            var ne = new Button { Text = "Odustani", DialogResult = DialogResult.Cancel };
            ThemeApplier.StilDugmeta(ok, true);
            ThemeApplier.StilDugmeta(ne, false);
            // Mesta ispod polja ima i za listu predloga.
            int dno = visina + Theme.Dp(150);
            ne.SetBounds(sirina - Theme.Dp(220), dno, Theme.Dp(100), Theme.Dp(30));
            ok.SetBounds(sirina - Theme.Dp(114), dno, Theme.Dp(100), Theme.Dp(30));
            ok.Click += (s, e) =>
            {
                if (!StanicaID.HasValue) { EkranOP.Poruka(this, "Izabrati stanicu iz spiska."); return; }
                if (saTekstom && Tekst.Length == 0) { EkranOP.Poruka(this, "Upisati naziv stanice."); return; }
                DialogResult = DialogResult.OK;
            };
            Controls.AddRange(new Control[] { ok, ne, polja.Kartica });
            ClientSize = new Size(sirina, dno + Theme.Dp(42));
            CancelButton = ne;
        }
    }
}
