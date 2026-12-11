using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace Saobracaj.Agenti_jobs
{
    public sealed class GridColumnFilters : IDisposable
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DataGridView, GridColumnFilters> Instances = new System.Runtime.CompilerServices.ConditionalWeakTable<DataGridView, GridColumnFilters>();
        public static void Reset(DataGridView grid)
        {
            GridColumnFilters filter;
            if (Instances.TryGetValue(grid, out filter))
                filter.Clear();
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DataTable, object> Prepared =
            new System.Runtime.CompilerServices.ConditionalWeakTable<DataTable, object>();

        public static void Prepare(DataTable data)
        {
            Prepare(data, null);
        }

        // prikaz: vrednost kako je korisnik vidi (npr. naziv stanice za ID u combo koloni), po imenu kolone podataka.
        public static void Prepare(DataTable data, Func<string, object, object> prikaz)
        {
            object marker;
            if (data == null || Prepared.TryGetValue(data, out marker)) return;
            data.BeginLoadData();
            try
            {
                var columns = data.Columns.Cast<DataColumn>()
                    .Where(c => !c.ColumnName.StartsWith("__filter_") && c.DataType != typeof(byte[])).ToArray();
                foreach (var column in columns)
                {
                    string key = "__filter_" + column.ColumnName;
                    if (!data.Columns.Contains(key)) data.Columns.Add(key, typeof(string));
                }
                foreach (DataRow row in data.Rows)
                    foreach (var column in columns)
                        row["__filter_" + column.ColumnName] = Normalize(prikaz == null ? row[column] : prikaz(column.ColumnName, row[column]));
                data.AcceptChanges();
                Prepared.Add(data, new object());
            }
            finally { data.EndLoadData(); }
        }

        private readonly DataGridView grid;
        private readonly Dictionary<string, string> filters = new Dictionary<string, string>();
        private readonly ToolStripDropDown popup = new ToolStripDropDown();
        private readonly ToolStripTextBox input = new ToolStripTextBox
        {
            AutoSize = false,
            Width = 260
        };
        private DataTable table;
        private bool filling;
        private string active = "";
        private readonly Dictionary<string, string> captions = new Dictionary<string, string>();
        private readonly Dictionary<string, string> postavljeni = new Dictionary<string, string>();   // poslednji naslov koji je postavio filter
        // Sortiranje iz istog menija (iznad filtera) – samo za tabele koje postave MozeSortiranje i Sortiraj; ostale tabele ga nemaju.
        private readonly ToolStripMenuItem sortRastuce = new ToolStripMenuItem("Sortiraj rastuće");
        private readonly ToolStripMenuItem sortOpadajuce = new ToolStripMenuItem("Sortiraj opadajuće");
        private readonly ToolStripSeparator sortCrta = new ToolStripSeparator();
        private DataGridViewColumn sortKolona;
        public Func<DataGridViewColumn, bool> MozeSortiranje;
        public Action<DataGridViewColumn, bool> Sortiraj;   // true = rastuće
        // Filter combo kolona po prikazanom nazivu: forma vraća prikaz za (kolona podataka, vrednost); postavlja se pre vezivanja podataka.
        public Func<string, object, object> Prikaz;

        public static GridColumnFilters Za(DataGridView grid)
        {
            GridColumnFilters filter;
            return Instances.TryGetValue(grid, out filter) ? filter : null;
        }

        public GridColumnFilters(DataGridView target)
        {
            grid = target;
            Instances.Remove(grid);
            Instances.Add(grid, this);
            popup.Items.Add(sortRastuce);
            popup.Items.Add(sortOpadajuce);
            popup.Items.Add(sortCrta);
            sortRastuce.Click += (s, e) => SortirajKolonu(true);
            sortOpadajuce.Click += (s, e) => SortirajKolonu(false);
            popup.Items.Add(input);
            popup.Items.Add("Obriši filter", null, clearFilter_Click);
            popup.Items.Add("Vrati sve", null, resetFilters_Click);
            input.TextChanged += input_TextChanged;
        }

        private void SortirajKolonu(bool rastuce)
        {
            DataGridViewColumn kolona = sortKolona;
            popup.Close();
            if (kolona != null && Sortiraj != null) Sortiraj(kolona, rastuce);
        }

        private void clearFilter_Click(object sender, EventArgs e)
        {
            input.Text = "";
        }

        private void resetFilters_Click(object sender, EventArgs e)
        {
            Clear();
        }

        private void input_TextChanged(object sender, EventArgs e)
        {
            if (filling || active == "")
                return;
            if (input.Text.Trim() == "")
                filters.Remove(active);
            else
                filters[active] = input.Text.Trim();
            Apply();
        }

        public void Bound(object sender, DataGridViewBindingCompleteEventArgs e)
        {
            if (filling) return;
            var view = grid.DataSource as DataView;
            var data = grid.DataSource as DataTable;
            data = data ?? (view == null ? null : view.Table);
            if (data != null && table != data)
            {
                if (table != null)
                    table.ColumnChanged -= Changed;
                table = data;
                Setup();
                table.ColumnChanged += Changed;
            }

            Headers();
        }

        private void Setup()
        {
            filling = true;
            try { Prepare(table, Prikaz); }
            finally { filling = false; }
        }

        private void Changed(object sender, DataColumnChangeEventArgs e)
        {
            if (filling || e.Column.ColumnName.StartsWith("__filter_"))
                return;
            var key = "__filter_" + e.Column.ColumnName;
            if (!table.Columns.Contains(key))
                return;
            filling = true;
            try
            {
                e.Row[key] = Normalize(Prikaz == null ? e.ProposedValue : Prikaz(e.Column.ColumnName, e.ProposedValue));
            }
            finally
            {
                filling = false;
            }
        }

        private static string Normalize(object value)
        {
            return StationNames.Normalize(value == DBNull.Value ? "" : Convert.ToString(value, CultureInfo.CurrentCulture));
        }

        public void Header(object sender, DataGridViewCellMouseEventArgs e)
        {
            // Isti handler moze greskom biti vezan i za CellMouseClick u Designer-u.
            // Filter pripada iskljucivo zaglavlju kolone (RowIndex == -1).
            if (e == null || e.RowIndex != -1 || e.ColumnIndex < 0 ||
                e.ColumnIndex >= grid.Columns.Count || table == null)
                return;
            if (!grid.EndEdit())
                return;
            grid.BindingContext[grid.DataSource].EndCurrentEdit();
            var col = grid.Columns[e.ColumnIndex];
            active = col.DataPropertyName;
            if (active == "" || !table.Columns.Contains("__filter_" + active))
                return;
            filling = true;
            input.Text = filters.ContainsKey(active) ? filters[active] : "";
            filling = false;
            bool sort = Sortiraj != null && MozeSortiranje != null && MozeSortiranje(col);
            sortKolona = sort ? col : null;
            sortRastuce.Available = sortOpadajuce.Available = sortCrta.Available = sort;
            var rect = grid.GetCellDisplayRectangle(e.ColumnIndex, -1, true);
            popup.Show(grid, new Point(Math.Max(0, rect.Left), rect.Bottom));
            input.Focus();
            input.SelectAll();
        }

        private void Apply()
        {
            if (table == null)
                return;
            var parts = new List<string>();
            foreach (var pair in filters)
            {
                var col = "__filter_" + pair.Key;
                if (!table.Columns.Contains(col))
                    continue;
                var text = StationNames.Normalize(pair.Value).Replace("'", "''");
                parts.Add("[" + col.Replace("]", "\\]") + "] LIKE '%" + text + "%'");
            }

            table.DefaultView.RowFilter = string.Join(" AND ", parts);
            Headers();
        }

        private void Headers()
        {
            foreach (DataGridViewColumn col in grid.Columns)
            {
                var key = col.DataPropertyName;
                if (key.StartsWith("__filter_") || key == "VerzijaReda" || key == "FullId")
                {
                    col.Visible = false;
                    continue;
                }

                // Naslov se pamti po koloni. Ako ga je forma u međuvremenu promenila (npr. „DeSifra“ → „Šifra“ posle vezivanja),
                // pamti se novi naslov – inače bi filter vratio ime polja iz baze.
                string ime = string.IsNullOrEmpty(col.Name) ? key : col.Name;
                string postavljen;
                if (!captions.ContainsKey(ime) || !postavljeni.TryGetValue(ime, out postavljen) || postavljen != col.HeaderText)
                    captions[ime] = col.HeaderText.Split('\n')[0];
                col.HeaderText = captions[ime] + (filters.ContainsKey(key) ? "\nFilter: " + filters[key] : "");
                postavljeni[ime] = col.HeaderText;
                col.SortMode = DataGridViewColumnSortMode.NotSortable;
                col.ToolTipText = "Klik za pretragu ove kolone. Vrati sve je u meniju desnog klika.";
            }

            if (table != null && table.DefaultView.RowFilter == "" && filters.Count > 0)
                ApplyInitial();
        }

        private void ApplyInitial()
        {
            var valid = filters.Where(f => table.Columns.Contains("__filter_" + f.Key)).ToList();
            if (valid.Count > 0)
                table.DefaultView.RowFilter = string.Join(" AND ", valid.Select(f => "[__filter_" + f.Key + "] LIKE '%" + StationNames.Normalize(f.Value).Replace("'", "''") + "%'"));
        }

        public void Clear()
        {
            filters.Clear();
            if (table != null)
                table.DefaultView.RowFilter = "";
            filling = true;
            input.Text = "";
            filling = false;
            popup.Close();
            Headers();
        }

        public void Dispose()
        {
            if (table != null)
                table.ColumnChanged -= Changed;
            grid.ColumnHeaderMouseClick -= Header;
            grid.DataBindingComplete -= Bound;
            popup.Dispose();
        }
    }

    public static class GridTitles
    {
        private static readonly Dictionary<string, string> Names = new Dictionary<string, string>
        {
            { "StartedAtLocal", "Vreme pokretanja" },
            { "Completed", "Završen" },
            { "CompletedAtLocal", "Vreme završetka" },
            { "Kola", "Broj i serija vagona" },
            {
                "From",
                "Otpravna stanica"
            },
            {
                "To",
                "Uputna stanica"
            },
            {
                "Train",
                "Broj voza"
            },
            {
                "Weight",
                "Težina (t)"
            },
            {
                "MaxWeight",
                "Dozvoljena težina (t)"
            },
            {
                "Price",
                "Cena iz Excela"
            },
            {
                "Departure",
                "Polazak"
            },
            {
                "Arrival",
                "Dolazak"
            },
            {
                "Days",
                "Saobraća dana"
            },
            {
                "Locomotive",
                "Lokomotive"
            },
            {
                "Length",
                "Dužina"
            },
            {
                "Note",
                "Napomena"
            },
            {
                "LocomotiveNumber",
                "Broj lokomotive"
            },
            {
                "AnnouncementNumber",
                "Broj najave"
            },
            {
                "AnnouncementPayer",
                "Platilac najave"
            },
            {
                "IsAdHoc",
                "Ad hoc"
            },
            {
                "Started",
                "Pokrenut"
            },
            {
                "StartedAtUtc",
                "Vreme pokretanja (UTC)"
            },
            {
                "Stopped",
                "Izostaje"
            },
            {
                "StopStation",
                "Stanica zaustavljanja"
            },
            {
                "Stanica",
                "Trenutna stanica"
            },
            {
                "UputnaStanica",
                "Uputna stanica"
            },
            {
                "IDVoza",
                "ID voza"
            },
            {
                "BrojVoza",
                "Broj voza"
            },
            {
                "GranicniPrelaz",
                "Granični prelaz"
            },
            {
                "OcekivanoVreme",
                "Očekivano vreme"
            },
            {
                "StatusNajave",
                "Status najave"
            },
            {
                "IzmenjenoUtc",
                "Izmenjeno (UTC)"
            },
            { "Uneto", "Uneto" },
            { "PoslednjaIzmena", "Poslednja izmena" }
        };
        public static void Configure(DataGridView grid, bool editable)
        {
            grid.AutoGenerateColumns = true;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.MultiSelect = false;
            grid.BackgroundColor = Color.White;
            grid.ReadOnly = !editable;
            grid.AllowUserToAddRows = editable;
            grid.AllowUserToDeleteRows = editable;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
            grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None;
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.EnableResizing;
            grid.ColumnHeadersHeight = 42;
            grid.AllowUserToResizeColumns = true;
        }

        public static void Apply(DataGridView grid)
        {
            foreach (DataGridViewColumn col in grid.Columns)
            {
                var key = col.DataPropertyName;
                if (key == "Dissolved") col.HeaderText = "Raspusten";
                if (key == "DissolveStation") col.HeaderText = "Stanica raspustanja";
                if (key == "DissolvedAtLocal" || key == "DissolvedAtLocation") col.HeaderText = "Vreme raspustanja";
                if (Names.ContainsKey(key))
                    col.HeaderText = Names[key];
                if (key == "RootTrainID" || key == "ParentTrainID" || key == "SegmentNo" || key == "CenovnikDokumentID" || key == "CenovnikVaziOd" || key == "CenovnikVaziDo" || key == "CenovnikGodina" || key == "SifarnikTrasaID" || key == "PokretanjeID" || key == "StartedAtUtc" || key == "CompletionRecorded" || key == "CompletedRecordedAtLocal" || key == "AnnouncementWagons" || key == "ID" || key == "DocumentID" || key == "RouteID" || key == "OriginalTrain" || key == "FullId" || key == "AnnouncementFullId" || key == "VerzijaReda" || key == "CreatedUtc" || key == "CreatedBy" || key == "IzmenjenoUtc" || key.StartsWith("__filter_"))
                    col.Visible = false;
            }
        }
    }

    // Uses existing Designer-created grids; no replacement controls are instantiated here.
    public sealed class DatabaseGrid : IDisposable
    {
        private readonly DataGridView grid;
        private readonly string name;
        private readonly System.Windows.Forms.Timer saveTimer = new System.Windows.Forms.Timer
        {
            Interval = 800
        };
        private bool saving, loaded, configuringColumns;
        public bool IsLoaded { get { return loaded && !saving; } }
        public bool IsEditing
        {
            get
            {
                var view = grid.CurrentRow == null ? null : grid.CurrentRow.DataBoundItem as DataRowView;
                return grid.IsCurrentCellInEditMode || (view != null && view.IsEdit);
            }
        }
        public DataTable Data { get; private set; }

        public DatabaseGrid(DataGridView g, string table)
        {
            grid = g;
            name = table;
            GridTitles.Configure(g, true);
            saveTimer.Tick += saveTimer_Tick;
            if (name == "OperativniPlanVozovi") grid.CellFormatting += VozoviCellFormatting;
        }

        private void VozoviCellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0 || grid.Columns[e.ColumnIndex].DataPropertyName != "Train") return;
            var row = grid.Rows[e.RowIndex].DataBoundItem as DataRowView;
            if (row != null && row.Row.RowState != DataRowState.Deleted && RaspustanjeVoza.Podred(row.Row))
            { e.Value = ""; e.FormattingApplied = true; }
        }

        private void saveTimer_Tick(object sender, EventArgs e)
        {
            saveTimer.Stop();
            if (grid.IsDisposed) return;
            var current = grid.CurrentRow == null ? null : grid.CurrentRow.DataBoundItem as DataRowView;
            if (grid.ContainsFocus && (grid.IsCurrentCellInEditMode ||
                (current != null && (current.IsEdit || current.IsNew))))
            {
                saveTimer.Start();
                return;
            }
            try
            {
                Save();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Čuvanje tabele");
            }
        }

        public void Schedule()
        {
            if (!loaded || saving)
                return;
            saveTimer.Stop();
            saveTimer.Start();
        }

        public void Reload()
        {
            if (HasPending)
                throw new InvalidOperationException("Prvo sačuvajte ili odbacite lokalne izmene tabele.");
            Bind(LoadPrepared(name));
        }

        public static DataTable LoadPrepared(string table, bool synchronizeStarts = true)
        {
            var data = OperationsRepository.LoadGrid(table, synchronizeStarts);
            GridColumnFilters.Prepare(data);
            return data;
        }

        public void Bind(DataTable data)
        {
            if (HasPending)
                throw new InvalidOperationException("Tabela ima nesačuvane izmene.");
            loaded = false;
            grid.SuspendLayout();
            try
            {
                Data = data;
                GridColumnFilters.Prepare(Data);
                grid.DataSource = Data;
                GridTitles.Apply(grid);
                ConfigureTrainColumns();
                ConfigureWidths();
            }
            finally { loaded = true; grid.ResumeLayout(); }
        }

        private void ConfigureWidths()
        {
            foreach (DataGridViewColumn c in grid.Columns)
            {
                if (!c.Visible) continue;
                string key = c.DataPropertyName;
                c.Width = c is DataGridViewCheckBoxColumn ? 82 :
                    (key == "Note" || key == "Napomena") ? 260 :
                    (key == "From" || key == "To" || key.Contains("Stanica")) ? 180 :
                    (key == "StartedAtLocal") ? 180 :
                    (key == "CompletedAtLocal") ? 180 : 125;
                // Mreža i najave: vreme unosa i poslednje izmene se samo prikazuju.
                if (key == "Uneto" || key == "PoslednjaIzmena")
                {
                    c.ReadOnly = true;
                    c.DefaultCellStyle.Format = "dd.MM.yyyy HH:mm";
                    c.Width = 130;
                }
            }
        }

        private void ConfigureTrainColumns()
        {
            if (name != "OperativniPlanVozovi" || configuringColumns)
                return;
            configuringColumns = true;
            try
            {
                grid.AllowUserToAddRows = false;
                foreach (DataGridViewColumn c in grid.Columns)
                {
                    c.ReadOnly = !OperationsRepository.EditableTables[name].Contains(c.DataPropertyName);
                    if (c.DataPropertyName == "StartedAtUtc")
                        c.ReadOnly = true;
                    if (c.DataPropertyName.StartsWith("Cenovnik") || c.DataPropertyName == "SifarnikTrasaID" || c.DataPropertyName == "PokretanjeID" || c.DataPropertyName == "Price" || c.DataPropertyName == "StartedAtUtc" ||
                        c.DataPropertyName == "CompletionRecorded" || c.DataPropertyName == "CompletedRecordedAtLocal" ||
                        c.DataPropertyName == "AnnouncementWagons")
                        c.Visible = false;
                    if (c.DataPropertyName == "StartedAtLocal")
                    {
                        c.HeaderText = "Vreme pokretanja";
                        c.ReadOnly = false;
                        c.DefaultCellStyle.Format = "dd.MM.yyyy HH:mm:ss";
                        c.ToolTipText = "Unesite datum i vreme polaska dd.MM.yyyy HH:mm:ss ili samo vreme. Izmena se cuva i u evidenciji pokretanja.";
                    }
                }
                if (grid.Columns.Contains("Dissolved"))
                {
                    grid.Columns["Dissolved"].HeaderText = "Raspusten";
                    grid.Columns["DissolveStation"].HeaderText = "Stanica raspustanja";
                    grid.Columns["DissolveStation"].Width = 200;
                    grid.Columns["DissolvedAtLocal"].HeaderText = "Vreme raspustanja";
                    grid.Columns["DissolvedAtLocal"].DefaultCellStyle.Format = "dd.MM.yyyy HH:mm:ss";
                    grid.Columns["DissolvedAtLocal"].Width = 180;
                    grid.Columns["Deonica"].HeaderText = "Deonica";
                    grid.Columns["Deonica"].Visible = false;
                    foreach (DataGridViewRow row in grid.Rows)
                    {
                        var data = row.DataBoundItem as DataRowView;
                        if (data == null) continue;
                        bool child = RaspustanjeVoza.Podred(data.Row);
                        row.Cells["Completed"].ReadOnly = child;
                        row.Cells["CompletedAtLocal"].ReadOnly = child;
                        if (child)
                        {
                            row.DefaultCellStyle.BackColor = Color.FromArgb(240, 247, 255);
                            row.Cells["From"].Style.Font = new Font(grid.Font, FontStyle.Bold);
                            row.Cells["To"].Style.Font = new Font(grid.Font, FontStyle.Bold);
                        }
                    }
                }
                grid.Columns["Completed"].HeaderText = "Završen";
                grid.Columns["Completed"].DisplayIndex = grid.Columns["Stopped"].DisplayIndex + 1;
                grid.Columns["CompletedAtLocal"].DisplayIndex = grid.Columns["Completed"].DisplayIndex + 1;
                grid.Columns["CompletedAtLocal"].HeaderText = "Vreme završetka";
                grid.Columns["CompletedAtLocal"].DefaultCellStyle.Format = "dd.MM.yyyy HH:mm:ss";
                grid.Columns["CompletedAtLocal"].DefaultCellStyle.NullValue = "";
                grid.Columns["CompletedAtLocal"].ToolTipText = "Unesite datum i vreme završetka: dd.MM.yyyy HH:mm:ss. Dozvoljen je i unos bez sekundi.";
            }
            finally { configuringColumns = false; }
        }

        public void Save()
        {
            saveTimer.Stop();
            if (!loaded || saving || Data == null)
                return;
            if (!grid.EndEdit())
                throw new InvalidOperationException("Završite unos u tabeli.");
            grid.BindingContext[grid.DataSource].EndCurrentEdit();
            saving = true;
            try
            {
                if (OperationsRepository.SaveGrid(name, Data))
                {
                    var active = grid.CurrentRow == null ? null : grid.CurrentRow.DataBoundItem as DataRowView;
                    object id = active == null || active.Row.RowState == DataRowState.Added ? null : active.Row["ID"];
                    loaded = false;
                    Data = LoadPrepared(name, false);
                    grid.SuspendLayout();
                    try
                    {
                        grid.DataSource = Data;
                        GridTitles.Apply(grid);
                        ConfigureTrainColumns();
                        ConfigureWidths();
                    }
                    finally { grid.ResumeLayout(); }
                    if (id != null)
                        foreach (DataGridViewRow row in grid.Rows)
                        {
                            var rv = row.DataBoundItem as DataRowView;
                            if (rv != null && Equals(rv["ID"], id))
                            {
                                grid.CurrentCell = row.Cells.Cast<DataGridViewCell>().First(c => c.Visible);
                                break;
                            }
                        }
                }
            }
            finally
            {
                loaded = true;
                saving = false;
            }
        }

        public void DiscardAndReload()
        {
            saveTimer.Stop();
            if (Data != null)
                Data.RejectChanges();
            Reload();
        }

        public bool HasPending
        {
            get
            {
                return Data != null && Data.GetChanges() != null;
            }
        }

        public static void ReportDataError(DataGridView target, DataGridViewDataErrorEventArgs e)
        {
            e.ThrowException = false;
            string column = e.ColumnIndex >= 0 && e.ColumnIndex < target.Columns.Count
                ? target.Columns[e.ColumnIndex].HeaderText : "?";
            string message = target.Name + ", red " + (e.RowIndex + 1) + ", kolona " + column +
                ", kontekst " + e.Context;
            var error = e.Exception ?? new InvalidOperationException("Nepoznata greška tabele.");
            OperationalDiagnostics.Write(message + Environment.NewLine + error);
            MessageBox.Show("Greška u tabeli " + target.Name + ", kolona " + column +
                ": " + error.Message, "Podaci u tabeli");
        }

        public void Dispose()
        {
            saveTimer.Stop();
            saveTimer.Dispose();
        }
    }

}
