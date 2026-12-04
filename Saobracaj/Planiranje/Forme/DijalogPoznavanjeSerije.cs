using System;
using System.Windows.Forms;
using Saobracaj.Planiranje.Kontrole;

namespace Saobracaj.Planiranje.Forme
{
    // Poznavanje serije lokomotiva (dorada 2): rok važenja sa „Trajno“ i napomena.
    // Menja se samo prosleđena stavka; vraća true ako je dijalog potvrđen.
    internal static class DijalogPoznavanjeSerije
    {
        internal static bool Prikazi(IWin32Window vlasnik, string radnik, string serija, StavkaMatrice s)
        {
            using (var d = new MaliDijalog("Poznavanje serije"))
            {
                d.Natpis(radnik + " – " + serija);
                CheckBox trajno = d.Cekiranje("Trajno (bez roka)", !s.VaziDo.HasValue);
                DateTimePicker datum = d.Datum("Važi do", s.VaziDo ?? DateTime.Today.AddYears(1));
                datum.Enabled = !trajno.Checked;
                trajno.CheckedChanged += (o, e) => datum.Enabled = !trajno.Checked;
                TextBox napomena = d.Tekst("Napomena");
                napomena.MaxLength = 300;
                napomena.Text = s.Napomena ?? "";
                if (!d.Prikazi(vlasnik)) return false;
                s.VaziDo = trajno.Checked ? (DateTime?)null : datum.Value.Date;
                s.Napomena = string.IsNullOrWhiteSpace(napomena.Text) ? null : napomena.Text.Trim();
                return true;
            }
        }
    }
}
