using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MessageBox = Saobracaj.Lokalizacija.Poruka;

namespace Saobracaj.Agenti_jobs
{
    public partial class Planer : Saobracaj.Tema.BaseForm
    {
        private DatabaseGrid gridMreza;
        private DatabaseGrid gridNajave;
        private DatabaseGrid gridLokomotive;
        private GridColumnFilters filterMreza;
        private GridColumnFilters filterNajave;
        // Lokomotive nemaju filtere ni dodatne opcije: samo pregled i upis po kolonama.
        private readonly Timer refreshTimer = new Timer
        {
            Interval = 5000
        };
        private readonly Saobracaj.Telegrami.TelegramiTab telegramiTab;
        private PlanSnapshot editorPlan = new PlanSnapshot();
        private bool ready, dirty, busy, painting, osvezava;
        private readonly int requestedPlan;
        public Planer() : this(-1, null)
        {
        }

        // -1 = latest plan; 0 = a new plan; positive = an existing plan ID.
        public Planer(int planId, string user = null)
        {
            InitializeComponent();
            PrimeniNoviIzgled();
            if (!string.IsNullOrWhiteSpace(Saobracaj.Sifarnici.frmLogovanje.user))
                OperationalSession.UserName = Saobracaj.Sifarnici.frmLogovanje.user.Trim();
            filterMreza = new GridColumnFilters(dgvMreza);
            filterNajave = new GridColumnFilters(dgvNajave);
            requestedPlan = planId;
            if (!string.IsNullOrWhiteSpace(user))
                OperationalSession.UserName = user;
            txtDisp.ReadOnly = true;
            txtDisp.HideSelection = false;
            txtPlaner.HideSelection = false;
            gridMreza = new DatabaseGrid(dgvMreza, "OperativniPlanMreza");
            gridNajave = new DatabaseGrid(dgvNajave, "OperativniPlanNajave");
            gridLokomotive = new DatabaseGrid(dgvLokomotive, "OperativniPlanLokomotive");
            sacuvajPlanToolStripMenuItem.ShortcutKeys = Keys.Control | Keys.S;
            refreshTimer.Tick += refreshTimer_Tick;
            telegramiTab = new Saobracaj.Telegrami.TelegramiTab(tabTelegrami, dataGridView1);
            uveziCentralniPregledMenuItem.Click += uveziCentralniPregledMenuItem_Click;
            menuStrip1.Items.Insert(menuStrip1.Items.IndexOf(ucitajExcelTraseToolStripMenuItem), uveziCentralniPregledMenuItem);
        }

        private readonly ToolStripMenuItem uveziCentralniPregledMenuItem = new ToolStripMenuItem("Uvezi centralni pregled")
        {
            Alignment = ToolStripItemAlignment.Right,
            BackColor = System.Drawing.Color.SeaGreen,
            ForeColor = System.Drawing.SystemColors.ButtonHighlight,
            Font = new System.Drawing.Font("Segoe UI", 11.25F)
        };

        // Excel „Centralni pregled vozova“ puni tabove Lokomotive / bruto, Stanje na mreži i Najave vozova.
        private async void uveziCentralniPregledMenuItem_Click(object sender, EventArgs e)
        {
            if (busy) return;
            string fajl;
            using (var dialog = new OpenFileDialog { Filter = "Centralni pregled vozova (*.xlsx)|*.xlsx", Title = "Izaberite centralni pregled vozova" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                fajl = dialog.FileName;
            }
            busy = true;
            uveziCentralniPregledMenuItem.Enabled = false;
            UseWaitCursor = true;
            try
            {
                CentralniPregled pregled = await Task.Run(() => CentralniPregled.Procitaj(fajl));
                UseWaitCursor = false;
                int stanica = pregled.Mreza.Select(r => StationNames.Normalize(r[0])).Distinct().Count();
                int prelaza = pregled.Najave.Select(r => StationNames.Normalize(r[0])).Distinct().Count();
                string pitanje = "U fajlu „" + System.IO.Path.GetFileName(fajl) + "“:\n\n"
                    + "• Lokomotive / bruto: " + pregled.Lokomotive.Count + " redova\n"
                    + "• Stanje na mreži: " + pregled.Mreza.Count + " redova u " + stanica + " stanica\n"
                    + "• Najave vozova: " + pregled.Najave.Count + " redova na " + prelaza + " graničnih prelaza\n\n"
                    + "Uvoz zamenjuje sve redove na ova tri taba sadržajem fajla (i za dispMain). Red koji je postojao i pre uvoza "
                    + "zadržava vreme unosa, pa se i dalje vidi koliko dugo stoji.\n\nNastaviti?";
                if (MessageBox.Show(this, pitanje, "Uvoz centralnog pregleda", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                // Nesačuvane izmene u tabelama se prvo upišu, da posle uvoza ne bi bile u sukobu sa novim redovima.
                SaveGrids();
                UseWaitCursor = true;
                RezultatUvoza rez = await Task.Run(() => CentralniPregledUvoz.Uvezi(pregled));
                FillDGV();
                UseWaitCursor = false;
                MessageBox.Show(this, "Uvezeno:\n\n"
                    + "• Lokomotive / bruto: " + rez.Lokomotive + "\n"
                    + "• Stanje na mreži: " + rez.Mreza + " (od toga " + rez.MrezaZadrzano + " ranije unetih, sa starim vremenom unosa)\n"
                    + "• Najave vozova: " + rez.Najave + " (od toga " + rez.NajaveZadrzano + " ranije unetih)",
                    "Uvoz centralnog pregleda", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                UseWaitCursor = false;
                Pitanje.Greska(this, ex, "Uvoz centralnog pregleda");
            }
            finally
            {
                UseWaitCursor = false;
                busy = false;
                uveziCentralniPregledMenuItem.Enabled = true;
            }
        }

        private async Task Start()
        {
            try
            {
                editorPlan = await Task.Run(() => PlanRepository.Load(requestedPlan));
                if (IsDisposed || Disposing) return;
                painting = true;
                txtPlaner.Text = editorPlan.Text;
                painting = false;
                dirty = false;
                PlanTextView.Paint(txtDisp, editorPlan);
                prikazan = editorPlan;
                FillDGV();
                ready = true;
                refreshTimer.Start();
                Text = Naslov();
            }
            catch (Exception ex)
            {
                painting = false;
                MessageBox.Show(this, ex.Message + "\nPokrenite SQL/001_OperativniPlan.sql u bazi aplikacije.", "Učitavanje planera");
            }
        }

        private PlanSnapshot prikazan = new PlanSnapshot();
        private string poslednjiNaslov;

        private static string Prikaz(PlanSnapshot p) { return p.VersionID + "|" + string.Join(",", p.Marks.Select(m => m.ID)); }

        private string Naslov() { return poslednjiNaslov ?? "Planer — " + (editorPlan.Name == "" ? "novi plan" : editorPlan.Name); }

        private async Task RefreshPlan()
        {
            if (!ready || busy || osvezava || IsDisposed)
                return;
            osvezava = true;
            var pre = editorPlan;
            try
            {
                var snapshot = await Task.Run(() => PlanRepository.Load(requestedPlan == 0 && editorPlan.PlanID > 0 ? editorPlan.PlanID : requestedPlan));
                // Plan je u međuvremenu sačuvan ili se čuva: ovi podaci su stariji.
                if (IsDisposed || busy || !ReferenceEquals(pre, editorPlan))
                    return;
                // Bez promene se ništa ne upisuje ponovo: kursor i pomeraj ostaju gde su.
                if (Prikaz(prikazan) != Prikaz(snapshot)) PlanTextView.Paint(txtDisp, snapshot);
                prikazan = snapshot;
                if (!dirty)
                {
                    painting = true;
                    var prenos = new PrenosOznaka(PlanRepository.Normalize(txtPlaner.Text), snapshot.Text);
                    PlanTextView.Zameni(txtPlaner, snapshot.Text, prenos.Kursor);
                    painting = false;
                    editorPlan = snapshot;
                }
                Text = Naslov();
            }
            catch (Exception ex)
            {
                Text = "Planer — osvežavanje nije uspelo: " + ex.Message;
            }
            finally
            {
                painting = false;
                osvezava = false;
            }
        }

        private void SaveGrids()
        {
            gridMreza.Save();
            gridNajave.Save();
            gridLokomotive.Save();
        }

        private void DisposeGrids()
        {
            gridMreza.Dispose();
            filterMreza.Dispose();
            gridNajave.Dispose();
            filterNajave.Dispose();
            gridLokomotive.Dispose();
        }

        private void FillDGV()
        {
            FillDGVMreza();
            FillDGVNajave();
            FillDGVLokomotive();
        }

        private void FillDGVMreza()
        {
            gridMreza.Reload();
        }

        private void FillDGVNajave()
        {
            gridNajave.Reload();
        }

        private void FillDGVLokomotive()
        {
            gridLokomotive.Reload();
        }

        private void dgvMreza_ColumnHeaderMouseClick(object sender, DataGridViewCellMouseEventArgs e)
        {
            filterMreza.Header(sender, e);
        }

        private void dgvMreza_DataBindingComplete(object sender, DataGridViewBindingCompleteEventArgs e)
        {
            GridTitles.Apply(dgvMreza);
            filterMreza.Bound(sender, e);
        }

        private void dgvMreza_CellEndEdit(object sender, DataGridViewCellEventArgs e)
        {
            gridMreza.Schedule();
        }

        private void dgvMreza_RowValidated(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex >= 0 && gridMreza.CekaCuvanje)
                gridMreza.Schedule();
        }

        private void dgvMreza_UserDeletingRow(object sender, DataGridViewRowCancelEventArgs e)
        {
            if (MessageBox.Show(this, "Obrisati označeni red?", "Potvrda", MessageBoxButtons.YesNo) != DialogResult.Yes)
                e.Cancel = true;
        }

        private void dgvMreza_UserDeletedRow(object sender, DataGridViewRowEventArgs e)
        {
            gridMreza.Schedule();
        }

        private void dgvMreza_DataError(object sender, DataGridViewDataErrorEventArgs e)
        {
            e.ThrowException = false;
            MessageBox.Show(this, "Neispravna vrednost: " + e.Exception.Message);
        }

        private void dgvMreza_CurrentCellDirtyStateChanged(object sender, EventArgs e)
        {
            if (dgvMreza.IsCurrentCellDirty && dgvMreza.CurrentCell is DataGridViewCheckBoxCell)
                dgvMreza.CommitEdit(DataGridViewDataErrorContexts.Commit);
        }

        private void dgvMreza_CellValueChanged(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex >= 0)
                gridMreza.Schedule();
        }

        private void dgvNajave_ColumnHeaderMouseClick(object sender, DataGridViewCellMouseEventArgs e)
        {
            filterNajave.Header(sender, e);
        }

        private void dgvNajave_DataBindingComplete(object sender, DataGridViewBindingCompleteEventArgs e)
        {
            GridTitles.Apply(dgvNajave);
            filterNajave.Bound(sender, e);
        }

        private void dgvNajave_CellEndEdit(object sender, DataGridViewCellEventArgs e)
        {
            gridNajave.Schedule();
        }

        private void dgvNajave_RowValidated(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex >= 0 && gridNajave.CekaCuvanje)
                gridNajave.Schedule();
        }

        private void dgvNajave_UserDeletingRow(object sender, DataGridViewRowCancelEventArgs e)
        {
            if (MessageBox.Show(this, "Obrisati označeni red?", "Potvrda", MessageBoxButtons.YesNo) != DialogResult.Yes)
                e.Cancel = true;
        }

        private void dgvNajave_UserDeletedRow(object sender, DataGridViewRowEventArgs e)
        {
            gridNajave.Schedule();
        }

        private void dgvNajave_DataError(object sender, DataGridViewDataErrorEventArgs e)
        {
            e.ThrowException = false;
            MessageBox.Show(this, "Neispravna vrednost: " + e.Exception.Message);
        }

        private void dgvNajave_CurrentCellDirtyStateChanged(object sender, EventArgs e)
        {
            if (dgvNajave.IsCurrentCellDirty && dgvNajave.CurrentCell is DataGridViewCheckBoxCell)
                dgvNajave.CommitEdit(DataGridViewDataErrorContexts.Commit);
        }

        private void dgvNajave_CellValueChanged(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex >= 0)
                gridNajave.Schedule();
        }

        // Bez filtera i sortiranja: zaglavlje je samo naziv kolone, a klik na ćeliju je običan izbor za upis.
        private void dgvLokomotive_DataBindingComplete(object sender, DataGridViewBindingCompleteEventArgs e)
        {
            GridTitles.Apply(dgvLokomotive);
            foreach (DataGridViewColumn kolona in dgvLokomotive.Columns)
            {
                if (kolona.DataPropertyName.StartsWith("__filter_")) kolona.Visible = false;
                kolona.SortMode = DataGridViewColumnSortMode.NotSortable;
                kolona.ToolTipText = "";
            }
        }

        private void dgvLokomotive_CellEndEdit(object sender, DataGridViewCellEventArgs e)
        {
            gridLokomotive.Schedule();
        }

        private void dgvLokomotive_RowValidated(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex >= 0 && gridLokomotive.CekaCuvanje)
                gridLokomotive.Schedule();
        }

        private void dgvLokomotive_UserDeletingRow(object sender, DataGridViewRowCancelEventArgs e)
        {
            if (MessageBox.Show(this, "Obrisati označeni red?", "Potvrda", MessageBoxButtons.YesNo) != DialogResult.Yes)
                e.Cancel = true;
        }

        private void dgvLokomotive_UserDeletedRow(object sender, DataGridViewRowEventArgs e)
        {
            gridLokomotive.Schedule();
        }

        private void dgvLokomotive_DataError(object sender, DataGridViewDataErrorEventArgs e)
        {
            e.ThrowException = false;
            MessageBox.Show(this, "Neispravna vrednost: " + e.Exception.Message);
        }

        private void dgvLokomotive_CurrentCellDirtyStateChanged(object sender, EventArgs e)
        {
            if (dgvLokomotive.IsCurrentCellDirty && dgvLokomotive.CurrentCell is DataGridViewCheckBoxCell)
                dgvLokomotive.CommitEdit(DataGridViewDataErrorContexts.Commit);
        }

        private void dgvLokomotive_CellValueChanged(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex >= 0)
                gridLokomotive.Schedule();
        }








        private void txtPlaner_TextChanged(object sender, EventArgs e)
        {
            if (!painting)
                dirty = true;
        }

        private async void sacuvajPlanToolStripMenuItem_Click(object sender, EventArgs e)
        {
            //cuva i azurira novi plan koji je unet u txtPlaner
            if (busy || !ready)
                return;
            busy = true;
            sacuvajPlanToolStripMenuItem.Enabled = false;
            try
            {
                SaveGrids();
                var text = PlanRepository.Normalize(txtPlaner.Text);
                int plan = editorPlan.PlanID, version = editorPlan.VersionID;
                PlanSaTezinama tezine = null;
                string poruka = "";
                var saved = await Task.Run(() =>
                {
                    // Čuvanje plana ne zavisi od težina: ako ne mogu da se pročitaju, čuva se tekst kakav jeste.
                    try { tezine = PlanRepository.DodajTezine(text, DateTime.Today); poruka = tezine.Poruka(); }
                    catch (Exception ex)
                    {
                        OperationalDiagnostics.Write("Težine u planu: " + ex);
                        poruka = "Plan je sačuvan, ali težine najava nisu dodate: " + ex.Message;
                    }
                    return PlanRepository.Save(plan, version, tezine == null ? text : tezine.Tekst);
                });
                if (IsDisposed)
                    return;
                editorPlan = saved;
                // Ako je planer kucao dok je čuvanje trajalo, njegov tekst se ne dira.
                dirty = PlanRepository.Normalize(txtPlaner.Text) != text;
                if (!dirty)
                {
                    painting = true;
                    try { PlanTextView.Zameni(txtPlaner, saved.Text, new PrenosOznaka(text, saved.Text).Kursor); }
                    finally { painting = false; }
                }
                PlanTextView.Paint(txtDisp, saved);
                prikazan = saved;
                poslednjiNaslov = "Planer — sačuvano " + DateTime.Now.ToString("HH:mm:ss") + " (verzija " + saved.VersionNumber + ")";
                Text = Naslov();
                if (poruka != "") MessageBox.Show(this, poruka, "Težine najava u planu");
            }
            catch (Exception ex)
            {
                Pitanje.Greska(this, ex, "Čuvanje plana");
            }
            finally
            {
                busy = false;
                if (!IsDisposed)
                    sacuvajPlanToolStripMenuItem.Enabled = true;
            }
        }

        private async void ucitajExcelTraseToolStripMenuItem_Click(object sender, EventArgs e)
        {
            //ucitava excel fajl sa spisom trasa
            if (busy)
                return;
            using (var dialog = new OpenFileDialog
            {
                Filter = "Excel red vožnje (*.xlsx)|*.xlsx",
                Title = "Izaberite godišnji red vožnje"
            }

            )
            {
                if (dialog.ShowDialog(this) != DialogResult.OK)
                    return;
                DateTime validFrom, validTo;
                using (var period = new PeriodCenovnika(null, null, dialog.SafeFileName))
                {
                    if (period.ShowDialog(this) != DialogResult.OK) return;
                    validFrom = period.DatumOd;
                    validTo = period.DatumDo;
                }
                busy = true;
                ucitajExcelTraseToolStripMenuItem.Enabled = false;
                try
                {
                    var file = dialog.FileName;
                    int count = await Task.Run(() => OperationsRepository.ImportCatalog(file, validFrom, validTo));
                    MessageBox.Show(this, "Uvezeno trasa: " + count + ". Godina važenja: " + validTo.Year + ". Isti cenovnik dostupan je i na DispMain.", "Uvoz reda vožnje");
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, ex.Message, "Uvoz reda vožnje");
                }
                finally
                {
                    busy = false;
                    ucitajExcelTraseToolStripMenuItem.Enabled = true;
                }
            }
        }

        private async void Planer_Shown(object sender, EventArgs e)
        {
            // Obaveštenja o novim telegramima dok je Planer otvoren
            Saobracaj.Telegrami.TelegramNotifier.Instance.Register(this, telegramiTab);
            var telegrami = telegramiTab.Ucitaj();
            await Start();
            await telegrami;
        }

        private async void refreshTimer_Tick(object sender, EventArgs e)
        {
            await RefreshPlan();
        }

        private void Planer_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (busy)
            {
                e.Cancel = true;
                MessageBox.Show(this, "Čuvanje ili uvoz je u toku. Zatvorite formu kada se završi.", "Zatvaranje forme");
                return;
            }

            if (dirty && MessageBox.Show(this, "Plan sadrži nesačuvane izmene. Zatvoriti bez čuvanja plana?", "Plan", MessageBoxButtons.YesNo) != DialogResult.Yes)
            {
                e.Cancel = true;
                return;
            }

            string greske = DatabaseGrid.SacuvajSve(gridMreza, gridNajave, gridLokomotive);
            if (greske != "" && Pitanje.Pitaj(this, "Izmene u tabelama nisu sačuvane:\n" + greske + "\n\nAko zatvorite formu, te izmene se gube.",
                "Zatvaranje forme", "Zatvori bez čuvanja", "Ostani na formi") != 0)
                e.Cancel = true;
        }

        private void Planer_FormClosed(object sender, FormClosedEventArgs e)
        {
            refreshTimer.Stop();
            refreshTimer.Dispose();
            Saobracaj.Telegrami.TelegramNotifier.Instance.Unregister(this);
            telegramiTab.Dispose();
            DisposeGrids();
        }
    }
}
