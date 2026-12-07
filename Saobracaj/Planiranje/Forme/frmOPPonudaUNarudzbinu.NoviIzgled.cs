using System;
using System.Data;
using System.Drawing;
using System.Windows.Forms;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Forme
{
    public partial class frmOPPonudaUNarudzbinu
    {
        private void PrimeniNoviIzgled()
        {
            var izgled = new IzgledForme(this, "Prodaja / Ponude", "Ponude u porudžbinu", null);

            polja.IzborSaPretragom("PlatilacID", "Platilac", siroko: true)
                .Tekst("Narudzbina", "Zadnja porudžbina", siroko: true)
                .Prikaz("Period", "Ponude")
                .Dugmad(
                    EkranOP.Dugme("Osveži", (s, e) => { var _ = Osvezi(ponudaID); }),
                    EkranOP.Dugme("Prenesi u porudžbinu", (s, e) => Prenesi()));
            ((TextBox)polja.Polje("Narudzbina")).ReadOnly = true;
            polja.Polje("Period").Text = "od " + Podaci.PonudaUNarudzbinuRepo.OdDatuma.ToString("dd.MM.yyyy") + " (ova i prethodna godina)";
            var platilac = (ComboBox)polja.Polje("PlatilacID");
            platilac.SelectedIndexChanged += (s, e) => { var _ = IzabranPlatilac(); };

            tabPonude.SelectionChanged += (s, e) => { var _ = IzabranaPonuda(); };
            tabPonude.DataBindingComplete += (s, e) =>
            {
                foreach (string k in new[] { "Datum", "Važi do" })
                    if (tabPonude.Columns.Contains(k)) tabPonude.Columns[k].DefaultCellStyle.Format = "dd.MM.yyyy";
                if (tabPonude.Columns.Contains("Iznos")) tabPonude.Columns["Iznos"].DefaultCellStyle.Format = "N2";
            };

            // Stavke: menjaju se samo „Izaberi“ i „Kol. za prenos“; čekiranje ulazi u podatke odmah.
            tabStavke.DataBindingComplete += (s, e) =>
            {
                tabStavke.ReadOnly = false;
                foreach (DataGridViewColumn c in tabStavke.Columns)
                {
                    c.ReadOnly = c.Name != "Izaberi" && c.Name != "Kol. za prenos";
                    if (c.ValueType == typeof(decimal)) c.DefaultCellStyle.Format = c.Name == "Rabat %" ? "N2" : "#,##0.####";
                }
                if (tabStavke.Columns.Contains("Naziv")) tabStavke.Columns["Naziv"].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            };
            tabStavke.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (tabStavke.IsCurrentCellDirty && tabStavke.CurrentCell is DataGridViewCheckBoxCell) tabStavke.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            tabStavke.CellValueChanged += (s, e) => StavkaPromenjena(e);
            tabStavke.DataError += (s, e) =>
            {
                e.ThrowException = false;
                EkranOP.Poruka(this, "Količina za prenos mora biti broj.");
            };
            // Već preneta stavka: tamnonarandžasto slovo i oblačić sa količinom i porudžbinom (vezano za podatke reda, radi i posle sortiranja).
            tabStavke.CellFormatting += (s, e) =>
            {
                DataRow red = RedStavke(e.RowIndex);
                if (red != null && Preneto(red) > 0) e.CellStyle.ForeColor = Color.DarkOrange;
            };
            tabStavke.CellToolTipTextNeeded += (s, e) =>
            {
                DataRow red = RedStavke(e.RowIndex);
                if (red != null && Preneto(red) > 0)
                    e.ToolTipText = "preneto " + Preneto(red).ToString("#,##0.####") + " u porudžbinu " + Convert.ToString(red["Zadnja porudžbina"]);
            };

            // Gore ponude platioca, dole stavke izabrane ponude; granica se pomera mišem.
            var podela = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal };
            podela.Panel1.Controls.Add(tabPonude);
            podela.Panel1.Controls.Add(new Label { Text = "Ponude platioca", Dock = DockStyle.Top, Height = Theme.Dp(22), TextAlign = ContentAlignment.MiddleLeft });
            podela.Panel2.Controls.Add(tabStavke);
            podela.Panel2.Controls.Add(new Label { Text = "Stavke izabrane ponude (čekirajte stavke i po potrebi promenite količinu za prenos)", Dock = DockStyle.Top, Height = Theme.Dp(22), TextAlign = ContentAlignment.MiddleLeft });
            tabPonude.Dock = DockStyle.Fill;
            tabStavke.Dock = DockStyle.Fill;
            tabPonude.BringToFront();
            tabStavke.BringToFront();
            bool podeljeno = false;
            podela.SizeChanged += (s, e) =>
            {
                if (podeljeno || podela.Height < Theme.Dp(300)) return;
                podeljeno = true;
                podela.SplitterDistance = podela.Height * 40 / 100;
            };

            // Kartica gore, podela ispod; visina kartice prati širinu (kao EkranOP.Strana).
            var strana = new Panel { Dock = DockStyle.Fill };
            strana.Controls.Add(podela);
            polja.Kartica.Dock = DockStyle.Top;
            strana.Controls.Add(polja.Kartica);
            EventHandler rasporedi = (s, e) =>
            {
                if (strana.ClientSize.Width > 0)
                    polja.Kartica.Height = polja.Kartica.Rasporedi(strana.ClientSize.Width);
            };
            strana.Resize += rasporedi;
            strana.HandleCreated += rasporedi;

            Load += (s, e) => { var _ = UcitajPlatioce(); };
            izgled.Zavrsi(strana, 1200, 780);
        }
    }
}
