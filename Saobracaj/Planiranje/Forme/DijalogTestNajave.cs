using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;

namespace Saobracaj.Planiranje.Forme
{
    // Test okruženje: aktuelne najave koje nisu u JOBS-u (uneta ili predviđena u periodu); korisnik čekira koje hoće, bez ograničenja broja.
    // Najava kojoj nešto nedostaje (stanica, predviđeno primanje, bruto, kola, NHM, platilac) se vidi, ali ne može da se izabere.
    // Najave se samo čitaju (dbo.Najava se ne menja); izabrane se prenose u JOBS i za njih se prave taskovi (TestOkruzenje.NapraviZa).
    internal sealed class DijalogTestNajave : Form
    {
        private const string KolonaIzbor = "Izabrana";
        private readonly DateTimePicker dtOd = new DateTimePicker { Format = DateTimePickerFormat.Short, Width = 110 };
        private readonly DateTimePicker dtDo = new DateTimePicker { Format = DateTimePickerFormat.Short, Width = 110 };
        private readonly DataGridView tabela = new DataGridView
        {
            Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells,
            BackgroundColor = Color.White
        };
        private readonly Label lblStanje = new Label { AutoSize = true, Margin = new Padding(12, 8, 0, 0) };
        private readonly Button btnNapravi = new Button { Text = "Napravi taskove za izabrane", AutoSize = true };
        private DataTable podaci;

        internal List<int> Izabrane { get; private set; }

        internal DijalogTestNajave()
        {
            Text = "Test okruženje – izbor najava";
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            Width = 1250;
            Height = 720;
            dtOd.Value = DateTime.Today.AddDays(-30);
            dtDo.Value = DateTime.Today.AddDays(30);

            var gore = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(6) };
            var btnPrikazi = new Button { Text = "Prikaži", AutoSize = true };
            var btnSve = new Button { Text = "Označi sve popunjene", AutoSize = true };
            var btnNista = new Button { Text = "Poništi izbor", AutoSize = true };
            btnPrikazi.Click += (s, e) => Ucitaj();
            btnSve.Click += (s, e) => Oznaci(true);
            btnNista.Click += (s, e) => Oznaci(false);
            gore.Controls.Add(new Label { Text = "Najave unete ili predviđene od", AutoSize = true, Margin = new Padding(0, 8, 4, 0) });
            gore.Controls.Add(dtOd);
            gore.Controls.Add(new Label { Text = "do", AutoSize = true, Margin = new Padding(6, 8, 4, 0) });
            gore.Controls.Add(dtDo);
            gore.Controls.Add(btnPrikazi);
            gore.Controls.Add(btnSve);
            gore.Controls.Add(btnNista);
            gore.Controls.Add(lblStanje);

            var dole = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 46, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(6) };
            var btnOdustani = new Button { Text = "Odustani", AutoSize = true, DialogResult = DialogResult.Cancel };
            btnNapravi.Click += (s, e) => Potvrdi();
            dole.Controls.Add(btnOdustani);
            dole.Controls.Add(btnNapravi);
            dole.Controls.Add(new Label
            {
                AutoSize = true, Margin = new Padding(0, 8, 12, 0), ForeColor = Color.DimGray,
                Text = "ETD: danas od " + TestOkruzenje.PrviEtd(DateTime.Now).ToString("HH:mm") + ", svaki sledeći posao 1 h kasnije (preko 12 poslova 30 min). Najave se ne menjaju."
            });
            CancelButton = btnOdustani;

            tabela.CellBeginEdit += (s, e) => { if (!MozeIzbor(e.RowIndex)) e.Cancel = true; };
            tabela.CurrentCellDirtyStateChanged += (s, e) => { if (tabela.IsCurrentCellDirty) tabela.CommitEdit(DataGridViewDataErrorContexts.Commit); };
            tabela.CellValueChanged += (s, e) => PrikaziStanje();
            tabela.CellFormatting += (s, e) =>
            {
                if (e.RowIndex >= 0 && !MozeIzbor(e.RowIndex)) e.CellStyle.ForeColor = Color.Gray;
            };
            tabela.DataBindingComplete += (s, e) =>
            {
                foreach (DataGridViewColumn c in tabela.Columns) c.ReadOnly = c.Name != KolonaIzbor;
                if (tabela.Columns.Contains("Nedostaje")) tabela.Columns["Nedostaje"].DefaultCellStyle.ForeColor = Color.Firebrick;
                if (tabela.Columns.Contains("Predvidjeno")) { tabela.Columns["Predvidjeno"].HeaderText = "Predviđeno primanje"; tabela.Columns["Predvidjeno"].DefaultCellStyle.Format = "dd.MM.yyyy HH:mm"; }
                if (tabela.Columns.Contains("Bruto")) tabela.Columns["Bruto"].DefaultCellStyle.Format = "#,##0.#";
                if (tabela.Columns.Contains("BrojNajave")) tabela.Columns["BrojNajave"].HeaderText = "Broj najave";
                if (tabela.Columns.Contains("BrojKola")) tabela.Columns["BrojKola"].HeaderText = "Kola";
                if (tabela.Columns.Contains(KolonaIzbor)) tabela.Columns[KolonaIzbor].HeaderText = "✓";
            };

            Controls.Add(tabela);
            Controls.Add(dole);
            Controls.Add(gore);
            Shown += (s, e) => Ucitaj();
        }

        private bool MozeIzbor(int red)
        {
            if (red < 0 || red >= tabela.Rows.Count) return false;
            var v = tabela.Rows[red].DataBoundItem as DataRowView;
            return v != null && string.IsNullOrEmpty(Convert.ToString(v["Nedostaje"]));
        }

        private void Ucitaj()
        {
            if (dtDo.Value.Date < dtOd.Value.Date) { MessageBox.Show(this, "Datum do mora biti posle datuma od.", Text); return; }
            Cursor = Cursors.WaitCursor;
            try
            {
                DataTable t = JobsRepo.AktuelneNajave(dtOd.Value, dtDo.Value);
                var izbor = new DataColumn(KolonaIzbor, typeof(bool)) { DefaultValue = false };
                t.Columns.Add(izbor);
                izbor.SetOrdinal(0);
                foreach (DataRow r in t.Rows) r[KolonaIzbor] = false;
                podaci = t;
                tabela.DataSource = t;
                PrikaziStanje();
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            finally { Cursor = Cursors.Default; }
        }

        private void Oznaci(bool da)
        {
            if (podaci == null) return;
            tabela.EndEdit();
            foreach (DataRow r in podaci.Rows)
                r[KolonaIzbor] = da && string.IsNullOrEmpty(Convert.ToString(r["Nedostaje"]));
            PrikaziStanje();
        }

        private List<int> Cekirane()
        {
            if (podaci == null) return new List<int>();
            return podaci.Rows.Cast<DataRow>()
                .Where(r => r[KolonaIzbor] is bool && (bool)r[KolonaIzbor] && string.IsNullOrEmpty(Convert.ToString(r["Nedostaje"])))
                .Select(r => Convert.ToInt32(r["ID"])).ToList();
        }

        private void PrikaziStanje()
        {
            if (podaci == null) return;
            int ukupno = podaci.Rows.Count, popunjenih = podaci.Rows.Cast<DataRow>().Count(r => string.IsNullOrEmpty(Convert.ToString(r["Nedostaje"])));
            int izabrano = Cekirane().Count;
            lblStanje.Text = "Najava: " + ukupno + " · popunjenih: " + popunjenih + " · izabrano: " + izabrano;
            btnNapravi.Text = "Napravi taskove za izabrane (" + izabrano + ")";
            btnNapravi.Enabled = izabrano > 0;
        }

        private void Potvrdi()
        {
            tabela.EndEdit();
            List<int> lista = Cekirane();
            if (lista.Count == 0) { MessageBox.Show(this, "Čekirajte bar jednu popunjenu najavu.", Text); return; }
            if (MessageBox.Show(this, "Izabrano najava: " + lista.Count + ".\n\nPrenose se u JOBS sa današnjim ETD-om, pa se za svaki posao automatski biraju ruta, split, lokomotive, "
                    + "radna mesta i radnici (zadatak PREDLOŽEN, mail se ne šalje). Najave se ne menjaju.\n\nNastaviti?", Text,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            Izabrane = lista;
            DialogResult = DialogResult.OK;
        }
    }
}
