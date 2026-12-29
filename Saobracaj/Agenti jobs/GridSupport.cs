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
        private string osnovnaKolona, osnovniUslov;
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
            Primeni(table);
            Headers();
        }

        private string Uslov(DataTable data, bool saOsnovnim)
        {
            var parts = new List<string>();
            if (saOsnovnim && osnovniUslov != null && data.Columns.Contains(osnovnaKolona)) parts.Add(osnovniUslov);
            foreach (var pair in filters)
            {
                var col = "__filter_" + pair.Key;
                if (!data.Columns.Contains(col))
                    continue;
                var text = StationNames.Normalize(pair.Value).Replace("'", "''");
                parts.Add("[" + col.Replace("]", "\\]") + "] LIKE '%" + text + "%'");
            }
            return string.Join(" AND ", parts);
        }

        // Podaci dobijaju važeći filter i pre vezivanja, pa se tabela ne prikazuje prvo bez njega.
        internal void Primeni(DataTable data)
        {
            string uslov = Uslov(data, true);
            if (data.DefaultView.RowFilter != uslov) data.DefaultView.RowFilter = uslov;
        }

        // Stalni uslov forme: spaja se sa filterima korisnika i ostaje posle „Vrati sve“. null = bez uslova.
        internal void Osnovni(string kolona, string uslov)
        {
            osnovnaKolona = kolona;
            osnovniUslov = uslov;
            Apply();
        }

        // Filteri koje je uneo korisnik, bez stalnog uslova.
        internal string UslovKorisnika { get { return table == null ? "" : Uslov(table, false); } }

        internal bool Otvoren { get { return popup.Visible; } }

        // Vezivanje vraća obične naslove kolona, pa se oznaka „Filter: …“ postavlja ponovo.
        internal void Naslovi() { Headers(); }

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

            if (table != null && table.DefaultView.RowFilter == "")
                Primeni(table);
        }

        public void Clear()
        {
            filters.Clear();
            if (table != null)
                Primeni(table);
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
            { "IsIZS", "IŽS" },
            { "NajavaBroj", "Broj najave" },
            { "NajavaPlatilac", "Platilac najave" },
            { "Uneto", "Uneto" },
            { "PoslednjaIzmena", "Poslednja izmena" }
        };
        // Pomoćne kolone: korisnik ih ne vidi. Broj i platilac najave prikazuju se kroz NajavaBroj i NajavaPlatilac.
        private static readonly HashSet<string> Skrivene = new HashSet<string>
        {
            "AnnouncementNumber", "AnnouncementPayer", "AnnouncementFullId2", "AnnouncementNumber2", "AnnouncementPayer2", "AnnouncementWagons2",
            "DissolvedMailUtc", RaspusteniVozovi.Kolona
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
                if (Skrivene.Contains(key) || key == "RootTrainID" || key == "ParentTrainID" || key == "SegmentNo" || key == "CenovnikDokumentID" || key == "CenovnikVaziOd" || key == "CenovnikVaziDo" || key == "CenovnikGodina" || key == "SifarnikTrasaID" || key == "PokretanjeID" || key == "StartedAtUtc" || key == "CompletionRecorded" || key == "CompletedRecordedAtLocal" || key == "AnnouncementWagons" || key == "ID" || key == "DocumentID" || key == "RouteID" || key == "OriginalTrain" || key == "FullId" || key == "AnnouncementFullId" || key == "VerzijaReda" || key == "CreatedUtc" || key == "CreatedBy" || key == "IzmenjenoUtc" || key.StartsWith("__filter_"))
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
        private bool saving, loaded, configuringColumns, odbijeno;
        private Font podebljan;
        // Posle svakog vezivanja podataka (učitavanje, čuvanje, osvežavanje).
        internal Action Vezano;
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
            if (name == "OperativniPlanVozovi")
            {
                grid.CellFormatting += VozoviCellFormatting;
                // Posle promene filtera redovi su novi, pa izgled podreda mora ponovo da se postavi.
                grid.DataBindingComplete += (s, e) => StilPodreda();
            }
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
                Pitanje.Greska(grid.FindForm(), ex, "Čuvanje tabele");
            }
        }

        public void Schedule()
        {
            if (!loaded || saving)
                return;
            saveTimer.Stop();
            saveTimer.Start();
        }

        // izaberi: ID reda koji treba označiti; inače ostaje isti red.
        public void Reload(object izaberi = null)
        {
            if (HasPending)
                throw new InvalidOperationException("Prvo sačuvajte ili odbacite lokalne izmene tabele.");
            Bind(LoadPrepared(name), izaberi);
        }

        public static DataTable LoadPrepared(string table, bool synchronizeStarts = true)
        {
            var data = OperationsRepository.LoadGrid(table, synchronizeStarts);
            GridColumnFilters.Prepare(data);
            return data;
        }

        public void Bind(DataTable data, object izaberi = null)
        {
            if (HasPending)
                throw new InvalidOperationException("Tabela ima nesačuvane izmene.");
            Vezi(data, izaberi);
        }

        // Red, kolona, pomeraj, širine i filteri ostaju kakvi su bili.
        private void Vezi(DataTable data, object izaberi)
        {
            var pogled = new TabelaPogled(grid);
            loaded = false;
            try
            {
                grid.SuspendLayout();
                try
                {
                    Data = data;
                    GridColumnFilters.Prepare(Data);
                    var filter = GridColumnFilters.Za(grid);
                    if (filter != null) filter.Primeni(Data);
                    grid.DataSource = Data;
                    GridTitles.Apply(grid);
                    ConfigureTrainColumns();
                    ConfigureWidths();
                    if (filter != null) filter.Naslovi();
                }
                finally { grid.ResumeLayout(); }
                pogled.Vrati(grid, izaberi);
            }
            finally { loaded = true; }
            if (Vezano != null) Vezano();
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
                    StilPodreda();
                }
                PostaviPosle("NajavaBroj", "AnnouncementNumber");
                PostaviPosle("NajavaPlatilac", "AnnouncementPayer");
                PostaviPosle("IsIZS", "IsAdHoc");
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

        private void PostaviPosle(string kolona, string posle)
        {
            if (!grid.Columns.Contains(kolona) || !grid.Columns.Contains(posle)) return;
            int cilj = grid.Columns[posle].DisplayIndex, sada = grid.Columns[kolona].DisplayIndex;
            grid.Columns[kolona].DisplayIndex = sada < cilj ? cilj : cilj + 1;
        }

        private void StilPodreda()
        {
            if (!grid.Columns.Contains("Completed") || !grid.Columns.Contains("ParentTrainID")) return;
            if (podebljan == null) podebljan = new Font(grid.Font, FontStyle.Bold);
            foreach (DataGridViewRow row in grid.Rows)
            {
                var data = row.DataBoundItem as DataRowView;
                if (data == null || !RaspustanjeVoza.Podred(data.Row)) continue;
                row.Cells["Completed"].ReadOnly = true;
                row.Cells["CompletedAtLocal"].ReadOnly = true;
                row.DefaultCellStyle.BackColor = Color.FromArgb(240, 247, 255);
                row.Cells["From"].Style.Font = podebljan;
                row.Cells["To"].Style.Font = podebljan;
            }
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
                bool sacuvano;
                try { sacuvano = OperationsRepository.SaveGrid(name, Data); }
                catch (DBConcurrencyException ex)
                {
                    odbijeno = true;
                    throw new SukobIzmenaException(ex.Message, DiscardAndReload, ex);
                }
                catch { odbijeno = true; throw; }
                odbijeno = false;
                if (sacuvano) Vezi(LoadPrepared(name, false), null);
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
            if (Data != null && grid.DataSource != null)
            {
                grid.CancelEdit();
                grid.BindingContext[grid.DataSource].CancelCurrentEdit();
                Data.RejectChanges();
            }
            odbijeno = false;
            Reload();
        }

        // Pri zatvaranju: svaka tabela se čuva posebno, pa greška u jednoj ne odbacuje ostale. Vraća poruke o greškama.
        internal static string SacuvajSve(params DatabaseGrid[] tabele)
        {
            var greske = new List<string>();
            foreach (DatabaseGrid t in tabele)
                try { t.Save(); }
                catch (Exception ex)
                {
                    OperationalDiagnostics.Write("Čuvanje pri zatvaranju, " + t.name + ": " + ex);
                    greske.Add(ex.Message);
                }
            return string.Join("\n", greske.Distinct());
        }

        // Izmene koje čekaju čuvanje. Posle odbijenog čuvanja se ne pokušava ponovo na svaki prelazak u drugi red.
        public bool CekaCuvanje { get { return !odbijeno && HasPending; } }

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
            if (podebljan != null) podebljan.Dispose();
        }
    }

}
