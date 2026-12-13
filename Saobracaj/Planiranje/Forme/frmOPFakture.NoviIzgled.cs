using System;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Forme
{
    public partial class frmOPFakture
    {
        private const string KolonaPdvIzbor = "PDV_izbor";

        private void PrimeniNoviIzgled()
        {
            var izgled = new IzgledForme(this, "Prodaja / Ponude", "Fakture", null);

            polja.IzborSaPretragom("PlatilacID", "Platilac", siroko: true)
                .IzborVrednosti("Izvor", "Izvor", IzvorPorudzbenica, IzvorJob)
                .Datum("DatumFakture", "Datum fakture")
                .Datum("DatumPrometa", "Datum prometa")
                .Izbor("Banka", "Račun banke", siroko: true)
                .Cekiranja("SviPartneri", "Porudžbenice svih partnera")
                .Dugmad(
                    EkranOP.Dugme("Osveži", (s, e) => { OcistiPredlog(); var _ = Osvezi(); }),
                    EkranOP.Dugme("Napravi predlog", (s, e) => { var _ = NapraviPredlog(); }),
                    EkranOP.Dugme("Probni upis", (s, e) => Upisi(true)),
                    EkranOP.Dugme("Upiši u Largo", (s, e) => Upisi(false)));
            ((ComboBox)polja.Polje("Izvor")).SelectedItem = IzvorPorudzbenica;
            ((ComboBox)polja.Polje("PlatilacID")).SelectedIndexChanged += (s, e) => { var _ = IzabranPlatilac(); };
            ((ComboBox)polja.Polje("Izvor")).SelectedIndexChanged += (s, e) => { if (!vezivanje) { OcistiPredlog(); var _ = Osvezi(); } };
            ((CheckBox)polja.Polje("SviPartneri")).CheckedChanged += (s, e) => { if (!IzJoba) { OcistiPredlog(); var _ = Osvezi(); } };
            ((ComboBox)polja.Polje("Banka")).SelectedIndexChanged += (s, e) => { if (!vezivanje) IzborPromenjen(); };
            var datumFakture = (DateTimePicker)polja.Polje("DatumFakture");
            var datumPrometa = (DateTimePicker)polja.Polje("DatumPrometa");
            datumFakture.Value = DateTime.Today;
            datumPrometa.Value = DateTime.Today;
            datumFakture.ValueChanged += (s, e) => IzborPromenjen();
            datumPrometa.ValueChanged += (s, e) => IzborPromenjen();

            zaglavlje.Tekst("Napomena1", "Napomena 1", siroko: true, visina: Theme.Dp(44))
                .Tekst("Napomena2", "Napomena 2 (poresko oslobođenje)", siroko: true, visina: Theme.Dp(44))
                .Tekst("Napomena3", "Napomena 3", siroko: true, visina: Theme.Dp(60))
                .Tekst("Kontakt", "Kontakt osoba")
                .Broj("DanaDoPlacanja", "Dana do plaćanja", 0, 999);

            PodesiIzbor(tabGore);
            PodesiIzbor(tabDole);
            tabGore.SelectionChanged += (s, e) => { var _ = IzabranaPorudzbenica(); };
            tabPredlog.DataBindingComplete += (s, e) =>
            {
                foreach (DataGridViewColumn c in tabPredlog.Columns)
                    if (c.ValueType == typeof(decimal)) c.DefaultCellStyle.Format = c.Name == "Količina" ? "#,##0.####" : "N2";
                if (tabPredlog.Columns.Contains("Naziv")) tabPredlog.Columns["Naziv"].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            };

            // Levo izbor (gore porudžbenice ili Jobovi, dole stavke ili Jobovi koji ne mogu), desno predlog fakture.
            var levo = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal };
            Smesti(levo.Panel1, tabGore, lblGore);
            Smesti(levo.Panel2, tabDole, lblDole);

            var desno = new Panel { Dock = DockStyle.Fill };
            lblZbir.Dock = DockStyle.Bottom; lblZbir.AutoSize = false; lblZbir.Height = Theme.Dp(24); lblZbir.TextAlign = ContentAlignment.MiddleLeft;
            lblZbir.Font = new Font(lblZbir.Font, FontStyle.Bold);
            lblUpozorenja.Dock = DockStyle.Bottom; lblUpozorenja.AutoSize = false; lblUpozorenja.Height = Theme.Dp(60); lblUpozorenja.ForeColor = Color.DarkOrange;
            tabPredlog.Dock = DockStyle.Fill;
            desno.Controls.Add(tabPredlog);
            desno.Controls.Add(lblUpozorenja);
            desno.Controls.Add(lblZbir);
            zaglavlje.Kartica.Dock = DockStyle.Top;
            desno.Controls.Add(zaglavlje.Kartica);
            tabPredlog.BringToFront();

            var podela = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical };
            podela.Panel1.Controls.Add(levo);
            podela.Panel2.Controls.Add(desno);
            bool podeljeno = false;
            podela.SizeChanged += (s, e) =>
            {
                if (podeljeno || podela.Width < Theme.Dp(600) || podela.Height < Theme.Dp(300)) return;
                podeljeno = true;
                podela.SplitterDistance = podela.Width * 55 / 100;
                levo.SplitterDistance = levo.Height * 45 / 100;
            };

            // Kartica izbora gore, podela ispod; visina kartica prati širinu (kao EkranOP.Strana).
            var strana = new Panel { Dock = DockStyle.Fill };
            strana.Controls.Add(podela);
            polja.Kartica.Dock = DockStyle.Top;
            strana.Controls.Add(polja.Kartica);
            EventHandler rasporedi = (s, e) =>
            {
                if (strana.ClientSize.Width > 0) polja.Kartica.Height = polja.Kartica.Rasporedi(strana.ClientSize.Width);
                if (desno.ClientSize.Width > 0) zaglavlje.Kartica.Height = zaglavlje.Kartica.Rasporedi(desno.ClientSize.Width);
            };
            strana.Resize += rasporedi;
            strana.HandleCreated += rasporedi;
            desno.Resize += rasporedi;

            OcistiPredlog();
            Load += (s, e) => { var _ = UcitajPocetno(); };
            izgled.Zavrsi(strana, 1400, 820);
        }

        private static void Smesti(Control panel, DataGridView tabela, Label natpis)
        {
            natpis.Dock = DockStyle.Top; natpis.Height = Theme.Dp(22); natpis.TextAlign = ContentAlignment.MiddleLeft;
            tabela.Dock = DockStyle.Fill;
            panel.Controls.Add(tabela);
            panel.Controls.Add(natpis);
            tabela.BringToFront();
        }

        // Tabela izbora: menjaju se Izaberi, Količina, Cena i PDV (izbor šifre iz dbo.Davek); svaka izmena poništava predlog.
        private void PodesiIzbor(DataGridView g)
        {
            g.DataBindingComplete += (s, e) =>
            {
                bool izmenljiva = g.Columns.Contains("Izaberi");
                g.ReadOnly = !izmenljiva;
                foreach (DataGridViewColumn c in g.Columns)
                {
                    c.ReadOnly = !Podaci.FaktureLargoRepo.Izmenljive.Contains(c.Name) || c.Name == "PDV";
                    if (c.ValueType == typeof(decimal)) c.DefaultCellStyle.Format = c.Name == "Iznos" || c.Name.StartsWith("Cena") ? "N2" : "#,##0.####";
                    if (c.ValueType == typeof(DateTime)) c.DefaultCellStyle.Format = "dd.MM.yyyy";
                    if (!c.ReadOnly) c.DefaultCellStyle.BackColor = Color.LightYellow;
                }
                // Artikal se prikazuje nazivom: šifra je skrivena, naziv stoji na njenom mestu pod imenom „Artikal“.
                if (g.Columns.Contains("Artikal") && g.Columns.Contains("Naziv"))
                {
                    DataGridViewColumn naziv = g.Columns["Naziv"];
                    naziv.HeaderText = "Artikal";
                    naziv.DisplayIndex = g.Columns["Artikal"].DisplayIndex;
                    naziv.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
                    naziv.Width = Theme.Dp(240);
                    g.Columns["Artikal"].Visible = false;
                }
                else if (g.Columns.Contains("Naziv")) g.Columns["Naziv"].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
                if (g.Columns.Contains("Razlog")) g.Columns["Razlog"].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
                if (izmenljiva && g.Columns.Contains("PDV") && porezi != null && !g.Columns.Contains(KolonaPdvIzbor))
                {
                    var izvor = porezi.Copy();
                    DataRow prazan = izvor.NewRow();
                    prazan["ID"] = DBNull.Value;
                    prazan["Naziv"] = "(izaberite)";
                    izvor.Rows.InsertAt(prazan, 0);
                    var k = new DataGridViewComboBoxColumn
                    {
                        Name = KolonaPdvIzbor, HeaderText = "PDV", DataPropertyName = "PDV", DataSource = izvor, ValueMember = "ID", DisplayMember = "Naziv",
                        DisplayStyle = DataGridViewComboBoxDisplayStyle.ComboBox, FlatStyle = FlatStyle.Flat, Width = Theme.Dp(220)
                    };
                    k.DefaultCellStyle.BackColor = Color.LightYellow;
                    g.Columns.Insert(g.Columns["PDV"].Index, k);
                }
                if (g.Columns.Contains("PDV") && g.Columns.Contains(KolonaPdvIzbor)) g.Columns["PDV"].Visible = false;
            };
            g.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (g.IsCurrentCellDirty && (g.CurrentCell is DataGridViewCheckBoxCell || g.CurrentCell is DataGridViewComboBoxCell)) g.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            g.CellValueChanged += (s, e) => { if (!vezivanje && e.RowIndex >= 0) IzborPromenjen(); };
            g.DataError += (s, e) =>
            {
                e.ThrowException = false;
                EkranOP.Poruka(this, "Količina i cena moraju biti brojevi.");
            };
            // Fakturisano preko naručenog: tamnonarandžasto slovo (porudžbenica je okvirna, upis je dozvoljen).
            g.CellFormatting += (s, e) =>
            {
                var v = e.RowIndex >= 0 && e.RowIndex < g.Rows.Count ? g.Rows[e.RowIndex].DataBoundItem as DataRowView : null;
                if (v == null || !v.Row.Table.Columns.Contains("Naručeno")) return;
                if (Broj(v.Row, "Naručeno") > 0 && Broj(v.Row, "Fakturisano") >= Broj(v.Row, "Naručeno")) e.CellStyle.ForeColor = Color.DarkOrange;
            };
        }
    }
}
