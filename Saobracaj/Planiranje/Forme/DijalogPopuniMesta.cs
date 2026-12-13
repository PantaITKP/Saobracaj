using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Saobracaj.Planiranje.Modeli;
using Saobracaj.Planiranje.Pravila;
using Saobracaj.Tema;

namespace Saobracaj.Planiranje.Forme
{
    // „Popuni radna mesta“ (Taskovi, pravilo 8.15): vrsta taska (predlog iz stanica, može da se promeni) i radna mesta
    // po pravilu, svako sa kvačicom. Uključena su mesta koja task nema; postojeća i ranije uklonjena su isključena.
    internal sealed class DijalogPopuniMesta : Form
    {
        private const string PoTasku = "Po tasku (sačuvana vrsta ili predlog iz stanica)";
        private readonly List<TaskOP> taskovi;
        private readonly PravilaOsoblja pravila;
        private readonly Func<int, string> naziv;
        private readonly ComboBox cboVrsta = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly DataGridView tabela = new DataGridView
        {
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            RowHeadersVisible = false,
            Dock = DockStyle.Fill,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
        };
        private readonly Label lblPreskoceno = new Label { Dock = DockStyle.Bottom, AutoSize = false };
        // Red tabele: task, vrsta po kojoj je predlog napravljen i predlog.
        private readonly List<Tuple<TaskOP, string, PredlogMesta>> redovi = new List<Tuple<TaskOP, string, PredlogMesta>>();

        // Po tasku: vrsta koja se upisuje i izabrana mesta.
        internal List<Tuple<TaskOP, string, List<TaskOsoba>>> Izbor { get; private set; }

        // Pravilo 8.20: manevristi drugih taskova (jedan manevrista po stanici); svako popunjavanje kreće od ove liste.
        private readonly List<RadnaMestaTaska.ManevristaUStanici> manevristi;

        internal DijalogPopuniMesta(List<TaskOP> taskovi, PravilaOsoblja pravila, Func<int, string> naziv, List<RadnaMestaTaska.ManevristaUStanici> manevristi = null)
        {
            this.manevristi = manevristi ?? new List<RadnaMestaTaska.ManevristaUStanici>();
            this.taskovi = taskovi;
            this.pravila = pravila;
            this.naziv = naziv;
            Text = "Popuni radna mesta · " + (taskovi.Count == 1 ? "task " + taskovi[0].ID : "taskova: " + taskovi.Count);
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            ClientSize = new Size(Theme.Dp(980), Theme.Dp(540));
            Font = Theme.Tekstualni(9.5f);

            if (taskovi.Count > 1) cboVrsta.Items.Add(PoTasku);
            foreach (VrstaTaskaOP v in pravila.Vrste) cboVrsta.Items.Add(v.Naziv);
            cboVrsta.Width = Theme.Dp(320);
            if (taskovi.Count > 1) cboVrsta.SelectedIndex = 0;
            else cboVrsta.SelectedIndex = Math.Max(0, pravila.Vrste.FindIndex(v => v.Sifra == RadnaMestaTaska.Vrsta(taskovi[0], pravila)));
            cboVrsta.SelectedIndexChanged += (s, e) => Popuni();

            var gore = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(Theme.Dp(8), Theme.Dp(6), Theme.Dp(8), Theme.Dp(2)) };
            gore.Controls.Add(new Label { Text = "Vrsta taska", AutoSize = true, Margin = new Padding(0, Theme.Dp(6), Theme.Dp(6), 0) });
            gore.Controls.Add(cboVrsta);
            var opis = new Label
            {
                Dock = DockStyle.Top, Height = Theme.Dp(36), ForeColor = Theme.TekstSporedni, Padding = new Padding(Theme.Dp(8), Theme.Dp(2), Theme.Dp(8), 0),
                Text = "Dodaju se samo čekirana mesta; postojeća radna mesta se ne menjaju. Vrsta se upisuje na task. "
                    + "Kvačica je isključena za mesta koja task već ima i za ona koja su ranije uklonjena."
            };

            ThemeApplier.StilTabele(tabela);
            tabela.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Dodaj", HeaderText = "Dodaj", FillWeight = 40 });
            foreach (string k in new[] { "Task", "Vrsta", "Radno mesto", "Stanica početka rada", "Od", "Do", "Napomena", "Stanje" })
                tabela.Columns.Add(new DataGridViewTextBoxColumn { Name = k, HeaderText = k, ReadOnly = true });
            tabela.Columns["Task"].FillWeight = 40;
            tabela.Columns["Vrsta"].Visible = taskovi.Count > 1;
            tabela.CurrentCellDirtyStateChanged += (s, e) => { if (tabela.IsCurrentCellDirty) tabela.CommitEdit(DataGridViewDataErrorContexts.Commit); };
            tabela.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0 || e.RowIndex >= redovi.Count) return;
                if (redovi[e.RowIndex].Item3.Postoji) e.CellStyle.ForeColor = Theme.TekstSporedni;
            };

            lblPreskoceno.Height = Theme.Dp(52);
            lblPreskoceno.ForeColor = Theme.TekstSporedni;
            lblPreskoceno.Padding = new Padding(Theme.Dp(8), Theme.Dp(4), Theme.Dp(8), 0);

            var dugmad = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Theme.Dp(44), FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(Theme.Dp(8)) };
            var ok = new Button { Text = "Dodaj izabrana", AutoSize = true };
            var ne = new Button { Text = "Odustani", DialogResult = DialogResult.Cancel, AutoSize = true };
            ok.Click += (s, e) => Potvrdi();
            dugmad.Controls.Add(ok);
            dugmad.Controls.Add(ne);
            CancelButton = ne;

            var sredina = new Panel { Dock = DockStyle.Fill, Padding = new Padding(Theme.Dp(8), 0, Theme.Dp(8), 0) };
            sredina.Controls.Add(tabela);
            Controls.Add(sredina);
            Controls.Add(lblPreskoceno);
            Controls.Add(dugmad);
            Controls.Add(opis);
            Controls.Add(gore);
            Popuni();
        }

        // Izabrana vrsta, ili null kad svaki task ide po svojoj.
        private string IzabranaVrsta
        {
            get
            {
                int i = cboVrsta.SelectedIndex - (taskovi.Count > 1 ? 1 : 0);
                return i >= 0 && i < pravila.Vrste.Count ? pravila.Vrste[i].Sifra : null;
            }
        }

        private void Popuni()
        {
            redovi.Clear();
            tabela.Rows.Clear();
            var preskoceno = new List<string>();
            string izabrana = IzabranaVrsta;
            var man = new List<RadnaMestaTaska.ManevristaUStanici>(manevristi);
            foreach (TaskOP t in taskovi)
            {
                string vrsta = izabrana ?? RadnaMestaTaska.Vrsta(t, pravila);
                if (vrsta == null) { preskoceno.Add("Task " + t.ID + ": vrsta nije poznata. Izaberite vrstu."); continue; }
                foreach (PredlogMesta p in RadnaMestaTaska.Predlog(t, vrsta, pravila, preskoceno, man))
                {
                    redovi.Add(Tuple.Create(t, vrsta, p));
                    TaskOsoba m = p.Mesto;
                    tabela.Rows.Add(p.Ukljuceno, t.ID, pravila.NazivVrste(vrsta) + (t.VrstaTaska == null && izabrana == null ? " (predlog)" : ""), TaskOsoba.NazivUloge(m.Uloga),
                        naziv(m.StanicaID), m.Od.ToString("dd.MM. HH:mm"), m.Do.ToString("dd.MM. HH:mm"), m.Napomena, p.Stanje);
                }
            }
            string predlog = taskovi.Count == 1 && taskovi[0].VrstaTaska == null ? RadnaMestaTaska.PredlogVrste(taskovi[0], pravila.Granicne) : null;
            string vrstaTekst = predlog != null ? "Task nema sačuvanu vrstu; predlog iz stanica: " + pravila.NazivVrste(predlog) + ". " : "";
            lblPreskoceno.Text = vrstaTekst + (preskoceno.Count == 0 ? "Ništa nije preskočeno." : "Preskočeno: " + string.Join(" ", preskoceno));
        }

        private void Potvrdi()
        {
            tabela.EndEdit();
            var izbor = new List<Tuple<TaskOP, string, List<TaskOsoba>>>();
            string izabrana = IzabranaVrsta;
            foreach (TaskOP t in taskovi)
            {
                string vrsta = izabrana ?? RadnaMestaTaska.Vrsta(t, pravila);
                if (vrsta == null) continue;
                var mesta = new List<TaskOsoba>();
                for (int i = 0; i < redovi.Count; i++)
                    if (redovi[i].Item1 == t && Convert.ToBoolean(tabela.Rows[i].Cells["Dodaj"].Value)) mesta.Add(redovi[i].Item3.Mesto);
                izbor.Add(Tuple.Create(t, vrsta, mesta));
            }
            if (izbor.Count == 0) { EkranOP.Poruka(this, "Nijedan task nema vrstu. Izaberite vrstu taska."); return; }
            Izbor = izbor;
            DialogResult = DialogResult.OK;
        }
    }
}
