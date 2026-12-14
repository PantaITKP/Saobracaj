using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Saobracaj.Planiranje.Podaci;
using Saobracaj.Planiranje.Pravila;
using MessageBox = Saobracaj.Lokalizacija.Poruka;

namespace Saobracaj.Planiranje.Forme
{
    // Test okruženje: aktuelne najave koje nisu u JOBS-u (uneta ili predviđena u periodu); korisnik čekira koje hoće, bez ograničenja broja.
    // Najava kojoj nešto nedostaje (stanica, predviđeno primanje, bruto, kola, NHM, platilac) se vidi, ali ne može da se izabere.
    // Najave se samo čitaju (dbo.Najava se ne menja); izabrane se prenose u JOBS i za njih se prave taskovi (TestOkruzenje.NapraviZa).
    internal sealed class DijalogTestNajave : Form
    {
        private const string KolonaIzbor = "Izabrana";
        // Kada je najava već puštena u JOBS (do brisanja JOBS-a i taskova, TestOkruzenje.PusteneNajave); prazno = nije.
        private const string KolonaPustena = "Pustena";
        private readonly CheckBox chkPustene = new CheckBox { Text = "Prikaži već puštene", AutoSize = true, Margin = new Padding(12, 6, 0, 0) };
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

            var gore = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(6) };
            var btnPrikazi = new Button { Text = "Prikaži", AutoSize = true };
            var btnSve = new Button { Text = "Označi sve popunjene", AutoSize = true };
            var btnNista = new Button { Text = "Poništi izbor", AutoSize = true };
            var btnZaboravi = new Button { Text = "Zaboravi puštene", AutoSize = true };
            btnZaboravi.Click += (s, e) =>
            {
                if (MessageBox.Show(this, "Zaboraviti sve najave puštene u JOBS? Ponovo će se videti kao nove.", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                TestOkruzenje.ZaboraviPustene();
                Ucitaj();
            };
            chkPustene.CheckedChanged += (s, e) => Filtriraj();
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
            gore.Controls.Add(chkPustene);
            gore.Controls.Add(btnZaboravi);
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
                else if (e.RowIndex >= 0 && Pustena(e.RowIndex)) e.CellStyle.ForeColor = Color.DarkGoldenrod;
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
                if (tabela.Columns.Contains(KolonaPustena)) { tabela.Columns[KolonaPustena].HeaderText = "Već puštena"; tabela.Columns[KolonaPustena].DefaultCellStyle.Format = "dd.MM.yyyy HH:mm"; }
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

        private bool Pustena(int red)
        {
            var v = red >= 0 && red < tabela.Rows.Count ? tabela.Rows[red].DataBoundItem as DataRowView : null;
            return v != null && v[KolonaPustena] != DBNull.Value;
        }

        // Već puštene su sakrivene dok se ne čekira „Prikaži već puštene“; sakrivena ne ostaje izabrana.
        private void Filtriraj()
        {
            if (podaci == null) return;
            tabela.EndEdit();
            if (!chkPustene.Checked)
                foreach (DataRow r in podaci.Rows)
                    if (r[KolonaPustena] != DBNull.Value) r[KolonaIzbor] = false;
            podaci.DefaultView.RowFilter = chkPustene.Checked ? "" : KolonaPustena + " IS NULL";
            PrikaziStanje();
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
                var pustena = new DataColumn(KolonaPustena, typeof(DateTime));
                t.Columns.Add(pustena);
                pustena.SetOrdinal(1);
                Dictionary<int, DateTime> pustene = TestOkruzenje.PusteneNajave();
                foreach (DataRow r in t.Rows)
                {
                    r[KolonaIzbor] = false;
                    DateTime kada;
                    if (pustene.TryGetValue(Convert.ToInt32(r["ID"]), out kada)) r[KolonaPustena] = kada;
                }
                podaci = t;
                tabela.DataSource = t.DefaultView;
                Filtriraj();
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            finally { Cursor = Cursors.Default; }
        }

        private void Oznaci(bool da)
        {
            if (podaci == null) return;
            tabela.EndEdit();
            foreach (DataRow r in podaci.Rows)
                // Već puštena se ne označava sama, ni kad se vidi; može samo ručno.
                r[KolonaIzbor] = da && string.IsNullOrEmpty(Convert.ToString(r["Nedostaje"])) && r[KolonaPustena] == DBNull.Value;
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
            int pusteno = podaci.Rows.Cast<DataRow>().Count(r => r[KolonaPustena] != DBNull.Value);
            lblStanje.Text = "Najava: " + ukupno + " · popunjenih: " + popunjenih + " · već puštenih: " + pusteno + (chkPustene.Checked || pusteno == 0 ? "" : " (sakrivene)") + " · izabrano: " + izabrano;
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
