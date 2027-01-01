using System;
using System.Windows.Forms;
using Saobracaj.Tema;
using Saobracaj.Tema.Controls;

namespace Saobracaj.Dokumenta
{
    public partial class frmEvidencijaRada
    {
        // Gridovi se spustaju za trecinu svoje visine, a polja iznad se razmicu po visini.
        private void RasporediPolja()
        {
            int pomak = dataGridView1.Height / 3;
            int pocetak = dtpVremeOd.Top;
            int vrh = dataGridView1.Top;
            double razmak = (double)(vrh + pomak - pocetak) / (vrh - pocetak);

            foreach (Control polje in Controls)
            {
                if (polje.Dock != DockStyle.None || polje.Top <= pocetak || polje.Top >= vrh)
                    continue;
                if (polje == dataGridView2 || polje == dataGridView3 || polje == btnUnesi || polje == txtKomentar)
                    continue;

                double sredina = polje.Top + polje.Height / 2.0;
                polje.Top = (int)Math.Round(pocetak + (sredina - pocetak) * razmak - polje.Height / 2.0);
            }

            // Donja ivica gridova ostaje gde je bila.
            foreach (Control donji in new Control[] { dataGridView1, dataGridView2, btnUnesi })
                donji.SetBounds(donji.Left, donji.Top + pomak, donji.Width, donji.Height - pomak);

            dataGridView3.Height += pomak;
            txtOznaka.Left += 4;
        }

        private void PrimeniNoviIzgled()
        {
            RasporediPolja();
            IzgledForme.Akcija(toolStripButton1, "Plaćeno", Ikona.Lista, Theme.Tekst);
            IzgledForme.Akcija(toolStripButton3, "Računi", Ikona.Lista, Theme.Tekst);
            IzgledForme.Akcija(toolStripButton2, "Kontrolisano outside", Ikona.Lista, Theme.Tekst);
            IzgledForme.Akcija(toolStripButton4, "Log file", Ikona.Sat, Theme.Tekst);
            IzgledForme.Akcija(toolStripButton5, "PPK", Ikona.Lista, Theme.Tekst);
            IzgledForme.Akcija(toolStripButton6, "Arhiiraj zapise", Ikona.Lista, Theme.Tekst);
            IzgledForme.Akcija(toolStripButton7, "Kontrolisano dispecer", Ikona.Lista, Theme.Tekst);
            IzgledForme.Akcija(toolStripButton8, "Kontrolisano Admin", Ikona.Lista, Theme.Tekst);
            IzgledForme.ZadrziRaspored(this, "Evidencija rada / Evidencija aktivnosti", "Unos rada radnika", toolStrip1, () => string.IsNullOrWhiteSpace(txtSifra.Text) ? "" : "#" + txtSifra.Text.Trim());
            PrimeniPravaNaIznose();
        }
    }
}
