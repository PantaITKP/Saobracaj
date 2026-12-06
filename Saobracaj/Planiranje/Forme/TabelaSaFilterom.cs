using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Windows.Forms;
using Saobracaj.Tema;
using Syncfusion.Windows.Forms.Grid.Grouping;

namespace Saobracaj.Planiranje.Forme
{
    // Syncfusion tabela sa Excel filterom (uzor: forma TerminalPriv u SaobracajMTA), u bojama KP teme: Excel filter u zaglavlju kolone
    // (datum kao drvo godina > mesec > dan), filter bar, grupisanje prevlačenjem kolone i „Poništi filtere“ na desni klik.
    // Osvežavanje puni istu DataTable, pa filteri, sortiranje i grupisanje ostaju, a izbor se vraća po ključnoj koloni.
    // Samo pregled: ćelije se ne uređuju, osim kolona iz Uredjive (čekiranje uloga na Osoblju). Koristi se na ekranima JOBS, Taskovi, Trase, Evidencija kvarova i Osoblje.
    internal sealed class TabelaSaFilterom
    {
        private static readonly HashSet<string> UvekSkrivene = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "RowVer" };

        private readonly string kljuc;
        private readonly HashSet<string> skrivene;
        private DataTable tabela;
        private Syncfusion.GridHelperClasses.GridExcelFilter excelFilter;
        private Syncfusion.GridHelperClasses.GridDynamicFilter dinamickiFilter;
        private bool punjenje;
        private readonly bool visestruki;

        internal GridGroupingControl Grid { get; } = new GridGroupingControl();
        // Meni na desni klik; ekran dodaje svoje stavke ispred „Poništi filtere“ (DodajUMeni).
        internal ContextMenuStrip Meni { get; } = new ContextMenuStrip { Font = Theme.Tekstualni(9f) };
        // Ključ reda koji je korisnik poslednji izabrao (posle osvežavanja: vraćen izbor).
        internal int? Izabran { get; private set; }
        // Korisnik je izabrao drugi red (klikom, tastaturom ili desnim klikom); ne javlja se pri osvežavanju.
        internal event Action<DataRow> RedIzabran;
        internal DataTable Tabela { get { return tabela; } }
        internal int Prikazano { get { return tabela == null ? 0 : Grid.Table.FilteredRecords.Count; } }
        // Boja pozadine reda (npr. po statusu); null ostavlja belu.
        internal Func<DataRow, Color?> BojaReda { get; set; }
        // Stil jedne ćelije (red, naziv kolone, stil): boja teksta, podebljanje i sl. (npr. status i upozorenje na Taskovima).
        internal Action<DataRow, string, GridTableCellStyleInfo> StilCelije { get; set; }

        // kljuc: kolona sa jedinstvenim celim brojem reda (ID, Sifra); skrivene: kolone koje se ne prikazuju (ostaju u redu).
        internal TabelaSaFilterom(string kljuc, params string[] skrivene) : this(kljuc, false, skrivene) { }

        // visestruki: biranje više redova (Ctrl/Shift + klik) za radnje nad svim izabranim (IzabraniRedovi).
        internal TabelaSaFilterom(string kljuc, bool visestruki, params string[] skrivene)
        {
            this.kljuc = kljuc;
            this.visestruki = visestruki;
            this.skrivene = new HashSet<string>(skrivene, StringComparer.OrdinalIgnoreCase);
            GridGroupingControl g = Grid;
            ThemeApplier.StilGrupneTabele(g);
            // Boje KP teme (kao ostale tabele novog izgleda) umesto Metro stila Syncfusion-a.
            g.GridVisualStyles = Syncfusion.Windows.Forms.GridVisualStyles.Custom;
            g.ApplyVisualStyles = false;
            g.GridLineColor = Theme.Pozadina2;
            g.Font = Theme.Tekstualni(9f);
            g.ShowGroupDropArea = true;
            g.GroupDropPanel.BackColor = Theme.Pozadina;
            g.GridGroupDropArea.BackColor = Theme.Pozadina;
            g.GridGroupDropArea.DragColumnHeaderText = "Prevucite zaglavlje kolone ovde za grupisanje po toj koloni.";
            g.TopLevelGroupOptions.ShowFilterBar = true;
            g.TopLevelGroupOptions.ShowCaption = false;
            PodesiIzbor(g.TableOptions);

            g.SelectedRecordsChanged += (s, e) => IzborPromenjen();
            g.QueryCellStyleInfo += (s, e) =>
            {
                if (BojaReda == null && StilCelije == null) return;
                GridTableCellType tip = e.TableCellIdentity.TableCellType;
                if (tip != GridTableCellType.RecordFieldCell && tip != GridTableCellType.AlternateRecordFieldCell) return;
                Syncfusion.Grouping.Element el = e.TableCellIdentity.DisplayElement;
                Syncfusion.Grouping.Record r = el == null ? null : el.GetRecord();
                var v = r == null ? null : r.GetData() as DataRowView;
                if (v == null) return;
                Color? boja = BojaReda == null ? null : BojaReda(v.Row);
                if (boja.HasValue) e.Style.BackColor = boja.Value;
                if (StilCelije != null && e.TableCellIdentity.Column != null) StilCelije(v.Row, e.TableCellIdentity.Column.MappingName, e.Style);
            };
            // Ćelije sa podacima se ne uređuju (osim kolona iz Uredjive), a u filter baru se kuca.
            g.TableControlCurrentCellStartEditing += (s, e) =>
            {
                Syncfusion.Windows.Forms.Grid.GridCurrentCell c = e.TableControl.CurrentCell;
                GridTableCellStyleInfoIdentity id = e.TableControl.GetTableViewStyleInfo(c.RowIndex, c.ColIndex).TableCellIdentity;
                if ((id.TableCellType == GridTableCellType.RecordFieldCell || id.TableCellType == GridTableCellType.AlternateRecordFieldCell)
                    && (id.Column == null || !uredive.Contains(id.Column.MappingName)))
                    e.Inner.Cancel = true;
            };
            // Čekiranje odmah ulazi u DataRow, da ga ekran vidi kao izmenu (RowState Modified) i bez prelaska na drugi red.
            g.TableControlCurrentCellChanged += (s, e) =>
            {
                Syncfusion.Windows.Forms.Grid.GridCurrentCell c = e.TableControl.CurrentCell;
                GridTableCellStyleInfo stil = e.TableControl.GetTableViewStyleInfo(c.RowIndex, c.ColIndex);
                GridColumnDescriptor kolona = stil.TableCellIdentity.Column;
                if (kolona == null || !uredive.Contains(kolona.MappingName) || stil.CellType != "CheckBox") return;
                c.ConfirmChanges();
                g.BeginInvoke(new Action(ZavrsiIzmene));
            };
            Meni.Items.Add("Poništi filtere", null, (s, e) => PonistiFiltere());
            g.ContextMenuStrip = Meni;
            // Desni klik prvo bira red ispod miša, pa se meni odnosi na njega.
            g.TableControlMouseDown += (s, e) =>
            {
                if (e.Inner.Button != MouseButtons.Right) return;
                int red, kolona;
                if (!e.TableControl.PointToRowCol(e.Inner.Location, out red, out kolona)) return;
                Syncfusion.Grouping.Element el = e.TableControl.GetTableViewStyleInfo(red, kolona).TableCellIdentity.DisplayElement;
                Syncfusion.Grouping.Record r = el == null ? null : el.GetRecord();
                if (r == null) return;
                // Red koji je već izabran ostaje u izboru (i kad je izabrano više redova).
                foreach (Syncfusion.Grouping.SelectedRecord izabran in g.Table.SelectedRecords)
                    if (izabran.Record == r) return;
                g.Table.SelectedRecords.Clear();
                r.SetCurrent();
                g.Table.SelectedRecords.Add(r);
            };
        }

        // Biraju se redovi (zapisi), ne ćelije; izabran red je u boji teme (bez ApplySelectionColor Syncfusion crta sistemsku plavu).
        // Ponavlja se i posle DataSource-a, jer opis tabele tada nastaje iznova.
        private void PodesiIzbor(GridTableOptionsStyleInfo o)
        {
            o.AllowSelection = Syncfusion.Windows.Forms.Grid.GridSelectionFlags.None;
            o.ListBoxSelectionMode = visestruki ? System.Windows.Forms.SelectionMode.MultiExtended : System.Windows.Forms.SelectionMode.One;
            o.ListBoxSelectionColorOptions = GridListBoxSelectionColorOptions.ApplySelectionColor;
            o.SelectionBackColor = Theme.ObaveznoPodloga;
            o.SelectionTextColor = Theme.Primarna;
        }

        // Stavka menija ispred „Poništi filtere“ (prva dodata je podebljana, kao glavna radnja).
        internal ToolStripItem DodajUMeni(string tekst, Action radnja)
        {
            var stavka = new ToolStripMenuItem(tekst, null, (s, e) => radnja());
            if (razdvajac == null)
            {
                stavka.Font = Theme.Tekstualni(9f, true);
                razdvajac = new ToolStripSeparator();
                Meni.Items.Insert(0, razdvajac);
                Meni.Items.Insert(0, stavka);
            }
            else Meni.Items.Insert(Meni.Items.IndexOf(razdvajac), stavka);
            return stavka;
        }

        private ToolStripSeparator razdvajac;

        // Naslov i format prikaza kolone (npr. „dd.MM.yyyy“ za datum bez vremena); poziva se pre prvog Prikazi.
        internal TabelaSaFilterom Kolona(string ime, string naslov, string format = null)
        {
            naslovi[ime] = naslov;
            if (format != null) formati[ime] = format;
            return this;
        }

        // Kolone koje korisnik menja u tabeli (npr. čekiranje uloga); izmene ostaju u DataTable dok ih ekran ne upiše.
        internal TabelaSaFilterom Uredjive(params string[] kolone)
        {
            uredive.UnionWith(kolone);
            return this;
        }

        // Upisuje ćeliju i red koji su u izmeni u DataTable (pre čitanja izmena ili čuvanja).
        internal void ZavrsiIzmene()
        {
            if (tabela == null) return;
            Grid.TableControl.CurrentCell.EndEdit();
            Grid.Table.EndEdit();
        }

        private readonly HashSet<string> uredive = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> naslovi = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> formati = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // Prvi put se grid vezuje za tabelu; posle se puni ista DataTable (ista šema), da ostanu filteri, sortiranje i grupisanje.
        // izaberi: ključ reda koji se bira posle prikaza, ako ga filter i dalje prikazuje.
        internal void Prikazi(DataTable t, int? izaberi = null)
        {
            t = VremeKaoTekst(t);
            punjenje = true;
            try
            {
                GridTableControl tc = Grid.TableControl;
                int vrh = tc.TopRowIndex;
                // Osvežavanje odbacuje izmenu koja je u toku (red u izmeni se ne bi obrisao).
                if (tabela != null && uredive.Count > 0)
                {
                    tc.CurrentCell.CancelEdit();
                    Grid.Table.CancelEdit();
                }
                if (tabela == null || !IstaSema(tabela, t)) Vezi(t);
                else
                {
                    try
                    {
                        tabela.BeginLoadData();
                        try
                        {
                            tabela.Clear();
                            tabela.Merge(t);
                            tabela.AcceptChanges();
                        }
                        finally { tabela.EndLoadData(); }
                    }
                    catch (Exception ex)
                    {
                        // Tabela je možda delimično popunjena: vezuje se iznova, bez filtera.
                        Form forma = Grid.FindForm();
                        if (forma != null) EkranOP.Poruka(forma, "Tabela nije osvežena (" + ex.Message + "). Učitava se iznova, bez filtera.");
                        Vezi(t);
                    }
                    if (vrh <= tc.Model.RowCount) tc.TopRowIndex = vrh;
                }

                Grid.Table.SelectedRecords.Clear();
                Izabran = null;
                if (izaberi.HasValue) Izaberi(izaberi.Value);
            }
            finally { punjenje = false; }
        }

        // Bira i pokazuje red sa ključem, ako ga filter prikazuje; false kad ga nema među prikazanim.
        internal bool Izaberi(int kljucReda)
        {
            if (tabela == null) return false;
            foreach (Syncfusion.Grouping.Record r in Grid.Table.FilteredRecords)
                if (Kljuc(r) == kljucReda)
                {
                    Grid.Table.SelectedRecords.Clear();
                    r.SetCurrent();
                    Grid.Table.SelectedRecords.Add(r);
                    Izabran = kljucReda;
                    return true;
                }
            return false;
        }

        // Syncfusion kolonu tipa TimeSpan razlaže na Ticks, Days, Hours...; vreme (polazak, dolazak) se zato prikazuje kao „ČČ:MM“.
        private static DataTable VremeKaoTekst(DataTable t)
        {
            List<DataColumn> vreme = new List<DataColumn>();
            foreach (DataColumn k in t.Columns) if (k.DataType == typeof(TimeSpan)) vreme.Add(k);
            if (vreme.Count == 0) return t;
            DataTable n = t.Clone();
            foreach (DataColumn k in vreme) n.Columns[k.ColumnName].DataType = typeof(string);
            n.BeginLoadData();
            foreach (DataRow r in t.Rows)
            {
                object[] v = r.ItemArray;
                foreach (DataColumn k in vreme)
                    if (v[k.Ordinal] is TimeSpan)
                    {
                        var ts = (TimeSpan)v[k.Ordinal];
                        v[k.Ordinal] = (ts.Days > 0 ? ts.Days + "d " : "") + ts.ToString(@"hh\:mm");
                    }
                n.Rows.Add(v);
            }
            n.EndLoadData();
            n.AcceptChanges();
            return n;
        }

        private static bool IstaSema(DataTable a, DataTable b)
        {
            if (a.Columns.Count != b.Columns.Count) return false;
            foreach (DataColumn k in a.Columns)
                if (!b.Columns.Contains(k.ColumnName) || b.Columns[k.ColumnName].DataType != k.DataType) return false;
            return true;
        }

        private void Vezi(DataTable t)
        {
            tabela = t;
            Grid.DataSource = t;
            GridTableDescriptor td = Grid.TableDescriptor;
            td.AllowEdit = uredive.Count > 0;
            td.AllowNew = false;
            td.AllowRemove = false;
            td.TableOptions.ColumnHeaderRowHeight = Theme.Dp(34);
            td.TableOptions.RecordRowHeight = Theme.Dp(28);
            PodesiIzbor(Grid.TableOptions);
            PodesiIzbor(td.TableOptions);
            Stil(td);
            // Kolone nastaju tek sa DataSource-om.
            var sakrij = new List<string>();
            foreach (GridColumnDescriptor k in td.Columns)
            {
                k.AllowFilter = true;
                k.Appearance.AnyRecordFieldCell.ReadOnly = !uredive.Contains(k.MappingName);
                DataColumn kolona = t.Columns.Contains(k.MappingName) ? t.Columns[k.MappingName] : null;
                if (skrivene.Contains(k.MappingName) || UvekSkrivene.Contains(k.MappingName) || (kolona != null && kolona.DataType == typeof(byte[])))
                {
                    sakrij.Add(k.MappingName);
                    continue;
                }
                string naslov, format;
                if (naslovi.TryGetValue(k.MappingName, out naslov)) k.HeaderText = naslov;
                formati.TryGetValue(k.MappingName, out format);
                string primer = "";
                if (kolona != null)
                {
                    if (kolona.DataType == typeof(DateTime))
                    {
                        // Pravi datum: Excel filter nudi drvo godina > mesec > dan.
                        k.Appearance.AnyRecordFieldCell.CellValueType = typeof(DateTime);
                        k.Appearance.AnyRecordFieldCell.Format = format ?? "dd.MM.yyyy HH:mm";
                        // Samo pregled: bez dugmeta kalendara u ćeliji.
                        k.Appearance.AnyRecordFieldCell.ShowButtons = Syncfusion.Windows.Forms.Grid.GridShowButtons.Hide;
                        primer = format == null ? "00.00.0000 00:00" : new DateTime(2000, 12, 31, 23, 59, 0).ToString(format);
                    }
                    else
                    {
                        if (format != null) k.Appearance.AnyRecordFieldCell.Format = format;
                        primer = NajduziTekst(t, kolona);
                    }
                }
                k.Width = SirinaKolone(Grid.Font, k.HeaderText, primer);
            }
            // Skrivena kolona ostaje u redu (DataRow), pa je ekran i dalje čita.
            foreach (string k in sakrij) td.VisibleColumns.Remove(k);
            PovezFiltere();
        }

        // Zaglavlje, ćelije i filter bar u bojama teme; posle svakog novog DataSource-a.
        private static void Stil(GridTableDescriptor td)
        {
            Font tekst = Theme.Tekstualni(9f), naslov = Theme.Tekstualni(8.25f, true);
            GridTableCellStyleInfo zaglavlje = td.Appearance.ColumnHeaderCell;
            zaglavlje.Interior = new Syncfusion.Drawing.BrushInfo(Theme.ZaglavljeTabele);
            zaglavlje.TextColor = Theme.TekstSporedni;
            zaglavlje.Font.Facename = naslov.FontFamily.Name;
            zaglavlje.Font.Size = naslov.SizeInPoints;
            zaglavlje.Font.Bold = true;
            GridTableCellStyleInfo celija = td.Appearance.AnyRecordFieldCell;
            celija.Interior = new Syncfusion.Drawing.BrushInfo(Color.White);
            celija.TextColor = Theme.Tekst;
            celija.Font.Facename = tekst.FontFamily.Name;
            celija.Font.Size = tekst.SizeInPoints;
            GridTableCellStyleInfo filter = td.Appearance.FilterBarCell;
            filter.Interior = new Syncfusion.Drawing.BrushInfo(Theme.Pozadina);
            filter.Font.Facename = tekst.FontFamily.Name;
            filter.Font.Size = tekst.SizeInPoints;
        }

        // Posle svakog novog DataSource-a: staro povezivanje se skida da se obrade događaja ne gomilaju.
        private void PovezFiltere()
        {
            if (excelFilter != null) excelFilter.UnWireGrid(Grid);
            if (dinamickiFilter != null) dinamickiFilter.UnWireGrid(Grid);
            excelFilter = new Syncfusion.GridHelperClasses.GridExcelFilter();
            excelFilter.EnableDateFilter = true;
            excelFilter.WireGrid(Grid);
            dinamickiFilter = new Syncfusion.GridHelperClasses.GridDynamicFilter();
            dinamickiFilter.WireGrid(Grid);
        }

        // Excel filter, izbor u filter baru i ostali filteri tabele; sortiranje i grupisanje ostaju.
        internal void PonistiFiltere()
        {
            if (tabela == null) return;
            if (excelFilter != null) excelFilter.ClearFilters(Grid);
            GridTableControl tc = Grid.TableControl;
            int redova = Math.Min(tc.Model.RowCount, 10);
            for (int r = 1; r <= redova; r++)
                for (int k = 1; k <= tc.Model.ColCount; k++)
                {
                    GridTableCellStyleInfo stil = tc.GetTableViewStyleInfo(r, k);
                    if (stil.TableCellIdentity.TableCellType != GridTableCellType.FilterBarCell) continue;
                    var model = stil.CellModel as GridTableFilterBarCellModel;
                    if (model != null) model.Select(stil.TableCellIdentity, 0);   // stavka 0 = (All)
                }
            Grid.TableDescriptor.RecordFilters.Clear();
            tc.Refresh();
        }

        // Red izabranog zapisa u vezanoj tabeli (sa skrivenim kolonama), ili null; pri višestrukom izboru poslednji izabran.
        internal DataRow IzabranRed
        {
            get
            {
                int n = tabela == null ? 0 : Grid.Table.SelectedRecords.Count;
                if (n == 0 || (n > 1 && !visestruki)) return null;
                var v = Grid.Table.SelectedRecords[n - 1].Record.GetData() as DataRowView;
                return v == null ? null : v.Row;
            }
        }

        // Svi izabrani redovi (pri višestrukom izboru).
        internal List<DataRow> IzabraniRedovi
        {
            get
            {
                var redovi = new List<DataRow>();
                if (tabela == null) return redovi;
                foreach (Syncfusion.Grouping.SelectedRecord izabran in Grid.Table.SelectedRecords)
                {
                    var v = izabran.Record.GetData() as DataRowView;
                    if (v != null) redovi.Add(v.Row);
                }
                return redovi;
            }
        }

        private void IzborPromenjen()
        {
            if (punjenje) return;
            // Pri promeni izbora događaj dolazi dva puta (skidanje pa dodavanje), pa se isti red ne javlja ponovo.
            DataRow red = IzabranRed;
            int? id = red == null || red.IsNull(kljuc) ? (int?)null : Convert.ToInt32(red[kljuc]);
            if (id == Izabran) return;
            Izabran = id;
            if (red != null && RedIzabran != null) RedIzabran(red);
        }

        private int? Kljuc(Syncfusion.Grouping.Record r)
        {
            object v = r == null ? null : r.GetValue(kljuc);
            return v == null || v == DBNull.Value ? (int?)null : Convert.ToInt32(v);
        }

        private static string NajduziTekst(DataTable t, DataColumn kolona)
        {
            string naj = "";
            int n = Math.Min(t.Rows.Count, 300);
            for (int i = 0; i < n; i++)
            {
                string s = Convert.ToString(t.Rows[i][kolona]);
                if (s.Length > naj.Length) naj = s;
            }
            return naj;
        }

        // Dovoljno za ceo naslov (bold + ikona sortiranja i filtera) i za sadržaj, sa gornjom granicom.
        private static int SirinaKolone(Font font, string naslov, string sadrzaj)
        {
            using (var naslovni = new Font(font, FontStyle.Bold))
            {
                int zaNaslov = TextRenderer.MeasureText(naslov ?? "", naslovni, Size.Empty, TextFormatFlags.NoPadding).Width + Theme.Dp(32);
                int zaSadrzaj = TextRenderer.MeasureText(sadrzaj ?? "", font, Size.Empty, TextFormatFlags.NoPadding).Width + Theme.Dp(24);
                return Math.Max(zaNaslov, Math.Min(zaSadrzaj, Theme.Dp(260)));
            }
        }
    }
}
