using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Saobracaj.Planiranje.Podaci;

namespace Saobracaj.Planiranje.Forme
{
    // Pravilo 8.19: pre planiranja (JOBS, „Test: izbor najava“) aktivne lokomotive u planiranju čija se GPS pozicija ne može pročitati.
    // Korisnik unosi ili menja stanicu gde je lokomotiva sada (OP_Lokomotive.TrenutnaStanicaID) i potvrđuje sa OK;
    // Ponuda lokomotiva je koristi posle GPS-a, a pre matične stanice. Odustani prekida planiranje.
    internal sealed class DijalogTrenutnaStanica : Form
    {
        private const string Kolona = "TrenutnaStanicaID";
        private readonly DataGridView tabela = new DataGridView
        {
            Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.CellSelect, AutoGenerateColumns = false, BackgroundColor = Color.White,
            EditMode = DataGridViewEditMode.EditOnEnter
        };
        private readonly DataTable podaci;
        private readonly Dictionary<int, int?> pocetne = new Dictionary<int, int?>();

        internal DijalogTrenutnaStanica(DataTable lokomotive, DataTable stanice, string napomena, bool imaKolonu)
        {
            podaci = lokomotive;
            foreach (DataRow r in podaci.Rows)
                pocetne[Convert.ToInt32(r["ID"])] = r[Kolona] == DBNull.Value ? (int?)null : Convert.ToInt32(r[Kolona]);

            Text = "Lokomotive bez GPS pozicije – trenutna stanica";
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            Width = 1100;
            Height = 620;

            var gore = new Label
            {
                Dock = DockStyle.Top, AutoSize = false, Height = 64, Padding = new Padding(8, 8, 8, 0),
                Text = "Za ove aktivne lokomotive u planiranju GPS pozicija se ne može pročitati (" + podaci.Rows.Count + "). "
                    + "Unesite ili proverite stanicu gde se lokomotiva sada nalazi i potvrdite sa OK. Planiranje koristi ovu stanicu dok lokomotiva nema GPS "
                    + "(kraj prethodnog taska, ručna lokacija „u putu / rasformirana“ i GPS imaju prednost; bez stanice se uzima matična)."
                    + (napomena != null ? "\n" + napomena : "")
                    + (imaKolonu ? "" : "\nNa bazi nije puštena skripta OP_062_LokomotivaTrenutnaStanica.sql – stanica se ne može sačuvati; OK nastavlja planiranje bez nje.")
            };
            if (napomena != null || !imaKolonu) gore.ForeColor = Color.Firebrick;

            // Stanica sa praznim izborom (bez trenutne stanice).
            DataTable izbor = new DataTable();
            izbor.Columns.Add("ID", typeof(int));
            izbor.Columns.Add("Naziv", typeof(string));
            izbor.Rows.Add(DBNull.Value, "(nije uneta)");
            foreach (DataRow s in stanice.Rows) izbor.Rows.Add(s["ID"], Convert.ToString(s["Naziv"]));

            tabela.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "Broj", HeaderText = "Lokomotiva", ReadOnly = true, Width = 110 });
            tabela.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "Serija", HeaderText = "Serija", ReadOnly = true, Width = 80 });
            tabela.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "Vuca", HeaderText = "Vuča", ReadOnly = true, Width = 50 });
            tabela.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "MaticnaStanica", HeaderText = "Matična stanica", ReadOnly = true, Width = 170 });
            tabela.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "RucnaLokacija", HeaderText = "Ručna lokacija (status)", ReadOnly = true, Width = 170 });
            tabela.Columns.Add(new DataGridViewComboBoxColumn
            {
                Name = Kolona, DataPropertyName = Kolona, HeaderText = "Trenutna stanica", Width = 260, ReadOnly = !imaKolonu,
                DataSource = izbor, ValueMember = "ID", DisplayMember = "Naziv", FlatStyle = FlatStyle.Flat,
                DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton
            });
            tabela.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "TrenutnaVreme", HeaderText = "Uneto", ReadOnly = true, Width = 110, DefaultCellStyle = { Format = "dd.MM. HH:mm" } });
            tabela.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "TrenutnaIzmenio", HeaderText = "Uneo", ReadOnly = true, AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
            // Kucanje u listi stanica traži stanicu po početku naziva.
            tabela.EditingControlShowing += (s, e) =>
            {
                var cb = e.Control as ComboBox;
                if (cb == null) return;
                cb.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
                cb.AutoCompleteSource = AutoCompleteSource.ListItems;
            };
            tabela.CurrentCellDirtyStateChanged += (s, e) => { if (tabela.IsCurrentCellDirty) tabela.CommitEdit(DataGridViewDataErrorContexts.Commit); };
            tabela.DataError += (s, e) => { e.ThrowException = false; };
            // Lokomotiva bez ijedne stanice (ni trenutne ni matične) je istaknuta.
            tabela.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0) return;
                var v = tabela.Rows[e.RowIndex].DataBoundItem as DataRowView;
                if (v != null && v[Kolona] == DBNull.Value && v["MaticnaStanica"] == DBNull.Value && v["RucnaLokacija"] == DBNull.Value)
                    e.CellStyle.BackColor = Color.FromArgb(255, 240, 240);
            };
            tabela.DataSource = podaci;

            var dole = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 46, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(6) };
            var btnOdustani = new Button { Text = "Odustani", AutoSize = true, DialogResult = DialogResult.Cancel };
            var btnOk = new Button { Text = "OK – nastavi planiranje", AutoSize = true };
            btnOk.Click += (s, e) => { tabela.EndEdit(); DialogResult = DialogResult.OK; };
            dole.Controls.Add(btnOdustani);
            dole.Controls.Add(btnOk);
            AcceptButton = btnOk;
            CancelButton = btnOdustani;

            Controls.Add(tabela);
            Controls.Add(dole);
            Controls.Add(gore);
        }

        // Lokomotive kojima je stanica promenjena (ID → nova stanica ili null).
        internal List<KeyValuePair<int, int?>> Izmene()
        {
            var lista = new List<KeyValuePair<int, int?>>();
            foreach (DataRow r in podaci.Rows)
            {
                int id = Convert.ToInt32(r["ID"]);
                int? nova = r[Kolona] == DBNull.Value ? (int?)null : Convert.ToInt32(r[Kolona]);
                if (nova != pocetne[id]) lista.Add(new KeyValuePair<int, int?>(id, nova));
            }
            return lista;
        }
    }
}
